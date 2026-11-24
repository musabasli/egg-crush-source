using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;

namespace EasterGame.Tests
{
    /// <summary>
    /// Edit mode tests of the game loop: waves, brains, upgrades, score, death and restart, and the HUD wiring.
    /// They run against a small fake simulation (nested below), so they do not depend on ArenaSim.
    /// The frame loop is the same as GameRunner's: flow.Tick, then sim.Advance while the flow says SimRunning.
    /// The test assembly does not reference UnityEngine.UI, so the HUD tests reach uGUI types by reflection.
    /// </summary>
    public sealed class GameLoopTests
    {
        private const float Frame = 1f / 60f;

        private static readonly Type TextType = Type.GetType("UnityEngine.UI.Text, UnityEngine.UI");
        private static readonly Type GraphicType = Type.GetType("UnityEngine.UI.Graphic, UnityEngine.UI");
        private static readonly Type ButtonType = Type.GetType("UnityEngine.UI.Button, UnityEngine.UI");

        // ---- Random numbers ----

        [Test]
        public void Rng_SameSeedGivesTheSameSequence()
        {
            GameRng a = new GameRng(1234);
            GameRng b = new GameRng(1234);
            GameRng c = new GameRng(1235);
            bool differs = false;
            for (int i = 0; i < 50; i++)
            {
                uint x = a.NextUInt();
                Assert.AreEqual(x, b.NextUInt());
                if (x != c.NextUInt())
                {
                    differs = true;
                }
            }

            Assert.IsTrue(differs, "another seed gives another sequence");
        }

        [Test]
        public void Rng_RangesStayInside()
        {
            GameRng rng = new GameRng(7);
            for (int i = 0; i < 2000; i++)
            {
                float v = rng.Value();
                Assert.IsTrue(v >= 0f && v < 1f);
                int n = rng.Range(3, 9);
                Assert.IsTrue(n >= 3 && n < 9);
                int s = rng.Sign();
                Assert.IsTrue(s == 1 || s == -1);
            }
        }

        // ---- Upgrades ----

        [Test]
        public void Upgrades_ApplyTheDocumentedSteps()
        {
            EggStats s = EggPresets.Player();
            Assert.AreEqual(30f, UpgradeCatalog.Apply(UpgradeId.ThickShell, ref s), 0.001f);
            Assert.AreEqual(130f, s.MaxShell, 0.001f);

            UpgradeCatalog.Apply(UpgradeId.HeavyYolk, ref s);
            Assert.AreEqual(1.2f, s.Mass, 0.001f);

            UpgradeCatalog.Apply(UpgradeId.SugarRush, ref s);
            Assert.AreEqual(7.5f * 1.12f, s.MaxSpeed, 0.001f);
            Assert.AreEqual(30f * 1.12f, s.Acceleration, 0.001f);

            UpgradeCatalog.Apply(UpgradeId.SpikySprinkles, ref s);
            Assert.AreEqual(1.2f, s.ImpactDamage, 0.001f);

            UpgradeCatalog.Apply(UpgradeId.QuickRoll, ref s);
            Assert.AreEqual(0.8f, s.DashCooldown, 0.001f);
            for (int i = 0; i < 20; i++)
            {
                UpgradeCatalog.Apply(UpgradeId.QuickRoll, ref s);
            }

            Assert.AreEqual(0.35f, s.DashCooldown, 0.001f, "dash cooldown floor");

            UpgradeCatalog.Apply(UpgradeId.RocketRoll, ref s);
            Assert.AreEqual(17f * 1.15f, s.DashSpeed, 0.001f);
            Assert.AreEqual(1.75f, s.DashDamageMult, 0.001f);

            UpgradeCatalog.Apply(UpgradeId.YolkBlast, ref s);
            Assert.AreEqual(2.5f, s.CrushShockwaveRadius, 0.001f);

            UpgradeCatalog.Apply(UpgradeId.YolkSnack, ref s);
            Assert.AreEqual(6f, s.HealOnCrush, 0.001f);

            EggStats big = EggPresets.Player();
            UpgradeCatalog.Apply(UpgradeId.BigEgg, ref big);
            Assert.AreEqual(0.7f * 1.12f, big.Radius, 0.001f);
            Assert.AreEqual(1.1f, big.Mass, 0.001f);
            for (int i = 0; i < 20; i++)
            {
                UpgradeCatalog.Apply(UpgradeId.BigEgg, ref big);
            }

            Assert.AreEqual(1.2f, big.Radius, 0.001f, "radius cap");

            EggStats patch = EggPresets.Player();
            Assert.AreEqual(50f, UpgradeCatalog.Apply(UpgradeId.GluePatch, ref patch), 0.001f);
        }

