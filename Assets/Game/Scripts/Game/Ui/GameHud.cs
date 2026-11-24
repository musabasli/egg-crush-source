using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace EasterGame
{
    /// <summary>The numbers the HUD shows. GameFlow fills one every frame, the HUD only writes what changed.</summary>
    public struct HudStatus
    {
        public float Shell;
        public float MaxShell;

        /// <summary>0 right after a dash, 1 when the next dash is ready.</summary>
        public float DashReady01;

        public int Wave;
        public int Score;
        public int Best;

        /// <summary>Enemies alive plus enemies of this wave that have not appeared yet.</summary>
        public int EnemiesLeft;
    }

    /// <summary>What the game loop needs from the HUD. Implemented by GameHud (uGUI) and by fakes in tests.</summary>
    public interface IGameHud
    {
        /// <summary>The player clicked, tapped or pressed the start or restart button.</summary>
        event Action StartRequested;

        /// <summary>The player pressed Resume on the pause screen.</summary>
        event Action ResumeRequested;

        /// <summary>The player clicked or tapped upgrade card number index (0 to 2).</summary>
        event Action<int> UpgradePicked;

        /// <summary>Animate. Called every frame with real (unscaled) time.</summary>
        void Tick(float unscaledDeltaTime);

        /// <summary>Show the screen that belongs to a game state (title, pause, upgrade cards, game over, or none).</summary>
        void SetScreen(GameState state);

        void SetStatus(in HudStatus status);

        /// <summary>Pop a big message in the middle of the screen, such as the wave number.</summary>
        void ShowBanner(string text);

        /// <summary>Fill the three upgrade cards. stacks holds how often each upgrade was taken, indexed by UpgradeId.</summary>
        void ShowOffers(UpgradeDef[] offers, int count, int[] stacks, int wave);

        void ShowGameOver(int score, int best, bool newBest, int wave);
    }

    /// <summary>
    /// The whole HUD, built from code with uGUI and legacy Text: shell bar, dash bar, wave, score, banner, title,
    /// pause, three upgrade cards and the game over card. It owns one overlay canvas (1280x720 reference, match 0.5)
    /// and creates an EventSystem with the Input System UI module when the scene has none.
    /// While the game is running no HUD element is a raycast target, so a click on the arena is never swallowed.
    /// Everything moves on real time, so menus animate while the game is paused or slowed down.
    /// </summary>
    public sealed class GameHud : IGameHud
    {
        private const float RefWidth = 1280f;
        private const float RefHeight = 720f;
        private const int CardCount = 3;
        private const float CardPopTime = 0.35f;

        public event Action StartRequested;
        public event Action ResumeRequested;
        public event Action<int> UpgradePicked;

        private RectTransform root;

        // Always on while playing
        private Panel hudPanel;
        private RectTransform leftCluster;
        private RectTransform centerCluster;
        private RectTransform rightCluster;
        private Bar shellBar;
        private Bar dashBar;
        private Text shellText;
        private Text dashText;
        private Text waveText;
        private Text enemiesText;
        private Text scoreText;
        private Text bestText;

        // Wave banner
        private RectTransform bannerRect;
        private Text bannerText;
        private float bannerClock = -1f;

        // Screens
        private Panel titlePanel;
        private Text titlePrompt;
        private float titleClock;
        private Panel pausePanel;
        private RectTransform pauseCard;
        private Panel pickPanel;
        private RectTransform cardArea;
        private Text pickSubtitle;
        private readonly Card[] cards = new Card[CardCount];
        private Panel overPanel;
        private RectTransform overCard;
        private Text overScore;
        private Text overBest;
        private Text overWave;

        // Last values written, so a label that did not change costs nothing
        private int lastShell = -1;
        private int lastMaxShell = -1;
        private int lastWave = -1;
        private int lastBest = -1;
        private int lastEnemies = -1;
        private int scoreTarget;
        private int scoreShown = -1;
        private bool lastDashReady;
        private bool dashReadyKnown;

        // Layout
        private int lastScreenWidth;
        private int lastScreenHeight;

        /// <summary>Build the HUD under parent, plus an EventSystem if the scene has none.</summary>
        public static GameHud Create(Transform parent)
        {
            return Create(parent, true);
        }

        /// <summary>Same as Create, with a switch to skip the EventSystem (for edit mode tests).</summary>
        public static GameHud Create(Transform parent, bool createEventSystem)
        {
            GameHud hud = new GameHud(parent);
            if (createEventSystem)
            {
                EnsureEventSystem(parent);
            }

            return hud;
        }

        private GameHud(Transform parent)
        {
            GameObject go = new GameObject("HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.transform.SetParent(parent, false);
            root = (RectTransform)go.transform;

            Canvas canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;

            CanvasScaler scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(RefWidth, RefHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            UiKit.PreWarm(EstimateScale());

            BuildHud();
            BuildBanner();
            BuildTitle();
            BuildPause();
            BuildPick();
            BuildGameOver();

            lastScreenWidth = Screen.width;
            lastScreenHeight = Screen.height;
            ApplyLayout();

            SetScreen(GameState.Title);
            hudPanel.Snap();
            titlePanel.Snap();
            pausePanel.Snap();
            pickPanel.Snap();
            overPanel.Snap();
        }

        // ---- IGameHud ----

        public void Tick(float unscaledDeltaTime)
        {
            float dt = Mathf.Clamp(unscaledDeltaTime, 0f, 0.1f);

            if (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight)
            {
                lastScreenWidth = Screen.width;
                lastScreenHeight = Screen.height;
                ApplyLayout();
            }

            hudPanel.Tick(dt);
            titlePanel.Tick(dt);
            pausePanel.Tick(dt);
            pickPanel.Tick(dt);
            overPanel.Tick(dt);

            shellBar.Tick(dt);
            dashBar.Tick(dt);
            TickScore(dt);
            TickBanner(dt);
            TickTitlePrompt(dt);
            TickCards(dt);
        }

        public void SetScreen(GameState state)
        {
            hudPanel.Show(state != GameState.Title);
            titlePanel.Show(state == GameState.Title);
            pausePanel.Show(state == GameState.Paused);
            pickPanel.Show(state == GameState.PickingUpgrade);
            overPanel.Show(state == GameState.GameOver);

            // Full screen cards take over: a banner that is still popping out would show through the dimmed background.
            if (state == GameState.Title || state == GameState.GameOver || state == GameState.PickingUpgrade)
            {
                bannerClock = -1f;
                bannerRect.gameObject.SetActive(false);
            }
        }

        public void SetStatus(in HudStatus status)
        {
            int shell = Mathf.CeilToInt(Mathf.Max(0f, status.Shell));
            int maxShell = Mathf.CeilToInt(Mathf.Max(1f, status.MaxShell));
            if (shell != lastShell || maxShell != lastMaxShell)
            {
                lastShell = shell;
                lastMaxShell = maxShell;
                UiKit.SetText(shellText, shell + " / " + maxShell);

                float fraction = status.MaxShell > 0f ? Mathf.Clamp01(status.Shell / status.MaxShell) : 0f;
                shellBar.SetTarget(fraction);
                shellBar.SetColor(Palette.Mix(Palette.UiShellBarLow, Palette.UiShellBar, (fraction - 0.15f) / 0.45f));
            }

            float ready = Mathf.Clamp01(status.DashReady01);
            dashBar.SetTarget(ready);
            bool isReady = ready >= 0.999f;
            if (!dashReadyKnown || isReady != lastDashReady)
            {
                dashReadyKnown = true;
                lastDashReady = isReady;
                dashBar.SetColor(isReady ? Palette.UiAccent : Palette.UiDash);
                UiKit.SetText(dashText, isReady ? "DASH READY" : "DASH");
            }

            if (status.Wave != lastWave)
            {
                lastWave = status.Wave;
                UiKit.SetText(waveText, "WAVE " + Mathf.Max(1, status.Wave));
            }

            if (status.EnemiesLeft != lastEnemies)
            {
                lastEnemies = status.EnemiesLeft;
                UiKit.SetText(enemiesText, status.EnemiesLeft > 0 ? status.EnemiesLeft + " LEFT" : "CLEAR!");
            }

            int best = Mathf.Max(status.Best, status.Score);
            if (best != lastBest)
            {
                lastBest = best;
                UiKit.SetText(bestText, "BEST " + best);
            }

            if (status.Score < scoreTarget)
            {
                // A new run started: show the score at once instead of counting down.
                scoreShown = status.Score;
                UiKit.SetText(scoreText, status.Score.ToString());
            }

            scoreTarget = status.Score;
            if (scoreShown < 0)
            {
                scoreShown = scoreTarget;
                UiKit.SetText(scoreText, scoreTarget.ToString());
            }
        }

        public void ShowBanner(string text)
        {
            UiKit.SetText(bannerText, text);
            bannerClock = 0f;
            bannerRect.localScale = Vector3.zero;
            bannerRect.gameObject.SetActive(true);
        }

        public void ShowOffers(UpgradeDef[] offers, int count, int[] stacks, int wave)
        {
            bool showKeys = !Application.isMobilePlatform && UnityEngine.InputSystem.Keyboard.current != null;
            for (int i = 0; i < CardCount; i++)
            {
                Card card = cards[i];
                bool used = i < count;
                card.Root.gameObject.SetActive(used);
                if (!used)
                {
                    continue;
                }

                UpgradeDef def = offers[i];
                int taken = stacks[(int)def.Id];
                UiKit.SetText(card.Tag, def.Tag);
                UiKit.SetText(card.Title, def.Title);
                UiKit.SetText(card.Desc, def.Description);
                UiKit.SetText(card.Level, taken == 0 ? "NEW" : "LEVEL " + (taken + 1));
                card.Band.color = def.Tint;
                card.Badge.gameObject.SetActive(showKeys);

                // Cards pop in one after the other.
                card.PopClock = -0.08f * i;
                card.Root.localScale = Vector3.zero;
            }

            UiKit.SetText(pickSubtitle, "Wave " + wave + " cleared");
        }

        public void ShowGameOver(int score, int best, bool newBest, int wave)
        {
            UiKit.SetText(overScore, score.ToString());
            UiKit.SetText(overBest, newBest ? "NEW BEST!" : "Best " + best);
            overBest.color = newBest ? Palette.UiAccent : Palette.UiText;
            UiKit.SetText(overWave, "You reached wave " + wave);
        }

        // ---- Handlers ----

        private void OnStartClicked()
        {
            Deselect();
            Action handler = StartRequested;
            if (handler != null)
            {
                handler();
            }
        }

        private void OnResumeClicked()
        {
            Deselect();
            Action handler = ResumeRequested;
            if (handler != null)
            {
                handler();
            }
        }

        private void OnCardClicked(int index)
        {
            Deselect();
            Action<int> handler = UpgradePicked;
            if (handler != null)
            {
                handler(index);
            }
        }

        private static void Deselect()
        {
            // A clicked button must not stay selected: it would keep its highlight color.
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem != null)
            {
                eventSystem.SetSelectedGameObject(null);
            }
        }

        // ---- Per frame ----

        private void TickScore(float dt)
        {
            if (scoreShown < 0 || scoreShown == scoreTarget)
            {
                return;
            }

            // Count up quickly: close the gap in about a quarter of a second.
            int gap = scoreTarget - scoreShown;
            int step = Mathf.Max(1, Mathf.CeilToInt(gap * Mathf.Min(1f, 14f * dt)));
            scoreShown = Mathf.Min(scoreTarget, scoreShown + step);
            UiKit.SetText(scoreText, scoreShown.ToString());
        }

        private void TickBanner(float dt)
        {
            if (bannerClock < 0f)
            {
                return;
            }

            bannerClock += dt;
            float popIn = GameTuning.BannerPopIn;
            float hold = GameTuning.BannerHold;
            float popOut = GameTuning.BannerPopOut;

            float scale;
            if (bannerClock < popIn)
            {
                scale = UiEase.OutBack(bannerClock / popIn);
            }
            else if (bannerClock < popIn + hold)
            {
                scale = 1f;
            }
            else if (bannerClock < popIn + hold + popOut)
            {
                scale = 1f - UiEase.OutCubic((bannerClock - popIn - hold) / popOut);
            }
            else
            {
                bannerClock = -1f;
                bannerRect.gameObject.SetActive(false);
                return;
            }

            bannerRect.localScale = new Vector3(scale, scale, 1f);
        }

        private void TickTitlePrompt(float dt)
        {
            if (!titlePanel.Visible)
            {
                return;
            }

            titleClock += dt;
            titlePrompt.color = Palette.WithAlpha(Palette.UiText, UiEase.Pulse(titleClock, 1.6f, 0.5f, 1f));
        }

        private void TickCards(float dt)
        {
            if (!pickPanel.Visible)
            {
                return;
            }

            for (int i = 0; i < CardCount; i++)
            {
                Card card = cards[i];
                if (card.PopClock >= CardPopTime)
                {
                    continue;
                }

                card.PopClock += dt;
                float scale = card.PopClock <= 0f ? 0f : (card.PopClock >= CardPopTime ? 1f : UiEase.OutBack(card.PopClock / CardPopTime));
                card.Root.localScale = new Vector3(scale, scale, 1f);
            }
        }

        // ---- Layout ----

        private static float EstimateScale()
        {
            // CanvasScaler with match 0.5 scales by the geometric mean of the width and height ratios.
            float scale = Mathf.Sqrt((Screen.width / RefWidth) * (Screen.height / RefHeight));
            return scale > 0.01f ? scale : 1f;
        }

        private void ApplyLayout()
        {
            float scale = EstimateScale();
            float canvasWidth = Screen.width / scale;
            bool compact = canvasWidth < 1000f;
            bool stacked = Screen.width < Screen.height * 1.15f;

            // Top bars: on narrow screens the bars shrink, the score card narrows and the wave label drops below them.
            float leftWidth = compact ? Mathf.Clamp(canvasWidth - 296f, 240f, 400f) : 400f;
            leftCluster.sizeDelta = new Vector2(leftWidth, 92f);
            shellBar.Back.sizeDelta = new Vector2(leftWidth, 44f);
            dashBar.Back.sizeDelta = new Vector2(leftWidth, 30f);
            rightCluster.sizeDelta = new Vector2(compact ? 220f : 300f, 124f);
            centerCluster.anchoredPosition = compact ? new Vector2(0f, -132f) : new Vector2(0f, -24f);

            bannerRect.sizeDelta = new Vector2(Mathf.Min(1000f, canvasWidth - 24f), 140f);
            pauseCard.sizeDelta = new Vector2(Mathf.Min(560f, canvasWidth * 0.92f), 460f);
            overCard.sizeDelta = new Vector2(Mathf.Min(640f, canvasWidth * 0.94f), 560f);

            // WAVE CLEARED is about 780 px wide at the huge size, so on a narrow canvas it would wrap to two lines.
            bannerText.fontSize = compact ? UiKit.SizeXL : UiKit.SizeHuge;

            // Upgrade cards: side by side on wide screens, stacked on tall ones.
            if (stacked)
            {
                UiKit.SetAnchors(cardArea, 0.04f, 0.06f, 0.96f, 0.71f);
            }
            else
            {
                UiKit.SetAnchors(cardArea, 0.05f, 0.14f, 0.95f, 0.70f);
            }

            for (int i = 0; i < CardCount; i++)
            {
                LayoutCard(cards[i], i, stacked);
            }
        }

        private static void LayoutCard(Card card, int index, bool stacked)
        {
            if (stacked)
            {
                float top = 1f - index / (float)CardCount;
                float bottom = 1f - (index + 1) / (float)CardCount;
                UiKit.SetAnchors(card.Root, 0f, bottom, 1f, top);
                UiKit.SetInset(card.Root, 0f, 8f, 0f, 8f);

                UiKit.SetAnchors(card.BandRect, 0.03f, 0.10f, 0.30f, 0.90f);
                UiKit.SetAnchors(card.TitleRect, 0.34f, 0.52f, 0.95f, 0.92f);
                UiKit.SetAnchors(card.DescRect, 0.34f, 0.18f, 0.95f, 0.52f);
                UiKit.SetAnchors(card.LevelRect, 0.34f, 0.04f, 0.95f, 0.18f);
                card.Title.alignment = TextAnchor.MiddleLeft;
                card.Desc.alignment = TextAnchor.UpperLeft;
                card.Level.alignment = TextAnchor.MiddleLeft;
                UiKit.SetFixed(card.Badge, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-12f, -12f), new Vector2(44f, 44f));
            }
            else
            {
                float left = index / (float)CardCount;
                float right = (index + 1) / (float)CardCount;
                UiKit.SetAnchors(card.Root, left, 0f, right, 1f);
                UiKit.SetInset(card.Root, 12f, 0f, 12f, 0f);

                UiKit.SetAnchors(card.BandRect, 0.06f, 0.56f, 0.94f, 0.94f);
                UiKit.SetAnchors(card.TitleRect, 0.04f, 0.40f, 0.96f, 0.55f);
                UiKit.SetAnchors(card.DescRect, 0.07f, 0.15f, 0.93f, 0.40f);
                UiKit.SetAnchors(card.LevelRect, 0.06f, 0.03f, 0.94f, 0.14f);
                card.Title.alignment = TextAnchor.MiddleCenter;
                card.Desc.alignment = TextAnchor.UpperCenter;
                card.Level.alignment = TextAnchor.MiddleCenter;
                UiKit.SetFixed(card.Badge, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -14f), new Vector2(44f, 44f));
            }
        }

        // ---- Building ----

        private void BuildHud()
        {
            RectTransform hudRect = UiKit.Rect("Hud", root);
            UiKit.Stretch(hudRect);
            hudPanel = new Panel(hudRect, false);

            // Top left: shell and dash bars.
            leftCluster = UiKit.Rect("Left", hudRect);
            UiKit.SetFixed(leftCluster, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(28f, -28f), new Vector2(400f, 92f));
            shellBar = CreateBar(leftCluster, "ShellBar", Vector2.zero, new Vector2(400f, 44f), true);
            shellText = UiKit.AddText(Fill(shellBar.Back, "Label"), "", UiKit.SizeMedium, Palette.UiText, TextAnchor.MiddleCenter, true);
            dashBar = CreateBar(leftCluster, "DashBar", new Vector2(0f, -58f), new Vector2(400f, 30f), false);
            dashText = UiKit.AddText(Fill(dashBar.Back, "Label"), "DASH", UiKit.SizeSmall, Palette.UiText, TextAnchor.MiddleCenter, true);

            // Top center: wave and enemies left.
            centerCluster = UiKit.Rect("Center", hudRect);
            UiKit.SetFixed(centerCluster, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(340f, 92f));
            waveText = AddLabel(centerCluster, "Wave", 0f, 0.42f, 1f, 1f, "WAVE 1", UiKit.SizeLarge, Palette.UiAccent, TextAnchor.MiddleCenter, true);
            enemiesText = AddLabel(centerCluster, "Enemies", 0f, 0f, 1f, 0.44f, "", UiKit.SizeSmall, Palette.UiText, TextAnchor.MiddleCenter, true);

            // Top right: score and best.
            rightCluster = UiKit.Rect("Right", hudRect);
            UiKit.SetFixed(rightCluster, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-28f, -24f), new Vector2(300f, 124f));
            AddLabel(rightCluster, "ScoreLabel", 0f, 0.8f, 1f, 1f, "SCORE", UiKit.SizeSmall, Palette.WithAlpha(Palette.UiText, 0.8f), TextAnchor.MiddleRight, true);
            scoreText = AddLabel(rightCluster, "Score", 0f, 0.28f, 1f, 0.82f, "0", UiKit.SizeXL, Palette.UiText, TextAnchor.MiddleRight, true);
            bestText = AddLabel(rightCluster, "Best", 0f, 0f, 1f, 0.3f, "", UiKit.SizeSmall, Palette.WithAlpha(Palette.UiText, 0.8f), TextAnchor.MiddleRight, true);
        }

        private void BuildBanner()
        {
            bannerRect = UiKit.Rect("Banner", root);
            UiKit.SetFixed(bannerRect, new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 140f));
            bannerText = UiKit.AddText(bannerRect, "", UiKit.SizeHuge, Palette.UiAccent, TextAnchor.MiddleCenter, true);
            bannerRect.gameObject.SetActive(false);
        }

        private void BuildTitle()
        {
            RectTransform rt = UiKit.Rect("TitleScreen", root);
            UiKit.Stretch(rt);
            titlePanel = new Panel(rt, true);

            // The soft scrim is also the "tap anywhere" button.
            Image scrim = UiKit.AddImage(rt, Palette.Neutral, null);
            Color scrimColor = Palette.WithAlpha(Palette.UiTextDark, 0.35f);
            Button button = UiKit.AddButton(rt, scrim, scrimColor, scrimColor, scrimColor);
            button.onClick.AddListener(OnStartClicked);

            AddLabel(rt, "Name", 0.03f, 0.53f, 0.97f, 0.67f, GameTuning.GameTitle, UiKit.SizeHuge, Palette.UiAccent, TextAnchor.MiddleCenter, true);
            AddLabel(rt, "Tagline", 0.05f, 0.45f, 0.95f, 0.53f, GameTuning.Tagline, UiKit.SizeLarge, Palette.UiText, TextAnchor.MiddleCenter, true);
            titlePrompt = AddLabel(rt, "Prompt", 0.03f, 0.21f, 0.97f, 0.29f, "TAP OR PRESS SPACE TO PLAY", UiKit.SizeLarge, Palette.UiText, TextAnchor.MiddleCenter, true);
            AddLabel(rt, "Hint", 0.03f, 0.08f, 0.97f, 0.15f, "Steer: mouse, touch or WASD.  Dash: click, Space, quick tap or a second finger.", UiKit.SizeSmall, Palette.WithAlpha(Palette.UiText, 0.85f), TextAnchor.MiddleCenter, true);
        }

        private void BuildPause()
        {
            RectTransform rt = UiKit.Rect("PauseScreen", root);
            UiKit.Stretch(rt);
            pausePanel = new Panel(rt, true);
            UiKit.AddImage(rt, Palette.WithAlpha(Palette.UiTextDark, 0.6f), null);

            pauseCard = UiKit.Rect("Card", rt);
            UiKit.SetFixed(pauseCard, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 460f));
            UiKit.AddImage(pauseCard, Palette.UiPanel, UiKit.Rounded);
            AddLabel(pauseCard, "Title", 0f, 0.72f, 1f, 0.95f, "PAUSED", UiKit.SizeXL, Palette.UiAccent, TextAnchor.MiddleCenter, true);
            AddTextButton(pauseCard, "Resume", 0.12f, 0.45f, 0.88f, 0.65f, "RESUME", true, OnResumeClicked);
            AddTextButton(pauseCard, "Restart", 0.12f, 0.2f, 0.88f, 0.4f, "RESTART", false, OnStartClicked);
            AddLabel(pauseCard, "Hint", 0f, 0.03f, 1f, 0.14f, "Esc or P to resume", UiKit.SizeSmall, Palette.WithAlpha(Palette.UiText, 0.85f), TextAnchor.MiddleCenter, false);
        }

        private void BuildPick()
        {
            RectTransform rt = UiKit.Rect("PickScreen", root);
            UiKit.Stretch(rt);
            pickPanel = new Panel(rt, true);
            UiKit.AddImage(rt, Palette.WithAlpha(Palette.UiTextDark, 0.7f), null);

            AddLabel(rt, "Title", 0.03f, 0.80f, 0.97f, 0.93f, "PICK AN UPGRADE", UiKit.SizeXL, Palette.UiAccent, TextAnchor.MiddleCenter, true);
            pickSubtitle = AddLabel(rt, "Subtitle", 0.03f, 0.73f, 0.97f, 0.80f, "", UiKit.SizeMedium, Palette.UiText, TextAnchor.MiddleCenter, true);

            cardArea = UiKit.Rect("Cards", rt);
            UiKit.SetAnchors(cardArea, 0.05f, 0.14f, 0.95f, 0.70f);
            for (int i = 0; i < CardCount; i++)
            {
                cards[i] = BuildCard(i);
            }
        }

        private Card BuildCard(int index)
        {
            Card card = new Card();
            RectTransform rt = UiKit.Rect("Card" + (index + 1), cardArea);
            card.Root = rt;

            Image back = UiKit.AddImage(rt, Palette.Neutral, UiKit.Rounded);
            Button button = UiKit.AddButton(rt, back, Palette.UiCard, Palette.UiCardHover, Palette.Mix(Palette.UiCardHover, Palette.UiAccent, 0.5f));
            int slot = index;
            button.onClick.AddListener(() => OnCardClicked(slot));

            card.BandRect = UiKit.Rect("Band", rt);
            card.Band = UiKit.AddImage(card.BandRect, Palette.UiAccent, UiKit.Rounded);
            card.Tag = UiKit.AddText(Fill(card.BandRect, "Tag"), "", UiKit.SizeXL, Palette.UiTextDark, TextAnchor.MiddleCenter, false);

            card.TitleRect = UiKit.Rect("Title", rt);
            card.Title = UiKit.AddText(card.TitleRect, "", UiKit.SizeLarge, Palette.UiTextDark, TextAnchor.MiddleCenter, false);
            card.DescRect = UiKit.Rect("Description", rt);
            card.Desc = UiKit.AddText(card.DescRect, "", UiKit.SizeSmall, Palette.UiTextDark, TextAnchor.UpperCenter, false);
            card.LevelRect = UiKit.Rect("Level", rt);
            card.Level = UiKit.AddText(card.LevelRect, "", UiKit.SizeSmall, Palette.WithAlpha(Palette.UiTextDark, 0.7f), TextAnchor.MiddleCenter, false);

            // A small badge shows the number key that picks this card (only when a keyboard exists).
            card.Badge = UiKit.Rect("Key", rt);
            UiKit.AddImage(card.Badge, Palette.UiTextDark, UiKit.Rounded);
            UiKit.AddText(Fill(card.Badge, "Number"), (index + 1).ToString(), UiKit.SizeMedium, Palette.UiText, TextAnchor.MiddleCenter, false);

            card.PopClock = CardPopTime;
            return card;
        }

        private void BuildGameOver()
        {
            RectTransform rt = UiKit.Rect("GameOverScreen", root);
            UiKit.Stretch(rt);
            overPanel = new Panel(rt, true);

            // The scrim is also a "click anywhere to play again" button.
            Image scrim = UiKit.AddImage(rt, Palette.Neutral, null);
            Color scrimColor = Palette.WithAlpha(Palette.UiTextDark, 0.7f);
            Button button = UiKit.AddButton(rt, scrim, scrimColor, scrimColor, scrimColor);
            button.onClick.AddListener(OnStartClicked);

            overCard = UiKit.Rect("Card", rt);
            UiKit.SetFixed(overCard, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 560f));
            UiKit.AddImage(overCard, Palette.UiPanel, UiKit.Rounded);
            AddLabel(overCard, "Title", 0f, 0.76f, 1f, 0.97f, "CRUSHED!", UiKit.SizeHuge, Palette.UiAccent, TextAnchor.MiddleCenter, true);
            AddLabel(overCard, "ScoreLabel", 0f, 0.67f, 1f, 0.75f, "SCORE", UiKit.SizeSmall, Palette.WithAlpha(Palette.UiText, 0.8f), TextAnchor.MiddleCenter, false);
            overScore = AddLabel(overCard, "Score", 0f, 0.51f, 1f, 0.68f, "0", UiKit.SizeXL, Palette.UiText, TextAnchor.MiddleCenter, true);
            overBest = AddLabel(overCard, "Best", 0f, 0.41f, 1f, 0.51f, "", UiKit.SizeLarge, Palette.UiText, TextAnchor.MiddleCenter, false);
            overWave = AddLabel(overCard, "Wave", 0f, 0.32f, 1f, 0.41f, "", UiKit.SizeMedium, Palette.UiText, TextAnchor.MiddleCenter, false);
            AddTextButton(overCard, "PlayAgain", 0.15f, 0.12f, 0.85f, 0.29f, "PLAY AGAIN", true, OnStartClicked);
            AddLabel(overCard, "Hint", 0f, 0.01f, 1f, 0.1f, "Click, tap, Space or Enter", UiKit.SizeSmall, Palette.WithAlpha(Palette.UiText, 0.85f), TextAnchor.MiddleCenter, false);
        }

        private static Bar CreateBar(RectTransform parent, string name, Vector2 position, Vector2 size, bool withTrail)
        {
            RectTransform back = UiKit.Rect(name, parent);
            UiKit.SetFixed(back, new Vector2(0f, 1f), new Vector2(0f, 1f), position, size);
            UiKit.AddImage(back, Palette.UiBarBack, UiKit.Rounded);

            RectTransform inner = UiKit.Rect("Inner", back);
            UiKit.Stretch(inner);
            UiKit.SetInset(inner, 4f, 4f, 4f, 4f);

            RectTransform trail = null;
            if (withTrail)
            {
                trail = UiKit.Rect("Trail", inner);
                UiKit.Stretch(trail);
                UiKit.AddImage(trail, Palette.WithAlpha(Palette.UiAccent, 0.85f), UiKit.Rounded);
            }

            RectTransform fill = UiKit.Rect("Fill", inner);
            UiKit.Stretch(fill);
            Image fillImage = UiKit.AddImage(fill, Palette.UiShellBar, UiKit.Rounded);
            return new Bar(back, trail, fill, fillImage);
        }

        private static RectTransform Fill(RectTransform parent, string name)
        {
            RectTransform rt = UiKit.Rect(name, parent);
            UiKit.Stretch(rt);
            return rt;
        }

        private static Text AddLabel(RectTransform parent, string name, float xMin, float yMin, float xMax, float yMax,
            string content, int size, Color color, TextAnchor alignment, bool shadow)
        {
            RectTransform rt = UiKit.Rect(name, parent);
            UiKit.SetAnchors(rt, xMin, yMin, xMax, yMax);
            return UiKit.AddText(rt, content, size, color, alignment, shadow);
        }

        private static void AddTextButton(RectTransform parent, string name, float xMin, float yMin, float xMax, float yMax,
            string content, bool primary, UnityAction onClick)
        {
            RectTransform rt = UiKit.Rect(name, parent);
            UiKit.SetAnchors(rt, xMin, yMin, xMax, yMax);
            Image image = UiKit.AddImage(rt, Palette.Neutral, UiKit.Rounded);

            Color normal = primary ? Palette.UiAccent : Palette.UiCard;
            Color highlight = primary ? Palette.UiCardHover : Palette.UiAccent;
            Button button = UiKit.AddButton(rt, image, normal, highlight, Palette.Mix(highlight, Palette.UiTextDark, 0.2f));
            UiKit.AddText(Fill(rt, "Label"), content, UiKit.SizeLarge, Palette.UiTextDark, TextAnchor.MiddleCenter, false);
            button.onClick.AddListener(onClick);
        }

        private static void EnsureEventSystem(Transform parent)
        {
            // Clicks and taps need exactly one EventSystem. The scene starts with none.
            if (EventSystem.current != null || UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null)
            {
                return;
            }

            GameObject go = new GameObject("EventSystem");
            go.transform.SetParent(parent, false);
            EventSystem eventSystem = go.AddComponent<EventSystem>();

            // The game reads the keyboard itself. Menu navigation would also react to WASD and the arrow keys.
            eventSystem.sendNavigationEvents = false;

            // The project uses the new Input System only, so the old StandaloneInputModule must not be used.
            // This module brings default actions that cover mouse, pen and touch.
            go.AddComponent<InputSystemUIInputModule>();
        }

        // ---- Parts ----

        /// <summary>A full screen or card sized group that fades in and out and is switched off when invisible.</summary>
        private sealed class Panel
        {
            public readonly RectTransform Rect;
            private readonly CanvasGroup group;
            private readonly bool canInteract;
            private float target;
            private bool interactive;

            public Panel(RectTransform rect, bool canInteract)
            {
                Rect = rect;
                this.canInteract = canInteract;
                group = rect.gameObject.AddComponent<CanvasGroup>();
                group.alpha = 0f;
                group.interactable = false;
                group.blocksRaycasts = false;
            }

            public bool Visible
            {
                get { return Rect.gameObject.activeSelf; }
            }

            public void Show(bool on)
            {
                target = on ? 1f : 0f;
                Apply();
            }

            public void Snap()
            {
                group.alpha = target;
                Apply();
            }

            public void Tick(float dt)
            {
                if (group.alpha == target)
                {
                    return;
                }

                group.alpha = Mathf.MoveTowards(group.alpha, target, dt / Mathf.Max(0.01f, GameTuning.ScreenFade));
                Apply();
            }

            private void Apply()
            {
                bool visible = group.alpha > 0.001f || target > 0f;
                if (Rect.gameObject.activeSelf != visible)
                {
                    Rect.gameObject.SetActive(visible);
                }

                // Only a panel that is on and allowed to take input blocks clicks, so nothing fading out can.
                bool wantInput = canInteract && target > 0.5f;
                if (wantInput != interactive)
                {
                    interactive = wantInput;
                    group.interactable = wantInput;
                    group.blocksRaycasts = wantInput;
                }
            }
        }

        /// <summary>A bar made of a back, an optional pale damage trail, and a colored fill. Fills move by anchors.</summary>
        private sealed class Bar
        {
            public readonly RectTransform Back;
            private readonly RectTransform trail;
            private readonly RectTransform fill;
            private readonly Image fillImage;
            private float shown = 1f;
            private float trailShown = 1f;
            private float target = 1f;
            private float trailDelay;
            private float writtenFill = -1f;
            private float writtenTrail = -1f;
            private Color writtenColor;
            private bool colorWritten;

            public Bar(RectTransform back, RectTransform trail, RectTransform fill, Image fillImage)
            {
                Back = back;
                this.trail = trail;
                this.fill = fill;
                this.fillImage = fillImage;
            }

            public void SetTarget(float value)
            {
                value = Mathf.Clamp01(value);
                if (value < target - 0.0001f)
                {
                    trailDelay = GameTuning.BarTrailDelay;
                }

                target = value;
            }

            public void SetColor(Color color)
            {
                if (!colorWritten || color != writtenColor)
                {
                    fillImage.color = color;
                    writtenColor = color;
                    colorWritten = true;
                }
            }

            public void Tick(float dt)
            {
                if (shown != target)
                {
                    shown = target + (shown - target) * Mathf.Exp(-GameTuning.BarCatchUp * dt);
                    if (Mathf.Abs(shown - target) < 0.0005f)
                    {
                        shown = target;
                    }
                }

                if (trail != null)
                {
                    if (target >= trailShown)
                    {
                        trailShown = target;
                    }
                    else if (trailDelay > 0f)
                    {
                        trailDelay -= dt;
                    }
                    else
                    {
                        trailShown = Mathf.MoveTowards(trailShown, target, GameTuning.BarTrailDrain * dt);
                    }
                }

                if (Mathf.Abs(shown - writtenFill) > 0.0005f)
                {
                    fill.anchorMax = new Vector2(shown, 1f);
                    writtenFill = shown;
                }

                if (trail != null && Mathf.Abs(trailShown - writtenTrail) > 0.0005f)
                {
                    trail.anchorMax = new Vector2(trailShown, 1f);
                    writtenTrail = trailShown;
                }
            }
        }

        private sealed class Card
        {
            public RectTransform Root;
            public RectTransform BandRect;
            public RectTransform TitleRect;
            public RectTransform DescRect;
            public RectTransform LevelRect;
            public RectTransform Badge;
            public Image Band;
            public Text Tag;
            public Text Title;
            public Text Desc;
            public Text Level;

            /// <summary>Seconds since the card started to pop in. Negative while it waits for its turn.</summary>
            public float PopClock;
        }
    }
}
