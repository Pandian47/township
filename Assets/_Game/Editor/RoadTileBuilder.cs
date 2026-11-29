using System.Collections.Generic;
using System.IO;
using TownBuilder.Domain;
using UnityEditor;
using UnityEngine;
using Terrain = TownBuilder.Domain.Terrain;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// Joined roads (v0.36.0). For every road style, draws 16 pictures from the style's flat tile
    /// (Art/Environment/Tiles/PH_Tile_&lt;Style&gt;.png, code-drawn or the owner's AI texture): one per combination of
    /// neighbouring roads, with a kerb along every side that has no road. Writes them to Tiles/Roads and fills a
    /// <see cref="JoinedRoadTile"/> asset per style. Run by ProjectSetup (missing pictures only) and by the art import
    /// (styles whose texture was re-imported).
    /// </summary>
    public static class RoadTileBuilder
    {
        public const string Folder = PlaceholderArtGenerator.TilesArtFolder + "/Roads";

        /// <summary>Kerb colour and the thin line between kerb and road, per style.</summary>
        private static readonly Dictionary<Terrain, (Color32 kerb, Color32 line)> Kerbs = new Dictionary<Terrain, (Color32, Color32)>
        {
            { Terrain.Road, (new Color32(226, 220, 206, 255), new Color32(118, 110, 98, 255)) },
            { Terrain.DirtPath, (new Color32(104, 162, 70, 255), new Color32(122, 92, 60, 255)) },   // grass verge
            { Terrain.BrickLane, (new Color32(208, 202, 192, 255), new Color32(110, 100, 94, 255)) },
            { Terrain.Boardwalk, (new Color32(116, 74, 40, 255), new Color32(72, 44, 22, 255)) },   // edge beam
        };

        private const float Band = 0.15f;      // kerb width, as a share of the distance from the tile centre to its edge
        private const float LineBand = 0.035f;

        public static string TilePath(Terrain t) => $"{PlaceholderArtGenerator.TileAssetsFolder}/PH_RoadTile_{t}.asset";

        /// <summary>Builds every road style; styles in <paramref name="redraw"/> are redrawn even if their pictures exist.</summary>
        public static void BuildAll(IEnumerable<Terrain> redraw = null)
        {
            PlaceholderArtGenerator.EnsureFolder(Folder);
            var force = new HashSet<Terrain>(redraw ?? new Terrain[0]);
            foreach (var style in Kerbs.Keys) Build(style, force.Contains(style));
            AssetDatabase.SaveAssets();
        }

        private static void Build(Terrain style, bool force)
        {
            var sourcePath = $"{PlaceholderArtGenerator.TilesArtFolder}/{PlaceholderArtGenerator.TileNameFor(style)}.png";
            if (!File.Exists(sourcePath))
            {
                Debug.LogWarning($"[Roads] Missing {sourcePath}; run the full setup first.");
                return;
            }

            Texture2D source = null;
            var sprites = new Sprite[16];
            for (int mask = 0; mask < 16; mask++)
            {
                var path = $"{Folder}/PH_Road_{style}_{mask:00}.png";
                if (force || !File.Exists(path))
                {
                    if (source == null)
                    {
                        source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        source.LoadImage(File.ReadAllBytes(sourcePath));
                    }

                    var tex = style == Terrain.Road ? RenderAsphalt(source, mask) : Render(source, mask, Kerbs[style]);
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                    PlaceholderArtGenerator.ConfigureSpriteImporter(path, new Vector2(0.5f, 0.5f), SpriteMeshType.FullRect);
                }

                sprites[mask] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }

            if (source != null) Object.DestroyImmediate(source);

            var tilePath = TilePath(style);
            var tile = AssetDatabase.LoadAssetAtPath<JoinedRoadTile>(tilePath);
            if (tile == null)
            {
                tile = ScriptableObject.CreateInstance<JoinedRoadTile>();
                AssetDatabase.CreateAsset(tile, tilePath);
            }

            tile.EditorSetSprites(sprites);
            EditorUtility.SetDirty(tile);
        }

        // ------------------------------------------------------------------ Asphalt road (v0.44.6)

        private static readonly Color Asphalt = new Color32(86, 90, 98, 255);
        private static readonly Color KerbTop = new Color32(216, 214, 206, 255);
        private static readonly Color KerbFace = new Color32(140, 138, 132, 255);
        private static readonly Color CentreLine = new Color32(240, 200, 70, 255);
        private static readonly Color Zebra = new Color32(238, 238, 234, 255);
        private const float AsphaltKerb = 0.24f, AsphaltFace = 0.06f, LineWidth = 0.05f;

        /// <summary>
        /// The main road, drawn in code (v0.44.6, our own art): dark asphalt with a light raised kerb (darker face towards the
        /// road) on every side without a road, a dashed yellow centre line through straight pieces, corners and dead ends (the
        /// dashes join up from tile to tile), and at junctions white zebra crossings at each joining street with kerb corners
        /// between them. The tile shape (alpha) comes from the flat road tile.
        /// </summary>
        private static Texture2D RenderAsphalt(Texture2D source, int mask)
        {
            int w = source.width, h = source.height;
            var src = source.GetPixels32();
            var px = new Color32[src.Length];
            const int ss = 3;
            int joins = 0;
            for (int b = 1; b <= 8; b <<= 1) if ((mask & b) != 0) joins++;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                if (src[i].a == 0) continue;
                Color sum = Color.clear;
                for (int sy = 0; sy < ss; sy++)
                for (int sx = 0; sx < ss; sx++)
                {
                    float dx = (x + (sx + 0.5f) / ss - w * 0.5f) / (w * 0.5f), dy = (y + (sy + 0.5f) / ss - h * 0.5f) / (h * 0.5f);
                    sum += AsphaltAt(dx, dy, mask, joins);
                }

                var c = sum / (ss * ss);
                px[i] = new Color(c.r, c.g, c.b, src[i].a / 255f);
            }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        private static Color AsphaltAt(float dx, float dy, int mask, int joins)
        {
            // Distance towards each side (1 = on that edge): +X up-right, +Y up-left, -X down-left, -Y down-right.
            float pX = dx + dy, pY = -dx + dy, mX = -dx - dy, mY = dx - dy;
            float best = float.MinValue;
            if ((mask & RoadJoins.PlusX) == 0) best = Mathf.Max(best, pX);
            if ((mask & RoadJoins.PlusY) == 0) best = Mathf.Max(best, pY);
            if ((mask & RoadJoins.MinusX) == 0) best = Mathf.Max(best, mX);
            if ((mask & RoadJoins.MinusY) == 0) best = Mathf.Max(best, mY);
            // Kerb corners where two joining streets meet (the pavement corner between them).
            void Corner(int a, int b, float cx, float cy)
            {
                if ((mask & a) != 0 && (mask & b) != 0) best = Mathf.Max(best, 1f - (Mathf.Abs(dx - cx) + Mathf.Abs(dy - cy)));
            }

            Corner(RoadJoins.PlusX, RoadJoins.PlusY, 0f, 1f);
            Corner(RoadJoins.PlusX, RoadJoins.MinusY, 1f, 0f);
            Corner(RoadJoins.MinusX, RoadJoins.PlusY, -1f, 0f);
            Corner(RoadJoins.MinusX, RoadJoins.MinusY, 0f, -1f);
            if (best > 1f - AsphaltKerb)
            {
                float speckle = 0.96f + 0.06f * Mathf.Repeat((dx * 97.3f + dy * 61.7f) * 3.1f, 1f);
                return KerbTop * speckle;
            }

            if (best > 1f - AsphaltKerb - AsphaltFace) return KerbFace;

            // Asphalt with a faint grain.
            float grain = Mathf.Sin(dx * 91.7f + dy * 53.3f) * Mathf.Sin(dx * 37.1f - dy * 71.9f);
            var road = Color.Lerp(Asphalt, Asphalt * 1.08f, Mathf.Max(0f, grain) * 0.5f);
            road.a = 1f;

            if (joins >= 3)
            {
                // Zebra crossings across each joining street, just inside the junction.
                if (Zebra3((mask & RoadJoins.PlusX) != 0, pX, dx - dy) || Zebra3((mask & RoadJoins.MinusX) != 0, mX, dx - dy) ||
                    Zebra3((mask & RoadJoins.PlusY) != 0, pY, dx + dy) || Zebra3((mask & RoadJoins.MinusY) != 0, mY, dx + dy))
                    return Zebra;
                return road;
            }

            // Dashed centre line from the middle to every joining side (two dashes per tile, continuous across tiles).
            bool Line(int bit, float along, float across) =>
                (mask & bit) != 0 && along >= -LineWidth && Mathf.Abs(across) < LineWidth * 2f && Mathf.Repeat(along + 1f, 1f) < 0.55f;
            if (Line(RoadJoins.PlusX, pX, dx - dy) || Line(RoadJoins.MinusX, mX, dx - dy) ||
                Line(RoadJoins.PlusY, pY, dx + dy) || Line(RoadJoins.MinusY, mY, dx + dy))
                return CentreLine;
            return road;
        }

        private static bool Zebra3(bool joined, float along, float across) =>
            joined && along > 0.5f && along < 0.8f && Mathf.Abs(across) < 0.62f && Mathf.Repeat((across + 1f) * 3.5f, 1f) < 0.55f;

        /// <summary>The flat tile with a kerb along each side whose bit is not set in <paramref name="mask"/>.</summary>
        private static Texture2D Render(Texture2D source, int mask, (Color32 kerb, Color32 line) colours)
        {
            int w = source.width, h = source.height;
            var src = source.GetPixels32();
            var px = new Color32[src.Length];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int i = y * w + x;
                var c = src[i];
                px[i] = c;
                if (c.a == 0) continue;
                float dx = (x + 0.5f - w * 0.5f) / (w * 0.5f), dy = (y + 0.5f - h * 0.5f) / (h * 0.5f);
                // Distance towards each side (1 = on that edge): +X up-right, +Y up-left, -X down-left, -Y down-right.
                float best = float.MinValue;
                if ((mask & RoadJoins.PlusX) == 0) best = Mathf.Max(best, dx + dy);
                if ((mask & RoadJoins.PlusY) == 0) best = Mathf.Max(best, -dx + dy);
                if ((mask & RoadJoins.MinusX) == 0) best = Mathf.Max(best, -dx - dy);
                if ((mask & RoadJoins.MinusY) == 0) best = Mathf.Max(best, dx - dy);
                if (best > 1f - Band)
                {
                    float shade = 0.94f + 0.12f * Mathf.Repeat((x * 7 + y * 13) * 0.137f, 1f);
                    var k = colours.kerb;
                    px[i] = new Color32((byte)Mathf.Min(255, k.r * shade), (byte)Mathf.Min(255, k.g * shade), (byte)Mathf.Min(255, k.b * shade), c.a);
                }
                else if (best > 1f - Band - LineBand)
                {
                    px[i] = new Color32(colours.line.r, colours.line.g, colours.line.b, c.a);
                }
            }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
