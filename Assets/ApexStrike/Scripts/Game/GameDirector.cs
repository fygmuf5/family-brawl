using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ApexStrike
{
    public enum GameMode { Attract, VsCpu, Versus, Training, Tutorial }
    public enum UiScreen { Title, Controls, InGame, Paused, StageClear, GameOver, Result, CharSelect, Display, Weather, WeatherKey }

    /// <summary>
    /// 遊戲總管：60 FPS 固定時間步長迴圈、模式流程 (單人連勝挑戰 / 雙人 / 訓練 / 展示)、事件分派給特效/音效/HUD。
    /// </summary>
    public class GameDirector : MonoBehaviour
    {
        public BattleSim sim = new BattleSim();
        public readonly FighterView[] views = new FighterView[2];
        public FightCamera cam;
        public EffectsManager fx;
        public AudioManager audioMgr;
        public DebugDraw dbg;
        public Hud hud;
        // 數位孿生：真實氣象連動
        public WeatherAPIManager weather;
        public DigitalTwinEnvController twin;

        public readonly IInputSource[] src = new IInputSource[2];
        public GameMode mode = GameMode.Attract;
        public UiScreen screen = UiScreen.Title;
        UiScreen controlsReturn = UiScreen.Title;
        UiScreen displayReturn = UiScreen.Title;
        UiScreen weatherReturn = UiScreen.Title;
        public int ladderStage = 1;
        public int bestStreak;
        public bool showFrameData;
        public int menuIndex;
        // 操作說明：目前分頁與捲動位置
        public int guideTab;
        public float guideScroll;
        public readonly string[] names = { "媽媽", "爸爸" };

        // 選角 / 選場景
        public readonly CharId[] pick = { CharId.Mom, CharId.Dad };
        public readonly bool[] picked = new bool[2];
        public StageId stagePick = StageId.LivingRoom;
        public GameMode pendingMode;
        public StageView stageView;
        public TrainingDummy dummy;
        public Tutorial tutorial = new Tutorial();
        AIController cpu;

        public struct HistEntry { public InputBits bits; public int frames; }
        public readonly List<HistEntry> inputHistory = new List<HistEntry>();

        float acc;
        int slowTick;
        UiScreen lastScreen;
        float screenTimer;
        SimSnapshot saved;
        const string BestKey = "FamilyBrawl_BestStreak";

        // ------------------------------------------------------------ 建構場景
        void Awake()
        {
            DisplaySettings.LoadAndApply();   // 視窗 / 視窗化全螢幕 / 全螢幕
            // 垂直同步：避免畫面撕裂 (破圖)。模擬固定 60 FPS，與螢幕更新率無關。
            QualitySettings.vSyncCount = 1;
            Application.targetFrameRate = Mathf.Max(FC.FPS, Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value));
            DisableIme();
            PreviewCleanup.RemoveAll();   // 編輯器：移除殘留的編輯模式預覽 (含舊版名稱)
            bestStreak = PlayerPrefs.GetInt(BestKey, 0);

            var camGo = Camera.main != null ? Camera.main.gameObject : new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            camGo.tag = "MainCamera";
            var c = camGo.GetComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.02f, 0.025f, 0.05f);
            c.nearClipPlane = 0.1f; c.farClipPlane = 120f;
            if (camGo.GetComponent<AudioListener>() == null) camGo.AddComponent<AudioListener>();
            cam = camGo.GetComponent<FightCamera>();
            if (cam == null) cam = camGo.AddComponent<FightCamera>();

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.47f, 0.45f);
            RenderSettings.fog = false;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color(0.02f, 0.025f, 0.05f);
            RenderSettings.fogStartDistance = 16f; RenderSettings.fogEndDistance = 40f;

            Light sun = null;
            foreach (var l in FindObjectsByType<Light>()) if (l.type == LightType.Directional) { sun = l; break; }
            if (sun == null) sun = new GameObject("Directional Light").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(60f, -35f, 0f);
            sun.intensity = 0.9f; sun.color = new Color(1f, 0.95f, 0.88f);
            sun.shadows = LightShadows.Soft;

            stageView = StageBuilder.Build(transform, StageId.LivingRoom);

            for (int i = 0; i < 2; i++)
            {
                var v = new GameObject("Fighter" + (i + 1)).AddComponent<FighterView>();
                v.transform.SetParent(transform, false);
                v.Init(sim, i, i == 0 ? CharId.Mom : CharId.Dad, i);
                views[i] = v;
            }
            fx = new GameObject("Effects").AddComponent<EffectsManager>();
            fx.transform.SetParent(transform, false);
            fx.Bind(sim);
            dbg = new GameObject("DebugDraw").AddComponent<DebugDraw>();
            dbg.transform.SetParent(transform, false);
            dbg.Bind(sim);
            audioMgr = gameObject.AddComponent<AudioManager>();
            hud = new Hud(this);
            dummy = new TrainingDummy();
            cam.Bind(sim);

            // 數位孿生：氣象 API → 環境控制器 (戰鬥數值 / 地板摩擦 / 光影特效)
            weather = gameObject.AddComponent<WeatherAPIManager>();
            twin = new GameObject("DigitalTwinEnvController").AddComponent<DigitalTwinEnvController>();
            twin.transform.SetParent(transform, false);
            twin.Init(sim, stageView, sun, c, audioMgr, weather);
            weather.Notice += msg => hud.Toast(msg, 3.2f);
        }

        void Start()
        {
            GoTitle();
            audioMgr.PlayBgm();
        }

        // ------------------------------------------------------------ 模式切換
        public void GoTitle()
        {
            screen = UiScreen.Title; menuIndex = 0;
            StartMode(GameMode.Attract);
        }

        static string CharLabel(CharId c) => Roster.Get(c).name;

        void StartMode(GameMode m)
        {
            mode = m;
            sim.Opt.training = m == GameMode.Training || m == GameMode.Tutorial;
            sim.Opt.infiniteMeter = m == GameMode.Training;
            sim.DamagePct[0] = sim.DamagePct[1] = 100;
            sim.Fam.randomItems = true; sim.Fam.stageHazards = true;
            sim.Seed = (uint)Random.Range(1, int.MaxValue);
            CharId c0 = pick[0], c1 = pick[1];
            StageId st = stagePick;
            switch (m)
            {
                case GameMode.Attract:
                    {
                        int a = Random.Range(4, 9), b = Random.Range(4, 9);
                        c0 = (CharId)Random.Range(0, Roster.Count); c1 = (CharId)Random.Range(0, Roster.Count);
                        st = (StageId)Random.Range(0, (int)StageId.Count);
                        src[0] = new AIController(a, (uint)Random.Range(1, 99999));
                        src[1] = new AIController(b, (uint)Random.Range(1, 99999));
                        names[0] = CharLabel(c0) + " (電腦)"; names[1] = CharLabel(c1) + " (電腦)";
                    }
                    break;
                case GameMode.VsCpu:
                    src[0] = new LocalInput(true, Schemes.P1);
                    cpu = new AIController(ladderStage, (uint)(ladderStage * 7919 + Random.Range(1, 9999)));
                    src[1] = cpu;
                    sim.DamagePct[1] = cpu.P.damagePct;
                    c1 = (CharId)(((int)pick[0] + ladderStage) % Roster.Count);   // 每關換一位家人
                    st = (StageId)((ladderStage - 1) % (int)StageId.Count);         // 每關換一個場景
                    names[0] = CharLabel(c0) + " (1P)"; names[1] = $"{CharLabel(c1)} 電腦 等級{ladderStage}「{AIParams.Title(ladderStage)}」";
                    break;
                case GameMode.Versus:
                    src[0] = new LocalInput(true, Schemes.P1);
                    src[1] = new LocalInput(false, Schemes.P2);
                    names[0] = CharLabel(c0) + " (1P)"; names[1] = CharLabel(c1) + " (2P)";
                    break;
                case GameMode.Training:
                    src[0] = new LocalInput(true, Schemes.P1);
                    src[1] = dummy;
                    names[0] = CharLabel(c0) + " (1P)"; names[1] = CharLabel(c1) + " (木樁)";
                    break;
                case GameMode.Tutorial:
                    c0 = CharId.Mom; c1 = CharId.Mom; st = StageId.LivingRoom;
                    src[0] = new LocalInput(true, Schemes.P1);
                    src[1] = tutorial;
                    names[0] = "媽媽 (1P)"; names[1] = "教練";
                    break;
            }
            sim.Chars[0] = c0; sim.Chars[1] = c1; sim.Stage = st;
            views[0].SetCharacter(c0, 0);
            views[1].SetCharacter(c1, c0 == c1 ? 1 : 0);
            int built = stageView.buildCount;
            stageView.Build(st);
            if (stageView.buildCount != built) twin.OnStageBuilt();
            var camC = cam.GetComponent<Camera>();
            camC.backgroundColor = stageView.background;
            camC.farClipPlane = stageView.outdoor ? 2000f : 120f;   // 戶外場地要看得到遠山與天空
            // 天氣：教學模式只改變畫面，不影響戰鬥數值
            twin.suspendMods = m == GameMode.Tutorial;
            twin.Apply();
            if (m != GameMode.Attract) weather.Refresh();   // 進入對戰前：資料過舊就重新抓
            sim.NewMatch();
            if (m == GameMode.Tutorial) tutorial.Begin(sim);
            hud.ResetBars();
            inputHistory.Clear();
            cam.Bind(sim);
            acc = 0;
            if (m != GameMode.Attract) { screen = UiScreen.InGame; menuIndex = 0; }
        }

        void OpenCharSelect(GameMode m)
        {
            pendingMode = m;
            picked[0] = picked[1] = false;
            screen = UiScreen.CharSelect;
        }

        void HandleCharSelect(Keyboard kb)
        {
            if (kb == null) return;
            bool twoPlayers = pendingMode == GameMode.Versus;
            int n = Roster.Count;
            // 1P：A/D 選角、U/Enter 確定、J 取消、Q/E 換場景
            int p1Slot = (pendingMode == GameMode.Training && picked[0]) ? 1 : 0;   // 訓練模式：1P 選完自己再幫木樁選
            if (!picked[p1Slot] || (p1Slot == 0 && !picked[0]))
            {
                if (Pressed(kb, Key.A)) { pick[p1Slot] = (CharId)(((int)pick[p1Slot] + n - 1) % n); audioMgr.Play(Sfx.UiMove, 0.6f, 0); }
                if (Pressed(kb, Key.D)) { pick[p1Slot] = (CharId)(((int)pick[p1Slot] + 1) % n); audioMgr.Play(Sfx.UiMove, 0.6f, 0); }
                if (Pressed(kb, Key.U, Key.Enter, Key.Space)) { picked[p1Slot] = true; audioMgr.Play(Sfx.UiOk, 0.8f, 0); }
            }
            if (Pressed(kb, Key.J) && picked[0]) { if (pendingMode == GameMode.Training && picked[1]) picked[1] = false; else picked[0] = false; audioMgr.Play(Sfx.UiMove); }
            if (pendingMode != GameMode.VsCpu)
            {
                int ns = (int)StageId.Count;
                if (Pressed(kb, Key.Q)) { stagePick = (StageId)(((int)stagePick + ns - 1) % ns); audioMgr.Play(Sfx.UiMove, 0.6f, 0); }
                if (Pressed(kb, Key.E)) { stagePick = (StageId)(((int)stagePick + 1) % ns); audioMgr.Play(Sfx.UiMove, 0.6f, 0); }
            }
            if (twoPlayers)
            {
                if (!picked[1])
                {
                    if (Pressed(kb, Key.LeftArrow)) { pick[1] = (CharId)(((int)pick[1] + n - 1) % n); audioMgr.Play(Sfx.UiMove, 0.6f, 0); }
                    if (Pressed(kb, Key.RightArrow)) { pick[1] = (CharId)(((int)pick[1] + 1) % n); audioMgr.Play(Sfx.UiMove, 0.6f, 0); }
                    if (Pressed(kb, Key.Numpad4, Key.NumpadEnter)) { picked[1] = true; audioMgr.Play(Sfx.UiOk, 0.8f, 0); }
                }
                if (Pressed(kb, Key.Numpad1) && picked[1]) { picked[1] = false; audioMgr.Play(Sfx.UiMove); }
            }
            if (Pressed(kb, Key.Escape)) { GoTitle(); return; }
            bool done = pendingMode == GameMode.VsCpu ? picked[0] : (picked[0] && picked[1]);
            if (done && screenTimer > 0.15f) StartMode(pendingMode);
        }

        // ------------------------------------------------------------ 主迴圈
        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (screen != lastScreen) { lastScreen = screen; screenTimer = 0f; }
            screenTimer += dt;
            HandleKeys();
            for (int i = 0; i < 2; i++) if (src[i] is LocalInput li) li.Sample();

            bool run = screen == UiScreen.InGame || screen == UiScreen.Title || screen == UiScreen.CharSelect ||
                       ((screen == UiScreen.StageClear || screen == UiScreen.GameOver || screen == UiScreen.Result));
            if (run) RunSim(dt);
            if (mode == GameMode.Tutorial && screen == UiScreen.InGame) tutorial.Update(dt, sim);

            for (int i = 0; i < 2; i++) views[i].Sync(dt);
            cam.Tick(dt);
            stageView.Sync(sim, cam.transform.position);
            fx.Tick(dt);
            dbg.Tick();
            hud.Tick(dt);
            bool low = sim.M.phase == MatchPhase.Fight && (sim.F[0].hp < sim.F[0].maxHp * 0.2f || sim.F[1].hp < sim.F[1].maxHp * 0.2f);
            audioMgr.SetIntense(low && screen != UiScreen.Title);
        }

        void RunSim(float dt)
        {
            acc += Mathf.Min(dt, 0.1f);
            int ticks = 0;
            while (acc >= FC.DT && ticks < 4)
            {
                acc -= FC.DT; ticks++;
                if (sim.M.slowmo > 0)
                {
                    sim.M.slowmo--;
                    if (++slowTick % 3 != 0) continue;   // KO 慢動作
                }
                bool inMatch = screen == UiScreen.InGame || screen == UiScreen.Title || screen == UiScreen.CharSelect;
                InputBits i0 = inMatch ? src[0].Poll(sim, 0) : InputBits.None;
                InputBits i1 = inMatch ? src[1].Poll(sim, 1) : InputBits.None;
                RecordHistory(i0);
                sim.Tick(i0, i1);
                if (mode == GameMode.Tutorial) tutorial.OnTick(sim);
                ProcessEvents();
                CheckMatchEnd();
            }
        }

        void RecordHistory(InputBits b)
        {
            if (inputHistory.Count > 0 && inputHistory[inputHistory.Count - 1].bits == b)
            {
                var e = inputHistory[inputHistory.Count - 1];
                e.frames = Mathf.Min(e.frames + 1, 999);
                inputHistory[inputHistory.Count - 1] = e;
            }
            else
            {
                inputHistory.Add(new HistEntry { bits = b, frames = 1 });
                if (inputHistory.Count > 20) inputHistory.RemoveAt(0);
            }
        }

        void CheckMatchEnd()
        {
            if (sim.M.phase != MatchPhase.MatchOver || sim.M.phaseFrame < 50) return;
            switch (mode)
            {
                case GameMode.Attract:
                    StartMode(GameMode.Attract);
                    break;
                case GameMode.VsCpu:
                    if (screen != UiScreen.InGame) return;
                    if (sim.M.matchWinner == 0)
                    {
                        screen = UiScreen.StageClear;
                        bestStreak = Mathf.Max(bestStreak, ladderStage);
                    }
                    else
                    {
                        screen = UiScreen.GameOver;
                        bestStreak = Mathf.Max(bestStreak, ladderStage - 1);
                    }
                    PlayerPrefs.SetInt(BestKey, bestStreak); PlayerPrefs.Save();
                    menuIndex = 0;
                    audioMgr.Play(Sfx.UiOk);
                    break;
                case GameMode.Versus:
                    if (screen != UiScreen.InGame) return;
                    screen = UiScreen.Result; menuIndex = 0;
                    break;
            }
        }

        // ------------------------------------------------------------ 事件 → 表現
        void ProcessEvents()
        {
            foreach (var e in sim.Events)
            {
                int who = Mathf.Clamp(e.who, 0, 1);
                Vector3 dir = sim.F[who].facing;
                switch (e.type)
                {
                    case EvType.Hit:
                        fx.HitSpark(e.pos, dir, e.strength, false);
                        audioMgr.Play(e.strength >= 7 ? Sfx.HitHeavy : Sfx.HitLight, e.strength >= 7 ? 1f : 0.8f);
                        cam.Shake(0.02f + e.strength * 0.012f);
                        cam.Impact(e.pos, who, e.strength);
                        break;
                    case EvType.Counter:
                        fx.HitSpark(e.pos, dir, 8, true);
                        audioMgr.Play(Sfx.Counter, 0.7f, 0f);
                        hud.Callout(who, "反擊！", new Color(1f, 0.35f, 0.25f));
                        cam.Impact(e.pos, who, 10);
                        break;
                    case EvType.Block:
                        fx.BlockSpark(e.pos, dir, false);
                        audioMgr.Play(Sfx.Block, 0.6f);
                        break;
                    case EvType.JustGuard:
                        fx.BlockSpark(e.pos, dir, true);
                        audioMgr.Play(Sfx.JustGuard, 0.8f, 0f);
                        hud.Callout(1 - who, "精準防禦！", new Color(0.7f, 0.95f, 1f));
                        break;
                    case EvType.Whiff:
                        audioMgr.Play(e.strength >= 7 ? Sfx.WhooshHeavy : Sfx.Whoosh, 0.45f, 0.12f);
                        break;
                    case EvType.Launch:
                        audioMgr.Play(Sfx.Launch, 0.8f);
                        hud.Callout(who, "浮空！", new Color(1f, 0.8f, 0.3f));
                        break;
                    case EvType.WallSplat:
                        fx.WallImpact(e.pos, -sim.F[1 - who].facing);
                        audioMgr.Play(Sfx.Wall, 0.9f);
                        cam.Shake(0.12f);
                        hud.Callout(who, "撞牆！", new Color(1f, 0.6f, 0.2f));
                        break;
                    case EvType.Knockdown:
                        fx.Dust(e.pos, 1f);
                        audioMgr.Play(Sfx.Land, 0.8f);
                        break;
                    case EvType.ThrowStart:
                        audioMgr.Play(Sfx.Whoosh, 0.6f);
                        break;
                    case EvType.ThrowHit:
                        fx.HitSpark(e.pos, dir, 8, false);
                        fx.Dust(e.pos - Vector3.up * 0.4f, 1.3f);
                        audioMgr.Play(Sfx.Throw);
                        audioMgr.Play(Sfx.HitHeavy, 0.7f);
                        cam.Shake(0.15f);
                        break;
                    case EvType.ThrowTech:
                        fx.Ring(e.pos, sim.F[0].facing, new Color(1f, 1f, 1f, 0.8f), 0.2f, 1.4f, 0.25f);
                        audioMgr.Play(Sfx.Tech);
                        hud.Callout(who, "拆投！", Color.white);
                        break;
                    case EvType.OdBurst:
                        fx.Burst(sim.F[who].pos + Vector3.up * 0.1f, who == 0 ? new Color(0.4f, 1.2f, 3f, 0.8f) : new Color(3f, 1f, 0.3f, 0.8f));
                        audioMgr.Play(Sfx.OdBurst, 1f, 0f);
                        cam.Shake(0.2f);
                        hud.Callout(who, "爆氣！", new Color(1f, 0.5f, 1f));
                        break;
                    case EvType.SuperFlash:
                        audioMgr.Play(Sfx.Super, 1f, 0f);
                        cam.Focus(who, 0.5f);
                        hud.Callout(who, "家法伺候！！", new Color(1f, 0.75f, 0.3f));
                        break;
                    case EvType.ProjectileSpawn:
                        audioMgr.Play(Sfx.Projectile, 0.8f);
                        break;
                    case EvType.ProjectileClash:
                        fx.HitSpark(e.pos, Vector3.up, 6, false);
                        audioMgr.Play(Sfx.Clash, 0.8f);
                        break;
                    case EvType.GuardBreak:
                        fx.Ring(e.pos, sim.F[who].facing, new Color(3f, 0.6f, 0.3f, 0.9f), 0.3f, 2.4f, 0.35f);
                        audioMgr.Play(Sfx.GuardBreak);
                        hud.Callout(1 - who, "破防！", new Color(1f, 0.4f, 0.2f));
                        cam.Shake(0.12f);
                        break;
                    case EvType.Land:
                        audioMgr.Play(Sfx.Step, 0.5f);
                        break;
                    case EvType.Jump:
                    case EvType.Dash:
                        audioMgr.Play(Sfx.Step, 0.4f);
                        break;
                    case EvType.Sidestep:
                        audioMgr.Play(Sfx.Whoosh, 0.3f, 0.2f);
                        break;
                    case EvType.RoundStart:
                        if (!sim.Opt.training)
                        {
                            bool final = sim.F[0].roundWins == FC.RoundsToWin - 1 && sim.F[1].roundWins == FC.RoundsToWin - 1;
                            hud.ResetBars();
                            hud.Announce(final ? "最終回合" : "第 " + e.value + " 回合", Color.white, 1.2f);
                        }
                        break;
                    case EvType.Fight:
                        hud.Announce("開打！", new Color(1f, 0.85f, 0.3f), 1.0f);
                        audioMgr.Play(Sfx.Fight, 0.9f, 0f);
                        break;
                    case EvType.KO:
                        hud.Announce(sim.M.winner < 0 ? "雙倒！" : "擊倒！", new Color(1f, 0.3f, 0.25f), 2.2f);
                        audioMgr.Play(Sfx.KO, 1f, 0f);
                        cam.Shake(0.3f);
                        cam.KoZoom(1.6f);
                        break;
                    case EvType.TimeUp:
                        hud.Announce("時間到", Color.white, 2f);
                        break;
                    case EvType.Perfect:
                        hud.Announce2("完美勝利！");
                        break;
                    // ---- 家庭大亂鬥 ----
                    case EvType.ItemSpawn:
                        fx.Sparkle(e.pos + Vector3.up * 0.3f, (ItemType)e.value == ItemType.EnergyDrink ? new Color(0.7f, 2.2f, 0.5f, 1f) : new Color(1.5f, 1.3f, 0.5f, 1f));
                        audioMgr.Play(Sfx.Pickup, 0.4f);
                        break;
                    case EvType.EnergyDrink:
                        // 能量飲料：喝下去的瞬間綠光迸發 + 能量回復提示
                        fx.Sparkle(e.pos + Vector3.up * 0.4f, new Color(0.7f, 2.4f, 0.5f, 1f));
                        fx.Sparkle(sim.F[who].pos + Vector3.up * 1.0f, new Color(0.7f, 2.4f, 0.5f, 1f));
                        fx.Ring(sim.F[who].pos + Vector3.up * 0.05f, Vector3.up, new Color(0.6f, 2.2f, 0.4f, 0.8f), 0.2f, 1.4f, 0.35f);
                        audioMgr.Play(Sfx.Pickup, 1f);
                        audioMgr.Play(Sfx.OdBurst, 0.35f);
                        hud.Callout(who, e.value > 0 ? "能量飲料！能量 +" + (e.value * 100 / FC.MaxMeter) + "%" : "能量飲料！(能量已滿)", new Color(0.6f, 1f, 0.4f));
                        break;
                    case EvType.RemotePause:
                        // 遙控器暫停鍵：紅外線命中 → 對手被「暫停」
                        fx.Sparkle(e.pos, new Color(3f, 0.4f, 0.4f, 1f));
                        fx.Ring(e.pos, sim.F[1 - who].pos - sim.F[who].pos, new Color(2.6f, 0.3f, 0.3f, 0.8f), 0.1f, 0.9f, 0.25f);
                        audioMgr.Play(Sfx.Pickup, 0.9f);
                        if (e.value > 0) hud.Callout(1 - who, "⏸ 暫停！", new Color(1f, 0.45f, 0.45f));
                        else hud.Callout(who, "暫停無效", new Color(0.8f, 0.8f, 0.8f));
                        break;
                    case EvType.ItemPickup:
                        audioMgr.Play(Sfx.Pickup, 0.8f);
                        hud.Callout(who, "撿到" + Items.Get((ItemType)e.value).name + "！", new Color(1f, 0.9f, 0.4f));
                        break;
                    case EvType.ItemBreak:
                        fx.Debris(e.pos, new Color(0.7f, 0.7f, 0.7f), 10);
                        audioMgr.Play(Sfx.Crash, 0.7f);
                        hud.Callout(who, Items.Get((ItemType)e.value).name + "壞掉了！", new Color(0.8f, 0.8f, 0.8f));
                        break;
                    case EvType.ItemToss:
                        audioMgr.Play(Sfx.WhooshHeavy, 0.7f);
                        break;
                    case EvType.Armor:
                        fx.Ring(e.pos, sim.F[1 - who].facing, new Color(2.5f, 1.8f, 0.4f, 0.8f), 0.2f, 1.3f, 0.25f);
                        audioMgr.Play(Sfx.Armor, 0.8f);
                        hud.Callout(1 - who, "霸體！", new Color(1f, 0.8f, 0.3f));
                        break;
                    case EvType.Parry:
                        fx.BlockSpark(e.pos, sim.F[who].facing, true);
                        audioMgr.Play(Sfx.Clang, 1f, 0f);
                        hud.Callout(who, "老爸的威嚴！", new Color(1f, 0.85f, 0.4f));
                        cam.Shake(0.15f);
                        break;
                    case EvType.FakeCry:
                        fx.Tears(e.pos + Vector3.up * 0.4f);
                        audioMgr.Play(Sfx.Cry, 1f, 0f);
                        hud.Callout(who, "哇～～～！(假哭)", new Color(0.6f, 0.85f, 1f));
                        cam.Shake(0.2f);
                        break;
                    case EvType.Roar:
                        if (e.value == (int)MoveId.SelfieFlash)
                        {
                            fx.SoundWave(e.pos, sim.F[who].facing, new Color(2.5f, 2.5f, 2.4f, 1f));
                            audioMgr.Play(Sfx.Whistle, 0.7f, 0f);
                            hud.Callout(who, "來～自拍一張！", new Color(1f, 0.95f, 0.6f));
                            cam.Shake(0.06f);
                        }
                        else
                        {
                            fx.SoundWave(e.pos, sim.F[who].facing, new Color(1.5f, 0.6f, 1.2f, 1f));
                            audioMgr.Play(Sfx.Roar, 1f, 0f);
                            hud.Callout(who, "河東獅吼！", new Color(1f, 0.5f, 0.8f));
                            cam.Shake(0.12f);
                        }
                        break;
                    case EvType.Tattle:
                        audioMgr.Play(Sfx.Whistle, 0.9f, 0f);
                        hud.Callout(who, "我要跟媽媽講！", new Color(0.8f, 0.6f, 1f));
                        hud.Callout(1 - who, e.value == 0 ? "方向反轉 5 秒！" : "無法防禦 3 秒！", new Color(1f, 0.4f, 0.6f));
                        break;
                    case EvType.Dizzy:
                        hud.Callout(1 - who, "暈眩！", new Color(1f, 0.9f, 0.3f));
                        break;
                    case EvType.LegoSpawn:
                        fx.Sparkle(e.pos + Vector3.up * 0.1f, new Color(1.5f, 0.4f, 0.3f, 1f));
                        audioMgr.Play(Sfx.Clash, 0.4f, 0.2f);
                        if (e.who < 0) hud.Announce2("玩具箱倒了！小心樂高！", 1.4f);
                        break;
                    case EvType.LegoStep:
                        audioMgr.Play(Sfx.Ouch, 1f, 0.1f);
                        hud.Callout(who, "踩到樂高！好痛！", new Color(1f, 0.5f, 0.4f));
                        break;
                    case EvType.PropBreak:
                        {
                            var props = sim.StageData.props;
                            fx.Debris(e.pos, new Color(0.6f, 0.45f, 0.3f));
                            audioMgr.Play(Sfx.Crash, 1f);
                            cam.Shake(0.25f);
                            string pn = e.value >= 0 && e.value < props.Length ? props[e.value].name : "家具";
                            hud.Callout(who, "撞壞" + pn + "！追擊機會！", new Color(1f, 0.6f, 0.2f));
                        }
                        break;
                    case EvType.Reflect:
                        fx.HitSpark(e.pos, sim.F[who].facing, 6, false);
                        audioMgr.Play(Sfx.Clang, 1f, 0f);
                        hud.Callout(who, "鍋子反彈！", new Color(0.8f, 0.9f, 1f));
                        break;
                }
            }
        }

        // ------------------------------------------------------------ 輸入：選單/系統鍵
        static bool Pressed(Keyboard kb, params Key[] keys)
        {
            if (kb == null) return false;
            foreach (var k in keys) if (kb[k].wasPressedThisFrame) return true;
            return false;
        }

        /// <summary>關閉中文輸入法 (注音/倉頡…)，否則字母鍵會被輸入法攔截，造成按鍵沒反應。</summary>
        static void DisableIme()
        {
            var kb = Keyboard.current;
            if (kb != null) kb.SetIMEEnabled(false);
        }

        void OnApplicationQuit() => DisplaySettings.SaveOnQuit();

        void OnApplicationFocus(bool focus) { if (focus) DisableIme(); }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern short GetKeyState(int key);
        public static bool NumLockOff()
        {
            try { return (GetKeyState(0x90) & 1) == 0; } catch { return false; }
        }
