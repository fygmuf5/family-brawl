using UnityEditor;
using UnityEngine;

namespace ApexStrike.EditorTools
{
    /// <summary>
    /// 匯入 Resources/FamilyBrawl/Rooms/ 底下的場景模型 (例如 Blender 產生的 MCUCourt.fbx) 時自動設定：
    ///   - 模型：不匯入動畫 / 攝影機 / 燈光，不產生碰撞體 (戰鬥判定使用物理代理層)
    ///   - 貼圖：球場畫線貼圖用 4096 解析度、天空左右可循環、鐵絲網 / 球網保留透明度
    ///   - 材質 (依名稱)：MCU_Sky → 不受光 (Unlit)；MCU_ChainLink / MCU_Net → 半透明雙面；其餘調整光滑度
    /// 只修改 Unity 匯入結果，不會更動原始 FBX / PNG 檔。
    /// </summary>
    public class RoomModelPostprocessor : AssetPostprocessor
    {
        const string RoomDir = "/Resources/FamilyBrawl/Rooms/";
        public override uint GetVersion() => 3;

        bool InRooms => assetPath.Replace('\\', '/').Contains(RoomDir);

        void OnPreprocessModel()
        {
            if (!InRooms) return;
            var mi = (ModelImporter)assetImporter;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.addCollider = false;
            mi.bakeAxisConversion = true;
            mi.indexFormat = ModelImporterIndexFormat.Auto;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
            string texDir = System.IO.Path.GetDirectoryName(assetPath) + "/Textures";
            if (System.IO.Directory.Exists(texDir))
                foreach (var f in System.IO.Directory.GetFiles(texDir, "*.png"))
                    context.DependsOnSourceAsset(f.Replace('\\', '/'));   // 貼圖更新時重新匯入模型
        }

        void OnPreprocessTexture()
        {
            if (!InRooms) return;
            var ti = (TextureImporter)assetImporter;
            string n = System.IO.Path.GetFileNameWithoutExtension(assetPath);
            bool alpha = n.Contains("ChainLink") || n.Contains("Net");
            ti.textureType = TextureImporterType.Default;
            ti.mipmapEnabled = true;
            ti.anisoLevel = n == "MCU_Court" ? 8 : 4;
            ti.maxTextureSize = n == "MCU_Court" ? 4096 : 2048;
            ti.alphaIsTransparency = alpha;
            ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            if (n == "MCU_Court") ti.wrapMode = TextureWrapMode.Clamp;
            else if (n == "MCU_Sky") { ti.wrapModeU = TextureWrapMode.Repeat; ti.wrapModeV = TextureWrapMode.Clamp; }
            else ti.wrapMode = TextureWrapMode.Repeat;
        }

        void OnPostprocessMaterial(Material m)
        {
            if (!InRooms) return;
            ApplyMaterial(m);
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!InRooms) return;
            var done = new System.Collections.Generic.HashSet<Material>();
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && done.Add(m)) ApplyMaterial(m);
        }

        void ApplyMaterial(Material m)
        {
            if (m == null) return;
            string n = m.name;
            // 依材質名稱接上同名貼圖 (FBX 內的路徑失效時也能正確顯示)
            string texPath = System.IO.Path.GetDirectoryName(assetPath).Replace('\\', '/') + "/Textures/" + n + ".png";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

            if (n.Contains("Sky"))
            {
                var unlit = Shader.Find("Universal Render Pipeline/Unlit");
                if (unlit != null) m.shader = unlit;
            }
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                m.mainTexture = tex;
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
                m.color = Color.white;
            }
            if (n.Contains("ChainLink") || n.Contains("Net"))
            {
                MatLib.MakeTransparent(m);
                if (m.HasProperty("_Cull")) m.SetFloat("_Cull", 0f);   // 雙面
                if (m.HasProperty("_AlphaClip")) m.SetFloat("_AlphaClip", 0f);
                m.DisableKeyword("_ALPHATEST_ON");
            }
            else if (!n.Contains("Sky"))
            {
                // 不透明：關掉可能被誤判的透明設定
                if (m.HasProperty("_Surface")) m.SetFloat("_Surface", 0f);
                m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "Opaque");
                m.renderQueue = -1;
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 1f);
                if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", 1f);
                if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", 0f);
            }
            float smooth = 0.12f, metal = 0f;
            if (n == "MCU_Court") smooth = 0.3f;
            else if (n.Contains("Steel") || n.Contains("Rim")) { smooth = 0.55f; metal = 0.5f; }
            else if (n.Contains("Glass") || n.Contains("Backboard")) smooth = 0.5f;
            else if (n.Contains("Hoop") || n.Contains("FencePost")) smooth = 0.35f;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            if (m.HasProperty("_EmissionColor")) { m.SetColor("_EmissionColor", Color.black); m.DisableKeyword("_EMISSION"); }
            if (n.Contains("Lamp") && m.HasProperty("_EmissionColor"))
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", new Color(1.2f, 1.15f, 1.0f));
            }
        }
    }
}
