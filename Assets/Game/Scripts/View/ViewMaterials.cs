using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EasterGame
{
    /// <summary>The shell materials of one egg color and pattern: sharp, and blurred for the fast spin.</summary>
    public sealed class BodyLook
    {
        public Color Tint;
        public PatternKind Pattern;
        /// <summary>The shell as painted.</summary>
        public Material Sharp;
        /// <summary>The shell with its pattern smeared sideways into streaks. The same as Sharp for a plain egg.</summary>
        public Material Blur;
        /// <summary>The smeared pattern texture (for afterimages), or null for a plain egg.</summary>
        public Texture BlurTexture;
    }

    /// <summary>
    /// The meshes, textures and materials the view shares. Built once by ViewRoot and destroyed with it.
    /// Materials always start from the GameMaterials templates and are shared per color wherever possible.
    /// </summary>
    public sealed class ViewAssets
    {
        private struct ShardEntry
        {
            public Color Tint;
            public Material Mat;
        }

        private readonly List<Object> owned = new List<Object>(128);
        private readonly List<BodyLook> bodies = new List<BodyLook>(16);
        private readonly List<ShardEntry> shardMats = new List<ShardEntry>(16);

        // Meshes
        public readonly Mesh EggMesh;
        public readonly Mesh FaceMesh;
        public readonly Mesh BlobMesh;
        public readonly Mesh LaneMesh;
        public readonly Mesh RingMesh;
        public readonly Mesh SphereMesh;
        public readonly Mesh StarMesh;
        public readonly Mesh TwinkleMesh;
        public readonly Mesh SlowRibbonMesh;
        public readonly Mesh FastRibbonMesh;
        public readonly Mesh TrailMesh;
        public readonly Mesh SpinRingMesh;
        public readonly Mesh[] ShardMeshes = new Mesh[3];

        // Textures
        public readonly Texture2D SwirlTexture;
        public readonly Texture2D MeadowTexture;
        public readonly Texture2D WickerTexture;
        public readonly Texture2D LaneTexture;
        public readonly Texture2D RibbonWhiteTexture;
        public readonly Texture2D RibbonRainbowTexture;
        public readonly Texture2D RingRainbowTexture;
        public readonly Texture2D RingGlowTexture;
        public readonly Texture2D AbilityTrailTexture;

        // Materials for eggs
        public readonly Material FlashWhite;
        public readonly Material FlashRed;
        public readonly Material Shadow;
        public readonly Material[] Cracks = new Material[3];
        public readonly Material[] Faces = new Material[5];

        // Materials for effects
        public readonly Material Puff;
        public readonly Material Yolk;
        public readonly Material YolkLight;
        public readonly Material Albumen;
        public readonly Material Spark;
        public readonly Material StarYellow;
        public readonly Material StarWhite;
        public readonly Material Sparkle;
        public readonly Material[] RingFade = new Material[4];
        /// <summary>Opaque sparkle colors for the fast spin: the five pastel ribbon colors, then white.</summary>
        public readonly Material[] TwinkleMats = new Material[6];

        /// <summary>
        /// One of each see-through spin material, with its texture, kept for the warm-up. Every egg makes its own
        /// copies (with NewFx) so it can fade them on its own; they share these textures.
        /// </summary>
        public readonly Material WarmRibbonWhite;
        public readonly Material WarmRibbonRainbow;
        public readonly Material WarmRingRainbow;
        public readonly Material WarmRingGlow;

        public ViewAssets()
        {
            EggMesh = Own(MeshFactory.Egg(ViewTuning.EggSegments));
            FaceMesh = Own(MeshFactory.FacePatch(ViewTuning.FaceY0, ViewTuning.FaceY1, ViewTuning.FaceHalfAngleDeg, 14, 10, ViewTuning.FaceLift));
            BlobMesh = Own(MeshFactory.Disc(1f, 24, 0.5f, 0.5f));
            LaneMesh = Own(MeshFactory.LaneQuad());
            RingMesh = Own(MeshFactory.Ring(1f, ViewTuning.RingInner, 48));
            SphereMesh = Own(MeshFactory.Sphere(14, 9));
            StarMesh = Own(MeshFactory.Star(8, 0.46f));
            TwinkleMesh = Own(MeshFactory.Star(4, ViewTuning.TwinkleInner));
            SlowRibbonMesh = Own(MeshFactory.SpinRibbons(ViewTuning.SlowRibbonCount, ViewTuning.RibbonSegments, ViewTuning.SlowRibbonY0,
                ViewTuning.SlowRibbonY1, ViewTuning.SlowRibbonTurns, ViewTuning.SlowRibbonWidth, ViewTuning.RibbonFlareDeg,
                ViewTuning.RibbonShellScale, ViewTuning.RibbonShellGap, ViewTuning.RibbonMinRadius));
            FastRibbonMesh = Own(MeshFactory.SpinRibbons(ViewTuning.FastRibbonCount, ViewTuning.RibbonSegments, ViewTuning.FastRibbonY0,
                ViewTuning.FastRibbonY1, ViewTuning.FastRibbonTurns, ViewTuning.FastRibbonWidth, ViewTuning.RibbonFlareDeg,
                ViewTuning.RibbonShellScale, ViewTuning.RibbonShellGap, ViewTuning.RibbonMinRadius));
            TrailMesh = Own(MeshFactory.TrailRibbons(ViewTuning.TrailRibbons, ViewTuning.TrailSegments, ViewTuning.TrailTurns,
                ViewTuning.TrailR0, ViewTuning.TrailR1, ViewTuning.TrailWidth));
            SpinRingMesh = Own(MeshFactory.Ring(1f, ViewTuning.SpinRingInner, 48));
            ShardMeshes[0] = Own(MeshFactory.Shard(1, 5));
            ShardMeshes[1] = Own(MeshFactory.Shard(2, 6));
            ShardMeshes[2] = Own(MeshFactory.Shard(3, 7));

            SwirlTexture = Own(TextureFactory.Swirl(ViewTuning.SwirlTextureSize));
            MeadowTexture = Own(TextureFactory.Meadow(ViewTuning.MeadowTextureSize));
            WickerTexture = Own(TextureFactory.Wicker());
            LaneTexture = Own(TextureFactory.Lane());
            RibbonWhiteTexture = Own(TextureFactory.Ribbon(false));
            RibbonRainbowTexture = Own(TextureFactory.Ribbon(true));
            RingRainbowTexture = Own(TextureFactory.RingRainbow());
            RingGlowTexture = Own(TextureFactory.RingGlow());
            AbilityTrailTexture = Own(TextureFactory.AbilityTrail());

            FlashWhite = Unlit(Palette.ImpactWhite, false);
            FlashRed = Unlit(Palette.Telegraph, false);
            Shadow = Clear(Palette.Neutral, Own(TextureFactory.Blob(64)), 3000);
            for (int i = 0; i < Cracks.Length; i++)
            {
                Cracks[i] = Clear(Palette.Neutral, Own(TextureFactory.Crack(i + 1)), 3002);
            }

            for (int i = 0; i < Faces.Length; i++)
            {
                Faces[i] = Clear(Palette.Neutral, Own(TextureFactory.Face((FaceKind)i)), 3004);
            }

            Puff = Lit(Palette.Puff, 0.2f);
            Yolk = Lit(Palette.Yolk, 0.85f);
            YolkLight = Lit(Palette.YolkLight, 0.9f);
            Albumen = Clear(Palette.WithAlpha(Palette.EggWhite, 0.55f), null, 3001);
            Spark = Unlit(Palette.Spark, false);
            StarYellow = Unlit(Palette.Spark, true);
            StarWhite = Unlit(Palette.ImpactWhite, true);
            Sparkle = Unlit(Palette.UiShellBar, false);
            float[] ringAlpha = { 0.75f, 0.5f, 0.3f, 0.14f };
            for (int i = 0; i < RingFade.Length; i++)
            {
                RingFade[i] = Clear(Palette.WithAlpha(Palette.ImpactWhite, ringAlpha[i]), null, 3010 + i);
            }

            for (int i = 0; i < TwinkleMats.Length; i++)
            {
                Color c = i < Palette.RibbonColors.Length ? Palette.RibbonColors[i] : Palette.RibbonWhite;
                TwinkleMats[i] = Unlit(c, true);
            }

            WarmRibbonWhite = NewFx(RibbonWhiteTexture, FxQueue.Ribbon, true);
            WarmRibbonRainbow = NewFx(RibbonRainbowTexture, FxQueue.Ribbon, true);
            WarmRingRainbow = NewFx(RingRainbowTexture, FxQueue.Ring, false);
            WarmRingGlow = NewFx(RingGlowTexture, FxQueue.Ring, false);
        }

        /// <summary>
        /// The shell materials for an egg of this color and pattern. Shared between eggs that match: the first
        /// call makes the pattern textures (sharp and blurred), later calls only look them up.
        /// </summary>
        public BodyLook Body(Color tint, PatternKind pattern, Color accent)
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i].Pattern == pattern && bodies[i].Tint == tint)
                {
                    return bodies[i];
                }
            }

            BodyLook look = new BodyLook();
            look.Tint = tint;
            look.Pattern = pattern;
            if (pattern == PatternKind.None)
            {
                look.Sharp = Lit(tint, ViewTuning.EggSmoothness);
                look.Blur = look.Sharp;
            }
            else
            {
                Texture2D blurred;
                Texture2D tex = Own(TextureFactory.Pattern(pattern, tint, accent, out blurred));
                Own(blurred);
                look.Sharp = LitTextured(tex);
                look.Blur = LitTextured(blurred);
                look.BlurTexture = blurred;
            }

            bodies.Add(look);
            return look;
        }

        /// <summary>The material for shell fragments of an egg of this color (outside shell, cream inside).</summary>
        public Material ShardMaterial(Color tint)
        {
            for (int i = 0; i < shardMats.Count; i++)
            {
                if (shardMats[i].Tint == tint)
                {
                    return shardMats[i].Mat;
                }
            }

            Texture2D tex = Own(TextureFactory.ShardPalette(tint));
            Material mat = GameMaterials.Create(GameMaterials.LitOpaque, Palette.Neutral, tex);
            GameMaterials.SetSmoothness(mat, 0.6f);
            Own(mat);
            ShardEntry entry = new ShardEntry();
            entry.Tint = tint;
            entry.Mat = mat;
            shardMats.Add(entry);
            return mat;
        }

        /// <summary>A lit material in one color.</summary>
        public Material Lit(Color color, float smoothness)
        {
            Material mat = GameMaterials.Create(GameMaterials.LitOpaque, color);
            GameMaterials.SetSmoothness(mat, smoothness);
            return Own(mat);
        }

        /// <summary>
        /// A new see-through effect material (unlit, alpha blended, no depth write) that starts fully clear. Eggs
        /// make their own so each can fade independently with GameMaterials.SetColor. The queue puts it in order
        /// among the other see-through things (see FxQueue); twoSided draws both faces.
        /// </summary>
        public Material NewFx(Texture texture, int queue, bool twoSided)
        {
            Color clear = Palette.WithAlpha(Palette.Neutral, 0f);
            Material mat = texture != null
                ? GameMaterials.Create(GameMaterials.UnlitTransparent, clear, texture)
                : GameMaterials.Create(GameMaterials.UnlitTransparent, clear);
            mat.renderQueue = queue;
            if (twoSided)
            {
                mat.SetFloat("_Cull", 0f);
            }

            return Own(mat);
        }

        /// <summary>Keep an object (made elsewhere in the view) so it is destroyed with everything else.</summary>
        public T Own<T>(T obj) where T : Object
        {
            if (obj != null)
            {
                owned.Add(obj);
            }

            return obj;
        }

        /// <summary>Destroy everything this class made.</summary>
        public void Dispose()
        {
            bool playing = Application.isPlaying;
            for (int i = 0; i < owned.Count; i++)
            {
                if (owned[i] != null)
                {
                    if (playing)
                    {
                        Object.Destroy(owned[i]);
                    }
                    else
                    {
                        Object.DestroyImmediate(owned[i]);
                    }
                }
            }

            owned.Clear();
            bodies.Clear();
            shardMats.Clear();
        }

        // ---- Small helpers shared by the other view classes ----

        /// <summary>An empty child object with the same layer rules as the rest of the view.</summary>
        public static Transform NewChild(Transform parent, string name)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            return go.transform;
        }

        /// <summary>Add a mesh renderer that casts and receives no real-time shadows and uses no probes.</summary>
        public static MeshRenderer AddMesh(Transform t, Mesh mesh, Material material)
        {
            MeshFilter filter = t.gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = t.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return renderer;
        }

        private Material LitTextured(Texture texture)
        {
            Material mat = GameMaterials.Create(GameMaterials.LitOpaque, Palette.Neutral, texture);
            GameMaterials.SetSmoothness(mat, ViewTuning.EggSmoothness);
            return Own(mat);
        }

        private Material Unlit(Color color, bool doubleSided)
        {
            Material mat = GameMaterials.Create(GameMaterials.UnlitOpaque, color);
            if (doubleSided)
            {
                mat.SetFloat("_Cull", 0f);
            }

            return Own(mat);
        }

        private Material Clear(Color color, Texture texture, int queue)
        {
            Material mat = texture != null
                ? GameMaterials.Create(GameMaterials.UnlitTransparent, color, texture)
                : GameMaterials.Create(GameMaterials.UnlitTransparent, color);
            mat.renderQueue = queue;
            return Own(mat);
        }
    }

    /// <summary>
    /// Render queues of the see-through things. Higher draws later (on top). Shadows, puddles, cracks and faces
    /// use 3000 to 3004 (set in ViewAssets); the spin and ability effects start above them.
    /// </summary>
    public static class FxQueue
    {
        /// <summary>The player's guard arc lies on the floor, over the shadows and puddles.</summary>
        public const int Guard = 3003;
        public const int Ring = 3005;
        public const int Ghost = 3006;
        public const int Ribbon = 3007;
        public const int Trail = 3008;
        public const int AbilityTrail = 3009;
    }
}
