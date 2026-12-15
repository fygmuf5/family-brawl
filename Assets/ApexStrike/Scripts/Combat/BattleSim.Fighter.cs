using UnityEngine;

namespace ApexStrike
{
    /// <summary>角色 FSM (確定性有限狀態機)。</summary>
    public partial class BattleSim
    {
        enum ActCtx { Neutral, Cancel, Air }

        public static void SetState(ref FighterState s, FState st)
        {
            s.state = st;
            s.stateFrame = 0;
        }

        void FaceOpp(int idx)
        {
            ref var s = ref F[idx];
            Vector3 v = Geo.Flat(F[1 - idx].pos - s.pos);
            if (v.sqrMagnitude > 1e-4f) s.facing = v.normalized;
        }

        bool Control => M.phase == MatchPhase.Fight;

        void StepFighter(int idx)
        {
            ref var s = ref F[idx];
            if (s.invul > 0) s.invul--;
            if (s.throwInvul > 0) s.throwInvul--;
            if (s.odFrames > 0)
            {
                s.odFrames--;
                s.meter = s.odFrames * FC.MaxMeter / FC.OverdriveDuration;
            }
            if (s.guardRegenDelay > 0) s.guardRegenDelay--;
            else if (s.guardGauge > 0) s.guardGauge = Mathf.Max(0, s.guardGauge - 5);
            if (s.reverseFrames > 0) s.reverseFrames--;
            if (s.noGuardFrames > 0) s.noGuardFrames--;
            if (s.legoCooldown > 0) s.legoCooldown--;
            if (s.armorFlash > 0) s.armorFlash--;
            var def = s.Def;

            s.stateFrame++;

            switch (s.state)
            {
                case FState.Intro:
                    FaceOpp(idx);
                    break;
                case FState.Idle:
                case FState.Walk:
                case FState.Crouch:
                case FState.Guard:
                    Neutral(idx);
                    break;
                case FState.Dash:
                    {
                        FaceOpp(idx);
                        int f = s.stateFrame;
                        float v = 2f * FC.DashDist * def.dashMul * MoveMul / FC.DashFrames * (1f - (f - 1f) / FC.DashFrames);
                        if (Geo.FlatDist(s.pos, F[1 - idx].pos) > MinDist * 1.025f) s.pos += s.facing * Mathf.Max(0, v);
                        if (f >= 6 && Control && TryAction(idx, ActCtx.Neutral)) return;
                        if (f >= DashEnd) ToNeutral(idx);   // 高溫：衝刺後硬直延長
                    }
                    break;
                case FState.Backstep:
                    {
                        FaceOpp(idx);
                        int f = s.stateFrame;
                        float v = 2f * FC.BackstepDist * def.dashMul * MoveMul / FC.BackstepFrames * (1f - (f - 1f) / FC.BackstepFrames);
                        s.pos -= s.facing * Mathf.Max(0, v);
                        if (f >= BackstepEnd - 2 && Control && TryAction(idx, ActCtx.Neutral)) return;
                        if (f >= BackstepEnd) ToNeutral(idx);
                    }
                    break;
                case FState.Sidestep:
                    {
                        int f = s.stateFrame;
                        if (f <= FC.SidestepFrames - 3)
                        {
                            float u0 = (f - 1f) / (FC.SidestepFrames - 3), u1 = f / (float)(FC.SidestepFrames - 3);
                            float dd = FC.SidestepDist * def.sideMul * (Ease(u1) - Ease(u0));
                            Vector3 rel = Geo.Flat(s.pos - F[1 - idx].pos);
                            float r = Mathf.Max(0.6f, rel.magnitude);
                            float ang = dd / r * Mathf.Rad2Deg * s.sideSign;
                            rel = Geo.RotateY(rel, ang);
                            Vector3 np = F[1 - idx].pos + rel; np.y = s.pos.y;
                            s.pos = np;
                        }
                        FaceOpp(idx);
                        if (f >= 9 && Control && TryAction(idx, ActCtx.Neutral)) return;
                        if (f >= FC.SidestepFrames) ToNeutral(idx);
                    }
                    break;
                case FState.JumpSquat:
                    if (s.stateFrame >= 4)
                    {
                        SetState(ref s, FState.Air);
                        s.moveId = MoveId.None;
                        s.vel = s.facing * (s.jumpDir * FC.JumpVx) + Vector3.up * FC.JumpVy;
                        Events.Add(new SimEvent(EvType.Jump, idx, s.pos));
                    }
                    break;
                case FState.Air:
                    if (AirPhysics(idx)) { SetState(ref s, FState.Land); s.stun = 4; break; }
                    if (s.stateFrame >= 4 && Control) TryAction(idx, ActCtx.Air);
                    break;
                case FState.Land:
                case FState.Hitstun:
                case FState.Blockstun:
                case FState.ThrowTech:
                case FState.GuardBreak:
                case FState.Dizzy:
                case FState.Hop:
                    if (--s.stun <= 0) ToNeutral(idx);
                    break;
                case FState.AttackStartup:
                case FState.AttackActive:
                case FState.AttackRecovery:
                    UpdateAttack(idx);
                    break;
                case FState.Juggle:
                    {
                        s.pos += s.vel;
                        s.vel.y -= FC.JuggleGravity * (1f + 0.08f * s.juggleCount);
                        s.vel.x *= 0.97f; s.vel.z *= 0.97f;
                        if (s.pos.y <= 0f && s.vel.y < 0f)
                        {
                            s.pos.y = 0f; s.vel = Vector3.zero;
                            if (s.hp <= 0) SetState(ref s, FState.KO);
                            else { SetState(ref s, FState.Knockdown); s.stun = 38; }
                            Events.Add(new SimEvent(EvType.Knockdown, idx, s.pos));
                        }
                    }
                    break;
                case FState.Knockdown:
                    if (--s.stun <= 0) { SetState(ref s, FState.Wakeup); s.stun = 20; }
                    break;
                case FState.Wakeup:
                    if (--s.stun <= 0) { s.comboHits = 0; ToNeutral(idx); }
                    break;
                case FState.WallSplat:
                    s.vel = Vector3.zero;
                    if (s.pos.y > 0f) s.pos.y = Mathf.Max(0f, s.pos.y - 0.02f);
                    if (--s.stun <= 0) { SetState(ref s, FState.Knockdown); s.stun = 30; s.pos.y = 0; }
                    break;
                case FState.Crumple:
                    if (--s.stun <= 0) { SetState(ref s, FState.Knockdown); s.stun = 34; Events.Add(new SimEvent(EvType.Knockdown, idx, s.pos)); }
                    break;
                case FState.Throwing:
                    UpdateThrow(idx);
                    break;
                case FState.Thrown:
                    if (F[1 - idx].state != FState.Throwing) ToNeutral(idx);
                    break;
                case FState.KO:
                    if (s.pos.y > 0f) { s.pos.y = Mathf.Max(0, s.pos.y + s.vel.y); s.vel.y -= FC.Gravity; }
                    break;
                case FState.Victory:
                    break;
            }
        }

