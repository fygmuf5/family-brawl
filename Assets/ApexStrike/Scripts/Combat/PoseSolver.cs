using UnityEngine;

namespace ApexStrike
{
    public enum Jt { Head, Chest, Pelvis, ShL, ShR, ElL, ElR, HaL, HaR, HipL, HipR, KnL, KnR, FtL, FtR, Count }

    /// <summary>
    /// 程式化骨架：由模擬狀態 (確定性) 計算出各關節位置。
    /// Hurtbox 直接綁定於這些「骨骼」上 (頭、軀幹、四肢膠囊)，表現層也使用同一份骨架，
    /// 因此畫面看到的身體位置 = 實際受擊判定位置。
    /// </summary>
    public class Skeleton
    {
        public readonly Vector3[] J = new Vector3[(int)Jt.Count];
        public readonly Capsule[] Hurt = new Capsule[10];
        public Vector3 root;
        readonly Vector3[] local = new Vector3[(int)Jt.Count];

        public const float UpperArm = 0.29f, ForeArm = 0.29f, Thigh = 0.44f, Shin = 0.44f;

        public Vector3 Center => (J[(int)Jt.Chest] + J[(int)Jt.Pelvis]) * 0.5f;

        public float tiltDeg;
        public float scale = 1f;

        public void Build(in FighterState s)
        {
            PoseSolver.Solve(s, local, out float tilt, out Vector3 pivot, out float lift);
            Vector3 f = s.facing.sqrMagnitude > 0.0001f ? s.facing : Vector3.forward;
            Vector3 right = Geo.Right(f);
            tiltDeg = tilt;
            root = s.pos;
            // 角色體型縮放 (弟弟矮小 → Hurtbox 整體變低，天然閃過部分上段)
            var def = Roster.Get(s.charId);
            float h = def.height, w = def.width;
            scale = h;
            pivot *= h; lift *= h;
            float c = Mathf.Cos(tilt * Mathf.Deg2Rad), sn = Mathf.Sin(tilt * Mathf.Deg2Rad);
            for (int i = 0; i < local.Length; i++)
            {
                local[i] = new Vector3(local[i].x * w, local[i].y * h, local[i].z * h);
                // 繞區域 X 軸傾倒 (純 C# 數學，確保確定性)
                Vector3 q = local[i] - pivot;
                Vector3 p = pivot + new Vector3(q.x, q.y * c - q.z * sn, q.y * sn + q.z * c);
                p.y += lift;
                J[i] = s.pos + right * p.x + Vector3.up * p.y + f * p.z;
            }
            int k = 0;
            // 浮空中的受擊框稍微放大，讓浮空追擊 (Juggle) 更穩定
            float jr = (s.state == FState.Juggle && s.pos.y > 0.05f ? 1.6f : 1f) * Mathf.Lerp(h, w, 0.4f);
            Hurt[k++] = new Capsule(J[(int)Jt.Head], J[(int)Jt.Head], 0.15f * jr);
            Hurt[k++] = new Capsule(J[(int)Jt.Chest], J[(int)Jt.Pelvis], 0.22f * jr);
            Hurt[k++] = new Capsule(J[(int)Jt.ShL], J[(int)Jt.ElL], 0.075f);
            Hurt[k++] = new Capsule(J[(int)Jt.ShR], J[(int)Jt.ElR], 0.075f);
            Hurt[k++] = new Capsule(J[(int)Jt.ElL], J[(int)Jt.HaL], 0.065f);
            Hurt[k++] = new Capsule(J[(int)Jt.ElR], J[(int)Jt.HaR], 0.065f);
            Hurt[k++] = new Capsule(J[(int)Jt.HipL], J[(int)Jt.KnL], 0.1f);
            Hurt[k++] = new Capsule(J[(int)Jt.HipR], J[(int)Jt.KnR], 0.1f);
            Hurt[k++] = new Capsule(J[(int)Jt.KnL], J[(int)Jt.FtL], 0.085f);
            Hurt[k++] = new Capsule(J[(int)Jt.KnR], J[(int)Jt.FtR], 0.085f);
        }
    }

    public static class PoseSolver
    {
        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);

