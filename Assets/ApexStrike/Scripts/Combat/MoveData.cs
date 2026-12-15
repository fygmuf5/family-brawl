using UnityEngine;

namespace ApexStrike
{
    public enum HitLevel : byte { High, Mid, Low, Throw, Unblockable }
    public enum HitEffect : byte { Normal, Knockdown, Launch, Crumple, Dizzy }
    public enum Limb : byte { LeftHand, RightHand, LeftFoot, RightFoot, BothHands, None }

    public enum MoveId : byte
    {
        None,
        Jab, Jab2, Straight, MidKick, HighKick,
        DLp, DRp, DLk, DRk,
        FRp, FLk, FRk, BRp, BRk,
        Throw,
        Hadoken, Shoryu, DragonTail, Slide,
        AirPunch, AirKick,
        OdBurst, Super,
        // 家庭大亂鬥：角色專屬技
        Roar, ParryStance, ParryCounter, Tattle, CommandGrab, FakeCry, LegoToss,
        SelfieFlash, HairWhip, DollToss, EarPull,
        // 家庭大亂鬥：道具攻擊
        WSlipper, WBroom, WPillow, WChair, WPan, ItemToss,
        WRemote, RemotePause,
        Count
    }

    public struct CancelRoute
    {
        public InputBits button;
        public MoveId to;
        public bool hitOnly;
        public CancelRoute(InputBits b, MoveId t, bool hit = false) { button = b; to = t; hitOnly = hit; }
    }

    /// <summary>
    /// 招式資料 (Frame Data)。
    /// 判定規則：第 startup 幀 Hitbox 出現，持續 active 幀，之後 recovery 幀收招。
    /// onHit / onBlock 為「幀數差」：正值代表攻擊方先恢復行動。
    /// Hitbox 以角色區域座標定義 (x=右, y=上, z=前)，為一條膠囊 hitA→hitB。
    /// </summary>
    public class MoveData
    {
        public MoveId id;
        public string name;
        public string cmd;
        public HitLevel level = HitLevel.Mid;
        public Limb limb = Limb.RightHand;
        public int startup = 10, active = 2, recovery = 12;
        public int damage = 30;
        public int chipPct;                 // 被防禦時的削血百分比 (必殺技)
        public int onHit = 2, onBlock = -2;
        public int onCounter = int.MinValue;
        public HitEffect effect = HitEffect.Normal;
        public HitEffect counterEffect = HitEffect.Normal;
        public bool hasCounterEffect;
        public Vector3 hitA, hitB;
        public float radius = 0.12f;
        public bool sweep;                  // 判定由 A 掃向 B (橫掃類可追蹤側移)
        public float hitPush = 0.3f, blockPush = 0.35f;
        public int hitstop = 5;
        public float advance;               // 發生~持續期間前進距離
        public bool tracking;               // 發生期間會持續面向對手 (追蹤側移)
        public bool crouchBase;             // 以蹲姿進行 (上段迴避)
        public bool air;
        public bool wallSplat;
        public bool specialCancel;
        public bool isThrow;
        public float throwRange = 1.05f;
        public bool isProjectile;
        public float projSpeed = 0.13f, projRadius = 0.28f, projHeight = 1.15f;
        public int projLife = 90, projHitstun = 22, projBlockstun = 14;
        public ItemType projItem = ItemType.Slipper;   // 飛行道具外觀
        public bool roarFx;                 // 發動時播放「範圍衝擊波」特效 (河東獅吼 / 自拍閃光)
        public bool requiresOD;
        public int invulFrom, invulTo;
        public float launchVy, launchH;
        public float bodyLift;
        public float lean = 1f;

        // 家庭大亂鬥擴充
        public bool hasPoseTarget;          // 範圍技/武器技：手部動畫目標 (與判定框分開)
        public Vector3 poseTarget;
        public bool guardCrush;             // 被防禦也強制破防 (折疊椅)
        public bool otg;                    // 可追打倒地 (折疊椅)
        public bool debuff;                 // 命中只給予異常狀態 (告狀)
        public int stance;                  // 1 = 反擊架式 (爸)、2 = 假哭大法 (弟)
        public bool trapToss;               // 生成樂高陷阱
        public bool noTech;                 // 無法拆投 (指令投)
        public bool reflect;                // 持續幀可反彈飛行道具 (平底鍋)
        public bool missesSmall;            // 打不到站在地上的矮個子角色 (弟弟、妹妹)；對方跳起/浮空時才打得到
        public int dizzyFrames = 50;        // HitEffect.Dizzy 的暈眩長度
        public int guardDmg = 60;
        public bool pauseFx;                // 命中後對手被「暫停」定住 (遙控器暫停鍵)
        public CancelRoute[] cancels = System.Array.Empty<CancelRoute>();

