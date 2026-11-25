using System;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using UnityEngine;

// ANTI-CHEAT, CLIENT SIDE ONLY. See the note at the top of SecureValue.cs: a browser game without a server can
// only make cheating harder, never impossible. This file holds the checks that watch a run while it is played:
// a clock check against speed hacks, plausibility rules that compare the numbers of a run with each other, and
// the RunGuard that remembers the verdict. A run the guard marks as tampered never saves a best score.

namespace EasterGame
{
    /// <summary>Why a run was marked as tampered. The player is never told which check fired.</summary>
    public enum TamperReason
    {
        None = 0,

        /// <summary>The masked score or best score was edited in memory.</summary>
        ScoreMask = 1,

        /// <summary>The game ran faster than real time for several seconds.</summary>
        SpeedHack = 2,

        /// <summary>More score than the crushes and cleared waves can explain.</summary>
        ScoreImplausible = 3,

        /// <summary>More crushes than enemies that ever spawned.</summary>
        CrushesImplausible = 4,

        /// <summary>The wave number and the number of upgrades picked do not fit together.</summary>
        ProgressImplausible = 5,

        /// <summary>The player's stats are better than the upgrades picked can explain.</summary>
        StatsImplausible = 6,

        /// <summary>Waves were cleared faster than they can be played.</summary>
        PaceImplausible = 7,

        /// <summary>The sim found state it owns (a shell, a timer, a position) changed from outside between its steps.</summary>
        StateEdited = 8,

        /// <summary>A tuning number (ArenaConfig or GameTuning) changed while the run was played.</summary>
        TuningChanged = 9
    }

    /// <summary>
    /// Compares game time with a real clock. Game time passes at most as fast as real time in an honest game,
    /// because every frame is clamped. If game time outruns the real clock by a clear margin for several seconds
    /// in total, something is speeding the game up. Pure logic: it is fed numbers and knows no clock itself.
    /// </summary>
    public sealed class ClockGuard
    {
        // The limits are constants: they live in the compiled code, so a memory editor cannot loosen them.

        /// <summary>Game seconds per real second that count as too fast.</summary>
        public const float MaxRatio = GameTuning.ClockMaxRatio;

        /// <summary>Samples are judged in windows of this many real seconds.</summary>
        public const float WindowSeconds = GameTuning.ClockWindowSeconds;

        /// <summary>Real seconds of too fast play, in total, before the guard flags.</summary>
        public const float StrikeLimit = GameTuning.ClockStrikeSeconds;

        private float gameSum;
        private float realSum;
        private float strikes;

        /// <summary>True once the game was too fast for long enough.</summary>
        public bool Flagged { get; private set; }

        /// <summary>The ratio of the last judged window.</summary>
        public float LastRatio { get; private set; }

        /// <summary>Real seconds of too fast play collected so far.</summary>
        public float Strikes
        {
            get { return strikes; }
        }

        public void Reset()
        {
            gameSum = 0f;
            realSum = 0f;
            strikes = 0f;
            LastRatio = 0f;
            Flagged = false;
        }

        /// <summary>Report that gameDelta seconds of game time passed while realDelta seconds passed on the real clock.</summary>
        public void Observe(float gameDelta, float realDelta)
        {
            if (gameDelta < 0f || realDelta < 0f)
            {
                // A clock that went backwards: ignore this sample.
                return;
            }

            gameSum += gameDelta;
            realSum += realDelta;
            if (realSum < WindowSeconds)
            {
                return;
            }

            float ratio = gameSum / realSum;
            LastRatio = ratio;
            if (ratio > MaxRatio)
            {
                strikes += realSum;
            }
            else
            {
                // Honest windows forgive slowly, so a cheater cannot hide by alternating.
                strikes = Mathf.Max(0f, strikes - 0.25f * realSum);
            }

            gameSum = 0f;
            realSum = 0f;
            if (strikes >= StrikeLimit)
            {
                Flagged = true;
            }
        }
    }

    /// <summary>The numbers of a run, collected for one plausibility check.</summary>
    public struct RunSnapshot
    {
        public int Wave;

        /// <summary>How many upgrades were picked.</summary>
        public int Picks;

