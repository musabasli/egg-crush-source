using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// The math behind the spin effect, kept free of scene objects so the tests can check it:
    /// how strong each of the three stages (slow, fast, dash) is for a given speed.
    /// </summary>
    public static class SpinMath
    {
        /// <summary>0 at rest, 1 from SpinSlowFullSpeed up: how much of the slow stage shows.</summary>
        public static float SlowRamp(float speed)
        {
            return ViewEase.Smooth(0f, ViewTuning.SpinSlowFullSpeed, speed);
        }

        /// <summary>0 below SpinFastFrom, 1 from SpinFastFull up: how much of the fast stage shows.</summary>
        public static float FastTarget(float speed)
        {
            return ViewEase.Smooth(ViewTuning.SpinFastFrom, ViewTuning.SpinFastFull, speed);
        }

        /// <summary>1 while dashing or flying, and when moving faster than SpinDashSpeed (a hard knock), else 0.</summary>
        public static float DashTarget(bool dashing, bool launched, float speed)
        {
            return dashing || launched || speed >= ViewTuning.SpinDashSpeed ? 1f : 0f;
        }

        /// <summary>Moves a stage level toward its target: quickly up, more slowly down. Does nothing when time stands still.</summary>
        public static float Follow(float level, float target, float dt)
        {
            float rate = target > level ? ViewTuning.SpinLevelRise : ViewTuning.SpinLevelFall;
            return ViewEase.Damp(level, target, rate, dt);
        }

        /// <summary>The blurred shell pattern switch. It turns on above SpinBlurOn and off below SpinBlurOff, so it cannot flicker.</summary>
        public static bool BlurState(bool current, float fastLevel)
        {
            return current ? fastLevel > ViewTuning.SpinBlurOff : fastLevel > ViewTuning.SpinBlurOn;
        }

        /// <summary>The yaw in degrees that turns a frame's local X axis onto a direction on the arena plane.</summary>
        public static float YawOf(Vector2 direction)
        {
            return Mathf.Atan2(-direction.y, direction.x) * Mathf.Rad2Deg;
        }
    }

    /// <summary>One place and orientation of an egg's body, for the afterimages.</summary>
    public struct PoseSample
    {
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;

        public static PoseSample Lerp(PoseSample a, PoseSample b, float t)
        {
            PoseSample r;
            r.Position = Vector3.Lerp(a.Position, b.Position, t);
            r.Rotation = Quaternion.Slerp(a.Rotation, b.Rotation, t);
            r.Scale = Vector3.Lerp(a.Scale, b.Scale, t);
            return r;
        }
    }

    /// <summary>
    /// A short ring of past poses, taken at a fixed step of game time. Lagged(k) is where the egg was k steps ago,
    /// blended between two samples so it moves smoothly at any frame rate. Nothing here allocates after the constructor.
    /// </summary>
    public sealed class PoseHistory
    {
        private readonly PoseSample[] samples;
        private int newest;
        private float age;
        private float step = 1f;

        public PoseHistory(int capacity)
        {
            samples = new PoseSample[Mathf.Max(3, capacity)];
        }

        /// <summary>Forget the past: every sample becomes this pose.</summary>
        public void Fill(PoseSample pose)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = pose;
            }

            newest = 0;
            age = 0f;
        }

        /// <summary>
        /// A frame of dt seconds went by while the pose moved from previous to current: take a sample for every
        /// whole step that fell inside it, each at its own point on the way.
        /// </summary>
        public void Advance(float dt, PoseSample previous, PoseSample current, float stepSeconds)
        {
            step = Mathf.Max(0.001f, stepSeconds);
            if (dt <= 0f)
            {
                return;
            }

            float t = step - age;
            int guard = samples.Length;
            while (t <= dt && guard-- > 0)
            {
                newest = (newest + 1) % samples.Length;
                samples[newest] = PoseSample.Lerp(previous, current, t / dt);
                t += step;
            }

            age = guard > 0 ? dt - (t - step) : 0f;
        }

        /// <summary>Where the egg was this many steps ago (1 or more, at most capacity minus 1).</summary>
        public PoseSample Lagged(int steps)
        {
            int k = Mathf.Clamp(steps, 1, samples.Length - 1);
            int older = (newest - k + samples.Length * 2) % samples.Length;
            int newer = (newest - k + 1 + samples.Length * 2) % samples.Length;
            return PoseSample.Lerp(samples[older], samples[newer], Mathf.Clamp01(age / step));
        }
    }

    /// <summary>
    /// The sparkles that fly off a fast egg: one small shared pool for every egg, drawn as camera-facing
    /// four-point stars in the pastel ribbon colors. A ring buffer, so a busy moment recycles the oldest.
    /// </summary>
    public sealed class SparkField
    {
        private sealed class Item
        {
            public Transform T;
            public MeshRenderer R;
            public bool Active;
            public Vector3 Pos;
            public Vector3 Vel;
            public float Age;
            public float Life;
            public float Size;
            public float Roll;
            public float RollSpeed;
        }

        private readonly ViewAssets assets;
        private readonly Item[] items;
        private int next;

        public SparkField(Transform parent, ViewAssets assets)
        {
            this.assets = assets;
            Transform holder = ViewAssets.NewChild(parent, "Sparkles");
            items = new Item[Mathf.Max(1, ViewTuning.SparkFieldSize)];
            for (int i = 0; i < items.Length; i++)
            {
                Item it = new Item();
                it.T = ViewAssets.NewChild(holder, "Sparkle");
                it.R = ViewAssets.AddMesh(it.T, assets.TwinkleMesh, assets.TwinkleMats[0]);
                it.R.enabled = false;
                items[i] = it;
            }
        }

        /// <summary>Live sparkles right now (for the tests).</summary>
        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < items.Length; i++)
                {
                    if (items[i].Active)
                    {
                        count++;
                    }
                }

                return count;
            }
        }

        /// <summary>The most sparkles that can exist at once.</summary>
        public int Capacity
        {
            get { return items.Length; }
        }

        public void Emit(Vector3 pos, Vector3 vel, float size, float life, float roll, int colorIndex)
        {
            next = (next + 1) % items.Length;
            Item it = items[next];
            it.Active = true;
            it.Pos = pos;
            it.Vel = vel;
            it.Age = 0f;
            it.Life = Mathf.Max(0.05f, life);
            it.Size = size;
            it.Roll = roll;
            it.RollSpeed = (colorIndex & 1) == 0 ? ViewTuning.TwinkleRoll : -ViewTuning.TwinkleRoll;
            it.R.sharedMaterial = assets.TwinkleMats[Mathf.Abs(colorIndex) % assets.TwinkleMats.Length];
            it.T.SetPositionAndRotation(pos, Quaternion.identity);
            it.T.localScale = Vector3.zero;
            it.R.enabled = true;
        }

        public void Clear()
        {
            for (int i = 0; i < items.Length; i++)
            {
                items[i].Active = false;
                items[i].R.enabled = false;
            }
        }

        /// <summary>Move every live sparkle. dt is game time, so sparkles freeze with the game.</summary>
        public void Tick(float dt, Quaternion cameraRotation)
        {
            for (int i = 0; i < items.Length; i++)
            {
                Item it = items[i];
                if (!it.Active)
                {
                    continue;
                }

                it.Age += dt;
                if (it.Age >= it.Life)
                {
                    it.Active = false;
                    it.R.enabled = false;
                    continue;
                }

                it.Vel *= Mathf.Exp(-ViewTuning.TwinkleDrag * dt);
                it.Vel.y += ViewTuning.TwinkleRise * dt;
                it.Pos += it.Vel * dt;
                it.Roll += it.RollSpeed * dt;
                float s = it.Size * Mathf.Sin(Mathf.PI * it.Age / it.Life);
                it.T.SetPositionAndRotation(it.Pos, cameraRotation * Quaternion.AngleAxis(it.Roll, Vector3.forward));
                it.T.localScale = new Vector3(s, s, s);
            }
        }
    }

    /// <summary>What the spin effect needs to know about one egg, each frame.</summary>
    public struct SpinInput
    {
        public Egg Egg;
        public bool IsPlayer;
        public Color Tint;
        /// <summary>Game time of this frame (zero in hit-stop and pause).</summary>
        public float Dt;
        public float Speed;
        /// <summary>The egg's velocity on the arena plane.</summary>
        public Vector2 Velocity;
        /// <summary>The egg's drawn position on the arena plane, and the floor height and direction there.</summary>
        public Vector2 Position;
        public float FloorY;
        public Vector3 FloorNormal;
        /// <summary>The egg view's root: where the egg stands (already lifted), how it is turned, and its size.</summary>
        public Vector3 RootPosition;
        public Quaternion RootRotation;
        public float Size;
        /// <summary>The frame's yaw (degrees) and scale: the squash and stretch axes.</summary>
        public float SquashYaw;
        public Vector3 FrameScale;
        /// <summary>+1 or -1: the egg's spin direction.</summary>
        public float SpinSign;
    }

    /// <summary>
    /// The spin effect of one egg, in three stages that grow with its speed (see concept art 14):
    /// slow (two thin white ribbons round the lower body and a faint ring on the floor), fast (pastel rainbow ribbons
    /// spiraling over the egg, a rainbow ring, sparkles, and the shell pattern blurred into streaks) and dash
    /// (a comet trail of ribbons and three fading afterimages, with sparks thrown off the base).
    /// The player gets all of it, enemies a lighter version. At most eight renderers per egg, all made once.
    /// </summary>
    public sealed class SpinFx
    {
        private sealed class Part
        {
            public Transform T;
            public MeshRenderer R;
            public Material M;
            private const float MinAlpha = 0.02f;
            private const float AlphaSteps = 48f;
            private float shownAlpha = -1f;
            private Color shownTint = Palette.Neutral;
            private bool shown;

            /// <summary>Show with this alpha and tint, or hide when it is nearly clear. Only touches the material when the look changes.</summary>
            public void Apply(float alpha, Color tint)
            {
                bool on = alpha > MinAlpha;
                if (on != shown)
                {
                    shown = on;
                    R.enabled = on;
                }

                if (!on)
                {
                    return;
                }

                float q = Mathf.Round(Mathf.Clamp01(alpha) * AlphaSteps) / AlphaSteps;
                if (q != shownAlpha || tint != shownTint)
                {
                    shownAlpha = q;
                    shownTint = tint;
                    GameMaterials.SetColor(M, Palette.WithAlpha(tint, q));
                }
            }

            public void Hide()
            {
                if (shown)
                {
                    shown = false;
                    R.enabled = false;
                }
            }
        }

        private readonly Part slowRibbons;
        private readonly Part fastRibbons;
        private readonly Part slowRing;
        private readonly Part fastRing;
        private readonly Part trail;
        private readonly Part[] ghosts;
        private readonly PoseHistory history;
        private readonly SparkField sparks;
        private readonly CrushFx fx;

        private ViewRng rng = new ViewRng(2468u);
        private float slowLevel;
        private float fastLevel;
        private float dashLevel;
        private bool blur;
        private float slowSpin;
        private float fastSpin;
        private float ringSpin;
        private float time;
        private float trailYaw;
        private float sparkleDebt;
        private float dashSparkTimer;
        private bool ghostsLive;
        private bool havePrevious;
        private PoseSample previous;
        private Color ghostTint = Palette.Neutral;

        public SpinFx(ViewAssets assets, Transform container, Transform frame, SparkField sparks, CrushFx fx)
        {
            this.sparks = sparks;
            this.fx = fx;

            slowRibbons = MakePart(frame, "SlowRibbons", assets.SlowRibbonMesh, assets.NewFx(assets.RibbonWhiteTexture, FxQueue.Ribbon, true));
            fastRibbons = MakePart(frame, "FastRibbons", assets.FastRibbonMesh, assets.NewFx(assets.RibbonRainbowTexture, FxQueue.Ribbon, true));
            slowRing = MakePart(container, "SlowRing", assets.SpinRingMesh, assets.NewFx(assets.RingGlowTexture, FxQueue.Ring, false));
            fastRing = MakePart(container, "FastRing", assets.SpinRingMesh, assets.NewFx(assets.RingRainbowTexture, FxQueue.Ring, false));
            trail = MakePart(container, "Trail", assets.TrailMesh, assets.NewFx(assets.RibbonRainbowTexture, FxQueue.Trail, true));
            ghosts = new Part[ViewTuning.AfterimageCount];
            for (int i = 0; i < ghosts.Length; i++)
            {
                ghosts[i] = MakePart(container, "Afterimage" + i, assets.EggMesh, assets.NewFx(null, FxQueue.Ghost, false));
            }

            history = new PoseHistory(ghosts.Length + 2);
        }

        /// <summary>How far the fast stage is (0..1). The egg wears its blurred shell while this is high.</summary>
        public float FastLevel
        {
            get { return fastLevel; }
        }

        /// <summary>How far the dash stage is (0..1). The egg leans into the dash by this much.</summary>
        public float DashLevel
        {
            get { return dashLevel; }
        }

        /// <summary>True while the shell should wear its blurred pattern: spinning fast, but not in a dash (there the pattern is sharp again).</summary>
        public bool Blur
        {
            get { return blur && dashLevel < ViewTuning.SpinDashSharp; }
        }

        /// <summary>A new egg took this view: forget the old one and hide everything.</summary>
        public void Reset()
        {
            slowLevel = 0f;
            fastLevel = 0f;
            dashLevel = 0f;
            blur = false;
            sparkleDebt = 0f;
            dashSparkTimer = 0f;
            ghostsLive = false;
            havePrevious = false;
            HideAll();
        }

        /// <summary>The view was put back in the pool.</summary>
        public void HideAll()
        {
            slowRibbons.Hide();
            fastRibbons.Hide();
            slowRing.Hide();
            fastRing.Hide();
            trail.Hide();
            for (int i = 0; i < ghosts.Length; i++)
            {
                ghosts[i].Hide();
            }
        }

        /// <summary>The egg's shell changed color: the afterimages wear its blurred pattern (or its plain color).</summary>
        public void SetLook(BodyLook look)
        {
            Texture tex = look.BlurTexture;
            ghostTint = tex != null ? Palette.Neutral : look.Tint;
            for (int i = 0; i < ghosts.Length; i++)
            {
                GameMaterials.SetTexture(ghosts[i].M, tex);
            }
        }

        /// <summary>Update every part of the effect for one frame.</summary>
        public void Tick(ref SpinInput s)
        {
            Egg e = s.Egg;
            float dt = s.Dt;
            bool player = s.IsPlayer;
            float lighter = player ? 1f : ViewTuning.SpinEnemyScale;
            float speed = s.Speed;

            float dashTarget = SpinMath.DashTarget(e.IsDashing, e.IsLaunched, speed);
            slowLevel = SpinMath.Follow(slowLevel, SpinMath.SlowRamp(speed), dt);
            fastLevel = SpinMath.Follow(fastLevel, SpinMath.FastTarget(speed) * (e.IsStunned ? ViewTuning.SpinStunScale : 1f), dt);
            dashLevel = SpinMath.Follow(dashLevel, dashTarget, dt);
            blur = SpinMath.BlurState(blur, fastLevel);

            time += dt;
            float perSpeed = ViewTuning.RibbonSpinPerSpeed * speed;
            slowSpin = Mathf.Repeat(slowSpin + (ViewTuning.SlowRibbonSpin + perSpeed) * dt, 360f);
            fastSpin = Mathf.Repeat(fastSpin + (ViewTuning.FastRibbonSpin + perSpeed) * dt, 360f);
            ringSpin = Mathf.Repeat(ringSpin + (ViewTuning.RingSpin + perSpeed) * dt, 360f);

            Color soft = Palette.Mix(Palette.Neutral, s.Tint, ViewTuning.SpinTintMix);
            TickRibbons(ref s, lighter, soft);
            TickRings(ref s, lighter, soft);
            TickDash(ref s, dashTarget, lighter);
            TickSparkles(ref s);
        }

        private void TickRibbons(ref SpinInput s, float lighter, Color soft)
        {
            float yaw = s.SquashYaw;
            float idle = Mathf.Lerp(ViewTuning.SpinIdleAlpha, 1f, slowLevel);
            float slowAlpha = idle * ViewTuning.SlowRibbonAlpha * lighter * (1f - fastLevel) * (1f - ViewTuning.SpinSlowDashFade * dashLevel);
            if (slowAlpha > 0.02f)
            {
                slowRibbons.T.localRotation = Quaternion.Euler(0f, s.SpinSign * slowSpin - yaw, 0f);
                slowRibbons.T.localScale = new Vector3(s.SpinSign, 1f, 1f);
            }

            slowRibbons.Apply(slowAlpha, soft);

            float fastAlpha = fastLevel * ViewTuning.FastRibbonAlpha * lighter * (1f - ViewTuning.DashRibbonFade * dashLevel);
            if (fastAlpha > 0.02f)
            {
                fastRibbons.T.localRotation = Quaternion.Euler(0f, s.SpinSign * fastSpin - yaw, 0f);
                fastRibbons.T.localScale = new Vector3(s.SpinSign, 1f, 1f);
            }

            fastRibbons.Apply(fastAlpha, Palette.Neutral);
        }

        private void TickRings(ref SpinInput s, float lighter, Color soft)
        {
            Vector3 ground = new Vector3(s.Position.x, s.FloorY + ViewTuning.SpinRingLift, s.Position.y);
            Quaternion floor = Quaternion.FromToRotation(Vector3.up, s.FloorNormal);
            float size = s.Size * ViewTuning.SpinRingScale * (1f + ViewTuning.SpinRingPulse * Mathf.Sin(time * ViewTuning.SpinRingPulseRate));

            float slowAlpha = Mathf.Lerp(ViewTuning.SpinRingIdleAlpha, ViewTuning.SpinRingMoveAlpha, slowLevel) * lighter * (1f - fastLevel);
            if (slowAlpha > 0.02f)
            {
                slowRing.T.SetPositionAndRotation(ground, floor * Quaternion.Euler(0f, s.SpinSign * ringSpin, 0f));
                slowRing.T.localScale = new Vector3(size, 1f, size);
            }

            slowRing.Apply(slowAlpha, soft);

            float fastAlpha = fastLevel * ViewTuning.FastRingAlpha * lighter;
            if (fastAlpha > 0.02f)
            {
                fastRing.T.SetPositionAndRotation(ground, floor * Quaternion.Euler(0f, -s.SpinSign * ringSpin * ViewTuning.FastRingSpinMult, 0f));
                float big = size * ViewTuning.SpinRingFastBoost;
                fastRing.T.localScale = new Vector3(big, 1f, big);
            }

            fastRing.Apply(fastAlpha, Palette.Neutral);
        }

        private void TickDash(ref SpinInput s, float dashTarget, float lighter)
        {
            float dt = s.Dt;
            bool player = s.IsPlayer;
            if (s.Speed > ViewTuning.TrailMinSpeed)
            {
                trailYaw = SpinMath.YawOf(s.Velocity);
            }

            // The comet trail: ribbons wound round the line of travel, from the egg's middle backward.
            float trailAlpha = dashLevel * ViewTuning.TrailAlpha * lighter;
            if (trailAlpha > 0.02f)
            {
                float length = s.Size * ViewTuning.TrailLength * Mathf.Lerp(ViewTuning.TrailMinLength, 1f, dashLevel) * (player ? 1f : ViewTuning.TrailEnemyLength);
                Vector3 at = new Vector3(s.Position.x, s.FloorY + s.Size * ViewTuning.TrailHeight, s.Position.y);
                trail.T.SetPositionAndRotation(at, Quaternion.Euler(0f, trailYaw, 0f) * Quaternion.Euler(0f, 0f, 90f));
                trail.T.localScale = new Vector3(s.Size, length, s.Size);
            }

            trail.Apply(trailAlpha, Palette.Neutral);

            // The afterimages: where the body was a few steps ago. They stay where they were once the dash ends, and fade.
            PoseSample now;
            now.Position = s.RootPosition;
            now.Rotation = s.RootRotation * Quaternion.Euler(0f, s.SquashYaw, 0f);
            now.Scale = s.FrameScale * s.Size;
            if (dashTarget > 0f)
            {
                if (!ghostsLive || !havePrevious)
                {
                    history.Fill(now);
                    ghostsLive = true;
                }
                else
                {
                    history.Advance(dt, previous, now, ViewTuning.AfterimageGap);
                }
            }
            else
            {
                ghostsLive = false;
            }

            previous = now;
            havePrevious = true;

            int count = player ? ghosts.Length : Mathf.Min(1, ghosts.Length);
            for (int i = 0; i < ghosts.Length; i++)
            {
                float alpha = i < count ? dashLevel * ViewTuning.AfterimageAlpha * lighter * Mathf.Pow(ViewTuning.AfterimageFalloff, i) : 0f;
                if (alpha > 0.02f)
                {
                    PoseSample p = history.Lagged(i + 1);
                    ghosts[i].T.SetPositionAndRotation(p.Position, p.Rotation);
                    ghosts[i].T.localScale = p.Scale * (1f - ViewTuning.AfterimageShrink * (i + 1));
                }

                ghosts[i].Apply(alpha, ghostTint);
            }

            // Sparks thrown off the base, backward along the floor.
            if (dashTarget > 0f && s.Speed > ViewTuning.TrailMinSpeed && fx != null)
            {
                dashSparkTimer -= dt;
                if (dashSparkTimer <= 0f)
                {
                    dashSparkTimer = ViewTuning.DashSparkInterval;
                    Vector2 back = -s.Velocity / s.Speed;
                    fx.DashSparks(s.Position, back, s.Size, ViewTuning.DashSparkCount);
                }
            }
        }

        private void TickSparkles(ref SpinInput s)
        {
            if (!s.IsPlayer || sparks == null)
            {
                return;
            }

            float rate = fastLevel * ViewTuning.SparkleRateFast + dashLevel * ViewTuning.SparkleRateDash;
            sparkleDebt = Mathf.Min(sparkleDebt + rate * s.Dt, ViewTuning.SparkleBurstCap);
            while (sparkleDebt >= 1f)
            {
                sparkleDebt -= 1f;
                float ang = rng.Range(0f, Mathf.PI * 2f);
                Vector3 outward = new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                Vector3 at = s.RootPosition + outward * (s.Size * rng.Range(ViewTuning.TwinkleRadiusMin, ViewTuning.TwinkleRadiusMax))
                    + Vector3.up * (s.Size * rng.Range(ViewTuning.TwinkleHeightMin, ViewTuning.TwinkleHeightMax));
                Vector3 vel = outward * rng.Range(ViewTuning.TwinkleSpeedMin, ViewTuning.TwinkleSpeedMax);
                vel.x += s.Velocity.x * ViewTuning.TwinkleInherit;
                vel.z += s.Velocity.y * ViewTuning.TwinkleInherit;
                sparks.Emit(at, vel, s.Size * rng.Range(ViewTuning.TwinkleSizeMin, ViewTuning.TwinkleSizeMax),
                    rng.Range(ViewTuning.TwinkleLifeMin, ViewTuning.TwinkleLifeMax), rng.Range(0f, 360f), (int)(rng.Next() * 6f));
            }
        }

        private static Part MakePart(Transform parent, string name, Mesh mesh, Material material)
        {
            Part p = new Part();
            p.T = ViewAssets.NewChild(parent, name);
            p.R = ViewAssets.AddMesh(p.T, mesh, material);
            p.R.enabled = false;
            p.M = material;
            return p;
        }
    }
}