        public int Total => startup + active + recovery - 1;
        public int ActiveEnd => startup + active - 1;
        public int CounterAdv => onCounter == int.MinValue ? onHit + 3 : onCounter;
        public bool HasHitbox => radius > 0f && !isProjectile && !isThrow && id != MoveId.OdBurst && stance == 0 && !trapToss && id != MoveId.ItemToss;
    }

    public static class MoveList
    {
        public static readonly MoveData[] All = Build();

        public static MoveData Get(MoveId id) => All[(int)id];

        static Vector3 v(float x, float y, float z) => new Vector3(x, y, z);

        static MoveData[] Build()
        {
            var a = new MoveData[(int)MoveId.Count];
            for (int i = 0; i < a.Length; i++) a[i] = new MoveData { id = (MoveId)i, name = ((MoveId)i).ToString(), cmd = "" };

            // ===== 立姿通常技 =====
            Set(a, MoveId.Jab, "刺拳", "輕拳", m =>
            {
                m.level = HitLevel.High; m.limb = Limb.LeftHand;
                m.startup = 8; m.active = 2; m.recovery = 11;
                m.damage = 28; m.onHit = 8; m.onBlock = 1;
                m.hitA = v(-0.08f, 1.48f, 0.35f); m.hitB = v(-0.05f, 1.48f, 0.84f); m.radius = 0.11f;
                m.hitPush = 0.12f; m.blockPush = 0.3f; m.hitstop = 4; m.guardDmg = 40; m.missesSmall = true;
                m.cancels = new[] { new CancelRoute(InputBits.LP, MoveId.Jab2), new CancelRoute(InputBits.RP, MoveId.Straight) };
                m.specialCancel = true;
            });
            Set(a, MoveId.Jab2, "二連刺拳", "輕拳,輕拳", m =>
            {
                m.level = HitLevel.High; m.limb = Limb.LeftHand;
                m.startup = 9; m.active = 2; m.recovery = 13;
                m.damage = 26; m.onHit = 6; m.onBlock = -1;
                m.hitA = v(-0.08f, 1.47f, 0.35f); m.hitB = v(-0.03f, 1.46f, 0.96f); m.radius = 0.12f;
                m.hitPush = 0.14f; m.blockPush = 0.3f; m.hitstop = 4; m.guardDmg = 40; m.missesSmall = true;
                m.cancels = new[] { new CancelRoute(InputBits.RP, MoveId.Straight), new CancelRoute(InputBits.RK, MoveId.HighKick) };
                m.specialCancel = true;
            });
            Set(a, MoveId.Straight, "直拳", "重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand;
                m.startup = 12; m.active = 3; m.recovery = 16;
                m.damage = 55; m.onHit = 4; m.onBlock = -3; m.onCounter = 0;
                m.hasCounterEffect = true; m.counterEffect = HitEffect.Crumple;   // 反擊時造成崩潰硬直
                m.hitA = v(0.12f, 1.32f, 0.3f); m.hitB = v(0.08f, 1.08f, 1.0f); m.radius = 0.14f;
                m.hitPush = 0.28f; m.blockPush = 0.45f; m.hitstop = 6; m.guardDmg = 80;
                m.cancels = new[] { new CancelRoute(InputBits.RK, MoveId.HighKick, true) };
                m.specialCancel = true;
            });
            Set(a, MoveId.MidKick, "前踢", "輕腳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.LeftFoot;
                m.startup = 13; m.active = 3; m.recovery = 17;
                m.damage = 40; m.onHit = 3; m.onBlock = -6;
                m.hitA = v(-0.1f, 0.8f, 0.35f); m.hitB = v(-0.05f, 0.98f, 1.02f); m.radius = 0.14f;
                m.hitPush = 0.45f; m.blockPush = 0.5f; m.hitstop = 6; m.guardDmg = 70;
                m.specialCancel = true;
            });
            Set(a, MoveId.HighKick, "迴旋高踢", "重腳", m =>
            {
                m.level = HitLevel.High; m.limb = Limb.RightFoot;
                m.startup = 16; m.active = 3; m.recovery = 22;
                m.damage = 85; m.onBlock = -9; m.effect = HitEffect.Knockdown;
                m.hitA = v(0.35f, 1.35f, 0.5f); m.hitB = v(0.0f, 1.52f, 1.06f); m.radius = 0.15f; m.sweep = true;
                m.hitPush = 0.8f; m.blockPush = 0.6f; m.hitstop = 8; m.wallSplat = true;
                m.launchVy = 0.07f; m.launchH = 0.09f; m.guardDmg = 140;
            });

