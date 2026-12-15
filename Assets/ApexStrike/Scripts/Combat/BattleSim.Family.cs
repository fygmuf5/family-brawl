using UnityEngine;

namespace ApexStrike
{
    /// <summary>
    /// 家庭大亂鬥擴充系統：居家道具 (拾取 / 武器 / 投擲)、能量飲料、樂高陷阱、可破壞家具、告狀 Debuff。
    /// (舊版「拿著遙控器持續回能量」已改成能量飲料：碰到立刻回能量後消失；遙控器改為一般輕型武器。)
    /// 全部在固定步長中確定性執行 (亂數來自 MatchState.rng)。
    /// </summary>
    public partial class BattleSim
    {
        public SimOptionsFamily Fam = new SimOptionsFamily();

        public class SimOptionsFamily
        {
            public bool randomItems = true;     // 教學模式會關閉 (也會一起關掉能量飲料)
            public bool energyDrink = true;
            public bool stageHazards = true;
        }

        void UpdateFamily()
        {
            bool fight = M.phase == MatchPhase.Fight;

            // ---- 道具生成 ----
            if (fight)
            {
                if (Fam.randomItems)
                {
                    M.itemTimer++;
                    if (M.itemTimer == FC.FirstItemFrames || (M.itemTimer > FC.FirstItemFrames && (M.itemTimer - FC.FirstItemFrames) % FC.ItemIntervalFrames == 0))
                    {
                        if (CountFloorWeapons() < 2)
                        {
                            var t = NextBagItem();
                            SpawnItem(t, RandomFreeSpot(), Items_Get(t).durability, 1200);
                        }
                    }
                }
                if (Fam.randomItems && Fam.energyDrink && M.drinkCount < FC.DrinkPerRound && !DrinkInPlay())
                {
                    M.drinkTimer++;
                    if (M.drinkTimer >= (M.drinkCount == 0 ? FC.DrinkFirstFrames : FC.DrinkRespawnFrames))
                    {
                        // 出現在場中央讓雙方搶；有人站在中央附近就改放空地
                        Vector3 p = Vector3.zero;
                        if (Geo.FlatDist(p, F[0].pos) < 1.4f || Geo.FlatDist(p, F[1].pos) < 1.4f) p = RandomFreeSpot();
                        if (SpawnItem(ItemType.EnergyDrink, p, 0, FC.DrinkLife) >= 0) { M.drinkTimer = 0; M.drinkCount++; }
                    }
                }
                if (Fam.stageHazards && StageData.legoEvent)
                {
                    M.hazardTimer++;
                    if (M.hazardTimer % FC.LegoEventFrames == 0)
                    {
                        // 兒童房：玩具箱倒了，樂高散落
                        SpawnTrap(-1, RandomFreeSpot(), -1);
                    }
                }
            }

            // ---- 地上的道具 ----
            for (int k = 0; k < MaxItems; k++)
            {
                ref var it = ref FloorItems[k];
                if (!it.active) continue;
                if (it.noPickup > 0) it.noPickup--;
                if (it.life > 0 && --it.life == 0) { it.active = false; continue; }
                if (!fight || it.noPickup > 0) continue;
                for (int i = 0; i < 2; i++)
                {
                    ref var s = ref F[i];
                    if (!CanPickup(s)) continue;
                    if (Geo.FlatDist(s.pos, it.pos) > 0.75f) continue;
                    var def = Items_Get(it.type);
                    if (def.consumable)
                    {
                        // 能量飲料：一碰到就喝掉 (手上有武器也可以)，不佔武器欄。爆氣中能量不會增加，留給對手搶
                        if (s.odFrames > 0) continue;
                        int before = s.meter;
                        AddMeter(i, def.meterGain);
                        it.active = false;
                        Events.Add(new SimEvent(EvType.EnergyDrink, i, it.pos, s.meter - before));
                        break;
                    }
                    if (s.weapon != ItemType.None) continue;
                    s.weapon = it.type;
                    s.weaponDur = it.durability > 0 ? it.durability : Items_Get(it.type).durability;
                    it.active = false;
                    Events.Add(new SimEvent(EvType.ItemPickup, i, it.pos, (int)it.type));
                    break;
                }
            }

            // ---- 樂高陷阱 ----
            for (int k = 0; k < MaxTraps; k++)
            {
                ref var tr = ref Traps[k];
                if (!tr.active) continue;
                if (--tr.life <= 0) { tr.active = false; continue; }
                if (!fight) continue;
                for (int i = 0; i < 2; i++)
                {
                    ref var s = ref F[i];
                    if (s.legoCooldown > 0 || s.Airborne) continue;
                    if (!(IsNeutral(s.state) || s.state == FState.Dash || s.state == FState.Backstep || s.state == FState.Sidestep || s.state == FState.Land)) continue;
                    if (Geo.FlatDist(s.pos, tr.pos) > tr.radius) continue;
                    // 踩到樂高：強制跳痛硬直 + 微量扣血 (赤腳加倍；寒流再加倍)
                    int dmg = EnvPct(s.Def.barefoot ? 27 : 18, Env.legoDamagePct);
                    s.hp -= dmg; if (s.hp <= 0 && !Opt.training) s.hp = 1;
                    s.lastHurtFrame = M.frame;
                    s.legoCooldown = 90;
                    SetState(ref s, FState.Hop);
                    s.stun = 26;
                    s.flash = 3;
                    Events.Add(new SimEvent(EvType.LegoStep, i, s.pos, dmg));
                }
            }

            // ---- 可破壞家具：被擊飛撞到 → 破碎 + 追擊窗口 ----
            var props = StageData.props;
            for (int k = 0; k < props.Length && k < MaxProps; k++)
            {
                if (PropBroken[k]) continue;
                for (int i = 0; i < 2; i++)
                {
                    ref var s = ref F[i];
                    bool flying = (s.state == FState.Juggle && Geo.Flat(s.vel).magnitude > 0.012f) ||
                                  (s.state == FState.Hitstun && s.pushRemain > 0.12f) ||
                                  (s.state == FState.Dizzy && s.pushRemain > 0.12f);
                    if (!flying) continue;
                    if (Geo.FlatDist(s.pos, props[k].Pos) > props[k].radius + 0.3f) continue;
                    PropBroken[k] = true;
                    Events.Add(new SimEvent(EvType.PropBreak, 1 - i, props[k].Pos + Vector3.up * 0.5f, k));
                    if (s.hp > 0 && !s.wallSplatUsed)
                    {
                        s.wallSplatUsed = true; s.wallSplatPending = false;
                        SetState(ref s, FState.WallSplat);
                        s.stun = 45; s.vel = Vector3.zero; s.pushRemain = 0;
                        s.pos.y = Mathf.Clamp(s.pos.y, 0f, 0.4f);
                        Vector3 n = Geo.Flat(s.pos - props[k].Pos);
                        if (n.sqrMagnitude > 1e-4f) s.facing = n.normalized;
                    }
                    break;
                }
            }
        }

