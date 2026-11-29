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
    /// Draws the wild forest that covers land not bought yet (v0.43.6), original art made in code: round leafy trees, pines,
    /// bushes, stumps, rocks and small ponds, each in four seasons (green; deeper summer green; golden autumn leaves with
    /// evergreen pines; snow caps in winter). One atlas; every picture stands on its ground point (pivot at the base of
    /// the trunk; ponds lie flat, pivot in the middle) so they depth-sort like buildings. Tight meshes keep overdraw low.
    /// Kept if it exists; TownBuilder > Art > Redraw Forest redraws it.
    /// </summary>
    public static class ForestArt
    {
        public const string AtlasPath = "Assets/_Game/Art/Environment/PH_Forest.png";

        /// <summary>Picture kinds, in atlas column order.</summary>
        public static readonly string[] Kinds = { "tree_round_a", "tree_round_b", "pine_a", "pine_b", "bush_a", "bush_b", "stump", "rock", "pond" };

        private const int SlotW = 144, SlotH = 160, Pad = 4, GroundY = 14, K = 3;

        public static string SpriteName(string kind, Season s) => $"{kind}_{s}";

        [MenuItem("TownBuilder/Art/Redraw Forest", priority = 34)]
        public static void RedrawMenu()
        {
            Generate(force: true);
            EditorUtility.DisplayDialog("Forest", "Forest redrawn. Rebuild the scenes to use it.", "OK");
        }

        public static void Generate(bool force = false)
        {
            if (!force && File.Exists(AtlasPath)) return;
            var seasons = (Season[])Enum.GetValues(typeof(Season));
            int sw = SlotW + 2 * Pad, sh = SlotH + 2 * Pad;
            int w = Kinds.Length * sw, h = seasons.Length * sh;
            var px = new Color32[w * h];
            var rects = new List<SpriteRect>();
            for (int si = 0; si < seasons.Length; si++)
            for (int ki = 0; ki < Kinds.Length; ki++)
            {
                var cv = new Canvas(SlotW, SlotH, Kinds[ki] == "pond" ? SlotH / 2f : GroundY);
                Draw(cv, Kinds[ki], seasons[si]);
                int ox = ki * sw + Pad, oy = si * sh + Pad;
                for (int y = 0; y < SlotH; y++)
                for (int x = 0; x < SlotW; x++)
                    px[(oy + y) * w + ox + x] = cv.Pixel(x, y);
                rects.Add(new SpriteRect
                {
                    name = SpriteName(Kinds[ki], seasons[si]),
                    rect = new Rect(ox, oy, SlotW, SlotH),
                    alignment = SpriteAlignment.Custom,
                    pivot = new Vector2(0.5f, Kinds[ki] == "pond" ? 0.5f : GroundY / (float)SlotH),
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

        /// <summary>Sprites of one kind in Season order.</summary>
        public static Sprite[] Load(string kind)
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(AtlasPath).OfType<Sprite>().ToDictionary(x => x.name);
            return ((Season[])Enum.GetValues(typeof(Season))).Select(s => all.TryGetValue(SpriteName(kind, s), out var sp) ? sp : null).ToArray();
        }

        // ------------------------------------------------------------------ Drawing

        private sealed class Canvas
        {
            private readonly int _w, _h;
            private readonly float _groundY;
            private readonly Color[] _p;

            public Canvas(int w, int h, float groundY)
            {
                _w = w * K;
                _h = h * K;
                _groundY = groundY;
                _p = new Color[_w * _h];
            }

            /// <summary>Paints a shape; <paramref name="shade"/> gets pixel coordinates with the ground point at (0, 0), y up.</summary>
            public void Paint(Func<float, float, Color?> shade)
            {
                for (int y = 0; y < _h; y++)
                for (int x = 0; x < _w; x++)
                {
                    var c = shade((x + 0.5f) / K - _w / (2f * K), (y + 0.5f) / K - _groundY);
                    if (c == null) continue;
                    var s = c.Value;
                    var d = _p[y * _w + x];
                    float a = s.a + d.a * (1f - s.a);
                    _p[y * _w + x] = a <= 0f ? Color.clear : new Color(
                        (s.r * s.a + d.r * d.a * (1f - s.a)) / a, (s.g * s.a + d.g * d.a * (1f - s.a)) / a, (s.b * s.a + d.b * d.a * (1f - s.a)) / a, a);
                }
            }

            public Color32 Pixel(int x, int y)
            {
                float r = 0, g = 0, b = 0, a = 0;
                for (int sy = 0; sy < K; sy++)
                for (int sx = 0; sx < K; sx++)
                {
                    var c = _p[(y * K + sy) * _w + x * K + sx];
                    r += c.r * c.a; g += c.g * c.a; b += c.b * c.a; a += c.a;
                }

                return a <= 0f ? new Color32(0, 0, 0, 0) : (Color32)new Color(r / a, g / a, b / a, a / (K * K));
            }
        }

        private static Color C(int r, int g, int b, float a = 1f) => new Color(r / 255f, g / 255f, b / 255f, a);
        private static float Sq(float v) => v * v;

        private struct Leaves
        {
            public Color Dark, Mid, Light;
        }

        private static Leaves RoundLeaves(Season s)
        {
            switch (s)
            {
                case Season.Summer: return new Leaves { Dark = C(44, 110, 36), Mid = C(74, 150, 44), Light = C(126, 194, 70) };
                case Season.Autumn: return new Leaves { Dark = C(168, 86, 30), Mid = C(220, 136, 42), Light = C(248, 194, 84) };
                default: return new Leaves { Dark = C(50, 118, 40), Mid = C(82, 160, 52), Light = C(138, 204, 84) };
            }
        }

        private static Leaves PineLeaves(Season s) => s == Season.Summer
            ? new Leaves { Dark = C(26, 86, 46), Mid = C(40, 118, 58), Light = C(84, 164, 90) }
            : new Leaves { Dark = C(28, 90, 48), Mid = C(44, 124, 62), Light = C(92, 172, 98) };

        private static readonly Color Snow = C(246, 250, 255);
        private static readonly Color SnowShade = C(206, 222, 240);

        private static void Draw(Canvas cv, string kind, Season s)
        {
            bool winter = s == Season.Winter;
            switch (kind)
            {
                case "tree_round_a":
                    RoundTree(cv, s, 34f, 9f, new[] { (0f, 58f, 30f), (-19f, 46f, 20f), (19f, 48f, 21f), (-9f, 75f, 20f), (11f, 73f, 19f) });
                    break;
                case "tree_round_b":
                    RoundTree(cv, s, 42f, 8f, new[] { (0f, 66f, 25f), (-15f, 55f, 18f), (15f, 57f, 18f), (0f, 87f, 18f) });
                    break;
                case "pine_a":
                    Pine(cv, s, 1f);
                    break;
                case "pine_b":
                    Pine(cv, s, 0.82f);
                    break;
                case "bush_a":
                    Shadow(cv, 24f, 6f);
                    Blobs(cv, s, RoundLeaves(s == Season.Autumn ? Season.Spring : s), new[] { (-12f, 15f, 14f), (11f, 14f, 15f), (0f, 25f, 15f) }, winter, autumnTint: s == Season.Autumn);
                    break;
                case "bush_b":
                    Shadow(cv, 19f, 5f);
                    Blobs(cv, s, RoundLeaves(s == Season.Autumn ? Season.Spring : s), new[] { (-8f, 13f, 12f), (9f, 14f, 13f), (0f, 22f, 11f) }, winter, autumnTint: s == Season.Autumn);
                    break;
                case "stump":
                    Shadow(cv, 14f, 4f);
                    cv.Paint((x, y) =>
                    {
                        if (Mathf.Abs(x) > 10f || y < 0f || y > 14f) return null;
                        float side = (x + 10f) / 20f;
                        return Color.Lerp(C(150, 100, 58), C(96, 62, 36), side);
                    });
                    cv.Paint((x, y) =>
                    {
                        float e = Sq(x / 10f) + Sq((y - 14f) / 4f);
                        if (e > 1f) return null;
                        if (winter) return Color.Lerp(Snow, SnowShade, e * 0.6f);
                        float ring = Mathf.Repeat(Mathf.Sqrt(e) * 3f, 1f);
                        return ring < 0.18f ? C(170, 120, 72) : C(222, 186, 128);
                    });
                    break;
                case "rock":
                    Shadow(cv, 18f, 5f);
                    Boulder(cv, -2f, 10f, 16f, 11f, winter);
                    Boulder(cv, 13f, 5f, 7f, 5f, winter);
                    break;
                case "pond":
                    Pond(cv, winter);
                    break;
            }
        }

        private static void Shadow(Canvas cv, float rx, float ry) =>
            cv.Paint((x, y) =>
            {
                float e = Sq(x / rx) + Sq(y / ry);
                return e < 1f ? C(30, 60, 24, 0.28f * (1f - e)) : (Color?)null;
            });

        private static void RoundTree(Canvas cv, Season s, float trunkH, float trunkW, (float x, float y, float r)[] blobs)
        {
            Shadow(cv, 30f, 8f);
            cv.Paint((x, y) =>
            {
                float half = trunkW * 0.5f + Mathf.Max(0f, 4f - y) * 0.9f; // a little flare at the base
                if (y < 0f || y > trunkH || Mathf.Abs(x) > half) return null;
                return Color.Lerp(C(150, 102, 60), C(98, 64, 36), (x + half) / (2f * half));
            });
            Blobs(cv, s, RoundLeaves(s == Season.Winter ? Season.Spring : s), blobs, s == Season.Winter, autumnTint: false);
        }

        /// <summary>Leafy round blobs lit from the top left, with a few lighter leaf clumps and (winter) snow caps.</summary>
        private static void Blobs(Canvas cv, Season s, Leaves leaves, (float x, float y, float r)[] blobs, bool snow, bool autumnTint)
        {
            if (autumnTint) leaves = new Leaves { Dark = C(130, 100, 40), Mid = C(176, 146, 60), Light = C(222, 194, 96) };
            foreach (var (bx, by, br) in blobs)
            {
                cv.Paint((x, y) =>
                {
                    float nx = (x - bx) / br, ny = (y - by) / br;
                    float e = nx * nx + ny * ny;
                    // A slightly bumpy outline: leaves, not a perfect circle.
                    float ang = Mathf.Atan2(ny, nx);
                    float lim = 1f + 0.06f * Mathf.Sin(ang * 7f + bx * 0.3f);
                    if (e > lim * lim) return null;
                    float light = Mathf.Clamp01(0.5f + 0.45f * ny - 0.3f * nx);
                    var c = light < 0.5f ? Color.Lerp(leaves.Dark, leaves.Mid, light * 2f) : Color.Lerp(leaves.Mid, leaves.Light, (light - 0.5f) * 2f);
                    // leaf clumps
                    float clump = Mathf.Sin(x * 0.55f + y * 0.2f) * Mathf.Sin(y * 0.6f - x * 0.15f);
                    if (clump > 0.55f) c = Color.Lerp(c, leaves.Light, 0.35f);
                    if (e > lim * lim * 0.8f) c = Color.Lerp(c, leaves.Dark, 0.45f); // rim
                    if (snow)
                    {
                        float capLine = 0.15f + 0.12f * Mathf.Sin(nx * 6f + bx);
                        if (ny > capLine)
                        {
                            float k = Mathf.Clamp01((ny - capLine) * 6f);
                            c = Color.Lerp(SnowShade, Snow, k);
                        }
                    }

                    return c;
                });
            }
        }

        private static void Pine(Canvas cv, Season s, float scale)
        {
            var leaves = PineLeaves(s);
            bool snow = s == Season.Winter;
            Shadow(cv, 26f * scale, 7f * scale);
            cv.Paint((x, y) => y >= 0f && y < 16f * scale && Mathf.Abs(x) < 4.5f * scale
                ? Color.Lerp(C(140, 94, 56), C(90, 58, 34), (x / scale + 4.5f) / 9f)
                : (Color?)null);
            // Layers from the bottom up: (base, apex, half width at the base).
            var layers = new[] { (12f, 56f, 34f), (34f, 80f, 27f), (56f, 102f, 20f), (78f, 122f, 13f) };
            foreach (var (b0, a0, hw0) in layers)
            {
                float b = b0 * scale, apex = a0 * scale, hw = hw0 * scale;
                cv.Paint((x, y) =>
                {
                    float edge = b + 3f * scale * Mathf.Sin(x * 0.4f / scale) - 2f * scale; // scalloped lower edge
                    if (y < edge || y > apex) return null;
                    float allowed = hw * (apex - y) / (apex - b);
                    if (Mathf.Abs(x) > allowed) return null;
                    float side = x / Mathf.Max(1f, allowed); // -1 left .. 1 right
                    var c = side < 0f ? Color.Lerp(leaves.Light, leaves.Mid, side + 1f) : Color.Lerp(leaves.Mid, leaves.Dark, side);
                    if (y - edge < 3f * scale) c = Color.Lerp(c, leaves.Dark, 0.4f); // shade under each layer
                    if (snow && y - edge > (apex - edge) * 0.45f && Mathf.Abs(x) < allowed * 0.92f)
                        c = Color.Lerp(SnowShade, Snow, Mathf.Clamp01((y - edge) / (apex - edge)));
                    return c;
                });
            }
        }

        private static void Boulder(Canvas cv, float cx, float cy, float rx, float ry, bool snow) =>
            cv.Paint((x, y) =>
            {
                float nx = (x - cx) / rx, ny = (y - cy) / ry;
                float e = nx * nx + ny * ny;
                if (e > 1f) return null;
                float light = Mathf.Clamp01(0.55f + 0.4f * ny - 0.3f * nx);
                var c = Color.Lerp(C(120, 120, 116), C(204, 204, 198), light);
                if (e > 0.8f) c = Color.Lerp(c, C(100, 100, 96), 0.5f);
                if (snow && ny > 0.25f + 0.1f * Mathf.Sin(nx * 5f)) c = Color.Lerp(SnowShade, Snow, Mathf.Clamp01((ny - 0.25f) * 4f));
                return c;
            });

        private static void Pond(Canvas cv, bool frozen)
        {
            const float rx = 56f, ry = 26f;
            float Edge(float ang) => 1f + 0.08f * Mathf.Sin(3f * ang + 0.6f) + 0.05f * Mathf.Sin(5f * ang + 1.7f);
            cv.Paint((x, y) =>
            {
                float nx = x / rx, ny = y / ry;
                float r = Mathf.Sqrt(nx * nx + ny * ny), lim = Edge(Mathf.Atan2(ny, nx));
                if (r > lim * 1.12f) return null;
                if (r > lim) return frozen ? C(236, 244, 252, 0.8f) : C(176, 212, 128, 0.85f); // shore
                float k = r / lim;
                if (frozen)
                {
                    var ice = Color.Lerp(C(176, 214, 240), C(226, 242, 252), k);
                    float streak = Mathf.Abs(Mathf.Sin(x * 0.12f + y * 0.5f));
                    return streak > 0.96f ? C(250, 252, 255) : ice;
                }

                var water = Color.Lerp(C(64, 140, 204), C(132, 196, 236), k * k);
                float glint = Mathf.Sin(x * 0.18f - y * 0.9f);
                return glint > 0.93f && k < 0.8f ? Color.Lerp(water, Color.white, 0.5f) : water;
            });
        }
    }
}
