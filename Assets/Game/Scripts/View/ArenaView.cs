using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace EasterGame
{
    /// <summary>
    /// The arena: a shallow bowl with a pastel spiral floor, a segmented candy rim, a wicker basket wall,
    /// a meadow around it, and the warm key light. Also answers "how high is the floor here?".
    /// There are no real-time shadows: eggs get blob shadows, and the rim is shaded into the floor texture.
    /// </summary>
    public sealed class ArenaView
    {
        private readonly Transform parent;
        private readonly ViewAssets assets;
        private readonly List<Object> built = new List<Object>(16);
        private Transform root;
        private float radius = 8f;

        public ArenaView(Transform parent, ViewAssets assets, float arenaRadius)
        {
            this.parent = parent;
            this.assets = assets;
            BuildLight();
            Build(arenaRadius);
        }

        /// <summary>The arena radius this view was built for.</summary>
        public float Radius
        {
            get { return radius; }
        }

        /// <summary>Height of the floor at a point on the arena plane. The center is the lowest point.</summary>
        public float HeightAt(float x, float z)
        {
            float t = (x * x + z * z) / (radius * radius);
            return ViewTuning.BowlDepth * Mathf.Min(t, 1.3f);
        }

        public float HeightAt(Vector2 simPoint)
        {
            return HeightAt(simPoint.x, simPoint.y);
        }

        /// <summary>Direction the floor faces at a point (straight up in the middle, tilting inward toward the rim).</summary>
        public Vector3 NormalAt(Vector2 simPoint)
        {
            float k = 2f * ViewTuning.BowlDepth / (radius * radius);
            return new Vector3(-k * simPoint.x, 1f, -k * simPoint.y).normalized;
        }

        /// <summary>(Re)build the floor, rim, wall and meadow for an arena radius.</summary>
        public void Build(float arenaRadius)
        {
            Clear();
            radius = arenaRadius;
            root = ViewAssets.NewChild(parent, "Arena");

            float edge = ViewTuning.BowlDepth;

            // Floor
            Mesh bowl = Track(MeshFactory.Bowl(radius + ViewTuning.BowlOverhang, radius, ViewTuning.BowlDepth, ViewTuning.BowlRings, ViewTuning.BowlSegments));
            Material floor = Track(GameMaterials.Create(GameMaterials.LitOpaque, Palette.Neutral, assets.SwirlTexture));
            GameMaterials.SetSmoothness(floor, ViewTuning.FloorSmoothness);
            ViewAssets.AddMesh(ViewAssets.NewChild(root, "Floor"), bowl, floor);

            // Candy rim, in blocks of three colors
            Color[] rimColors = { Palette.RimCream, Palette.RimPink, Palette.RimLavender };
            int groups = Mathf.Max(1, ViewTuning.RimGroups);
            for (int g = 0; g < groups; g++)
            {
                Mesh rim = Track(MeshFactory.Rim(radius, edge, ViewTuning.RimThickness, ViewTuning.RimHeight, ViewTuning.RimBlocks, g, groups, ViewTuning.RimArcSteps));
                Material rimMat = Track(GameMaterials.Create(GameMaterials.LitOpaque, rimColors[g % rimColors.Length]));
                GameMaterials.SetSmoothness(rimMat, ViewTuning.RimSmoothness);
                ViewAssets.AddMesh(ViewAssets.NewChild(root, "Rim" + g), rim, rimMat);
            }

            // Wicker basket wall under the rim, down to the meadow
            float wallRadius = radius + ViewTuning.RimThickness - ViewTuning.WallInset;
            float wallTop = edge - MeshFactory.RimLip * ViewTuning.RimHeight + ViewTuning.WallOverlap;
            float wallBottom = -ViewTuning.GroundDrop;
            float around = Mathf.PI * 2f * wallRadius * ViewTuning.WickerPerMeter;
            float tall = (wallTop - wallBottom) * ViewTuning.WickerPerMeter;
            Mesh wall = Track(MeshFactory.Wall(wallRadius, wallBottom, wallTop, ViewTuning.WallSegments, around, tall));
            Material wallMat = Track(GameMaterials.Create(GameMaterials.LitOpaque, Palette.Neutral, assets.WickerTexture));
            GameMaterials.SetSmoothness(wallMat, ViewTuning.WickerSmoothness);
            ViewAssets.AddMesh(ViewAssets.NewChild(root, "Wall"), wall, wallMat);

            // Meadow
            Mesh ground = Track(MeshFactory.Disc(ViewTuning.GroundRadius, 64, 1f / ViewTuning.MeadowTile, 0f));
            Material groundMat = Track(GameMaterials.Create(GameMaterials.LitOpaque, Palette.Neutral, assets.MeadowTexture));
            GameMaterials.SetSmoothness(groundMat, ViewTuning.GroundSmoothness);
            Transform groundT = ViewAssets.NewChild(root, "Meadow");
            groundT.localPosition = new Vector3(0f, wallBottom, 0f);
            ViewAssets.AddMesh(groundT, ground, groundMat);
        }

        /// <summary>Destroy what Build made.</summary>
        public void Clear()
        {
            if (root != null)
            {
                Object.Destroy(root.gameObject);
                root = null;
            }

            for (int i = 0; i < built.Count; i++)
            {
                if (built[i] != null)
                {
                    Object.Destroy(built[i]);
                }
            }

            built.Clear();
        }

        private void BuildLight()
        {
            GameObject go = new GameObject("Key Light");
            go.transform.SetParent(parent, false);
            go.transform.rotation = Quaternion.Euler(ViewTuning.LightElevationDeg, ViewTuning.LightYawDeg, 0f);
            Light key = go.AddComponent<Light>();
            key.type = LightType.Directional;
            key.color = Palette.Sun;
            key.intensity = ViewTuning.LightIntensity;
            key.shadows = LightShadows.None;

            RenderSettings.sun = key;
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = Palette.Ambient;
            RenderSettings.ambientEquatorColor = Palette.Mix(Palette.Ambient, Palette.ShadowPlum, ViewTuning.AmbientEquatorMix);
            RenderSettings.ambientGroundColor = Palette.Mix(Palette.Ambient, Palette.ShadowPlum, ViewTuning.AmbientGroundMix);
        }

        private T Track<T>(T obj) where T : Object
        {
            built.Add(obj);
            return obj;
        }
    }
}
