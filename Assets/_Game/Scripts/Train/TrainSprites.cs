using System.Collections.Generic;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Pictures of the train's wagons, drawn in code (no art files): an isometric box on two pairs of wheels, seen from the lower left.
    /// One wagon per crate; its look says what the crate needs: an open red box (items missing), an open red box with a green check
    /// (the items are in the barn), a closed red box with a green lid (loaded), and an open blue box (for the arriving train, with the
    /// crate's item shown inside by the mover). Pivot = the centre of the wagon's rear end on the ground (on the track's centre line).
    /// </summary>
    public static class TrainSprites
    {
        public enum WagonLook
        {
            Empty,      // open red box
            Available,  // open red box + green check
            Loaded,     // closed red box with a green lid
            Cargo,      // open blue box (arriving)
        }

        /// <summary>Length of a wagon along the track in grid cells (the pitch between wagons adds a little gap).</summary>
        public const float LengthCells = 1.2f;

        /// <summary>Where the open top's centre is, relative to the pivot, in world units (the mover puts the item icon there).</summary>
        public static readonly Vector2 OpeningCentre = new Vector2(-38f / PixelsPerUnit, 51f / PixelsPerUnit);

        public const float PixelsPerUnit = 128f;

        // Box geometry in pixels: along the track (screen dx = L, dy = L/2), across (dx = -W, dy = W/2), height.
        private const int Len = 76, Wid = 40, Hgt = 40, LidThickness = 8, WallThickness = 5;
        private const int TexW = 136, TexH = 124;
        private const float Ox = 48f, Oy = 54f;

        private static readonly Dictionary<WagonLook, Sprite> Cache = new Dictionary<WagonLook, Sprite>();

        public static Sprite Wagon(WagonLook look)
        {
            if (!Cache.TryGetValue(look, out var sprite) || sprite == null)
            {
                sprite = Make(look);
                Cache[look] = sprite;
            }

            return sprite;
        }

        /// <summary>Builds every picture now (the first arrival must not hitch while they are drawn).</summary>
        public static void Warm()
        {
            foreach (WagonLook look in System.Enum.GetValues(typeof(WagonLook))) Wagon(look);
        }

        // ------------------------------------------------------------------ Drawing

        private struct Palette
        {
            public Color Left, Right, Top, Rim, Inner, Plank;
        }

        private static Palette PaletteFor(WagonLook look)
        {
            if (look == WagonLook.Cargo)
                return new Palette
                {
                    Left = new Color(0.2f, 0.45f, 0.95f), Right = new Color(0.13f, 0.32f, 0.78f), Top = new Color(0.3f, 0.55f, 1f),
                    Rim = new Color(0.36f, 0.6f, 1f), Inner = new Color(0.07f, 0.16f, 0.45f), Plank = new Color(0.08f, 0.2f, 0.55f),
                };
            return new Palette
            {
                Left = new Color(0.88f, 0.2f, 0.17f), Right = new Color(0.68f, 0.12f, 0.12f), Top = new Color(0.95f, 0.32f, 0.26f),
                Rim = new Color(0.98f, 0.4f, 0.32f), Inner = new Color(0.36f, 0.05f, 0.06f), Plank = new Color(0.6f, 0.1f, 0.1f),
            };
        }

        // Screen position (y down) of a point of the box: a along the track towards the rear, b across towards the viewer, h up.
        private static Vector2 P(float a, float b, float h) => new Vector2(Ox + a - b, Oy + 0.5f * a + 0.5f * b - h);

        private static Sprite Make(WagonLook look)
        {
            var pal = PaletteFor(look);
            bool closed = look == WagonLook.Loaded;
            var pixels = new Color32[TexW * TexH];

            // Faces (counter-clockwise or not: the distance helper copes).
            var left = new[] { P(0, Wid, 0), P(Len, Wid, 0), P(Len, Wid, Hgt), P(0, Wid, Hgt) };
            var right = new[] { P(Len, 0, 0), P(Len, Wid, 0), P(Len, Wid, Hgt), P(Len, 0, Hgt) };
            var top = new[] { P(0, 0, Hgt), P(Len, 0, Hgt), P(Len, Wid, Hgt), P(0, Wid, Hgt) };
            int t = WallThickness;
            var opening = new[] { P(t, t, Hgt), P(Len - t, t, Hgt), P(Len - t, Wid - t, Hgt), P(t, Wid - t, Hgt) };
            const int lip = 3, lid = LidThickness;
            var lidTop = new[] { P(-lip, -lip, Hgt + lid), P(Len + lip, -lip, Hgt + lid), P(Len + lip, Wid + lip, Hgt + lid), P(-lip, Wid + lip, Hgt + lid) };
            var lidLeft = new[] { P(-lip, Wid + lip, Hgt), P(Len + lip, Wid + lip, Hgt), P(Len + lip, Wid + lip, Hgt + lid), P(-lip, Wid + lip, Hgt + lid) };
            var lidRight = new[] { P(Len + lip, -lip, Hgt), P(Len + lip, Wid + lip, Hgt), P(Len + lip, Wid + lip, Hgt + lid), P(Len + lip, -lip, Hgt + lid) };
            const int depth = 22;
            var farWall = new[] { P(t, t, Hgt), P(Len - t, t, Hgt), P(Len - t, t, Hgt - depth), P(t, t, Hgt - depth) };
            var frontWall = new[] { P(t, t, Hgt), P(t, Wid - t, Hgt), P(t, Wid - t, Hgt - depth), P(t, t, Hgt - depth) };

            var wheelCentres = new[] { P(0.2f * Len, Wid, 2f), P(0.8f * Len, Wid, 2f) };
            var outline = new Color(0.2f, 0.03f, 0.04f);

            for (int row = 0; row < TexH; row++)
            {
                for (int col = 0; col < TexW; col++)
                {
                    var p = new Vector2(col + 0.5f, row + 0.5f);
                    Color c = Color.clear;

                    // Left (long) face with planks, a darker chassis strip, a lighter upper edge.
                    float d = Sd(p, left);
                    if (d < 0.5f)
                    {
                        float a = p.x - Ox + Wid;                     // position along the track on this face
                        float h = Oy + 0.5f * a + 0.5f * Wid - p.y;   // height above the ground
                        var col2 = pal.Left;
                        if (Mathf.Repeat(a, 15f) < 1.4f) col2 = pal.Plank;
                        if (h < 8f) col2 = Color.Lerp(col2, Color.black, 0.45f);
                        if (h > Hgt - 5f) col2 = Color.Lerp(col2, Color.white, 0.18f);
                        c = Over(c, Edge(col2, d, outline), Mathf.Clamp01(0.5f - d));
                    }

                    // Right (rear end) face.
                    d = Sd(p, right);
                    if (d < 0.5f)
                    {
                        float b = Ox + Len - p.x;
                        float h = Oy + 0.5f * Len + 0.5f * b - p.y;
                        var col2 = pal.Right;
                        if (Mathf.Repeat(b, 13f) < 1.3f) col2 = pal.Plank;
                        if (h < 8f) col2 = Color.Lerp(col2, Color.black, 0.45f);
                        c = Over(c, Edge(col2, d, outline), Mathf.Clamp01(0.5f - d));
                    }

                    if (closed)
                    {
                        // Lid sides, then the lid top with two small gold clasps.
                        d = Sd(p, lidLeft);
                        if (d < 0.5f) c = Over(c, Edge(new Color(0.12f, 0.46f, 0.2f), d, outline), Mathf.Clamp01(0.5f - d));
                        d = Sd(p, lidRight);
                        if (d < 0.5f) c = Over(c, Edge(new Color(0.08f, 0.34f, 0.15f), d, outline), Mathf.Clamp01(0.5f - d));
                        d = Sd(p, lidTop);
                        if (d < 0.5f)
                        {
                            float u = Mathf.InverseLerp(0f, 1f, (p.x - lidTop[0].x) / Mathf.Max(1f, lidTop[1].x - lidTop[0].x));
                            var green = Color.Lerp(new Color(0.3f, 0.78f, 0.32f), new Color(0.22f, 0.62f, 0.26f), u);
                            if (d < -3f && d > -5.5f) green = Color.Lerp(green, Color.white, 0.12f); // soft inner highlight
                            c = Over(c, Edge(green, d, outline), Mathf.Clamp01(0.5f - d));
                        }

                        foreach (float at in new[] { 0.3f, 0.72f })
                        {
                            var clasp = new[] { P(at * Len - 4, Wid + lip, Hgt - 12), P(at * Len + 4, Wid + lip, Hgt - 12), P(at * Len + 4, Wid + lip, Hgt + 2), P(at * Len - 4, Wid + lip, Hgt + 2) };
                            d = Sd(p, clasp);
                            if (d < 0.5f) c = Over(c, Edge(new Color(0.98f, 0.8f, 0.25f), d, new Color(0.45f, 0.3f, 0.05f)), Mathf.Clamp01(0.5f - d));
                        }
                    }
                    else
                    {
                        // Open box: rim, dark inside with two inner walls.
                        d = Sd(p, top);
                        if (d < 0.5f) c = Over(c, Edge(pal.Rim, d, outline), Mathf.Clamp01(0.5f - d));
                        float inside = Sd(p, opening);
                        if (inside < 0.5f)
                        {
                            var inner = pal.Inner;
                            if (Sd(p, farWall) < 0f) inner = Color.Lerp(pal.Inner, pal.Right, 0.55f);
                            else if (Sd(p, frontWall) < 0f) inner = Color.Lerp(pal.Inner, pal.Right, 0.3f);
                            c = Over(c, Edge(inner, inside + 1.5f, outline), Mathf.Clamp01(0.5f - inside));
                        }
                    }

                    // Wheels on the near side: dark tyre, grey hub.
                    foreach (var wc in wheelCentres)
                    {
                        float r = (p - wc).magnitude;
                        if (r < 9.5f) c = Over(c, r > 7f ? new Color(0.1f, 0.1f, 0.12f) : (r > 3f ? new Color(0.3f, 0.3f, 0.34f) : new Color(0.65f, 0.65f, 0.7f)), Mathf.Clamp01(9.5f - r));
                    }

                    // A green check on the long face when the items are in the barn.
                    if (look == WagonLook.Available && Sd(p, left) < -1f)
                    {
                        float a = p.x - Ox + Wid;
                        float h = Oy + 0.5f * a + 0.5f * Wid - p.y;
                        var q = new Vector2(a, h);
                        float cd = Mathf.Min(Seg(q, new Vector2(0.3f * Len, 0.5f * Hgt), new Vector2(0.43f * Len, 0.26f * Hgt)),
                                             Seg(q, new Vector2(0.43f * Len, 0.26f * Hgt), new Vector2(0.72f * Len, 0.8f * Hgt)));
                        if (cd < 7.5f) c = Over(c, cd > 4.6f ? Color.white : new Color(0.2f, 0.78f, 0.28f), Mathf.Clamp01(7.8f - cd));
                    }

                    if (c.a > 0f) pixels[(TexH - 1 - row) * TexW + col] = c;
                }
            }

            var tex = new Texture2D(TexW, TexH, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.HideAndDontSave,
            };
            tex.SetPixels32(pixels);
            tex.Apply();
            var pivotScreen = P(Len, Wid * 0.5f, 0f);
            return Sprite.Create(tex, new Rect(0, 0, TexW, TexH), new Vector2(pivotScreen.x / TexW, 1f - pivotScreen.y / TexH), PixelsPerUnit);
        }

        // ------------------------------------------------------------------ Helpers

        private static Color Over(Color under, Color over, float coverage)
        {
            float a = over.a * coverage;
            if (a <= 0f) return under;
            float outA = a + under.a * (1f - a);
            if (outA <= 0f) return Color.clear;
            var rgb = (new Color(over.r, over.g, over.b) * a + new Color(under.r, under.g, under.b) * (under.a * (1f - a))) / outA;
            return new Color(rgb.r, rgb.g, rgb.b, outA);
        }

        // Darkens the last pixels inside a face (the outline between faces).
        private static Color Edge(Color c, float distance, Color outline) => distance > -1.4f ? Color.Lerp(c, outline, 0.85f) : c;

        private static float Seg(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return (p - (a + t * ab)).magnitude;
        }

        /// <summary>Signed distance to a convex quad given in either winding (negative inside).</summary>
        private static float Sd(Vector2 p, Vector2[] pts)
        {
            float area = 0f;
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % pts.Length];
                area += a.x * b.y - b.x * a.y;
            }

            float sign = area >= 0f ? 1f : -1f;
            float dmin = float.MaxValue;
            bool inside = true;
            for (int i = 0; i < pts.Length; i++)
            {
                var a = pts[i];
                var b = pts[(i + 1) % pts.Length];
                var e = b - a;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, e) / e.sqrMagnitude);
                dmin = Mathf.Min(dmin, (p - (a + t * e)).magnitude);
                if (sign * (e.x * (p.y - a.y) - e.y * (p.x - a.x)) < 0f) inside = false;
            }

            return inside ? -dmin : dmin;
        }
    }
}