        static void Stance(Vector3[] p, float t)
        {
            float bob = Mathf.Sin(t * 0.1f) * 0.012f;
            p[(int)Jt.Pelvis] = V(0, 0.92f + bob, 0);
            p[(int)Jt.Chest] = V(0, 1.32f + bob, 0.03f);
            p[(int)Jt.Head] = V(0, 1.6f + bob, 0.06f);
            p[(int)Jt.HaL] = V(-0.1f, 1.45f + bob, 0.34f);
            p[(int)Jt.HaR] = V(0.12f, 1.38f + bob, 0.2f);
            p[(int)Jt.FtL] = V(-0.13f, 0.06f, 0.18f);
            p[(int)Jt.FtR] = V(0.15f, 0.06f, -0.2f);
        }

        static void Crouch(Vector3[] p, float t)
        {
            float bob = Mathf.Sin(t * 0.1f) * 0.008f;
            p[(int)Jt.Pelvis] = V(0, 0.52f + bob, -0.08f);
            p[(int)Jt.Chest] = V(0, 0.86f + bob, 0.1f);
            p[(int)Jt.Head] = V(0, 1.08f + bob, 0.18f);
            p[(int)Jt.HaL] = V(-0.12f, 1.0f, 0.4f);
            p[(int)Jt.HaR] = V(0.13f, 0.95f, 0.3f);
            p[(int)Jt.FtL] = V(-0.2f, 0.06f, 0.26f);
            p[(int)Jt.FtR] = V(0.2f, 0.06f, -0.26f);
        }

        static void Blend(Vector3[] p, Vector3[] q, float t)
        {
            for (int i = 0; i < p.Length; i++) p[i] = Vector3.Lerp(p[i], q[i], t);
        }

        static readonly Vector3[] tmp = new Vector3[(int)Jt.Count];

