using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace ApexStrike
{
    /// <summary>
    /// 真實氣象串接，預設就是即時天氣，玩家不用設定任何東西。
    /// - 有中央氣象署授權碼 (見 WeatherAPIConfig)：一次請求取得全台所有自動氣象站的即時觀測 (O-A0001-001)
    /// - 沒有授權碼或氣象署連線失敗：改用免金鑰的 Open-Meteo (本地 1 個地點；展示切換時才查全台地點)
    /// - 離線模式 (選單「天氣來源」)：完全不連線，固定舒適晴天，F1~F7 改用模擬天氣；會記住選擇
    /// - 本地天氣 (預設桃園市龜山區)：挑目標鄉鎮的測站
    /// - 展示切換 (F1 晴天 / F2 雨天 / F3 高溫 / F4 寒流 / F6 強風)：從全台測站中
    ///   挑出「現在真的是這種天氣」的地方，套用它的真實資料；全台都沒有時改用最接近的地點並說明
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
        /// <summary>目前資料的來源 (中央氣象署 / Open-Meteo)。</summary>
        public string Provider { get; private set; } = "";
        string scanProvider = "";   // 全台資料 (展示切換用) 的來源
        bool scanFromCwa;   // 上次成功的來源是氣象署 → 全台資料和本地天氣是同一次請求

        // ------------------------------------------------------------ 離線模式
        const string OfflineKey = "FamilyBrawl_OfflineWeather";
        /// <summary>玩家選擇不連線。預設 false = 即時天氣。</summary>
        public bool OfflineMode { get; private set; }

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
            OfflineMode = PlayerPrefs.GetInt(OfflineKey, 0) == 1;
            Config.PlayerKey = LocalSecret.Load(PlayerKeyPref);
            Live = Current = OfflineWeather();
            if (OfflineMode) ShowLive();
        }

        WeatherData OfflineWeather()
        {
            var d = WeatherData.ComfortDefault;
            d.Location = Config.HomePlace.Display;
            return d;
        }

        // ------------------------------------------------------------ 玩家輸入授權碼
        const string PlayerKeyPref = "FamilyBrawl_CwaKey";
        public bool Verifying { get; private set; }

        /// <summary>
        /// 用輸入的授權碼實際向氣象署查一次：成功才採用並加密存在這台電腦，失敗就維持原本的設定。
        /// done(是否成功, 給玩家看的訊息)。
        /// </summary>
        public void UseKey(string raw, System.Action<bool, string> done)
        {
            if (!Verifying) StartCoroutine(VerifyKey(WeatherAPIConfig.CleanKey(raw), done));
        }

        IEnumerator VerifyKey(string key, System.Action<bool, string> done)
        {
            if (key.Length == 0) { done(false, "還沒有輸入授權碼"); yield break; }
            Verifying = true;
            while (Fetching) yield return null;
            Fetching = true;
            string before = Config.PlayerKey;
            Config.PlayerKey = key;
            string url = Config.BuildUrl();
            Config.PlayerKey = before;
            yield return Get(url);
            lastFetch = Time.unscaledTime;
            Fetching = false;
            Verifying = false;

            WeatherData w = default;
            List<WeatherData> all = null;
            string err = null;
            if (getError != null || !CwaParser.TryParseAll(getText, Config.TargetLocation, out w, out all, out err))
            {
                done(false, "驗證失敗：" + (getError ?? err));
                yield break;
            }
            Config.PlayerKey = key;
            bool saved = LocalSecret.Save(PlayerKeyPref, key);
            if (OfflineMode)   // 輸入授權碼就是要用即時天氣
            {
                OfflineMode = false;
                PlayerPrefs.SetInt(OfflineKey, 0);
                PlayerPrefs.Save();
            }
            ApplyCwa(w, all);
            if (!AutoCycle) ShowLive();
            done(true, "已改用中央氣象署資料：" + w.Location + " " + w.StationName + "站" + (saved ? "" : " (這台電腦無法儲存，下次要重新輸入)"));
        }

        /// <summary>清除玩家輸入的授權碼，改回其他來源。</summary>
        public void ClearKey()
        {
            Config.PlayerKey = null;
            LocalSecret.Delete(PlayerKeyPref);
            StartCoroutine(RefreshWhenIdle());
        }

        IEnumerator RefreshWhenIdle()
        {
            while (Fetching) yield return null;
            Refresh(true);
        }

        void ApplyCwa(WeatherData w, List<WeatherData> all)
        {
            Scan = all;
            lastScan = Time.unscaledTime;
            scanFromCwa = true;
            scanProvider = "中央氣象署";
            Apply(w, "中央氣象署");
        }

        /// <summary>選單「天氣來源」：切換即時天氣 / 離線模式。</summary>
        public void SetOfflineMode(bool off)
        {
            if (OfflineMode == off) return;
            OfflineMode = off;
            PlayerPrefs.SetInt(OfflineKey, off ? 1 : 0);
            PlayerPrefs.Save();
            AutoCycle = false;
            demoSerial++;
            cycleIdx = 0;
            if (!off && !HasLiveData) Status = "連線中…";
            if (!off) Refresh(true);   // 先開始連線，ShowLive 才會顯示「連線中」
            ShowLive();
        }

        void Start()
        {
            Refresh(true);
            if (Config.AutoCycleOnStart) SetAutoCycle(true, false);
        }

        void Update()
        {
            // 本地天氣定期更新 (預設 10 分鐘)；展示切換期間也會在背景更新
            if (!OfflineMode && !Fetching && Time.unscaledTime - lastFetch > Mathf.Max(1, Config.RefreshMinutes) * 60f) Refresh(true);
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
            if (Fetching || OfflineMode) return;
            if (!force && HasLiveData && Time.unscaledTime - lastFetch < RefreshSeconds) return;
            StartCoroutine(Fetch());
        }

        IEnumerator Fetch()
        {
            Fetching = true;
            lastFetch = Time.unscaledTime;
            if (!HasLiveData && Source != WeatherSource.DemoOverride) { Source = WeatherSource.Loading; Status = "連線中…"; Changed?.Invoke(); }

            string err = null;
            bool ok = false;
            if (Application.internetReachability == NetworkReachability.NotReachable) err = "沒有網路連線";
            else
            {
                if (Config.HasKey)
                {
                    yield return Get(Config.BuildUrl());
                    WeatherData w = default;
                    List<WeatherData> all = null;
                    ok = getError == null && CwaParser.TryParseAll(getText, Config.TargetLocation, out w, out all, out err);
                    if (ok) ApplyCwa(w, all);
                    else Debug.Log("[天氣] 中央氣象署查詢失敗 (" + (getError ?? err) + ")，改用 Open-Meteo");
                }
                if (!ok)
                {
                    var home = new[] { Config.HomePlace };
                    yield return Get(OpenMeteo.BuildUrl(OpenMeteo.DefaultUrl, home));
                    List<WeatherData> list = null;
                    if (getError != null) err = getError;
                    else
                    {
                        ok = OpenMeteo.TryParse(getText, home, out list, out err);
                        if (!ok) err = "資料解析失敗：" + err;
                    }
                    if (ok)
                    {
                        scanFromCwa = false;
                        Apply(list[0], "Open-Meteo");
                    }
                }
            }
            lastFetch = Time.unscaledTime;
            if (!ok) GoOffline(err);
            Fetching = false;
        }

        void Apply(WeatherData w, string provider)
        {
            Live = w;
            HasLiveData = true;
            Provider = provider;
            Debug.Log($"[天氣] {provider} 即時資料：{w.Location} {w.Temperature:0.0}°C {WeatherRules.ConditionName(w.Condition)}");
            if (OfflineMode) return;   // 連線途中切成離線模式：資料先留著，畫面不變
            Status = "即時資料 (" + provider + ")";
            if (Source != WeatherSource.DemoOverride) { Source = WeatherSource.Live; Current = w; }
            Changed?.Invoke();
        }

        // 一次 GET；結果放在 getText / getError (失敗原因)。絕不輸出網址，裡面可能有授權碼。
        string getText, getError;
        IEnumerator Get(string url)
        {
            getText = null; getError = null;
            using (var req = UnityWebRequest.Get(url))
            {
                req.timeout = Mathf.Clamp(Config.TimeoutSeconds, 3, 60);
                yield return req.SendWebRequest();
                if (req.result == UnityWebRequest.Result.Success) getText = req.downloadHandler.text;
                else getError = ErrorText(req);
            }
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
            if (OfflineMode) return;
            if (HasLiveData)
            {
                // 之前抓到過真實資料：沿用上次資料，只更新狀態文字
                Status = "更新失敗 (" + why + ")，沿用上次資料";
            }
            else
            {
                var d = OfflineWeather();
                Live = d;
                Status = why;
                if (Source != WeatherSource.DemoOverride) { Source = WeatherSource.Offline; Current = d; }
                Debug.Log("[天氣] 離線預設模式：" + why);
            }
            Changed?.Invoke();
        }

        // ------------------------------------------------------------ 全台即時天氣 (展示切換用)
        bool ScanFresh => Scan != null && Scan.Count > 0 && Time.unscaledTime - lastScan < RefreshSeconds;

        /// <summary>
        /// 準備全台即時天氣。氣象署：和本地天氣是同一次請求，過期就重抓；
        /// Open-Meteo：需要時才查全台代表地點 (平常只查本地，節省免費額度)。
        /// </summary>
        IEnumerator EnsureScan()
        {
            if (OfflineMode || ScanFresh) yield break;
            if (Scanning) { while (Scanning) yield return null; yield break; }
            Scanning = true;
            scanError = null;
            while (Fetching) yield return null;   // 等進行中的請求 (兩者共用 Get 的結果欄位)
            if (!ScanFresh && scanFromCwa) yield return Fetch();
            if (!ScanFresh)
            {
                Fetching = true;
                var places = TaiwanPlaces.All;
                yield return Get(OpenMeteo.BuildUrl(OpenMeteo.DefaultUrl, places));
                Fetching = false;
                if (getError != null) scanError = getError;
                else if (OpenMeteo.TryParse(getText, places, out var list, out var err))
                {
                    Scan = list;
                    lastScan = Time.unscaledTime;
                    scanProvider = "Open-Meteo";
                }
                else scanError = "資料解析失敗：" + err;
            }
            if (!ScanFresh) Debug.Log("[天氣] 全台即時天氣查詢失敗：" + scanError);
            Scanning = false;
        }

        /// <summary>展示切換：找一個現在真的是這種天氣的台灣地點 (F1 晴天 / F2 雨天 / F3 高溫 / F4 寒流 / F6 強風)。</summary>
        public void RequestDemo(DemoKind kind)
        {
            if (AutoCycle) AutoCycle = false;   // 手動切換時停止自動輪播
            StartCoroutine(DemoRoutine(kind, ++demoSerial));
        }

        IEnumerator DemoRoutine(DemoKind kind, int serial)
        {
            if (OfflineMode)
            {
                ApplySimulated(kind);
                cycleIdx = (int)kind + 1;
                Notice?.Invoke("離線模式：" + RealWeatherPicker.KindName(kind) + " (模擬天氣)");
                yield break;
            }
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
                if (announce) Notice?.Invoke($"自動輪播開啟：每 {CycleSeconds} 秒換一種" + (OfflineMode ? "模擬天氣" : "全台真實天氣"));
            }
            else if (announce) Notice?.Invoke("自動輪播關閉 (維持目前天氣，F5 回到本地天氣)");
            Changed?.Invoke();
        }

        int CycleSeconds => Mathf.Max(5, Config.AutoCycleSeconds);

        IEnumerator CycleNext()
        {
            cycleBusy = true;
            yield return EnsureScan();
            if (!AutoCycle) { cycleBusy = false; yield break; }
            bool online = !OfflineMode && Scan != null && Scan.Count > 0;
            for (int tries = 0; tries < CycleSlots; tries++)
            {
                cycleIdx = (cycleIdx + 1) % CycleSlots;
                if (cycleIdx == 0)
                {
                    ShowLive();
                    Notice?.Invoke("自動輪播：" + HomeLabel);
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

        /// <summary>「本地天氣」的說法，依模式不同。</summary>
        public string HomeLabel => OfflineMode ? "離線天氣 (舒適晴天)" : Live.Location + " 即時天氣";

        void ShowLive()
        {
            OverrideName = null;
            if (OfflineMode)
            {
                Current = OfflineWeather();
                Source = WeatherSource.Offline;
                Status = "已切換成離線模式，不會連線";
                Changed?.Invoke();
                return;
            }
            if (HasLiveData) Status = "即時資料 (" + Provider + ")";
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
                    case WeatherSource.Live: return "[即時・" + Provider + "]";
                    case WeatherSource.DemoOverride: return Current.Real ? "[展示・" + scanProvider + "]" : "[展示・模擬]";
                    case WeatherSource.Offline: return OfflineMode ? "[離線模式]" : "[離線預設模式]";
                }
                return "[連線中…]";
            }
        }
    }
}