        [Test]
        public void Upgrades_RollOffersThreeDistinctAndFallsBackToGluePatch()
        {
            GameRng rng = new GameRng(2024);
            UpgradeDef[] offers = new UpgradeDef[3];
            int[] stacks = new int[UpgradeCatalog.Count];
            EggStats fresh = EggPresets.Player();
            int[] seen = new int[UpgradeCatalog.Count];

            for (int i = 0; i < 1500; i++)
            {
                int n = UpgradeCatalog.Roll(ref rng, fresh, 1f, stacks, offers);
                Assert.AreEqual(3, n);
                Assert.AreNotSame(offers[0], offers[1]);
                Assert.AreNotSame(offers[1], offers[2]);
                Assert.AreNotSame(offers[0], offers[2]);
                for (int k = 0; k < n; k++)
                {
                    seen[(int)offers[k].Id]++;
                }
            }

            for (int i = 0; i < UpgradeCatalog.Count; i++)
            {
                Assert.Greater(seen[i], 50, "upgrade " + (UpgradeId)i + " is offered");
            }

            for (int i = 0; i < UpgradeCatalog.Count; i++)
            {
                stacks[i] = UpgradeCatalog.All[i].MaxStacks;
            }

            stacks[(int)UpgradeId.GluePatch] = 50;
            int left = UpgradeCatalog.Roll(ref rng, fresh, 1f, stacks, offers);
            Assert.AreEqual(1, left);
            Assert.AreEqual(UpgradeId.GluePatch, offers[0].Id);
        }

        [Test]
        public void Upgrades_TextHasNoLongDashes()
        {
            // The house rule bans the long dashes (code points 8212 and 8211) in anything shown to the player.
            char longDash = (char)8212;
            char mediumDash = (char)8211;
            for (int i = 0; i < UpgradeCatalog.Count; i++)
            {
                UpgradeDef def = UpgradeCatalog.All[i];
                string text = def.Title + def.Description + def.Tag;
                Assert.IsTrue(text.IndexOf(longDash) < 0 && text.IndexOf(mediumDash) < 0, def.Id + " text");
            }
        }

        // ---- Waves ----

        [Test]
        public void Waves_PlanSpendsTheBudgetAndUnlocksKindsInOrder()
        {
            GameRng rng = new GameRng(99);
            EnemyKind[] plan = new EnemyKind[GameTuning.MaxEnemiesPerWave];
            for (int wave = 1; wave <= 25; wave++)
            {
                int count = WaveDirector.Plan(wave, ref rng, plan);
                int chasers = 0;
                int chargers = 0;
                int tanks = 0;
                float spent = 0f;
                for (int i = 0; i < count; i++)
                {
                    spent += plan[i].Cost;
                    if (plan[i].Kind == EggKind.Chaser) chasers++;
                    if (plan[i].Kind == EggKind.Charger) chargers++;
                    if (plan[i].Kind == EggKind.Tank) tanks++;
                }

                float budget = GameTuning.BudgetBase + GameTuning.BudgetPerWave * wave;
                Assert.LessOrEqual(count, GameTuning.MaxEnemiesPerWave);
                Assert.GreaterOrEqual(count, 3, "wave " + wave);
                if (count < GameTuning.MaxEnemiesPerWave)
                {
                    Assert.IsTrue(spent <= budget + 0.001f && spent >= budget - 1f, "wave " + wave + " spends " + spent + " of " + budget);
                }

                if (wave == 1) Assert.AreEqual(3, chasers);
                if (wave == 2) Assert.AreEqual(4, chasers);
                if (wave < 3) Assert.AreEqual(0, chargers, "no chargers before wave 3");
                if (wave < 5) Assert.AreEqual(0, tanks, "no tanks before wave 5");
                if (wave == 3) Assert.GreaterOrEqual(chargers, 1);
                if (wave == 5) Assert.GreaterOrEqual(tanks, 1);
                if (wave >= 3) Assert.LessOrEqual(chargers, (wave - 3) / 2 + 1, "charger cap, wave " + wave);
                if (wave >= 5) Assert.LessOrEqual(tanks, (wave - 5) / 3 + 1, "tank cap, wave " + wave);
            }
        }

        [Test]
        public void Waves_SpawnAtTheRimInsideItAndAwayFromThePlayer()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            sim.Spawn(EggKind.Player, Team.Player, EggPresets.Player(), new Vector2(7f, 0f), Vector2.zero, null, 1);
            WaveDirector director = new WaveDirector(sim, 5);
            List<float> reach = new List<float>();
            List<float> distances = new List<float>();
            sim.Spawned += e =>
            {
                if (e.Team == Team.Enemy)
                {
                    reach.Add(e.Position.magnitude + e.Stats.Radius);
                    distances.Add((e.Position - sim.Player.Position).magnitude);
                }
            };

            director.BeginWave(9);
            int guard = 0;
            while (!director.AllSpawned && guard++ < 5000)
            {
                director.Tick(Frame);
                if (sim.AliveCount(Team.Enemy) >= 6)
                {
                    sim.KillAllEnemies();
                }
            }

            Assert.IsTrue(director.AllSpawned);
            Assert.AreEqual(director.Planned, reach.Count);
            for (int i = 0; i < reach.Count; i++)
            {
                Assert.LessOrEqual(reach[i], sim.Config.ArenaRadius + 0.0001f, "inside the rim");
                Assert.GreaterOrEqual(reach[i], sim.Config.ArenaRadius - 0.2f, "at the rim");
                Assert.GreaterOrEqual(distances[i], GameTuning.SpawnMinPlayerDistance - 0.01f, "away from the player");
            }
        }

