using System;
using UnityEngine;
using UnityEngine.UI;

namespace EasterGame
{
    /// <summary>
    /// The menu screens, built from code with uGUI: the main menu (the painting, the logo, PLAY, HOW TO PLAY, the
    /// SOUND and MUSIC switches and the best score), the how to play card, the pause menu and the game over card.
    /// It raises plain events and owns no game logic. The painting and the logo come from GameAssets and may be
    /// missing: then the logo is a text title and the painting is a soft dark scrim over the live arena.
    /// </summary>
    internal sealed class MenuScreens
    {
        private const string MouseKeys = "MOVE\nDASH\nSMASH\nPAUSE";
        private const string MouseDescriptions = "W A S D\nSpace or left click\nE or right click\nEsc or P";
        private const string TouchKeys = "MOVE\nDASH\nSMASH\nPAUSE";
        private const string TouchDescriptions = "drag anywhere\nDASH button or tap\nSMASH button\nPAUSE button";

        private readonly RectTransform root;

        private UiPanel scenePanel;
        private UiPanel buttonsPanel;
        private UiPanel howToPanel;
        private UiPanel pausePanel;
        private UiPanel overPanel;

        // Main menu
        private RawImage background;
        private Texture backgroundTexture;
        private RectTransform logoRect;
        private float logoAspect = 1.5f;
        private RectTransform bestRect;
        private Text bestText;
        private UiButton playButton;
        private UiButton howToButton;
        private UiButton soundMain;
        private UiButton musicMain;
        /// <summary>Only in a desktop program. Null in a browser and in the editor.</summary>
        private UiButton quitButton;

        // How to play
        private RectTransform howToCard;
        private RectTransform howTitleRect;
        private RectTransform headerARect;
        private RectTransform keysARect;
        private RectTransform descARect;
        private RectTransform headerBRect;
        private RectTransform keysBRect;
        private RectTransform descBRect;
        private RectTransform tipRect;
        private Text keysAText;
        private Text descAText;
        private Text keysBText;
        private Text descBText;
        private UiButton backButton;

        // Pause
        private RectTransform pauseCard;
        private UiButton soundPause;
        private UiButton musicPause;
        private Text pauseHint;

        // Game over
        private RectTransform overCard;
        private Text overScore;
        private Text overBest;
        private Text overWave;
        private Text overNotice;
        private Text overHint;

        private int lastBest = -1;
        private float pulseTime;

        public MenuScreens(RectTransform parent)
        {
            root = parent;
            BuildScene();
            BuildButtons();
            BuildHowTo();
            BuildPause();
            BuildGameOver();
            SetSwitches(true, true);
        }

        /// <summary>PLAY, PLAY AGAIN and RESTART were pressed.</summary>
        public event Action StartClicked;

        public event Action HowToClicked;
        public event Action BackClicked;
        public event Action ResumeClicked;
        public event Action MenuClicked;
        public event Action SoundClicked;
        public event Action MusicClicked;

        /// <summary>True if the menu painting was found, false if the plain scrim stands in for it.</summary>
        public bool HasBackground
        {
            get { return backgroundTexture != null; }
        }

        /// <summary>The panels that are on screen for a game state. Everything else fades out.</summary>
        public void Show(GameState state)
        {
            scenePanel.Show(state == GameState.Title || state == GameState.HowToPlay);
            buttonsPanel.Show(state == GameState.Title);
            howToPanel.Show(state == GameState.HowToPlay);
            pausePanel.Show(state == GameState.Paused);
            overPanel.Show(state == GameState.GameOver);
        }

        public void Snap()
        {
            scenePanel.Snap();
            buttonsPanel.Snap();
            howToPanel.Snap();
            pausePanel.Snap();
            overPanel.Snap();
        }

        public void Tick(float dt)
        {
            scenePanel.Tick(dt);
            buttonsPanel.Tick(dt);
            howToPanel.Tick(dt);
            pausePanel.Tick(dt);
            overPanel.Tick(dt);

            // PLAY breathes a little while the main menu is up.
            if (buttonsPanel.Visible)
            {
                pulseTime += dt;
                float scale = 1f + 0.03f * Mathf.Sin(pulseTime * 3.2f);
                if (!Mathf.Approximately(playButton.Rect.localScale.x, scale))
                {
                    playButton.Rect.localScale = new Vector3(scale, scale, 1f);
                }
            }
        }

