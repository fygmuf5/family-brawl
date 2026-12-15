using System.IO;
using UnityEditor;
using UnityEngine;

namespace ApexStrike.EditorTools
{
    /// <summary>
    /// 場景截圖工具：建立指定場地 + 兩名角色，從數個鏡位拍照存成 PNG (用來快速檢查新場地的外觀)。
    ///   選單：APEX STRIKE/場景截圖 (銘傳籃球場) → 存到專案的 Temp/StageShots/
    ///   命令列：Unity -batchmode -projectPath . -executeMethod ApexStrike.EditorTools.ApexStrikeStageShots.Batch -shotDir &lt;資料夾&gt;
    /// </summary>
    public static class ApexStrikeStageShots
    {
        [MenuItem("APEX STRIKE/場景截圖 (銘傳籃球場)")]
        public static void Menu()
        {
            string dir = Path.GetFullPath("Temp/StageShots");
            Capture(StageId.MCUCourt, dir);
            EditorUtility.RevealInFinder(dir);
        }

        public static void Batch()
        {
            string dir = Path.GetFullPath("Temp/StageShots");
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == "-shotDir") dir = args[i + 1];
            try { Capture(StageId.MCUCourt, dir); EditorApplication.Exit(0); }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        public static void CaptureTo(string dir) => Capture(StageId.MCUCourt, dir);

        static void Capture(StageId id, string dir)
        {
            Directory.CreateDirectory(dir);
            ApexStrikeSetup.Ensure();
            PreviewCleanup.RemoveAll();
            var drawer = GpuDrawerFlush.Suspend();   // 避免畫出已刪除物件的殘影 (見 GpuDrawerFlush)
            var root = new GameObject("StageShots_Root") { hideFlags = HideFlags.DontSave };
            try
            {
                var stage = StageBuilder.Build(root.transform, id);
                Debug.Log($"[StageShots] {id} scannedModel={stage.scannedModel} outdoor={stage.outdoor} sky={(stage.skyMat != null)} floor={(stage.floorMat != null ? stage.floorMat.name : "null")}");
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    string n = r.gameObject.name;
                    if (n == "Dorm__DormFacade" || n == "Track__Track" || n == "Court_Ground" || n == "Sky" || n.StartsWith("Occluder_Hoop_N__Backboard") || n.StartsWith("EastWall"))
                        Debug.Log($"[StageShots] {n} bounds center={r.bounds.center} size={r.bounds.size} mat={r.sharedMaterial.shader.name} col={r.sharedMaterial.color} tex={(r.sharedMaterial.mainTexture != null ? r.sharedMaterial.mainTexture.name : "none")}");
                }

                var sunGo = new GameObject("Sun") { hideFlags = HideFlags.DontSave };
                sunGo.transform.SetParent(root.transform, false);
                var sun = sunGo.AddComponent<Light>();
                sun.type = LightType.Directional;
                sun.transform.rotation = stage.outdoor ? Quaternion.Euler(38f, 40f, 0f) : Quaternion.Euler(60f, -35f, 0f);
                sun.intensity = stage.outdoor ? 0.98f : 0.9f;
                sun.color = new Color(1f, 0.95f, 0.88f);
                sun.shadows = LightShadows.Soft;
                var oldAmbient = RenderSettings.ambientLight; var oldMode = RenderSettings.ambientMode;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.5f, 0.47f, 0.45f) * (stage.outdoor ? 1.18f : 1f);

                var sim = new BattleSim();
                sim.Opt.training = true;
                sim.Chars[0] = CharId.Mom; sim.Chars[1] = CharId.Dad;
                sim.NewMatch();
                sim.F[0].pos = new Vector3(-1.3f, 0, 0); sim.F[1].pos = new Vector3(1.3f, 0, 0);
                sim.BuildSkeletons();
                for (int i = 0; i < 2; i++)
                {
                    var v = new GameObject("Fighter" + i).AddComponent<FighterView>();
                    v.transform.SetParent(root.transform, false);
                    v.Init(sim, i, sim.Chars[i], 0);
                    v.Sync(0f);
                }

                // 能量飲料 (和遊戲中地上道具一樣：浮起 0.25 m、直立)
                var drink = PropModels.CreateItem(ItemType.EnergyDrink, root.transform);
                drink.transform.position = new Vector3(0f, 0.25f, -1.0f);
                drink.transform.rotation = Quaternion.Euler(0f, 310f, 0f);
                {
                    var rs = drink.GetComponentsInChildren<Renderer>();
                    var db = rs[0].bounds; foreach (var r in rs) db.Encapsulate(r.bounds);
                    Debug.Log($"[StageShots] EnergyDrink renderers={rs.Length} bounds center={db.center} size={db.size} custom={(drink.transform.Find("Model_Visual/Placeholder_EnergyDrink") == null)}");
                    foreach (var r in rs) Debug.Log($"[StageShots]   {r.name} shader={r.sharedMaterial.shader.name} base={(r.sharedMaterial.mainTexture != null ? r.sharedMaterial.mainTexture.name : "none")} normal={(r.sharedMaterial.HasProperty("_BumpMap") && r.sharedMaterial.GetTexture("_BumpMap") != null)} mask={(r.sharedMaterial.HasProperty("_MetallicGlossMap") && r.sharedMaterial.GetTexture("_MetallicGlossMap") != null)}");
                }