        static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        public static void Solve(in FighterState s, Vector3[] p, out float tilt, out Vector3 pivot, out float lift)
        {
            tilt = 0f;
            pivot = V(0, 0.92f, 0);
            lift = 0f;
            float t = s.stateFrame;
            bool guard = s.guarding;

            switch (s.state)
            {
                case FState.Crouch:
                    Stance(p, t);
                    Crouch(tmp, t); Blend(p, tmp, Smooth(s.stateFrame / 4f));
                    if (guard) { p[(int)Jt.HaL] = V(-0.1f, 1.08f, 0.3f); p[(int)Jt.HaR] = V(0.1f, 1.05f, 0.28f); }
                    break;
                case FState.Guard:
                    Stance(p, t);
                    p[(int)Jt.HaL] = V(-0.1f, 1.56f, 0.24f); p[(int)Jt.HaR] = V(0.1f, 1.54f, 0.2f);
                    p[(int)Jt.Chest].z = 0f; p[(int)Jt.Head].z = 0.02f;
                    break;
                case FState.Walk:
                    {
                        Stance(p, t);
                        float ph = t * 0.28f;
                        float sw = Mathf.Sin(ph) * 0.11f;
                        p[(int)Jt.FtL] += V(0, Mathf.Max(0, Mathf.Cos(ph)) * 0.06f, sw);
                        p[(int)Jt.FtR] += V(0, Mathf.Max(0, -Mathf.Cos(ph)) * 0.06f, -sw);
                        if (guard) { p[(int)Jt.HaL] = V(-0.1f, 1.56f, 0.24f); p[(int)Jt.HaR] = V(0.1f, 1.54f, 0.2f); }
                    }
                    break;
                case FState.Dash:
                    Stance(p, t);
                    p[(int)Jt.Chest] += V(0, -0.05f, 0.16f); p[(int)Jt.Head] += V(0, -0.07f, 0.22f);
                    p[(int)Jt.FtL] += V(0, 0.08f, 0.15f); p[(int)Jt.FtR] += V(0, 0, -0.15f);
                    break;
                case FState.Backstep:
                    Stance(p, t);
                    p[(int)Jt.Chest] += V(0, 0, -0.1f); p[(int)Jt.Head] += V(0, 0, -0.14f);
                    p[(int)Jt.FtL] += V(0, 0.05f, -0.1f);
                    break;
                case FState.Sidestep:
                    {
                        Stance(p, t);
                        float k = Mathf.Sin(Mathf.Clamp01(t / FC.SidestepFrames) * Mathf.PI);
                        float sx = s.sideSign * 0.12f * k;
                        p[(int)Jt.Chest] += V(sx, -0.06f * k, 0); p[(int)Jt.Head] += V(sx * 1.4f, -0.08f * k, 0);
                        p[(int)Jt.Pelvis] += V(sx * 0.5f, -0.08f * k, 0);
                        p[(int)Jt.FtL] += V(-0.08f * k, 0.04f * k, 0); p[(int)Jt.FtR] += V(0.08f * k, 0, 0);
                    }
                    break;
                case FState.JumpSquat:
                case FState.Land:
                    Stance(p, t);
                    Crouch(tmp, t); Blend(p, tmp, 0.45f);
                    break;
                case FState.Air:
                    Stance(p, t);
                    p[(int)Jt.FtL] = V(-0.12f, 0.42f, 0.18f); p[(int)Jt.FtR] = V(0.12f, 0.36f, -0.06f);
                    p[(int)Jt.HaL] = V(-0.16f, 1.55f, 0.25f); p[(int)Jt.HaR] = V(0.16f, 1.5f, 0.15f);
                    break;
                case FState.AttackStartup:
                case FState.AttackActive:
                case FState.AttackRecovery:
                    AttackPose(s, p, ref lift);
                    break;
                case FState.Hitstun:
                    {
                        if (s.crouchStun) Crouch(p, t); else Stance(p, t);
                        float k = Mathf.Clamp01(s.stun / 10f);
                        p[(int)Jt.Chest] += V(0, -0.03f * k, -0.07f * k);
                        p[(int)Jt.Head] += V(0, -0.05f * k, -0.12f * k);
                        p[(int)Jt.HaL] += V(-0.12f * k, -0.2f * k, -0.25f * k);
                        p[(int)Jt.HaR] += V(0.12f * k, -0.2f * k, -0.15f * k);
                    }
                    break;
                case FState.Blockstun:
                    {
                        if (s.crouchStun)
                        {
                            Crouch(p, t);
                            p[(int)Jt.HaL] = V(-0.1f, 1.08f, 0.3f); p[(int)Jt.HaR] = V(0.1f, 1.05f, 0.28f);
                        }
                        else
                        {
                            Stance(p, t);
                            p[(int)Jt.HaL] = V(-0.1f, 1.56f, 0.24f); p[(int)Jt.HaR] = V(0.1f, 1.54f, 0.2f);
                        }
                        float k = Mathf.Clamp01(s.stun / 8f) * 0.08f;
                        p[(int)Jt.Chest].z -= k; p[(int)Jt.Head].z -= k * 1.3f;
                    }
                    break;
                case FState.GuardBreak:
                    Stance(p, t);
                    p[(int)Jt.HaL] = V(-0.55f, 1.6f, -0.05f); p[(int)Jt.HaR] = V(0.55f, 1.6f, -0.05f);
                    p[(int)Jt.Chest] += V(0, 0, -0.14f); p[(int)Jt.Head] += V(0, 0.02f, -0.2f);
                    break;
                case FState.Juggle:
                    {
                        Stance(p, t);
                        p[(int)Jt.HaL] = V(-0.4f, 1.5f, -0.1f + Mathf.Sin(t * 0.5f) * 0.1f);
                        p[(int)Jt.HaR] = V(0.4f, 1.45f, -0.1f - Mathf.Sin(t * 0.5f) * 0.1f);
                        p[(int)Jt.FtL] = V(-0.12f, 0.2f, 0.2f); p[(int)Jt.FtR] = V(0.14f, 0.12f, 0.05f);
                        float ang = Mathf.Lerp(-50f, -90f, Mathf.Clamp01(t / 25f));
                        tilt = ang;
                        lift = -0.55f * Mathf.Abs(ang) / 90f;
                    }
                    break;
                case FState.Knockdown:
                case FState.KO:
                    Lying(p, t, out tilt, out lift);
                    break;
                case FState.Wakeup:
                    {
                        Lying(p, 0, out float lt, out float ll);
                        float k = Smooth(t / 20f);
                        Stance(tmp, t); Crouch(tmp, t);
                        Blend(p, tmp, k);
                        tilt = Mathf.Lerp(lt, 0f, k);
                        lift = Mathf.Lerp(ll, 0f, k);
                    }
                    break;
                case FState.WallSplat:
                    Stance(p, t);
                    p[(int)Jt.HaL] = V(-0.45f, 1.55f, -0.15f); p[(int)Jt.HaR] = V(0.45f, 1.5f, -0.15f);
                    p[(int)Jt.Head] += V(0, -0.04f, -0.08f);
                    tilt = -14f;
                    lift = -Mathf.Clamp01(t / 50f) * 0.25f;
                    break;
                case FState.Crumple:
                    {
                        Stance(p, t);
                        Crouch(tmp, t);
                        float k = Mathf.Clamp01(t / 60f);
                        Blend(p, tmp, k);
                        p[(int)Jt.HaL] = V(-0.15f, 0.9f, 0.15f); p[(int)Jt.HaR] = V(0.15f, 0.85f, 0.1f);
                        p[(int)Jt.Head] += V(0.04f * Mathf.Sin(t * 0.15f), -0.08f, 0.08f);
                        tilt = 18f * k;
                    }
                    break;
                case FState.Throwing:
                    Stance(p, t);
                    if (t < 26)
                    {
                        p[(int)Jt.HaL] = V(-0.14f, 1.3f, 0.6f); p[(int)Jt.HaR] = V(0.14f, 1.3f, 0.6f);
                    }
                    else
                    {
                        float k = Smooth((t - 26f) / 8f);
                        p[(int)Jt.HaL] = Vector3.Lerp(V(-0.14f, 1.6f, 0.4f), V(-0.14f, 0.7f, 0.65f), k);
                        p[(int)Jt.HaR] = Vector3.Lerp(V(0.14f, 1.6f, 0.4f), V(0.14f, 0.7f, 0.65f), k);
                        p[(int)Jt.Chest] += V(0, -0.1f * k, 0.15f * k); p[(int)Jt.Head] += V(0, -0.12f * k, 0.2f * k);
                    }
                    break;
                case FState.Thrown:
                    Stance(p, t);
                    p[(int)Jt.HaL] = V(-0.3f, 1.3f, 0.2f); p[(int)Jt.HaR] = V(0.3f, 1.3f, 0.2f);
                    if (t > 14)
                    {
                        float k = Smooth((t - 14f) / 14f);
                        tilt = -90f * k;
                        lift = 0.4f * Mathf.Sin(k * Mathf.PI) - 0.6f * k;
                    }
                    break;
                case FState.ThrowTech:
                    Stance(p, t);
                    p[(int)Jt.HaL] = V(-0.35f, 1.4f, 0.25f); p[(int)Jt.HaR] = V(0.35f, 1.4f, 0.25f);
                    p[(int)Jt.Chest].z -= 0.08f;
                    break;
                case FState.Dizzy:
                    {
                        Stance(p, t);
                        float sw = Mathf.Sin(t * 0.18f);
                        p[(int)Jt.Chest] += V(sw * 0.07f, -0.05f, -0.04f);
                        p[(int)Jt.Head] += V(sw * 0.12f, -0.08f, -0.05f);
                        p[(int)Jt.HaL] = V(-0.28f, 0.95f, 0.05f); p[(int)Jt.HaR] = V(0.28f, 0.95f, 0.05f);
                        p[(int)Jt.Pelvis].y -= 0.04f;
                    }
                    break;
                case FState.Hop:
                    {
                        Stance(p, t);
                        float up = Mathf.Abs(Mathf.Sin(t * 0.35f)) * 0.08f;
                        p[(int)Jt.FtL] = V(-0.1f, 0.5f, 0.05f);                 // 抱著痛腳
                        p[(int)Jt.HaL] = V(-0.15f, 0.6f, 0.15f);
                        p[(int)Jt.HaR] = V(0.45f, 1.55f, Mathf.Sin(t * 0.6f) * 0.2f);
                        p[(int)Jt.Head] += V(0, 0.02f, -0.06f);
                        lift = up;
                    }
                    break;
                case FState.Victory:
                    {
                        Stance(p, t);
                        float k = Smooth(t / 20f);
                        p[(int)Jt.HaR] = Vector3.Lerp(p[(int)Jt.HaR], V(0.22f, 2.05f, 0.08f), k);
                        p[(int)Jt.HaL] = Vector3.Lerp(p[(int)Jt.HaL], V(-0.25f, 1.0f, 0.1f), k);
                        p[(int)Jt.Head].y += 0.02f * k;
                    }
                    break;
                default:
                    Stance(p, t);
                    if (guard) { p[(int)Jt.HaL] = V(-0.1f, 1.56f, 0.24f); p[(int)Jt.HaR] = V(0.1f, 1.54f, 0.2f); }
                    break;
            }
            Derive(p);
        }

