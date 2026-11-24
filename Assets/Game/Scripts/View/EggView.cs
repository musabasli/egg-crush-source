using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// The picture of one egg: a spinning, wobbling, leaning egg-on-a-peg with a painted face that
    /// stays turned toward the camera while the shell spins, cracks that grow as the shell drops,
    /// squash and stretch, a white hit flash, a blob shadow and the charger's warning lane.
    /// Views are pooled: Bind attaches one to an egg, Release puts it back.
    /// </summary>
    public sealed class EggView
    {
        private readonly ViewAssets assets;
        private readonly ArenaView arena;
        private readonly CrushFx fx;
        private readonly IArenaSim sim;
        private readonly GameObject container;
        private readonly Transform root;
        private readonly Transform frame;
        private readonly Transform body;
        private readonly Transform face;
        private readonly Transform shadow;
        private readonly Transform lane;
        private readonly Transform ribbon;
        private readonly Transform halo;
        private readonly Transform[] haloStars = new Transform[3];
        private readonly MeshRenderer[] haloRenderers = new MeshRenderer[3];
        private readonly MeshRenderer bodyRenderer;
        private readonly MeshRenderer crackRenderer;
        private readonly MeshRenderer faceRenderer;
        private readonly MeshRenderer laneRenderer;
        private readonly MeshRenderer ribbonRenderer;
        private readonly Material laneMaterial;
        private readonly Material ribbonMaterial;

        private Material bodyMat;
        private Material currentBody;
        private Color boundTint;
        private bool tintBound;
        private float animTime;
        private float spin;
        private float wobblePhase;
        private float visualRadius;
        private float lastRadius;
        private Spring pop;
        private Spring squash;
        private float squashYaw;
        private float hitHold;
        private float flashTimer;
        private float painTimer;
        private float dustTimer;
        private float faceYaw = 180f;
        private Vector2 lean;
        private Vector2 aim = new Vector2(0f, 1f);
        private int crackStage = -1;
        private int faceIndex = -1;
        private bool laneShown;
        private bool ribbonShown;
        private bool haloShown;
        private float ribbonSpin;

        public EggView(Transform parent, ViewAssets assets, ArenaView arena, CrushFx fx, IArenaSim sim)
        {
            this.assets = assets;
            this.arena = arena;
            this.fx = fx;
            this.sim = sim;

            container = new GameObject("EggView");
            container.transform.SetParent(parent, false);

            // root: position, tilt and size. frame: squash and stretch. body: the spinning shell.
            root = ViewAssets.NewChild(container.transform, "Root");
            frame = ViewAssets.NewChild(root, "Frame");
            body = ViewAssets.NewChild(frame, "Body");
            bodyRenderer = ViewAssets.AddMesh(body, assets.EggMesh, assets.FlashWhite);

            Transform cracks = ViewAssets.NewChild(body, "Cracks");
            cracks.localScale = new Vector3(ViewTuning.CrackInflate, ViewTuning.CrackInflate, ViewTuning.CrackInflate);
            crackRenderer = ViewAssets.AddMesh(cracks, assets.EggMesh, assets.Cracks[0]);
            crackRenderer.enabled = false;

            face = ViewAssets.NewChild(frame, "Face");
            faceRenderer = ViewAssets.AddMesh(face, assets.FaceMesh, assets.Faces[0]);

            // The spin streaks: a translucent band round the lower body that turns faster than the shell.
            ribbon = ViewAssets.NewChild(frame, "Ribbon");
            ribbonMaterial = GameMaterials.Create(GameMaterials.UnlitTransparent, Palette.Neutral, assets.StreakTexture);
            ribbonMaterial.renderQueue = 3003;
            ribbonMaterial.SetFloat("_Cull", 0f);
            assets.Own(ribbonMaterial);
            ribbonRenderer = ViewAssets.AddMesh(ribbon, assets.RibbonMesh, ribbonMaterial);
            ribbonRenderer.enabled = false;

            // Dizzy stars that circle the top of a nearly crushed or stunned egg.
            halo = ViewAssets.NewChild(container.transform, "Halo");
            for (int i = 0; i < haloStars.Length; i++)
            {
                haloStars[i] = ViewAssets.NewChild(halo, "Star");
                haloRenderers[i] = ViewAssets.AddMesh(haloStars[i], assets.StarMesh, assets.StarYellow);
                haloRenderers[i].enabled = false;
            }

            shadow = ViewAssets.NewChild(container.transform, "Shadow");
            ViewAssets.AddMesh(shadow, assets.BlobMesh, assets.Shadow);

            laneMaterial = GameMaterials.Create(GameMaterials.UnlitTransparent, Palette.Neutral, assets.LaneTexture);
            laneMaterial.renderQueue = 3001;
            assets.Own(laneMaterial);
            lane = ViewAssets.NewChild(container.transform, "Lane");
            laneRenderer = ViewAssets.AddMesh(lane, assets.LaneMesh, laneMaterial);
            laneRenderer.enabled = false;

            container.SetActive(false);
        }

        /// <summary>The egg this view shows, or null while it sits in the pool.</summary>
        public Egg Egg { get; private set; }

        public void Bind(Egg egg)
        {
            Egg = egg;
            container.SetActive(true);
            animTime = 0f;
            spin = egg.Id * 47f;
            wobblePhase = egg.Id * 1.3f;
            visualRadius = egg.Stats.Radius;
            lastRadius = egg.Stats.Radius;
            pop = new Spring(0f);
            squash = new Spring(0f);
            squashYaw = 0f;
            hitHold = 0f;
            flashTimer = 0f;
            painTimer = 0f;
            dustTimer = 0f;
            faceYaw = 180f;
            lean = Vector2.zero;
            aim = egg.Facing;
            crackStage = -1;
            faceIndex = -1;
            currentBody = null;
            tintBound = false;
            laneShown = false;
            laneRenderer.enabled = false;
            crackRenderer.enabled = false;
            ribbonShown = false;
            ribbonRenderer.enabled = false;
            haloShown = false;
            for (int i = 0; i < haloRenderers.Length; i++)
            {
                haloRenderers[i].enabled = false;
            }
        }

        public void Release()
        {
            Egg = null;
            container.SetActive(false);
        }

        /// <summary>The egg was hit (or bumped). The normal is the line of contact; it squashes along it.</summary>
        public void OnHit(Vector2 normal, float intensity, bool damaged)
        {
            float it = Mathf.Clamp01(intensity);
            squashYaw = YawOf(normal);
            squash.Value = -Mathf.Lerp(ViewTuning.SquashMin, ViewTuning.SquashMax, it);
            squash.Velocity = 0f;
            hitHold = ViewTuning.HitHoldSeconds;
            if (damaged)
            {
                flashTimer = ViewTuning.FlashSeconds;
                painTimer = ViewTuning.PainSeconds;
            }
        }

        /// <summary>The egg started a dash: stretch out along it.</summary>
        public void OnDash(Vector2 direction)
        {
            squashYaw = YawOf(direction);
            squash.Value = ViewTuning.DashKickStretch;
            squash.Velocity = 0f;
            hitHold = 0f;
            dustTimer = 0f;
        }

        /// <summary>A little happy pop (healed, launched).</summary>
        public void Pulse(float strength)
        {
            pop.Velocity += ViewTuning.PulseKick * strength;
        }

        /// <summary>Update the picture. Call once per frame, after the sim has advanced.</summary>
        public void Sync(float alpha, float dt, float udt, Quaternion cameraRotation)
        {
            Egg e = Egg;
            if (e == null)
            {
                return;
            }

            animTime += dt;
            flashTimer -= udt;
            painTimer -= udt;
            hitHold -= udt;
            if (!tintBound || e.Tint != boundTint)
            {
                ApplyTint(e);
            }

            Vector2 p = e.RenderPosition(alpha);
            Vector2 vel = e.Velocity;
            float speed = vel.magnitude;
            float shell = e.ShellFraction;
            float low = 1f - shell;
            float windup = e.Control.Windup;
            float floorY = arena.HeightAt(p);

            // Size follows the stats (upgrades make eggs bigger) and pops when it grows.
            float radius = e.Stats.Radius;
            if (radius - lastRadius > 0.001f)
            {
                pop.Velocity += ViewTuning.GrowPopKick;
            }

            lastRadius = radius;
            visualRadius = ViewEase.Damp(visualRadius, radius, ViewTuning.RadiusFollow, udt);
            pop.Step(1f, ViewTuning.PopStiffness, ViewTuning.PopDamping, udt);

            // Spin: faster when the egg moves. Wobble: bigger and quicker as the shell drops.
            spin += e.SpinDir * (ViewTuning.SpinBase + ViewTuning.SpinPerSpeed * speed) * dt;
            if (spin > 360f || spin < -360f)
            {
                spin = Mathf.Repeat(spin, 360f);
            }

            float wobbleAmp = Mathf.Lerp(ViewTuning.WobbleMinDeg, ViewTuning.WobbleMaxDeg, low * low);
            if (e.IsStunned)
            {
                wobbleAmp *= ViewTuning.StunWobbleMult;
            }

            wobblePhase += (ViewTuning.WobbleFreqMin + low * ViewTuning.WobbleFreqExtra) * Mathf.PI * 2f * dt;
            Quaternion wobble = Quaternion.AngleAxis(wobbleAmp, new Vector3(Mathf.Cos(wobblePhase), 0f, Mathf.Sin(wobblePhase)));

            // Lean into the direction of travel, like a top that is being pushed.
            Vector2 leanTarget = Vector2.zero;
            if (speed > 0.05f)
            {
                leanTarget = (vel / speed) * (ViewTuning.LeanMaxDeg * Mathf.Clamp01(speed / ViewTuning.LeanSpeedRef));
            }

            lean = Vector2.Lerp(lean, leanTarget, 1f - Mathf.Exp(-ViewTuning.LeanFollow * udt));
            Quaternion leanRot = Quaternion.identity;
            float leanAngle = lean.magnitude;
            if (leanAngle > 0.01f)
            {
                Vector2 d = lean / leanAngle;
                leanRot = Quaternion.AngleAxis(leanAngle, new Vector3(d.y, 0f, -d.x));
            }

            if (windup > ViewTuning.WindupMin)
            {
                UpdateAim(e, windup);
            }

            // Squash and stretch: a spring toward the resting shape, with a target while winding up or dashing.
            float squashTarget = 0f;
            if (hitHold <= 0f)
            {
                if (windup > ViewTuning.WindupMin)
                {
                    squashTarget = -ViewTuning.WindupSquash * windup;
                    squashYaw = YawOf(aim);
                }
                else if (e.IsDashing || e.IsLaunched)
                {
                    squashTarget = ViewTuning.DashStretch;
                    squashYaw = Mathf.LerpAngle(squashYaw, YawOf(speed > 0.5f ? vel : e.Facing), ViewTuning.DashYawBlend);
                }
            }

            squash.Step(squashTarget, ViewTuning.SquashStiffness, ViewTuning.SquashDamping, udt);
            float a = Mathf.Clamp(squash.Value, -ViewTuning.SquashClamp, ViewTuning.SquashClamp);
            float breathe = 1f + Mathf.Sin(animTime * Mathf.PI) * ViewTuning.Breathe;
            float across = 1f - a * ViewTuning.SquashVolume;

            // Place everything.
            Vector3 pos = SimMath.ToWorld(p, floorY);
            if (windup > ViewTuning.WindupMin)
            {
                float jitter = ViewTuning.WindupJitter * windup;
                pos.x += Mathf.Sin(animTime * ViewTuning.WindupJitterHzX) * jitter;
                pos.z += Mathf.Cos(animTime * ViewTuning.WindupJitterHzZ) * jitter;
            }

            float size = visualRadius * Mathf.Max(0f, pop.Value);
            root.position = pos;
            root.rotation = Quaternion.Euler(ViewTuning.ViewTiltDeg, 0f, 0f)
                * Quaternion.FromToRotation(Vector3.up, arena.NormalAt(p))
                * leanRot
                * wobble;
            root.localScale = new Vector3(size, size, size);
            frame.localRotation = Quaternion.Euler(0f, squashYaw, 0f);
            frame.localScale = new Vector3(1f + a, across * breathe, across);
            body.localRotation = Quaternion.Euler(0f, spin - squashYaw, 0f);

            UpdateFace(e, vel, speed, shell, windup, udt);
            UpdateLook(e, shell, windup);
            UpdateRibbon(e, speed, dt);
            UpdateHalo(e, shell, size, pos, cameraRotation);
            UpdateShadow(p, floorY, size);
            UpdateLane(e, p, floorY, windup);

            // Dust behind a dashing or flying egg.
            if ((e.IsDashing || e.IsLaunched) && speed > ViewTuning.DustMinSpeed)
            {
                dustTimer -= dt;
                if (dustTimer <= 0f)
                {
                    dustTimer = ViewTuning.DustInterval;
                    Vector2 back = vel / speed;
                    fx.Dust(p - back * (visualRadius * ViewTuning.DustOffset), back, visualRadius);
                }
            }
        }

        private void UpdateFace(Egg e, Vector2 vel, float speed, float shell, float windup, float udt)
        {
            // The face looks where the egg is going, but never turns away from the camera.
            float wanted = 180f;
            if (speed > ViewTuning.FaceLookMinSpeed)
            {
                float travelYaw = Mathf.Atan2(vel.x, vel.y) * Mathf.Rad2Deg;
                float delta = Mathf.DeltaAngle(180f, travelYaw);
                float amount = Mathf.Clamp01(speed / ViewTuning.FaceLookSpeedRef);
                wanted = 180f + Mathf.Clamp(delta, -ViewTuning.FaceYawClamp, ViewTuning.FaceYawClamp) * amount;
            }

            faceYaw = Mathf.LerpAngle(faceYaw, wanted, 1f - Mathf.Exp(-ViewTuning.FaceFollow * udt));
            face.localRotation = Quaternion.Euler(0f, faceYaw - squashYaw, 0f);

            FaceKind kind;
            if (painTimer > 0f)
            {
                kind = FaceKind.Pain;
            }
            else if (e.IsStunned || shell < ViewTuning.DizzyBelow)
            {
                kind = FaceKind.Dizzy;
            }
            else if (shell < ViewTuning.HurtBelow)
            {
                kind = FaceKind.Hurt;
            }
            else if (e.Team != Team.Player || e.IsDashing || windup > ViewTuning.WindupMin)
            {
                kind = FaceKind.Angry;
            }
            else
            {
                kind = FaceKind.Happy;
            }

            if ((int)kind != faceIndex)
            {
                faceIndex = (int)kind;
                faceRenderer.sharedMaterial = assets.Faces[faceIndex];
            }
        }

        private void UpdateLook(Egg e, float shell, float windup)
        {
            int stage = 0;
            if (shell <= ViewTuning.CrackStage3)
            {
                stage = 3;
            }
            else if (shell <= ViewTuning.CrackStage2)
            {
                stage = 2;
            }
            else if (shell <= ViewTuning.CrackStage1)
            {
                stage = 1;
            }

            if (stage != crackStage)
            {
                if (crackStage >= 0 && stage > crackStage)
                {
                    pop.Velocity += ViewTuning.PulseKick * ViewTuning.CrackPulse;
                }

                crackStage = stage;
                crackRenderer.enabled = stage > 0;
                if (stage > 0)
                {
                    crackRenderer.sharedMaterial = assets.Cracks[stage - 1];
                }
            }

            // White flash when hit, red blink while a charger winds up, shell color otherwise.
            Material wanted = bodyMat;
            if (flashTimer > 0f)
            {
                wanted = assets.FlashWhite;
            }
            else if (windup > ViewTuning.WindupMin)
            {
                int blink = (int)(animTime * (ViewTuning.BlinkHzBase + ViewTuning.BlinkHzExtra * windup));
                if ((blink & 1) == 0)
                {
                    wanted = assets.FlashRed;
                }
            }

            if (wanted != currentBody)
            {
                currentBody = wanted;
                bodyRenderer.sharedMaterial = wanted;
            }
        }

        private void UpdateRibbon(Egg e, float speed, float dt)
        {
            // The streaks fade in with speed, and are fully there during dashes and flights.
            float visible = Mathf.Clamp01((speed - ViewTuning.RibbonMinSpeed) / Mathf.Max(0.01f, ViewTuning.RibbonSpeedRef - ViewTuning.RibbonMinSpeed));
            if (e.IsDashing || e.IsLaunched)
            {
                visible = 1f;
            }

            float alpha = visible * ViewTuning.RibbonMaxAlpha;
            bool on = alpha > 0.02f;
            if (on != ribbonShown)
            {
                ribbonShown = on;
                ribbonRenderer.enabled = on;
            }

            if (!on)
            {
                return;
            }

            float turn = ViewTuning.RibbonBaseSpin + (ViewTuning.SpinBase + ViewTuning.SpinPerSpeed * speed) * ViewTuning.RibbonSpeedMult;
            ribbonSpin = Mathf.Repeat(ribbonSpin + e.SpinDir * turn * dt, 360f);
            ribbon.localRotation = Quaternion.Euler(0f, ribbonSpin - squashYaw, 0f);
            GameMaterials.SetColor(ribbonMaterial, Palette.WithAlpha(Palette.Neutral, alpha));
        }

        private void UpdateHalo(Egg e, float shell, float size, Vector3 rootPosition, Quaternion cameraRotation)
        {
            bool on = e.IsStunned || shell < ViewTuning.DizzyBelow;
            if (on != haloShown)
            {
                haloShown = on;
                for (int i = 0; i < haloRenderers.Length; i++)
                {
                    haloRenderers[i].enabled = on;
                }
            }

            if (!on)
            {
                return;
            }

            halo.position = rootPosition + Vector3.up * (size * ViewTuning.HaloHeight);
            float orbit = animTime * ViewTuning.HaloSpinDegPerSec * Mathf.Deg2Rad;
            float starSize = size * ViewTuning.HaloStarSize;
            for (int i = 0; i < haloStars.Length; i++)
            {
                float a = orbit + i * (Mathf.PI * 2f / haloStars.Length);
                haloStars[i].localPosition = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a) * ViewTuning.HaloFlatten) * (size * ViewTuning.HaloRadius);
                haloStars[i].rotation = cameraRotation * Quaternion.AngleAxis(animTime * ViewTuning.HaloStarSpin + i * 40f, Vector3.forward);
                haloStars[i].localScale = new Vector3(starSize, starSize, starSize);
            }
        }

        private void UpdateShadow(Vector2 p, float floorY, float size)
        {
            shadow.position = new Vector3(p.x + ViewTuning.ShadowOffsetX, floorY + ViewTuning.ShadowLift, p.y + ViewTuning.ShadowOffsetZ);
            shadow.rotation = Quaternion.FromToRotation(Vector3.up, arena.NormalAt(p));
            float s = size * ViewTuning.ShadowScale;
            shadow.localScale = new Vector3(s, 1f, s);
        }

        private void UpdateLane(Egg e, Vector2 p, float floorY, float windup)
        {
            bool on = windup > ViewTuning.WindupMin;
            if (on != laneShown)
            {
                laneShown = on;
                laneRenderer.enabled = on;
            }

            if (!on)
            {
                return;
            }

            // The lane runs where the dash will go.
            Vector2 dir = aim;
            float rim = arena.Radius;
            float b = Vector2.Dot(p, dir);
            float c = p.sqrMagnitude - rim * rim;
            float toRim = -b + Mathf.Sqrt(Mathf.Max(0f, b * b - c));
            float length = Mathf.Clamp(toRim, ViewTuning.LaneMinLength, ViewTuning.LaneMaxLength);

            Vector2 end = p + dir * length;
            Vector3 start3 = new Vector3(p.x, floorY + ViewTuning.LaneLift, p.y);
            Vector3 end3 = new Vector3(end.x, arena.HeightAt(end) + ViewTuning.LaneLift, end.y);
            Vector3 along = end3 - start3;
            lane.position = start3;
            lane.rotation = Quaternion.LookRotation(along, Vector3.up);
            lane.localScale = new Vector3(visualRadius * 2f, 1f, along.magnitude);

            float pulse = 0.5f + 0.5f * Mathf.Sin(animTime * ViewTuning.LanePulseHz * Mathf.PI * 2f);
            float alpha = Mathf.Lerp(ViewTuning.LaneAlphaMin, ViewTuning.LaneAlphaMax, pulse) * Mathf.Clamp01(windup / ViewTuning.LaneFadeInPart);
            GameMaterials.SetColor(laneMaterial, Palette.WithAlpha(Palette.Neutral, alpha));
        }

        /// <summary>
        /// Where a winding-up egg is about to dash. The brain only reports how far the wind-up is, so the
        /// view aims at the player, and stops following near the end (the brain locks its aim as well).
        /// An explicit dash direction from the brain wins.
        /// </summary>
        private void UpdateAim(Egg e, float windup)
        {
            Vector2 requested = e.Control.DashDir;
            if (requested.sqrMagnitude > 0.01f)
            {
                aim = requested.normalized;
                return;
            }

            if (windup >= ViewTuning.LaneLockAt)
            {
                return;
            }

            Egg target = sim.Player;
            if (target != null && target != e)
            {
                Vector2 toTarget = target.Position - e.Position;
                if (toTarget.sqrMagnitude > 0.0001f)
                {
                    aim = toTarget.normalized;
                }
            }
        }

        private void ApplyTint(Egg e)
        {
            PatternKind pattern;
            Color accent;
            StyleFor(e.Kind, out pattern, out accent);
            bodyMat = assets.BodyMaterial(e.Tint, pattern, accent);
            boundTint = e.Tint;
            tintBound = true;
            currentBody = null;
        }

        /// <summary>The shell pattern and accent color for a kind of egg.</summary>
        public static void StyleFor(EggKind kind, out PatternKind pattern, out Color accent)
        {
            switch (kind)
            {
                case EggKind.Player:
                    pattern = PatternKind.Zigzag;
                    accent = Palette.HeroYellow;
                    break;
                case EggKind.Chaser:
                    pattern = PatternKind.Dots;
                    accent = Palette.EggWhite;
                    break;
                case EggKind.Charger:
                    pattern = PatternKind.Stripes;
                    accent = Palette.EggWhite;
                    break;
                case EggKind.Tank:
                    pattern = PatternKind.BigDots;
                    accent = Palette.EggWhite;
                    break;
                default:
                    pattern = PatternKind.None;
                    accent = Palette.EggWhite;
                    break;
            }
        }

        /// <summary>The yaw (degrees) that turns the frame's local X axis onto a direction on the arena plane.</summary>
        private static float YawOf(Vector2 direction)
        {
            return Mathf.Atan2(-direction.y, direction.x) * Mathf.Rad2Deg;
        }
    }
}
