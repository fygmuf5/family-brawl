using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 動態 3D 格鬥鏡頭：
    /// - 基本構圖：位於兩人連線的垂直平分線上 (P1 永遠在畫面左側)，依距離調整遠近與 FOV
    /// - 動態運鏡 (預設開啟，F4 切換「固定側視」)：
    ///   · 回合開場：從斜上方環繞到側面
    ///   · 對戰中：緩慢左右擺盪 + 依距離改變高度 (貼近時壓低鏡頭、拉開時抬高)
    ///   · 重擊：鏡頭往命中點推近並偏轉一點角度
    ///   · 擊倒：繞著勝利者慢慢旋轉
    /// - 震動、超必殺特寫
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class FightCamera : MonoBehaviour
    {
        public float MinDist = 4.7f, MaxDist = 10.5f;
        public float MinFov = 38f, MaxFov = 48f;
        public float rotSmooth = 5f, posSmooth = 7f;
        public bool dynamicMode = true;

        BattleSim sim;
        Camera cam;
        Vector3 side = Vector3.back;   // 從中點指向鏡頭的水平方向
        Vector3 smoothMid;
        float smoothDist = 5f;
        float shake, shakeT;
        float focusTime; int focusWho;
        float koZoom, koOrbit;
        bool snap = true;

        // 動態運鏡狀態
        float time;
        float yaw, yawVel;             // 目前額外偏轉角 (度)
        float kickYaw;                 // 重擊時的偏轉衝量
        float punch; Vector3 punchPos; // 重擊推近
        float smoothH = 1.4f;

        public void Bind(BattleSim s) { sim = s; snap = true; koOrbit = 0f; koZoom = 0f; punch = 0f; kickYaw = 0f; }
        public void Shake(float amount) { shake = Mathf.Max(shake, amount); }
        public void Focus(int who, float time) { focusWho = who; focusTime = time; }
        public void KoZoom(float t) { koZoom = t; koOrbit = 0.001f; }

        /// <summary>重擊命中：鏡頭往命中點推近、偏轉。strength 約 1~10。</summary>
        public void Impact(Vector3 pos, int attacker, float strength)
        {
            if (!dynamicMode || strength < 7f) return;
            float k = Mathf.Clamp01((strength - 6f) / 8f);
            punch = Mathf.Max(punch, 0.35f + 0.65f * k);
            punchPos = pos;
            kickYaw += (attacker == 0 ? 1f : -1f) * (3f + 5f * k);
        }

        void Awake() { cam = GetComponent<Camera>(); }

        public void Tick(float dt)
        {
            if (sim == null) return;
            time += dt;
            Vector3 p0 = sim.Skel[0].Center, p1 = sim.Skel[1].Center;
            Vector3 f0 = Geo.Flat(sim.F[0].pos), f1 = Geo.Flat(sim.F[1].pos);
            Vector3 d = f1 - f0;
            float dist = d.magnitude;
            if (dist < 0.01f) d = Vector3.right; else d /= dist;
            Vector3 targetSide = Vector3.Cross(Vector3.up, d); // P1→P2 向右

            float rs = 1f - Mathf.Exp(-rotSmooth * dt);
            float ps = 1f - Mathf.Exp(-posSmooth * dt);
            Vector3 mid = (f0 + f1) * 0.5f;
            mid.y = Mathf.Max(0.85f, (p0.y + p1.y) * 0.5f * 0.5f + 0.5f);

            if (snap) { side = targetSide; smoothMid = mid; smoothDist = dist; snap = false; yaw = 0f; yawVel = 0f; }
            side = Vector3.Slerp(side, targetSide, rs).normalized;
            smoothMid = Vector3.Lerp(smoothMid, mid, ps);
            smoothDist = Mathf.Lerp(smoothDist, dist, ps);

            float k = Mathf.InverseLerp(1.2f, 7.5f, smoothDist);
            float camDist = Mathf.Lerp(MinDist, MaxDist, k);
            float fov = Mathf.Lerp(MinFov, MaxFov, k);
            float h = 0.75f + camDist * 0.1f;
            float lookY = 0.05f;

            // ---------------- 動態運鏡 ----------------
            float targetYaw = 0f;
            if (dynamicMode)
            {
                var phase = sim.M.phase;
                if (phase == MatchPhase.RoundIntro)
                {
                    // 開場：從斜上方 (55°) 環繞到側面
                    float u = Mathf.Clamp01(sim.M.phaseFrame / (float)Mathf.Max(1, FC.IntroFrames - 30));
                    float e = 1f - (1f - u) * (1f - u);
                    targetYaw = Mathf.Lerp(sim.M.round % 2 == 0 ? 55f : -55f, 0f, e);
                    h += Mathf.Lerp(1.6f, 0f, e);
                    camDist *= Mathf.Lerp(0.8f, 1f, e);
                    yaw = targetYaw; yawVel = 0f;   // 開場直接照劇本走
                }
                else
                {
                    // 緩慢擺盪 (兩個不同週期的正弦疊加，不會有明顯規律)
                    targetYaw = Mathf.Sin(time * 0.31f) * 9f + Mathf.Sin(time * 0.13f + 1.7f) * 6f;
                    // 貼身時壓低鏡頭、更有魄力；拉開時抬高看全場
                    h += Mathf.Lerp(-0.3f, 0.45f, k);
                    lookY += Mathf.Lerp(0.15f, -0.05f, k);
                    // 有人倒地/浮空時稍微抬高
                    if (sim.F[0].pos.y > 0.3f || sim.F[1].pos.y > 0.3f) h += 0.35f;
                }
                // 擊倒：繞著場中心慢慢轉
                if (koOrbit > 0f && phase != MatchPhase.Fight && phase != MatchPhase.RoundIntro)
                {
                    koOrbit += dt;
                    targetYaw += Mathf.Min(koOrbit * 18f, 70f) * (sim.M.winner == 1 ? -1f : 1f);
                    h += Mathf.Min(koOrbit * 0.3f, 0.6f);
                }
                else if (phase == MatchPhase.Fight) koOrbit = 0f;

                kickYaw = Mathf.MoveTowards(kickYaw, 0f, dt * 14f);
                targetYaw += Mathf.Clamp(kickYaw, -12f, 12f);
                yaw = Mathf.SmoothDamp(yaw, targetYaw, ref yawVel, 0.45f, 200f, dt);
            }
            else
            {
                yaw = Mathf.SmoothDamp(yaw, 0f, ref yawVel, 0.3f, 200f, dt);
                koOrbit = 0f; punch = 0f;
            }
            smoothH = Mathf.Lerp(smoothH, h, 1f - Mathf.Exp(-4f * dt));

            Vector3 orbitSide = Quaternion.AngleAxis(yaw, Vector3.up) * side;
            Vector3 look = smoothMid + Vector3.up * lookY;
            Vector3 pos = smoothMid + orbitSide * camDist + Vector3.up * smoothH;

            // 重擊推近
            if (punch > 0f)
            {
                float w = Mathf.SmoothStep(0f, 1f, punch) * 0.22f;
                Vector3 toward = punchPos - pos;
                pos += toward * w;
                look = Vector3.Lerp(look, punchPos, w * 1.5f);
                fov -= 6f * Mathf.Clamp01(punch);
                punch = Mathf.MoveTowards(punch, 0f, dt * 2.2f);
            }

            // 超必殺特寫
            if (focusTime > 0f)
            {
                focusTime -= dt;
                Vector3 fc = sim.Skel[focusWho].Center;
                float w = Mathf.Clamp01(focusTime / 0.25f);
                look = Vector3.Lerp(look, fc + Vector3.up * 0.2f, w);
                pos = Vector3.Lerp(pos, fc + orbitSide * 2.2f + Vector3.up * 0.4f + (sim.F[focusWho].facing * 0.8f), w);
            }
            if (koZoom > 0f)
            {
                koZoom -= dt;
                pos = Vector3.Lerp(pos, look + (pos - look) * 0.78f, Mathf.Clamp01(koZoom));
            }

            // 震動
            if (shake > 0f)
            {
                shakeT += dt * 45f;
                Vector3 off = new Vector3(Mathf.PerlinNoise(shakeT, 0.3f) - 0.5f, Mathf.PerlinNoise(0.7f, shakeT) - 0.5f, 0) * shake;
                pos += transform.right * off.x + Vector3.up * off.y;
                shake = Mathf.MoveTowards(shake, 0f, dt * 1.6f);
            }

            // 不要鑽進天花板
            pos.y = Mathf.Min(pos.y, 3.05f);

            transform.position = pos;
            transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, fov, ps);
        }
    }
}
