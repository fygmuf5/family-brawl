using UnityEditor;
using UnityEngine;

namespace ApexStrike.EditorTools
{
    /// <summary>
    /// 匯入 Resources/FamilyBrawl/Items/ 底下的道具模型時，自動把模型「擺正」：
    /// 用主軸分析 (PCA) 找出模型的長、寬、厚方向 → 最長方向對齊 +Z、最薄方向對齊 +Y，並把中心移到原點。
    /// 這樣不論模型 (例如 3D 掃描模型) 原本怎麼歪，遊戲中 PropModels 都能正確縮放、對齊到手上。
    /// 只修改 Unity 匯入後的網格，不會更動原始 FBX 檔。
    /// </summary>
    public class FamilyModelPostprocessor : AssetPostprocessor
    {
        const string ItemDir = "/Resources/FamilyBrawl/Items/";
        public override uint GetVersion() => 4;   // 修改擺正邏輯時加 1，Unity 會自動重新匯入

        void OnPreprocessModel()
        {
            if (!assetPath.Replace('\\', '/').Contains(ItemDir)) return;
            var mi = (ModelImporter)assetImporter;
            mi.isReadable = true;                 // 執行時也能讀取網格
            mi.importAnimation = false;
            mi.importCameras = false;
            mi.importLights = false;
            foreach (var t in SideTextures()) context.DependsOnSourceAsset(t);   // 貼圖更新時重新匯入模型
            foreach (var t in new[] { MapPath("_Normal"), MapPath("_Mask") })
                if (t != null) context.DependsOnSourceAsset(t);
        }

        /// <summary>
        /// 同名的額外貼圖 (例如 EnergyDrink_Normal.png、EnergyDrink_Mask.png)：
        ///   _Normal = 法線貼圖 (水珠、壓紋)；_Mask = R 金屬度 / A 光滑度 (URP Lit 的 Metallic Map)。
        /// </summary>
        string MapPath(string suffix)
        {
            string p = System.IO.Path.ChangeExtension(assetPath, null) + suffix + ".png";
            return System.IO.File.Exists(p) ? p : null;
        }