        static ItemDef Items_Get(ItemType t) => ApexStrike.Items.Get(t);

        static bool CanPickup(in FighterState s)
        {
            return IsNeutral(s.state) || s.state == FState.Dash || s.state == FState.Backstep || s.state == FState.Sidestep;
        }

        int CountFloorWeapons()
        {
            int n = 0;
            for (int k = 0; k < MaxItems; k++) if (FloorItems[k].active && !Items_Get(FloorItems[k].type).consumable) n++;
            return n;
        }

        /// <summary>
        /// 抽下一個掉落道具 (抽籤袋：場景道具池裡每種都抽過一次才重新洗牌)。
        /// 這樣每種道具出現次數一樣多，不會連續掉同一種，也不會有道具一直等不到。
        /// </summary>
        public ItemType NextBagItem()
        {
            var pool = StageData.itemPool;
            int full = (1 << pool.Length) - 1;
            if ((M.itemBag & full) == full) M.itemBag = 0;
            int left = 0;
            for (int k = 0; k < pool.Length; k++) if ((M.itemBag & (1 << k)) == 0) left++;
            int pick = M.rng.Range(0, left);
            for (int k = 0; k < pool.Length; k++)
            {
                if ((M.itemBag & (1 << k)) != 0) continue;
                if (pick-- == 0) { M.itemBag |= 1 << k; return pool[k]; }
            }
            return pool[0];
        }

        bool DrinkInPlay()
        {
            for (int k = 0; k < MaxItems; k++) if (FloorItems[k].active && FloorItems[k].type == ItemType.EnergyDrink) return true;
            return false;
        }

