using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace ApexStrike.EditorTools
{
    /// <summary>
    /// URP 的 GPU Resident Drawer 在編輯模式下，DestroyImmediate 掉的暫存物件有時不會從繪製清單移除，
    /// 會變成「殘影」一直被畫出來 (截圖、Scene / Game 視窗都看得到)。
    /// 暫時關掉再打開 GPU Resident Drawer 會用目前場景重建繪製清單，殘影就會消失。設定值最後會還原。
    /// </summary>
    public static class GpuDrawerFlush
    {
        static UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset Asset =>
            UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;

        /// <summary>關閉 GPU Resident Drawer (回傳原本的設定，給 Restore 用)。</summary>
        public static UnityEngine.Rendering.GPUResidentDrawerMode Suspend()
        {
            var a = Asset;
            if (a == null) return UnityEngine.Rendering.GPUResidentDrawerMode.Disabled;
            var mode = a.gpuResidentDrawerMode;
            if (mode != UnityEngine.Rendering.GPUResidentDrawerMode.Disabled) a.gpuResidentDrawerMode = UnityEngine.Rendering.GPUResidentDrawerMode.Disabled;
            return mode;
        }

        public static void Restore(UnityEngine.Rendering.GPUResidentDrawerMode mode)
        {
            var a = Asset;
            if (a != null && a.gpuResidentDrawerMode != mode) a.gpuResidentDrawerMode = mode;
        }

        /// <summary>關掉再打開：清掉殘影。</summary>
        public static void Flush() => Restore(Suspend());
    }

    /// <summary>
    /// 編輯模式場景預覽：沒按 Play 時也能在 Scene / Game 視窗看到場地、兩名角色與對戰鏡頭。
    /// 預覽物件標記為 DontSave → 不會存進場景檔；按下 Play 前會自動移除，由正式遊戲重新建立。
    ///   選單 APEX STRIKE/預覽場景/…  切換四個場地 (記住上次選的)
    ///   選單 APEX STRIKE/預覽視角/…  Scene 視窗跳到 對戰鏡頭 / 道具展示 / 全場俯瞰
    /// 所有道具 (含能量飲料) 會排成一排放在角色前方，Scene 視窗裡會標出名稱。
    /// </summary>
    [InitializeOnLoad]
    public static class ApexStrikePreview
    {
        const string RootName = "【預覽】家庭大亂鬥 (不會存入場景)";
        const string PrefKey = "ApexStrike.PreviewStage";
        const float ItemRowZ = -2.2f;

        /// <summary>截圖工具執行中：暫停自動建立預覽 (避免預覽物件和截圖場景疊在一起)。</summary>
        public static bool Suspended;

        /// <summary>目前預覽的場地 (存在 EditorPrefs，重開 Unity 也記得)。</summary>
        public static StageId CurrentStage
        {
            get => (StageId)Mathf.Clamp(EditorPrefs.GetInt(PrefKey, (int)StageId.LivingRoom), 0, (int)StageId.Count - 1);
            set => EditorPrefs.SetInt(PrefKey, (int)value);
        }

        /// <summary>預覽中的道具 (Scene 視窗標名稱用)。</summary>
        static readonly System.Collections.Generic.List<(Transform t, string name)> labels = new System.Collections.Generic.List<(Transform, string)>();

        /// <summary>道具展示的排列 (所有道具，含能量飲料)。</summary>
        public static readonly ItemType[] AllItems =
            { ItemType.Slipper, ItemType.Broom, ItemType.Pillow, ItemType.Chair, ItemType.Pan, ItemType.Remote, ItemType.EnergyDrink };

        /// <summary>把所有道具排成一排 (x 間隔 0.9 m、浮起 0.25 m 和遊戲中地上道具一樣，長的一端朝後)。</summary>
        public static void LayoutItems(Transform parent, float z, System.Action<Transform, ItemType> onEach = null)
        {
            for (int k = 0; k < AllItems.Length; k++)
            {
                var it = PropModels.CreateItem(AllItems[k], parent);
                it.transform.position = new Vector3((k - (AllItems.Length - 1) * 0.5f) * 0.9f, 0.25f, z);
                it.transform.rotation = Quaternion.Euler(0, AllItems[k] == ItemType.EnergyDrink ? 200f : 0f, 0);
                onEach?.Invoke(it.transform, AllItems[k]);
            }
        }

        static ApexStrikePreview()
        {
            EditorApplication.delayCall += Build;
            SceneView.duringSceneGui += DrawLabels;
            EditorSceneManager.sceneOpened += (s, m) => EditorApplication.delayCall += Build;
            EditorApplication.playModeStateChanged += st =>
            {
                if (st == PlayModeStateChange.ExitingEditMode) Clear();
                else if (st == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += Build;
            };
        }

        [MenuItem("APEX STRIKE/重新產生場景預覽")]
        public static void Rebuild() { Clear(); GpuDrawerFlush.Flush(); Build(); }

        [MenuItem("APEX STRIKE/移除場景預覽")]
        public static void Clear() { PreviewCleanup.RemoveAll(); labels.Clear(); }

        [MenuItem("APEX STRIKE/預覽場景/客廳", false, 0)] static void StageLiving() => Switch(StageId.LivingRoom);
        [MenuItem("APEX STRIKE/預覽場景/廚房", false, 1)] static void StageKitchen() => Switch(StageId.Kitchen);
        [MenuItem("APEX STRIKE/預覽場景/兒童房", false, 2)] static void StageKids() => Switch(StageId.KidsRoom);
        [MenuItem("APEX STRIKE/預覽場景/銘傳籃球場", false, 3)] static void StageMcu() => Switch(StageId.MCUCourt);
        [MenuItem("APEX STRIKE/預覽場景/客廳", true)] static bool StageLivingV() => Check(StageId.LivingRoom);
        [MenuItem("APEX STRIKE/預覽場景/廚房", true)] static bool StageKitchenV() => Check(StageId.Kitchen);
        [MenuItem("APEX STRIKE/預覽場景/兒童房", true)] static bool StageKidsV() => Check(StageId.KidsRoom);
        [MenuItem("APEX STRIKE/預覽場景/銘傳籃球場", true)] static bool StageMcuV() => Check(StageId.MCUCourt);

        static bool Check(StageId id)
        {
            Menu.SetChecked("APEX STRIKE/預覽場景/" + StageName(id), CurrentStage == id);
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        static string StageName(StageId id) =>
            id == StageId.LivingRoom ? "客廳" : id == StageId.Kitchen ? "廚房" : id == StageId.KidsRoom ? "兒童房" : "銘傳籃球場";

        static void Switch(StageId id)
        {
            CurrentStage = id;
            Rebuild();
            ViewFight();
        }

        [MenuItem("APEX STRIKE/預覽視角/對戰鏡頭", false, 0)]
        static void ViewFight() => Look(new Vector3(0, 0.9f, 0), Quaternion.Euler(18f, 0f, 0f), 6f);
        [MenuItem("APEX STRIKE/預覽視角/道具展示", false, 1)]
        static void ViewItems() => Look(new Vector3(0, 0.35f, ItemRowZ + 0.3f), Quaternion.Euler(32f, 0f, 0f), 3.4f);
        [MenuItem("APEX STRIKE/預覽視角/全場俯瞰", false, 2)]
        static void ViewTop() => Look(new Vector3(0, 0f, 0), Quaternion.Euler(55f, 0f, 0f), CurrentStage == StageId.MCUCourt ? 30f : 14f);

        static void Look(Vector3 pivot, Quaternion rot, float size)
        {
            var sv = SceneView.lastActiveSceneView;
            if (sv == null) sv = EditorWindow.GetWindow<SceneView>();
            sv.LookAt(pivot, rot, size);
            sv.Focus();
        }

        static void DrawLabels(SceneView sv)
        {
            if (labels.Count == 0) return;
            var style = new GUIStyle(EditorStyles.whiteBoldLabel) { alignment = TextAnchor.MiddleCenter, fontSize = 13 };
            Handles.BeginGUI();
            foreach (var (t, name) in labels)
            {
                if (t == null) continue;
                var p = HandleUtility.WorldToGUIPointWithDepth(t.position + Vector3.up * 0.45f);
                if (p.z < 0) continue;
                var r = new Rect(p.x - 60, p.y - 11, 120, 22);
                EditorGUI.DrawRect(r, new Color(0, 0, 0, 0.55f));
                GUI.Label(r, name, style);
            }
            Handles.EndGUI();
        }

        static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Suspended) return;
            if (GameObject.Find(RootName) != null) return;
            PreviewCleanup.RemoveAll();   // 先清掉舊版名稱的預覽
            ApexStrikeSetup.Ensure();

            var root = new GameObject(RootName);
            var stage = StageBuilder.Build(root.transform, CurrentStage);

            // 一家六口擺出架式：前排 媽媽 vs 爸爸，中排 哥哥 vs 弟弟，後排 姊姊 vs 妹妹
            CharId[][] pairs = { new[] { CharId.Mom, CharId.Dad }, new[] { CharId.OlderSibling, CharId.YoungerSibling }, new[] { CharId.OlderSister, CharId.YoungerSister } };
            for (int row = 0; row < pairs.Length; row++)
            {
                var sim = new BattleSim();
                sim.Opt.training = true;
                sim.Chars[0] = pairs[row][0]; sim.Chars[1] = pairs[row][1];
                sim.NewMatch();
                float z = row * 1.8f;
                sim.F[0].pos = new Vector3(-1.3f, 0, z); sim.F[1].pos = new Vector3(1.3f, 0, z);
                sim.BuildSkeletons();
                for (int i = 0; i < 2; i++)
                {
                    var v = new GameObject(Roster.Get(sim.Chars[i]).name).AddComponent<FighterView>();
                    v.transform.SetParent(root.transform, false);
                    v.Init(sim, i, sim.Chars[i], 0);
                    v.Sync(0f);
                }
            }
            // 所有道具排一排 (Scene 視窗會標名稱)
            labels.Clear();
            LayoutItems(root.transform, ItemRowZ, (t, type) => labels.Add((t, Items.Get(type).name)));

            // 對戰視角鏡頭 (Game 視窗會以它顯示)
            var camGo = new GameObject("預覽鏡頭");
            camGo.transform.SetParent(root.transform, false);
            var cam = camGo.AddComponent<Camera>();
            if (Camera.main != null) cam.CopyFrom(Camera.main);
            cam.depth = 100;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = stage.background;
            cam.fieldOfView = 38f;
            Vector3 look = new Vector3(0, 0.9f, 0);
            camGo.transform.position = new Vector3(0, 1.8f, -5.6f);
            camGo.transform.rotation = Quaternion.LookRotation(look - camGo.transform.position);

            stage.Sync(null, camGo.transform.position);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.hideFlags = HideFlags.DontSave;

            var sv = SceneView.lastActiveSceneView;
            if (sv != null) sv.LookAt(look, Quaternion.Euler(18f, 0f, 0f), 6f);
        }
    }
}
