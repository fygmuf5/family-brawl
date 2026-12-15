using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 教學模式：一步一步學基本操作與兩個基礎連招。
    /// 同時也是 2P 位置的木樁 (IInputSource)，會依照目前步驟出招讓玩家練習防禦。
    /// </summary>
    public class Tutorial : IInputSource
    {
        enum Kind { Move, Crouch, Jump, Dash, Sidestep, Attacks, Guard, LowGuard, Throw, Item, Toss, Combo1, Combo2 }

        public class Step
        {
            public string title;
            public string[] lines;
            public string keys;      // 重點按鍵提示
            public int need;
            public float dist;
            public int dummyAttack;  // 0 不動、1 刺拳 (上段)、2 下段踢
        }

        static readonly Kind[] Order = { Kind.Move, Kind.Crouch, Kind.Jump, Kind.Dash, Kind.Sidestep, Kind.Attacks, Kind.Guard, Kind.LowGuard, Kind.Throw, Kind.Item, Kind.Toss, Kind.Combo1, Kind.Combo2 };

        static readonly Dictionary<Kind, Step> Steps = new Dictionary<Kind, Step>
        {
            { Kind.Move, new Step { title = "前進與後退", need = 2, dist = 2.4f,
                lines = new[] { "方向以「面向對手」為準：往對手的方向是前進。", "分別按住「前」與「後」走一段距離。" }, keys = "A 後退　D 前進" } },
            { Kind.Crouch, new Step { title = "蹲下", need = 1, dist = 2.4f,
                lines = new[] { "按住「下」蹲下，可以閃過上段攻擊 (例如輕拳)。" }, keys = "按住 S" } },
            { Kind.Jump, new Step { title = "跳躍", need = 2, dist = 2.4f,
                lines = new[] { "按「上」跳躍，跳躍中按腳可以使出跳躍踢。", "跳 2 次。" }, keys = "W" } },
            { Kind.Dash, new Step { title = "前衝與後撤", need = 2, dist = 3.0f,
                lines = new[] { "快速連按兩下「前」＝前衝，快速接近對手。", "快速連按兩下「後」＝後撤，拉開距離。" }, keys = "D D 前衝　A A 後撤" } },
            { Kind.Sidestep, new Step { title = "側移", need = 2, dist = 2.0f,
                lines = new[] { "側移可以往畫面深處或前方閃開，躲過直線攻擊。", "這是 3D 格鬥的關鍵技巧！側移 2 次。" }, keys = "Q 往裡側移　E 往外側移" } },
            { Kind.Attacks, new Step { title = "四個攻擊鍵", need = 4, dist = 2.0f,
                lines = new[] { "拳在上排、腳在下排。四個鍵各按一次。", "輕拳快、重拳傷害高；輕腳攻中段、重腳威力大。" }, keys = "U 輕拳　I 重拳　J 輕腳　K 重腳" } },
            { Kind.Guard, new Step { title = "站立防禦", need = 3, dist = 1.0f, dummyAttack = 1,
                lines = new[] { "對手會出拳。按住防禦鍵 (或按住「後」) 擋下攻擊。", "成功防禦 3 次。小技巧：剛好在被打前按防禦 = 精準防禦！" }, keys = "按住 L (或按住 A)" } },
            { Kind.LowGuard, new Step { title = "蹲下防禦", need = 2, dist = 1.0f, dummyAttack = 2,
                lines = new[] { "對手改踢下段！站著防禦擋不住下段。", "請「蹲下 + 防禦」擋下 2 次。" }, keys = "按住 S + L" } },
            { Kind.Throw, new Step { title = "投技", need = 1, dist = 0.9f,
                lines = new[] { "投技無法被防禦，專門對付一直防禦的對手。", "靠近對手按投技鍵。被抓時馬上按投技鍵可以拆投。" }, keys = "H (或 U + J 同時按)" } },
            { Kind.Item, new Step { title = "撿起居家道具", need = 2, dist = 2.4f,
                lines = new[] { "地上的道具走過去就會自動撿起來。", "拿著道具時，輕拳/重拳會變成道具攻擊。撿起抱枕打教練一下！" }, keys = "走過去 → U 或 I" } },
            { Kind.Toss, new Step { title = "丟出道具", need = 1, dist = 2.6f,
                lines = new[] { "拿著道具按投技鍵，可以把它丟出去當飛行道具。", "撿起拖鞋，丟中教練！" }, keys = "走過去撿 → H 丟出" } },
            { Kind.Combo1, new Step { title = "基礎連招一：三連拳", need = 1, dist = 0.85f,
                lines = new[] { "輕拳 → 輕拳 → 重拳，打中後馬上按下一鍵。", "節奏：每一拳打中的瞬間按下一顆。完成一次 3 連擊！" }, keys = "U → U → I" } },
            { Kind.Combo2, new Step { title = "基礎連招二：重拳接迴旋踢", need = 1, dist = 0.85f,
                lines = new[] { "重拳「打中」後馬上接重腳，對手會被擊倒。", "若重拳被防禦就不會接出重腳，比較安全。" }, keys = "I → K" } },
        };

        public int index;
        public int progress;
        public float doneTimer;
        public bool finished;
        public int StepCount => Order.Length;
        public Step Cur => Steps[Order[Mathf.Min(index, Order.Length - 1)]];

        int walkF, walkB, crouchF, t, resetWait, stepT;
        bool dashF, dashB;
        readonly HashSet<MoveId> attacks = new HashSet<MoveId>();

        public void Begin(BattleSim sim)
        {
            index = 0; finished = false;
            Setup(sim);
        }

        void Setup(BattleSim sim)
        {
            progress = 0; doneTimer = 0; walkF = walkB = crouchF = 0; t = 0; stepT = 0;
            dashF = dashB = false; attacks.Clear();
            sim.Chars[0] = CharId.Mom; sim.Chars[1] = CharId.Mom;
            sim.Fam.randomItems = false; sim.Fam.stageHazards = false;
            sim.StartRound();
            float d = Cur.dist;
            sim.F[0].pos = new Vector3(-d * 0.5f, 0, 0);
            sim.F[1].pos = new Vector3(d * 0.5f, 0, 0);
            sim.F[0].weapon = ItemType.None;
            if (Order[index] == Kind.Item) sim.SpawnItem(ItemType.Pillow, new Vector3(-d * 0.5f + 0.9f, 0, 0), 0, 0);
            if (Order[index] == Kind.Toss) sim.SpawnItem(ItemType.Slipper, new Vector3(-d * 0.5f + 0.8f, 0, 0), 0, 0);
            sim.BuildSkeletons();
        }

        public void Skip(BattleSim sim) { Next(sim); }

        void Next(BattleSim sim)
        {
            index++;
            if (index >= Order.Length) { finished = true; index = Order.Length - 1; return; }
            Setup(sim);
        }

        /// <summary>每個模擬幀之後呼叫，檢查目前步驟是否完成。</summary>
        public void OnTick(BattleSim sim)
        {
            if (finished || doneTimer > 0) return;
            stepT++;
            ref var p = ref sim.F[0];
            ref var d = ref sim.F[1];
            // 投技與連招步驟：雙方都恢復站立且距離拉開時，自動回到練習距離
            var kind = Order[index];
            if ((kind == Kind.Throw || kind == Kind.Combo1 || kind == Kind.Combo2 || kind == Kind.Item) &&
                BattleSim.IsNeutral(p.state) && BattleSim.IsNeutral(d.state) && Geo.FlatDist(p.pos, d.pos) > 1.5f)
            {
                if (++resetWait > 45) { Vector3 c = (p.pos + d.pos) * 0.5f; float h = Cur.dist * 0.5f; p.pos = c - Vector3.right * h; d.pos = c + Vector3.right * h; resetWait = 0; }
            }
            else resetWait = 0;
            switch (Order[index])
            {
                case Kind.Move:
                    if (p.state == FState.Walk) { if (p.walkDir > 0) walkF++; else walkB++; }
                    progress = (walkF >= 40 ? 1 : 0) + (walkB >= 40 ? 1 : 0);
                    break;
                case Kind.Crouch:
                    if (p.state == FState.Crouch) crouchF++;
                    progress = crouchF >= 40 ? 1 : 0;
                    break;
                case Kind.Dash:
                    if (p.state == FState.Dash) dashF = true;
                    if (p.state == FState.Backstep) dashB = true;
                    progress = (dashF ? 1 : 0) + (dashB ? 1 : 0);
                    break;
                case Kind.Item:
                    if (p.weapon == ItemType.Pillow && progress == 0) progress = 1;
                    break;
                case Kind.Toss:
                    if (p.weapon == ItemType.None && !HasItem(sim) && !HasProj(sim) && progress == 0 && stepT > 30) RespawnToss(sim);
                    break;
                case Kind.Attacks:
                    if (p.IsAttacking && (p.moveId == MoveId.Jab || p.moveId == MoveId.Straight || p.moveId == MoveId.MidKick || p.moveId == MoveId.HighKick))
                        attacks.Add(p.moveId);
                    progress = attacks.Count;
                    break;
            }
            foreach (var e in sim.Events)
            {
                switch (Order[index])
                {
                    case Kind.Jump: if (e.type == EvType.Jump && e.who == 0) progress++; break;
                    case Kind.Sidestep: if (e.type == EvType.Sidestep && e.who == 0) progress++; break;
                    case Kind.Guard: if ((e.type == EvType.Block || e.type == EvType.JustGuard) && e.who == 1) progress++; break;
                    case Kind.LowGuard: if ((e.type == EvType.Block || e.type == EvType.JustGuard) && e.who == 1 && e.level == HitLevel.Low) progress++; break;
                    case Kind.Throw: if (e.type == EvType.ThrowHit && e.who == 0) progress++; break;
                    case Kind.Item: if (e.type == EvType.Hit && e.who == 0 && p.moveId == MoveId.WPillow) progress = 2; break;
                    case Kind.Toss: if (e.type == EvType.ProjectileHit && e.who == 0) progress++; break;
                    case Kind.Combo1: if (e.type == EvType.Hit && e.who == 0 && p.moveId == MoveId.Straight && d.comboHits >= 3) progress++; break;
                    case Kind.Combo2: if (e.type == EvType.Hit && e.who == 0 && p.moveId == MoveId.HighKick && d.comboHits >= 2) progress++; break;
                }
            }
            if (progress >= Cur.need) { progress = Cur.need; doneTimer = 1.4f; }
        }

        static bool HasItem(BattleSim sim)
        {
            foreach (var it in sim.FloorItems) if (it.active) return true;
            return false;
        }

        static bool HasProj(BattleSim sim)
        {
            foreach (var pr in sim.Proj) if (pr.active) return true;
            return false;
        }

        void RespawnToss(BattleSim sim)
        {
            // 丟歪了：在玩家前方再放一隻拖鞋
            ref var p = ref sim.F[0];
            sim.SpawnItem(ItemType.Slipper, p.pos + p.facing * 0.8f, 0, 0);
        }

        public void Update(float dt, BattleSim sim)
        {
            if (doneTimer > 0)
            {
                doneTimer -= dt;
                if (doneTimer <= 0) Next(sim);
            }
        }

        /// <summary>木樁 (2P) 的行為。</summary>
        public InputBits Poll(BattleSim sim, int idx)
        {
            t++;
            int atk = Cur.dummyAttack;
            if (atk == 0 || finished) return InputBits.None;
            ref var me = ref sim.F[idx];
            float dist = Geo.FlatDist(me.pos, sim.F[1 - idx].pos);
            if (!BattleSim.IsNeutral(me.state)) return InputBits.None;
            if (dist > 1.15f) return InputBits.Forward;
            int phase = t % 80;
            if (phase < 2) return atk == 1 ? InputBits.LP : (InputBits.Down | InputBits.LK);
            return InputBits.None;
        }
    }
}