        static void Lying(Vector3[] p, float t, out float tilt, out float lift)
        {
            Stance(p, 0);
            p[(int)Jt.HaL] = V(-0.4f, 1.45f, 0.0f); p[(int)Jt.HaR] = V(0.42f, 1.4f, 0.05f);
            p[(int)Jt.FtL] = V(-0.2f, 0.06f, 0.05f); p[(int)Jt.FtR] = V(0.18f, 0.12f, 0.1f);
            tilt = -90f;
            lift = -0.72f;
        }

        static void AttackPose(in FighterState s, Vector3[] p, ref float lift)
        {
            var m = s.Move;
            float t = s.stateFrame;
            if (m.crouchBase) Crouch(p, t); else Stance(p, t);
            if (m.id == MoveId.OdBurst)
            {
                float k = Mathf.Sin(Mathf.Clamp01(s.moveFrame / 16f) * Mathf.PI * 0.5f);
                p[(int)Jt.HaL] = Vector3.Lerp(p[(int)Jt.HaL], V(-0.62f, 1.25f, 0.15f), k);
                p[(int)Jt.HaR] = Vector3.Lerp(p[(int)Jt.HaR], V(0.62f, 1.25f, 0.15f), k);
                p[(int)Jt.Head].z -= 0.05f * k; p[(int)Jt.Pelvis].y -= 0.08f * k; p[(int)Jt.Chest].y -= 0.05f * k;
                p[(int)Jt.FtL].x -= 0.1f * k; p[(int)Jt.FtR].x += 0.1f * k;
                return;
            }
            if (m.air)
            {
                p[(int)Jt.FtL] = V(-0.12f, 0.42f, 0.18f); p[(int)Jt.FtR] = V(0.12f, 0.36f, -0.06f);
            }

            int f = s.moveFrame;
            int S = m.startup, A = m.active, R = m.recovery;
            Vector3 target, basePos;
            float L;
            int limbJ = LimbJoint(m.limb);
            basePos = limbJ >= 0 ? p[limbJ] : V(0, 1.3f, 0.3f);
            bool hand = m.limb == Limb.LeftHand || m.limb == Limb.RightHand || m.limb == Limb.BothHands;
            float sideX = (m.limb == Limb.LeftHand || m.limb == Limb.LeftFoot) ? -1f : 1f;
            Vector3 windup = hand ? V(sideX * 0.16f, (m.crouchBase ? 0.95f : 1.35f), -0.02f)
                                  : V(sideX * 0.12f, (m.crouchBase ? 0.25f : 0.55f), 0.22f);
            Vector3 hA = m.hasPoseTarget ? m.poseTarget * 0.8f + windup * 0.2f : m.hitA;
            Vector3 hB = m.hasPoseTarget ? m.poseTarget : m.hitB;

            if (f < S)
            {
                float u = f / (float)S;
                target = u < 0.55f ? Vector3.Lerp(basePos, windup, Smooth(u / 0.55f))
                                   : Vector3.Lerp(windup, hA, Smooth((u - 0.55f) / 0.45f));
                L = u * 0.6f;
            }
            else if (f <= m.ActiveEnd)
            {
                float u = A > 1 ? (f - S) / (float)(A - 1) : 1f;
                target = m.sweep && !m.hasPoseTarget ? Vector3.Lerp(hA, hB, u) : hB;
                if (m.stance == 2) target += V(Mathf.Sin(f * 0.9f) * 0.03f, 0, 0);   // 假哭抖動
                L = 1f;
            }
            else
            {
                float v = (f - m.ActiveEnd) / (float)Mathf.Max(1, R);
                target = Vector3.Lerp(hB, basePos, Smooth(v));
                L = 1f - Smooth(v);
            }

            if (m.limb == Limb.BothHands)
            {
                p[(int)Jt.HaL] = target + V(-0.13f, 0, 0);
                p[(int)Jt.HaR] = target + V(0.13f, 0, 0);
            }
            else if (limbJ >= 0)
            {
                p[limbJ] = target;
            }

            float lean = L * m.lean;
            if (hand)
            {
                p[(int)Jt.Chest] += V(sideX * 0.03f, -0.02f, 0.13f) * lean;
                p[(int)Jt.Head] += V(sideX * 0.02f, -0.03f, 0.15f) * lean;
                p[(int)Jt.Pelvis] += V(0, 0, 0.05f) * lean;
                if (!m.crouchBase && !m.air) p[(int)Jt.FtL] += V(0, 0, 0.1f) * lean;
            }
            else
            {
                p[(int)Jt.Chest] += V(-sideX * 0.05f, -0.03f, -0.1f) * lean;
                p[(int)Jt.Head] += V(-sideX * 0.06f, -0.04f, -0.12f) * lean;
                p[(int)Jt.Pelvis] += V(0, 0.02f, 0.06f) * lean;
            }
            if (m.bodyLift > 0f) lift = m.bodyLift * L;
        }

