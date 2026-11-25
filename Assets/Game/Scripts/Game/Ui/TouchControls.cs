using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace EasterGame
{
    /// <summary>
    /// The buttons that are on screen while the game runs. The Carrot Smash button is always there (with the key hint E
    /// on a desktop) and shows its cooldown as a filling disc. On a touch screen a big DASH button and a small PAUSE
    /// button join it, and the floating stick is drawn where the steering finger is (the player brain reports it in
    /// HudInput). A button acts when it is pressed, not when it is released: it sets HudInput.AbilityRequested or
    /// HudInput.DashRequested for the player brain to take, and the player brain ignores presses that start on one
    /// (HudInput.IsOverControl, answered by IsOver). The buttons are built from uGUI parts and an EventTrigger,
    /// so no script of ours is attached to a GameObject.
    /// </summary>
    internal sealed class PlayControls
    {
        /// <summary>A press this close to a button counts as on it, so thumbs do not miss.</summary>
        private const float PadPixels = 14f;

        /// <summary>The stick's knob, as a share of the stick's reach.</summary>
        private const float KnobShare = 0.46f;

        private readonly UiPanel panel;
        private readonly RectTransform panelRect;
        private readonly RoundControl ability;
        private readonly RoundControl dash;
        private readonly RectTransform pauseRect;
        private readonly Image pauseBack;
        private readonly RectTransform stickBase;
        private readonly RectTransform stickKnob;
        private readonly Vector3[] corners = new Vector3[4];

        private bool touchMode;
        private bool compact;
        private bool stickShown;
        private float abilityRequestAge;
        private float dashRequestAge;
        private float time;

        public PlayControls(RectTransform parent)
        {
            RectTransform rt = UiKit.Rect("PlayControls", parent);
            UiKit.Stretch(rt);
            panel = new UiPanel(rt, true);
            panelRect = rt;

            // The floating stick: a soft disc where the finger landed and a knob under the finger. Neither
            // catches presses. They are built first, so the buttons are drawn over them.
            Vector2 middle = new Vector2(0.5f, 0.5f);
            stickBase = UiKit.Rect("StickBase", rt);
            UiKit.SetFixed(stickBase, middle, middle, Vector2.zero, new Vector2(200f, 200f));
            UiKit.AddDisc(stickBase, Palette.WithAlpha(Palette.UiTextDark, 0.3f)).raycastTarget = false;
            stickKnob = UiKit.Rect("StickKnob", rt);
            UiKit.SetFixed(stickKnob, middle, middle, Vector2.zero, new Vector2(90f, 90f));
            UiKit.AddDisc(stickKnob, Palette.WithAlpha(Palette.UiText, 0.6f)).raycastTarget = false;
            stickBase.gameObject.SetActive(false);
            stickKnob.gameObject.SetActive(false);

            ability = BuildRound(rt, "Ability", Palette.UiAbility, "SMASH", PressAbility);
            dash = BuildRound(rt, "Dash", Palette.UiDash, "DASH", PressDash);

            pauseRect = UiKit.Rect("Pause", rt);
            pauseBack = UiKit.AddImage(pauseRect, Palette.UiBarBack, UiKit.Rounded);
            pauseBack.raycastTarget = true;
            UiKit.AddText(UiKit.Fill(pauseRect, "Label"), "II", UiKit.SizeLarge, Palette.UiText, TextAnchor.MiddleCenter, true);
            UiKit.AddPressHandler(pauseRect.gameObject, PressPause);

            ApplyMode();
        }

        /// <summary>The PAUSE button was pressed (touch screens).</summary>
        public event Action PausePressed;

        /// <summary>True when the touch buttons (DASH and PAUSE) are shown.</summary>
        public bool TouchMode
        {
            get { return touchMode; }
        }

        public UiPanel Panel
        {
            get { return panel; }
        }

        /// <summary>The buttons are shown and usable while a wave is on, and hidden otherwise.</summary>
        public void Show(bool on)
        {
            panel.Show(on);
            if (!on)
            {
                // A press that was never taken must not fire later, when the game runs again.
                HudInput.AbilityRequested = false;
                HudInput.DashRequested = false;
            }
        }

        public void SetTouchMode(bool value)
        {
            if (touchMode == value)
            {
                return;
            }

            touchMode = value;
            ApplyMode();
        }

        /// <summary>Choose the layout: compact is the narrow (portrait) shape.</summary>
        public void Layout(bool compactLayout)
        {
            compact = compactLayout;
            ApplyMode();
        }

        public void Snap()
        {
            panel.Snap();
        }

        public void Tick(float dt)
        {
            time += dt;
            panel.Tick(dt);

            // A press that nobody took within a moment is dropped.
            abilityRequestAge = HudInput.AbilityRequested ? abilityRequestAge + dt : 0f;
            if (abilityRequestAge > GameTuning.HudRequestLifetime)
            {
                HudInput.AbilityRequested = false;
                abilityRequestAge = 0f;
            }

            dashRequestAge = HudInput.DashRequested ? dashRequestAge + dt : 0f;
            if (dashRequestAge > GameTuning.HudRequestLifetime)
            {
                HudInput.DashRequested = false;
                dashRequestAge = 0f;
            }

            if (panel.Visible)
            {
                TickRound(ability, dt);
                if (touchMode)
                {
                    TickRound(dash, dt);
                }
            }

            // The buttons catch presses as far out as IsOver reaches, so a near miss presses the button.
            Reach(ability.Back);
            Reach(dash.Back);
            Reach(pauseBack);
            TickStick();
        }

        /// <summary>Draw the floating stick where the player brain says the steering finger is.</summary>
        private void TickStick()
        {
            float scale = Mathf.Abs(panelRect.lossyScale.x);
            bool show = touchMode && panel.Wanted && panel.Visible && HudInput.StickActive && HudInput.StickRadius > 0f && scale > 0.0001f;
            if (show != stickShown)
            {
                stickShown = show;
                stickBase.gameObject.SetActive(show);
                stickKnob.gameObject.SetActive(show);
            }

            if (!show)
            {
                return;
            }

            // The canvas is an overlay canvas, so screen pixels become its own units through its scale.
            Vector2 origin;
            Vector2 finger;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(panelRect, HudInput.StickOrigin, null, out origin)
                || !RectTransformUtility.ScreenPointToLocalPointInRectangle(panelRect, HudInput.StickOrigin + HudInput.StickOffset, null, out finger))
            {
                return;
            }

            float reach = HudInput.StickRadius / scale;
            float baseSize = reach * 2f * (1f + KnobShare * 0.5f);
            float knobSize = reach * 2f * KnobShare;
            stickBase.localPosition = new Vector3(origin.x, origin.y, 0f);
            stickBase.sizeDelta = new Vector2(baseSize, baseSize);
            stickKnob.localPosition = new Vector3(finger.x, finger.y, 0f);
            stickKnob.sizeDelta = new Vector2(knobSize, knobSize);
        }

        /// <summary>Show how far the Carrot Smash has recharged (0 just used, 1 ready) and the seconds left.</summary>
        public void SetAbility(bool has, float ready01, float secondsLeft)
        {
            bool show = has;
            if (ability.Rect.gameObject.activeSelf != show)
            {
                ability.Rect.gameObject.SetActive(show);
            }

            if (!show)
            {
                return;
            }

            float ready = Mathf.Clamp01(ready01);
            bool isReady = ready >= 0.999f;
            SetFill(ability, ready);
            if (isReady != ability.Ready || ability.LastSeconds == int.MinValue)
            {
                ability.Ready = isReady;
                ability.Fill.color = isReady ? Palette.UiAbility : Palette.Mix(Palette.UiAbility, Palette.UiTextDark, 0.45f);
                ability.LastSeconds = -1;
            }

            if (isReady)
            {
                UiKit.SetText(ability.Label, "SMASH");
            }
            else
            {
                int seconds = Mathf.Max(1, Mathf.CeilToInt(secondsLeft));
                if (seconds != ability.LastSeconds)
                {
                    ability.LastSeconds = seconds;
                    UiKit.SetText(ability.Label, seconds.ToString());
                }
            }
        }

        /// <summary>Show how far the dash has recharged (0 just used, 1 ready).</summary>
        public void SetDash(float ready01)
        {
            float ready = Mathf.Clamp01(ready01);
            bool isReady = ready >= 0.999f;
            SetFill(dash, ready);
            if (isReady != dash.Ready || dash.LastSeconds == int.MinValue)
            {
                dash.Ready = isReady;
                dash.LastSeconds = 0;
                dash.Fill.color = isReady ? Palette.UiDash : Palette.Mix(Palette.UiDash, Palette.UiTextDark, 0.45f);
            }
        }

        /// <summary>
        /// True if a screen position (pixels, origin at the bottom left) lies on a button that is usable right now.
        /// This is what HudInput.IsOverControl returns to the player brain.
        /// </summary>
        public bool IsOver(Vector2 screenPoint)
        {
            // Off touch mode no button catches presses (the Carrot Smash button only shows its cooldown there).
            if (!touchMode || !panel.Wanted || !panel.Visible)
            {
                return false;
            }

            return IsOverRect(ability.Rect, screenPoint) || IsOverRect(dash.Rect, screenPoint) || IsOverRect(pauseRect, screenPoint);
        }

        private bool IsOverRect(RectTransform rect, Vector2 screenPoint)
        {
            if (!rect.gameObject.activeInHierarchy)
            {
                return false;
            }

            // The canvas is an overlay canvas, so world corners are screen pixels.
            rect.GetWorldCorners(corners);
            return screenPoint.x >= corners[0].x - PadPixels
                && screenPoint.x <= corners[2].x + PadPixels
                && screenPoint.y >= corners[0].y - PadPixels
                && screenPoint.y <= corners[2].y + PadPixels;
        }

        // ---- Presses ----

        private void PressAbility()
        {
            if (!panel.Wanted)
            {
                return;
            }

            HudInput.AbilityRequested = true;
            ability.PressClock = 0f;
        }

        private void PressDash()
        {
            if (!panel.Wanted)
            {
                return;
            }

            HudInput.DashRequested = true;
            dash.PressClock = 0f;
        }

        private void PressPause()
        {
            if (!panel.Wanted)
            {
                return;
            }

            Action handler = PausePressed;
            if (handler != null)
            {
                handler();
            }
        }

        // ---- Layout and looks ----

        private void ApplyMode()
        {
            Vector2 bottomRight = new Vector2(1f, 0f);
            Vector2 topRight = new Vector2(1f, 1f);

            dash.Rect.gameObject.SetActive(touchMode);
            pauseRect.gameObject.SetActive(touchMode);

            // On a desktop the Carrot Smash button only shows its cooldown: the pointer is hidden while a wave is on,
            // so the button must not catch a click meant as a dash. E and the right mouse button swing the hammer.
            ability.Back.raycastTarget = touchMode;

            if (touchMode)
            {
                // Right thumb: the big DASH button in the corner and the Carrot Smash to its left.
                UiKit.SetFixed(dash.Rect, bottomRight, bottomRight, new Vector2(-36f, 40f), new Vector2(132f, 132f));
                UiKit.SetFixed(ability.Rect, bottomRight, bottomRight, new Vector2(-36f - 132f - 24f, 56f), new Vector2(108f, 108f));
                Vector2 pausePosition = compact ? new Vector2(-28f, -164f) : new Vector2(-(28f + 300f + 20f), -28f);
                UiKit.SetFixed(pauseRect, topRight, topRight, pausePosition, new Vector2(72f, 72f));
            }
            else
            {
                UiKit.SetFixed(ability.Rect, bottomRight, bottomRight, new Vector2(-36f, 36f), new Vector2(104f, 104f));
            }

            bool showKey = !touchMode && Keyboard.current != null;
            ability.Badge.gameObject.SetActive(showKey);
        }

        /// <summary>
        /// Widen the area that catches presses by PadPixels on screen, the margin IsOver allows. Raycast padding is
        /// in the button's own units, so it is divided by the button's scale (canvas scale and press pulse).
        /// </summary>
        private static void Reach(Image image)
        {
            float scale = Mathf.Abs(image.rectTransform.lossyScale.x);
            float pad = scale > 0.0001f ? PadPixels / scale : 0f;
            image.raycastPadding = new Vector4(-pad, -pad, -pad, -pad);
        }

        private static void SetFill(RoundControl control, float value)
        {
            if (Mathf.Abs(control.Fill.fillAmount - value) > 0.002f)
            {
                control.Fill.fillAmount = value;
            }
        }

        private void TickRound(RoundControl control, float dt)
        {
            float scale = 1f;
            if (control.PressClock < 0.15f)
            {
                control.PressClock += dt;
                scale = Mathf.Lerp(0.86f, 1f, UiEase.OutCubic(control.PressClock / 0.15f));
            }
            else if (control.Ready)
            {
                // A slow pulse says "ready".
                scale = 1f + 0.05f * Mathf.Sin(time * 5f);
            }

            if (!Mathf.Approximately(control.Rect.localScale.x, scale))
            {
                control.Rect.localScale = new Vector3(scale, scale, 1f);
            }
        }

        private RoundControl BuildRound(RectTransform parent, string name, Color fillColor, string label, UnityEngine.Events.UnityAction press)
        {
            RoundControl control = new RoundControl();
            control.Rect = UiKit.Rect(name, parent);
            control.Rect.pivot = new Vector2(1f, 0f);

            // The back disc is the area that catches the press.
            Image back = UiKit.AddDisc(control.Rect, Palette.UiBarBack);
            back.raycastTarget = true;
            control.Back = back;

            RectTransform fillRect = UiKit.Fill(control.Rect, "Fill");
            UiKit.SetInset(fillRect, 7f, 7f, 7f, 7f);
            control.Fill = UiKit.AddDisc(fillRect, fillColor);
            control.Fill.type = Image.Type.Filled;
            control.Fill.fillMethod = Image.FillMethod.Radial360;
            control.Fill.fillOrigin = (int)Image.Origin360.Top;
            control.Fill.fillClockwise = true;
            control.Fill.fillAmount = 1f;

            control.Label = UiKit.AddText(UiKit.Fill(control.Rect, "Label"), label, UiKit.SizeSmall, Palette.UiText, TextAnchor.MiddleCenter, true);

            // A small badge with the key that does the same thing.
            control.Badge = UiKit.Rect("Key", control.Rect);
            UiKit.SetFixed(control.Badge, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-8f, -8f), new Vector2(36f, 36f));
            UiKit.AddImage(control.Badge, Palette.UiTextDark, UiKit.Rounded);
            UiKit.AddText(UiKit.Fill(control.Badge, "Letter"), "E", UiKit.SizeSmall, Palette.UiText, TextAnchor.MiddleCenter, false);
            control.Badge.gameObject.SetActive(false);

            control.PressClock = 1f;
            control.LastSeconds = int.MinValue;
            UiKit.AddPressHandler(control.Rect.gameObject, press);
            return control;
        }

        private sealed class RoundControl
        {
            public RectTransform Rect;
            public Image Back;
            public Image Fill;
            public Text Label;
            public RectTransform Badge;
            public float PressClock;
            public bool Ready;
            public int LastSeconds;
        }
    }
}
