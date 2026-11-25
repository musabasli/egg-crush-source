using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// The front guard of the player's egg, drawn on the floor: an arc as wide as ArenaConfig.PlayerGuardArc on
    /// the side the egg is looking at (Egg.Look). An egg that hits the player inside the arc does less damage,
    /// and the arc flashes when that happens. Enemy eggs have no guard, so only the player's egg gets an arc.
    /// </summary>
    public sealed class GuardFx
    {
        private readonly ViewAssets assets;
        private readonly ArenaView arena;
        private readonly IArenaSim sim;
        private readonly Transform root;
        private readonly MeshFilter filter;
        private readonly MeshRenderer renderer;
        private readonly Material material;

        private Mesh mesh;
        private float builtArc = -1f;
        private float yaw;
        private bool yawKnown;
        private float alpha;
        private float flashLeft;

        public GuardFx(Transform parent, ViewAssets assets, ArenaView arena, IArenaSim sim)
        {
            this.assets = assets;
            this.arena = arena;
            this.sim = sim;

            material = assets.NewFx(assets.Own(TextureFactory.GuardArc()), FxQueue.Guard, false);
            root = ViewAssets.NewChild(parent, "Guard");
            renderer = ViewAssets.AddMesh(root, null, material);
            filter = root.GetComponent<MeshFilter>();
            renderer.enabled = false;
            Rebuild(sim.Config.PlayerGuardArc);
        }

        /// <summary>For the warm-up: the arc's mesh and material.</summary>
        public Mesh Mesh
        {
            get { return mesh; }
        }

        public Material Material
        {
            get { return material; }
        }

        /// <summary>A hit just landed on the guard: light the arc up.</summary>
        public void Flash()
        {
            flashLeft = ViewTuning.GuardFlashSeconds;
        }

        /// <summary>Hide the arc at once (a new run starts).</summary>
        public void Clear()
        {
            alpha = 0f;
            flashLeft = 0f;
            yawKnown = false;
            renderer.enabled = false;
        }

        /// <summary>Follow the player's egg. blend is IArenaSim.Alpha and udt is real time, so the flash plays through a hit-stop.</summary>
        public void Tick(float blend, float udt)
        {
            Egg egg = sim.Player;
            ArenaConfig config = sim.Config;
            float arc = config.PlayerGuardArc;
            bool on = egg != null && egg.Alive && arc > 0f && config.PlayerGuardTaken < 1f;

            flashLeft = Mathf.Max(0f, flashLeft - udt);
            float flash = ViewTuning.GuardFlashSeconds > 0f ? Mathf.Clamp01(flashLeft / ViewTuning.GuardFlashSeconds) : 0f;
            float wanted = on ? Mathf.Lerp(ViewTuning.GuardIdleAlpha, 1f, flash) : 0f;
            alpha = flash > 0f && on
                ? Mathf.Max(alpha, wanted)
                : Mathf.MoveTowards(alpha, wanted, ViewTuning.GuardFadeSpeed * udt);

            bool visible = on && alpha > 0.004f;
            if (renderer.enabled != visible)
            {
                renderer.enabled = visible;
            }

            if (!visible)
            {
                if (!on)
                {
                    yawKnown = false;
                    alpha = 0f;
                }

                return;
            }

            if (Mathf.Abs(arc - builtArc) > 0.5f)
            {
                Rebuild(arc);
            }

            // Turn toward where the egg looks. The first frame snaps, so a new run does not start with a sweep.
            Vector2 look = egg.Look;
            float target = Mathf.Atan2(look.x, look.y) * Mathf.Rad2Deg;
            if (!yawKnown)
            {
                yawKnown = true;
                yaw = target;
            }
            else
            {
                yaw = Mathf.LerpAngle(yaw, target, 1f - Mathf.Exp(-ViewTuning.GuardTurnFollow * udt));
            }

            Vector2 p = egg.RenderPosition(blend);
            float size = egg.Stats.Radius * ViewTuning.EggVisualScale * (1f + ViewTuning.GuardFlashSwell * flash * flash);
            root.SetPositionAndRotation(
                new Vector3(p.x, arena.HeightAt(p) + ViewTuning.GuardLift, p.y),
                Quaternion.FromToRotation(Vector3.up, arena.NormalAt(p)) * Quaternion.Euler(0f, yaw, 0f));
            root.localScale = new Vector3(size, size, size);
            GameMaterials.SetColor(material, Palette.WithAlpha(Palette.Neutral, alpha));
        }

        private void Rebuild(float arcDeg)
        {
            builtArc = arcDeg;
            if (mesh != null)
            {
                if (Application.isPlaying)
                {
                    Object.Destroy(mesh);
                }
                else
                {
                    Object.DestroyImmediate(mesh);
                }
            }

            mesh = assets.Own(MeshFactory.Arc(ViewTuning.GuardOuter, ViewTuning.GuardInner, Mathf.Clamp(arcDeg, 1f, 360f), ViewTuning.GuardSegments));
            filter.sharedMesh = mesh;
        }
    }
}