        /// <summary>The best score under the logo. Nothing is shown while it is zero.</summary>
        public void SetBest(int best)
        {
            if (best == lastBest)
            {
                return;
            }

            lastBest = best;
            bestRect.gameObject.SetActive(best > 0);
            UiKit.SetText(bestText, "BEST " + best);
        }

        /// <summary>Show the state of the SOUND and MUSIC switches on the main menu and the pause menu.</summary>
        public void SetSwitches(bool soundOn, bool musicOn)
        {
            string sound = soundOn ? "SOUND: ON" : "SOUND: OFF";
            string music = musicOn ? "MUSIC: ON" : "MUSIC: OFF";
            ButtonStyle soundStyle = soundOn ? ButtonStyle.Secondary : ButtonStyle.Muted;
            ButtonStyle musicStyle = musicOn ? ButtonStyle.Secondary : ButtonStyle.Muted;
            soundMain.SetLabel(sound);
            soundMain.SetStyle(soundStyle);
            soundPause.SetLabel(sound);
            soundPause.SetStyle(soundStyle);
            musicMain.SetLabel(music);
            musicMain.SetStyle(musicStyle);
            musicPause.SetLabel(music);
            musicPause.SetStyle(musicStyle);
        }

        public void ShowGameOver(int score, int best, bool newBest, int wave, bool tampered)
        {
            UiKit.SetText(overScore, score.ToString());
            if (tampered)
            {
                UiKit.SetText(overBest, "Best " + best);
                overBest.color = Palette.UiText;
                UiKit.SetText(overNotice, "Score not saved: this run could not be verified.");
            }
            else
            {
                UiKit.SetText(overBest, newBest ? "NEW BEST!" : "Best " + best);
                overBest.color = newBest ? Palette.UiAccent : Palette.UiText;
                UiKit.SetText(overNotice, string.Empty);
            }

            UiKit.SetText(overWave, "You reached wave " + wave);
        }

        /// <summary>Touch screens have no keys: the key hints on the pause and game over cards are hidden there.</summary>
        public void SetTouchMode(bool touch)
        {
            pauseHint.gameObject.SetActive(!touch);
            overHint.gameObject.SetActive(!touch);
        }

        // ---- Layout ----

        /// <summary>
        /// Place everything for the current screen shape. canvasWidth and canvasHeight are in canvas units, stacked is
        /// true on tall (portrait) screens, and screenAspect is width divided by height in pixels.
        /// </summary>
        public void Layout(float canvasWidth, float canvasHeight, bool stacked, float screenAspect)
        {
            FitBackground(screenAspect);
            LayoutMenu(canvasWidth, canvasHeight, stacked);
            LayoutHowTo(canvasWidth, canvasHeight, stacked);
            pauseCard.sizeDelta = new Vector2(Mathf.Min(560f, canvasWidth * 0.92f), Mathf.Min(640f, canvasHeight * 0.92f));
            overCard.sizeDelta = new Vector2(Mathf.Min(640f, canvasWidth * 0.94f), Mathf.Min(600f, canvasHeight * 0.92f));
        }

        private void FitBackground(float screenAspect)
        {
            if (background == null || backgroundTexture == null || backgroundTexture.height <= 0)
            {
                return;
            }

            // Cover fit: the painting fills the screen and the part that does not fit is cropped.
            float textureAspect = (float)backgroundTexture.width / backgroundTexture.height;
            Rect uv;
            if (screenAspect > textureAspect)
            {
                // A wider screen than the painting: crop the top and bottom. Keep the arena and some sky in view.
                float visible = textureAspect / Mathf.Max(0.01f, screenAspect);
                float bottom = Mathf.Clamp(0.42f - visible * 0.5f, 0f, 1f - visible);
                uv = new Rect(0f, bottom, 1f, visible);
            }
            else
            {
                // A narrower screen (a phone held upright): crop the sides and keep the middle, where the egg is.
                float visible = screenAspect / textureAspect;
                float left = Mathf.Clamp(0.5f - visible * 0.5f, 0f, 1f - visible);
                uv = new Rect(left, 0f, visible, 1f);
            }

            if (background.uvRect != uv)
            {
                background.uvRect = uv;
            }
        }

