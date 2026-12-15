using UnityEngine;

namespace ApexStrike
{
    // =====================================================================================
    //  家庭大亂鬥 (FAMILY BRAWL) 內容資料：角色、居家道具、場景
    //  這裡只放「模擬用」的純資料 (確定性)；外觀/顏色放在 View 層 (CharacterModels)。
    // =====================================================================================

    public enum CharId : byte { Mom, Dad, OlderSibling, YoungerSibling, OlderSister, YoungerSister, Count }

    public enum Motion : byte { QCF, QCB, DP }

    /// <summary>AI 使用必殺技的時機分類。</summary>
    public enum AiRole : byte { Projectile, Rush, Area, Counter, Debuff, Grab, Trap }

    public struct SpecialCmd
    {
        public Motion motion;
        public InputBits button;
        public MoveId move;
        public AiRole role;
        public bool comboEnder;     // AI 連段收尾用
        public SpecialCmd(Motion m, InputBits b, MoveId id, AiRole r, bool ender = false)
        { motion = m; button = b; move = id; role = r; comboEnder = ender; }

        public string Notation()
        {
            string mo = motion == Motion.QCF ? "↓↘→" : motion == Motion.QCB ? "↓↙←" : "→↓↘";
            string bt = button == InputBits.LP ? "輕拳" : button == InputBits.RP ? "重拳" : button == InputBits.LK ? "輕腳" : "重腳";
            return mo + "+" + bt;
        }
    }

    /// <summary>
    /// 角色差異化參數 (Base Character Class 的資料)。
    /// height：Hurtbox/身高縮放；width：Pushbox/體寬；reach：攻擊距離 (Hitbox Z 軸) 縮放。
    /// </summary>
    public class CharacterDef
    {
        public CharId id;
        public string name, role;
        public string[] traits;
        public float height = 1f, width = 1f, reach = 1f;
        public int maxHp = FC.MaxHP;          // 全員血量相同 (平衡規則)
        public int damagePct = 100;
        public float walkMul = 1f, dashMul = 1f, sideMul = 1f;
        public float throwBonus;
        public bool barefoot;
        public MoveId[] armorMoves = System.Array.Empty<MoveId>();
        public SpecialCmd[] specials = System.Array.Empty<SpecialCmd>();
        // 簡易能力值 (選角畫面顯示用，1~5)
        public int statPower, statSpeed, statReach, statDefense;

        public float PushRadius => FC.PushRadius * width;
        /// <summary>矮個子 (弟弟、妹妹)：輕拳等「打不到矮個子」的招式會直接揮空。</summary>
        public bool IsSmall => height < 0.85f;

        public bool HasArmor(MoveId m)
        {
            foreach (var a in armorMoves) if (a == m) return true;
            return false;
        }
    }

    public static class Roster
    {
        public static readonly CharacterDef[] All = Build();
        public static CharacterDef Get(CharId id) => All[Mathf.Clamp((int)id, 0, All.Length - 1)];
        public static int Count => All.Length;

