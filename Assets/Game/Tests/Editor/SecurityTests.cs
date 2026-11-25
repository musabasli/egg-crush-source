using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace EasterGame.Tests
{
    /// <summary>
    /// Tests of the client side anti-cheat: the masked score, the signed best score, the clock check, the
    /// plausibility rules, and a running game that is tampered with. The anti-cheat can only make cheating harder
    /// in a browser game without a server, and these tests check exactly that much.
    /// The fake simulation and the fake HUD come from GameLoopTests.cs.
    /// </summary>
    public sealed class SecurityTests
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

        // ---- The masked number ----

        [Test]
        public void SecureInt_HoldsAndAddsNumbers()
        {
            SecureInt value = new SecureInt(1);
            Assert.AreEqual(0, value.Value);
            value.Set(150);
            value.Add(25);
            Assert.AreEqual(175, value.Value);
            value.Add(-200);
            Assert.AreEqual(-25, value.Value);
            value.Set(int.MaxValue);
            Assert.AreEqual(int.MaxValue, value.Value);
            Assert.IsFalse(value.Tampered);
        }

        [Test]
        public void SecureInt_NeverStoresTheNumberItselfAndKeepsChangingItsWords()
        {
            SecureInt value = new SecureInt(2);
            value.Set(150);
            Assert.AreEqual(150, Stored(value) ^ KeyOf(value), "the number is stored masked");
            Assert.AreNotEqual(150, Stored(value), "so a scan for 150 finds nothing");

            int changed = 0;
            int last = Stored(value);
            for (int i = 0; i < 100; i++)
            {
                value.Rekey();
                Assert.AreEqual(150, value.Value, "rekeying does not change the number");
                int now = Stored(value);
                if (now != last)
                {
                    changed++;
                }

                last = now;
            }

            Assert.Greater(changed, 95, "a scan for 'unchanged' words finds nothing either");
        }

        [Test]
        public void SecureInt_NoticesEditedWords()
        {
            SecureInt stored = new SecureInt(3);
            stored.Set(150);
            SetField(stored, "stored", Stored(stored) ^ 0x55);
            Assert.AreNotEqual(150, stored.Value, "the edit changed what is read");
            Assert.IsTrue(stored.Tampered, "but it was noticed");

            SecureInt key = new SecureInt(4);
            key.Set(150);
            SetField(key, "key", KeyOf(key) ^ 0x1234);
            Assert.AreNotEqual(150, key.Value);
            Assert.IsTrue(key.Tampered, "an edited key is noticed");

            SecureInt check = new SecureInt(5);
            check.Set(150);
            FieldInfo checkField = typeof(SecureInt).GetField("check", BindingFlags.NonPublic | BindingFlags.Instance);
            checkField.SetValue(check, (uint)checkField.GetValue(check) ^ 1u);
            Assert.AreEqual(150, check.Value, "the number itself is untouched");
            Assert.IsTrue(check.Tampered, "an edited check value is noticed");
        }

        [Test]
        public void SecureInt_ResetForgetsATamperMarkButNothingElseDoes()
        {
            SecureInt value = new SecureInt(6);
            value.Set(10);
            SetField(value, "stored", Stored(value) ^ 7);
            Assert.AreNotEqual(10, value.Value);
            Assert.IsTrue(value.Tampered);
            value.Add(5);
            value.Rekey();
            Assert.IsTrue(value.Tampered, "the mark stays through later writes");
            value.Reset(0);
            Assert.IsFalse(value.Tampered, "only a new run clears it");
            Assert.AreEqual(0, value.Value);
        }

        // ---- The keyed checksum ----

        [Test]
        public void SipHash_MatchesTheReferenceVectors()
        {
            // The published SipHash-2-4 test values for the key 00 01 02 ... 0f.
            ulong key0 = 0x0706050403020100UL;
            ulong key1 = 0x0f0e0d0c0b0a0908UL;
            Assert.AreEqual(0x726fdb47dd0e0e31UL, KeyedHash.SipHash24(key0, key1, new byte[0], 0));

            byte[] fifteen = new byte[15];
            for (int i = 0; i < fifteen.Length; i++)
            {
                fifteen[i] = (byte)i;
            }

            Assert.AreEqual(0xa129ca6149be45e5UL, KeyedHash.SipHash24(key0, key1, fifteen, 15));

            // Another key or another byte gives another hash.
            ulong original = KeyedHash.SipHash24(key0, key1, fifteen, 15);
            Assert.AreNotEqual(original, KeyedHash.SipHash24(key0 ^ 1UL, key1, fifteen, 15));
            fifteen[7] ^= 1;
            Assert.AreNotEqual(original, KeyedHash.SipHash24(key0, key1, fifteen, 15));
        }

        [Test]
        public void SaveCodec_RoundTripsScores()
        {
            int[] scores = { 0, 1, 10, 55, 1250, 99999, SaveCodec.MaxBest };
            for (int i = 0; i < scores.Length; i++)
            {
                string text = SaveCodec.Encode(scores[i]);
                int back;
                Assert.IsTrue(SaveCodec.TryDecode(text, out back), text);
                Assert.AreEqual(scores[i], back);
            }

            Assert.AreEqual(SaveCodec.Encode(1250), SaveCodec.Encode(1250), "the same score always gives the same text");
            Assert.AreNotEqual(SaveCodec.Encode(1250), SaveCodec.Encode(1251));
        }

        [Test]
        public void SaveCodec_RejectsEditedForgedAndBrokenSaves()
        {
            string good = SaveCodec.Encode(1250);
            int dot = good.IndexOf('.');
            string tag = good.Substring(dot + 1);
            int back;

            Assert.IsFalse(SaveCodec.TryDecode("9999" + good.Substring(dot), out back), "a higher number with the old checksum");
            Assert.IsFalse(SaveCodec.TryDecode("1251" + good.Substring(dot), out back), "a number one higher");
            Assert.IsFalse(SaveCodec.TryDecode("1250." + FlipLast(tag), out back), "a changed checksum");
            Assert.IsFalse(SaveCodec.TryDecode("1250." + SaveCodec.Encode(1).Substring(2), out back), "the checksum of another score");
            Assert.IsFalse(SaveCodec.TryDecode("1250." + tag.Substring(0, 15), out back), "a checksum that is cut short");
            Assert.IsFalse(SaveCodec.TryDecode("1250", out back), "no checksum at all");
            Assert.IsFalse(SaveCodec.TryDecode("1250." + tag + ".1", out back), "extra parts");
            Assert.IsFalse(SaveCodec.TryDecode("-5." + tag, out back), "a negative number");
            Assert.IsFalse(SaveCodec.TryDecode("12 50." + tag, out back), "spaces");
            Assert.IsFalse(SaveCodec.TryDecode("abc." + tag, out back), "letters");
            Assert.IsFalse(SaveCodec.TryDecode("", out back), "nothing");
            Assert.IsFalse(SaveCodec.TryDecode(null, out back), "null");
            Assert.IsFalse(SaveCodec.TryDecode(new string('9', 60), out back), "a very long text");
            Assert.IsFalse(SaveCodec.TryDecode("1250", out back));
            Assert.IsFalse(SaveCodec.TryDecode("99999999999." + tag, out back), "a number that does not fit");
            Assert.AreEqual(0, back, "a rejected save gives zero");

            // Old plain saves from before the checksum are not accepted either.
            Assert.IsFalse(SaveCodec.TryDecode("4200", out back));
        }

        [Test]
        public void RunStats_IgnoresAForgedSaveAndLoadsAGoodOne()
        {
            WithSavedKey(() =>
            {
                PlayerPrefs.SetString(GameTuning.BestScoreKey, "999999.0000000000000000");
                RunStats forged = new RunStats(1);
                forged.LoadBest();
                Assert.AreEqual(0, forged.Best, "a forged best score is ignored");
                Assert.IsTrue(forged.SaveRejected);

                PlayerPrefs.SetString(GameTuning.BestScoreKey, SaveCodec.Encode(777));
                RunStats honest = new RunStats(2);
                honest.LoadBest();
                Assert.AreEqual(777, honest.Best);
                Assert.IsFalse(honest.SaveRejected);

                PlayerPrefs.DeleteKey(GameTuning.BestScoreKey);
                RunStats fresh = new RunStats(3);
                fresh.LoadBest();
                Assert.AreEqual(0, fresh.Best, "no save means zero");
                Assert.IsFalse(fresh.SaveRejected, "and no complaint");
            });
        }

        [Test]
        public void RunStats_CommitBestWritesASignedSaveAndKeepsTheHigherOne()
        {
            WithSavedKey(() =>
            {
                PlayerPrefs.DeleteKey(GameTuning.BestScoreKey);
                RunStats stats = new RunStats(4);
                stats.LoadBest();
                stats.AddScore(300);
                Assert.IsTrue(stats.CommitBest(true));
                Assert.IsTrue(stats.NewBest);
                Assert.AreEqual(300, stats.Best);

                int saved;
                Assert.IsTrue(SaveCodec.TryDecode(PlayerPrefs.GetString(GameTuning.BestScoreKey, string.Empty), out saved), "what was written passes its own check");
                Assert.AreEqual(300, saved);

                stats.Reset();
                stats.AddScore(100);
                Assert.IsFalse(stats.CommitBest(true), "a lower score is not a best");
                Assert.AreEqual(300, stats.Best);
                Assert.IsTrue(SaveCodec.TryDecode(PlayerPrefs.GetString(GameTuning.BestScoreKey, string.Empty), out saved));
                Assert.AreEqual(300, saved, "and the save is untouched");
            });
        }

        [Test]
        public void RunStats_AnEditedScoreNeverBecomesTheBest()
        {
            RunStats stats = new RunStats(5);
            stats.AddScore(120);
            FieldInfo scoreField = typeof(RunStats).GetField("score", BindingFlags.NonPublic | BindingFlags.Instance);
            SecureInt masked = (SecureInt)scoreField.GetValue(stats);
            SetField(masked, "stored", Stored(masked) ^ 0x7F7F);

            int read = stats.Score;
            Assert.AreNotEqual(120, read, "the edit shows");
            Assert.IsTrue(stats.ScoreTampered, "and is noticed");
            Assert.IsFalse(stats.CommitBest(false));
            Assert.AreEqual(0, stats.Best, "the edited number is not kept");
        }

        // ---- The clock check ----

        [Test]
        public void ClockGuard_FlagsAGameThatRunsFasterThanTheClock()
        {
            ClockGuard clock = new ClockGuard();
            Feed(clock, 2f, 2f);
            Assert.IsFalse(clock.Flagged, "two seconds of double speed are not enough");

            Feed(clock, 4f, 2f);
            Assert.IsTrue(clock.Flagged, "six seconds of double speed are");
            Assert.AreEqual(2f, clock.LastRatio, 0.05f);

            ClockGuard slight = new ClockGuard();
            Feed(slight, 60f, 1.5f);
            Assert.IsTrue(slight.Flagged, "even one and a half times is caught if it lasts");
        }

        [Test]
        public void ClockGuard_LeavesHonestPlayAlone()
        {
            ClockGuard honest = new ClockGuard();
            Feed(honest, 120f, 1f);
            Assert.IsFalse(honest.Flagged, "game time equal to real time");

            ClockGuard slow = new ClockGuard();
            Feed(slow, 120f, 0.25f);
            Assert.IsFalse(slow.Flagged, "slow motion and pauses make game time slower, never faster");

            ClockGuard jitter = new ClockGuard();
            Feed(jitter, 120f, 1.2f);
            Assert.IsFalse(jitter.Flagged, "a little drift is forgiven");

            ClockGuard spike = new ClockGuard();
            Feed(spike, 1f, 3f);
            Feed(spike, 120f, 1f);
            Assert.IsFalse(spike.Flagged, "one fast second is not a speed hack");
        }

        [Test]
        public void ClockGuard_CannotBeFooledByAlternatingFastAndHonestSeconds()
        {
            ClockGuard clock = new ClockGuard();
            for (int cycle = 0; cycle < 40 && !clock.Flagged; cycle++)
            {
                Feed(clock, 1f, 3f);
                Feed(clock, 1f, 1f);
            }

            Assert.IsTrue(clock.Flagged);
        }

        [Test]
        public void ClockGuard_IgnoresAClockThatWentBackwards()
        {
            ClockGuard clock = new ClockGuard();
            for (int i = 0; i < 1000; i++)
            {
                clock.Observe(Frame, -1f);
                clock.Observe(-1f, Frame);
            }

            Assert.IsFalse(clock.Flagged);
            Assert.AreEqual(0f, clock.Strikes, 0.0001f);
        }

        [Test]
        public void ClockGuard_LimitsAreConstantsThatAMemoryEditorCannotReach()
        {
            // A limit kept in a field could be loosened in memory, which would switch the speed check off unseen.
            // As compile-time constants the limits live in the compiled code instead, so there is nothing to edit.
            string[] limits = { "MaxRatio", "WindowSeconds", "StrikeLimit" };
            for (int i = 0; i < limits.Length; i++)
            {
                FieldInfo field = typeof(ClockGuard).GetField(limits[i], BindingFlags.Public | BindingFlags.Static);
                Assert.IsNotNull(field, limits[i]);
                Assert.IsTrue(field.IsLiteral, limits[i] + " is a compile-time constant");
            }

            string[] tuning = { "ClockMaxRatio", "ClockWindowSeconds", "ClockStrikeSeconds" };
            for (int i = 0; i < tuning.Length; i++)
            {
                Assert.IsTrue(typeof(GameTuning).GetField(tuning[i], BindingFlags.Public | BindingFlags.Static).IsLiteral, tuning[i]);
            }

            Assert.AreEqual(0, typeof(ClockGuard).GetFields(BindingFlags.Public | BindingFlags.Instance).Length, "no guard keeps a limit of its own");
        }

        [Test]
        public void RunGuard_ClockCheckUsesItsOwnRealClock()
        {
            RunGuard guard = new RunGuard();
            Assert.IsFalse(guard.ClockCheckEnabled, "off in the editor, where a script may run the game fast on purpose");
            guard.ClockCheckEnabled = true;
            double real = 0.0;
            guard.RealClock = () => real;
            guard.BeginRun();

            // Game time runs three times faster than the clock.
            for (int i = 0; i < 60 * 30 && !guard.Tampered; i++)
            {
                real += Frame / 3.0;
                guard.ObserveFrame(Frame);
            }

            Assert.IsTrue(guard.Tampered);
            Assert.AreEqual(TamperReason.SpeedHack, guard.Reason);

            // Honest time, and a pause in the middle that must not count.
            RunGuard fair = new RunGuard();
            fair.ClockCheckEnabled = true;
            double fairReal = 0.0;
            fair.RealClock = () => fairReal;
            fair.BeginRun();
            for (int i = 0; i < 60 * 30; i++)
            {
                fairReal += Frame;
                fair.ObserveFrame(Frame);
                if (i == 600)
                {
                    fair.SkipFrame();
                    fairReal += 300.0;
                }
            }

            Assert.IsFalse(fair.Tampered, "an honest run, even with a long pause in it, is not marked");

            // Switched off: nothing is flagged.
            RunGuard off = new RunGuard();
            off.ClockCheckEnabled = false;
            double offReal = 0.0;
            off.RealClock = () => offReal;
            for (int i = 0; i < 60 * 30; i++)
            {
                offReal += Frame / 5.0;
                off.ObserveFrame(Frame);
            }

            Assert.IsFalse(off.Tampered);
        }

        // ---- The plausibility rules ----

        [Test]
        public void Plausibility_ScoreCannotExceedWhatTheCrushesAndWavesCanGive()
        {
            Assert.AreEqual(0, Plausibility.MaxScore(0, 0));
            int perCrush = Plausibility.MaxPointsPerCrush;
            Assert.AreEqual(EnemyKinds.Tank.Score, perCrush);

            int limit = Plausibility.MaxScore(10, 3);
            Assert.AreEqual(10 * perCrush + GameTuning.WaveClearBonusPerWave * (1 + 2 + 3), limit);
            Assert.IsTrue(Plausibility.ScoreOk(limit, 10, 3));
            Assert.IsFalse(Plausibility.ScoreOk(limit + 1, 10, 3));
            Assert.IsFalse(Plausibility.ScoreOk(-1, 10, 3));
            Assert.IsFalse(Plausibility.ScoreOk(1000, 0, 1), "points without a single crush");
            Assert.IsTrue(Plausibility.ScoreOk(0, 0, 1));
            Assert.AreEqual(int.MaxValue, Plausibility.MaxScore(int.MaxValue, int.MaxValue / 2), "no overflow");
        }

        [Test]
        public void Plausibility_CrushesAndProgressAndPace()
        {
            Assert.IsTrue(Plausibility.CrushesOk(5, 5));
            Assert.IsFalse(Plausibility.CrushesOk(6, 5));
            Assert.IsFalse(Plausibility.CrushesOk(-1, 5));

            int[] none = new int[UpgradeCatalog.Count];
            Assert.IsTrue(Plausibility.ProgressOk(1, 0, none));

            int[] two = new int[UpgradeCatalog.Count];
            two[(int)UpgradeId.ThickShell] = 1;
            two[(int)UpgradeId.BigEgg] = 1;
            Assert.IsTrue(Plausibility.ProgressOk(3, 2, two));
            Assert.IsFalse(Plausibility.ProgressOk(4, 2, two), "a wave skipped without a pick");
            Assert.IsFalse(Plausibility.ProgressOk(3, 1, two), "more upgrades than picks");
            Assert.IsFalse(Plausibility.ProgressOk(3, 3, two), "fewer upgrades than picks");

            int[] tooMany = new int[UpgradeCatalog.Count];
            tooMany[(int)UpgradeId.YolkBlast] = UpgradeCatalog.All[(int)UpgradeId.YolkBlast].MaxStacks + 1;
            Assert.IsFalse(Plausibility.ProgressOk(tooMany[(int)UpgradeId.YolkBlast] + 1, tooMany[(int)UpgradeId.YolkBlast], tooMany), "more of one upgrade than it allows");

            int[] negative = new int[UpgradeCatalog.Count];
            negative[0] = 2;
            negative[1] = -2;
            Assert.IsFalse(Plausibility.ProgressOk(1, 0, negative), "negative stacks cancelling out");

            Assert.IsTrue(Plausibility.PaceOk(1, 0f));
            Assert.IsTrue(Plausibility.PaceOk(3, 2f * GameTuning.MinSecondsPerWave));
            Assert.IsFalse(Plausibility.PaceOk(10, 5f), "nine waves in five seconds");
        }

        [Test]
        public void Plausibility_PaceLimitStaysBelowTheTimeEveryWaveTakesAnyway()
        {
            // The intro before the first spawn and the beat after the last crush happen in game time in every wave,
            // however well the player does. If the pace limit rose above them, a perfect run could be flagged.
            float fixedTime = GameTuning.WaveIntroDelay + GameTuning.WaveClearBeat;
            Assert.Less(Plausibility.MinSecondsPerWave, fixedTime);
            Assert.Greater(Plausibility.MinSecondsPerWave, 0.5f, "a limit that low would check nothing");

            // Even a run made of the fastest possible waves passes.
            for (int wave = 1; wave <= 200; wave++)
            {
                Assert.IsTrue(Plausibility.PaceOk(wave, (wave - 1) * fixedTime), "wave " + wave);
            }
        }

        [Test]
        public void Plausibility_StatsMustMatchTheUpgradesPicked()
        {
            int[] none = new int[UpgradeCatalog.Count];
            EggStats preset = EggPresets.Player();
            Assert.IsTrue(Plausibility.StatsOk(preset, none, preset.MaxShell), "a fresh player");

            // Whatever order the upgrades come in, honest stats match.
            GameRng rng = new GameRng(11);
            for (int run = 0; run < 50; run++)
            {
                EggStats actual = EggPresets.Player();
                int[] stacks = new int[UpgradeCatalog.Count];
                int picks = rng.Range(1, 25);
                for (int p = 0; p < picks; p++)
                {
                    int id = rng.Range(0, UpgradeCatalog.Count);
                    if (stacks[id] < UpgradeCatalog.All[id].MaxStacks)
                    {
                        UpgradeCatalog.Apply((UpgradeId)id, ref actual);
                        stacks[id]++;
                    }
                }

                Assert.IsTrue(Plausibility.StatsOk(actual, stacks, actual.MaxShell), "run " + run);
            }

            // Every upgrade at its limit is still honest.
            EggStats maxed = EggPresets.Player();
            int[] all = new int[UpgradeCatalog.Count];
            for (int i = 0; i < UpgradeCatalog.Count; i++)
            {
                all[i] = Mathf.Min(UpgradeCatalog.All[i].MaxStacks, 12);
                for (int k = 0; k < all[i]; k++)
                {
                    UpgradeCatalog.Apply((UpgradeId)i, ref maxed);
                }
            }

            Assert.IsTrue(Plausibility.StatsOk(maxed, all, maxed.MaxShell), "all upgrades taken");

            // Each number that a cheat engine might change breaks the rule on its own.
            int fields = 16;
            for (int field = 0; field < fields; field++)
            {
                EggStats cheated = EggPresets.Player();
                Cheat(ref cheated, field);
                Assert.IsFalse(Plausibility.StatsOk(cheated, none, preset.MaxShell), "cheated field " + field);
            }

            Assert.IsFalse(Plausibility.StatsOk(preset, none, preset.MaxShell + 50f), "more shell than the maximum");
            Assert.IsTrue(Plausibility.StatsOk(preset, none, 1f), "less shell is simply damage");
        }

        [Test]
        public void RunGuard_FlagsEachKindOfCheatAndKeepsTheFirstReason()
        {
            RunSnapshot s = CleanSnapshot();
            s.ScoreTampered = true;
            AssertFlagged(TamperReason.ScoreMask, s);

            s = CleanSnapshot();
            s.Wave = 6;
            AssertFlagged(TamperReason.ProgressImplausible, s);

            s = CleanSnapshot();
            s.Crushes = s.Spawned + 1;
            AssertFlagged(TamperReason.CrushesImplausible, s);

            s = CleanSnapshot();
            s.Score = 50000;
            AssertFlagged(TamperReason.ScoreImplausible, s);

            s = CleanSnapshot();
            s.SimSeconds = 1f;
            AssertFlagged(TamperReason.PaceImplausible, s);

            s = CleanSnapshot();
            s.PlayerStats.MaxShell = 400f;
            AssertFlagged(TamperReason.StatsImplausible, s);

            s = CleanSnapshot();
            s.StateEdited = true;
            AssertFlagged(TamperReason.StateEdited, s);

            // The tuning check is off in the editor (ArenaConfig is tuned live there) and on in builds.
            s = CleanSnapshot();
            s.TuningChanged = true;
            RunGuard editorGuard = new RunGuard();
            Assert.IsFalse(editorGuard.TuningCheckEnabled);
            Assert.IsTrue(editorGuard.Verify(s), "changed tuning counts for nothing in the editor");
            RunGuard buildGuard = new RunGuard();
            buildGuard.TuningCheckEnabled = true;
            Assert.IsFalse(buildGuard.Verify(s));
            Assert.AreEqual(TamperReason.TuningChanged, buildGuard.Reason);

            RunGuard guard = new RunGuard();
            RunSnapshot clean = CleanSnapshot();
            Assert.IsTrue(guard.Verify(clean));
            Assert.IsFalse(guard.Tampered);

            RunSnapshot twice = CleanSnapshot();
            twice.Score = 50000;
            twice.PlayerStats.MaxShell = 400f;
            Assert.IsFalse(guard.Verify(twice));
            Assert.AreEqual(TamperReason.ScoreImplausible, guard.Reason, "the first check that fires is kept");
            Assert.IsFalse(guard.Verify(clean), "a marked run stays marked");

            guard.BeginRun();
            Assert.IsFalse(guard.Tampered, "a new run starts clean");
            Assert.AreEqual(TamperReason.None, guard.Reason);
        }

        // ---- A running game that is tampered with ----

        [Test]
        public void Flow_AnEditedScoreMarksTheRunAndSavesNoBest()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 31);
            flow.StartRun();
            Pump(flow, sim, 6f);
            sim.Damage(sim.Nearest(Vector2.zero, Team.Enemy), 1e6f, sim.Player, CrushCause.Impact);
            Assert.Greater(flow.Score, 0);
            Assert.IsFalse(flow.Tampered);

            // A cheat engine rewrites the stored words of the score.
            RunStats stats = StatsOf(flow);
            FieldInfo scoreField = typeof(RunStats).GetField("score", BindingFlags.NonPublic | BindingFlags.Instance);
            SecureInt masked = (SecureInt)scoreField.GetValue(stats);
            SetField(masked, "stored", Stored(masked) ^ 0x00FFFF00);

            Pump(flow, sim, 1f);
            Assert.IsTrue(flow.Tampered);
            Assert.AreEqual(TamperReason.ScoreMask, flow.TamperedBy);

            sim.Damage(sim.Player, 1e6f, null, CrushCause.Impact);
            Pump(flow, sim, GameTuning.DeathBeatSeconds + 0.4f);
            Assert.AreEqual(GameState.GameOver, flow.State);
            Assert.IsTrue(hud.GameOverTampered, "the game over card says the score was not saved");
            Assert.IsFalse(hud.GameOverNewBest);
            Assert.AreEqual(0, flow.Best, "no best score from a tampered run");
        }

        [Test]
        public void Flow_EditedPlayerStatsMarkTheRun()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 32);
            flow.StartRun();
            Pump(flow, sim, 2f);
            Assert.IsFalse(flow.Tampered);

            // The player's shell is raised without any upgrade.
            sim.Player.Stats.MaxShell = 5000f;
            sim.Player.Shell = 5000f;
            Pump(flow, sim, GameTuning.VerifyInterval + 0.2f);
            Assert.IsTrue(flow.Tampered);
            Assert.AreEqual(TamperReason.StatsImplausible, flow.TamperedBy);

            flow.StartRun();
            Assert.IsFalse(flow.Tampered, "a new run starts clean (the player is rebuilt from the preset)");
        }

        [Test]
        public void Flow_AnImpossibleWaveMarksTheRun()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 33);
            flow.StartRun();
            Pump(flow, sim, 1f);

            RunStats stats = StatsOf(flow);
            stats.Wave = 9;
            Pump(flow, sim, GameTuning.VerifyInterval + 0.2f);
            Assert.IsTrue(flow.Tampered);
            Assert.AreEqual(TamperReason.ProgressImplausible, flow.TamperedBy);
        }

        [Test]
        public void Flow_ASpeedHackMarksTheRunAndAnHonestClockDoesNot()
        {
            // The real clock runs three times slower than the game: the game is sped up.
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 34);
            double real = 0.0;
            flow.Guard.ClockCheckEnabled = true;
            flow.Guard.RealClock = () => real;
            flow.StartRun();
            for (int i = 0; i < 60 * 15 && !flow.Tampered; i++)
            {
                real += Frame / 3.0;
                flow.Tick(Frame);
                sim.Advance(Frame);
            }

            Assert.IsTrue(flow.Tampered);
            Assert.AreEqual(TamperReason.SpeedHack, flow.TamperedBy);

            // The same game at honest speed, with a pause in the middle.
            GameLoopFakeSim sim2 = new GameLoopFakeSim();
            GameLoopFakeHud hud2 = new GameLoopFakeHud();
            GameFlow honest = NewFlow(sim2, hud2, 35);
            double real2 = 0.0;
            honest.Guard.ClockCheckEnabled = true;
            honest.Guard.RealClock = () => real2;
            honest.StartRun();
            for (int i = 0; i < 60 * 40; i++)
            {
                real2 += Frame;
                honest.Tick(Frame);
                if (honest.SimRunning)
                {
                    sim2.Advance(Frame * honest.SimTimeScale);
                }

                if (i == 600)
                {
                    honest.SetPaused(true);
                }

                if (i == 900)
                {
                    honest.SetPaused(false);
                }

                sim2.KillAllEnemies();
                if (honest.State == GameState.PickingUpgrade)
                {
                    honest.ChooseUpgrade(0);
                }
            }

            Assert.GreaterOrEqual(honest.Wave, 4, "the honest run really played several waves");

            Assert.IsFalse(honest.Tampered, "an honest game with the clock check on is never marked");
        }

        [Test]
        public void Flow_ATamperedRunSavesNothingWhetherItEndsOrIsAbandoned()
        {
            // Ends by death.
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 36);
            flow.StartRun();
            Pump(flow, sim, 6f);
            sim.Damage(sim.Nearest(Vector2.zero, Team.Enemy), 1e6f, sim.Player, CrushCause.Impact);
            sim.Player.Stats.Mass = 40f;
            Pump(flow, sim, GameTuning.VerifyInterval + 0.2f);
            Assert.IsTrue(flow.Tampered);
            sim.Damage(sim.Player, 1e6f, null, CrushCause.Impact);
            Pump(flow, sim, GameTuning.DeathBeatSeconds + 0.4f);
            Assert.IsTrue(hud.GameOverTampered);
            Assert.AreEqual(0, flow.Best);

            // Ends by leaving through the menu from the pause screen.
            GameLoopFakeSim sim2 = new GameLoopFakeSim();
            GameLoopFakeHud hud2 = new GameLoopFakeHud();
            GameFlow flow2 = NewFlow(sim2, hud2, 37);
            flow2.StartRun();
            Pump(flow2, sim2, 6f);
            sim2.Damage(sim2.Nearest(Vector2.zero, Team.Enemy), 1e6f, sim2.Player, CrushCause.Impact);
            sim2.Player.Stats.ImpactDamage = 99f;
            Pump(flow2, sim2, GameTuning.VerifyInterval + 0.2f);
            flow2.SetPaused(true);
            hud2.RaiseMenu();
            Assert.AreEqual(GameState.Title, flow2.State);
            Assert.AreEqual(0, flow2.Best, "leaving a tampered run keeps nothing");

            // Ends by restarting from the pause screen.
            GameLoopFakeSim sim3 = new GameLoopFakeSim();
            GameLoopFakeHud hud3 = new GameLoopFakeHud();
            GameFlow flow3 = NewFlow(sim3, hud3, 38);
            flow3.StartRun();
            Pump(flow3, sim3, 6f);
            sim3.Damage(sim3.Nearest(Vector2.zero, Team.Enemy), 1e6f, sim3.Player, CrushCause.Impact);
            sim3.Player.Stats.DashCooldown = 0.01f;
            Pump(flow3, sim3, GameTuning.VerifyInterval + 0.2f);
            flow3.SetPaused(true);
            hud3.RaiseStart();
            Assert.AreEqual(0, flow3.Best);
            Assert.IsFalse(flow3.Tampered, "the restarted run is clean again");
        }

        [Test]
        public void Flow_AnHonestRunKeepsItsBestScore()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 39);
            flow.StartRun();
            Pump(flow, sim, 6f);
            sim.Damage(sim.Nearest(Vector2.zero, Team.Enemy), 1e6f, sim.Player, CrushCause.Impact);
            int score = flow.Score;
            Assert.Greater(score, 0);

            sim.Damage(sim.Player, 1e6f, null, CrushCause.Impact);
            Pump(flow, sim, GameTuning.DeathBeatSeconds + 0.4f);
            Assert.IsFalse(hud.GameOverTampered);
            Assert.IsTrue(hud.GameOverNewBest);
            Assert.AreEqual(score, flow.Best);
        }

        [Test]
        public void Flow_ASimThatFoundItsStateEditedMarksTheRunAndSavesNoBest()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 40);
            flow.StartRun();
            Pump(flow, sim, 6f);
            sim.Damage(sim.Nearest(Vector2.zero, Team.Enemy), 1e6f, sim.Player, CrushCause.Impact);
            Assert.Greater(flow.Score, 0);
            Assert.IsFalse(flow.Tampered);

            // The real sim's seal noticed a shell or a timer written from outside (see IntegrityTests).
            sim.StateIntact = false;
            Pump(flow, sim, GameTuning.VerifyInterval + 0.2f);
            Assert.IsTrue(flow.Tampered);
            Assert.AreEqual(TamperReason.StateEdited, flow.TamperedBy);

            sim.Damage(sim.Player, 1e6f, null, CrushCause.Impact);
            Pump(flow, sim, GameTuning.DeathBeatSeconds + 0.4f);
            Assert.AreEqual(GameState.GameOver, flow.State);
            Assert.IsTrue(hud.GameOverTampered);
            Assert.AreEqual(0, flow.Best, "no best score from a run whose sim state was edited");

            flow.StartRun();
            Assert.IsTrue(sim.StateIntact, "a new run clears the arena, which trusts it again");
            Assert.IsFalse(flow.Tampered);
        }

        [Test]
        public void Flow_TuningChangedDuringARunMarksItWhenTheCheckIsOn()
        {
            // An ArenaConfig number, with the check on as in a build.
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameFlow flow = NewFlow(sim, new GameLoopFakeHud(), 41);
            flow.Guard.TuningCheckEnabled = true;
            flow.StartRun();
            Pump(flow, sim, 2f);
            Assert.IsFalse(flow.Tampered, "tuning that does not change is fine");
            sim.Config.PlayerHurtGrace = 60f;
            Pump(flow, sim, GameTuning.VerifyInterval + 0.2f);
            Assert.IsTrue(flow.Tampered);
            Assert.AreEqual(TamperReason.TuningChanged, flow.TamperedBy);

            // A new run takes a new fingerprint, so tuning changed between runs is simply the new tuning.
            flow.StartRun();
            Pump(flow, sim, GameTuning.VerifyInterval + 0.2f);
            Assert.IsFalse(flow.Tampered);

            // A GameTuning number. It is shared by every test, so it is put back afterwards.
            float shellPerWave = GameTuning.ShellPerWave;
            try
            {
                GameLoopFakeSim sim2 = new GameLoopFakeSim();
                GameFlow flow2 = NewFlow(sim2, new GameLoopFakeHud(), 42);
                flow2.Guard.TuningCheckEnabled = true;
                flow2.StartRun();
                Pump(flow2, sim2, 1f);
                GameTuning.ShellPerWave = -0.9f;
                Pump(flow2, sim2, GameTuning.VerifyInterval + 0.2f);
                Assert.IsTrue(flow2.Tampered);
                Assert.AreEqual(TamperReason.TuningChanged, flow2.TamperedBy);
            }
            finally
            {
                GameTuning.ShellPerWave = shellPerWave;
            }

            // The editor default: the check is off, because the developer tunes ArenaConfig live in the inspector.
            GameLoopFakeSim sim3 = new GameLoopFakeSim();
            GameFlow flow3 = NewFlow(sim3, new GameLoopFakeHud(), 43);
            Assert.IsFalse(flow3.Guard.TuningCheckEnabled);
            flow3.StartRun();
            Pump(flow3, sim3, 1f);
            sim3.Config.PlayerHurtGrace = 60f;
            Pump(flow3, sim3, GameTuning.VerifyInterval + 0.2f);
            Assert.IsFalse(flow3.Tampered);
        }

        [Test]
        public void Flow_AnEditedUpgradeTableMarksTheRunWhenTheCheckIsOn()
        {
            // How often an upgrade may be taken sits in the upgrade table, and both the offers and the progress check
            // read it, so a cheat engine might raise it. The table is part of the tuning fingerprint. It is shared by
            // every test, so it is put back afterwards.
            UpgradeDef blast = UpgradeCatalog.Get(UpgradeId.YolkBlast);
            UpgradeDef patch = UpgradeCatalog.Get(UpgradeId.GluePatch);
            FieldInfo maxStacks = typeof(UpgradeDef).GetField("MaxStacks");
            FieldInfo id = typeof(UpgradeDef).GetField("Id");
            int originalStacks = blast.MaxStacks;
            try
            {
                GameLoopFakeSim sim = new GameLoopFakeSim();
                GameFlow flow = NewFlow(sim, new GameLoopFakeHud(), 45);
                flow.Guard.TuningCheckEnabled = true;
                flow.StartRun();
                Pump(flow, sim, 1f);
                Assert.IsFalse(flow.Tampered);
                maxStacks.SetValue(blast, 50);
                Pump(flow, sim, GameTuning.VerifyInterval + 0.2f);
                Assert.IsTrue(flow.Tampered, "a raised maximum is caught");
                Assert.AreEqual(TamperReason.TuningChanged, flow.TamperedBy);
                maxStacks.SetValue(blast, originalStacks);

                // A card turned into another upgrade (the unlimited Glue Patch into Yolk Blast, say) is caught too.
                GameLoopFakeSim sim2 = new GameLoopFakeSim();
                GameFlow flow2 = NewFlow(sim2, new GameLoopFakeHud(), 46);
                flow2.Guard.TuningCheckEnabled = true;
                flow2.StartRun();
                Pump(flow2, sim2, 1f);
                id.SetValue(patch, UpgradeId.YolkBlast);
                Pump(flow2, sim2, GameTuning.VerifyInterval + 0.2f);
                Assert.IsTrue(flow2.Tampered);
                Assert.AreEqual(TamperReason.TuningChanged, flow2.TamperedBy);
            }
            finally
            {
                maxStacks.SetValue(blast, originalStacks);
                id.SetValue(patch, UpgradeId.GluePatch);
            }

            // The amounts each upgrade adds are constants in UpgradeCatalog.Apply, not numbers kept in the table.
            FieldInfo[] fields = typeof(UpgradeDef).GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            for (int i = 0; i < fields.Length; i++)
            {
                Assert.AreNotEqual(typeof(float), fields[i].FieldType, fields[i].Name + " is not an amount");
            }
        }

        [Test]
        public void Flow_AnEditedPointValueInTheEnemyTableChangesNothing()
        {
            GameLoopFakeSim sim = new GameLoopFakeSim();
            GameLoopFakeHud hud = new GameLoopFakeHud();
            GameFlow flow = NewFlow(sim, hud, 44);
            flow.StartRun();
            Pump(flow, sim, 6f);
            Egg victim = sim.Nearest(Vector2.zero, Team.Enemy);
            Assert.IsNotNull(victim);
            EnemyKind kind = EnemyKinds.For(victim.Kind);

            // A cheat engine raises the points of that kind in the enemy table. The game awards points from constants.
            FieldInfo scoreField = typeof(EnemyKind).GetField("Score");
            int original = kind.Score;
            try
            {
                scoreField.SetValue(kind, 50000);
                Assert.AreEqual(50000, kind.Score, "the table really was edited");
                int before = flow.Score;
                sim.Damage(victim, 1e6f, sim.Player, CrushCause.Impact);
                Assert.AreEqual(before + EnemyKinds.ScoreFor(victim.Kind), flow.Score, "the constant counts, not the edited table");
                Assert.Less(flow.Score, 50000);
                Pump(flow, sim, GameTuning.VerifyInterval + 0.2f);
                Assert.IsFalse(flow.Tampered, "and an honest score passes its check");
            }
            finally
            {
                scoreField.SetValue(kind, original);
            }
        }

        [Test]
        public void PointConstants_MatchTheEnemyTableAndBoundTheScoreCheck()
        {
            int most = 0;
            EnemyKind[] all = EnemyKinds.All;
            for (int i = 0; i < all.Length; i++)
            {
                Assert.AreEqual(all[i].Score, EnemyKinds.ScoreFor(all[i].Kind), all[i].Name + ": the table and the constant agree");
                most = Math.Max(most, all[i].Score);
            }

            foreach (EggKind kind in Enum.GetValues(typeof(EggKind)))
            {
                Assert.AreEqual(EnemyKinds.For(kind).Score, EnemyKinds.ScoreFor(kind), kind + " scores the same both ways");
            }

            Assert.AreEqual(EnemyKinds.ChaserScore, EnemyKinds.Chaser.Score);
            Assert.AreEqual(EnemyKinds.ChargerScore, EnemyKinds.Charger.Score);
            Assert.AreEqual(EnemyKinds.TankScore, EnemyKinds.Tank.Score);
            Assert.AreEqual(most, Plausibility.MaxPointsPerCrush, "the score check allows exactly the most one crush gives");
            Assert.AreEqual(Plausibility.MaxPointsPerCrush * 2 + GameTuning.WaveClearBonusPerWave * (1 + 2), Plausibility.MaxScore(2, 2));
        }

        [Test]
        public void Flow_TheGameAreaHasNoMonoBehaviourSoNothingCanBeCalledByName()
        {
            // Unity Web lets the hosting page call SendMessage on any GameObject. SendMessage reaches methods of
            // MonoBehaviours only, so the classes that hold the score, the shell and the upgrades must not be some.
            Type[] mine =
            {
                typeof(GameFlow), typeof(GameHud), typeof(IGameHud), typeof(AudioDirector), typeof(VoicePool), typeof(SoundGate),
                typeof(RunStats), typeof(RunGuard), typeof(ClockGuard), typeof(SecureInt), typeof(SaveCodec), typeof(KeyedHash),
                typeof(Plausibility), typeof(WaveDirector), typeof(UpgradeCatalog), typeof(UpgradeDef), typeof(EnemyKind),
                typeof(ChaserBrain), typeof(ChargerBrain), typeof(TankBrain), typeof(GameSettings), typeof(GameTuning),
                typeof(TuningPrint)
            };

            for (int i = 0; i < mine.Length; i++)
            {
                Assert.IsFalse(typeof(MonoBehaviour).IsAssignableFrom(mine[i]), mine[i].Name + " is not a MonoBehaviour");
                Assert.IsFalse(typeof(UnityEngine.Object).IsAssignableFrom(mine[i]), mine[i].Name + " is not a Unity object at all");
            }
        }

        // ---- Helpers ----

        private static GameFlow NewFlow(GameLoopFakeSim sim, GameLoopFakeHud hud, int seed)
        {
            GameFlow flow = new GameFlow(sim, null, hud, seed, false);

            // The tests run frames much faster than real time, so the clock check is off unless a test turns it on.
            flow.Guard.ClockCheckEnabled = false;
            return flow;
        }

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

        private static RunStats StatsOf(GameFlow flow)
        {
            FieldInfo field = typeof(GameFlow).GetField("stats", BindingFlags.NonPublic | BindingFlags.Instance);
            return (RunStats)field.GetValue(flow);
        }

        private static int Stored(SecureInt value)
        {
            return (int)typeof(SecureInt).GetField("stored", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(value);
        }

        private static int KeyOf(SecureInt value)
        {
            return (int)typeof(SecureInt).GetField("key", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(value);
        }

        private static void SetField(SecureInt value, string name, int newValue)
        {
            typeof(SecureInt).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).SetValue(value, newValue);
        }

        private static string FlipLast(string text)
        {
            char last = text[text.Length - 1];
            char other = last == '0' ? '1' : '0';
            return text.Substring(0, text.Length - 1) + other;
        }

        /// <summary>Feed a clock guard seconds of real time at a given game speed, in steps of a sixtieth.</summary>
        private static void Feed(ClockGuard clock, float realSeconds, float speed)
        {
            int steps = Mathf.RoundToInt(realSeconds * 60f);
            for (int i = 0; i < steps; i++)
            {
                clock.Observe(Frame * speed, Frame);
            }
        }

        private static void WithSavedKey(Action body)
        {
            string key = GameTuning.BestScoreKey;
            bool had = PlayerPrefs.HasKey(key);
            string old = PlayerPrefs.GetString(key, string.Empty);
            try
            {
                body();
            }
            finally
            {
                if (had)
                {
                    PlayerPrefs.SetString(key, old);
                }
                else
                {
                    PlayerPrefs.DeleteKey(key);
                }
            }
        }

        private static RunSnapshot CleanSnapshot()
        {
            RunSnapshot s = new RunSnapshot();
            s.Wave = 3;
            s.Picks = 2;
            s.Stacks = new int[UpgradeCatalog.Count];
            s.Stacks[(int)UpgradeId.ThickShell] = 1;
            s.Stacks[(int)UpgradeId.SugarRush] = 1;
            s.Score = 200;
            s.Crushes = 8;
            s.Spawned = 8;
            s.SimSeconds = 40f;
            s.HasPlayer = true;
            s.PlayerStats = Plausibility.Expected(s.Stacks);
            s.PlayerShell = s.PlayerStats.MaxShell * 0.5f;
            return s;
        }

        private static void AssertFlagged(TamperReason expected, RunSnapshot snapshot)
        {
            RunGuard guard = new RunGuard();
            Assert.IsFalse(guard.Verify(snapshot), expected + " should be caught");
            Assert.IsTrue(guard.Tampered);
            Assert.AreEqual(expected, guard.Reason);
        }

        /// <summary>Change one stat the way a memory editor would: a number that helps goes up, one that costs goes down.</summary>
        private static void Cheat(ref EggStats s, int field)
        {
            switch (field)
            {
                case 0: s.MaxShell *= 1.5f; break;
                case 1: s.Mass *= 1.5f; break;
                case 2: s.Radius *= 0.5f; break;
                case 3: s.MaxSpeed *= 1.5f; break;
                case 4: s.Acceleration *= 1.5f; break;
                case 5: s.ImpactDamage *= 3f; break;
                case 6: s.DashSpeed *= 2f; break;
                case 7: s.DashDuration *= 2f; break;
                case 8: s.DashCooldown *= 0.1f; break;
                case 9: s.DashDamageMult *= 2f; break;
                case 10: s.WallSlamTaken = 0f; break;
                case 11: s.CrushShockwaveRadius = 8f; break;
                case 12: s.HealOnCrush = 50f; break;
                case 13: s.AbilityCooldown = 0.5f; break;
                case 14: s.AbilityRadius = 9f; break;
                default: s.AbilityDamage = 500f; break;
            }
        }
    }
}