            // ===== 蹲姿 =====
            Set(a, MoveId.DLp, "蹲刺拳", "↓輕拳", m =>
            {
                m.level = HitLevel.Low; m.limb = Limb.LeftHand; m.crouchBase = true;
                m.startup = 10; m.active = 2; m.recovery = 11;
                m.damage = 14; m.onHit = 5; m.onBlock = 0;
                m.hitA = v(-0.08f, 0.5f, 0.3f); m.hitB = v(-0.05f, 0.42f, 0.84f); m.radius = 0.11f;
                m.hitPush = 0.2f; m.blockPush = 0.25f; m.hitstop = 4; m.guardDmg = 30;
                m.specialCancel = true;
            });
            Set(a, MoveId.DRp, "蹲身擊腹", "↓重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.crouchBase = true;
                m.startup = 13; m.active = 3; m.recovery = 17;
                m.damage = 42; m.onHit = 3; m.onBlock = -5;
                m.hitA = v(0.1f, 0.85f, 0.3f); m.hitB = v(0.05f, 0.98f, 0.9f); m.radius = 0.13f;
                m.hitPush = 0.35f; m.blockPush = 0.4f; m.hitstop = 6; m.guardDmg = 70;
                m.specialCancel = true;
            });
            Set(a, MoveId.DLk, "下段踢", "↓輕腳", m =>
            {
                m.level = HitLevel.Low; m.limb = Limb.LeftFoot; m.crouchBase = true;
                m.startup = 12; m.active = 3; m.recovery = 17;
                m.damage = 26; m.onHit = 2; m.onBlock = -12;
                m.hitA = v(-0.1f, 0.22f, 0.35f); m.hitB = v(-0.03f, 0.14f, 1.0f); m.radius = 0.13f;
                m.hitPush = 0.3f; m.blockPush = 0.3f; m.hitstop = 5; m.guardDmg = 50;
                m.specialCancel = true;
            });
            Set(a, MoveId.DRk, "掃堂腿", "↓重腳", m =>
            {
                m.level = HitLevel.Low; m.limb = Limb.RightFoot; m.crouchBase = true;
                m.startup = 18; m.active = 4; m.recovery = 28;
                m.damage = 60; m.onBlock = -20; m.effect = HitEffect.Knockdown;
                m.hitA = v(0.5f, 0.12f, 0.45f); m.hitB = v(-0.1f, 0.12f, 1.12f); m.radius = 0.15f; m.sweep = true;
                m.hitPush = 0.4f; m.blockPush = 0.4f; m.hitstop = 7; m.launchVy = 0.06f; m.launchH = 0.04f; m.guardDmg = 90;
            });

            // ===== 方向技 =====
            Set(a, MoveId.FRp, "鐵肘", "→重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand;
                m.startup = 15; m.active = 3; m.recovery = 21;
                m.damage = 65; m.onHit = 8; m.onBlock = -6;
                m.hasCounterEffect = true; m.counterEffect = HitEffect.Knockdown;
                m.hitA = v(0.12f, 1.22f, 0.3f); m.hitB = v(0.05f, 1.15f, 0.86f); m.radius = 0.17f;
                m.advance = 0.45f; m.hitPush = 1.4f; m.blockPush = 0.8f; m.hitstop = 8; m.wallSplat = true;
                m.launchVy = 0.06f; m.launchH = 0.12f; m.guardDmg = 150;
            });
            Set(a, MoveId.FLk, "膝擊", "→輕腳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.LeftFoot;
                m.startup = 13; m.active = 3; m.recovery = 18;
                m.damage = 48; m.onHit = 5; m.onBlock = -7;
                m.hitA = v(-0.05f, 0.85f, 0.3f); m.hitB = v(-0.02f, 1.12f, 0.74f); m.radius = 0.17f;
                m.advance = 0.3f; m.hitPush = 0.35f; m.blockPush = 0.45f; m.hitstop = 6; m.guardDmg = 80;
                m.specialCancel = true;
            });
            Set(a, MoveId.FRk, "昇天腿 (浮空)", "→重腳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightFoot;
                m.startup = 15; m.active = 3; m.recovery = 22;
                m.damage = 55; m.onBlock = -14; m.effect = HitEffect.Launch;
                m.hitA = v(0.05f, 0.5f, 0.48f); m.hitB = v(0.05f, 1.55f, 0.82f); m.radius = 0.15f; m.sweep = true;
                m.hitPush = 0.2f; m.blockPush = 0.4f; m.hitstop = 8; m.launchVy = 0.118f; m.launchH = 0.008f; m.guardDmg = 100;
            });
            Set(a, MoveId.BRp, "追蹤鉤拳", "←重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.tracking = true;
                m.startup = 17; m.active = 3; m.recovery = 20;
                m.damage = 55; m.onHit = 5; m.onBlock = -8;
                m.hitA = v(0.78f, 1.22f, 0.42f); m.hitB = v(-0.42f, 1.15f, 0.78f); m.radius = 0.16f; m.sweep = true;
                m.hitPush = 0.5f; m.blockPush = 0.45f; m.hitstop = 7; m.guardDmg = 90;
                m.specialCancel = true;
            });
            Set(a, MoveId.BRk, "旋風踵落", "←重腳", m =>
            {
                m.level = HitLevel.High; m.limb = Limb.RightFoot; m.tracking = true;
                m.startup = 21; m.active = 4; m.recovery = 24;
                m.damage = 80; m.onBlock = -6; m.effect = HitEffect.Knockdown;
                m.hitA = v(0.95f, 1.45f, 0.2f); m.hitB = v(-0.72f, 1.5f, 0.78f); m.radius = 0.17f; m.sweep = true;
                m.hitPush = 0.9f; m.blockPush = 0.6f; m.hitstop = 9; m.wallSplat = true;
                m.launchVy = 0.07f; m.launchH = 0.1f; m.guardDmg = 150;
            });

            // ===== 投技 =====
            Set(a, MoveId.Throw, "投技", "輕拳+輕腳", m =>
            {
                m.level = HitLevel.Throw; m.limb = Limb.BothHands; m.isThrow = true;
                m.startup = 10; m.active = 3; m.recovery = 28;
                m.damage = 140; m.hitA = v(0, 1.25f, 0.35f); m.hitB = v(0, 1.25f, 0.62f); m.radius = 0.1f;
                m.throwRange = 1.05f; m.hitstop = 8;
            });

            // ===== 必殺技 =====
            Set(a, MoveId.Hadoken, "拖鞋飛鏢", "↓↘→+重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.BothHands; m.isProjectile = true;
                m.startup = 14; m.active = 1; m.recovery = 27;
                m.damage = 55; m.chipPct = 20; m.limb = Limb.RightHand;
                m.projSpeed = 0.2f; m.projRadius = 0.22f; m.projHeight = 1.0f;   // 拖鞋：飛得快、高度壓低 (矮個子也打得到)
                m.hitA = v(0, 1.2f, 0.3f); m.hitB = v(0.1f, 1.35f, 0.7f); m.radius = 0.1f;
                m.hitPush = 0.45f; m.blockPush = 0.5f; m.hitstop = 6; m.guardDmg = 100;
            });
            Set(a, MoveId.Shoryu, "沖天拳 (無敵)", "→↓↘+重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand;
                m.startup = 6; m.active = 10; m.recovery = 32;
                m.damage = 110; m.chipPct = 10; m.onBlock = -32; m.effect = HitEffect.Launch;
                m.hitA = v(0.1f, 1.0f, 0.45f); m.hitB = v(0.05f, 2.1f, 0.55f); m.radius = 0.22f; m.sweep = true;
                m.invulFrom = 1; m.invulTo = 9; m.bodyLift = 0.45f; m.advance = 0.35f;
                m.hitPush = 0.2f; m.blockPush = 0.4f; m.hitstop = 9; m.launchVy = 0.13f; m.launchH = 0.02f; m.guardDmg = 150;
            });
            Set(a, MoveId.DragonTail, "老爸鐵山靠 (霸體)", "↓↙←+重腳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightFoot;
                m.startup = 18; m.active = 4; m.recovery = 24;
                m.damage = 75; m.chipPct = 10; m.onBlock = -10; m.effect = HitEffect.Knockdown;
                m.hitA = v(0.05f, 1.0f, 0.3f); m.hitB = v(0.02f, 1.15f, 1.06f); m.radius = 0.17f;
                m.advance = 1.4f; m.hitPush = 1.0f; m.blockPush = 0.9f; m.hitstop = 9; m.wallSplat = true;
                m.launchVy = 0.07f; m.launchH = 0.2f; m.guardDmg = 180; m.damage = 95;
                m.limb = Limb.BothHands; m.hasPoseTarget = true; m.poseTarget = v(0.2f, 1.25f, 0.45f);
            });
            Set(a, MoveId.Slide, "滑壘踢", "↓↘→+輕腳", m =>
            {
                m.level = HitLevel.Low; m.limb = Limb.LeftFoot; m.crouchBase = true;
                m.startup = 14; m.active = 8; m.recovery = 22;
                m.damage = 55; m.chipPct = 10; m.onBlock = -16; m.effect = HitEffect.Knockdown;
                m.hitA = v(0, 0.15f, 0.3f); m.hitB = v(0, 0.13f, 0.96f); m.radius = 0.16f;
                m.advance = 1.9f; m.hitPush = 0.3f; m.blockPush = 0.5f; m.hitstop = 7;
                m.launchVy = 0.05f; m.launchH = 0.03f; m.guardDmg = 90;
            });

            // ===== 空中技 =====
            Set(a, MoveId.AirPunch, "跳躍拳", "空中 輕拳/重拳", m =>
            {
                m.level = HitLevel.High; m.limb = Limb.RightHand; m.air = true;
                m.startup = 6; m.active = 6; m.recovery = 10;
                m.damage = 35; m.onHit = 6; m.onBlock = -2;
                m.hitA = v(0.1f, 1.0f, 0.35f); m.hitB = v(0.05f, 0.65f, 0.86f); m.radius = 0.14f;
                m.hitPush = 0.3f; m.blockPush = 0.35f; m.hitstop = 5;
            });
            Set(a, MoveId.AirKick, "跳躍踢", "空中 輕腳/重腳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightFoot; m.air = true;
                m.startup = 8; m.active = 6; m.recovery = 12;
                m.damage = 50; m.onHit = 8; m.onBlock = -3;
                m.hitA = v(0.05f, 0.4f, 0.3f); m.hitB = v(0.02f, 0.15f, 0.92f); m.radius = 0.16f;
                m.hitPush = 0.4f; m.blockPush = 0.4f; m.hitstop = 6;
            });

            // ===== 爆氣 =====
            Set(a, MoveId.OdBurst, "爆氣", "爆氣鍵 (能量滿)", m =>
            {
                m.level = HitLevel.Unblockable; m.limb = Limb.None;
                m.startup = 8; m.active = 1; m.recovery = 23; m.damage = 0;
                m.invulFrom = 1; m.invulTo = 24; m.radius = 0f;
            });
            Set(a, MoveId.Super, "家法伺候 (超必殺)", "爆氣中按爆氣鍵", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.requiresOD = true;
                m.startup = 10; m.active = 6; m.recovery = 40;
                m.damage = 280; m.chipPct = 15; m.onBlock = -24; m.effect = HitEffect.Launch;
                m.hitA = v(0.1f, 1.2f, 0.3f); m.hitB = v(0.05f, 1.12f, 1.08f); m.radius = 0.26f;
                m.invulFrom = 1; m.invulTo = 16; m.advance = 2.6f;
                m.hitPush = 0.5f; m.blockPush = 1.0f; m.hitstop = 20; m.wallSplat = true;
                m.launchVy = 0.135f; m.launchH = 0.09f; m.guardDmg = 300;
            });
            // ===== 媽媽 =====
            Set(a, MoveId.Roar, "河東獅吼", "↓↙←+重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.BothHands; m.hasPoseTarget = true; m.poseTarget = v(0, 1.52f, 0.3f);
                m.startup = 15; m.active = 5; m.recovery = 22;
                m.damage = 40; m.chipPct = 35; m.onBlock = -4; m.effect = HitEffect.Dizzy; m.dizzyFrames = 52;
                m.hitA = v(0, 1.15f, 0.4f); m.hitB = v(0, 1.1f, 1.85f); m.radius = 0.6f;
                m.hitPush = 0.6f; m.blockPush = 0.9f; m.hitstop = 8; m.guardDmg = 320;   // 高削血 + 破防
                m.roarFx = true;
            });
            Set(a, MoveId.EarPull, "擰耳朵", "↓↘→+輕拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.hasPoseTarget = true; m.poseTarget = v(0.15f, 1.45f, 0.7f);
                m.startup = 13; m.active = 6; m.recovery = 22;
                m.damage = 70; m.chipPct = 10; m.onBlock = -12; m.effect = HitEffect.Knockdown;
                m.hitA = v(0.1f, 1.3f, 0.35f); m.hitB = v(0.05f, 1.2f, 0.95f); m.radius = 0.2f;
                m.advance = 1.5f; m.hitPush = 0.7f; m.blockPush = 0.6f; m.hitstop = 8;
                m.launchVy = 0.05f; m.launchH = 0.1f; m.guardDmg = 100;
            });
            // ===== 爸爸 =====
            Set(a, MoveId.ParryStance, "老爸的威嚴 (反擊架式)", "↓↙←+輕拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.BothHands; m.hasPoseTarget = true; m.poseTarget = v(0, 1.4f, 0.42f);
                m.startup = 3; m.active = 22; m.recovery = 16; m.damage = 0; m.radius = 0.1f; m.stance = 1;
            });
            Set(a, MoveId.ParryCounter, "反擊．家長巴掌", "(架式中被打)", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand;
                m.startup = 5; m.active = 4; m.recovery = 24; m.invulFrom = 1; m.invulTo = 9;
                m.damage = 95; m.effect = HitEffect.Knockdown; m.wallSplat = true;
                m.hitA = v(0.6f, 1.4f, 0.4f); m.hitB = v(-0.2f, 1.3f, 1.0f); m.radius = 0.22f; m.sweep = true;
                m.hitPush = 1.0f; m.hitstop = 12; m.launchVy = 0.08f; m.launchH = 0.24f;   // 長距離擊飛
            });
            // ===== 哥哥 / 姊姊 =====
            Set(a, MoveId.Tattle, "我要告狀！", "↓↙←+輕拳", m =>
            {
                m.level = HitLevel.Unblockable; m.limb = Limb.RightHand; m.hasPoseTarget = true; m.poseTarget = v(0.12f, 1.55f, 0.72f);
                m.startup = 16; m.active = 4; m.recovery = 22; m.damage = 0; m.debuff = true;
                m.hitA = v(0, 1.1f, 0.4f); m.hitB = v(0, 1.1f, 1.7f); m.radius = 0.55f; m.hitstop = 6;
            });
            Set(a, MoveId.CommandGrab, "兄長鎖喉 (指令投)", "↓↘→+輕拳", m =>
            {
                m.level = HitLevel.Throw; m.limb = Limb.BothHands; m.isThrow = true; m.noTech = true;
                m.startup = 9; m.active = 3; m.recovery = 34; m.damage = 165;
                m.hitA = v(0, 1.25f, 0.35f); m.hitB = v(0, 1.25f, 0.7f); m.radius = 0.1f; m.throwRange = 1.3f; m.hitstop = 8;
            });
            // ===== 弟弟 / 妹妹 =====
            Set(a, MoveId.FakeCry, "假哭大法 (反擊)", "↓↙←+輕腳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.BothHands; m.crouchBase = true; m.hasPoseTarget = true; m.poseTarget = v(0, 1.0f, 0.2f);
                m.startup = 4; m.active = 30; m.recovery = 18; m.damage = 0; m.radius = 0.1f; m.stance = 2;
            });
            Set(a, MoveId.LegoToss, "撒樂高", "↓↘→+重腳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.hasPoseTarget = true; m.poseTarget = v(0.15f, 0.9f, 0.7f);
                m.startup = 14; m.active = 1; m.recovery = 22; m.damage = 0; m.radius = 0.1f; m.trapToss = true;
            });
            // ===== 姊姊 =====
            Set(a, MoveId.SelfieFlash, "自拍閃光", "↓↘→+重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.hasPoseTarget = true; m.poseTarget = v(0.1f, 1.55f, 0.55f);
                m.startup = 12; m.active = 4; m.recovery = 22;
                m.damage = 30; m.chipPct = 15; m.onBlock = -6; m.effect = HitEffect.Dizzy; m.dizzyFrames = 40;
                m.hitA = v(0, 1.3f, 0.35f); m.hitB = v(0, 1.25f, 1.35f); m.radius = 0.5f;
                m.hitPush = 0.4f; m.blockPush = 0.6f; m.hitstop = 7; m.guardDmg = 140; m.roarFx = true;
            });
            Set(a, MoveId.HairWhip, "甩髮旋風", "↓↙←+重腳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightFoot;
                m.startup = 12; m.active = 6; m.recovery = 22;
                m.damage = 80; m.chipPct = 10; m.onBlock = -12; m.effect = HitEffect.Knockdown;
                m.hitA = v(0.9f, 1.25f, 0.2f); m.hitB = v(-0.7f, 1.2f, 0.95f); m.radius = 0.2f; m.sweep = true; m.tracking = true;
                m.advance = 0.9f; m.hitPush = 0.8f; m.blockPush = 0.7f; m.hitstop = 8; m.wallSplat = true;
                m.launchVy = 0.06f; m.launchH = 0.12f; m.guardDmg = 120;
            });
            // ===== 妹妹 =====
            Set(a, MoveId.DollToss, "丟娃娃", "↓↘→+重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.isProjectile = true; m.projItem = ItemType.Pillow;
                m.startup = 12; m.active = 1; m.recovery = 28;
                m.damage = 45; m.chipPct = 15;
                m.projSpeed = 0.12f; m.projRadius = 0.26f; m.projHeight = 1.0f;     // 慢速大顆，好拿來壓制
                m.hitA = v(0, 1.0f, 0.3f); m.hitB = v(0.1f, 1.1f, 0.7f); m.radius = 0.1f;
                m.hitPush = 0.6f; m.blockPush = 0.6f; m.hitstop = 6; m.guardDmg = 80;
            });
            // ===== 道具攻擊 (持有武器時，輕拳/重拳改為武器攻擊) =====
            Set(a, MoveId.WSlipper, "拖鞋拍", "持拖鞋 輕拳/重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.hasPoseTarget = true; m.poseTarget = v(0.1f, 1.35f, 0.62f);
                m.startup = 6; m.active = 2; m.recovery = 9; m.damage = 32; m.onHit = 6; m.onBlock = 0;
                m.hitA = v(0.1f, 1.4f, 0.4f); m.hitB = v(0.05f, 1.2f, 1.05f); m.radius = 0.15f;
                m.hitPush = 0.2f; m.blockPush = 0.3f; m.hitstop = 5;
                m.projSpeed = 0.24f; m.projRadius = 0.18f;
                m.cancels = new[] { new CancelRoute(InputBits.LP, MoveId.WSlipper), new CancelRoute(InputBits.RP, MoveId.WSlipper) };
            });
            Set(a, MoveId.WBroom, "掃把橫掃", "持掃把 輕拳/重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.hasPoseTarget = true; m.poseTarget = v(0.05f, 1.2f, 0.6f);
                m.startup = 13; m.active = 4; m.recovery = 26; m.damage = 50; m.onHit = 4; m.onBlock = -12;
                m.hitA = v(0.9f, 1.0f, 1.1f); m.hitB = v(-0.6f, 1.0f, 1.9f); m.radius = 0.2f; m.sweep = true;   // Z 軸大幅延伸
                m.hitPush = 0.7f; m.blockPush = 0.6f; m.hitstop = 7; m.projSpeed = 0.16f; m.projRadius = 0.3f;
            });
            Set(a, MoveId.WPillow, "抱枕重擊", "持抱枕 輕拳/重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.BothHands; m.hasPoseTarget = true; m.poseTarget = v(0, 1.3f, 0.6f);
                m.startup = 10; m.active = 4; m.recovery = 16; m.damage = 15; m.onHit = 6; m.onBlock = 2;
                m.hitA = v(0, 1.2f, 0.4f); m.hitB = v(0, 1.15f, 1.15f); m.radius = 0.32f;
                m.hitPush = 2.6f; m.blockPush = 1.8f; m.hitstop = 5; m.wallSplat = true;   // 極高擊退
                m.projSpeed = 0.15f; m.projRadius = 0.35f;
            });
            Set(a, MoveId.WChair, "折疊椅重砸", "持折疊椅 輕拳/重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.BothHands; m.hasPoseTarget = true; m.poseTarget = v(0, 1.0f, 0.65f);
                m.startup = 20; m.active = 5; m.recovery = 28; m.damage = 110; m.onBlock = -6;
                m.effect = HitEffect.Knockdown; m.guardCrush = true; m.otg = true;
                m.hitA = v(0, 1.9f, 0.5f); m.hitB = v(0, 0.15f, 1.05f); m.radius = 0.3f; m.sweep = true;
                m.hitPush = 0.5f; m.blockPush = 0.5f; m.hitstop = 12; m.launchVy = 0.05f; m.launchH = 0.06f;
                m.projSpeed = 0.15f; m.projRadius = 0.35f;
            });
            Set(a, MoveId.WPan, "平底鍋 (可反彈)", "持平底鍋 輕拳/重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.hasPoseTarget = true; m.poseTarget = v(0.1f, 1.35f, 0.62f);
                m.startup = 8; m.active = 10; m.recovery = 18; m.damage = 62; m.onHit = 3; m.onBlock = -7; m.reflect = true;
                m.hitA = v(0.1f, 1.4f, 0.35f); m.hitB = v(0f, 1.25f, 1.15f); m.radius = 0.3f;   // 正面揮擊，像盾牌一樣擋飛行道具
                m.hitPush = 0.6f; m.blockPush = 0.5f; m.hitstop = 9; m.projSpeed = 0.17f; m.projRadius = 0.28f;
            });
            Set(a, MoveId.WRemote, "遙控器敲頭", "持遙控器 輕拳/重拳", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.hasPoseTarget = true; m.poseTarget = v(0.1f, 1.38f, 0.6f);
                m.startup = 7; m.active = 2; m.recovery = 10; m.damage = 30; m.onHit = 5; m.onBlock = -1;
                m.hitA = v(0.1f, 1.42f, 0.4f); m.hitB = v(0.05f, 1.25f, 0.95f); m.radius = 0.14f;
                m.hitPush = 0.22f; m.blockPush = 0.3f; m.hitstop = 5;
                m.projSpeed = 0.27f; m.projRadius = 0.16f;   // 丟出去飛很快
                m.cancels = new[] { new CancelRoute(InputBits.LP, MoveId.WRemote) };
            });
            Set(a, MoveId.RemotePause, "暫停鍵 (紅外線)", "持遙控器 重拳", m =>
            {
                // 對準對手按下暫停鍵：射出高速紅外線，命中後對手定住，不造成傷害；消耗遙控器耐久
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.hasPoseTarget = true; m.poseTarget = v(0.12f, 1.4f, 0.65f);
                m.isProjectile = true; m.projItem = ItemType.None; m.pauseFx = true;
                m.startup = 14; m.active = 1; m.recovery = 24; m.damage = 0; m.radius = 0.1f;
                m.projSpeed = 0.42f; m.projRadius = 0.16f; m.projHeight = 1.05f; m.projLife = 18;   // 約 7.5 m 射程
                m.projHitstun = 0; m.projBlockstun = 10; m.chipPct = 0; m.guardDmg = 0; m.hitstop = 6;
            });
            Set(a, MoveId.ItemToss, "投擲道具", "持道具 按投技鍵", m =>
            {
                m.level = HitLevel.Mid; m.limb = Limb.RightHand; m.hasPoseTarget = true; m.poseTarget = v(0.15f, 1.6f, 0.55f);
                m.startup = 10; m.active = 1; m.recovery = 18; m.damage = 0; m.radius = 0.1f;
            });
            return a;
        }

        static void Set(MoveData[] a, MoveId id, string name, string cmd, System.Action<MoveData> f)
        {
            var m = a[(int)id];
            m.name = name; m.cmd = cmd;
            f(m);
        }
    }
}
