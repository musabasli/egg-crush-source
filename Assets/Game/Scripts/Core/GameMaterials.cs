using UnityEngine;
using UnityEngine.Rendering;

// Why this exists: materials made at runtime with Shader.Find work in the editor but can come out
// pink or invisible in a Web build, because Unity strips shaders and shader variants that no asset
// in the build uses. So every runtime material starts from one of these template assets, which live
// in Assets/Game/Resources/EasterGame/ and therefore always ship with their shader variants.

namespace EasterGame
{
    /// <summary>
    /// Template materials for everything the game builds at runtime.
    /// Never change a template. Make your own copy with Create, and reuse copies where you can
    /// (one shared material per color) so the SRP batcher can do its job.
    /// </summary>
    public static class GameMaterials
    {
        public const string ResourceFolder = "EasterGame/";
        public const string LitOpaqueName = "LitOpaque";
        public const string UnlitOpaqueName = "UnlitOpaque";
        public const string UnlitTransparentName = "UnlitTransparent";

        private const string LitShader = "Universal Render Pipeline/Lit";
        private const string UnlitShader = "Universal Render Pipeline/Unlit";
        private const string FallbackShader = "Sprites/Default";

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int SmoothnessId = Shader.PropertyToID("_Smoothness");

        private static Material litOpaque;
        private static Material unlitOpaque;
        private static Material unlitTransparent;
        private static bool warned;

        /// <summary>Lit, opaque. For eggs, the arena, shards: anything that should catch the light.</summary>
        public static Material LitOpaque
        {
            get { return litOpaque != null ? litOpaque : (litOpaque = Load(LitOpaqueName)); }
        }

        /// <summary>Unlit, opaque. For faces, flat decals drawn on top of things, the hit flash.</summary>
        public static Material UnlitOpaque
        {
            get { return unlitOpaque != null ? unlitOpaque : (unlitOpaque = Load(UnlitOpaqueName)); }
        }

        /// <summary>Unlit, alpha blended, no depth write. For blob shadows, puffs, rings, telegraphs, fading things.</summary>
        public static Material UnlitTransparent
        {
            get { return unlitTransparent != null ? unlitTransparent : (unlitTransparent = Load(UnlitTransparentName)); }
        }

        /// <summary>A new material copied from a template, with its base color set.</summary>
        public static Material Create(Material template, Color color)
        {
            Material material = new Material(template);
            SetColor(material, color);
            return material;
        }

        /// <summary>A new material copied from a template, with its base color and texture set.</summary>
        public static Material Create(Material template, Color color, Texture texture)
        {
            Material material = Create(template, color);
            SetTexture(material, texture);
            return material;
        }

        /// <summary>Set the base color on a material made by Create.</summary>
        public static void SetColor(Material material, Color color)
        {
            if (material.HasProperty(BaseColorId))
            {
                material.SetColor(BaseColorId, color);
            }

            if (material.HasProperty(ColorId))
            {
                material.SetColor(ColorId, color);
            }
        }

        /// <summary>Set the base texture on a material made by Create.</summary>
        public static void SetTexture(Material material, Texture texture)
        {
            if (material.HasProperty(BaseMapId))
            {
                material.SetTexture(BaseMapId, texture);
            }

            if (material.HasProperty(MainTexId))
            {
                material.SetTexture(MainTexId, texture);
            }
        }

        /// <summary>Set how glossy a lit material is (0 matte, 1 mirror). No effect on unlit materials.</summary>
        public static void SetSmoothness(Material material, float smoothness)
        {
            if (material.HasProperty(SmoothnessId))
            {
                material.SetFloat(SmoothnessId, smoothness);
            }
        }

        /// <summary>
        /// Build one template from scratch. The editor setup uses this to create the assets, and the
        /// runtime uses it as a fallback when an asset is missing.
        /// </summary>
        public static Material BuildTemplate(string name)
        {
            bool lit = name == LitOpaqueName;
            bool transparent = name == UnlitTransparentName;

            Shader shader = Shader.Find(lit ? LitShader : UnlitShader);
            if (shader == null)
            {
                shader = Shader.Find(FallbackShader);
            }

            Material material = new Material(shader);
            material.name = name;
            SetColor(material, Palette.Neutral);

            if (lit)
            {
                SetSmoothness(material, 0.55f);
            }

            if (transparent)
            {
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 0f);
                material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_ZWrite", 0f);
                material.SetOverrideTag("RenderType", "Transparent");
                material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.SetShaderPassEnabled("DepthOnly", false);
                material.SetShaderPassEnabled("ShadowCaster", false);
                material.renderQueue = (int)RenderQueue.Transparent;
            }

            return material;
        }

        private static Material Load(string name)
        {
            Material material = Resources.Load<Material>(ResourceFolder + name);
            if (material != null)
            {
                return material;
            }

            if (!warned)
            {
                warned = true;
                Debug.LogWarning("GameMaterials: template assets are missing from Resources/" + ResourceFolder
                    + ". Using runtime fallbacks, which may not render in a Web build.");
            }

            return BuildTemplate(name);
        }
    }
}