        void OnPreprocessTexture()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.Contains(ItemDir)) return;
            var ti = (TextureImporter)assetImporter;
            string n = System.IO.Path.GetFileNameWithoutExtension(path);
            if (n.EndsWith("_Normal")) ti.textureType = TextureImporterType.NormalMap;
            else if (n.EndsWith("_Mask")) { ti.textureType = TextureImporterType.Default; ti.sRGBTexture = false; ti.alphaSource = TextureImporterAlphaSource.FromInput; }
            ti.mipmapEnabled = true;
            ti.anisoLevel = 4;
        }

        /// <summary>與模型同名的貼圖 (例如 Remote.fbx → Remote.jpg / Remote.png)。</summary>
        System.Collections.Generic.IEnumerable<string> SideTextures()
        {
            string basePath = System.IO.Path.ChangeExtension(assetPath, null);
            foreach (var ext in new[] { ".png", ".jpg", ".jpeg", ".tga" })
                if (System.IO.File.Exists(basePath + ext)) yield return basePath + ext;
        }

        /// <summary>材質沒有拿到貼圖 (FBX 未內嵌或路徑失效) 時，自動接上同名貼圖。</summary>
        void ApplySideTexture(Material m)
        {
            if (m == null) return;
            Texture tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
            if (tex == null)
            {
                foreach (var p in SideTextures())
                {
                    tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                    if (tex != null) break;
                }
            }
            ApplyExtraMaps(m);
            if (tex == null) return;
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
            m.mainTexture = tex;
            // 有貼圖時底色用白色，避免貼圖被染暗
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
            m.color = Color.white;
        }

        void ApplyExtraMaps(Material m)
        {
            string np = MapPath("_Normal"), mp = MapPath("_Mask");
            var nTex = np != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(np) : null;
            var mTex = mp != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(mp) : null;
            if (nTex != null && m.HasProperty("_BumpMap"))
            {
                m.SetTexture("_BumpMap", nTex);
                if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f);
                m.EnableKeyword("_NORMALMAP");
            }
            if (mTex != null && m.HasProperty("_MetallicGlossMap"))
            {
                m.SetTexture("_MetallicGlossMap", mTex);
                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 1f);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 1f);
                if (m.HasProperty("_SmoothnessTextureChannel")) m.SetFloat("_SmoothnessTextureChannel", 0f);   // 光滑度取 Metallic Map 的 A
            }
        }

        void OnPostprocessModel(GameObject root)
        {
            if (!assetPath.Replace('\\', '/').Contains(ItemDir)) return;
            var filters = root.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length == 0) return;

            // 1) 所有頂點轉到 root 座標
            int total = 0;
            foreach (var mf in filters) if (mf.sharedMesh != null) total += mf.sharedMesh.vertexCount;
            if (total < 3) return;
            Vector3 mean = Vector3.zero;
            foreach (var mf in filters)
            {
                if (mf.sharedMesh == null) continue;
                var m = RootMatrix(root.transform, mf.transform);
                foreach (var v in mf.sharedMesh.vertices) mean += m.MultiplyPoint3x4(v);
            }
            mean /= total;

            // 2) 共變異數矩陣
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var mf in filters)
            {
                if (mf.sharedMesh == null) continue;
                var m = RootMatrix(root.transform, mf.transform);
                foreach (var v0 in mf.sharedMesh.vertices)
                {
                    var v = m.MultiplyPoint3x4(v0) - mean;
                    xx += v.x * v.x; xy += v.x * v.y; xz += v.x * v.z;
                    yy += v.y * v.y; yz += v.y * v.z; zz += v.z * v.z;
                }
            }
            var a = new double[3, 3] { { xx, xy, xz }, { xy, yy, yz }, { xz, yz, zz } };
            Jacobi(a, out var vals, out var vecs);

            // 3) 依變異量排序：最大 → Z (長)、中 → X (寬)、最小 → Y (厚)
            int[] idx = { 0, 1, 2 };
            System.Array.Sort(idx, (p, q) => vals[q].CompareTo(vals[p]));
            Vector3 ez = Col(vecs, idx[0]), ex = Col(vecs, idx[1]);
            Vector3 ey = Vector3.Cross(ez, ex).normalized;   // 保持右手座標
            ex = Vector3.Cross(ey, ez).normalized;

            // 4) 改寫每個網格：頂點/法線 → 新座標系，子物件變換歸零
            foreach (var mf in filters)
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var m = RootMatrix(root.transform, mf.transform);
                var verts = mesh.vertices;
                for (int i = 0; i < verts.Length; i++)
                {
                    var p = m.MultiplyPoint3x4(verts[i]) - mean;
                    verts[i] = new Vector3(Vector3.Dot(p, ex), Vector3.Dot(p, ey), Vector3.Dot(p, ez));
                }
                var norms = mesh.normals;
                for (int i = 0; i < norms.Length; i++)
                {
                    var n = m.MultiplyVector(norms[i]).normalized;
                    norms[i] = new Vector3(Vector3.Dot(n, ex), Vector3.Dot(n, ey), Vector3.Dot(n, ez));
                }
                mesh.vertices = verts;
                if (norms.Length == verts.Length) mesh.normals = norms; else mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                if (mesh.uv != null && mesh.uv.Length == verts.Length) mesh.RecalculateTangents();
                mf.transform.SetParent(root.transform, false);
                mf.transform.localPosition = Vector3.zero;
                mf.transform.localRotation = Quaternion.identity;
                mf.transform.localScale = Vector3.one;
            }
            root.transform.localPosition = Vector3.zero;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            // 5) 貼圖：FBX 沒帶到貼圖時，接上同名貼圖檔
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials) ApplySideTexture(m);
        }

        static Matrix4x4 RootMatrix(Transform root, Transform t) => root.worldToLocalMatrix * t.localToWorldMatrix;

        static Vector3 Col(double[,] v, int c) => new Vector3((float)v[0, c], (float)v[1, c], (float)v[2, c]).normalized;

        /// <summary>3x3 對稱矩陣特徵分解 (Jacobi 法)。</summary>
        static void Jacobi(double[,] a, out double[] vals, out double[,] v)
        {
            v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            for (int sweep = 0; sweep < 50; sweep++)
            {
                int p = 0, q = 1;
                double max = System.Math.Abs(a[0, 1]);
                if (System.Math.Abs(a[0, 2]) > max) { max = System.Math.Abs(a[0, 2]); p = 0; q = 2; }
                if (System.Math.Abs(a[1, 2]) > max) { max = System.Math.Abs(a[1, 2]); p = 1; q = 2; }
                if (max < 1e-12) break;
                double th = 0.5 * System.Math.Atan2(2 * a[p, q], a[q, q] - a[p, p]);
                double c = System.Math.Cos(th), s = System.Math.Sin(th);
                for (int k = 0; k < 3; k++)
                {
                    double akp = a[k, p], akq = a[k, q];
                    a[k, p] = c * akp - s * akq; a[k, q] = s * akp + c * akq;
                }
                for (int k = 0; k < 3; k++)
                {
                    double apk = a[p, k], aqk = a[q, k];
                    a[p, k] = c * apk - s * aqk; a[q, k] = s * apk + c * aqk;
                }
                for (int k = 0; k < 3; k++)
                {
                    double vkp = v[k, p], vkq = v[k, q];
                    v[k, p] = c * vkp - s * vkq; v[k, q] = s * vkp + c * vkq;
                }
            }
            vals = new[] { a[0, 0], a[1, 1], a[2, 2] };
        }
    }
}