        // ---- Flow ----

        [Test]
        public void Flow_StartsOnTheTitleAndStartRunBeginsWaveOne()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 1234);

            Assert.AreEqual(GameState.Title, flow.State);
            Assert.AreEqual(GameState.Title, hud.Screen);
            Assert.IsNotNull(sim.Player);
            Assert.AreEqual(Palette.HeroBlue, sim.Player.Tint);
            Assert.IsFalse(flow.SimRunning);

            Pump(flow, sim, 1f);
            Assert.AreEqual(0, sim.AliveCount(Team.Enemy), "nothing spawns on the title");

            flow.StartRun();
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.AreEqual(1, flow.Wave);
            Assert.IsTrue(flow.SimRunning);
            Assert.AreEqual(1f, flow.SimTimeScale, 0.0001f);
            Assert.AreEqual("WAVE 1", hud.Banners[0]);

            Pump(flow, sim, 6f);
            Assert.AreEqual(3, sim.AliveCount(Team.Enemy));
            for (int i = 0; i < sim.Eggs.Count; i++)
            {
                Egg e = sim.Eggs[i];
                if (e.Team == Team.Enemy)
                {
                    Assert.AreEqual(EggKind.Chaser, e.Kind);
                    Assert.IsInstanceOf<ChaserBrain>(e.Brain);
                    Assert.IsTrue(e.Tint == Palette.EnemyPink || e.Tint == Palette.EnemyMint);
                }
            }
        }

        [Test]
        public void Flow_ScriptedWavesOfferThreeUpgradesThenStartTheNextWave()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 77);
            flow.StartRun();

            for (int wave = 1; wave <= 8; wave++)
            {
                ClearWave(flow, sim);
                Assert.AreEqual(GameState.PickingUpgrade, flow.State, "wave " + wave + " ends in the pick");
                Assert.IsFalse(flow.SimRunning, "the sim stops while picking");
                Assert.AreEqual(3, flow.OfferCount);
                Assert.AreEqual(3, hud.OfferCount);

                UpgradeDef def = flow.GetOffer(wave % 3);
                int before = flow.UpgradeLevel(def.Id);
                Assert.IsTrue(flow.ChooseUpgrade(wave % 3));
                Assert.AreEqual(before + 1, flow.UpgradeLevel(def.Id));
                Assert.IsFalse(flow.ChooseUpgrade(0), "a second pick is refused");
                Assert.AreEqual(GameState.Playing, flow.State);
                Assert.AreEqual(wave + 1, flow.Wave);
            }

            Assert.LessOrEqual(sim.MaxAliveSeen, GameTuning.MaxAliveEnemies);
        }

        [Test]
        public void Flow_PickChangesTheStatsAndHeals()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 3);
            flow.StartRun();
            ClearWave(flow, sim);
            Assert.AreEqual(GameState.PickingUpgrade, flow.State);

            Egg player = sim.Player;
            player.Shell = 40f;
            UpgradeDef def = flow.GetOffer(0);
            EggStats expected = player.Stats;
            float heal = UpgradeCatalog.Apply(def.Id, ref expected);
            Assert.IsTrue(flow.ChooseUpgrade(0));
            Assert.AreEqual(expected.MaxShell, player.Stats.MaxShell, 0.001f);
            Assert.AreEqual(expected.Mass, player.Stats.Mass, 0.001f);
            Assert.AreEqual(expected.DashCooldown, player.Stats.DashCooldown, 0.001f);
            Assert.AreEqual(Mathf.Min(expected.MaxShell, 40f + heal), player.Shell, 0.001f);
        }

        [Test]
        public void Flow_ScoreComesFromPlayerCreditedCrushesOnly()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 9);
            flow.StartRun();
            Pump(flow, sim, 8f);

            Egg first = sim.Nearest(Vector2.zero, Team.Enemy);
            Egg second = sim.Nearest(Vector2.zero, Team.Enemy, first);
            sim.Damage(first, 1e6f, null, CrushCause.WallSlam);
            Assert.AreEqual(0, flow.Score, "a crush nobody gets credit for scores nothing");
            sim.Damage(second, 1e6f, sim.Player, CrushCause.Impact);
            Assert.AreEqual(EnemyKinds.For(second.Kind).Score, flow.Score);
        }

        [Test]
        public void Flow_PlayerCrushedSlowsDownThenGameOverThenRestartIsClean()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 5);
            int ended = 0;
            flow.RunEnded += (score, wave) => ended++;
            flow.StartRun();
            ClearWave(flow, sim);
            flow.ChooseUpgrade(0);
            Pump(flow, sim, 4f);

            int scoreAtDeath = flow.Score;
            Egg enemy = sim.Nearest(Vector2.zero, Team.Enemy);
            sim.Damage(sim.Player, 1e6f, enemy, CrushCause.Impact);
            Pump(flow, sim, Frame);
            Assert.AreEqual(GameState.Dying, flow.State);
            Assert.IsTrue(flow.SimRunning);
            Assert.AreEqual(GameTuning.DeathSlowMoScale, flow.SimTimeScale, 0.0001f);

            Pump(flow, sim, GameTuning.DeathBeatSeconds - 0.3f);
            Assert.AreEqual(GameState.Dying, flow.State);
            Pump(flow, sim, 0.6f);
            Assert.AreEqual(GameState.GameOver, flow.State);
            Assert.IsFalse(flow.SimRunning);
            Assert.AreEqual(1f, flow.SimTimeScale, 0.0001f);
            Assert.AreEqual(scoreAtDeath, hud.GameOverScore);
            Assert.AreEqual(2, hud.GameOverWave);
            Assert.IsTrue(hud.GameOverNewBest);
            Assert.AreEqual(1, ended);

            hud.RaiseStart();
            Assert.AreEqual(GameState.GameOver, flow.State, "an early click is ignored");
            Pump(flow, sim, GameTuning.GameOverInputDelay + 0.1f);
            hud.RaiseStart();

            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.AreEqual(0, flow.Score);
            Assert.AreEqual(1, flow.Wave);
            Assert.AreEqual(0, sim.AliveCount(Team.Enemy));
            Assert.IsNotNull(sim.Player);
            Assert.AreEqual(EggPresets.Player().MaxShell, sim.Player.Stats.MaxShell, 0.001f);
            Assert.AreEqual(sim.Player.Stats.MaxShell, sim.Player.Shell, 0.001f);
            for (int i = 0; i < UpgradeCatalog.Count; i++)
            {
                Assert.AreEqual(0, flow.UpgradeLevel((UpgradeId)i));
            }
        }

        [Test]
        public void Flow_PauseStopsTheSimAndRestartFromThePauseMenuWorks()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 11);

            flow.SetPaused(true);
            Assert.AreEqual(GameState.Title, flow.State, "no pause on the title");
            hud.RaiseStart();
            Assert.AreEqual(GameState.Playing, flow.State, "the start button starts");

            Pump(flow, sim, 1.5f);
            int alive = sim.AliveCount(Team.Enemy);
            flow.SetPaused(true);
            Assert.AreEqual(GameState.Paused, flow.State);
            Assert.IsFalse(flow.SimRunning);
            Pump(flow, sim, 3f);
            Assert.AreEqual(alive, sim.AliveCount(Team.Enemy), "nothing spawns while paused");

            hud.RaiseResume();
            Assert.AreEqual(GameState.Playing, flow.State);
            flow.SetPaused(true);
            hud.RaiseStart();
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.AreEqual(1, flow.Wave);
        }

        [Test]
        public void Flow_CardClicksAreIgnoredForAMomentAfterTheCardsOpen()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 21);
            flow.StartRun();
            ClearWave(flow, sim);
            Assert.AreEqual(GameState.PickingUpgrade, flow.State);

            hud.RaisePick(1);
            Assert.AreEqual(GameState.PickingUpgrade, flow.State, "too early");
            Assert.IsFalse(flow.ChooseUpgrade(5));
            Assert.IsFalse(flow.ChooseUpgrade(-1));
            Pump(flow, sim, GameTuning.PickInputDelay + 0.1f);
            hud.RaisePick(1);
            Assert.AreEqual(GameState.Playing, flow.State);
            Assert.AreEqual(2, flow.Wave);
        }

        [Test]
        public void Flow_KeepsABrainSwappedOntoThePlayerAcrossRestarts()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 3);

            AutoPilotBrain swapped = new AutoPilotBrain();
            sim.Player.Brain = swapped;
            flow.StartRun();
            Assert.AreSame(swapped, sim.Player.Brain);

            AutoPilotBrain another = new AutoPilotBrain();
            flow.PlayerBrain = another;
            Assert.AreSame(another, sim.Player.Brain);

            Pump(flow, sim, 10f);
            sim.Damage(sim.Player, 1e6f, null, CrushCause.Impact);
            Pump(flow, sim, 3f);
            Assert.AreEqual(GameState.GameOver, flow.State);
            flow.StartRun();
            Assert.AreSame(another, sim.Player.Brain);
        }

        // ---- Brains ----

        [Test]
        public void Brains_ChargerWindsUpThenDashesAndAHitCancelsTheWindup()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            EggStats playerStats = EggPresets.Player();
            playerStats.MaxShell = 1e6f;
            Egg player = sim.Spawn(EggKind.Player, Team.Player, playerStats, new Vector2(3f, 0f), Vector2.zero, null, 1);
            Egg charger = sim.Spawn(EggKind.Charger, Team.Enemy, EggPresets.Charger(), new Vector2(-2f, 0f), Vector2.zero, new ChargerBrain(42, 1), 1);

            float maxWindup = 0f;
            float lastWindup = 0f;
            int telegraphs = 0;
            int dashRequests = 0;
            for (int step = 0; step < 60 * 20; step++)
            {
                sim.Step();
                player.Position = new Vector2(3f, 0f);
                player.Velocity = Vector2.zero;
                EggControl c = charger.Control;
                if (c.Windup > 0f && lastWindup <= 0f)
                {
                    telegraphs++;
                }

                if (c.Windup > 0f)
                {
                    Assert.GreaterOrEqual(c.Windup, lastWindup - 0.0001f, "windup only rises");
                }

                if (c.Dash)
                {
                    dashRequests++;
                    Assert.AreEqual(0f, c.Windup, "the dash step carries no windup");
                    Assert.AreEqual(1f, c.DashDir.magnitude, 0.01f);
                }

                maxWindup = Mathf.Max(maxWindup, c.Windup);
                lastWindup = c.Windup;
            }

            Assert.GreaterOrEqual(telegraphs, 2);
            Assert.Greater(maxWindup, 0.95f);
            Assert.AreEqual(telegraphs, dashRequests, "every telegraph ends in one dash");
            Assert.AreEqual(dashRequests, sim.DashCount);

            // A second charger gets hit while it winds up.
            GameLoopFakeSim sim2 = new GameLoopFakeSim();
            Egg p2 = sim2.Spawn(EggKind.Player, Team.Player, playerStats, new Vector2(3f, 0f), Vector2.zero, null, 1);
            Egg c2 = sim2.Spawn(EggKind.Charger, Team.Enemy, EggPresets.Charger(), new Vector2(-2f, 0f), Vector2.zero, new ChargerBrain(42, 1), 1);
            int guard = 0;
            while (c2.Control.Windup < 0.3f && guard++ < 60 * 20)
            {
                sim2.Step();
                p2.Position = new Vector2(3f, 0f);
                p2.Velocity = Vector2.zero;
            }

            Assert.GreaterOrEqual(c2.Control.Windup, 0.3f);
            c2.StunLeft = 0.5f;
            int dashesBefore = sim2.DashCount;
            for (int step = 0; step < 60; step++)
            {
                sim2.Step();
                p2.Position = new Vector2(3f, 0f);
                p2.Velocity = Vector2.zero;
                Assert.AreEqual(0f, c2.Control.Windup, "the hit cancelled the windup");
            }

            Assert.AreEqual(dashesBefore, sim2.DashCount);
        }

        [Test]
        public void Brains_ChaserAndTankCloseInAndNeverDash()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            EggStats playerStats = EggPresets.Player();
            playerStats.MaxShell = 1e6f;
            Egg player = sim.Spawn(EggKind.Player, Team.Player, playerStats, Vector2.zero, Vector2.zero, null, 1);
            Egg chaser = sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(6f, 0f), Vector2.zero, new ChaserBrain(1), 1);
            Egg tank = sim.Spawn(EggKind.Tank, Team.Enemy, EggPresets.Tank(), new Vector2(-6f, 2f), Vector2.zero, new TankBrain(2), 1);
            float tankStart = (tank.Position - player.Position).magnitude;
            float tankTop = 0f;
            for (int step = 0; step < 60 * 4; step++)
            {
                sim.Step();
                player.Position = Vector2.zero;
                player.Velocity = Vector2.zero;
                tankTop = Mathf.Max(tankTop, tank.Velocity.magnitude);
                Assert.IsFalse(chaser.Control.Dash);
                Assert.IsFalse(tank.Control.Dash);
            }

            Assert.Less((chaser.Position - player.Position).magnitude, 1.5f);
            Assert.Less((tank.Position - player.Position).magnitude, tankStart - 2f);
            Assert.LessOrEqual(tankTop, EggPresets.Tank().MaxSpeed * 1.25f);

            // Nobody to fight: the brains idle without throwing.
            sim.Despawn(player);
            for (int step = 0; step < 60; step++)
            {
                sim.Step();
            }
        }

        // ---- HUD wiring (edit mode: builds the real uGUI, without an EventSystem) ----

        [Test]
        public void Hud_TextsHaveAFontAndNothingIsClickableWhilePlaying()
        {
            Assert.IsNotNull(TextType, "UnityEngine.UI is loaded");
            GameObject host = new GameObject("HudTestHost");
            try
            {
                GameHud hud = GameHud.Create(host.transform, false);
                Component[] texts = host.GetComponentsInChildren(TextType, true);
                Assert.Greater(texts.Length, 10);
                for (int i = 0; i < texts.Length; i++)
                {
                    Assert.IsNotNull(Read<UnityEngine.Object>(texts[i], "font"), texts[i].name + " has a font");
                }

                hud.SetScreen(GameState.Playing);
                Settle(hud);
                Component[] graphics = host.GetComponentsInChildren(GraphicType, false);
                Assert.Greater(graphics.Length, 5);
                for (int i = 0; i < graphics.Length; i++)
                {
                    Assert.IsFalse(Read<bool>(graphics[i], "raycastTarget"), graphics[i].name + " must not catch clicks while playing");
                }

                hud.SetScreen(GameState.Title);
                Settle(hud);
                bool anyTarget = false;
                graphics = host.GetComponentsInChildren(GraphicType, false);
                for (int i = 0; i < graphics.Length; i++)
                {
                    anyTarget |= Read<bool>(graphics[i], "raycastTarget");
                }

                Assert.IsTrue(anyTarget, "the title is clickable");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void Hud_ButtonsRaiseTheRightEvents()
        {
            GameObject host = new GameObject("HudTestHost");
            try
            {
                GameHud hud = GameHud.Create(host.transform, false);
                int starts = 0;
                int resumes = 0;
                List<int> picks = new List<int>();
                hud.StartRequested += () => starts++;
                hud.ResumeRequested += () => resumes++;
                hud.UpgradePicked += picks.Add;

                UpgradeDef[] offers = { UpgradeCatalog.All[0], UpgradeCatalog.All[4], UpgradeCatalog.All[9] };
                hud.ShowOffers(offers, 3, new int[UpgradeCatalog.Count], 2);
                hud.SetScreen(GameState.PickingUpgrade);
                Settle(hud);

                for (int i = 0; i < 3; i++)
                {
                    Click(host, "Card" + (i + 1));
                }

                Assert.AreEqual(new List<int> { 0, 1, 2 }, picks);

                hud.SetScreen(GameState.Paused);
                Settle(hud);
                Click(host, "Resume");
                Click(host, "Restart");
                Assert.AreEqual(1, resumes);
                Assert.AreEqual(1, starts);

                hud.ShowGameOver(120, 300, false, 4);
                hud.SetScreen(GameState.GameOver);
                Settle(hud);
                Click(host, "PlayAgain");
                Assert.AreEqual(2, starts);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        [Test]
        public void Hud_StatusShowsTheNumbers()
        {
            GameObject host = new GameObject("HudTestHost");
            try
            {
                GameHud hud = GameHud.Create(host.transform, false);
                HudStatus status = new HudStatus();
                status.Shell = 72.4f;
                status.MaxShell = 100f;
                status.DashReady01 = 1f;
                status.Wave = 3;
                status.Score = 150;
                status.Best = 400;
                status.EnemiesLeft = 5;
                hud.SetStatus(status);
                Settle(hud);

                Assert.IsTrue(HasText(host, "73 / 100"));
                Assert.IsTrue(HasText(host, "WAVE 3"));
                Assert.IsTrue(HasText(host, "5 LEFT"));
                Assert.IsTrue(HasText(host, "BEST 400"));
                Assert.IsTrue(HasText(host, "DASH READY"));
                Assert.IsTrue(HasText(host, "150"));

                status.DashReady01 = 0.3f;
                status.EnemiesLeft = 0;
                hud.SetStatus(status);
                Assert.IsTrue(HasText(host, "DASH"));
                Assert.IsTrue(HasText(host, "CLEAR!"));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(host);
            }
        }

        // ---- Helpers ----

        private static GameFlow NewFlow(GameLoopFakeSim sim, GameLoopFakeHud hud, int seed)
        {
            // persistBest false: the tests neither read nor overwrite the best score saved in the editor.
            return new GameFlow(sim, null, hud, seed, false);
        }

        /// <summary>The same loop as GameRunner.Update.</summary>
        private static void Pump(GameFlow flow, GameLoopFakeSim sim, float seconds)
        {
            int frames = Mathf.RoundToInt(seconds / Frame);
            for (int i = 0; i < frames; i++)
            {
                flow.Tick(Frame);
                if (flow.SimRunning)
                {
                    sim.Advance(Frame * flow.SimTimeScale);
                }
            }
        }

        /// <summary>Crush every enemy as it appears until the flow leaves Playing (it goes to the pick).</summary>
        private static void ClearWave(GameFlow flow, GameLoopFakeSim sim)
        {
            int guard = 0;
            while (flow.State == GameState.Playing && guard++ < 60 * 120)
            {
                sim.KillAllEnemies();
                Pump(flow, sim, Frame);
            }
        }

        /// <summary>Let every screen fade finish. The HUD limits one step to 0.1 s, like a slow frame.</summary>
        private static void Settle(GameHud hud)
        {
            for (int i = 0; i < 8; i++)
            {
                hud.Tick(0.1f);
            }
        }

        private static T Read<T>(Component component, string propertyName)
        {
            PropertyInfo property = component.GetType().GetProperty(propertyName);
            Assert.IsNotNull(property, propertyName + " exists on " + component.GetType().Name);
            return (T)property.GetValue(component, null);
        }

        /// <summary>Press the active button with this object name, the way a click would.</summary>
        private static void Click(GameObject host, string objectName)
        {
            Component[] buttons = host.GetComponentsInChildren(ButtonType, false);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i].gameObject.name == objectName)
                {
                    Read<UnityEvent>(buttons[i], "onClick").Invoke();
                    return;
                }
            }

            Assert.Fail("no active button named " + objectName);
        }

        private static bool HasText(GameObject host, string content)
        {
            Component[] texts = host.GetComponentsInChildren(TextType, true);
            for (int i = 0; i < texts.Length; i++)
            {
                if (Read<string>(texts[i], "text") == content)
                {
                    return true;
                }
            }

            return false;
        }

        // ---- Fakes ----

        /// <summary>A small stand-in for ArenaSim: kinematics, bowl, rim, dash and brakes, and a direct crush on Damage.</summary>
        private sealed class GameLoopFakeSim : IArenaSim
        {
            private readonly List<Egg> eggs = new List<Egg>();
            private int nextId = 1;
            private float accumulator;
            private float freeze;

            public int DashCount;
            public int MaxAliveSeen;

            public GameLoopFakeSim()
            {
                Config = new ArenaConfig();
            }

            public ArenaConfig Config { get; private set; }
            public int Tick { get; private set; }
            public float Alpha { get { return 0f; } }
            public IReadOnlyList<Egg> Eggs { get { return eggs; } }
            public bool IsFrozen { get { return freeze > 0f; } }

            public Egg Player
            {
                get
                {
                    for (int i = 0; i < eggs.Count; i++)
                    {
                        if (eggs[i].Team == Team.Player)
                        {
                            return eggs[i];
                        }
                    }

                    return null;
                }
            }

            public int AliveCount(Team team)
            {
                int n = 0;
                for (int i = 0; i < eggs.Count; i++)
                {
                    if (eggs[i].Team == team)
                    {
                        n++;
                    }
                }

                return n;
            }

            public int Advance(float deltaTime)
            {
                if (freeze > 0f)
                {
                    freeze -= deltaTime;
                    return 0;
                }

                accumulator += deltaTime;
                int steps = 0;
                while (accumulator >= ArenaConfig.FixedDt && steps < Config.MaxStepsPerAdvance)
                {
                    accumulator -= ArenaConfig.FixedDt;
                    Step();
                    steps++;
                }

                return steps;
            }

            public void Step()
            {
                const float dt = ArenaConfig.FixedDt;
                Tick++;
                for (int i = 0; i < eggs.Count; i++)
                {
                    Egg e = eggs[i];
                    if (e.Brain != null)
                    {
                        e.Control = e.Brain.Think(this, e, dt);
                    }
                }

                for (int i = 0; i < eggs.Count; i++)
                {
                    Move(eggs[i], dt);
                }

                for (int i = 0; i < eggs.Count; i++)
                {
                    for (int j = i + 1; j < eggs.Count; j++)
                    {
                        Vector2 d = eggs[j].Position - eggs[i].Position;
                        float dist = d.magnitude;
                        float min = eggs[i].Stats.Radius + eggs[j].Stats.Radius;
                        if (dist < min && dist > 0.0001f)
                        {
                            Vector2 n = d / dist;
                            float push = (min - dist) * 0.5f;
                            eggs[i].Position -= n * push;
                            eggs[j].Position += n * push;
                        }
                    }
                }

                MaxAliveSeen = Mathf.Max(MaxAliveSeen, AliveCount(Team.Enemy));
            }

            private void Move(Egg e, float dt)
            {
                e.PrevPosition = e.Position;
                e.DashCooldownLeft = Mathf.Max(0f, e.DashCooldownLeft - dt);
                e.StunLeft = Mathf.Max(0f, e.StunLeft - dt);

                if (e.DashTimeLeft > 0f)
                {
                    e.DashTimeLeft -= dt;
                }
                else if (e.Control.Dash && e.Stats.DashSpeed > 0f && e.DashCooldownLeft <= 0f)
                {
                    Vector2 dir = e.Control.DashDir.sqrMagnitude > 0.0001f
                        ? e.Control.DashDir.normalized
                        : (e.Control.Steer.sqrMagnitude > 0.0001f ? e.Control.Steer.normalized : e.Facing);
                    e.Velocity = dir * e.Stats.DashSpeed;
                    e.DashTimeLeft = e.Stats.DashDuration;
                    e.DashCooldownLeft = e.Stats.DashCooldown;
                    e.Facing = dir;
                    DashCount++;
                }
                else
                {
                    e.Velocity += Vector2.ClampMagnitude(e.Control.Steer, 1f) * e.Stats.Acceleration * dt;
                    if (e.Control.Windup > 0f)
                    {
                        e.Velocity *= Mathf.Max(0f, 1f - 8f * dt);
                    }

                    float speed = e.Velocity.magnitude;
                    if (speed > e.Stats.MaxSpeed)
                    {
                        e.Velocity *= Mathf.Max(e.Stats.MaxSpeed / speed, 1f - 6f * dt);
                    }
                }

                e.Velocity += -e.Position * Config.BowlPull * dt;
                e.Velocity *= 1f - Config.Drag * dt;
                e.Position += e.Velocity * dt;

                float limit = Config.ArenaRadius - e.Stats.Radius;
                float distance = e.Position.magnitude;
                if (distance > limit)
                {
                    Vector2 n = e.Position / distance;
                    e.Position = n * limit;
                    float vn = Vector2.Dot(e.Velocity, n);
                    if (vn > 0f)
                    {
                        e.Velocity -= n * (1.8f * vn);
                    }
                }

                if (e.Velocity.sqrMagnitude > 0.01f)
                {
                    e.Facing = e.Velocity.normalized;
                }
            }

            public void FreezeFor(float seconds)
            {
                freeze = Mathf.Max(freeze, seconds);
            }

            public Egg Spawn(EggKind kind, Team team, EggStats stats, Vector2 position, Vector2 velocity, IEggBrain brain, int spinDir = 1)
            {
                Egg e = new Egg();
                e.Id = nextId++;
                e.Kind = kind;
                e.Team = team;
                e.Stats = stats;
                e.Position = position;
                e.PrevPosition = position;
                e.Velocity = velocity;
                e.Shell = stats.MaxShell;
                e.Alive = true;
                e.Brain = brain;
                e.SpinDir = spinDir;
                eggs.Add(e);
                if (Spawned != null)
                {
                    Spawned(e);
                }

                return e;
            }

            public bool IsClear(Vector2 position, float radius)
            {
                if (position.magnitude + radius > Config.ArenaRadius + 0.0001f)
                {
                    return false;
                }

                for (int i = 0; i < eggs.Count; i++)
                {
                    if ((eggs[i].Position - position).magnitude < eggs[i].Stats.Radius + radius)
                    {
                        return false;
                    }
                }

                return true;
            }

            public Egg Nearest(Vector2 position, Team team, Egg exclude = null)
            {
                Egg best = null;
                float bestSqr = float.MaxValue;
                for (int i = 0; i < eggs.Count; i++)
                {
                    Egg e = eggs[i];
                    if (e.Team != team || e == exclude)
                    {
                        continue;
                    }

                    float sqr = (e.Position - position).sqrMagnitude;
                    if (sqr < bestSqr)
                    {
                        bestSqr = sqr;
                        best = e;
                    }
                }

                return best;
            }

            public void Heal(Egg egg, float amount)
            {
                float before = egg.Shell;
                egg.Shell = Mathf.Min(egg.Stats.MaxShell, egg.Shell + amount);
                if (Healed != null)
                {
                    HealEvent evt = new HealEvent();
                    evt.Egg = egg;
                    evt.Amount = egg.Shell - before;
                    Healed(evt);
                }
            }

            public void Damage(Egg egg, float amount, Egg source, CrushCause cause)
            {
                if (!egg.Alive)
                {
                    return;
                }

                egg.Shell -= amount;
                if (egg.Shell > 0f)
                {
                    return;
                }

                egg.Shell = 0f;
                egg.Alive = false;
                eggs.Remove(egg);

                CrushEvent evt = new CrushEvent();
                evt.Victim = egg;
                evt.Killer = source;
                evt.Credit = source;
                evt.Position = egg.Position;
                evt.Velocity = egg.Velocity;
                evt.Cause = cause;
                if (Crushed != null)
                {
                    Crushed(evt);
                }

                if (Removed != null)
                {
                    Removed(egg);
                }
            }

            public void Despawn(Egg egg)
            {
                if (eggs.Remove(egg))
                {
                    egg.Alive = false;
                    if (Removed != null)
                    {
                        Removed(egg);
                    }
                }
            }

            public void Clear()
            {
                Egg[] copy = eggs.ToArray();
                eggs.Clear();
                Tick = 0;
                freeze = 0f;
                accumulator = 0f;
                for (int i = 0; i < copy.Length; i++)
                {
                    copy[i].Alive = false;
                    if (Removed != null)
                    {
                        Removed(copy[i]);
                    }
                }
            }

            public void KillAllEnemies()
            {
                for (int i = eggs.Count - 1; i >= 0; i--)
                {
                    if (eggs[i].Team == Team.Enemy)
                    {
                        Damage(eggs[i], 1e6f, Player, CrushCause.Impact);
                    }
                }
            }

            public event Action<Egg> Spawned;
            public event Action<Egg> Removed;
#pragma warning disable CS0067
            public event Action<Egg> Launched;
            public event Action<HitEvent> Hit;
            public event Action<WallSlamEvent> WallSlam;
            public event Action<DashEvent> Dashed;
            public event Action<ShockwaveEvent> Shockwave;
#pragma warning restore CS0067
            public event Action<CrushEvent> Crushed;
            public event Action<HealEvent> Healed;
        }

        /// <summary>Records what the flow tells the HUD, and lets a test press its buttons.</summary>
        private sealed class GameLoopFakeHud : IGameHud
        {
            public GameState Screen = GameState.Title;
            public readonly List<string> Banners = new List<string>();
            public int OfferCount;
            public int GameOverScore;
            public int GameOverWave;
            public bool GameOverNewBest;

            public event Action StartRequested;
            public event Action ResumeRequested;
            public event Action<int> UpgradePicked;

            public void Tick(float unscaledDeltaTime) { }
            public void SetScreen(GameState state) { Screen = state; }
            public void SetStatus(in HudStatus status) { }
            public void ShowBanner(string text) { Banners.Add(text); }

            public void ShowOffers(UpgradeDef[] offers, int count, int[] stacks, int wave)
            {
                OfferCount = count;
            }

            public void ShowGameOver(int score, int best, bool newBest, int wave)
            {
                GameOverScore = score;
                GameOverWave = wave;
                GameOverNewBest = newBest;
            }

            public void RaiseStart() { if (StartRequested != null) StartRequested(); }
            public void RaiseResume() { if (ResumeRequested != null) ResumeRequested(); }
            public void RaisePick(int index) { if (UpgradePicked != null) UpgradePicked(index); }
        }
    }
}