        private void LayoutMenu(float canvasWidth, float canvasHeight, bool stacked)
        {
            Vector2 topCenter = new Vector2(0.5f, 1f);
            Vector2 bottomCenter = new Vector2(0.5f, 0f);

            // The logo sits in the open sky of the painting. The hero egg of the painting starts at about half
            // of the screen height, so the logo stays above it, and the buttons stay below it as far as they can.
            float logoHeight;
            float logoWidth;
            if (stacked)
            {
                logoWidth = Mathf.Min(canvasWidth * 0.92f, 560f);
                logoHeight = logoWidth / logoAspect;
            }
            else
            {
                logoHeight = canvasHeight * 0.40f;
                logoWidth = logoHeight * logoAspect;
            }

            UiKit.SetFixed(logoRect, topCenter, topCenter, new Vector2(0f, -16f), new Vector2(logoWidth, logoHeight));
            UiKit.SetFixed(bestRect, topCenter, topCenter, new Vector2(0f, -(logoHeight + 22f)), new Vector2(270f, 50f));

            if (stacked)
            {
                // A compact stack in the lowest 300 units, so that the hero egg stays in view above PLAY.
                float width = Mathf.Min(520f, canvasWidth - 60f);
                float half = (width - 16f) * 0.5f;
                UiKit.SetFixed(playButton.Rect, bottomCenter, bottomCenter, new Vector2(0f, 196f), new Vector2(width, 104f));
                UiKit.SetFixed(howToButton.Rect, bottomCenter, bottomCenter, new Vector2(0f, 108f), new Vector2(width, 76f));
                if (quitButton == null)
                {
                    UiKit.SetFixed(soundMain.Rect, bottomCenter, bottomCenter, new Vector2(-(half * 0.5f + 8f), 24f), new Vector2(half, 72f));
                    UiKit.SetFixed(musicMain.Rect, bottomCenter, bottomCenter, new Vector2(half * 0.5f + 8f, 24f), new Vector2(half, 72f));
                }
                else
                {
                    // QUIT shares the last row.
                    float third = (width - 32f) / 3f;
                    UiKit.SetFixed(soundMain.Rect, bottomCenter, bottomCenter, new Vector2(-(third + 16f), 24f), new Vector2(third, 72f));
                    UiKit.SetFixed(musicMain.Rect, bottomCenter, bottomCenter, new Vector2(0f, 24f), new Vector2(third, 72f));
                    UiKit.SetFixed(quitButton.Rect, bottomCenter, bottomCenter, new Vector2(third + 16f, 24f), new Vector2(third, 72f));
                }
            }
            else
            {
                float playWidth = Mathf.Min(400f, canvasWidth * 0.5f);
                UiKit.SetFixed(playButton.Rect, bottomCenter, bottomCenter, new Vector2(0f, 108f), new Vector2(playWidth, 96f));

                // One row of small buttons under PLAY: three, or four with QUIT.
                const float quitWidth = 150f;
                float totalWidth = 260f + 216f + 216f + 32f + (quitButton != null ? quitWidth + 16f : 0f);
                float left = -totalWidth * 0.5f;
                UiKit.SetFixed(howToButton.Rect, bottomCenter, bottomCenter, new Vector2(left + 130f, 24f), new Vector2(260f, 62f));
                UiKit.SetFixed(soundMain.Rect, bottomCenter, bottomCenter, new Vector2(left + 260f + 16f + 108f, 24f), new Vector2(216f, 62f));
                UiKit.SetFixed(musicMain.Rect, bottomCenter, bottomCenter, new Vector2(left + 260f + 16f + 216f + 16f + 108f, 24f), new Vector2(216f, 62f));
                if (quitButton != null)
                {
                    UiKit.SetFixed(quitButton.Rect, bottomCenter, bottomCenter, new Vector2(left + 260f + 16f + 216f + 16f + 216f + 16f + quitWidth * 0.5f, 24f), new Vector2(quitWidth, 62f));
                }
            }
        }

