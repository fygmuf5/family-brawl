using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>HUD 與選單 (IMGUI)：血量條 (含延遲扣血)、能量條、防禦耐久、計時、回合、連段數、提示文字、訓練資訊。</summary>
    public class Hud
    {
        readonly GameDirector g;
        Font font;
        GUIStyle st;
        Texture2D white;
        public float W = 1920f;
        const float H = 1080f;

        readonly float[] lagHp = { 2000, 2000 };
        readonly float[] lagDelay = new float[2];
        readonly int[] comboHits = new int[2], comboDmg = new int[2];
        readonly float[] comboT = new float[2];

        struct CalloutItem { public string text; public int side; public Color col; public float t; }
        readonly List<CalloutItem> callouts = new List<CalloutItem>();
        string announce, announce2; float announceT, announce2T; Color announceCol = Color.white;
        float time;

        public static readonly Color P1Col = new Color(0.35f, 0.75f, 1f);
        public static readonly Color P2Col = new Color(1f, 0.45f, 0.35f);
        static readonly Color P1Key = new Color(0.66f, 0.88f, 1f), P2Key = new Color(1f, 0.74f, 0.68f);   // 說明裡的按鍵小字 (調亮，比較好讀)
        static readonly Color Gold = new Color(1f, 0.85f, 0.3f);

        public Hud(GameDirector g) { this.g = g; }

        public void Callout(int side, string text, Color c) { callouts.Add(new CalloutItem { side = side, text = text, col = c, t = 1.3f }); if (callouts.Count > 6) callouts.RemoveAt(0); }
        public void Announce(string s, Color c, float t = 1.4f) { announce = s; announceT = t; announceCol = c; }
        public void Announce2(string s, float t = 2f) { announce2 = s; announce2T = t; }
        // 數位孿生：天氣切換提示
        string toast; float toastT;
        public void Toast(string s, float t = 2.4f) { toast = s; toastT = t; }

        public void ResetBars() { lagHp[0] = lagHp[1] = 2000; comboT[0] = comboT[1] = 0; callouts.Clear(); announce = null; announce2 = null; }

        public void Tick(float dt)
        {
            time += dt;
            announceT -= dt; announce2T -= dt; toastT -= dt;
            for (int i = callouts.Count - 1; i >= 0; i--)
            {
                var c = callouts[i]; c.t -= dt; callouts[i] = c;
                if (c.t <= 0) callouts.RemoveAt(i);
            }
            var sim = g.sim;
            if (sim == null) return;
            for (int i = 0; i < 2; i++)
            {
                float hp = Mathf.Max(0, sim.F[i].hp);
                if (hp > lagHp[i]) { lagHp[i] = hp; lagDelay[i] = 0; }
                else if (hp < lagHp[i])
                {
                    bool inCombo = sim.F[i].comboHits > 0 && (sim.F[i].state == FState.Hitstun || sim.F[i].state == FState.Juggle || sim.F[i].state == FState.WallSplat || sim.F[i].state == FState.Crumple);
                    if (inCombo) lagDelay[i] = 0.5f;
                    lagDelay[i] -= dt;
                    if (lagDelay[i] <= 0) lagHp[i] = Mathf.MoveTowards(lagHp[i], hp, dt * 900f);
                }
                int a = 1 - i;
                ref var d = ref sim.F[i];
                bool hurt = d.state == FState.Hitstun || d.state == FState.Juggle || d.state == FState.WallSplat || d.state == FState.Crumple || d.state == FState.Knockdown || d.state == FState.KO;
                if (hurt && d.comboHits >= 2) { comboHits[a] = d.comboHits; comboDmg[a] = d.comboDamage; comboT[a] = 1.6f; }
                else comboT[a] -= dt;
            }
        }

        void Init()
        {
            if (st != null) return;
            white = Texture2D.whiteTexture;
            try { font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft JhengHei UI", "Microsoft JhengHei", "Microsoft YaHei UI", "Microsoft YaHei", "PingFang TC", "Noto Sans CJK TC", "Arial Unicode MS", "Arial" }, 40); }
            catch { font = null; }
            st = new GUIStyle(GUI.skin.label) { richText = false, wordWrap = false, clipping = TextClipping.Overflow, fontStyle = FontStyle.Bold };
            if (font != null) st.font = font;
        }

        // ------------------------------------------------------------ 繪圖輔助
        void Box(Rect r, Color c) { var o = GUI.color; GUI.color = c; GUI.DrawTexture(r, white); GUI.color = o; }

        void Text(Rect r, string s, int size, Color c, TextAnchor a, float outline = 2f)
        {
            st.fontSize = size; st.alignment = a;
            var o = GUI.color;
            if (outline > 0)
            {
                GUI.color = new Color(0, 0, 0, c.a * 0.85f);
                GUI.Label(new Rect(r.x - outline, r.y, r.width, r.height), s, st);
                GUI.Label(new Rect(r.x + outline, r.y, r.width, r.height), s, st);
                GUI.Label(new Rect(r.x, r.y - outline, r.width, r.height), s, st);
                GUI.Label(new Rect(r.x, r.y + outline + 1, r.width, r.height), s, st);
            }
            GUI.color = c;
            GUI.Label(r, s, st);
            GUI.color = o;
        }

        bool Clicked(Rect r)
        {
            var e = Event.current;
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition)) { e.Use(); return true; }
            return false;
        }

        // ------------------------------------------------------------ 進入點
        public void Draw()
        {
            Init();
            float s = Screen.height / H;
            W = Screen.width / s;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1));

            if (g.sim != null && g.sim.M.flashFrames > 0) Box(new Rect(0, 0, W, H), new Color(0, 0, 0.05f, 0.55f));

            switch (g.screen)
            {
                case UiScreen.Title: DrawTitle(); break;
                case UiScreen.Controls: DrawControls(); break;
                case UiScreen.InGame: DrawBattle(); break;
                case UiScreen.Paused: DrawBattle(); DrawMenuOverlay("暫停", null); DrawPauseKeys(); break;
                case UiScreen.StageClear:
                    DrawBattle();
                    DrawMenuOverlay($"第 {g.ladderStage} 關 過關！", $"下一位對手：電腦 等級{g.ladderStage + 1}「{AIParams.Title(g.ladderStage + 1)}」\n難度提升！");
                    break;
                case UiScreen.GameOver:
                    DrawBattle();
                    DrawMenuOverlay("挑戰結束", $"本次連勝：{g.ladderStage - 1} 場　(敗於 電腦 等級{g.ladderStage})\n最佳紀錄：{g.bestStreak} 場");
                    break;
                case UiScreen.Result:
                    DrawBattle();
                    DrawMenuOverlay(g.sim.M.matchWinner == 0 ? "1P 獲勝！" : "2P 獲勝！", $"{g.names[0]}  {g.sim.F[0].roundWins} - {g.sim.F[1].roundWins}  {g.names[1]}");
                    break;
                case UiScreen.CharSelect: DrawCharSelect(); break;
                case UiScreen.Weather:
                    {
                        var wm = g.weather; var w = wm.Current;
                        string st2 = string.IsNullOrEmpty(w.StationName) ? "" : $" ({w.StationName}站)";
                        DrawMenuOverlay("天氣設定", $"{w.Location}{st2}　{w.Temperature:0.0}°C　{WeatherRules.ConditionName(w.Condition)}\n{wm.Status}");
                        Text(new Rect(0, 750, W, 70), "不用授權碼也有即時天氣 (Open-Meteo)。輸入自己的授權碼後，改用中央氣象署測站資料。\n授權碼可以到 opendata.cwa.gov.tw 免費申請，會加密存在這台電腦。", 22, new Color(0.85f, 0.88f, 0.95f), TextAnchor.UpperCenter, 1.5f);
                        Text(new Rect(0, H - 70, W, 36), "W S 選擇　Enter / U 確定　Esc 返回", 22, new Color(1, 1, 1, 0.7f), TextAnchor.MiddleCenter, 1.5f);
                        break;
                    }
                case UiScreen.WeatherKey:
                    DrawMenuOverlay("輸入氣象署授權碼", null);
                    {
                        var box = new Rect(W * 0.5f - 420f, 385f, 840f, 64f);
                        Box(box, new Color(0, 0, 0, 0.75f));
                        Box(new Rect(box.x, box.yMax - 4, box.width, 4), Gold);
                        int len = g.KeyLength;
                        Text(box, len == 0 ? "複製授權碼後按「貼上」，也可以直接打字" : new string('●', Mathf.Min(len, 40)) + $"　{len} 字", len == 0 ? 24 : 20,
                             len == 0 ? new Color(1, 1, 1, 0.5f) : Color.white, TextAnchor.MiddleCenter, 1f);
                    }
                    Text(new Rect(0, 750, W, 40), g.keyMessage, 28, new Color(1f, 0.85f, 0.4f), TextAnchor.MiddleCenter, 2f);
                    Text(new Rect(0, H - 70, W, 36), "↑ ↓ 選擇　Enter 確定　Esc 返回　(畫面不會顯示授權碼內容)", 22, new Color(1, 1, 1, 0.7f), TextAnchor.MiddleCenter, 1.5f);
                    break;
                case UiScreen.Display:
                    DrawMenuOverlay("畫面設定", "A D 或 ← → 切換選項，選好後按「套用」\n隨時可以按 Alt+Enter 切換視窗 / 全螢幕");
                    Text(new Rect(0, H - 70, W, 36), "W S 選擇　Enter / U 確定　Esc 返回", 22, new Color(1, 1, 1, 0.7f), TextAnchor.MiddleCenter, 1.5f);
                    break;
            }
            DrawToast();
            GUI.matrix = Matrix4x4.identity;
        }

        // ------------------------------------------------------------ 對戰 HUD
        void DrawBattle()
        {
            var sim = g.sim;
            float bw = W * 0.5f - 150f;
            for (int i = 0; i < 2; i++)
            {
                ref var f = ref sim.F[i];
                bool left = i == 0;
                float x = left ? 50f : W - 50f - bw;
                Box(new Rect(x - 4, 36, bw + 8, 40), new Color(0, 0, 0, 0.6f));
                float mhp = Mathf.Max(1, f.maxHp);
                float hpK = Mathf.Clamp01(f.hp / mhp);
                float lagK = Mathf.Clamp01(lagHp[i] / mhp);
                Color hpCol = hpK < 0.2f ? Color.Lerp(new Color(1f, 0.25f, 0.2f), new Color(1f, 0.6f, 0.2f), Mathf.PingPong(time * 3f, 1f)) : new Color(1f, 0.82f, 0.25f);
                if (left)
                {
                    Box(new Rect(x, 40, bw * lagK, 32), new Color(0.9f, 0.15f, 0.1f));
                    Box(new Rect(x, 40, bw * hpK, 32), hpCol);
                }
                else
                {
                    Box(new Rect(x + bw * (1 - lagK), 40, bw * lagK, 32), new Color(0.9f, 0.15f, 0.1f));
                    Box(new Rect(x + bw * (1 - hpK), 40, bw * hpK, 32), hpCol);
                }
                Box(new Rect(x, 40, bw, 3), new Color(1, 1, 1, 0.35f));

                // 防禦耐久
                if (f.guardGauge > 0)
                {
                    float gk = f.guardGauge / (float)FC.GuardGaugeMax;
                    float gw = bw * 0.45f;
                    float gx = left ? x : x + bw - gw;
                    Box(new Rect(gx, 78, gw, 7), new Color(0, 0, 0, 0.6f));
                    Box(new Rect(left ? gx : gx + gw * (1 - gk), 78, gw * gk, 7), Color.Lerp(new Color(0.4f, 0.8f, 1f), new Color(1f, 0.3f, 0.2f), gk));
                }

                // 名字 + 回合
                Text(new Rect(x, 88, bw, 40), g.names[i], 30, left ? P1Col : P2Col, left ? TextAnchor.UpperLeft : TextAnchor.UpperRight);
                // 道具 / Debuff 狀態
                {
                    var tags = new System.Text.StringBuilder();
                    if (f.weapon != ItemType.None) tags.Append($"［{Items.Get(f.weapon).name} ×{f.weaponDur}］ ");
                    if (f.reverseFrames > 0) tags.Append($"［方向反轉 {f.reverseFrames / 60f:0.0}s］ ");
                    if (f.noGuardFrames > 0) tags.Append($"［無法防禦 {f.noGuardFrames / 60f:0.0}s］ ");
                    if (tags.Length > 0)
                        Text(new Rect(x, 128, bw, 34), tags.ToString(), 22, new Color(1f, 0.9f, 0.55f), left ? TextAnchor.UpperLeft : TextAnchor.UpperRight, 1.5f);
                }
                for (int r = 0; r < FC.RoundsToWin; r++)
                {
                    float px = left ? (W * 0.5f - 110f - r * 34f) : (W * 0.5f + 84f + r * 34f);
                    bool won = f.roundWins > r;
                    Box(new Rect(px, 92, 24, 24), new Color(0, 0, 0, 0.7f));
                    if (won) Box(new Rect(px + 3, 95, 18, 18), Gold);
                }

                // 能量條 (Overdrive)
                float mw = 440f;
                float mx = left ? 50f : W - 50f - mw;
                float my = H - 78f;
                Box(new Rect(mx - 3, my - 3, mw + 6, 28), new Color(0, 0, 0, 0.65f));
                float mk = f.meter / (float)FC.MaxMeter;
                Color mc = f.odFrames > 0 ? Color.Lerp(new Color(1f, 0.4f, 0.9f), new Color(1f, 0.95f, 0.5f), Mathf.PingPong(time * 4f, 1f))
                         : mk >= 1f ? Color.Lerp(new Color(0.3f, 0.9f, 1f), Color.white, Mathf.PingPong(time * 3f, 1f)) : new Color(0.2f, 0.6f, 1f);
                Box(new Rect(left ? mx : mx + mw * (1 - mk), my, mw * mk, 22), mc);
                for (int k = 1; k < 4; k++) Box(new Rect(mx + mw * k / 4f, my, 2, 22), new Color(0, 0, 0, 0.5f));
                string ml = f.odFrames > 0 ? $"爆氣中  {f.odFrames / 60f:0.0} 秒  (再按爆氣 = 超必殺)" : mk >= 1f ? "爆氣就緒！按爆氣鍵發動" : "爆氣能量";
                Text(new Rect(mx, my - 34, mw, 30), ml, 22, f.odFrames > 0 ? Gold : Color.white, left ? TextAnchor.LowerLeft : TextAnchor.LowerRight);

                // 連段數
                if (comboT[i] > 0 && comboHits[i] >= 2)
                {
                    float a = Mathf.Clamp01(comboT[i] / 0.4f);
                    float cx = left ? 60f : W - 460f;
                    Text(new Rect(cx, 300, 400, 80), $"{comboHits[i]} 連擊", 64, new Color(1f, 0.85f, 0.3f, a), left ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, 3f);
                    Text(new Rect(cx, 370, 400, 40), $"{comboDmg[i]} 傷害", 28, new Color(1f, 1f, 1f, a), left ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight);
                }
            }

            // 計時器
            Box(new Rect(W * 0.5f - 62, 26, 124, 80), new Color(0, 0, 0, 0.7f));
            string tm = sim.Opt.training ? "∞" : Mathf.CeilToInt(sim.M.timer / 60f).ToString();
            Color tc = (!sim.Opt.training && sim.M.timer < 600) ? new Color(1f, 0.35f, 0.3f) : Color.white;
            Text(new Rect(W * 0.5f - 62, 26, 124, 80), tm, 56, tc, TextAnchor.MiddleCenter);

            // 模式資訊
            string info = g.ModeInfo();
            if (!string.IsNullOrEmpty(info)) Text(new Rect(W * 0.5f - 400, 126, 800, 36), info, 24, new Color(0.85f, 0.9f, 1f), TextAnchor.MiddleCenter);

            // 天氣：資訊列 + 生效效果標籤
            DrawTelemetryBar(0f);
            DrawModifierTags(168f);

            // 提示文字
            int[] stack = new int[2];
            foreach (var c in callouts)
            {
                float a = Mathf.Clamp01(c.t / 0.3f);
                float sc = 1f + Mathf.Clamp01((c.t - 1.1f) / 0.2f) * 0.4f;
                float cx = c.side == 0 ? 60f : W - 560f;
                float cy = 440f + stack[c.side] * 52f;
                stack[c.side]++;
                Text(new Rect(cx, cy, 500, 50), c.text, Mathf.RoundToInt(40 * sc), new Color(c.col.r, c.col.g, c.col.b, a), c.side == 0 ? TextAnchor.MiddleLeft : TextAnchor.MiddleRight, 3f);
            }

            // 大字公告
            if (announceT > 0 && announce != null)
            {
                float a = Mathf.Clamp01(announceT / 0.3f);
                float sc = 1f + Mathf.Clamp01((announceT - 1.1f) / 0.3f) * 0.6f;
                Text(new Rect(0, 340, W, 200), announce, Mathf.RoundToInt(130 * sc), new Color(announceCol.r, announceCol.g, announceCol.b, a), TextAnchor.MiddleCenter, 5f);
            }
            if (announce2T > 0 && announce2 != null)
                Text(new Rect(0, 530, W, 90), announce2, 64, new Color(1f, 0.9f, 0.4f, Mathf.Clamp01(announce2T / 0.3f)), TextAnchor.MiddleCenter, 4f);

            if (g.mode == GameMode.Tutorial) DrawTutorial();
            else if (g.showFrameData || g.mode == GameMode.Training) DrawFrameData();

            Text(new Rect(0, H - 40, W, 32), g.HintLine(), 20, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleCenter, 1.5f);
        }

        // ------------------------------------------------------------ 天氣資訊
        static readonly Color BuffCol = new Color(0.08f, 0.52f, 0.2f, 0.92f), NerfCol = new Color(0.68f, 0.12f, 0.11f, 0.92f);

        static Color SourceColor(WeatherSource s)
        {
            switch (s)
            {
                case WeatherSource.Live: return new Color(0.1f, 0.62f, 0.28f, 0.95f);
                case WeatherSource.DemoOverride: return new Color(0.95f, 0.5f, 0.08f, 0.95f);
                case WeatherSource.Offline: return new Color(0.42f, 0.42f, 0.48f, 0.95f);
            }
            return new Color(0.2f, 0.45f, 0.9f, 0.95f);
        }

        float TextWidth(string s, int size)
        {
            st.fontSize = size;
            return st.CalcSize(new GUIContent(s)).x;
        }

        /// <summary>即時環境資訊列：資料來源、地點、氣溫、濕度、風速、天氣圖示。</summary>
        void DrawTelemetryBar(float y)
        {
            var wm = g.weather;
            if (wm == null) return;
            var w = wm.Current;
            bool windy = w.WindSpeed >= WeatherRules.WindyKmh;
            string loc = string.IsNullOrEmpty(w.Location) ? wm.Config.TargetLocation : w.Location;
            string line = $"{loc}　{WeatherRules.ConditionName(w.Condition)}　{w.Temperature:0.0}°C　濕度 {w.Humidity:0}%　風速 {w.WindSpeed:0.0} km/h";
            if (w.Real && !string.IsNullOrEmpty(w.LastUpdatedTime)) line += "　" + TimeOnly(w.LastUpdatedTime);
            else if (wm.Source == WeatherSource.DemoOverride) line += "　(模擬)";
            if (wm.AutoCycle) line += $"　輪播 {Mathf.CeilToInt(wm.CycleRemaining)}s";
            string tag = wm.SourceTag;
            float tagW = TextWidth(tag, 20) + 24f;
            float lineW = TextWidth(line, 20) + 16f;
            float total = tagW + 40f + lineW;
            float x = W * 0.5f - total * 0.5f;
            Box(new Rect(x, y, total, 32), new Color(0, 0, 0, 0.62f));
            Box(new Rect(x, y, tagW, 32), SourceColor(wm.Source));
            Text(new Rect(x, y, tagW, 32), tag, 20, Color.white, TextAnchor.MiddleCenter, 1f);
            GUI.DrawTexture(new Rect(x + tagW + 6, y + 2, 28, 28), WeatherIcons.Get(w.Condition, windy));
            Text(new Rect(x + tagW + 40, y, lineW, 32), line, 20, Color.white, TextAnchor.MiddleLeft, 1f);
        }

        /// <summary>「12/08 18:15」→「18:15」。</summary>
        static string TimeOnly(string t)
        {
            int i = t.LastIndexOf(' ');
            return i >= 0 ? t.Substring(i + 1) : t;
        }

        /// <summary>生效效果標籤：綠底 Buff、紅底 Nerf。</summary>
        void DrawModifierTags(float y)
        {
            var tw = g.twin;
            if (tw == null) return;
            var items = new List<(string text, Color col)>();
            if (tw.suspendMods) return;   // 教學模式：天氣不影響數值，不顯示標籤
            foreach (var t in tw.Tags) items.Add(((t.buff ? "[Buff] " : "[Nerf] ") + t.text, t.buff ? BuffCol : NerfCol));
            if (items.Count == 0) return;
            const int size = 19;
            float gap = 8f;
            float total = -gap;
            var widths = new float[items.Count];
            for (int i = 0; i < items.Count; i++) { widths[i] = TextWidth(items[i].text, size) + 20f; total += widths[i] + gap; }
            float maxW = W - 120f;
            // 太長就分兩行
            int split = items.Count;
            if (total > maxW)
            {
                float acc = -gap;
                for (int i = 0; i < items.Count; i++) { acc += widths[i] + gap; if (acc > total * 0.5f) { split = i + 1; break; } }
            }
            for (int row = 0; row < 2; row++)
            {
                int a = row == 0 ? 0 : split, b = row == 0 ? split : items.Count;
                if (a >= b) break;
                float rw = -gap;
                for (int i = a; i < b; i++) rw += widths[i] + gap;
                float x = W * 0.5f - rw * 0.5f, yy = y + row * 34f;
                for (int i = a; i < b; i++)
                {
                    Box(new Rect(x, yy, widths[i], 30), items[i].col);
                    Text(new Rect(x, yy, widths[i], 30), items[i].text, size, Color.white, TextAnchor.MiddleCenter, 1f);
                    x += widths[i] + gap;
                }
            }
        }

        /// <summary>標題畫面：今日天氣預覽 + API 連線狀態 + 會產生的場地效果。</summary>
        void DrawWeatherPanel()
        {
            var wm = g.weather; var tw = g.twin;
            if (wm == null || tw == null) return;
            var w = wm.Current;
            float pw = Mathf.Min(520f, W * 0.5f - 320f);
            if (pw < 300f) return;
            float px = W * 0.5f + 300f + (W * 0.5f - 300f - pw) * 0.5f, py = 372f;
            var tags = tw.Tags;
            float ph = 296f + tags.Count * 38f;
            Box(new Rect(px, py, pw, ph), new Color(0.02f, 0.03f, 0.06f, 0.78f));
            Box(new Rect(px, py, pw, 6), SourceColor(wm.Source));
            Text(new Rect(px + 20, py + 14, pw - 40, 36), "今日天氣", 28, Gold, TextAnchor.MiddleLeft, 1.5f);

            float y = py + 58;
            string tag = wm.SourceTag;
            float tagW = TextWidth(tag, 19) + 20f;
            Box(new Rect(px + 20, y, tagW, 28), SourceColor(wm.Source));
            Text(new Rect(px + 20, y, tagW, 28), tag, 19, Color.white, TextAnchor.MiddleCenter, 1f);
            string sub = wm.Source == WeatherSource.DemoOverride ? wm.OverrideName : "";
            if (wm.AutoCycle) sub = (string.IsNullOrEmpty(sub) ? "" : sub + "　") + $"自動輪播 {Mathf.CeilToInt(wm.CycleRemaining)} 秒後切換";
            if (!string.IsNullOrEmpty(sub))
                Text(new Rect(px + 30 + tagW, y, pw - tagW - 50, 28), sub, 19, new Color(0.85f, 0.88f, 0.95f), TextAnchor.MiddleLeft, 1f);

            y += 40;
            bool windy = w.WindSpeed >= WeatherRules.WindyKmh;
            GUI.DrawTexture(new Rect(px + 20, y, 104, 104), WeatherIcons.Get(w.Condition, windy));
            string loc = string.IsNullOrEmpty(w.Location) ? wm.Config.TargetLocation : w.Location;
            if (!string.IsNullOrEmpty(w.StationName) && wm.Source == WeatherSource.Live) loc += $" ({w.StationName}站)";
            Text(new Rect(px + 140, y, pw - 160, 32), loc, 24, Color.white, TextAnchor.MiddleLeft, 1f);
            Text(new Rect(px + 140, y + 30, pw - 160, 52), $"{w.Temperature:0.0}°C　{WeatherRules.ConditionName(w.Condition)}", 42, Color.white, TextAnchor.MiddleLeft, 2f);
            Text(new Rect(px + 140, y + 80, pw - 160, 28), $"濕度 {w.Humidity:0}%　風速 {w.WindSpeed:0.0} km/h", 21, new Color(0.8f, 0.9f, 1f), TextAnchor.MiddleLeft, 1f);
            Text(new Rect(px + 20, y + 112, pw - 40, 26), wm.Status, 18, new Color(0.7f, 0.75f, 0.85f), TextAnchor.MiddleLeft, 1f);
            y += 150;
            Text(new Rect(px + 20, y, pw - 40, 32), "場地效果：" + tw.EffectName, 24, Gold, TextAnchor.MiddleLeft, 1.5f);
            y += 38;
            foreach (var t in tags)
            {
                string s = (t.buff ? "[Buff] " : "[Nerf] ") + t.text;
                float tw2 = Mathf.Min(pw - 40f, TextWidth(s, 19) + 20f);
                Box(new Rect(px + 20, y, tw2, 30), t.buff ? BuffCol : NerfCol);
                Text(new Rect(px + 20, y, tw2, 30), s, 19, Color.white, TextAnchor.MiddleCenter, 1f);
                y += 38;
            }
        }

        void DrawToast()
        {
            if (toastT <= 0f || string.IsNullOrEmpty(toast)) return;
            float a = Mathf.Clamp01(toastT / 0.3f);
            float y = g.screen == UiScreen.InGame || g.screen == UiScreen.Paused ? 244f : 40f;
            float w = TextWidth(toast, 28) + 48f;
            Box(new Rect(W * 0.5f - w * 0.5f, y, w, 48), new Color(0.02f, 0.05f, 0.12f, 0.8f * a));
            Text(new Rect(W * 0.5f - w * 0.5f, y, w, 48), toast, 28, new Color(1f, 0.92f, 0.5f, a), TextAnchor.MiddleCenter, 2f);
        }

        void DrawFrameData()
        {
            var sim = g.sim;
            float x = 50, y = 560, w = 470;
            Box(new Rect(x - 10, y - 10, w, 330), new Color(0, 0, 0, 0.55f));
            Text(new Rect(x, y, w, 30), "幀數資訊", 24, Gold, TextAnchor.UpperLeft, 1.5f);
            y += 36;
            for (int i = 0; i < 2; i++)
            {
                ref var f = ref sim.F[i];
                string st2 = StateName(f.state);
                if (f.IsAttacking) st2 += $" [{f.Move.name} {f.moveFrame}F]";
                Text(new Rect(x, y, w, 26), $"{i + 1}P：{st2}", 19, i == 0 ? P1Col : P2Col, TextAnchor.UpperLeft, 1f);
                y += 26;
            }
            var mv = sim.M.lastAdvMove0;
            if (mv != MoveId.None)
            {
                var m = MoveList.Get(mv);
                int adv = sim.M.lastAdv0;
                string advS = adv == BattleSim.AdvKnockdown ? "倒地/浮空" : (adv >= 0 ? "+" + adv : adv.ToString());
                Color ac = adv == BattleSim.AdvKnockdown ? Gold : adv >= 0 ? new Color(0.4f, 1f, 0.5f) : new Color(1f, 0.45f, 0.4f);
                Text(new Rect(x, y + 6, w, 28), $"最近：{m.name} ({m.cmd})", 20, Color.white, TextAnchor.UpperLeft, 1f);
                Text(new Rect(x, y + 32, w, 28), $"發生 {m.startup}F / 持續 {m.active}F / 收招 {m.recovery}F", 19, new Color(0.85f, 0.85f, 0.9f), TextAnchor.UpperLeft, 1f);
                Text(new Rect(x, y + 58, w, 30), $"{(sim.M.lastAdvHit0 ? "命中" : "被防")}  幀數差 {advS}", 24, ac, TextAnchor.UpperLeft, 1.5f);
            }
            y += 96;
            Text(new Rect(x, y, w, 26), "輸入歷史 (1P)", 19, Gold, TextAnchor.UpperLeft, 1f);
            y += 26;
            var hist = g.inputHistory;
            for (int k = hist.Count - 1, n = 0; k >= 0 && n < 5; k--, n++)
            {
                Text(new Rect(x, y, w, 24), $"{hist[k].frames,3}F  {InputUtil.ToNotation(hist[k].bits)}", 18, new Color(1, 1, 1, 1f - n * 0.15f), TextAnchor.UpperLeft, 1f);
                y += 22;
            }
        }

        // ------------------------------------------------------------ 選單
        void DrawMenuList(string[] items, float y, float w = 560f)
        {
            float x = W * 0.5f - w * 0.5f;
            for (int i = 0; i < items.Length; i++)
            {
                var r = new Rect(x, y + i * 64, w, 56);
                bool sel = g.menuIndex == i;
                Box(r, sel ? new Color(0.15f, 0.45f, 1f, 0.85f) : new Color(0, 0, 0, 0.55f));
                if (sel) Box(new Rect(r.x, r.y, 6, r.height), Gold);
                Text(r, items[i], 30, sel ? Color.white : new Color(0.8f, 0.85f, 0.95f), TextAnchor.MiddleCenter, 1.5f);
                if (Clicked(r)) { g.menuIndex = i; g.MenuConfirm(); }
            }
        }

        void DrawCharSelect()
        {
            Box(new Rect(0, 0, W, H), new Color(0.05f, 0.03f, 0.02f, 0.82f));
            string title = g.pendingMode == GameMode.Versus ? "選擇角色 (雙人對戰)" : g.pendingMode == GameMode.Training ? "選擇角色 (訓練模式)" : "選擇角色 (單人挑戰)";
            Text(new Rect(0, 22, W, 70), title, 52, Gold, TextAnchor.MiddleCenter, 3f);
            int n = Roster.Count;
            float gap = 16f;
            float cw = Mathf.Min(300f, (W - 100f) / n - gap), ch = 318f;
            float x0 = W * 0.5f - (cw * n + gap * (n - 1)) * 0.5f, y0 = 108f;
            bool trainingDummy = g.pendingMode == GameMode.Training && g.picked[0];
            bool showP2 = g.pendingMode == GameMode.Versus || g.pendingMode == GameMode.Training;
            for (int i = 0; i < n; i++)
            {
                var d = Roster.All[i];
                var col = Palette.For(d.id, 0).top;
                float x = x0 + i * (cw + gap);
                var r = new Rect(x, y0, cw, ch);
                bool p1 = (int)g.pick[0] == i, p2 = (int)g.pick[1] == i;
                Box(r, new Color(col.r * 0.35f, col.g * 0.35f, col.b * 0.35f, 0.92f));
                Box(new Rect(x, y0, cw, 8), col);
                if (p1) { Box(new Rect(x - 4, y0 - 4, cw + 8, 4), P1Col); Box(new Rect(x - 4, y0 + ch, cw + 8, 4), P1Col); Text(new Rect(x + 8, y0 + 12, 60, 30), "1P", 24, P1Col, TextAnchor.UpperLeft, 2f); }
                if (showP2 && p2) { Box(new Rect(x - 4, y0 - 10, cw + 8, 4), P2Col); Box(new Rect(x - 4, y0 + ch + 6, cw + 8, 4), P2Col); Text(new Rect(x + cw - 68, y0 + 12, 60, 30), "2P", 24, P2Col, TextAnchor.UpperRight, 2f); }
                Text(new Rect(x, y0 + 26, cw, 56), d.name, 44, Color.white, TextAnchor.MiddleCenter, 3f);
                Text(new Rect(x, y0 + 84, cw, 30), d.role, 21, Gold, TextAnchor.MiddleCenter, 1.5f);
                float sy = y0 + 126;
                string[] statName = { "力量", "速度", "距離", "耐打" };
                int[] stat = { d.statPower, d.statSpeed, d.statReach, d.statDefense };
                float bw = (cw - 110f) / 5f;
                for (int k = 0; k < 4; k++)
                {
                    Text(new Rect(x + 18, sy, 70, 28), statName[k], 20, new Color(0.85f, 0.85f, 0.9f), TextAnchor.MiddleLeft, 1f);
                    for (int b = 0; b < 5; b++) Box(new Rect(x + 84 + b * bw, sy + 7, bw - 5, 14), b < stat[k] ? col : new Color(1, 1, 1, 0.12f));
                    sy += 32;
                }
                Text(new Rect(x + 18, sy + 6, cw - 36, 28), $"體力 {d.maxHp}", 20, Color.white, TextAnchor.MiddleLeft, 1f);
                if (Clicked(r))
                {
                    int slot = trainingDummy ? 1 : 0;
                    g.pick[slot] = (CharId)i;
                }
            }

            // 詳細資料：1P (左) / 2P 或木樁 (右)
            float py = y0 + ch + 26, ph = 360f;
            if (showP2)
            {
                float pw = (W - 140f) * 0.5f;
                DrawCharDetail(new Rect(60, py, pw, ph), Roster.Get(g.pick[0]), P1Col, "1P");
                DrawCharDetail(new Rect(80 + pw, py, pw, ph), Roster.Get(g.pick[1]), P2Col, g.pendingMode == GameMode.Training ? "木樁" : "2P");
            }
            else
            {
                float pw = Mathf.Min(1000f, W - 120f);
                DrawCharDetail(new Rect(W * 0.5f - pw * 0.5f, py, pw, ph), Roster.Get(g.pick[0]), P1Col, "1P");
            }

            // 狀態 / 操作說明
            float by = py + ph + 14;
            string p1s = g.picked[0] ? $"1P：{Roster.Get(g.pick[0]).name} 決定！" : "1P：A / D 選擇　U 確定";
            string p2s = "";
            if (g.pendingMode == GameMode.Versus) p2s = g.picked[1] ? $"2P：{Roster.Get(g.pick[1]).name} 決定！" : "2P：← / → 選擇　數字 4 確定";
            if (g.pendingMode == GameMode.Training) p2s = g.picked[0] ? (g.picked[1] ? "木樁決定！" : "接著幫木樁選角：A / D 選擇　U 確定") : "";
            if (g.pendingMode == GameMode.VsCpu) p2s = "對手：每過一關換一位家人、換一個場景";
            Text(new Rect(60, by, W * 0.5f - 80, 40), p1s, 28, P1Col, TextAnchor.MiddleLeft, 2f);
            Text(new Rect(W * 0.5f, by, W * 0.5f - 60, 40), p2s, 28, P2Col, TextAnchor.MiddleRight, 2f);
            if (g.pendingMode != GameMode.VsCpu)
                Text(new Rect(0, by + 50, W, 40), $"場景：◀ {Stages.Get(g.stagePick).name} ▶　(Q / E 切換)", 28, Gold, TextAnchor.MiddleCenter, 2f);
            Text(new Rect(0, H - 50, W, 36), "J 取消　Esc 回主選單　(滑鼠也可以點角色卡)", 22, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleCenter, 1.5f);
        }

        void DrawCharDetail(Rect r, CharacterDef d, Color who, string label)
        {
            var col = Palette.For(d.id, 0).top;
            Box(r, new Color(0, 0, 0, 0.6f));
            Box(new Rect(r.x, r.y, 6, r.height), who);
            Text(new Rect(r.x + 22, r.y + 10, r.width - 40, 44), $"{label}　{d.name}", 34, Color.white, TextAnchor.MiddleLeft, 2f);
            Text(new Rect(r.x + 22, r.y + 10, r.width - 44, 44), d.role, 22, Gold, TextAnchor.MiddleRight, 1.5f);
            float y = r.y + 62;
            st.wordWrap = true;
            foreach (var t in d.traits)
            {
                Text(new Rect(r.x + 26, y, r.width - 50, 30), "・" + t, 20, new Color(0.95f, 0.92f, 0.85f), TextAnchor.UpperLeft, 1f);
                y += 30;
            }
            st.wordWrap = false;
            y += 8;
            Text(new Rect(r.x + 26, y, r.width - 50, 28), "必殺技", 22, Gold, TextAnchor.MiddleLeft, 1f);
            y += 30;
            foreach (var spc in d.specials)
            {
                Text(new Rect(r.x + 40, y, r.width - 60, 26), $"{MoveList.Get(spc.move).name}　{spc.Notation()}", 20, Color.Lerp(col, Color.white, 0.6f), TextAnchor.MiddleLeft, 1f);
                y += 27;
            }
            Text(new Rect(r.x + 40, y, r.width - 60, 26), "沖天拳　→↓↘+重拳 (全員共通)", 20, new Color(0.8f, 0.8f, 0.85f), TextAnchor.MiddleLeft, 1f);
        }

        void DrawTitle()
        {
            Box(new Rect(0, 0, W, H), new Color(0, 0, 0.02f, 0.35f));
            float pulse = 0.85f + 0.15f * Mathf.Sin(time * 2f);
            Text(new Rect(0, 110, W, 170), "家庭大亂鬥", 150, new Color(1f, 0.55f + 0.25f * pulse, 0.35f, 1f), TextAnchor.MiddleCenter, 6f);
            Text(new Rect(0, 270, W, 50), "FAMILY BRAWL　一家人的 3D 格鬥", 38, Gold, TextAnchor.MiddleCenter, 2f);
            DrawMenuList(g.MenuItems(), 400);
            DrawWeatherPanel();
            Text(new Rect(0, H - 120, W, 40), $"單人挑戰最佳紀錄：連勝 {g.bestStreak} 場", 26, Color.white, TextAnchor.MiddleCenter, 1.5f);
            Text(new Rect(0, H - 70, W, 36), "W S 選擇　Enter / U 確定　(滑鼠亦可點選)", 22, new Color(1, 1, 1, 0.7f), TextAnchor.MiddleCenter, 1.5f);
        }

        void DrawMenuOverlay(string title, string sub)
        {
            Box(new Rect(0, 0, W, H), new Color(0, 0, 0, 0.6f));
            Text(new Rect(0, 200, W, 140), title, 110, Gold, TextAnchor.MiddleCenter, 5f);
            if (sub != null) Text(new Rect(0, 340, W, 100), sub, 32, Color.white, TextAnchor.MiddleCenter, 2f);
            DrawMenuList(g.MenuItems(), 480);
        }

        // ------------------------------------------------------------ 暫停畫面：雙方按鍵表 + 自己角色的必殺技
        void DrawPauseKeys()
        {
            float pw = Mathf.Min(460f, W * 0.5f - 280f - 50f);
            if (pw < 300f) return;   // 視窗太窄就不畫，避免蓋到選單
            DrawKeyPanel(W * 0.5f - 280f - 25f - pw, pw, 0);
            if (g.mode == GameMode.Versus) DrawKeyPanel(W * 0.5f + 280f + 25f, pw, 1);
        }

        void DrawKeyPanel(float x, float w, int who)
        {
            var d = Roster.Get(g.sim.Chars[who]);
            Color col = who == 0 ? P1Col : P2Col;
            const float y0 = 360f, rowH = 34f;
            float h = 66f + Guide.KeyTable.Length * rowH + 48f + (d.specials.Length + 1) * 56f + 34f;
            Box(new Rect(x, y0, w, h), new Color(0.02f, 0.03f, 0.06f, 0.85f));
            Box(new Rect(x, y0, w, 5), col);
            Text(new Rect(x + 18, y0 + 12, w - 36, 40), (who == 0 ? "1P 操作" : "2P 操作 (數字鍵盤)"), 28, col, TextAnchor.MiddleLeft, 1.5f);
            float y = y0 + 58f;
            foreach (var k in Guide.KeyTable)
            {
                Text(new Rect(x + 18, y, w - 36, rowH), k.act, 21, GuideText, TextAnchor.MiddleLeft, 1f);
                Text(new Rect(x + 18, y, w - 36, rowH), who == 0 ? k.p1 : k.p2, 22, Color.white, TextAnchor.MiddleRight, 1f);
                y += rowH;
            }
            y += 8f;
            Text(new Rect(x + 18, y, w - 36, 36), d.name + " 必殺技", 24, Gold, TextAnchor.MiddleLeft, 1.5f);
            y += 40f;
            foreach (var s in d.specials) { DrawKeyMove(x, w, y, MoveList.Get(s.move).name, s.Notation(), who); y += 56f; }
            DrawKeyMove(x, w, y, "沖天拳 (全員共通)", "→↓↘+重拳", who);
            y += 56f;
            Text(new Rect(x + 18, y, w - 36, 28), who == 0 ? "以面向右為準，面向左時左右相反" : "以面向左為準，面向右時左右相反", 18, GuideDim, TextAnchor.MiddleLeft, 1f);
        }

        void DrawKeyMove(float x, float w, float y, string name, string cmd, int who)
        {
            Text(new Rect(x + 18, y, w - 36, 28), name, 21, GuideText, TextAnchor.MiddleLeft, 1f);
            Text(new Rect(x + 18, y, w - 36, 28), cmd, 20, Gold, TextAnchor.MiddleRight, 1f);
            Text(new Rect(x + 18, y + 26, w - 36, 26), who == 0 ? Guide.Keys1P(cmd) : Guide.Keys2P(cmd), 20, who == 0 ? P1Key : P2Key, TextAnchor.MiddleRight, 1f);
        }

        // ------------------------------------------------------------ 操作說明：分頁 + 捲動
        GUIStyle wrap;
        float guideCur;
        int guideShownTab = -1;
        static readonly Color GuideBlue = new Color(0.55f, 0.8f, 1f);
        static readonly Color GuideText = new Color(0.92f, 0.93f, 0.97f);
        static readonly Color GuideDim = new Color(0.72f, 0.75f, 0.82f);

        float WrapH(string s, int size, float w)
        {
            s = s.TrimEnd('。');
            wrap.fontSize = size;
            return wrap.CalcHeight(new GUIContent(s), w);
        }

        void WrapText(Rect r, string s, int size, Color c)
        {
            s = s.TrimEnd('。');   // 避免句號單獨掉到下一行
            wrap.fontSize = size;
            var o = GUI.color;
            GUI.color = new Color(0, 0, 0, c.a * 0.8f);
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), s, wrap);
            GUI.color = c;
            GUI.Label(r, s, wrap);
            GUI.color = o;
        }

        void DrawControls()
        {
            if (wrap == null) wrap = new GUIStyle(st) { wordWrap = true, alignment = TextAnchor.UpperLeft, clipping = TextClipping.Overflow };
            var pages = Guide.Pages;
            int tab = Mathf.Clamp(g.guideTab, 0, pages.Length - 1);
            var page = pages[tab];

            Box(new Rect(0, 0, W, H), new Color(0, 0, 0.03f, 0.92f));
            Text(new Rect(0, 14, W, 64), "操作說明", 50, Gold, TextAnchor.MiddleCenter, 3f);

            // 分頁列
            float cw = Mathf.Min(1680f, W - 80f);
            float cx = W * 0.5f - cw * 0.5f;
            float tabY = 86f, tabH = 54f, gap = 8f;
            float tw = (cw - gap * (pages.Length - 1)) / pages.Length;
            for (int i = 0; i < pages.Length; i++)
            {
                var r = new Rect(cx + i * (tw + gap), tabY, tw, tabH);
                bool sel = i == tab;
                Color accent = pages[i].isChar ? Palette.For(pages[i].who, 0).top : Gold;
                Box(r, sel ? new Color(accent.r * 0.45f, accent.g * 0.45f, accent.b * 0.45f, 0.98f) : new Color(1, 1, 1, 0.07f));
                Box(new Rect(r.x, sel ? r.y : r.yMax - 4, r.width, sel ? 6 : 4), sel ? accent : new Color(accent.r, accent.g, accent.b, 0.45f));
                Text(r, pages[i].tab, sel ? 28 : 25, sel ? Color.white : new Color(0.78f, 0.82f, 0.9f), TextAnchor.MiddleCenter, 1.5f);
                if (Clicked(r)) g.SetGuideTab(i);
            }

            // 內容區
            float top = tabY + tabH + 12f, bottom = H - 104f;
            var view = new Rect(cx, top, cw, bottom - top);
            Box(view, new Color(1, 1, 1, 0.035f));
            float innerX = 28f, innerW = cw - 84f;
            float total = LayoutGuide(page, innerX, innerW, false, 0f, view.height);
            float maxScroll = Mathf.Max(0f, total - view.height + 24f);

            var e = Event.current;
            if (e.type == EventType.ScrollWheel && view.Contains(e.mousePosition)) { g.guideScroll += e.delta.y * 40f; e.Use(); }
            g.guideScroll = Mathf.Clamp(g.guideScroll, 0f, maxScroll);
            if (tab != guideShownTab) { guideShownTab = tab; guideCur = g.guideScroll; }
            if (e.type == EventType.Repaint) guideCur = Mathf.Lerp(guideCur, g.guideScroll, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 14f));
            guideCur = Mathf.Clamp(guideCur, 0f, maxScroll);

            GUI.BeginGroup(view);
            LayoutGuide(page, innerX, innerW, true, guideCur, view.height);
            GUI.EndGroup();

            // 捲軸 (可點擊 / 拖曳)
            if (maxScroll > 0f)
            {
                var track = new Rect(view.xMax - 22f, view.y + 10f, 10f, view.height - 20f);
                Box(track, new Color(1, 1, 1, 0.1f));
                float th = Mathf.Max(60f, track.height * view.height / (total + 24f));
                float ty = track.y + (track.height - th) * (guideCur / maxScroll);
                Box(new Rect(track.x, ty, track.width, th), new Color(1f, 0.85f, 0.3f, 0.85f));
                var hit = new Rect(track.x - 14f, track.y, track.width + 28f, track.height);
                if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && e.button == 0 && hit.Contains(e.mousePosition))
                {
                    float k = Mathf.InverseLerp(track.y + th * 0.5f, track.yMax - th * 0.5f, e.mousePosition.y);
                    g.guideScroll = guideCur = k * maxScroll;
                    e.Use();
                }
                // 下方還有內容的提示 (放在內容區外，不蓋住文字)
                if (guideCur < maxScroll - 4f)
                    Text(new Rect(view.x, view.yMax + 4f, view.width - 10f, 28f), "▼ 往下還有內容", 19, new Color(1f, 0.85f, 0.3f, 0.8f), TextAnchor.MiddleRight, 1f);
            }

            Text(new Rect(0, H - 98, W, 30), "A / D (← / →) 切換分頁　　W / S (↑ / ↓)、滑鼠滾輪 捲動　　數字鍵 1~8 直接跳到分頁", 20, new Color(1, 1, 1, 0.6f), TextAnchor.MiddleCenter, 1.5f);
            var back = new Rect(W * 0.5f - 180, H - 62, 360, 50);
            Box(back, new Color(0.15f, 0.45f, 1f, 0.85f));
            Text(back, "返回 (Esc)", 26, Color.white, TextAnchor.MiddleCenter, 1.5f);
            if (Clicked(back)) g.MenuBack();
        }

        /// <summary>排版 (draw = false 時只量高度)。回傳內容總高度。</summary>
        float LayoutGuide(GuidePage page, float x, float w, bool draw, float scroll, float viewH)
        {
            float y = 18f;
            bool firstSection = true;
            bool Visible(float yy, float h) => draw && yy - scroll + h > -4f && yy - scroll < viewH + 4f;
            foreach (var it in page.items)
            {
                switch (it.kind)
                {
                    case GuideKind.Profile:
                        {
                            const float h = 172f;
                            if (Visible(y, h)) DrawGuideProfile(new Rect(x, y - scroll, w, h - 16f), Roster.Get(page.who));
                            y += h;
                        }
                        break;
                    case GuideKind.Section:
                        {
                            if (!firstSection) y += 18f;
                            firstSection = false;
                            const float h = 60f;
                            if (Visible(y, h))
                            {
                                float yy = y - scroll;
                                Box(new Rect(x, yy + 8, 8, 36), Gold);
                                Text(new Rect(x + 22, yy, w, 52), it.a, 34, Gold, TextAnchor.MiddleLeft, 2f);
                                Box(new Rect(x, yy + 54, w, 2), new Color(1f, 0.85f, 0.3f, 0.35f));
                            }
                            y += h + 8f;
                        }
                        break;
                    case GuideKind.Para:
                        {
                            float h = WrapH(it.a, 22, w) + 10f;
                            if (Visible(y, h)) WrapText(new Rect(x, y - scroll, w, h), it.a, 22, GuideDim);
                            y += h;
                        }
                        break;
                    case GuideKind.Bullet:
                        {
                            float h = WrapH(it.a, 24, w - 30f) + 8f;
                            if (Visible(y, h))
                            {
                                Box(new Rect(x + 4, y - scroll + 12, 10, 10), Gold);
                                WrapText(new Rect(x + 28, y - scroll, w - 30f, h), it.a, 24, GuideText);
                            }
                            y += h;
                        }
                        break;
                    case GuideKind.KeyRow:
                        {
                            const float h = 46f;
                            if (Visible(y, h))
                            {
                                float yy = y - scroll;
                                bool head = it.a == "動作";
                                Color kc = head ? Gold : Color.white;
                                Text(new Rect(x + 10, yy, 380, h), it.a, 26, head ? Gold : GuideBlue, TextAnchor.MiddleLeft, 1f);
                                if (!head)
                                {
                                    Box(new Rect(x + 400, yy + 4, 280, h - 8), new Color(0.15f, 0.45f, 1f, 0.35f));
                                    Box(new Rect(x + 700, yy + 4, 340, h - 8), new Color(1f, 0.4f, 0.3f, 0.3f));
                                }
                                Text(new Rect(x + 400, yy, 280, h), it.b, 26, kc, TextAnchor.MiddleCenter, 1f);
                                Text(new Rect(x + 700, yy, 340, h), it.c, 26, kc, TextAnchor.MiddleCenter, 1f);
                            }
                            y += h + 4f;
                        }
                        break;
                    case GuideKind.Move:
                        {
                            bool hasCmd = !string.IsNullOrEmpty(it.b);
                            string keys = hasCmd ? Guide.Keys1P(it.b) : "";
                            bool showKeys = hasCmd && keys != it.b;
                            float nameW = hasCmd ? 300f : 420f, cmdW = hasCmd ? 380f : 0f;
                            float dx = nameW + cmdW + 28f;
                            float dw = w - dx - 16f;
                            float dh = WrapH(it.c, 22, dw);
                            float nh = WrapH(it.a, 26, nameW - 20f);
                            float h = Mathf.Max(showKeys ? 112f : 58f, Mathf.Max(dh, nh) + 24f);
                            if (Visible(y, h))
                            {
                                float yy = y - scroll;
                                Box(new Rect(x, yy, w, h), new Color(1, 1, 1, 0.055f));
                                WrapText(new Rect(x + 16, yy + 12, nameW - 20, h), it.a, 26, Color.white);
                                if (hasCmd)
                                {
                                    Text(new Rect(x + nameW, yy + 8, cmdW, 36), it.b, 27, Gold, TextAnchor.MiddleLeft, 1.5f);
                                    if (showKeys)
                                    {
                                        Text(new Rect(x + nameW, yy + 44, cmdW, 30), "1P：" + keys, 20, P1Key, TextAnchor.MiddleLeft, 1f);
                                        Text(new Rect(x + nameW, yy + 73, cmdW, 30), "2P：" + Guide.Keys2P(it.b), 20, P2Key, TextAnchor.MiddleLeft, 1f);
                                    }
                                }
                                WrapText(new Rect(x + dx, yy + 12, dw, dh + 4), it.c, 22, GuideText);
                            }
                            y += h + 8f;
                        }
                        break;
                    case GuideKind.Combo:
                        {
                            float rightW = 440f;
                            float seqW = w - rightW - 40f;
                            float nh = string.IsNullOrEmpty(it.d) ? 0f : WrapH(it.d, 20, rightW - 20f);
                            float h = Mathf.Max(146f, 52f + nh + 14f);
                            if (Visible(y, h))
                            {
                                float yy = y - scroll;
                                Box(new Rect(x, yy, w, h), new Color(1, 1, 1, 0.055f));
                                Box(new Rect(x, yy, 6, h), new Color(0.45f, 1f, 0.6f, 0.8f));
                                Text(new Rect(x + 20, yy + 8, seqW, 30), it.a, 22, Gold, TextAnchor.MiddleLeft, 1f);
                                Text(new Rect(x + 20, yy + 38, seqW, 40), it.b, 28, Color.white, TextAnchor.MiddleLeft, 1.5f);
                                Text(new Rect(x + 20, yy + 78, seqW, 30), "1P：" + Guide.Keys1P(it.b), 20, P1Key, TextAnchor.MiddleLeft, 1f);
                                Text(new Rect(x + 20, yy + 107, seqW, 30), "2P：" + Guide.Keys2P(it.b), 20, P2Key, TextAnchor.MiddleLeft, 1f);
                                float rx = x + w - rightW;
                                Text(new Rect(rx, yy + 8, rightW - 20, 36), it.c, 26, new Color(0.5f, 1f, 0.6f), TextAnchor.MiddleRight, 1.5f);
                                if (nh > 0f) WrapText(new Rect(rx + 10, yy + 50, rightW - 20, nh + 4), it.d, 20, GuideDim);
                            }
                            y += h + 8f;
                        }
                        break;
                }
            }
            return y + 12f;
        }

        void DrawGuideProfile(Rect r, CharacterDef d)
        {
            var col = Palette.For(d.id, 0).top;
            Box(r, new Color(col.r * 0.3f, col.g * 0.3f, col.b * 0.3f, 0.9f));
            Box(new Rect(r.x, r.y, 8, r.height), col);
            Text(new Rect(r.x + 32, r.y + 10, 400, 80), d.name, 66, Color.white, TextAnchor.MiddleLeft, 3f);
            Text(new Rect(r.x + 34, r.y + 92, 520, 36), d.role, 28, Gold, TextAnchor.MiddleLeft, 1.5f);
            Text(new Rect(r.x + 34, r.y + 124, 520, 30), $"體力 {d.maxHp}　傷害倍率 ×{d.damagePct / 100f:0.00}", 21, GuideDim, TextAnchor.MiddleLeft, 1f);
            string[] statName = { "力量", "速度", "距離", "耐打" };
            int[] stat = { d.statPower, d.statSpeed, d.statReach, d.statDefense };
            float sx = r.x + Mathf.Max(560f, r.width - 560f), sy = r.y + 14f;
            for (int k = 0; k < 4; k++)
            {
                Text(new Rect(sx, sy, 80, 32), statName[k], 22, GuideText, TextAnchor.MiddleLeft, 1f);
                for (int b = 0; b < 5; b++) Box(new Rect(sx + 84 + b * 84, sy + 8, 76, 16), b < stat[k] ? col : new Color(1, 1, 1, 0.12f));
                sy += 36f;
            }
        }

        void DrawTutorial()
        {
            var tu = g.tutorial;
            var st = tu.Cur;
            float w = 980f, x = W * 0.5f - w * 0.5f, y = 175f;
            Box(new Rect(x, y, w, 250), new Color(0, 0, 0.05f, 0.72f));
            Box(new Rect(x, y, w, 5), Gold);
            if (tu.finished)
            {
                Text(new Rect(x, y + 40, w, 80), "教學完成！", 64, Gold, TextAnchor.MiddleCenter, 3f);
                Text(new Rect(x, y + 130, w, 40), "可以去「訓練模式」自由練習，或挑戰「單人挑戰」！", 26, Color.white, TextAnchor.MiddleCenter, 1.5f);
                Text(new Rect(x, y + 185, w, 40), "按 Enter 回主選單", 26, new Color(0.6f, 1f, 0.7f), TextAnchor.MiddleCenter, 1.5f);
                return;
            }
            Text(new Rect(x + 24, y + 14, w, 40), $"教學 {tu.index + 1} / {tu.StepCount}：{st.title}", 34, Gold, TextAnchor.MiddleLeft, 2f);
            float ly = y + 62;
            foreach (var l in st.lines) { Text(new Rect(x + 24, ly, w - 48, 34), l, 24, Color.white, TextAnchor.MiddleLeft, 1f); ly += 34; }
            // 重點按鍵
            var kr = new Rect(x + 24, y + 140, 560, 56);
            Box(kr, new Color(0.15f, 0.45f, 1f, 0.75f));
            Text(kr, st.keys, 32, Color.white, TextAnchor.MiddleCenter, 2f);
            // 進度
            float k = st.need > 0 ? tu.progress / (float)st.need : 1f;
            Box(new Rect(x + 620, y + 178, 330, 18), new Color(1, 1, 1, 0.15f));
            Box(new Rect(x + 620, y + 178, 330 * k, 18), new Color(0.4f, 1f, 0.5f));
            Text(new Rect(x + 620, y + 140, 330, 36), $"進度 {tu.progress} / {st.need}", 24, Color.white, TextAnchor.MiddleLeft, 1f);
            Text(new Rect(x + 24, y + 208, w - 48, 30), "Enter 跳過此步驟　Esc 暫停", 20, new Color(1, 1, 1, 0.55f), TextAnchor.MiddleLeft, 1f);
            if (tu.doneTimer > 0)
                Text(new Rect(0, 470, W, 120), "完成！", 100, new Color(0.5f, 1f, 0.6f, Mathf.Clamp01(tu.doneTimer / 0.3f)), TextAnchor.MiddleCenter, 4f);
        }

        static string StateName(FState s)
        {
            switch (s)
            {
                case FState.Intro: return "登場";
                case FState.Idle: return "待機";
                case FState.Walk: return "走動";
                case FState.Crouch: return "蹲下";
                case FState.Guard: return "防禦";
                case FState.Dash: return "前衝";
                case FState.Backstep: return "後撤";
                case FState.Sidestep: return "側移";
                case FState.JumpSquat: return "起跳";
                case FState.Air: return "空中";
                case FState.Land: return "落地";
                case FState.AttackStartup: return "攻擊發生";
                case FState.AttackActive: return "攻擊持續";
                case FState.AttackRecovery: return "攻擊收招";
                case FState.Hitstun: return "受擊硬直";
                case FState.Blockstun: return "防禦硬直";
                case FState.Juggle: return "浮空";
                case FState.Knockdown: return "倒地";
                case FState.Wakeup: return "起身";
                case FState.WallSplat: return "撞牆";
                case FState.Crumple: return "崩潰";
                case FState.Throwing: return "投擲中";
                case FState.Thrown: return "被投";
                case FState.ThrowTech: return "拆投";
                case FState.GuardBreak: return "破防";
                case FState.KO: return "倒下";
                default: return "勝利";
            }
        }
    }
}
