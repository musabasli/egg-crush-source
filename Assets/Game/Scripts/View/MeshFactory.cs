using System.Collections.Generic;
using UnityEngine;

namespace EasterGame
{
    /// <summary>
    /// Procedural meshes for everything the view draws. Each is built once and shared.
    /// Every triangle is oriented against a reference direction, so winding mistakes cannot
    /// produce inside-out meshes. No colliders: these are visuals only.
    /// </summary>
    public static class MeshFactory
    {
        /// <summary>Height of the egg model in units of its body radius (the body is 2 wide).</summary>
        public const float EggHeight = 2.74f;

        /// <summary>How far below the floor edge the rim cap's lower lip hangs, as a fraction of the rim height.</summary>
        public const float RimLip = 0.25f;

        // Silhouette of the egg on its little peg: (radius, height), bottom tip to top.
        private static readonly Vector2[] EggControlPoints =
        {
            new Vector2(0.00f, 0.00f), new Vector2(0.07f, 0.04f), new Vector2(0.15f, 0.16f),
            new Vector2(0.40f, 0.34f), new Vector2(0.70f, 0.56f), new Vector2(0.90f, 0.86f),
            new Vector2(0.99f, 1.20f), new Vector2(1.00f, 1.45f), new Vector2(0.95f, 1.80f),
            new Vector2(0.82f, 2.14f), new Vector2(0.60f, 2.46f), new Vector2(0.32f, 2.66f),
            new Vector2(0.00f, 2.74f)
        };

        // Cross section of the rim cap: radial offset (fraction of thickness) and height (fraction of rim height).
        private static readonly float[] RimA = { -0.12f, -0.02f, 0.00f, 0.06f, 0.20f, 0.45f, 0.72f, 0.90f, 0.98f, 1.00f };
        private static readonly float[] RimB = { -0.10f, 0.00f, 0.38f, 0.78f, 0.96f, 1.00f, 0.94f, 0.70f, 0.30f, -RimLip };

        private static float[] profileR;
        private static float[] profileY;
        private static Vector2[] profileN;

        // ---- Egg ----

        /// <summary>The egg body: a lathe around Y with its tip at the origin and a body radius of 1.</summary>
        public static Mesh Egg(int segments)
        {
            EnsureProfile();
            int rows = profileY.Length;
            List<Vector3> v = new List<Vector3>(rows * (segments + 1));
            List<Vector3> n = new List<Vector3>(rows * (segments + 1));
            List<Vector2> uv = new List<Vector2>(rows * (segments + 1));
            List<int> t = new List<int>(rows * segments * 6);

            for (int i = 0; i < rows; i++)
            {
                for (int j = 0; j <= segments; j++)
                {
                    float phi = (float)j / segments * Mathf.PI * 2f;
                    float s = Mathf.Sin(phi);
                    float c = Mathf.Cos(phi);
                    v.Add(new Vector3(profileR[i] * s, profileY[i], profileR[i] * c));
                    n.Add(new Vector3(profileN[i].x * s, profileN[i].y, profileN[i].x * c));
                    uv.Add(new Vector2((float)j / segments, profileY[i] / EggHeight));
                }
            }

            for (int i = 0; i < rows - 1; i++)
            {
                for (int j = 0; j < segments; j++)
                {
                    int a = i * (segments + 1) + j;
                    int b = a + 1;
                    int c = a + segments + 1;
                    int d = c + 1;
                    Vector3 want = n[a] + n[b] + n[c] + n[d];
                    AddTri(t, v, a, c, b, want);
                    AddTri(t, v, b, c, d, want);
                }
            }

            return Build("EggBody", v, n, uv, t, false, false);
        }