        static float Ease(float u) { u = Mathf.Clamp01(u); return Mathf.Sin(u * Mathf.PI * 0.5f); }

        /// <summary>回到中立狀態，並在同一幀檢查暫存輸入 (Input Buffer)。</summary>
        void ToNeutral(int idx)
        {
            ref var s = ref F[idx];
            SetState(ref s, FState.Idle);
            s.stun = 0;
            s.moveInvul = false;
            s.wallSplatPending = false;
            Neutral(idx);
        }

        bool AirPhysics(int idx)
        {
            ref var s = ref F[idx];
            s.pos += s.vel;
            s.vel.y -= FC.Gravity;
            if (s.pos.y <= 0f && s.vel.y < 0f)
            {
                s.pos.y = 0f; s.vel = Vector3.zero;
                Events.Add(new SimEvent(EvType.Land, idx, s.pos));
                return true;
            }
            return false;
        }

        void Neutral(int idx)
        {
            ref var s = ref F[idx];
            FaceOpp(idx);
            if (!Control)
            {
                if (s.state != FState.Idle && s.state != FState.Victory) SetState(ref s, FState.Idle);
                return;
            }
            var b = In[idx];
            if (TryAction(idx, ActCtx.Neutral)) return;

            InputBits inp = b.Current;
            bool guardBtn = inp.Has(InputBits.Guard);

            // 側移 (3D Walk)：專用側移鍵
            int su = b.FindPress(InputBits.SideUp, 3), sd = b.FindPress(InputBits.SideDown, 3);
            if (su >= 0 || sd >= 0)
            {
                bool up = su >= 0 && (sd < 0 || su <= sd);
                if (su >= 0) b.Consume(InputBits.SideUp, su);
                if (sd >= 0) b.Consume(InputBits.SideDown, sd);
                StartSidestep(idx, up);
                return;
            }

            // 前衝 / 後撤
            if (Cmd.DoubleTap(b, InputBits.Forward)) { SetState(ref s, FState.Dash); Events.Add(new SimEvent(EvType.Dash, idx, s.pos)); return; }
            if (Cmd.DoubleTap(b, InputBits.Back)) { SetState(ref s, FState.Backstep); Events.Add(new SimEvent(EvType.Dash, idx, s.pos)); return; }

            if (inp.Has(InputBits.Up) && !inp.Has(InputBits.Down) && !guardBtn)
            {
                SetState(ref s, FState.JumpSquat);
                s.jumpDir = inp.Has(InputBits.Forward) ? 1 : inp.Has(InputBits.Back) ? -1 : 0;
                return;
            }
            if (inp.Has(InputBits.Down))
            {
                if (s.state != FState.Crouch) SetState(ref s, FState.Crouch);
                return;
            }
            if (guardBtn)
            {
                if (s.state != FState.Guard) SetState(ref s, FState.Guard);
                return;
            }
            if (inp.Has(InputBits.Forward) && !inp.Has(InputBits.Back))
            {
                if (s.state != FState.Walk || s.walkDir != 1) { SetState(ref s, FState.Walk); s.walkDir = 1; }
                if (Geo.FlatDist(s.pos, F[1 - idx].pos) > MinDist * 1.01f) s.pos += s.facing * FC.WalkFwd * s.Def.walkMul * MoveMul;
                return;
            }
            if (inp.Has(InputBits.Back) && !inp.Has(InputBits.Forward))
            {
                if (s.state != FState.Walk || s.walkDir != -1) { SetState(ref s, FState.Walk); s.walkDir = -1; }
                s.pos -= s.facing * FC.WalkBack * s.Def.walkMul * MoveMul;
                return;
            }
            if (s.state != FState.Idle) SetState(ref s, FState.Idle);
        }

