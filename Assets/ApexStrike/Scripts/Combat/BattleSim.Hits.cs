using UnityEngine;

namespace ApexStrike
{
    /// <summary>攻擊判定：自訂幾何 Hitbox / Hurtbox / Throwbox 檢測與傷害計算。</summary>
    public partial class BattleSim
    {
        public const int AdvKnockdown = 999;

        struct PendingHit
        {
            public bool valid, isThrow;
            public MoveData move;
            public int moveFrame;
            public Vector3 contact;
        }

        static readonly int[] ScaleTable = { 100, 100, 90, 80, 70, 62, 55, 50, 45, 40, 36, 33, 30 };
        static int Scale(int hits) => ScaleTable[Mathf.Clamp(hits, 0, ScaleTable.Length - 1)];

        public bool IsInvulnerable(int i)
        {
            ref var s = ref F[i];
            switch (s.state)
            {
                case FState.Knockdown: case FState.Wakeup: case FState.KO:
                case FState.Thrown: case FState.Intro: case FState.Victory:
                    return true;
            }
            if (s.invul > 0) return true;
            if (s.IsAttacking && s.moveInvul) return true;
            return false;
        }

        public bool IsCrouching(int i)
        {
            ref var s = ref F[i];
            if (s.state == FState.Crouch) return true;
            if ((s.state == FState.Hitstun || s.state == FState.Blockstun) && s.crouchStun) return true;
            if (s.IsAttacking && s.Move.crouchBase && s.moveFrame >= 3) return true;
            if (s.state == FState.Hop) return false;
            return false;
        }

        bool CanGuardState(int i)
        {
            ref var s = ref F[i];
            if (s.Airborne) return false;
            if (s.noGuardFrames > 0) return false;   // 告狀 Debuff：無法防禦
            switch (s.state)
            {
                case FState.Idle: case FState.Walk: case FState.Crouch: case FState.Guard: case FState.Blockstun:
                    return true;
                case FState.Sidestep: return s.stateFrame >= 10;
                case FState.Backstep: return s.stateFrame >= 12;
            }
            return false;
        }

        /// <summary>攻擊方 Hitbox 的世界座標膠囊 (僅於 Active 幀有效)。</summary>
        public Capsule HitboxWorld(int a)
        {
            ref var s = ref F[a];
            var m = s.Move;
            Vector3 A = m.hitA, B = m.hitB;
            if (m.sweep)
            {
                int f = s.moveFrame - m.startup;
                float u = Mathf.Clamp01((f + 1f) / m.active);
                A = Vector3.Lerp(m.hitA, m.hitB, Mathf.Max(0f, u - 0.45f));
                B = Vector3.Lerp(m.hitA, m.hitB, u);
            }
            // 角色體型：高度依身高縮放、Z 軸依攻擊距離縮放
            var def = s.Def;
            A = new Vector3(A.x * def.height, A.y * def.height, A.z * def.reach);
            B = new Vector3(B.x * def.height, B.y * def.height, B.z * def.reach);
            float r = m.radius * Mathf.Lerp(1f, def.height, 0.5f);
            return new Capsule(Geo.LocalToWorld(s.pos, s.facing, A), Geo.LocalToWorld(s.pos, s.facing, B), r);
        }

