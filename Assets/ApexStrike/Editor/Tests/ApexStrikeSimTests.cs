using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ApexStrike.Tests
{
    /// <summary>
    /// 模擬核心自動化測試 (Window > General > Test Runner > EditMode)。
    /// 直接驅動確定性模擬，驗證幀數資料、攻防規則、連段、家庭大亂鬥角色/道具/陷阱與 AI。
    /// </summary>
    public class ApexStrikeSimTests
    {
        static BattleSim NewTraining(float dist, CharId p1 = CharId.Mom, CharId p2 = CharId.Mom, StageId stage = StageId.LivingRoom)
        {
            var s = new BattleSim();
            s.Opt.training = true; s.Opt.infiniteMeter = true;
            s.Chars[0] = p1; s.Chars[1] = p2; s.Stage = stage;
            s.Fam.randomItems = false; s.Fam.stageHazards = false;
            s.NewMatch();
            s.F[0].pos = new Vector3(-dist / 2, 0, 0);
            s.F[1].pos = new Vector3(dist / 2, 0, 0);
            s.BuildSkeletons();
            for (int i = 0; i < 5; i++) s.Tick(InputBits.None, InputBits.None);
            return s;
        }

        static List<SimEvent> Run(BattleSim s, int n, Func<int, InputBits> a, Func<int, InputBits> b)
        {
            var log = new List<SimEvent>();
            for (int i = 0; i < n; i++) { s.Tick(a(i), b(i)); log.AddRange(s.Events); }
            return log;
        }

        static int Count(List<SimEvent> l, EvType t, int who = -2)
        {
            int c = 0; foreach (var e in l) if (e.type == t && (who == -2 || e.who == who)) c++; return c;
        }

        static InputBuffer Feed(params (InputBits b, int n)[] seq)
        {
            var buf = new InputBuffer(); int f = 0;
            for (int k = 0; k < 10; k++) buf.Push(InputBits.None, ++f);
            foreach (var (b, n) in seq) for (int i = 0; i < n; i++) buf.Push(b, ++f);
            return buf;
        }

        // 指令輸入巨集
        const InputBits D = InputBits.Down, Fw = InputBits.Forward, Bk = InputBits.Back, N = InputBits.None;
        static Func<int, InputBits> QCF(InputBits btn, int start = 0) => i => i - start < 0 ? N : i - start < 2 ? D : i - start < 4 ? D | Fw : i - start < 6 ? Fw | btn : N;
        static Func<int, InputBits> QCB(InputBits btn, int start = 0) => i => i - start < 0 ? N : i - start < 2 ? D : i - start < 4 ? D | Bk : i - start < 6 ? Bk | btn : N;
        static Func<int, InputBits> Tap(InputBits b, int at = 0) => i => (i >= at && i < at + 2) ? b : N;

        // ------------------------------------------------------------ 指令解析
        [Test]
        public void CommandParser()
        {
            var RP = InputBits.RP;
            Assert.IsTrue(Cmd.QCF(Feed((D, 2), (D | Fw, 2), (Fw | RP, 1)), 0), "236");
            Assert.IsFalse(Cmd.DP(Feed((D, 2), (D | Fw, 2), (Fw | RP, 1)), 0), "236 不應判成 623");
            Assert.IsTrue(Cmd.DP(Feed((Fw, 2), (D, 2), (D | Fw | RP, 1)), 0), "623");
            Assert.IsTrue(Cmd.DP(Feed((Fw, 2), (Fw | D, 2), (D, 2), (D | Fw | RP, 1)), 0), "623 鍵盤滾動");
            Assert.IsTrue(Cmd.DP(Feed((Fw, 3), (D, 3), (D | Fw, 3), (Fw | RP, 2)), 0), "623 結尾回到 →");
            Assert.IsTrue(Cmd.QCB(Feed((D, 2), (D | Bk, 2), (Bk | InputBits.RK, 1)), 0), "214");
            Assert.IsFalse(Cmd.QCF(Feed((D, 2), (N, 20), (Fw | RP, 1)), 0), "過慢的 236 應失敗");
            Assert.IsTrue(Cmd.DoubleTap(Feed((Fw, 2), (N, 3), (Fw, 1)), Fw), "66");
        }

        // ------------------------------------------------------------ 幀數資料：實測 = 規格 (標準體型)
        static readonly object[] FrameCases =
        {
            new object[] { MoveId.Jab, InputBits.LP }, new object[] { MoveId.Straight, InputBits.RP },
            new object[] { MoveId.MidKick, InputBits.LK }, new object[] { MoveId.DLp, D | InputBits.LP },
            new object[] { MoveId.DRp, D | InputBits.RP }, new object[] { MoveId.DLk, D | InputBits.LK },
            new object[] { MoveId.FLk, Fw | InputBits.LK }, new object[] { MoveId.FRp, Fw | InputBits.RP },
            new object[] { MoveId.BRp, Bk | InputBits.RP }, new object[] { MoveId.HighKick, InputBits.RK },
            new object[] { MoveId.FRk, Fw | InputBits.RK }, new object[] { MoveId.DRk, D | InputBits.RK },
        };

        [TestCaseSource(nameof(FrameCases))]
        public void FrameAdvantageMatchesSpec(MoveId id, InputBits press)
        {
            var m = MoveList.Get(id);
            foreach (bool block in new[] { false, true })
            {
                if (!block && m.effect != HitEffect.Normal) continue;
                var s = NewTraining(0.95f);
                InputBits guard = block ? (m.level == HitLevel.Low ? D | InputBits.Guard : InputBits.Guard) : N;
                for (int i = 0; i < 5; i++) s.Tick(N, guard);
                int hitTick = -1, aFree = -1, dFree = -1, start = -1;
                for (int i = 0; i < 150 && (aFree < 0 || dFree < 0); i++)
                {
                    s.Tick(i < 2 ? press : N, guard);
                    if (i == 0) start = s.M.frame;
                    foreach (var e in s.Events) if ((e.type == EvType.Hit || e.type == EvType.Block) && e.who == 0 && hitTick < 0) hitTick = s.M.frame;
                    if (hitTick > 0 && s.M.hitstop == 0)
                    {
                        if (aFree < 0 && BattleSim.IsNeutral(s.F[0].state)) aFree = s.M.frame;
                        if (dFree < 0 && BattleSim.IsNeutral(s.F[1].state)) dFree = s.M.frame;
                    }
                }
                Assert.Greater(hitTick, 0, $"{id} 未接觸");
                if (!m.sweep) Assert.AreEqual(m.startup, hitTick - start + 1, $"{id} 發生幀");
                Assert.AreEqual(block ? m.onBlock : m.onHit, dFree - aFree, $"{id} {(block ? "防禦" : "命中")} 幀數差");
            }
        }

        // ------------------------------------------------------------ 攻防規則
        static (int hits, int blocks) Exchange(float dist, InputBits atk, Func<int, InputBits> def, int frames = 60, CharId p1 = CharId.Mom, CharId p2 = CharId.Mom)
        {
            var s = NewTraining(dist, p1, p2);
            var log = Run(s, frames, i => i < 2 ? atk : N, def);
            return (Count(log, EvType.Hit, 0), Count(log, EvType.Block, 0) + Count(log, EvType.JustGuard, 0));
        }

        [Test]
        public void GuardAndHeightRules()
        {
            Assert.AreEqual(0, Exchange(0.95f, InputBits.LP, i => D).hits, "蹲下閃上段");
            Assert.AreEqual(1, Exchange(0.95f, InputBits.RP, i => D | InputBits.Guard).hits, "蹲防被中段打中");
            Assert.AreEqual(1, Exchange(0.95f, D | InputBits.LK, i => InputBits.Guard).hits, "站防被下段打中");
            Assert.AreEqual(1, Exchange(0.95f, D | InputBits.LK, i => D | InputBits.Guard).blocks, "蹲防擋下段");
            Assert.AreEqual(1, Exchange(0.95f, InputBits.LP, i => InputBits.Guard).blocks, "站防擋上段");
            Assert.AreEqual(1, Exchange(0.95f, InputBits.RP, i => i >= 9 ? Bk : N).blocks, "按後防禦");
        }

        [Test]
        public void SidestepEvadesLinearButNotTracking()
        {
            var r = Exchange(1.0f, InputBits.RP, Tap(InputBits.SideUp));
            Assert.AreEqual(0, r.hits + r.blocks, "側移閃過直線攻擊");
            Assert.AreEqual(1, Exchange(1.0f, Bk | InputBits.RP, Tap(InputBits.SideUp)).hits, "追蹤技抓側移");
        }

        [Test]
        public void JustGuard()
        {
            var s = NewTraining(0.95f);
            var log = Run(s, 60, Tap(InputBits.RP), i => i >= 9 ? InputBits.Guard : N);
            Assert.AreEqual(1, Count(log, EvType.JustGuard), "受擊前 2 幀按防禦 = 精準防禦");
            s = NewTraining(0.95f);
            log = Run(s, 60, Tap(InputBits.RP), i => i >= 2 ? InputBits.Guard : N);
            Assert.AreEqual(0, Count(log, EvType.JustGuard));
            Assert.AreEqual(1, Count(log, EvType.Block));
        }

        [Test]
        public void ThrowsAndTech()
        {
            var s = NewTraining(0.8f);
            Assert.AreEqual(1, Count(Run(s, 80, Tap(InputBits.Throw), i => InputBits.Guard), EvType.ThrowHit), "投技無視防禦");
            s = NewTraining(0.8f);
            var log = Run(s, 80, Tap(InputBits.Throw), Tap(InputBits.Throw, 15));
            Assert.AreEqual(1, Count(log, EvType.ThrowTech), "拆投");
            s = NewTraining(0.8f);
            Assert.AreEqual(0, Count(Run(s, 80, Tap(InputBits.Throw), i => D), EvType.ThrowStart), "蹲下閃投");
        }

        [Test]
        public void ComboStringAndSpecialCancel()
        {
            var s = NewTraining(0.9f);
            var log = Run(s, 120, i => (i % 6 < 2 && i < 30) ? (i < 12 ? InputBits.LP : InputBits.RP) : N, i => N);
            Assert.GreaterOrEqual(Count(log, EvType.Hit, 0), 3, "輕拳,輕拳,重拳 連段");
            s = NewTraining(0.9f);
            var roar = QCB(InputBits.RP, 14);
            log = Run(s, 140, i => i < 2 ? InputBits.RP : roar(i), i => N);
            Assert.AreEqual(2, Count(log, EvType.Hit, 0), "直拳取消接河東獅吼");
            Assert.AreEqual(1, Count(log, EvType.Dizzy), "獅吼造成暈眩");
        }

        [Test]
        public void WallSplatAndOverdrive()
        {
            var s = NewTraining(0.95f);
            s.F[0].pos = new Vector3(FC.ArenaApothem - 2.2f, 0, 0);
            s.F[1].pos = new Vector3(FC.ArenaApothem - 1.25f, 0, 0);
            Assert.AreEqual(1, Count(Run(s, 90, Tap(Fw | InputBits.RP), i => N), EvType.WallSplat), "撞牆");

            s = NewTraining(4f);
            Assert.AreEqual(1, Count(Run(s, 90, QCF(InputBits.RP), i => N), EvType.ProjectileHit), "媽媽拖鞋飛鏢");

            s = NewTraining(1.5f);
            var log = Run(s, 60, Tap(InputBits.Overdrive), i => N);
            Assert.AreEqual(1, Count(log, EvType.OdBurst));
            Assert.Greater(s.F[0].odFrames, 0);
            log = Run(s, 150, Tap(InputBits.Overdrive), i => InputBits.Guard);
            Assert.AreEqual(1, Count(log, EvType.SuperFlash), "爆氣中超必殺");
        }

        // ------------------------------------------------------------ 角色差異
        [Test]
        public void YoungerSiblingDodgesHighJab()
        {
            Assert.AreEqual(0, Exchange(0.9f, InputBits.LP, i => N, 60, CharId.Mom, CharId.YoungerSibling).hits, "弟弟矮小：輕拳打不到");
            Assert.AreEqual(1, Exchange(0.9f, InputBits.LK, i => N, 60, CharId.Mom, CharId.YoungerSibling).hits, "中段踢打得到弟弟");
        }

        [Test]
        public void DadSuperArmorAbsorbsLightHits()
        {
            var s = NewTraining(0.95f, CharId.Mom, CharId.Dad);
            // 爸爸出迴旋踢 (霸體)，媽媽同時輕拳 → 爸爸不中斷，迴旋踢打中媽媽
            var log = Run(s, 60, Tap(InputBits.LP, 4), Tap(InputBits.RK));
            Assert.AreEqual(1, Count(log, EvType.Armor), "霸體吸收輕攻擊");
            Assert.AreEqual(1, Count(log, EvType.Hit, 1), "爸爸的迴旋踢照樣打中");
            // 重拳已不帶霸體 (平衡調整)
            s = NewTraining(0.95f, CharId.Mom, CharId.Dad);
            log = Run(s, 60, Tap(InputBits.LP, 2), Tap(InputBits.RP));
            Assert.AreEqual(0, Count(log, EvType.Armor), "重拳沒有霸體");
        }

        [Test]
        public void DadParryCountersAttack()
        {
            var s = NewTraining(1.0f, CharId.Mom, CharId.Dad);
            var log = Run(s, 90, Tap(InputBits.RP, 4), QCB(InputBits.LP));
            Assert.AreEqual(1, Count(log, EvType.Parry), "反擊架式成立");
            Assert.AreEqual(1, Count(log, EvType.Hit, 1), "反擊巴掌命中");
            Assert.AreEqual(0, Count(log, EvType.Hit, 0), "媽媽的攻擊被吃掉");
        }

        [Test]
        public void YoungerFakeCryStunsAttacker()
        {
            var s = NewTraining(1.0f, CharId.Mom, CharId.YoungerSibling);
            var log = Run(s, 60, Tap(InputBits.LK, 6), QCB(InputBits.LK));
            Assert.AreEqual(1, Count(log, EvType.FakeCry), "假哭大法觸發");
            Assert.AreEqual(FState.Dizzy, s.F[0].state, "攻擊者被震暈");
        }

        [Test]
        public void OlderSiblingTattleAndGrab()
        {
            var s = NewTraining(1.2f, CharId.OlderSibling, CharId.Mom);
            var log = Run(s, 50, QCB(InputBits.LP), i => N);
            Assert.AreEqual(1, Count(log, EvType.Tattle), "告狀命中");
            Assert.IsTrue(s.F[1].reverseFrames > 0 || s.F[1].noGuardFrames > 0, "給予 Debuff");

            // 方向反轉：按「前」反而後退
            s = NewTraining(1.2f, CharId.OlderSibling, CharId.Mom);
            s.F[1].reverseFrames = 120;
            float d0 = Geo.FlatDist(s.F[0].pos, s.F[1].pos);
            Run(s, 20, i => N, i => Fw);
            Assert.Greater(Geo.FlatDist(s.F[0].pos, s.F[1].pos), d0, "方向反轉生效");

            // 投技範圍：哥哥 1.3m 抓得到，媽媽抓不到
            s = NewTraining(1.3f, CharId.OlderSibling, CharId.Mom);
            Assert.AreEqual(1, Count(Run(s, 80, Tap(InputBits.Throw), i => N), EvType.ThrowStart), "哥哥投技範圍大");
            s = NewTraining(1.3f, CharId.Mom, CharId.Mom);
            Assert.AreEqual(0, Count(Run(s, 80, Tap(InputBits.Throw), i => N), EvType.ThrowStart), "媽媽 1.3m 抓不到");

            // 指令投無法拆
            s = NewTraining(1.1f, CharId.OlderSibling, CharId.Mom);
            log = Run(s, 90, QCF(InputBits.LP), Tap(InputBits.Throw, 14));
            Assert.AreEqual(0, Count(log, EvType.ThrowTech), "指令投無法拆投");
            Assert.AreEqual(1, Count(log, EvType.ThrowHit), "指令投成功");
        }

        // ------------------------------------------------------------ 居家道具
        [Test]
        public void PickupPillowAttackAndDurability()
        {
            var s = NewTraining(1.6f);
            s.SpawnItem(ItemType.Pillow, s.F[0].pos + Vector3.right * 0.4f, 0, 0);
            Run(s, 30, i => Fw, i => N);
            Assert.AreEqual(ItemType.Pillow, s.F[0].weapon, "走過去撿起抱枕");
            int dur = s.F[0].weaponDur;
            float d0 = Geo.FlatDist(s.F[0].pos, s.F[1].pos);
            var log = Run(s, 60, Tap(InputBits.LP), i => N);
            Assert.AreEqual(1, Count(log, EvType.Hit, 0), "抱枕攻擊命中");
            Assert.Greater(Geo.FlatDist(s.F[0].pos, s.F[1].pos), d0 + 1.5f, "抱枕擊退距離大");
            Assert.AreEqual(dur - 1, s.F[0].weaponDur, "耐久減少");
        }

        [Test]
        public void TossSlipperAndPanReflect()
        {
            var s = NewTraining(3.5f);
            s.F[0].weapon = ItemType.Slipper; s.F[0].weaponDur = 8;
            var log = Run(s, 80, Tap(InputBits.Throw), i => N);
            Assert.AreEqual(1, Count(log, EvType.ItemToss), "丟出拖鞋");
            Assert.AreEqual(1, Count(log, EvType.ProjectileHit, 0), "拖鞋命中");
            Assert.AreEqual(ItemType.None, s.F[0].weapon);

            // 平底鍋反彈：2P 丟拖鞋飛鏢，1P 揮平底鍋
            s = NewTraining(3.5f);
            s.F[0].weapon = ItemType.Pan; s.F[0].weaponDur = 6;
            log = new List<SimEvent>();
            var qcf = QCF(InputBits.RP);
            int swingAt = -1;
            for (int i = 0; i < 100; i++)
            {
                // 飛鏢接近到 2.6m 內時揮平底鍋
                if (swingAt < 0)
                    foreach (var pr in s.Proj)
                        if (pr.active && pr.owner == 1 && Geo.FlatDist(pr.pos, s.F[0].pos) < 2.6f) swingAt = i;
                s.Tick(swingAt >= 0 && i - swingAt < 2 ? InputBits.LP : N, qcf(i));
                log.AddRange(s.Events);
            }
            Assert.AreEqual(1, Count(log, EvType.Reflect), "平底鍋反彈飛行道具");
            Assert.AreEqual(1, Count(log, EvType.ProjectileHit, 0), "反彈後打中丟出的人");
        }

        [Test]
        public void ChairGuardCrushAndBreaks()
        {
            var s = NewTraining(1.0f);
            s.F[0].weapon = ItemType.Chair; s.F[0].weaponDur = 3;
            var log = Run(s, 80, Tap(InputBits.RP), i => InputBits.Guard);
            Assert.AreEqual(1, Count(log, EvType.GuardBreak), "折疊椅強制破防");
            Assert.AreEqual(2, s.F[0].weaponDur);
            s.F[0].weaponDur = 1;
            s.F[0].pos = s.F[1].pos - Vector3.right * 1.0f;
            log = Run(s, 80, Tap(InputBits.RP), i => N);
            Assert.AreEqual(1, Count(log, EvType.ItemBreak), "耐久用完就壞");
            Assert.AreEqual(ItemType.None, s.F[0].weapon);
        }

        [Test]
        public void RemoteIsLightWeapon()
        {
            // 數位孿生版本：移除遙控器爭奪 (不再自動回能量)，遙控器改為一般輕型武器
            var s = NewTraining(1.0f);
            s.Opt.infiniteMeter = false;
            s.F[0].meter = 0;
            s.SpawnItem(ItemType.Remote, s.F[0].pos, 0, 0);
            Run(s, 30, i => N, i => N);
            Assert.AreEqual(ItemType.Remote, s.F[0].weapon, "撿到遙控器 = 拿武器");
            Assert.AreEqual(0, s.F[0].meter, "不再自動回能量");
            var log = Run(s, 30, Tap(InputBits.LP), i => N);
            Assert.AreEqual(1, Count(log, EvType.Hit, 0), "遙控器敲頭命中");
            Assert.IsTrue(BattleSim.IsLightWeaponMove(MoveId.WRemote));
            foreach (var st in new[] { StageId.LivingRoom, StageId.Kitchen, StageId.KidsRoom, StageId.MCUCourt })
                CollectionAssert.Contains(Stages.Get(st).itemPool, ItemType.Remote, "每個場景都會出現遙控器");
        }

        [Test]
        public void RemotePauseFreezesOpponent()
        {
            // 遙控器重拳 = 暫停鍵：紅外線命中後對手定住、不扣血，消耗遙控器耐久
            var s = NewTraining(3.0f);
            s.F[0].weapon = ItemType.Remote; s.F[0].weaponDur = 7;
            int hp = s.F[1].hp;
            var log = Run(s, 30, Tap(InputBits.RP), i => N);
            Assert.AreEqual(1, Count(log, EvType.RemotePause, 0), "紅外線命中");
            Assert.AreEqual(FState.Dizzy, s.F[1].state, "對手被暫停定住");
            Assert.AreEqual(hp, s.F[1].hp, "暫停鍵不扣血");
            Assert.AreEqual(7 - FC.RemotePauseCost, s.F[0].weaponDur, "每按一次扣耐久");
            Assert.AreEqual(ItemType.Remote, s.F[0].weapon, "遙控器還在手上");
            // 耐久不夠時按完就壞掉
            var s2 = NewTraining(3.0f);
            s2.F[0].weapon = ItemType.Remote; s2.F[0].weaponDur = 2;
            var log2 = Run(s2, 30, Tap(InputBits.RP), i => N);
            Assert.AreEqual(ItemType.None, s2.F[0].weapon, "耐久用完遙控器壞掉");
            Assert.AreEqual(1, Count(log2, EvType.ItemBreak, 0));
            // 輕拳仍是原本的敲頭
            var s3 = NewTraining(1.0f);
            s3.F[0].weapon = ItemType.Remote; s3.F[0].weaponDur = 7;
            var log3 = Run(s3, 30, Tap(InputBits.LP), i => N);
            Assert.AreEqual(1, Count(log3, EvType.Hit, 0), "輕拳敲頭");
            Assert.AreEqual(0, Count(log3, EvType.RemotePause, 0));
        }

        [Test]
        public void RemotePauseCanBeBlocked()
        {
            var s = NewTraining(3.0f);
            s.F[0].weapon = ItemType.Remote; s.F[0].weaponDur = 7;
            var log = Run(s, 30, Tap(InputBits.RP), i => InputBits.Guard);
            Assert.AreEqual(0, Count(log, EvType.RemotePause, 0), "防禦住就不會被暫停");
            Assert.AreNotEqual(FState.Dizzy, s.F[1].state);
        }

        [Test]
        public void EnergyDrinkIsOneShotMeterPickup()
        {
            // 能量飲料：碰到立刻回能量、罐子消失、不佔武器欄 (取代舊版拿著遙控器持續回能量)
            var s = NewTraining(1.0f);
            s.Opt.infiniteMeter = false;
            s.F[0].meter = 0;
            s.F[0].weapon = ItemType.Slipper; s.F[0].weaponDur = 5;
            s.SpawnItem(ItemType.EnergyDrink, s.F[0].pos, 0, FC.DrinkLife);
            var log = Run(s, 10, i => N, i => N);
            Assert.AreEqual(1, Count(log, EvType.EnergyDrink, 0), "碰到就喝掉");
            Assert.AreEqual(FC.DrinkMeter, s.F[0].meter, "一次回復固定能量");
            Assert.AreEqual(ItemType.Slipper, s.F[0].weapon, "手上的武器不受影響");
            foreach (var it in s.FloorItems) Assert.IsFalse(it.active && it.type == ItemType.EnergyDrink, "喝完罐子消失");
            Run(s, 120, i => N, i => N);
            Assert.AreEqual(FC.DrinkMeter, s.F[0].meter, "不會持續回能量");
            Assert.IsTrue(Items.Get(ItemType.EnergyDrink).consumable);
        }

        [Test]
        public void GuideShowsKeysForBothPlayers()
        {
            Assert.AreEqual("S、S+D、D + I", Guide.Keys1P("↓↘→+重拳"));
            Assert.AreEqual("↓、↓+←、← + 5", Guide.Keys2P("↓↘→+重拳"), "2P 面向左，前 = ←");
            Assert.AreEqual("4 ▶ 4 ▶ 2", Guide.Keys2P("輕拳 ▶ 輕拳 ▶ 重腳"));

            // 說明上的按鍵要和實際的按鍵設定一致
            string Num(UnityEngine.InputSystem.Key k) => k.ToString().Replace("Numpad", "");
            var a = Schemes.P1; var b = Schemes.P2;
            var keys = new[] { (a.lp, b.lp), (a.rp, b.rp), (a.lk, b.lk), (a.rk, b.rk), (a.guard, b.guard), (a.thr, b.thr), (a.od, b.od) };
            for (int i = 0; i < keys.Length; i++)
            {
                Assert.AreEqual(keys[i].Item1.ToString(), Guide.KeyTable[i + 1].p1);
                Assert.AreEqual(Num(keys[i].Item2), Guide.KeyTable[i + 1].p2);
            }
            foreach (var page in Guide.Pages)
                foreach (var it in page.items)
                    if (it.kind == GuideKind.Combo) Assert.AreNotEqual(it.b, Guide.Keys2P(it.b), it.a);
        }

        [Test]
        public void DisplaySizeListsAreSane()
        {
            var native = new Vector2Int(2560, 1440);
            var win = DisplaySettings.WindowSizes(native, new Vector2Int(1500, 800));
            Assert.Contains(new Vector2Int(1280, 720), win);
            Assert.Contains(new Vector2Int(1920, 1080), win);
            Assert.Contains(new Vector2Int(1500, 800), win, "手動拉過的視窗大小也要在清單裡");
            Assert.IsFalse(win.Contains(native), "視窗不能和螢幕一樣大 (標題列會放不下)");
            Assert.AreEqual(new Vector2Int(1920, 1080), DisplaySettings.DefaultWindow(native));
            Assert.Greater(DisplaySettings.WindowSizes(new Vector2Int(1024, 600), default).Count, 0, "小螢幕也不能是空清單");

            var full = DisplaySettings.FullSizes(new[]
            {
                new Vector2Int(640, 480), new Vector2Int(1920, 1080), new Vector2Int(1920, 1080), new Vector2Int(3840, 2160)
            }, native);
            Assert.AreEqual(2, full.Count, "去掉重複、太小、超過螢幕的，並補上原生解析度");
            Assert.AreEqual(native, DisplaySettings.Step(full, new Vector2Int(1920, 1080), 1));
            Assert.AreEqual(native, DisplaySettings.Step(full, new Vector2Int(1920, 1080), -1), "頭尾相接");

            Assert.IsTrue(DisplaySettings.TryParseSize("1600x900", out var v));
            Assert.AreEqual(new Vector2Int(1600, 900), v);
            Assert.IsFalse(DisplaySettings.TryParseSize("abc", out _));
        }

        [Test]
        public void EnergyDrinkAtMostTwicePerRound()
        {
            // 每回合最多 2 罐 (開打 15 秒後第 1 罐，消失後隔 10 秒第 2 罐)，之後本回合不再補
            var s = NewTraining(3.0f);
            s.Fam.randomItems = true;
            s.Fam.energyDrink = true;
            int drinks = 0, maxOnFloor = 0, firstAt = -1;
            for (int f = 0; f < FC.DrinkFirstFrames + FC.DrinkLife + FC.DrinkRespawnFrames * 3; f++)
            {
                s.Tick(N, N);
                foreach (var e in s.Events)
                    if (e.type == EvType.ItemSpawn && (ItemType)e.value == ItemType.EnergyDrink) { drinks++; if (firstAt < 0) firstAt = f; }
                int n = 0; foreach (var it in s.FloorItems) if (it.active && it.type == ItemType.EnergyDrink) n++;
                maxOnFloor = Mathf.Max(maxOnFloor, n);
            }
            Assert.AreEqual(2, drinks, "每回合最多 2 罐");
            Assert.AreEqual(1, maxOnFloor, "場上一次只有一罐");
            Assert.GreaterOrEqual(firstAt, FC.DrinkFirstFrames - 2, "開打 15 秒後才出現");
        }

        [Test]
        public void ItemDropsAreBalanced()
        {
            // 抽籤袋：每個場景的道具池裡每種都抽過一次才重抽 → 各道具出現次數一樣多
            foreach (var st in new[] { StageId.LivingRoom, StageId.Kitchen, StageId.KidsRoom, StageId.MCUCourt })
            {
                var s = NewTraining(3.0f, CharId.Mom, CharId.Mom, st);
                var pool = Stages.Get(st).itemPool;
                CollectionAssert.AllItemsAreUnique(pool, st + " 道具池不重複 (每種機率相同)");
                var count = new System.Collections.Generic.Dictionary<ItemType, int>();
                int rounds = 4;
                for (int k = 0; k < pool.Length * rounds; k++)
                {
                    var t = s.NextBagItem();
                    count[t] = count.TryGetValue(t, out var c) ? c + 1 : 1;
                }
                foreach (var t in pool) Assert.AreEqual(rounds, count[t], st + " " + t + " 出現次數");
                CollectionAssert.Contains(pool, ItemType.Chair, st + " 有折疊椅");
                CollectionAssert.Contains(pool, ItemType.Broom, st + " 有掃把");
            }
        }

        [Test]
        public void LegoTrapHurtsAndBarefootTakesMore()
        {
            var s = NewTraining(2.0f, CharId.Mom, CharId.YoungerSibling);
            s.SpawnTrap(-1, s.F[0].pos, -1);
            s.SpawnTrap(-1, s.F[1].pos, -1);
            int h0 = s.F[0].hp, h1 = s.F[1].hp;
            var log = Run(s, 3, i => N, i => N);
            Assert.AreEqual(2, Count(log, EvType.LegoStep), "踩到樂高");
            Assert.AreEqual(FState.Hop, s.F[0].state);
            Assert.Greater(h1 - s.F[1].hp, h0 - s.F[0].hp, "赤腳的弟弟痛更多");

            s = NewTraining(3f, CharId.YoungerSibling, CharId.Mom);
            log = Run(s, 60, QCF(InputBits.RK), i => N);
            Assert.AreEqual(1, Count(log, EvType.LegoSpawn), "弟弟撒樂高");
        }

        [Test]
        public void JabNeverHitsSmallCharacters()
        {
            CharId[] adults = { CharId.Mom, CharId.Dad, CharId.OlderSibling, CharId.OlderSister };
            CharId[] kids = { CharId.YoungerSibling, CharId.YoungerSister };
            foreach (var ad in adults)
                foreach (var kid in kids)
                    foreach (float dist in new[] { 0.7f, 0.85f, 1.0f, 1.2f })
                    {
                        // 連打輕拳 2 秒 (每 6 幀按一次)，矮個子站著/走路/防禦都打不到
                        foreach (var kidInput in new Func<int, InputBits>[] { i => N, i => (i / 20) % 2 == 0 ? Fw : Bk, i => InputBits.Guard })
                        {
                            var s = NewTraining(dist, ad, kid);
                            var log = Run(s, 120, i => i % 6 < 2 ? InputBits.LP : N, kidInput);
                            Assert.AreEqual(0, Count(log, EvType.Hit, 0) + Count(log, EvType.Block, 0), $"{Roster.Get(ad).name} 的輕拳不應打到 {Roster.Get(kid).name} (距離 {dist})");
                        }
                    }
            // 矮個子之間互打照樣打得到
            var t = NewTraining(0.8f, CharId.YoungerSibling, CharId.YoungerSister);
            Assert.Greater(Count(Run(t, 60, i => i % 6 < 2 ? InputBits.LP : N, i => N), EvType.Hit, 0), 0, "弟弟的輕拳打得到妹妹");
        }

        [Test]
        public void AllCharactersSameHp()
        {
            foreach (var d in Roster.All) Assert.AreEqual(FC.MaxHP, d.maxHp, d.name + " 血量必須與其他角色相同");
        }

        [Test]
        public void MomEarPullRush()
        {
            var s = NewTraining(2.0f, CharId.Mom, CharId.Mom);
            var log = Run(s, 50, QCF(InputBits.LP), i => N);
            Assert.AreEqual(1, Count(log, EvType.Hit, 0), "擰耳朵突進命中");
        }

        [Test]
        public void SistersSpecials()
        {
            // 姊姊：自拍閃光 (↓↘→+重拳) 命中暈眩
            var s = NewTraining(1.2f, CharId.OlderSister, CharId.Mom);
            var log = Run(s, 40, QCF(InputBits.RP), i => N);
            Assert.AreEqual(1, Count(log, EvType.Roar, 0), "自拍閃光發動");
            Assert.AreEqual(1, Count(log, EvType.Hit, 0), "自拍閃光命中");
            // 姊姊：甩髮旋風 (↓↙←+重腳) 突進擊倒
            s = NewTraining(1.8f, CharId.OlderSister, CharId.Mom);
            log = Run(s, 50, QCB(InputBits.RK), i => N);
            Assert.AreEqual(1, Count(log, EvType.Hit, 0), "甩髮旋風命中");
            // 妹妹：丟娃娃 (↓↘→+重拳) 飛行道具，外觀是抱枕/娃娃
            s = NewTraining(3.5f, CharId.YoungerSister, CharId.Mom);
            log = Run(s, 90, QCF(InputBits.RP), i => N);
            Assert.AreEqual(1, Count(log, EvType.ProjectileSpawn, 0), "丟出娃娃");
            Assert.AreEqual(1, Count(log, EvType.Hit, 0), "娃娃命中");
            // 妹妹個子矮：輕拳打不到
            Assert.AreEqual(0, Exchange(0.9f, InputBits.LP, i => N, 60, CharId.Mom, CharId.YoungerSister).hits, "妹妹矮小：輕拳打不到");
        }

        [Test]
        public void KnockIntoFurnitureBreaksIt()
        {
            var s = NewTraining(1.0f);
            var prop = Stages.Get(StageId.LivingRoom).props[0];  // 沙發
            s.F[1].pos = prop.Pos + new Vector3(0, 0, -1.25f);
            s.F[0].pos = s.F[1].pos + new Vector3(0, 0, -0.95f);
            s.F[0].weapon = ItemType.Pillow; s.F[0].weaponDur = 8;
            s.BuildSkeletons();
            var log = Run(s, 60, Tap(InputBits.LP, 1), i => N);
            Assert.AreEqual(1, Count(log, EvType.PropBreak), "撞壞家具");
            Assert.IsTrue(s.PropBroken[0]);
        }

        // ------------------------------------------------------------ AI
        static (int winner, int frames, BattleSim sim) CpuMatch(int l0, int l1, uint seed, CharId c0 = CharId.Mom, CharId c1 = CharId.Mom, StageId st = StageId.LivingRoom)
        {
            var s = new BattleSim();
            var a = new AIController(l0, seed);
            var b = new AIController(l1, seed * 31 + 7);
            s.DamagePct[0] = a.P.damagePct; s.DamagePct[1] = b.P.damagePct;
            s.Chars[0] = c0; s.Chars[1] = c1; s.Stage = st; s.Seed = seed;
            s.NewMatch();
            for (int f = 0; f < 60 * 60 * 6; f++)
            {
                if (s.M.slowmo > 0) s.M.slowmo--;
                s.Tick(a.Poll(s, 0), b.Poll(s, 1));
                for (int i = 0; i < 2; i++)
                {
                    var st2 = s.F[i].state;
                    if (!BattleSim.IsNeutral(st2) && st2 != FState.Intro && st2 != FState.KO && st2 != FState.Victory && s.F[i].stateFrame > 400 && s.M.hitstop == 0)
                        Assert.Fail($"角色 {i} 卡在 {st2}");
                }
                if (s.M.phase == MatchPhase.MatchOver) return (s.M.matchWinner, f, s);
            }
            return (-1, -1, s);
        }

        [Test]
        public void Determinism()
        {
            var r1 = CpuMatch(5, 5, 1234, CharId.YoungerSibling, CharId.Dad, StageId.KidsRoom);
            var r2 = CpuMatch(5, 5, 1234, CharId.YoungerSibling, CharId.Dad, StageId.KidsRoom);
            Assert.AreEqual(r1.frames, r2.frames);
            Assert.AreEqual(r1.sim.F[0].hp, r2.sim.F[0].hp);
            Assert.AreEqual(r1.sim.F[1].pos, r2.sim.F[1].pos);
        }

        [Test]
        public void AllCharacterPairsFinishOnAllStages()
        {
            uint seed = 11;
            for (int a = 0; a < Roster.Count; a++)
                for (int b = 0; b < Roster.Count; b++)
                {
                    var r = CpuMatch(6, 6, seed++, (CharId)a, (CharId)b, (StageId)((a + b) % (int)StageId.Count));
                    Assert.GreaterOrEqual(r.winner, 0, $"{(CharId)a} vs {(CharId)b} 應正常結束");
                }
        }

        [Test]
        public void HigherCpuLevelWins()
        {
            int wins = 0, n = 8;
            for (int k = 0; k < n; k++)
            {
                bool swap = k % 2 == 1;
                var c = (CharId)(k % Roster.Count);
                var r = swap ? CpuMatch(2, 9, (uint)(k * 97 + 3), c, c) : CpuMatch(9, 2, (uint)(k * 97 + 3), c, c);
                Assert.GreaterOrEqual(r.winner, 0, "比賽應正常結束");
                if (r.winner == (swap ? 1 : 0)) wins++;
            }
            Assert.GreaterOrEqual(wins, 6, "Lv9 應明顯強於 Lv2");
        }

        // ------------------------------------------------------------ 教學
        [Test]
        public void TutorialAllStepsCompletable()
        {
            var sim = new BattleSim(); sim.Opt.training = true; sim.NewMatch();
            var tu = new Tutorial(); tu.Begin(sim);
            Func<int, InputBits>[] scripts =
            {
                i => i < 60 ? Fw : i < 120 ? Bk : N,
                i => D,
                i => (i % 60) < 3 ? InputBits.Up : N,
                i => { int k = i % 80; return (k < 2 || (k >= 5 && k < 7)) ? (i < 80 ? Fw : Bk) : N; },
                i => (i % 40) < 2 ? InputBits.SideUp : N,
                i => { int k = i % 50; InputBits[] b = { InputBits.LP, InputBits.RP, InputBits.LK, InputBits.RK }; return k < 2 ? b[(i / 50) % 4] : N; },
                i => InputBits.Guard,
                i => D | InputBits.Guard,
                i => (i % 60) < 2 ? InputBits.Throw : N,
                i => i < 40 ? Fw : (i % 50) < 2 ? InputBits.LP : N,            // 撿抱枕 → 攻擊
                i => i < 30 ? Fw : (i % 60) < 2 ? InputBits.Throw : N,         // 撿拖鞋 → 丟
                i => { int k = i % 90; return (k < 2 || (k >= 6 && k < 8)) ? InputBits.LP : ((k >= 12 && k < 14) || (k >= 18 && k < 20)) ? InputBits.RP : N; },
                i => { int k = i % 90; return k < 2 ? InputBits.RP : (k >= 14 && k < 16) ? InputBits.RK : N; },
            };
            Assert.AreEqual(tu.StepCount, scripts.Length);
            for (int step = 0; step < scripts.Length; step++)
            {
                int start = tu.index, i = 0;
                while (tu.index == start && !tu.finished && i < 1500)
                {
                    sim.Tick(scripts[step](i), tu.Poll(sim, 1));
                    tu.OnTick(sim);
                    tu.Update(1f / 60f, sim);
                    i++;
                }
                Assert.IsTrue(tu.index != start || tu.finished, $"教學第 {step + 1} 步應可完成");
            }
            Assert.IsTrue(tu.finished);
        }

        [Test]
        public void AttacksWorkInNextMatch()
        {
            // 迴歸：上一場打很久 (標題畫面的電腦示範戰也算) 之後開新對戰，按鍵不可以被舊的「已消耗」幀號擋掉
            var s = NewTraining(1.2f);
            var ai = new AIController(8, 5);
            for (int i = 0; i < 3000; i++) s.Tick(ai.Poll(s, 0), InputBits.None);
            s.NewMatch();
            for (int i = 0; i < 5; i++) s.Tick(N, N);
            foreach (var b in new[] { InputBits.LP, InputBits.RP, InputBits.LK, InputBits.RK })
            {
                int serial = s.F[0].attackSerial;
                Run(s, 4, Tap(b), i => N);
                Assert.AreEqual(serial + 1, s.F[0].attackSerial, "新對戰按 " + b + " 要能出招");
                Run(s, 90, i => N, i => N);
            }
        }
    }
}
