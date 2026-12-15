using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ApexStrike.EditorTools
{
    /// <summary>
    /// 全部場景與道具的截圖總覽 (不用按 Play)：
    ///   選單 APEX STRIKE/輸出全部場景與道具截圖 → 存到專案根目錄的 Preview_Shots/ 並開啟資料夾
    ///   00_場景總覽.png   四個場地 × (對戰鏡頭 / 反方向 / 俯瞰)
    ///   00_道具總覽.png   每個道具 (斜角 / 俯視)
    ///   其餘為單張大圖。資料夾在 Assets 外面，Unity 不會匯入。
    /// </summary>
    public static class ApexStrikeGallery
    {
        const int W = 1280, H = 720;

        [MenuItem("APEX STRIKE/輸出全部場景與道具截圖", false, 100)]
        public static void Menu()
        {
            string dir = Path.GetFullPath("Preview_Shots");
            Capture(dir);
            EditorUtility.RevealInFinder(Path.Combine(dir, "00_場景總覽.png"));
        }

        public static void Capture(string dir)
        {
            Directory.CreateDirectory(dir);
            ApexStrikeSetup.Ensure();
            ApexStrikePreview.Suspended = true;   // 預覽物件會和截圖場景疊在一起 → 先移除，拍完再重建
            ApexStrikePreview.Clear();
            var drawer = GpuDrawerFlush.Suspend();   // 截圖期間關掉 GPU Resident Drawer，避免畫出已刪除物件的殘影
            var stageThumbs = new List<Texture2D>();
            var itemThumbs = new List<Texture2D>();
            var oldAmbient = RenderSettings.ambientLight; var oldMode = RenderSettings.ambientMode;
            try
            {
                for (int s = 0; s < (int)StageId.Count; s++)
                {
                    var id = (StageId)s;
                    var name = Stages.Get(id).name;
                    using (var rig = new Rig(id))
                    {
                        // 擺上一對角色 + 所有道具，和 Scene 預覽相同
                        rig.Fighters(CharId.Mom, CharId.Dad);
                        ApexStrikePreview.LayoutItems(rig.root.transform, -2.2f);
                        rig.Shot(new Vector3(0, 1.9f, -7.5f), new Vector3(0, 1.0f, 0), 44f, null);   // 暖機
                        stageThumbs.Add(rig.Shot(new Vector3(0, 1.9f, -7.5f), new Vector3(0, 1.0f, 0), 44f, Path.Combine(dir, $"{s + 1}_{name}_對戰鏡頭.png")));
                        stageThumbs.Add(rig.Shot(new Vector3(0.5f, 2.0f, 8.5f), new Vector3(0, 1.0f, 0), 44f, Path.Combine(dir, $"{s + 1}_{name}_反方向.png")));
                        rig.Ceiling(false);   // 室內俯瞰：拿掉天花板
                        stageThumbs.Add(id == StageId.MCUCourt
                            ? rig.Shot(new Vector3(-5f, 37.5f, -21.5f), new Vector3(-6f, 0f, 24f), 72f, Path.Combine(dir, $"{s + 1}_{name}_俯瞰.png"))
                            : rig.Shot(new Vector3(0, 11f, -9.5f), new Vector3(0, 0f, 0.5f), 60f, Path.Combine(dir, $"{s + 1}_{name}_俯瞰.png")));
                    }
                }

                // 道具：放在客廳地板上，各拍斜角 + 俯視
                using (var rig = new Rig(StageId.LivingRoom))
                {
                    int k = 0;
                    foreach (var t in ApexStrikePreview.AllItems)
                    {
                        k++;
                        var go = PropModels.CreateItem(t, rig.root.transform);
                        go.transform.position = new Vector3(0, 0.25f, 0);
                        go.transform.rotation = Quaternion.Euler(0, t == ItemType.EnergyDrink ? 200f : 60f, 0);
                        var b = Bounds(go);
                        float r = Mathf.Max(0.25f, b.extents.magnitude);
                        Vector3 c = b.center;
                        string n = Items.Get(t).name;
                        if (k == 1) rig.Shot(c + new Vector3(0, 0.5f, -1f) * r * 2.4f, c, 35f, null);   // 暖機
                        itemThumbs.Add(rig.Shot(c + new Vector3(0.55f, 0.6f, -1f).normalized * r * 2.9f, c, 35f, Path.Combine(dir, $"道具{k}_{n}_斜角.png")));
                        itemThumbs.Add(rig.Shot(c + new Vector3(0.0f, 1f, -0.12f).normalized * r * 2.9f, c, 35f, Path.Combine(dir, $"道具{k}_{n}_俯視.png")));
                        Object.DestroyImmediate(go);
                    }
                }

                Sheet(stageThumbs, 3, Path.Combine(dir, "00_場景總覽.png"));
                Sheet(itemThumbs, 4, Path.Combine(dir, "00_道具總覽.png"));
                Debug.Log("[Gallery] saved to " + dir);
            }
            finally
            {
                foreach (var t in stageThumbs) Object.DestroyImmediate(t);
                foreach (var t in itemThumbs) Object.DestroyImmediate(t);
                RenderSettings.ambientLight = oldAmbient; RenderSettings.ambientMode = oldMode;
                GpuDrawerFlush.Restore(drawer);
                ApexStrikePreview.Suspended = false;
                ApexStrikePreview.Rebuild();
            }
        }

        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>把縮圖排成總覽圖 (每格 640 × 360)。</summary>
        static void Sheet(List<Texture2D> shots, int cols, string path)
        {
            const int tw = 640, th = 360, pad = 6;
            int rows = (shots.Count + cols - 1) / cols;
            var sheet = new Texture2D(cols * (tw + pad) + pad, rows * (th + pad) + pad, TextureFormat.RGB24, false);
            var bg = new Color32[sheet.width * sheet.height];
            for (int i = 0; i < bg.Length; i++) bg[i] = new Color32(30, 30, 34, 255);
            sheet.SetPixels32(bg);
            for (int i = 0; i < shots.Count; i++)
            {
                int cx = i % cols, cy = rows - 1 - i / cols;
                var src = shots[i];
                var px = new Color[tw * th];
                for (int y = 0; y < th; y++)
                    for (int x = 0; x < tw; x++)
                        px[y * tw + x] = src.GetPixelBilinear((x + 0.5f) / tw, (y + 0.5f) / th);
                sheet.SetPixels(pad + cx * (tw + pad), pad + cy * (th + pad), tw, th, px);
            }
            sheet.Apply();
            File.WriteAllBytes(path, sheet.EncodeToPNG());
            Object.DestroyImmediate(sheet);
        }

        /// <summary>單一場地的拍攝環境：場景模型、太陽光、環境光、鏡頭。</summary>
        class Rig : System.IDisposable
        {
            public readonly GameObject root;
            readonly StageView stage;
            readonly Camera cam;
            readonly RenderTexture rt, resolved;
            BattleSim sim;

            public Rig(StageId id)
            {
                PreviewCleanup.RemoveAll();
                root = new GameObject("Gallery_Root") { hideFlags = HideFlags.DontSave };
                stage = StageBuilder.Build(root.transform, id);
                var sun = new GameObject("Sun").AddComponent<Light>();
                sun.transform.SetParent(root.transform, false);
                sun.type = LightType.Directional;
                sun.transform.rotation = stage.outdoor ? Quaternion.Euler(38f, 40f, 0f) : Quaternion.Euler(60f, -35f, 0f);
                sun.intensity = stage.outdoor ? 0.98f : 0.9f;
                sun.color = new Color(1f, 0.95f, 0.88f);
                sun.shadows = LightShadows.Soft;
                RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(0.5f, 0.47f, 0.45f) * (stage.outdoor ? 1.18f : 1f);

                var camGo = new GameObject("GalleryCam");
                camGo.transform.SetParent(root.transform, false);
                cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = stage.background;
                cam.nearClipPlane = 0.05f; cam.farClipPlane = stage.outdoor ? 2000f : 120f;
                rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                rt.Create();
                resolved = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32);   // MSAA 不能直接讀回 → 先解析到這張
                resolved.Create();
                cam.targetTexture = rt;
                foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.hideFlags = HideFlags.DontSave;
            }

            /// <summary>顯示 / 隱藏天花板 (室內場景俯瞰用)。</summary>
            public void Ceiling(bool show)
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                    if (r.gameObject.name.StartsWith("Ceiling")) r.enabled = show;
            }

            public void Fighters(CharId a, CharId b)
            {
                sim = new BattleSim();
                sim.Opt.training = true;
                sim.Chars[0] = a; sim.Chars[1] = b;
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
            }

            /// <summary>拍一張；path 為 null 時只算圖不存 (暖機用)。回傳截圖 (呼叫端負責釋放)。</summary>
            public Texture2D Shot(Vector3 pos, Vector3 look, float fov, string path)
            {
                cam.fieldOfView = fov;
                cam.transform.position = pos;
                cam.transform.rotation = Quaternion.LookRotation(look - pos);
                stage.Sync(sim, pos);   // 擋住鏡頭的牆 / 籃架會隱藏，和遊戲中一樣
                // URP (Unity 6)：用 RenderRequest 同步算到 RenderTexture；Camera.Render() 在編輯器裡有時會讀到 Game 視窗的畫面
                var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
                if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, req)) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
                else cam.Render();
                if (path == null) return null;
                Graphics.Blit(rt, resolved);
                var prev = RenderTexture.active;
                RenderTexture.active = resolved;
                var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                return tex;
            }

            public void Dispose()
            {
                cam.targetTexture = null;
                rt.Release(); resolved.Release();
                Object.DestroyImmediate(rt); Object.DestroyImmediate(resolved);
                Object.DestroyImmediate(root);
            }
        }
    }
}
