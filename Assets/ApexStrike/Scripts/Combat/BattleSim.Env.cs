using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 數位孿生：真實天氣 → 戰鬥修正 (EnvMods)。
    /// 所有修正都在固定步長中套用、雙方一致，不影響確定性，也不改血量。
    ///   高溫：能量 +25%、重攻擊收招 +15%、衝刺/後撤 總長 +15%
    ///   下雨：輕型武器擊退 +20%、地板打滑 (移動慣性、煞車滑行)
    ///   寒流：防禦減傷 +15%、普通技起手 +2F、樂高傷害 ×2
    ///   強風：飛行道具速度 +30%、受風側向偏移
    ///   舒適：移動速度 +10%
    /// </summary>
    public partial class BattleSim
    {
        /// <summary>普通技 (立姿/蹲姿/方向通常技、空中技)。</summary>
        public static bool IsNormalMove(MoveId id) =>
            (id >= MoveId.Jab && id <= MoveId.BRk) || id == MoveId.AirPunch || id == MoveId.AirKick;

        /// <summary>重攻擊 (重拳/重腳系通常技、重型武器)。</summary>
        public static bool IsHeavyMove(MoveId id)
        {
            switch (id)
            {
                case MoveId.Straight: case MoveId.HighKick: case MoveId.DRp: case MoveId.DRk:
                case MoveId.FRp: case MoveId.FRk: case MoveId.BRp: case MoveId.BRk:
                case MoveId.WBroom: case MoveId.WChair: case MoveId.WPan:
                    return true;
            }
            return false;
        }

        /// <summary>輕型武器 (拖鞋、抱枕、遙控器；含丟出去的拖鞋飛鏢)。</summary>
        public static bool IsLightWeaponMove(MoveId id) =>
            id == MoveId.WSlipper || id == MoveId.WPillow || id == MoveId.WRemote || id == MoveId.Hadoken;

        int EnvPct(int v, int pct) => pct == 100 ? v : (v * pct + 50) / 100;

        int DashEnd => EnvPct(FC.DashFrames, Env.dashRecoveryPct);
        int BackstepEnd => EnvPct(FC.BackstepFrames, Env.dashRecoveryPct);
        float MoveMul => Env.moveSpeedPct / 100f;

        /// <summary>出招時決定天氣造成的起手延遲 / 收招延長。</summary>
        void ApplyEnvToMove(ref FighterState s, MoveData m)
        {
            s.startHold = IsNormalMove(m.id) ? Env.normalStartupAdd : 0;
            s.recHold = IsHeavyMove(m.id) ? (m.recovery * (Env.heavyRecoveryPct - 100) + 50) / 100 : 0;
            if (s.recHold < 0) s.recHold = 0;
        }

        /// <summary>
        /// 地板打滑：自己移動 (走路/衝刺/攻擊前進) 時加入慣性 —— 起步稍慢、停下時會往前滑一段。
        /// 被打的擊退 (pushRemain) 不受影響，避免改變連段判定。
        /// </summary>
        void FloorSlide(int idx, Vector3 prev)
        {
            ref var s = ref F[idx];
            float k = Env.floorSlide;
            if (k <= 0f || M.phase != MatchPhase.Fight) { s.slideVel = Vector3.zero; return; }
            bool self;
            switch (s.state)
            {
                case FState.Idle: case FState.Walk: case FState.Crouch: case FState.Guard:
                case FState.Dash: case FState.Backstep: case FState.Land:
                    self = true; break;
                case FState.AttackStartup: case FState.AttackActive: case FState.AttackRecovery:
                    self = !s.Move.air; break;
                default:
                    self = false; break;
            }
            if (!self || s.pos.y > 0.001f) { s.slideVel = Vector3.zero; return; }
            Vector3 delta = Geo.Flat(s.pos - prev);
            Vector3 v = s.slideVel * k + delta * (1f - k);
            if (v.sqrMagnitude < 1e-8f) v = Vector3.zero;
            s.slideVel = v;
            s.pos = new Vector3(prev.x + v.x, s.pos.y, prev.z + v.z);
            ClampArena(ref s.pos, out _);
        }
    }
}
