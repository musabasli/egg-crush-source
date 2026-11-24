using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EasterGame
{
    /// <summary>
    /// The meshes, textures and materials the view shares. Built once by ViewRoot and destroyed with it.
    /// Materials always start from the GameMaterials templates and are shared per color wherever possible.
    /// </summary>
    public sealed class ViewAssets
    {
        private struct BodyEntry
        {
            public Color Tint;
            public PatternKind Pattern;
            public Material Mat;
        }

        private struct ShardEntry
        {
            public Color Tint;
            public Material Mat;
        }

        private readonly List<Object> owned = new List<Object>(96);
        private readonly List<BodyEntry> bodies = new List<BodyEntry>(16);
        private readonly List<ShardEntry> shardMats = new List<ShardEntry>(16);

        // Meshes
        public readonly Mesh EggMesh;
        public readonly Mesh FaceMesh;
        public readonly Mesh BlobMesh;
        public readonly Mesh LaneMesh;
        public readonly Mesh RingMesh;
        public readonly Mesh SphereMesh;
        public readonly Mesh StarMesh;
        public readonly Mesh RibbonMesh;
        public readonly Mesh[] ShardMeshes = new Mesh[3];

        // Textures
        public readonly Texture2D SwirlTexture;
        public readonly Texture2D MeadowTexture;
        public readonly Texture2D WickerTexture;
        public readonly Texture2D LaneTexture;
        public readonly Texture2D StreakTexture;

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

        public ViewAssets()
        {
            EggMesh = Own(MeshFactory.Egg(ViewTuning.EggSegments));
            FaceMesh = Own(MeshFactory.FacePatch(ViewTuning.FaceY0, ViewTuning.FaceY1, ViewTuning.FaceHalfAngleDeg, 14, 8, ViewTuning.FaceLift));
            BlobMesh = Own(MeshFactory.Disc(1f, 24, 0.5f, 0.5f));
            LaneMesh = Own(MeshFactory.LaneQuad());
            RingMesh = Own(MeshFactory.Ring(1f, ViewTuning.RingInner, 48));
            SphereMesh = Own(MeshFactory.Sphere(14, 9));
            StarMesh = Own(MeshFactory.Star(8, 0.46f));
            RibbonMesh = Own(MeshFactory.Ribbon(ViewTuning.RibbonY0, ViewTuning.RibbonY1, ViewTuning.RibbonR0, ViewTuning.RibbonR1, 32));
            ShardMeshes[0] = Own(MeshFactory.Shard(1, 5));
            ShardMeshes[1] = Own(MeshFactory.Shard(2, 6));
            ShardMeshes[2] = Own(MeshFactory.Shard(3, 7));

            SwirlTexture = Own(TextureFactory.Swirl(ViewTuning.SwirlTextureSize));
            MeadowTexture = Own(TextureFactory.Meadow(ViewTuning.MeadowTextureSize));
            WickerTexture = Own(TextureFactory.Wicker());
            LaneTexture = Own(TextureFactory.Lane());
            StreakTexture = Own(TextureFactory.Streaks());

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
        }

        /// <summary>The shell material for an egg of this color and pattern. Shared between eggs that match.</summary>
        public Material BodyMaterial(Color tint, PatternKind pattern, Color accent)
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i].Pattern == pattern && bodies[i].Tint == tint)
                {
                    return bodies[i].Mat;
                }
            }

            Material mat;
            if (pattern == PatternKind.None)
            {
                mat = Lit(tint, ViewTuning.EggSmoothness);
            }
            else
            {
                Texture2D tex = Own(TextureFactory.Pattern(pattern, tint, accent));
                mat = GameMaterials.Create(GameMaterials.LitOpaque, Palette.Neutral, tex);
                GameMaterials.SetSmoothness(mat, ViewTuning.EggSmoothness);
                Own(mat);
            }

            BodyEntry entry = new BodyEntry();
            entry.Tint = tint;
            entry.Pattern = pattern;
            entry.Mat = mat;
            bodies.Add(entry);
            return mat;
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

        /// <summary>Keep an object (made elsewhere in the view) so it is destroyed with everything else.</summary>
        public T Own<T>(T obj) where T : Object
        {
            owned.Add(obj);
            return obj;
        }

        /// <summary>Destroy everything this class made.</summary>
        public void Dispose()
        {
            for (int i = 0; i < owned.Count; i++)
            {
                if (owned[i] != null)
                {
                    Object.Destroy(owned[i]);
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
}