        private void LayoutHowTo(float canvasWidth, float canvasHeight, bool stacked)
        {
            float cardWidth = stacked ? Mathf.Min(620f, canvasWidth * 0.94f) : Mathf.Min(1000f, canvasWidth * 0.94f);
            float cardHeight = stacked ? Mathf.Min(1100f, canvasHeight * 0.94f) : Mathf.Min(600f, canvasHeight * 0.94f);
            howToCard.sizeDelta = new Vector2(cardWidth, cardHeight);

            // Narrow cards use smaller columns so that no line wraps and the keys stay level with their words.
            int columnSize = cardWidth >= 900f || stacked ? UiKit.SizeMedium : UiKit.SizeSmall;
            SetFontSize(keysAText, columnSize);
            SetFontSize(descAText, columnSize);
            SetFontSize(keysBText, columnSize);
            SetFontSize(descBText, columnSize);

            if (stacked)
            {
                UiKit.SetAnchors(howTitleRect, 0.03f, 0.92f, 0.97f, 0.99f);
                UiKit.SetAnchors(headerARect, 0.05f, 0.86f, 0.95f, 0.92f);
                UiKit.SetAnchors(keysARect, 0.05f, 0.73f, 0.30f, 0.86f);
                UiKit.SetAnchors(descARect, 0.31f, 0.73f, 0.97f, 0.86f);
                UiKit.SetAnchors(headerBRect, 0.05f, 0.67f, 0.95f, 0.73f);
                UiKit.SetAnchors(keysBRect, 0.05f, 0.54f, 0.30f, 0.67f);
                UiKit.SetAnchors(descBRect, 0.31f, 0.54f, 0.97f, 0.67f);
                UiKit.SetAnchors(tipRect, 0.05f, 0.17f, 0.95f, 0.52f);
                UiKit.SetAnchors(backButton.Rect, 0.2f, 0.03f, 0.8f, 0.13f);
            }
            else
            {
                UiKit.SetAnchors(howTitleRect, 0.03f, 0.87f, 0.97f, 0.99f);
                UiKit.SetAnchors(headerARect, 0.03f, 0.76f, 0.49f, 0.86f);
                UiKit.SetAnchors(keysARect, 0.03f, 0.50f, 0.16f, 0.76f);
                UiKit.SetAnchors(descARect, 0.17f, 0.50f, 0.50f, 0.76f);
                UiKit.SetAnchors(headerBRect, 0.52f, 0.76f, 0.98f, 0.86f);
                UiKit.SetAnchors(keysBRect, 0.52f, 0.50f, 0.65f, 0.76f);
                UiKit.SetAnchors(descBRect, 0.66f, 0.50f, 0.99f, 0.76f);
                UiKit.SetAnchors(tipRect, 0.05f, 0.19f, 0.95f, 0.47f);
                UiKit.SetAnchors(backButton.Rect, 0.35f, 0.03f, 0.65f, 0.16f);
            }
        }

        private static void SetFontSize(Text text, int size)
        {
            if (text.fontSize != size)
            {
                text.fontSize = size;
            }
        }

        // ---- Building ----

