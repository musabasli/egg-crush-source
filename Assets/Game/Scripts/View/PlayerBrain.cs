using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace EasterGame
{
    /// <summary>
    /// The player's input as an egg brain. A mouse cursor or a held finger is chased (the egg eases
    /// off as it arrives), WASD and the arrow keys steer directly. Left click, a tap, a second finger,
    /// Space or the HUD's dash button dashes. E, the right mouse button or the HUD's ability button swings
    /// the carrot hammer. A touch or click that starts on a HUD control never steers or dashes.
    /// Device state is latched in Update, which runs before the game runner, and the sim reads it in
    /// Think (zero, one or several times per frame).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class PlayerBrain : MonoBehaviour, IEggBrain
    {
        private const int MaxHudTouches = 16;

        private CameraRig rig;
        private Vector2 keyDir;
        private bool pointerOn;
        private bool havePointer;
        private Vector2 pointerArena;
        private bool mouseKnown;
        private Vector2 lastMouse;
        private bool mouseHudPress;
        private bool touchHeld;
        private bool touchHudPress;
        private float lastTouchTime = -100f;
        private float touchDownTime;
        private Vector2 touchDownPos;
        private bool dashPending;
        private bool dashHasTarget;
        private Vector2 dashTarget;
        private float dashPendingTime;
        private bool abilityPending;
        private float abilityPendingTime;
        private readonly int[] hudTouches = new int[MaxHudTouches];
        private int hudTouchCount;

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
            bool accepting = GameClock.SimRunning && GameClock.RunningFor >= ViewTuning.InputStartDelay;
            havePointer = false;
            ReadKeyboard(accepting);
            ReadTouch(accepting);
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
            havePointer = false;
            keyDir = Vector2.zero;
            hudTouchCount = 0;
            mouseHudPress = false;
            touchHudPress = false;
        }

        public EggControl Think(IArenaSim sim, Egg self, float dt)
        {
            EggControl control = default(EggControl);
            bool keys = keyDir.sqrMagnitude > 0.0001f;

            if (keys)
            {
                control.Steer = keyDir;
            }
            else if (havePointer)
            {
                Vector2 target = pointerArena;
                float limit = sim.Config.ArenaRadius;
                if (target.sqrMagnitude > limit * limit)
                {
                    target = target.normalized * limit;
                }

                control.Steer = SimMath.Seek(self, target, ViewTuning.PointerSlowRadius);
            }

            if (dashPending)
            {
                dashPending = false;
                control.Dash = true;
                Vector2 dir = Vector2.zero;
                if (dashHasTarget)
                {
                    dir = dashTarget - self.Position;
                }
                else if (keys)
                {
                    dir = keyDir;
                }
                else if (havePointer)
                {
                    dir = pointerArena - self.Position;
                }

                // A zero direction is fine: the sim then falls back to the steering, then the facing.
                control.DashDir = dir;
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

            if (keyDir.sqrMagnitude > 0f)
            {
                // The keys take over until the mouse moves again, so a parked cursor does not pull the egg.
                pointerOn = false;
            }

            if (accepting && keyboard.spaceKey.wasPressedThisFrame)
            {
                LatchDash(false, Vector2.zero);
            }

            if (accepting && keyboard.eKey.wasPressedThisFrame)
            {
                LatchAbility();
            }
        }

        private void ReadMouse(bool accepting)
        {
            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return;
            }

            Vector2 pos = mouse.position.ReadValue();
            if (Time.unscaledTime - lastTouchTime < ViewTuning.TouchPriorityWindow)
            {
                // A touch screen just reported input. Some browsers also fake mouse events after a tap,
                // so ignore the mouse for a moment instead of chasing the last tap.
                mouseKnown = true;
                lastMouse = pos;

                // After a touch the mouse needs fresh movement before it steers again.
                pointerOn = false;
                mouseHudPress = false;
                return;
            }

            if (!mouseKnown)
            {
                // The first reading can be a stale (0,0). Wait for real movement before chasing it.
                mouseKnown = true;
                lastMouse = pos;
            }
            else
            {
                float threshold = ViewTuning.MouseMoveThresholdPx;
                if ((pos - lastMouse).sqrMagnitude > threshold * threshold)
                {
                    pointerOn = true;
                    lastMouse = pos;
                }
            }

            bool inside = pos.x >= 0f && pos.y >= 0f && pos.x <= rig.Camera.pixelWidth && pos.y <= rig.Camera.pixelHeight;
            if (!inside)
            {
                return;
            }

            // A click that starts on a HUD control belongs to that control, and so does the drag that follows it.
            bool overHud = HudInput.Over(pos);
            if (mouse.leftButton.wasPressedThisFrame)
            {
                mouseHudPress = overHud;
            }
            else if (!mouse.leftButton.isPressed)
            {
                mouseHudPress = false;
            }

            if (overHud || mouseHudPress)
            {
                return;
            }

            Vector2 arena;
            bool ok = rig.ScreenToArena(pos, out arena);
            if (accepting && mouse.leftButton.wasPressedThisFrame)
            {
                pointerOn = true;
                LatchDash(ok, arena);
            }

            if (accepting && mouse.rightButton.wasPressedThisFrame)
            {
                LatchAbility();
            }

            if (pointerOn && ok)
            {
                havePointer = true;
                pointerArena = arena;
            }
        }

        private void ReadTouch(bool accepting)
        {
            Touchscreen screen = Touchscreen.current;
            if (screen == null)
            {
                return;
            }

            int touches = screen.touches.Count;

            // Fingers that landed on a HUD control belong to it until they lift.
            for (int i = hudTouchCount - 1; i >= 0; i--)
            {
                if (!IsTouchDown(screen, hudTouches[i]))
                {
                    hudTouches[i] = hudTouches[hudTouchCount - 1];
                    hudTouchCount--;
                }
            }

            for (int i = 0; i < touches; i++)
            {
                TouchControl landed = screen.touches[i];
                if (landed.press.wasPressedThisFrame && HudInput.Over(landed.position.ReadValue()))
                {
                    AddHudTouch(landed.touchId.ReadValue());
                }
            }

            TouchControl primary = screen.primaryTouch;
            Vector2 pos = primary.position.ReadValue();
            Vector2 arena;
            bool ok = rig.ScreenToArena(pos, out arena);

            if (primary.press.isPressed || primary.press.wasPressedThisFrame || primary.press.wasReleasedThisFrame)
            {
                lastTouchTime = Time.unscaledTime;
            }

            if (primary.press.wasPressedThisFrame)
            {
                touchHeld = true;
                touchDownTime = Time.unscaledTime;
                touchDownPos = pos;
                touchHudPress = HudInput.Over(pos);
            }

            if (primary.press.wasReleasedThisFrame && touchHeld)
            {
                touchHeld = false;
                bool quick = Time.unscaledTime - touchDownTime <= ViewTuning.TapMaxSeconds;
                bool still = (pos - touchDownPos).magnitude <= ViewTuning.TapMaxPixels;
                if (accepting && quick && still && !touchHudPress)
                {
                    LatchDash(ok, arena);
                }

                touchHudPress = false;
            }

            // Steer toward a finger that is really down. primaryTouch is not used for this: when its finger
            // lifts while another is still down, it stays pressed at the lifted finger's last position.
            // The primary finger wins while it is down, so a second finger's dash tap does not pull the egg.
            // Fingers on a HUD control do not steer.
            int primaryId = primary.touchId.ReadValue();
            int active = 0;
            TouchControl steering = null;
            for (int i = 0; i < touches; i++)
            {
                TouchControl touch = screen.touches[i];
                int id = touch.touchId.ReadValue();
                if (touch.isInProgress && !IsHudTouch(id))
                {
                    active++;
                    if (steering == null || id == primaryId)
                    {
                        steering = touch;
                    }
                }
            }

            Vector2 steerPoint;
            if (steering != null && rig.ScreenToArena(steering.position.ReadValue(), out steerPoint))
            {
                havePointer = true;
                pointerArena = steerPoint;
            }

            // A second finger dashes toward where it landed.
            if (accepting && active >= 2)
            {
                for (int i = 0; i < touches; i++)
                {
                    TouchControl other = screen.touches[i];
                    int id = other.touchId.ReadValue();
                    if (other.press.wasPressedThisFrame && id != primaryId && !IsHudTouch(id))
                    {
                        Vector2 spot;
                        if (rig.ScreenToArena(other.position.ReadValue(), out spot))
                        {
                            LatchDash(true, spot);
                        }
                    }
                }
            }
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
                LatchDash(false, Vector2.zero);
            }

            if (ability)
            {
                LatchAbility();
            }
        }

        private void LatchDash(bool hasTarget, Vector2 target)
        {
            dashPending = true;
            dashHasTarget = hasTarget;
            dashTarget = target;
            dashPendingTime = Time.unscaledTime;
        }

        private void LatchAbility()
        {
            abilityPending = true;
            abilityPendingTime = Time.unscaledTime;
        }

        private bool IsHudTouch(int id)
        {
            for (int i = 0; i < hudTouchCount; i++)
            {
                if (hudTouches[i] == id)
                {
                    return true;
                }
            }

            return false;
        }

        private void AddHudTouch(int id)
        {
            if (id != 0 && !IsHudTouch(id) && hudTouchCount < MaxHudTouches)
            {
                hudTouches[hudTouchCount] = id;
                hudTouchCount++;
            }
        }

        private static bool IsTouchDown(Touchscreen screen, int id)
        {
            for (int i = 0; i < screen.touches.Count; i++)
            {
                TouchControl touch = screen.touches[i];
                if (touch.isInProgress && touch.touchId.ReadValue() == id)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