        void DetectHits()
        {
            if (M.phase != MatchPhase.Fight) return;
            var hits = new PendingHit[2];
            for (int a = 0; a < 2; a++)
            {
                ref var A = ref F[a];
                if (A.state != FState.AttackActive || A.moveConnected) continue;
                var m = A.Move;
                int d = 1 - a;
                if (m.isThrow)
                {
                    if (CanThrow(a)) hits[a] = new PendingHit { valid = true, isThrow = true, move = m, moveFrame = A.moveFrame };
                    continue;
                }
                if (!m.HasHitbox) continue;
                bool otgHit = m.otg && F[d].state == FState.Knockdown;    // 折疊椅可追打倒地
                if (IsInvulnerable(d) && !otgHit) continue;
                if (m.level == HitLevel.High && IsCrouching(d)) continue; // 蹲下閃避上段
                if (m.missesSmall && F[d].Def.IsSmall && !A.Def.IsSmall && !F[d].Airborne) continue;   // 個子矮：輕拳打不到
                var hb = HitboxWorld(a);
                var hurt = Skel[d].Hurt;
                for (int k = 0; k < hurt.Length; k++)
                {
                    if (Geo.Overlap(hb, hurt[k], out var c))
                    {
                        hits[a] = new PendingHit { valid = true, move = m, moveFrame = A.moveFrame, contact = c };
                        break;
                    }
                }
                if (otgHit && !hits[a].valid)
                {
                    // 倒地時身體貼地：以軀幹中心額外檢測一次
                    var body = new Capsule(Skel[d].J[(int)Jt.Pelvis], Skel[d].J[(int)Jt.Head], 0.3f);
                    if (Geo.Overlap(hb, body, out var c2)) hits[a] = new PendingHit { valid = true, move = m, moveFrame = A.moveFrame, contact = c2 };
                }
            }

            // 雙方同時投技 → 自動拆投
            if (hits[0].valid && hits[1].valid && hits[0].isThrow && hits[1].isThrow)
            {
                for (int i = 0; i < 2; i++)
                {
                    SetState(ref F[i], FState.ThrowTech); F[i].stun = 20;
                    F[i].pushRemain = 0.6f; F[i].pushDir = -F[i].facing;
                }
                Events.Add(new SimEvent(EvType.ThrowTech, 0, (Skel[0].Center + Skel[1].Center) * 0.5f));
                return;
            }

            // 同時命中 (相殺/互換) 也會兩邊各自結算
            for (int a = 0; a < 2; a++)
            {
                if (!hits[a].valid) continue;
                if (hits[a].isThrow)
                {
                    if (hits[1 - a].valid && !hits[1 - a].isThrow) continue; // 被打中的投技無效
                    StartThrow(a);
                }
                else if (hits[a].move.debuff)
                {
                    ApplyDebuff(a);
                }
                else
                {
                    ApplyHit(a, hits[a].move, hits[a].moveFrame, hits[a].contact, F[a].facing, false, F[a].odFrames > 0);
                }
            }
        }

        bool CanThrow(int a)
        {
            ref var A = ref F[a];
            int d = 1 - a;
            ref var D = ref F[d];
            if (IsInvulnerable(d) || D.throwInvul > 0 || D.Airborne || IsCrouching(d)) return false;
            switch (D.state)
            {
                case FState.Idle: case FState.Walk: case FState.Guard: case FState.Dash: case FState.Backstep:
                case FState.Sidestep: case FState.AttackStartup: case FState.AttackActive: case FState.AttackRecovery:
                case FState.Land: case FState.JumpSquat:
                    break;
                default: return false;
            }
            if (D.IsAttacking && D.Move.air) return false;
            Vector3 to = Geo.Flat(D.pos - A.pos);
            float dist = to.magnitude;
            float range = A.Move.throwRange + A.Def.throwBonus + (D.Def.width - 1f) * 0.3f;   // Throwbox：哥哥較大
            if (dist > range) return false;
            if (dist > 0.01f && Vector3.Dot(A.facing, to / dist) < 0.55f) return false; // 側移可閃投
            return true;
        }

        void StartThrow(int a)
        {
            ref var A = ref F[a];
            int d = 1 - a;
            ref var D = ref F[d];
            A.moveConnected = true;
            SetState(ref A, FState.Throwing);
            SetState(ref D, FState.Thrown);
            D.comboHits = 0; D.comboDamage = 0; D.pushRemain = 0; D.vel = Vector3.zero;
            Events.Add(new SimEvent(EvType.ThrowStart, a, (Skel[0].Center + Skel[1].Center) * 0.5f));
        }