        /// <summary>How often each upgrade was taken, indexed by UpgradeId.</summary>
        public int[] Stacks;

        public int Score;
        public int Crushes;

        /// <summary>How many enemies spawned in this run.</summary>
        public int Spawned;

        /// <summary>Seconds of game time that the sim has run in this run.</summary>
        public float SimSeconds;

        /// <summary>The masked score or best score reported a mismatch when it was read.</summary>
        public bool ScoreTampered;

        public bool HasPlayer;
        public EggStats PlayerStats;
        public float PlayerShell;

        /// <summary>The sim reported that state it owns was changed from outside (IArenaSim.StateIntact was false).</summary>
        public bool StateEdited;

        /// <summary>The tuning fingerprint (TuningPrint) differs from the one taken when the run started.</summary>
        public bool TuningChanged;
    }

    /// <summary>
    /// Rules that the numbers of an honest run always satisfy. Each rule compares things that a cheat engine edits
    /// one at a time, so changing one number in isolation breaks a rule.
    /// </summary>
    public static class Plausibility
    {
        /// <summary>No wave can be cleared faster than this many seconds of game time (GameTuning.MinSecondsPerWave).</summary>
        public static float MinSecondsPerWave
        {
            get { return GameTuning.MinSecondsPerWave; }
        }

        /// <summary>
        /// The most points one crush can ever give: the largest of the constant scores in EnemyKinds. A constant, so
        /// the limit lives in the compiled code, not in memory next to the points it limits.
        /// </summary>
        public const int MaxPointsPerCrush =
            EnemyKinds.TankScore > EnemyKinds.ChargerScore
                ? (EnemyKinds.TankScore > EnemyKinds.ChaserScore ? EnemyKinds.TankScore : EnemyKinds.ChaserScore)
                : (EnemyKinds.ChargerScore > EnemyKinds.ChaserScore ? EnemyKinds.ChargerScore : EnemyKinds.ChaserScore);

        public static int StackSum(int[] stacks)
        {
            int sum = 0;
            for (int i = 0; i < stacks.Length; i++)
            {
                sum += stacks[i];
            }

            return sum;
        }