        private void BuildScene()
        {
            RectTransform rt = UiKit.Rect("MenuScene", root);
            UiKit.Stretch(rt);
            scenePanel = new UiPanel(rt, false);

            backgroundTexture = GameAssets.LoadTexture(GameAssets.MenuBackground);
            if (backgroundTexture != null)
            {
                background = UiKit.AddRawImage(UiKit.Fill(rt, "Background"), backgroundTexture, Palette.Neutral);
            }
            else
            {
                // No painting yet: a soft dark scrim over the live arena stands in for it.
                UiKit.AddImage(UiKit.Fill(rt, "Scrim"), Palette.WithAlpha(Palette.UiTextDark, 0.35f), null);
            }

            logoRect = UiKit.Rect("Logo", rt);
            Texture logoTexture = GameAssets.LoadTexture(GameAssets.Logo);
            if (logoTexture != null)
            {
                UiKit.AddRawImage(logoRect, logoTexture, Palette.Neutral);
                if (logoTexture.height > 0)
                {
                    logoAspect = (float)logoTexture.width / logoTexture.height;
                }
            }
            else
            {
                // No logo texture: the name of the game as text.
                UiKit.AddText(logoRect, GameTuning.GameTitle, UiKit.SizeHuge, Palette.UiAccent, TextAnchor.MiddleCenter, true);
                logoAspect = 3f;
            }

            bestRect = UiKit.Rect("Best", rt);
            UiKit.AddImage(bestRect, Palette.WithAlpha(Palette.UiTextDark, 0.55f), UiKit.Rounded);
            bestText = UiKit.AddText(UiKit.Fill(bestRect, "Label"), string.Empty, UiKit.SizeMedium, Palette.UiAccent, TextAnchor.MiddleCenter, true);
            bestRect.gameObject.SetActive(false);
        }

        private void BuildButtons()
        {
            RectTransform rt = UiKit.Rect("MenuButtons", root);
            UiKit.Stretch(rt);
            buttonsPanel = new UiPanel(rt, true);

            playButton = UiKit.AddTextButton(rt, "Play", "PLAY", UiKit.SizeXL, ButtonStyle.Primary, OnStart);
            howToButton = UiKit.AddTextButton(rt, "HowToPlay", "HOW TO PLAY", UiKit.SizeMedium, ButtonStyle.Secondary, OnHowTo);
            soundMain = UiKit.AddTextButton(rt, "Sound", "SOUND: ON", UiKit.SizeMedium, ButtonStyle.Secondary, OnSound);
            musicMain = UiKit.AddTextButton(rt, "Music", "MUSIC: ON", UiKit.SizeMedium, ButtonStyle.Secondary, OnMusic);

            // A program on a desktop needs a way out. A web page and the editor do not.
            RuntimePlatform platform = Application.platform;
            if (platform == RuntimePlatform.WindowsPlayer || platform == RuntimePlatform.OSXPlayer || platform == RuntimePlatform.LinuxPlayer)
            {
                quitButton = UiKit.AddTextButton(rt, "Quit", "QUIT", UiKit.SizeMedium, ButtonStyle.Secondary, OnQuit);
            }
        }

        private void BuildHowTo()
        {
            RectTransform rt = UiKit.Rect("HowToScreen", root);
            UiKit.Stretch(rt);
            howToPanel = new UiPanel(rt, true);

            // The scrim catches clicks so that nothing behind the card can be pressed.
            Image scrim = UiKit.AddImage(rt, Palette.WithAlpha(Palette.UiTextDark, 0.55f), null);
            scrim.raycastTarget = true;

            howToCard = UiKit.Rect("Card", rt);
            UiKit.SetFixed(howToCard, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1000f, 600f));
            UiKit.AddImage(howToCard, Palette.UiPanel, UiKit.Rounded);

            howTitleRect = Place(howToCard, "Title");
            UiKit.AddText(howTitleRect, "HOW TO PLAY", UiKit.SizeXL, Palette.UiAccent, TextAnchor.MiddleCenter, true);

            headerARect = Place(howToCard, "HeaderMouse");
            UiKit.AddText(headerARect, "KEYBOARD", UiKit.SizeMedium, Palette.UiText, TextAnchor.MiddleLeft, false);
            keysARect = Place(howToCard, "KeysMouse");
            keysAText = UiKit.AddText(keysARect, MouseKeys, UiKit.SizeMedium, Palette.UiAccent, TextAnchor.UpperLeft, false);
            descARect = Place(howToCard, "DescMouse");
            descAText = UiKit.AddText(descARect, MouseDescriptions, UiKit.SizeMedium, Palette.UiText, TextAnchor.UpperLeft, false);

