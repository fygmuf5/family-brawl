using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>電腦難度參數。等級越高：反應越快、防禦/確反/連段成功率越高、會精準防禦與拆投。</summary>
    public class AIParams
    {
        public int level;
        public int reaction;      // 反應延遲 (幀) — AI 只能「看到」這麼多幀之前的對手狀態
        public int interval;      // 立回思考間隔
        public float block, lowRead, duck, punish, combo, sidestep, aggression, justGuard, tech, throwUse, unsafeBias;
        public int damagePct = 100;

        public static AIParams ForLevel(int L)
        {
            L = Mathf.Max(1, L);
            float k = Mathf.Clamp01((L - 1) / 9f);
            float x = Mathf.Max(0, L - 10);
            var p = new AIParams { level = L };
            p.reaction = Mathf.Max(6, Mathf.RoundToInt(Mathf.Lerp(26f, 10f, k) - x * 0.5f));
            p.interval = Mathf.RoundToInt(Mathf.Lerp(28f, 8f, k));
            p.block = Mathf.Min(0.95f, Mathf.Lerp(0.12f, 0.85f, k) + x * 0.01f);
            p.lowRead = Mathf.Min(0.92f, Mathf.Lerp(0.1f, 0.78f, k) + x * 0.015f);
            p.duck = Mathf.Lerp(0.0f, 0.4f, k);
            p.punish = Mathf.Min(0.97f, Mathf.Lerp(0.05f, 0.9f, k) + x * 0.01f);
            p.combo = Mathf.Min(0.97f, Mathf.Lerp(0.15f, 0.92f, k) + x * 0.01f);
            p.sidestep = Mathf.Lerp(0.02f, 0.3f, k);
            p.aggression = Mathf.Lerp(0.35f, 0.75f, k);
            p.justGuard = L >= 4 ? Mathf.Min(0.5f, Mathf.Lerp(0.03f, 0.35f, (L - 4) / 6f) + x * 0.01f) : 0f;
            p.tech = Mathf.Min(0.9f, Mathf.Lerp(0.05f, 0.7f, k) + x * 0.02f);
            p.throwUse = Mathf.Lerp(0.3f, 1.1f, k);
            p.unsafeBias = Mathf.Lerp(2.0f, 0.4f, k);
            p.damagePct = 100 + Mathf.Min(60, (int)(x * 5));
            return p;
        }

        static readonly string[] Titles = { "見習生", "街頭鬥士", "道館門生", "地下拳手", "職業選手", "冠軍挑戰者", "區域冠軍", "全國冠軍", "傳說格鬥家", "巔峰" };
        public static string Title(int L)
        {
            if (L <= Titles.Length) return Titles[Mathf.Max(0, L - 1)];
            return "巔峰 +" + (L - Titles.Length);
        }
    }

    /// <summary>
    /// 狀態機式電腦 AI。與玩家使用相同的輸入管道 (輸出 InputBits)，
    /// 具備：反應延遲模擬、防禦 (高/中/下段判讀)、側移閃避、精準防禦、確反、連段/浮空追擊、拆投與立回。
    /// </summary>
    public class AIController : IInputSource
    {
        public AIParams P;
        DetRandom rng;

        struct Snap { public FState st; public MoveId mv; public int mf; public int serial; }
        readonly Snap[] hist = new Snap[64];

        struct Step { public InputBits bits; public int frames; }
        readonly List<Step> queue = new List<Step>(16);

        int t;
        int lastDefSerial = -1, lastPunishSerial = -1, lastComboSerial = -1, lastProjDef = -1;
        int defendUntil; InputBits defendBits = InputBits.Guard; int jgPressAt = -1;
        int nextThink;
        bool techDecided, techOk; int techAt;
        bool oppHurtPrev, juggleGo;
        int wakeDecided = -1;
        InputBits idleBits;   // 思考間隔中的預設姿勢 (高等級會預先防禦)

        public AIController(int level, uint seed)
        {
            P = AIParams.ForLevel(level);
            rng = new DetRandom(seed);
        }

        static bool Hurt(FState s) => s == FState.Hitstun || s == FState.Juggle || s == FState.WallSplat || s == FState.Crumple ||
                                       s == FState.Knockdown || s == FState.Wakeup || s == FState.GuardBreak || s == FState.Thrown;

        // ------------------------------------------------------------ 巨集
        void Press(InputBits b, int frames = 2) => queue.Add(new Step { bits = b, frames = frames });
        void Wait(int f) => queue.Add(new Step { bits = InputBits.None, frames = f });
        void M236(InputBits btn) { Press(InputBits.Down); Press(InputBits.Down | InputBits.Forward); Press(InputBits.Forward | btn); }
        void M623(InputBits btn) { Press(InputBits.Forward); Press(InputBits.Down); Press(InputBits.Down | InputBits.Forward | btn); }
        void M214(InputBits btn) { Press(InputBits.Down); Press(InputBits.Down | InputBits.Back); Press(InputBits.Back | btn); }
        void Dash() { Press(InputBits.Forward); Wait(2); Press(InputBits.Forward, 3); }

        // ---- 角色專屬必殺技 ----
        CharacterDef def;
        bool Has(AiRole r) { foreach (var sp in def.specials) if (sp.role == r) return true; return false; }
        void DoRole(AiRole r)
        {
            foreach (var sp in def.specials) if (sp.role == r) { DoSpecial(sp); return; }
        }
        void DoSpecial(SpecialCmd sp)
        {
            if (sp.motion == Motion.QCF) M236(sp.button);
            else if (sp.motion == Motion.QCB) M214(sp.button);
            else M623(sp.button);
        }
        void DoEnder()
        {
            foreach (var sp in def.specials) if (sp.comboEnder) { DoSpecial(sp); return; }
            Press(InputBits.RK);
        }

        InputBits Pop()
        {
            var s = queue[0];
            s.frames--;
            if (s.frames <= 0) queue.RemoveAt(0); else queue[0] = s;
            return s.bits;
        }

        static float Reach(MoveData m) => m.isProjectile ? 99f : m.hitB.z + m.radius + 0.3f + m.advance;

        // ------------------------------------------------------------ 主邏輯
        public InputBits Poll(BattleSim sim, int me)
        {
            t++;
            int op = 1 - me;
            ref var S = ref sim.F[me];
            ref var O = ref sim.F[op];
            jabUseless = O.Def.IsSmall && !S.Def.IsSmall;   // 輕拳打不到地上的矮個子
            def = S.Def;
            hist[t & 63] = new Snap { st = O.state, mv = O.moveId, mf = O.moveFrame, serial = O.attackSerial };
            int delay = Mathf.Min(P.reaction, 60);
            Snap seen = t > delay ? hist[(t - delay) & 63] : hist[t & 63];
            if (sim.M.phase != MatchPhase.Fight) { queue.Clear(); return InputBits.None; }
            float dist = Geo.FlatDist(S.pos, O.pos);

            // 1) 被投 → 拆投
            if (S.state == FState.Thrown)
            {
                if (!techDecided)
                {
                    techDecided = true; techOk = rng.Chance(P.tech);
                    techAt = rng.Range(Mathf.Clamp(P.reaction / 2, 2, 10), 14);
                }
                queue.Clear();
                return techOk && S.stateFrame >= techAt && S.stateFrame <= techAt + 1 ? InputBits.Throw : InputBits.None;
            }
            techDecided = false;

            // 2) 受擊中 → 清除計畫；起身時決定防禦
            if (Hurt(S.state))
            {
                queue.Clear();
                if (S.state == FState.Wakeup && wakeDecided != S.attackSerial + O.attackSerial * 7)
                {
                    wakeDecided = S.attackSerial + O.attackSerial * 7;
                    if (rng.Chance(P.block)) { defendBits = InputBits.Guard; defendUntil = t + 30; }
                    else if (P.level >= 6 && rng.Chance(0.12f)) { M623(InputBits.RP); } // 起身昇龍
                }
                return InputBits.None;
            }

            // 3) 連段：自己的招式命中/被防 → 決定是否接續
            if (S.IsAttacking && S.moveConnected && lastComboSerial != S.attackSerial)
            {
                lastComboSerial = S.attackSerial;
                if (rng.Chance(S.moveHit ? P.combo : P.combo * 0.5f)) ChooseFollowup(ref S, ref O, dist);
            }
            if (S.IsAttacking || S.state == FState.Throwing)
                return queue.Count > 0 ? Pop() : InputBits.None;

            bool neutral = BattleSim.IsNeutral(S.state) || S.state == FState.Blockstun || S.state == FState.Dash || S.state == FState.Land;

            // 4) 防禦反應 (基於延遲後的感知)
            if (neutral && (seen.st == FState.AttackStartup || seen.st == FState.AttackActive) && seen.serial != lastDefSerial)
            {
                var m = MoveList.Get(seen.mv);
                if (!m.isThrow && !m.isProjectile && dist < Reach(m) + 0.8f && O.IsAttacking && O.attackSerial == seen.serial)
                {
                    lastDefSerial = seen.serial;
                    int untilActive = m.startup - O.moveFrame;
                    // 反擊架式 (爸爸 / 弟弟)：預判對手出招時擺架式
                    if (Has(AiRole.Counter) && BattleSim.IsNeutral(S.state) && untilActive >= 8 && rng.Chance(P.block * 0.3f))
                    { queue.Clear(); DoRole(AiRole.Counter); defendUntil = 0; }
                    else PlanDefense(m, untilActive, ref S);
                }
                else if (m.isThrow && O.attackSerial == seen.serial)
                {
                    lastDefSerial = seen.serial;
                    if (rng.Chance(P.lowRead * 0.5f)) { queue.Clear(); defendBits = InputBits.Down; defendUntil = t + 14; jgPressAt = -1; }
                }
            }
            // 飛行道具
            for (int i = 0; i < BattleSim.MaxProj; i++)
            {
                var pr = sim.Proj[i];
                if (!pr.active || pr.owner != op || pr.serial == lastProjDef) continue;
                float pd = Geo.FlatDist(pr.pos, S.pos);
                if (pd > 5.5f || !neutral) continue;
                if (t % 4 != 0 && pd > 3f) continue;
                lastProjDef = pr.serial;
                if (rng.Chance(P.block))
                {
                    queue.Clear();
                    if (rng.Chance(P.sidestep * 1.6f) && BattleSim.IsNeutral(S.state)) { Press(rng.Chance(0.5f) ? InputBits.SideUp : InputBits.SideDown); defendUntil = 0; }
                    else { defendBits = InputBits.Guard; defendUntil = t + Mathf.CeilToInt(pd / 0.13f) + 6; jgPressAt = -1; }
                }
            }

            if (t < defendUntil)
            {
                if (jgPressAt > 0)
                {
                    if (t < jgPressAt) return defendBits & ~InputBits.Guard;
                    if (t >= jgPressAt) jgPressAt = -1;
                }
                return defendBits;
            }
            if (S.state == FState.Blockstun) return defendBits == InputBits.None ? InputBits.Guard : defendBits | InputBits.Guard;

            // 5) 確反 (Punish)
            if (BattleSim.IsNeutral(S.state) && O.attackSerial != lastPunishSerial &&
                ((O.state == FState.AttackRecovery && seen.st == FState.AttackRecovery && seen.serial == O.attackSerial) ||
                 (O.state == FState.GuardBreak && seen.st == FState.GuardBreak)))
            {
                lastPunishSerial = O.attackSerial;
                int remain = O.state == FState.GuardBreak ? O.stun : O.Move.Total - O.moveFrame;
                if (remain >= 7 && rng.Chance(P.punish))
                {
                    queue.Clear();
                    Punish(remain, dist, ref S);
                }
            }

            // 6) 浮空/撞牆/崩潰追擊
            bool oppHurt = O.state == FState.Juggle || O.state == FState.WallSplat || O.state == FState.Crumple;
            if (oppHurt && !oppHurtPrev) juggleGo = rng.Chance(P.combo);
            oppHurtPrev = oppHurt;
            if (oppHurt && juggleGo && O.hp > 0 && queue.Count == 0 && (BattleSim.IsNeutral(S.state) || S.state == FState.Dash))
            {
                if (O.state == FState.Crumple)
                {
                    if (dist > 1.15f) Dash(); else Press(InputBits.Forward | InputBits.RK);
                }
                else if (O.state == FState.WallSplat)
                {
                    if (dist > 1.2f) Dash(); else Press(InputBits.RP);
                }
                else
                {
                    if (dist > 1.25f && S.state != FState.Dash) Dash();
                    else if (dist <= 1.2f && O.pos.y > 0.12f && O.pos.y < 1.3f && O.vel.y < 0.06f) Press(InputBits.LP);
                }
            }

            if (queue.Count > 0) return Pop();

            // 7) 立回
            if (BattleSim.IsNeutral(S.state) && t >= nextThink)
            {
                nextThink = t + P.interval + rng.Range(0, P.interval + 1);
                // 近距離時依等級機率預先防禦 (預判)，偶爾改用蹲防猜下段
                idleBits = InputBits.None;
                if (dist < 2.0f && rng.Chance(P.block * 0.55f))
                    idleBits = rng.Chance(P.lowRead * 0.3f) ? (InputBits.Down | InputBits.Guard) : InputBits.Guard;
                Think(ref S, ref O, dist, sim, me);
                if (queue.Count > 0) return Pop();
            }
            return BattleSim.IsNeutral(S.state) ? idleBits : InputBits.None;
        }

        void PlanDefense(MoveData m, int untilActive, ref FighterState S)
        {
            if (!rng.Chance(P.block)) return;
            queue.Clear();
            bool correct = rng.Chance(P.lowRead);
            InputBits g;
            if (m.level == HitLevel.Low) g = correct ? (InputBits.Down | InputBits.Guard) : InputBits.Guard;
            else if (m.level == HitLevel.High && rng.Chance(P.duck)) g = InputBits.Down;   // 蹲下閃上段，之後確反
            else if (m.level == HitLevel.Mid && !correct && rng.Chance(0.35f)) g = InputBits.Down | InputBits.Guard;
            else g = InputBits.Guard;

            if (!m.tracking && !m.sweep && BattleSim.IsNeutral(S.state) && untilActive >= 6 && rng.Chance(P.sidestep))
            {
                Press(rng.Chance(0.5f) ? InputBits.SideUp : InputBits.SideDown);
                defendUntil = 0;
                return;
            }
            defendBits = g;
            defendUntil = t + Mathf.Max(0, untilActive) + m.active + 6;
            jgPressAt = -1;
            if ((g & InputBits.Guard) != 0 && untilActive >= 3 && rng.Chance(P.justGuard))
                jgPressAt = t + untilActive - 1 - rng.Range(0, 2);
        }

        bool jabUseless;

        void Punish(int remain, float dist, ref FighterState S)
        {
            // 依據對手剩餘收招幀與距離挑選最痛的確反
            if (dist <= 1.1f && remain >= 17) { Press(InputBits.Forward | InputBits.RK); return; }      // 浮空
            if (dist <= 1.05f && remain >= 14 && P.level >= 5) { M623(InputBits.RP); return; }        // 昇龍
            if (dist <= 1.25f && remain >= 14) { Press(InputBits.RP); return; }                        // 直拳 (連段)
            if (dist <= 1.15f && remain >= 9 && !jabUseless) { Press(InputBits.LP); return; }                         // 刺拳
            if (dist <= 2.6f && remain >= 22 && Has(AiRole.Rush)) { DoRole(AiRole.Rush); return; }     // 突進技
            if (dist <= 1.6f && remain >= 22 && Has(AiRole.Area)) { DoRole(AiRole.Area); return; }     // 怒吼
        }

        void ChooseFollowup(ref FighterState S, ref FighterState O, float dist)
        {
            bool hit = S.moveHit;
            if (S.odFrames > 0 && hit && rng.Chance(0.6f) && S.moveId != MoveId.Super) { Press(InputBits.Overdrive); return; }
            switch (S.moveId)
            {
                case MoveId.Jab:
                    if (rng.Chance(0.6f) && !jabUseless) Press(InputBits.LP); else Press(InputBits.RP);
                    break;
                case MoveId.Jab2:
                    if (hit && rng.Chance(0.45f)) Press(InputBits.RK); else Press(InputBits.RP);
                    break;
                case MoveId.Straight:
                    if (hit)
                    {
                        float r = rng.Value();
                        if (r < 0.55f) DoEnder();
                        else Press(InputBits.RK);
                    }
                    else if (rng.Chance(0.15f) && Has(AiRole.Projectile)) DoRole(AiRole.Projectile);
                    break;
                case MoveId.MidKick:
                case MoveId.FLk:
                case MoveId.DRp:
                case MoveId.BRp:
                case MoveId.DLk:
                case MoveId.DLp:
                    if (hit) DoEnder();
                    else if (rng.Chance(0.12f) && Has(AiRole.Projectile)) DoRole(AiRole.Projectile);
                    break;
            }
        }

        static int NearestItem(BattleSim sim, ref FighterState S, float maxDist)
        {
            int best = -1; float bd = maxDist;
            for (int k = 0; k < BattleSim.MaxItems; k++)
            {
                var it = sim.FloorItems[k];
                if (!it.active || it.noPickup > 0) continue;
                bool drink = Items.Get(it.type).consumable;
                if (!drink && S.weapon != ItemType.None) continue;
                if (drink && (S.meter >= FC.MaxMeter || S.odFrames > 0)) continue;
                float d = Geo.FlatDist(S.pos, it.pos) * (drink ? 0.7f : 1f);   // 能量飲料比較搶手
                if (d < bd) { bd = d; best = k; }
            }
            return best;
        }

        void WalkToItem(BattleSim sim, ref FighterState S, int k)
        {
            if (k < 0) return;
            Vector3 to = Geo.Flat(sim.FloorItems[k].pos - S.pos);
            float d = to.magnitude;
            if (d < 0.01f) return;
            float fw = Vector3.Dot(to / d, S.facing);
            if (fw > 0.35f) Press(InputBits.Forward, Mathf.Clamp(Mathf.CeilToInt(d / 0.04f), 6, 30));
            else if (fw < -0.35f) Press(InputBits.Back, Mathf.Clamp(Mathf.CeilToInt(d / 0.035f), 6, 30));
            else Press(rng.Chance(0.5f) ? InputBits.SideUp : InputBits.SideDown);
        }

        struct Opt { public float w; public int id; }
        readonly List<Opt> opts = new List<Opt>(24);
        void Add(int id, float w) { if (w > 0f) opts.Add(new Opt { id = id, w = w }); }

        void Think(ref FighterState S, ref FighterState O, float d, BattleSim sim, int me)
        {
            opts.Clear();
            float ag = P.aggression, un = P.unsafeBias;
            bool hasProj = false;
            for (int i = 0; i < BattleSim.MaxProj; i++) if (sim.Proj[i].active && sim.Proj[i].owner == me) hasProj = true;

            if (S.odFrames > 0 && d < 2.4f) Add(1, 2.5f * ag);

            // 居家道具：手上沒東西就去撿，拿著武器距離遠就丟
            int item = NearestItem(sim, ref S, 4.5f);
            if (item >= 0 && (S.weapon == ItemType.None || Items.Get(sim.FloorItems[item].type).consumable))
                Add(25, Items.Get(sim.FloorItems[item].type).consumable ? 3.0f : 2.2f);
            if (S.weapon != ItemType.None && d > 2.2f) Add(26, 1.0f);
            if (Has(AiRole.Debuff) && O.reverseFrames == 0 && O.noGuardFrames == 0 && d > 1.0f && d < 1.9f) Add(22, 1.0f);
            if (Has(AiRole.Trap) && d > 1.8f && d < 3.8f) Add(23, 0.7f);
            if (S.meter >= FC.MaxMeter && S.odFrames == 0) Add(2, S.hp < S.maxHp * 0.5f ? 3f : 1.2f);

            if (d > 3.0f)
            {
                Add(10, 3f);                       // 走近
                Add(11, 2f * ag);                  // 前衝
                if (!hasProj && Has(AiRole.Projectile)) Add(12, 1.6f);   // 拖鞋飛鏢
                Add(13, 0.25f + 0.3f * un);        // 跳入
                Add(14, 1.2f * (1f - ag));         // 等待防禦
            }
            else if (d > 1.45f)
            {
                Add(10, 2f); Add(11, 1.2f); Add(15, 1.2f * ag);
                if (Has(AiRole.Rush)) Add(16, 1.2f);
                if (Has(AiRole.Area) && d < 2.0f) Add(20, 1.0f);
                if (!hasProj && Has(AiRole.Projectile)) Add(12, 0.8f);
                Add(18, 0.6f); Add(19, 0.5f); Add(14, 0.8f * (1f - ag));
                Add(13, 0.2f * un);
            }
            else
            {
                if (!jabUseless) Add(30, 2.0f);   // 刺拳連段 (打不到矮個子時不用)
                else Add(32, 1.5f);
                Add(31, 1.2f);              // 直拳
                Add(32, 1.0f);              // 前踢
                Add(33, 1.0f * P.lowRead + 0.3f); // 下段踢
                Add(34, 0.7f);              // 蹲刺拳
                Add(35, 0.8f);              // 膝擊
                Add(36, 0.7f);              // 高踢
                Add(37, 0.3f * un + 0.15f); // 掃堂
                Add(38, 0.6f);              // 鐵肘
                Add(39, 0.25f * un + 0.1f); // 浮空 (高風險)
                Add(40, 0.3f);              // 旋風踵落
                Add(41, 0.9f * P.throwUse); // 投技
                if (Has(AiRole.Area)) Add(20, 0.9f);            // 河東獅吼
                if (Has(AiRole.Grab) && d < 1.25f) Add(21, 1.0f * P.throwUse);   // 指令投
                if (Has(AiRole.Counter)) Add(24, 0.3f);         // 架式
                Add(14, 1.0f * (1f - ag));  // 防禦
                Add(42, 0.4f);              // 後撤
                Add(19, 0.5f);              // 側移
                Add(43, 0.15f * un);        // 亂放昇龍
                Add(44, 0.35f);             // 追蹤鉤拳
                Add(18, 0.4f);              // 後退
            }

            float total = 0; foreach (var o in opts) total += o.w;
            float r = rng.Value() * total;
            int pick = opts.Count > 0 ? opts[opts.Count - 1].id : 14;
            foreach (var o in opts) { r -= o.w; if (r <= 0) { pick = o.id; break; } }

            switch (pick)
            {
                case 1: Press(InputBits.Overdrive); break;
                case 2: Press(InputBits.Overdrive); break;
                case 10: Press(InputBits.Forward, rng.Range(10, 28)); break;
                case 11: Dash(); break;
                case 12: DoRole(AiRole.Projectile); break;
                case 20: DoRole(AiRole.Area); break;
                case 21: DoRole(AiRole.Grab); break;
                case 22: DoRole(AiRole.Debuff); break;
                case 23: DoRole(AiRole.Trap); break;
                case 24: DoRole(AiRole.Counter); break;
                case 25: WalkToItem(sim, ref S, item); break;
                case 26: Press(InputBits.Throw); break;
                case 13: Press(InputBits.Up | InputBits.Forward, 3); Wait(14); Press(InputBits.RK); break;
                case 14: Press(InputBits.Guard, rng.Range(12, 30)); break;
                case 15: Dash(); Wait(2); if (rng.Chance(0.5f)) Press(InputBits.Forward | InputBits.LK); else Press(InputBits.LK); break;
                case 16: DoRole(AiRole.Rush); break;
                case 18: Press(InputBits.Back, rng.Range(10, 24)); break;
                case 19: Press(rng.Chance(0.5f) ? InputBits.SideUp : InputBits.SideDown); break;
                case 30: Press(InputBits.LP); break;
                case 31: Press(InputBits.RP); break;
                case 32: Press(InputBits.LK); break;
                case 33: Press(InputBits.Down | InputBits.LK); break;
                case 34: Press(InputBits.Down | InputBits.LP); break;
                case 35: Press(InputBits.Forward | InputBits.LK); break;
                case 36: Press(InputBits.RK); break;
                case 37: Press(InputBits.Down | InputBits.RK); break;
                case 38: Press(InputBits.Forward | InputBits.RP); break;
                case 39: Press(InputBits.Forward | InputBits.RK); break;
                case 40: Press(InputBits.Back | InputBits.RK); break;
                case 41: Press(InputBits.Throw); break;
                case 42: Press(InputBits.Back); Wait(2); Press(InputBits.Back, 3); break;
                case 43: M623(InputBits.RP); break;
                case 44: Press(InputBits.Back | InputBits.RP); break;
            }
        }
    }
}
