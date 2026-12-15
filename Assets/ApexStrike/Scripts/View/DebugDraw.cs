using System.Collections.Generic;
using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 判定框 Debug 視覺化 (F1 切換)：
    /// 紅 = Hitbox (僅 Active 幀)、綠 = Hurtbox、黃 = Throwbox / 樂高、藍 = Pushbox、灰 = 無敵中的 Hurtbox、橘 = 可破壞家具、白 = 道具拾取範圍。
    /// 以 Line 拓撲 Mesh 繪製，永遠顯示在最上層。
    /// </summary>
    public class DebugDraw : MonoBehaviour
    {
        public bool show;
        BattleSim sim;
        Mesh mesh;
        MeshRenderer mr;
        readonly List<Vector3> v = new List<Vector3>(4096);
        readonly List<Color> c = new List<Color>(4096);
        readonly List<int> idx = new List<int>(8192);
        const int Seg = 16;

        static readonly Color Green = new Color(0.2f, 1f, 0.3f, 0.9f);
        static readonly Color Red = new Color(1f, 0.15f, 0.1f, 1f);
        static readonly Color Yellow = new Color(1f, 0.9f, 0.1f, 1f);
        static readonly Color Blue = new Color(0.3f, 0.6f, 1f, 0.8f);
        static readonly Color Grey = new Color(0.7f, 0.7f, 0.7f, 0.5f);

        public void Bind(BattleSim s)
        {
            sim = s;
            if (mesh == null)
            {
                mesh = new Mesh { name = "DebugLines" };
                mesh.MarkDynamic();
                gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                mr = gameObject.AddComponent<MeshRenderer>();
                mr.sharedMaterial = MatLib.DebugLines();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        public void Tick()
        {
            if (mr == null) return;
            mr.enabled = show && sim != null;
            if (!mr.enabled) return;
            v.Clear(); c.Clear(); idx.Clear();
            for (int i = 0; i < 2; i++)
            {
                bool inv = sim.IsInvulnerable(i);
                foreach (var h in sim.Skel[i].Hurt) Capsule(h, inv ? Grey : Green);
                ref var s = ref sim.F[i];
                // Pushbox
                Circle(new Vector3(s.pos.x, 0.02f, s.pos.z), Vector3.up, FC.PushRadius, Blue);
                Circle(new Vector3(s.pos.x, 1.6f + s.pos.y, s.pos.z), Vector3.up, FC.PushRadius, Blue);
                // Hitbox / Throwbox
                if (s.state == FState.AttackActive)
                {
                    var m = s.Move;
                    if (m.isThrow)
                    {
                        Vector3 p = new Vector3(s.pos.x, 0.03f, s.pos.z);
                        Circle(p, Vector3.up, m.throwRange, Yellow);
                        Line(p, p + s.facing * m.throwRange, Yellow);
                        Line(p + Vector3.up * 1.2f, p + Vector3.up * 1.2f + s.facing * m.throwRange, Yellow);
                    }
                    else if (m.HasHitbox) Capsule(sim.HitboxWorld(i), Red);
                }
            }
            var hm = MoveList.Get(MoveId.Hadoken);
            foreach (var p in sim.Proj)
                if (p.active) Capsule(new Capsule(p.pos, p.pos, hm.projRadius), Red);

            // 樂高陷阱 (黃) / 可破壞家具 (橘) / 地上道具拾取範圍 (白)
            foreach (var tr in sim.Traps)
                if (tr.active) Circle(tr.pos + Vector3.up * 0.03f, Vector3.up, tr.radius, Yellow);
            var props = sim.StageData.props;
            for (int k = 0; k < props.Length && k < sim.PropBroken.Length; k++)
                if (!sim.PropBroken[k]) Circle(props[k].Pos + Vector3.up * 0.05f, Vector3.up, props[k].radius + 0.3f, new Color(1f, 0.55f, 0.1f, 0.9f));
            foreach (var it in sim.FloorItems)
                if (it.active) Circle(it.pos + Vector3.up * 0.04f, Vector3.up, 0.75f, new Color(1f, 1f, 1f, 0.6f));

            mesh.Clear();
            mesh.SetVertices(v);
            mesh.SetColors(c);
            mesh.SetIndices(idx, MeshTopology.Lines, 0, false);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 100f);
        }

        void Line(Vector3 a, Vector3 b, Color col)
        {
            idx.Add(v.Count); v.Add(a); c.Add(col);
            idx.Add(v.Count); v.Add(b); c.Add(col);
        }

        void Circle(Vector3 center, Vector3 normal, float r, Color col)
        {
            Vector3 t1 = Vector3.Cross(normal, Mathf.Abs(normal.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 t2 = Vector3.Cross(normal, t1);
            Vector3 prev = center + t1 * r;
            for (int i = 1; i <= Seg; i++)
            {
                float a = i / (float)Seg * Mathf.PI * 2f;
                Vector3 p = center + (t1 * Mathf.Cos(a) + t2 * Mathf.Sin(a)) * r;
                Line(prev, p, col);
                prev = p;
            }
        }

        void Capsule(in Capsule k, Color col)
        {
            Vector3 d = k.b - k.a;
            float len = d.magnitude;
            Vector3 ax = len > 1e-4f ? d / len : Vector3.up;
            Vector3 t1 = Vector3.Cross(ax, Mathf.Abs(ax.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 t2 = Vector3.Cross(ax, t1);
            float r = k.r * 1.04f;
            Circle(k.a, ax, r, col);
            Circle(k.a, t1, r, col);
            Circle(k.a, t2, r, col);
            if (len > 1e-4f)
            {
                Circle(k.b, ax, r, col);
                Circle(k.b, t1, r, col);
                Circle(k.b, t2, r, col);
                Line(k.a + t1 * r, k.b + t1 * r, col);
                Line(k.a - t1 * r, k.b - t1 * r, col);
                Line(k.a + t2 * r, k.b + t2 * r, col);
                Line(k.a - t2 * r, k.b - t2 * r, col);
            }
        }

        void OnDrawGizmos()
        {
            if (sim == null) return;
            for (int i = 0; i < 2; i++)
            {
                Gizmos.color = Color.green;
                foreach (var h in sim.Skel[i].Hurt) { Gizmos.DrawWireSphere(h.a, h.r); Gizmos.DrawWireSphere(h.b, h.r); Gizmos.DrawLine(h.a, h.b); }
                if (sim.F[i].state == FState.AttackActive && sim.F[i].Move.HasHitbox)
                {
                    var hb = sim.HitboxWorld(i);
                    Gizmos.color = Color.red;
                    Gizmos.DrawWireSphere(hb.a, hb.r); Gizmos.DrawWireSphere(hb.b, hb.r); Gizmos.DrawLine(hb.a, hb.b);
                }
            }
        }
    }
}