        void RecordAdv(int a, MoveData m, int adv, bool hit)
        {
            if (a == 0) { M.lastAdv0 = adv; M.lastAdvMove0 = m.id; M.lastAdvHit0 = hit; }
            else { M.lastAdv1 = adv; M.lastAdvMove1 = m.id; M.lastAdvHit1 = hit; }
        }

        void ApplyHit(int a, MoveData m, int atkFrame, Vector3 contact, Vector3 pushDir, bool projectile, bool odAtk)
        {
            ref var A = ref F[a];
            int d = 1 - a;
            ref var D = ref F[d];
            var di = In[d].Current;
            int remaining = projectile ? 0 : m.Total - atkFrame;
            float kb = IsLightWeaponMove(m.id) ? Env.lightKnockbackPct / 100f : 1f;   // 下雨：輕型武器擊退加成

            // ---- 角色特殊防禦：反擊架式 / 假哭大法 / 超級霸體 ----
            if (D.state == FState.AttackActive && D.Move.stance > 0 && m.level != HitLevel.Throw)
            {
                if (projectile == false) A.moveConnected = true;
                if (D.Move.stance == 1)
                {
                    // 爸爸：老爸的威嚴 → 對手僵住，立刻反擊巴掌
                    Events.Add(new SimEvent(EvType.Parry, d, contact));
                    if (!projectile && Geo.FlatDist(A.pos, D.pos) < 2.2f) { SetState(ref A, FState.Dizzy); A.stun = 30; }
                    M.hitstop = Mathf.Max(M.hitstop, 10);
                    StartMove(d, MoveId.ParryCounter);
                }
                else
                {
                    // 弟弟：假哭大法 → 大哭震懾周圍
                    Events.Add(new SimEvent(EvType.FakeCry, d, Skel[d].Center));
                    D.invul = 30;
                    if (Geo.FlatDist(A.pos, D.pos) < 2.8f && !IsInvulnerable(a))
                    {
                        SetState(ref A, FState.Dizzy); A.stun = 75;
                        A.pushRemain = 1.0f; A.pushDir = D.facing;
                    }
                    SetState(ref D, FState.Idle);
                    M.hitstop = Mathf.Max(M.hitstop, 12);
                }
                return;
            }
            bool light = m.damage <= 45 && !m.isThrow && m.level != HitLevel.Unblockable && !m.pauseFx;
            if (light && (D.state == FState.AttackStartup || D.state == FState.AttackActive) && D.Def.HasArmor(D.moveId))
            {
                // 爸爸：超級霸體 → 只扣血，不進入硬直
                int ad = Mathf.Max(1, m.damage * A.damagePct / 100 * 8 / 10);
                D.hp -= ad; D.lastHurtFrame = M.frame; D.armorFlash = 8;
                if (D.hp <= 0 && !Opt.training) { SetState(ref D, FState.Juggle); D.vel = pushDir * 0.06f + Vector3.up * 0.09f; D.pos.y = 0.01f; }
                if (!projectile) { A.moveConnected = true; }
                M.hitstop = Mathf.Max(M.hitstop, 6); M.lastHitstop = 6;
                Events.Add(new SimEvent(EvType.Armor, a, contact, ad));
                WearWeapon(a, m, projectile);
                return;
            }

            // ---- 防禦判定 ----
            bool crouchG = di.Has(InputBits.Down);
            bool wantGuard = di.Has(InputBits.Guard) || (di.Has(InputBits.Back) && !di.Has(InputBits.Forward));
            bool blocked = false;
            if (CanGuardState(d) && wantGuard && m.level != HitLevel.Throw && m.level != HitLevel.Unblockable)
            {
                if (m.level == HitLevel.High) blocked = true;
                else if (m.level == HitLevel.Mid) blocked = !crouchG;      // 蹲防會被中段打中
                else if (m.level == HitLevel.Low) blocked = crouchG;       // 站防會被下段打中
            }

            if (blocked)
            {
                // 精準防禦：受擊前 1~3 幀內按下防禦鍵
                bool jg = di.Has(InputBits.Guard) && (M.frame - D.lastGuardPress) < FC.JustGuardWindow;
                int stun = projectile ? m.projBlockstun : m.onBlock + remaining;
                if (jg) stun -= 8;
                stun = Mathf.Max(1, stun);

                int chip = 0;
                if (!jg)
                {
                    int pct = m.chipPct + (odAtk ? 15 : 0);
                    chip = m.damage * pct / 100 * A.damagePct / 100;
                    chip = chip * (100 - Env.guardReducePct) / 100;   // 寒流：冷靜防禦
                }
                if (chip > 0)
                {
                    D.hp -= chip; D.lastHurtFrame = M.frame;
                    if (D.hp <= 0 && !odAtk) D.hp = 1; // 只有爆氣中的削血可以 KO
                }

                bool guardBreak = m.guardCrush && !jg;   // 折疊椅：強制破防
                if (!jg)
                {
                    D.guardGauge += m.guardDmg * (odAtk ? 25 : 10) / 10 * (100 - Env.guardReducePct) / 100;
                    D.guardRegenDelay = 90;
                    if (D.guardGauge >= FC.GuardGaugeMax) guardBreak = true;
                }
                else
                {
                    D.guardGauge = Mathf.Max(0, D.guardGauge - 150);
                    AddMeter(d, 80);
                }

                if (D.hp <= 0)
                {
                    SetState(ref D, FState.Juggle);
                    D.vel = pushDir * 0.06f + Vector3.up * 0.09f; D.pos.y = 0.01f;
                }
                else if (guardBreak)
                {
                    SetState(ref D, FState.GuardBreak);
                    D.stun = 46; D.guardGauge = 0;
                    D.pushRemain = 0.3f * kb; D.pushDir = pushDir;
                    Events.Add(new SimEvent(EvType.GuardBreak, a, Skel[d].Center));
                }
                else
                {
                    SetState(ref D, FState.Blockstun);
                    D.stun = stun; D.crouchStun = crouchG;
                    D.pushRemain = m.blockPush * kb; D.pushDir = pushDir;
                }

                int hs = jg ? m.hitstop + 5 : Mathf.Max(3, m.hitstop - 1);
                M.hitstop = Mathf.Max(M.hitstop, hs); M.lastHitstop = hs;
                AddMeter(a, m.damage * 3 / 10 + 5);
                AddMeter(d, m.damage / 5);
                if (!projectile) { A.moveConnected = true; RecordAdv(a, m, jg ? m.onBlock - 8 : m.onBlock, false); }
                Events.Add(new SimEvent(jg ? EvType.JustGuard : EvType.Block, a, contact, chip, hs, m.level));
                WearWeapon(a, m, projectile);
                return;
            }

            // ---- 遙控器暫停鍵：不造成傷害，對手被定住 (浮空、連段中、倒地則無效) ----
            if (m.pauseFx)
            {
                bool canPause = !D.Airborne && D.state != FState.Juggle && D.state != FState.Knockdown && D.state != FState.WallSplat &&
                                D.state != FState.Crumple && D.state != FState.Dizzy && D.state != FState.KO;
                if (canPause)
                {
                    SetState(ref D, FState.Dizzy); D.stun = FC.RemotePauseFrames;
                    D.comboHits = 0; D.comboDamage = 0; D.juggleCount = 0; D.wallSplatUsed = false; D.wallSplatPending = false;
                }
                M.hitstop = Mathf.Max(M.hitstop, m.hitstop); M.lastHitstop = m.hitstop;
                Events.Add(new SimEvent(EvType.RemotePause, a, contact, canPause ? FC.RemotePauseFrames : 0));
                return;
            }

            // ---- 命中 ----
            bool combo = D.state == FState.Hitstun || D.state == FState.Juggle || D.state == FState.WallSplat ||
                         D.state == FState.Crumple || D.Airborne || D.state == FState.Dizzy || D.state == FState.Knockdown;
            bool counter = !combo && (D.state == FState.AttackStartup || D.state == FState.AttackActive || D.state == FState.GuardBreak || D.state == FState.Hop);
            if (!combo) { D.comboHits = 0; D.comboDamage = 0; D.juggleCount = 0; D.wallSplatUsed = false; D.wallSplatPending = false; }
            bool wasCrouch = IsCrouching(d);
            D.comboHits++;

            float mult = Scale(D.comboHits) / 100f * (counter ? 1.2f : 1f) * (odAtk ? 1.1f : 1f) * A.damagePct / 100f;
            int dmg = Mathf.Max(1, Mathf.RoundToInt(m.damage * mult));
            D.hp -= dmg;
            D.comboDamage += dmg;
            D.lastHurtFrame = M.frame;
            D.flash = 4;
            bool ko = D.hp <= 0 && !Opt.training;

            HitEffect eff = (counter && m.hasCounterEffect) ? m.counterEffect : m.effect;
            bool airborne = D.Airborne;
            if (m.wallSplat && !D.wallSplatUsed) D.wallSplatPending = true;

            int adv;
            if (D.state == FState.WallSplat && eff == HitEffect.Normal && !ko)
            {
                D.stun = Mathf.Min(D.stun + 14, 50);
                adv = AdvKnockdown;
            }
            else if (airborne || eff == HitEffect.Launch || eff == HitEffect.Knockdown || ko)
            {
                float vy;
                if (eff == HitEffect.Launch)
                    vy = airborne ? Mathf.Max(0.07f, m.launchVy * 0.6f * Mathf.Pow(0.85f, D.juggleCount)) : m.launchVy;
                else if (airborne)
                    vy = Mathf.Max(0.04f, 0.072f * Mathf.Pow(0.85f, D.juggleCount));
                else
                    vy = m.launchVy > 0f ? m.launchVy : 0.06f;
                if (ko) vy = Mathf.Max(vy, 0.09f);
                float h = (eff == HitEffect.Launch || eff == HitEffect.Knockdown) ? (airborne ? m.launchH * 0.5f : m.launchH) : 0.008f;
                if (ko) h = Mathf.Max(h, 0.07f);
                if (D.state == FState.WallSplat) h = 0.01f;
                h *= kb;
                SetState(ref D, FState.Juggle);
                D.vel = pushDir * h + Vector3.up * vy;
                if (D.pos.y < 0.01f) D.pos.y = 0.01f;
                D.juggleCount++;
                D.pushRemain = 0;
                if (eff == HitEffect.Launch && !airborne) Events.Add(new SimEvent(EvType.Launch, a, contact));
                adv = AdvKnockdown;
            }
            else if (eff == HitEffect.Dizzy)
            {
                SetState(ref D, FState.Dizzy);
                D.stun = m.dizzyFrames + (counter ? 20 : 0);
                D.pushRemain = m.hitPush * kb; D.pushDir = pushDir;
                adv = AdvKnockdown;
                Events.Add(new SimEvent(EvType.Dizzy, a, Skel[d].J[(int)Jt.Head]));
            }
            else if (eff == HitEffect.Crumple)
            {
                SetState(ref D, FState.Crumple);
                D.stun = 70;
                D.pushRemain = m.hitPush * 0.5f * kb; D.pushDir = pushDir;
                adv = AdvKnockdown;
            }
            else
            {
                adv = counter ? m.CounterAdv : m.onHit;
                int stun = projectile ? m.projHitstun : adv + remaining;
                stun = Mathf.Max(stun, 8);
                SetState(ref D, FState.Hitstun);
                D.stun = stun;
                D.crouchStun = wasCrouch;
                D.pushRemain = m.hitPush * kb; D.pushDir = pushDir;
            }

            int hstop = m.hitstop + (counter ? 3 : 0) + (ko ? 6 : 0);
            M.hitstop = Mathf.Max(M.hitstop, hstop); M.lastHitstop = hstop;
            AddMeter(a, m.damage * 6 / 10 + 10);
            AddMeter(d, m.damage * 4 / 10);
            if (!projectile) { A.moveConnected = true; A.moveHit = true; RecordAdv(a, m, adv, true); }
            Events.Add(new SimEvent(EvType.Hit, a, contact, dmg, hstop, m.level));
            if (counter) Events.Add(new SimEvent(EvType.Counter, a, contact));
            // 被擊倒 → 武器掉落
            if (D.state == FState.Juggle) DropWeapon(d);
            WearWeapon(a, m, projectile);
        }