        static CharacterDef[] Build()
        {
            var r = new CharacterDef[(int)CharId.Count];
            r[(int)CharId.Mom] = new CharacterDef
            {
                id = CharId.Mom, name = "媽媽", role = "控場．中距離壓制",
                traits = new[] { "拖鞋飛鏢：高速飛行道具", "河東獅吼：範圍聲波，命中暈眩、被防也大量削血破防", "擰耳朵：衝上前擰耳朵，擊倒對手" },
                height = 1f, width = 1f, reach = 1f, maxHp = FC.MaxHP, damagePct = 110, walkMul = 1.05f,
                specials = new[]
                {
                    new SpecialCmd(Motion.QCF, InputBits.RP, MoveId.Hadoken, AiRole.Projectile),
                    new SpecialCmd(Motion.QCB, InputBits.RP, MoveId.Roar, AiRole.Area, true),
                    new SpecialCmd(Motion.QCF, InputBits.LP, MoveId.EarPull, AiRole.Rush, true),
                },
                statPower = 4, statSpeed = 3, statReach = 4, statDefense = 3,
            };
            r[(int)CharId.Dad] = new CharacterDef
            {
                id = CharId.Dad, name = "爸爸", role = "力量．霸體防禦",
                traits = new[] { "重攻擊帶「超級霸體」：輕攻擊打不斷", "老爸的威嚴：反擊架式，被打就賞巴掌擊飛", "體型大、移動慢、比較容易被打中" },
                height = 1.12f, width = 1.22f, reach = 1.06f, maxHp = FC.MaxHP, damagePct = 99,
                walkMul = 0.8f, dashMul = 0.85f, sideMul = 0.85f,
                armorMoves = new[] { MoveId.HighKick, MoveId.FRk, MoveId.DragonTail, MoveId.WChair },
                specials = new[]
                {
                    new SpecialCmd(Motion.QCB, InputBits.RK, MoveId.DragonTail, AiRole.Rush, true),
                    new SpecialCmd(Motion.QCB, InputBits.LP, MoveId.ParryStance, AiRole.Counter),
                },
                statPower = 5, statSpeed = 1, statReach = 3, statDefense = 5,
            };
            r[(int)CharId.OlderSibling] = new CharacterDef
            {
                id = CharId.OlderSibling, name = "哥哥", role = "敏捷．投技壓制",
                traits = new[] { "手腳長：攻擊距離 +14%", "投技範圍大，另有無法拆解的指令投", "我要告狀！：讓對手方向反轉或無法防禦" },
                height = 0.97f, width = 0.92f, reach = 1.14f, maxHp = FC.MaxHP, damagePct = 108,
                walkMul = 1.08f, dashMul = 1.1f, sideMul = 1.05f, throwBonus = 0.35f,
                specials = new[]
                {
                    new SpecialCmd(Motion.QCF, InputBits.LP, MoveId.CommandGrab, AiRole.Grab),
                    new SpecialCmd(Motion.QCB, InputBits.LP, MoveId.Tattle, AiRole.Debuff),
                    new SpecialCmd(Motion.QCF, InputBits.LK, MoveId.Slide, AiRole.Rush, true),
                },
                statPower = 4, statSpeed = 4, statReach = 5, statDefense = 2,
            };
            r[(int)CharId.YoungerSibling] = new CharacterDef
            {
                id = CharId.YoungerSibling, name = "弟弟", role = "高速．混亂閃避",
                traits = new[] { "個子矮：大人的輕拳 (刺拳) 完全打不到，跳起來才會被打到", "移動與側移超快，專攻下段", "假哭大法：架式中被打會大哭震暈對手", "撒樂高：在地上放陷阱" },
                height = 0.76f, width = 0.8f, reach = 0.9f, maxHp = FC.MaxHP, damagePct = 104,
                walkMul = 1.3f, dashMul = 1.3f, sideMul = 1.55f, barefoot = true,
                specials = new[]
                {
                    new SpecialCmd(Motion.QCF, InputBits.LK, MoveId.Slide, AiRole.Rush, true),
                    new SpecialCmd(Motion.QCB, InputBits.LK, MoveId.FakeCry, AiRole.Counter),
                    new SpecialCmd(Motion.QCF, InputBits.RK, MoveId.LegoToss, AiRole.Trap),
                },
                statPower = 2, statSpeed = 5, statReach = 1, statDefense = 2,
            };
            r[(int)CharId.OlderSister] = new CharacterDef
            {
                id = CharId.OlderSister, name = "姊姊", role = "時尚．快攻連段",
                traits = new[] { "自拍閃光：近距離閃光，命中讓對手暈眩", "甩髮旋風：會追蹤側移的旋轉突進", "我要告狀！：讓對手方向反轉或無法防禦" },
                height = 0.95f, width = 0.88f, reach = 1.04f, maxHp = FC.MaxHP, damagePct = 106,
                walkMul = 1.12f, dashMul = 1.15f, sideMul = 1.15f,
                specials = new[]
                {
                    new SpecialCmd(Motion.QCF, InputBits.RP, MoveId.SelfieFlash, AiRole.Area),
                    new SpecialCmd(Motion.QCB, InputBits.RK, MoveId.HairWhip, AiRole.Rush, true),
                    new SpecialCmd(Motion.QCB, InputBits.LP, MoveId.Tattle, AiRole.Debuff),
                },
                statPower = 3, statSpeed = 4, statReach = 3, statDefense = 2,
            };
            r[(int)CharId.YoungerSister] = new CharacterDef
            {
                id = CharId.YoungerSister, name = "妹妹", role = "遠距離．騷擾",
                traits = new[] { "個子矮：大人的輕拳 (刺拳) 完全打不到，跳起來才會被打到", "丟娃娃：慢速大顆飛行道具，適合壓制", "假哭大法：架式中被打會大哭震暈對手" },
                height = 0.74f, width = 0.78f, reach = 0.88f, maxHp = FC.MaxHP, damagePct = 98,
                walkMul = 1.15f, dashMul = 1.2f, sideMul = 1.45f, barefoot = true,
                specials = new[]
                {
                    new SpecialCmd(Motion.QCF, InputBits.RP, MoveId.DollToss, AiRole.Projectile),
                    new SpecialCmd(Motion.QCB, InputBits.LK, MoveId.FakeCry, AiRole.Counter),
                    new SpecialCmd(Motion.QCF, InputBits.LK, MoveId.Slide, AiRole.Rush, true),
                },
                statPower = 2, statSpeed = 4, statReach = 4, statDefense = 2,
            };
            return r;
        }
    }