        void StartSidestep(int idx, bool up)
        {
            ref var s = ref F[idx];
            SetState(ref s, FState.Sidestep);
            // 「上」= 遠離鏡頭 (畫面深處)。鏡頭永遠在 P1→P2 連線的固定一側。
            Vector3 d = Geo.Flat(F[1].pos - F[0].pos);
            if (d.sqrMagnitude < 1e-4f) d = Vector3.right;
            Vector3 towardCam = Vector3.Cross(Vector3.up, d.normalized);
            Vector3 want = up ? -towardCam : towardCam;
            Vector3 rel = Geo.Flat(s.pos - F[1 - idx].pos);
            Vector3 tangent = Geo.RotateY(rel, 90f);
            int sign = Vector3.Dot(tangent, want) >= 0 ? 1 : -1;
            s.sideSign = sign;
            Events.Add(new SimEvent(EvType.Sidestep, idx, s.pos));
        }

        // ---------------------------------------------------------------- 出招判斷
        bool TryAction(int idx, ActCtx ctx, MoveData cur = null)
        {
            ref var s = ref F[idx];
            var b = In[idx];
            int win = ctx == ActCtx.Cancel ? FC.CancelBuffer + M.lastHitstop : FC.BufferWindow;

            if (ctx == ActCtx.Air)
            {
                if (s.moveId != MoveId.None) return false; // 每次跳躍限一次空中技
                int ap = Mathf.Max(b.FindPress(InputBits.LP, win), b.FindPress(InputBits.RP, win));
                int ak = Mathf.Max(b.FindPress(InputBits.LK, win), b.FindPress(InputBits.RK, win));
                if (ak >= 0) { b.ConsumeAll(InputBits.Attacks); StartMove(idx, MoveId.AirKick); return true; }
                if (ap >= 0) { b.ConsumeAll(InputBits.Attacks); StartMove(idx, MoveId.AirPunch); return true; }
                return false;
            }

            // 爆氣 / 超必殺
            int odp = b.FindPress(InputBits.Overdrive, win);
            if (odp >= 0)
            {
                if (s.odFrames > 0) { b.Consume(InputBits.Overdrive, odp); StartMove(idx, MoveId.Super); return true; }
                if (s.meter >= FC.MaxMeter) { b.Consume(InputBits.Overdrive, odp); StartMove(idx, MoveId.OdBurst); return true; }
            }

            int pLP = b.FindPress(InputBits.LP, win), pRP = b.FindPress(InputBits.RP, win);
            int pLK = b.FindPress(InputBits.LK, win), pRK = b.FindPress(InputBits.RK, win);

            bool specialsOk = ctx == ActCtx.Neutral || (cur != null && (cur.specialCancel || s.odFrames > 0));
            if (specialsOk)
            {
                // 共通：沖天拳 (623)
                if (pRP >= 0 && Cmd.DP(b, pRP)) { b.Consume(InputBits.RP, pRP); StartMove(idx, MoveId.Shoryu); return true; }
                // 角色專屬必殺技
                foreach (var sp in s.Def.specials)
                {
                    int p = sp.button == InputBits.LP ? pLP : sp.button == InputBits.RP ? pRP : sp.button == InputBits.LK ? pLK : pRK;
                    if (p < 0) continue;
                    bool ok = sp.motion == Motion.QCF ? Cmd.QCF(b, p) : sp.motion == Motion.QCB ? Cmd.QCB(b, p) : Cmd.DP(b, p);
                    if (!ok) continue;
                    if (MoveList.Get(sp.move).isProjectile && HasProjectile(idx)) continue;
                    if (sp.move == MoveId.LegoToss && CountTraps(idx) >= 2) continue;
                    b.Consume(sp.button, p);
                    StartMove(idx, sp.move);
                    return true;
                }
            }

            if (ctx == ActCtx.Cancel)
            {
                if (cur == null) return false;
                foreach (var c in cur.cancels)
                {
                    if (c.hitOnly && !s.moveHit) continue;
                    int p = b.FindPress(c.button, win);
                    if (p >= 0) { b.Consume(c.button, p); StartMove(idx, c.to); return true; }
                }
                return false;
            }

            // 持有道具：投技鍵 = 把道具丟出去
            int pTh = b.FindPress(InputBits.Throw, win);
            if (pTh >= 0 && s.weapon != ItemType.None)
            {
                b.Consume(InputBits.Throw, pTh);
                StartMove(idx, MoveId.ItemToss);
                return true;
            }

            // 投技
            if (pTh >= 0 || (pLP >= 0 && pLK >= 0 && Mathf.Abs(pLP - pLK) <= 2))
            {
                if (pTh >= 0) b.Consume(InputBits.Throw, pTh);
                if (pLP >= 0) b.Consume(InputBits.LP, pLP);
                if (pLK >= 0) b.Consume(InputBits.LK, pLK);
                StartMove(idx, MoveId.Throw);
                return true;
            }

            // 通常技 (依按壓當下的方向)
            int best = -1; InputBits btn = InputBits.None;
            void Pick(int p, InputBits bb) { if (p >= 0 && (best < 0 || p < best)) { best = p; btn = bb; } }
            Pick(pLP, InputBits.LP); Pick(pRP, InputBits.RP); Pick(pLK, InputBits.LK); Pick(pRK, InputBits.RK);
            if (best < 0) return false;
            int dir = InputUtil.Numpad(b.Get(best));
            bool down = dir <= 3, fwd = dir == 6 || dir == 9, back = dir == 4 || dir == 7;
            MoveId id = MoveId.None;
            if (s.weapon != ItemType.None && (btn == InputBits.LP || btn == InputBits.RP))
            {
                // Equipped 子狀態：拳鍵改為武器攻擊 (覆寫 Hitbox、幀數)
                b.Consume(btn, best);
                var atk = Items.Get(s.weapon).attack;
                if (btn == InputBits.RP && s.weapon == ItemType.Remote) atk = MoveId.RemotePause;   // 遙控器重拳 = 暫停鍵
                StartMove(idx, atk);
                return true;
            }
            switch (btn)
            {
                case InputBits.LP: id = down ? MoveId.DLp : MoveId.Jab; break;
                case InputBits.RP: id = down ? MoveId.DRp : fwd ? MoveId.FRp : back ? MoveId.BRp : MoveId.Straight; break;
                case InputBits.LK: id = down ? MoveId.DLk : fwd ? MoveId.FLk : MoveId.MidKick; break;
                case InputBits.RK: id = down ? MoveId.DRk : fwd ? MoveId.FRk : back ? MoveId.BRk : MoveId.HighKick; break;
            }
            b.Consume(btn, best);
            StartMove(idx, id);
            return true;
        }

