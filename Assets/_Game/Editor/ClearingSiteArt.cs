using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// Draws the land-clearing site (v0.43.8), original art made in code: a yellow logging truck with a crane and a log, a
    /// bulldozer, workers in yellow helmets (one with a jackhammer), striped safety barriers with red lamps and their glow, a
    /// warning sign, a log pile, a dirt patch and the golden clock of the countdown bar. One atlas, 128 px per cell like the
    /// buildings; standing things have their pivot at the foot (they depth-sort), the crane at its hinge, the log, glow,
    /// dirt and clock in the middle. Kept if it exists; TownBuilder > Art > Redraw Clearing Site redraws it.
    /// </summary>
    public static class ClearingSiteArt
    {
        public const string AtlasPath = "Assets/_Game/Art/Environment/PH_ClearingSite.png";

        private sealed class Part
        {
            public string Name;
            public int W, H;
            /// <summary>Pixel position of the pivot (from the bottom-left), also the drawing origin.</summary>
            public Vector2 Pivot;
            public Action<Canvas> Draw;
            public bool Outline = true;
            /// <summary>9-slice border (left, bottom, right, top) for stretchable parts (the countdown bar).</summary>
            public Vector4 Border;
        }

        private const int K = 3, Pad = 4;

        [MenuItem("TownBuilder/Art/Redraw Clearing Site", priority = 35)]
        public static void RedrawMenu()
        {
            Generate(force: true);
            EditorUtility.DisplayDialog("Clearing site", "Clearing site redrawn. Rebuild the scenes to use it.", "OK");
        }

        public static Sprite Load(string name) =>
            AssetDatabase.LoadAllAssetsAtPath(AtlasPath).OfType<Sprite>().FirstOrDefault(s => s.name == name);

        public static void Generate(bool force = false)
        {
            if (!force && File.Exists(AtlasPath)) return;
            var parts = Parts();
            // Shelf packing, one row per 4 parts.
            int x = 0, y = 0, rowH = 0, w = 0;
            var spots = new List<(Part part, int x, int y)>();
            for (int i = 0; i < parts.Count; i++)
            {
                if (i > 0 && i % 4 == 0) { y += rowH; x = 0; rowH = 0; }
                var p = parts[i];
                spots.Add((p, x + Pad, y + Pad));
                x += p.W + 2 * Pad;
                rowH = Math.Max(rowH, p.H + 2 * Pad);
                w = Math.Max(w, x);
            }

            int h = y + rowH;
            var px = new Color32[w * h];
            var rects = new List<SpriteRect>();
            foreach (var (p, ox, oy) in spots)
            {
                var cv = new Canvas(p.W, p.H, p.Pivot);
                p.Draw(cv);
                var pix = cv.Pixels();
                if (p.Outline) AddOutline(pix, p.W, p.H);
                for (int yy = 0; yy < p.H; yy++)
                for (int xx = 0; xx < p.W; xx++)
                    px[(oy + yy) * w + ox + xx] = pix[yy * p.W + xx];
                rects.Add(new SpriteRect
                {
                    name = p.Name, rect = new Rect(ox, oy, p.W, p.H), alignment = SpriteAlignment.Custom,
                    pivot = new Vector2(p.Pivot.x / p.W, p.Pivot.y / p.H),
                    border = p.Border,
                });
            }

            PlaceholderArtGenerator.EnsureFolder("Assets/_Game/Art/Environment");
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(AtlasPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(AtlasPath, ImportAssetOptions.ForceSynchronousImport);
            GrassFieldArt.Slice(AtlasPath, rects, mipmaps: false, SpriteMeshType.Tight);
        }

        // ------------------------------------------------------------------ The parts

        private static readonly Color Yellow = C(250, 196, 40), YellowDark = C(206, 146, 22), YellowLight = C(255, 226, 110);
        private static readonly Color Steel = C(120, 128, 138), SteelDark = C(78, 84, 94), SteelLight = C(176, 184, 192);
        private static readonly Color Tyre = C(44, 44, 50), Hub = C(238, 178, 40);
        private static readonly Color Wood = C(150, 92, 48), WoodDark = C(110, 64, 32), WoodEnd = C(226, 178, 112), Ring = C(176, 124, 72);
        private static readonly Color Glass = C(120, 190, 236);
        private static readonly Color Skin = C(244, 196, 150), Shirt = C(240, 244, 248), Overall = C(64, 110, 196), OverallDark = C(44, 80, 150);
        private static readonly Color Red = C(226, 52, 44), Black = C(40, 40, 44);

        private static List<Part> Parts() => new List<Part>
        {
            new Part { Name = "truck", W = 176, H = 120, Pivot = new Vector2(88, 10), Draw = Truck },
            new Part { Name = "crane", W = 96, H = 40, Pivot = new Vector2(10, 20), Draw = Crane },
            new Part { Name = "log", W = 70, H = 22, Pivot = new Vector2(35, 11), Draw = cv => Log(cv, -30f, 0f, 60f, 8.5f) },
            new Part { Name = "bulldozer", W = 120, H = 92, Pivot = new Vector2(60, 8), Draw = Bulldozer },
            new Part { Name = "worker", W = 34, H = 66, Pivot = new Vector2(17, 4), Draw = cv => Worker(cv, false) },
            new Part { Name = "worker_jackhammer", W = 46, H = 66, Pivot = new Vector2(20, 4), Draw = cv => Worker(cv, true) },
            new Part { Name = "barrier", W = 70, H = 52, Pivot = new Vector2(35, 6), Draw = Barrier },
            new Part { Name = "glow", W = 28, H = 28, Pivot = new Vector2(14, 14), Outline = false, Draw = Glow },
            new Part { Name = "sign", W = 48, H = 84, Pivot = new Vector2(24, 6), Draw = Sign },
            new Part { Name = "log_pile", W = 96, H = 54, Pivot = new Vector2(48, 8), Draw = LogPile },
            new Part { Name = "dirt", W = 240, H = 124, Pivot = new Vector2(120, 62), Outline = false, Draw = Dirt },
            new Part { Name = "clock", W = 96, H = 96, Pivot = new Vector2(48, 48), Draw = Clock },
            // White pill for the countdown bar (tinted in the UI), 9-sliced so its round ends keep their shape.
            new Part { Name = "bar", W = 72, H = 56, Pivot = new Vector2(36, 28), Outline = false, Border = new Vector4(28, 27, 28, 27),
                Draw = cv => cv.Capsule(-8f, 0f, 8f, 0f, 27f, Color.white) },
        };

        private static void Shadow(Canvas cv, float cx, float rx, float ry) =>
            cv.Paint((x, y) => Sq((x - cx) / rx) + Sq(y / ry) < 1f ? C(20, 40, 16, 0.25f) : (Color?)null);

        private static void Truck(Canvas cv)
        {
            Shadow(cv, 4f, 84f, 10f);
            // Trailer frame and bed (right), cab (left).
            cv.Box(-52f, 18f, 82f, 30f, SteelDark);
            cv.Box(-52f, 26f, 82f, 34f, Steel);
            // Stakes holding the logs.
            foreach (float sx in new[] { -46f, 4f, 52f, 76f })
                cv.Box(sx - 2.5f, 30f, sx + 2.5f, 76f, SteelLight);
            // Logs: three stacked, ends towards the camera on the right.
            Log(cv, -50f, 44f, 126f, 9f);
            Log(cv, -46f, 60f, 122f, 9f);
            Log(cv, -42f, 76f, 114f, 8.5f);
            // Cab.
            cv.Box(-84f, 16f, -46f, 64f, Yellow);
            cv.Box(-84f, 16f, -78f, 64f, YellowDark);
            cv.Box(-80f, 40f, -54f, 60f, Glass);
            cv.Box(-80f, 52f, -54f, 60f, Color.Lerp(Glass, Color.white, 0.35f));
            cv.Box(-86f, 60f, -44f, 68f, YellowLight);
            cv.Box(-70f, 68f, -62f, 76f, Red); // roof light
            cv.Box(-88f, 18f, -82f, 30f, Steel); // bumper
            // Wheels.
            foreach (float wx in new[] { -66f, -12f, 30f, 58f })
            {
                cv.Circle(wx, 16f, 13f, Tyre);
                cv.Circle(wx, 16f, 6f, Hub);
            }
        }

        private static void Crane(Canvas cv)
        {
            // A boom from its hinge (0, 0) to the right, with the claw hanging at the tip.
            cv.Circle(0f, 0f, 8f, SteelDark);
            cv.Line(0f, 0f, 72f, 6f, 5.5f, Yellow);
            cv.Line(0f, 2f, 72f, 8f, 2f, YellowLight);
            cv.Line(72f, 6f, 72f, -10f, 1.6f, SteelDark);
            cv.Box(64f, -16f, 80f, -10f, Steel);
            cv.Line(66f, -16f, 62f, -24f, 2.2f, SteelDark);
            cv.Line(78f, -16f, 82f, -24f, 2.2f, SteelDark);
        }

        private static void Bulldozer(Canvas cv)
        {
            Shadow(cv, 4f, 56f, 8f);
            // Tracks.
            cv.Capsule(-40f, 14f, 40f, 14f, 12f, Tyre);
            foreach (float wx in new[] { -34f, -12f, 12f, 34f }) cv.Circle(wx, 14f, 5f, Steel);
            // Body and cab.
            cv.Box(-34f, 24f, 34f, 44f, Yellow);
            cv.Box(-34f, 24f, -28f, 44f, YellowDark);
            cv.Box(0f, 44f, 30f, 72f, Yellow);
            cv.Box(4f, 52f, 26f, 68f, Glass);
            cv.Box(-2f, 72f, 32f, 77f, YellowLight);
            // Driver: helmet in the window.
            cv.Circle(15f, 60f, 5f, Skin);
            cv.Ellipse(15f, 65f, 7f, 4f, Yellow);
            // Exhaust pipe.
            cv.Box(-24f, 44f, -19f, 62f, SteelDark);
            // Blade at the front (left).
            cv.Line(-36f, 30f, -48f, 22f, 3f, SteelDark);
            cv.Box(-60f, 4f, -48f, 38f, Yellow);
            cv.Box(-60f, 4f, -55f, 38f, YellowDark);
            cv.Box(-62f, 2f, -46f, 6f, SteelLight);
        }

        private static void Worker(Canvas cv, bool jackhammer)
        {
            Shadow(cv, 0f, 13f, 4f);
            // Legs (overalls), body, arms, head, helmet.
            cv.Box(-8f, 0f, -2f, 22f, OverallDark);
            cv.Box(2f, 0f, 8f, 22f, Overall);
            cv.Box(-9f, 0f, -1f, 3f, Black);
            cv.Box(1f, 0f, 9f, 3f, Black);
            cv.Box(-9f, 20f, 9f, 42f, Shirt);
            cv.Box(-8f, 20f, 8f, 34f, Overall);
            cv.Box(-5f, 34f, -3f, 42f, Overall); // braces
            cv.Box(3f, 34f, 5f, 42f, Overall);
            if (jackhammer)
            {
                // Arms down to the handle; the red jackhammer in front.
                cv.Line(-8f, 38f, 4f, 26f, 2.6f, Shirt);
                cv.Line(8f, 38f, 14f, 26f, 2.6f, Shirt);
                cv.Box(2f, 24f, 20f, 28f, Black);
                cv.Box(7f, 8f, 15f, 26f, Red);
                cv.Box(9f, 0f, 13f, 8f, SteelLight);
            }
            else
            {
                cv.Line(-9f, 40f, -12f, 24f, 2.6f, Shirt);
                cv.Line(9f, 40f, 12f, 24f, 2.6f, Shirt);
                cv.Circle(-12f, 23f, 2.6f, Skin);
                cv.Circle(12f, 23f, 2.6f, Skin);
            }

            cv.Circle(0f, 49f, 7.5f, Skin);
            cv.Box(-3f, 45f, 3f, 47f, C(110, 70, 40)); // moustache
            cv.Ellipse(0f, 55f, 10f, 6f, Yellow);
            cv.Box(-11f, 51f, 11f, 54f, YellowDark);
            cv.Ellipse(-2f, 57f, 4f, 2f, YellowLight);
        }

        private static void Barrier(Canvas cv)
        {
            Shadow(cv, 0f, 32f, 5f);
            foreach (float px in new[] { -26f, 26f })
            {
                cv.Box(px - 6f, 0f, px + 6f, 6f, Steel);
                cv.Box(px - 3f, 6f, px + 3f, 38f, Yellow);
                cv.Circle(px, 42f, 5f, Red);
                cv.Circle(px - 1.5f, 43.5f, 1.6f, C(255, 190, 180));
            }

            // Striped board.
            cv.Paint((x, y) =>
            {
                if (x < -30f || x > 30f || y < 18f || y > 30f) return null;
                return Mathf.Repeat((x + y) / 14f, 1f) < 0.5f ? Yellow : Black;
            });
        }

        private static void Glow(Canvas cv) =>
            cv.Paint((x, y) =>
            {
                float r = Mathf.Sqrt(x * x + y * y) / 13f;
                return r < 1f ? C(255, 80, 60, Mathf.Pow(1f - r, 1.6f) * 0.85f) : (Color?)null;
            });

        private static void Sign(Canvas cv)
        {
            Shadow(cv, 0f, 14f, 4f);
            cv.Box(-9f, 0f, 9f, 6f, Steel);
            cv.Box(-2.5f, 6f, 2.5f, 52f, SteelLight);
            // Yellow triangle with a black edge and "!".
            cv.Paint((x, y) =>
            {
                float yy = y - 44f; // triangle from y 44 to 78
                if (yy < 0f || yy > 34f) return null;
                float half = 21f * (1f - yy / 34f);
                if (Mathf.Abs(x) > half) return null;
                bool edge = Mathf.Abs(x) > half - 3.2f || yy < 3.2f;
                return edge ? Black : Yellow;
            });
            cv.Box(-2f, 56f, 2f, 70f, Black);
            cv.Circle(0f, 51f, 2.2f, Black);
        }

        private static void LogPile(Canvas cv)
        {
            Shadow(cv, 0f, 46f, 7f);
            Log(cv, -42f, 10f, 80f, 8.5f);
            Log(cv, -38f, 26f, 76f, 8.5f);
            Log(cv, -28f, 42f, 60f, 8f);
        }

        private static void Log(Canvas cv, float x0, float y, float length, float r)
        {
            cv.Capsule(x0, y, x0 + length, y, r, Wood);
            cv.Line(x0, y + r * 0.45f, x0 + length, y + r * 0.45f, r * 0.25f, Color.Lerp(Wood, WoodEnd, 0.25f));
            cv.Line(x0, y - r * 0.5f, x0 + length, y - r * 0.5f, r * 0.25f, WoodDark);
            cv.Ellipse(x0 + length, y, r * 0.55f, r, WoodEnd);
            cv.Paint((x, yy) => Mathf.Abs(Mathf.Sqrt(Sq((x - x0 - length) / (r * 0.55f)) + Sq((yy - y) / r)) - 0.55f) < 0.09f ? Ring : (Color?)null);
        }

        private static void Dirt(Canvas cv)
        {
            float Edge(float a) => 1f + 0.08f * Mathf.Sin(3f * a + 0.4f) + 0.05f * Mathf.Sin(7f * a + 1.1f);
            cv.Paint((x, y) =>
            {
                float nx = x / 112f, ny = y / 56f;
                float r = Mathf.Sqrt(nx * nx + ny * ny), lim = Edge(Mathf.Atan2(ny, nx));
                if (r > lim) return null;
                var c = Color.Lerp(C(176, 126, 74), C(142, 96, 54), Mathf.Clamp01(r / lim));
                float tracks = Mathf.Sin((x * 0.5f - y) * 0.35f);
                if (tracks > 0.9f && r < lim * 0.85f) c = Color.Lerp(c, C(110, 72, 40), 0.5f);
                c.a = Mathf.Clamp01((lim - r) / lim * 6f);
                return c;
            });
        }

        private static void Clock(Canvas cv)
        {
            cv.Circle(0f, 0f, 44f, C(204, 136, 20));
            cv.Circle(0f, 0f, 40f, C(250, 196, 46));
            cv.Circle(0f, 0f, 31f, C(255, 246, 214));
            cv.Paint((x, y) => Mathf.Abs(Mathf.Sqrt(x * x + y * y) - 31f) < 2f ? C(214, 150, 30) : (Color?)null);
            for (int k = 0; k < 12; k++)
            {
                float a = k * Mathf.PI / 6f;
                cv.Circle(Mathf.Sin(a) * 25f, Mathf.Cos(a) * 25f, k % 3 == 0 ? 2.6f : 1.6f, C(170, 120, 40));
            }

            cv.Line(0f, 0f, 0f, 20f, 3f, C(70, 50, 30));
            cv.Line(0f, 0f, 14f, -6f, 3f, C(70, 50, 30));
            cv.Circle(0f, 0f, 4.5f, C(214, 150, 30));
            cv.Ellipse(-16f, 22f, 10f, 5f, C(255, 255, 255, 0.45f));
        }

        // ------------------------------------------------------------------ Drawing helpers

        private static Color C(int r, int g, int b, float a = 1f) => new Color(r / 255f, g / 255f, b / 255f, a);
        private static float Sq(float v) => v * v;

        private sealed class Canvas
        {
            private readonly int _w, _h;
            private readonly Vector2 _origin;
            private readonly Color[] _p;

            public Canvas(int w, int h, Vector2 origin)
            {
                _w = w * K;
                _h = h * K;
                _origin = origin;
                _p = new Color[_w * _h];
            }

            /// <summary>Paints a shape; <paramref name="shade"/> gets pixel coordinates relative to the pivot, y up.</summary>
            public void Paint(Func<float, float, Color?> shade)
            {
                for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    var c = shade((x + 0.5f) / K - _origin.x, (y + 0.5f) / K - _origin.y);
                    if (c == null) continue;
                    var s = c.Value;
                    var d = _p[y * _w + x];
                    float a = s.a + d.a * (1f - s.a);
                    _p[y * _w + x] = a <= 0f ? Color.clear : new Color(
                        (s.r * s.a + d.r * d.a * (1f - s.a)) / a, (s.g * s.a + d.g * d.a * (1f - s.a)) / a, (s.b * s.a + d.b * d.a * (1f - s.a)) / a, a);
                }
            }

            public void Box(float x0, float y0, float x1, float y1, Color c) =>
                Paint((x, y) => x >= x0 && x <= x1 && y >= y0 && y <= y1 ? c : (Color?)null);

            public void Circle(float cx, float cy, float r, Color c) =>
                Paint((x, y) => Sq(x - cx) + Sq(y - cy) <= r * r ? c : (Color?)null);

            public void Ellipse(float cx, float cy, float rx, float ry, Color c) =>
                Paint((x, y) => Sq((x - cx) / rx) + Sq((y - cy) / ry) <= 1f ? c : (Color?)null);

            /// <summary>A thick line with round ends (<paramref name="r"/> = half width).</summary>
            public void Line(float x0, float y0, float x1, float y1, float r, Color c) => Capsule(x0, y0, x1, y1, r, c);

            public void Capsule(float x0, float y0, float x1, float y1, float r, Color c)
            {
                var a = new Vector2(x0, y0);
                var seg = new Vector2(x1 - x0, y1 - y0);
                float l2 = Mathf.Max(1e-4f, seg.sqrMagnitude);
                Paint((x, y) =>
                {
                    var q = new Vector2(x, y);
                    float t = Mathf.Clamp01(Vector2.Dot(q - a, seg) / l2);
                    return (q - (a + seg * t)).sqrMagnitude <= r * r ? c : (Color?)null;
                });
            }

            public Color32[] Pixels()
            {
                int w = _w / K, h = _h / K;
                var result = new Color32[w * h];
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float r = 0, g = 0, b = 0, a = 0;
                    for (int sy = 0; sy < K; sy++)
                    for (int sx = 0; sx < K; sx++)
                    {
                        var c = _p[(y * K + sy) * _w + x * K + sx];
                        r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;
                    }

                    result[y * w + x] = a <= 0f ? new Color32(0, 0, 0, 0) : (Color32)new Color(r / a, g / a, b / a, a / (K * K));
                }

                return result;
            }
        }

        /// <summary>A soft dark outline round the shape (cartoon look, like the other generated art).</summary>
        private static void AddOutline(Color32[] px, int w, int h)
        {
            var copy = (Color32[])px.Clone();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (copy[y * w + x].a > 40) continue;
                int best = 0;
                for (int oy = -1; oy <= 1; oy++)
                for (int ox = -1; ox <= 1; ox++)
                {
                    int nx = x + ox, ny = y + oy;
                    if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                    best = Math.Max(best, copy[ny * w + nx].a);
                }

                if (best > 120) px[y * w + x] = new Color32(52, 40, 32, (byte)Math.Min(230, best));
            }
        }
    }
}
