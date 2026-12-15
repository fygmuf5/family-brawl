using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace ApexStrike
{
    // =====================================================================
    // 真實天氣的地點與挑選規則 (純 C#，可直接單元測試)
    //   TaiwanPlaces       台灣地點表 (本地天氣的預設地點、自訂地點名稱查詢)
    //   OpenMeteo          Open-Meteo 即時氣象 API (免金鑰) 網址組合與解析
    //   RealWeatherPicker  「現在全台哪裡真的在下雨 / 最熱 / 最冷 / 風最大 / 晴朗」挑選規則 (資料來自氣象署全台測站或 Open-Meteo)
    // =====================================================================

    /// <summary>台灣地點 (縣市 + 鄉鎮，附地標) 與經緯度。</summary>
    public struct TaiwanPlace
    {
        public string Name;      // 例如「桃園市龜山區」
        public string Landmark;  // 例如「合歡山」，可空白
        public float Lat, Lon;
        public TaiwanPlace(string name, string landmark, float lat, float lon) { Name = name; Landmark = landmark; Lat = lat; Lon = lon; }
        public string Display => string.IsNullOrEmpty(Landmark) ? Name : Name + " (" + Landmark + ")";
    }

    public static class TaiwanPlaces
    {
        public const string DefaultName = "桃園市龜山區";

        /// <summary>全台代表地點：各縣市 + 東北季風迎風面 + 高山 + 離島 + 西部風口。</summary>
        public static readonly TaiwanPlace[] All =
        {
            new TaiwanPlace("桃園市龜山區", "", 24.9925f, 121.3381f),
            new TaiwanPlace("桃園市大園區", "", 25.0640f, 121.1960f),
            new TaiwanPlace("桃園市復興區", "拉拉山", 24.7000f, 121.4200f),
            new TaiwanPlace("臺北市中正區", "", 25.0320f, 121.5190f),
            new TaiwanPlace("新北市板橋區", "", 25.0110f, 121.4590f),
            new TaiwanPlace("新北市淡水區", "", 25.1690f, 121.4410f),
            new TaiwanPlace("新北市石門區", "富貴角", 25.2900f, 121.5370f),
            new TaiwanPlace("新北市瑞芳區", "九份", 25.1090f, 121.8440f),
            new TaiwanPlace("新北市坪林區", "", 24.9370f, 121.7110f),
            new TaiwanPlace("基隆市仁愛區", "", 25.1280f, 121.7410f),
            new TaiwanPlace("新竹市北區", "", 24.8140f, 120.9620f),
            new TaiwanPlace("新竹縣尖石鄉", "", 24.7000f, 121.2000f),
            new TaiwanPlace("苗栗縣苗栗市", "", 24.5650f, 120.8210f),
            new TaiwanPlace("苗栗縣竹南鎮", "", 24.6860f, 120.8730f),
            new TaiwanPlace("宜蘭縣宜蘭市", "", 24.7570f, 121.7530f),
            new TaiwanPlace("宜蘭縣蘇澳鎮", "", 24.5960f, 121.8510f),
            new TaiwanPlace("宜蘭縣大同鄉", "太平山", 24.4970f, 121.5310f),
            new TaiwanPlace("臺中市西屯區", "", 24.1810f, 120.6460f),
            new TaiwanPlace("臺中市梧棲區", "", 24.2550f, 120.5310f),
            new TaiwanPlace("臺中市和平區", "梨山", 24.2560f, 121.2500f),
            new TaiwanPlace("彰化縣彰化市", "", 24.0750f, 120.5440f),
            new TaiwanPlace("彰化縣芳苑鄉", "", 23.9240f, 120.3200f),
            new TaiwanPlace("南投縣南投市", "", 23.9100f, 120.6840f),
            new TaiwanPlace("南投縣仁愛鄉", "合歡山", 24.1440f, 121.2720f),
            new TaiwanPlace("南投縣信義鄉", "玉山", 23.4700f, 120.9570f),
            new TaiwanPlace("南投縣魚池鄉", "日月潭", 23.8660f, 120.9120f),
            new TaiwanPlace("雲林縣斗六市", "", 23.7090f, 120.5430f),
            new TaiwanPlace("雲林縣麥寮鄉", "", 23.7530f, 120.2520f),
            new TaiwanPlace("嘉義市東區", "", 23.4800f, 120.4490f),
            new TaiwanPlace("嘉義縣阿里山鄉", "阿里山", 23.5100f, 120.8050f),
            new TaiwanPlace("臺南市中西區", "", 22.9920f, 120.2020f),
            new TaiwanPlace("臺南市七股區", "", 23.1390f, 120.0830f),
            new TaiwanPlace("高雄市苓雅區", "", 22.6220f, 120.3120f),
            new TaiwanPlace("高雄市旗山區", "", 22.8880f, 120.4830f),
            new TaiwanPlace("屏東縣屏東市", "", 22.6690f, 120.4880f),
            new TaiwanPlace("屏東縣恆春鎮", "", 22.0030f, 120.7440f),
            new TaiwanPlace("屏東縣滿州鄉", "", 22.0200f, 120.8380f),
            new TaiwanPlace("花蓮縣花蓮市", "", 23.9770f, 121.6040f),
            new TaiwanPlace("花蓮縣秀林鄉", "太魯閣", 24.1590f, 121.6200f),
            new TaiwanPlace("臺東縣臺東市", "", 22.7560f, 121.1440f),
            new TaiwanPlace("臺東縣成功鎮", "", 23.1000f, 121.3790f),
            new TaiwanPlace("臺東縣蘭嶼鄉", "蘭嶼", 22.0450f, 121.5480f),
            new TaiwanPlace("臺東縣綠島鄉", "綠島", 22.6620f, 121.4900f),
            new TaiwanPlace("澎湖縣馬公市", "", 23.5660f, 119.5770f),
            new TaiwanPlace("澎湖縣望安鄉", "東吉嶼", 23.2570f, 119.6680f),
            new TaiwanPlace("金門縣金城鎮", "", 24.4320f, 118.3180f),
            new TaiwanPlace("連江縣南竿鄉", "馬祖", 26.1590f, 119.9510f),
        };

        static string Norm(string s) => (s ?? "").Replace("臺", "台").Replace(" ", "").Trim();

        /// <summary>用地名找地點 (「台/臺」視為相同；也接受只寫鄉鎮或地標，例如「龜山區」「合歡山」)。</summary>
        public static bool TryFind(string name, out TaiwanPlace place)
        {
            string n = Norm(name);
            place = default;
            if (n.Length == 0) return false;
            foreach (var p in All) if (Norm(p.Name) == n) { place = p; return true; }
            foreach (var p in All)
            {
                string pn = Norm(p.Name);
                if (pn.EndsWith(n) || n.Contains(pn) || (!string.IsNullOrEmpty(p.Landmark) && n.Contains(Norm(p.Landmark)))) { place = p; return true; }
            }
            return false;
        }
    }

    /// <summary>
    /// Open-Meteo 即時氣象 (https://open-meteo.com，免金鑰、免註冊)。
    /// 資料是各國氣象單位 (含日本氣象廳、歐洲中期預報中心等) 的即時分析，每 15 分鐘更新一次。
    /// 沒有中央氣象署授權碼 (或氣象署連線失敗) 時使用，讓下載遊戲的人不用設定就有即時天氣。
    /// 一次請求可以帶多組經緯度，回傳陣列 (順序與請求相同)；只有一組時回傳單一物件。
    /// </summary>
    public static class OpenMeteo
    {
        public const string DefaultUrl = "https://api.open-meteo.com/v1/forecast";
        const string Fields = "temperature_2m,relative_humidity_2m,precipitation,weather_code,cloud_cover,wind_speed_10m,wind_direction_10m";

        public static string BuildUrl(string baseUrl, IList<TaiwanPlace> places)
        {
            var lat = new StringBuilder(); var lon = new StringBuilder();
            for (int i = 0; i < places.Count; i++)
            {
                if (i > 0) { lat.Append(','); lon.Append(','); }
                lat.Append(places[i].Lat.ToString("0.####", CultureInfo.InvariantCulture));
                lon.Append(places[i].Lon.ToString("0.####", CultureInfo.InvariantCulture));
            }
            string url = string.IsNullOrWhiteSpace(baseUrl) ? DefaultUrl : baseUrl.Trim();
            string sep = url.Contains("?") ? "&" : "?";
            return url + sep + "latitude=" + lat + "&longitude=" + lon + "&current=" + Fields +
                   "&wind_speed_unit=kmh&timezone=Asia%2FTaipei";
        }

        /// <summary>WMO 天氣代碼 → 標準化狀態。precipitation 為最近 15 分鐘雨量 (mm)。</summary>
        public static WeatherCondition FromWmo(int code, float temp, float precipitation)
        {
            WeatherCondition c;
            bool heavyCode = code == 65 || code == 67 || code == 82 || code >= 95;
            bool rainCode = (code >= 51 && code <= 67) || (code >= 80 && code <= 82) || code >= 95;
            bool snowCode = (code >= 71 && code <= 77) || code == 85 || code == 86;
            if (heavyCode || precipitation >= 2.5f) c = WeatherCondition.HeavyRain;   // 15 分鐘 2.5 mm ≈ 時雨量 10 mm
            else if (rainCode || (!snowCode && precipitation >= 0.1f)) c = WeatherCondition.Rain;
            else if (snowCode) c = WeatherCondition.ColdWave;
            else if (code == 2 || code == 3 || code == 45 || code == 48) c = WeatherCondition.Cloudy;
            else c = WeatherCondition.Clear;
            if (!WeatherRules.IsRain(c))
            {
                if (temp >= WeatherRules.HotTemp) c = WeatherCondition.HeatWave;
                else if (temp <= WeatherRules.ColdTemp && temp > -50f) c = WeatherCondition.ColdWave;
            }
            return c;
        }

        /// <summary>解析回應。results 與 places 一一對應 (失敗的地點會被略過)。</summary>
        public static bool TryParse(string json, IList<TaiwanPlace> places, out List<WeatherData> results, out string error)
        {
            results = new List<WeatherData>();
            error = null;
            object root;
            try { root = MiniJson.Parse(json); }
            catch (Exception ex) { error = "JSON 格式錯誤：" + ex.Message; return false; }

            List<object> items;
            if (root is List<object> l) items = l;
            else if (root is Dictionary<string, object> d)
            {
                if (d.TryGetValue("error", out var e) && e is bool b && b)
                {
                    error = "API 回報錯誤：" + (d.TryGetValue("reason", out var r) ? r : "");
                    return false;
                }
                items = new List<object> { d };
            }
            else { error = "回傳內容不是 JSON"; return false; }

            for (int i = 0; i < items.Count && i < places.Count; i++)
            {
                var it = items[i] as Dictionary<string, object>;
                if (it == null || !it.TryGetValue("current", out var co)) continue;
                var cur = co as Dictionary<string, object>;
                if (cur == null) continue;
                float temp = Num(cur, "temperature_2m");
                if (float.IsNaN(temp)) continue;
                float hum = Num(cur, "relative_humidity_2m");
                float rain = Num(cur, "precipitation");
                float ws = Num(cur, "wind_speed_10m");
                float wd = Num(cur, "wind_direction_10m");
                float code = Num(cur, "weather_code");
                if (float.IsNaN(rain)) rain = 0f;
                var p = places[i];
                results.Add(new WeatherData
                {
                    Temperature = temp,
                    Humidity = float.IsNaN(hum) ? 60f : hum,
                    WindSpeed = float.IsNaN(ws) ? 0f : ws,
                    WindDirection = float.IsNaN(wd) ? 0f : wd,
                    Precipitation = rain,
                    Condition = FromWmo(float.IsNaN(code) ? 0 : (int)code, temp, rain),
                    LastUpdatedTime = FormatTime(cur.TryGetValue("time", out var t) ? t as string : null),
                    StationName = "",
                    Location = p.Display,
                    Real = true,
                });
            }
            if (results.Count == 0) { error = "回傳資料裡沒有任何地點的即時天氣"; return false; }
            return true;
        }

        static float Num(Dictionary<string, object> d, string k)
        {
            if (!d.TryGetValue(k, out var v) || v == null) return float.NaN;
            if (v is double dv) return (float)dv;
            if (v is string s && float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) return f;
            return float.NaN;
        }

        static string FormatTime(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return "";
            if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                return dt.ToString("MM/dd HH:mm", CultureInfo.InvariantCulture);
            return iso;
        }
    }

    /// <summary>展示切換的天氣種類 (F1 晴天、F2 雨天、F3 高溫、F4 寒流、F6 強風)。</summary>
    public enum DemoKind : byte { Clear, Rain, Hot, Cold, Windy }

    public struct DemoPick
    {
        public bool found;       // 有沒有資料可以挑
        public bool exact;       // 真的符合 (例如真的在下雨)；false = 全台都沒有，改用最接近的地點
        public WeatherData weather;
        public string note;      // 給玩家看的說明
    }

    /// <summary>從全台即時天氣裡，挑出「現在真的是這種天氣」的地點。</summary>
    public static class RealWeatherPicker
    {
        public static string KindName(DemoKind k)
        {
            switch (k)
            {
                case DemoKind.Clear: return "晴天";
                case DemoKind.Rain: return "雨天";
                case DemoKind.Hot: return "高溫";
                case DemoKind.Cold: return "寒流";
                case DemoKind.Windy: return "強風";
            }
            return "";
        }

        public static bool Matches(in WeatherData w, DemoKind k)
        {
            var e = WeatherRules.Classify(w);
            switch (k)
            {
                case DemoKind.Clear: return w.Condition == WeatherCondition.Clear && e == WeatherEffect.Comfort;
                case DemoKind.Rain: return WeatherRules.IsRain(w.Condition);
                case DemoKind.Hot: return (e & WeatherEffect.Hot) != 0;
                case DemoKind.Cold: return (e & WeatherEffect.Cold) != 0;
                case DemoKind.Windy: return (e & WeatherEffect.Windy) != 0;
            }
            return false;
        }

        /// <summary>分數越高越像這種天氣。</summary>
        static float Score(in WeatherData w, DemoKind k)
        {
            switch (k)
            {
                case DemoKind.Clear:
                    {
                        // 沒雨、濕度低、溫度接近 23°C、風小
                        float s = -Math.Abs(w.Temperature - 23f) * 2f - w.Humidity * 0.3f - w.WindSpeed * 0.2f;
                        if (w.Condition == WeatherCondition.Clear) s += 30f;
                        if (WeatherRules.IsRain(w.Condition)) s -= 100f;
                        return s;
                    }
                case DemoKind.Rain:
                    return (w.Condition == WeatherCondition.HeavyRain ? 1000f : WeatherRules.IsRain(w.Condition) ? 500f : 0f)
                           + w.Precipitation * 50f + w.Humidity;
                case DemoKind.Hot: return w.Temperature;
                case DemoKind.Cold: return -w.Temperature;
                case DemoKind.Windy: return w.WindSpeed;
            }
            return 0f;
        }

        public static DemoPick Pick(IList<WeatherData> scan, DemoKind k)
        {
            var r = new DemoPick();
            if (scan == null || scan.Count == 0) return r;
            int best = -1; float bestS = float.NegativeInfinity; bool bestExact = false;
            for (int i = 0; i < scan.Count; i++)
            {
                bool ex = Matches(scan[i], k);
                float s = Score(scan[i], k);
                // 真的符合的地點一律優先
                if (best < 0 || (ex && !bestExact) || (ex == bestExact && s > bestS)) { best = i; bestS = s; bestExact = ex; }
            }
            var w = scan[best];
            r.found = true; r.exact = bestExact; r.weather = w;
            r.note = Describe(w, k, bestExact);
            return r;
        }

        static string Describe(in WeatherData w, DemoKind k, bool exact)
        {
            string loc = w.Location;
            switch (k)
            {
                case DemoKind.Clear:
                    return exact ? $"{loc} 現在晴朗舒適 {w.Temperature:0.0}°C"
                                 : $"全台目前找不到晴朗舒適的地方，改用最接近的 {loc}";
                case DemoKind.Rain:
                    return exact ? $"{loc} 現在真的在下{(w.Condition == WeatherCondition.HeavyRain ? "大雨" : "雨")}"
                                 : $"全台目前都沒下雨，改用最潮濕的 {loc} (濕度 {w.Humidity:0}%)";
                case DemoKind.Hot:
                    return exact ? $"{loc} 現在 {w.Temperature:0.0}°C"
                                 : $"全台最熱是 {loc} {w.Temperature:0.0}°C，未達高溫門檻 {WeatherRules.HotTemp:0}°C";
                case DemoKind.Cold:
                    return exact ? $"{loc} 現在 {w.Temperature:0.0}°C"
                                 : $"全台最冷是 {loc} {w.Temperature:0.0}°C，未達寒流門檻 {WeatherRules.ColdTemp:0}°C";
                case DemoKind.Windy:
                    return exact ? $"{loc} 現在風速 {w.WindSpeed:0} km/h"
                                 : $"全台風最大是 {loc} {w.WindSpeed:0} km/h，未達強風門檻 {WeatherRules.WindyKmh:0} km/h";
            }
            return loc;
        }
    }
}
