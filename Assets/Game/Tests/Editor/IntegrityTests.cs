using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace EasterGame.Tests
{
    /// <summary>
    /// Tests of the sim's integrity seal (IArenaSim.StateIntact) and of whole runs with it. A shell, a cooldown or a
    /// grace timer written from outside between two steps, the way a memory editor freezes a value, is noticed at the
    /// next step and costs the run its best score. Changes through the sim's own interface, and to Stats, Brain,
    /// Control and Tint, never count, and an honest run is never marked. The fake HUD comes from GameLoopTests.cs.
    /// </summary>
    public sealed class IntegrityTests
    {
        private const float Frame = 1f / 60f;

        [SetUp]
        public void SetUp()
        {
            GameSettings.Persist = false;
            GameSettings.RestoreDefaults();
            HudInput.Reset();
        }

        [TearDown]
        public void TearDown()
        {
            GameSettings.RestoreDefaults();
            GameSettings.Persist = true;
        }

        // ---- The seal in the sim ----

        [Test]
        public void AFrozenShellIsNoticedAtTheNextStepAndStaysNoticedUntilClear()
        {
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.Steps(sim, 10);
            sim.Damage(player, 40f, null, CrushCause.Impact);
            SimTestUtil.Steps(sim, 10);
            Assert.IsTrue(sim.StateIntact, "damage through the sim is the sim's own change");

            // A memory editor writes the shell back to full between two frames.
            player.Shell = player.Stats.MaxShell;
            Assert.IsTrue(sim.StateIntact, "nothing is noticed before the sim runs again");
            sim.Step();
            Assert.IsFalse(sim.StateIntact);

            // It stays noticed, whatever happens next, until the arena is cleared.
            player.Shell = 60f;
            SimTestUtil.Steps(sim, 30);
            Assert.IsFalse(sim.StateIntact);
            sim.Clear();
            Assert.IsTrue(sim.StateIntact, "Clear starts a new arena, which is trusted again");
            SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.Steps(sim, 30);
            Assert.IsTrue(sim.StateIntact);

            // An edit followed by a call into the sim is noticed too: the call checks before it seals its own change.
            ArenaSim second = new ArenaSim(SimTestUtil.QuietConfig());
            Egg egg = SimTestUtil.SpawnPlayer(second, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            second.Damage(egg, 50f, null, CrushCause.Impact);
            egg.Shell = 100f;
            second.Heal(egg, 1f);
            Assert.IsFalse(second.StateIntact);
        }

        [Test]
        public void AFrozenCooldownIsNoticedAtTheNextStep()
        {
            // The Carrot Smash, kept ready by a memory editor.
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.AbilityStats());
            player.Control.Ability = true;
            sim.Step();
            Assert.Greater(player.AbilityCooldownLeft, 0f, "the hammer swung and its cooldown runs");
            SimTestUtil.Steps(sim, 60);
            Assert.IsTrue(sim.StateIntact, "a swing and its cooldown are the sim's own changes");
            player.AbilityCooldownLeft = 0f;
            sim.Step();
            Assert.IsFalse(sim.StateIntact);

            // The dash cooldown.
            ArenaSim dashSim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg dasher = SimTestUtil.SpawnPlayer(dashSim, Vector2.zero, Vector2.zero, SimTestUtil.DasherStats());
            dasher.Control.Dash = true;
            dashSim.Step();
            Assert.Greater(dasher.DashCooldownLeft, 0f, "the egg dashed and its cooldown runs");
            SimTestUtil.Steps(dashSim, 5);
            Assert.IsTrue(dashSim.StateIntact);
            dasher.DashCooldownLeft = 0f;
            dashSim.Step();
            Assert.IsFalse(dashSim.StateIntact);
        }

        [Test]
        public void AFrozenGraceTimerIsNoticedAtTheNextStep()
        {
            // The hurt grace, held open so that nothing can hurt the egg.
            ArenaConfig config = SimTestUtil.QuietConfig();
            config.PlayerHurtGrace = 0.3f;
            ArenaSim sim = new ArenaSim(config);
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            sim.Damage(player, 10f, null, CrushCause.Impact);
            FieldInfo hurtGrace = typeof(Egg).GetField("HurtGraceLeft", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.Greater((float)hurtGrace.GetValue(player), 0f, "losing shell starts the hurt grace");
            SimTestUtil.Steps(sim, 5);
            Assert.IsTrue(sim.StateIntact);
            hurtGrace.SetValue(player, 0.3f);
            sim.Step();
            Assert.IsFalse(sim.StateIntact);

            // The spawn grace, on any egg.
            ArenaSim second = new ArenaSim(SimTestUtil.QuietConfig());
            Egg enemy = SimTestUtil.SpawnEnemy(second, new Vector2(3f, 0f), Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.Steps(second, 5);
            Assert.IsTrue(second.StateIntact);
            typeof(Egg).GetField("SpawnGraceLeft", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(enemy, 100f);
            second.Step();
            Assert.IsFalse(second.StateIntact);
        }

        [Test]
        public void AnEggTurnedIntoAnotherKindForMorePointsIsNoticed()
        {
            // The points of a crush follow the victim's kind (the points themselves are constants), so a cheat engine
            // might turn a chaser into a tank instead.
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            Egg chaser = SimTestUtil.SpawnEnemy(sim, new Vector2(5f, 0f), Vector2.zero, SimTestUtil.Stats());
            SimTestUtil.Steps(sim, 10);
            Assert.IsTrue(sim.StateIntact);
            chaser.Kind = EggKind.Tank;
            sim.Step();
            Assert.IsFalse(sim.StateIntact);
        }

        [Test]
        public void AnEditedLookIsNoticedAtTheNextStep()
        {
            // The front guard is centered on Egg.Look, so a cheat engine might keep the player looking at whatever is
            // about to hit it.
            ArenaSim sim = new ArenaSim(SimTestUtil.QuietConfig());
            Egg player = SimTestUtil.SpawnPlayer(sim, Vector2.zero, Vector2.zero, SimTestUtil.Stats());
            player.Control.Steer = new Vector2(1f, 0f);
            SimTestUtil.Steps(sim, 10);
            Assert.AreEqual(1f, player.Look.x, 1e-4f, "the look followed the steering");
            Assert.IsTrue(sim.StateIntact, "a look turned by the steering is the sim's own change");

            player.Look = new Vector2(-1f, 0f);
            Assert.IsTrue(sim.StateIntact, "nothing is noticed before the sim runs again");
            sim.Step();
            Assert.IsFalse(sim.StateIntact);
        }

        [Test]
        public void ChangesThroughTheSimAndToStatsBrainControlAndTintNeverCount()
        {
            ArenaSim sim = SimTestUtil.BuildBattle(true, 2f);
            Egg player = sim.Player;

            // Event handlers call back into the sim, the way the view and the game loop do.
            sim.Hit += hit => sim.FreezeFor(0.03f);
            sim.Crushed += crush =>
            {
                if (crush.Victim.Team == Team.Enemy)
                {
                    sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(0f, -6f), Vector2.zero, new ChaseBrain(Team.Player), 1);
                }
            };

            // A brain that calls the sim from inside a step.
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(6f, 6f), Vector2.zero, new HealingBrain(), 1);

            for (int i = 0; i < 900; i++)
            {
                sim.Advance(Frame);
                Egg target = sim.Nearest(Vector2.zero, Team.Enemy);
                if (i % 50 == 0 && player.Alive)
                {
                    sim.Heal(player, 5f);
                }

                if (i % 70 == 0 && target != null)
                {
                    sim.Damage(target, 3f, player.Alive ? player : null, CrushCause.Impact);
                }

                if (i % 110 == 0)
                {
                    sim.Spawn(EggKind.Charger, Team.Enemy, EggPresets.Charger(), new Vector2(-6f, 0f), Vector2.zero, new ChaseBrain(Team.Player), -1);
                }

                if (i % 130 == 0 && target != null && target.Alive)
                {
                    sim.Despawn(target);
                }

                if (i % 40 == 0)
                {
                    // What the game loop and the upgrades may change from outside.
                    player.Stats.MaxSpeed *= 1.01f;
                    player.Stats.ImpactDamage += 0.01f;
                    player.Tint = Color.Lerp(Color.white, Color.red, (i % 400) / 400f);
                    player.Control.Steer = new Vector2(1f, 0f);
                }

                if (i == 450)
                {
                    player.Brain = new ChaseBrain(Team.Enemy);
                }
            }

            Assert.IsTrue(sim.StateIntact, "none of this is an outside edit of the sim's own state");
        }

        // ---- Whole runs ----

        [Test]
        public void AFrozenShellInARealRunMarksItAndSavesNoBest()
        {
            ArenaSim sim = new ArenaSim(new ArenaConfig());
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = new GameFlow(sim, null, hud, 77, false);
            flow.Guard.ClockCheckEnabled = false;
            flow.StartRun();

            // Wait for the first enemy and crush it, so that the run has a score to lose.
            Egg enemy = null;
            for (int i = 0; i < 60 * 5 && enemy == null; i++)
            {
                Pump(flow, sim, Frame);
                enemy = sim.Nearest(Vector2.zero, Team.Enemy);
            }

            Assert.IsNotNull(enemy, "the first wave spawned");
            sim.Damage(enemy, 1e6f, sim.Player, CrushCause.Impact);
            Assert.Greater(flow.Score, 0);
            Pump(flow, sim, 0.5f);
            Assert.IsFalse(flow.Tampered, "an honest start");

            // A memory editor holds the shell where it wants it, every frame, as a freeze tool does.
            Egg player = sim.Player;
            for (int i = 0; i < 60; i++)
            {
                player.Shell = player.Stats.MaxShell - 1f;
                Pump(flow, sim, Frame);
            }

            Assert.IsFalse(sim.StateIntact);
            Assert.IsTrue(flow.Tampered);
            Assert.AreEqual(TamperReason.StateEdited, flow.TamperedBy);

            // The run ends and saves nothing.
            sim.Damage(sim.Player, 1e6f, null, CrushCause.Impact);
            Pump(flow, sim, GameTuning.DeathBeatSeconds + 0.4f);
            Assert.AreEqual(GameState.GameOver, flow.State);
            Assert.IsTrue(hud.GameOverTampered);
            Assert.IsFalse(hud.GameOverNewBest);
            Assert.AreEqual(0, flow.Best);
        }

        [Test]
        public void AnHonestLongRunWithHealsSwingsPausesAndARestartIsNeverMarked()
        {
            ArenaSim sim = new ArenaSim(new ArenaConfig());
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = new GameFlow(sim, new AutoPilotBrain(), hud, 2024, false);

            // The frames below run far faster than real time, so the clock check stays off. The tuning check is on,
            // as it is in a build.
            flow.Guard.ClockCheckEnabled = false;
            flow.Guard.TuningCheckEnabled = true;

            int heals = 0;
            int swings = 0;
            sim.Healed += e =>
            {
                if (e.Egg.Team == Team.Player)
                {
                    heals++;
                }
            };
            sim.AbilityStarted += e =>
            {
                if (e.Egg.Team == Team.Player)
                {
                    swings++;
                }
            };

            int picks = 0;
            int pauses = 0;
            int restarts = 0;
            int sincePause = 0;
            int mostWaves = 0;
            bool restartedFromPause = false;

            flow.StartRun();
            for (int frame = 0; frame < 60 * 300; frame++)
            {
                flow.Tick(Frame);
                if (flow.SimRunning)
                {
                    sim.Advance(Frame * flow.SimTimeScale);
                }

                if (!sim.StateIntact || flow.Tampered)
                {
                    Assert.Fail("an honest run was marked at frame " + frame + ": " + flow.TamperedBy + ", sim state intact: " + sim.StateIntact);
                }

                mostWaves = Mathf.Max(mostWaves, flow.Wave);
                sincePause++;

                // A small shell repair every two seconds through the sim's interface, as the upgrade heals do.
                if (frame % 120 == 60 && flow.State == GameState.Playing && sim.Player != null)
                {
                    sim.Heal(sim.Player, 3f);
                }

                switch (flow.State)
                {
                    case GameState.PickingUpgrade:
                        flow.ChooseUpgrade(HealingPick(flow));
                        picks++;
                        break;

                    case GameState.Playing:
                        if (sincePause >= 600)
                        {
                            flow.SetPaused(true);
                            pauses++;
                            sincePause = 0;
                        }

                        break;

                    case GameState.Paused:
                        if (pauses == 2 && !restartedFromPause)
                        {
                            // RESTART on the pause menu: this run ends there (and counts if clean), a new one begins.
                            hud.RaiseStart();
                            restartedFromPause = true;
                            restarts++;
                        }
                        else
                        {
                            flow.SetPaused(false);
                        }

                        break;

                    case GameState.GameOver:
                        flow.StartRun();
                        restarts++;
                        break;
                }
            }

            Assert.Greater(picks, 0, "the run cleared waves and picked upgrades");
            Assert.Greater(mostWaves, 1);
            Assert.Greater(heals, 0, "the player's shell was repaired");
            Assert.Greater(swings, 0, "the carrot hammer swung");
            Assert.GreaterOrEqual(pauses, 2, "the game was paused");
            Assert.Greater(restarts, 0, "and restarted");
        }

        [Test]
        public void ABrainThatThrowsInsideAStepDoesNotMarkTheRun()
        {
            // On the sim itself. The thrower thinks last, after the timers and every other brain have already run.
            ArenaSim sim = SimTestUtil.BuildBattle(true, 2f);
            ThrowingBrain thrower = new ThrowingBrain();
            sim.Spawn(EggKind.Chaser, Team.Enemy, EggPresets.Chaser(), new Vector2(5f, 5f), Vector2.zero, thrower, 1);
            SimTestUtil.Steps(sim, 30);
            Assert.IsTrue(sim.StateIntact);
            thrower.ThrowNext = true;
            Assert.Throws<System.InvalidOperationException>(() => sim.Step(), "the brain's exception is not swallowed");
            SimTestUtil.Steps(sim, 60);
            Assert.IsTrue(sim.StateIntact, "a step cut short by an exception is not an outside edit");

            // In a real run, where the player's own brain throws once.
            ArenaSim runSim = new ArenaSim(new ArenaConfig());
            ThrowingBrain playerBrain = new ThrowingBrain();
            GameFlow flow = new GameFlow(runSim, playerBrain, new GameLoopFakeHud(), 5, false);
            flow.Guard.ClockCheckEnabled = false;
            flow.StartRun();
            Pump(flow, runSim, 2f);
            Assert.AreEqual(GameState.Playing, flow.State);
            playerBrain.ThrowNext = true;
            Assert.Throws<System.InvalidOperationException>(() => Pump(flow, runSim, Frame));
            Pump(flow, runSim, 2f);
            Assert.IsTrue(runSim.StateIntact);
            Assert.IsFalse(flow.Tampered, "the run is not marked");
        }

        // ---- Helpers ----

        /// <summary>The same loop as GameRunner.Update.</summary>
        private static void Pump(GameFlow flow, IArenaSim sim, float seconds)
        {
            int frames = Mathf.Max(1, Mathf.RoundToInt(seconds / Frame));
            for (int i = 0; i < frames; i++)
            {
                flow.Tick(Frame);
                if (flow.SimRunning)
                {
                    sim.Advance(Frame * flow.SimTimeScale);
                }
            }
        }

        /// <summary>Take a card that repairs the shell when one is offered, else the first card.</summary>
        private static int HealingPick(GameFlow flow)
        {
            for (int i = 0; i < flow.OfferCount; i++)
            {
                UpgradeDef offer = flow.GetOffer(i);
                if (offer != null && (offer.Id == UpgradeId.ThickShell || offer.Id == UpgradeId.GluePatch || offer.Id == UpgradeId.YolkSnack))
                {
                    return i;
                }
            }

            return 0;
        }

        /// <summary>A brain that calls the sim from inside a step: it heals the egg it steers a little at every think.</summary>
        private sealed class HealingBrain : IEggBrain
        {
            public EggControl Think(IArenaSim sim, Egg self, float dt)
            {
                sim.Heal(self, 0.05f);
                EggControl control = new EggControl();
                control.Steer = SimMath.Seek(self, Vector2.zero, 1f);
                return control;
            }
        }

        /// <summary>A brain that throws from its next think once ThrowNext is set, and steers toward the middle otherwise.</summary>
        private sealed class ThrowingBrain : IEggBrain
        {
            public bool ThrowNext;

            public EggControl Think(IArenaSim sim, Egg self, float dt)
            {
                if (ThrowNext)
                {
                    ThrowNext = false;
                    throw new System.InvalidOperationException("a brain that fails");
                }

                EggControl control = new EggControl();
                control.Steer = SimMath.Seek(self, Vector2.zero, 1f);
                return control;
            }
        }
    }
}
