using UnityEngine;

namespace ApexStrike
{
    /// <summary>膠囊體 (a==b 時即為球體)。所有 Hitbox / Hurtbox 皆用此幾何，不使用物理引擎 Collider。</summary>
    [System.Serializable]
    public struct Capsule
    {
        public Vector3 a, b;
        public float r;
        public Capsule(Vector3 a, Vector3 b, float r) { this.a = a; this.b = b; this.r = r; }
    }

    public static class Geo
    {
        /// <summary>兩線段最近點 (Ericson, Real-Time Collision Detection 5.1.9)。回傳距離平方。</summary>
        public static float SegSegDistSq(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 c1, out Vector3 c2)
        {
            const float eps = 1e-7f;
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= eps && e <= eps)
            {
                c1 = p1; c2 = p2;
                return (c1 - c2).sqrMagnitude;
            }
            if (a <= eps)
            {
                s = 0f; t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= eps)
                {
                    t = 0f; s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom != 0f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            c1 = p1 + d1 * s;
            c2 = p2 + d2 * t;
            return (c1 - c2).sqrMagnitude;
        }

        public static bool Overlap(in Capsule x, in Capsule y, out Vector3 contact)
        {
            float d2 = SegSegDistSq(x.a, x.b, y.a, y.b, out var c1, out var c2);
            float rr = x.r + y.r;
            if (d2 <= rr * rr)
            {
                float d = Mathf.Sqrt(d2);
                contact = d > 1e-5f ? Vector3.Lerp(c1, c2, x.r / Mathf.Max(rr, 1e-5f)) : c1;
                return true;
            }
            contact = default;
            return false;
        }

        public static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        public static float FlatDist(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x, dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        public static Vector3 Right(Vector3 facing) => Vector3.Cross(Vector3.up, facing);

        /// <summary>繞 Y 軸旋轉 (與 Quaternion.AngleAxis(deg, up) 相同，但為純 C# 實作)。</summary>
        public static Vector3 RotateY(Vector3 v, float deg)
        {
            float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return new Vector3(v.x * c + v.z * s, v.y, -v.x * s + v.z * c);
        }

        /// <summary>角色區域座標 → 世界座標 (x=右, y=上, z=前)。</summary>
        public static Vector3 LocalToWorld(Vector3 root, Vector3 facing, Vector3 local)
        {
            return root + Right(facing) * local.x + Vector3.up * local.y + facing * local.z;
        }
    }
}
