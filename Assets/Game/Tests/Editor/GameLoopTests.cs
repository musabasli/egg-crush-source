using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;

namespace EasterGame.Tests
{
    /// <summary>
    /// Edit mode tests of the game loop: waves, brains, upgrades, score, menus, death and restart, the audio decisions,
    /// and the HUD wiring. They run against a small fake simulation (below), so they do not depend on ArenaSim.
    /// The frame loop is the same as GameRunner's: flow.Tick, then sim.Advance while the flow says SimRunning.
    /// The test assembly does not reference UnityEngine.UI, so the HUD tests reach uGUI types by reflection.
    /// The anti-cheat tests are in SecurityTests.
    /// </summary>
    public sealed class GameLoopTests
    {
        private const float Frame = 1f / 60f;

        private static readonly Type TextType = Type.GetType("UnityEngine.UI.Text, UnityEngine.UI");
        private static readonly Type GraphicType = Type.GetType("UnityEngine.UI.Graphic, UnityEngine.UI");
        private static readonly Type ButtonType = Type.GetType("UnityEngine.UI.Button, UnityEngine.UI");
        private static readonly Type PointerDataType = Type.GetType("UnityEngine.EventSystems.PointerEventData, UnityEngine.UI");

        private readonly List<GameObject> hosts = new List<GameObject>();

        [SetUp]
        public void SetUp()
        {
            // The switches and the best score never touch the editor's saved settings during tests.
            GameSettings.Persist = false;
            GameSettings.RestoreDefaults();
            HudInput.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            for (int i = 0; i < hosts.Count; i++)
            {
                if (hosts[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(hosts[i]);
                }
            }

            hosts.Clear();
            HudInput.Reset();
            GameSettings.RestoreDefaults();
            GameSettings.Persist = true;
        }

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
            float startRadius = big.Radius;
            UpgradeCatalog.Apply(UpgradeId.BigEgg, ref big);
            Assert.AreEqual(startRadius * 1.12f, big.Radius, 0.001f);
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
        public void Upgrades_TheTwoCarrotUpgradesChangeTheSmashAndRespectTheirCaps()
        {
            EggStats quick = EggPresets.Player();
            float cooldown = quick.AbilityCooldown;
            UpgradeCatalog.Apply(UpgradeId.QuickCarrot, ref quick);
            Assert.AreEqual(cooldown * 0.8f, quick.AbilityCooldown, 0.001f);
            for (int i = 0; i < 20; i++)
            {
                UpgradeCatalog.Apply(UpgradeId.QuickCarrot, ref quick);
            }

            Assert.AreEqual(3f, quick.AbilityCooldown, 0.001f, "the smash never recharges faster than 3 seconds");
            Assert.IsFalse(UpgradeCatalog.IsAvailable(UpgradeId.QuickCarrot, quick, 0), "no longer offered at the floor");

            EggStats giant = EggPresets.Player();
            float radius = giant.AbilityRadius;
            float damage = giant.AbilityDamage;
            UpgradeCatalog.Apply(UpgradeId.GiantCarrot, ref giant);
            Assert.AreEqual(Mathf.Min(4.5f, radius * 1.15f), giant.AbilityRadius, 0.001f);
            Assert.AreEqual(damage + 10f, giant.AbilityDamage, 0.001f);
            for (int i = 0; i < 20; i++)
            {
                UpgradeCatalog.Apply(UpgradeId.GiantCarrot, ref giant);
            }

            Assert.AreEqual(4.5f, giant.AbilityRadius, 0.001f, "the swing never grows past 4.5");
            Assert.IsFalse(UpgradeCatalog.IsAvailable(UpgradeId.GiantCarrot, giant, 0), "no longer offered at the cap");

            // An egg without the ability gets nothing from them and is not offered them.
            EggStats none = EggPresets.Chaser();
            Assert.IsFalse(UpgradeCatalog.IsAvailable(UpgradeId.QuickCarrot, none, 0));
            Assert.IsFalse(UpgradeCatalog.IsAvailable(UpgradeId.GiantCarrot, none, 0));
            UpgradeCatalog.Apply(UpgradeId.GiantCarrot, ref none);
            Assert.AreEqual(0f, none.AbilityDamage, 0.0001f);
        }

        [Test]
        public void Upgrades_RollOffersThreeDistinctAndFallsBackToGluePatch()
        {
            GameRng rng = new GameRng(2024);
            UpgradeDef[] offers = new UpgradeDef[3];
            int[] stacks = new int[UpgradeCatalog.Count];
            EggStats fresh = EggPresets.Player();
            int[] seen = new int[UpgradeCatalog.Count];

            for (int i = 0; i < 2000; i++)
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
                Assert.AreEqual(i, (int)def.Id, "the catalog is in the order of the ids");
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
            Assert.AreEqual(director.Planned, director.SpawnedTotal, "the director counts what it spawned");
            for (int i = 0; i < reach.Count; i++)
            {
                Assert.LessOrEqual(reach[i], sim.Config.ArenaRadius + 0.0001f, "inside the rim");
                Assert.GreaterOrEqual(reach[i], sim.Config.ArenaRadius - 0.2f, "at the rim");
                Assert.GreaterOrEqual(distances[i], GameTuning.SpawnMinPlayerDistance - 0.01f, "away from the player");
            }
        }

        [Test]
        public void Waves_TheBiggerEggsStillFitInTheArenaTogether()
        {
            // The worst crowd: the player, a full set of tanks and the rest of the cap, all at once.
            GameLoopFakeSim sim = new GameLoopFakeSim();
            sim.Spawn(EggKind.Player, Team.Player, EggPresets.Player(), Vector2.zero, Vector2.zero, null, 1);
            WaveDirector director = new WaveDirector(sim, 3);
            director.BeginWave(20);
            int guard = 0;
            while (!director.AllSpawned && guard++ < 60 * 60)
            {
                director.Tick(Frame);
                sim.Step();
            }

            Assert.LessOrEqual(sim.MaxAliveSeen, GameTuning.MaxAliveEnemies);
            float area = 0f;
            for (int i = 0; i < sim.Eggs.Count; i++)
            {
                float r = sim.Eggs[i].Stats.Radius;
                area += Mathf.PI * r * r;
            }

            float arena = Mathf.PI * sim.Config.ArenaRadius * sim.Config.ArenaRadius;
            Assert.Less(area, arena * 0.4f, "the eggs together fill well under half of the arena");
        }

        // ---- Flow ----

        [Test]
        public void Flow_StartsOnTheMenuAndStartRunBeginsWaveOne()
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
            Assert.AreEqual(0, sim.AliveCount(Team.Enemy), "nothing spawns on the menu");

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
            Assert.IsFalse(flow.Tampered, "an honest scripted run is never marked");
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
            Assert.AreEqual(expected.AbilityCooldown, player.Stats.AbilityCooldown, 0.001f);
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
            sim.Damage(second, 1e6f, sim.Player, CrushCause.Ability);
            Assert.AreEqual(EnemyKinds.For(second.Kind).Score, flow.Score, "a crush by the carrot hammer counts for the player");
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
            Assert.IsFalse(hud.GameOverTampered);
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
            Assert.AreEqual(EggPresets.Player().AbilityCooldown, sim.Player.Stats.AbilityCooldown, 0.001f);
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
            Assert.AreEqual(GameState.Title, flow.State, "no pause on the menu");
            hud.RaiseStart();
            Assert.AreEqual(GameState.Playing, flow.State, "the play button starts");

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
        public void Flow_HowToPlayOpensFromTheMenuAndBackClosesIt()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 2);

