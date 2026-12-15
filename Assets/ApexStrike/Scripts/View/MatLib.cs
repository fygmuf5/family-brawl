using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace ApexStrike
{
    /// <summary>
    /// 執行期材質庫。優先讀取 Resources/ApexStrikeMats (由 Editor 腳本自動建立，確保 Build 時 Shader 不被剔除)，
    /// 找不到時退回 Shader.Find，再不行則使用 Primitive 預設材質。
    /// </summary>
    public static class MatLib
    {
        static readonly Dictionary<string, Material> baseMats = new Dictionary<string, Material>();
        static readonly Dictionary<PrimitiveType, Mesh> meshes = new Dictionary<PrimitiveType, Mesh>();
        static Material fallback;

        public static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        public static readonly int ColorId = Shader.PropertyToID("_Color");
        public static readonly int Emission = Shader.PropertyToID("_EmissionColor");

        public static Mesh GetMesh(PrimitiveType t)
        {
            if (meshes.TryGetValue(t, out var m) && m != null) return m;
            var go = GameObject.CreatePrimitive(t);
            m = go.GetComponent<MeshFilter>().sharedMesh;
            if (fallback == null) fallback = go.GetComponent<MeshRenderer>().sharedMaterial;
            if (Application.isPlaying) Object.Destroy(go); else Object.DestroyImmediate(go);
            meshes[t] = m;
            return m;
        }

        static Material Base(string name, string shader, System.Action<Material> setup)
        {
            if (baseMats.TryGetValue(name, out var m) && m != null) return m;
            m = Resources.Load<Material>("ApexStrikeMats/" + name);
            if (m == null)
            {
                var sh = Shader.Find(shader);
                if (sh != null) { m = new Material(sh); setup?.Invoke(m); }
                else
                {
                    GetMesh(PrimitiveType.Cube);
                    m = new Material(fallback);
                }
            }
            baseMats[name] = m;
            return m;
        }

        public static Material Lit(Color c, float smooth = 0.35f, float metal = 0f)
        {
            var m = new Material(Base("Lit", "Universal Render Pipeline/Lit", null));
            m.SetColor(BaseColor, c); m.color = c;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metal);
            return m;
        }

        public static Material LitEmissive(Color c, Color emission, float smooth = 0.4f)
        {
            var m = new Material(Base("LitEmissive", "Universal Render Pipeline/Lit", x => x.EnableKeyword("_EMISSION")));
            m.SetColor(BaseColor, c); m.color = c;
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            m.SetColor(Emission, emission);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
            return m;
        }

        public static Material Unlit(Color c)
        {
            var m = new Material(Base("Unlit", "Universal Render Pipeline/Unlit", null));
            m.SetColor(BaseColor, c); m.color = c;
            return m;
        }

        public static Material UnlitTransparent(Color c)
        {
            var m = new Material(Base("UnlitTransparent", "Universal Render Pipeline/Unlit", MakeTransparent));
            MakeTransparent(m);
            m.SetColor(BaseColor, c); m.color = c;
            return m;
        }

        public static void MakeTransparent(Material m)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            m.SetShaderPassEnabled("ShadowCaster", false);
            m.SetShaderPassEnabled("DepthOnly", false);
        }

        /// <summary>除錯線框材質 (支援頂點色、永遠畫在最上層)。</summary>
        public static Material DebugLines()
        {
            var sh = Shader.Find("Hidden/Internal-Colored");
            Material m;
            if (sh != null)
            {
                m = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_Cull", (int)CullMode.Off);
                m.SetInt("_ZWrite", 0);
                m.SetInt("_ZTest", (int)CompareFunction.Always);
                m.renderQueue = 4000;
            }
            else m = Unlit(Color.white);
            return m;
        }

        public static GameObject Prim(PrimitiveType t, Transform parent, Material mat, string name = null)
        {
            var go = new GameObject(name ?? t.ToString());
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = GetMesh(t);
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return go;
        }
    }
}
