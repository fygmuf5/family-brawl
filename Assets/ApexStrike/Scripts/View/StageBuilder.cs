using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 居家競技場 (客廳 / 廚房 / 兒童房)。
    /// 房間牆壁 = 場地邊界 (撞牆判定)；擋在鏡頭與角色之間的牆會自動隱藏。
    /// 場地邊緣的家具可被擊飛撞壞 (狀態由 BattleSim.PropBroken 決定)。
    ///
    /// 【數位孿生：視覺與物理分離】
    ///   Room_xxx
    ///   ├─ LivingRoom_Visual_Root      視覺層：灰盒模型 / 真實掃描模型，全部「沒有」碰撞體
    ///   │   ├─ Graybox_Shell           地板、牆、天花板、窗戶 (有掃描模型時自動隱藏)
    ///   │   ├─ Props                   可破壞家具
    ///   │   └─ Scanned_Model           真實掃描客廳 (Resources/FamilyBrawl/Rooms/LivingRoom)
    ///   └─ LivingRoom_Collision_Root   物理代理層：Box Collider 對齊地板、牆壁、家具
    ///       └─ Floor 掛 DynamicFloorMaterial (摩擦係數由天氣系統即時修改)
    /// </summary>
    public class StageView : MonoBehaviour
    {
        public StageId stage = (StageId)255;
        public int buildCount;                      // 每次重建房間 +1 (天氣特效據此重新掛載)
        struct Wall { public GameObject go; public Vector3 inward; public float d; }
        readonly List<Wall> walls = new List<Wall>();
        GameObject[] propsWhole = new GameObject[0], propsBroken = new GameObject[0];
        Transform root, shell;
        public Color background = new Color(0.1f, 0.09f, 0.09f);

        // ---- 數位孿生介面 (給 DigitalTwinEnvController) ----
        public Transform visualRoot, collisionRoot;
        public Material floorMat;                   // 地板材質 (雨天提高光滑度)
        public float floorSmooth;                   // 地板原本的光滑度
        public PhysicsMaterial floorPhysics;        // DynamicFloorMaterial
        public bool scannedModel;                   // 是否已套用真實掃描模型
        public bool outdoor;                        // 戶外場地 (銘傳籃球場)：照實景不加牆 / 天花板，邊界只靠物理代理層
        public Material skyMat;                     // 戶外天空穹頂 (天氣系統調整色調)
        /// <summary>場景模型中會擋住對戰鏡頭的物件 (籃球架、排球網、內圍網…)：鏡頭被擋住時暫時隱藏。</summary>
        struct Occluder { public Renderer[] rs; public Bounds b; public bool hidden; }
        readonly List<Occluder> occluders = new List<Occluder>();
        /// <summary>窗戶錨點 (位置 = 玻璃中心，forward = 朝室內)。掛在牆底下，牆被隱藏時一起隱藏。</summary>
        public readonly List<Transform> windows = new List<Transform>();
        public readonly List<Material> glassMats = new List<Material>();
        /// <summary>會被風吹動的輕型裝飾 (窗簾、盆栽、立燈)：軸心在頂端或底部。</summary>
        public readonly List<Transform> swayers = new List<Transform>();
        Collider[] propColliders = new Collider[0];

        public static string RoomKey(StageId id) => id == StageId.Kitchen ? "Kitchen" : id == StageId.KidsRoom ? "KidsRoom" : id == StageId.MCUCourt ? "MCUCourt" : "LivingRoom";

        public void Build(StageId id)
        {
            if (id == stage && root != null) return;
            stage = id;
            buildCount++;
            if (root != null) { if (Application.isPlaying) Destroy(root.gameObject); else DestroyImmediate(root.gameObject); }
            walls.Clear(); windows.Clear(); glassMats.Clear(); swayers.Clear(); occluders.Clear();
            skyMat = null;
            root = new GameObject("Room_" + id).transform;
            root.SetParent(transform, false);
            string key = RoomKey(id);
            visualRoot = new GameObject(key + "_Visual_Root").transform;
            visualRoot.SetParent(root, false);
            collisionRoot = new GameObject(key + "_Collision_Root").transform;
            collisionRoot.SetParent(root, false);
            shell = new GameObject("Graybox_Shell").transform;
            shell.SetParent(visualRoot, false);
            var propsRoot = new GameObject("Props").transform;
            propsRoot.SetParent(visualRoot, false);
            var def = Stages.Get(id);
            outdoor = def.outdoor;

            float X = FC.ArenaApothem, Z = FC.ArenaHalfZ, H = 3.2f;
            Color wallC, floorA, floorB, trim, lightC;
            int floorStyle;
            switch (id)
            {
                case StageId.Kitchen:
                    wallC = new Color(0.86f, 0.9f, 0.86f); floorA = new Color(0.92f, 0.92f, 0.9f); floorB = new Color(0.45f, 0.5f, 0.55f);
                    trim = new Color(0.3f, 0.45f, 0.5f); lightC = new Color(1f, 0.98f, 0.92f); floorStyle = 1;
                    background = new Color(0.55f, 0.72f, 0.9f);
                    break;
                case StageId.MCUCourt:
                    wallC = new Color(0.3f, 0.38f, 0.33f); floorA = new Color(0.2f, 0.43f, 0.32f); floorB = new Color(0.93f, 0.94f, 0.91f);
                    trim = new Color(0.13f, 0.36f, 0.24f); lightC = Color.white; floorStyle = 3;
                    background = new Color(0.78f, 0.82f, 0.86f);
                    break;
                case StageId.KidsRoom:
                    wallC = new Color(0.75f, 0.86f, 0.98f); floorA = new Color(0.95f, 0.55f, 0.55f); floorB = new Color(0.55f, 0.85f, 0.6f);
                    trim = new Color(1f, 1f, 1f); lightC = new Color(1f, 0.92f, 0.85f); floorStyle = 2;
                    background = new Color(0.12f, 0.12f, 0.3f);
                    break;
                default:
                    wallC = new Color(0.93f, 0.86f, 0.74f); floorA = new Color(0.62f, 0.42f, 0.26f); floorB = new Color(0.55f, 0.36f, 0.22f);
                    trim = new Color(0.45f, 0.3f, 0.2f); lightC = new Color(1f, 0.86f, 0.65f); floorStyle = 0;
                    background = new Color(0.95f, 0.65f, 0.4f);
                    break;
            }

            // ---- 地板 ----
            floorSmooth = floorStyle == 1 ? 0.7f : floorStyle == 3 ? 0.3f : 0.35f;
            var floor = MatLib.Prim(PrimitiveType.Cube, shell, MatLib.Lit(Color.white, floorSmooth), "Floor");
            floor.transform.localPosition = new Vector3(0, -0.05f, 0);
            floor.transform.localScale = new Vector3(X * 2f + 0.6f, 0.1f, Z * 2f + 0.6f);
            var fm = floor.GetComponent<MeshRenderer>().sharedMaterial;
            floorMat = fm;
            var tex = FloorTexture(floorStyle, floorA, floorB);
            if (fm.HasProperty("_BaseMap")) fm.SetTexture("_BaseMap", tex);
            fm.mainTexture = tex;
            Vector2 tiling = floorStyle == 0 ? new Vector2(X * 2f / 2f, Z * 2f / 2f) : floorStyle == 3 ? Vector2.one : new Vector2(X, Z);
            if (fm.HasProperty("_BaseMap")) fm.SetTextureScale("_BaseMap", tiling);
            fm.mainTextureScale = tiling;

            // 地毯 / 中央裝飾
            // 各層之間至少相隔 1 公分，避免遠距離時深度精度不足造成閃爍 (Z-fighting)
            if (id == StageId.LivingRoom) FlatLayer(Box(shell, MatLib.Lit(new Color(0.65f, 0.2f, 0.2f), 0.1f), new Vector3(0, 0.01f, 0), new Vector3(6f, 0.02f, 4f), "Rug"));
            if (id == StageId.LivingRoom) FlatLayer(Box(shell, MatLib.Lit(new Color(0.9f, 0.8f, 0.55f), 0.1f), new Vector3(0, 0.02f, 0), new Vector3(5.4f, 0.02f, 3.4f), "RugInner"));
            if (id == StageId.KidsRoom) FlatLayer(Box(shell, MatLib.Lit(new Color(0.4f, 0.6f, 0.95f), 0.1f), new Vector3(0, 0.01f, 0), new Vector3(5f, 0.02f, 3.5f), "PlayMat"));

            // ---- 牆壁 (四面) / 戶外：實景的球場中央沒有圍網，不加任何可見邊界 ----
            var wm = MatLib.Lit(wallC, 0.2f);
            var tm = MatLib.Lit(trim, 0.4f);
            if (!outdoor)
            {
                AddWall(new Vector3(0, H * 0.5f, Z + 0.1f), new Vector3(X * 2f + 0.4f, H, 0.2f), Vector3.back, Z, wm, tm, "WallN", id);
                AddWall(new Vector3(0, H * 0.5f, -Z - 0.1f), new Vector3(X * 2f + 0.4f, H, 0.2f), Vector3.forward, Z, wm, tm, "WallS", id);
                AddWall(new Vector3(X + 0.1f, H * 0.5f, 0), new Vector3(0.2f, H, Z * 2f + 0.4f), Vector3.left, X, wm, tm, "WallE", id);
                AddWall(new Vector3(-X - 0.1f, H * 0.5f, 0), new Vector3(0.2f, H, Z * 2f + 0.4f), Vector3.right, X, wm, tm, "WallW", id);

                // ---- 天花板 (避免鏡頭擺動時看到房間外的空白背景) ----
                var ceil = Box(shell, MatLib.Lit(Color.Lerp(wallC, Color.white, 0.5f), 0.1f), new Vector3(0, H + 0.05f, 0), new Vector3(X * 2f + 0.6f, 0.1f, Z * 2f + 0.6f), "Ceiling");
                FlatLayer(ceil);
            }

            // ---- 可破壞家具 ----
            int n = Mathf.Min(def.props.Length, BattleSim.MaxProps);
            propsWhole = new GameObject[n]; propsBroken = new GameObject[n];
            for (int k = 0; k < n; k++)
            {
                var p = def.props[k];
                var holder = new GameObject("Prop_" + p.name).transform;
                holder.SetParent(propsRoot, false);
                holder.localPosition = p.Pos;
                // 家具背面朝向最近的牆
                Vector3 toWall = Mathf.Abs(p.x) / X > Mathf.Abs(p.z) / Z ? new Vector3(Mathf.Sign(p.x), 0, 0) : new Vector3(0, 0, Mathf.Sign(p.z));
                holder.localRotation = Quaternion.LookRotation(toWall);
                propsWhole[k] = PropModels.CreateFurniture(p.name, holder, p.radius, false);
                propsBroken[k] = PropModels.CreateFurniture(p.name, holder, p.radius, true);
                propsBroken[k].SetActive(false);
                if (p.name == "盆栽" || p.name == "立燈" || p.name == "搖搖馬") swayers.Add(propsWhole[k].transform);   // 強風時會晃
            }

            BuildCollisionProxies(def, X, Z, H);
            TryScannedModel(id);

            // ---- 燈光 (戶外只用太陽光 + 環境光，由天氣系統控制) ----
            if (outdoor) return;
            AddLight(new Vector3(-3.5f, 2.9f, 0), lightC, 9f, 1.6f);
            AddLight(new Vector3(3.5f, 2.9f, 0), lightC, 9f, 1.6f);
            AddLight(new Vector3(0, 2.9f, 0), lightC, 7f, 1.0f);
            for (int i = -1; i <= 1; i += 2)
            {
                var lamp = Box(shell, MatLib.LitEmissive(Color.white, lightC * 2f), new Vector3(i * 3.5f, H - 0.05f, 0), new Vector3(0.7f, 0.06f, 0.7f), "CeilingLamp");
                lamp.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        void AddWall(Vector3 pos, Vector3 size, Vector3 inward, float d, Material wm, Material tm, string name, StageId id)
        {
            var g = new GameObject(name);
            g.transform.SetParent(shell, false);
            Box(g.transform, wm, pos, size, "Wall");
            // 踢腳板
            Vector3 bp = pos + inward * 0.12f; bp.y = 0.06f;
            Vector3 bs = size; bs.y = 0.12f;
            if (bs.x < 1f) bs.x = 0.05f; else bs.z = 0.05f;
            Box(g.transform, tm, bp, bs, "Baseboard");
            Decorate(g.transform, pos, inward, size, id, name);
            walls.Add(new Wall { go = g, inward = inward, d = d });
        }

        /// <summary>牆面裝飾 (窗戶、畫框、櫥櫃、海報…)，都貼在牆上很薄，不影響戰鬥。</summary>
        void Decorate(Transform parent, Vector3 wallPos, Vector3 inward, Vector3 size, StageId id, string name)
        {
            Vector3 along = Vector3.Cross(Vector3.up, inward).normalized;
            float len = Mathf.Max(size.x, size.z);
            Vector3 face = new Vector3(wallPos.x, 0, wallPos.z) + inward * 0.12f;
            Quaternion rot = Quaternion.LookRotation(-inward);
            var frame = MatLib.Lit(new Color(0.95f, 0.95f, 0.95f), 0.5f);
            var glass = MatLib.LitEmissive(new Color(0.6f, 0.8f, 1f), new Color(0.6f, 0.85f, 1.3f));
            var curtain = MatLib.Lit(id == StageId.KidsRoom ? new Color(0.95f, 0.75f, 0.85f) : id == StageId.Kitchen ? new Color(0.95f, 0.95f, 0.85f) : new Color(0.55f, 0.65f, 0.45f), 0.1f);

            void Flat(Material m, float offset, float y, float w, float h, float depth = 0.04f)
            {
                var b = MatLib.Prim(PrimitiveType.Cube, parent, m);
                b.transform.position = face + along * offset + Vector3.up * y + inward * (depth * 0.5f);
                b.transform.rotation = rot;
                b.transform.localScale = new Vector3(w, h, depth);
            }
            void Window(float offset)
            {
                var gm = new Material(glass);   // 每扇窗獨立材質：天氣系統會改變窗外顏色 (晴天亮、雨天灰)
                glassMats.Add(gm);
                Flat(frame, offset, 1.75f, 1.6f, 1.3f, 0.05f);
                Flat(gm, offset, 1.75f, 1.45f, 1.15f, 0.07f);
                Flat(frame, offset, 1.75f, 0.05f, 1.15f, 0.09f);
                // 窗戶錨點 (天氣特效：雨絲、陽光)
                var anchor = new GameObject("Window_Anchor").transform;
                anchor.SetParent(parent, true);
                anchor.position = face + along * offset + Vector3.up * 1.75f + inward * 0.1f;
                anchor.rotation = Quaternion.LookRotation(inward);
                windows.Add(anchor);
                // 窗簾 (左右各一片，軸心在頂端，強風時會擺動)
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    var pivot = new GameObject("Curtain_Pivot").transform;
                    pivot.SetParent(parent, true);
                    pivot.position = face + along * (offset + sgn * 0.95f) + Vector3.up * 2.5f + inward * 0.14f;
                    pivot.rotation = Quaternion.LookRotation(-inward);
                    var c = MatLib.Prim(PrimitiveType.Cube, pivot, curtain, "Curtain");
                    c.transform.localPosition = new Vector3(0, -0.8f, 0);
                    c.transform.localScale = new Vector3(0.36f, 1.6f, 0.03f);
                    swayers.Add(pivot);
                }
            }

            bool longWall = len > 10f;
            switch (id)
            {
                case StageId.LivingRoom:
                    if (longWall) { Window(-3.5f); Window(3.5f); Flat(MatLib.Lit(new Color(0.2f, 0.4f, 0.3f), 0.3f), 0f, 1.8f, 1.2f, 0.8f); }
                    else { Flat(MatLib.Lit(new Color(0.45f, 0.3f, 0.2f), 0.3f), 0, 1.7f, 1.0f, 0.75f); Flat(MatLib.Lit(new Color(0.9f, 0.7f, 0.4f), 0.2f), 0, 1.7f, 0.85f, 0.6f, 0.06f); }
                    break;
                case StageId.Kitchen:
                    if (longWall)
                    {
                        // 流理台 + 吊櫃
                        Flat(MatLib.Lit(new Color(0.85f, 0.85f, 0.8f), 0.4f), 0, 0.45f, len - 1.5f, 0.9f, 0.28f);
                        Flat(MatLib.Lit(new Color(0.3f, 0.3f, 0.32f), 0.8f), 0, 0.92f, len - 1.4f, 0.05f, 0.3f);
                        Flat(MatLib.Lit(new Color(0.5f, 0.68f, 0.72f), 0.4f), 0, 2.4f, len - 2f, 0.7f, 0.25f);
                        Window(0);
                    }
                    else
                    {
                        Flat(MatLib.Lit(new Color(0.92f, 0.94f, 0.96f), 0.6f), 2.5f, 1.0f, 0.9f, 2.0f, 0.3f);   // 冰箱
                        Flat(MatLib.Lit(new Color(0.3f, 0.3f, 0.32f), 0.6f), 2.2f, 1.2f, 0.05f, 0.5f, 0.34f);
                        Flat(MatLib.Lit(Color.white, 0.4f), -1.5f, 2.0f, 0.5f, 0.5f, 0.04f);                      // 時鐘
                    }
                    break;
                default:
                    if (longWall)
                    {
                        Window(-3.8f);
                        for (int i = 0; i < 4; i++) Flat(MatLib.Lit(Color.HSVToRGB(i * 0.23f, 0.5f, 1f), 0.2f), -0.8f + i * 1.1f, 1.9f, 0.8f, 1.0f);   // 海報
                        Flat(MatLib.LitEmissive(new Color(1f, 0.95f, 0.5f), new Color(1.5f, 1.4f, 0.5f)), 4.2f, 2.5f, 0.35f, 0.35f);   // 星星燈
                    }
                    else
                    {
                        Flat(MatLib.Lit(new Color(0.95f, 0.7f, 0.3f), 0.3f), 0, 0.5f, 3.0f, 1.0f, 0.3f);    // 矮櫃
                        Flat(MatLib.Lit(new Color(0.3f, 0.6f, 0.9f), 0.2f), 0, 1.9f, 1.6f, 0.9f);
                    }
                    break;
            }
        }

        // ------------------------------------------------------------ 數位孿生：物理代理層 / 掃描模型
        /// <summary>物理代理層：用 Box Collider 對齊地板、四面牆、家具。視覺層完全沒有碰撞體。</summary>
        void BuildCollisionProxies(StageDef def, float X, float Z, float H)
        {
            floorPhysics = new PhysicsMaterial("DynamicFloorMaterial")
            {
                dynamicFriction = 0.6f, staticFriction = 0.6f,
                frictionCombine = PhysicsMaterialCombine.Average, bounceCombine = PhysicsMaterialCombine.Minimum,
            };
            var floor = ProxyBox("Floor_Proxy", new Vector3(0, -0.05f, 0), new Vector3(X * 2f + 0.6f, 0.1f, Z * 2f + 0.6f));
            floor.sharedMaterial = floorPhysics;
            ProxyBox("Wall_N_Proxy", new Vector3(0, H * 0.5f, Z + 0.1f), new Vector3(X * 2f + 0.4f, H, 0.2f));
            ProxyBox("Wall_S_Proxy", new Vector3(0, H * 0.5f, -Z - 0.1f), new Vector3(X * 2f + 0.4f, H, 0.2f));
            ProxyBox("Wall_E_Proxy", new Vector3(X + 0.1f, H * 0.5f, 0), new Vector3(0.2f, H, Z * 2f + 0.4f));
            ProxyBox("Wall_W_Proxy", new Vector3(-X - 0.1f, H * 0.5f, 0), new Vector3(0.2f, H, Z * 2f + 0.4f));
            int n = Mathf.Min(def.props.Length, BattleSim.MaxProps);
            propColliders = new Collider[n];
            for (int k = 0; k < n; k++)
            {
                var p = def.props[k];
                float h = p.radius > 0.65f ? 0.9f : 1.1f;
                propColliders[k] = ProxyBox("Prop_" + p.name + "_Proxy", p.Pos + Vector3.up * h * 0.5f, new Vector3(p.radius * 2f, h, p.radius * 2f));
            }
        }

        BoxCollider ProxyBox(string name, Vector3 center, Vector3 size)
        {
            var go = new GameObject(name);
            go.transform.SetParent(collisionRoot, false);
            go.transform.localPosition = center;
            var bc = go.AddComponent<BoxCollider>();
            bc.size = size;
            return bc;
        }

        /// <summary>
        /// 真實掃描房間：把 FBX / Prefab 放在 Resources/FamilyBrawl/Rooms/{LivingRoom|Kitchen|KidsRoom}，
        /// 就會放進視覺層、移除它自帶的碰撞體，並隱藏灰盒外殼 (戰鬥判定仍使用物理代理層與模擬資料)。
        /// </summary>
        void TryScannedModel(StageId id)
        {
            scannedModel = false;
            var prefab = Resources.Load<GameObject>("FamilyBrawl/Rooms/" + RoomKey(id));
            if (prefab == null) return;
            var go = Instantiate(prefab, visualRoot, false);
            go.name = "Scanned_Model";
            foreach (var c in go.GetComponentsInChildren<Collider>(true))
            {
                if (Application.isPlaying) Destroy(c); else DestroyImmediate(c);
            }
            shell.gameObject.SetActive(false);
            scannedModel = true;
            if (outdoor) HookOutdoorModel(go.transform);
        }

        /// <summary>戶外場景模型 (Blender 產生的 MCUCourt.fbx)：接上地板 / 天空材質、遠景不投影、收集會擋鏡頭的物件。</summary>
        void HookOutdoorModel(Transform model)
        {
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.gameObject.name;
                if (n.StartsWith("Sky") || n.StartsWith("Mountains") || n.StartsWith("Terrain") || n.StartsWith("Town") || n.StartsWith("Court_Ground")
                    || n.StartsWith("Paving") || n.StartsWith("Road") || n.StartsWith("Track"))
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (n.StartsWith("Sky"))
                {
                    // 天空不受光照影響：改用 Unlit 材質並沿用模型的天空貼圖
                    r.receiveShadows = false;
                    var src = r.sharedMaterial;
                    skyMat = MatLib.Unlit(Color.white);
                    var tex = src != null ? (src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : src.mainTexture) : null;
                    if (tex != null) { skyMat.SetTexture("_BaseMap", tex); skyMat.mainTexture = tex; }
                    r.sharedMaterial = skyMat;
                }
                if (n.StartsWith("Court_Ground"))
                {
                    floorMat = new Material(r.sharedMaterial);   // 獨立材質：下雨時提高光滑度，不會改到資產
                    r.sharedMaterial = floorMat;
                    floorSmooth = floorMat.HasProperty("_Smoothness") ? floorMat.GetFloat("_Smoothness") : 0.3f;
                }
            }
            foreach (Transform ch in model)
            {
                if (!ch.name.StartsWith("Occluder_")) continue;
                var rs = ch.GetComponentsInChildren<Renderer>(true);
                if (rs.Length == 0) continue;
                var b = rs[0].bounds;
                foreach (var r in rs) b.Encapsulate(r.bounds);
                b.Expand(0.5f);
                occluders.Add(new Occluder { rs = rs, b = b });
            }
        }

        static void FlatLayer(GameObject g)
        {
            g.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        GameObject Box(Transform parent, Material m, Vector3 pos, Vector3 size, string name)
        {
            var b = MatLib.Prim(PrimitiveType.Cube, parent, m, name);
            b.transform.localPosition = pos;
            b.transform.localScale = size;
            return b;
        }

        void AddLight(Vector3 pos, Color c, float range, float intensity)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(root, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity;
            l.shadows = LightShadows.None;
        }

        /// <summary>每幀同步：家具破損狀態、擋住鏡頭的牆自動隱藏。</summary>
        public void Sync(BattleSim sim, Vector3 camPos)
        {
            if (occluders.Count > 0)
            {
                Vector3 target = sim != null ? (sim.F[0].pos + sim.F[1].pos) * 0.5f : Vector3.zero;
                target.y = 1.0f;
                Vector3 dir = target - camPos;
                float len = dir.magnitude;
                var ray = new Ray(camPos, len > 1e-4f ? dir / len : Vector3.forward);
                for (int k = 0; k < occluders.Count; k++)
                {
                    var o = occluders[k];
                    bool block = o.b.Contains(camPos) || (o.b.IntersectRay(ray, out float hit) && hit < len);
                    if (block == o.hidden) continue;
                    o.hidden = block;
                    foreach (var r in o.rs) if (r != null) r.enabled = !block;
                    occluders[k] = o;
                }
            }
            for (int k = 0; k < propsWhole.Length; k++)
            {
                bool broken = sim != null && k < sim.PropBroken.Length && sim.PropBroken[k];
                if (k < propColliders.Length && propColliders[k] != null && propColliders[k].enabled == broken) propColliders[k].enabled = !broken;
                if (propsWhole[k] != null && propsWhole[k].activeSelf == broken) propsWhole[k].SetActive(!broken);
                if (propsBroken[k] != null && propsBroken[k].activeSelf != broken) propsBroken[k].SetActive(broken);
            }
            foreach (var w in walls)
            {
                // 鏡頭在牆外側 → 隱藏這面牆
                // 加入緩衝區 (hysteresis)，鏡頭在牆附近擺動時不會一直閃現/消失
                float side = Vector3.Dot(new Vector3(camPos.x, 0, camPos.z), -w.inward) - w.d;
                bool show = w.go.activeSelf ? side < -0.5f : side < -0.9f;
                if (w.go.activeSelf != show) w.go.SetActive(show);
            }
        }

        static Texture2D FloorTexture(int style, Color a, Color b)
        {
            const int N = 128;
            var t = new Texture2D(N, N, TextureFormat.RGBA32, true) { name = "FloorTex", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    Color c;
                    float n = Mathf.PerlinNoise(x * 0.08f, y * 0.5f);
                    if (style == 0)
                    {
                        // 木地板：4 條木紋
                        int plank = y / (N / 4);
                        bool seam = y % (N / 4) < 2 || ((x + plank * 37) % N) < 2;
                        c = Color.Lerp(a, b, (plank % 2) * 0.5f + n * 0.4f);
                        if (seam) c *= 0.6f;
                    }
                    else if (style == 1)
                    {
                        // 廚房磁磚：棋盤
                        bool chk = ((x / (N / 2)) + (y / (N / 2))) % 2 == 0;
                        bool grout = x % (N / 2) < 2 || y % (N / 2) < 2;
                        c = grout ? new Color(0.7f, 0.7f, 0.7f) : (chk ? a : b);
                    }
                    else if (style == 3)
                    {
                        // 戶外球場 (沒有場景模型時的備用地板)：綠色 PU 地面 + 中圈白線
                        float u = (x + 0.5f) / N - 0.5f, v = (y + 0.5f) / N - 0.5f;
                        float circle = Mathf.Abs(Mathf.Sqrt(u * u * 2f + v * v * 0.96f) - 0.13f);
                        bool line = Mathf.Abs(u) < 0.004f || circle < 0.005f;
                        c = line ? b : a * (0.92f + n * 0.12f);
                    }
                    else
                    {
                        // 兒童房拼圖地墊
                        int cell = (x / (N / 2)) + (y / (N / 2)) * 2;
                        Color[] cols = { a, b, new Color(0.95f, 0.85f, 0.35f), new Color(0.5f, 0.7f, 0.95f) };
                        c = cols[cell % 4];
                        float dx = (x % (N / 2)) - N / 4f, dy = (y % (N / 2)) - N / 4f;
                        if (Mathf.Abs(dx) > N / 4f - 2 || Mathf.Abs(dy) > N / 4f - 2) c *= 0.8f;
                    }
                    c.a = 1f;
                    px[y * N + x] = c;
                }
            t.SetPixels32(px);
            t.Apply(true);
            return t;
        }
    }

    /// <summary>相容舊介面：建立一個客廳場景。</summary>
    public static class StageBuilder
    {
        public static StageView Build(Transform parent, StageId id = StageId.LivingRoom)
        {
            var go = new GameObject("Stage");
            go.transform.SetParent(parent, false);
            var sv = go.AddComponent<StageView>();
            sv.Build(id);
            return sv;
        }
    }
}
