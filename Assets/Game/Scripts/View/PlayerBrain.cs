using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace EasterGame
{
    /// <summary>
    /// The player's input as an egg brain. A mouse cursor or a held finger is chased (the egg eases
    /// off as it arrives), WASD and the arrow keys steer directly. Left click, a tap, a second finger
    /// or Space dashes. Device state is latched in Update, which runs before the game runner, and the
    /// sim reads it in Think (zero, one or several times per frame).
    /// </summary>
    [DefaultExecutionOrder(-100)]
    [DisallowMultipleComponent]
    public sealed class PlayerBrain : MonoBehaviour, IEggBrain
    {
        private CameraRig rig;
        private Vector2 keyDir;
        private bool pointerOn;
        private bool havePointer;
        private Vector2 pointerArena;
        private bool mouseKnown;
        private Vector2 lastMouse;
        private bool touchHeld;
        private float lastTouchTime = -100f;
        private float touchDownTime;
        private Vector2 touchDownPos;
        private bool dashPending;
        private bool dashHasTarget;
        private Vector2 dashTarget;
        private float dashPendingTime;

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
            // so the click that closed a menu or picked an upgrade is not also a dash.
            bool accepting = GameClock.SimRunning && GameClock.RunningFor >= ViewTuning.InputStartDelay;
            havePointer = false;
            ReadKeyboard(accepting);
            ReadTouch(accepting);
            ReadMouse(accepting);

            if (!accepting || (dashPending && Time.unscaledTime - dashPendingTime > ViewTuning.DashLatchSeconds))
            {
                dashPending = false;
            }
        }

        private void OnDisable()
        {
            dashPending = false;
            havePointer = false;
            keyDir = Vector2.zero;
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

            Vector2 arena;
            bool ok = rig.ScreenToArena(pos, out arena);
            if (accepting && mouse.leftButton.wasPressedThisFrame)
            {
                pointerOn = true;
                LatchDash(ok, arena);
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
            }

            if (primary.press.wasReleasedThisFrame && touchHeld)
            {
                touchHeld = false;
                bool quick = Time.unscaledTime - touchDownTime <= ViewTuning.TapMaxSeconds;
                bool still = (pos - touchDownPos).magnitude <= ViewTuning.TapMaxPixels;
                if (accepting && quick && still)
                {
                    LatchDash(ok, arena);
                }
            }

            // Steer toward a finger that is really down. primaryTouch is not used for this: when its finger
            // lifts while another is still down, it stays pressed at the lifted finger's last position.
            // The primary finger wins while it is down, so a second finger's dash tap does not pull the egg.
            int primaryId = primary.touchId.ReadValue();
            int touches = screen.touches.Count;
            int active = 0;
            TouchControl steering = null;
            for (int i = 0; i < touches; i++)
            {
                TouchControl touch = screen.touches[i];
                if (touch.isInProgress)
                {
                    active++;
                    if (steering == null || touch.touchId.ReadValue() == primaryId)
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
                    if (other.press.wasPressedThisFrame && other.touchId.ReadValue() != primaryId)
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

        private void LatchDash(bool hasTarget, Vector2 target)
        {
            dashPending = true;
            dashHasTarget = hasTarget;
            dashTarget = target;
            dashPendingTime = Time.unscaledTime;
        }
    }
}
