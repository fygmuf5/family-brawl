using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>打擊感特效：命中火花、防禦衝擊波、精準防禦閃光、爆氣光環、飛行道具、塵土。全部物件池化。</summary>
    public class EffectsManager : MonoBehaviour
    {
        class Fx
        {
            public Transform t; public MeshRenderer r; public Material mat; public Mesh mesh;
            public Vector3 vel; public float life, maxLife;
            public Vector3 s0, s1; public Color c0, c1;
            public float gravity, drag;
            public bool stretch;
        }

        readonly List<Fx> pool = new List<Fx>(256);
        BattleSim sim;
        Transform[] projViews = new Transform[BattleSim.MaxProj];
        Material[] projMats = new Material[BattleSim.MaxProj];
        float odTimer;

        public void Bind(BattleSim s) { sim = s; }

        Fx Get(PrimitiveType type)
        {
            Mesh mesh = MatLib.GetMesh(type);
            foreach (var f in pool)
                if (f.life <= 0f && f.mesh == mesh) { f.t.gameObject.SetActive(true); return f; }
            var go = new GameObject("fx");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var fx = new Fx { t = go.transform, r = r, mesh = mesh, mat = MatLib.UnlitTransparent(Color.white) };
            r.sharedMaterial = fx.mat;
            pool.Add(fx);
            return fx;
        }

        void Spawn(PrimitiveType type, Vector3 pos, Quaternion rot, Vector3 vel, float life, Vector3 s0, Vector3 s1, Color c0, Color c1, float gravity = 0, float drag = 0, bool stretch = false)
        {
            var f = Get(type);
            f.t.SetPositionAndRotation(pos, rot);
            f.vel = vel; f.life = f.maxLife = life;
            f.s0 = s0; f.s1 = s1; f.c0 = c0; f.c1 = c1; f.gravity = gravity; f.drag = drag; f.stretch = stretch;
            f.t.localScale = s0;
            f.mat.SetColor(MatLib.BaseColor, c0);
        }

        // ------------------------------------------------------------ 公開特效
        public void HitSpark(Vector3 p, Vector3 dir, int strength, bool counter)
        {
            Color core = counter ? new Color(3f, 0.6f, 0.3f, 1f) : new Color(3f, 2.2f, 0.8f, 1f);
            Color end = counter ? new Color(1.5f, 0.1f, 0.05f, 0f) : new Color(1.5f, 0.6f, 0.1f, 0f);
            float sz = 0.25f + strength * 0.05f;
            Spawn(PrimitiveType.Sphere, p, Quaternion.identity, Vector3.zero, 0.09f, Vector3.one * sz * 0.3f, Vector3.one * sz * 1.1f, new Color(core.r, core.g, core.b, 0.7f), end);
            int n = 6 + strength;
            for (int i = 0; i < n; i++)
            {
                Vector3 v = (Random.onUnitSphere + dir * 0.9f).normalized * Random.Range(3f, 7f + strength * 0.6f);
                Spawn(PrimitiveType.Cube, p, Quaternion.LookRotation(v), v, Random.Range(0.12f, 0.25f),
                    new Vector3(0.03f, 0.03f, 0.22f), new Vector3(0.005f, 0.005f, 0.05f), core, end, 6f, 4f, true);
            }
            if (strength >= 7) Ring(p, dir, new Color(2.5f, 1.5f, 0.5f, 0.8f), 0.2f, 1.6f, 0.2f);
        }

        public void BlockSpark(Vector3 p, Vector3 dir, bool just)
        {
            if (just)
            {
                Spawn(PrimitiveType.Sphere, p, Quaternion.identity, Vector3.zero, 0.25f, Vector3.one * 0.3f, Vector3.one * 1.4f, new Color(3f, 3f, 3f, 0.9f), new Color(1f, 1f, 2f, 0f));
                Ring(p, dir, new Color(2.5f, 2.5f, 3f, 0.9f), 0.2f, 2.2f, 0.3f);
                for (int i = 0; i < 12; i++)
                {
                    Vector3 v = Random.onUnitSphere * Random.Range(2f, 5f);
                    Spawn(PrimitiveType.Cube, p, Quaternion.LookRotation(v), v, 0.35f, new Vector3(0.04f, 0.04f, 0.15f), Vector3.one * 0.01f, new Color(2f, 2f, 3f, 1f), new Color(1f, 1f, 2f, 0f), 0, 3f, true);
                }
                return;
            }
            Ring(p, dir, new Color(0.4f, 1.2f, 3f, 0.75f), 0.15f, 1.1f, 0.18f);
            for (int i = 0; i < 6; i++)
            {
                Vector3 v = (Random.onUnitSphere * 0.7f + dir).normalized * Random.Range(2f, 4f);
                Spawn(PrimitiveType.Cube, p, Quaternion.LookRotation(v), v, 0.15f, new Vector3(0.025f, 0.025f, 0.12f), Vector3.one * 0.01f, new Color(0.5f, 1.5f, 3f, 1f), new Color(0.2f, 0.5f, 1f, 0f), 0, 3f, true);
            }
        }

        public void Ring(Vector3 p, Vector3 normal, Color c, float r0, float r1, float life)
        {
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, normal.sqrMagnitude > 0.01f ? normal.normalized : Vector3.up);
            Color c1 = c; c1.a = 0f;
            Spawn(PrimitiveType.Cylinder, p, rot, Vector3.zero, life, new Vector3(r0, 0.01f, r0), new Vector3(r1, 0.002f, r1), c, c1);
        }

        public void Dust(Vector3 p, float amount)
        {
            int n = Mathf.RoundToInt(6 * amount);
            for (int i = 0; i < n; i++)
            {
                Vector3 v = new Vector3(Random.Range(-1f, 1f), Random.Range(0.2f, 0.8f), Random.Range(-1f, 1f)) * 1.5f * amount;
                Spawn(PrimitiveType.Sphere, p + Vector3.up * 0.05f, Quaternion.identity, v, Random.Range(0.3f, 0.5f),
                    Vector3.one * 0.12f, Vector3.one * 0.45f, new Color(0.6f, 0.58f, 0.55f, 0.5f), new Color(0.5f, 0.5f, 0.5f, 0f), -0.5f, 2.5f);
            }
            Ring(p + Vector3.up * 0.02f, Vector3.up, new Color(0.7f, 0.7f, 0.7f, 0.4f), 0.2f, 1.2f * amount, 0.3f);
        }

        public void Burst(Vector3 p, Color c)
        {
            Ring(p, Vector3.up, c, 0.3f, 5.5f, 0.45f);
            Ring(p + Vector3.up * 0.6f, Vector3.up, c, 0.3f, 4f, 0.35f);
            Spawn(PrimitiveType.Sphere, p, Quaternion.identity, Vector3.zero, 0.35f, Vector3.one * 0.5f, Vector3.one * 4.5f, c, new Color(c.r, c.g, c.b, 0f));
        }

        public void WallImpact(Vector3 p, Vector3 normal)
        {
            Ring(p, normal, new Color(2f, 1.8f, 1.5f, 0.8f), 0.2f, 1.8f, 0.3f);
            for (int i = 0; i < 14; i++)
            {
                Vector3 v = (Random.onUnitSphere + normal * -0.5f) * Random.Range(1f, 4f);
                Spawn(PrimitiveType.Cube, p, Random.rotation, v, Random.Range(0.4f, 0.7f), Vector3.one * 0.08f, Vector3.one * 0.02f, new Color(0.6f, 0.6f, 0.65f, 1f), new Color(0.4f, 0.4f, 0.4f, 0f), 9f, 0.5f);
            }
        }

        // ------------------------------------------------------------ 每幀更新
        public void Tick(float dt)
        {
            foreach (var f in pool)
            {
                if (f.life <= 0f) continue;
                f.life -= dt;
                if (f.life <= 0f) { f.t.gameObject.SetActive(false); continue; }
                float u = 1f - f.life / f.maxLife;
                f.vel.y -= f.gravity * dt;
                f.vel *= Mathf.Max(0f, 1f - f.drag * dt);
                f.t.position += f.vel * dt;
                if (f.stretch && f.vel.sqrMagnitude > 0.01f) f.t.rotation = Quaternion.LookRotation(f.vel);
                f.t.localScale = Vector3.Lerp(f.s0, f.s1, u);
                f.mat.SetColor(MatLib.BaseColor, Color.Lerp(f.c0, f.c1, u));
            }
            if (sim == null) return;
            SyncProjectiles(dt);
            SyncFloor();

            // 爆氣光環粒子
            odTimer += dt;
            if (odTimer > 0.05f)
            {
                odTimer = 0f;
                for (int i = 0; i < 2; i++)
                {
                    if (sim.F[i].odFrames <= 0) continue;
                    Vector3 c = sim.Skel[i].Center;
                    Color col = i == 0 ? new Color(0.4f, 1.4f, 3f, 0.8f) : new Color(3f, 1.2f, 0.3f, 0.8f);
                    Vector3 off = new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-0.9f, 0.4f), Random.Range(-0.35f, 0.35f));
                    Spawn(PrimitiveType.Cube, c + off, Random.rotation, Vector3.up * Random.Range(1.2f, 2.2f), 0.5f,
                        Vector3.one * 0.06f, Vector3.one * 0.01f, col, new Color(col.r, col.g, col.b, 0f));
                }
            }
        }

        // ------------------------------------------------------------ 飛行道具 / 地上道具 / 樂高
        readonly GameObject[] projItemModel = new GameObject[BattleSim.MaxProj];
        readonly ItemType[] projItemType = new ItemType[BattleSim.MaxProj];
        readonly GameObject[] floorModel = new GameObject[BattleSim.MaxItems];
        readonly ItemType[] floorType = new ItemType[BattleSim.MaxItems];
        readonly GameObject[] floorRing = new GameObject[BattleSim.MaxItems];
        readonly GameObject[] trapModel = new GameObject[BattleSim.MaxTraps];
        readonly bool[] trapShown = new bool[BattleSim.MaxTraps];
        Material ringMat, drinkRingMat;

        void SyncProjectiles(float dt)
        {
            for (int i = 0; i < BattleSim.MaxProj; i++)
            {
                var p = sim.Proj[i];
                if (projViews[i] == null)
                {
                    projMats[i] = MatLib.UnlitTransparent(Color.white);
                    var go = new GameObject("Proj" + i);
                    go.transform.SetParent(transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = MatLib.GetMesh(PrimitiveType.Sphere);
                    var r = go.AddComponent<MeshRenderer>();
                    r.sharedMaterial = projMats[i];
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    projViews[i] = go.transform;
                }
                bool asItem = p.active && p.item != ItemType.None;
                // 道具類飛行物：顯示道具模型並旋轉
                if (asItem && (projItemModel[i] == null || projItemType[i] != p.item))
                {
                    if (projItemModel[i] != null) Destroy(projItemModel[i]);
                    projItemModel[i] = PropModels.CreateItem(p.item, transform);
                    projItemType[i] = p.item;
                }
                if (projItemModel[i] != null) projItemModel[i].SetActive(asItem);
                projViews[i].gameObject.SetActive(p.active);
                if (!p.active) continue;
                Color c = p.owner == 0 ? new Color(0.5f, 1.6f, 3.5f, 0.9f) : new Color(3.5f, 1.2f, 0.4f, 0.9f);
                if (p.od) c *= 1.4f;
                if (p.moveId == MoveId.RemotePause) c = new Color(3.2f, 0.25f, 0.2f, 0.9f);   // 遙控器紅外線
                if (asItem)
                {
                    var t = projItemModel[i].transform;
                    t.position = p.pos;
                    t.rotation = Quaternion.LookRotation(p.dir) * Quaternion.Euler(Time.time * 900f, 0, 0) * Quaternion.Euler(0, 0, 90);
                    projMats[i].SetColor(MatLib.BaseColor, new Color(c.r, c.g, c.b, 0.25f));
                    projViews[i].position = p.pos;
                    projViews[i].localScale = Vector3.one * 0.45f;
                    if (Random.value < 0.5f)
                    {
                        Color c1 = c; c1.a = 0f;
                        Spawn(PrimitiveType.Sphere, p.pos, Quaternion.identity, -p.dir * 1.2f, 0.18f, Vector3.one * 0.15f, Vector3.one * 0.03f, new Color(1f, 1f, 1f, 0.5f), c1);
                    }
                    continue;
                }
                projMats[i].SetColor(MatLib.BaseColor, c);
                projViews[i].position = p.pos;
                projViews[i].localScale = Vector3.one * (0.5f + Mathf.Sin(Time.time * 40f) * 0.05f);
                if (Random.value < 0.8f)
                {
                    Color c1 = c; c1.a = 0f;
                    Spawn(PrimitiveType.Sphere, p.pos + Random.insideUnitSphere * 0.1f, Quaternion.identity, -p.dir * 1.5f + Random.insideUnitSphere, 0.25f,
                        Vector3.one * 0.28f, Vector3.one * 0.05f, c * 0.8f, c1);
                }
            }
        }

        void SyncFloor()
        {
            if (ringMat == null)
            {
                ringMat = MatLib.UnlitTransparent(new Color(1f, 0.9f, 0.4f, 0.35f));
                drinkRingMat = MatLib.UnlitTransparent(new Color(0.45f, 1f, 0.3f, 0.45f));
            }
            for (int k = 0; k < BattleSim.MaxItems; k++)
            {
                var it = sim.FloorItems[k];
                if (it.active && (floorModel[k] == null || floorType[k] != it.type))
                {
                    if (floorModel[k] != null) Destroy(floorModel[k]);
                    floorModel[k] = PropModels.CreateItem(it.type, transform);
                    floorType[k] = it.type;
                    if (floorRing[k] == null)
                    {
                        floorRing[k] = MatLib.Prim(PrimitiveType.Cylinder, transform, ringMat, "ItemRing");
                        floorRing[k].GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                }
                if (floorModel[k] != null) floorModel[k].SetActive(it.active);
                if (floorRing[k] != null) floorRing[k].SetActive(it.active);
                if (!it.active) continue;
                // 道具在地上：浮起、旋轉、底下有光圈；快消失時閃爍
                float bob = 0.25f + Mathf.Sin(Time.time * 3f + k) * 0.06f;
                var t = floorModel[k].transform;
                bool drink = it.type == ItemType.EnergyDrink;
                t.position = it.pos + Vector3.up * bob;
                t.rotation = Quaternion.Euler(drink ? 0f : -20f, Time.time * 90f + k * 40f, 0);   // 飲料罐直立旋轉
                bool blink = it.life > 0 && it.life < 150 && ((int)(Time.time * 8f) % 2 == 0);
                floorModel[k].SetActive(!blink);
                floorRing[k].GetComponent<MeshRenderer>().sharedMaterial = drink ? drinkRingMat : ringMat;
                floorRing[k].transform.position = it.pos + Vector3.up * 0.06f;   // 高於地毯，避免 Z-fighting 閃爍
                floorRing[k].transform.localScale = new Vector3(1.1f, 0.005f, 1.1f) * (drink ? 1.25f : 1f) * (1f + Mathf.Sin(Time.time * 4f) * 0.08f);
            }
            for (int k = 0; k < BattleSim.MaxTraps; k++)
            {
                var tr = sim.Traps[k];
                if (tr.active && !trapShown[k])
                {
                    if (trapModel[k] != null) Destroy(trapModel[k]);
                    trapModel[k] = PropModels.CreateLego(transform, k * 31 + (int)(tr.pos.x * 10));
                    trapModel[k].transform.position = tr.pos;
                }
                trapShown[k] = tr.active;
                if (trapModel[k] != null)
                {
                    trapModel[k].SetActive(tr.active && !(tr.life < 90 && ((int)(Time.time * 8f) % 2 == 0)));
                    if (tr.active) trapModel[k].transform.position = tr.pos;
                }
            }
        }

        // ------------------------------------------------------------ 家庭大亂鬥特效
        public void Debris(Vector3 p, Color c, int n = 16)
        {
            for (int i = 0; i < n; i++)
            {
                Vector3 v = new Vector3(Random.Range(-1f, 1f), Random.Range(0.6f, 1.6f), Random.Range(-1f, 1f)) * Random.Range(2f, 4.5f);
                Spawn(PrimitiveType.Cube, p, Random.rotation, v, Random.Range(0.5f, 0.9f), Vector3.one * Random.Range(0.06f, 0.16f), Vector3.one * 0.03f,
                    new Color(c.r, c.g, c.b, 1f), new Color(c.r * 0.6f, c.g * 0.6f, c.b * 0.6f, 0f), 12f, 0.3f);
            }
            Dust(new Vector3(p.x, 0, p.z), 1.3f);
        }

        public void SoundWave(Vector3 p, Vector3 dir, Color c)
        {
            for (int i = 0; i < 4; i++)
                Ring(p + dir * (0.3f + i * 0.35f), dir, new Color(c.r, c.g, c.b, 0.6f - i * 0.1f), 0.15f + i * 0.1f, 1.2f + i * 0.4f, 0.35f + i * 0.08f);
        }

        public void Tears(Vector3 head)
        {
            for (int i = 0; i < 18; i++)
            {
                Vector3 v = new Vector3(Random.Range(-1f, 1f), Random.Range(0.8f, 2f), Random.Range(-1f, 1f)) * 2.5f;
                Spawn(PrimitiveType.Sphere, head, Quaternion.identity, v, 0.6f, Vector3.one * 0.07f, Vector3.one * 0.03f,
                    new Color(0.5f, 0.8f, 1.6f, 0.9f), new Color(0.3f, 0.6f, 1f, 0f), 9f, 0.2f);
            }
            Ring(head, Vector3.up, new Color(0.6f, 0.85f, 1.5f, 0.7f), 0.3f, 5.5f, 0.5f);
        }

        public void Sparkle(Vector3 p, Color c)
        {
            for (int i = 0; i < 10; i++)
            {
                Vector3 v = Random.onUnitSphere * 2f + Vector3.up;
                Spawn(PrimitiveType.Cube, p, Random.rotation, v, 0.35f, Vector3.one * 0.06f, Vector3.one * 0.01f, c, new Color(c.r, c.g, c.b, 0f), 0f, 3f);
            }
        }
    }
}
