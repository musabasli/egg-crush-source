using UnityEngine;

// This is the join between the three parts of the game. It is the only component saved in the scene and the
// only MonoBehaviour that drives time. It expects exactly these entry points:
//
//   Simulation: public sealed class ArenaSim : IArenaSim      with   public ArenaSim(ArenaConfig config)
//   View:       public sealed class ViewRoot : MonoBehaviour  with   public static ViewRoot Create(IArenaSim sim, Transform parent)
//                                                             and    public IEggBrain PlayerBrain { get; }
//   Game:       public interface IGameHud
//               public sealed class GameHud : IGameHud        with   public static GameHud Create(Transform parent)
//               public sealed class GameFlow : IGameFlow      with   public GameFlow(IArenaSim sim, IEggBrain playerBrain, IGameHud hud, int seed)
//
// Frame order: View components that read input run in Update with a negative execution order,
// then GameRunner.Update ticks the game flow and advances the sim (which calls the brains and
// raises sim events), then View components sync visuals in LateUpdate.

namespace EasterGame
{
    [DefaultExecutionOrder(0)]
    [DisallowMultipleComponent]
    public sealed class GameRunner : MonoBehaviour
    {
        [Tooltip("Arena and combat tuning. Change values while playing to feel the difference.")]
        [SerializeField] private ArenaConfig config = new ArenaConfig();

        [Tooltip("Random seed for waves and upgrades. Zero picks a new one every run.")]
        [SerializeField] private int seed = 0;

        [Tooltip("Pause and mute when the browser tab or window loses focus. Ignored inside the Unity editor.")]
        [SerializeField] private bool pauseOnFocusLoss = true;

        private ArenaSim sim;
        private ViewRoot view;
        private GameFlow flow;
        private bool wasRunning;
        private bool built;
        private bool appPaused;

        /// <summary>The running game, for debugging and automated checks.</summary>
        public static GameRunner Instance { get; private set; }

        public IArenaSim Sim { get { return sim; } }
        public ViewRoot View { get { return view; } }
        public GameFlow Flow { get { return flow; } }
        public ArenaConfig Config { get { return config; } }

        private void Awake()
        {
            // Unity Web lets a page call any method by name. Building twice would throw the run away.
            if (built)
            {
                return;
            }

            built = true;
            Instance = this;
            GameClock.Dt = 0f;
            GameClock.UnscaledDt = 0f;
            GameClock.SimRunning = false;
            GameClock.RunningFor = 0f;
            HudInput.Reset();

            // A desktop program has no browser to pace it and the quality levels set no vSync, so follow the monitor.
            RuntimePlatform platform = Application.platform;
            if (platform == RuntimePlatform.WindowsPlayer || platform == RuntimePlatform.OSXPlayer || platform == RuntimePlatform.LinuxPlayer)
            {
                QualitySettings.vSyncCount = 1;
            }

            if (config == null)
            {
                config = new ArenaConfig();
            }

            sim = new ArenaSim(config);
            view = ViewRoot.Create(sim, transform);
            IGameHud hud = GameHud.Create(transform);
            int runSeed = seed != 0 ? seed : System.Environment.TickCount;
            flow = new GameFlow(sim, view.PlayerBrain, hud, runSeed);
        }

        private void Update()
        {
            if (flow == null)
            {
                return;
            }

            SyncAudioMute();

            float unscaled = Mathf.Min(Time.unscaledDeltaTime, 0.1f);

            flow.Tick(unscaled);

            bool running = flow.SimRunning;
            float simDt = running ? unscaled * Mathf.Max(0f, flow.SimTimeScale) : 0f;
            if (running)
            {
                sim.Advance(simDt);
            }

            GameClock.UnscaledDt = unscaled;
            GameClock.RunningFor = running ? (wasRunning ? GameClock.RunningFor + unscaled : 0f) : 0f;
            GameClock.SimRunning = running;
            GameClock.Dt = running && !sim.IsFrozen ? simDt : 0f;
            wasRunning = running;
            SyncCursor(running);
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            SyncAudioMute();
            if (!hasFocus)
            {
                ShowCursor();
                PauseForFocusLoss();
            }
        }

        private void OnApplicationPause(bool isPaused)
        {
            appPaused = isPaused;
            SyncAudioMute();
            if (isPaused)
            {
                ShowCursor();
                PauseForFocusLoss();
            }
        }

        private void OnDisable()
        {
            ShowCursor();
        }

        /// <summary>
        /// The mouse does not steer the egg, so its pointer only gets in the way while a wave is on. It is
        /// hidden then, and shown on every menu and whenever the game is not in front.
        /// </summary>
        private void SyncCursor(bool running)
        {
            bool visible = !running || !Application.isFocused;
            if (Cursor.visible != visible)
            {
                Cursor.visible = visible;
            }
        }

        private static void ShowCursor()
        {
            if (!Cursor.visible)
            {
                Cursor.visible = true;
            }
        }

        /// <summary>
        /// No sound while the game is not in front: mute at once when focus goes, and check again every
        /// frame so a missed browser event can never leave the game silent.
        /// </summary>
        private void SyncAudioMute()
        {
            if (!pauseOnFocusLoss || Application.isEditor)
            {
                return;
            }

            bool shouldMute = appPaused || !Application.isFocused;
            if (AudioListener.pause != shouldMute)
            {
                AudioListener.pause = shouldMute;
            }
        }

        private void PauseForFocusLoss()
        {
            if (flow == null || !pauseOnFocusLoss || Application.isEditor)
            {
                return;
            }

            flow.SetPaused(true);
        }

        private void OnDestroy()
        {
            ShowCursor();
            if (flow != null)
            {
                flow.Dispose();
                flow = null;
            }

            if (Instance == this)
            {
                Instance = null;
            }
        }
    }
}
