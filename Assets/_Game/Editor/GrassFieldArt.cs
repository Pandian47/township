using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TownBuilder.Domain;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// Draws the grass (v0.43.2), original art made in code: a calm green ground with soft, faint leafy tufts and a gentle
    /// light-and-shade variation, as one seamless texture spread over a block of 4 × 4 cells. Each cell gets its own piece
    /// (<see cref="PatternTile"/>), so the grass flows across cells with no visible tile edges and only repeats every 4 cells.
    /// One texture per season (spring green, sunny summer, golden autumn, snowy winter).
    ///
    /// Also draws the small things scattered on the grass (<see cref="GroundDetails"/>): pebbles, a mossy rock, flower clumps
    /// and bare dirt patches, in one atlas.
    ///
    /// The grass is worked out in screen space (so tufts stand upright whatever the isometric slant) from the grid position:
    /// a point's grid coordinates (u, v) are taken modulo 4, which makes everything repeat exactly with the 4 × 4 block.
    /// Pictures are kept if they exist; TownBuilder > Art > Redraw Grass redraws them.
    /// </summary>
    public static class GrassFieldArt
    {
        public const int Block = 4;
        private const int TileW = 128, TileH = 64;
        private const int Pad = 4;                              // empty border round each piece (keeps neighbours apart; ASTC blocks line up)
        private const int StrideW = TileW + 2 * Pad, StrideH = TileH + 2 * Pad;
        private const int SS = 3;                               // supersamples per axis
        private const float Grow = 1f + 1.5f / (TileW * 0.5f);  // ~1.5 px overlap with the neighbouring tiles (no hairline seams)

        public static string AtlasPath(Season s) => $"{PlaceholderArtGenerator.TilesArtFolder}/PH_GrassField_{s}.png";
        public static string TileName(Season s) => s == Season.Spring ? "PH_Tile_GrassField" : $"PH_Tile_GrassField_{s}";
        public static string TilePath(Season s) => PlaceholderArtGenerator.TileAssetPath(TileName(s));
        public const string DetailsPath = "Assets/_Game/Art/Environment/PH_GroundDetails.png";

        public static readonly string[] PebbleNames = { "pebbles_1", "pebbles_2", "pebbles_3" };
        public static readonly string[] RockNames = { "rock_1" };
        public static readonly string[] FlowerNames = { "flowers_pink", "flowers_white", "flowers_yellow" };
        public static readonly string[] DirtNames = { "dirt_1", "dirt_2" };

        [MenuItem("TownBuilder/Art/Redraw Grass And Ground Details", priority = 33)]
        public static void RedrawMenu()
        {
            Generate(force: true);
            EditorUtility.DisplayDialog("Grass", "Grass and ground details redrawn. Rebuild the scenes to use them.", "OK");
        }

        /// <summary>Draws whatever is missing (or everything when <paramref name="force"/>).</summary>
        public static void Generate(bool force = false)
        {
            PlaceholderArtGenerator.EnsureFolder(PlaceholderArtGenerator.TilesArtFolder);
            PlaceholderArtGenerator.EnsureFolder(PlaceholderArtGenerator.TileAssetsFolder);
            foreach (Season s in Enum.GetValues(typeof(Season)))
            {
                if (force || !File.Exists(AtlasPath(s)))
                {
                    WriteGrassAtlas(s);
                }

                MakeTile(s);
            }

            if (force || !File.Exists(DetailsPath)) WriteDetails();
            if (force || !File.Exists(PlotEdgesPath)) WritePlotEdges();
        }

        public static PatternTile LoadTile(Season s) => AssetDatabase.LoadAssetAtPath<PatternTile>(TilePath(s));

        public static Sprite[] LoadDetails(string[] names)
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(DetailsPath).OfType<Sprite>().ToDictionary(x => x.name);
            return names.Select(n => all.TryGetValue(n, out var sp) ? sp : null).Where(sp => sp != null).ToArray();
        }

        // ------------------------------------------------------------------ Grass

        private struct Palette
        {
            public Color Base, Light, Dark, Edge;
            public float TuftShare; // share of tufts drawn (winter: only a few blades poke through the snow)
        }

        private static Palette PaletteFor(Season s)
        {
            Color C(int r, int g, int b) => new Color(r / 255f, g / 255f, b / 255f);
            switch (s)
            {
                case Season.Summer: return new Palette { Base = C(132, 184, 84), Light = C(158, 204, 108), Dark = C(122, 172, 76), Edge = C(124, 174, 78), TuftShare = 1f };
                case Season.Autumn: return new Palette { Base = C(170, 170, 92), Light = C(194, 188, 114), Dark = C(158, 156, 82), Edge = C(160, 158, 84), TuftShare = 1f };
                case Season.Winter: return new Palette { Base = C(230, 238, 246), Light = C(160, 184, 164), Dark = C(204, 216, 230), Edge = C(176, 192, 206), TuftShare = 0.35f };
                // Spring: a soft, slightly pastel green; tufts only a touch lighter (calm ground, details stand out).
                default: return new Palette { Base = C(120, 182, 88), Light = C(146, 200, 112), Dark = C(112, 172, 80), Edge = C(114, 174, 82), TuftShare = 1f };
            }
        }

        private sealed class Blade
        {
            public float Angle, Length, Width, Bend;
        }

        private sealed class Tuft
        {
            public float X, Y, Scale;
            public Blade[] Blades;
        }

        private static Vector2 Screen(float u, float v) => new Vector2(64f * (u - v), 32f * (u + v));

        private static void GridOf(float x, float y, out float u, out float v)
        {
            u = (x / 64f + y / 32f) * 0.5f;
            v = (y / 32f - x / 64f) * 0.5f;
        }

        /// <summary>Tufts of the 4 × 4 block (a jittered 3 × 2 layout per cell), with copies one block away on every side.</summary>
        private static List<Tuft> MakeTufts(float share)
        {
            var rng = new System.Random(7);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var tufts = new List<Tuft>();
            for (int i = 0; i < Block; i++)
            for (int j = 0; j < Block; j++)
            for (int a = 0; a < 3; a++)
            for (int b = 0; b < 2; b++)
            {
                float u = i + (a + R(0.15f, 0.85f)) / 3f, v = j + (b + R(0.15f, 0.85f)) / 2f;
                bool skip = rng.NextDouble() < 0.2;
                int n = new[] { 4, 5, 5 }[rng.Next(3)];
                var blades = new Blade[n];
                for (int k = 0; k < n; k++)
                {
                    float t = n > 1 ? k / (float)(n - 1) - 0.5f : 0f;
                    blades[k] = new Blade
                    {
                        Angle = t * 1.5f + R(-0.12f, 0.12f),
                        Length = R(8.5f, 12f) * (1f - Mathf.Abs(t) * 0.6f),
                        Width = R(1.1f, 1.5f),
                        Bend = t * 0.5f + R(-0.1f, 0.1f),
                    };
                }

                float scale = R(0.85f, 1.2f);
                bool keep = rng.NextDouble() < share; // drawn the same for every season, then thinned (winter)
                if (skip || !keep) continue;
                for (int da = -Block; da <= Block; da += Block)
                for (int db = -Block; db <= Block; db += Block)
                {
                    var p = Screen(u + da, v + db);
                    tufts.Add(new Tuft { X = p.x, Y = p.y, Scale = scale, Blades = blades });
                }
            }

            return tufts;
        }

        private static float LowFrequency(float u, float v)
        {
            float w = 2f * Mathf.PI / Block;
            return 0.6f * Mathf.Sin(w * u + 0.7f) * Mathf.Sin(w * v + 1.9f) + 0.35f * Mathf.Sin(w * (u + v) + 2.3f) + 0.25f * Mathf.Sin(w * 2f * (u - v) + 0.4f);
        }

        // 0 = nothing, 1 = shadow (amount), 2 = edge, 3 = blade (t along it)
        private static int TuftAt(float x, float y, List<Tuft> near, out float amount)
        {
            int kind = 0;
            amount = 0f;
            foreach (var tf in near)
            {
                float dx = x - tf.X, dy = y - tf.Y, s = tf.Scale;
                if (Mathf.Abs(dx) > 14f * s || dy < -4f || dy > 13f * s) continue;
                float ex = dx / (7f * s), ey = (dy + 0.5f) / (2.4f * s);
                float e = ex * ex + ey * ey;
                if (e < 1f && kind == 0) { kind = 1; amount = 0.55f * (1f - e); }
                foreach (var bl in tf.Blades)
                {
                    float len = bl.Length * s;
                    Vector2 prev = new Vector2(tf.X, tf.Y);
                    for (int k = 1; k <= 3; k++)
                    {
                        float tk = k / 3f, a = bl.Angle + bl.Bend * tk;
                        var next = new Vector2(tf.X + Mathf.Sin(a) * len * tk, tf.Y + Mathf.Cos(a) * len * tk);
                        var seg = next - prev;
                        float l2 = seg.sqrMagnitude;
                        float tt = l2 > 0f ? Mathf.Clamp01(((x - prev.x) * seg.x + (y - prev.y) * seg.y) / l2) : 0f;
                        float d = Vector2.Distance(new Vector2(x, y), prev + seg * tt);
                        float t = (k - 1 + tt) / 3f;
                        float w = bl.Width * (Mathf.Pow(4f * t * (1f - t), 0.75f) * 0.9f + 0.2f * (1f - t) * (1f - t));
                        if (d < w) { kind = 3; amount = t; }
                        else if (d < w + 0.9f && kind < 2) { kind = 2; amount = 0.6f; }
                        prev = next;
                    }
                }
            }

            return kind;
        }

        private static Color GrassColor(float x, float y, List<Tuft> near, Palette p)
        {
            GridOf(x, y, out float u, out float v);
            var b = p.Base * (1f + 0.03f * LowFrequency(u, v));
            b.a = 1f;
            switch (TuftAt(x, y, near, out float a))
            {
                case 1: return Color.Lerp(b, p.Dark, a * 0.35f);
                case 2: return Color.Lerp(b, p.Edge, 0.25f);
                case 3: return Color.Lerp(b, p.Light, 0.5f + 0.35f * a);
                default: return b;
            }
        }

        private static void WriteGrassAtlas(Season season)
        {
            var palette = PaletteFor(season);
            var tufts = MakeTufts(palette.TuftShare);
            int w = Block * StrideW, h = Block * StrideH;
            var px = new Color32[w * h];
            for (int i = 0; i < Block; i++)
            for (int j = 0; j < Block; j++)
            {
                var centre = Screen(i + 0.5f, j + 0.5f);
                var near = tufts.Where(t => Mathf.Abs(t.X - centre.x) < TileW * 0.5f + 20f && t.Y - centre.y > -TileH * 0.5f - 18f && t.Y - centre.y < TileH * 0.5f + 6f).ToList();
                int ox = i * StrideW + Pad, oy = j * StrideH + Pad;
                for (int y = 0; y < TileH; y++)
                for (int x = 0; x < TileW; x++)
                {
                    Color sum = Color.clear;
                    int inside = 0;
                    for (int sy = 0; sy < SS; sy++)
                    for (int sx = 0; sx < SS; sx++)
                    {
                        float dx = x + (sx + 0.5f) / SS - TileW * 0.5f, dy = y + (sy + 0.5f) / SS - TileH * 0.5f;
                        if (Mathf.Abs(dx) / (TileW * 0.5f) + Mathf.Abs(dy) / (TileH * 0.5f) > Grow) continue;
                        sum += GrassColor(centre.x + dx, centre.y + dy, near, palette);
                        inside++;
                    }

                    if (inside == 0) continue;
                    var c = sum / inside;
                    c.a = inside / (float)(SS * SS);
                    px[(oy + y) * w + ox + x] = c;
                }
            }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(AtlasPath(season), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(AtlasPath(season), ImportAssetOptions.ForceSynchronousImport);

            var rects = new List<SpriteRect>();
            for (int j = 0; j < Block; j++)
            for (int i = 0; i < Block; i++)
                rects.Add(new SpriteRect
                {
                    name = $"grass_{season}_{i}_{j}",
                    rect = new Rect(i * StrideW + Pad, j * StrideH + Pad, TileW, TileH),
                    alignment = SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f),
                });
            Slice(AtlasPath(season), rects, mipmaps: false);
        }

        private static void MakeTile(Season season)
        {
            var sprites = AssetDatabase.LoadAllAssetsAtPath(AtlasPath(season)).OfType<Sprite>().ToDictionary(s => s.name);
            var ordered = new Sprite[Block * Block];
            for (int j = 0; j < Block; j++)
            for (int i = 0; i < Block; i++)
                sprites.TryGetValue($"grass_{season}_{i}_{j}", out ordered[i + j * Block]);

            var path = TilePath(season);
            var tile = AssetDatabase.LoadAssetAtPath<PatternTile>(path);
            bool created = tile == null;
            if (created) tile = ScriptableObject.CreateInstance<PatternTile>();
            tile.EditorSet(Block, ordered);
            if (created) AssetDatabase.CreateAsset(tile, path);
            EditorUtility.SetDirty(tile);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ Ground details

        private const int DetailW = 96, DetailH = 56, DetailPad = 4;
        private const float DetailScale = 2.3f; // shapes are designed small and drawn this much bigger
        private const int DetailStrideW = DetailW + 2 * DetailPad, DetailStrideH = DetailH + 2 * DetailPad;

        /// <summary>A small supersampled canvas: shapes are painted over each other, then averaged down.</summary>
        private sealed class Canvas
        {
            public const int K = 3;
            public readonly int W, H;
            public readonly Color[] P;

            public Canvas(int w, int h)
            {
                W = w * K;
                H = h * K;
                P = new Color[W * H];
            }

            /// <summary>Paints a shape: <paramref name="shade"/> gets a point in pixels (y up, centre of the canvas = 0) and returns a colour or null.</summary>
            public void Paint(Func<float, float, Color?> shade)
            {
                for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    var c = shade(((x + 0.5f) / K - W / (2f * K)) / DetailScale, ((y + 0.5f) / K - H / (2f * K)) / DetailScale);
                    if (c == null) continue;
                    var s = c.Value;
                    var d = P[y * W + x];
                    float a = s.a + d.a * (1f - s.a);
                    P[y * W + x] = a <= 0f ? Color.clear : new Color(
                        (s.r * s.a + d.r * d.a * (1f - s.a)) / a, (s.g * s.a + d.g * d.a * (1f - s.a)) / a, (s.b * s.a + d.b * d.a * (1f - s.a)) / a, a);
                }
            }

            public Color32 Pixel(int x, int y)
            {
                float r = 0, g = 0, b = 0, a = 0;
                for (int sy = 0; sy < K; sy++)
                for (int sx = 0; sx < K; sx++)
                {
                    var c = P[(y * K + sy) * W + x * K + sx];
                    r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;
                }

                if (a <= 0f) return new Color32(0, 0, 0, 0);
                return new Color(r / a, g / a, b / a, a / (K * K));
            }
        }

        private static Color C(int r, int g, int b, float a = 1f) => new Color(r / 255f, g / 255f, b / 255f, a);

        private static void Stone(Canvas cv, float cx, float cy, float rx, float ry, Color body)
        {
            // Soft shadow, then the stone: lit from the top left.
            cv.Paint((x, y) =>
            {
                float e = Sq((x - cx - rx * 0.25f) / (rx * 1.15f)) + Sq((y - cy + ry * 0.55f) / (ry * 0.9f));
                return e < 1f ? C(90, 150, 70, 0.14f * (1f - e)) : (Color?)null;
            });
            cv.Paint((x, y) =>
            {
                float nx = (x - cx) / rx, ny = (y - cy) / ry;
                float e = nx * nx + ny * ny;
                if (e > 1f) return null;
                float light = Mathf.Clamp01(0.55f + 0.35f * ny - 0.25f * nx);
                var c = Color.Lerp(body * 0.84f, body * 1.08f, light);
                if (e > 0.8f) c = Color.Lerp(c, body * 0.78f, (e - 0.8f) / 0.2f * 0.6f);
                c.a = Mathf.Clamp01((1f - e) * 8f);
                return c;
            });
        }

        private static float Sq(float v) => v * v;

        /// <summary>A soft, lighter patch of short grass under a clump (feathered all round).</summary>
        private static void Halo(Canvas cv, float cx, float cy, float rx, float ry)
        {
            cv.Paint((x, y) =>
            {
                float e = Sq((x - cx) / rx) + Sq((y - cy) / ry);
                return e < 1f ? C(176, 216, 150, 0.42f * (1f - e) * (1f - e)) : (Color?)null;
            });
        }

        private static void Flower(Canvas cv, float cx, float cy, float r, Color petal)
        {
            var leaf = C(118, 174, 84);
            cv.Paint((x, y) =>
            {
                // two small leaves under the flower
                float a = Sq((x - cx - r * 0.9f) / (r * 0.8f)) + Sq((y - cy + r * 0.9f) / (r * 0.4f));
                float b = Sq((x - cx + r * 0.9f) / (r * 0.8f)) + Sq((y - cy + r * 0.8f) / (r * 0.4f));
                return a < 1f || b < 1f ? leaf : (Color?)null;
            });
            cv.Paint((x, y) =>
            {
                float dx = x - cx, dy = (y - cy) * 1.25f; // a little flattened: lying on the ground
                for (int k = 0; k < 5; k++)
                {
                    float ang = k * Mathf.PI * 2f / 5f + 0.3f;
                    float px = Mathf.Cos(ang) * r * 0.62f, py = Mathf.Sin(ang) * r * 0.62f;
                    if (Sq(dx - px) + Sq(dy - py) < Sq(r * 0.48f)) return Color.Lerp(petal, Color.white, 0.12f + 0.1f * Mathf.Sin(ang));
                }

                return null;
            });
            cv.Paint((x, y) => Sq(x - cx) + Sq((y - cy) * 1.25f) < Sq(r * 0.32f) ? C(236, 150, 80) : (Color?)null);
        }

        private static void Dirt(Canvas cv, float rx, float ry, int seed)
        {
            var rng = new System.Random(seed);
            float p1 = (float)rng.NextDouble() * 6f, p2 = (float)rng.NextDouble() * 6f, p3 = (float)rng.NextDouble() * 6f;
            float Edge(float ang) => 1f + 0.16f * Mathf.Sin(3f * ang + p1) + 0.1f * Mathf.Sin(5f * ang + p2) + 0.06f * Mathf.Sin(9f * ang + p3);
            var sand = C(226, 214, 140);
            cv.Paint((x, y) =>
            {
                float nx = x / rx, ny = y / ry;
                float r = Mathf.Sqrt(nx * nx + ny * ny), lim = Edge(Mathf.Atan2(ny, nx));
                if (r > lim * 1.12f) return null;
                if (r > lim)
                {
                    // a soft, lighter rim of short grass
                    float k = (r - lim) / (lim * 0.12f);
                    return C(160, 206, 118, 0.35f * (1f - k));
                }

                float inner = r / lim;
                var c = Color.Lerp(sand * 1.03f, sand * 0.95f, inner * inner);
                c.a = Mathf.Clamp01((lim - r) / lim * 3.5f); // feathered edge
                return c;
            });
            // a few specks of grit
            for (int k = 0; k < 6; k++)
            {
                float sx = ((float)rng.NextDouble() - 0.5f) * rx * 1.1f, sy = ((float)rng.NextDouble() - 0.5f) * ry * 1.0f;
                Stone(cv, sx, sy, 1.2f, 0.8f, C(200, 186, 130));
            }
        }

        private static void WriteDetails()
        {
            var stone = C(214, 222, 208);
            var shapes = new List<(string name, Action<Canvas> draw)>
            {
                ("pebbles_1", cv => { Halo(cv, 0f, 0f, 13f, 6.5f); Stone(cv, -4f, 0f, 4.5f, 3f, stone); Stone(cv, 4f, -1.5f, 2.8f, 1.9f, stone * 1.02f); }),
                ("pebbles_2", cv => { Halo(cv, 0f, 0f, 9f, 4.5f); Stone(cv, 0f, 0f, 3.8f, 2.5f, stone); }),
                ("pebbles_3", cv => { Halo(cv, 0f, 0f, 14f, 6.5f); Stone(cv, -5f, 1f, 2.6f, 1.7f, stone); Stone(cv, 1f, -1f, 3.4f, 2.2f, stone * 0.97f); Stone(cv, 6f, 1.5f, 2f, 1.3f, stone); }),
                ("rock_1", cv =>
                {
                    Halo(cv, 0f, 0f, 16f, 8f);
                    Stone(cv, -2f, 1f, 6f, 4.2f, stone * 0.96f);
                    cv.Paint((x, y) => Sq((x + 3.5f) / 3.2f) + Sq((y - 3.5f) / 1.5f) < 1f ? C(150, 196, 104, 0.8f) : (Color?)null); // moss
                    Stone(cv, 6f, -1.5f, 2.4f, 1.6f, stone);
                    Flower(cv, 3f, 5f, 2.1f, C(250, 226, 222));
                    Flower(cv, 9f, 3f, 1.9f, C(250, 232, 228));
                }),
                ("flowers_pink", cv => { Halo(cv, 0f, 1f, 13f, 6.5f); Flower(cv, -5f, 1f, 2.3f, C(250, 216, 214)); Flower(cv, 1f, -2f, 2.5f, C(248, 206, 206)); Flower(cv, 6f, 2.5f, 2.1f, C(252, 222, 220)); Stone(cv, -1f, 4f, 2.2f, 1.4f, stone); }),
                ("flowers_white", cv => { Halo(cv, 0f, 0f, 12f, 6f); Flower(cv, -5f, 0f, 2.3f, C(252, 250, 246)); Flower(cv, 2f, 3f, 2.4f, C(248, 246, 242)); Flower(cv, 6f, -2f, 2f, C(252, 252, 250)); }),
                ("flowers_yellow", cv => { Halo(cv, 0f, 1f, 12f, 6f); Flower(cv, -4f, 2f, 2.3f, C(250, 226, 110)); Flower(cv, 3f, -1f, 2.4f, C(246, 216, 96)); Flower(cv, 0f, 5f, 2f, C(252, 232, 130)); }),
                ("dirt_1", cv => Dirt(cv, 18f, 8f, 3)),
                ("dirt_2", cv => Dirt(cv, 15f, 7f, 11)),
            };

            int columns = 5, rows = (shapes.Count + columns - 1) / columns;
            int w = columns * DetailStrideW, h = rows * DetailStrideH;
            var px = new Color32[w * h];
            var rects = new List<SpriteRect>();
            for (int n = 0; n < shapes.Count; n++)
            {
                var cv = new Canvas(DetailW, DetailH);
                shapes[n].draw(cv);
                int col = n % columns, row = n / columns;
                int ox = col * DetailStrideW + DetailPad, oy = row * DetailStrideH + DetailPad;
                for (int y = 0; y < DetailH; y++)
                for (int x = 0; x < DetailW; x++)
                    px[(oy + y) * w + ox + x] = cv.Pixel(x, y);
                rects.Add(new SpriteRect
                {
                    name = shapes[n].name,
                    rect = new Rect(ox, oy, DetailW, DetailH),
                    alignment = SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f),
                });
            }

            PlaceholderArtGenerator.EnsureFolder(Path.GetDirectoryName(DetailsPath).Replace('\\', '/'));
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(DetailsPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(DetailsPath, ImportAssetOptions.ForceSynchronousImport);
            Slice(DetailsPath, rects, mipmaps: false);
        }

        // ------------------------------------------------------------------ Plot outlines (edit mode)

        public const string PlotEdgesPath = "Assets/_Game/Art/Environment/PH_PlotEdges.png";

        /// <summary>The 16 cell pictures of dashed plot edges, index = edges drawn: 1 = -X side, 2 = -Y side, 4 = +X side, 8 = +Y side.</summary>
        public static Sprite[] LoadPlotEdges()
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(PlotEdgesPath).OfType<Sprite>().ToDictionary(x => x.name);
            return Enumerable.Range(0, 16).Select(m => all.TryGetValue($"plot_edges_{m}", out var sp) ? sp : null).ToArray();
        }

        /// <summary>
        /// Dashed lines along chosen edges of a cell diamond. Each edge holds exactly four dashes with half a gap at both ends,
        /// so the dashes line up across cells and a plot's border reads as one dashed line.
        /// </summary>
        private static void WritePlotEdges()
        {
            var b = new Vector2(0f, -TileH * 0.5f);
            var r = new Vector2(TileW * 0.5f, 0f);
            var t = new Vector2(0f, TileH * 0.5f);
            var l = new Vector2(-TileW * 0.5f, 0f);
            var edges = new[] { (b, l), (b, r), (r, t), (l, t) }; // -X, -Y, +X, +Y
            const float thickness = 1.3f; // half width in pixels
            var ink = new Color(0.16f, 0.22f, 0.14f, 0.5f);
            int w = Block * StrideW, h = Block * StrideH;
            var px = new Color32[w * h];
            var rects = new List<SpriteRect>();
            for (int mask = 0; mask < 16; mask++)
            {
                int col = mask % Block, row = mask / Block;
                int ox = col * StrideW + Pad, oy = row * StrideH + Pad;
                for (int y = 0; y < TileH; y++)
                for (int x = 0; x < TileW; x++)
                {
                    float cover = 0f;
                    for (int sy = 0; sy < SS; sy++)
                    for (int sx = 0; sx < SS; sx++)
                    {
                        var q = new Vector2(x + (sx + 0.5f) / SS - TileW * 0.5f, y + (sy + 0.5f) / SS - TileH * 0.5f);
                        for (int e = 0; e < 4; e++)
                        {
                            if ((mask & (1 << e)) == 0) continue;
                            var (a, c) = edges[e];
                            var seg = c - a;
                            float len = seg.magnitude;
                            float along = Vector2.Dot(q - a, seg) / len;
                            if (along < 0f || along > len) continue;
                            float across = Mathf.Abs(seg.x * (q.y - a.y) - seg.y * (q.x - a.x)) / len;
                            if (across > thickness) continue;
                            float period = len / 4f, phase = Mathf.Repeat(along, period);
                            if (phase < period * 0.2f || phase > period * 0.8f) continue; // 40 % gaps, centred on the cell corners
                            cover += 1f;
                            break;
                        }
                    }

                    if (cover <= 0f) continue;
                    var c32 = ink;
                    c32.a *= cover / (SS * SS);
                    px[(oy + y) * w + ox + x] = c32;
                }

                rects.Add(new SpriteRect
                {
                    name = $"plot_edges_{mask}",
                    rect = new Rect(ox, oy, TileW, TileH),
                    alignment = SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f),
                });
            }

            PlaceholderArtGenerator.EnsureFolder("Assets/_Game/Art/Environment");
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(PlotEdgesPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(PlotEdgesPath, ImportAssetOptions.ForceSynchronousImport);
            Slice(PlotEdgesPath, rects, mipmaps: false);
        }

        // ------------------------------------------------------------------ Import

        internal static void Slice(string path, List<SpriteRect> rects, bool mipmaps, SpriteMeshType meshType = SpriteMeshType.FullRect)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = ArtConventions.PixelsPerUnit;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = mipmaps;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = meshType;
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.format = TextureImporterFormat.ASTC_4x4;
            android.maxTextureSize = 2048;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
            provider.InitSpriteEditorDataProvider();
            var existing = provider.GetSpriteRects().ToDictionary(r => r.name, r => r.spriteID);
            foreach (var r in rects) r.spriteID = existing.TryGetValue(r.name, out var id) ? id : GUID.Generate();
            provider.SetSpriteRects(rects.ToArray());
            provider.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
            provider.Apply();
            importer.SaveAndReimport();
        }
    }
}