        Vector3 RandomFreeSpot()
        {
            Vector3 p = Vector3.zero;
            for (int tries = 0; tries < 12; tries++)
            {
                p = new Vector3((M.rng.Value() * 2f - 1f) * (FC.ArenaApothem - 1.6f), 0, (M.rng.Value() * 2f - 1f) * (FC.ArenaHalfZ - 1.4f));
                if (Geo.FlatDist(p, F[0].pos) > 1.4f && Geo.FlatDist(p, F[1].pos) > 1.4f) break;
            }
            return p;
        }

        /// <summary>在地上放一個道具 (教學模式與測試也會呼叫)。</summary>
        public int SpawnItem(ItemType t, Vector3 pos, int durability, int life, int noPickup = 0)
        {
            for (int k = 0; k < MaxItems; k++)
            {
                if (FloorItems[k].active) continue;
                pos.y = 0;
                ClampArena(ref pos, out _);
                FloorItems[k] = new ItemState { active = true, type = t, pos = pos, durability = durability, life = life, noPickup = noPickup };
                Events.Add(new SimEvent(EvType.ItemSpawn, -1, pos, (int)t));
                return k;
            }
            return -1;
        }

        void DropWeapon(int i)
        {
            ref var s = ref F[i];
            if (s.weapon == ItemType.None) return;
            Vector3 p = s.pos + s.facing * 0.4f;
            SpawnItem(s.weapon, p, s.weaponDur, 900, 45);
            Events.Add(new SimEvent(EvType.ItemDrop, i, p, (int)s.weapon));
            s.weapon = ItemType.None; s.weaponDur = 0;
        }

        /// <summary>武器命中/被防時扣耐久，歸零損壞。</summary>
        void WearWeapon(int a, MoveData m, bool projectile)
        {
            if (projectile) return;
            ref var A = ref F[a];
            if (A.weapon == ItemType.None || Items_Get(A.weapon).attack != m.id) return;
            if (--A.weaponDur > 0) return;
            Events.Add(new SimEvent(EvType.ItemBreak, a, Skel[a].J[(int)Jt.HaR], (int)A.weapon));
            A.weapon = ItemType.None;
        }

        /// <summary>遙控器暫停鍵：每按一次扣耐久，用完就壞掉。</summary>
        void SpendRemote(int idx)
        {
            ref var s = ref F[idx];
            if (s.weapon != ItemType.Remote) return;
            s.weaponDur -= FC.RemotePauseCost;
            if (s.weaponDur > 0) return;
            Events.Add(new SimEvent(EvType.ItemBreak, idx, Skel[idx].J[(int)Jt.HaR], (int)s.weapon));
            s.weapon = ItemType.None; s.weaponDur = 0;
        }

        void TossWeapon(int idx)
        {
            ref var s = ref F[idx];
            if (s.weapon == ItemType.None) return;
            var t = s.weapon;
            s.weapon = ItemType.None; s.weaponDur = 0;
            SpawnProjectile(idx, Items_Get(t).attack, t);
            Events.Add(new SimEvent(EvType.ItemToss, idx, Skel[idx].J[(int)Jt.HaR], (int)t));
        }

        int CountTraps(int owner)
        {
            int n = 0;
            for (int k = 0; k < MaxTraps; k++) if (Traps[k].active && Traps[k].owner == owner) n++;
            return n;
        }

        public void SpawnTrap(int who, Vector3 pos, int owner)
        {
            pos.y = 0;
            ClampArena(ref pos, out _);
            int slot = -1, oldest = int.MaxValue;
            for (int k = 0; k < MaxTraps; k++)
            {
                if (!Traps[k].active) { slot = k; break; }
                if (Traps[k].life < oldest) { oldest = Traps[k].life; slot = k; }
            }
            Traps[slot] = new TrapState { active = true, pos = pos, radius = 0.75f, life = FC.LegoLife, owner = owner };
            Events.Add(new SimEvent(EvType.LegoSpawn, who < 0 ? -1 : who, pos));
        }

        /// <summary>哥哥「我要告狀！」：輪流給予「方向反轉」或「無法防禦」。</summary>
        void ApplyDebuff(int a)
        {
            ref var A = ref F[a];
            ref var D = ref F[1 - a];
            A.moveConnected = true;
            bool reverse = (A.attackSerial & 1) == 0;
            if (reverse) D.reverseFrames = 300;
            else D.noGuardFrames = 180;
            M.hitstop = Mathf.Max(M.hitstop, 6);
            Events.Add(new SimEvent(EvType.Tattle, a, Skel[1 - a].J[(int)Jt.Head], reverse ? 0 : 1));
        }
    }
}