    // ------------------------------------------------------------------ 道具
    public enum ItemType : byte { None, Slipper, Broom, Pillow, Chair, Pan, Remote, EnergyDrink, Count }

    public class ItemDef
    {
        public ItemType type;
        public string name;
        public MoveId attack;       // 持有時輕拳/重拳使用的招式；投擲時也用它的資料計算傷害
        public int durability;      // 命中/被防扣 1，歸零損壞
        public bool consumable;     // 一次性補給品 (不是武器)：碰到就立刻生效並消失，手上有武器也能撿
        public int meterGain;       // 補給品回復的能量
        public string desc;
    }

    public static class Items
    {
        public static readonly ItemDef[] All =
        {
            new ItemDef { type = ItemType.None, name = "" },
            new ItemDef { type = ItemType.Slipper, name = "藍白拖", attack = MoveId.WSlipper, durability = 8, desc = "攻速極快，投擲時飛得很快" },
            new ItemDef { type = ItemType.Broom, name = "掃把", attack = MoveId.WBroom, durability = 6, desc = "攻擊距離超長，揮空破綻大" },
            new ItemDef { type = ItemType.Pillow, name = "抱枕", attack = MoveId.WPillow, durability = 8, desc = "傷害低，但能把人推好遠" },
            new ItemDef { type = ItemType.Chair, name = "折疊椅", attack = MoveId.WChair, durability = 3, desc = "強制破防、可追打倒地，用 3 次就壞" },
            new ItemDef { type = ItemType.Pan, name = "平底鍋", attack = MoveId.WPan, durability = 6, desc = "揮動時可把飛行道具打回去" },
            new ItemDef { type = ItemType.Remote, name = "電視遙控器", attack = MoveId.WRemote, durability = 7, desc = "輕拳敲頭、丟出去飛超快；重拳按「暫停鍵」射紅外線，把對手定住" },
            // 取代舊版「拿著遙控器持續回能量」：改成一次性補給，碰到立刻回能量後消失
            new ItemDef { type = ItemType.EnergyDrink, name = "能量飲料", consumable = true, meterGain = FC.DrinkMeter, desc = "碰到就喝掉，立刻回復 40% 能量" },
        };
        public static ItemDef Get(ItemType t) => All[Mathf.Clamp((int)t, 0, All.Length - 1)];
    }

    // ------------------------------------------------------------------ 場景
    public enum StageId : byte { LivingRoom, Kitchen, KidsRoom, MCUCourt, Count }

