using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ApexStrike.Tests
{
    /// <summary>
    /// 數位孿生 (真實氣象連動) 自動化測試：
    /// 氣象資料解析、天氣分類，以及每一種天氣對戰鬥的 Buff / Nerf 是否確實生效。
    /// </summary>
    public class WeatherTests
    {
        const InputBits N = InputBits.None, D = InputBits.Down, Fw = InputBits.Forward, Bk = InputBits.Back;

        static BattleSim NewSim(float dist, WeatherData? w, CharId p1 = CharId.Mom, CharId p2 = CharId.Mom)
        {
            var s = new BattleSim();
            s.Opt.training = true; s.Opt.infiniteMeter = true;
            s.Chars[0] = p1; s.Chars[1] = p2;
            s.Fam.randomItems = false; s.Fam.stageHazards = false;
            s.Env = w.HasValue ? WeatherRules.Build(w.Value) : EnvMods.Neutral;
            s.NewMatch();
            s.F[0].pos = new Vector3(-dist / 2, 0, 0);
            s.F[1].pos = new Vector3(dist / 2, 0, 0);
            s.BuildSkeletons();
            for (int i = 0; i < 5; i++) s.Tick(N, N);
            return s;
        }

        static List<SimEvent> Run(BattleSim s, int n, Func<int, InputBits> a, Func<int, InputBits> b)
        {
            var log = new List<SimEvent>();
            for (int i = 0; i < n; i++) { s.Tick(a(i), b(i)); log.AddRange(s.Events); }
            return log;
        }

        static Func<int, InputBits> Tap(InputBits b, int at = 0) => i => (i >= at && i < at + 2) ? b : N;

        static WeatherData Clear => WeatherRules.Preset(WeatherCondition.Clear);
        static WeatherData Rain => WeatherRules.Preset(WeatherCondition.Rain);
        static WeatherData Hot => WeatherRules.Preset(WeatherCondition.HeatWave);
        static WeatherData Cold => WeatherRules.Preset(WeatherCondition.ColdWave);
        static WeatherData Windy => WeatherRules.Preset(WeatherCondition.Cloudy, true);

        // ------------------------------------------------------------ 分類規則
        [Test]
        public void ClassifyByThresholds()
        {
            Assert.AreEqual(WeatherEffect.Comfort, WeatherRules.Classify(WeatherData.ComfortDefault), "離線預設 = 舒適晴天");
            Assert.AreEqual(WeatherEffect.Comfort, WeatherRules.Classify(Clear));
            Assert.AreEqual(WeatherEffect.Hot, WeatherRules.Classify(Hot));
            Assert.AreEqual(WeatherEffect.Cold, WeatherRules.Classify(Cold));
            Assert.AreEqual(WeatherEffect.Wet, WeatherRules.Classify(Rain));
            Assert.AreEqual(WeatherEffect.Comfort | WeatherEffect.Windy, WeatherRules.Classify(Windy));

            var w = Clear; w.Humidity = 85f;
            Assert.AreEqual(WeatherEffect.Wet, WeatherRules.Classify(w), "濕度 ≥ 80% 視同潮濕，不再算舒適");
            w = Clear; w.Temperature = 28f;
            Assert.AreEqual(WeatherEffect.Hot, WeatherRules.Classify(w), "28°C 起算高溫");
            w = Clear; w.Temperature = 15f;
            Assert.AreEqual(WeatherEffect.Cold, WeatherRules.Classify(w), "15°C 以下算寒流");
            w = Rain; w.Temperature = 12f;
            Assert.AreEqual(WeatherEffect.Wet | WeatherEffect.Cold, WeatherRules.Classify(w), "又冷又下雨 → 兩種效果都生效");

            Assert.IsTrue(EnvMods.Neutral.IsNeutral);
            Assert.AreEqual(1, WeatherRules.Describe(WeatherEffect.Comfort).Count, "晴天只有 Buff、沒有 Nerf");
            Assert.AreEqual(4, WeatherRules.Describe(WeatherEffect.Wet | WeatherEffect.Cold).Count);
        }

        [Test]
        public void ConditionFromChineseText()
        {
            Assert.AreEqual(WeatherCondition.Clear, WeatherRules.FromText("晴", 22f, 0f));
            Assert.AreEqual(WeatherCondition.Cloudy, WeatherRules.FromText("多雲", 22f, 0f));
            Assert.AreEqual(WeatherCondition.Rain, WeatherRules.FromText("陰有雨", 22f, 0f));
            Assert.AreEqual(WeatherCondition.HeavyRain, WeatherRules.FromText("陰有雷雨", 22f, 0f));
            Assert.AreEqual(WeatherCondition.Rain, WeatherRules.FromText("", 22f, 0.5f), "沒有描述但有雨量 → 雨");
            Assert.AreEqual(WeatherCondition.HeatWave, WeatherRules.FromText("晴", 33f, 0f));
            Assert.AreEqual(WeatherCondition.ColdWave, WeatherRules.FromText("陰", 10f, 0f));
        }

        // ------------------------------------------------------------ Open Data 解析
        const string SampleJson = @"{
          ""success"": ""true"",
          ""result"": { ""resource_id"": ""O-A0001-001"" },
          ""records"": { ""Station"": [
            { ""StationName"": ""中壢"", ""StationId"": ""C0C700"",
              ""ObsTime"": { ""DateTime"": ""2026-12-08T14:00:00+08:00"" },
              ""GeoInfo"": { ""CountyName"": ""桃園市"", ""TownName"": ""中壢區"" },
              ""WeatherElement"": { ""Weather"": ""晴"", ""Now"": { ""Precipitation"": 0.0 }, ""WindDirection"": 10, ""WindSpeed"": 2.0, ""AirTemperature"": 20.5, ""RelativeHumidity"": 70 } },
            { ""StationName"": ""壞掉的站"",
              ""GeoInfo"": { ""CountyName"": ""桃園市"", ""TownName"": ""大園區"" },
              ""WeatherElement"": { ""Weather"": ""-99"", ""AirTemperature"": -99, ""RelativeHumidity"": -99 } },
            { ""StationName"": ""大園"", ""StationId"": ""C0C620"",
              ""ObsTime"": { ""DateTime"": ""2026-12-08T14:10:00+08:00"" },
              ""GeoInfo"": { ""CountyName"": ""桃園市"", ""TownName"": ""大園區"" },
              ""WeatherElement"": { ""Weather"": ""陰有雨"", ""Now"": { ""Precipitation"": 1.5 }, ""WindDirection"": 45, ""WindSpeed"": 8.0, ""AirTemperature"": 17.2, ""RelativeHumidity"": 92 } }
          ] }
        }";

        [Test]
        public void CwaParserPicksTargetStation()
        {
            Assert.IsTrue(CwaParser.TryParse(SampleJson, "桃園市大園區", out var w, out var err), err);
            Assert.IsNull(err);
            Assert.AreEqual("大園", w.StationName, "選到目標鄉鎮、且有氣溫的測站 (略過缺測站)");
            Assert.AreEqual("桃園市大園區", w.Location);
            Assert.AreEqual(17.2f, w.Temperature, 0.01f);
            Assert.AreEqual(92f, w.Humidity, 0.01f);
            Assert.AreEqual(28.8f, w.WindSpeed, 0.01f, "8 m/s = 28.8 km/h");
            Assert.AreEqual(45f, w.WindDirection, 0.01f);
            Assert.AreEqual(WeatherCondition.Rain, w.Condition);
            Assert.AreEqual("12/08 14:10", w.LastUpdatedTime);
            Assert.AreEqual(WeatherEffect.Wet | WeatherEffect.Windy, WeatherRules.Classify(w));

            Assert.IsTrue(CwaParser.TryParse(SampleJson, "臺北市中正區", out var w2, out var err2));
            Assert.IsNotNull(err2, "找不到目標地區時會提示改用哪個測站");
        }

        [Test]
        public void CwaParserRejectsBadData()
        {
            Assert.IsFalse(CwaParser.TryParse("<html>401</html>", "桃園市大園區", out _, out var e1));
            StringAssert.Contains("JSON", e1);
            Assert.IsFalse(CwaParser.TryParse(@"{""success"":""false"",""message"":""Unauthorized""}", "", out _, out var e2));
            Assert.IsNotNull(e2);
            Assert.IsFalse(CwaParser.TryParse(@"{""success"":""true"",""records"":{""Station"":[]}}", "", out _, out _));
            var v = MiniJson.Parse(@"{""a"":[1,2.5,-3e2,true,null,""台\n""]}") as Dictionary<string, object>;
            var arr = v["a"] as List<object>;
            Assert.AreEqual(-300.0, (double)arr[2], 1e-9);
            Assert.AreEqual("台\n", arr[5]);
        }

        [Test]
        public void ConfigNeverHardcodesKey()
        {
            var c = new WeatherAPIConfig();
            Assert.AreEqual(WeatherAPIConfig.KeyPlaceholder, c.ApiKey);
            c.EnvKey = () => null;   // 不受本機環境變數影響
            Assert.IsFalse(c.HasKey, "預設是佔位字串 → 視為未設定金鑰，走離線模式");
            c.ApiKey = "CWA-TEST";
            Assert.IsTrue(c.HasKey);
            StringAssert.Contains("Authorization=CWA-TEST", c.BuildUrl());
        }

        // ------------------------------------------------------------ 氣象署授權碼與全台測站
        [Test]
        public void KeyComesFromEnvFirstThenConfig()
        {
            var c = new WeatherAPIConfig { EnvKey = () => null };
            Assert.IsFalse(c.HasKey, "沒有環境變數、設定檔是佔位字串 → 沒有授權碼");
            Assert.AreEqual("未設定", c.KeySource);

            c.ApiKey = "CWA-FROM-FILE";
            Assert.AreEqual("CWA-FROM-FILE", c.EffectiveKey);
            Assert.AreEqual("設定檔", c.KeySource);

            c.EnvKey = () => "  CWA-FROM-ENV  ";
            Assert.AreEqual("CWA-FROM-ENV", c.EffectiveKey, "環境變數優先 (去掉前後空白)");
            StringAssert.Contains("Authorization=CWA-FROM-ENV", c.BuildUrl());
            StringAssert.Contains("環境變數", c.KeySource);

            // 環境變數的授權碼不會被寫回設定檔
            c.ApiKey = WeatherAPIConfig.KeyPlaceholder;
            string json = JsonUtility.ToJson(c);
            StringAssert.DoesNotContain("CWA-FROM-ENV", json);
            Assert.IsTrue(c.HasKey);
        }

        [Test]
        public void PlayerEnteredKeyWinsAndStaysPrivate()
        {
            const string fake = "CWA-00000000-1111-2222-3333-444444444444";
            Assert.AreEqual(fake, WeatherAPIConfig.CleanKey("  setx CWA_API_KEY \"" + fake + "\"\r\n"), "連指令一起貼也只取授權碼");
            Assert.AreEqual("abc-123", WeatherAPIConfig.CleanKey(" abc-123\n"));
            Assert.AreEqual("", WeatherAPIConfig.CleanKey("　，。"));
            Assert.AreEqual("", WeatherAPIConfig.CleanKey(null));

            var c = new WeatherAPIConfig { EnvKey = () => "CWA-FROM-ENV", PlayerKey = fake };
            Assert.AreEqual(fake, c.EffectiveKey, "遊戲內輸入的優先");
            Assert.AreEqual("遊戲內輸入", c.KeySource);
            StringAssert.DoesNotContain(fake, JsonUtility.ToJson(c), "不會寫進設定檔");
            c.PlayerKey = null;
            Assert.AreEqual("CWA-FROM-ENV", c.EffectiveKey, "清除後改回其他來源");

            // 存在電腦裡的是加密過的內容
            string enc = LocalSecret.Protect(fake);
            Assert.IsNotNull(enc);
            StringAssert.DoesNotContain("CWA", enc);
            Assert.AreEqual(fake, LocalSecret.Unprotect(enc));
            Assert.IsNull(LocalSecret.Unprotect("not-valid-data"));
        }

        [Test]
        public void CwaParsesAllStationsInOneRequest()
        {
            Assert.IsTrue(CwaParser.TryParseAll(SampleJson, "桃園市大園區", out var local, out var all, out var err), err);
            Assert.AreEqual("大園", local.StationName, "本地天氣一樣挑目標鄉鎮");
            Assert.Greater(all.Count, 0);
            foreach (var w in all)
            {
                Assert.IsTrue(w.Real);
                Assert.Greater(w.Temperature, -90f, "缺氣溫的測站不放進全台清單");
                Assert.IsFalse(string.IsNullOrEmpty(w.Location));
            }
            Assert.IsTrue(all.Exists(w => w.StationName == "大園"));
            Assert.IsFalse(CwaParser.TryParseAll(@"{""success"":""false""}", "", out _, out _, out _));
        }

        // ------------------------------------------------------------ 沒有授權碼時的即時天氣 (Open-Meteo)
        const string OmArray = @"[
            {""latitude"":24.99,""longitude"":121.29,""elevation"":120.0,
             ""current"":{""time"":""2026-12-08T18:15"",""interval"":900,""temperature_2m"":24.7,""relative_humidity_2m"":89,
                          ""precipitation"":0.10,""weather_code"":51,""cloud_cover"":78,""wind_speed_10m"":4.4,""wind_direction_10m"":19}},
            {""latitude"":24.14,""longitude"":121.27,""elevation"":3320.0,""location_id"":1,
             ""current"":{""time"":""2026-12-08T18:15"",""interval"":900,""temperature_2m"":5.2,""relative_humidity_2m"":82,
                          ""precipitation"":0.00,""weather_code"":0,""cloud_cover"":11,""wind_speed_10m"":0.7,""wind_direction_10m"":180}},
            {""latitude"":22.03,""longitude"":121.51,""elevation"":338.0,""location_id"":2,
             ""current"":{""time"":""2026-12-08T18:15"",""interval"":900,""temperature_2m"":25.3,""relative_humidity_2m"":62,
                          ""precipitation"":0.00,""weather_code"":1,""cloud_cover"":21,""wind_speed_10m"":38.4,""wind_direction_10m"":45}}]";

        static TaiwanPlace[] Three => new[]
        {
            new TaiwanPlace("桃園市龜山區", "", 24.9925f, 121.3381f),
            new TaiwanPlace("南投縣仁愛鄉", "合歡山", 24.144f, 121.272f),
            new TaiwanPlace("臺東縣蘭嶼鄉", "蘭嶼", 22.045f, 121.548f),
        };

        [Test]
        public void OpenMeteoParsesMultiAndSingleLocation()
        {
            Assert.IsTrue(OpenMeteo.TryParse(OmArray, Three, out var list, out var err), err);
            Assert.AreEqual(3, list.Count);
            Assert.AreEqual("桃園市龜山區", list[0].Location);
            Assert.AreEqual(24.7f, list[0].Temperature, 1e-4f);
            Assert.AreEqual(89f, list[0].Humidity, 1e-4f);
            Assert.AreEqual(WeatherCondition.Rain, list[0].Condition, "WMO 51 毛毛雨 = 下雨");
            Assert.AreEqual("12/08 18:15", list[0].LastUpdatedTime);
            Assert.IsTrue(list[0].Real, "Open-Meteo 資料標記為真實資料");
            Assert.AreEqual("南投縣仁愛鄉 (合歡山)", list[1].Location);
            Assert.AreEqual(WeatherCondition.ColdWave, list[1].Condition, "高山 5°C = 寒流");
            Assert.AreEqual(38.4f, list[2].WindSpeed, 1e-4f, "風速單位直接是 km/h");

            // 只查一個地點時回傳單一物件
            string single = OmArray.Substring(OmArray.IndexOf('{'), OmArray.IndexOf("}},") + 2 - OmArray.IndexOf('{'));
            Assert.IsTrue(OpenMeteo.TryParse(single, new[] { Three[0] }, out var one, out err), err);
            Assert.AreEqual(1, one.Count);
            Assert.AreEqual(24.7f, one[0].Temperature, 1e-4f);

            Assert.IsFalse(OpenMeteo.TryParse(@"{""error"":true,""reason"":""Latitude must be in range""}", Three, out _, out err));
            StringAssert.Contains("Latitude", err);
            Assert.IsFalse(OpenMeteo.TryParse("<html>502</html>", Three, out _, out _));

            string url = OpenMeteo.BuildUrl(OpenMeteo.DefaultUrl, Three);
            StringAssert.Contains("latitude=24.9925,24.144,22.045", url);
            StringAssert.Contains("longitude=121.3381,121.272,121.548", url);
            StringAssert.DoesNotContain("Authorization", url, "Open-Meteo 不需要金鑰");
        }

        [Test]
        public void WmoCodesMapToConditions()
        {
            Assert.AreEqual(WeatherCondition.Clear, OpenMeteo.FromWmo(0, 22f, 0f));
            Assert.AreEqual(WeatherCondition.Cloudy, OpenMeteo.FromWmo(3, 22f, 0f));
            Assert.AreEqual(WeatherCondition.Cloudy, OpenMeteo.FromWmo(45, 22f, 0f), "霧");
            Assert.AreEqual(WeatherCondition.Rain, OpenMeteo.FromWmo(61, 22f, 0.3f));
            Assert.AreEqual(WeatherCondition.Rain, OpenMeteo.FromWmo(80, 22f, 0.5f), "陣雨");
            Assert.AreEqual(WeatherCondition.HeavyRain, OpenMeteo.FromWmo(65, 22f, 1f));
            Assert.AreEqual(WeatherCondition.HeavyRain, OpenMeteo.FromWmo(95, 22f, 0f), "雷雨");
            Assert.AreEqual(WeatherCondition.HeavyRain, OpenMeteo.FromWmo(61, 22f, 3f), "15 分鐘 3 mm = 大雨");
            Assert.AreEqual(WeatherCondition.HeatWave, OpenMeteo.FromWmo(1, 33f, 0f));
            Assert.AreEqual(WeatherCondition.ColdWave, OpenMeteo.FromWmo(2, 9f, 0f));
            Assert.AreEqual(WeatherCondition.ColdWave, OpenMeteo.FromWmo(73, -2f, 0.4f), "下雪算寒流");
            Assert.AreEqual(WeatherCondition.Rain, OpenMeteo.FromWmo(61, 12f, 0.4f), "冷雨仍是下雨 (分類時會同時有 寒流 + 潮濕)");
        }

        static WeatherData Place(string loc, float t, float hum, float wind, WeatherCondition c, float rain = 0f) =>
            new WeatherData { Location = loc, Temperature = t, Humidity = hum, WindSpeed = wind, Condition = c, Precipitation = rain, Real = true };

        [Test]
        public void PickerFindsPlacesWithRealWeather()
        {
            var scan = new List<WeatherData>
            {
                Place("桃園市龜山區", 19f, 75f, 8f, WeatherCondition.Cloudy),
                Place("宜蘭縣蘇澳鎮", 18f, 96f, 15f, WeatherCondition.Rain, 0.6f),
                Place("基隆市仁愛區", 18f, 97f, 12f, WeatherCondition.Rain, 0.2f),
                Place("屏東縣恆春鎮", 26f, 60f, 41f, WeatherCondition.Clear),
                Place("南投縣信義鄉 (玉山)", -1f, 70f, 20f, WeatherCondition.ColdWave),
                Place("臺南市中西區", 23f, 55f, 6f, WeatherCondition.Clear),
            };
            var rain = RealWeatherPicker.Pick(scan, DemoKind.Rain);
            Assert.IsTrue(rain.found && rain.exact);
            Assert.AreEqual("宜蘭縣蘇澳鎮", rain.weather.Location, "挑雨下最大的地方");
            StringAssert.Contains("真的在下雨", rain.note);
            Assert.IsTrue(rain.weather.Real);

            var cold = RealWeatherPicker.Pick(scan, DemoKind.Cold);
            Assert.AreEqual("南投縣信義鄉 (玉山)", cold.weather.Location);
            Assert.IsTrue(cold.exact);

            var wind = RealWeatherPicker.Pick(scan, DemoKind.Windy);
            Assert.AreEqual("屏東縣恆春鎮", wind.weather.Location);
            Assert.IsTrue(wind.exact);

            var clear = RealWeatherPicker.Pick(scan, DemoKind.Clear);
            Assert.AreEqual("臺南市中西區", clear.weather.Location, "晴朗、舒適、濕度低");
            Assert.IsTrue(clear.exact);
            Assert.AreEqual(WeatherEffect.Comfort, WeatherRules.Classify(clear.weather));

            // 冬天全台都沒有 28°C → 不造假，改用最熱的地點並說明
            var hot = RealWeatherPicker.Pick(scan, DemoKind.Hot);
            Assert.IsTrue(hot.found);
            Assert.IsFalse(hot.exact);
            Assert.AreEqual("屏東縣恆春鎮", hot.weather.Location);
            Assert.AreEqual(26f, hot.weather.Temperature, "沿用真實氣溫，不會被改成 28°C");
            StringAssert.Contains("未達高溫門檻", hot.note);

            // 全台都沒下雨 → 用最潮濕的地方
            var dry = scan.FindAll(w => !WeatherRules.IsRain(w.Condition));
            var r2 = RealWeatherPicker.Pick(dry, DemoKind.Rain);
            Assert.IsFalse(r2.exact);
            Assert.AreEqual("桃園市龜山區", r2.weather.Location);
            StringAssert.Contains("都沒下雨", r2.note);

            Assert.IsFalse(RealWeatherPicker.Pick(new List<WeatherData>(), DemoKind.Rain).found);
        }

        [Test]
        public void DefaultLocationIsGuishanAndOldConfigMigrates()
        {
            var c = new WeatherAPIConfig();
            Assert.AreEqual("桃園市龜山區", c.TargetLocation);
            Assert.AreEqual(24.99f, c.HomePlace.Lat, 0.02f);
            Assert.AreEqual(121.34f, c.HomePlace.Lon, 0.02f);
            Assert.IsFalse(c.Migrate(), "新版設定不需要升級");

            // 舊版設定檔 (沒有 ConfigVersion、預設大園區) → 升級成龜山區
            var old = new WeatherAPIConfig { ConfigVersion = 0, TargetLocation = "桃園市大園區", AutoCycleSeconds = 0 };
            Assert.IsTrue(old.Migrate());
            Assert.AreEqual("桃園市龜山區", old.TargetLocation);
            Assert.AreEqual(WeatherAPIConfig.CurrentVersion, old.ConfigVersion);
            Assert.AreEqual(30, old.AutoCycleSeconds, "缺少的輪播秒數補上預設值");

            // 使用者自己改過的地點不動
            var mine = new WeatherAPIConfig { ConfigVersion = 0, TargetLocation = "臺北市中正區" };
            mine.Migrate();
            Assert.AreEqual("臺北市中正區", mine.TargetLocation);
            Assert.AreEqual(25.03f, mine.HomePlace.Lat, 0.02f, "台/臺 都找得到");

            // 自訂經緯度優先
            var custom = new WeatherAPIConfig { TargetLocation = "我家", Latitude = 25.1f, Longitude = 121.2f };
            Assert.AreEqual(25.1f, custom.HomePlace.Lat, 1e-4f);
            Assert.AreEqual("我家", custom.HomePlace.Name);
        }

        [Test]
        public void TaiwanPlacesCoverTaiwanOnly()
        {
            var names = new HashSet<string>();
            foreach (var p in TaiwanPlaces.All)
            {
                Assert.IsTrue(names.Add(p.Name), "地點重複：" + p.Name);
                Assert.That(p.Lat, Is.InRange(21.8f, 26.4f), p.Name);
                Assert.That(p.Lon, Is.InRange(118.1f, 122.1f), p.Name);
            }
            Assert.GreaterOrEqual(TaiwanPlaces.All.Length, 40);
            Assert.IsTrue(TaiwanPlaces.TryFind("龜山區", out var g));
            Assert.AreEqual("桃園市龜山區", g.Name);
            Assert.IsTrue(TaiwanPlaces.TryFind("合歡山", out var h));
            Assert.AreEqual("南投縣仁愛鄉", h.Name);
            Assert.IsFalse(TaiwanPlaces.TryFind("東京都", out _));
        }

        // ------------------------------------------------------------ 天氣 → 戰鬥修正
        [Test]
        public void HotBoostsMeter()
        {
            int Gain(WeatherData? w)
            {
                var s = NewSim(1.0f, w);
                s.Opt.infiniteMeter = false; s.F[0].meter = 0; s.F[1].meter = 0;
                Run(s, 40, Tap(InputBits.RP), i => N);
                return s.F[0].meter;
            }
            int n = Gain(null), h = Gain(Hot);
            Assert.Greater(n, 0);
            Assert.AreEqual(Mathf.RoundToInt(n * 1.25f), h, 1, "高溫：能量累積 +25%");
        }

        static int FramesUntilIdle(BattleSim s, InputBits btn)
        {
            s.Tick(btn, N);
            for (int f = 1; f < 200; f++) { s.Tick(N, N); if (s.F[0].state == FState.Idle) return f; }
            return -1;
        }

        [Test]
        public void HotLengthensHeavyRecoveryOnly()
        {
            int heavyN = FramesUntilIdle(NewSim(4f, null), InputBits.RP);
            int heavyH = FramesUntilIdle(NewSim(4f, Hot), InputBits.RP);
            int jabN = FramesUntilIdle(NewSim(4f, null), InputBits.LP);
            int jabH = FramesUntilIdle(NewSim(4f, Hot), InputBits.LP);
            int rec = MoveList.Get(MoveId.Straight).recovery;
            Assert.AreEqual(Mathf.RoundToInt(rec * 0.15f), heavyH - heavyN, "高溫：重攻擊收招 +15%");
            Assert.AreEqual(jabN, jabH, "輕攻擊不受影響");

            // 前衝總長 +15%
            int Dash(WeatherData? w)
            {
                var s = NewSim(5f, w);
                var seq = new[] { Fw, N, Fw };
                for (int i = 0; i < seq.Length; i++) s.Tick(seq[i], N);
                int f = 0;
                while (s.F[0].state == FState.Dash && f < 60) { s.Tick(N, N); f++; }
                return f;
            }
            Assert.AreEqual(Mathf.RoundToInt(FC.DashFrames * 0.15f), Dash(Hot) - Dash(null), "高溫：衝刺後硬直延長");
        }

        static int FirstHitFrame(WeatherData? w, InputBits btn)
        {
            var s = NewSim(1.0f, w);
            for (int f = 0; f < 60; f++)
            {
                s.Tick(f < 2 ? btn : N, N);
                foreach (var e in s.Events) if (e.type == EvType.Hit && e.who == 0) return f;
            }
            return -1;
        }

        [Test]
        public void ColdDelaysNormalsAndDoublesLego()
        {
            int n = FirstHitFrame(null, InputBits.RP), c = FirstHitFrame(Cold, InputBits.RP);
            Assert.Greater(n, 0);
            Assert.AreEqual(2, c - n, "寒流：普通技起手 +2F");

            int Lego(WeatherData? w)
            {
                var s = NewSim(3f, w);
                s.SpawnTrap(-1, s.F[0].pos, -1);
                var log = Run(s, 5, i => N, i => N);
                foreach (var e in log) if (e.type == EvType.LegoStep) return e.value;
                return -1;
            }
            Assert.AreEqual(Lego(null) * 2, Lego(Cold), "寒流：樂高傷害 ×2");
        }

        [Test]
        public void ColdReducesChipDamage()
        {
            int Chip(WeatherData? w)
            {
                var s = NewSim(2.5f, w);
                var log = Run(s, 70, i => i < 2 ? D : i < 4 ? D | Fw : i < 6 ? Fw | InputBits.RP : N, i => Bk);   // 1P 拖鞋飛鏢、2P 按後防禦
                foreach (var e in log) if (e.type == EvType.Block) return e.value;
                return -1;
            }
            int n = Chip(null), c = Chip(Cold);
            Assert.Greater(n, 0, "必殺技被防禦會削血");
            Assert.AreEqual(n * 85 / 100, c, "寒流：防禦減傷 +15%");
        }

        [Test]
        public void RainMakesFloorSlippery()
        {
            float Slide(WeatherData? w)
            {
                var s = NewSim(5f, w);
                Run(s, 30, i => Fw, i => N);
                float x = s.F[0].pos.x;
                Run(s, 30, i => N, i => N);
                return s.F[0].pos.x - x;
            }
            Assert.AreEqual(0f, Slide(null), 1e-5f, "一般地板：放開就停");
            Assert.Greater(Slide(Rain), 0.1f, "雨天：煞車會往前滑");
        }

        [Test]
        public void RainPushesLightWeaponsFarther()
        {
            float Push(WeatherData? w, ItemType weapon)
            {
                var s = NewSim(1.0f, w);
                s.F[0].weapon = weapon; s.F[0].weaponDur = 9;
                float x = s.F[1].pos.x;
                Run(s, 30, Tap(InputBits.LP), i => N);
                return s.F[1].pos.x - x;
            }
            float n = Push(null, ItemType.Slipper), r = Push(Rain, ItemType.Slipper);
            Assert.Greater(n, 0.05f);
            Assert.AreEqual(n * 1.2f, r, 0.02f, "雨天：輕型武器擊退 +20%");
            Assert.AreEqual(Push(null, ItemType.Pan), Push(Rain, ItemType.Pan), 0.02f, "重型武器不受影響");
        }

        [Test]
        public void WindSpeedsAndDriftsProjectiles()
        {
            Vector3 Fly(WeatherData? w)
            {
                var s = NewSim(6f, w);
                Run(s, 6, i => i < 2 ? D : i < 4 ? D | Fw : Fw | InputBits.RP, i => N);
                int k = 0;
                while (!s.Proj[0].active && k++ < 40) s.Tick(N, N);
                Vector3 p0 = s.Proj[0].pos;
                for (int i = 0; i < 10; i++) s.Tick(N, N);
                return s.Proj[0].pos - p0;
            }
            Vector3 n = Fly(null), wd = Fly(Windy);
            Assert.AreEqual(n.x * 1.3f, wd.x, 0.01f, "強風：飛行速度 +30%");
            Assert.AreEqual(0f, n.z, 1e-5f);
            Assert.Greater(Mathf.Abs(wd.z), 0.02f, "強風：飛行道具側向偏移");
        }

        [Test]
        public void ComfortWalksFaster()
        {
            float Walk(WeatherData? w)
            {
                var s = NewSim(5f, w);
                float x = s.F[0].pos.x;
                Run(s, 30, i => Fw, i => N);
                return s.F[0].pos.x - x;
            }
            Assert.AreEqual(Walk(null) * 1.1f, Walk(Clear), 0.005f, "舒適晴天：移動速度 +10%");
        }

        [Test]
        public void WeatherKeepsDeterminismAndHp()
        {
            var w = Rain; w.WindSpeed = 40f; w.Temperature = 12f;   // 雨 + 寒流 + 強風一起
            BattleSim Play()
            {
                var s = new BattleSim();
                s.Chars[0] = CharId.Dad; s.Chars[1] = CharId.YoungerSister;
                s.Seed = 99;
                s.Env = WeatherRules.Build(w);
                s.NewMatch();
                var a = new AIController(6, 11); var b = new AIController(6, 22);
                for (int i = 0; i < 2400; i++) s.Tick(a.Poll(s, 0), b.Poll(s, 1));
                return s;
            }
            var s1 = Play(); var s2 = Play();
            Assert.AreEqual(s1.F[0].pos, s2.F[0].pos);
            Assert.AreEqual(s1.F[1].hp, s2.F[1].hp);
            Assert.AreEqual(s1.M.frame, s2.M.frame);
            Assert.AreEqual(FC.MaxHP, s1.F[0].maxHp, "天氣不會改血量");
            Assert.AreEqual(FC.MaxHP, s1.F[1].maxHp);
        }
    }
}
