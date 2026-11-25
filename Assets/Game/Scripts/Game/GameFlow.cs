using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace EasterGame
{
    /// <summary>The phases of a session. State is a public property of GameFlow.</summary>
    public enum GameState
    {
        /// <summary>The main menu: the painting, the logo and the buttons. Nothing moves in the arena behind it.</summary>
        Title = 0,

        /// <summary>A wave is on.</summary>
        Playing = 1,

        /// <summary>The wave is cleared and the player chooses one of three upgrades. The sim is stopped.</summary>
        PickingUpgrade = 2,

        Paused = 3,

        /// <summary>The player's egg broke. A short slow motion beat, then the game over card.</summary>
        Dying = 4,

        GameOver = 5,

        /// <summary>The how to play card, opened from the main menu.</summary>
        HowToPlay = 6
    }

    /// <summary>
    /// The game loop: menu, waves, upgrade picks, score, death and restart. The GameRunner calls Tick
    /// every frame and advances the simulation itself, scaled by SimTimeScale and only while SimRunning is true.
    /// This class never advances the sim and never changes the engine's global time scale. Everything it needs to be driven from a
    /// script is public: StartRun, SetPaused, ChooseUpgrade, GoToMenu, State, Wave, Score.
    ///
    /// It also watches the run (client side anti-cheat, see the Security folder): a masked score, a clock check, and
    /// plausibility checks. A run that fails one is marked as tampered, saves no best score, and the game over
    /// card says so. None of this class is a MonoBehaviour, so nothing here can be called by name from the web page.
    /// </summary>
    public sealed class GameFlow : IGameFlow, IDisposable
    {
        private const int OfferSlots = 3;

        private readonly IArenaSim sim;
        private readonly IGameHud hud;
        private readonly AudioDirector audio;
        private readonly WaveDirector director;
        private readonly RunStats stats;
        private readonly RunGuard guard = new RunGuard();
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

        // What the guard watches
        private float simSeconds;
        private int lastSimTick;
        private bool haveSimTick;
        private float verifyTimer;
        private bool abilityWasReady = true;
        private ulong tuningPrint;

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
            stats = new RunStats(seed);
            director = new WaveDirector(sim, seed);
            director.WindupStarted = OnChargerWindup;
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
                hud.MenuRequested += OnMenuRequested;
                hud.HowToPlayRequested += OnHowToPlayRequested;
                hud.BackRequested += OnBackRequested;
                hud.PauseRequested += OnPauseRequested;
                hud.UpgradePicked += OnUpgradePicked;
                audio = hud.Audio;
            }

            if (audio != null)
            {
                audio.Bind(sim);
            }

            // The main menu sits on top of a live arena with the player's egg in the middle.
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

        /// <summary>The score of the current run (reading it checks the mask).</summary>
        public int Score
        {
            get { return stats.Score; }
        }

        /// <summary>The best score so far, including the saved one.</summary>
        public int Best
        {
            get { return stats.Best; }
        }

        /// <summary>True if the anti-cheat marked the current run. Such a run saves no best score.</summary>
        public bool Tampered
        {
            get { return guard.Tampered || stats.ScoreTampered; }
        }

        /// <summary>The check that fired first, or None.</summary>
        public TamperReason TamperedBy
        {
            get { return guard.Tampered ? guard.Reason : (stats.ScoreTampered ? TamperReason.ScoreMask : TamperReason.None); }
        }

        /// <summary>The watcher of the run. Tests give it a fake clock.</summary>
        public RunGuard Guard
        {
            get { return guard; }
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

            Watch(dt);
            UpdateAbilityCue();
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
            guard.BeginRun();
            tuningPrint = TuningPrint.Of(sim.Config);
            simSeconds = 0f;
            haveSimTick = false;
            verifyTimer = 0f;
            abilityWasReady = true;
            playerCrushed = false;
            offerCount = 0;
            ResetWorld();
            BeginWave(1);
            SetState(GameState.Playing);
        }

        /// <summary>
        /// Leave the current run (it counts for the best score, if it is clean) and go back to the main menu.
        /// The arena is cleared and the player's egg waits in the middle behind the menu.
        /// </summary>
        public void GoToMenu()
        {
            if (state == GameState.Playing || state == GameState.PickingUpgrade || state == GameState.Paused || state == GameState.Dying)
            {
                CommitBestIfClean();
            }

            director.Reseed(rng.NextInt());
            playerCrushed = false;
            offerCount = 0;
            ResetWorld();
            SetState(GameState.Title);
        }

        /// <summary>Open the how to play card. Only works from the main menu.</summary>
        public void OpenHowToPlay()
        {
            if (state == GameState.Title)
            {
                SetState(GameState.HowToPlay);
            }
        }

        /// <summary>Close the how to play card and return to the main menu.</summary>
        public void CloseHowToPlay()
        {
            if (state == GameState.HowToPlay)
            {
                SetState(GameState.Title);
            }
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
            stats.Picks++;
            offerCount = 0;
            if (audio != null)
            {
                audio.PlayPick();
            }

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
            if (audio != null)
            {
                audio.Unbind();
            }

            if (hud != null)
            {
                hud.StartRequested -= OnStartRequested;
                hud.ResumeRequested -= OnResumeRequested;
                hud.MenuRequested -= OnMenuRequested;
                hud.HowToPlayRequested -= OnHowToPlayRequested;
                hud.BackRequested -= OnBackRequested;
                hud.PauseRequested -= OnPauseRequested;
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

            if (audio != null)
            {
                audio.PlayWaveStart();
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

            if (audio != null)
            {
                audio.PlayWaveClear();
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
            // Read the score first: that is what checks its mask.
            int score = stats.Score;
            Verify();
            bool tampered = Tampered;
            bool newBest = !tampered && stats.CommitBest(PersistBest);
            if (hud != null)
            {
                hud.ShowGameOver(score, stats.Best, newBest, stats.Wave, tampered);
            }

            if (audio != null)
            {
                audio.PlayGameOver();
            }

            SetState(GameState.GameOver);
            if (RunEnded != null)
            {
                RunEnded(score, stats.Wave);
            }
        }

        /// <summary>Count the run for the best score, but only if the anti-cheat found nothing wrong with it.</summary>
        private bool CommitBestIfClean()
        {
            Verify();
            if (Tampered)
            {
                return false;
            }

            return stats.CommitBest(PersistBest);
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

        // ---- Watching the run ----

        /// <summary>
        /// Every frame the sim runs: measure how much game time passed against the real clock, and now and then
        /// check the numbers of the run against each other and store the masked ones under new keys.
        /// </summary>
        private void Watch(float dt)
        {
            if (!SimRunning)
            {
                haveSimTick = false;
                guard.SkipFrame();
                return;
            }

            int tick = sim.Tick;
            float simDelta = 0f;
            if (haveSimTick && tick >= lastSimTick)
            {
                simDelta = (tick - lastSimTick) * ArenaConfig.FixedDt;
            }

            lastSimTick = tick;
            haveSimTick = true;
            simSeconds += simDelta;
            guard.ObserveFrame(simDelta);

            verifyTimer += dt;
            if (verifyTimer >= GameTuning.VerifyInterval)
            {
                verifyTimer = 0f;
                stats.Rekey();
                Verify();
            }
        }

        /// <summary>Check the numbers of the run now. Returns true if the run is still clean.</summary>
        private bool Verify()
        {
            if (stats.Wave < 1)
            {
                return !Tampered;
            }

            stats.EnemiesSpawned = director.SpawnedTotal;

            RunSnapshot snapshot = new RunSnapshot();
            snapshot.Wave = stats.Wave;
            snapshot.Picks = stats.Picks;
            snapshot.Stacks = stats.UpgradeStacks;
            snapshot.Score = stats.Score;
            snapshot.Crushes = stats.Crushes;
            snapshot.Spawned = stats.EnemiesSpawned;
            snapshot.SimSeconds = simSeconds;

            // After reading the score: reading is what notices an edited mask.
            snapshot.ScoreTampered = stats.ScoreTampered;

            // The sim's own seal over shells and timers, and the tuning as it was when the run started.
            snapshot.StateEdited = !sim.StateIntact;
            snapshot.TuningChanged = TuningPrint.Of(sim.Config) != tuningPrint;

            Egg player = sim.Player;
            if (player != null)
            {
                snapshot.HasPlayer = true;
                snapshot.PlayerStats = player.Stats;
                snapshot.PlayerShell = player.Shell;
            }

            return guard.Verify(snapshot);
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
            // a wall slam shortly after its hit, a shockwave it caused, or the carrot hammer.
            if (state == GameState.Playing && crush.Credit != null && crush.Credit.Team == Team.Player)
            {
                stats.AddScore(EnemyKinds.ScoreFor(victim.Kind));
                stats.Crushes++;
            }
        }

        private void OnChargerWindup(Egg charger)
        {
            if (audio != null && state == GameState.Playing)
            {
                audio.PlayChargeWarn();
            }
        }

        /// <summary>A soft cue when the Carrot Smash has recharged. Not at the start of a run, and not for a script.</summary>
        private void UpdateAbilityCue()
        {
            Egg player = sim.Player;
            bool ready = player != null && player.HasAbility && player.AbilityCooldownLeft <= 0f && !player.IsUsingAbility;
            if (ready && !abilityWasReady && state == GameState.Playing && audio != null)
            {
                audio.PlayAbilityReady();
            }

            abilityWasReady = ready || player == null;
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
                    // Restarting from the pause menu ends this run: keep its score if it is a clean new best.
                    CommitBestIfClean();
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

        private void OnMenuRequested()
        {
            if (state == GameState.Paused || (state == GameState.GameOver && stateTime >= GameTuning.GameOverInputDelay))
            {
                GoToMenu();
            }
        }

        private void OnHowToPlayRequested()
        {
            OpenHowToPlay();
        }

        private void OnBackRequested()
        {
            CloseHowToPlay();
        }

        private void OnPauseRequested()
        {
            SetPaused(true);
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
                        KeyClick();
                        StartRun();
                    }

                    break;

                case GameState.HowToPlay:
                    if (ConfirmPressed(keyboard) || keyboard.escapeKey.wasPressedThisFrame || keyboard.backspaceKey.wasPressedThisFrame)
                    {
                        KeyClick();
                        CloseHowToPlay();
                    }

                    break;

                case GameState.Playing:
                    if (keyboard.escapeKey.wasPressedThisFrame || keyboard.pKey.wasPressedThisFrame)
                    {
                        KeyClick();
                        SetPaused(true);
                    }

                    break;

                case GameState.Paused:
                    if (keyboard.escapeKey.wasPressedThisFrame || keyboard.pKey.wasPressedThisFrame || ConfirmPressed(keyboard))
                    {
                        KeyClick();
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
                    if (stateTime >= GameTuning.GameOverInputDelay)
                    {
                        if (ConfirmPressed(keyboard))
                        {
                            KeyClick();
                            StartRun();
                        }
                        else if (keyboard.escapeKey.wasPressedThisFrame)
                        {
                            KeyClick();
                            GoToMenu();
                        }
                    }

                    break;
            }
        }

        /// <summary>A key press is a user gesture too: it allows sound and plays the click.</summary>
        private void KeyClick()
        {
            if (audio != null)
            {
                audio.Unlock();
                audio.PlayClick();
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
                status.HasAbility = player.HasAbility;
                status.AbilityReady01 = player.HasAbility ? 1f - player.AbilityCooldown01 : 1f;
                status.AbilityCooldownLeft = player.AbilityCooldownLeft;
            }
            else
            {
                status.Shell = 0f;
                status.DashReady01 = 0f;
                status.HasAbility = false;
                status.AbilityReady01 = 0f;
                status.AbilityCooldownLeft = 0f;
            }

            status.Wave = stats.Wave;
            status.Score = stats.Score;
            status.Best = stats.Best;
            status.EnemiesLeft = sim.AliveCount(Team.Enemy) + director.Remaining;
            hud.SetStatus(status);
        }
    }
}
