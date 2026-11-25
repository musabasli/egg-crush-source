using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace EasterGame
{
    /// <summary>The look of a menu button. All colors come from the Palette.</summary>
    internal enum ButtonStyle
    {
        /// <summary>The main button of a screen: yolk yellow.</summary>
        Primary,

        /// <summary>A normal button: cream.</summary>
        Secondary,

        /// <summary>A switch that is turned off: dull.</summary>
        Muted
    }

    /// <summary>
    /// Builders for runtime uGUI: rect transforms, images, legacy Text and buttons, all colored from the Palette.
    /// A Text made with AddComponent has no font (the editor assigns one only when a component is added by hand),
    /// so every text gets the built-in LegacyRuntime font here. Bars and panels use one rounded 9-sliced sprite
    /// and a round one, both drawn into a texture once, so no art files are needed.
    /// </summary>
    internal static class UiKit
    {
        // The only font sizes the HUD uses. Few sizes keep the dynamic font atlas small.
        public const int SizeSmall = 22;
        public const int SizeMedium = 28;
        public const int SizeLarge = 36;
        public const int SizeXL = 56;
        public const int SizeHuge = 96;

        private const string BuiltinFontName = "LegacyRuntime.ttf";
        private const int SpriteSize = 64;
        private const int SpriteRadius = 24;
        private const string PreWarmCharacters =
            "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789 .,:;!?+-/%()'x";

        private static Font font;
        private static Sprite rounded;
        private static Sprite circle;

        /// <summary>The built-in dynamic font. It is part of every build, including WebGL.</summary>
        public static Font Font
        {
            get
            {
                if (font == null)
                {
                    font = Resources.GetBuiltinResource<Font>(BuiltinFontName);
                }

                return font;
            }
        }

        /// <summary>
        /// A white rounded square with 24 pixel borders for Image.Type.Sliced. Tint it with Image.color.
        /// Small rects shrink the corners automatically, so a thin bar becomes a pill.
        /// </summary>
        public static Sprite Rounded
        {
            get
            {
                if (rounded == null)
                {
                    rounded = BuildRounded();
                }

                return rounded;
            }
        }

        /// <summary>A white disc for round buttons. With Image.Type.Filled it also draws the radial cooldown.</summary>
        public static Sprite Circle
        {
            get
            {
                if (circle == null)
                {
                    circle = BuildCircle();
                }

                return circle;
            }
        }

        /// <summary>
        /// Ask the font for every glyph the HUD can show, at the sizes it uses, so no glyph has to be
        /// rasterized in the middle of a run. canvasScale is the CanvasScaler scale (dynamic fonts render at
        /// size times scale).
        /// </summary>
        public static void PreWarm(float canvasScale)
        {
            Font f = Font;
            if (f == null)
            {
                return;
            }

            float scale = Mathf.Max(0.25f, canvasScale);
            f.RequestCharactersInTexture(PreWarmCharacters, Mathf.RoundToInt(SizeSmall * scale), FontStyle.Bold);
            f.RequestCharactersInTexture(PreWarmCharacters, Mathf.RoundToInt(SizeMedium * scale), FontStyle.Bold);
            f.RequestCharactersInTexture(PreWarmCharacters, Mathf.RoundToInt(SizeLarge * scale), FontStyle.Bold);
            f.RequestCharactersInTexture(PreWarmCharacters, Mathf.RoundToInt(SizeXL * scale), FontStyle.Bold);
            f.RequestCharactersInTexture(PreWarmCharacters, Mathf.RoundToInt(SizeHuge * scale), FontStyle.Bold);
        }

        // ---- Rect transforms ----

        /// <summary>A new empty child with a RectTransform, stretched over nothing yet (anchors at the center).</summary>
        public static RectTransform Rect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>Fill the whole parent.</summary>
        public static void Stretch(RectTransform rt)
        {
            SetAnchors(rt, 0f, 0f, 1f, 1f);
        }

        /// <summary>Anchor to a fraction of the parent (0..1 on both axes) with no offsets.</summary>
        public static void SetAnchors(RectTransform rt, float xMin, float yMin, float xMax, float yMax)
        {
            rt.anchorMin = new Vector2(xMin, yMin);
            rt.anchorMax = new Vector2(xMax, yMax);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        /// <summary>Shrink a stretched rect by a margin on each side. Call after SetAnchors.</summary>
        public static void SetInset(RectTransform rt, float left, float bottom, float right, float top)
        {
            rt.offsetMin = new Vector2(left, bottom);
            rt.offsetMax = new Vector2(-right, -top);
        }

        /// <summary>A rect of fixed size pinned to an anchor point.</summary>
        public static void SetFixed(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.sizeDelta = size;
            rt.anchoredPosition = position;
        }

        /// <summary>A child that fills its parent.</summary>
        public static RectTransform Fill(RectTransform parent, string name)
        {
            RectTransform rt = Rect(name, parent);
            Stretch(rt);
            return rt;
        }

        /// <summary>A text placed by fractions of its parent.</summary>
        public static Text AddLabel(RectTransform parent, string name, float xMin, float yMin, float xMax, float yMax,
            string content, int size, Color color, TextAnchor alignment, bool shadow)
        {
            RectTransform rt = Rect(name, parent);
            SetAnchors(rt, xMin, yMin, xMax, yMax);
            return AddText(rt, content, size, color, alignment, shadow);
        }

        // ---- Graphics ----

        /// <summary>Add an Image. With a sprite it is drawn sliced. Not a raycast target unless a button makes it one.</summary>
        public static Image AddImage(RectTransform rt, Color color, Sprite sprite)
        {
            Image image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Add a plain (not sliced) Image with a sprite, for discs and radial fills.</summary>
        public static Image AddDisc(RectTransform rt, Color color)
        {
            Image image = rt.gameObject.AddComponent<Image>();
            image.sprite = Circle;
            image.type = Image.Type.Simple;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Add a RawImage that shows a texture as it is. Not a raycast target.</summary>
        public static RawImage AddRawImage(RectTransform rt, Texture texture, Color tint)
        {
            RawImage image = rt.gameObject.AddComponent<RawImage>();
            image.texture = texture;
            image.color = tint;
            image.raycastTarget = false;
            return image;
        }

        /// <summary>Add a legacy Text with the built-in font. Not a raycast target.</summary>
        public static Text AddText(RectTransform rt, string content, int size, Color color, TextAnchor alignment, bool shadow)
        {
            Text text = rt.gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = size;
            text.fontStyle = FontStyle.Bold;
            text.alignment = alignment;
            text.color = color;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.supportRichText = false;
            text.raycastTarget = false;
            text.text = content;

            if (shadow)
            {
                Shadow drop = rt.gameObject.AddComponent<Shadow>();
                drop.effectColor = Palette.WithAlpha(Palette.UiTextDark, 0.55f);
                float offset = size >= SizeXL ? 3f : 2f;
                drop.effectDistance = new Vector2(offset, -offset);
                drop.useGraphicAlpha = true;
            }

            return text;
        }

        /// <summary>
        /// Make a Button whose look is one of three exact palette colors. The target image is set to white and the
        /// button tints it, so what you see is exactly normal, highlighted or pressed. Navigation is off: the
        /// game reads the keyboard itself, and arrow keys must not move the focus around the menus.
        /// </summary>
        public static Button AddButton(RectTransform rt, Image target, Color normal, Color highlighted, Color pressed)
        {
            Button button = rt.gameObject.AddComponent<Button>();
            target.raycastTarget = true;
            target.color = Palette.Neutral;
            button.targetGraphic = target;
            button.transition = Selectable.Transition.ColorTint;
            SetButtonColors(button, normal, highlighted, pressed);

            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            return button;
        }

        /// <summary>Give a button its three colors again (for a switch that changes its look).</summary>
        public static void SetButtonColors(Button button, Color normal, Color highlighted, Color pressed)
        {
            ColorBlock colors = button.colors;
            colors.normalColor = normal;
            colors.highlightedColor = highlighted;
            colors.pressedColor = pressed;
            colors.selectedColor = normal;

            // A panel that fades out stops being interactable. Its buttons must not flash a "disabled" tint while it does.
            colors.disabledColor = normal;
            colors.colorMultiplier = 1f;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
        }

        /// <summary>A rounded button with a text label, anchored inside its parent.</summary>
        public static UiButton AddTextButton(RectTransform parent, string name, string content, int size, ButtonStyle style, UnityAction onClick)
        {
            RectTransform rt = Rect(name, parent);
            Image image = AddImage(rt, Palette.Neutral, Rounded);
            Button button = AddButton(rt, image, Palette.Neutral, Palette.Neutral, Palette.Neutral);
            RectTransform labelRect = Rect("Label", rt);
            Stretch(labelRect);
            Text label = AddText(labelRect, content, size, Palette.UiTextDark, TextAnchor.MiddleCenter, false);
            if (onClick != null)
            {
                button.onClick.AddListener(onClick);
            }

            UiButton result = new UiButton(rt, image, button, label);
            result.SetStyle(style);
            return result;
        }

        /// <summary>
        /// Call action the moment a pointer goes down on the object, not when it is released. It needs a graphic
        /// on the object that is a raycast target. It uses an EventTrigger, so no script of ours is involved.
        /// </summary>
        public static void AddPressHandler(GameObject target, UnityAction action)
        {
            EventTrigger trigger = target.AddComponent<EventTrigger>();
            EventTrigger.Entry entry = new EventTrigger.Entry();
            entry.eventID = EventTriggerType.PointerDown;
            entry.callback.AddListener(delegate { action(); });
            trigger.triggers.Add(entry);
        }

        /// <summary>Set the text only if it differs, so an unchanged label costs no mesh rebuild and no garbage.</summary>
        public static bool SetText(Text text, string value)
        {
            if (text.text == value)
            {
                return false;
            }

            text.text = value;
            return true;
        }

        // ---- Sprites ----

        private static Sprite BuildRounded()
        {
            Texture2D texture = NewTexture("EasterGame.UiRounded");
            Color32 white = Palette.Neutral;
            Color32[] pixels = new Color32[SpriteSize * SpriteSize];
            float half = SpriteSize * 0.5f;
            float inner = half - SpriteRadius;
            for (int y = 0; y < SpriteSize; y++)
            {
                for (int x = 0; x < SpriteSize; x++)
                {
                    // Distance from the rounded rectangle: negative inside, positive outside.
                    float dx = Mathf.Max(Mathf.Abs(x + 0.5f - half) - inner, 0f);
                    float dy = Mathf.Max(Mathf.Abs(y + 0.5f - half) - inner, 0f);
                    float distance = Mathf.Sqrt(dx * dx + dy * dy) - SpriteRadius;
                    Color32 pixel = white;
                    pixel.a = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f - distance) * 255f);
                    pixels[y * SpriteSize + x] = pixel;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            Vector4 border = new Vector4(SpriteRadius, SpriteRadius, SpriteRadius, SpriteRadius);
            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, SpriteSize, SpriteSize),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect,
                border);
            sprite.name = "EasterGame.UiRounded";
            return sprite;
        }

        private static Sprite BuildCircle()
        {
            Texture2D texture = NewTexture("EasterGame.UiCircle");
            Color32 white = Palette.Neutral;
            Color32[] pixels = new Color32[SpriteSize * SpriteSize];
            float half = SpriteSize * 0.5f;
            for (int y = 0; y < SpriteSize; y++)
            {
                for (int x = 0; x < SpriteSize; x++)
                {
                    float dx = x + 0.5f - half;
                    float dy = y + 0.5f - half;
                    float distance = Mathf.Sqrt(dx * dx + dy * dy) - (half - 0.5f);
                    Color32 pixel = white;
                    pixel.a = (byte)Mathf.RoundToInt(Mathf.Clamp01(0.5f - distance) * 255f);
                    pixels[y * SpriteSize + x] = pixel;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            Sprite sprite = Sprite.Create(
                texture,
                new Rect(0f, 0f, SpriteSize, SpriteSize),
                new Vector2(0.5f, 0.5f),
                100f,
                0,
                SpriteMeshType.FullRect);
            sprite.name = "EasterGame.UiCircle";
            return sprite;
        }

        private static Texture2D NewTexture(string name)
        {
            Texture2D texture = new Texture2D(SpriteSize, SpriteSize, TextureFormat.RGBA32, false);
            texture.name = name;
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            return texture;
        }
    }

    /// <summary>A rounded text button with a look that can change (a SOUND switch turns dull when it is off).</summary>
    internal sealed class UiButton
    {
        public readonly RectTransform Rect;
        public readonly Image Image;
        public readonly Button Button;
        public readonly Text Label;

        public UiButton(RectTransform rect, Image image, Button button, Text label)
        {
            Rect = rect;
            Image = image;
            Button = button;
            Label = label;
        }

        public void SetLabel(string content)
        {
            UiKit.SetText(Label, content);
        }

        public void SetStyle(ButtonStyle style)
        {
            Color normal;
            Color highlight;
            Color labelColor = Palette.UiTextDark;
            switch (style)
            {
                case ButtonStyle.Primary:
                    normal = Palette.UiAccent;
                    highlight = Palette.UiCardHover;
                    break;
                case ButtonStyle.Muted:
                    normal = Palette.Mix(Palette.UiCard, Palette.UiTextDark, 0.5f);
                    highlight = Palette.Mix(Palette.UiCard, Palette.UiTextDark, 0.3f);
                    labelColor = Palette.UiText;
                    break;
                default:
                    normal = Palette.UiCard;
                    highlight = Palette.UiAccent;
                    break;
            }

            UiKit.SetButtonColors(Button, normal, highlight, Palette.Mix(highlight, Palette.UiTextDark, 0.2f));
            if (Label.color != labelColor)
            {
                Label.color = labelColor;
            }
        }
    }

    /// <summary>A full screen or card sized group that fades in and out and is switched off when invisible.</summary>
    internal sealed class UiPanel
    {
        public readonly RectTransform Rect;
        private readonly CanvasGroup group;
        private readonly bool canInteract;
        private float target;
        private bool interactive;

        public UiPanel(RectTransform rect, bool canInteract)
        {
            Rect = rect;
            this.canInteract = canInteract;
            group = rect.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
        }

        /// <summary>True while the panel is on screen, including while it fades in or out.</summary>
        public bool Visible
        {
            get { return Rect.gameObject.activeSelf; }
        }

        /// <summary>True when the panel has been asked to show (it may still be fading in).</summary>
        public bool Wanted
        {
            get { return target > 0.5f; }
        }

        public float Alpha
        {
            get { return group.alpha; }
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
}
