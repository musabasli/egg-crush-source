using System.Collections.Generic;
using UnityEngine;

namespace EasterGame
{
    /// <summary>The looks an egg's face can have. The numbers index ViewAssets.Faces.</summary>
    public enum FaceKind
    {
        Happy = 0,
        Angry = 1,
        Hurt = 2,
        Pain = 3,
        Dizzy = 4
    }

    /// <summary>Painted decoration on an egg's shell.</summary>
    public enum PatternKind
    {
        None = 0,
        Zigzag = 1,
        Dots = 2,
        Stripes = 3,
        BigDots = 4
    }

    /// <summary>A tiny software painter on a Color32 buffer: anti-aliased ellipses and thick lines.</summary>
    internal sealed class Painter
    {
        public readonly int W;
        public readonly int H;
        public readonly Color32[] Px;
        private readonly bool wrap;

        public Painter(int w, int h, Color clear, bool wrapEdges)
        {
            W = w;
            H = h;
            wrap = wrapEdges;
            Px = new Color32[w * h];
            Color32 c = clear;
            for (int i = 0; i < Px.Length; i++)
            {
                Px[i] = c;
            }
        }

        /// <summary>Blend a color over one pixel with the given coverage (0..1).</summary>
        public void Blend(int x, int y, Color32 src, float coverage)
        {
            if (wrap)
            {
                x = ((x % W) + W) % W;
                y = ((y % H) + H) % H;
            }
            else if (x < 0 || y < 0 || x >= W || y >= H)
            {
                return;
            }

            if (coverage <= 0f)
            {
                return;
            }

            int idx = y * W + x;
            Color32 d = Px[idx];
            float sa = Mathf.Clamp01(coverage) * src.a / 255f;
            float da = d.a / 255f;
            float oa = sa + da * (1f - sa);
            if (oa < 0.0001f)
            {
                return;
            }

            float k = 1f / oa;
            float r = (src.r * sa + d.r * da * (1f - sa)) * k;
            float g = (src.g * sa + d.g * da * (1f - sa)) * k;
            float b = (src.b * sa + d.b * da * (1f - sa)) * k;
            Px[idx] = new Color32(ToByte(r), ToByte(g), ToByte(b), ToByte(oa * 255f));
        }

