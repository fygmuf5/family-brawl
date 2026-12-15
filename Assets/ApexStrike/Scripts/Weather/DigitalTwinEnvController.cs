using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ApexStrike
{
    /// <summary>
    /// 數位孿生環境控制器：收到 WeatherData 後，同步更新
    ///   1) 角色數值修正：BattleSim.Env (Buff / Nerf，雙方一致)
    ///   2) 物理材質：物理代理層地板的 DynamicFloorMaterial 摩擦係數
    ///   3) 光影與特效：後處理色調、主光源 (方向/色溫/強度)、環境光、窗外顏色、地板反光、
    ///      雨絲、汗珠、呼吸白霧、陽光光束、窗簾與盆栽隨風晃動、雨聲/風聲
    /// 表現層只讀模擬狀態，不會反過來影響模擬 (確定性不變)。
    /// </summary>
    public class DigitalTwinEnvController : MonoBehaviour
    {
        public WeatherAPIManager weather;
        /// <summary>教學模式：天氣只改變畫面，不影響戰鬥數值 (避免教學步驟的時機被打亂)。</summary>
        public bool suspendMods;

        public EnvMods Mods { get; private set; } = EnvMods.Neutral;
        public WeatherEffect Effects { get; private set; } = WeatherEffect.Comfort;
        public List<ModifierTag> Tags { get; private set; } = new List<ModifierTag>();
        public string EffectName => WeatherRules.EffectName(Effects);

        BattleSim sim;
        StageView stage;
        Light sun;
        Camera cam;
        AudioManager audioMgr;
        Volume volume;
        ColorAdjustments colorAdj;
        WhiteBalance whiteBal;

        // ------------------------------------------------------------ 視覺目標 (平滑過渡)
        struct Look
        {
            public Color filter; public float temp, sat, exposure;
            public Color sunColor; public float sunIntensity; public Quaternion sunRot;
            public Color ambient, glass, sky;
            public float floorSmooth, rain, wind, beams, sweat, breath;
        }
        Look target, cur;
        bool snap = true;
        float time;

        static readonly Quaternion IndoorSun = Quaternion.Euler(60f, -35f, 0f);
        static readonly Quaternion WindowSun = Quaternion.Euler(48f, 162f, 0f);   // 從客廳北側窗戶斜斜照進來
        static readonly Quaternion OutdoorSun = Quaternion.Euler(38f, 40f, 0f);   // 戶外：午後陽光從西南方照向宿舍
        static readonly Quaternion OutdoorNoon = Quaternion.Euler(64f, 20f, 0f);  // 戶外高溫：正午烈日

        public void Init(BattleSim sim, StageView stage, Light sun, Camera cam, AudioManager audio, WeatherAPIManager weather)
        {
            this.sim = sim; this.stage = stage; this.sun = sun; this.cam = cam; audioMgr = audio; this.weather = weather;
            if (weather != null) weather.Changed += Apply;
            SetupPostProcessing();
            OnStageBuilt();
        }

        void OnDestroy() { if (weather != null) weather.Changed -= Apply; }

        void SetupPostProcessing()
        {
            if (cam != null)
            {
                var data = cam.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = true;
            }
            var go = new GameObject("DigitalTwin_PostFX");
            go.transform.SetParent(transform, false);
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50f;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "DigitalTwinWeather";
            colorAdj = profile.Add<ColorAdjustments>(true);
            whiteBal = profile.Add<WhiteBalance>(true);
            colorAdj.colorFilter.Override(Color.white);
            colorAdj.saturation.Override(0f);
            colorAdj.postExposure.Override(0f);
            colorAdj.contrast.Override(0f);
            colorAdj.hueShift.Override(0f);
            whiteBal.temperature.Override(0f);
            whiteBal.tint.Override(0f);
            volume.sharedProfile = profile;
        }

        // ------------------------------------------------------------ 套用天氣
        /// <summary>天氣改變 / 換場景 / 開新對戰時呼叫。</summary>
        public void Apply()
        {
            var w = weather != null ? weather.Current : WeatherData.ComfortDefault;
            Mods = WeatherRules.Build(w);
            Effects = Mods.effects;
            Tags = WeatherRules.Describe(Effects);
            if (sim != null) sim.Env = suspendMods ? EnvMods.Neutral : Mods;
            if (stage != null && stage.floorPhysics != null)
            {
                stage.floorPhysics.dynamicFriction = Mods.floorFriction;
                stage.floorPhysics.staticFriction = Mathf.Min(1f, Mods.floorFriction * 1.1f);
            }
            target = ComputeLook(w, Effects);
        }

        Look ComputeLook(in WeatherData w, WeatherEffect e)
        {
            var l = new Look
            {
                filter = Color.white, temp = 0f, sat = 0f, exposure = 0f,
                sunColor = new Color(1f, 0.95f, 0.88f), sunIntensity = 0.9f, sunRot = IndoorSun,
                ambient = new Color(0.5f, 0.47f, 0.45f), glass = new Color(0.6f, 0.85f, 1.3f), sky = new Color(0.95f, 0.96f, 0.98f),
                floorSmooth = stage != null ? stage.floorSmooth : 0.35f,
            };
            bool clearSky = w.Condition == WeatherCondition.Clear || w.Condition == WeatherCondition.HeatWave;
            if ((e & WeatherEffect.Comfort) != 0)
            {
                if (clearSky)
                {
                    // 舒適晴天：自然日光從窗戶灑落
                    l.sunRot = WindowSun; l.sunColor = new Color(1f, 0.92f, 0.74f); l.sunIntensity = 1.35f;
                    l.glass = new Color(1.5f, 1.55f, 1.6f); l.beams = 1f; l.sat = 6f;
                    l.ambient = new Color(0.55f, 0.51f, 0.46f);
                }
                else
                {
                    l.sunIntensity = 0.75f; l.glass = new Color(0.85f, 0.9f, 1.0f); l.sat = -6f; l.sky = new Color(0.9f, 0.91f, 0.93f);
                }
            }
            if ((e & WeatherEffect.Hot) != 0)
            {
                // 高溫悶熱：暖橘色調、刺眼陽光、冒汗
                l.filter = new Color(1f, 0.87f, 0.72f); l.temp = 32f; l.sat = 10f; l.exposure = 0.12f;
                l.sunRot = WindowSun; l.sunColor = new Color(1f, 0.76f, 0.5f); l.sunIntensity = 1.3f;
                l.ambient = new Color(0.62f, 0.49f, 0.38f); l.glass = new Color(1.9f, 1.3f, 0.65f);
                l.beams = 0.7f; l.sweat = 1f; l.sky = new Color(1f, 0.9f, 0.78f);
            }
            if ((e & WeatherEffect.Cold) != 0)
            {
                // 寒流低溫：冷藍色調、呼吸白霧
                l.filter = new Color(0.84f, 0.92f, 1.06f); l.temp = -38f; l.sat = -12f;
                l.sunColor = new Color(0.8f, 0.9f, 1f); l.sunIntensity = Mathf.Min(l.sunIntensity, 0.75f);
                l.ambient = new Color(0.42f, 0.47f, 0.56f); l.glass = new Color(0.75f, 0.95f, 1.4f);
                l.beams *= 0.3f; l.breath = 1f; l.sky = new Color(0.82f, 0.88f, 0.97f);
            }
            if ((e & WeatherEffect.Wet) != 0)
            {
                // 潮濕下雨：陰暗、地板變亮滑、窗外下雨
                bool heavy = w.Condition == WeatherCondition.HeavyRain;
                bool raining = WeatherRules.IsRain(w.Condition);
                l.filter = (e & WeatherEffect.Cold) != 0 ? l.filter : new Color(0.88f, 0.93f, 1f);
                l.sat -= 18f; l.exposure -= heavy ? 0.25f : 0.12f;
                l.sunRot = IndoorSun; l.sunIntensity = heavy ? 0.35f : 0.5f; l.sunColor = new Color(0.72f, 0.8f, 0.92f);
                l.ambient = Color.Lerp(l.ambient, new Color(0.4f, 0.44f, 0.5f), 0.7f);
                l.glass = raining ? new Color(0.32f, 0.4f, 0.5f) : new Color(0.6f, 0.68f, 0.78f);
                l.floorSmooth = 0.92f;
                l.rain = raining ? (heavy ? 1f : 0.7f) : 0f;
                l.beams = 0f;
                l.sky = raining ? (heavy ? new Color(0.5f, 0.53f, 0.58f) : new Color(0.6f, 0.63f, 0.68f)) : new Color(0.78f, 0.8f, 0.84f);
            }
            if ((e & WeatherEffect.Windy) != 0)
            {
                l.wind = Mathf.Clamp(w.WindSpeed / 50f, 0.55f, 1f);
            }
            if (stage != null && stage.outdoor)
            {
                // 戶外：陽光直接照在球場上 (沒有窗戶光束)，天空光讓環境光更亮；下雨時雨直接打在場上
                bool wet = (e & WeatherEffect.Wet) != 0;
                l.sunRot = (e & WeatherEffect.Hot) != 0 ? OutdoorNoon : OutdoorSun;
                l.sunIntensity *= wet ? 1.0f : 1.3f;
                l.ambient = l.ambient * 1.18f;
                l.beams = 0f;
                if (wet) l.floorSmooth = 0.85f;
            }
            return l;
        }

        // ------------------------------------------------------------ 場景重建
        readonly Dictionary<Transform, Quaternion> swayBase = new Dictionary<Transform, Quaternion>();
        struct Streak { public Transform t; public float speed; }
        readonly List<Streak> streaks = new List<Streak>();
        readonly List<GameObject> beams = new List<GameObject>();
        readonly List<Streak> skyRain = new List<Streak>();   // 戶外：整片落下的雨
        GameObject skyRainRoot;
        const float RainTop = 8f, RainHalfX = 11f, RainHalfZ = 9f;
        Material streakMat, beamMat, patchMat;

        /// <summary>場景 (房間) 重建後呼叫：重新掛上雨絲、光束與晃動物件。</summary>
        public void OnStageBuilt()
        {
            swayBase.Clear();
            streaks.Clear();
            beams.Clear();
            skyRain.Clear();
            skyRainRoot = null;
            if (stage == null) { Apply(); return; }
            if (streakMat == null)
            {
                streakMat = MatLib.UnlitTransparent(new Color(0.85f, 0.92f, 1f, 0.5f));
                beamMat = MatLib.UnlitTransparent(new Color(1f, 0.93f, 0.7f, 0.06f));
                patchMat = MatLib.UnlitTransparent(new Color(1f, 0.92f, 0.65f, 0.16f));
            }
            foreach (var s in stage.swayers) if (s != null) swayBase[s] = s.localRotation;
            var rnd = new System.Random(5);
            foreach (var win in stage.windows)
            {
                if (win == null) continue;
                // 雨絲：貼在玻璃前，往下流
                var rainRoot = new GameObject("RainStreaks").transform;
                rainRoot.SetParent(win, false);
                for (int k = 0; k < 18; k++)
                {
                    var g = MatLib.Prim(PrimitiveType.Cube, rainRoot, streakMat, "Streak");
                    g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                    g.transform.localPosition = new Vector3((float)rnd.NextDouble() * 1.36f - 0.68f, (float)rnd.NextDouble() * 1.1f - 0.55f, -0.02f);
                    g.transform.localScale = new Vector3(0.012f, 0.14f + (float)rnd.NextDouble() * 0.1f, 0.004f);
                    streaks.Add(new Streak { t = g.transform, speed = 2.6f + (float)rnd.NextDouble() * 1.6f });
                }
                rainRoot.gameObject.SetActive(false);
                // 陽光光束 + 地上光斑 (只有陽光從這扇窗照進來時才會出現)
                var beamRoot = new GameObject("SunBeam").transform;
                beamRoot.SetParent(win, false);
                var shaft = MatLib.Prim(PrimitiveType.Cube, beamRoot, beamMat, "Shaft");
                var patch = MatLib.Prim(PrimitiveType.Cube, beamRoot, patchMat, "FloorPatch");
                shaft.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                patch.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                beamRoot.gameObject.SetActive(false);
                beams.Add(beamRoot.gameObject);
            }
            if (stage.outdoor && stage.visualRoot != null)
            {
                // 戶外雨絲：放在場地視覺層底下 (換場景時跟著刪除)
                skyRainRoot = new GameObject("OutdoorRain");
                skyRainRoot.transform.SetParent(stage.visualRoot, false);
                for (int k = 0; k < 360; k++)
                {
                    var g = MatLib.Prim(PrimitiveType.Cube, skyRainRoot.transform, streakMat, "Drop");
                    g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                    g.transform.localPosition = new Vector3(((float)rnd.NextDouble() * 2f - 1f) * RainHalfX, (float)rnd.NextDouble() * RainTop, ((float)rnd.NextDouble() * 2f - 1f) * RainHalfZ);
                    g.transform.localScale = new Vector3(0.012f, 0.38f + (float)rnd.NextDouble() * 0.2f, 0.012f);
                    skyRain.Add(new Streak { t = g.transform, speed = 7.5f + (float)rnd.NextDouble() * 3f });
                }
                skyRainRoot.SetActive(false);
            }
            snap = true;
            Apply();
        }

        void PlaceBeam(GameObject beam, Vector3 sunDir)
        {
            var win = beam.transform.parent;
            var shaft = beam.transform.GetChild(0);
            var patch = beam.transform.GetChild(1);
            Vector3 from = win.position;
            float t = (from.y - 0.04f) / Mathf.Max(0.05f, -sunDir.y);
            Vector3 hit = from + sunDir * t;
            hit.y = 0.04f;
            shaft.position = (from + hit) * 0.5f;
            shaft.rotation = Quaternion.LookRotation(sunDir, Vector3.up);
            shaft.localScale = new Vector3(1.3f, 1.0f, t);
            // 光斑：沿著光線方向拉長
            Vector3 flat = new Vector3(sunDir.x, 0, sunDir.z);
            float stretch = 1.1f / Mathf.Max(0.3f, -sunDir.y);
            patch.position = hit;
            patch.rotation = flat.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(flat.normalized, Vector3.up) : Quaternion.identity;
            patch.localScale = new Vector3(1.35f, 0.003f, Mathf.Min(3f, stretch));
        }

        // ------------------------------------------------------------ 每幀更新
        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            time += dt;
            float k = snap ? 1f : 1f - Mathf.Exp(-2.5f * dt);
            snap = false;
            cur.filter = Color.Lerp(cur.filter, target.filter, k);
            cur.temp = Mathf.Lerp(cur.temp, target.temp, k);
            cur.sat = Mathf.Lerp(cur.sat, target.sat, k);
            cur.exposure = Mathf.Lerp(cur.exposure, target.exposure, k);
            cur.sunColor = Color.Lerp(cur.sunColor, target.sunColor, k);
            cur.sunIntensity = Mathf.Lerp(cur.sunIntensity, target.sunIntensity, k);
            cur.sunRot = k >= 1f ? target.sunRot : Quaternion.Slerp(cur.sunRot, target.sunRot, k);
            cur.ambient = Color.Lerp(cur.ambient, target.ambient, k);
            cur.glass = Color.Lerp(cur.glass, target.glass, k);
            cur.sky = Color.Lerp(cur.sky, target.sky, k);
            cur.floorSmooth = Mathf.Lerp(cur.floorSmooth, target.floorSmooth, k);
            cur.rain = Mathf.Lerp(cur.rain, target.rain, k);
            cur.wind = Mathf.Lerp(cur.wind, target.wind, k);
            cur.beams = Mathf.Lerp(cur.beams, target.beams, k);
            cur.sweat = target.sweat; cur.breath = target.breath;

            // 後處理色調
            if (colorAdj != null)
            {
                colorAdj.colorFilter.value = cur.filter;
                colorAdj.saturation.value = cur.sat;
                colorAdj.postExposure.value = cur.exposure;
                whiteBal.temperature.value = cur.temp;
            }
            // 主光源 / 環境光
            if (sun != null)
            {
                sun.color = cur.sunColor;
                sun.intensity = cur.sunIntensity;
                sun.transform.rotation = cur.sunRot;
            }
            RenderSettings.ambientLight = cur.ambient;
            if (stage != null)
            {
                foreach (var m in stage.glassMats) if (m != null) m.SetColor(MatLib.Emission, cur.glass);
                if (stage.skyMat != null) { stage.skyMat.SetColor(MatLib.BaseColor, cur.sky); stage.skyMat.color = cur.sky; }
                if (stage.floorMat != null && stage.floorMat.HasProperty("_Smoothness")) stage.floorMat.SetFloat("_Smoothness", cur.floorSmooth);
            }
            if (audioMgr != null) audioMgr.SetAmbience(cur.rain, Mathf.Max(cur.wind, cur.rain * 0.25f));

            UpdateRain(dt);
            UpdateBeams();
            UpdateSway();
            UpdateBodyFx(dt);
        }

        void UpdateRain(float dt)
        {
            bool on = cur.rain > 0.05f;
            if (stage != null)
                foreach (var w in stage.windows)
                {
                    if (w == null) continue;
                    var r = w.Find("RainStreaks");
                    if (r != null && r.gameObject.activeSelf != on) r.gameObject.SetActive(on);
                }
            if (skyRainRoot != null && skyRainRoot.activeSelf != on) skyRainRoot.SetActive(on);
            if (!on) return;
            streakMat.SetColor(MatLib.BaseColor, new Color(0.85f, 0.92f, 1f, 0.55f * Mathf.Clamp01(cur.rain)));
            float slant = cur.wind * 18f;
            foreach (var s in streaks)
            {
                if (s.t == null) continue;
                var p = s.t.localPosition;
                p.y -= s.speed * (0.6f + cur.rain * 0.6f) * dt;
                p.x += cur.wind * 0.25f * dt;   // 強風：雨絲被吹斜
                if (p.y < -0.55f) { p.y = 0.55f; p.x = Random.Range(-0.68f, 0.68f); }
                if (p.x > 0.68f) p.x -= 1.36f;
                s.t.localPosition = p;
                s.t.localRotation = Quaternion.Euler(0, 0, slant);
            }
            foreach (var s in skyRain)
            {
                if (s.t == null) continue;
                var p = s.t.localPosition;
                p.y -= s.speed * (0.7f + cur.rain * 0.5f) * dt;
                p.x += cur.wind * 3f * dt;
                if (p.y < 0f)
                {
                    p.y += RainTop;
                    p.x = Random.Range(-RainHalfX, RainHalfX);
                    p.z = Random.Range(-RainHalfZ, RainHalfZ);
                }
                if (p.x > RainHalfX) p.x -= RainHalfX * 2f;
                s.t.localPosition = p;
                s.t.localRotation = Quaternion.Euler(0, 0, slant);
            }
        }

        void UpdateBeams()
        {
            Vector3 sunDir = cur.sunRot * Vector3.forward;
            bool on = cur.beams > 0.03f;
            if (on)
            {
                beamMat.SetColor(MatLib.BaseColor, new Color(1f, 0.95f, 0.78f, 0.045f * cur.beams));
                patchMat.SetColor(MatLib.BaseColor, new Color(1f, 0.92f, 0.65f, 0.18f * cur.beams));
            }
            foreach (var b in beams)
            {
                if (b == null) continue;
                var win = b.transform.parent;
                // 只有陽光「從窗外往室內」照的窗戶才有光束
                bool facing = Vector3.Dot(sunDir, win.forward) > 0.2f;
                bool show = on && facing;
                if (b.activeSelf != show) b.SetActive(show);
                if (show) PlaceBeam(b, sunDir);
            }
        }

        void UpdateSway()
        {
            int i = 0;
            foreach (var kv in swayBase)
            {
                var t = kv.Key;
                i++;
                if (t == null) continue;
                float gust = (Mathf.Sin(time * 1.7f + i * 1.3f) * 0.5f + 0.5f) * (0.6f + 0.4f * Mathf.Sin(time * 0.43f + i * 2.1f));
                Quaternion q;
                if (t.name == "Curtain_Pivot")
                    q = Quaternion.Euler(cur.wind * (5f + 16f * gust) + Mathf.Sin(time * 5f + i) * cur.wind * 1.5f, 0f, 0f);   // 窗簾往室內飄
                else
                    q = Quaternion.Euler(Mathf.Sin(time * 2.3f + i) * cur.wind * 2.5f, 0f, Mathf.Sin(time * 1.9f + i * 0.7f) * cur.wind * 3.5f);
                t.localRotation = kv.Value * q;
            }
        }

        // ------------------------------------------------------------ 角色身上的天氣特效 (汗珠 / 白霧)
        struct Puff { public Transform t; public MeshRenderer r; public Vector3 vel; public float life, maxLife, size0, size1, alpha; public bool drop; }
        readonly List<Puff> puffs = new List<Puff>();
        readonly Queue<Transform> pool = new Queue<Transform>();
        Material puffMat;
        MaterialPropertyBlock mpb;
        readonly float[] sweatT = new float[2], breathT = { 0.3f, 0.9f };

        void UpdateBodyFx(float dt)
        {
            if (sim == null) return;
            for (int i = 0; i < 2; i++)
            {
                Vector3 head = sim.Skel[i].J[(int)Jt.Head];
                Vector3 fwd = sim.F[i].facing;
                if (cur.sweat > 0.5f)
                {
                    sweatT[i] -= dt;
                    if (sweatT[i] <= 0f)
                    {
                        sweatT[i] = Random.Range(0.15f, 0.3f);
                        Vector3 side = Vector3.Cross(Vector3.up, fwd) * Random.Range(-0.12f, 0.12f);
                        Spawn(head + side + Vector3.up * Random.Range(-0.02f, 0.08f),
                              side * 2f + Vector3.up * Random.Range(0.3f, 0.6f), 0.55f, 0.035f, 0.028f, 0.85f, true);
                    }
                }
                if (cur.breath > 0.5f)
                {
                    breathT[i] -= dt;
                    if (breathT[i] <= 0f)
                    {
                        breathT[i] = Random.Range(1.0f, 1.4f);
                        Vector3 mouth = head + fwd * 0.13f - Vector3.up * 0.06f;
                        for (int n = 0; n < 3; n++)
                            Spawn(mouth + fwd * (n * 0.04f), fwd * Random.Range(0.25f, 0.45f) + Vector3.up * 0.06f, 1.0f + n * 0.15f, 0.05f, 0.26f, 0.42f, false);
                    }
                }
            }
            for (int k = puffs.Count - 1; k >= 0; k--)
            {
                var p = puffs[k];
                p.life -= dt;
                if (p.life <= 0f || p.t == null) { if (p.t != null) { p.t.gameObject.SetActive(false); pool.Enqueue(p.t); } puffs.RemoveAt(k); continue; }
                float u = 1f - p.life / p.maxLife;
                if (p.drop) p.vel += Vector3.down * 4.5f * dt; else p.vel *= Mathf.Exp(-1.5f * dt);
                p.t.position += p.vel * dt;
                if (p.drop && p.t.position.y < 0.02f) p.life = 0f;
                float sz = Mathf.Lerp(p.size0, p.size1, p.drop ? u : Mathf.Sqrt(u));
                p.t.localScale = p.drop ? new Vector3(sz, sz * 1.5f, sz) : Vector3.one * sz;
                mpb.SetColor(MatLib.BaseColor, new Color(p.drop ? 0.65f : 1f, p.drop ? 0.88f : 1f, 1f, p.alpha * (1f - u)));
                p.r.SetPropertyBlock(mpb);
                puffs[k] = p;
            }
        }

        void Spawn(Vector3 pos, Vector3 vel, float life, float size0, float size1, float alpha, bool drop)
        {
            if (puffs.Count > 80) return;
            if (puffMat == null) { puffMat = MatLib.UnlitTransparent(Color.white); mpb = new MaterialPropertyBlock(); }
            Transform t;
            if (pool.Count > 0) { t = pool.Dequeue(); t.gameObject.SetActive(true); }
            else
            {
                var g = MatLib.Prim(PrimitiveType.Sphere, transform, puffMat, "WeatherPuff");
                g.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                t = g.transform;
            }
            t.position = pos;
            t.localScale = Vector3.one * size0;
            puffs.Add(new Puff { t = t, r = t.GetComponent<MeshRenderer>(), vel = vel, life = life, maxLife = life, size0 = size0, size1 = size1, alpha = alpha, drop = drop });
        }
    }
}
