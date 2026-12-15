using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ApexStrike
{
    public struct KeyScheme
    {
        public string name;
        public Key up, down, left, right, lp, rp, lk, rk, guard, thr, od, sideUp, sideDown;
    }

    public static class Schemes
    {
        /// <summary>1P：英文鍵盤。拳在上排 (U I)、腳在下排 (J K)。</summary>
        public static readonly KeyScheme P1 = new KeyScheme
        {
            name = "1P 英文鍵盤",
            up = Key.W, down = Key.S, left = Key.A, right = Key.D,
            lp = Key.U, rp = Key.I, lk = Key.J, rk = Key.K,
            guard = Key.L, thr = Key.H, od = Key.O, sideUp = Key.Q, sideDown = Key.E
        };

        /// <summary>2P：方向鍵移動 + 數字鍵盤按鍵。拳在上排 (4 5)、腳在下排 (1 2)。</summary>
        public static readonly KeyScheme P2 = new KeyScheme
        {
            name = "2P 方向鍵 + 數字鍵盤",
            up = Key.UpArrow, down = Key.DownArrow, left = Key.LeftArrow, right = Key.RightArrow,
            lp = Key.Numpad4, rp = Key.Numpad5, lk = Key.Numpad1, rk = Key.Numpad2,
            guard = Key.Numpad0, thr = Key.Numpad3, od = Key.Numpad6, sideUp = Key.Numpad7, sideDown = Key.Numpad9
        };
    }

    /// <summary>本機玩家鍵盤輸入。</summary>
    public class LocalInput : IInputSource
    {
        public readonly List<KeyScheme> schemes = new List<KeyScheme>();
        public bool rightIsForward;   // 1P 在畫面左側 → 右 = 前

        public LocalInput(bool rightIsForward, params KeyScheme[] s)
        {
            this.rightIsForward = rightIsForward;
            schemes.AddRange(s);
        }

        static bool Held(Keyboard kb, Key k) => k != Key.None && kb[k].isPressed;
        static bool Tapped(Keyboard kb, Key k) => k != Key.None && kb[k].wasPressedThisFrame;

        // 「按下過」暫存：在兩次模擬幀之間按下又放開的快速點擊也不會漏掉
        bool tl, tr, tu, td;
        InputBits tapped;

        /// <summary>每個畫面幀呼叫一次 (Update)，記錄這一幀「剛按下」的按鍵。</summary>
        public void Sample()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            foreach (var s in schemes)
            {
                tl |= Tapped(kb, s.left); tr |= Tapped(kb, s.right); tu |= Tapped(kb, s.up); td |= Tapped(kb, s.down);
                if (Tapped(kb, s.lp)) tapped |= InputBits.LP;
                if (Tapped(kb, s.rp)) tapped |= InputBits.RP;
                if (Tapped(kb, s.lk)) tapped |= InputBits.LK;
                if (Tapped(kb, s.rk)) tapped |= InputBits.RK;
                if (Tapped(kb, s.guard)) tapped |= InputBits.Guard;
                if (Tapped(kb, s.thr)) tapped |= InputBits.Throw;
                if (Tapped(kb, s.od)) tapped |= InputBits.Overdrive;
                if (Tapped(kb, s.sideUp)) tapped |= InputBits.SideUp;
                if (Tapped(kb, s.sideDown)) tapped |= InputBits.SideDown;
            }
        }

        public InputBits Poll(BattleSim sim, int index)
        {
            bool l = tl, r = tr, u = tu, d = td;
            InputBits b = tapped;
            tl = tr = tu = td = false; tapped = InputBits.None;
            var kb = Keyboard.current;
            if (kb != null)
            {
                foreach (var s in schemes)
                {
                    l |= Held(kb, s.left); r |= Held(kb, s.right); u |= Held(kb, s.up); d |= Held(kb, s.down);
                    if (Held(kb, s.lp)) b |= InputBits.LP;
                    if (Held(kb, s.rp)) b |= InputBits.RP;
                    if (Held(kb, s.lk)) b |= InputBits.LK;
                    if (Held(kb, s.rk)) b |= InputBits.RK;
                    if (Held(kb, s.guard)) b |= InputBits.Guard;
                    if (Held(kb, s.thr)) b |= InputBits.Throw;
                    if (Held(kb, s.od)) b |= InputBits.Overdrive;
                    if (Held(kb, s.sideUp)) b |= InputBits.SideUp;
                    if (Held(kb, s.sideDown)) b |= InputBits.SideDown;
                }
            }
            // 左右同按 = 中立；上下同按 = 中立
            if (l && r) l = r = false;
            if (u && d) u = d = false;
            if (u) b |= InputBits.Up;
            if (d) b |= InputBits.Down;
            if (r) b |= rightIsForward ? InputBits.Forward : InputBits.Back;
            if (l) b |= rightIsForward ? InputBits.Back : InputBits.Forward;
            return b;
        }
    }

    public enum DummyMode { Stand, Crouch, GuardAll, GuardRandom, CPU }

    /// <summary>訓練模式木樁。</summary>
    public class TrainingDummy : IInputSource
    {
        public DummyMode mode = DummyMode.Stand;
        public AIController cpu = new AIController(5, 777);
        int lastSerial = -1; bool guardThis;
        DetRandom rng = new DetRandom(4242);

        public static string ModeName(DummyMode m)
        {
            switch (m)
            {
                case DummyMode.Stand: return "站立";
                case DummyMode.Crouch: return "蹲下";
                case DummyMode.GuardAll: return "全防禦";
                case DummyMode.GuardRandom: return "隨機防禦";
                default: return "電腦 等級5";
            }
        }

        public InputBits Poll(BattleSim sim, int index)
        {
            ref var o = ref sim.F[1 - index];
            switch (mode)
            {
                case DummyMode.Stand: return InputBits.None;
                case DummyMode.Crouch: return InputBits.Down;
                case DummyMode.GuardAll:
                case DummyMode.GuardRandom:
                    {
                        bool low = o.IsAttacking && o.Move.level == HitLevel.Low;
                        if (mode == DummyMode.GuardRandom && o.IsAttacking && o.attackSerial != lastSerial)
                        {
                            lastSerial = o.attackSerial; guardThis = rng.Chance(0.5f);
                        }
                        if (mode == DummyMode.GuardRandom && !guardThis) return InputBits.None;
                        return low ? (InputBits.Down | InputBits.Guard) : InputBits.Guard;
                    }
                default:
                    return cpu.Poll(sim, index);
            }
        }
    }
}
