using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace ApexStrike
{
    // =====================================================================
    // 數位孿生：氣象資料核心 (純 C#，不依賴場景物件，可直接單元測試)
    //   WeatherData      標準化氣象資料 (與 Open Data 的 JSON 格式脫鉤)
    //   WeatherRules     氣象 → 場地 Buff / Nerf 規則 (EnvMods)
    //   CwaParser        中央氣象署 Open Data (O-A0001-001 / O-A0003-001) 解析器
    //   MiniJson         輕量 JSON 解析 (不需額外套件)
    // =====================================================================

    /// <summary>標準化天氣狀態。</summary>
    public enum WeatherCondition : byte { Clear, Cloudy, Rain, HeavyRain, ColdWave, HeatWave }

    /// <summary>目前氣象資料的來源。</summary>
    public enum WeatherSource : byte { Loading, Live, Offline, DemoOverride }

    /// <summary>同時可能成立多種天氣效果 (例如 寒流 + 下雨)。</summary>
    [Flags]
    public enum WeatherEffect : byte { None = 0, Hot = 1, Wet = 2, Cold = 4, Windy = 8, Comfort = 16 }

    /// <summary>標準化氣象資料。</summary>
    [Serializable]
    public struct WeatherData
    {
        public float Temperature;       // 氣溫 (°C)
        public float Humidity;          // 相對濕度 (%)
        public float WindSpeed;         // 風速 (km/h)
        public float WindDirection;     // 風向 (度，氣象慣例：風「從哪裡吹來」，0 = 北風)
        public WeatherCondition Condition;
        public string LastUpdatedTime;  // 觀測時間
        public string StationName;      // 測站
        public string Location;         // 地區 (縣市 + 鄉鎮)
        public float Precipitation;     // 最近雨量 (mm)
        public bool Real;               // true = 真實觀測 / 即時分析資料；false = 本地預設或離線模擬

        /// <summary>離線預設：舒適晴天。</summary>
        public static WeatherData ComfortDefault => new WeatherData
        {
            Temperature = 24f, Humidity = 60f, WindSpeed = 7f, WindDirection = 90f,
            Condition = WeatherCondition.Clear, LastUpdatedTime = "本地預設", StationName = "本地快取", Location = "",
        };
    }

    /// <summary>
    /// 天氣對戰鬥的修正值。所有值都是「雙方一起」套用，不會讓任何一方吃虧，
    /// 也完全不改血量 (血量一律 FC.MaxHP)。全部為整數百分比 / 幀數，模擬保持確定性。
    /// </summary>
    public struct EnvMods
    {
        public WeatherEffect effects;
        public int meterPct;                // 能量累積 %
        public int heavyRecoveryPct;        // 重攻擊收招 %
        public int dashRecoveryPct;         // 前衝 / 後撤 總長 %
        public int lightKnockbackPct;       // 輕型武器擊退 %
        public float floorSlide;            // 地板打滑 (0 = 正常；0.8 = 移動慣性大、煞車滑行長)
        public float floorFriction;         // 地板物理摩擦係數 (同步給 DynamicFloorMaterial)
        public int guardReducePct;          // 防禦成功時額外減傷 % (削血、防禦耐久)
        public int normalStartupAdd;        // 普通技起手前搖增加的幀數
        public int legoDamagePct;           // 樂高陷阱傷害 %
        public int projSpeedPct;            // 飛行道具速度 %
        public Vector3 windDrift;           // 飛行道具每幀受風偏移 (公尺/幀，水平)
        public int moveSpeedPct;            // 走路 / 前衝 距離 %

        public static EnvMods Neutral => new EnvMods
        {
            effects = WeatherEffect.None,
            meterPct = 100, heavyRecoveryPct = 100, dashRecoveryPct = 100, lightKnockbackPct = 100,
            floorSlide = 0f, floorFriction = 0.6f, guardReducePct = 0, normalStartupAdd = 0,
            legoDamagePct = 100, projSpeedPct = 100, windDrift = Vector3.zero, moveSpeedPct = 100,
        };

        public bool IsNeutral => effects == WeatherEffect.None || (meterPct == 100 && heavyRecoveryPct == 100 && dashRecoveryPct == 100 &&
            lightKnockbackPct == 100 && floorSlide == 0f && guardReducePct == 0 && normalStartupAdd == 0 && legoDamagePct == 100 &&
            projSpeedPct == 100 && windDrift == Vector3.zero && moveSpeedPct == 100);
    }

    /// <summary>一條生效中的效果標籤 (HUD 用：Buff 綠底、Nerf 紅底)。</summary>
    public struct ModifierTag
    {
        public bool buff;
        public string text;
        public ModifierTag(bool b, string t) { buff = b; text = t; }
    }

    /// <summary>數位孿生規則：真實氣象 → 場地 Buff / Nerf。</summary>
    public static class WeatherRules
    {
        public const float HotTemp = 28f;       // ≥ 28°C 高溫悶熱
        public const float ColdTemp = 15f;      // ≤ 15°C 寒流低溫
        public const float WetHumidity = 80f;   // 濕度 ≥ 80% 視同潮濕
        public const float WindyKmh = 25f;      // 風速 ≥ 25 km/h 強風

        public static bool IsRain(WeatherCondition c) => c == WeatherCondition.Rain || c == WeatherCondition.HeavyRain;

        public static WeatherEffect Classify(in WeatherData w)
        {
            WeatherEffect e = WeatherEffect.None;
            bool hot = w.Temperature >= HotTemp || w.Condition == WeatherCondition.HeatWave;
            bool cold = !hot && (w.Temperature <= ColdTemp || w.Condition == WeatherCondition.ColdWave);
            bool wet = IsRain(w.Condition) || w.Humidity >= WetHumidity;
            if (hot) e |= WeatherEffect.Hot;
            if (cold) e |= WeatherEffect.Cold;
            if (wet) e |= WeatherEffect.Wet;
            if (w.WindSpeed >= WindyKmh) e |= WeatherEffect.Windy;
            if (!hot && !cold && !wet) e |= WeatherEffect.Comfort;   // 16~27°C 且無雨
            return e;
        }

        public static EnvMods Build(in WeatherData w)
        {
            var m = EnvMods.Neutral;
            var e = Classify(w);
            m.effects = e;
            if ((e & WeatherEffect.Hot) != 0)
            {
                m.meterPct = 125;           // 怒氣加速
                m.heavyRecoveryPct = 115;   // 體力透支
                m.dashRecoveryPct = 115;
            }
            if ((e & WeatherEffect.Wet) != 0)
            {
                m.lightKnockbackPct = 120;  // 水屬性滑行
                bool heavy = w.Condition == WeatherCondition.HeavyRain;
                m.floorSlide = heavy ? 0.85f : 0.8f;   // 地板打滑 (大雨更滑)
                m.floorFriction = heavy ? 0.15f : 0.25f;
            }
            if ((e & WeatherEffect.Cold) != 0)
            {
                m.guardReducePct = 15;      // 冷靜防禦
                m.normalStartupAdd = 2;     // 手腳僵硬
                m.legoDamagePct = 200;
            }
            if ((e & WeatherEffect.Windy) != 0)
            {
                m.projSpeedPct = 130;       // 順風投擲
                // 風壓干擾：依真實風向偏移 (房間 +Z = 北)。風從 WindDirection 吹來 → 往反方向吹
                float to = (w.WindDirection + 180f) * Mathf.Deg2Rad;
                float k = Mathf.Clamp(w.WindSpeed / WindyKmh, 1f, 2f) * 0.0035f;
                m.windDrift = new Vector3(Mathf.Sin(to), 0f, Mathf.Cos(to)) * k;
            }
            if ((e & WeatherEffect.Comfort) != 0)
            {
                m.moveSpeedPct = 110;       // 居家舒適圈
            }
            return m;
        }

        /// <summary>HUD 顯示用：目前生效的 Buff / Nerf 標籤。</summary>
        public static List<ModifierTag> Describe(WeatherEffect e)
        {
            var l = new List<ModifierTag>();
            if ((e & WeatherEffect.Hot) != 0) { l.Add(new ModifierTag(true, "能量累積 +25%")); l.Add(new ModifierTag(false, "重攻擊/衝刺收招 +15%")); }
            if ((e & WeatherEffect.Wet) != 0) { l.Add(new ModifierTag(true, "輕型武器擊退 +20%")); l.Add(new ModifierTag(false, "地板摩擦力下降 (會滑)")); }
            if ((e & WeatherEffect.Cold) != 0) { l.Add(new ModifierTag(true, "防禦減傷 +15%")); l.Add(new ModifierTag(false, "普通技起手 +2F・樂高傷害 ×2")); }
            if ((e & WeatherEffect.Windy) != 0) { l.Add(new ModifierTag(true, "投擲道具速度 +30%")); l.Add(new ModifierTag(false, "飛行道具受風偏移")); }
            if ((e & WeatherEffect.Comfort) != 0) l.Add(new ModifierTag(true, "移動速度 +10%"));
            return l;
        }

        /// <summary>效果名稱 (例如「高溫悶熱＋強風」)。</summary>
        public static string EffectName(WeatherEffect e)
        {
            var parts = new List<string>();
            if ((e & WeatherEffect.Hot) != 0) parts.Add("高溫悶熱");
            if ((e & WeatherEffect.Wet) != 0) parts.Add("潮濕下雨");
            if ((e & WeatherEffect.Cold) != 0) parts.Add("寒流低溫");
            if ((e & WeatherEffect.Windy) != 0) parts.Add("強風警報");
            if ((e & WeatherEffect.Comfort) != 0) parts.Add("舒適晴天");
            return parts.Count == 0 ? "一般" : string.Join("＋", parts);
        }

        public static string ConditionName(WeatherCondition c)
        {
            switch (c)
            {
                case WeatherCondition.Clear: return "晴";
                case WeatherCondition.Cloudy: return "多雲";
                case WeatherCondition.Rain: return "雨";
                case WeatherCondition.HeavyRain: return "大雨";
                case WeatherCondition.ColdWave: return "寒流";
                case WeatherCondition.HeatWave: return "高溫";
            }
            return "";
        }

        /// <summary>課堂 Demo 強制切換的天氣 (F1 晴天、F2 雨天、F3 高溫、F4 寒流、F6 強風)。</summary>
        public static WeatherData Preset(WeatherCondition c, bool windy = false)
        {
            var w = WeatherData.ComfortDefault;
            w.LastUpdatedTime = "展示模式";
            w.StationName = "展示";
            w.Condition = c;
            switch (c)
            {
                case WeatherCondition.Clear: w.Temperature = 24f; w.Humidity = 58f; w.WindSpeed = 6f; break;
                case WeatherCondition.Cloudy: w.Temperature = 22f; w.Humidity = 70f; w.WindSpeed = 12f; break;
                case WeatherCondition.Rain: w.Temperature = 22f; w.Humidity = 93f; w.WindSpeed = 14f; break;
                case WeatherCondition.HeavyRain: w.Temperature = 23f; w.Humidity = 97f; w.WindSpeed = 20f; break;
                case WeatherCondition.HeatWave: w.Temperature = 34f; w.Humidity = 72f; w.WindSpeed = 5f; break;
                case WeatherCondition.ColdWave: w.Temperature = 11f; w.Humidity = 66f; w.WindSpeed = 10f; break;
            }
            if (windy) { w.WindSpeed = 42f; w.WindDirection = 45f; }   // 東北季風
            return w;
        }

        /// <summary>中文天氣描述 → 標準化狀態 (例如「陰有雨」→ Rain、「晴」→ Clear)。</summary>
        public static WeatherCondition FromText(string text, float temp, float precipitation)
        {
            text = text ?? "";
            WeatherCondition c;
            if (text.Contains("雷") || text.Contains("大雨") || text.Contains("豪雨") || precipitation >= 10f) c = WeatherCondition.HeavyRain;
            else if (text.Contains("雨") || precipitation > 0f) c = WeatherCondition.Rain;
            else if (text.Contains("陰") || text.Contains("雲") || text.Contains("霧") || text.Contains("霾") || text.Contains("靄")) c = WeatherCondition.Cloudy;
            else c = WeatherCondition.Clear;
            if (!IsRain(c))
            {
                if (temp >= HotTemp) c = WeatherCondition.HeatWave;
                else if (temp <= ColdTemp && temp > -50f) c = WeatherCondition.ColdWave;
            }
            return c;
        }
    }

    /// <summary>
    /// 氣象 API 設定 (存成 JSON 設定檔，不寫死在程式碼中)。
    /// 實際檔案：Assets/StreamingAssets/WeatherAPIConfig.json (已加入 .gitignore，不會被提交)。
    /// 有中央氣象署授權碼時用 Open Data「自動氣象站 O-A0001-001」；授權碼讀取順序：
    ///   1. 玩家在遊戲裡輸入的 (選單「天氣設定」，加密存在自己的電腦)
    ///   2. 環境變數 CWA_API_KEY
    ///   3. 設定檔的 ApiKey 欄位 (打包後是 {遊戲}_Data/StreamingAssets/WeatherAPIConfig.json)
    /// 都沒有 (或氣象署連線失敗) → 自動改用免金鑰的 Open-Meteo，一樣是即時天氣。
    /// 不要把授權碼放進要分享的打包檔：設定檔是純文字，任何人都看得到。
    /// </summary>
    [Serializable]
    public class WeatherAPIConfig
    {
        public const string KeyPlaceholder = "YOUR_OPEN_DATA_API_KEY";
        public const string KeyEnvVar = "CWA_API_KEY";
        public const int CurrentVersion = 2;
        public int ConfigVersion = CurrentVersion;
        public string ApiEndpointUrl = "https://opendata.cwa.gov.tw/api/v1/rest/datastore/O-A0001-001";
        public string ApiKey = KeyPlaceholder;
        public string TargetLocation = TaiwanPlaces.DefaultName;
        public float Latitude;                  // 0 = 依 TargetLocation 自動查內建地點表
        public float Longitude;
        public int TimeoutSeconds = 10;
        public int RefreshMinutes = 10;
        public int AutoCycleSeconds = 30;       // 自動輪播：每隔幾秒換一種天氣
        public bool AutoCycleOnStart = false;   // 開遊戲就自動輪播

        /// <summary>舊版設定檔 (沒有 ConfigVersion) 升級：預設地點改成桃園市龜山區、補上新欄位。回傳是否有變更。</summary>
        public bool Migrate()
        {
            if (ConfigVersion >= CurrentVersion) return false;
            if (string.IsNullOrWhiteSpace(TargetLocation) || TargetLocation.Trim() == "桃園市大園區") TargetLocation = TaiwanPlaces.DefaultName;
            if (AutoCycleSeconds <= 0) AutoCycleSeconds = 30;
            ConfigVersion = CurrentVersion;
            return true;
        }

        /// <summary>本地天氣的地點 (設定檔有填經緯度就用設定檔，否則查內建地點表，查不到用龜山區)。</summary>
        public TaiwanPlace HomePlace
        {
            get
            {
                if (Latitude != 0f && Longitude != 0f) return new TaiwanPlace(string.IsNullOrWhiteSpace(TargetLocation) ? "自訂地點" : TargetLocation.Trim(), "", Latitude, Longitude);
                if (TaiwanPlaces.TryFind(TargetLocation, out var p)) return p;
                TaiwanPlaces.TryFind(TaiwanPlaces.DefaultName, out p);
                return p;
            }
        }

        /// <summary>環境變數裡的授權碼 (測試時可以替換)。不會被序列化，也就不會寫回設定檔。</summary>
        [NonSerialized] public Func<string> EnvKey = () => Environment.GetEnvironmentVariable(KeyEnvVar);

        /// <summary>玩家在遊戲裡輸入的授權碼。不會被序列化，也就不會寫進設定檔。</summary>
        [NonSerialized] public string PlayerKey;

        /// <summary>整理貼上的文字：裡面有完整授權碼就只取那一段，否則去掉空白、引號等不可能出現的字元。</summary>
        public static string CleanKey(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var m = System.Text.RegularExpressions.Regex.Match(raw, "CWA-[0-9A-Fa-f]{8}(-[0-9A-Fa-f]{4}){3}-[0-9A-Fa-f]{12}");
            if (m.Success) return m.Value;
            var sb = new StringBuilder();
            foreach (char c in raw)
                if (sb.Length < 64 && (c == '-' || (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z'))) sb.Append(c);
            return sb.ToString();
        }

        static bool Valid(string k) => !string.IsNullOrWhiteSpace(k) && k.Trim() != KeyPlaceholder && k.Trim() != "API_KEY_PLACEHOLDER";

        /// <summary>實際使用的授權碼：遊戲內輸入 → 環境變數 → 設定檔；都沒有回傳 null。</summary>
        public string EffectiveKey
        {
            get
            {
                if (Valid(PlayerKey)) return PlayerKey.Trim();
                string env = null;
                try { env = EnvKey?.Invoke(); } catch (Exception) { }
                if (Valid(env)) return env.Trim();
                return Valid(ApiKey) ? ApiKey.Trim() : null;
            }
        }

        public bool HasKey => EffectiveKey != null;

        /// <summary>授權碼來源 (給玩家看，不顯示授權碼本身)。</summary>
        public string KeySource
        {
            get
            {
                if (Valid(PlayerKey)) return "遊戲內輸入";
                string env = null;
                try { env = EnvKey?.Invoke(); } catch (Exception) { }
                return Valid(env) ? "環境變數 " + KeyEnvVar : Valid(ApiKey) ? "設定檔" : "未設定";
            }
        }

        /// <summary>組出請求網址 (金鑰只出現在網址參數，絕不寫進 Log)。</summary>
        public string BuildUrl()
        {
            string url = (ApiEndpointUrl ?? "").Trim();
            string sep = url.Contains("?") ? "&" : "?";
            return url + sep + "Authorization=" + Uri.EscapeDataString(EffectiveKey ?? "") + "&format=JSON";
        }
    }

    /// <summary>
    /// 中央氣象署 Open Data 解析器：支援「自動氣象站 O-A0001-001」與「局屬氣象站 O-A0003-001」。
    /// 回傳格式：records.Station[] { StationName, ObsTime.DateTime, GeoInfo{CountyName,TownName},
    ///          WeatherElement{ Weather, Now.Precipitation, WindDirection, WindSpeed(m/s), AirTemperature, RelativeHumidity } }
    /// 缺測值 (-99 / "X") 會被略過。
    /// </summary>
    public static class CwaParser
    {
        /// <summary>
        /// 一次解析：目標地點的天氣 (local) + 全台所有有氣溫的測站 (all，展示切換 / 自動輪播用)。
        /// </summary>
        public static bool TryParseAll(string json, string targetLocation, out WeatherData local, out List<WeatherData> all, out string error)
        {
            all = new List<WeatherData>();
            if (!TryParse(json, targetLocation, out local, out error, all)) return false;
            return true;
        }

        public static bool TryParse(string json, string targetLocation, out WeatherData w, out string error) =>
            TryParse(json, targetLocation, out w, out error, null);

        static bool TryParse(string json, string targetLocation, out WeatherData w, out string error, List<WeatherData> all)
        {
            w = WeatherData.ComfortDefault;
            error = null;
            object root;
            try { root = MiniJson.Parse(json); }
            catch (Exception ex) { error = "JSON 格式錯誤：" + ex.Message; return false; }

            var obj = root as Dictionary<string, object>;
            if (obj == null) { error = "回傳內容不是 JSON 物件"; return false; }
            string success = Str(obj, "success");
            if (success != null && success.ToLowerInvariant() == "false") { error = "API 回報失敗 (金鑰或參數錯誤)"; return false; }
            var records = Get(obj, "records") as Dictionary<string, object>;
            var stations = (Get(records, "Station") ?? Get(records, "station")) as List<object>;
            if (stations == null || stations.Count == 0) { error = "找不到測站資料"; return false; }
            if (all != null)
                foreach (var so in stations)
                    if (so is Dictionary<string, object> st && ToWeather(st, out var sw)) all.Add(sw);

            string target = Norm(targetLocation);
            Dictionary<string, object> best = null; int bestScore = -1;
            foreach (var so in stations)
            {
                var st = so as Dictionary<string, object>;
                if (st == null) continue;
                var we = Get(st, "WeatherElement") as Dictionary<string, object>;
                float t = Num(Get(we, "AirTemperature"));
                if (Missing(t)) continue;   // 這個測站沒有氣溫，換下一個
                var geo = Get(st, "GeoInfo") as Dictionary<string, object>;
                string county = Norm(Str(geo, "CountyName")), town = Norm(Str(geo, "TownName")), name = Norm(Str(st, "StationName"));
                int score = 0;
                if (target.Length > 0)
                {
                    if (county.Length > 0 && town.Length > 0 && target == county + town) score = 100;
                    else if (town.Length > 0 && target.Contains(town) && county.Length > 0 && target.Contains(county)) score = 90;
                    else if (name.Length > 0 && target.Contains(name)) score = 70;
                    else if (town.Length > 0 && target.Contains(town)) score = 50;
                    else if (county.Length > 0 && target.StartsWith(county)) score = 30;
                }
                // 同分時優先選有天氣描述、有濕度的測站
                string wtxt = Str(we, "Weather");
                if (!string.IsNullOrEmpty(wtxt) && wtxt != "-99") score += 2;
                if (!Missing(Num(Get(we, "RelativeHumidity")))) score += 1;
                if (score > bestScore) { bestScore = score; best = st; }
            }
            if (best == null) { error = "所有測站都缺少氣溫資料"; return false; }

            ToWeather(best, out w);
            if (bestScore < 30 && target.Length > 0) error = "找不到「" + targetLocation + "」的測站，改用 " + w.StationName;
            return true;
        }

        /// <summary>一個測站 → WeatherData (缺氣溫回傳 false)。</summary>
        static bool ToWeather(Dictionary<string, object> best, out WeatherData w)
        {
            w = WeatherData.ComfortDefault;
            var e = Get(best, "WeatherElement") as Dictionary<string, object>;
            var g = Get(best, "GeoInfo") as Dictionary<string, object>;
            float temp = Num(Get(e, "AirTemperature"));
            float hum = Num(Get(e, "RelativeHumidity"));
            if (!Missing(hum) && hum <= 1.0f) hum *= 100f;          // 部分資料集以 0~1 表示
            float ws = Num(Get(e, "WindSpeed"));
            float wd = Num(Get(e, "WindDirection"));
            float rain = Num(Get(Get(e, "Now") as Dictionary<string, object>, "Precipitation"));
            string text = Str(e, "Weather");
            if (text == "-99") text = "";

            w.Temperature = temp;
            w.Humidity = Missing(hum) ? 60f : hum;
            w.WindSpeed = Missing(ws) ? 0f : ws * 3.6f;              // m/s → km/h
            w.WindDirection = Missing(wd) ? 0f : wd;
            w.Condition = WeatherRules.FromText(text, temp, Missing(rain) ? 0f : rain);
            w.StationName = Str(best, "StationName") ?? "";
            w.Location = (Str(g, "CountyName") ?? "") + (Str(g, "TownName") ?? "");
            w.LastUpdatedTime = FormatTime(Str(Get(best, "ObsTime") as Dictionary<string, object>, "DateTime"));
            w.Precipitation = Missing(rain) ? 0f : rain;
            w.Real = true;
            return !Missing(temp);
        }

        static bool Missing(float v) => float.IsNaN(v) || v <= -90f;

        static string Norm(string s) => (s ?? "").Replace("臺", "台").Replace(" ", "").Trim();

        static string FormatTime(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return "";
            if (DateTimeOffset.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                return dt.ToString("MM/dd HH:mm", CultureInfo.InvariantCulture);
            return iso;
        }

        static object Get(Dictionary<string, object> d, string k)
        {
            if (d == null) return null;
            return d.TryGetValue(k, out var v) ? v : null;
        }

        static string Str(Dictionary<string, object> d, string k)
        {
            var v = Get(d, k);
            if (v == null) return null;
            if (v is double dv) return dv.ToString(CultureInfo.InvariantCulture);
            return v.ToString();
        }

        static float Num(object v)
        {
            if (v is double d) return (float)d;
            if (v is string s && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) return f;
            if (v is bool) return float.NaN;
            return float.NaN;
        }
    }

    /// <summary>輕量 JSON 解析器：物件 → Dictionary、陣列 → List、數字 → double。</summary>
    public static class MiniJson
    {
        public static object Parse(string json)
        {
            if (json == null) throw new FormatException("空字串");
            int i = 0;
            var v = Value(json, ref i);
            Ws(json, ref i);
            if (i < json.Length) throw new FormatException("多餘的字元 (位置 " + i + ")");
            return v;
        }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object Value(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) throw new FormatException("資料不完整");
            char c = s[i];
            if (c == '{') return Obj(s, ref i);
            if (c == '[') return Arr(s, ref i);
            if (c == '"') return Str(s, ref i);
            if (c == 't' && Match(s, ref i, "true")) return true;
            if (c == 'f' && Match(s, ref i, "false")) return false;
            if (c == 'n' && Match(s, ref i, "null")) return null;
            return Number(s, ref i);
        }

        static bool Match(string s, ref int i, string w)
        {
            if (string.CompareOrdinal(s, i, w, 0, w.Length) != 0) throw new FormatException("無法辨識的字 (位置 " + i + ")");
            i += w.Length; return true;
        }

        static Dictionary<string, object> Obj(string s, ref int i)
        {
            var d = new Dictionary<string, object>();
            i++; Ws(s, ref i);
            if (i < s.Length && s[i] == '}') { i++; return d; }
            while (true)
            {
                Ws(s, ref i);
                if (i >= s.Length || s[i] != '"') throw new FormatException("物件鍵值需為字串 (位置 " + i + ")");
                string k = Str(s, ref i);
                Ws(s, ref i);
                if (i >= s.Length || s[i] != ':') throw new FormatException("缺少冒號 (位置 " + i + ")");
                i++;
                d[k] = Value(s, ref i);
                Ws(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == '}') { i++; return d; }
                throw new FormatException("物件未結束 (位置 " + i + ")");
            }
        }

        static List<object> Arr(string s, ref int i)
        {
            var l = new List<object>();
            i++; Ws(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return l; }
            while (true)
            {
                l.Add(Value(s, ref i));
                Ws(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                if (i < s.Length && s[i] == ']') { i++; return l; }
                throw new FormatException("陣列未結束 (位置 " + i + ")");
            }
        }

        static string Str(string s, ref int i)
        {
            var sb = new StringBuilder();
            i++;
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                switch (e)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("\\u 跳脫不完整");
                        sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16));
                        i += 4;
                        break;
                    default: sb.Append(e); break;
                }
            }
            throw new FormatException("字串未結束");
        }

        static double Number(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && "+-0123456789.eE".IndexOf(s[i]) >= 0) i++;
            if (i == start) throw new FormatException("無法辨識的字元 '" + s[i] + "' (位置 " + i + ")");
            return double.Parse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        }
    }
}
