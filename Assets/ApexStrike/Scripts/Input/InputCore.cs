using System.Text;

namespace ApexStrike
{
    /// <summary>單幀輸入。方向以「角色相對」表示 (Forward = 朝向對手)。</summary>
    [System.Flags]
    public enum InputBits : ushort
    {
        None = 0,
        Up = 1 << 0,
        Down = 1 << 1,
        Back = 1 << 2,
        Forward = 1 << 3,
        LP = 1 << 4,
        RP = 1 << 5,
        LK = 1 << 6,
        RK = 1 << 7,
        Guard = 1 << 8,
        Throw = 1 << 9,
        Overdrive = 1 << 10,
        SideUp = 1 << 11,
        SideDown = 1 << 12,
        Dirs = Up | Down | Back | Forward,
        Attacks = LP | RP | LK | RK,
    }

    /// <summary>輸入來源介面：玩家 (鍵盤/手把) 與 AI 皆輸出同樣的 InputBits，走同一條指令解析流程。</summary>
    public interface IInputSource
    {
        InputBits Poll(BattleSim sim, int index);
    }

    public static class InputUtil
    {
        public static bool Has(this InputBits b, InputBits f) => (b & f) != 0;

        /// <summary>轉換為格鬥遊戲數字鍵方向 (1~9, 5 為中立)。</summary>
        public static int Numpad(InputBits b)
        {
            bool u = (b & InputBits.Up) != 0, d = (b & InputBits.Down) != 0;
            bool f = (b & InputBits.Forward) != 0, bk = (b & InputBits.Back) != 0;
            if (u && d) { u = d = false; }
            if (f && bk) { f = bk = false; }
            int v = u ? 8 : d ? 2 : 5;
            if (f) v += 1; else if (bk) v -= 1;
            return v;
        }

        static readonly string[] Arrows = { "", "↙", "↓", "↘", "←", "・", "→", "↖", "↑", "↗" };

        public static string ToNotation(InputBits b)
        {
            var sb = new StringBuilder();
            sb.Append(Arrows[Numpad(b)]);
            if (b.Has(InputBits.LP)) sb.Append(" LP");
            if (b.Has(InputBits.RP)) sb.Append(" RP");
            if (b.Has(InputBits.LK)) sb.Append(" LK");
            if (b.Has(InputBits.RK)) sb.Append(" RK");
            if (b.Has(InputBits.Guard)) sb.Append(" 防");
            if (b.Has(InputBits.Throw)) sb.Append(" 投");
            if (b.Has(InputBits.Overdrive)) sb.Append(" 爆");
            if (b.Has(InputBits.SideUp)) sb.Append(" 側↑");
            if (b.Has(InputBits.SideDown)) sb.Append(" 側↓");
            return sb.ToString();
        }

        public static int BitIndex(InputBits b)
        {
            int v = (int)b;
            for (int i = 0; i < 16; i++) if ((v & (1 << i)) != 0) return i;
            return 0;
        }
    }

    /// <summary>
    /// 輸入歷史環形緩衝 (Ring Buffer)，保存過去 60 幀。
    /// 同時負責「按鍵消耗」記錄，避免同一次按壓觸發兩次招式。
    /// </summary>
    [System.Serializable]
    public class InputBuffer
    {
        public const int N = FC.InputHistory;
        public InputBits[] ring = new InputBits[N];
        public int head;
        public int frame;                       // 最新一筆的全域幀號
        public int[] consumed = new int[16];    // 每顆按鍵最後被消耗的按壓幀號

        public InputBuffer() { Clear(); }

        public void Clear()
        {
            for (int i = 0; i < N; i++) ring[i] = InputBits.None;
            for (int i = 0; i < consumed.Length; i++) consumed[i] = int.MinValue;
            head = 0; frame = 0;
        }

        public void Push(InputBits b, int frameNo)
        {
            head = (head + 1) % N;
            ring[head] = b;
            frame = frameNo;
        }

        public InputBits Get(int ago)
        {
            if (ago < 0 || ago >= N) return InputBits.None;
            return ring[(head - ago + N) % N];
        }

        public InputBits Current => Get(0);
        public bool Held(InputBits b) => (Current & b) != 0;

        public bool PressedAt(int ago, InputBits b)
        {
            if (ago >= N - 1) return false;
            return (Get(ago) & b) != 0 && (Get(ago + 1) & b) == 0;
        }

