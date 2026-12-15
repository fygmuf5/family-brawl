using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>角色配色。variant 1 = 同角色對戰時的替代色。</summary>
    [System.Serializable]
    public struct Palette
    {
        public Color skin, top, bottom, accent, shoes, hair, extra;

        public static Palette For(CharId c, int variant)
        {
            bool alt = variant % 2 == 1;
            switch (c)
            {
                case CharId.Mom:
                    return new Palette
                    {
                        skin = new Color(0.95f, 0.78f, 0.66f), hair = new Color(0.22f, 0.12f, 0.08f),
                        top = alt ? new Color(0.45f, 0.7f, 0.5f) : new Color(0.92f, 0.35f, 0.45f),
                        bottom = alt ? new Color(0.25f, 0.3f, 0.45f) : new Color(0.38f, 0.2f, 0.4f),
                        extra = new Color(0.96f, 0.88f, 0.72f), accent = new Color(1f, 0.75f, 0.3f), shoes = new Color(1f, 0.55f, 0.65f),
                    };
                case CharId.Dad:
                    return new Palette
                    {
                        skin = new Color(0.86f, 0.66f, 0.52f), hair = new Color(0.12f, 0.1f, 0.09f),
                        top = alt ? new Color(0.85f, 0.65f, 0.25f) : new Color(0.2f, 0.5f, 0.6f),
                        bottom = new Color(0.55f, 0.45f, 0.3f),
                        extra = new Color(0.08f, 0.08f, 0.08f), accent = new Color(0.9f, 0.9f, 0.9f), shoes = new Color(0.35f, 0.22f, 0.12f),
                    };
                case CharId.OlderSibling:
                    return new Palette
                    {
                        skin = new Color(0.93f, 0.76f, 0.63f), hair = new Color(0.1f, 0.08f, 0.08f),
                        top = alt ? new Color(0.2f, 0.22f, 0.28f) : new Color(0.62f, 0.64f, 0.68f),
                        bottom = new Color(0.2f, 0.32f, 0.6f),
                        extra = new Color(0.95f, 0.25f, 0.2f), accent = new Color(0.2f, 0.9f, 0.9f), shoes = new Color(0.95f, 0.95f, 0.95f),
                    };
                case CharId.OlderSister:
                    return new Palette
                    {
                        skin = new Color(0.97f, 0.8f, 0.7f), hair = new Color(0.35f, 0.2f, 0.12f),
                        top = alt ? new Color(0.95f, 0.95f, 0.95f) : new Color(0.62f, 0.45f, 0.85f),
                        bottom = alt ? new Color(0.25f, 0.25f, 0.3f) : new Color(0.25f, 0.28f, 0.45f),
                        extra = new Color(0.12f, 0.12f, 0.14f), accent = new Color(1f, 0.55f, 0.75f), shoes = new Color(0.95f, 0.95f, 0.98f),
                    };
                case CharId.YoungerSister:
                    return new Palette
                    {
                        skin = new Color(1f, 0.83f, 0.72f), hair = new Color(0.3f, 0.18f, 0.1f),
                        top = alt ? new Color(0.55f, 0.85f, 0.6f) : new Color(1f, 0.6f, 0.75f),
                        bottom = alt ? new Color(0.35f, 0.55f, 0.9f) : new Color(0.95f, 0.4f, 0.55f),
                        extra = new Color(1f, 0.95f, 0.4f), accent = new Color(1f, 1f, 1f), shoes = new Color(1f, 0.83f, 0.72f),   // 赤腳
                    };
                default:   // 弟弟
                    return new Palette
                    {
                        skin = new Color(1f, 0.82f, 0.7f), hair = new Color(0.15f, 0.1f, 0.08f),
                        top = alt ? new Color(0.4f, 0.85f, 0.95f) : new Color(1f, 0.85f, 0.2f),
                        bottom = alt ? new Color(0.3f, 0.5f, 0.3f) : new Color(0.25f, 0.45f, 0.85f),
                        extra = new Color(0.9f, 0.2f, 0.2f), accent = new Color(1f, 0.6f, 0.2f), shoes = new Color(1f, 0.82f, 0.7f),   // 赤腳
                    };
            }
        }
    }

    /// <summary>
    /// 角色暫代模型：由程式化骨架 (Skeleton) 驅動的基本幾何體 + 角色特徵配件。
    /// 每隻手都有掛載點 Weapon_Socket_R / Weapon_Socket_L，拾取的道具模型會綁在上面。
    /// </summary>
    public class FighterView : MonoBehaviour
    {
        struct Part { public Transform t; public int a, b; public float r; public bool sphere; }
        enum Frame { Head, Body, Pelvis }
        struct Acc { public Transform t; public Frame frame; public Vector3 pos, euler, scale; }

        BattleSim sim;
        int idx;
        CharId charId = (CharId)255;
        int variant;
        Transform body;
        readonly List<Part> parts = new List<Part>();
        readonly List<Acc> accs = new List<Acc>();
        Material mSkin, mTop, mBottom, mAccent, mShoes, mHair, mExtra, mEye;
        Palette pal;
        float bodyScale = 1f;

        public Transform socketR, socketL;
        GameObject weaponModel;
        ItemType shownWeapon;
        Transform statusRoot;
        readonly List<Transform> stars = new List<Transform>();
        Transform debuffIcon;
        Material debuffMat;

        class Ghost { public Transform root; public Transform[] parts; public Material mat; public float life; }
        readonly List<Ghost> ghosts = new List<Ghost>();
        int ghostTick;
        float odPulse, time;

        public void Init(BattleSim sim, int idx, CharId c, int variant)
        {
            this.sim = sim; this.idx = idx;
            socketR = new GameObject("Weapon_Socket_R").transform; socketR.SetParent(transform, false);
            socketL = new GameObject("Weapon_Socket_L").transform; socketL.SetParent(transform, false);
            statusRoot = new GameObject("Status").transform; statusRoot.SetParent(transform, false);
            var starMat = MatLib.LitEmissive(new Color(1f, 0.9f, 0.2f), new Color(2f, 1.6f, 0.3f));
            for (int i = 0; i < 4; i++)
            {
                var s = MatLib.Prim(PrimitiveType.Sphere, statusRoot, starMat, "Star").transform;
                s.localScale = Vector3.one * 0.08f;
                stars.Add(s);
            }
            debuffMat = MatLib.LitEmissive(Color.white, Color.white);
            debuffIcon = MatLib.Prim(PrimitiveType.Cube, statusRoot, debuffMat, "Debuff").transform;
            debuffIcon.localScale = new Vector3(0.14f, 0.14f, 0.14f);
            SetCharacter(c, variant);
        }

        public void SetCharacter(CharId c, int v)
        {
            if (c == charId && v == variant && body != null) return;
            charId = c; variant = v;
            if (body != null) DestroyObj(body.gameObject);
            foreach (var g in ghosts) if (g.root != null) DestroyObj(g.root.gameObject);
            ghosts.Clear();
            parts.Clear(); accs.Clear();
            shownWeapon = ItemType.None;
            if (weaponModel != null) DestroyObj(weaponModel);
            body = new GameObject("Body_" + c).transform;
            body.SetParent(transform, false);

            pal = Palette.For(c, v);
            mSkin = MatLib.Lit(pal.skin, 0.25f);
            mTop = MatLib.LitEmissive(pal.top, Color.black, 0.25f);
            mBottom = MatLib.LitEmissive(pal.bottom, Color.black, 0.2f);
            mAccent = MatLib.LitEmissive(pal.accent, Color.black, 0.5f);
            bool kid = c == CharId.YoungerSibling || c == CharId.YoungerSister;
            mShoes = Roster.Get(c).barefoot ? mSkin : MatLib.Lit(pal.shoes, 0.4f);
            mHair = MatLib.Lit(pal.hair, 0.35f);
            mExtra = MatLib.Lit(pal.extra, 0.3f);
            mEye = MatLib.Lit(new Color(0.05f, 0.05f, 0.07f), 0.9f);

            var def = Roster.Get(c);
            bodyScale = Mathf.Lerp(def.height, def.width, 0.4f);
            float hs = kid ? 1.25f : 1f;   // 小孩頭比較大

            // ---- 基本身體 ----
            AddCap(Jt.Chest, Jt.Head, 0.055f, mSkin);
            AddSph(Jt.Head, 0.135f * hs, mSkin);
            AddCap(Jt.Chest, Jt.Pelvis, c == CharId.Dad ? 0.2f : 0.175f, mTop);
            AddCap(Jt.ShL, Jt.ShR, 0.085f, mTop);
            AddCap(Jt.HipL, Jt.HipR, 0.12f, mBottom);
            AddCap(Jt.ShL, Jt.ElL, 0.066f, c == CharId.Dad || kid ? mSkin : mTop);
            AddCap(Jt.ShR, Jt.ElR, 0.066f, c == CharId.Dad || kid ? mSkin : mTop);
            AddCap(Jt.ElL, Jt.HaL, 0.056f, c == CharId.OlderSibling || c == CharId.OlderSister ? mTop : mSkin);
            AddCap(Jt.ElR, Jt.HaR, 0.056f, c == CharId.OlderSibling || c == CharId.OlderSister ? mTop : mSkin);
            AddSph(Jt.HaL, 0.065f, mSkin);
            AddSph(Jt.HaR, 0.065f, mSkin);
            AddCap(Jt.HipL, Jt.KnL, 0.09f, mBottom);
            AddCap(Jt.HipR, Jt.KnR, 0.09f, mBottom);
            bool shorts = kid;
            AddCap(Jt.KnL, Jt.FtL, 0.072f, shorts ? mSkin : mBottom);
            AddCap(Jt.KnR, Jt.FtR, 0.072f, shorts ? mSkin : mBottom);
            AddSph(Jt.FtL, 0.08f, mShoes);
            AddSph(Jt.FtR, 0.08f, mShoes);

            // ---- 臉 (眼睛) ----
            float hr = 0.135f * hs;
            Attach(PrimitiveType.Sphere, mEye, Frame.Head, new Vector3(-0.045f * hs, 0.02f * hs, hr * 0.9f), Vector3.zero, Vector3.one * 0.03f * hs);
            Attach(PrimitiveType.Sphere, mEye, Frame.Head, new Vector3(0.045f * hs, 0.02f * hs, hr * 0.9f), Vector3.zero, Vector3.one * 0.03f * hs);

            // ---- 角色配件 ----
            switch (c)
            {
                case CharId.Mom:
                    Attach(PrimitiveType.Sphere, mHair, Frame.Head, new Vector3(0, 0.05f, -0.05f), Vector3.zero, new Vector3(0.285f, 0.26f, 0.27f));    // 頭髮 (往後，露出臉)
                    Attach(PrimitiveType.Sphere, mHair, Frame.Head, new Vector3(0, 0.07f, -0.15f), Vector3.zero, Vector3.one * 0.13f);                     // 包頭
                    Attach(PrimitiveType.Cube, mExtra, Frame.Pelvis, new Vector3(0, -0.08f, 0.215f), new Vector3(-6, 0, 0), new Vector3(0.3f, 0.4f, 0.015f));   // 圍裙 (腰部以下，貼著裙子)
                    Attach(PrimitiveType.Cube, mAccent, Frame.Pelvis, new Vector3(0, -0.12f, 0.228f), new Vector3(-6, 0, 0), new Vector3(0.14f, 0.09f, 0.012f)); // 圍裙口袋
                    Attach(PrimitiveType.Cylinder, mBottom, Frame.Pelvis, new Vector3(0, -0.22f, 0), Vector3.zero, new Vector3(0.46f, 0.2f, 0.4f));     // 裙子
                    break;
                case CharId.Dad:
                    Attach(PrimitiveType.Sphere, mHair, Frame.Head, new Vector3(0, 0.07f, -0.05f), Vector3.zero, new Vector3(0.27f, 0.17f, 0.24f));
                    Attach(PrimitiveType.Sphere, mTop, Frame.Body, new Vector3(0, -0.2f, 0.11f), Vector3.zero, new Vector3(0.38f, 0.34f, 0.32f));       // 啤酒肚
                    Attach(PrimitiveType.Cylinder, mExtra, Frame.Head, new Vector3(-0.05f, 0.025f, 0.13f), new Vector3(90, 0, 0), new Vector3(0.07f, 0.008f, 0.07f));  // 眼鏡
                    Attach(PrimitiveType.Cylinder, mExtra, Frame.Head, new Vector3(0.05f, 0.025f, 0.13f), new Vector3(90, 0, 0), new Vector3(0.07f, 0.008f, 0.07f));
                    Attach(PrimitiveType.Cube, mExtra, Frame.Head, new Vector3(0, 0.025f, 0.135f), Vector3.zero, new Vector3(0.04f, 0.01f, 0.01f));
                    Attach(PrimitiveType.Cube, mHair, Frame.Head, new Vector3(0, -0.04f, 0.125f), Vector3.zero, new Vector3(0.09f, 0.022f, 0.03f));     // 鬍子
                    Attach(PrimitiveType.Cube, mAccent, Frame.Body, new Vector3(0, 0.14f, 0.15f), new Vector3(20, 0, 0), new Vector3(0.14f, 0.05f, 0.04f)); // Polo 領
                    break;
                case CharId.OlderSibling:
                    Attach(PrimitiveType.Sphere, mHair, Frame.Head, new Vector3(0, 0.06f, -0.05f), Vector3.zero, new Vector3(0.28f, 0.24f, 0.27f));
                    for (int i = 0; i < 4; i++)
                        Attach(PrimitiveType.Cube, mHair, Frame.Head, new Vector3(-0.06f + i * 0.04f, 0.14f, 0.03f), new Vector3(-20, 0, (i - 1.5f) * 15f), new Vector3(0.04f, 0.08f, 0.04f));  // 刺刺頭
                    Attach(PrimitiveType.Sphere, mTop, Frame.Body, new Vector3(0, 0.22f, -0.16f), Vector3.zero, new Vector3(0.3f, 0.22f, 0.18f));      // 帽T 帽子
                    Attach(PrimitiveType.Cylinder, mExtra, Frame.Body, new Vector3(0, 0.26f, 0.02f), Vector3.zero, new Vector3(0.24f, 0.02f, 0.22f));  // 耳機
                    Attach(PrimitiveType.Cube, mAccent, Frame.Body, new Vector3(0, 0.0f, 0.16f), Vector3.zero, new Vector3(0.2f, 0.12f, 0.02f));       // 胸前圖案
                    break;
                case CharId.OlderSister:
                    Attach(PrimitiveType.Sphere, mHair, Frame.Head, new Vector3(0, 0.05f, -0.05f), Vector3.zero, new Vector3(0.285f, 0.26f, 0.27f));    // 頭髮
                    Attach(PrimitiveType.Capsule, mHair, Frame.Head, new Vector3(0, -0.1f, -0.13f), new Vector3(10, 0, 0), new Vector3(0.2f, 0.17f, 0.09f)); // 長直髮 (披肩)
                    Attach(PrimitiveType.Capsule, mHair, Frame.Head, new Vector3(0, 0.08f, -0.2f), new Vector3(-50, 0, 0), new Vector3(0.08f, 0.1f, 0.08f)); // 高馬尾
                    Attach(PrimitiveType.Sphere, mAccent, Frame.Head, new Vector3(0, 0.12f, -0.15f), Vector3.zero, Vector3.one * 0.05f);                  // 髮夾
                    Attach(PrimitiveType.Cylinder, mBottom, Frame.Pelvis, new Vector3(0, -0.2f, 0), Vector3.zero, new Vector3(0.4f, 0.16f, 0.36f));       // 百褶裙
                    Attach(PrimitiveType.Cube, mExtra, Frame.Body, new Vector3(0.12f, -0.12f, 0.16f), new Vector3(0, 0, 10), new Vector3(0.07f, 0.12f, 0.015f)); // 手機 (口袋)
                    Attach(PrimitiveType.Cube, mAccent, Frame.Body, new Vector3(0, 0.05f, 0.16f), Vector3.zero, new Vector3(0.16f, 0.05f, 0.02f));      // 衣服條紋
                    break;
                case CharId.YoungerSister:
                    Attach(PrimitiveType.Sphere, mHair, Frame.Head, new Vector3(0, 0.05f * hs, -0.05f * hs), Vector3.zero, new Vector3(0.285f, 0.26f, 0.27f) * hs);
                    Attach(PrimitiveType.Sphere, mHair, Frame.Head, new Vector3(-0.17f * hs, 0.02f, -0.03f), Vector3.zero, new Vector3(0.1f, 0.18f, 0.1f) * hs);   // 雙馬尾
                    Attach(PrimitiveType.Sphere, mHair, Frame.Head, new Vector3(0.17f * hs, 0.02f, -0.03f), Vector3.zero, new Vector3(0.1f, 0.18f, 0.1f) * hs);
                    Attach(PrimitiveType.Sphere, mExtra, Frame.Head, new Vector3(-0.15f * hs, 0.1f * hs, -0.02f), Vector3.zero, Vector3.one * 0.05f * hs);          // 髮圈
                    Attach(PrimitiveType.Sphere, mExtra, Frame.Head, new Vector3(0.15f * hs, 0.1f * hs, -0.02f), Vector3.zero, Vector3.one * 0.05f * hs);
                    Attach(PrimitiveType.Sphere, mAccent, Frame.Body, new Vector3(0, 0.0f, 0.16f), Vector3.zero, new Vector3(0.12f, 0.12f, 0.03f));                 // 胸前星星
                    Attach(PrimitiveType.Cylinder, mBottom, Frame.Pelvis, new Vector3(0, -0.16f, 0), Vector3.zero, new Vector3(0.38f, 0.12f, 0.34f));             // 蓬蓬裙
                    break;
                default:   // 弟弟：短髮 + 反戴棒球帽
                    Attach(PrimitiveType.Sphere, mHair, Frame.Head, new Vector3(0, 0.05f * hs, -0.04f * hs), Vector3.zero, new Vector3(0.28f, 0.22f, 0.27f) * hs);
                    Attach(PrimitiveType.Sphere, mExtra, Frame.Head, new Vector3(0, 0.08f * hs, -0.02f * hs), Vector3.zero, new Vector3(0.29f, 0.17f, 0.29f) * hs);   // 帽子
                    Attach(PrimitiveType.Cube, mExtra, Frame.Head, new Vector3(0, 0.07f * hs, -0.18f * hs), new Vector3(-10, 0, 0), new Vector3(0.16f, 0.02f, 0.12f) * hs); // 帽簷 (反戴)
                    Attach(PrimitiveType.Sphere, mAccent, Frame.Body, new Vector3(0, 0.0f, 0.16f), Vector3.zero, new Vector3(0.12f, 0.12f, 0.03f));                 // 胸前圖案
                    Attach(PrimitiveType.Capsule, mExtra, Frame.Body, new Vector3(0, 0.02f, -0.17f), Vector3.zero, new Vector3(0.18f, 0.12f, 0.1f));             // 小書包
                    break;
            }
        }

        static void DestroyObj(Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void AddCap(Jt a, Jt b, float r, Material m)
        {
            var go = MatLib.Prim(PrimitiveType.Capsule, body, m, a + "-" + b);
            parts.Add(new Part { t = go.transform, a = (int)a, b = (int)b, r = r * bodyScale });
        }

        void AddSph(Jt a, float r, Material m)
        {
            var go = MatLib.Prim(PrimitiveType.Sphere, body, m, a.ToString());
            parts.Add(new Part { t = go.transform, a = (int)a, b = (int)a, r = r * bodyScale, sphere = true });
        }

        void Attach(PrimitiveType t, Material m, Frame f, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            var go = MatLib.Prim(t, body, m, "Acc");
            accs.Add(new Acc { t = go.transform, frame = f, pos = pos, euler = euler, scale = scale });
        }

        static void PlaceCapsule(Transform t, Vector3 a, Vector3 b, float r)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            t.position = (a + b) * 0.5f;
            t.rotation = len > 1e-4f ? Quaternion.FromToRotation(Vector3.up, d / len) : Quaternion.identity;
            t.localScale = new Vector3(r * 2f, (len + r * 2f) * 0.5f, r * 2f);
        }

        public void Sync(float dt)
        {
            if (sim == null || body == null) return;
            ref var s = ref sim.F[idx];
            if (s.charId != charId) SetCharacter(s.charId, variant);
            time += dt;
            var sk = sim.Skel[idx];
            var J = sk.J;
            Vector3 fwd = s.facing.sqrMagnitude > 1e-4f ? s.facing : Vector3.forward;
            Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(sk.tiltDeg, 0, 0);
            foreach (var p in parts)
            {
                if (p.sphere)
                {
                    p.t.position = J[p.a];
                    p.t.rotation = rot;
                    p.t.localScale = Vector3.one * p.r * 2f;
                }
                else PlaceCapsule(p.t, J[p.a], J[p.b], p.r);
            }

            // 參考座標系
            Vector3 head = J[(int)Jt.Head], chest = J[(int)Jt.Chest], pel = J[(int)Jt.Pelvis];
            Vector3 bodyUp = (chest - pel).normalized;
            Vector3 headUp = (head - chest).normalized;
            Vector3 f = rot * Vector3.forward;
            Quaternion headRot = Quaternion.LookRotation(Vector3.ProjectOnPlane(f, headUp).normalized, headUp);
            Quaternion bodyRot = Quaternion.LookRotation(Vector3.ProjectOnPlane(f, bodyUp).normalized, bodyUp);
            float sc = sk.scale;
            foreach (var a in accs)
            {
                Quaternion q = a.frame == Frame.Head ? headRot : bodyRot;
                Vector3 o = a.frame == Frame.Head ? head : a.frame == Frame.Body ? chest : pel;
                a.t.position = o + q * (a.pos * sc);
                a.t.rotation = q * Quaternion.Euler(a.euler);
                a.t.localScale = a.scale * sc;
            }

            // 道具掛載點 (Weapon_Socket_R / L)：+Z 沿前臂方向
            PlaceSocket(socketR, J[(int)Jt.ElR], J[(int)Jt.HaR], bodyUp);
            PlaceSocket(socketL, J[(int)Jt.ElL], J[(int)Jt.HaL], bodyUp);
            SyncHeldItems(ref s);

            // 受擊閃白 / 爆氣發光 / 霸體金光
            odPulse += dt * 8f;
            Color em = Color.black;
            if (s.odFrames > 0) em = pal.accent * (1.2f * (0.6f + 0.4f * Mathf.Sin(odPulse)));
            bool armorNow = s.IsAttacking && s.state != FState.AttackRecovery && s.Def.HasArmor(s.moveId);
            if (armorNow) em = new Color(0.9f, 0.6f, 0.1f) * (0.8f + 0.4f * Mathf.Sin(odPulse * 2f));
            if (s.armorFlash > 0) em = new Color(2.5f, 1.8f, 0.4f);
            if (s.flash > 0) em = new Color(2.2f, 2.2f, 2.2f);
            mTop.SetColor(MatLib.Emission, em * 0.8f);
            mBottom.SetColor(MatLib.Emission, em * 0.5f);
            mAccent.SetColor(MatLib.Emission, s.flash > 0 ? em : pal.accent * (s.odFrames > 0 ? 2.0f : 0.3f));

            SyncStatus(ref s, head, sc);

            // 側移 / 衝刺殘影
            bool trail = s.state == FState.Sidestep || s.state == FState.Dash || s.state == FState.Backstep ||
                         (s.IsAttacking && (s.moveId == MoveId.Super || s.moveId == MoveId.Slide || s.moveId == MoveId.DragonTail || s.moveId == MoveId.HairWhip) && s.state != FState.AttackRecovery);
            if (trail && ++ghostTick % 3 == 0) SpawnGhost(s.state == FState.Sidestep ? new Color(0.4f, 0.8f, 1f, 0.45f) : new Color(pal.accent.r, pal.accent.g, pal.accent.b, 0.4f));
            UpdateGhosts(dt);
        }

        static void PlaceSocket(Transform sock, Vector3 elbow, Vector3 hand, Vector3 up)
        {
            Vector3 d = hand - elbow;
            sock.position = hand;
            if (d.sqrMagnitude > 1e-6f) sock.rotation = Quaternion.LookRotation(d.normalized, up);
        }

        void SyncHeldItems(ref FighterState s)
        {
            if (s.weapon != shownWeapon)
            {
                if (weaponModel != null) DestroyObj(weaponModel);
                weaponModel = null;
                shownWeapon = s.weapon;
                if (s.weapon != ItemType.None) weaponModel = PropModels.CreateItem(s.weapon, socketR);
            }
        }

        void SyncStatus(ref FighterState s, Vector3 head, float sc)
        {
            Vector3 top = head + Vector3.up * (0.32f * sc);
            bool dizzy = s.state == FState.Dizzy || s.state == FState.Hop;
            for (int i = 0; i < stars.Count; i++)
            {
                stars[i].gameObject.SetActive(dizzy);
                if (!dizzy) continue;
                float a = time * 5f + i * Mathf.PI * 0.5f;
                stars[i].position = top + new Vector3(Mathf.Cos(a) * 0.22f, Mathf.Sin(a * 2f) * 0.03f, Mathf.Sin(a) * 0.22f);
            }
            bool rev = s.reverseFrames > 0, nog = s.noGuardFrames > 0;
            debuffIcon.gameObject.SetActive(rev || nog);
            if (rev || nog)
            {
                Color c = rev ? new Color(0.7f, 0.3f, 1f) : new Color(1f, 0.25f, 0.2f);
                debuffMat.SetColor(MatLib.BaseColor, c);
                debuffMat.SetColor(MatLib.Emission, c * 2f);
                debuffIcon.position = top + Vector3.up * 0.15f;
                debuffIcon.rotation = Quaternion.Euler(45f, time * 180f, 45f);
            }
        }

        void SpawnGhost(Color c)
        {
            Ghost g = null;
            foreach (var x in ghosts) if (x.life <= 0f) { g = x; break; }
            if (g == null)
            {
                if (ghosts.Count >= 10) return;
                g = new Ghost();
                g.root = new GameObject("Ghost").transform;
                g.root.SetParent(transform.parent, false);
                g.mat = MatLib.UnlitTransparent(c);
                g.parts = new Transform[parts.Count];
                for (int i = 0; i < parts.Count; i++)
                {
                    var src = parts[i].t;
                    var go = new GameObject("g");
                    go.transform.SetParent(g.root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = src.GetComponent<MeshFilter>().sharedMesh;
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = g.mat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    g.parts[i] = go.transform;
                }
                ghosts.Add(g);
            }
            g.root.gameObject.SetActive(true);
            g.life = 0.28f;
            g.mat.SetColor(MatLib.BaseColor, c);
            for (int i = 0; i < parts.Count; i++)
            {
                var src = parts[i].t;
                g.parts[i].SetPositionAndRotation(src.position, src.rotation);
                g.parts[i].localScale = src.localScale;
            }
        }

        void UpdateGhosts(float dt)
        {
            foreach (var g in ghosts)
            {
                if (g.life <= 0f) continue;
                g.life -= dt;
                if (g.life <= 0f) { g.root.gameObject.SetActive(false); continue; }
                Color c = g.mat.GetColor(MatLib.BaseColor);
                c.a = Mathf.Clamp01(g.life / 0.28f) * 0.45f;
                g.mat.SetColor(MatLib.BaseColor, c);
            }
        }
    }
}
