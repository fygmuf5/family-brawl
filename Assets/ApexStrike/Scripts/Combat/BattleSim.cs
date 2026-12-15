using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 對戰模擬核心。以固定 60 FPS 步進 (Tick)，不讀取 Time.deltaTime，
    /// 給定相同輸入即產生相同結果 (確定性)。表現層只讀取狀態與事件。
    /// </summary>
    public partial class BattleSim
    {
        public const int MaxProj = 4;
        public const int MaxItems = 6;
        public const int MaxTraps = 6;
        public const int MaxProps = 8;

        public FighterState[] F = new FighterState[2];
        public InputBuffer[] In = { new InputBuffer(), new InputBuffer() };
        public Projectile[] Proj = new Projectile[MaxProj];
        public MatchState M;
        public readonly Skeleton[] Skel = { new Skeleton(), new Skeleton() };
        public readonly List<SimEvent> Events = new List<SimEvent>(32);
        public SimOptions Opt = new SimOptions();
        public int[] DamagePct = { 100, 100 };
        /// <summary>數位孿生：真實天氣造成的場地修正 (雙方共用；由 DigitalTwinEnvController 設定)。</summary>
        public EnvMods Env = EnvMods.Neutral;

        // 家庭大亂鬥
        public CharId[] Chars = { CharId.Mom, CharId.Dad };
        public StageId Stage = StageId.LivingRoom;
        public uint Seed = 20261201;
        public ItemState[] FloorItems = new ItemState[MaxItems];
        public TrapState[] Traps = new TrapState[MaxTraps];
        public bool[] PropBroken = new bool[MaxProps];
        public StageDef StageData => Stages.Get(M.stage);
        public float PushR(int i) => Roster.Get(F[i].charId).PushRadius;
        public float MinDist => PushR(0) + PushR(1);

        bool victorySet;

        // ---------------------------------------------------------------- 回合流程
        public void NewMatch()
        {
            M = default;
            M.matchWinner = -1;
            M.stage = Stage;
            M.rng = new DetRandom(Seed ^ ((uint)Stage * 2654435761u) ^ ((uint)Chars[0] << 8) ^ ((uint)Chars[1] << 16));
            for (int i = 0; i < 2; i++) { F[i] = default; F[i].meter = 0; }
            // 幀號歸零時輸入緩衝也要清空，否則上一場「已消耗」的幀號會擋掉新對戰所有按鍵 (只剩移動有效)
            In[0].Clear(); In[1].Clear();
            StartRound();
        }

        public void StartRound()
        {
            M.round++;
            M.phase = Opt.training ? MatchPhase.Fight : MatchPhase.RoundIntro;
            M.phaseFrame = 0;
            M.timer = FC.RoundTimeFrames;
            M.hitstop = 0; M.flashFrames = 0;
            M.winner = -1; M.timeUp = false; M.perfect = false; M.slowmo = 0;
            victorySet = false;
            for (int i = 0; i < MaxProj; i++) Proj[i].active = false;
            for (int i = 0; i < MaxItems; i++) FloorItems[i].active = false;
            for (int i = 0; i < MaxTraps; i++) Traps[i].active = false;
            for (int i = 0; i < MaxProps; i++) PropBroken[i] = false;
            M.itemTimer = 0; M.hazardTimer = 0; M.drinkTimer = 0; M.drinkCount = 0;
            for (int i = 0; i < 2; i++)
            {
                int wins = F[i].roundWins, meter = F[i].meter;
                F[i] = default;
                F[i].roundWins = wins;
                F[i].meter = meter;
                var def = Roster.Get(Chars[i]);
                F[i].charId = Chars[i];
                F[i].maxHp = def.maxHp;
                F[i].hp = def.maxHp;
                F[i].damagePct = DamagePct[i] * def.damagePct / 100;
                F[i].pos = new Vector3(i == 0 ? -FC.StartDistance * 0.5f : FC.StartDistance * 0.5f, 0, 0);
                F[i].facing = i == 0 ? Vector3.right : Vector3.left;
                F[i].state = Opt.training ? FState.Idle : FState.Intro;
                F[i].lastGuardPress = -9999;
                F[i].lastHurtFrame = -9999;
                F[i].sideSign = 1;
                In[i].ConsumeAll((InputBits)0xFFFF);
            }
            BuildSkeletons();
            Events.Add(new SimEvent(EvType.RoundStart, -1, Vector3.zero, M.round));
        }

        // ---------------------------------------------------------------- 主迴圈
        public void Tick(InputBits i0, InputBits i1)
        {
            Events.Clear();
            M.frame++;
            // 告狀 Debuff：方向反轉 (在輸入進入緩衝前處理，確保指令解析也一起反轉)
            if (F[0].reverseFrames > 0) i0 = SwapDir(i0);
            if (F[1].reverseFrames > 0) i1 = SwapDir(i1);
            In[0].Push(i0, M.frame);
            In[1].Push(i1, M.frame);
            for (int i = 0; i < 2; i++)
            {
                if (In[i].PressedAt(0, InputBits.Guard)) F[i].lastGuardPress = M.frame;
                if (F[i].flash > 0) F[i].flash--;
            }
            if (M.flashFrames > 0) M.flashFrames--;

            // 頓幀 (Hitstop)：雙方凍結，但輸入照常紀錄 → 可在頓幀中輸入下一招
            if (M.hitstop > 0) { M.hitstop--; return; }

            M.phaseFrame++;
            if (M.phase == MatchPhase.RoundIntro)
            {
                if (M.phaseFrame == FC.IntroFrames - 40) Events.Add(new SimEvent(EvType.Fight, -1, Vector3.zero));
                if (M.phaseFrame >= FC.IntroFrames)
                {
                    M.phase = MatchPhase.Fight; M.phaseFrame = 0;
                    for (int i = 0; i < 2; i++) SetState(ref F[i], FState.Idle);
                }
            }

            Vector3 p0 = F[0].pos, p1 = F[1].pos;
            StepFighter(0);
            StepFighter(1);
            FloorSlide(0, p0);
            FloorSlide(1, p1);
            ResolvePositions();
            BuildSkeletons();
            UpdateProjectiles();
            DetectHits();
            UpdateFamily();
            BuildSkeletons();
            TrainingRefill();
            RoundLogic();
        }

        static InputBits SwapDir(InputBits b)
        {
            bool f = b.Has(InputBits.Forward), k = b.Has(InputBits.Back);
            b &= ~(InputBits.Forward | InputBits.Back);
            if (f) b |= InputBits.Back;
            if (k) b |= InputBits.Forward;
            return b;
        }

        public void BuildSkeletons()
        {
            for (int i = 0; i < 2; i++)
            {
                F[i].guarding = ComputeGuardVisual(i);
                Skel[i].Build(F[i]);
            }
        }

        bool ComputeGuardVisual(int i)
        {
            var b = In[i].Current;
            if (M.phase != MatchPhase.Fight) return false;
            return b.Has(InputBits.Guard) || (b.Has(InputBits.Back) && !b.Has(InputBits.Forward));
        }

        void TrainingRefill()
        {
            if (!Opt.training) return;
            for (int i = 0; i < 2; i++)
            {
                ref var s = ref F[i];
                if (s.hp < 1) s.hp = 1;
                bool hurt = s.state == FState.Hitstun || s.state == FState.Juggle || s.state == FState.Knockdown ||
                            s.state == FState.WallSplat || s.state == FState.Crumple || s.state == FState.Thrown;
                if (!hurt && M.frame - s.lastHurtFrame > 70) s.hp = s.maxHp;
                if (Opt.infiniteMeter && s.odFrames == 0 && !s.IsAttacking) s.meter = FC.MaxMeter;
                if (s.state == FState.KO) { SetState(ref s, FState.Wakeup); s.stun = 20; }
            }
        }

        void RoundLogic()
        {
            if (Opt.training) return;
            if (M.phase == MatchPhase.Fight)
            {
                M.timer--;
                bool ko0 = F[0].hp <= 0, ko1 = F[1].hp <= 0;
                if (ko0 || ko1)
                {
                    M.phase = MatchPhase.RoundOver; M.phaseFrame = 0;
                    M.winner = (ko0 && ko1) ? -1 : ko0 ? 1 : 0;
                    M.slowmo = 80;
                    M.perfect = M.winner >= 0 && F[M.winner].hp >= F[M.winner].maxHp;
                    Events.Add(new SimEvent(EvType.KO, M.winner, Skel[ko0 ? 0 : 1].Center));
                    if (M.perfect) Events.Add(new SimEvent(EvType.Perfect, M.winner, Vector3.zero));
                }
                else if (M.timer <= 0)
                {
                    M.timer = 0;
                    M.phase = MatchPhase.RoundOver; M.phaseFrame = 0; M.timeUp = true;
                    M.winner = F[0].hp == F[1].hp ? -1 : (F[0].hp > F[1].hp ? 0 : 1);
                    Events.Add(new SimEvent(EvType.TimeUp, M.winner, Vector3.zero));
                }
            }
            else if (M.phase == MatchPhase.RoundOver)
            {
                if (!victorySet && M.phaseFrame >= 80 && M.winner >= 0)
                {
                    ref var w = ref F[M.winner];
                    if (IsNeutral(w.state)) { SetState(ref w, FState.Victory); victorySet = true; }
                }
                if (M.phaseFrame >= 220)
                {
                    if (M.winner >= 0) F[M.winner].roundWins++;
                    if (F[0].roundWins >= FC.RoundsToWin || F[1].roundWins >= FC.RoundsToWin)
                    {
                        M.phase = MatchPhase.MatchOver; M.phaseFrame = 0;
                        M.matchWinner = F[0].roundWins >= FC.RoundsToWin ? 0 : 1;
                    }
                    else StartRound();
                }
            }
        }

        public static bool IsNeutral(FState s) => s == FState.Idle || s == FState.Walk || s == FState.Crouch || s == FState.Guard;

        // ---------------------------------------------------------------- 位置/推擠/牆壁
        static readonly Vector3[] WallN = { Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
        static readonly float[] WallD = { FC.ArenaApothem, FC.ArenaApothem, FC.ArenaHalfZ, FC.ArenaHalfZ };

        /// <summary>長方形房間的牆壁限制。回傳是否碰到牆，並給出牆面法線。</summary>
        public static bool ClampArena(ref Vector3 p, out Vector3 normal)
        {
            bool hit = false; normal = Vector3.zero;
            for (int k = 0; k < WallN.Length; k++)
            {
                float lim = WallD[k] - FC.BodyRadius;
                float ex = p.x * WallN[k].x + p.z * WallN[k].z - lim;
                if (ex > -0.002f)
                {
                    if (ex > 0f) p -= WallN[k] * ex;
                    hit = true; normal = WallN[k];
                }
            }
            return hit;
        }

        public static bool NearWall(Vector3 p, float margin)
        {
            for (int k = 0; k < WallN.Length; k++)
                if (p.x * WallN[k].x + p.z * WallN[k].z > WallD[k] - FC.BodyRadius - margin) return true;
            return false;
        }

        public static bool OutsideArena(Vector3 p, float extra)
        {
            return Mathf.Abs(p.x) > FC.ArenaApothem + extra || Mathf.Abs(p.z) > FC.ArenaHalfZ + extra;
        }

        void ResolvePositions()
        {
            // 1) 擊退 (Pushback)。若被擊方已在牆邊，剩餘擊退量轉移給攻擊方 (牆角判定)
            for (int i = 0; i < 2; i++)
            {
                ref var s = ref F[i];
                if (s.pushRemain <= 0.0005f) { s.pushRemain = 0f; continue; }
                if (s.state == FState.Thrown || s.state == FState.WallSplat) { s.pushRemain = 0; continue; }
                float step = Mathf.Max(0.012f, s.pushRemain * 0.28f);
                if (step > s.pushRemain) step = s.pushRemain;
                s.pushRemain -= step;
                Vector3 before = s.pos;
                s.pos += s.pushDir * step;
                bool wall = ClampArena(ref s.pos, out _);
                float moved = Vector3.Dot(s.pos - before, s.pushDir);
                float deficit = step - moved;
                if (wall && deficit > 0.002f)
                {
                    ref var o = ref F[1 - i];
                    if (!o.Airborne && o.state != FState.Thrown) { o.pos -= s.pushDir * deficit; ClampArena(ref o.pos, out _); }
                }
            }

            // 2) 牆壁 + 撞牆 (Wall Splat)
            for (int i = 0; i < 2; i++)
            {
                ref var s = ref F[i];
                if (s.state == FState.Thrown) continue;
                bool wall = ClampArena(ref s.pos, out Vector3 n);
                if (wall && s.wallSplatPending && !s.wallSplatUsed &&
                    (s.state == FState.Juggle || s.state == FState.Hitstun) && s.hp > 0)
                {
                    s.wallSplatPending = false; s.wallSplatUsed = true;
                    SetState(ref s, FState.WallSplat);
                    s.stun = 50; s.vel = Vector3.zero; s.pushRemain = 0;
                    s.pos.y = Mathf.Clamp(s.pos.y, 0f, 0.5f);
                    s.facing = -n;
                    Events.Add(new SimEvent(EvType.WallSplat, 1 - i, s.pos + Vector3.up + n * 0.3f));
                }
            }

            // 3) Pushbox：防止角色重疊
            for (int iter = 0; iter < 2; iter++)
            {
                ref var a = ref F[0];
                ref var b = ref F[1];
                if (a.state == FState.Thrown || b.state == FState.Thrown) break;
                if (Mathf.Abs(a.pos.y - b.pos.y) > 1.1f) break;
                Vector3 d = Geo.Flat(b.pos - a.pos);
                float dist = d.magnitude;
                float min = MinDist;
                if (dist >= min) break;
                Vector3 dir = dist > 1e-4f ? d / dist : a.facing;
                float over = min - dist;
                bool aWall = NearWall(a.pos, 0.01f), bWall = NearWall(b.pos, 0.01f);
                float wa = aWall && !bWall ? 0f : bWall && !aWall ? 1f : 0.5f;
                a.pos -= dir * over * wa;
                b.pos += dir * over * (1f - wa);
                ClampArena(ref a.pos, out _);
                ClampArena(ref b.pos, out _);
            }
        }

        // ---------------------------------------------------------------- 存檔/讀檔 (Rollback 預備)
        public SimSnapshot Save(SimSnapshot into = null)
        {
            var s = into ?? new SimSnapshot();
            s.f0 = F[0]; s.f1 = F[1];
            System.Array.Copy(Proj, s.proj, MaxProj);
            System.Array.Copy(FloorItems, s.items, MaxItems);
            System.Array.Copy(Traps, s.traps, MaxTraps);
            System.Array.Copy(PropBroken, s.props, MaxProps);
            s.match = M;
            s.in0.CopyFrom(In[0]); s.in1.CopyFrom(In[1]);
            return s;
        }

        public void Load(SimSnapshot s)
        {
            F[0] = s.f0; F[1] = s.f1;
            System.Array.Copy(s.proj, Proj, MaxProj);
            System.Array.Copy(s.items, FloorItems, MaxItems);
            System.Array.Copy(s.traps, Traps, MaxTraps);
            System.Array.Copy(s.props, PropBroken, MaxProps);
            M = s.match;
            In[0].CopyFrom(s.in0); In[1].CopyFrom(s.in1);
            BuildSkeletons();
        }
    }
}