            headerBRect = Place(howToCard, "HeaderTouch");
            UiKit.AddText(headerBRect, "TOUCH", UiKit.SizeMedium, Palette.UiText, TextAnchor.MiddleLeft, false);
            keysBRect = Place(howToCard, "KeysTouch");
            keysBText = UiKit.AddText(keysBRect, TouchKeys, UiKit.SizeMedium, Palette.UiAccent, TextAnchor.UpperLeft, false);
            descBRect = Place(howToCard, "DescTouch");
            descBText = UiKit.AddText(descBRect, TouchDescriptions, UiKit.SizeMedium, Palette.UiText, TextAnchor.UpperLeft, false);

            // The four columns hold one short line per control. A line must never wrap, or the keys would no
            // longer stand level with their words, so they may run past their rect instead.
            keysAText.horizontalOverflow = HorizontalWrapMode.Overflow;
            descAText.horizontalOverflow = HorizontalWrapMode.Overflow;
            keysBText.horizontalOverflow = HorizontalWrapMode.Overflow;
            descBText.horizontalOverflow = HorizontalWrapMode.Overflow;

            tipRect = Place(howToCard, "Tip");
            float cooldown = EggPresets.Player().AbilityCooldown;
            int guardPercent = Mathf.RoundToInt((1f - Mathf.Clamp01(new ArenaConfig().PlayerGuardTaken)) * 100f);
            string tip = "Crush every egg to clear the wave, then pick an upgrade. Do not let your shell break!\n"
                + "GUARD: the blue arc shows where your egg looks. An egg that hits you there does " + guardPercent + "% less damage.\n"
                + "CARROT SMASH: a giant carrot sweeps one full circle around your egg and crushes the eggs in reach. "
                + "Nothing can hurt you while it swings. It recharges in about " + Mathf.RoundToInt(cooldown) + " seconds.";
            UiKit.AddText(tipRect, tip, UiKit.SizeSmall, Palette.UiText, TextAnchor.UpperCenter, false);

            backButton = UiKit.AddTextButton(howToCard, "Back", "BACK", UiKit.SizeLarge, ButtonStyle.Primary, OnBack);
        }

        private void BuildPause()
        {
            RectTransform rt = UiKit.Rect("PauseScreen", root);
            UiKit.Stretch(rt);
            pausePanel = new UiPanel(rt, true);
            Image scrim = UiKit.AddImage(rt, Palette.WithAlpha(Palette.UiTextDark, 0.6f), null);
            scrim.raycastTarget = true;

            pauseCard = UiKit.Rect("Card", rt);
            UiKit.SetFixed(pauseCard, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 640f));
            UiKit.AddImage(pauseCard, Palette.UiPanel, UiKit.Rounded);

