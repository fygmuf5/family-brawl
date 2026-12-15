using UnityEngine;

namespace ApexStrike
{
    /// <summary>角色有限狀態機的所有狀態。</summary>
    public enum FState : byte
    {
        Intro,
        Idle, Walk, Crouch, Guard,
        Dash, Backstep, Sidestep,
        JumpSquat, Air, Land,
        AttackStartup, AttackActive, AttackRecovery,
        Hitstun, Blockstun, Juggle, Knockdown, Wakeup, WallSplat, Crumple,
        Throwing, Thrown, ThrowTech, GuardBreak,
        KO, Victory,
        Dizzy,      // 暈眩 (怒吼、假哭、反擊架式造成)
        Hop         // 踩到樂高跳痛
    }

    /// <summary>
    /// 角色模擬狀態。純值型別 (struct)、可序列化，
    /// 複製即可完成存檔/讀檔 —— 為 Rollback Netcode 預留。
    /// </summary>
    [System.Serializable]
    public struct FighterState
    {
        public Vector3 pos;
        public Vector3 vel;
        public Vector3 facing;

        public FState state;
        public int stateFrame;

        // 攻擊
        public MoveId moveId;
        public int moveFrame;
        public bool moveConnected;      // 命中或被防禦
        public bool moveHit;            // 命中
        public int attackSerial;        // 每次出招 +1 (AI 用來辨識新攻擊)
        public bool moveInvul;

        // 硬直/狀態計時
        public int stun;
        public bool crouchStun;
        public int invul;
        public int throwInvul;

        // 數值
        public int hp;
        public int meter;
        public int odFrames;
        public int guardGauge;
        public int guardRegenDelay;
        public int damagePct;           // 傷害倍率 (%)，電腦高等級時提高

        // 連段
        public int comboHits;
        public int comboDamage;
        public int juggleCount;
        public bool wallSplatUsed;
        public bool wallSplatPending;

        // 推擠
        public float pushRemain;
        public Vector3 pushDir;

        // 其他
        public int lastGuardPress;
        public int sideSign;
        public int walkDir;
        public int jumpDir;
        public bool guarding;           // 視覺用：目前是否擺出防禦
        public int roundWins;
        public int lastHurtFrame;
        public int flash;               // 受擊閃白 (視覺)

        // 家庭大亂鬥擴充
        public CharId charId;           // 角色
        public int maxHp;
        public ItemType weapon;         // 持有武器 (Equipped 子狀態；None = 空手)
        public int weaponDur;           // 武器耐久
        public int reverseFrames;       // 告狀 Debuff：方向反轉
        public int noGuardFrames;       // 告狀 Debuff：無法防禦
        public int legoCooldown;        // 踩樂高後的冷卻
        public int armorFlash;          // 霸體受擊特效 (視覺)

        // 數位孿生：天氣修正
        public Vector3 slideVel;        // 地板打滑：移動慣性 (公尺/幀)
        public int startHold;           // 寒流：普通技起手延遲剩餘幀數
        public int recHold;             // 高溫：重攻擊收招延長剩餘幀數

        public CharacterDef Def => Roster.Get(charId);

        public bool Airborne => pos.y > 0.001f || state == FState.Air || state == FState.Juggle;
        public bool IsAttacking => state == FState.AttackStartup || state == FState.AttackActive || state == FState.AttackRecovery;
        public MoveData Move => MoveList.Get(moveId);
    }

    [System.Serializable]
    public struct Projectile
    {
        public bool active;
        public int owner;
        public Vector3 pos;
        public Vector3 dir;
        public int life;
        public int serial;
        public bool od;
        public MoveId moveId;           // 命中時使用的招式資料 (拖鞋飛鏢 / 投擲道具)
        public ItemType item;           // 投擲出去的道具 (視覺用)
    }

    /// <summary>地上的道具 (武器)。</summary>
    [System.Serializable]
    public struct ItemState
    {
        public bool active;
        public ItemType type;
        public Vector3 pos;
        public int noPickup;            // 掉落後短暫不可拾取
        public int durability;          // 撿起時的耐久 (掉落的武器保留剩餘耐久)
        public int life;                // 地上存在的剩餘幀數 (0 = 永久)
    }

    /// <summary>地面陷阱 (樂高積木)。</summary>
    [System.Serializable]
    public struct TrapState
    {
        public bool active;
        public Vector3 pos;
        public float radius;
        public int life;
        public int owner;               // -1 = 場景生成
    }

    public enum MatchPhase : byte { RoundIntro, Fight, RoundOver, MatchOver }

    [System.Serializable]
    public struct MatchState
    {
        public int frame;
        public MatchPhase phase;
        public int phaseFrame;
        public int round;
        public int timer;
        public int hitstop;
        public int lastHitstop;
        public int flashOwner;
        public int flashFrames;
        public int winner;          // -1 平手, 0/1
        public int matchWinner;
        public bool timeUp;
        public bool perfect;
        public int slowmo;
        public int projSerial;
        public int lastAdv0, lastAdv1;           // 訓練模式：最近一次攻防的幀數差
        public MoveId lastAdvMove0, lastAdvMove1;
        public bool lastAdvHit0, lastAdvHit1;

        public StageId stage;
        public DetRandom rng;
        public int itemTimer;
        public int drinkTimer;          // 場上沒有能量飲料的累計幀數
        public int drinkCount;          // 本回合已出現幾罐
        public int itemBag;             // 道具抽籤袋：本輪已抽過的 itemPool 索引 (bit)，抽完一輪才重來；跨回合保留
        public int hazardTimer;
    }

    public enum EvType : byte
    {
        Hit, Block, JustGuard, Counter, Whiff, Launch, WallSplat, Knockdown,
        ThrowStart, ThrowHit, ThrowTech, OdBurst, SuperFlash,
        ProjectileSpawn, ProjectileHit, ProjectileClash, GuardBreak,
        Land, Jump, Dash, Sidestep,
        RoundStart, Fight, KO, TimeUp, Perfect,
        ItemSpawn, ItemPickup, ItemDrop, ItemBreak, ItemToss,
        Armor, Parry, FakeCry, Roar, Tattle, Dizzy,
        LegoSpawn, LegoStep, PropBreak, Reflect, EnergyDrink, RemotePause
    }

    /// <summary>模擬層發出的事件，表現層 (特效/音效/HUD) 只讀取事件，不反向影響模擬。</summary>
    public struct SimEvent
    {
        public EvType type;
        public int who;         // 事件主體 (攻擊方)
        public Vector3 pos;
        public int value;
        public int strength;
        public HitLevel level;
        public SimEvent(EvType t, int w, Vector3 p, int v = 0, int s = 0, HitLevel l = HitLevel.Mid)
        { type = t; who = w; pos = p; value = v; strength = s; level = l; }
    }

    public class SimOptions
    {
        public bool training;
        public bool infiniteMeter;
    }

    /// <summary>完整模擬快照 (Save/Load State)。</summary>
    public class SimSnapshot
    {
        public FighterState f0, f1;
        public Projectile[] proj = new Projectile[BattleSim.MaxProj];
        public MatchState match;
        public ItemState[] items = new ItemState[BattleSim.MaxItems];
        public TrapState[] traps = new TrapState[BattleSim.MaxTraps];
        public bool[] props = new bool[BattleSim.MaxProps];
        public InputBuffer in0 = new InputBuffer(), in1 = new InputBuffer();
    }
}
