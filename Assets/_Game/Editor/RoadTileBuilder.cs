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

            bool asphalt = style == Terrain.Road;
            Texture2D source = null;

            Sprite Piece(string path, int mask, int detail)
            {
                // v0.45.31: the asphalt road is drawn at double resolution; older (smaller) pictures are redrawn.
                bool stale = asphalt && File.Exists(path) && PngWidth(path) != AsphaltTileWidth;
                if (force || stale || !File.Exists(path))
                {
                    if (source == null)
                    {
                        source = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        source.LoadImage(File.ReadAllBytes(sourcePath));
                    }

                    var tex = asphalt ? RenderAsphalt(source, mask, detail) : Render(source, mask, Kerbs[style]);
                    File.WriteAllBytes(path, tex.EncodeToPNG());
                    Object.DestroyImmediate(tex);
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                    PlaceholderArtGenerator.ConfigureSpriteImporter(path, new Vector2(0.5f, 0.5f), SpriteMeshType.FullRect,
                        asphalt ? ArtConventions.PixelsPerUnit * AsphaltScale : 0f);
                }

                return AssetDatabase.LoadAssetAtPath<Sprite>(path);
            }

            var sprites = new Sprite[16];
            var details = new Sprite[asphalt ? 16 * JoinedRoadTile.DetailsPerPiece : 0];
            for (int mask = 0; mask < 16; mask++)
            {
                sprites[mask] = Piece($"{Folder}/PH_Road_{style}_{mask:00}.png", mask, 0);
                if (!asphalt || !HasDetails(mask)) continue;
                for (int d = 1; d <= JoinedRoadTile.DetailsPerPiece; d++)
                    details[mask * JoinedRoadTile.DetailsPerPiece + d - 1] = Piece(DetailPath(mask, d), mask, d);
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
            tile.EditorSetDetails(details);
            EditorUtility.SetDirty(tile);
        }

        /// <summary>
        /// v0.45.31: redraws the asphalt road and writes Logs/Preview_Roads.png, a small sample network (crossroads, T junctions,
        /// a bend, a dead end, a lone piece, straight pieces with details) with red dots on the walkers' pavement line.
        /// Batch: -executeMethod TownBuilder.EditorTools.RoadTileBuilder.PreviewFromCommandLine (Unity closed, no -nographics).
        /// </summary>
        public static void PreviewFromCommandLine()
        {
            BuildAll(new[] { Terrain.Road });
            var roads = new HashSet<Vector2Int>();
            for (int x = 0; x < 10; x++) roads.Add(new Vector2Int(x, 2));
            for (int y = 0; y < 8; y++) roads.Add(new Vector2Int(3, y));
            for (int y = 2; y <= 6; y++) roads.Add(new Vector2Int(7, y));
            roads.Add(new Vector2Int(8, 6));
            roads.Add(new Vector2Int(9, 6));
            roads.Add(new Vector2Int(5, 3));
            roads.Add(new Vector2Int(5, 4));
            roads.Add(new Vector2Int(0, 6));

            var tile = AssetDatabase.LoadAssetAtPath<JoinedRoadTile>(TilePath(Terrain.Road));
            const int cells = 10, tw = AsphaltTileWidth, th = AsphaltTileWidth / 2;
            int w = cells * 2 * (tw / 2) + tw, h = cells * 2 * (th / 2) + th;
            var canvas = new Color32[w * h];
            var grass = new Color32(112, 178, 84, 255);
            for (int i = 0; i < canvas.Length; i++) canvas[i] = grass;
            var cache = new Dictionary<Sprite, Color32[]>();
            Vector2Int Screen(float gx, float gy) => new Vector2Int(Mathf.RoundToInt((gx - gy) * tw / 2f + cells * tw / 2f),
                Mathf.RoundToInt((gx + gy) * th / 2f + th / 2f));

            foreach (var c in roads)
            {
                int mask = RoadJoins.Mask(new GridCoord(c.x, c.y), g => roads.Contains(new Vector2Int(g.X, g.Y)));
                var sprite = tile.SpriteAt(mask, new Vector3Int(c.x, c.y, 0));
                if (!cache.TryGetValue(sprite, out var pixels))
                {
                    var t = new Texture2D(2, 2);
                    t.LoadImage(File.ReadAllBytes(AssetDatabase.GetAssetPath(sprite)));
                    cache[sprite] = pixels = t.GetPixels32();
                    Object.DestroyImmediate(t);
                }

                var centre = Screen(c.x, c.y);
                for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    int cx = centre.x - tw / 2 + x, cy = centre.y - th / 2 + y;
                    if (cx < 0 || cy < 0 || cx >= w || cy >= h) continue;
                    var p = pixels[y * tw + x];
                    if (p.a == 0) continue;
                    var under = canvas[cy * w + cx];
                    canvas[cy * w + cx] = Color32.Lerp(under, new Color32(p.r, p.g, p.b, 255), p.a / 255f);
                }
            }

            // Walkers' line along the long X road (both pavements).
            for (float gx = 0f; gx <= 9f; gx += 0.1f)
            foreach (float side in new[] { 1f, -1f })
            {
                var s = Screen(gx, 2f + side * PavementWalkCells);
                for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    if (s.x + dx >= 0 && s.x + dx < w && s.y + dy >= 0 && s.y + dy < h) canvas[(s.y + dy) * w + s.x + dx] = new Color32(220, 40, 40, 255);
            }

            var outTex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            outTex.SetPixels32(canvas);
            outTex.Apply();
            Directory.CreateDirectory("Logs");
            File.WriteAllBytes("Logs/Preview_Roads.png", outTex.EncodeToPNG());
            Object.DestroyImmediate(outTex);

            // A close-up round the crossroads and the T junction next to it (pixel for pixel).
            var from = Screen(3f, 2f) - new Vector2Int(tw * 3 / 2, th * 2);
            int cw = tw * 4, ch = th * 4;
            var close = new Texture2D(cw, ch, TextureFormat.RGBA32, false);
            var crop = new Color32[cw * ch];
            for (int y = 0; y < ch; y++)
            for (int x = 0; x < cw; x++)
            {
                int sx = Mathf.Clamp(from.x + x, 0, w - 1), sy = Mathf.Clamp(from.y + y, 0, h - 1);
                crop[y * cw + x] = canvas[sy * w + sx];
            }

            close.SetPixels32(crop);
            close.Apply();
            File.WriteAllBytes("Logs/Preview_Roads_Close.png", close.EncodeToPNG());
            Object.DestroyImmediate(close);
            Debug.Log("[Roads] Wrote Logs/Preview_Roads.png");
        }

        /// <summary>The width of a PNG from its header (no import needed).</summary>
        private static int PngWidth(string path)
        {
            using (var f = File.OpenRead(path))
            {
                var b = new byte[24];
                if (f.Read(b, 0, 24) < 24) return 0;
                return (b[16] << 24) | (b[17] << 16) | (b[18] << 8) | b[19];
            }
        }

        // ------------------------------------------------------------------ Asphalt road (v0.44.6, redrawn v0.45.31)

        /// <summary>The asphalt pictures are drawn at this multiple of the flat tile (128x64 -> 256x128) for close zoom.</summary>
        public const int AsphaltScale = 2;
        public const int AsphaltTileWidth = 128 * AsphaltScale;

        /// <summary>Straight pieces have look-alikes: 1 = a manhole in one lane, 2 = drain grates in both gutters.</summary>
        public static bool HasDetails(int mask) => mask == (RoadJoins.PlusX | RoadJoins.MinusX) || mask == (RoadJoins.PlusY | RoadJoins.MinusY);

        public static string DetailPath(int mask, int detail) => $"{Folder}/PH_Road_Road_{mask:00}_{(detail == 1 ? "Manhole" : "Drains")}.png";

        // Sizes in tile units: a cell runs from -1 to 1 along each grid axis (so the road's middle is 0 and an edge is 1).
        /// <summary>Half the width of the asphalt. Cars drive at 0.4 (StreetLife.laneOffset 0.2 cells), their outer side at about 0.68 (curb edge).</summary>
        public const float RoadHalf = 0.64f;
        /// <summary>The raised curb stone between the asphalt and the pavement slabs.</summary>
        public const float CurbWidth = 0.08f;
        /// <summary>Rounded pavement corners where two streets meet (at most 1 - RoadHalf, so they stay inside the cell).</summary>
        private const float Fillet = 0.28f;
        private const float DashHalfWidth = 0.035f;

        /// <summary>
        /// Where walkers walk, in cells from the road's middle (StreetLife.sidewalkOffset): two thirds of the way across the
        /// pavement from the curb, so their feet stay clear of the curb (their bodies are drawn up over the road on the near side).
        /// </summary>
        public const float PavementWalkCells = (RoadHalf + CurbWidth + 2f) / 3f * 0.5f;

        private static readonly Color Asphalt = new Color32(72, 76, 84, 255);
        private static readonly Color Gutter = new Color32(58, 61, 68, 255);
        private static readonly Color CurbTop = new Color32(232, 230, 224, 255);
        private static readonly Color CurbFace = new Color32(150, 148, 142, 255);
        private static readonly Color CurbEdge = new Color32(108, 106, 102, 255);
        private static readonly Color Slab = new Color32(204, 200, 190, 255);
        private static readonly Color SlabJoint = new Color32(160, 154, 144, 255);
        private static readonly Color VergeEdge = new Color32(150, 144, 132, 255);
        private static readonly Color CentreLine = new Color32(244, 204, 64, 255);
        private static readonly Color Zebra = new Color32(240, 240, 236, 255);
        private static readonly Color IronRim = new Color32(52, 54, 58, 255);
        private static readonly Color Iron = new Color32(96, 98, 102, 255);
        private static readonly Color IronDark = new Color32(66, 68, 72, 255);

        /// <summary>
        /// The main road, drawn in code (our own art): dark asphalt with a dashed yellow centre line, raised light curbs and
        /// slab pavements along every side without a road, round ends on dead ends, round bends, rounded pavement corners and
        /// zebra crossings at junctions, a manhole in every crossroads and, on look-alike straight pieces, a manhole or drains.
        /// Everything is laid out in the cell's own grid units (a along X, b along Y, -1..1), so circles come out as the right
        /// isometric ellipses and the pictures join up with their neighbours. The tile shape (alpha) comes from the flat tile.
        /// </summary>
        private static Texture2D RenderAsphalt(Texture2D source, int mask, int detail)
        {
            int sw = source.width, sh = source.height, w = sw * AsphaltScale, h = sh * AsphaltScale;
            var src = source.GetPixels32();
            var px = new Color32[w * h];
            var shape = new AsphaltShape(mask);
            const int ss = 3;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                byte alpha = src[(y / AsphaltScale) * sw + x / AsphaltScale].a;
                if (alpha == 0) continue;
                Color sum = Color.clear;
                for (int sy = 0; sy < ss; sy++)
                for (int sx = 0; sx < ss; sx++)
                {
                    float dx = (x + (sx + 0.5f) / ss - w * 0.5f) / (w * 0.5f), dy = (y + (sy + 0.5f) / ss - h * 0.5f) / (h * 0.5f);
                    sum += AsphaltAt(dx + dy, dy - dx, shape, detail);
                }

                var c = sum / (ss * ss);
                px[y * w + x] = new Color(c.r, c.g, c.b, alpha / 255f);
            }

            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }

        /// <summary>The road's outline for one neighbour mask, as a distance field (negative on the asphalt).</summary>
        private readonly struct AsphaltShape
        {
            public readonly int Mask;
            public readonly int Joins;

            public AsphaltShape(int mask)
            {
                Mask = mask;
                int j = 0;
                for (int bit = 1; bit <= 8; bit <<= 1) if ((mask & bit) != 0) j++;
                Joins = j;
            }

            public bool Has(int bit) => (Mask & bit) != 0;

            /// <summary>Two joining streets at right angles.</summary>
            public bool IsBend => Joins == 2 && Has(RoadJoins.PlusX) != Has(RoadJoins.MinusX);

            /// <summary>Which way the curb stones run: 1 = along X, 2 = along Y, 0 = mixed (no joints drawn).</summary>
            public int Axis => IsBend || Joins >= 3 ? 0 : Has(RoadJoins.PlusX) || Has(RoadJoins.MinusX) ? 1 : Has(RoadJoins.PlusY) || Has(RoadJoins.MinusY) ? 2 : 0;

            /// <summary>Distance from the asphalt's edge (in tile units): below 0 on the road, above 0 on the pavement.</summary>
            public float Distance(float a, float b)
            {
                // Each joining street is a band from the middle out past the edge with a round end in the middle, so a dead
                // end gets a round cap, a lone piece is a round patch and a bend a round outer curve.
                if (IsBend)
                {
                    // A bend is a quarter ring round the corner its two streets share, so it keeps its width all the way round.
                    float u = Has(RoadJoins.PlusX) ? 1f - a : 1f + a, v = Has(RoadJoins.PlusY) ? 1f - b : 1f + b;
                    return Mathf.Abs(Mathf.Sqrt(u * u + v * v) - 1f) - RoadHalf;
                }

                float best = float.MaxValue;
                if (Has(RoadJoins.PlusX)) best = Mathf.Min(best, Arm(a, b));
                if (Has(RoadJoins.MinusX)) best = Mathf.Min(best, Arm(-a, b));
                if (Has(RoadJoins.PlusY)) best = Mathf.Min(best, Arm(b, a));
                if (Has(RoadJoins.MinusY)) best = Mathf.Min(best, Arm(-b, a));
                // v0.45.31: dead ends and lone pieces end square with rounded corners (like a cul-de-sac).
                if (Joins == 1) best = Has(RoadJoins.PlusX) ? Cap(-a, b) : Has(RoadJoins.MinusX) ? Cap(a, b) : Has(RoadJoins.PlusY) ? Cap(-b, a) : Cap(b, a);
                if (Joins == 0) best = Box(Mathf.Abs(a), Mathf.Abs(b));

                // Rounded pavement corners between two joining streets (inner curve of a bend, corners of junctions).
                Round(ref best, RoadJoins.PlusX, RoadJoins.PlusY, a, b);
                Round(ref best, RoadJoins.PlusX, RoadJoins.MinusY, a, -b);
                Round(ref best, RoadJoins.MinusX, RoadJoins.PlusY, -a, b);
                Round(ref best, RoadJoins.MinusX, RoadJoins.MinusY, -a, -b);
                return best;
            }

            private const float CapCorner = 0.3f;

            /// <summary>A rounded rectangle corner: u, v measured outward from where the straight sides end.</summary>
            private static float Rounded(float u, float v)
            {
                float mu = Mathf.Max(u, 0f), mv = Mathf.Max(v, 0f);
                return Mathf.Sqrt(mu * mu + mv * mv) + Mathf.Min(Mathf.Max(u, v), 0f) - CapCorner;
            }

            /// <summary>A dead end: the road runs out past one edge and stops RoadHalf beyond the middle (back = towards the end).</summary>
            private static float Cap(float back, float across) => Rounded(back - (RoadHalf - CapCorner), Mathf.Abs(across) - (RoadHalf - CapCorner));

            private static float Box(float u, float v) => Rounded(u - (RoadHalf - CapCorner), v - (RoadHalf - CapCorner));

            private static float Arm(float along, float across)
            {
                float t = Mathf.Max(0f, along);
                return Mathf.Sqrt((along - t) * (along - t) + across * across) - RoadHalf;
            }

            private void Round(ref float best, int bitA, int bitB, float u, float v)
            {
                if (!Has(bitA) || !Has(bitB)) return;
                const float c = RoadHalf + Fillet;
                if (u < RoadHalf || u > c || v < RoadHalf || v > c) return;
                best = Fillet - Mathf.Sqrt((u - c) * (u - c) + (v - c) * (v - c));
            }
        }

        /// <summary>A repeatable 0..1 value per lattice point (lattice wraps every cell so neighbouring tiles match).</summary>
        private static float Hash(int i, int j)
        {
            unchecked
            {
                uint h = (uint)(i * 374761393) ^ (uint)(j * 668265263);
                h = (h ^ (h >> 13)) * 1274126177u;
                return ((h ^ (h >> 16)) & 0xffff) / 65535f;
            }
        }

        private static Color AsphaltAt(float a, float b, AsphaltShape shape, int detail)
        {
            float d = shape.Distance(a, b);

            if (d >= 0f)
            {
                if (d < CurbWidth)
                {
                    // Curb stone: lit top, a little darker towards its outer edge, short stones.
                    float along = shape.Axis == 1 ? a : b;
                    bool joint = shape.Axis != 0 && Mathf.Repeat((along + 1f) * 4f, 1f) < 0.03f;
                    var top = Color.Lerp(CurbTop, CurbTop * 0.93f, d / CurbWidth);
                    top.a = 1f;
                    return joint ? Color.Lerp(top, SlabJoint, 0.6f) : top;
                }

                // Pavement slabs, half a cell long (joints line up with the cell edges, so tiles join).
                float ga = (a + 1f) * 2f, gb = (b + 1f) * 2f;
                float fa = Mathf.Repeat(ga, 1f), fb = Mathf.Repeat(gb, 1f);
                const float jw = 0.025f;
                if (fa < jw || fa > 1f - jw || fb < jw || fb > 1f - jw) return SlabJoint;
                float tint = 0.95f + 0.07f * Hash(Mathf.FloorToInt(ga) & 3, Mathf.FloorToInt(gb) & 3);
                float speck = Hash(Mathf.FloorToInt((a + 1f) * 60f) % 120, Mathf.FloorToInt((b + 1f) * 60f) % 120);
                var slab = Slab * (tint - (speck > 0.9f ? 0.05f : 0f));
                // A soft darker rim where the pavement meets the grass (sides without a road).
                float rim = 0f;
                if (!shape.Has(RoadJoins.PlusX)) rim = Mathf.Max(rim, a);
                if (!shape.Has(RoadJoins.MinusX)) rim = Mathf.Max(rim, -a);
                if (!shape.Has(RoadJoins.PlusY)) rim = Mathf.Max(rim, b);
                if (!shape.Has(RoadJoins.MinusY)) rim = Mathf.Max(rim, -b);
                if (rim > 0.97f) slab = Color.Lerp(slab, VergeEdge, 0.7f);
                slab.a = 1f;
                return slab;
            }

            // Curb face: the side of the stone facing the viewer is a wide shaded band; elsewhere just a thin dark edge.
            const float e = 0.02f;
            bool curbAbove = shape.Distance(a + e, b + e) > d; // the curb is further up the screen than this road point
            float face = curbAbove ? 0.07f : 0.02f;
            if (d > -face) return curbAbove ? CurbFace : CurbEdge;

            // Asphalt: fine speckle, darker gutter along the curb.
            float n = Hash(Mathf.FloorToInt((a + 1f) * 48f) % 96, Mathf.FloorToInt((b + 1f) * 48f) % 96);
            var road = Asphalt * (0.97f + 0.06f * n);
            if (d > -face - 0.07f) road = Color.Lerp(Gutter, road, (-d - face) / 0.07f);
            road.a = 1f;

            if (TryIron(a, b, d, shape, detail, out var iron)) return iron;

            if (shape.Joins >= 3)
            {
                // Zebra crossings across each joining street, at the mouth of the junction.
                if (ZebraAt(shape.Has(RoadJoins.PlusX), a, b) || ZebraAt(shape.Has(RoadJoins.MinusX), -a, b) ||
                    ZebraAt(shape.Has(RoadJoins.PlusY), b, a) || ZebraAt(shape.Has(RoadJoins.MinusY), -b, a))
                    return Zebra;
                return road;
            }

            return CentreLineAt(a, b, shape) ? CentreLine : road;
        }

        /// <summary>Dashes half a cell long with half-cell gaps, a dash across every cell edge so they run on from tile to tile.</summary>
        private static bool Dash(float t) => Mathf.Abs(t) < 0.25f || Mathf.Abs(t) > 0.75f;

        private static bool CentreLineAt(float a, float b, AsphaltShape s)
        {
            bool px = s.Has(RoadJoins.PlusX), mx = s.Has(RoadJoins.MinusX), py = s.Has(RoadJoins.PlusY), my = s.Has(RoadJoins.MinusY);
            if (s.IsBend)
            {
                // A bend: a quarter circle from the middle of one joining edge to the other, centred on their shared corner.
                float ca = px ? 1f : -1f, cb = py ? 1f : -1f;
                float u = (a - ca) * -ca, v = (b - cb) * -cb; // 0..1 from the corner towards the road
                float r = Mathf.Sqrt(u * u + v * v);
                if (Mathf.Abs(r - 1f) > DashHalfWidth || u < 0f || v < 0f) return false;
                float t = Mathf.Atan2(v, u) / (Mathf.PI * 0.5f) * 2f - 1f; // -1..1 along the bend
                return Dash(t);
            }

            bool Arm(bool joined, float along, float across) => joined && along >= -DashHalfWidth && Mathf.Abs(across) < DashHalfWidth && Dash(along);
            return Arm(px, a, b) || Arm(mx, -a, b) || Arm(py, b, a) || Arm(my, -b, a);
        }

        private static bool ZebraAt(bool joined, float along, float across) =>
            joined && along > 0.66f && along < 0.97f && Mathf.Abs(across) < RoadHalf - 0.1f && Mathf.Repeat(across * 5f + 0.25f, 1f) < 0.5f;

        /// <summary>Manholes and drain grates (iron), round in grid space so they look flat on the road.</summary>
        private static bool TryIron(float a, float b, float d, AsphaltShape s, int detail, out Color colour)
        {
            colour = default;
            bool alongX = s.Has(RoadJoins.PlusX);
            float along = alongX ? a : b, across = alongX ? b : a;

            bool Manhole(float ca, float cb, out Color c)
            {
                c = default;
                float r = Mathf.Sqrt((a - ca) * (a - ca) + (b - cb) * (b - cb));
                const float radius = 0.13f;
                if (r > radius) return false;
                if (r > radius - 0.025f) { c = IronRim; return true; }
                // A raised grid pattern on the lid.
                bool rib = Mathf.Repeat((a - ca) * 22f, 1f) < 0.3f || Mathf.Repeat((b - cb) * 22f, 1f) < 0.3f;
                c = rib ? Iron * 1.12f : Iron;
                c.a = 1f;
                return true;
            }

            if (s.Mask == 15) return Manhole(0f, 0f, out colour);
            if (detail == 1) return alongX ? Manhole(-0.42f, 0.34f, out colour) : Manhole(0.34f, -0.42f, out colour);
            if (detail == 2)
            {
                // A drain grate in each gutter, against the curb.
                foreach (float side in new[] { 1f, -1f })
                {
                    float x = across * side;
                    if (along > 0.18f && along < 0.46f && x > RoadHalf - 0.15f && d < -0.02f)
                    {
                        bool slot = Mathf.Repeat((along - 0.18f) * 36f, 1f) < 0.45f && x < RoadHalf - 0.04f && x > RoadHalf - 0.13f;
                        colour = slot ? IronDark * 0.7f : IronDark;
                        colour.a = 1f;
                        return true;
                    }
                }
            }

            return false;
        }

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
