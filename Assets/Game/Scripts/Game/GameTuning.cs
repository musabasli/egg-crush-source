namespace EasterGame
{
    /// <summary>
    /// Every number the game loop uses, in one place. They are plain static fields (not constants) so a
    /// script or a debug tool can change them while the game runs. Seconds are real time unless noted.
    /// Enemy strength comes from EggPresets and is scaled per wave with the multipliers below.
    /// The exceptions are the numbers that award points or bound an anti-cheat rule: those are constants, so
    /// they live in the compiled code and a memory editor cannot raise a reward together with its limit.
    /// </summary>
    public static class GameTuning
    {
        // ---- Text shown to the player ----

        /// <summary>Name of the game. It is shown as text only when the logo texture is missing.</summary>
        public const string GameTitle = "EGG CRUSH";
        public const string Tagline = "Crush the other easter eggs";

        /// <summary>
        /// PlayerPrefs key of the saved best score. The value is text with a checksum (see SaveCodec). The key of
        /// the first release, "EasterGame.BestScore", held a plain number and is no longer read.
        /// </summary>
        public const string BestScoreKey = "EasterGame.Best";

        // ---- Flow ----

        /// <summary>Game time between a wave starting and its first egg appearing (the banner is on screen).</summary>
        public static float WaveIntroDelay = 1.2f;

        /// <summary>Real time between the last crush of a wave and the upgrade pick.</summary>
        public static float WaveClearBeat = 1.1f;

        /// <summary>SimTimeScale while the player's egg breaks.</summary>
        public static float DeathSlowMoScale = 0.25f;

        /// <summary>Real seconds of that slow motion before the game over screen.</summary>
        public static float DeathBeatSeconds = 1.3f;

        /// <summary>Restart clicks and keys are ignored this long after the game over screen opens.</summary>
        public static float GameOverInputDelay = 0.8f;

        /// <summary>Card clicks and number keys are ignored this long after the upgrade cards open.</summary>
        public static float PickInputDelay = 0.35f;

        /// <summary>Points for clearing a wave, multiplied by the wave number. A constant: it also bounds the score check.</summary>
        public const int WaveClearBonusPerWave = 25;

        // ---- Waves ----

        /// <summary>Wave budget is BudgetBase + BudgetPerWave * wave. Each enemy kind costs part of it.</summary>
        public static float BudgetBase = 1.6f;
        public static float BudgetPerWave = 1.6f;

        /// <summary>No more than this many enemies at once. The rest of the wave waits for room.</summary>
        public static int MaxAliveEnemies = 8;

        /// <summary>Hard limit on the size of one wave.</summary>
        public const int MaxEnemiesPerWave = 24;

        /// <summary>Seconds between spawns: start value, minimum, and how much each wave shortens it.</summary>
        public static float SpawnIntervalStart = 0.9f;
        public static float SpawnIntervalMin = 0.35f;
        public static float SpawnIntervalPerWave = 0.04f;

        /// <summary>Eggs appear this far inside the rim (beyond their own radius).</summary>
        public static float SpawnMargin = 0.05f;

        /// <summary>
        /// New enemies stay at least this far from the player, center to center, when there is room. The eggs are
        /// large (the player is 0.9 and a tank 1.2), so this keeps a clear gap of several egg widths.
        /// </summary>
        public static float SpawnMinPlayerDistance = 5f;

        /// <summary>How many random rim spots to try per spawn.</summary>
        public static int SpawnAttempts = 12;

        /// <summary>After this long without finding a spot the distance rule is dropped so a wave cannot stall.</summary>
        public static float SpawnRelaxAfter = 2f;

        /// <summary>Speed with which a new enemy drifts in from the rim.</summary>
        public static float SpawnInwardSpeed = 2f;

        // ---- Enemy scaling: wave 1 uses the presets as they are ----

        public static float ShellPerWave = 0.07f;
        public static float SpeedPerWave = 0.02f;
        public static float SpeedScaleCap = 1.35f;
        public static float DamagePerWave = 0.03f;
        public static float DamageScaleCap = 1.5f;

        // ---- Charger ----

        public static float ChargerTelegraphStart = 0.75f;
        public static float ChargerTelegraphMin = 0.45f;
        public static float ChargerTelegraphPerWave = 0.02f;

        // ---- HUD ----

        /// <summary>Fade time of every screen change.</summary>
        public static float ScreenFade = 0.3f;

        /// <summary>Wave banner: pop in, hold, pop out.</summary>
        public static float BannerPopIn = 0.35f;
        public static float BannerHold = 0.9f;
        public static float BannerPopOut = 0.2f;

        /// <summary>How fast the shell bar catches up with the real value (per second, higher is snappier).</summary>
        public static float BarCatchUp = 14f;

        /// <summary>The pale damage trail waits this long, then drains at BarTrailDrain (fraction per second).</summary>
        public static float BarTrailDelay = 0.35f;
        public static float BarTrailDrain = 0.7f;

        /// <summary>A button press on screen that the player brain has not taken after this long is dropped.</summary>
        public static float HudRequestLifetime = 0.4f;

        // ---- Audio ----

        /// <summary>Volume of all sound effects (the SOUND switch turns them off).</summary>
        public static float SfxVolume = 1f;

        /// <summary>Volume of the music loop (the MUSIC switch turns it off), and the share it keeps while ducked.</summary>
        public static float MusicVolume = 0.5f;
        public static float MusicDuckFactor = 0.35f;
        public static float MusicFadeInSeconds = 2f;
        public static float MusicFadeOutSeconds = 0.4f;

        /// <summary>The wet splat follows the crack by this many seconds.</summary>
        public static float SplatDelay = 0.045f;

        /// <summary>Smallest gap between two sounds of the same kind, so a pile-up does not machine-gun.</summary>
        public static float HitMinInterval = 0.05f;
        public static float AbilityHitMinInterval = 0.06f;
        public static float WallMinInterval = 0.1f;
        public static float HurtMinInterval = 0.25f;
        public static float HealMinInterval = 0.12f;
        public static float WarnMinInterval = 0.2f;

        /// <summary>Crushes within this many seconds of each other raise the pitch a little (a crunchy streak).</summary>
        public static float CrushStreakWindow = 1f;

        // ---- Anti-cheat (see the Security folder) ----

        /// <summary>How often a running game checks the numbers of the run, in seconds.</summary>
        public static float VerifyInterval = 0.5f;

        /// <summary>
        /// The clock check: game seconds per real second that count as too fast, the window it is judged in, and the
        /// total too fast time that flags. Constants, because they are the limits of a check (ClockGuard reads them as such).
        /// </summary>
        public const float ClockMaxRatio = 1.3f;
        public const float ClockWindowSeconds = 1f;
        public const float ClockStrikeSeconds = 4f;

        /// <summary>
        /// No wave can be cleared faster than this many seconds of game time. Keep it below WaveIntroDelay plus
        /// WaveClearBeat, which every wave takes whatever the player does, or an honest run could be flagged.
        /// A test holds the two apart. The quickest wave in an automatic play test measured 4.6 seconds.
        /// A constant, because it is the limit of a check.
        /// </summary>
        public const float MinSecondsPerWave = 2f;
    }
}
