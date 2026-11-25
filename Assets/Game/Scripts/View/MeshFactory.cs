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
        /// <summary>Height of the egg model in units of its body radius (the body is 2 wide, so a classic 1.4 to 1).</summary>
        public const float EggHeight = 2.8f;

        /// <summary>Height of the egg's widest point above its bottom, in body radii. The base below it is the blunt end.</summary>
        public const float EggBelly = 1.17f;

        /// <summary>How far below the floor edge the rim cap's lower lip hangs, as a fraction of the rim height.</summary>
        public const float RimLip = 0.25f;

        // The egg is two half super-ellipses that meet at the belly: a rounder blunt base below, a narrower and
        // slightly more pointed top above (an exponent of 2 is a plain ellipse). The model has its bottom at the
        // origin, a body radius of 1, and its tip at EggHeight.
        private const float EggLowerExp = 2f;
        private const float EggUpperExp = 1.85f;
        private const int EggHalfRows = 12;

        // Cross section of the rim cap: radial offset (fraction of thickness) and height (fraction of rim height).
        private static readonly float[] RimA = { -0.12f, -0.02f, 0.00f, 0.06f, 0.20f, 0.45f, 0.72f, 0.90f, 0.98f, 1.00f };
        private static readonly float[] RimB = { -0.10f, 0.00f, 0.38f, 0.78f, 0.96f, 1.00f, 0.94f, 0.70f, 0.30f, -RimLip };

        private static float[] profileR;
        private static float[] profileY;
        private static Vector2[] profileN;

        // ---- Egg ----

        /// <summary>The egg body: a lathe around Y with its bottom at the origin and a body radius of 1.</summary>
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

        /// <summary>Radius of the egg at a height (model units). Zero at and beyond the two ends.</summary>
        public static float EggRadiusAt(float y)
        {
            if (y <= 0f || y >= EggHeight)
            {
                return 0f;
            }

            float radius;
            Vector2 normal;
            EggAt(y, out radius, out normal);
            return radius;
        }

        /// <summary>
        /// Ribbons that spiral round the egg's long axis (the Y axis), rising from y0 to y1. Each makes the given
        /// number of turns, rides just outside the shell (never closer to the axis than minRadius, so the part that
        /// climbs past the head still loops round it), and has its width leaning outward by flareDeg. The head of
        /// each ribbon is at the end where the angle is largest, so the mesh leads when it turns toward +X from +Z.
        /// UV: U runs along the ribbon (1 at the head), V across it. The ribbons are meant for a two-sided material.
        /// </summary>
        public static Mesh SpinRibbons(int count, int segments, float y0, float y1, float turns, float width, float flareDeg, float shellScale, float shellGap, float minRadius)
        {
            EnsureProfile();
            int cols = segments + 1;
            List<Vector3> v = new List<Vector3>(count * cols * 2);
            List<Vector3> n = new List<Vector3>(count * cols * 2);
            List<Vector2> uv = new List<Vector2>(count * cols * 2);
            List<int> t = new List<int>(count * segments * 6);

            float flare = flareDeg * Mathf.Deg2Rad;
            float sinF = Mathf.Sin(flare);
            float cosF = Mathf.Cos(flare);
            for (int k = 0; k < count; k++)
            {
                float phase = (float)k / count * Mathf.PI * 2f;
                int first = v.Count;
                for (int i = 0; i <= segments; i++)
                {
                    float s = (float)i / segments;
                    float y = Mathf.Lerp(y0, y1, s);
                    float radius = Mathf.Max(EggRadiusAt(y) * shellScale + shellGap, minRadius);
                    float phi = phase + s * turns * Mathf.PI * 2f;
                    float sp = Mathf.Sin(phi);
                    float cp = Mathf.Cos(phi);
                    float half = width * 0.5f * RibbonTaper(s);
                    Vector3 mid = new Vector3(radius * sp, y, radius * cp);
                    Vector3 across = new Vector3(sinF * sp, cosF, sinF * cp);
                    Vector3 outward = new Vector3(cosF * sp, -sinF, cosF * cp);
                    v.Add(mid - across * half);
                    n.Add(outward);
                    uv.Add(new Vector2(s, 0f));
                    v.Add(mid + across * half);
                    n.Add(outward);
                    uv.Add(new Vector2(s, 1f));
                }

                for (int i = 0; i < segments; i++)
                {
                    int a = first + i * 2;
                    AddTri(t, v, a, a + 2, a + 1, n[a]);
                    AddTri(t, v, a + 1, a + 2, a + 3, n[a]);
                }
            }

            return Build("SpinRibbons", v, n, uv, t, false, false);
        }

        /// <summary>
        /// The comet trail: ribbons wound round a line that runs along +Y from 0 to 1 (the egg is at 0, the tail at
        /// 1; the owner scales and turns it so +Y points backward). The winding radius shrinks from r0 to r1, the
        /// width is a share of the length. UV: U is 1 at the egg and 0 at the tail, V across.
        /// </summary>
        public static Mesh TrailRibbons(int count, int segments, float turns, float r0, float r1, float width)
        {
            int cols = segments + 1;
            List<Vector3> v = new List<Vector3>(count * cols * 2);
            List<Vector3> n = new List<Vector3>(count * cols * 2);
            List<Vector2> uv = new List<Vector2>(count * cols * 2);
            List<int> t = new List<int>(count * segments * 6);

            for (int k = 0; k < count; k++)
            {
                float phase = (float)k / count * Mathf.PI * 2f;
                int first = v.Count;
                for (int i = 0; i <= segments; i++)
                {
                    float s = (float)i / segments;
                    float radius = Mathf.Lerp(r0, r1, Mathf.Pow(s, 0.8f));
                    float phi = phase + s * turns * Mathf.PI * 2f;
                    float sp = Mathf.Sin(phi);
                    float cp = Mathf.Cos(phi);
                    float half = width * 0.5f * Mathf.Pow(1f - s, 0.7f);
                    Vector3 outward = new Vector3(sp, 0f, cp);
                    Vector3 mid = new Vector3(radius * sp, s, radius * cp);
                    v.Add(mid - new Vector3(0f, half, 0f));
                    n.Add(outward);
                    uv.Add(new Vector2(1f - s, 0f));
                    v.Add(mid + new Vector3(0f, half, 0f));
                    n.Add(outward);
                    uv.Add(new Vector2(1f - s, 1f));
                }

                for (int i = 0; i < segments; i++)
                {
                    int a = first + i * 2;
                    AddTri(t, v, a, a + 2, a + 1, n[a]);
                    AddTri(t, v, a + 1, a + 2, a + 3, n[a]);
                }
            }

            return Build("TrailRibbons", v, n, uv, t, false, false);
        }

        /// <summary>1 in the middle of a ribbon and 0 at both ends, so the ends close to a point.</summary>
        private static float RibbonTaper(float s)
        {
            return Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * s)), 0.6f);
        }

        /// <summary>
        /// How high a tilted egg has to be lifted so its rounded bottom rests on the floor instead of sinking in.
        /// The bottom is treated as an ellipse (half width 1, half height EggBelly) that was turned by the angle whose
        /// cosine is given (1 is upright). Returns model units; zero when upright.
        /// </summary>
        public static float RestLift(float cosTilt)
        {
            float c = Mathf.Clamp(cosTilt, 0f, 1f);
            float s2 = 1f - c * c;
            return Mathf.Sqrt(s2 + EggBelly * EggBelly * c * c) - EggBelly * c;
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

        /// <summary>
        /// A flat ring facing up. UV x is 0 at the inner edge and 1 at the outer edge, UV y runs once round
        /// (the first and last column share a position but not a UV, so textures wrap cleanly).
        /// </summary>
        public static Mesh Ring(float outer, float inner, int segments)
        {
            List<Vector3> v = new List<Vector3>((segments + 1) * 2);
            List<Vector3> n = new List<Vector3>((segments + 1) * 2);
            List<Vector2> uv = new List<Vector2>((segments + 1) * 2);
            List<int> t = new List<int>(segments * 6);

            for (int i = 0; i <= segments; i++)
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
                int a1 = (i + 1) * 2;
                AddTri(t, v, a0, a1, a0 + 1, Vector3.up);
                AddTri(t, v, a0 + 1, a1, a1 + 1, Vector3.up);
            }

            return Build("Ring", v, n, uv, t, false, false);
        }

        /// <summary>
        /// A flat piece of a ring facing up, centered on +Z (the forward direction of whatever carries it) and
        /// arcDeg wide. UV x is 0 at the inner edge and 1 at the outer edge, UV y runs from 0 at one end of
        /// the arc to 1 at the other.
        /// </summary>
        public static Mesh Arc(float outer, float inner, float arcDeg, int segments)
        {
            segments = Mathf.Max(2, segments);
            List<Vector3> v = new List<Vector3>((segments + 1) * 2);
            List<Vector3> n = new List<Vector3>((segments + 1) * 2);
            List<Vector2> uv = new List<Vector2>((segments + 1) * 2);
            List<int> t = new List<int>(segments * 6);

            float half = Mathf.Clamp(arcDeg, 1f, 360f) * 0.5f * Mathf.Deg2Rad;
            for (int i = 0; i <= segments; i++)
            {
                float along = (float)i / segments;
                float a = Mathf.Lerp(-half, half, along);
                float s = Mathf.Sin(a);
                float c = Mathf.Cos(a);
                v.Add(new Vector3(s * outer, 0f, c * outer));
                v.Add(new Vector3(s * inner, 0f, c * inner));
                n.Add(Vector3.up);
                n.Add(Vector3.up);
                uv.Add(new Vector2(1f, along));
                uv.Add(new Vector2(0f, along));
            }

            for (int i = 0; i < segments; i++)
            {
                int a0 = i * 2;
                int a1 = (i + 1) * 2;
                AddTri(t, v, a0, a1, a0 + 1, Vector3.up);
                AddTri(t, v, a0 + 1, a1, a1 + 1, Vector3.up);
            }

            return Build("Arc", v, n, uv, t, false, false);
        }

        /// <summary>
        /// Flat bands facing up whose vertices the owner moves every frame (bands arcs, each with segments quads).
        /// UV: U is 1 at the head (the first column) and 0 at the tail, V is 0 on one edge and 1 on the other.
        /// The mesh stays readable and keeps one huge bound, so it is never culled while it moves.
        /// </summary>
        public static Mesh ArcBands(int bands, int segments)
        {
            int cols = segments + 1;
            List<Vector3> v = new List<Vector3>(bands * cols * 2);
            List<Vector3> n = new List<Vector3>(bands * cols * 2);
            List<Vector2> uv = new List<Vector2>(bands * cols * 2);
            List<int> t = new List<int>(bands * segments * 6);

            for (int b = 0; b < bands; b++)
            {
                int first = v.Count;
                for (int i = 0; i <= segments; i++)
                {
                    float u = 1f - (float)i / segments;
                    v.Add(new Vector3(i, 0f, 0f));
                    v.Add(new Vector3(i, 0f, 1f));
                    n.Add(Vector3.up);
                    n.Add(Vector3.up);
                    uv.Add(new Vector2(u, 0f));
                    uv.Add(new Vector2(u, 1f));
                }

                // One winding only: the band swings both ways, so its material is two-sided.
                for (int i = 0; i < segments; i++)
                {
                    int a = first + i * 2;
                    t.Add(a);
                    t.Add(a + 2);
                    t.Add(a + 1);
                    t.Add(a + 1);
                    t.Add(a + 2);
                    t.Add(a + 3);
                }
            }

            Mesh mesh = Build("ArcBands", v, n, uv, t, false, true);
            mesh.MarkDynamic();
            mesh.bounds = new Bounds(Vector3.zero, new Vector3(200f, 40f, 200f));
            return mesh;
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

        // ---- The stand-in hammer (only used when the carrot hammer model is missing) ----

        /// <summary>A capped cylinder of radius 1 whose axis runs along +Y from 0 to 1.</summary>
        public static Mesh Cylinder(int segments)
        {
            List<Vector3> v = new List<Vector3>((segments + 1) * 4 + 2);
            List<Vector3> n = new List<Vector3>((segments + 1) * 4 + 2);
            List<Vector2> uv = new List<Vector2>((segments + 1) * 4 + 2);
            List<int> t = new List<int>(segments * 12);

            for (int row = 0; row < 2; row++)
            {
                for (int j = 0; j <= segments; j++)
                {
                    float a = (float)j / segments * Mathf.PI * 2f;
                    float s = Mathf.Sin(a);
                    float c = Mathf.Cos(a);
                    v.Add(new Vector3(s, row, c));
                    n.Add(new Vector3(s, 0f, c));
                    uv.Add(new Vector2((float)j / segments, row));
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

            for (int cap = 0; cap < 2; cap++)
            {
                int center = v.Count;
                Vector3 normal = cap == 0 ? Vector3.down : Vector3.up;
                v.Add(new Vector3(0f, cap, 0f));
                n.Add(normal);
                uv.Add(new Vector2(0.5f, 0.5f));
                for (int j = 0; j < segments; j++)
                {
                    float a = (float)j / segments * Mathf.PI * 2f;
                    v.Add(new Vector3(Mathf.Sin(a), cap, Mathf.Cos(a)));
                    n.Add(normal);
                    uv.Add(new Vector2(0.5f, 0.5f));
                }

                for (int j = 0; j < segments; j++)
                {
                    AddTri(t, v, center, center + 1 + j, center + 1 + (j + 1) % segments, normal);
                }
            }

            return Build("Cylinder", v, n, uv, t, false, false);
        }

        /// <summary>
        /// The carrot head of the stand-in hammer, in hammer space: its long axis along X, the blunt striking face
        /// toward -X (x from -0.37) and the tip toward +X (to 0.47), 0.42 thick, centered on z = 0.75.
        /// </summary>
        public static Mesh CarrotHead(int segments)
        {
            float[] a = { -0.37f, -0.37f, -0.355f, -0.33f, -0.26f, -0.10f, 0.08f, 0.25f, 0.38f, 0.45f, 0.47f };
            float[] r = { 0.00f, 0.13f, 0.185f, 0.205f, 0.21f, 0.205f, 0.18f, 0.13f, 0.075f, 0.035f, 0.00f };
            return Lathe("CarrotHead", r, a, segments, new Vector3(0f, 0f, 0.75f), new Vector3(1f, 0f, 0f), new Vector3(0f, 1f, 0f), new Vector3(0f, 0f, 1f));
        }

        /// <summary>
        /// A surface of revolution around an axis. The profile lists radius r and position a along the axis,
        /// from one pole to the other; side1 and side2 are two perpendicular unit vectors across the axis.
        /// </summary>
        private static Mesh Lathe(string name, float[] r, float[] a, int segments, Vector3 origin, Vector3 axis, Vector3 side1, Vector3 side2)
        {
            int rows = r.Length;
            List<Vector3> v = new List<Vector3>(rows * (segments + 1));
            List<Vector3> n = new List<Vector3>(rows * (segments + 1));
            List<Vector2> uv = new List<Vector2>(rows * (segments + 1));
            List<int> t = new List<int>(rows * segments * 6);

            for (int i = 0; i < rows; i++)
            {
                int lo = Mathf.Max(i - 1, 0);
                int hi = Mathf.Min(i + 1, rows - 1);
                Vector2 nrm = new Vector2(a[hi] - a[lo], -(r[hi] - r[lo]));
                nrm = nrm.sqrMagnitude > 0f ? nrm.normalized : new Vector2(1f, 0f);
                for (int j = 0; j <= segments; j++)
                {
                    float phi = (float)j / segments * Mathf.PI * 2f;
                    Vector3 radial = side1 * Mathf.Sin(phi) + side2 * Mathf.Cos(phi);
                    v.Add(origin + axis * a[i] + radial * r[i]);
                    n.Add(radial * nrm.x + axis * nrm.y);
                    uv.Add(new Vector2((float)j / segments, (float)i / (rows - 1)));
                }
            }

            for (int i = 0; i < rows - 1; i++)
            {
                for (int j = 0; j < segments; j++)
                {
                    int p = i * (segments + 1) + j;
                    int q = p + 1;
                    int s = p + segments + 1;
                    int u = s + 1;
                    Vector3 want = n[p] + n[q] + n[s] + n[u];
                    AddTri(t, v, p, s, q, want);
                    AddTri(t, v, q, s, u, want);
                }
            }

            return Build(name, v, n, uv, t, false, false);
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

            int total = EggHalfRows * 2 + 1;
            float[] pr = new float[total];
            float[] py = new float[total];
            Vector2[] pn = new Vector2[total];

            // Lower half: from the bottom pole (angle 90 degrees) up to the belly (0). Upper half: belly up to the tip.
            float lowerPow = 2f / EggLowerExp;
            float upperPow = 2f / EggUpperExp;
            for (int i = 0; i <= EggHalfRows; i++)
            {
                float angle = (1f - (float)i / EggHalfRows) * Mathf.PI * 0.5f;
                pr[i] = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle)), lowerPow);
                py[i] = EggBelly * (1f - Mathf.Pow(Mathf.Max(0f, Mathf.Sin(angle)), lowerPow));
            }

            for (int i = 1; i <= EggHalfRows; i++)
            {
                float angle = (float)i / EggHalfRows * Mathf.PI * 0.5f;
                pr[EggHalfRows + i] = Mathf.Pow(Mathf.Max(0f, Mathf.Cos(angle)), upperPow);
                py[EggHalfRows + i] = EggBelly + (EggHeight - EggBelly) * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(angle)), upperPow);
            }

            pr[0] = 0f;
            py[0] = 0f;
            pr[total - 1] = 0f;
            py[total - 1] = EggHeight;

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
