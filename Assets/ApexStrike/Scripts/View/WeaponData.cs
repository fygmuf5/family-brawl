using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 武器資料元件 (掛在每個道具的父物件上)：定義武器類型、基礎傷害、擊退力、Hitbox 尺寸與是否受天氣加成。
    /// 數值直接取自模擬層的 Items / MoveList (唯一資料來源)，這裡只是讓 Inspector 與掃描模型替換時看得到。
    /// </summary>
    public class WeaponData : MonoBehaviour
    {
        public ItemType type;
        public string displayName;
        public int baseDamage;
        public float knockback;
        public float hitboxRadius;
        public float hitboxLength;
        public int durability;
        public float throwSpeed;
        public bool lightWeapon;            // 輕型武器：雨天擊退 +20%
        public bool weatherBoosted = true;  // 投擲時受強風加速 / 偏移
        [TextArea] public string weatherNote;

        public static WeaponData Attach(GameObject go, ItemType t)
        {
            var w = go.GetComponent<WeaponData>();
            if (w == null) w = go.AddComponent<WeaponData>();
            var def = Items.Get(t);
            var m = MoveList.Get(def.attack);
            w.type = t;
            w.displayName = def.name;
            w.baseDamage = m.damage;
            w.knockback = m.hitPush;
            w.hitboxRadius = m.radius;
            w.hitboxLength = (m.hitB - m.hitA).magnitude;
            w.durability = def.durability;
            w.throwSpeed = m.projSpeed;
            w.lightWeapon = BattleSim.IsLightWeaponMove(def.attack);
            w.weatherBoosted = true;
            w.weatherNote = (w.lightWeapon ? "雨天：擊退 +20%。" : "") + "強風：丟出去速度 +30%，但會被風吹偏。";
            return w;
        }
    }
}