        /// <summary>
        /// A curved patch hugging the front of the egg (toward local +Z), a little above its surface.
        /// UV (0,0) is the lower left corner as seen from outside. The face texture goes here.
        /// </summary>
        public static Mesh FacePatch(float y0, float y1, float halfAngleDeg, int cols, int rows, float lift)
        {
            EnsureProfile();
            float half = halfAngleDeg * Mathf.Deg2Rad;
            List<Vector3> v = new List<Vector3>((cols + 1) * (rows + 1));
            List<Vector3> n = new List<Vector3>((cols + 1) * (rows + 1));
            List<Vector2> uv = new List<Vector2>((cols + 1) * (rows + 1));
            List<int> t = new List<int>(cols * rows * 6);

            for (int r = 0; r <= rows; r++)
            {
                float y = Mathf.Lerp(y0, y1, (float)r / rows);
                float radius;
                Vector2 nrm;
                EggAt(y, out radius, out nrm);
                for (int c = 0; c <= cols; c++)
                {
                    float u = (float)c / cols;
                    float phi = Mathf.Lerp(-half, half, u);
                    float s = Mathf.Sin(phi);
                    float co = Mathf.Cos(phi);
                    float rr = radius + nrm.x * lift;
                    v.Add(new Vector3(rr * s, y + nrm.y * lift, rr * co));
                    n.Add(new Vector3(nrm.x * s, nrm.y, nrm.x * co));
                    // Seen from outside, +X is on the left, so U runs the other way.
                    uv.Add(new Vector2(1f - u, (float)r / rows));
                }
            }

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int a = r * (cols + 1) + c;
                    int b = a + 1;
                    int cc = a + cols + 1;
                    int d = cc + 1;
                    Vector3 want = n[a] + n[b] + n[cc] + n[d];
                    AddTri(t, v, a, cc, b, want);
                    AddTri(t, v, b, cc, d, want);
                }
            }