        bool HasProjectile(int idx)
        {
            for (int i = 0; i < MaxProj; i++) if (Proj[i].active && Proj[i].owner == idx) return true;
            return false;
        }

        void StartMove(int idx, MoveId id)
        {
            ref var s = ref F[idx];
            var m = MoveList.Get(id);
            if (!m.air) FaceOpp(idx);
            SetState(ref s, FState.AttackStartup);
            s.moveId = id;
            s.moveFrame = 0;
            s.moveConnected = false;
            s.moveHit = false;
            s.attackSerial++;
            ApplyEnvToMove(ref s, m);
            if (!m.air) s.vel = Vector3.zero;
            if (m.requiresOD)
            {
                s.odFrames = 0; s.meter = 0;
                M.hitstop = 30; M.flashOwner = idx; M.flashFrames = 30;
                Events.Add(new SimEvent(EvType.SuperFlash, idx, Skel[idx].Center));
            }
            UpdateAttack(idx);
        }

        void UpdateAttack(int idx)
        {
            ref var s = ref F[idx];
            var m = s.Move;
            s.moveFrame++;
            int f = s.moveFrame;

            // 天氣：寒流 → 普通技停在第 1 幀 (起手變慢)；高溫 → 重攻擊停在最後一幀前 (收招變長)
            if (f == 2 && s.startHold > 0)
            {
                s.startHold--; s.moveFrame = 1;
                if (m.tracking) FaceOpp(idx);
                if (m.air && AirPhysics(idx)) { SetState(ref s, FState.Land); s.stun = 7; }
                return;
            }
            if (f >= m.Total && s.recHold > 0 && !m.air)
            {
                s.recHold--; s.moveFrame = m.Total - 1;
                s.state = FState.AttackRecovery;
                return;
            }

            FState ph = f < m.startup ? FState.AttackStartup : f <= m.ActiveEnd ? FState.AttackActive : FState.AttackRecovery;
            s.state = ph;

            if (m.tracking && f < m.startup) FaceOpp(idx);
            s.moveInvul = m.invulFrom > 0 && f >= m.invulFrom && f <= m.invulTo;

            if (m.advance > 0f && f <= m.ActiveEnd)
            {
                float u0 = (f - 1f) / m.ActiveEnd, u1 = f / (float)m.ActiveEnd;
                float step = m.advance * (Ease(u1) - Ease(u0));
                float dist = Geo.FlatDist(s.pos, F[1 - idx].pos);
                if (dist > MinDist * 1.025f) s.pos += s.facing * Mathf.Min(step, dist - MinDist);
            }

            if (m.air)
            {
                if (AirPhysics(idx)) { SetState(ref s, FState.Land); s.stun = 7; return; }
            }

            if (f == m.startup)
            {
                if (m.isProjectile) { SpawnProjectile(idx, m.id, m.projItem); if (m.pauseFx) SpendRemote(idx); }
                else if (m.id == MoveId.OdBurst) DoBurst(idx);
                else if (m.id == MoveId.ItemToss) TossWeapon(idx);
                else if (m.trapToss) SpawnTrap(idx, s.pos + s.facing * 1.9f, idx);
                else if (m.roarFx) Events.Add(new SimEvent(EvType.Roar, idx, Skel[idx].J[(int)Jt.Head], (int)m.id));
                else if (m.stance == 0) Events.Add(new SimEvent(EvType.Whiff, idx, Skel[idx].Center, (int)m.id, m.hitstop));
            }

            // 投技輸入升級：刺拳/前踢 發生前 2 幀內補按另一鍵 → 投技
            if (f <= 2 && (m.id == MoveId.Jab || m.id == MoveId.MidKick) && Control)
            {
                var other = m.id == MoveId.Jab ? InputBits.LK : InputBits.LP;
                int p = In[idx].FindPress(other, 3);
                if (p >= 0) { In[idx].Consume(other, p); s.attackSerial--; StartMove(idx, MoveId.Throw); return; }
            }

            // 取消窗口 (Cancel Window)：命中/被防後，在持續幀 ~ 收招前 14 幀內可接下一招
            if (s.moveConnected && f <= m.ActiveEnd + 14 && Control && !m.isThrow)
            {
                if (TryAction(idx, ActCtx.Cancel, m)) return;
            }

            if (f >= m.Total)
            {
                if (m.air) { SetState(ref s, FState.Air); return; }
                ToNeutral(idx);
            }
        }