        /// <summary>Each wave after the first needs exactly one upgrade pick, and the pick counts add up.</summary>
        public static bool ProgressOk(int wave, int picks, int[] stacks)
        {
            if (wave != picks + 1 || picks < 0 || StackSum(stacks) != picks)
            {
                return false;
            }

            for (int i = 0; i < stacks.Length && i < UpgradeCatalog.Count; i++)
            {
                if (stacks[i] < 0 || stacks[i] > UpgradeCatalog.All[i].MaxStacks)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>No more crushes than enemies that ever appeared.</summary>
        public static bool CrushesOk(int crushes, int spawned)
        {
            return crushes >= 0 && crushes <= spawned;
        }

        /// <summary>The most score a run can have after this many crushes and this wave.</summary>
        public static int MaxScore(int crushes, int wave)
        {
            // Clamp absurd inputs first, so that the arithmetic below cannot overflow.
            long safeCrushes = Math.Min(Math.Max(0, crushes), 100000000);
            long safeWave = Math.Min(Math.Max(0, wave), 1000000);
            long perCrush = safeCrushes * MaxPointsPerCrush;
            long bonus = (long)GameTuning.WaveClearBonusPerWave * safeWave * (safeWave + 1) / 2;
            long total = perCrush + bonus;
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        public static bool ScoreOk(int score, int crushes, int wave)
        {
            return score >= 0 && score <= MaxScore(crushes, wave);
        }

        /// <summary>Waves take time: spawning alone needs seconds. Reaching wave N in less than that is impossible.</summary>
        public static bool PaceOk(int wave, float simSeconds)
        {
            return (Math.Max(1, wave) - 1) * MinSecondsPerWave <= simSeconds + 1f;
        }

        /// <summary>The player's stats after the given upgrades, worked out from the preset. Order does not matter.</summary>
        public static EggStats Expected(int[] stacks)
        {
            EggStats stats = EggPresets.Player();
            int count = Math.Min(stacks.Length, UpgradeCatalog.Count);
            for (int i = 0; i < count; i++)
            {
                for (int k = 0; k < stacks[i]; k++)
                {
                    UpgradeCatalog.Apply((UpgradeId)i, ref stats);
                }
            }

            return stats;
        }

        /// <summary>
        /// True if the player's stats are no better than the upgrades picked can explain: nothing that helps is
        /// above its expected value, nothing that costs is below it, and the shell does not exceed its maximum.
        /// </summary>
        public static bool StatsOk(in EggStats actual, int[] stacks, float shell)
        {
            EggStats e = Expected(stacks);
            return NotAbove(actual.MaxShell, e.MaxShell)
                && NotAbove(actual.Mass, e.Mass)
                && Near(actual.Radius, e.Radius)
                && NotAbove(actual.MaxSpeed, e.MaxSpeed)
                && NotAbove(actual.Acceleration, e.Acceleration)
                && NotAbove(actual.ImpactDamage, e.ImpactDamage)
                && NotAbove(actual.DashSpeed, e.DashSpeed)
                && NotAbove(actual.DashDuration, e.DashDuration)
                && NotBelow(actual.DashCooldown, e.DashCooldown)
                && NotAbove(actual.DashDamageMult, e.DashDamageMult)
                && NotBelow(actual.WallSlamTaken, e.WallSlamTaken)
                && NotAbove(actual.CrushShockwaveRadius, e.CrushShockwaveRadius)
                && NotAbove(actual.HealOnCrush, e.HealOnCrush)
                && NotBelow(actual.AbilityCooldown, e.AbilityCooldown)
                && NotAbove(actual.AbilityRadius, e.AbilityRadius)
                && NotAbove(actual.AbilityDamage, e.AbilityDamage)
                && shell <= actual.MaxShell + 0.05f;
        }

        private static bool NotAbove(float actual, float expected)
        {
            return actual <= expected * 1.002f + 0.002f;
        }

        private static bool NotBelow(float actual, float expected)
        {
            return actual >= expected * 0.998f - 0.002f;
        }

        private static bool Near(float actual, float expected)
        {
            return NotAbove(actual, expected) && NotBelow(actual, expected);
        }
    }

    /// <summary>
    /// The verdict on one run. The game loop feeds it a measurement every frame the sim runs and a snapshot of the
    /// run now and then. Once a check fires the run stays marked until BeginRun, and the game loop saves no best
    /// score for a marked run. The player is not told while playing.
    /// </summary>
    public sealed class RunGuard
    {
        private readonly ClockGuard clock = new ClockGuard();
        private double lastReal;
        private bool haveReal;

        /// <summary>
        /// The clock check needs real time to pass between frames. It is off in the editor, where a script may
        /// run the game faster than real time on purpose, and on in builds. Tests set it explicitly.
        /// </summary>
        public bool ClockCheckEnabled;

        /// <summary>
        /// The tuning check (TuningChanged): off in the editor, where the developer changes ArenaConfig in the
        /// inspector while playing, and on in builds, where nothing changes tuning during a run. Tests set it.
        /// </summary>
        public bool TuningCheckEnabled;

        /// <summary>Seconds on a real clock that keeps running whatever the game does. Tests replace it.</summary>
        public Func<double> RealClock;

        public RunGuard()
        {
            RealClock = DefaultClock;
            try
            {
                ClockCheckEnabled = !IsEditor();
            }
            catch (Exception)
            {
                ClockCheckEnabled = false;
            }

            TuningCheckEnabled = ClockCheckEnabled;
        }

        public bool Tampered { get; private set; }

        public TamperReason Reason { get; private set; }

        public ClockGuard Clock
        {
            get { return clock; }
        }

        /// <summary>Forget everything. Called at the start of a run.</summary>
        public void BeginRun()
        {
            Tampered = false;
            Reason = TamperReason.None;
            clock.Reset();
            haveReal = false;
        }

        /// <summary>Mark the run. The first reason is kept.</summary>
        public void Flag(TamperReason reason)
        {
            if (!Tampered)
            {
                Tampered = true;
                Reason = reason;
            }
        }

        /// <summary>
        /// Call in every frame in which the sim ran, with the seconds of game time that passed since the last call.
        /// The real time that passed is measured here.
        /// </summary>
        public void ObserveFrame(float gameDelta)
        {
            double now = RealClock();
            if (!haveReal)
            {
                lastReal = now;
                haveReal = true;
                return;
            }

            float realDelta = (float)(now - lastReal);
            lastReal = now;
            if (!ClockCheckEnabled)
            {
                return;
            }

            clock.Observe(gameDelta, realDelta);
            if (clock.Flagged)
            {
                Flag(TamperReason.SpeedHack);
            }
        }

        /// <summary>Call when the sim is not running. The next running frame starts a fresh measurement.</summary>
        public void SkipFrame()
        {
            haveReal = false;
        }

        /// <summary>Check a snapshot of the run. Returns true if the run is still clean.</summary>
        public bool Verify(in RunSnapshot snapshot)
        {
            if (snapshot.ScoreTampered)
            {
                Flag(TamperReason.ScoreMask);
            }

            if (snapshot.StateEdited)
            {
                Flag(TamperReason.StateEdited);
            }

            if (snapshot.TuningChanged && TuningCheckEnabled)
            {
                Flag(TamperReason.TuningChanged);
            }

            if (!Plausibility.ProgressOk(snapshot.Wave, snapshot.Picks, snapshot.Stacks))
            {
                Flag(TamperReason.ProgressImplausible);
            }

            if (!Plausibility.CrushesOk(snapshot.Crushes, snapshot.Spawned))
            {
                Flag(TamperReason.CrushesImplausible);
            }

            if (!Plausibility.ScoreOk(snapshot.Score, snapshot.Crushes, snapshot.Wave))
            {
                Flag(TamperReason.ScoreImplausible);
            }

            if (!Plausibility.PaceOk(snapshot.Wave, snapshot.SimSeconds))
            {
                Flag(TamperReason.PaceImplausible);
            }

            if (snapshot.HasPlayer && !Plausibility.StatsOk(snapshot.PlayerStats, snapshot.Stacks, snapshot.PlayerShell))
            {
                Flag(TamperReason.StatsImplausible);
            }

            return !Tampered;
        }

        private static double DefaultClock()
        {
            return Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool IsEditor()
        {
            return Application.isEditor;
        }
    }

    /// <summary>
    /// A fingerprint of the tuning that shapes a run: every ArenaConfig field, the GameTuning numbers for the flow,
    /// the waves, enemy scaling, the charger and the anti-cheat, and the upgrade table (each card's upgrade and its
    /// maximum stacks). The clock limits are constants and need no watching. Nothing in a build changes these while a run
    /// is played, so a fingerprint that differs from the one taken at the start of the run means something outside
    /// changed them. HUD, audio and input timing numbers are left out on purpose: they give no advantage. A field
    /// added later and not listed here is simply not watched. Allocates nothing.
    /// </summary>
    public static class TuningPrint
    {
        public static ulong Of(ArenaConfig c)
        {
            ulong h = 0xCBF29CE484222325UL;
            if (c != null)
            {
                h = MixFloat(h, c.ArenaRadius);
                h = MixFloat(h, c.BowlPull);
                h = MixFloat(h, c.Drag);
                h = MixFloat(h, c.OverspeedDrag);
                h = MixInt(h, c.MaxStepsPerAdvance);
                h = MixFloat(h, c.EggRestitution);
                h = MixFloat(h, c.RimRestitution);
                h = MixFloat(h, c.SpinKick);
                h = MixFloat(h, c.SpinKickCap);
                h = MixFloat(h, c.RimSpinKick);
                h = MixFloat(h, c.MinImpact);
                h = MixFloat(h, c.DamagePerSpeed);
                h = MixFloat(h, c.PairHitCooldown);
                h = MixFloat(h, c.BumpEventMinSpeed);
                h = MixFloat(h, c.KnockbackPerDamage);
                h = MixFloat(h, c.KnockbackCap);
                h = MixFloat(h, c.StunPerDamage);
                h = MixFloat(h, c.StunCap);
                h = MixFloat(h, c.StunSteerMult);
                h = MixFloat(h, c.PlayerHurtGrace);
                h = MixFloat(h, c.SpawnGrace);
                h = MixFloat(h, c.WallSlamMinSpeed);
                h = MixFloat(h, c.WallSlamDamagePerSpeed);
                h = MixFloat(h, c.WallSlamCooldown);
                h = MixFloat(h, c.LaunchSpeed);
                h = MixFloat(h, c.LaunchDuration);
                h = MixFloat(h, c.LaunchDamageMult);
                h = MixFloat(h, c.KillCreditWindow);
                h = MixFloat(h, c.DashBuffer);
                h = MixFloat(h, c.AbilityDuration);
                h = MixFloat(h, c.AbilityTurns);
                h = MixFloat(h, c.AbilityKnockback);
                h = MixFloat(h, c.AbilityStun);
                h = MixFloat(h, c.ShockwavePush);
                h = MixFloat(h, c.ShockwaveDamage);
                h = MixFloat(h, c.WindupBrake);
                h = MixFloat(h, c.ImpactMassBias);
                h = MixFloat(h, c.HitIntensitySpeed);
                h = MixFloat(h, c.SpinKickMinSpeed);
                h = MixFloat(h, c.ShockwaveEdgePush);
                h = MixFloat(h, c.PlayerGuardArc);
                h = MixFloat(h, c.PlayerGuardTaken);
            }

            h = MixFloat(h, GameTuning.WaveIntroDelay);
            h = MixFloat(h, GameTuning.WaveClearBeat);
            h = MixFloat(h, GameTuning.BudgetBase);
            h = MixFloat(h, GameTuning.BudgetPerWave);
            h = MixInt(h, GameTuning.MaxAliveEnemies);
            h = MixFloat(h, GameTuning.SpawnIntervalStart);
            h = MixFloat(h, GameTuning.SpawnIntervalMin);
            h = MixFloat(h, GameTuning.SpawnIntervalPerWave);
            h = MixFloat(h, GameTuning.SpawnMargin);
            h = MixFloat(h, GameTuning.SpawnMinPlayerDistance);
            h = MixInt(h, GameTuning.SpawnAttempts);
            h = MixFloat(h, GameTuning.SpawnRelaxAfter);
            h = MixFloat(h, GameTuning.SpawnInwardSpeed);
            h = MixFloat(h, GameTuning.ShellPerWave);
            h = MixFloat(h, GameTuning.SpeedPerWave);
            h = MixFloat(h, GameTuning.SpeedScaleCap);
            h = MixFloat(h, GameTuning.DamagePerWave);
            h = MixFloat(h, GameTuning.DamageScaleCap);
            h = MixFloat(h, GameTuning.ChargerTelegraphStart);
            h = MixFloat(h, GameTuning.ChargerTelegraphMin);
            h = MixFloat(h, GameTuning.ChargerTelegraphPerWave);
            h = MixFloat(h, GameTuning.VerifyInterval);

            // The upgrade table: which upgrade each card is and how often it may be taken. Both feed the offers and
            // the progress check, and nothing writes them (readonly fields). The amounts are constants in Apply.
            UpgradeDef[] upgrades = UpgradeCatalog.All;
            for (int i = 0; i < upgrades.Length; i++)
            {
                UpgradeDef def = upgrades[i];
                h = MixInt(h, def != null ? (int)def.Id : -1);
                h = MixInt(h, def != null ? def.MaxStacks : -1);
            }

            return h;
        }

        private static ulong MixInt(ulong h, int value)
        {
            unchecked
            {
                h ^= (uint)value;
                h *= 0x9E3779B97F4A7C15UL;
                return h ^ (h >> 29);
            }
        }

        private static ulong MixFloat(ulong h, float value)
        {
            FloatBits bits = default(FloatBits);
            bits.Value = value;
            return MixInt(h, unchecked((int)bits.Bits));
        }

        /// <summary>The bits of a float, read without allocating.</summary>
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Explicit)]
        private struct FloatBits
        {
            [System.Runtime.InteropServices.FieldOffset(0)]
            public float Value;

            [System.Runtime.InteropServices.FieldOffset(0)]
            public uint Bits;
        }
    }
}
