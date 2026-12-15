using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace ApexStrike
{
    /// <summary>
    /// 真實氣象串接 (中央氣象署 Open Data，需要授權碼，見 WeatherAPIConfig)。
    /// - 一次請求取得全台所有自動氣象站的即時觀測 (O-A0001-001)
    /// - 本地天氣 (預設桃園市龜山區)：挑目標鄉鎮的測站
    /// - 展示切換 (F1 晴天 / F2 雨天 / F3 高溫 / F4 寒流 / F6 強風)：從全台測站中
    ///   挑出「現在真的是這種天氣」的地方，套用它的真實資料；全台都沒有時改用最接近的地點並說明
    /// - 沒有授權碼：不連線，直接進離線預設模式並提示要設定授權碼
    /// - 自動輪播 (F7)：每隔一段時間 (預設 30 秒) 自動換成另一種全台真實天氣，只輪播現在真的存在的天氣
    /// - 設定檔：Assets/StreamingAssets/WeatherAPIConfig.json (已加入 .gitignore，不會進 Git)
    /// - 非同步請求 (UnityWebRequest + Coroutine)，不卡主執行緒
    /// - 斷線容錯：逾時 / 無網路 / 解析失敗 → 「舒適晴天」並標示 [離線預設模式]；展示切換改用標明「離線模擬」的天氣
    /// </summary>
    public class WeatherAPIManager : MonoBehaviour
    {
        public const string ConfigFileName = "WeatherAPIConfig.json";

        public WeatherAPIConfig Config { get; private set; }
        public WeatherData Current { get; private set; }        // 目前套用中的天氣 (可能是展示切換)
        public WeatherData Live { get; private set; }           // 本地 (龜山區) 最近一次真實資料 (或離線預設)
        public WeatherSource Source { get; private set; } = WeatherSource.Loading;
        public bool HasLiveData { get; private set; }
        public bool Fetching { get; private set; }
        public string Status { get; private set; } = "連線中…";
        public string OverrideName { get; private set; }
        public string ConfigPath { get; private set; }
        public string Provider => "中央氣象署";
        public const string NoKeyMessage = "需要中央氣象署授權碼 (環境變數 CWA_API_KEY 或設定檔 ApiKey)";

        /// <summary>天氣資料改變 (API 回來、展示切換) 時觸發。</summary>
        public event System.Action Changed;
        /// <summary>給玩家看的提示 (例如「宜蘭縣蘇澳鎮 現在真的在下雨」)。</summary>
        public event System.Action<string> Notice;

        float lastFetch = -99999f;

        // ------------------------------------------------------------ 全台即時天氣
        public List<WeatherData> Scan { get; private set; }
        public bool Scanning { get; private set; }
        float lastScan = -99999f;
        string scanError;
        int demoSerial;

        // ------------------------------------------------------------ 自動輪播
        public bool AutoCycle { get; private set; }
        public float CycleRemaining => AutoCycle ? Mathf.Max(0f, cycleT) : 0f;
        float cycleT;
        int cycleIdx;           // 0 = 本地即時，1~5 = DemoKind + 1
        bool cycleBusy;
        const int CycleSlots = 6;

        void Awake()
        {
            LoadConfig();
            var d = WeatherData.ComfortDefault;
            d.Location = Config.HomePlace.Display;
            Live = d; Current = d;
        }

        void Start()
        {
            Refresh(true);
            if (Config.AutoCycleOnStart) SetAutoCycle(true, false);
        }

        void Update()
        {
            // 本地天氣定期更新 (預設 10 分鐘)；展示切換期間也會在背景更新
            if (!Fetching && Time.unscaledTime - lastFetch > Mathf.Max(1, Config.RefreshMinutes) * 60f) Refresh(true);
            if (AutoCycle && !cycleBusy)
            {
                cycleT -= Time.unscaledDeltaTime;
                if (cycleT <= 0f) StartCoroutine(CycleNext());
            }
        }

        float RefreshSeconds => Mathf.Max(1, Config.RefreshMinutes) * 60f;

        // ------------------------------------------------------------ 設定檔
        void LoadConfig()
        {
            Config = new WeatherAPIConfig();
            ConfigPath = Path.Combine(Application.streamingAssetsPath, ConfigFileName);
            try
            {
                if (File.Exists(ConfigPath))
                {
                    Config.ConfigVersion = 0;   // 舊版設定檔沒有這個欄位 → 保持 0 → 需要升級
                    JsonUtility.FromJsonOverwrite(File.ReadAllText(ConfigPath), Config);
                    if (Config.Migrate())
                    {
#if UNITY_EDITOR
                        File.WriteAllText(ConfigPath, JsonUtility.ToJson(Config, true));
                        Debug.Log("[天氣] 設定檔已升級：預設地點改為 " + Config.TargetLocation + "，新增自動輪播設定。");
#endif
                    }
                }
#if UNITY_EDITOR
                else
                {
                    // 第一次執行：自動產生設定檔 (此檔已被 .gitignore 排除)
                    Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
                    File.WriteAllText(ConfigPath, JsonUtility.ToJson(Config, true));
                    Debug.Log("[天氣] 已建立氣象設定檔：" + ConfigPath);
                }
#endif
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("[天氣] 讀取氣象設定檔失敗，改用預設值：" + ex.Message);
            }
            if (string.IsNullOrWhiteSpace(Config.TargetLocation)) Config.TargetLocation = TaiwanPlaces.DefaultName;
        }

        // ------------------------------------------------------------ 本地天氣
        /// <summary>抓取本地即時資料。force = false 時，資料還新鮮就不重抓。</summary>
        public void Refresh(bool force = false)
        {
            if (Fetching) return;
            if (!force && HasLiveData && Time.unscaledTime - lastFetch < RefreshSeconds) return;
            StartCoroutine(Fetch());
        }

        IEnumerator Fetch()
        {
            Fetching = true;
            lastFetch = Time.unscaledTime;
            if (!Config.HasKey)
            {
                GoOffline(NoKeyMessage);
                scanError = NoKeyMessage;
                Fetching = false;
                yield break;
            }
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                GoOffline("沒有網路連線");
                scanError = "沒有網路連線";
                Fetching = false;
                yield break;
            }
            if (!HasLiveData && Source != WeatherSource.DemoOverride) { Source = WeatherSource.Loading; Status = "連線中…"; Changed?.Invoke(); }

            using (var req = UnityWebRequest.Get(Config.BuildUrl()))
            {
                req.timeout = Mathf.Clamp(Config.TimeoutSeconds, 3, 60);
                yield return req.SendWebRequest();
                lastFetch = Time.unscaledTime;

                WeatherData w = default;
                List<WeatherData> all = null;
                string err = null;
                bool ok = req.result == UnityWebRequest.Result.Success;
                if (!ok) err = ErrorText(req);   // 注意：只記錄錯誤種類，絕不輸出含金鑰的網址
                else ok = CwaParser.TryParseAll(req.downloadHandler.text, Config.TargetLocation, out w, out all, out err);

                if (ok)
                {
                    Live = w;
                    HasLiveData = true;
                    Scan = all;
                    lastScan = Time.unscaledTime;
                    scanError = null;
                    Status = err ?? ("即時資料 (" + Provider + ")");
                    Debug.Log($"[天氣] {Provider} 即時資料：{w.Location} {w.StationName}站 {w.Temperature:0.0}°C，全台 {all.Count} 個測站");
                    if (Source != WeatherSource.DemoOverride) { Source = WeatherSource.Live; Current = w; }
                    Changed?.Invoke();
                }
                else
                {
                    scanError = err;
                    GoOffline(req.result == UnityWebRequest.Result.Success ? "資料解析失敗：" + err : err);
                }
            }
            Fetching = false;
        }

        static string ErrorText(UnityWebRequest req)
        {
            if (req.responseCode == 401 || req.responseCode == 403) return "授權碼無效";
            if (req.responseCode == 429) return "查詢太頻繁，請稍後再試";
            if (req.result == UnityWebRequest.Result.ConnectionError)
                return (req.error ?? "").ToLowerInvariant().Contains("timeout") ? "連線逾時" : "無法連線";
            return "伺服器錯誤 (" + req.responseCode + ")";
        }

        void GoOffline(string why)
        {
            if (HasLiveData)
            {
                // 之前抓到過真實資料：沿用上次資料，只更新狀態文字
                Status = "更新失敗 (" + why + ")，沿用上次資料";
            }
            else
            {
                var d = WeatherData.ComfortDefault;
                d.Location = Config.HomePlace.Display;
                Live = d;
                Status = why;
                if (Source != WeatherSource.DemoOverride) { Source = WeatherSource.Offline; Current = d; }
                Debug.Log("[天氣] 離線預設模式：" + why);
            }
            Changed?.Invoke();
        }

        // ------------------------------------------------------------ 全台即時天氣 (展示切換用)
        bool ScanFresh => Scan != null && Scan.Count > 0 && Time.unscaledTime - lastScan < RefreshSeconds;

        /// <summary>全台測站資料和本地天氣是同一次請求；過期了就重抓一次。</summary>
        IEnumerator EnsureScan()
        {
            if (ScanFresh) yield break;
            if (!Fetching) StartCoroutine(Fetch());
            Scanning = true;
            while (Fetching) yield return null;
            Scanning = false;
            if (!ScanFresh && scanError != null) Debug.Log("[天氣] 全台即時天氣查詢失敗：" + scanError);
        }

        /// <summary>展示切換：找一個現在真的是這種天氣的台灣地點 (F1 晴天 / F2 雨天 / F3 高溫 / F4 寒流 / F6 強風)。</summary>
        public void RequestDemo(DemoKind kind)
        {
            if (AutoCycle) AutoCycle = false;   // 手動切換時停止自動輪播
            StartCoroutine(DemoRoutine(kind, ++demoSerial));
        }

        IEnumerator DemoRoutine(DemoKind kind, int serial)
        {
            if (!ScanFresh) Notice?.Invoke("正在搜尋全台" + RealWeatherPicker.KindName(kind) + "的地點…");
            yield return EnsureScan();
            if (serial != demoSerial) yield break;   // 期間又按了別的天氣，以最後一次為準
            if (Scan == null || Scan.Count == 0)
            {
                ApplySimulated(kind);
                cycleIdx = (int)kind + 1;
                Notice?.Invoke("無法取得全台即時天氣 (" + scanError + ")，暫時改用模擬天氣");
                yield break;
            }
            var pick = RealWeatherPicker.Pick(Scan, kind);
            ApplyPick(kind, pick);
            cycleIdx = (int)kind + 1;   // 之後開自動輪播就從這裡接著輪
            Notice?.Invoke(pick.note);
        }

        void ApplyPick(DemoKind kind, DemoPick pick)
        {
            SetOverride(pick.weather, RealWeatherPicker.KindName(kind) + (pick.exact ? "" : " (最接近)"));
        }

        void ApplySimulated(DemoKind kind)
        {
            var w = SimulatedPreset(kind);
            w.Location = Config.HomePlace.Display;
            SetOverride(w, RealWeatherPicker.KindName(kind) + " (離線模擬)");
        }

        static WeatherData SimulatedPreset(DemoKind k)
        {
            switch (k)
            {
                case DemoKind.Rain: return WeatherRules.Preset(WeatherCondition.Rain);
                case DemoKind.Hot: return WeatherRules.Preset(WeatherCondition.HeatWave);
                case DemoKind.Cold: return WeatherRules.Preset(WeatherCondition.ColdWave);
                case DemoKind.Windy: return WeatherRules.Preset(WeatherCondition.Cloudy, true);
            }
            return WeatherRules.Preset(WeatherCondition.Clear);
        }

        // ------------------------------------------------------------ 自動輪播
        /// <summary>F7：開 / 關自動輪播。</summary>
        public void ToggleAutoCycle() => SetAutoCycle(!AutoCycle, true);

        void SetAutoCycle(bool on, bool announce)
        {
            AutoCycle = on;
            demoSerial++;
            if (on)
            {
                // 從目前的天氣接著輪：本地即時 → 晴天 → 雨天 → 高溫 → 寒流 → 強風 → 本地即時…
                cycleIdx = Source == WeatherSource.DemoOverride ? cycleIdx : 0;
                cycleT = 0f;
                if (announce) Notice?.Invoke($"自動輪播開啟：每 {CycleSeconds} 秒換一種全台真實天氣");
            }
            else if (announce) Notice?.Invoke("自動輪播關閉 (維持目前天氣，F5 回到本地即時天氣)");
            Changed?.Invoke();
        }

        int CycleSeconds => Mathf.Max(5, Config.AutoCycleSeconds);

        IEnumerator CycleNext()
        {
            cycleBusy = true;
            yield return EnsureScan();
            if (!AutoCycle) { cycleBusy = false; yield break; }
            bool online = Scan != null && Scan.Count > 0;
            for (int tries = 0; tries < CycleSlots; tries++)
            {
                cycleIdx = (cycleIdx + 1) % CycleSlots;
                if (cycleIdx == 0)
                {
                    ShowLive();
                    Notice?.Invoke("自動輪播：" + Live.Location + " 即時天氣");
                    break;
                }
                var kind = (DemoKind)(cycleIdx - 1);
                if (!online)
                {
                    ApplySimulated(kind);
                    Notice?.Invoke("自動輪播：" + RealWeatherPicker.KindName(kind) + " (離線模擬)");
                    break;
                }
                var pick = RealWeatherPicker.Pick(Scan, kind);
                if (!pick.exact) continue;   // 全台現在沒有這種天氣 → 跳過，只輪播真的存在的天氣
                ApplyPick(kind, pick);
                Notice?.Invoke("自動輪播：" + pick.note);
                break;
            }
            cycleT = CycleSeconds;
            cycleBusy = false;
        }

        // ------------------------------------------------------------ 套用
        public void SetOverride(WeatherData w, string name)
        {
            if (string.IsNullOrEmpty(w.Location)) w.Location = Config.HomePlace.Display;
            Current = w;
            Source = WeatherSource.DemoOverride;
            OverrideName = name;
            Changed?.Invoke();
        }

        void ShowLive()
        {
            OverrideName = null;
            Current = Live;
            Source = HasLiveData ? WeatherSource.Live : (Fetching ? WeatherSource.Loading : WeatherSource.Offline);
            Changed?.Invoke();
        }

        /// <summary>F5：停止展示切換與自動輪播，回到本地即時天氣。</summary>
        public void ClearOverride()
        {
            AutoCycle = false;
            demoSerial++;
            cycleIdx = 0;
            ShowLive();
            Refresh(true);
        }

        /// <summary>HUD 用的來源標籤。</summary>
        public string SourceTag
        {
            get
            {
                switch (Source)
                {
                    case WeatherSource.Live: return "[LIVE API]";
                    case WeatherSource.DemoOverride: return "[DEMO OVERRIDE]";
                    case WeatherSource.Offline: return "[離線預設模式]";
                }
                return "[連線中…]";
            }
        }
    }
}