#else
        public static bool NumLockOff() => false;
#endif

        void HandleKeys()
        {
            var kb = Keyboard.current;
            // Alt+Enter：任何畫面都能切換視窗 / 全螢幕 (這一下 Enter 不能再當成選單確定)
            if (kb != null && kb.altKey.isPressed && Pressed(kb, Key.Enter, Key.NumpadEnter))
            {
                DisplaySettings.Toggle();
                hud.Toast("畫面：" + DisplaySettings.Describe() + "　(Alt+Enter 切換)");
                return;
            }
            if (screen == UiScreen.WeatherKey) { HandleKeyEntry(kb); return; }   // 打字中：其他快捷鍵都不作用
            HandleWeatherKeys(kb);
            if (Pressed(kb, Key.F7) && kb.shiftKey.isPressed) dbg.show = !dbg.show;   // 開發用：判定框 (Shift+F7)
            if (Pressed(kb, Key.F9))
            {
                cam.dynamicMode = !cam.dynamicMode;
                hud.Callout(0, cam.dynamicMode ? "鏡頭：動態運鏡" : "鏡頭：固定側視", Color.white);
            }
            if (Pressed(kb, Key.F8)) showFrameData = !showFrameData;

            if (screen == UiScreen.CharSelect) { HandleCharSelect(kb); return; }
            if (mode == GameMode.Training && screen == UiScreen.InGame)
            {
                if (Pressed(kb, Key.F10))
                {
                    dummy.mode = (DummyMode)(((int)dummy.mode + 1) % 5);
                    hud.Callout(1, "木樁：" + TrainingDummy.ModeName(dummy.mode), Color.white);
                }
                if (Pressed(kb, Key.F11)) { saved = sim.Save(saved); hud.Callout(0, "已存檔", Color.white); }
                if (Pressed(kb, Key.F12) && saved != null) { sim.Load(saved); hud.Callout(0, "已讀檔", Color.white); }
            }

            bool up = Pressed(kb, Key.W, Key.UpArrow);
            bool down = Pressed(kb, Key.S, Key.DownArrow);
            bool ok = Pressed(kb, Key.Enter, Key.NumpadEnter, Key.Space);
            bool okAlt = Pressed(kb, Key.U);
            bool back = Pressed(kb, Key.Escape, Key.Backspace);
            bool startBtn = Pressed(kb, Key.Escape);

            switch (screen)
            {
                case UiScreen.InGame:
                    if (startBtn) { screen = UiScreen.Paused; menuIndex = 0; audioMgr.Play(Sfx.UiMove); }
                    else if (mode == GameMode.Tutorial && Pressed(kb, Key.Enter, Key.NumpadEnter))
                    {
                        audioMgr.Play(Sfx.UiOk);
                        if (tutorial.finished) GoTitle(); else tutorial.Skip(sim);
                    }
                    return;
                case UiScreen.Controls:
                    HandleGuideKeys(kb, back);
                    return;
                case UiScreen.Paused:
                    if (startBtn) { screen = UiScreen.InGame; return; }
                    break;
                case UiScreen.Weather:
                    if (back) { CloseWeather(); return; }
                    break;
                case UiScreen.Display:
                    if (back) { CloseDisplay(); return; }
                    if (Pressed(kb, Key.A, Key.LeftArrow)) ChangeDisplay(-1);
                    if (Pressed(kb, Key.D, Key.RightArrow)) ChangeDisplay(1);
                    break;
            }
            int n = MenuItems().Length;
            if (n == 0) return;
            if (up) { menuIndex = (menuIndex + n - 1) % n; audioMgr.Play(Sfx.UiMove, 0.6f, 0); }
            if (down) { menuIndex = (menuIndex + 1) % n; audioMgr.Play(Sfx.UiMove, 0.6f, 0); }
            // 「天氣來源」也可以用左右鍵切換
            if (Pressed(kb, Key.A, Key.D, Key.LeftArrow, Key.RightArrow) && menuIndex < n && MenuItems()[menuIndex] == WeatherItem)
            {
                audioMgr.Play(Sfx.UiMove, 0.6f, 0);
                ToggleWeatherSource();
            }
            bool resultScreen = screen == UiScreen.StageClear || screen == UiScreen.GameOver || screen == UiScreen.Result;
            if (resultScreen && screenTimer < 1.0f) return;   // 避免連打攻擊鍵誤觸
            if (ok || okAlt) MenuConfirm();
        }

        /// <summary>
        /// 課堂 Demo 天氣切換 (全部用真實天氣)：F1 晴天、F2 雨天、F3 高溫、F4 寒流、F6 強風 → 找全台現在真的是這種天氣的地點；
        /// F7 自動輪播 (每隔一段時間換一種)；F5 回到本地 (預設桃園市龜山區) 即時天氣。
        /// 對戰中按下也會立刻生效 (場景物理、視覺、戰鬥數值一起更新)。
        /// </summary>
        void HandleWeatherKeys(Keyboard kb)
        {
            if (kb == null || weather == null) return;
            if (Pressed(kb, Key.F1)) DemoWeather(DemoKind.Clear);
            else if (Pressed(kb, Key.F2)) DemoWeather(DemoKind.Rain);
            else if (Pressed(kb, Key.F3)) DemoWeather(DemoKind.Hot);
            else if (Pressed(kb, Key.F4)) DemoWeather(DemoKind.Cold);
            else if (Pressed(kb, Key.F6)) DemoWeather(DemoKind.Windy);
            else if (Pressed(kb, Key.F7) && !kb.shiftKey.isPressed)
            {
                audioMgr.Play(Sfx.UiOk, 0.8f, 0);
                weather.ToggleAutoCycle();
            }
            else if (Pressed(kb, Key.F5))
            {
                weather.ClearOverride();
                audioMgr.Play(Sfx.UiOk, 0.8f, 0);
                hud.Toast("回到 " + weather.HomeLabel, 3.2f);
            }
        }

        void DemoWeather(DemoKind kind)
        {
            audioMgr.Play(Sfx.UiOk, 0.8f, 0);
            weather.RequestDemo(kind);
        }

        string WeatherItem => "天氣來源：◀ " + (weather != null && weather.OfflineMode ? "離線" : "即時天氣") + " ▶";

        /// <summary>選單「天氣來源」：即時天氣 ⇄ 離線 (不連線、固定舒適晴天)。</summary>
        void ToggleWeatherSource()
        {
            if (weather == null) return;
            weather.SetOfflineMode(!weather.OfflineMode);
            hud.Toast(weather.OfflineMode ? "離線模式：不連線，固定舒適晴天 (F1~F6 可切換模擬天氣)" : "即時天氣：使用現在的真實天氣", 3.2f);
        }

        public string[] MenuItems()
        {
            switch (screen)
            {
                case UiScreen.Title: return new[] { "教學模式 (新手推薦)", "單人挑戰 (對戰電腦連勝)", "雙人對戰 (同機)", "訓練模式", "操作說明", "天氣設定", "畫面設定", "離開遊戲" };
                case UiScreen.Paused: return new[] { "繼續", "重新開始", "操作說明", "天氣設定", "畫面設定", "回主選單" };
                case UiScreen.Weather:
                    return new[] { WeatherItem, "氣象署授權碼：" + (weather.Config.HasKey ? "已設定 (" + weather.Config.KeySource + ")" : "未設定，按這裡輸入"), "清除遊戲內輸入的授權碼", "返回" };
                case UiScreen.WeatherKey:
                    return new[] { "貼上 (Ctrl+V)", weather.Verifying ? "驗證中…" : "驗證並使用", "全部清除 (Delete)", "返回 (Esc)" };
                case UiScreen.Display:
                    return new[]
                    {
                        "顯示模式：◀ " + DisplaySettings.ModeName(DisplaySettings.PendingMode) + " ▶",
                        DisplaySettings.CanChangeSize ? "解析度：◀ " + DisplaySettings.PendingSizeText + " ▶"
                                                      : "解析度：" + DisplaySettings.PendingSizeText + " (跟隨螢幕)",
                        DisplaySettings.Dirty ? "套用" : "套用 (目前設定)",
                        "返回"
                    };
                case UiScreen.StageClear: return new[] { $"挑戰下一場 (電腦 等級{ladderStage + 1})", "回主選單" };
                case UiScreen.GameOver: return new[] { "重新挑戰 (從 Lv.1 開始)", "回主選單" };
                case UiScreen.Result: return new[] { "再戰一場", "重新選角", "回主選單" };
            }
            return System.Array.Empty<string>();
        }

        // ------------------------------------------------------------ 天氣設定
        void OpenWeather(UiScreen from)
        {
            weatherReturn = from;
            screen = UiScreen.Weather;
            menuIndex = 0;
        }

        void CloseWeather()
        {
            audioMgr.Play(Sfx.UiMove);
            screen = weatherReturn;
            menuIndex = System.Array.IndexOf(MenuItems(), "天氣設定");
        }

        // 輸入授權碼：畫面只顯示遮罩，離開就清掉，不寫進 Log
        string keyEntry = "";
        public string keyMessage = "";
        public int KeyLength => keyEntry.Length;
        Keyboard typingKb;

        void OpenKeyEntry()
        {
            keyEntry = ""; keyMessage = "";
            screen = UiScreen.WeatherKey;
            menuIndex = 0;
            typingKb = Keyboard.current;
            if (typingKb != null) typingKb.onTextInput += OnKeyChar;
        }

        void CloseKeyEntry()
        {
            if (typingKb != null) typingKb.onTextInput -= OnKeyChar;
            typingKb = null;
            keyEntry = ""; keyMessage = "";
            screen = UiScreen.Weather;
            menuIndex = 1;
        }

        void OnKeyChar(char c)
        {
            if (screen != UiScreen.WeatherKey || weather.Verifying || char.IsControl(c)) return;
            string s = WeatherAPIConfig.CleanKey(c.ToString());
            if (s.Length == 0 || keyEntry.Length >= 64) return;
            keyEntry += s; keyMessage = ""; menuIndex = 1;
        }

        void PasteKey() => SetKeyText(GUIUtility.systemCopyBuffer);

        void SetKeyText(string raw)
        {
            if (weather.Verifying) return;
            string s = WeatherAPIConfig.CleanKey(raw);
            if (s.Length == 0) { keyMessage = "剪貼簿裡沒有授權碼，請先複製再貼上"; return; }
            keyEntry = s; keyMessage = ""; menuIndex = 1;
        }

        void SubmitKey()
        {
            if (weather.Verifying) return;
            keyMessage = "正在向中央氣象署驗證…";
            weather.UseKey(keyEntry, (ok, msg) =>
            {
                if (ok)
                {
                    if (screen == UiScreen.WeatherKey) CloseKeyEntry();
                    hud.Toast(msg, 4f);
                }
                else if (screen == UiScreen.WeatherKey) keyMessage = msg;
                else hud.Toast(msg, 4f);
            });
        }

        void HandleKeyEntry(Keyboard kb)
        {
            if (kb == null) return;
            if (Pressed(kb, Key.Escape)) { audioMgr.Play(Sfx.UiMove); CloseKeyEntry(); return; }
            if (kb.ctrlKey.isPressed && Pressed(kb, Key.V)) { PasteKey(); return; }
            if (weather.Verifying) return;
            if (Pressed(kb, Key.Delete)) { keyEntry = ""; keyMessage = ""; menuIndex = 0; }
            if (Pressed(kb, Key.Backspace) && keyEntry.Length > 0) { keyEntry = keyEntry.Substring(0, keyEntry.Length - 1); keyMessage = ""; }
            int n = MenuItems().Length;
            if (Pressed(kb, Key.UpArrow)) { menuIndex = (menuIndex + n - 1) % n; audioMgr.Play(Sfx.UiMove, 0.6f, 0); }
            if (Pressed(kb, Key.DownArrow)) { menuIndex = (menuIndex + 1) % n; audioMgr.Play(Sfx.UiMove, 0.6f, 0); }
            if (Pressed(kb, Key.Enter, Key.NumpadEnter)) MenuConfirm();
        }

        // ------------------------------------------------------------ 畫面設定
        void OpenDisplay(UiScreen from)
        {
            displayReturn = from;
            DisplaySettings.BeginEdit();
            screen = UiScreen.Display;
            menuIndex = 0;
        }

        void CloseDisplay()
        {
            audioMgr.Play(Sfx.UiMove);
            screen = displayReturn;
            menuIndex = System.Array.IndexOf(MenuItems(), "畫面設定");
        }

        /// <summary>左右鍵 (或點選該列) 改顯示模式 / 解析度；按「套用」才生效。</summary>
        void ChangeDisplay(int dir)
        {
            if (menuIndex == 0) DisplaySettings.ChangeMode(dir);
            else if (menuIndex == 1 && DisplaySettings.CanChangeSize) DisplaySettings.ChangeSize(dir);
            else return;
            audioMgr.Play(Sfx.UiMove, 0.6f, 0);
        }

        void OpenGuide(UiScreen from, int tab)
        {
            controlsReturn = from;
            screen = UiScreen.Controls;
            SetGuideTab(tab);
        }

        public void SetGuideTab(int tab)
        {
            int n = Guide.Pages.Length;
            tab = ((tab % n) + n) % n;
            if (tab != guideTab) audioMgr.Play(Sfx.UiMove, 0.6f, 0);
            guideTab = tab;
            guideScroll = 0f;
        }

        /// <summary>操作說明：A/D、←/→ 切換分頁；W/S、↑/↓ 捲動；數字鍵 1~8 直接跳分頁。</summary>
        void HandleGuideKeys(Keyboard kb, bool back)
        {
            if (kb == null) return;
            if (back) { MenuBack(); return; }
            if (Pressed(kb, Key.A, Key.LeftArrow, Key.Q)) SetGuideTab(guideTab - 1);
            if (Pressed(kb, Key.D, Key.RightArrow, Key.E, Key.Tab)) SetGuideTab(guideTab + 1);
            Key[] digits = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };
            for (int i = 0; i < digits.Length && i < Guide.Pages.Length; i++)
                if (Pressed(kb, digits[i])) SetGuideTab(i);
            float speed = 1100f * Time.unscaledDeltaTime;
            if (kb.wKey.isPressed || kb.upArrowKey.isPressed) guideScroll -= speed;
            if (kb.sKey.isPressed || kb.downArrowKey.isPressed) guideScroll += speed;
            if (Pressed(kb, Key.PageDown, Key.Space)) guideScroll += 600f;
            if (Pressed(kb, Key.PageUp)) guideScroll -= 600f;
            if (Pressed(kb, Key.Home)) guideScroll = 0f;
            if (guideScroll < 0f) guideScroll = 0f;   // 上限由 Hud 依內容高度限制
        }

        public void MenuBack()
        {
            audioMgr.Play(Sfx.UiMove);
            screen = controlsReturn;
            menuIndex = 0;
        }

        public void MenuConfirm()
        {
            audioMgr.Play(Sfx.UiOk, 0.8f, 0);
            switch (screen)
            {
                case UiScreen.Title:
                    switch (menuIndex)
                    {
                        case 0: StartMode(GameMode.Tutorial); break;
                        case 1: ladderStage = 1; OpenCharSelect(GameMode.VsCpu); break;
                        case 2: OpenCharSelect(GameMode.Versus); break;
                        case 3: OpenCharSelect(GameMode.Training); break;
                        case 4: OpenGuide(UiScreen.Title, 0); break;
                        case 5: OpenWeather(UiScreen.Title); break;
                        case 6: OpenDisplay(UiScreen.Title); break;
                        case 7:
#if UNITY_EDITOR
                            UnityEditor.EditorApplication.isPlaying = false;
#else
                            Application.Quit();
#endif
                            break;
                    }
                    break;
                case UiScreen.Paused:
                    switch (menuIndex)
                    {
                        case 0: screen = UiScreen.InGame; break;
                        case 1: StartMode(mode); break;
                        case 2: OpenGuide(UiScreen.Paused, Guide.PageOf(sim.Chars[0])); break;   // 對戰中：直接打開自己角色的分頁
                        case 3: OpenWeather(UiScreen.Paused); break;
                        case 4: OpenDisplay(UiScreen.Paused); break;
                        case 5: GoTitle(); break;
                    }
                    break;
                case UiScreen.Weather:
                    switch (menuIndex)
                    {
                        case 0: ToggleWeatherSource(); break;
                        case 1: OpenKeyEntry(); break;
                        case 2:
                            if (string.IsNullOrEmpty(weather.Config.PlayerKey)) { hud.Toast("目前沒有在遊戲內輸入授權碼"); break; }
                            weather.ClearKey();
                            hud.Toast("已清除這台電腦上的授權碼", 3.2f);
                            break;
                        case 3: CloseWeather(); break;
                    }
                    break;
                case UiScreen.WeatherKey:
                    switch (menuIndex)
                    {
                        case 0: PasteKey(); break;
                        case 1: SubmitKey(); break;
                        case 2: keyEntry = ""; keyMessage = ""; menuIndex = 0; break;
                        case 3: CloseKeyEntry(); break;
                    }
                    break;
                case UiScreen.Display:
                    switch (menuIndex)
                    {
                        case 0: case 1: ChangeDisplay(1); break;
                        case 2:
                            DisplaySettings.ApplyPending();
                            hud.Toast("畫面：" + DisplaySettings.Describe());
                            break;
                        case 3: CloseDisplay(); break;
                    }
                    break;
                case UiScreen.StageClear:
                    if (menuIndex == 0) { ladderStage++; StartMode(GameMode.VsCpu); }
                    else GoTitle();
                    break;
                case UiScreen.GameOver:
                    if (menuIndex == 0) { ladderStage = 1; OpenCharSelect(GameMode.VsCpu); }
                    else GoTitle();
                    break;
                case UiScreen.Result:
                    if (menuIndex == 0) StartMode(GameMode.Versus);
                    else if (menuIndex == 1) OpenCharSelect(GameMode.Versus);
                    else GoTitle();
                    break;
            }
        }

        public string ModeInfo()
        {
            switch (mode)
            {
                case GameMode.VsCpu: return $"第 {ladderStage} 關 {sim.StageData.name}　連勝 {ladderStage - 1}　最佳 {bestStreak}";
                case GameMode.Versus: return "同機雙人對戰　" + sim.StageData.name;
                case GameMode.Training: return $"訓練模式　木樁：{TrainingDummy.ModeName(dummy.mode)} (F10)　F11 存檔 / F12 讀檔";
                case GameMode.Attract: return "展示模式";
                case GameMode.Tutorial: return "教學模式";
            }
            return "";
        }

        public string HintLine()
        {
            string warn = mode == GameMode.Versus && NumLockOff() ? "　<!> 請開啟 NumLock，2P 數字鍵才有反應" : "";
            return "Esc 暫停 / 操作說明" + warn;
        }

        void OnGUI()
        {
            hud.Draw();
        }
    }
}
