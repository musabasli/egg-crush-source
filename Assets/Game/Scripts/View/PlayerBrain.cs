using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace EasterGame
{
    /// <summary>
    /// The player's input as an egg brain. W, A, S and D steer (the arrow keys do the same). The mouse pointer
    /// never steers: only its buttons count. On a touch screen the first finger that lands outside the HUD
    /// becomes a floating stick, and the egg steers along the line from where that finger landed to where it
    /// is now. Space, the left mouse button, the HUD's dash button, a quick tap or a tap with another finger
    /// dashes along the steering, or where the egg looks when nothing steers. E, the right mouse button or the
    /// HUD's ability button swings the carrot hammer. A touch or click that starts on a HUD control never
    /// steers or dashes. Device state is latched in Update, which runs before the game runner, and the sim
    /// reads it in Think (zero, one or several times per frame).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class PlayerBrain : MonoBehaviour, IEggBrain
    {
        private CameraRig rig;
        private Vector2 keyDir;
        private Vector2 stickSteer;
        private int stickId;
        private Vector2 stickOrigin;
        private Vector2 stickDownPos;
        private float stickDownTime;
        private float stickTravel;
        private float lastTouchTime = -100f;
        private bool dashPending;
        private float dashPendingTime;
        private bool abilityPending;
        private float abilityPendingTime;

        public void Init(CameraRig cameraRig)
        {
            rig = cameraRig;
        }

        private void Update()
        {
            if (rig == null)
            {
                return;
            }

            // Presses are ignored while the game is not running, and just after it starts running,
            // so the click that closed a menu or picked an upgrade is not also a dash or a swing.
            bool running = GameClock.SimRunning;
            bool accepting = running && GameClock.RunningFor >= ViewTuning.InputStartDelay;
            ReadKeyboard(accepting);
            ReadTouch(running, accepting);
            ReadMouse(accepting);
            ReadHud(accepting);

            float now = Time.unscaledTime;
            if (!accepting || (dashPending && now - dashPendingTime > ViewTuning.DashLatchSeconds))
            {
                dashPending = false;
            }

            if (!accepting || (abilityPending && now - abilityPendingTime > ViewTuning.AbilityLatchSeconds))
            {
                abilityPending = false;
            }
        }

        private void OnDisable()
        {
            dashPending = false;
            abilityPending = false;
            keyDir = Vector2.zero;
            DropStick();
        }

        public EggControl Think(IArenaSim sim, Egg self, float dt)
        {
            EggControl control = default(EggControl);
            Vector2 steer = keyDir.sqrMagnitude > 0.0001f ? keyDir : stickSteer;
            control.Steer = steer;

            if (dashPending)
            {
                dashPending = false;
                control.Dash = true;

                // With nothing held, the dash goes where the egg looks (the side its guard arc is on).
                control.DashDir = steer.sqrMagnitude > 0.0001f ? steer : self.Look;
            }

            if (abilityPending)
            {
                // One Think only. The sim remembers the request for a moment if the ability is still cooling down.
                abilityPending = false;
                control.Ability = true;
            }

            return control;
        }

        private void ReadKeyboard(bool accepting)
        {
            keyDir = Vector2.zero;
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            float x = 0f;
            float y = 0f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed)
            {
                x += 1f;
            }

            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed)
            {
                x -= 1f;
            }

            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed)
            {
                y += 1f;
            }

            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed)
            {
                y -= 1f;
            }

            keyDir = new Vector2(x, y);
            if (keyDir.sqrMagnitude > 1f)
            {
                keyDir.Normalize();
            }

            if (accepting && keyboard.spaceKey.wasPressedThisFrame)
            {
                LatchDash();
            }

            if (accepting && keyboard.eKey.wasPressedThisFrame)
            {
                LatchAbility();
            }
        }

        /// <summary>Only the buttons: the pointer is hidden while a wave is on and steers nothing.</summary>
        private void ReadMouse(bool accepting)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null || !accepting)
            {
                return;
            }

            if (Time.unscaledTime - lastTouchTime < ViewTuning.TouchPriorityWindow)
            {
                // A touch screen just reported input. Some browsers also fake mouse events after a tap,
                // so the mouse is ignored for a moment instead of dashing a second time.
                return;
            }

            bool left = mouse.leftButton.wasPressedThisFrame;
            bool right = mouse.rightButton.wasPressedThisFrame;
            if (!left && !right)
            {
                return;
            }

            // A click outside the picture or on a HUD control is not for the egg.
            Vector2 pos = mouse.position.ReadValue();
            bool inside = pos.x >= 0f && pos.y >= 0f && pos.x <= rig.Camera.pixelWidth && pos.y <= rig.Camera.pixelHeight;
            if (!inside || HudInput.Over(pos))
            {
                return;
            }

            if (left)
            {
                LatchDash();
            }

            if (right)
            {
                LatchAbility();
            }
        }

        /// <summary>
        /// The floating stick. A finger becomes the stick only at the moment it lands, while the game runs and
        /// away from the HUD controls, so the finger that pressed a menu button or DASH never steers.
        /// </summary>
        private void ReadTouch(bool running, bool accepting)
        {
            stickSteer = Vector2.zero;
            Touchscreen screen = Touchscreen.current;
            if (screen == null)
            {
                DropStick();
                return;
            }

            float now = Time.unscaledTime;
            float radius = StickRadius();
            int touches = screen.touches.Count;
            for (int i = 0; i < touches; i++)
            {
                TouchControl touch = screen.touches[i];
                bool landed = touch.press.wasPressedThisFrame;
                if (landed || touch.isInProgress)
                {
                    lastTouchTime = now;
                }

                if (!landed || !running)
                {
                    continue;
                }

                int id = touch.touchId.ReadValue();
                Vector2 pos = touch.position.ReadValue();
                if (id == 0 || HudInput.Over(pos))
                {
                    continue;
                }

                if (stickId == 0)
                {
                    stickId = id;
                    stickOrigin = pos;
                    stickDownPos = pos;
                    stickDownTime = now;
                    stickTravel = 0f;
                }
                else if (id != stickId && accepting)
                {
                    // Another finger tapped while one steers: dash.
                    LatchDash();
                }
            }

            if (stickId == 0)
            {
                PublishStick(false, Vector2.zero, radius);
                return;
            }

            TouchControl finger = FindTouch(screen, stickId);
            if (finger == null)
            {
                // The finger lifted. A short touch that hardly moved was a tap: dash.
                bool quick = now - stickDownTime <= ViewTuning.TapMaxSeconds;
                bool still = stickTravel <= radius * ViewTuning.TapMaxTravel;
                if (accepting && quick && still)
                {
                    LatchDash();
                }

                DropStick();
                return;
            }

            Vector2 at = finger.position.ReadValue();
            stickTravel = Mathf.Max(stickTravel, (at - stickDownPos).magnitude);
            Vector2 offset = at - stickOrigin;
            float distance = offset.magnitude;
            if (distance > radius && distance > 0f)
            {
                // The anchor is dragged along behind the finger, so turning back takes effect at once.
                stickOrigin = at - offset * (radius / distance);
                offset = at - stickOrigin;
                distance = radius;
            }

            stickSteer = StickSteer(offset, radius, ViewTuning.StickDeadZone);
            PublishStick(running, offset, radius);
        }

        /// <summary>
        /// Steering for a stick offset: nothing inside the dead zone, then the throttle grows evenly up to
        /// full at the stick's reach. Screen right is arena +x and screen up is arena +y, as for the keys.
        /// </summary>
        public static Vector2 StickSteer(Vector2 offset, float radius, float deadZone)
        {
            float distance = offset.magnitude;
            float dead = Mathf.Max(0f, radius * Mathf.Clamp01(deadZone));
            if (!(radius > 0f) || !(distance > dead))
            {
                return Vector2.zero;
            }

            float throttle = Mathf.Clamp01((distance - dead) / Mathf.Max(0.0001f, radius - dead));
            return offset * (throttle / distance);
        }

        /// <summary>The stick's reach in pixels for this screen.</summary>
        public static float StickRadius()
        {
            float shorter = Mathf.Min(Screen.width, Screen.height);
            return Mathf.Clamp(shorter * ViewTuning.StickRadiusShare, ViewTuning.StickRadiusMinPx, ViewTuning.StickRadiusMaxPx);
        }

        /// <summary>
        /// The on-screen buttons. Their flags are always taken (cleared) when seen, so a press made while the
        /// game is not running cannot wait around and fire the moment it starts. They only count once the
        /// game has been running for a moment.
        /// </summary>
        private void ReadHud(bool accepting)
        {
            bool dash = HudInput.DashRequested;
            bool ability = HudInput.AbilityRequested;
            HudInput.DashRequested = false;
            HudInput.AbilityRequested = false;
            if (!accepting)
            {
                return;
            }

            if (dash)
            {
                LatchDash();
            }

            if (ability)
            {
                LatchAbility();
            }
        }

        private void LatchDash()
        {
            dashPending = true;
            dashPendingTime = Time.unscaledTime;
        }

        private void LatchAbility()
        {
            abilityPending = true;
            abilityPendingTime = Time.unscaledTime;
        }

        private void DropStick()
        {
            stickId = 0;
            stickSteer = Vector2.zero;
            PublishStick(false, Vector2.zero, 0f);
        }

        /// <summary>Tell the HUD where to draw the stick.</summary>
        private void PublishStick(bool active, Vector2 offset, float radius)
        {
            HudInput.StickActive = active;
            HudInput.StickOrigin = stickOrigin;
            HudInput.StickOffset = offset;
            HudInput.StickRadius = radius;
        }

        /// <summary>The touch with this id if its finger is still down, else null.</summary>
        private static TouchControl FindTouch(Touchscreen screen, int id)
        {
            for (int i = 0; i < screen.touches.Count; i++)
            {
                TouchControl touch = screen.touches[i];
                if (touch.isInProgress && touch.touchId.ReadValue() == id)
                {
                    return touch;
                }
            }

            return null;
        }
    }
}
