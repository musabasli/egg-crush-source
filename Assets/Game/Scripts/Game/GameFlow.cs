using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EasterGame
{
    /// <summary>The phases of a session. State is a public property of GameFlow.</summary>
    public enum GameState
    {
        /// <summary>The arena with the player's egg behind the title card. Nothing moves.</summary>
        Title = 0,

        /// <summary>A wave is on.</summary>
        Playing = 1,

        /// <summary>The wave is cleared and the player chooses one of three upgrades. The sim is stopped.</summary>
        PickingUpgrade = 2,

        Paused = 3,

        /// <summary>The player's egg broke. A short slow motion beat, then the game over card.</summary>
        Dying = 4,

        GameOver = 5
    }

    /// <summary>
    /// The game loop: title, waves, upgrade picks, score, death and restart. The GameRunner calls Tick
    /// every frame and advances the simulation itself, scaled by SimTimeScale and only while SimRunning is true.
    /// This class never advances the sim and never changes the engine's global time scale. Everything it needs to be driven from a
    /// script is public: StartRun, SetPaused, ChooseUpgrade, State, Wave, Score.
    /// </summary>
    public sealed class GameFlow : IGameFlow, IDisposable
    {
        private const int OfferSlots = 3;

        private readonly IArenaSim sim;
        private readonly IGameHud hud;
        private readonly WaveDirector director;
        private readonly RunStats stats = new RunStats();
        private readonly UpgradeDef[] offers = new UpgradeDef[OfferSlots];
        private readonly int baseSeed;

        private IEggBrain playerBrain;
        private GameRng rng;
        private int runIndex;
        private int offerCount;

        private GameState state = GameState.Title;
        private float stateTime;
        private bool playerCrushed;
        private bool waveClearHandled;
        private float clearTimer;
        private HudStatus status;
        private bool disposed;

        /// <summary>Save the best score to PlayerPrefs when a run ends. Tests switch this off (see the constructor).</summary>
        public bool PersistBest = true;

        /// <summary>The state changed (also raised for the first Title).</summary>
        public event Action<GameState> StateChanged;

        /// <summary>A wave began. The argument is the wave number, counting from 1.</summary>
        public event Action<int> WaveStarted;

        /// <summary>The last enemy of a wave was crushed. The upgrade pick follows after a short beat.</summary>
        public event Action<int> WaveCleared;

        /// <summary>The player chose an upgrade and it has been applied.</summary>
        public event Action<UpgradeDef> UpgradeChosen;

        /// <summary>A run ended. Arguments: score, wave reached.</summary>
        public event Action<int, int> RunEnded;

        public GameFlow(IArenaSim sim, IEggBrain playerBrain, IGameHud hud, int seed)
            : this(sim, playerBrain, hud, seed, true)
        {
        }

        /// <summary>
        /// Same as the four argument constructor. With persistBest false the best score is neither read from nor
        /// written to PlayerPrefs, which keeps tests independent of what was saved in the editor.
        /// </summary>
        public GameFlow(IArenaSim sim, IEggBrain playerBrain, IGameHud hud, int seed, bool persistBest)
        {
            this.sim = sim;
            this.playerBrain = playerBrain;
            this.hud = hud;
            baseSeed = seed;
            rng = new GameRng(seed);
            director = new WaveDirector(sim, seed);
            PersistBest = persistBest;
            if (persistBest)
            {
                stats.LoadBest();
            }

            sim.Crushed += OnCrushed;
            if (hud != null)
            {
                hud.StartRequested += OnStartRequested;
                hud.ResumeRequested += OnResumeRequested;
                hud.UpgradePicked += OnUpgradePicked;
            }

            // The title card sits on top of a live arena with the player's egg in the middle.
            ResetWorld();
            SetState(GameState.Title);
        }

        // ---- State for scripts and tests ----

        public GameState State
        {
            get { return state; }
        }

        /// <summary>The current wave, counting from 1. Zero before the first run.</summary>
        public int Wave
        {
            get { return stats.Wave; }
        }

        public int Score
        {
            get { return stats.Score; }
        }

        /// <summary>The best score so far, including the saved one.</summary>
        public int Best
        {
            get { return stats.Best; }
        }

        public int EnemiesAlive
        {
            get { return sim.AliveCount(Team.Enemy); }
        }

        /// <summary>Enemies alive plus those of this wave that have not appeared yet.</summary>
        public int EnemiesRemaining
        {
            get { return sim.AliveCount(Team.Enemy) + director.Remaining; }
        }

        /// <summary>How many upgrades are on offer. Zero unless State is PickingUpgrade.</summary>
        public int OfferCount
        {
            get { return state == GameState.PickingUpgrade ? offerCount : 0; }
        }

        /// <summary>The upgrade on card number index (0 to 2), or null.</summary>
        public UpgradeDef GetOffer(int index)
        {
            return state == GameState.PickingUpgrade && index >= 0 && index < offerCount ? offers[index] : null;
        }

        /// <summary>How often an upgrade was taken in the current run.</summary>
        public int UpgradeLevel(UpgradeId id)
        {
            return stats.UpgradeStacks[(int)id];
        }

        /// <summary>
        /// Who steers the player's egg. Setting it also changes the egg that is in the arena right now, and the
        /// choice survives restarts. (A brain put on the player egg by hand is picked up the same way.)
        /// </summary>
        public IEggBrain PlayerBrain
        {
            get { return playerBrain; }
            set
            {
                playerBrain = value;
                Egg player = sim.Player;
                if (player != null)
                {
                    player.Brain = value;
                }
            }
        }

        // ---- IGameFlow ----

        public bool SimRunning
        {
            get { return state == GameState.Playing || state == GameState.Dying; }
        }

        public float SimTimeScale
        {
            get { return state == GameState.Dying ? GameTuning.DeathSlowMoScale : 1f; }
        }

        public void SetPaused(bool paused)
        {
            if (paused)
            {
                if (state == GameState.Playing)
                {
                    SetState(GameState.Paused);
                }
            }
            else if (state == GameState.Paused)
            {
                SetState(GameState.Playing);
            }
        }

        public void Tick(float unscaledDeltaTime)
        {
            float dt = Mathf.Clamp(unscaledDeltaTime, 0f, 0.1f);
            stateTime += dt;

            SyncPlayerBrain();
            ReadKeys();

            switch (state)
            {
                case GameState.Playing:
                    UpdatePlaying(dt);
                    break;
                case GameState.Dying:
                    if (stateTime >= GameTuning.DeathBeatSeconds)
                    {
                        EnterGameOver();
                    }

                    break;
            }

            PushStatus();
            if (hud != null)
            {
                hud.Tick(dt);
            }
        }

        // ---- Commands ----

        /// <summary>
        /// Start a new run from any state: clear the arena, spawn the player again, reset score and upgrades, and
        /// begin wave 1. The same call restarts after a game over.
        /// </summary>
        public void StartRun()
        {
            SyncPlayerBrain();
            runIndex++;
            unchecked
            {
                rng = new GameRng(baseSeed + runIndex * 7919);
            }

            director.Reseed(rng.NextInt());
            stats.Reset();
            playerCrushed = false;
            offerCount = 0;
            ResetWorld();
            BeginWave(1);
            SetState(GameState.Playing);
        }

        /// <summary>
        /// Take card number index (0 to 2) while State is PickingUpgrade: apply it to the player, heal where it
        /// says so, and start the next wave. Returns false if nothing was waiting for a choice.
        /// </summary>
        public bool ChooseUpgrade(int index)
        {
            if (state != GameState.PickingUpgrade || index < 0 || index >= offerCount)
            {
                return false;
            }

            UpgradeDef def = offers[index];
            Egg player = sim.Player;
            if (player != null)
            {
                float heal = UpgradeCatalog.Apply(def.Id, ref player.Stats);
                if (heal > 0f)
                {
                    sim.Heal(player, heal);
                }
            }

            stats.UpgradeStacks[(int)def.Id]++;
            offerCount = 0;
            if (UpgradeChosen != null)
            {
                UpgradeChosen(def);
            }

            BeginWave(stats.Wave + 1);
            SetState(GameState.Playing);
            return true;
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            sim.Crushed -= OnCrushed;
            if (hud != null)
            {
                hud.StartRequested -= OnStartRequested;
                hud.ResumeRequested -= OnResumeRequested;
                hud.UpgradePicked -= OnUpgradePicked;
            }
        }

        // ---- Phases ----

        private void UpdatePlaying(float dt)
        {
            if (playerCrushed || sim.Player == null)
            {
                SetState(GameState.Dying);
                return;
            }

            // Spawn timers run on game time, so hit-stop holds them too.
            director.Tick(sim.IsFrozen ? 0f : dt);

            if (director.AllSpawned && sim.AliveCount(Team.Enemy) == 0)
            {
                if (!waveClearHandled)
                {
                    waveClearHandled = true;
                    OnWaveCleared();
                }

                clearTimer += dt;
                if (clearTimer >= GameTuning.WaveClearBeat)
                {
                    BeginPick();
                }
            }
            else
            {
                clearTimer = 0f;
            }
        }

        private void BeginWave(int wave)
        {
            stats.Wave = wave;
            director.BeginWave(wave);
            waveClearHandled = false;
            clearTimer = 0f;

            if (hud != null)
            {
                hud.ShowBanner("WAVE " + wave);
            }

            if (WaveStarted != null)
            {
                WaveStarted(wave);
            }
        }

        private void OnWaveCleared()
        {
            stats.AddScore(GameTuning.WaveClearBonusPerWave * stats.Wave);
            if (hud != null)
            {
                hud.ShowBanner("WAVE CLEARED");
            }

            if (WaveCleared != null)
            {
                WaveCleared(stats.Wave);
            }
        }

        private void BeginPick()
        {
            Egg player = sim.Player;
            float shellFraction = player != null ? player.ShellFraction : 1f;
            EggStats playerStats = player != null ? player.Stats : EggPresets.Player();
            offerCount = UpgradeCatalog.Roll(ref rng, playerStats, shellFraction, stats.UpgradeStacks, offers);

            // Fill the cards first, then show them, so they never flash old text.
            if (hud != null)
            {
                hud.ShowOffers(offers, offerCount, stats.UpgradeStacks, stats.Wave);
            }

            SetState(GameState.PickingUpgrade);
        }

        private void EnterGameOver()
        {
            bool newBest = stats.CommitBest(PersistBest);
            if (hud != null)
            {
                hud.ShowGameOver(stats.Score, stats.Best, newBest, stats.Wave);
            }

            SetState(GameState.GameOver);
            if (RunEnded != null)
            {
                RunEnded(stats.Score, stats.Wave);
            }
        }

        private void SetState(GameState next)
        {
            state = next;
            stateTime = 0f;
            if (hud != null)
            {
                hud.SetScreen(next);
            }

            if (StateChanged != null)
            {
                StateChanged(next);
            }
        }

        // ---- World ----

        private void ResetWorld()
        {
            SyncPlayerBrain();
            sim.Clear();
            Egg player = sim.Spawn(EggKind.Player, Team.Player, EggPresets.Player(), Vector2.zero, Vector2.zero, playerBrain, 1);
            if (player != null)
            {
                player.Tint = Palette.ForKind(EggKind.Player);
            }
        }

        /// <summary>
        /// If something put another brain on the player's egg (the automatic pilot, a demo mode), remember it,
        /// so that a restart does not switch back to the normal controls.
        /// </summary>
        private void SyncPlayerBrain()
        {
            Egg player = sim.Player;
            if (player != null && player.Brain != null && !ReferenceEquals(player.Brain, playerBrain))
            {
                playerBrain = player.Brain;
            }
        }

        // ---- Sim events ----

        private void OnCrushed(CrushEvent crush)
        {
            Egg victim = crush.Victim;
            if (victim == null)
            {
                return;
            }

            if (victim.Team == Team.Player)
            {
                if (state == GameState.Playing)
                {
                    playerCrushed = true;
                }

                return;
            }

            // Only crushes the player is responsible for count: its own hits, a launched enemy it sent flying,
            // a wall slam shortly after its hit, or a shockwave it caused.
            if (state == GameState.Playing && crush.Credit != null && crush.Credit.Team == Team.Player)
            {
                stats.AddScore(EnemyKinds.For(victim.Kind).Score);
                stats.Crushes++;
            }
        }

        // ---- HUD events ----

        private void OnStartRequested()
        {
            switch (state)
            {
                case GameState.Title:
                    StartRun();
                    break;
                case GameState.Paused:
                    // Restarting from the pause menu ends this run: keep its score if it is a new best.
                    stats.CommitBest(PersistBest);
                    StartRun();
                    break;
                case GameState.GameOver:
                    if (stateTime >= GameTuning.GameOverInputDelay)
                    {
                        StartRun();
                    }

                    break;
            }
        }

        private void OnResumeRequested()
        {
            SetPaused(false);
        }

        private void OnUpgradePicked(int index)
        {
            if (stateTime >= GameTuning.PickInputDelay)
            {
                ChooseUpgrade(index);
            }
        }

        // ---- Keyboard ----

        private void ReadKeys()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            switch (state)
            {
                case GameState.Title:
                    if (ConfirmPressed(keyboard))
                    {
                        StartRun();
                    }

                    break;

                case GameState.Playing:
                    if (keyboard.escapeKey.wasPressedThisFrame || keyboard.pKey.wasPressedThisFrame)
                    {
                        SetPaused(true);
                    }

                    break;

                case GameState.Paused:
                    if (keyboard.escapeKey.wasPressedThisFrame || keyboard.pKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame)
                    {
                        SetPaused(false);
                    }

                    break;

                case GameState.PickingUpgrade:
                    if (stateTime >= GameTuning.PickInputDelay)
                    {
                        if (keyboard.digit1Key.wasPressedThisFrame || keyboard.numpad1Key.wasPressedThisFrame)
                        {
                            ChooseUpgrade(0);
                        }
                        else if (keyboard.digit2Key.wasPressedThisFrame || keyboard.numpad2Key.wasPressedThisFrame)
                        {
                            ChooseUpgrade(1);
                        }
                        else if (keyboard.digit3Key.wasPressedThisFrame || keyboard.numpad3Key.wasPressedThisFrame)
                        {
                            ChooseUpgrade(2);
                        }
                    }

                    break;

                case GameState.GameOver:
                    if (stateTime >= GameTuning.GameOverInputDelay && ConfirmPressed(keyboard))
                    {
                        StartRun();
                    }

                    break;
            }
        }

        private static bool ConfirmPressed(Keyboard keyboard)
        {
            return keyboard.spaceKey.wasPressedThisFrame
                || keyboard.enterKey.wasPressedThisFrame
                || keyboard.numpadEnterKey.wasPressedThisFrame;
        }

        // ---- HUD numbers ----

        private void PushStatus()
        {
            if (hud == null)
            {
                return;
            }

            Egg player = sim.Player;
            if (player != null)
            {
                status.Shell = player.Shell;
                status.MaxShell = player.Stats.MaxShell;
                status.DashReady01 = player.CanDash ? 1f - player.DashCooldown01 : 1f;
            }
            else
            {
                status.Shell = 0f;
                status.DashReady01 = 0f;
            }

            status.Wave = stats.Wave;
            status.Score = stats.Score;
            status.Best = stats.Best;
            status.EnemiesLeft = sim.AliveCount(Team.Enemy) + director.Remaining;
            hud.SetStatus(status);
        }
    }
}