        /// <summary>在 window 幀內找最新一次「尚未消耗」的按壓，回傳 ago；找不到回傳 -1。</summary>
        public int FindPress(InputBits b, int window)
        {
            int idx = InputUtil.BitIndex(b);
            if (window > N - 2) window = N - 2;
            for (int ago = 0; ago < window; ago++)
            {
                if (PressedAt(ago, b) && frame - ago > consumed[idx]) return ago;
            }
            return -1;
        }

        public void Consume(InputBits b, int ago)
        {
            consumed[InputUtil.BitIndex(b)] = frame - ago;
        }

        public void ConsumeAll(InputBits mask)
        {
            for (int i = 0; i < 16; i++)
                if (((int)mask & (1 << i)) != 0) consumed[i] = frame;
        }

        public void CopyFrom(InputBuffer o)
        {
            System.Array.Copy(o.ring, ring, N);
            System.Array.Copy(o.consumed, consumed, consumed.Length);
            head = o.head; frame = o.frame;
        }
    }

    /// <summary>
    /// 指令解析器：支援 236 / 623 / 214 及雙擊 (66 / 44)。
    /// 防誤觸容錯：每段指令有最大間隔、最終方向必須為最先判定的非中立方向，
    /// 避免例如「236」被誤判成「623」。
    /// </summary>
    public static class Cmd
    {
        const int Seg = 12;   // 每一段指令允許的最大間隔幀數
        const int Tail = 5;   // 最終方向到按鍵允許的延遲

        static int Dir(InputBuffer b, int ago) => InputUtil.Numpad(b.Get(ago));

        static int FirstDir(InputBuffer b, int from, out int at)
        {
            for (int i = from; i <= from + Tail && i < InputBuffer.N - 1; i++)
            {
                int d = Dir(b, i);
                if (d != 5) { at = i; return d; }
            }
            at = -1; return 5;
        }

        /// <summary>236 (↓↘→)</summary>
        public static bool QCF(InputBuffer b, int pressAgo)
        {
            if (FirstDir(b, pressAgo, out int at) != 6) return false;
            for (int i = at + 1; i <= at + Seg && i < InputBuffer.N - 1; i++)
            {
                int x = Dir(b, i);
                if (x == 2 || x == 1) return true;
                if (x == 4 || x == 7 || x == 8 || x == 9) return false;
            }
            return false;
        }

        /// <summary>214 (↓↙←)</summary>
        public static bool QCB(InputBuffer b, int pressAgo)
        {
            if (FirstDir(b, pressAgo, out int at) != 4) return false;
            for (int i = at + 1; i <= at + Seg && i < InputBuffer.N - 1; i++)
            {
                int x = Dir(b, i);
                if (x == 2 || x == 3) return true;
                if (x == 6 || x == 7 || x == 8 || x == 9) return false;
            }
            return false;
        }

        /// <summary>
        /// 623 (→↓↘)。寬容判定：按鍵前 8 幀內出現過 ↘ (之後回到 → 或放開都可以)，
        /// 且在它之前依序有 ↓ (或 ↙) 與 →，即判定成功。優先於 236。
        /// </summary>
        public static bool DP(InputBuffer b, int pressAgo)
        {
            int at = -1;
            for (int i = pressAgo; i <= pressAgo + 8 && i < InputBuffer.N - 1; i++)
            {
                int x = Dir(b, i);
                if (x == 3) { at = i; break; }
                if (x != 6 && x != 5 && x != 9) return false;   // ↘ 之後只允許 →、放開
            }
            if (at < 0) return false;
            int j = -1;
            for (int i = at + 1; i <= at + 15 && i < InputBuffer.N - 1; i++)
            {
                int x = Dir(b, i);
                if (x == 2 || x == 1) { j = i; break; }
                if (x == 7 || x == 8 || x == 4) return false;
            }
            if (j < 0) return false;
            for (int i = j + 1; i <= j + 15 && i < InputBuffer.N - 1; i++)
            {
                int x = Dir(b, i);
                if (x == 6 || x == 9) return true;
                if (x == 4 || x == 7) return false;
            }
            return false;
        }

        /// <summary>雙擊方向 (66 前衝 / 44 後撤)。</summary>
        public static bool DoubleTap(InputBuffer b, InputBits dir)
        {
            if (!b.PressedAt(0, dir)) return false;
            for (int i = 2; i <= 14; i++)
            {
                if (b.PressedAt(i, dir))
                {
                    for (int k = 1; k < i; k++)
                        if (b.Get(k).Has(InputBits.Up | InputBits.Down)) return false;
                    return true;
                }
            }
            return false;
        }
    }
}
