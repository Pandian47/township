using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// v0.45.21: the cliff wall round the land, drawn in code (original art): clusters of tall beige rock stacks seen in the same
    /// isometric view as the town (lit left faces, shaded right faces, flat tops with strata and cracks), in four variants, each
    /// plain and snow-capped (winter). One atlas, pivot at the front corner of each cluster's base.
    /// </summary>
    public static class CliffArt
    {
        public const string AtlasPath = "Assets/_Game/Art/Environment/PH_Cliffs.png";
        public const int Variants = 4;
        private const int SlotW = 240, SlotH = 360, Pad = 4, BaseY = 40;

        public static string SpriteName(int variant, bool snow) => $"cliff_{variant}_{(snow ? "snow" : "plain")}";

        [MenuItem("Greenly/Art/Redraw Cliffs", priority = 35)]
        public static void RedrawMenu()
        {
            Generate(force: true);
            EditorUtility.DisplayDialog("Cliffs", "Cliffs redrawn. Rebuild the scenes to use them.", "OK");
        }

        /// <summary>The plain (or snowy) pictures, by variant.</summary>
        public static Sprite[] Load(bool snow)
        {
            var all = AssetDatabase.LoadAllAssetsAtPath(AtlasPath);
            var result = new Sprite[Variants];
            foreach (var o in all)
                if (o is Sprite s)
                    for (int v = 0; v < Variants; v++)
                        if (s.name == SpriteName(v, snow)) result[v] = s;
            return result;
        }

        public static void Generate(bool force = false)
        {
            if (!force && File.Exists(AtlasPath)) return;
            int sw = SlotW + 2 * Pad, sh = SlotH + 2 * Pad;
            int w = Variants * sw, h = 2 * sh;
            var px = new Color32[w * h];
            var rects = new List<SpriteRect>();
            for (int snow = 0; snow < 2; snow++)
            for (int v = 0; v < Variants; v++)
            {
                var img = new Color[SlotW * SlotH];
                DrawCluster(img, v, snow == 1);
                int ox = v * sw + Pad, oy = snow * sh + Pad;
                for (int y = 0; y < SlotH; y++)
                for (int x = 0; x < SlotW; x++)
                    px[(oy + y) * w + ox + x] = img[y * SlotW + x];
                rects.Add(new SpriteRect
                {
                    name = SpriteName(v, snow == 1),
                    rect = new Rect(ox, oy, SlotW, SlotH),
                    alignment = SpriteAlignment.Custom,
                    pivot = new Vector2(0.5f, BaseY / (float)SlotH),
                });
            }

            PlaceholderArtGenerator.EnsureFolder(Path.GetDirectoryName(AtlasPath).Replace('\\', '/'));
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            File.WriteAllBytes(AtlasPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(AtlasPath, ImportAssetOptions.ForceUpdate);

            var importer = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = 128f;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Compressed;
#pragma warning disable 618
            importer.spritesheet = rects.ConvertAll(r => new SpriteMetaData { name = r.name, rect = r.rect, alignment = (int)r.alignment, pivot = r.pivot }).ToArray();
#pragma warning restore 618
            importer.SaveAndReimport();
        }

        // ------------------------------------------------------------------ Drawing

        private struct Stack
        {
            public float X, Back, HalfW, Height;
        }

        /// <summary>A cluster of rock stacks, back ones first (painter's order); coordinates in pixels, the cluster's front corner at (0, 0).</summary>
        private static void DrawCluster(Color[] img, int variant, bool snow)
        {
            var rng = new System.Random(311 + variant * 97);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            var stacks = new List<Stack>
            {
                new Stack { X = R(-34, -18), Back = R(26, 36), HalfW = R(34, 42), Height = R(150, 230) },
                new Stack { X = R(18, 34), Back = R(22, 32), HalfW = R(32, 40), Height = R(130, 210) },
                new Stack { X = R(-12, 12), Back = R(6, 12), HalfW = R(40, 50), Height = R(90, 170) },
            };
            if (variant % 2 == 1) stacks.Add(new Stack { X = R(-48, -30), Back = R(0, 6), HalfW = R(24, 30), Height = R(60, 100) });
            stacks.Sort((a, b) => b.Back.CompareTo(a.Back));
            int k = 0;
            foreach (var s in stacks) DrawStack(img, s, snow, variant * 13 + k++);
        }

        private static void DrawStack(Color[] img, Stack s, bool snow, int seed)
        {
            float a = s.HalfW, b = a * 0.5f, H = s.Height;
            Color light = new Color(0.86f, 0.80f, 0.64f), shade = new Color(0.66f, 0.60f, 0.46f), top = new Color(0.92f, 0.88f, 0.74f);
            Color line = new Color(0.52f, 0.46f, 0.34f);
            Color snowC = new Color(0.97f, 0.98f, 1f), snowS = new Color(0.82f, 0.87f, 0.95f);
            for (int py = 0; py < SlotH; py++)
            for (int px = 0; px < SlotW; px++)
            {
                // Local coordinates: x across from the stack's front corner, y up from it.
                float x = px - SlotW * 0.5f - s.X, y = py - BaseY - s.Back * 0.5f;
                float n = Noise(px * 0.21f + seed, py * 0.13f) * 6f; // ragged outline
                float ax = Mathf.Abs(x);
                if (ax > a + n * 0.4f) continue;
                float faceBottom = ax * 0.5f;           // the base's front edges
                float faceTop = faceBottom + H + n;     // the top's front edges
                float topFar = H + 2f * b - ax * 0.5f + n;
                Color c;
                bool onTop = y > faceTop && y <= topFar;
                if (y < faceBottom - 1f || y > topFar) continue;
                if (onTop) c = top;
                else
                {
                    c = x < 0 ? light : shade;
                    // Strata: wavy horizontal bands, and a few vertical cracks.
                    float band = Mathf.Repeat((y - ax * 0.5f) / 22f + Noise(x * 0.05f + seed, y * 0.02f) * 0.6f, 1f);
                    if (band < 0.07f) c = Color.Lerp(c, line, 0.55f);
                    float crack = Mathf.Repeat((x + Noise(y * 0.04f, seed) * 10f) / 27f, 1f);
                    if (crack < 0.04f && Noise(x * 0.1f, y * 0.03f + seed) > 0.45f) c = Color.Lerp(c, line, 0.5f);
                    // Lighter near the top, darker at the foot.
                    c = Color.Lerp(c * 0.82f, c, Mathf.Clamp01((y - faceBottom) / (H * 0.6f)));
                    c.a = 1f;
                    // An outline down the front corner.
                    if (ax < 1.2f) c = Color.Lerp(c, line, 0.5f);
                }

                if (snow)
                {
                    float depth = faceTop - y; // below the top edge
                    float drip = 8f + Noise(x * 0.15f + seed, 3.1f) * 16f;
                    if (onTop) c = Color.Lerp(snowC, snowS, Mathf.Clamp01((topFar - y) / (2f * b + 1f)) * 0.5f);
                    else if (depth < drip) c = x < 0 ? snowC : snowS;
                }

                Blend(img, px, py, c);
            }
        }

        private static void Blend(Color[] img, int x, int y, Color c)
        {
            if (x < 0 || y < 0 || x >= SlotW || y >= SlotH) return;
            img[y * SlotW + x] = new Color(c.r, c.g, c.b, 1f);
        }

        private static float Noise(float x, float y) => Mathf.PerlinNoise(x + 13.7f, y + 7.3f);
    }
}