        void DoBurst(int idx)
        {
            ref var s = ref F[idx];
            ref var o = ref F[1 - idx];
            s.odFrames = FC.OverdriveDuration;
            s.meter = FC.MaxMeter;
            Events.Add(new SimEvent(EvType.OdBurst, idx, Skel[idx].Center));
            M.hitstop = 10;
            float d = Geo.FlatDist(s.pos, o.pos);
            if (d < 2.3f && !IsInvulnerable(1 - idx) && o.state != FState.Thrown)
            {
                if (o.Airborne)
                {
                    SetState(ref o, FState.Juggle);
                    o.vel = s.facing * 0.1f + Vector3.up * 0.06f;
                }
                else
                {
                    SetState(ref o, FState.Blockstun);
                    o.stun = 22; o.crouchStun = false;
                    o.pushRemain = 1.7f; o.pushDir = s.facing;
                }
            }
        }

        void UpdateThrow(int idx)
        {
            ref var s = ref F[idx];
            ref var d = ref F[1 - idx];
            int f = s.stateFrame;
            if (d.state != FState.Thrown)
            {
                if (f > 44) ToNeutral(idx);
                return;
            }
            d.stateFrame = f;
            // 拆投：被投方在 14 幀內按下投技 (或 LP+LK)
            var db = In[1 - idx];
            bool techable = !MoveList.Get(s.moveId).noTech;
            if (f <= 14 && Control && techable)
            {
                bool tech = db.FindPress(InputBits.Throw, 4) >= 0 ||
                            (db.FindPress(InputBits.LP, 4) >= 0 && db.FindPress(InputBits.LK, 4) >= 0);
                if (tech)
                {
                    db.ConsumeAll(InputBits.Throw | InputBits.LP | InputBits.LK);
                    SetState(ref s, FState.ThrowTech); s.stun = 20;
                    SetState(ref d, FState.ThrowTech); d.stun = 20;
                    s.pushRemain = 0.6f; s.pushDir = -s.facing;
                    d.pushRemain = 0.6f; d.pushDir = s.facing;
                    d.throwInvul = 10;
                    Events.Add(new SimEvent(EvType.ThrowTech, 1 - idx, (Skel[0].Center + Skel[1].Center) * 0.5f));
                    return;
                }
            }
            Vector3 hold = s.pos + s.facing * 0.68f;
            hold.y = 0;
            d.pos = hold;
            d.facing = -s.facing;
            if (f == 30)
            {
                var tm = MoveList.Get(s.moveId);
                int dmg = (tm.isThrow ? tm.damage : MoveList.Get(MoveId.Throw).damage) * s.damagePct / 100;
                DropWeapon(1 - idx);
                d.hp -= dmg;
                d.comboHits = 1; d.comboDamage = dmg; d.lastHurtFrame = M.frame;
                SetState(ref d, FState.Juggle);
                d.vel = s.facing * 0.035f + Vector3.up * 0.05f;
                d.pos.y = 0.05f;
                M.hitstop = 8; M.lastHitstop = 8;
                d.flash = 4;
                AddMeter(idx, 120); AddMeter(1 - idx, 60);
                Events.Add(new SimEvent(EvType.ThrowHit, idx, d.pos + Vector3.up * 0.5f, dmg, 8));
            }
            if (f >= 44) ToNeutral(idx);
        }

        void AddMeter(int idx, int amt)
        {
            ref var s = ref F[idx];
            if (s.odFrames > 0) return;
            if (amt > 0) amt = EnvPct(amt, Env.meterPct);   // 高溫：怒氣加速
            s.meter = Mathf.Clamp(s.meter + amt, 0, FC.MaxMeter);
        }
    }
}
