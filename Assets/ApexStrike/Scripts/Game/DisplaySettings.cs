using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>畫面顯示模式 (數值會存進 PlayerPrefs，不可改順序)。</summary>
    public enum DisplayMode { Windowed = 0, Borderless = 1, Fullscreen = 2 }

    /// <summary>
    /// 畫面設定：視窗 / 視窗化全螢幕 (無邊框) / 全螢幕 (獨佔)，會記住上次的選擇。
    /// 選單先改「待套用」的值，按「套用」才真的切換，避免每按一下就閃一次畫面。
    /// 編輯器裡 Screen.SetResolution 無效，所以只在打包版生效。
    /// </summary>
    public static class DisplaySettings
    {
        const string ModeKey = "FamilyBrawl_DisplayMode", LastFullKey = "FamilyBrawl_LastFullMode";
        const string WinKey = "FamilyBrawl_WindowSize", FullKey = "FamilyBrawl_FullSize";
        public const int MinWidth = 1024, MinHeight = 576;

        static readonly Vector2Int[] CommonSizes =
        {
            new Vector2Int(1280, 720), new Vector2Int(1366, 768), new Vector2Int(1600, 900),
            new Vector2Int(1920, 1080), new Vector2Int(2560, 1440), new Vector2Int(3200, 1800), new Vector2Int(3840, 2160),
        };

        /// <summary>目前生效的模式。</summary>
        public static DisplayMode Mode { get; private set; } = DisplayMode.Borderless;
        static DisplayMode lastFull = DisplayMode.Borderless;   // Alt+Enter 從視窗切回去時用哪一種全螢幕
        static Vector2Int windowSize, fullSize;

        // 選單上待套用的值
        public static DisplayMode PendingMode;
        static Vector2Int pendingWindow, pendingFull;

        public static string ModeName(DisplayMode m) =>
            m == DisplayMode.Windowed ? "視窗" : m == DisplayMode.Borderless ? "視窗化全螢幕" : "全螢幕";

        static Vector2Int Native
        {
            get
            {
                var d = Screen.mainWindowDisplayInfo;   // 遊戲所在的螢幕 (多螢幕時不一定是主螢幕)
                return d.width > 0 && d.height > 0 ? new Vector2Int(d.width, d.height)
                                                   : new Vector2Int(Display.main.systemWidth, Display.main.systemHeight);
            }
        }

        // ------------------------------------------------------------ 純計算 (可單元測試)
        /// <summary>視窗可選大小：比螢幕小的常用 16:9 尺寸，加上目前 (手動拉過) 的大小。</summary>
        public static List<Vector2Int> WindowSizes(Vector2Int native, Vector2Int current)
        {
            var list = new List<Vector2Int>();
            foreach (var s in CommonSizes)
                if (s.x < native.x && s.y < native.y) list.Add(s);
            if (current.x > 0 && current.y > 0 && !list.Contains(current)) list.Add(current);
            if (list.Count == 0) list.Add(new Vector2Int(MinWidth, MinHeight));
            Sort(list);
            return list;
        }

        /// <summary>全螢幕可選解析度：螢幕回報的解析度去掉重複 (不同更新率) 和太小的，一定包含原生解析度。</summary>
        public static List<Vector2Int> FullSizes(IEnumerable<Vector2Int> supported, Vector2Int native)
        {
            var list = new List<Vector2Int>();
            foreach (var s in supported)
                if (s.x >= MinWidth && s.y >= MinHeight && s.x <= native.x && s.y <= native.y && !list.Contains(s)) list.Add(s);
            if (!list.Contains(native)) list.Add(native);
            Sort(list);
            return list;
        }

        /// <summary>預設視窗大小：螢幕的 3/4 以內最大的常用尺寸。</summary>
        public static Vector2Int DefaultWindow(Vector2Int native)
        {
            var best = new Vector2Int(Mathf.Min(1280, native.x), Mathf.Min(720, native.y));
            foreach (var s in CommonSizes)
                if (s.x <= native.x * 0.75f && s.y <= native.y * 0.75f) best = s;
            return best;
        }

        /// <summary>清單往前 / 往後一格 (頭尾相接)；不在清單裡就從最後一個 (最大) 開始。</summary>
        public static Vector2Int Step(List<Vector2Int> list, Vector2Int cur, int dir)
        {
            int i = list.IndexOf(cur);
            if (i < 0) return list[list.Count - 1];
            return list[((i + dir) % list.Count + list.Count) % list.Count];
        }

        static void Sort(List<Vector2Int> l) => l.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));

        public static bool TryParseSize(string s, out Vector2Int v)
        {
            v = default;
            var p = (s ?? "").Split('x');
            if (p.Length != 2 || !int.TryParse(p[0], out int w) || !int.TryParse(p[1], out int h) || w < 320 || h < 240) return false;
            v = new Vector2Int(w, h);
            return true;
        }

        static string Str(Vector2Int v) => v.x + "x" + v.y;

        // ------------------------------------------------------------ 載入 / 套用
        /// <summary>遊戲啟動時呼叫：讀取上次的設定並套用 (第一次執行是視窗化全螢幕)。</summary>
        public static void LoadAndApply()
        {
            Mode = (DisplayMode)Mathf.Clamp(PlayerPrefs.GetInt(ModeKey, (int)DisplayMode.Borderless), 0, 2);
            lastFull = PlayerPrefs.GetInt(LastFullKey, 1) == 2 ? DisplayMode.Fullscreen : DisplayMode.Borderless;
            var native = Native;
            // 換了比較小的螢幕時，上次的大小可能放不下 → 改回預設
            if (!TryParseSize(PlayerPrefs.GetString(WinKey, ""), out windowSize) || windowSize.x > native.x || windowSize.y > native.y)
                windowSize = DefaultWindow(native);
            if (!TryParseSize(PlayerPrefs.GetString(FullKey, ""), out fullSize) || !FullList(native).Contains(fullSize))
                fullSize = native;
            ApplyToScreen();
        }

        static List<Vector2Int> FullList(Vector2Int native)
        {
            var l = new List<Vector2Int>();
            foreach (var r in Screen.resolutions) l.Add(new Vector2Int(r.width, r.height));
            return FullSizes(l, native);
        }

        static void ApplyToScreen()
        {
            if (Application.isEditor) return;
            var native = Native;
            switch (Mode)
            {
                case DisplayMode.Windowed: Screen.SetResolution(windowSize.x, windowSize.y, FullScreenMode.Windowed); break;
                case DisplayMode.Borderless: Screen.SetResolution(native.x, native.y, FullScreenMode.FullScreenWindow); break;
                case DisplayMode.Fullscreen: Screen.SetResolution(fullSize.x, fullSize.y, FullScreenMode.ExclusiveFullScreen); break;
            }
            Debug.Log("[畫面] " + Describe());
        }

        static void Save()
        {
            PlayerPrefs.SetInt(ModeKey, (int)Mode);
            PlayerPrefs.SetInt(LastFullKey, (int)lastFull);
            PlayerPrefs.SetString(WinKey, Str(windowSize));
            PlayerPrefs.SetString(FullKey, Str(fullSize));
            PlayerPrefs.Save();
        }

        /// <summary>記住玩家手動拉過的視窗大小 (切換模式前、離開遊戲時呼叫)。</summary>
        static void CaptureWindow()
        {
            if (Application.isEditor || Mode != DisplayMode.Windowed || Screen.fullScreenMode != FullScreenMode.Windowed) return;
            if (Screen.width >= 320 && Screen.height >= 240) windowSize = new Vector2Int(Screen.width, Screen.height);
        }

        public static void SaveOnQuit()
        {
            if (Application.isEditor) return;
            CaptureWindow();
            Save();
        }

        static void SetMode(DisplayMode m)
        {
            Mode = m;
            if (m != DisplayMode.Windowed) lastFull = m;
            ApplyToScreen();
            Save();
        }

        /// <summary>Alt+Enter：視窗 ⇄ 上次用的全螢幕模式。</summary>
        public static void Toggle()
        {
            CaptureWindow();
            SetMode(Mode == DisplayMode.Windowed ? lastFull : DisplayMode.Windowed);
            BeginEdit();
        }

        // ------------------------------------------------------------ 選單
        public static void BeginEdit()
        {
            CaptureWindow();
            PendingMode = Mode;
            pendingWindow = windowSize;
            pendingFull = fullSize;
        }

        public static void ChangeMode(int dir) => PendingMode = (DisplayMode)((((int)PendingMode + dir) % 3 + 3) % 3);

        /// <summary>視窗化全螢幕固定用螢幕原生解析度，不能改。</summary>
        public static bool CanChangeSize => PendingMode != DisplayMode.Borderless;

        public static void ChangeSize(int dir)
        {
            if (PendingMode == DisplayMode.Windowed) pendingWindow = Step(WindowSizes(Native, windowSize), pendingWindow, dir);
            else if (PendingMode == DisplayMode.Fullscreen) pendingFull = Step(FullList(Native), pendingFull, dir);
        }

        public static string PendingSizeText
        {
            get
            {
                var v = PendingMode == DisplayMode.Windowed ? pendingWindow : PendingMode == DisplayMode.Fullscreen ? pendingFull : Native;
                return $"{v.x} × {v.y}";
            }
        }

        public static bool Dirty => PendingMode != Mode
                                    || (Mode == DisplayMode.Windowed && pendingWindow != windowSize)
                                    || (Mode == DisplayMode.Fullscreen && pendingFull != fullSize);

        public static void ApplyPending()
        {
            windowSize = pendingWindow;
            fullSize = pendingFull;
            SetMode(PendingMode);
        }

        public static string Describe()
        {
            var v = Mode == DisplayMode.Windowed ? windowSize : Mode == DisplayMode.Fullscreen ? fullSize : Native;
            return $"{ModeName(Mode)} {v.x} × {v.y}";
        }
    }
}
