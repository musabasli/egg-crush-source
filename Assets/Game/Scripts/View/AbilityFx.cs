using UnityEngine;
using UnityEngine.Rendering;

namespace EasterGame
{
    /// <summary>The numbers behind the hammer swing, kept free of scene objects so the tests can check them.</summary>
    public static class AbilityMath
    {
        /// <summary>The direction on the arena plane (sim coordinates) of a hammer angle.</summary>
        public static Vector2 Direction(float angle)
        {
            return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }

        /// <summary>Radians per second, positive when the angle grows during the swing.</summary>
        public static float AngularSpeed(int direction, float turns, float duration)
        {
            if (duration <= 0f)
            {
                return 0f;
            }

            return (direction >= 0 ? 1f : -1f) * turns * Mathf.PI * 2f / duration;
        }

        /// <summary>
        /// The angle to draw. The sim reports the angle of its latest fixed step, while the eggs are drawn one step
        /// behind it, blended by alpha. So the hammer is drawn back by the unfinished part of that step, which keeps
        /// it moving smoothly at any frame rate and exactly on the sim's angle when alpha is 1.
        /// </summary>
        public static float RenderedAngle(float simAngle, float angularSpeed, float alpha, float fixedDt)
        {
            return simAngle - angularSpeed * (1f - Mathf.Clamp01(alpha)) * fixedDt;
        }

        /// <summary>
        /// The carrot's blunt face points to the model's -X side, which is the way the head moves when the angle
        /// grows. When the angle shrinks the model is mirrored (a negative X scale), so the blunt face still leads.
        /// </summary>
        public static float Mirror(int direction)
        {
            return direction >= 0 ? 1f : -1f;
        }

        /// <summary>Size of the hammer (1 is full) this long after the swing began: pops up from a small size with a little overshoot.</summary>
        public static float PopIn(float age)
        {
            float t = ViewTuning.HammerPopSeconds > 0f ? age / ViewTuning.HammerPopSeconds : 1f;
            return ViewTuning.HammerPopFrom + (1f - ViewTuning.HammerPopFrom) * ViewEase.OutBack(t);
        }

        /// <summary>Size of the hammer (1 is full, 0 gone) this long after the swing ended.</summary>
        public static float PopAway(float age)
        {
            float t = ViewTuning.HammerAwaySeconds > 0f ? age / ViewTuning.HammerAwaySeconds : 1f;
            return 1f - ViewEase.Smooth(0f, 1f, t);
        }
    }

    /// <summary>
    /// The Carrot Smash: a giant carrot hammer that pops out beside the egg, lies flat with its grip at the egg
    /// and points along the swing angle every frame, scaled to the swing radius, with a bright arc trail behind
    /// its head and a blob shadow under it. At the end it pops away with a puff. The hammer is the model from
    /// GameAssets.LoadModel(CarrotHammer), or a stand-in built from procedural meshes in Palette colors when
    /// that file is missing. A fixed number of hammers is made once and reused (see ViewTuning.HammerSlots).
    /// </summary>
    public sealed class AbilityFx
    {
        private const int TrailBands = 4;

        private enum Phase
        {
            Idle,
            Swing,
            Away
        }

        private sealed class Slot
        {
            public Phase Phase;
            public Egg Egg;
            public Transform Root;
            public Transform Pivot;
            public Transform ShadowT;
            public MeshRenderer ShadowR;
            public MeshRenderer TrailR;
            public Mesh TrailMesh;
            public Material TrailMat;
            public Vector3[] TrailVerts;
            public float Age;
            public float AwayAge;
            /// <summary>Real seconds since the swing began. The pop-in runs on it, so a hit-stop does not hold the hammer small.</summary>
            public float PopAge;
            public float Radius;
            public int Direction;
            public float AngularSpeed;
            public float Angle;
            public Vector3 Center;
            public float FloorY;
            public float Height;
        }