        // ---------------------------------------------------------------- 飛行道具
        void SpawnProjectile(int idx, MoveId hitMove, ItemType item)
        {
            ref var s = ref F[idx];
            var m = MoveList.Get(hitMove);
            float h = (m.isProjectile ? m.projHeight : MoveList.Get(MoveId.Hadoken).projHeight) * s.Def.height;
            for (int i = 0; i < MaxProj; i++)
            {
                if (Proj[i].active) continue;
                Proj[i] = new Projectile
                {
                    active = true, owner = idx,
                    pos = s.pos + s.facing * 0.55f + Vector3.up * h,
                    dir = s.facing, life = m.isProjectile ? m.projLife : 90, serial = ++M.projSerial, od = s.odFrames > 0,
                    moveId = hitMove, item = item
                };
                Events.Add(new SimEvent(EvType.ProjectileSpawn, idx, Proj[i].pos, (int)item));
                return;
            }
        }

        void UpdateProjectiles()
        {
            for (int i = 0; i < MaxProj; i++)
            {
                ref var p = ref Proj[i];
                if (!p.active) continue;
                var m = MoveList.Get(p.moveId == MoveId.None ? MoveId.Hadoken : p.moveId);
                Vector3 prev = p.pos;
                p.pos += p.dir * m.projSpeed * (p.od ? 1.25f : 1f) * (Env.projSpeedPct / 100f);   // 強風：順風投擲
                if (Env.windDrift != Vector3.zero)
                {
                    // 強風：風壓干擾 → 只取垂直於飛行方向的分量，讓道具軌跡往側邊偏
                    Vector3 lat = Env.windDrift - Vector3.Dot(Env.windDrift, p.dir) * p.dir;
                    lat.y = 0f;
                    p.pos += lat;
                }
                p.life--;
                bool outside = OutsideArena(p.pos, 0.3f);
                if (p.life <= 0 || outside) { p.active = false; continue; }

                // 相殺
                for (int j = 0; j < MaxProj; j++)
                {
                    if (j == i || !Proj[j].active || Proj[j].owner == p.owner) continue;
                    if ((Proj[j].pos - p.pos).sqrMagnitude < (m.projRadius * 2f) * (m.projRadius * 2f))
                    {
                        Events.Add(new SimEvent(EvType.ProjectileClash, p.owner, (p.pos + Proj[j].pos) * 0.5f));
                        p.active = false; Proj[j].active = false;
                        break;
                    }
                }
                if (!p.active || M.phase != MatchPhase.Fight) continue;

                int d = 1 - p.owner;
                var cap = new Capsule(prev, p.pos, m.projRadius);
                // 平底鍋：持續幀中可把飛行道具打回去
                if (F[d].state == FState.AttackActive && F[d].Move.reflect && Geo.Overlap(cap, HitboxWorld(d), out var rc))
                {
                    p.owner = d; p.dir = F[d].facing; p.life = 90; p.serial = ++M.projSerial;
                    Events.Add(new SimEvent(EvType.Reflect, d, rc));
                    continue;
                }
                if (IsInvulnerable(d)) continue;
                var hurt = Skel[d].Hurt;
                for (int k = 0; k < hurt.Length; k++)
                {
                    if (Geo.Overlap(cap, hurt[k], out var c))
                    {
                        p.active = false;
                        ApplyHit(p.owner, m, 0, c, p.dir, true, p.od);
                        Events.Add(new SimEvent(EvType.ProjectileHit, p.owner, c));
                        break;
                    }
                }
            }
        }
    }
}