    public struct PropDef
    {
        public string name;
        public float x, z, radius;
        public PropDef(string n, float x, float z, float r) { name = n; this.x = x; this.z = z; radius = r; }
        public Vector3 Pos => new Vector3(x, 0, z);
    }

    public class StageDef
    {
        public StageId id;
        public string name;
        public PropDef[] props;
        public ItemType[] itemPool;
        public bool legoEvent;      // 兒童房：定時從玩具箱掉出樂高
        public bool outdoor;        // 戶外場地：照實景不加牆壁 / 天花板 (邊界只有物理代理層)，天氣直接作用在場上 (下雨、日照)
    }

    public static class Stages
    {
        public static readonly StageDef[] All =
        {
            new StageDef
            {
                id = StageId.LivingRoom, name = "客廳",
                props = new[]
                {
                    new PropDef("沙發", -2.8f, 4.25f, 0.9f), new PropDef("茶几", 2.6f, -4.1f, 0.6f),
                    new PropDef("立燈", 6.3f, 4.1f, 0.4f), new PropDef("花瓶", -6.3f, -4.0f, 0.4f),
                    new PropDef("電視櫃", 3.2f, 4.3f, 0.7f), new PropDef("盆栽", -6.3f, 2.2f, 0.4f),
                },
                itemPool = new[] { ItemType.Slipper, ItemType.Pillow, ItemType.Broom, ItemType.Remote, ItemType.Chair },
            },
            new StageDef
            {
                id = StageId.Kitchen, name = "廚房",
                props = new[]
                {
                    new PropDef("餐椅", -6.2f, 2.4f, 0.45f), new PropDef("垃圾桶", 6.3f, -4.0f, 0.4f),
                    new PropDef("碗盤架", 2.8f, 4.3f, 0.6f), new PropDef("水桶", -2.6f, -4.3f, 0.4f),
                    new PropDef("餐桌", 6.0f, 2.6f, 0.8f), new PropDef("米袋", -6.2f, -2.6f, 0.45f),
                },
                itemPool = new[] { ItemType.Pan, ItemType.Slipper, ItemType.Broom, ItemType.Remote, ItemType.Chair },
            },
            new StageDef
            {
                id = StageId.KidsRoom, name = "兒童房",
                props = new[]
                {
                    new PropDef("玩具箱", -6.2f, 3.8f, 0.55f), new PropDef("積木塔", 5.9f, 4.1f, 0.45f),
                    new PropDef("小書架", -2.4f, 4.3f, 0.6f), new PropDef("搖搖馬", 3.4f, -4.2f, 0.55f),
                    new PropDef("抱枕堆", -6.2f, -3.6f, 0.55f), new PropDef("娃娃屋", 6.2f, -1.8f, 0.55f),
                },
                itemPool = new[] { ItemType.Pillow, ItemType.Broom, ItemType.Slipper, ItemType.Remote, ItemType.Chair },
                legoEvent = true,
            },
            new StageDef
            {
                // 銘傳大學桃園校區 男一宿舍旁的籃球場 (東側南北向全場的中圈 = 擂台中心；實景球場中央沒有圍網)
                id = StageId.MCUCourt, name = "銘傳籃球場", outdoor = true,
                props = new[]
                {
                    new PropDef("球車", -2.8f, 4.25f, 0.7f), new PropDef("三角錐", 2.6f, -4.3f, 0.35f),
                    new PropDef("書包", 6.3f, 4.1f, 0.4f), new PropDef("飲料箱", -6.3f, -4.0f, 0.45f),
                    new PropDef("長椅", 3.0f, 4.3f, 0.75f), new PropDef("垃圾桶", -6.3f, 2.2f, 0.4f),
                },
                itemPool = new[] { ItemType.Slipper, ItemType.Broom, ItemType.Pillow, ItemType.Remote, ItemType.Chair },
            },
        };
        public static StageDef Get(StageId id) => All[Mathf.Clamp((int)id, 0, All.Length - 1)];
    }
}