                // 藍白拖 (地上道具：平放、浮起 0.25 m)
                var slip = PropModels.CreateItem(ItemType.Slipper, root.transform);
                slip.transform.position = new Vector3(-0.5f, 0.25f, -1.0f);
                slip.transform.rotation = Quaternion.Euler(0f, 150f, 0f);
                {
                    var rs = slip.GetComponentsInChildren<Renderer>();
                    var db = rs[0].bounds; foreach (var r in rs) db.Encapsulate(r.bounds);
                    Debug.Log($"[StageShots] Slipper bounds size={db.size} custom={(slip.transform.Find("Model_Visual/Placeholder_Slipper") == null)}");
                }

                // 遙控器 (地上道具：平放、浮起 0.25 m)
                var remote = PropModels.CreateItem(ItemType.Remote, root.transform);
                remote.transform.position = new Vector3(0.45f, 0.25f, -1.0f);
                remote.transform.rotation = Quaternion.Euler(0f, 200f, 0f);
                {
                    var rs = remote.GetComponentsInChildren<Renderer>();
                    var db = rs[0].bounds; foreach (var r in rs) db.Encapsulate(r.bounds);
                    Debug.Log($"[StageShots] Remote bounds size={db.size}");
                }

                // 掃把、抱枕 (地上道具：平放、浮起 0.25 m)
                foreach (var (it, pos, yaw) in new[] { (ItemType.Broom, new Vector3(0.35f, 0.25f, 0.6f), 75f), (ItemType.Pillow, new Vector3(-1.1f, 0.25f, -0.2f), 20f) })
                {
                    var go = PropModels.CreateItem(it, root.transform);
                    go.transform.position = pos;
                    go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    var rs = go.GetComponentsInChildren<Renderer>();
                    var db = rs[0].bounds; foreach (var r in rs) db.Encapsulate(r.bounds);
                    Debug.Log($"[StageShots] {it} bounds center={db.center} size={db.size} custom={(go.transform.Find("Model_Visual/Placeholder_" + PropModels.ItemKey(it)) == null)}");
                    foreach (var r in rs) Debug.Log($"[StageShots]   {r.name} base={(r.sharedMaterial.mainTexture != null ? r.sharedMaterial.mainTexture.name : "none")} normal={(r.sharedMaterial.HasProperty("_BumpMap") && r.sharedMaterial.GetTexture("_BumpMap") != null)} mask={(r.sharedMaterial.HasProperty("_MetallicGlossMap") && r.sharedMaterial.GetTexture("_MetallicGlossMap") != null)}");
                }

                var camGo = new GameObject("ShotCam") { hideFlags = HideFlags.DontSave };
                camGo.transform.SetParent(root.transform, false);
                var cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = stage.background;
                cam.nearClipPlane = 0.1f; cam.farClipPlane = stage.outdoor ? 2000f : 120f;
                var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                cam.targetTexture = rt;

                void Shot(string name, Vector3 pos, Vector3 look, float fov, bool save = true)
                {
                    cam.fieldOfView = fov;
                    camGo.transform.position = pos;
                    camGo.transform.rotation = Quaternion.LookRotation(look - pos);
                    stage.Sync(sim, pos);
                    cam.Render();
                    if (!save) return;
                    var prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                    tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                    tex.Apply();
                    RenderTexture.active = prev;
                    File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                }
                // 暖機：第一次 Render 時角色材質 / 貼圖尚未就緒，先拍一張丟掉
                Shot("0_warmup", new Vector3(0, 1.9f, -7.5f), new Vector3(0, 1.0f, 0), 44f, false);
                // 對戰鏡頭 (從南往北看宿舍)、側面、從北往南、從東往西、照片視角 (南側高樓頂)、東側擋土牆
                Shot("1_fight_south", new Vector3(0, 1.9f, -7.5f), new Vector3(0, 1.0f, 0), 44f);
                Shot("2_fight_west", new Vector3(-8.5f, 2.2f, 1.5f), new Vector3(0, 1.0f, 0), 44f);
                Shot("3_fight_north", new Vector3(0.5f, 2.0f, 8.5f), new Vector3(0, 1.0f, 0), 44f);
                Shot("4_fight_east", new Vector3(8.5f, 2.2f, -1.0f), new Vector3(0, 1.0f, 0), 44f);
                Shot("5_photo_view", new Vector3(-5f, 37.5f, -21.5f), new Vector3(-6f, 0f, 24f), 72f);
                Shot("6_east_wall", new Vector3(4f, 1.8f, 1f), new Vector3(23f, 1.6f, 9f), 60f);
                Shot("7_energy_drink", new Vector3(0.0f, 0.95f, -2.7f), new Vector3(0.0f, 0.4f, -1.0f), 40f);
                Shot("8_slipper_top", new Vector3(-0.5f, 1.25f, -1.35f), new Vector3(-0.5f, 0.25f, -1.0f), 35f);
                Shot("9_broom_pillow", new Vector3(-0.3f, 1.7f, -3.3f), new Vector3(-0.3f, 0.25f, -0.1f), 42f);
                Shot("10_pillow_top", new Vector3(-1.1f, 1.35f, -0.75f), new Vector3(-1.1f, 0.25f, -0.2f), 38f);
                Shot("11_broom_head", new Vector3(0.9f, 0.9f, -0.4f), new Vector3(0.6f, 0.25f, 0.8f), 40f);

                cam.targetTexture = null;
                rt.Release();
                RenderSettings.ambientLight = oldAmbient; RenderSettings.ambientMode = oldMode;
                Debug.Log("[StageShots] saved to " + dir);
            }
            finally
            {
                Object.DestroyImmediate(root);
                GpuDrawerFlush.Restore(drawer);
            }
        }
    }
}
