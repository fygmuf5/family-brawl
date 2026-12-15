using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 居家道具 / 家具 / 樂高 的「暫代模型」(以基本幾何體組成)。
    ///
    /// 【之後替換正式模型的方法】
    /// 把 Prefab 放到 Resources 資料夾，檔名使用下表的英文 key，就會自動取代暫代模型：
    ///   Assets/.../Resources/FamilyBrawl/Items/{key}.prefab      道具 (Slipper, Broom, Pillow, FoldingChair, FryingPan, Remote, EnergyDrink)
    ///   Assets/.../Resources/FamilyBrawl/Furniture/{key}.prefab  家具 (sofa, coffee_table, ... 見 FurnitureKey)
    ///   Assets/.../Resources/FamilyBrawl/Misc/Lego.prefab         樂高陷阱
    /// 道具 Prefab 的原點 = 手握的位置，+Z = 往前延伸的方向 (例如掃把柄的方向)。
    /// 家具 Prefab 的原點 = 地面中心，大小請對應場景資料 (StageDef.props) 的半徑。
    /// </summary>
    public static class PropModels
    {
        public static string ItemKey(ItemType t)
        {
            switch (t)
            {
                case ItemType.Slipper: return "Slipper";
                case ItemType.Broom: return "Broom";
                case ItemType.Pillow: return "Pillow";
                case ItemType.Chair: return "FoldingChair";
                case ItemType.Pan: return "FryingPan";
                case ItemType.Remote: return "Remote";
                case ItemType.EnergyDrink: return "EnergyDrink";
                default: return "None";
            }
        }

        static readonly Dictionary<string, string> furnitureKeys = new Dictionary<string, string>
        {
            { "沙發", "sofa" }, { "茶几", "coffee_table" }, { "立燈", "floor_lamp" }, { "花瓶", "vase" },
            { "電視櫃", "tv_stand" }, { "盆栽", "plant" }, { "餐椅", "dining_chair" }, { "垃圾桶", "trash_can" },
            { "碗盤架", "dish_rack" }, { "水桶", "bucket" }, { "餐桌", "dining_table" }, { "米袋", "rice_bag" },
            { "玩具箱", "toy_box" }, { "積木塔", "block_tower" }, { "小書架", "bookshelf" }, { "搖搖馬", "rocking_horse" },
            { "抱枕堆", "pillow_pile" }, { "娃娃屋", "dollhouse" },
            { "球車", "ball_cart" }, { "三角錐", "traffic_cone" }, { "書包", "backpack" }, { "飲料箱", "drink_cooler" }, { "長椅", "bench" },
        };
        public static string FurnitureKey(string zhName) => furnitureKeys.TryGetValue(zhName, out var k) ? k : zhName;

        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();
        static Material M(Color c, float smooth = 0.3f, float metal = 0f)
        {
            string key = ColorUtility.ToHtmlStringRGBA(c) + smooth + metal;
            if (matCache.TryGetValue(key, out var m) && m != null) return m;
            m = MatLib.Lit(c, smooth, metal);
            matCache[key] = m;
            return m;
        }
        static Material Glow(Color c, Color e)
        {
            string key = "G" + ColorUtility.ToHtmlStringRGBA(c) + ColorUtility.ToHtmlStringRGBA(e);
            if (matCache.TryGetValue(key, out var m) && m != null) return m;
            m = MatLib.LitEmissive(c, e);
            matCache[key] = m;
            return m;
        }

        /// <summary>兩點之間的圓管 (Cylinder 預設高 2、沿 Y 軸)。</summary>
        static GameObject Rod(Transform parent, Material m, Vector3 a, Vector3 b, float r)
        {
            var go = MatLib.Prim(PrimitiveType.Cylinder, parent, m);
            Vector3 d = b - a;
            go.transform.localPosition = (a + b) * 0.5f;
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            go.transform.localScale = new Vector3(r * 2f, d.magnitude * 0.5f, r * 2f);
            return go;
        }

        static GameObject Part(PrimitiveType t, Transform parent, Material m, Vector3 pos, Vector3 scale, Vector3 euler = default)
        {
            var go = MatLib.Prim(t, parent, m);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            return go;
        }

        static GameObject TryPrefab(string path, Transform parent)
        {
            var prefab = Resources.Load<GameObject>(path);
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, parent, false);
            go.name = prefab.name;
            return go;
        }

        // ------------------------------------------------------------------ 道具
        /// <summary>
        /// 建立道具 (標準結構，對應數位孿生規格的武器 Prefab)：
        ///   Item_{key}            父物件：原點 = 握把 (Pivot 校正)，掛 WeaponData
        ///   └─ Model_Visual       視覺模型：真實掃描模型 (Resources) 或暫代模型
        /// 拾取後由 FighterView 掛到 Weapon_Socket_R。
        /// </summary>
        public static GameObject CreateItem(ItemType t, Transform parent)
        {
            var holder = new GameObject("Item_" + ItemKey(t)).transform;
            holder.SetParent(parent, false);
            var visual = new GameObject("Model_Visual").transform;
            visual.SetParent(holder, false);

            var custom = TryPrefab("FamilyBrawl/Items/" + ItemKey(t), visual);
            var ph = BuildPlaceholderItem(t, visual);
            if (custom != null)
            {
                // 正式模型：自動對齊到暫代模型的大小與位置 (最長軸 → 前方 +Z、最薄軸 → 上方 +Y)
                Bounds target = LocalBounds(visual, ph.transform);
                DestroyObj(ph);
                FitModel(custom.transform, visual, target, ItemFitEuler(t));
                NoShadowsOnSmall(visual);
            }
            WeaponData.Attach(holder.gameObject, t);
            return holder.gameObject;
        }

        /// <summary>個別模型對齊後的額外旋轉 (例如模型正反面顛倒時用 (0,0,180) 翻面)。</summary>
        static Vector3 ItemFitEuler(ItemType t)
        {
            switch (t)
            {
                case ItemType.Slipper: return new Vector3(0, 0, 180);   // 藍白拖.fbx：匯入擺正後鞋底朝上 → 翻過來
                case ItemType.Broom: return new Vector3(0, 180, 0);    // Broom.fbx：匯入擺正後刷頭在 -Z → 轉到前方 (+Z)，手握柄尾
                case ItemType.Remote: return new Vector3(0, 180, 0);   // 遙控器.fbx：前後對調，讓電源鍵那端朝前
                case ItemType.EnergyDrink: return new Vector3(90, 0, 0);    // 匯入擺正後罐頂在 -Z → 轉成直立、罐頂朝上 (+Y)
                default: return Vector3.zero;
            }
        }

        static void DestroyObj(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o);
        }

        /// <summary>計算 root 底下所有網格在 space 座標系中的包圍盒。</summary>
        static Bounds LocalBounds(Transform space, Transform root)
        {
            bool any = false; var b = new Bounds();
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null) Encap(space, mf.transform, mf.sharedMesh.bounds, ref b, ref any);
            foreach (var sk in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (sk.sharedMesh != null) Encap(space, sk.transform, sk.sharedMesh.bounds, ref b, ref any);
            return b;
        }

        static void Encap(Transform space, Transform t, Bounds mb, ref Bounds b, ref bool any)
        {
            for (int i = 0; i < 8; i++)
            {
                var c = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                var p = space.InverseTransformPoint(t.TransformPoint(c));
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
        }

        static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;

        /// <summary>把模型旋轉、等比縮放、平移，讓它和 target 包圍盒的最長邊與中心一致。</summary>
        static void FitModel(Transform model, Transform holder, Bounds target, Vector3 extraEuler)
        {
            Bounds b = LocalBounds(holder, model);
            if (b.size.sqrMagnitude < 1e-10f) return;
            float[] sz = { b.size.x, b.size.y, b.size.z };
            int longest = 0, shortest = 0;
            for (int i = 1; i < 3; i++) { if (sz[i] > sz[longest]) longest = i; if (sz[i] < sz[shortest]) shortest = i; }
            if (shortest == longest) shortest = (longest + 1) % 3;
            var align = Quaternion.Inverse(Quaternion.LookRotation(Axis(longest), Axis(shortest)));
            model.localRotation = Quaternion.Euler(extraEuler) * align * model.localRotation;
            model.localPosition = Quaternion.Euler(extraEuler) * align * model.localPosition;

            b = LocalBounds(holder, model);
            float tLen = Mathf.Max(target.size.x, Mathf.Max(target.size.y, target.size.z));
            float mLen = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (mLen > 1e-6f)
            {
                float k = tLen / mLen;
                model.localScale *= k;
                model.localPosition *= k;
            }
            b = LocalBounds(holder, model);
            model.localPosition += target.center - b.center;
        }

        static GameObject BuildPlaceholderItem(ItemType t, Transform parent)
        {
            var root = new GameObject("Placeholder_" + ItemKey(t)).transform;
            root.SetParent(parent, false);
            switch (t)
            {
                case ItemType.Slipper:   // 藍白拖 (實物約 0.35 m；正式模型 Slipper.fbx 由使用者掃描模型修補而來)
                    Part(PrimitiveType.Cube, root, M(new Color(0.95f, 0.95f, 0.95f)), new Vector3(0, 0, 0.125f), new Vector3(0.14f, 0.03f, 0.34f));
                    Part(PrimitiveType.Cube, root, M(new Color(0.15f, 0.35f, 0.9f)), new Vector3(0, 0.03f, 0.065f), new Vector3(0.15f, 0.04f, 0.09f));
                    break;
                case ItemType.Broom:     // 掃把 (正式模型 Broom.fbx：紅柄綠刷座塑膠掃把，全長約 1.3 m)
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.55f, 0.35f, 0.18f)), new Vector3(0, 0, 0.45f), new Vector3(0.035f, 0.6f, 0.035f), new Vector3(90, 0, 0));
                    Part(PrimitiveType.Cube, root, M(new Color(0.85f, 0.7f, 0.3f)), new Vector3(0, 0, 1.1f), new Vector3(0.32f, 0.08f, 0.22f));
                    Part(PrimitiveType.Cube, root, M(new Color(0.8f, 0.2f, 0.2f)), new Vector3(0, 0, 0.98f), new Vector3(0.3f, 0.06f, 0.05f));
                    break;
                case ItemType.Pillow:    // 抱枕 (正式模型 Pillow.fbx：45 cm 照片印刷方形抱枕)
                    Part(PrimitiveType.Sphere, root, M(new Color(1f, 0.6f, 0.7f), 0.1f), new Vector3(0, 0, 0.22f), new Vector3(0.48f, 0.16f, 0.4f));
                    Part(PrimitiveType.Sphere, root, M(new Color(1f, 0.9f, 0.4f), 0.1f), new Vector3(0, 0.07f, 0.22f), new Vector3(0.12f, 0.04f, 0.12f));
                    break;
                case ItemType.Chair:     // 折疊椅
                    {
                        var metal = M(new Color(0.6f, 0.62f, 0.66f), 0.7f, 0.6f);
                        var seat = M(new Color(0.25f, 0.28f, 0.32f), 0.4f);
                        // 椅面、椅背都在兩側金屬管「之間」，金屬管不穿過椅面
                        Part(PrimitiveType.Cube, root, seat, new Vector3(0, 0, 0.36f), new Vector3(0.4f, 0.04f, 0.38f));
                        Part(PrimitiveType.Cube, root, seat, new Vector3(0, 0.27f, 0.556f), new Vector3(0.4f, 0.26f, 0.03f), new Vector3(26.3f, 0, 0));   // 椅背：沿支柱斜度貼齊
                        for (int i = 0; i < 2; i++)
                        {
                            float x = i == 0 ? -0.215f : 0.215f;
                            Rod(root, metal, new Vector3(x, 0.4f, 0.62f), new Vector3(x, -0.45f, 0.2f), 0.013f);    // 後腳 + 椅背支柱
                            Rod(root, metal, new Vector3(x, 0f, 0.17f), new Vector3(x, -0.45f, 0.56f), 0.013f);     // 前腳 (與後腳交叉成 X)
                            Rod(root, metal, new Vector3(x, 0f, 0.17f), new Vector3(x, 0f, 0.55f), 0.012f);         // 椅面側框
                        }
                        Rod(root, metal, new Vector3(-0.215f, -0.45f, 0.2f), new Vector3(0.215f, -0.45f, 0.2f), 0.011f);   // 底部橫桿
                        Rod(root, metal, new Vector3(-0.215f, -0.45f, 0.56f), new Vector3(0.215f, -0.45f, 0.56f), 0.011f);
                    }
                    break;
                case ItemType.Pan:       // 平底鍋
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.12f, 0.12f, 0.13f), 0.6f, 0.4f), new Vector3(0, 0, 0.36f), new Vector3(0.34f, 0.025f, 0.34f));
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.55f, 0.55f, 0.58f), 0.8f, 0.8f), new Vector3(0, -0.01f, 0.36f), new Vector3(0.36f, 0.015f, 0.36f));
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.15f, 0.1f, 0.08f)), new Vector3(0, 0, 0.08f), new Vector3(0.035f, 0.11f, 0.035f), new Vector3(90, 0, 0));
                    break;
                case ItemType.Remote:    // 電視遙控器 (遊戲中放大約 2 倍，長 0.42 m 方便看見)
                    Part(PrimitiveType.Cube, root, M(new Color(0.08f, 0.08f, 0.1f), 0.5f), new Vector3(0, 0, 0.168f), new Vector3(0.126f, 0.0525f, 0.42f));
                    Part(PrimitiveType.Cube, root, Glow(Color.red, new Color(2f, 0.2f, 0.2f)), new Vector3(0, 0.029f, 0.315f), new Vector3(0.0525f, 0.021f, 0.0525f));
                    Part(PrimitiveType.Cube, root, M(new Color(0.5f, 0.5f, 0.55f)), new Vector3(0, 0.029f, 0.126f), new Vector3(0.084f, 0.021f, 0.147f));
                    break;
                case ItemType.EnergyDrink:   // 能量飲料 (直立鋁罐，實物 145.4 × 58 mm，遊戲中放大約 3 倍到 0.45 m 方便看見)
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.05f, 0.05f, 0.06f), 0.6f, 0.3f), new Vector3(0, 0.225f, 0), new Vector3(0.18f, 0.2f, 0.18f));
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.75f, 0.76f, 0.78f), 0.8f, 1f), new Vector3(0, 0.44f, 0), new Vector3(0.16f, 0.01f, 0.16f));
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.75f, 0.76f, 0.78f), 0.8f, 1f), new Vector3(0, 0.01f, 0), new Vector3(0.165f, 0.01f, 0.165f));
                    Part(PrimitiveType.Cube, root, Glow(new Color(0.5f, 0.9f, 0.2f), new Color(0.6f, 1.6f, 0.3f)), new Vector3(0, 0.26f, 0.09f), new Vector3(0.05f, 0.18f, 0.004f), new Vector3(0, 0, -15f));
                    break;
            }
            NoShadowsOnSmall(root);
            return root.gameObject;
        }

        static void NoShadowsOnSmall(Transform root)
        {
            foreach (var r in root.GetComponentsInChildren<MeshRenderer>()) r.receiveShadows = false;
        }

        // ------------------------------------------------------------------ 樂高
        public static GameObject CreateLego(Transform parent, int seed)
        {
            var custom = TryPrefab("FamilyBrawl/Misc/Lego", parent);
            if (custom != null) return custom;
            var root = new GameObject("Lego").transform;
            root.SetParent(parent, false);
            Color[] cols = { new Color(0.9f, 0.1f, 0.1f), new Color(0.1f, 0.4f, 0.95f), new Color(1f, 0.85f, 0.1f), new Color(0.1f, 0.75f, 0.25f), Color.white };
            var rnd = new DetRandom((uint)(seed * 7919 + 13));
            for (int i = 0; i < 16; i++)
            {
                float a = rnd.Value() * Mathf.PI * 2f, r = Mathf.Sqrt(rnd.Value()) * 0.65f;
                var c = cols[rnd.Range(0, cols.Length)];
                var b = Part(PrimitiveType.Cube, root, M(c, 0.7f), new Vector3(Mathf.Cos(a) * r, 0.02f, Mathf.Sin(a) * r),
                    new Vector3(0.08f, 0.04f, rnd.Chance(0.5f) ? 0.16f : 0.08f), new Vector3(0, rnd.Value() * 180f, 0));
                Part(PrimitiveType.Cylinder, b.transform, M(c, 0.7f), new Vector3(0, 0.6f, 0), new Vector3(0.4f, 0.4f, 0.25f));
            }
            return root.gameObject;
        }

        // ------------------------------------------------------------------ 家具
        public static GameObject CreateFurniture(string zhName, Transform parent, float radius, bool broken)
        {
            string key = FurnitureKey(zhName) + (broken ? "_broken" : "");
            var custom = TryPrefab("FamilyBrawl/Furniture/" + key, parent);
            if (custom != null) return custom;
            var root = new GameObject("Furniture_" + key).transform;
            root.SetParent(parent, false);
            if (broken) { BuildBroken(zhName, root, radius); return root.gameObject; }

            var wood = M(new Color(0.55f, 0.36f, 0.22f), 0.4f);
            var darkWood = M(new Color(0.32f, 0.2f, 0.12f), 0.4f);
            float r = radius;
            switch (zhName)
            {
                case "沙發":
                    {
                        var fabric = M(new Color(0.35f, 0.45f, 0.65f), 0.1f);
                        Part(PrimitiveType.Cube, root, fabric, new Vector3(0, 0.22f, 0), new Vector3(r * 2.2f, 0.4f, 0.85f));
                        Part(PrimitiveType.Cube, root, fabric, new Vector3(0, 0.6f, 0.33f), new Vector3(r * 2.2f, 0.55f, 0.22f));
                        Part(PrimitiveType.Cube, root, fabric, new Vector3(-r * 1.1f, 0.4f, 0), new Vector3(0.22f, 0.45f, 0.85f));
                        Part(PrimitiveType.Cube, root, fabric, new Vector3(r * 1.1f, 0.4f, 0), new Vector3(0.22f, 0.45f, 0.85f));
                        Part(PrimitiveType.Sphere, root, M(new Color(1f, 0.75f, 0.3f), 0.1f), new Vector3(-0.4f, 0.55f, 0.1f), new Vector3(0.35f, 0.3f, 0.12f), new Vector3(-15, 10, 0));
                    }
                    break;
                case "茶几":
                case "餐桌":
                    {
                        float w = r * 1.8f;
                        float h = zhName == "餐桌" ? 0.75f : 0.4f;
                        Part(PrimitiveType.Cube, root, zhName == "餐桌" ? M(new Color(0.85f, 0.85f, 0.82f), 0.5f) : wood, new Vector3(0, h, 0), new Vector3(w, 0.05f, w * 0.65f));
                        for (int i = 0; i < 4; i++)
                            Part(PrimitiveType.Cube, root, darkWood, new Vector3((i % 2 == 0 ? -1 : 1) * w * 0.42f, h * 0.5f, (i < 2 ? -1 : 1) * w * 0.26f), new Vector3(0.05f, h, 0.05f));
                        if (zhName == "茶幾" || zhName == "茶几") Part(PrimitiveType.Cylinder, root, M(new Color(0.9f, 0.9f, 0.95f), 0.8f), new Vector3(0.1f, h + 0.06f, 0), new Vector3(0.08f, 0.05f, 0.08f));
                        else Part(PrimitiveType.Sphere, root, M(new Color(0.9f, 0.4f, 0.1f)), new Vector3(0, h + 0.08f, 0), Vector3.one * 0.14f);
                    }
                    break;
                case "立燈":
                    Part(PrimitiveType.Cylinder, root, darkWood, new Vector3(0, 0.02f, 0), new Vector3(0.35f, 0.02f, 0.35f));
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.2f, 0.2f, 0.2f), 0.7f, 0.5f), new Vector3(0, 0.8f, 0), new Vector3(0.04f, 0.8f, 0.04f));
                    Part(PrimitiveType.Cylinder, root, Glow(new Color(1f, 0.92f, 0.75f), new Color(1.8f, 1.5f, 0.9f)), new Vector3(0, 1.7f, 0), new Vector3(0.45f, 0.18f, 0.45f));
                    break;
                case "花瓶":
                    Part(PrimitiveType.Cube, root, wood, new Vector3(0, 0.35f, 0), new Vector3(0.45f, 0.7f, 0.45f));
                    Part(PrimitiveType.Sphere, root, M(new Color(0.3f, 0.55f, 0.85f), 0.8f), new Vector3(0, 0.88f, 0), new Vector3(0.28f, 0.38f, 0.28f));
                    for (int i = 0; i < 5; i++)
                        Part(PrimitiveType.Sphere, root, M(i % 2 == 0 ? new Color(1f, 0.3f, 0.4f) : new Color(1f, 0.85f, 0.2f)), new Vector3(Mathf.Cos(i * 1.3f) * 0.1f, 1.18f + (i % 2) * 0.06f, Mathf.Sin(i * 1.3f) * 0.1f), Vector3.one * 0.09f);
                    break;
                case "電視櫃":
                    Part(PrimitiveType.Cube, root, wood, new Vector3(0, 0.25f, 0), new Vector3(r * 2.2f, 0.5f, 0.45f));
                    Part(PrimitiveType.Cube, root, M(new Color(0.05f, 0.05f, 0.06f), 0.8f), new Vector3(0, 0.85f, 0.05f), new Vector3(r * 1.8f, 0.65f, 0.06f));
                    Part(PrimitiveType.Cube, root, Glow(new Color(0.1f, 0.2f, 0.3f), new Color(0.3f, 0.7f, 1.4f)), new Vector3(0, 0.85f, 0.015f), new Vector3(r * 1.65f, 0.55f, 0.02f));
                    break;
                case "盆栽":
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.75f, 0.4f, 0.25f)), new Vector3(0, 0.22f, 0), new Vector3(0.36f, 0.22f, 0.36f));
                    for (int i = 0; i < 6; i++)
                        Part(PrimitiveType.Sphere, root, M(new Color(0.2f, 0.6f + 0.05f * i, 0.25f)), new Vector3(Mathf.Cos(i) * 0.15f, 0.65f + (i % 3) * 0.15f, Mathf.Sin(i) * 0.15f), new Vector3(0.25f, 0.35f, 0.25f));
                    break;
                case "餐椅":
                    Part(PrimitiveType.Cube, root, wood, new Vector3(0, 0.45f, 0), new Vector3(0.42f, 0.05f, 0.42f));
                    Part(PrimitiveType.Cube, root, wood, new Vector3(0, 0.75f, 0.19f), new Vector3(0.42f, 0.55f, 0.04f));
                    for (int i = 0; i < 4; i++)
                        Part(PrimitiveType.Cube, root, darkWood, new Vector3((i % 2 == 0 ? -0.18f : 0.18f), 0.22f, (i < 2 ? -0.18f : 0.18f)), new Vector3(0.04f, 0.45f, 0.04f));
                    break;
                case "垃圾桶":
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.55f, 0.6f, 0.58f), 0.6f, 0.4f), new Vector3(0, 0.33f, 0), new Vector3(0.42f, 0.33f, 0.42f));
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.3f, 0.32f, 0.3f), 0.6f), new Vector3(0, 0.68f, 0), new Vector3(0.45f, 0.03f, 0.45f));
                    break;
                case "碗盤架":
                    Part(PrimitiveType.Cube, root, M(new Color(0.85f, 0.85f, 0.85f), 0.7f, 0.5f), new Vector3(0, 0.5f, 0), new Vector3(r * 1.8f, 1.0f, 0.4f));
                    for (int i = 0; i < 6; i++)
                        Part(PrimitiveType.Cylinder, root, M(i % 2 == 0 ? Color.white : new Color(0.6f, 0.8f, 1f), 0.8f), new Vector3(-0.4f + i * 0.16f, 1.12f, 0), new Vector3(0.25f, 0.01f, 0.25f), new Vector3(0, 0, 90));
                    break;
                case "水桶":
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.2f, 0.5f, 0.95f), 0.5f), new Vector3(0, 0.2f, 0), new Vector3(0.38f, 0.2f, 0.38f));
                    Part(PrimitiveType.Cylinder, root, M(new Color(0.4f, 0.7f, 1f), 0.9f), new Vector3(0, 0.38f, 0), new Vector3(0.34f, 0.01f, 0.34f));
                    break;
                case "米袋":
                    Part(PrimitiveType.Sphere, root, M(new Color(0.9f, 0.85f, 0.7f), 0.1f), new Vector3(0, 0.3f, 0), new Vector3(0.5f, 0.6f, 0.4f));
                    Part(PrimitiveType.Cube, root, M(new Color(0.8f, 0.15f, 0.15f)), new Vector3(0, 0.32f, -0.19f), new Vector3(0.25f, 0.2f, 0.02f));
                    break;
                case "玩具箱":
                    Part(PrimitiveType.Cube, root, M(new Color(0.95f, 0.5f, 0.15f), 0.4f), new Vector3(0, 0.28f, 0), new Vector3(r * 1.8f, 0.56f, r * 1.3f));
                    Part(PrimitiveType.Cube, root, M(new Color(0.2f, 0.6f, 0.95f), 0.4f), new Vector3(0, 0.6f, 0), new Vector3(r * 1.9f, 0.06f, r * 1.4f));
                    Part(PrimitiveType.Sphere, root, M(new Color(1f, 0.9f, 0.2f)), new Vector3(0.2f, 0.72f, 0), Vector3.one * 0.18f);
                    break;
                case "積木塔":
                    {
                        Color[] cols = { new Color(0.9f, 0.2f, 0.2f), new Color(0.2f, 0.5f, 0.95f), new Color(1f, 0.85f, 0.2f), new Color(0.2f, 0.75f, 0.3f) };
                        for (int i = 0; i < 6; i++)
                            Part(PrimitiveType.Cube, root, M(cols[i % 4], 0.5f), new Vector3((i % 2) * 0.06f - 0.03f, 0.1f + i * 0.2f, 0), new Vector3(0.35f, 0.2f, 0.35f), new Vector3(0, i * 12f, 0));
                    }
                    break;
                case "小書架":
                    Part(PrimitiveType.Cube, root, M(new Color(0.95f, 0.95f, 0.9f), 0.4f), new Vector3(0, 0.55f, 0), new Vector3(r * 1.8f, 1.1f, 0.35f));
                    for (int row = 0; row < 3; row++)
                        for (int i = 0; i < 6; i++)
                            Part(PrimitiveType.Cube, root, M(Color.HSVToRGB((i * 0.17f + row * 0.3f) % 1f, 0.6f, 0.9f)), new Vector3(-0.45f + i * 0.17f, 0.22f + row * 0.34f, -0.06f), new Vector3(0.12f, 0.26f, 0.22f));
                    break;
                case "搖搖馬":
                    Part(PrimitiveType.Sphere, root, M(new Color(0.9f, 0.75f, 0.55f), 0.3f), new Vector3(0, 0.55f, 0), new Vector3(0.3f, 0.32f, 0.7f));
                    Part(PrimitiveType.Sphere, root, M(new Color(0.9f, 0.75f, 0.55f), 0.3f), new Vector3(0, 0.85f, 0.35f), new Vector3(0.22f, 0.28f, 0.3f));
                    Part(PrimitiveType.Cube, root, M(new Color(0.8f, 0.2f, 0.2f)), new Vector3(0, 0.72f, 0), new Vector3(0.34f, 0.05f, 0.3f));
                    Part(PrimitiveType.Cylinder, root, darkWood, new Vector3(-0.18f, 0.08f, 0), new Vector3(0.05f, 0.5f, 0.12f), new Vector3(90, 0, 0));
                    Part(PrimitiveType.Cylinder, root, darkWood, new Vector3(0.18f, 0.08f, 0), new Vector3(0.05f, 0.5f, 0.12f), new Vector3(90, 0, 0));
                    break;
                case "抱枕堆":
                    for (int i = 0; i < 4; i++)
                        Part(PrimitiveType.Sphere, root, M(Color.HSVToRGB(i * 0.22f, 0.45f, 1f), 0.1f), new Vector3((i % 2) * 0.15f - 0.07f, 0.1f + i * 0.17f, 0), new Vector3(0.65f, 0.2f, 0.55f), new Vector3(0, i * 25f, 0));
                    break;
                case "娃娃屋":
                    Part(PrimitiveType.Cube, root, M(new Color(1f, 0.8f, 0.85f), 0.3f), new Vector3(0, 0.4f, 0), new Vector3(0.8f, 0.8f, 0.6f));
                    Part(PrimitiveType.Cube, root, M(new Color(0.8f, 0.25f, 0.3f), 0.3f), new Vector3(0, 0.95f, 0), new Vector3(0.62f, 0.62f, 0.62f), new Vector3(0, 0, 45));
                    Part(PrimitiveType.Cube, root, Glow(new Color(1f, 0.95f, 0.6f), new Color(1.5f, 1.3f, 0.6f)), new Vector3(0, 0.45f, -0.301f), new Vector3(0.2f, 0.2f, 0.01f));
                    break;
                // ---- 銘傳籃球場 ----
                case "球車":
                    {
                        var steel = M(new Color(0.7f, 0.72f, 0.75f), 0.6f, 0.6f);
                        var ball = M(new Color(0.9f, 0.42f, 0.12f), 0.35f);
                        for (int i = 0; i < 4; i++)
                        {
                            float sx = i % 2 == 0 ? -0.5f : 0.5f, sz = i < 2 ? -0.25f : 0.25f;
                            Rod(root, steel, new Vector3(sx, 0.08f, sz), new Vector3(sx, 0.85f, sz), 0.018f);
                            Part(PrimitiveType.Sphere, root, M(new Color(0.15f, 0.15f, 0.15f)), new Vector3(sx, 0.05f, sz), Vector3.one * 0.1f);
                        }
                        foreach (float y in new[] { 0.3f, 0.85f })
                        {
                            Rod(root, steel, new Vector3(-0.5f, y, -0.25f), new Vector3(0.5f, y, -0.25f), 0.015f);
                            Rod(root, steel, new Vector3(-0.5f, y, 0.25f), new Vector3(0.5f, y, 0.25f), 0.015f);
                            Rod(root, steel, new Vector3(-0.5f, y, -0.25f), new Vector3(-0.5f, y, 0.25f), 0.015f);
                            Rod(root, steel, new Vector3(0.5f, y, -0.25f), new Vector3(0.5f, y, 0.25f), 0.015f);
                        }
                        for (int i = 0; i < 8; i++)
                            Part(PrimitiveType.Sphere, root, ball, new Vector3(-0.36f + (i % 4) * 0.24f, 0.45f + (i / 4) * 0.22f, (i / 4) == 0 ? -0.1f : 0.08f), Vector3.one * 0.24f, new Vector3(0, i * 40f, 0));
                    }
                    break;
                case "三角錐":
                    {
                        var orange = M(new Color(1f, 0.42f, 0.08f), 0.5f);
                        Part(PrimitiveType.Cube, root, orange, new Vector3(0, 0.02f, 0), new Vector3(0.42f, 0.04f, 0.42f));
                        for (int i = 0; i < 6; i++)
                        {
                            float t = i / 6f;
                            var m = i == 3 ? M(new Color(0.95f, 0.95f, 0.95f), 0.6f) : orange;
                            Part(PrimitiveType.Cylinder, root, m, new Vector3(0, 0.1f + t * 0.6f, 0), new Vector3(0.3f - t * 0.24f, 0.05f, 0.3f - t * 0.24f));
                        }
                    }
                    break;
                case "書包":
                    {
                        var navy = M(new Color(0.15f, 0.2f, 0.4f), 0.2f);
                        var red = M(new Color(0.75f, 0.15f, 0.15f), 0.2f);
                        Part(PrimitiveType.Cube, root, navy, new Vector3(-0.08f, 0.22f, 0), new Vector3(0.36f, 0.44f, 0.2f), new Vector3(-8, 0, 0));
                        Part(PrimitiveType.Cube, root, navy, new Vector3(-0.08f, 0.15f, -0.12f), new Vector3(0.28f, 0.2f, 0.06f));
                        Part(PrimitiveType.Cube, root, red, new Vector3(0.22f, 0.13f, -0.05f), new Vector3(0.3f, 0.26f, 0.2f), new Vector3(0, 0, 70));
                        Part(PrimitiveType.Sphere, root, M(new Color(0.9f, 0.42f, 0.12f), 0.35f), new Vector3(0.05f, 0.12f, -0.3f), Vector3.one * 0.24f);
                    }
                    break;
                case "飲料箱":
                    {
                        Part(PrimitiveType.Cube, root, M(new Color(0.15f, 0.45f, 0.85f), 0.4f), new Vector3(0, 0.22f, 0), new Vector3(0.62f, 0.44f, 0.42f));
                        Part(PrimitiveType.Cube, root, M(new Color(0.95f, 0.95f, 0.95f), 0.5f), new Vector3(0, 0.47f, 0), new Vector3(0.66f, 0.07f, 0.46f));
                        for (int i = 0; i < 3; i++)
                            Part(PrimitiveType.Cylinder, root, M(i == 1 ? new Color(0.95f, 0.3f, 0.2f) : new Color(0.6f, 0.85f, 1f), 0.8f), new Vector3(-0.18f + i * 0.18f, 0.62f, 0), new Vector3(0.07f, 0.1f, 0.07f));
                    }
                    break;
                case "長椅":
                    {
                        var steel = M(new Color(0.25f, 0.28f, 0.3f), 0.5f, 0.5f);
                        for (int i = 0; i < 3; i++)
                            Part(PrimitiveType.Cube, root, wood, new Vector3(0, 0.45f, -0.14f + i * 0.13f), new Vector3(r * 2.1f, 0.04f, 0.11f));
                        for (int i = 0; i < 2; i++)
                            Part(PrimitiveType.Cube, root, wood, new Vector3(0, 0.66f + i * 0.16f, 0.22f), new Vector3(r * 2.1f, 0.11f, 0.04f));
                        foreach (float sx in new[] { -r * 0.85f, r * 0.85f })
                        {
                            Part(PrimitiveType.Cube, root, steel, new Vector3(sx, 0.22f, 0), new Vector3(0.05f, 0.44f, 0.4f));
                            Part(PrimitiveType.Cube, root, steel, new Vector3(sx, 0.65f, 0.21f), new Vector3(0.05f, 0.45f, 0.05f));
                        }
                    }
                    break;
                default:
                    Part(PrimitiveType.Cube, root, wood, new Vector3(0, 0.4f, 0), new Vector3(r * 1.6f, 0.8f, r * 1.6f));
                    break;
            }
            return root.gameObject;
        }

        /// <summary>破損後的殘骸 (隨意散落的碎塊)。</summary>
        static void BuildBroken(string zhName, Transform root, float r)
        {
            var rnd = new DetRandom((uint)zhName.GetHashCode());
            var c1 = M(new Color(0.45f, 0.32f, 0.22f), 0.3f);
            var c2 = M(new Color(0.6f, 0.6f, 0.62f), 0.3f);
            for (int i = 0; i < 9; i++)
            {
                float a = rnd.Value() * Mathf.PI * 2f, d = rnd.Value() * r * 1.2f;
                Part(PrimitiveType.Cube, root, i % 3 == 0 ? c2 : c1, new Vector3(Mathf.Cos(a) * d, 0.04f, Mathf.Sin(a) * d),
                    new Vector3(0.1f + rnd.Value() * 0.25f, 0.05f + rnd.Value() * 0.08f, 0.08f + rnd.Value() * 0.2f), new Vector3(rnd.Value() * 20f, rnd.Value() * 360f, rnd.Value() * 20f));
            }
        }
    }
}
