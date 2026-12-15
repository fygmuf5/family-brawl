using UnityEditor;
using UnityEngine;

namespace ApexStrike.EditorTools
{
    /// <summary>
    /// 編輯器自動設定：在 Resources 建立 URP 材質資產，確保 Build 時 Lit / Unlit / 透明 Shader 變體不會被剔除。
    /// </summary>
    [InitializeOnLoad]
    public static class ApexStrikeSetup
    {
        const string Root = "Assets/ApexStrike/Resources";
        const string Dir = Root + "/ApexStrikeMats";

        static ApexStrikeSetup()
        {
            EditorApplication.delayCall += Ensure;
        }

        [MenuItem("APEX STRIKE/重新產生材質資產")]
        public static void Ensure()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!AssetDatabase.IsValidFolder(Root)) AssetDatabase.CreateFolder("Assets/ApexStrike", "Resources");
            if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder(Root, "ApexStrikeMats");
            bool changed = false;
            changed |= Create("Lit", "Universal Render Pipeline/Lit", null);
            changed |= Create("LitEmissive", "Universal Render Pipeline/Lit", m =>
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", Color.black);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            });
            changed |= Create("Unlit", "Universal Render Pipeline/Unlit", null);
            changed |= Create("UnlitTransparent", "Universal Render Pipeline/Unlit", MatLib.MakeTransparent);
            if (changed) AssetDatabase.SaveAssets();
        }

        static bool Create(string name, string shader, System.Action<Material> setup)
        {
            string path = Dir + "/" + name + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return false;
            var sh = Shader.Find(shader);
            if (sh == null) return false;
            var m = new Material(sh);
            setup?.Invoke(m);
            AssetDatabase.CreateAsset(m, path);
            return true;
        }

        [MenuItem("APEX STRIKE/說明")]
        static void Help()
        {
            EditorUtility.DisplayDialog("APEX STRIKE",
                "開啟任一場景 (例如 Assets/Scenes/SampleScene) 按下 Play 即可遊玩。\n\n" +
                "遊戲會在執行時自動建立場地、角色、鏡頭、HUD 與音效。\n操作說明請見專案根目錄的 README.md。", "OK");
        }
    }
}