            UiKit.AddLabel(pauseCard, "Title", 0f, 0.86f, 1f, 0.97f, "PAUSED", UiKit.SizeXL, Palette.UiAccent, TextAnchor.MiddleCenter, true);
            UiButton resume = UiKit.AddTextButton(pauseCard, "Resume", "RESUME", UiKit.SizeLarge, ButtonStyle.Primary, OnResume);
            UiKit.SetAnchors(resume.Rect, 0.12f, 0.68f, 0.88f, 0.82f);
            UiButton restart = UiKit.AddTextButton(pauseCard, "Restart", "RESTART", UiKit.SizeLarge, ButtonStyle.Secondary, OnStart);
            UiKit.SetAnchors(restart.Rect, 0.12f, 0.52f, 0.88f, 0.66f);
            UiButton menu = UiKit.AddTextButton(pauseCard, "Menu", "MENU", UiKit.SizeLarge, ButtonStyle.Secondary, OnMenu);
            UiKit.SetAnchors(menu.Rect, 0.12f, 0.36f, 0.88f, 0.50f);
            soundPause = UiKit.AddTextButton(pauseCard, "Sound", "SOUND: ON", UiKit.SizeSmall, ButtonStyle.Secondary, OnSound);
            UiKit.SetAnchors(soundPause.Rect, 0.06f, 0.19f, 0.49f, 0.32f);
            musicPause = UiKit.AddTextButton(pauseCard, "Music", "MUSIC: ON", UiKit.SizeSmall, ButtonStyle.Secondary, OnMusic);
            UiKit.SetAnchors(musicPause.Rect, 0.51f, 0.19f, 0.94f, 0.32f);
            pauseHint = UiKit.AddLabel(pauseCard, "Hint", 0f, 0.04f, 1f, 0.15f, "Esc or P to resume", UiKit.SizeSmall, Palette.WithAlpha(Palette.UiText, 0.85f), TextAnchor.MiddleCenter, false);
        }

        private void BuildGameOver()
        {
            RectTransform rt = UiKit.Rect("GameOverScreen", root);
            UiKit.Stretch(rt);
            overPanel = new UiPanel(rt, true);
            Image scrim = UiKit.AddImage(rt, Palette.WithAlpha(Palette.UiTextDark, 0.7f), null);
            scrim.raycastTarget = true;

            overCard = UiKit.Rect("Card", rt);
            UiKit.SetFixed(overCard, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 600f));
            UiKit.AddImage(overCard, Palette.UiPanel, UiKit.Rounded);

            UiKit.AddLabel(overCard, "Title", 0f, 0.80f, 1f, 0.98f, "CRUSHED!", UiKit.SizeHuge, Palette.UiAccent, TextAnchor.MiddleCenter, true);
            UiKit.AddLabel(overCard, "ScoreLabel", 0f, 0.72f, 1f, 0.79f, "SCORE", UiKit.SizeSmall, Palette.WithAlpha(Palette.UiText, 0.8f), TextAnchor.MiddleCenter, false);
            overScore = UiKit.AddLabel(overCard, "Score", 0f, 0.59f, 1f, 0.72f, "0", UiKit.SizeXL, Palette.UiText, TextAnchor.MiddleCenter, true);
            overBest = UiKit.AddLabel(overCard, "Best", 0f, 0.50f, 1f, 0.59f, string.Empty, UiKit.SizeLarge, Palette.UiText, TextAnchor.MiddleCenter, false);
            overWave = UiKit.AddLabel(overCard, "Wave", 0f, 0.43f, 1f, 0.50f, string.Empty, UiKit.SizeMedium, Palette.UiText, TextAnchor.MiddleCenter, false);
            overNotice = UiKit.AddLabel(overCard, "Notice", 0.04f, 0.32f, 0.96f, 0.43f, string.Empty, UiKit.SizeSmall, Palette.UiShellBarLow, TextAnchor.MiddleCenter, false);

            UiButton again = UiKit.AddTextButton(overCard, "PlayAgain", "PLAY AGAIN", UiKit.SizeLarge, ButtonStyle.Primary, OnStart);
            UiKit.SetAnchors(again.Rect, 0.05f, 0.15f, 0.52f, 0.31f);
            UiButton menu = UiKit.AddTextButton(overCard, "Menu", "MENU", UiKit.SizeLarge, ButtonStyle.Secondary, OnMenu);
            UiKit.SetAnchors(menu.Rect, 0.54f, 0.15f, 0.95f, 0.31f);
            overHint = UiKit.AddLabel(overCard, "Hint", 0f, 0.02f, 1f, 0.12f, "Space or Enter: play again.  Esc: menu.", UiKit.SizeSmall, Palette.WithAlpha(Palette.UiText, 0.85f), TextAnchor.MiddleCenter, false);
        }

        private static RectTransform Place(RectTransform parent, string name)
        {
            RectTransform rt = UiKit.Rect(name, parent);
            UiKit.Stretch(rt);
            return rt;
        }

        // ---- Clicks ----

        private void OnStart()
        {
            Raise(StartClicked);
        }

        private void OnHowTo()
        {
            Raise(HowToClicked);
        }

        private void OnBack()
        {
            Raise(BackClicked);
        }

        private void OnResume()
        {
            Raise(ResumeClicked);
        }

        private void OnMenu()
        {
            Raise(MenuClicked);
        }

        private void OnSound()
        {
            Raise(SoundClicked);
        }

        private void OnMusic()
        {
            Raise(MusicClicked);
        }

        private static void OnQuit()
        {
            Application.Quit();
        }

        private static void Raise(Action handler)
        {
            if (handler != null)
            {
                handler();
            }
        }
    }
}