            hud.RaiseHowTo();
            Assert.AreEqual(GameState.HowToPlay, flow.State);
            Assert.AreEqual(GameState.HowToPlay, hud.Screen);
            Assert.IsFalse(flow.SimRunning);

            hud.RaiseStart();
            Assert.AreEqual(GameState.HowToPlay, flow.State, "PLAY is not on this card");
            hud.RaiseBack();
            Assert.AreEqual(GameState.Title, flow.State);

            flow.StartRun();
            flow.OpenHowToPlay();
            Assert.AreEqual(GameState.Playing, flow.State, "the card only opens from the menu");
        }

        [Test]
        public void Flow_MenuButtonLeavesThePauseMenuAndTheGameOverCard()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 6);
            flow.StartRun();
            Pump(flow, sim, 8f);

            // Crush something so the run has a score worth keeping.
            Egg victim = sim.Nearest(Vector2.zero, Team.Enemy);
            sim.Damage(victim, 1e6f, sim.Player, CrushCause.Impact);
            int score = flow.Score;
            Assert.Greater(score, 0);

            hud.RaiseMenu();
            Assert.AreEqual(GameState.Playing, flow.State, "the menu button only exists on the pause menu and the game over card");

            flow.SetPaused(true);
            hud.RaiseMenu();
            Assert.AreEqual(GameState.Title, flow.State);
            Assert.AreEqual(GameState.Title, hud.Screen);
            Assert.AreEqual(0, sim.AliveCount(Team.Enemy), "the arena was cleared");
            Assert.IsNotNull(sim.Player, "the player's egg waits behind the menu");
            Assert.AreEqual(score, flow.Best, "leaving a clean run keeps its score as the best");

            // And from the game over card.
            flow.StartRun();
            Pump(flow, sim, 2f);
            sim.Damage(sim.Player, 1e6f, null, CrushCause.Impact);
            Pump(flow, sim, GameTuning.DeathBeatSeconds + 0.3f);
            Assert.AreEqual(GameState.GameOver, flow.State);
            hud.RaiseMenu();
            Assert.AreEqual(GameState.GameOver, flow.State, "an early click is ignored");
            Pump(flow, sim, GameTuning.GameOverInputDelay + 0.1f);
            hud.RaiseMenu();
            Assert.AreEqual(GameState.Title, flow.State);
            Assert.AreEqual(0, sim.AliveCount(Team.Enemy));
        }

        [Test]
        public void Flow_TouchPauseButtonPausesOnlyWhilePlaying()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 8);

            hud.RaisePause();
            Assert.AreEqual(GameState.Title, flow.State);
            flow.StartRun();
            hud.RaisePause();
            Assert.AreEqual(GameState.Paused, flow.State);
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

        [Test]
        public void Flow_StatusCarriesTheAbilityCooldownToTheHud()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 4);
            flow.StartRun();
            Pump(flow, sim, 0.5f);
            Assert.IsTrue(hud.LastStatus.HasAbility);
            Assert.AreEqual(1f, hud.LastStatus.AbilityReady01, 0.001f);

            sim.Player.AbilityCooldownLeft = sim.Player.Stats.AbilityCooldown * 0.25f;
            Pump(flow, sim, Frame);
            Assert.AreEqual(0.75f, hud.LastStatus.AbilityReady01, 0.02f);
            Assert.AreEqual(sim.Player.Stats.AbilityCooldown * 0.25f, hud.LastStatus.AbilityCooldownLeft, 0.05f);
        }

        [Test]
        public void Flow_AbilityReadyCuePlaysOnceWhenTheCooldownEnds()
        {
            GameObject host = NewHost();
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
            hud.AudioDirector = NewAudio(host, name => MakeClip(clips, name, 0.2f));
            hud.AudioDirector.Unlock();
            GameFlow flow = NewFlow(sim, hud, 12);
            flow.StartRun();
            Pump(flow, sim, 0.5f);

            sim.Player.AbilityCooldownLeft = 3f;
            Pump(flow, sim, 0.3f);
            int before = hud.AudioDirector.PlayedCount;
            sim.Player.AbilityCooldownLeft = 0f;
            Pump(flow, sim, Frame);
            Assert.AreEqual(before + 1, hud.AudioDirector.PlayedCount, "one soft cue when the smash is ready again");
            Assert.AreSame(clips[GameAssets.Sfx.AbilityReady], hud.AudioDirector.LastClip);
            Pump(flow, sim, 0.5f);
            Assert.AreEqual(before + 1, hud.AudioDirector.PlayedCount, "and not again while it stays ready");
        }

        // ---- Brains ----

        [Test]
        public void Brains_ChargerWindsUpThenDashesAndAHitCancelsTheWindup()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            EggStats playerStats = EggPresets.Player();
            playerStats.MaxShell = 1e6f;
            Egg player = sim.Spawn(EggKind.Player, Team.Player, playerStats, new Vector2(3f, 0f), Vector2.zero, null, 1);
            ChargerBrain brain = new ChargerBrain(42, 1);
            int warnings = 0;
            brain.WindupStarted = e => warnings++;
            Egg charger = sim.Spawn(EggKind.Charger, Team.Enemy, EggPresets.Charger(), new Vector2(-2f, 0f), Vector2.zero, brain, 1);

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
                    Assert.Greater(c.DashDir.sqrMagnitude, 0.5f, "the warning lane has a direction while winding up");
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
            Assert.AreEqual(telegraphs, warnings, "the warning callback fires once per telegraph");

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
                Assert.IsFalse(chaser.Control.Ability);
                Assert.IsFalse(tank.Control.Ability);
            }

            Assert.Less((chaser.Position - player.Position).magnitude, 2.5f);
            Assert.Less((tank.Position - player.Position).magnitude, tankStart - 2f);
            Assert.LessOrEqual(tankTop, EggPresets.Tank().MaxSpeed * 1.25f);

            // Nobody to fight: the brains idle without throwing.
            sim.Despawn(player);
            for (int step = 0; step < 60; step++)
            {
                sim.Step();
            }
        }

        // ---- Audio: the pure parts ----

        [Test]
        public void Audio_VoicePoolNeverDropsACrack()
        {
            VoicePool pool = new VoicePool(4);

            // Fill the pool with sounds that last long.
            for (int i = 0; i < 4; i++)
            {
                Assert.GreaterOrEqual(pool.Acquire(SoundPriority.Low, 0f, 10f, false), 0);
            }

            Assert.AreEqual(4, pool.BusyCount(1f));
            Assert.AreEqual(-1, pool.Acquire(SoundPriority.Low, 0.1f, 1f, false), "an equal sound may not take a busy voice");
            Assert.AreEqual(-1, pool.Acquire(SoundPriority.Low - 1, 0.1f, 1f, false), "a weaker sound is dropped");
            Assert.GreaterOrEqual(pool.Acquire(SoundPriority.Normal, 0.2f, 10f, false), 0, "a stronger sound takes one");

            // Cracks take over from anything weaker, and from older cracks when only cracks are left.
            for (int i = 0; i < 20; i++)
            {
                int voice = pool.Acquire(SoundPriority.Crack, 1f + i * 0.01f, 10f, true);
                Assert.GreaterOrEqual(voice, 0, "crack number " + i + " found a voice");
            }

            Assert.AreEqual(4, pool.BusyCount(2f));
            Assert.AreEqual(-1, pool.Acquire(SoundPriority.Ui, 2f, 1f, false), "nothing but a crack may take a voice that holds a crack");
        }

        [Test]
        public void Audio_VoicePoolReusesAVoiceWhenItsSoundHasEnded()
        {
            VoicePool pool = new VoicePool(2);
            int a = pool.Acquire(SoundPriority.Normal, 0f, 1f, false);
            int b = pool.Acquire(SoundPriority.Normal, 0f, 3f, false);
            Assert.AreNotEqual(a, b);
            Assert.AreEqual(-1, pool.Acquire(SoundPriority.Normal, 0.5f, 1f, false));
            Assert.AreEqual(a, pool.Acquire(SoundPriority.Normal, 1.5f, 1f, false), "the shorter sound has ended, its voice is free");
        }

        [Test]
        public void Audio_GateStopsAPileUpFromMachineGunning()
        {
            SoundGate gate = new SoundGate(3);
            Assert.IsTrue(gate.Allow(0, 1f, 0.05f));
            Assert.IsFalse(gate.Allow(0, 1.01f, 0.05f));
            Assert.IsFalse(gate.Allow(0, 1.049f, 0.05f));
            Assert.IsTrue(gate.Allow(0, 1.06f, 0.05f));
            Assert.IsTrue(gate.Allow(1, 1.06f, 0.05f), "another channel is not held back");
        }

        // ---- Audio: the director (decisions only, no sound is made) ----

        [Test]
        public void Audio_NothingPlaysBeforeTheFirstGesture()
        {
            GameObject host = NewHost();
            Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
            AudioDirector audio = NewAudio(host, name => MakeClip(clips, name, 0.2f));
            GameLoopFakeSim sim = new GameLoopFakeSim();
            audio.Bind(sim);

            audio.PlayClick();
            sim.RaiseCrush(MakeCrush(sim, 0.78f, 0));
            audio.Tick(0.2f);
            Assert.IsFalse(audio.Unlocked);
            Assert.AreEqual(0, audio.PlayedCount, "browsers block sound before the first click, so the game makes none");

            audio.Unlock();
            audio.PlayClick();
            Assert.AreEqual(1, audio.PlayedCount);
            Assert.AreSame(clips[GameAssets.Sfx.UiClick], audio.LastClip);
        }

        [Test]
        public void Audio_CrushPlaysACrackThenASplatAFewHundredthsLater()
        {
            GameObject host = NewHost();
            Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
            AudioDirector audio = NewAudio(host, name => MakeClip(clips, name, 0.3f));
            audio.Unlock();
            GameLoopFakeSim sim = new GameLoopFakeSim();
            audio.Bind(sim);

            sim.RaiseCrush(MakeCrush(sim, 0.78f, 0));
            Assert.AreEqual(1, audio.CracksPlayed, "the crack is immediate");
            Assert.AreEqual(0, audio.SplatsPlayed);
            Assert.IsTrue(Array.IndexOf(GameAssets.Sfx.Crack, NameOf(clips, audio.LastClip)) >= 0, "a crack variant");

            audio.Tick(GameTuning.SplatDelay * 0.5f);
            Assert.AreEqual(0, audio.SplatsPlayed, "not yet");
            audio.Tick(GameTuning.SplatDelay);
            Assert.AreEqual(1, audio.SplatsPlayed, "the splat follows");
            Assert.IsTrue(Array.IndexOf(GameAssets.Sfx.Splat, NameOf(clips, audio.LastClip)) >= 0, "a splat variant");
            Assert.AreEqual(0, audio.CracksDropped);
        }

        [Test]
        public void Audio_BiggerEggsCrackDeeperAndVariantsDoNotRepeat()
        {
            GameObject host = NewHost();
            Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
            AudioDirector audio = NewAudio(host, name => MakeClip(clips, name, 0.3f));
            audio.Unlock();
            GameLoopFakeSim sim = new GameLoopFakeSim();
            audio.Bind(sim);

            float smallest = float.MaxValue;
            float biggest = 0f;
            AudioClip previous = null;
            for (int i = 0; i < 40; i++)
            {
                Idle(audio, 1.2f);
                sim.RaiseCrush(MakeCrush(sim, EggPresets.Chaser().Radius, 0));
                smallest = Mathf.Min(smallest, audio.LastPitch);
                Assert.AreNotSame(previous, audio.LastClip, "never the same crack twice in a row");
                previous = audio.LastClip;
            }

            for (int i = 0; i < 40; i++)
            {
                Idle(audio, 1.2f);
                sim.RaiseCrush(MakeCrush(sim, EggPresets.Tank().Radius, 0));
                biggest = Mathf.Max(biggest, audio.LastPitch);
            }

            Assert.Less(biggest, smallest, "every tank crack is deeper than every chaser crack");
        }

        [Test]
        public void Audio_CracksSurviveAFullVoicePool()
        {
            GameObject host = NewHost();
            Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
            AudioDirector audio = NewAudio(host, name => MakeClip(clips, name, 5f));
            audio.Unlock();
            GameLoopFakeSim sim = new GameLoopFakeSim();
            audio.Bind(sim);

            // Every voice busy with long sounds.
            for (int i = 0; i < AudioDirector.VoiceCount + 4; i++)
            {
                audio.PlayWaveStart();
            }

            Assert.Greater(audio.DroppedCount, 0, "the pool was really full");

            for (int i = 0; i < 40; i++)
            {
                sim.RaiseCrush(MakeCrush(sim, 0.9f, 0));
            }

            // Cracks of one burst are spread out in time, so let the delayed ones start.
            Idle(audio, 1f);

            Assert.AreEqual(40, audio.CracksPlayed, "every crack played");
            Assert.AreEqual(0, audio.CracksDropped, "the voice cap never drops a crack");
        }

        [Test]
        public void Audio_HitsAreRateLimitedAndChooseLightOrHeavy()
        {
            GameObject host = NewHost();
            Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
            AudioDirector audio = NewAudio(host, name => MakeClip(clips, name, 0.2f));
            audio.Unlock();
            GameLoopFakeSim sim = new GameLoopFakeSim();
            audio.Bind(sim);
            Egg a = sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), Vector2.zero, Vector2.zero, null, 1);
            Egg b = sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(2f, 0f), Vector2.zero, null, 1);

            for (int i = 0; i < 10; i++)
            {
                sim.RaiseHit(MakeHit(a, b, 0.9f, true));
            }

            Assert.AreEqual(1, audio.PlayedCount, "a pile-up of hits in one instant plays one sound");
            Assert.IsTrue(Array.IndexOf(GameAssets.Sfx.HitHeavy, NameOf(clips, audio.LastClip)) >= 0, "a hard damaging hit is heavy");

            audio.Tick(GameTuning.HitMinInterval + 0.01f);
            sim.RaiseHit(MakeHit(a, b, 0.3f, false));
            Assert.AreEqual(2, audio.PlayedCount);
            Assert.IsTrue(Array.IndexOf(GameAssets.Sfx.HitLight, NameOf(clips, audio.LastClip)) >= 0, "a soft bump is light");

            audio.Tick(GameTuning.HitMinInterval + 0.01f);
            sim.RaiseHit(MakeHit(a, b, 0.05f, false));
            Assert.AreEqual(2, audio.PlayedCount, "a tiny bump is silent");
        }

        [Test]
        public void Audio_CuesForTheAbilityDashHurtHealWallAndWarning()
        {
            GameObject host = NewHost();
            Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
            AudioDirector audio = NewAudio(host, name => MakeClip(clips, name, 0.2f));
            audio.Unlock();
            GameLoopFakeSim sim = new GameLoopFakeSim();
            audio.Bind(sim);
            Egg player = sim.Spawn(EggKind.Player, Team.Player, EggPresets.Player(), Vector2.zero, Vector2.zero, null, 1);
            Egg enemy = sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(2f, 0f), Vector2.zero, null, 1);

            sim.RaiseAbility(player);
            Assert.AreSame(clips[GameAssets.Sfx.AbilitySwing], audio.LastClip, "the swing");

            HitEvent byAbility = MakeHit(player, enemy, 1f, true);
            byAbility.ByAbility = true;
            sim.RaiseHit(byAbility);
            Assert.AreSame(clips[GameAssets.Sfx.AbilityHit], audio.LastClip, "the hammer lands");

            sim.RaiseDash(player);
            Assert.AreSame(clips[GameAssets.Sfx.Dash], audio.LastClip, "the player's dash");

            sim.RaiseHeal(player, 6f);
            Assert.AreSame(clips[GameAssets.Sfx.Heal], audio.LastClip, "the heal");

            Idle(audio, 1f);
            WallSlamEvent slam = new WallSlamEvent();
            slam.Egg = player;
            slam.Damage = 5f;
            slam.Intensity01 = 0.8f;
            sim.RaiseWallSlam(slam);
            Assert.AreSame(clips[GameAssets.Sfx.PlayerHurt], audio.LastClip, "the wall sound, then the hurt sound for the player");
            Assert.GreaterOrEqual(audio.PlayedCount, 5);

            Idle(audio, 1f);
            int before = audio.PlayedCount;
            sim.RaiseHit(MakeHit(player, enemy, 0.8f, true, 0f, 12f));
            Assert.Greater(audio.PlayedCount, before);
            Idle(audio, 1f);
            audio.PlayChargeWarn();
            Assert.AreSame(clips[GameAssets.Sfx.ChargeWarn], audio.LastClip, "the charger warning");
            audio.PlayAbilityReady();
            Assert.AreSame(clips[GameAssets.Sfx.AbilityReady], audio.LastClip, "the ready cue");
        }

        [Test]
        public void Audio_TheSoundSwitchSilencesEverythingAtOnce()
        {
            GameObject host = NewHost();
            Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
            AudioDirector audio = NewAudio(host, name => MakeClip(clips, name, 0.3f));
            audio.Unlock();
            GameLoopFakeSim sim = new GameLoopFakeSim();
            audio.Bind(sim);

            GameSettings.SoundOn = false;
            audio.ApplySettings();
            sim.RaiseCrush(MakeCrush(sim, 0.8f, 0));
            audio.PlayClick();
            audio.Tick(0.5f);
            Assert.AreEqual(0, audio.PlayedCount, "no sound at all while the switch is off");

            GameSettings.SoundOn = true;
            audio.ApplySettings();
            sim.RaiseCrush(MakeCrush(sim, 0.8f, 0));
            Assert.AreEqual(1, audio.CracksPlayed, "and it plays again at once");
        }

        [Test]
        public void Audio_MusicFadesInDucksAndTheMusicSwitchWorksAtOnce()
        {
            GameObject host = NewHost();
            Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
            AudioDirector audio = NewAudio(host, name => MakeClip(clips, name, 2f));

            Idle(audio, 1f);
            Assert.IsFalse(audio.MusicPlaying, "no music before the first gesture");

            audio.Unlock();
            audio.Tick(0.1f);
            Assert.IsTrue(audio.MusicPlaying);
            Assert.Less(audio.MusicLevel, GameTuning.MusicVolume * 0.2f, "it fades in, it does not jump");
            for (int i = 0; i < 40; i++)
            {
                audio.Tick(0.1f);
            }

            Assert.AreEqual(GameTuning.MusicVolume, audio.MusicLevel, 0.01f);

            audio.SetDucked(true);
            for (int i = 0; i < 40; i++)
            {
                audio.Tick(0.1f);
            }

            Assert.AreEqual(GameTuning.MusicVolume * GameTuning.MusicDuckFactor, audio.MusicLevel, 0.01f, "quieter while paused or picking");

            GameSettings.MusicOn = false;
            audio.ApplySettings();
            Assert.AreEqual(0f, audio.MusicLevel, 0.0001f, "the switch silences the music at once");
            Assert.IsFalse(audio.MusicPlaying);
            Idle(audio, 1f);
            Assert.IsFalse(audio.MusicPlaying, "and it stays off");

            GameSettings.MusicOn = true;
            audio.SetDucked(false);
            audio.Tick(0.1f);
            Assert.IsTrue(audio.MusicPlaying, "turned on again it fades back in");
        }

        [Test]
        public void Audio_MissingClipsAreSilentAndHarmless()
        {
            GameObject host = NewHost();
            AudioDirector audio = NewAudio(host, name => null);
            audio.Unlock();
            GameLoopFakeSim sim = new GameLoopFakeSim();
            audio.Bind(sim);
            Egg player = sim.Spawn(EggKind.Player, Team.Player, EggPresets.Player(), Vector2.zero, Vector2.zero, null, 1);
            Egg enemy = sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(2f, 0f), Vector2.zero, null, 1);

            sim.RaiseCrush(MakeCrush(sim, 0.8f, 0));
            sim.RaiseHit(MakeHit(player, enemy, 0.9f, true));
            sim.RaiseAbility(player);
            sim.RaiseDash(player);
            sim.RaiseHeal(player, 6f);
            audio.PlayClick();
            audio.PlayPick();
            audio.PlayWaveStart();
            audio.PlayWaveClear();
            audio.PlayGameOver();
            audio.PlayChargeWarn();
            audio.PlayAbilityReady();
            Idle(audio, 1f);
            Assert.AreEqual(0, audio.PlayedCount);
            Assert.AreEqual(0, audio.DroppedCount);
            Assert.IsFalse(audio.MusicPlaying);
        }

        [Test]
        public void Settings_SwitchesStartOnAndKeepTheirValues()
        {
            Assert.IsTrue(GameSettings.SoundOn);
            Assert.IsTrue(GameSettings.MusicOn);
            GameSettings.SoundOn = false;
            Assert.IsFalse(GameSettings.SoundOn);
            Assert.IsTrue(GameSettings.MusicOn, "the two switches are independent");
            GameSettings.MusicOn = false;
            GameSettings.SoundOn = true;
            Assert.IsTrue(GameSettings.SoundOn);
            Assert.IsFalse(GameSettings.MusicOn);
        }

        // ---- HUD wiring (edit mode: builds the real uGUI, without an EventSystem) ----

        [Test]
        public void Hud_TextsHaveAFontAndOnlyThePlayButtonsCatchPressesWhilePlaying()
        {
            Assert.IsNotNull(TextType, "UnityEngine.UI is loaded");
            GameObject host = NewHost();
            GameHud hud = NewHud(host);
            Component[] texts = host.GetComponentsInChildren(TextType, true);
            Assert.Greater(texts.Length, 20);
            for (int i = 0; i < texts.Length; i++)
            {
                Assert.IsNotNull(Read<UnityEngine.Object>(texts[i], "font"), texts[i].name + " has a font");
            }

            hud.TouchMode = true;
            hud.SetScreen(GameState.Playing);
            Settle(hud);
            Transform controls = host.transform.Find("HUD/PlayControls");
            Assert.IsNotNull(controls);
            Component[] graphics = host.GetComponentsInChildren(GraphicType, false);
            Assert.Greater(graphics.Length, 5);
            int catching = 0;
            for (int i = 0; i < graphics.Length; i++)
            {
                if (Read<bool>(graphics[i], "raycastTarget"))
                {
                    catching++;
                    Assert.IsTrue(graphics[i].transform.IsChildOf(controls), graphics[i].name + " must not catch presses while playing");
                }
            }

            Assert.AreEqual(3, catching, "the ability, dash and pause buttons are the only things that catch a press");
            Assert.IsNotNull(HudInput.IsOverControl, "the HUD tells the player brain where its buttons are");
            Assert.IsFalse(HudInput.Over(new Vector2(-5000f, -5000f)));

            hud.SetScreen(GameState.Title);
            Settle(hud);
            Assert.IsFalse(controls.gameObject.activeSelf, "the play buttons are gone on the menu");
            for (int x = 0; x <= Screen.width; x += 100)
            {
                Assert.IsFalse(HudInput.Over(new Vector2(x, 40f)), "no press is claimed by a hidden button");
            }
        }

        [Test]
        public void Hud_MenuButtonsRaiseTheRightEventsAndTheFirstClickUnlocksSound()
        {
            GameObject host = NewHost();
            GameHud hud = NewHud(host);
            hud.Audio.DryRun = true;
            int starts = 0;
            int howTos = 0;
            int backs = 0;
            int resumes = 0;
            int menus = 0;
            int pauses = 0;
            List<int> picks = new List<int>();
            hud.StartRequested += () => starts++;
            hud.HowToPlayRequested += () => howTos++;
            hud.BackRequested += () => backs++;
            hud.ResumeRequested += () => resumes++;
            hud.MenuRequested += () => menus++;
            hud.PauseRequested += () => pauses++;
            hud.UpgradePicked += picks.Add;

            Assert.IsFalse(hud.Audio.Unlocked);
            Click(host, "HUD/MenuButtons/Play");
            Assert.IsTrue(hud.Audio.Unlocked, "a click allows sound");
            Click(host, "HUD/MenuButtons/HowToPlay");
            Click(host, "HUD/HowToScreen/Card/Back");
            Click(host, "HUD/PauseScreen/Card/Resume");
            Click(host, "HUD/PauseScreen/Card/Restart");
            Click(host, "HUD/PauseScreen/Card/Menu");
            Click(host, "HUD/GameOverScreen/Card/PlayAgain");
            Click(host, "HUD/GameOverScreen/Card/Menu");
            Assert.AreEqual(3, starts, "PLAY, RESTART and PLAY AGAIN");
            Assert.AreEqual(1, howTos);
            Assert.AreEqual(1, backs);
            Assert.AreEqual(1, resumes);
            Assert.AreEqual(2, menus);

            UpgradeDef[] offers = { UpgradeCatalog.All[0], UpgradeCatalog.All[4], UpgradeCatalog.All[11] };
            hud.ShowOffers(offers, 3, new int[UpgradeCatalog.Count], 2);
            for (int i = 0; i < 3; i++)
            {
                Click(host, "HUD/PickScreen/Cards/Card" + (i + 1));
            }

            Assert.AreEqual(new List<int> { 0, 1, 2 }, picks);
            Assert.AreEqual(0, pauses);
        }

        [Test]
        public void Hud_SoundAndMusicSwitchesToggleSaveAndRelabel()
        {
            GameObject host = NewHost();
            GameHud hud = NewHud(host);
            hud.Audio.DryRun = true;
            Assert.IsTrue(HasText(host, "SOUND: ON"));
            Assert.IsTrue(HasText(host, "MUSIC: ON"));

            Click(host, "HUD/MenuButtons/Sound");
            Assert.IsFalse(GameSettings.SoundOn);
            Assert.IsTrue(GameSettings.MusicOn);
            Assert.IsTrue(HasText(host, "SOUND: OFF"));
            Click(host, "HUD/PauseScreen/Card/Music");
            Assert.IsFalse(GameSettings.MusicOn);
            Assert.IsTrue(HasText(host, "MUSIC: OFF"));

            Click(host, "HUD/PauseScreen/Card/Sound");
            Assert.IsTrue(GameSettings.SoundOn);
            Assert.IsTrue(HasText(host, "SOUND: ON"));
        }

        [Test]
        public void Hud_AbilityButtonActsOnPressAndShowsItsCooldown()
        {
            GameObject host = NewHost();
            GameHud hud = NewHud(host);
            hud.SetScreen(GameState.Playing);
            Settle(hud);

            Transform ability = host.transform.Find("HUD/PlayControls/Ability");
            Assert.IsNotNull(ability);
            Press(ability);
            Assert.IsTrue(HudInput.AbilityRequested, "the request is made when the button goes down");
            Assert.IsFalse(HudInput.DashRequested);

            // The player brain takes it. An untaken request is dropped after a moment.
            HudInput.AbilityRequested = false;
            Press(ability);
            Assert.IsTrue(HudInput.AbilityRequested);
            for (int i = 0; i < 20; i++)
            {
                hud.Tick(0.1f);
            }

            Assert.IsFalse(HudInput.AbilityRequested, "a press nobody took does not fire later");

            // A cooling smash shows the seconds left, a ready one shows its name.
            HudStatus status = new HudStatus();
            status.Shell = 50f;
            status.MaxShell = 100f;
            status.HasAbility = true;
            status.AbilityReady01 = 0.25f;
            status.AbilityCooldownLeft = 6f;
            status.DashReady01 = 1f;
            hud.SetStatus(status);
            Assert.IsTrue(HasText(host, "6"));
            Assert.IsFalse(HasText(host, "SMASH"), "while it recharges the button counts seconds instead of showing its name");
            status.AbilityReady01 = 1f;
            status.AbilityCooldownLeft = 0f;
            hud.SetStatus(status);
            Assert.IsTrue(HasText(host, "SMASH"));
        }

        [Test]
        public void Hud_TouchModeAddsDashAndPauseButtonsThatActOnPress()
        {
            GameObject host = NewHost();
            GameHud hud = NewHud(host);
            hud.SetScreen(GameState.Playing);
            hud.TouchMode = false;
            Settle(hud);
            Assert.IsFalse(host.transform.Find("HUD/PlayControls/Dash").gameObject.activeSelf);
            Assert.IsFalse(host.transform.Find("HUD/PlayControls/Pause").gameObject.activeSelf);
            Assert.IsTrue(host.transform.Find("HUD/PlayControls/Ability").gameObject.activeSelf);

            hud.TouchMode = true;
            Settle(hud);
            Transform dash = host.transform.Find("HUD/PlayControls/Dash");
            Transform pause = host.transform.Find("HUD/PlayControls/Pause");
            Assert.IsTrue(dash.gameObject.activeSelf);
            Assert.IsTrue(pause.gameObject.activeSelf);

            int pauses = 0;
            hud.PauseRequested += () => pauses++;
            Press(dash);
            Assert.IsTrue(HudInput.DashRequested);
            Press(pause);
            Assert.AreEqual(1, pauses);

            // Outside the play state the buttons do nothing.
            HudInput.Reset();
            hud.SetScreen(GameState.Paused);
            Settle(hud);
            Press(dash);
            Assert.IsFalse(HudInput.DashRequested);
        }

        [Test]
        public void Hud_StatusShowsTheNumbers()
        {
            GameObject host = NewHost();
            GameHud hud = NewHud(host);
            HudStatus status = new HudStatus();
            status.Shell = 72.4f;
            status.MaxShell = 100f;
            status.DashReady01 = 1f;
            status.HasAbility = true;
            status.AbilityReady01 = 1f;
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

        [Test]
        public void Hud_GameOverCardSaysWhenTheScoreWasNotSaved()
        {
            GameObject host = NewHost();
            GameHud hud = NewHud(host);

            hud.ShowGameOver(120, 300, false, 4, false);
            Assert.IsTrue(HasText(host, "120"));
            Assert.IsTrue(HasText(host, "Best 300"));
            Assert.IsTrue(HasText(host, "You reached wave 4"));
            Assert.IsFalse(HasTextContaining(host, "not saved"));

            hud.ShowGameOver(500, 300, true, 6, false);
            Assert.IsTrue(HasText(host, "NEW BEST!"));

            hud.ShowGameOver(99999, 300, false, 6, true);
            Assert.IsTrue(HasTextContaining(host, "Score not saved: this run could not be verified."));
            Assert.IsFalse(HasText(host, "NEW BEST!"));
        }

        [Test]
        public void Hud_HowToPlayExplainsSteeringDashAndTheCarrotSmashForBothInputs()
        {
            GameObject host = NewHost();
            GameHud hud = NewHud(host);
            Assert.IsTrue(HasText(host, "KEYBOARD"));
            Assert.IsTrue(HasText(host, "TOUCH"));
            Assert.IsTrue(HasTextContaining(host, "W A S D"));
            Assert.IsTrue(HasTextContaining(host, "Space or left click"));
            Assert.IsTrue(HasTextContaining(host, "E or right click"));
            Assert.IsTrue(HasTextContaining(host, "drag anywhere"));
            Assert.IsTrue(HasTextContaining(host, "SMASH button"));
            Assert.IsTrue(HasTextContaining(host, "CARROT SMASH"));
        }

        [Test]
        public void Hud_HowToPlayNoLongerOffersTheMouseForSteering()
        {
            GameObject host = NewHost();
            GameHud hud = NewHud(host);
            Assert.IsFalse(HasTextContaining(host, "mouse or WASD"));
            Assert.IsFalse(HasTextContaining(host, "MOUSE AND KEYBOARD"));
        }

        [Test]
        public void Hud_HowToPlayExplainsTheGuardWithTheNumberFromTheRules()
        {
            GameObject host = NewHost();
            GameHud hud = NewHud(host);
            int percent = Mathf.RoundToInt((1f - Mathf.Clamp01(new ArenaConfig().PlayerGuardTaken)) * 100f);
            Assert.IsTrue(HasTextContaining(host, "GUARD"));
            Assert.IsTrue(HasTextContaining(host, percent + "% less damage"));
        }

        [Test]
        public void StickSteer_IsNothingInTheDeadZone_ThenGrowsToFullAtTheReach()
        {
            const float radius = 100f;
            const float dead = 0.2f;
            Assert.AreEqual(0f, EasterGame.PlayerBrain.StickSteer(new Vector2(15f, 0f), radius, dead).magnitude, 1e-5f, "inside the dead zone");
            Assert.AreEqual(0f, EasterGame.PlayerBrain.StickSteer(Vector2.zero, radius, dead).magnitude, 1e-5f, "no offset");

            Vector2 half = EasterGame.PlayerBrain.StickSteer(new Vector2(0f, 60f), radius, dead);
            Assert.AreEqual(0f, half.x, 1e-5f);
            Assert.AreEqual(0.5f, half.y, 1e-4f, "halfway between the dead zone and the reach");

            Vector2 full = EasterGame.PlayerBrain.StickSteer(new Vector2(-100f, 0f), radius, dead);
            Assert.AreEqual(-1f, full.x, 1e-4f, "full throttle at the reach, screen left is arena -x");

            Vector2 beyond = EasterGame.PlayerBrain.StickSteer(new Vector2(300f, 400f), radius, dead);
            Assert.AreEqual(1f, beyond.magnitude, 1e-4f, "never more than full throttle");
            Assert.AreEqual(0.6f, beyond.x, 1e-4f);
            Assert.AreEqual(0.8f, beyond.y, 1e-4f);

            Assert.AreEqual(0f, EasterGame.PlayerBrain.StickSteer(new Vector2(50f, 0f), 0f, dead).magnitude, 1e-5f, "a stick with no reach steers nothing");
        }

        [Test]
        public void Hud_NoLongDashesAnywhereOnScreen()
        {
            GameObject host = NewHost();
            GameHud hud = NewHud(host);
            char longDash = (char)8212;
            char mediumDash = (char)8211;
            Component[] texts = host.GetComponentsInChildren(TextType, true);
            for (int i = 0; i < texts.Length; i++)
            {
                string content = Read<string>(texts[i], "text");
                Assert.IsTrue(content.IndexOf(longDash) < 0 && content.IndexOf(mediumDash) < 0, texts[i].name);
            }
        }

        // ---- Helpers ----

        private GameObject NewHost()
        {
            GameObject host = new GameObject("GameLoopTestHost");
            hosts.Add(host);
            return host;
        }

        private static GameHud NewHud(GameObject host)
        {
            GameHud hud = GameHud.Create(host.transform, false);

            // No sound is made by a test, and no key pressed by the person running it can unlock one.
            hud.Audio.DryRun = true;
            hud.Audio.PollGestures = false;
            return hud;
        }

        private static AudioDirector NewAudio(GameObject host, Func<string, AudioClip> loader)
        {
            AudioDirector audio = AudioDirector.Create(host.transform, loader);
            audio.DryRun = true;
            audio.PollGestures = false;
            return audio;
        }

        /// <summary>Let the audio director's clock run (it takes at most 0.1 s per tick, like a slow frame).</summary>
        private static void Idle(AudioDirector audio, float seconds)
        {
            int steps = Mathf.CeilToInt(seconds / 0.1f);
            for (int i = 0; i < steps; i++)
            {
                audio.Tick(0.1f);
            }
        }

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

        private static AudioClip MakeClip(Dictionary<string, AudioClip> clips, string name, float seconds)
        {
            AudioClip clip;
            if (!clips.TryGetValue(name, out clip))
            {
                clip = AudioClip.Create(name, Mathf.Max(1, Mathf.RoundToInt(seconds * 8000f)), 1, 8000, false);
                clips[name] = clip;
            }

            return clip;
        }

        private static string NameOf(Dictionary<string, AudioClip> clips, AudioClip clip)
        {
            foreach (KeyValuePair<string, AudioClip> pair in clips)
            {
                if (pair.Value == clip)
                {
                    return pair.Key;
                }
            }

            return string.Empty;
        }

        private static CrushEvent MakeCrush(GameLoopFakeSim sim, float radius, int chainDepth)
        {
            EggStats stats = EggPresets.Chaser();
            stats.Radius = radius;
            Egg victim = new Egg();
            victim.Team = Team.Enemy;
            victim.Stats = stats;
            CrushEvent crush = new CrushEvent();
            crush.Victim = victim;
            crush.ChainDepth = chainDepth;
            return crush;
        }

        private static HitEvent MakeHit(Egg a, Egg b, float intensity, bool damaging)
        {
            return MakeHit(a, b, intensity, damaging, 0f, damaging ? 10f : 0f);
        }

        private static HitEvent MakeHit(Egg a, Egg b, float intensity, bool damaging, float damageToA, float damageToB)
        {
            HitEvent hit = new HitEvent();
            hit.A = a;
            hit.B = b;
            hit.Intensity01 = intensity;
            hit.Damaging = damaging;
            hit.DamageToA = damageToA;
            hit.DamageToB = damageToB;
            return hit;
        }

        private static T Read<T>(Component component, string propertyName)
        {
            PropertyInfo property = component.GetType().GetProperty(propertyName);
            Assert.IsNotNull(property, propertyName + " exists on " + component.GetType().Name);
            return (T)property.GetValue(component, null);
        }

        /// <summary>Press the button at a path below the test host, the way a click would.</summary>
        private static void Click(GameObject host, string path)
        {
            Transform target = host.transform.Find(path);
            Assert.IsNotNull(target, "no object at " + path);
            Component button = target.GetComponent(ButtonType);
            Assert.IsNotNull(button, "no button at " + path);
            Read<UnityEvent>(button, "onClick").Invoke();
        }

        /// <summary>Send a pointer down to an object that has an EventTrigger, like a finger touching it.</summary>
        private static void Press(Transform target)
        {
            Component trigger = target.GetComponent("EventTrigger");
            Assert.IsNotNull(trigger, target.name + " has an EventTrigger");
            Assert.IsNotNull(PointerDataType);
            object data = Activator.CreateInstance(PointerDataType, new object[] { null });
            MethodInfo method = trigger.GetType().GetMethod("OnPointerDown");
            Assert.IsNotNull(method);
            method.Invoke(trigger, new object[] { data });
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

        private static bool HasTextContaining(GameObject host, string part)
        {
            Component[] texts = host.GetComponentsInChildren(TextType, true);
            for (int i = 0; i < texts.Length; i++)
            {
                string content = Read<string>(texts[i], "text");
                if (content != null && content.IndexOf(part, StringComparison.Ordinal) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>A small stand-in for ArenaSim: kinematics, bowl, rim, dash and brakes, and a direct crush on Damage.</summary>
    internal sealed class GameLoopFakeSim : IArenaSim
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

        /// <summary>The fake keeps no seal. A test sets this false to play a sim that noticed an outside edit; Clear sets it back.</summary>
        public bool StateIntact { get; set; } = true;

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
            StateIntact = true;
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

        // Raising events by hand, for the audio tests.
        public void RaiseCrush(CrushEvent e) { if (Crushed != null) Crushed(e); }
        public void RaiseHit(HitEvent e) { if (Hit != null) Hit(e); }
        public void RaiseWallSlam(WallSlamEvent e) { if (WallSlam != null) WallSlam(e); }

        public void RaiseDash(Egg egg)
        {
            DashEvent e = new DashEvent();
            e.Egg = egg;
            if (Dashed != null)
            {
                Dashed(e);
            }
        }

        public void RaiseAbility(Egg egg)
        {
            AbilityEvent e = new AbilityEvent();
            e.Egg = egg;
            if (AbilityStarted != null)
            {
                AbilityStarted(e);
            }
        }

        public void RaiseHeal(Egg egg, float amount)
        {
            HealEvent e = new HealEvent();
            e.Egg = egg;
            e.Amount = amount;
            if (Healed != null)
            {
                Healed(e);
            }
        }

        public event Action<Egg> Spawned;
        public event Action<Egg> Removed;
#pragma warning disable CS0067
        public event Action<Egg> Launched;
        public event Action<ShockwaveEvent> Shockwave;
        public event Action<Egg> AbilityEnded;
#pragma warning restore CS0067
        public event Action<HitEvent> Hit;
        public event Action<WallSlamEvent> WallSlam;
        public event Action<CrushEvent> Crushed;
        public event Action<DashEvent> Dashed;
        public event Action<HealEvent> Healed;
        public event Action<AbilityEvent> AbilityStarted;
    }

    /// <summary>Records what the flow tells the HUD, and lets a test press its buttons.</summary>
    internal sealed class GameLoopFakeHud : IGameHud
    {
        public GameState Screen = GameState.Title;
        public readonly List<string> Banners = new List<string>();
        public HudStatus LastStatus;
        public int OfferCount;
        public int GameOverScore;
        public int GameOverWave;
        public bool GameOverNewBest;
        public bool GameOverTampered;

        /// <summary>Set by a test that wants the flow to have sound.</summary>
        public AudioDirector AudioDirector;

        public event Action StartRequested;
        public event Action ResumeRequested;
        public event Action MenuRequested;
        public event Action HowToPlayRequested;
        public event Action BackRequested;
        public event Action PauseRequested;
        public event Action<int> UpgradePicked;

        public AudioDirector Audio { get { return AudioDirector; } }

        public void Tick(float unscaledDeltaTime)
        {
            if (AudioDirector != null)
            {
                AudioDirector.Tick(unscaledDeltaTime);
            }
        }

        public void SetScreen(GameState state) { Screen = state; }
        public void SetStatus(in HudStatus status) { LastStatus = status; }
        public void ShowBanner(string text) { Banners.Add(text); }

        public void ShowOffers(UpgradeDef[] offers, int count, int[] stacks, int wave)
        {
            OfferCount = count;
        }

        public void ShowGameOver(int score, int best, bool newBest, int wave, bool tampered)
        {
            GameOverScore = score;
            GameOverWave = wave;
            GameOverNewBest = newBest;
            GameOverTampered = tampered;
        }

        public void RaiseStart() { if (StartRequested != null) StartRequested(); }
        public void RaiseResume() { if (ResumeRequested != null) ResumeRequested(); }
        public void RaiseMenu() { if (MenuRequested != null) MenuRequested(); }
        public void RaiseHowTo() { if (HowToPlayRequested != null) HowToPlayRequested(); }
        public void RaiseBack() { if (BackRequested != null) BackRequested(); }
        public void RaisePause() { if (PauseRequested != null) PauseRequested(); }
        public void RaisePick(int index) { if (UpgradePicked != null) UpgradePicked(index); }
    }
}