            return Build("EggFace", v, n, uv, t, false, false);
        }

        /// <summary>
        /// An open funnel-shaped band that swirls round the foot of the egg, wider at the top, so the
        /// spin streaks stay visible from a high camera. UV: U runs around, V from the bottom edge to the top.
        /// </summary>
        public static Mesh Ribbon(float y0, float y1, float r0, float r1, int segments)
        {
            List<Vector3> v = new List<Vector3>((segments + 1) * 2);
            List<Vector3> n = new List<Vector3>((segments + 1) * 2);
            List<Vector2> uv = new List<Vector2>((segments + 1) * 2);
            List<int> t = new List<int>(segments * 6);

            Vector2 slant = new Vector2(y1 - y0, -(r1 - r0)).normalized;
            for (int row = 0; row < 2; row++)
            {
                float y = row == 0 ? y0 : y1;
                float r = row == 0 ? r0 : r1;
                for (int j = 0; j <= segments; j++)
                {
                    float phi = (float)j / segments * Mathf.PI * 2f;
                    float s = Mathf.Sin(phi);
                    float c = Mathf.Cos(phi);
                    v.Add(new Vector3(r * s, y, r * c));
                    n.Add(new Vector3(slant.x * s, slant.y, slant.x * c));
                    uv.Add(new Vector2((float)j / segments, row));
                }
            }

            for (int j = 0; j < segments; j++)
            {
                int a = j;
                int b = j + 1;
                int c = j + segments + 1;
                int d = c + 1;
                Vector3 want = n[a] + n[b] + n[c] + n[d];
                AddTri(t, v, a, c, b, want);
                AddTri(t, v, b, c, d, want);
            }

            return Build("Ribbon", v, n, uv, t, false, false);
        }

        // ---- Flat things on the floor ----

        /// <summary>A flat disc facing up, centered on the origin. UV = position * uvScale + uvOffset.</summary>
        public static Mesh Disc(float radius, int segments, float uvScale, float uvOffset)
        {
            List<Vector3> v = new List<Vector3>(segments + 1);
            List<Vector3> n = new List<Vector3>(segments + 1);
            List<Vector2> uv = new List<Vector2>(segments + 1);
            List<int> t = new List<int>(segments * 3);

            v.Add(Vector3.zero);
            n.Add(Vector3.up);
            uv.Add(new Vector2(uvOffset, uvOffset));
            for (int i = 0; i < segments; i++)
            {
                float a = (float)i / segments * Mathf.PI * 2f;
                Vector3 p = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                v.Add(p);
                n.Add(Vector3.up);
                uv.Add(new Vector2(p.x * uvScale + uvOffset, p.z * uvScale + uvOffset));
            }

            for (int i = 0; i < segments; i++)
            {
                AddTri(t, v, 0, 1 + i, 1 + (i + 1) % segments, Vector3.up);
            }

            return Build("Disc", v, n, uv, t, false, false);
        }

        /// <summary>A flat strip facing up: 1 wide (X from -0.5 to 0.5), 1 long (Z from 0 to 1).</summary>
        public static Mesh LaneQuad()
        {
            List<Vector3> v = new List<Vector3>
            {
                new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f),
                new Vector3(-0.5f, 0f, 1f), new Vector3(0.5f, 0f, 1f)
            };
            List<Vector3> n = new List<Vector3> { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            List<Vector2> uv = new List<Vector2>
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f)
            };
            List<int> t = new List<int>();
            AddTri(t, v, 0, 2, 1, Vector3.up);
            AddTri(t, v, 1, 2, 3, Vector3.up);
            return Build("Lane", v, n, uv, t, false, false);
        }

        /// <summary>A flat ring facing up. UV x is 0 at the inner edge and 1 at the outer edge.</summary>
        public static Mesh Ring(float outer, float inner, int segments)
        {
            List<Vector3> v = new List<Vector3>(segments * 2);
            List<Vector3> n = new List<Vector3>(segments * 2);
            List<Vector2> uv = new List<Vector2>(segments * 2);
            List<int> t = new List<int>(segments * 6);

            for (int i = 0; i < segments; i++)
            {
                float a = (float)i / segments * Mathf.PI * 2f;
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);
                v.Add(new Vector3(c * outer, 0f, s * outer));
                v.Add(new Vector3(c * inner, 0f, s * inner));
                n.Add(Vector3.up);
                n.Add(Vector3.up);
                uv.Add(new Vector2(1f, (float)i / segments));
                uv.Add(new Vector2(0f, (float)i / segments));
            }

            for (int i = 0; i < segments; i++)
            {
                int a0 = i * 2;
                int a1 = ((i + 1) % segments) * 2;
                AddTri(t, v, a0, a1, a0 + 1, Vector3.up);
                AddTri(t, v, a0 + 1, a1, a1 + 1, Vector3.up);
            }

            return Build("Ring", v, n, uv, t, false, false);
        }

        // ---- Small shapes for effects ----

        /// <summary>A unit sphere.</summary>
        public static Mesh Sphere(int lon, int lat)
        {
            List<Vector3> v = new List<Vector3>((lon + 1) * (lat + 1));
            List<Vector3> n = new List<Vector3>((lon + 1) * (lat + 1));
            List<Vector2> uv = new List<Vector2>((lon + 1) * (lat + 1));
            List<int> t = new List<int>(lon * lat * 6);

            for (int i = 0; i <= lat; i++)
            {
                float theta = Mathf.PI * i / lat;
                float y = Mathf.Cos(theta);
                float r = Mathf.Sin(theta);
                for (int j = 0; j <= lon; j++)
                {
                    float phi = Mathf.PI * 2f * j / lon;
                    Vector3 p = new Vector3(r * Mathf.Sin(phi), y, r * Mathf.Cos(phi));
                    v.Add(p);
                    n.Add(p);
                    uv.Add(new Vector2((float)j / lon, 1f - (float)i / lat));
                }
            }

            for (int i = 0; i < lat; i++)
            {
                for (int j = 0; j < lon; j++)
                {
                    int a = i * (lon + 1) + j;
                    int b = a + 1;
                    int c = a + lon + 1;
                    int d = c + 1;
                    Vector3 want = n[a] + n[b] + n[c] + n[d];
                    AddTri(t, v, a, c, b, want);
                    AddTri(t, v, b, c, d, want);
                }
            }

            return Build("Sphere", v, n, uv, t, false, false);
        }

        /// <summary>
        /// A flat comic star in the XY plane facing -Z (toward a camera that looks along +Z).
        /// Outer radius 1, inner radius as given.
        /// </summary>
        public static Mesh Star(int points, float inner)
        {
            int count = points * 2;
            List<Vector3> v = new List<Vector3>(count + 1);
            List<Vector3> n = new List<Vector3>(count + 1);
            List<Vector2> uv = new List<Vector2>(count + 1);
            List<int> t = new List<int>(count * 3);

            Vector3 facing = new Vector3(0f, 0f, -1f);
            v.Add(Vector3.zero);
            n.Add(facing);
            uv.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < count; i++)
            {
                float a = Mathf.PI * 0.5f + i * Mathf.PI / points;
                float r = (i & 1) == 0 ? 1f : inner;
                v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f));
                n.Add(facing);
                uv.Add(new Vector2(0.5f + Mathf.Cos(a) * r * 0.5f, 0.5f + Mathf.Sin(a) * r * 0.5f));
            }

            for (int i = 0; i < count; i++)
            {
                AddTri(t, v, 0, 1 + i, 1 + (i + 1) % count, facing);
            }

            return Build("Star", v, n, uv, t, false, false);
        }

        /// <summary>
        /// A curved piece of eggshell with thickness, centered on its own middle. The outside faces +Z.
        /// Outside vertices use the left half of a 2x1 palette texture, inside and edges the right half.
        /// </summary>
        public static Mesh Shard(int seed, int sides)
        {
            ViewRng rng = new ViewRng((uint)(seed * 7919 + 13));
            const float thick = 0.16f;
            Vector3[] rim = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float ang = (i + rng.Range(-0.3f, 0.3f)) / sides * Mathf.PI * 2f;
                float reach = rng.Range(0.42f, 0.82f);
                rim[i] = new Vector3(Mathf.Sin(reach) * Mathf.Cos(ang), Mathf.Sin(reach) * Mathf.Sin(ang), Mathf.Cos(reach));
            }

            Vector3 shift = new Vector3(0f, 0f, 1f - thick * 0.5f);
            Vector2 outerUv = new Vector2(0.25f, 0.5f);
            Vector2 innerUv = new Vector2(0.75f, 0.5f);
            List<Vector3> v = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<int> t = new List<int>();

            int oc = v.Count;
            v.Add(new Vector3(0f, 0f, 1f) - shift);
            uv.Add(outerUv);
            for (int i = 0; i < sides; i++)
            {
                v.Add(rim[i] - shift);
                uv.Add(outerUv);
            }

            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                AddTri(t, v, oc, oc + 1 + i, oc + 1 + j, rim[i] + rim[j] + Vector3.forward);
            }

            int ic = v.Count;
            v.Add(new Vector3(0f, 0f, 1f - thick) - shift);
            uv.Add(innerUv);
            for (int i = 0; i < sides; i++)
            {
                v.Add(rim[i] * (1f - thick) - shift);
                uv.Add(innerUv);
            }

            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                AddTri(t, v, ic, ic + 1 + i, ic + 1 + j, -(rim[i] + rim[j] + Vector3.forward));
            }

            for (int i = 0; i < sides; i++)
            {
                int j = (i + 1) % sides;
                int w = v.Count;
                v.Add(rim[i] - shift);
                v.Add(rim[j] - shift);
                v.Add(rim[j] * (1f - thick) - shift);
                v.Add(rim[i] * (1f - thick) - shift);
                for (int k = 0; k < 4; k++)
                {
                    uv.Add(innerUv);
                }

                Vector3 mid = rim[i] + rim[j];
                Vector3 want = new Vector3(mid.x, mid.y, 0f);
                AddTri(t, v, w, w + 1, w + 2, want);
                AddTri(t, v, w, w + 2, w + 3, want);
            }

            return Build("Shard", v, null, uv, t, true, false);
        }

        // ---- Arena ----

        /// <summary>
        /// The shallow bowl floor: height = depth * (r / arenaRadius)^2, so the center is the lowest point.
        /// UV maps the arena disc to 0..1 for the swirl texture.
        /// </summary>
        public static Mesh Bowl(float meshRadius, float arenaRadius, float depth, int rings, int segments)
        {
            List<Vector3> v = new List<Vector3>(rings * segments + 1);
            List<Vector3> n = new List<Vector3>(rings * segments + 1);
            List<Vector2> uv = new List<Vector2>(rings * segments + 1);
            List<int> t = new List<int>(rings * segments * 6);

            float k = 2f * depth / (arenaRadius * arenaRadius);
            v.Add(Vector3.zero);
            n.Add(Vector3.up);
            uv.Add(new Vector2(0.5f, 0.5f));
            for (int ring = 1; ring <= rings; ring++)
            {
                float r = meshRadius * ring / rings;
                float h = depth * (r * r) / (arenaRadius * arenaRadius);
                float slope = k * r;
                for (int j = 0; j < segments; j++)
                {
                    float a = (float)j / segments * Mathf.PI * 2f;
                    float c = Mathf.Cos(a);
                    float s = Mathf.Sin(a);
                    v.Add(new Vector3(c * r, h, s * r));
                    n.Add(new Vector3(-slope * c, 1f, -slope * s).normalized);
                    uv.Add(new Vector2(c * r / (2f * arenaRadius) + 0.5f, s * r / (2f * arenaRadius) + 0.5f));
                }
            }

            for (int j = 0; j < segments; j++)
            {
                AddTri(t, v, 0, 1 + j, 1 + (j + 1) % segments, Vector3.up);
            }

            for (int ring = 1; ring < rings; ring++)
            {
                int inner = 1 + (ring - 1) * segments;
                int outer = 1 + ring * segments;
                for (int j = 0; j < segments; j++)
                {
                    int jn = (j + 1) % segments;
                    AddTri(t, v, inner + j, outer + j, inner + jn, Vector3.up);
                    AddTri(t, v, inner + jn, outer + j, outer + jn, Vector3.up);
                }
            }

            return Build("Bowl", v, n, uv, t, false, false);
        }

        /// <summary>
        /// Every group-th block of the rim cap around the arena. Blocks of one group share a color,
        /// so three groups make the cream, pink and lavender pattern with three meshes.
        /// </summary>
        public static Mesh Rim(float arenaRadius, float edgeHeight, float thickness, float height, int blocks, int group, int groups, int arcSteps)
        {
            int rows = RimA.Length;
            Vector2[] n2 = new Vector2[rows];
            for (int i = 0; i < rows; i++)
            {
                int lo = Mathf.Max(i - 1, 0);
                int hi = Mathf.Min(i + 1, rows - 1);
                float dx = (RimA[hi] - RimA[lo]) * thickness;
                float dy = (RimB[hi] - RimB[lo]) * height;
                n2[i] = new Vector2(-dy, dx).normalized;
            }

            List<Vector3> v = new List<Vector3>();
            List<Vector3> n = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<int> t = new List<int>();

            float step = Mathf.PI * 2f / blocks;
            for (int block = group; block < blocks; block += groups)
            {
                int first = v.Count;
                for (int col = 0; col <= arcSteps; col++)
                {
                    float ang = (block + (float)col / arcSteps) * step;
                    float ca = Mathf.Cos(ang);
                    float sa = Mathf.Sin(ang);
                    for (int i = 0; i < rows; i++)
                    {
                        float r = arenaRadius + RimA[i] * thickness;
                        float y = edgeHeight + RimB[i] * height;
                        v.Add(new Vector3(ca * r, y, sa * r));
                        n.Add(new Vector3(n2[i].x * ca, n2[i].y, n2[i].x * sa));
                        uv.Add(new Vector2((float)col / arcSteps, (float)i / (rows - 1)));
                    }
                }

                for (int col = 0; col < arcSteps; col++)
                {
                    for (int i = 0; i < rows - 1; i++)
                    {
                        int a = first + col * rows + i;
                        int b = a + 1;
                        int c = a + rows;
                        int d = c + 1;
                        Vector3 want = n[a] + n[b] + n[c] + n[d];
                        AddTri(t, v, a, c, b, want);
                        AddTri(t, v, b, c, d, want);
                    }
                }
            }

            return Build("Rim" + group, v, n, uv, t, false, false);
        }

        /// <summary>An open cylinder wall facing outward.</summary>
        public static Mesh Wall(float radius, float y0, float y1, int segments, float uRepeat, float vRepeat)
        {
            List<Vector3> v = new List<Vector3>((segments + 1) * 2);
            List<Vector3> n = new List<Vector3>((segments + 1) * 2);
            List<Vector2> uv = new List<Vector2>((segments + 1) * 2);
            List<int> t = new List<int>(segments * 6);

            for (int row = 0; row < 2; row++)
            {
                float y = row == 0 ? y0 : y1;
                for (int j = 0; j <= segments; j++)
                {
                    float a = (float)j / segments * Mathf.PI * 2f;
                    float c = Mathf.Cos(a);
                    float s = Mathf.Sin(a);
                    v.Add(new Vector3(c * radius, y, s * radius));
                    n.Add(new Vector3(c, 0f, s));
                    uv.Add(new Vector2((float)j / segments * uRepeat, row * vRepeat));
                }
            }

            for (int j = 0; j < segments; j++)
            {
                int a = j;
                int b = j + 1;
                int c = j + segments + 1;
                int d = c + 1;
                Vector3 want = n[a] + n[b];
                AddTri(t, v, a, c, b, want);
                AddTri(t, v, b, c, d, want);
            }

            return Build("Wall", v, n, uv, t, false, false);
        }

        // ---- Helpers ----

        /// <summary>Radius and outward 2D normal (radial, up) of the egg silhouette at a height.</summary>
        private static void EggAt(float y, out float radius, out Vector2 normal)
        {
            EnsureProfile();
            int last = profileY.Length - 1;
            if (y <= profileY[0])
            {
                radius = profileR[0];
                normal = profileN[0];
                return;
            }

            for (int i = 0; i < last; i++)
            {
                if (y <= profileY[i + 1])
                {
                    float f = Mathf.InverseLerp(profileY[i], profileY[i + 1], y);
                    radius = Mathf.Lerp(profileR[i], profileR[i + 1], f);
                    normal = Vector2.Lerp(profileN[i], profileN[i + 1], f).normalized;
                    return;
                }
            }

            radius = profileR[last];
            normal = profileN[last];
        }

        private static void EnsureProfile()
        {
            if (profileR != null)
            {
                return;
            }

            const int sub = 6;
            int count = EggControlPoints.Length;
            int total = (count - 1) * sub + 1;
            float[] pr = new float[total];
            float[] py = new float[total];
            Vector2[] pn = new Vector2[total];

            int idx = 0;
            for (int i = 0; i < count - 1; i++)
            {
                Vector2 p0 = EggControlPoints[Mathf.Max(i - 1, 0)];
                Vector2 p1 = EggControlPoints[i];
                Vector2 p2 = EggControlPoints[i + 1];
                Vector2 p3 = EggControlPoints[Mathf.Min(i + 2, count - 1)];
                for (int s = 0; s < sub; s++)
                {
                    Vector2 p = CatmullRom(p0, p1, p2, p3, (float)s / sub);
                    pr[idx] = Mathf.Max(0f, p.x);
                    py[idx] = Mathf.Max(0f, p.y);
                    idx++;
                }
            }

            pr[idx] = EggControlPoints[count - 1].x;
            py[idx] = EggControlPoints[count - 1].y;

            for (int i = 0; i < total; i++)
            {
                if (pr[i] < 0.0001f)
                {
                    pn[i] = new Vector2(0f, i == 0 ? -1f : 1f);
                    continue;
                }

                int lo = Mathf.Max(i - 1, 0);
                int hi = Mathf.Min(i + 1, total - 1);
                Vector2 nrm = new Vector2(py[hi] - py[lo], -(pr[hi] - pr[lo]));
                pn[i] = nrm.sqrMagnitude > 0f ? nrm.normalized : new Vector2(1f, 0f);
            }

            profileR = pr;
            profileY = py;
            profileN = pn;
        }

        private static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            return 0.5f * ((2f * p1) + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
        }

        /// <summary>Add a triangle, flipping it if needed so its front faces the wanted direction.</summary>
        private static void AddTri(List<int> tris, List<Vector3> verts, int a, int b, int c, Vector3 want)
        {
            Vector3 normal = Vector3.Cross(verts[b] - verts[a], verts[c] - verts[a]);
            if (normal.sqrMagnitude < 1e-12f)
            {
                return;
            }

            if (Vector3.Dot(normal, want) < 0f)
            {
                int swap = b;
                b = c;
                c = swap;
            }

            tris.Add(a);
            tris.Add(b);
            tris.Add(c);
        }

        private static Mesh Build(string name, List<Vector3> v, List<Vector3> n, List<Vector2> uv, List<int> t, bool recalculate, bool readable)
        {
            Mesh mesh = new Mesh();
            mesh.name = name;
            mesh.SetVertices(v);
            if (n != null)
            {
                mesh.SetNormals(n);
            }

            if (uv != null)
            {
                mesh.SetUVs(0, uv);
            }

            mesh.SetTriangles(t, 0);
            if (n == null || recalculate)
            {
                mesh.RecalculateNormals();
            }

            mesh.RecalculateBounds();
            if (!readable)
            {
                mesh.UploadMeshData(true);
            }

            return mesh;
        }
    }
}