        private readonly ViewAssets assets;
        private readonly ArenaView arena;
        private readonly CrushFx fx;
        private readonly IArenaSim sim;
        private readonly Slot[] slots;
        private readonly Transform holder;
        private bool warming;

        public AbilityFx(Transform parent, ViewAssets assets, ArenaView arena, CrushFx fx, IArenaSim sim)
        {
            this.assets = assets;
            this.arena = arena;
            this.fx = fx;
            this.sim = sim;

            holder = ViewAssets.NewChild(parent, "Hammers");
            GameObject prefab = GameAssets.LoadModel(GameAssets.CarrotHammer);
            Mesh head = null;
            Mesh bar = null;
            if (prefab == null)
            {
                head = assets.Own(MeshFactory.CarrotHead(24));
                bar = assets.Own(MeshFactory.Cylinder(16));
            }

            slots = new Slot[Mathf.Max(1, ViewTuning.HammerSlots)];
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = MakeSlot(prefab, head, bar);
            }
        }

        /// <summary>The most hammers that can exist (and the most that are drawn) at once.</summary>
        public int Capacity
        {
            get { return slots.Length; }
        }

        /// <summary>Hammers on screen right now (for the tests).</summary>
        public int ActiveCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < slots.Length; i++)
                {
                    count += slots[i].Phase != Phase.Idle ? 1 : 0;
                }

                return count;
            }
        }

        /// <summary>True if the real model was found (false means the stand-in is drawn).</summary>
        public bool UsesModel { get; private set; }

        // ---- Events ----

        /// <summary>An egg began its swing: the hammer pops out.</summary>
        public void Begin(AbilityEvent ev)
        {
            Egg egg = ev.Egg;
            if (egg == null)
            {
                return;
            }

            Slot s = Find(egg);
            if (s == null)
            {
                s = FreeSlot();
            }

            s.Egg = egg;
            s.Phase = Phase.Swing;
            s.Age = 0f;
            s.AwayAge = 0f;
            s.PopAge = 0f;
            s.Radius = ev.Radius > 0f ? ev.Radius : egg.Stats.AbilityRadius;
            s.Direction = ev.Direction >= 0 ? 1 : -1;
            float turns = sim != null && sim.Config != null ? sim.Config.AbilityTurns : 1f;
            s.AngularSpeed = AbilityMath.AngularSpeed(s.Direction, turns, ev.Duration);
            s.Angle = ev.StartAngle;
            s.Root.gameObject.SetActive(true);
            s.ShadowR.enabled = true;
            s.TrailR.enabled = true;
            Place(s, sim != null ? sim.Alpha : 1f);
        }

        /// <summary>The swing is over: the hammer pops away with a puff.</summary>
        public void End(Egg egg)
        {
            Slot s = Find(egg);
            if (s != null && s.Phase == Phase.Swing)
            {
                BeginAway(s);
            }
        }

        /// <summary>Hide everything at once (a new run starts).</summary>
        public void Clear()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                Hide(slots[i]);
            }
        }

        // ---- Warm-up ----

        /// <summary>Show every hammer, tiny and hidden under the meadow, so its shaders and meshes are ready before the first swing.</summary>
        public void Warm()
        {
            warming = true;
            for (int i = 0; i < slots.Length; i++)
            {
                Slot s = slots[i];
                s.Root.gameObject.SetActive(true);
                s.Root.position = new Vector3(0f, -6f, 0f);
                s.Pivot.localScale = new Vector3(0.02f, 0.02f, 0.02f);
                s.ShadowT.position = new Vector3(0f, -6f, 0f);
                s.ShadowT.localScale = new Vector3(0.02f, 1f, 0.02f);
                s.ShadowR.enabled = true;
                s.TrailR.enabled = true;
            }
        }

        public void EndWarm()
        {
            if (!warming)
            {
                return;
            }

            warming = false;
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Phase == Phase.Idle)
                {
                    Hide(slots[i]);
                }
            }
        }

        // ---- Per frame ----

        /// <summary>
        /// Move every hammer and its trail. alpha is the sim's blend between its last two steps; dt is game time and
        /// udt is real time. The pop-in runs on real time, so the hammer reaches full size during the hit-stop of a
        /// hit in the swing's first step; the angle always follows the sim.
        /// </summary>
        public void Tick(float alpha, float dt, float udt)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                Slot s = slots[i];
                if (s.Phase == Phase.Idle)
                {
                    continue;
                }

                Egg e = s.Egg;
                if (s.Phase == Phase.Swing)
                {
                    // The egg is gone or its swing has ended without an event reaching us: end it ourselves.
                    if (e == null || !e.Alive || !e.IsUsingAbility)
                    {
                        if (s.Age > ViewTuning.AbilityEndGrace || e == null || !e.Alive)
                        {
                            BeginAway(s);
                        }
                    }
                }

                if (s.Phase == Phase.Swing)
                {
                    s.Age += dt;
                    s.PopAge += udt;
                    s.Angle = AbilityMath.RenderedAngle(e.AbilityAngle, s.AngularSpeed, alpha, ArenaConfig.FixedDt);
                }
                else
                {
                    s.AwayAge += dt;
                    s.Angle += s.AngularSpeed * dt;
                    if (s.AwayAge >= Mathf.Max(ViewTuning.HammerAwaySeconds, ViewTuning.AbilityTrailMelt))
                    {
                        Hide(s);
                        continue;
                    }
                }

                Place(s, alpha);
            }
        }

        // ---- Internals ----

        private void BeginAway(Slot s)
        {
            if (s.Phase != Phase.Swing)
            {
                return;
            }

            s.Phase = Phase.Away;
            s.AwayAge = 0f;
            Vector3 head = HeadPosition(s);
            if (fx != null)
            {
                fx.Poof(head, s.Radius * ViewTuning.AbilityEndPuffSize, ViewTuning.AbilityEndPuffs);
            }
        }

        private Vector3 HeadPosition(Slot s)
        {
            Vector2 d = AbilityMath.Direction(s.Angle);
            float reach = s.Radius * ViewTuning.HammerLength * ViewTuning.HammerHeadAt;
            return new Vector3(s.Center.x + d.x * reach, s.Center.y, s.Center.z + d.y * reach);
        }

        /// <summary>Put the hammer, its shadow and its trail where this frame needs them.</summary>
        private void Place(Slot s, float alpha)
        {
            Egg e = s.Egg;
            if (e != null && e.Alive)
            {
                Vector2 p = e.RenderPosition(alpha);
                float floorY = arena.HeightAt(p);
                s.FloorY = floorY;
                s.Height = floorY + e.Stats.Radius * ViewTuning.EggVisualScale * ViewTuning.HammerHeight;
                s.Center = new Vector3(p.x, s.Height, p.y);
            }

            Vector2 dir = AbilityMath.Direction(s.Angle);
            Vector3 world = new Vector3(dir.x, 0f, dir.y);
            s.Root.SetPositionAndRotation(s.Center, Quaternion.LookRotation(world, Vector3.up));

            float size = s.Radius * ViewTuning.HammerLength;
            float scale = s.Phase == Phase.Swing ? AbilityMath.PopIn(s.PopAge) : AbilityMath.PopAway(s.AwayAge);
            float full = size * Mathf.Max(0f, scale);
            s.Pivot.localScale = new Vector3(AbilityMath.Mirror(s.Direction) * full, full, full);

            // The blob shadow lies under the head.
            float at = size * ViewTuning.HammerShadowAt;
            s.ShadowT.SetPositionAndRotation(
                new Vector3(s.Center.x + dir.x * at + ViewTuning.ShadowOffsetX, s.FloorY + ViewTuning.HammerShadowLift, s.Center.z + dir.y * at + ViewTuning.ShadowOffsetZ),
                Quaternion.LookRotation(world, Vector3.up));
            float shade = Mathf.Max(0f, scale);
            s.ShadowT.localScale = new Vector3(size * ViewTuning.HammerShadowWide * shade, 1f, size * ViewTuning.HammerShadowLong * shade);

            UpdateTrail(s);
        }

        /// <summary>
        /// Rebuild the arc trail: a wide band over the head's path and a few thin streaks beside it, all ending
        /// at the head and fading behind it. They only reach back as far as the hammer has swung so far.
        /// </summary>
        private void UpdateTrail(Slot s)
        {
            int segments = ViewTuning.AbilityTrailSegments;
            int cols = segments + 1;
            float swept = Mathf.Abs(s.AngularSpeed) * (s.Phase == Phase.Swing ? s.Age : s.Age + s.AwayAge);
            float melt = s.Phase == Phase.Swing ? 1f : 1f - ViewEase.Smooth(0f, ViewTuning.AbilityTrailMelt, s.AwayAge);
            float intro = ViewEase.Smooth(0f, ViewTuning.HammerPopSeconds, s.PopAge);
            float y = s.Height - s.Radius * ViewTuning.AbilityTrailDrop;
            float r = s.Radius;
            float sign = s.Direction >= 0 ? 1f : -1f;

            for (int b = 0; b < TrailBands; b++)
            {
                float arc;
                float inner;
                float outer;
                switch (b)
                {
                    case 0:
                        arc = ViewTuning.AbilityTrailArc;
                        inner = ViewTuning.AbilityTrailInner;
                        outer = ViewTuning.AbilityTrailOuter;
                        break;
                    default:
                    {
                        float mid = b == 1 ? ViewTuning.AbilityStreakA : (b == 2 ? ViewTuning.AbilityStreakB : ViewTuning.AbilityStreakC);
                        arc = ViewTuning.AbilityStreakArc * (b == 1 ? 1f : (b == 2 ? 0.8f : 0.65f));
                        inner = mid - ViewTuning.AbilityStreakWidth * 0.5f;
                        outer = mid + ViewTuning.AbilityStreakWidth * 0.5f;
                        break;
                    }
                }

                float reach = Mathf.Min(arc, Mathf.Max(0f, swept - ViewTuning.AbilityTrailLag)) * melt;
                float start = s.Angle - sign * ViewTuning.AbilityTrailLag;
                for (int i = 0; i < cols; i++)
                {
                    float ang = start - sign * reach * ((float)i / segments);
                    float ca = Mathf.Cos(ang);
                    float sa = Mathf.Sin(ang);
                    int k = (b * cols + i) * 2;
                    s.TrailVerts[k] = new Vector3(s.Center.x + ca * r * inner, y, s.Center.z + sa * r * inner);
                    s.TrailVerts[k + 1] = new Vector3(s.Center.x + ca * r * outer, y, s.Center.z + sa * r * outer);
                }
            }

            s.TrailMesh.SetVertices(s.TrailVerts);
            s.TrailMesh.RecalculateBounds();
            GameMaterials.SetColor(s.TrailMat, Palette.WithAlpha(Palette.Neutral, intro * melt));
        }

        private Slot Find(Egg egg)
        {
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Phase != Phase.Idle && slots[i].Egg == egg)
                {
                    return slots[i];
                }
            }

            return null;
        }

        /// <summary>An idle slot, or else the one whose hammer has been out longest (a third swing at once steals it).</summary>
        private Slot FreeSlot()
        {
            Slot oldest = slots[0];
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i].Phase == Phase.Idle)
                {
                    return slots[i];
                }

                if (slots[i].Age + slots[i].AwayAge > oldest.Age + oldest.AwayAge)
                {
                    oldest = slots[i];
                }
            }

            return oldest;
        }

        private static void Hide(Slot s)
        {
            s.Phase = Phase.Idle;
            s.Egg = null;
            s.Root.gameObject.SetActive(false);
            s.ShadowR.enabled = false;
            s.TrailR.enabled = false;
        }

        private Slot MakeSlot(GameObject prefab, Mesh head, Mesh bar)
        {
            Slot s = new Slot();
            s.Root = ViewAssets.NewChild(holder, "Hammer");
            s.Pivot = ViewAssets.NewChild(s.Root, "Pivot");

            if (prefab != null)
            {
                GameObject model = Object.Instantiate(prefab, s.Pivot);
                Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    renderers[i].shadowCastingMode = ShadowCastingMode.Off;
                    renderers[i].receiveShadows = false;
                    renderers[i].lightProbeUsage = LightProbeUsage.Off;
                    renderers[i].reflectionProbeUsage = ReflectionProbeUsage.Off;
                }

                UsesModel = true;
            }
            else
            {
                BuildStandIn(s.Pivot, head, bar);
                UsesModel = false;
            }

            s.ShadowT = ViewAssets.NewChild(holder, "HammerShadow");
            s.ShadowR = ViewAssets.AddMesh(s.ShadowT, assets.BlobMesh, assets.Shadow);

            Transform trail = ViewAssets.NewChild(holder, "HammerTrail");
            s.TrailMesh = assets.Own(MeshFactory.ArcBands(TrailBands, ViewTuning.AbilityTrailSegments));
            s.TrailMat = assets.NewFx(assets.AbilityTrailTexture, FxQueue.AbilityTrail, true);
            s.TrailR = ViewAssets.AddMesh(trail, s.TrailMesh, s.TrailMat);
            s.TrailVerts = new Vector3[TrailBands * (ViewTuning.AbilityTrailSegments + 1) * 2];

            s.Phase = Phase.Idle;
            s.Direction = 1;
            Hide(s);
            return s;
        }

        /// <summary>The carrot hammer built from procedural parts, in hammer space (grip at the origin, handle along +Z, 1 long).</summary>
        private void BuildStandIn(Transform parent, Mesh head, Mesh bar)
        {
            Material orange = assets.Lit(Palette.Carrot, ViewTuning.HammerSmoothness);
            Material green = assets.Lit(Palette.CarrotLeaf, ViewTuning.HammerSmoothness);
            Material wood = assets.Lit(Palette.HammerWood, ViewTuning.HammerSmoothness);
            Material pink = assets.Lit(Palette.RimPink, ViewTuning.HammerSmoothness);

            ViewAssets.AddMesh(ViewAssets.NewChild(parent, "Carrot"), head, orange);

            // Three leaves at the tip of the carrot, fanned out a little.
            float[] fan = { -26f, 0f, 26f };
            for (int i = 0; i < fan.Length; i++)
            {
                Transform leaf = ViewAssets.NewChild(parent, "Leaf");
                leaf.localPosition = new Vector3(0.55f, i == 1 ? 0.03f : 0f, 0.75f + (i - 1) * 0.07f);
                leaf.localRotation = Quaternion.Euler(0f, fan[i], 0f);
                leaf.localScale = new Vector3(0.14f, 0.045f, 0.06f);
                ViewAssets.AddMesh(leaf, assets.SphereMesh, green);
            }

            // The pink collar, the wooden handle and its round knob. Cylinders run along +Y, so turn them onto +Z.
            Transform collar = ViewAssets.NewChild(parent, "Collar");
            collar.localPosition = new Vector3(0f, 0f, 0.48f);
            collar.localRotation = Quaternion.Euler(90f, 0f, 0f);
            collar.localScale = new Vector3(0.08f, 0.06f, 0.08f);
            ViewAssets.AddMesh(collar, bar, pink);

            Transform handle = ViewAssets.NewChild(parent, "Handle");
            handle.localRotation = Quaternion.Euler(90f, 0f, 0f);
            handle.localScale = new Vector3(0.04f, 0.5f, 0.04f);
            ViewAssets.AddMesh(handle, bar, wood);

            Transform knob = ViewAssets.NewChild(parent, "Knob");
            knob.localPosition = new Vector3(0f, 0f, 0.02f);
            knob.localScale = new Vector3(0.065f, 0.065f, 0.065f);
            ViewAssets.AddMesh(knob, assets.SphereMesh, wood);
        }
    }
}
