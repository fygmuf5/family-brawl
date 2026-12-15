using UnityEngine;

namespace ApexStrike
{
    /// <summary>全域常數。所有時間單位皆為「幀」(60 FPS, 1F = 16.67ms)。</summary>
    public static class FC
    {
        public const int FPS = 60;
        public const float DT = 1f / FPS;

        // 輸入
        public const int InputHistory = 60;      // 輸入歷史 60 幀 (1 秒)
        public const int BufferWindow = 8;       // 收招前 8 幀內輸入可被暫存
        public const int CancelBuffer = 10;      // 取消 (連段) 的輸入寬容
        public const int JustGuardWindow = 3;    // 精準防禦：受擊前 1~3 幀

        // 數值
        public const int MaxHP = 1000;
        public const int MaxMeter = 1000;
        public const int OverdriveDuration = 600; // 10 秒
        public const int GuardGaugeMax = 1000;

        // 回合
        public const int RoundTimeFrames = 60 * FPS;
        public const int RoundsToWin = 2;
        public const int IntroFrames = 110;

        // 場地 (長方形房間)：X 方向半寬 ArenaApothem、Z 方向半深 ArenaHalfZ
        public const float ArenaApothem = 7.0f;
        public const float ArenaHalfZ = 5.0f;

        // 居家道具
        public const int FirstItemFrames = 240;     // 開打 4 秒後第一個道具
        public const int ItemIntervalFrames = 540;  // 之後每 9 秒
        public const int DrinkFirstFrames = 900;    // 能量飲料：每回合開打 15 秒後出現在場中央
        public const int DrinkPerRound = 2;         // 每回合最多 2 罐 (場上一次只有一罐)
        public const int DrinkRespawnFrames = 600;  // 第 1 罐喝掉 / 消失後，隔 10 秒出第 2 罐
        public const int DrinkLife = 900;           // 沒人撿，15 秒後消失
        public const int DrinkMeter = 400;            // 一罐回復 40% 能量 (MaxMeter = 1000)
        public const int RemotePauseFrames = 45;   // 遙控器暫停鍵：對手定住幀數
        public const int RemotePauseCost = 3;      // 每按一次暫停鍵消耗的遙控器耐久
        public const int LegoEventFrames = 840;     // 兒童房每 14 秒掉樂高
        public const int LegoLife = 480;
        public const float BodyRadius = 0.34f;   // 與牆壁的距離
        public const float PushRadius = 0.32f;   // Pushbox 半徑

        // 移動 (公尺/幀)
        public const float WalkFwd = 0.042f;
        public const float WalkBack = 0.034f;
        public const float DashDist = 1.5f;
        public const int DashFrames = 16;
        public const float BackstepDist = 1.3f;
        public const int BackstepFrames = 18;
        public const float SidestepDist = 1.15f;
        public const int SidestepFrames = 18;
        public const float Gravity = 0.0085f;
        public const float JuggleGravity = 0.0052f;  // 浮空受擊時的重力 (較輕，便於追擊)
        public const float JumpVy = 0.135f;
        public const float JumpVx = 0.05f;
        public const float StartDistance = 2.6f;
    }

    /// <summary>確定性亂數 (xorshift32)，狀態可序列化。</summary>
    [System.Serializable]
    public struct DetRandom
    {
        public uint s;
        public DetRandom(uint seed) { s = seed == 0 ? 0x9E3779B9u : seed; }
        public uint Next()
        {
            if (s == 0) s = 0x9E3779B9u;
            s ^= s << 13; s ^= s >> 17; s ^= s << 5;
            return s;
        }
        public float Value() => (Next() & 0xFFFFFF) / 16777216f;
        public int Range(int min, int maxExclusive) => maxExclusive <= min ? min : min + (int)(Next() % (uint)(maxExclusive - min));
        public bool Chance(float p) => Value() < p;
    }
}