        static int LimbJoint(Limb l)
        {
            switch (l)
            {
                case Limb.LeftHand: return (int)Jt.HaL;
                case Limb.RightHand: return (int)Jt.HaR;
                case Limb.LeftFoot: return (int)Jt.FtL;
                case Limb.RightFoot: return (int)Jt.FtR;
                default: return -1;
            }
        }

        /// <summary>由軀幹推導肩/髖，並以 2-Bone IK 求出手肘與膝蓋。</summary>
        static void Derive(Vector3[] p)
        {
            Vector3 chest = p[(int)Jt.Chest], pelvis = p[(int)Jt.Pelvis];
            p[(int)Jt.ShL] = chest + V(-0.19f, 0.1f, -0.01f);
            p[(int)Jt.ShR] = chest + V(0.19f, 0.1f, -0.01f);
            p[(int)Jt.HipL] = pelvis + V(-0.1f, 0, 0);
            p[(int)Jt.HipR] = pelvis + V(0.1f, 0, 0);
            p[(int)Jt.ElL] = IK(p[(int)Jt.ShL], p[(int)Jt.HaL], Skeleton.UpperArm, Skeleton.ForeArm, V(-0.7f, -1f, -0.3f));
            p[(int)Jt.ElR] = IK(p[(int)Jt.ShR], p[(int)Jt.HaR], Skeleton.UpperArm, Skeleton.ForeArm, V(0.7f, -1f, -0.3f));
            p[(int)Jt.KnL] = IK(p[(int)Jt.HipL], p[(int)Jt.FtL], Skeleton.Thigh, Skeleton.Shin, V(-0.15f, 0, 1f));
            p[(int)Jt.KnR] = IK(p[(int)Jt.HipR], p[(int)Jt.FtR], Skeleton.Thigh, Skeleton.Shin, V(0.15f, 0, 1f));
        }

        public static Vector3 IK(Vector3 root, Vector3 target, float l1, float l2, Vector3 hint)
        {
            Vector3 d = target - root;
            float dist = d.magnitude;
            if (dist < 1e-4f) return root + hint.normalized * l1;
            Vector3 dir = d / dist;
            if (dist >= l1 + l2 - 1e-4f) return root + dir * (l1 * dist / (l1 + l2)); // 伸直 (允許些微拉伸)
            float a = (l1 * l1 - l2 * l2 + dist * dist) / (2f * dist);
            float h = Mathf.Sqrt(Mathf.Max(0f, l1 * l1 - a * a));
            Vector3 perp = hint - dir * Vector3.Dot(hint, dir);
            if (perp.sqrMagnitude < 1e-6f) perp = Vector3.Cross(dir, Vector3.right);
            perp.Normalize();
            return root + dir * a + perp * h;
        }
    }
}