        /// <summary>Filled ellipse. clip 1 keeps only the lower half, 2 only the upper half.</summary>
        public void Ellipse(float cx, float cy, float rx, float ry, Color color, int clip = 0)
        {
            Color32 c = color;
            int x0 = Mathf.FloorToInt(cx - rx - 2f);
            int x1 = Mathf.CeilToInt(cx + rx + 2f);
            int y0 = Mathf.FloorToInt(cy - ry - 2f);
            int y1 = Mathf.CeilToInt(cy + ry + 2f);
            float minR = Mathf.Min(rx, ry);
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f - cx;
                    float py = y + 0.5f - cy;
                    if ((clip == 1 && py > 0f) || (clip == 2 && py < 0f))
                    {
                        continue;
                    }

                    float nx = px / rx;
                    float ny = py / ry;
                    float d = Mathf.Sqrt(nx * nx + ny * ny);
                    Blend(x, y, c, 0.5f - (d - 1f) * minR);
                }
            }
        }

        /// <summary>A thick line with round ends.</summary>
        public void Line(float ax, float ay, float bx, float by, float width, Color color)
        {
            Color32 c = color;
            float half = width * 0.5f;
            int x0 = Mathf.FloorToInt(Mathf.Min(ax, bx) - half - 2f);
            int x1 = Mathf.CeilToInt(Mathf.Max(ax, bx) + half + 2f);
            int y0 = Mathf.FloorToInt(Mathf.Min(ay, by) - half - 2f);
            int y1 = Mathf.CeilToInt(Mathf.Max(ay, by) + half + 2f);
            float abx = bx - ax;
            float aby = by - ay;
            float len2 = abx * abx + aby * aby;
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float px = x + 0.5f - ax;
                    float py = y + 0.5f - ay;
                    float t = len2 > 0f ? Mathf.Clamp01((px * abx + py * aby) / len2) : 0f;
                    float dx = px - abx * t;
                    float dy = py - aby * t;
                    float dist = Mathf.Sqrt(dx * dx + dy * dy) - half;
                    Blend(x, y, c, 0.5f - dist);
                }
            }
        }

        /// <summary>An arc of an ellipse drawn as a polyline. Angles in radians.</summary>
        public void Arc(float cx, float cy, float rx, float ry, float a0, float a1, float width, Color color, int steps)
        {
            float px = cx + Mathf.Cos(a0) * rx;
            float py = cy + Mathf.Sin(a0) * ry;
            for (int i = 1; i <= steps; i++)
            {
                float a = Mathf.Lerp(a0, a1, (float)i / steps);
                float x = cx + Mathf.Cos(a) * rx;
                float y = cy + Mathf.Sin(a) * ry;
                Line(px, py, x, y, width, color);
                px = x;
                py = y;
            }
        }

        public Texture2D ToTexture(string name, bool mips, TextureWrapMode wrapMode, FilterMode filter)
        {
            Texture2D tex = new Texture2D(W, H, TextureFormat.RGBA32, mips, false);
            tex.name = name;
            tex.SetPixels32(Px);
            tex.wrapMode = wrapMode;
            tex.filterMode = filter;
            tex.Apply(mips, true);
            return tex;
        }

        private static byte ToByte(float v)
        {
            return (byte)Mathf.Clamp(Mathf.RoundToInt(v), 0, 255);
        }
    }

    /// <summary>
    /// Textures drawn in code, all from Palette colors: faces, cracks, shell patterns, the swirl floor,
    /// meadow, wicker and the soft blob shadow. Everything is built once at startup.
    /// </summary>
    public static class TextureFactory
    {
        private const float EyeLeft = 72f;
        private const float EyeRight = 184f;
        private const float EyeY = 70f;

        // ---- Faces ----

        /// <summary>A 256x128 face on a transparent background. Drawn for a patch seen from the front.</summary>
        public static Texture2D Face(FaceKind kind)
        {
            Painter p = new Painter(256, 128, Palette.WithAlpha(Palette.Face, 0f), false);
            Color dark = Palette.Face;
            Color shine = Palette.EyeShine;
            Color tongue = Palette.Tongue;
            Color blush = Palette.WithAlpha(Palette.Blush, 0.8f);

            p.Ellipse(34f, 40f, 20f, 12f, blush);
            p.Ellipse(222f, 40f, 20f, 12f, blush);

            // Features are drawn large: the egg is only about 90 pixels wide on a typical screen.
            switch (kind)
            {
                case FaceKind.Happy:
                    Eyes(p, 26f, dark, shine);
                    p.Line(EyeLeft - 20f, EyeY + 40f, EyeLeft + 16f, EyeY + 44f, 6f, dark);
                    p.Line(EyeRight - 16f, EyeY + 44f, EyeRight + 20f, EyeY + 40f, 6f, dark);
                    p.Ellipse(128f, 40f, 23f, 19f, dark, 1);
                    p.Ellipse(128f, 28f, 12f, 8f, tongue);
                    break;

                case FaceKind.Angry:
                    Eyes(p, 21f, dark, shine);
                    p.Line(EyeLeft - 28f, EyeY + 44f, EyeLeft + 24f, EyeY + 22f, 12f, dark);
                    p.Line(EyeRight + 28f, EyeY + 44f, EyeRight - 24f, EyeY + 22f, 12f, dark);
                    p.Ellipse(128f, 42f, 27f, 17f, dark, 1);
                    p.Line(108f, 38f, 148f, 38f, 7f, shine);
                    break;

                case FaceKind.Hurt:
                    Eyes(p, 28f, dark, shine);
                    p.Line(EyeLeft - 26f, EyeY + 28f, EyeLeft + 18f, EyeY + 46f, 7f, dark);
                    p.Line(EyeRight + 26f, EyeY + 28f, EyeRight - 18f, EyeY + 46f, 7f, dark);
                    p.Arc(128f, 18f, 28f, 24f, Mathf.PI * 0.16f, Mathf.PI * 0.84f, 7f, dark, 12);
                    p.Ellipse(226f, 96f, 10f, 11f, Palette.Sweat);
                    p.Line(226f, 102f, 226f, 118f, 7f, Palette.Sweat);
                    break;

                case FaceKind.Pain:
                    p.Line(EyeLeft - 12f, EyeY + 28f, EyeLeft + 24f, EyeY, 11f, dark);
                    p.Line(EyeLeft + 24f, EyeY, EyeLeft - 12f, EyeY - 28f, 11f, dark);
                    p.Line(EyeRight + 12f, EyeY + 28f, EyeRight - 24f, EyeY, 11f, dark);
                    p.Line(EyeRight - 24f, EyeY, EyeRight + 12f, EyeY - 28f, 11f, dark);
                    p.Ellipse(128f, 36f, 25f, 21f, dark);
                    p.Ellipse(128f, 26f, 15f, 9f, tongue);
                    break;

                default:
                    Spiral(p, EyeLeft, EyeY, 26f, 1f, dark);
                    Spiral(p, EyeRight, EyeY, 26f, -1f, dark);
                    p.Line(EyeLeft - 26f, EyeY + 34f, EyeLeft + 18f, EyeY + 44f, 6f, dark);
                    p.Line(EyeRight + 26f, EyeY + 34f, EyeRight - 18f, EyeY + 44f, 6f, dark);
                    p.Ellipse(124f, 42f, 17f, 13f, dark, 1);
                    p.Ellipse(134f, 26f, 10f, 14f, tongue);
                    break;
            }

            return p.ToTexture("Face" + kind, true, TextureWrapMode.Clamp, FilterMode.Bilinear);
        }

        private static void Eyes(Painter p, float ry, Color dark, Color shine)
        {
            const float rx = 19f;
            p.Ellipse(EyeLeft, EyeY, rx, ry, dark);
            p.Ellipse(EyeRight, EyeY, rx, ry, dark);
            p.Ellipse(EyeLeft - 6f, EyeY + 10f, 8f, 8f, shine);
            p.Ellipse(EyeLeft + 7f, EyeY - 11f, 4f, 4f, shine);
            p.Ellipse(EyeRight - 6f, EyeY + 10f, 8f, 8f, shine);
            p.Ellipse(EyeRight + 7f, EyeY - 11f, 4f, 4f, shine);
        }

        private static void Spiral(Painter p, float cx, float cy, float maxR, float dir, Color color)
        {
            const int steps = 40;
            float px = cx;
            float py = cy;
            for (int i = 1; i <= steps; i++)
            {
                float t = (float)i / steps;
                float a = dir * t * 2.5f * Mathf.PI * 2f;
                float r = t * maxR;
                float x = cx + Mathf.Cos(a) * r;
                float y = cy + Mathf.Sin(a) * r;
                p.Line(px, py, x, y, 5f, color);
                px = x;
                py = y;
            }
        }

        // ---- Cracks ----

        /// <summary>A 256x256 crack overlay for the egg's UV. Stage 1 is a few hairlines, stage 3 is shattered with yolk showing.</summary>
        public static Texture2D Crack(int stage)
        {
            Painter p = new Painter(256, 256, Palette.WithAlpha(Palette.Crack, 0f), true);
            ViewRng rng = new ViewRng((uint)(1000 + stage * 97));
            List<CrackSegment> segments = new List<CrackSegment>(200);

            // Cracks start near the top of the shell and run down it, zigzagging like real ones.
            int cracks = stage <= 1 ? 4 : (stage == 2 ? 6 : 9);
            for (int i = 0; i < cracks; i++)
            {
                float x = (i + rng.Range(0.2f, 0.8f)) / cracks * 256f;
                float y = rng.Range(170f, 245f);
                float ang = -Mathf.PI * 0.5f + rng.Range(-0.5f, 0.5f);
                int steps = stage <= 1 ? 4 + (int)(rng.Next() * 3f) : (stage == 2 ? 6 : 7) + (int)(rng.Next() * 4f);
                AddCrack(segments, ref rng, x, y, ang, steps, 0);
            }

            // Two passes, so the yolk glow shows as one clean edge under the dark line.
            float core = stage <= 1 ? 3.6f : (stage == 2 ? 4.4f : 5.2f);
            if (stage >= 3)
            {
                Color glow = Palette.WithAlpha(Palette.Yolk, 0.95f);
                for (int i = 0; i < segments.Count; i++)
                {
                    CrackSegment s = segments[i];
                    p.Line(s.X0, s.Y0, s.X1, s.Y1, core + 4f, glow);
                }
            }

            for (int i = 0; i < segments.Count; i++)
            {
                CrackSegment s = segments[i];
                p.Line(s.X0, s.Y0, s.X1, s.Y1, core, Palette.Crack);
            }

            return p.ToTexture("Crack" + stage, true, TextureWrapMode.Repeat, FilterMode.Bilinear);
        }

        private struct CrackSegment
        {
            public float X0;
            public float Y0;
            public float X1;
            public float Y1;
        }

        private static void AddCrack(List<CrackSegment> list, ref ViewRng rng, float x, float y, float ang, int steps, int depth)
        {
            for (int s = 0; s < steps; s++)
            {
                float len = rng.Range(12f, 19f);
                float nx = x + Mathf.Cos(ang) * len;
                float ny = y + Mathf.Sin(ang) * len;
                CrackSegment seg = new CrackSegment();
                seg.X0 = x;
                seg.Y0 = y;
                seg.X1 = nx;
                seg.Y1 = ny;
                list.Add(seg);
                if (depth < 1 && rng.Next() < 0.17f)
                {
                    AddCrack(list, ref rng, nx, ny, ang + rng.Range(0.6f, 1.1f) * rng.Sign(), steps / 2 + 1, depth + 1);
                }

                x = nx;
                y = ny;
                ang += rng.Range(-0.65f, 0.65f);
            }
        }

        // ---- Shell patterns ----

        /// <summary>
        /// A 256x128 painted shell: the base color with a pattern in the accent color. U wraps around the egg,
        /// V runs from the bottom of the egg to its tip. Also makes the blurred twin the egg wears while it
        /// spins fast (the pattern smeared sideways into streaks); that one is null for a plain egg.
        /// </summary>
        public static Texture2D Pattern(PatternKind kind, Color baseColor, Color accent, out Texture2D blurred)
        {
            const int w = 256;
            const int h = 128;
            Painter p = new Painter(w, h, baseColor, true);
            Color32 cb = baseColor;
            Color32 ca = accent;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float v = (y + 0.5f) / h;
                    float m = PatternMask(kind, u, v);
                    p.Px[y * w + x] = Color32.Lerp(cb, ca, m);
                }
            }

            blurred = null;
            if (kind != PatternKind.None)
            {
                Painter q = new Painter(w, h, baseColor, true);
                BlurRows(p.Px, q.Px, w, h, ViewTuning.PatternBlurRadius);
                blurred = q.ToTexture("PatternBlur" + kind, true, TextureWrapMode.Repeat, FilterMode.Bilinear);
            }

            return p.ToTexture("Pattern" + kind, true, TextureWrapMode.Repeat, FilterMode.Bilinear);
        }

        /// <summary>A box blur along each row, wrapping round, done with a running sum so it costs the same at any radius.</summary>
        private static void BlurRows(Color32[] src, Color32[] dst, int w, int h, int radius)
        {
            int span = radius * 2 + 1;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                int r = 0;
                int g = 0;
                int b = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    Color32 c = src[row + (((k % w) + w) % w)];
                    r += c.r;
                    g += c.g;
                    b += c.b;
                }

                for (int x = 0; x < w; x++)
                {
                    dst[row + x] = new Color32((byte)(r / span), (byte)(g / span), (byte)(b / span), 255);
                    Color32 leaving = src[row + ((((x - radius) % w) + w) % w)];
                    Color32 entering = src[row + (((x + radius + 1) % w + w) % w)];
                    r += entering.r - leaving.r;
                    g += entering.g - leaving.g;
                    b += entering.b - leaving.b;
                }
            }
        }

        private static float PatternMask(PatternKind kind, float u, float v)
        {
            switch (kind)
            {
                case PatternKind.Zigzag:
                {
                    // Two bands: one below the face and one above it.
                    float tri = Mathf.Abs(Frac(u * 6f) - 0.5f) * 2f;
                    float d1 = Mathf.Abs(v - (0.20f + tri * 0.08f));
                    float d2 = Mathf.Abs(v - (0.79f + tri * 0.08f));
                    return Mathf.Clamp01((0.045f - Mathf.Min(d1, d2)) / 0.012f);
                }

                case PatternKind.Dots:
                    return DotMask(u, v, 9f, 4f, 0.21f);

                case PatternKind.BigDots:
                    return DotMask(u, v, 6f, 3f, 0.34f);

                case PatternKind.Stripes:
                {
                    float d = Mathf.Abs(Frac(v * 6f) - 0.5f);
                    return Mathf.Clamp01((0.25f - d) / 0.02f);
                }

                default:
                    return 0f;
            }
        }

        private static float DotMask(float u, float v, float cols, float rows, float radius)
        {
            // Dot rows fill the shell between the two ends, so no dot is cut off by the poles.
            const float bottom = 0.10f;
            const float span = 0.82f;
            float gv = (v - bottom) / span * rows;
            if (gv < 0f || gv >= rows)
            {
                return 0f;
            }

            int row = Mathf.FloorToInt(gv);
            float fv = gv - row - 0.5f;

            // A row near the narrow top has a shorter way round, so it gets fewer dots, and every dot stays
            // round on the shell: distances are measured on the surface, not in texture units.
            float rowY = (bottom + (row + 0.5f) / rows * span) * MeshFactory.EggHeight;
            float girth = MeshFactory.EggRadiusAt(rowY);
            float slope = (MeshFactory.EggRadiusAt(rowY + 0.05f) - MeshFactory.EggRadiusAt(rowY - 0.05f)) / 0.1f;
            float stretch = Mathf.Sqrt(1f + slope * slope);
            float count = Mathf.Max(3f, Mathf.Round(cols * girth));
            float fu = Frac(u * count + (row & 1) * 0.5f) - 0.5f;
            float dx = fu * (Mathf.PI * 2f / count) * girth;
            float dy = fv * (span * MeshFactory.EggHeight / rows) * stretch;
            float dist = Mathf.Sqrt(dx * dx + dy * dy);
            return Mathf.Clamp01((radius - dist) / 0.04f);
        }

        // ---- Arena ----

        /// <summary>The pastel spiral floor, with the edge shaded toward the shadow color.</summary>
        public static Texture2D Swirl(int size)
        {
            Painter p = new Painter(size, size, Palette.Floor, false);
            Color[] pal = { Palette.Floor, Palette.FloorSecond, Palette.FloorThird, Palette.FloorBlue };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float qx = (x + 0.5f) / size * 2f - 1f;
                    float qy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(qx * qx + qy * qy);
                    float turn = Mathf.Atan2(qy, qx) / (Mathf.PI * 2f);
                    float s = turn * 3f + r * 2.4f;
                    float t = Frac(s) * 4f;
                    int i = Mathf.FloorToInt(t) & 3;
                    float k = t - Mathf.Floor(t);
                    Color c = Palette.Mix(pal[i], pal[(i + 1) & 3], ViewEase.Smooth(0.8f, 1f, k));
                    c = Palette.Mix(c, Palette.ShadowPlum, ViewEase.Smooth(0.8f, 1.02f, r) * 0.3f);
                    p.Px[y * size + x] = c;
                }
            }

            return p.ToTexture("FloorSwirl", true, TextureWrapMode.Clamp, FilterMode.Bilinear);
        }

        /// <summary>A tileable meadow: mottled grass with tiny flowers.</summary>
        public static Texture2D Meadow(int size)
        {
            Painter p = new Painter(size, size, Palette.Meadow, true);
            const float tau = Mathf.PI * 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (float)x / size;
                    float v = (float)y / size;
                    float n = 0.5f
                        + 0.25f * Mathf.Sin(tau * (3f * u + 2f * v))
                        + 0.25f * Mathf.Sin(tau * (5f * u - 4f * v + 0.3f))
                        + 0.12f * Mathf.Sin(tau * (9f * u + 7f * v + 0.7f));
                    p.Px[y * size + x] = Palette.Mix(Palette.Meadow, Palette.MeadowDark, ViewEase.Smooth(0.55f, 0.95f, n) * 0.85f);
                }
            }

            ViewRng rng = new ViewRng(4242u);
            Color[] petals = { Palette.EggWhite, Palette.RimPink, Palette.HeroYellow, Palette.FloorBlue };
            int flowers = size / 5;
            for (int i = 0; i < flowers; i++)
            {
                float cx = rng.Range(0f, size);
                float cy = rng.Range(0f, size);
                p.Ellipse(cx, cy, 2.8f, 2.8f, petals[i & 3]);
                p.Ellipse(cx, cy, 1.2f, 1.2f, Palette.Yolk);
            }

            return p.ToTexture("Meadow", true, TextureWrapMode.Repeat, FilterMode.Bilinear);
        }

        /// <summary>
        /// A tileable basket weave: 16 pixel squares, each holding two strands, running sideways in one
        /// square and upright in the next, with grooves between strands and where they tuck under.
        /// </summary>
        public static Texture2D Wicker()
        {
            const int w = 128;
            const int h = 64;
            const int cell = 16;
            Painter p = new Painter(w, h, Palette.Wicker, true);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool sideways = (((x / cell) + (y / cell)) & 1) == 0;
                    float lx = (x % cell + 0.5f) / cell;
                    float ly = (y % cell + 0.5f) / cell;
                    float along = sideways ? lx : ly;
                    float across = sideways ? ly : lx;
                    float strand = Frac(across * 2f);
                    float edge = Mathf.Min(strand, 1f - strand);
                    float end = Mathf.Min(along, 1f - along);
                    float groove = Mathf.Clamp01(Mathf.Max(1f - edge / 0.16f, 1f - end / 0.09f));
                    float light = Mathf.Clamp01(1f - Mathf.Abs(strand - 0.38f) * 2.4f);
                    Color c = Palette.Mix(Palette.Wicker, Palette.ShadowPlum, groove * 0.6f);
                    p.Px[y * w + x] = Palette.Mix(c, Palette.RimCream, light * 0.28f * (1f - groove));
                }
            }

            return p.ToTexture("Wicker", true, TextureWrapMode.Repeat, FilterMode.Bilinear);
        }

        // ---- Soft decals ----

        /// <summary>A round soft shadow: shadow color, alpha fading to nothing at the edge.</summary>
        public static Texture2D Blob(int size)
        {
            Painter p = new Painter(size, size, Palette.WithAlpha(Palette.ShadowPlum, 0f), false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float qx = (x + 0.5f) / size * 2f - 1f;
                    float qy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(qx * qx + qy * qy);
                    float a = (1f - ViewEase.Smooth(0.3f, 1f, r)) * 0.6f;
                    p.Px[y * size + x] = Palette.WithAlpha(Palette.ShadowPlum, a);
                }
            }

            return p.ToTexture("Blob", true, TextureWrapMode.Clamp, FilterMode.Bilinear);
        }

        /// <summary>The charger's warning lane: bright edges and chevrons pointing along the lane (V runs along it).</summary>
        public static Texture2D Lane()
        {
            const int w = 32;
            const int h = 64;
            Painter p = new Painter(w, h, Palette.WithAlpha(Palette.Telegraph, 0f), false);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float v = (y + 0.5f) / h;
                    float edge = Mathf.Abs(u - 0.5f) * 2f;
                    float a = Mathf.Lerp(0.3f, 0.85f, ViewEase.Smooth(0.55f, 1f, edge));
                    float chevron = Mathf.Abs(Frac(v * 4f - edge * 0.6f) - 0.5f);
                    a = Mathf.Max(a, Mathf.Clamp01((0.12f - chevron) / 0.04f) * 0.8f);
                    a *= ViewEase.Smooth(0f, 0.08f, v) * (1f - 0.35f * v);
                    p.Px[y * w + x] = Palette.WithAlpha(Palette.Telegraph, a);
                }
            }

            return p.ToTexture("Lane", true, TextureWrapMode.Clamp, FilterMode.Bilinear);
        }

        /// <summary>
        /// The front guard arc: U runs across the band from its inner to its outer edge, V along it. A solid
        /// band in the guard color with a dark outline on both edges and a light stripe inside, so it reads
        /// on the pale floor. Both ends fade to nothing.
        /// </summary>
        public static Texture2D GuardArc()
        {
            const int w = 64;
            const int h = 128;
            Color dark = Palette.Mix(Palette.Guard, Palette.UiTextDark, 0.55f);
            Painter p = new Painter(w, h, Palette.WithAlpha(dark, 0f), false);
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float v = (y + 0.5f) / h;
                    float ends = ViewEase.Smooth(0f, 0.1f, v) * ViewEase.Smooth(0f, 0.1f, 1f - v);
                    float edge = ViewEase.Smooth(0f, 0.08f, u) * (1f - ViewEase.Smooth(0.92f, 1f, u));
                    float fill = ViewEase.Smooth(0.16f, 0.26f, u) * (1f - ViewEase.Smooth(0.74f, 0.84f, u));
                    float stripe = ViewEase.Smooth(0.5f, 0.56f, u) * (1f - ViewEase.Smooth(0.64f, 0.7f, u));
                    Color c = Palette.Mix(dark, Palette.Guard, fill);
                    c = Palette.Mix(c, Palette.ImpactWhite, stripe * 0.7f);
                    p.Px[y * w + x] = Palette.WithAlpha(c, edge * ends);
                }
            }

            return p.ToTexture("GuardArc", true, TextureWrapMode.Clamp, FilterMode.Bilinear);
        }

        // ---- Spin and ability effects ----

        /// <summary>The pastel rainbow at 0..1: pink, yellow, mint, blue, lilac.</summary>
        private static Color Rainbow(float t)
        {
            Color[] pal = Palette.RibbonColors;
            float x = Mathf.Clamp01(t) * (pal.Length - 1);
            int i = Mathf.Min(pal.Length - 2, (int)x);
            return Palette.Mix(pal[i], pal[i + 1], ViewEase.Smooth(0f, 1f, x - i));
        }

        /// <summary>
        /// A ribbon: U runs along it (a bright head at 1 and a long soft tail toward 0), V across it. The rainbow
        /// one runs pink, yellow, mint, blue, lilac across its width with a white core; the other is plain white.
        /// </summary>
        public static Texture2D Ribbon(bool rainbow)
        {
            const int w = 128;
            const int h = 32;
            Painter p = new Painter(w, h, Palette.WithAlpha(Palette.RibbonWhite, 0f), false);
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h;
                float edge = ViewEase.Smooth(0f, 0.22f, v) * (1f - ViewEase.Smooth(0.78f, 1f, v));
                float d = (v - 0.5f) / 0.13f;
                float core = Mathf.Exp(-d * d);
                Color tint = rainbow ? Palette.Mix(Rainbow(v), Palette.RibbonWhite, core * 0.3f) : Palette.RibbonWhite;
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float along = ViewEase.Smooth(0f, 0.5f, u) * (1f - ViewEase.Smooth(0.95f, 1f, u));
                    float a = edge * along;
                    if (!rainbow)
                    {
                        a = Mathf.Min(1f, a * (0.85f + 0.5f * core));
                    }

                    p.Px[y * w + x] = Palette.WithAlpha(tint, a);
                }
            }

            return p.ToTexture(rainbow ? "RibbonRainbow" : "RibbonWhite", true, TextureWrapMode.Clamp, FilterMode.Bilinear);
        }

        /// <summary>
        /// The fast spin's ground ring: concentric pastel bands (UV x runs from the inner edge to the outer one,
        /// UV y once round) with a few bright arcs that have soft tails, so the ring looks like it turns.
        /// </summary>
        public static Texture2D RingRainbow()
        {
            const int w = 64;
            const int h = 128;
            Painter p = new Painter(w, h, Palette.WithAlpha(Palette.RibbonWhite, 0f), true);
            float[] heads = { 0.08f, 0.41f, 0.74f };
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h;
                float arc = 0f;
                for (int k = 0; k < heads.Length; k++)
                {
                    arc = Mathf.Max(arc, Mathf.Exp(-Frac(heads[k] - v) * 5f));
                }

                float body = 0.4f + 0.6f * arc;
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float radial = ViewEase.Smooth(0f, 0.2f, u) * (1f - ViewEase.Smooth(0.8f, 1f, u));
                    float d = (u - 0.5f) / 0.12f;
                    float core = Mathf.Exp(-d * d);
                    Color c = Palette.Mix(Rainbow(1f - u), Palette.RibbonWhite, core * 0.5f * arc);
                    p.Px[y * w + x] = Palette.WithAlpha(c, radial * body);
                }
            }

            Texture2D tex = p.ToTexture("RingRainbow", true, TextureWrapMode.Clamp, FilterMode.Bilinear);
            tex.wrapModeV = TextureWrapMode.Repeat;
            return tex;
        }

        /// <summary>The slow spin's ground ring: one thin white line with a faint glow and two brighter arcs. Same UV as the rainbow ring.</summary>
        public static Texture2D RingGlow()
        {
            const int w = 64;
            const int h = 128;
            Painter p = new Painter(w, h, Palette.WithAlpha(Palette.RibbonWhite, 0f), true);
            float[] heads = { 0.15f, 0.65f };
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h;
                float arc = 0f;
                for (int k = 0; k < heads.Length; k++)
                {
                    arc = Mathf.Max(arc, Mathf.Exp(-Frac(heads[k] - v) * 4f));
                }

                float body = 0.55f + 0.45f * arc;
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float line = (u - 0.5f) / 0.09f;
                    float halo = (u - 0.5f) / 0.3f;
                    float a = Mathf.Min(1f, Mathf.Exp(-line * line) + Mathf.Exp(-halo * halo) * 0.25f) * body;
                    p.Px[y * w + x] = Palette.WithAlpha(Palette.RibbonWhite, a);
                }
            }

            Texture2D tex = p.ToTexture("RingGlow", true, TextureWrapMode.Clamp, FilterMode.Bilinear);
            tex.wrapModeV = TextureWrapMode.Repeat;
            return tex;
        }

        /// <summary>
        /// The hammer's arc trail: U runs along the arc (hot yellow with a white core at the head, orange and
        /// fading toward the tail at 0), V across the band.
        /// </summary>
        public static Texture2D AbilityTrail()
        {
            const int w = 64;
            const int h = 16;
            Painter p = new Painter(w, h, Palette.WithAlpha(Palette.AbilityTrail, 0f), false);
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h;
                float edge = ViewEase.Smooth(0f, 0.3f, v) * (1f - ViewEase.Smooth(0.7f, 1f, v));
                float d = (v - 0.5f) / 0.25f;
                float core = Mathf.Exp(-d * d);
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float along = Mathf.Pow(u, 1.6f);
                    float heat = ViewEase.Smooth(0.3f, 1f, u) * (0.5f + 0.5f * core);
                    Color c = Palette.Mix(Palette.AbilityTrail, Palette.AbilityTrailHot, heat);
                    c = Palette.Mix(c, Palette.ImpactWhite, ViewEase.Smooth(0.88f, 1f, u) * core * 0.6f);
                    p.Px[y * w + x] = Palette.WithAlpha(c, edge * along * (0.55f + 0.45f * core));
                }
            }

            return p.ToTexture("AbilityTrail", true, TextureWrapMode.Clamp, FilterMode.Bilinear);
        }

        /// <summary>A 2x1 palette for shards: left texel is the shell color, right texel the cream inside.</summary>
        public static Texture2D ShardPalette(Color outer)
        {
            Texture2D tex = new Texture2D(2, 1, TextureFormat.RGBA32, false, false);
            tex.name = "ShardPalette";
            tex.SetPixels32(new Color32[] { outer, Palette.ShellInside });
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.Apply(false, true);
            return tex;
        }

        private static float Frac(float x)
        {
            return x - Mathf.Floor(x);
        }
    }
}
