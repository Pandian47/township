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
            // v0.45.62: a long road with one piece taken out of the middle (two dead ends facing each other).
            foreach (int x in new[] { 5, 6, 8, 9 }) roads.Add(new Vector2Int(x, 0));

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
        /// <summary>
        /// Half the width of the asphalt (StreetLife.asphaltHalf = this / 2 cells). v0.45.65: each vehicle's lane keeps its outer side inside it.
        /// v0.45.62: 0.62 (was 0.64; 0.70 was tried): the owner asked for a slightly narrower road and a wider raised walkway.
        /// </summary>
        public const float RoadHalf = 0.62f;
        /// <summary>The curb's inner part, kept for the walkers' line checks (walkers stay outside RoadHalf + CurbWidth).</summary>
        public const float CurbWidth = 0.08f;
        /// <summary>
        /// v0.45.62: the whole raised curb, from the asphalt to the grass (the road ends at its outer edge; there is no slab
        /// pavement any more). Walkers walk along its top, so it is wide (0.36: from 0.62 out to 0.98).
        /// </summary>
        public const float CurbOuter = 0.36f;
        /// <summary>Rounded curb corners where two streets meet (at most 1 - RoadHalf, so they stay inside the cell).</summary>
        private const float Fillet = 0.30f;
        private const float DashHalfWidth = 0.035f;

        /// <summary>
        /// Where walkers walk, in cells from the road's middle (StreetLife.sidewalkOffset, saved in the scenes).
        /// v0.45.62: 0.40, the middle of the raised walkway's top (0.80 in tile units; was 0.453).
        /// </summary>
        public const float PavementWalkCells = 0.40f;

        private static readonly Color Asphalt = new Color32(66, 69, 74, 255);
        private static readonly Color CurbTop = new Color32(192, 191, 185, 255);
        private static readonly Color CurbFace = new Color32(146, 145, 140, 255);
        private static readonly Color CurbEdge = new Color32(108, 106, 102, 255);
        private static readonly Color SlabJoint = new Color32(160, 154, 144, 255);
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
                float cover = 0f;
                for (int sy = 0; sy < ss; sy++)
                for (int sx = 0; sx < ss; sx++)
                {
                    float dx = (x + (sx + 0.5f) / ss - w * 0.5f) / (w * 0.5f), dy = (y + (sy + 0.5f) / ss - h * 0.5f) / (h * 0.5f);
                    var s = AsphaltAt(dx + dy, dy - dx, shape, detail);
                    sum += s * s.a; // v0.45.62: round ends leave samples outside the road (alpha 0)
                    cover += s.a;
                }

                if (cover <= 0f) continue;
                var c = sum / cover;
                px[y * w + x] = new Color(c.r, c.g, c.b, alpha / 255f * cover / (ss * ss));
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
                    // v0.45.62 (owner: the full quarter ring was "too much curve"): an L of the two streets, its outer corner
                    // rounded like a dead end's corners and its inner corner rounded like a junction's.
                    float pa = Has(RoadJoins.PlusX) ? a : -a, pb = Has(RoadJoins.PlusY) ? b : -b; // + towards each street
                    if (-pa > RoadHalf - CapCorner && -pb > RoadHalf - CapCorner)
                        return Rounded(-pa - (RoadHalf - CapCorner), -pb - (RoadHalf - CapCorner));
                    float lx = Mathf.Max(Mathf.Abs(b) - RoadHalf, -pa - RoadHalf), ly = Mathf.Max(Mathf.Abs(a) - RoadHalf, -pb - RoadHalf);
                    // Only the inner corner is filleted; elsewhere a plain union (a round union would eat into the outer side).
                    return pa > 0f && pb > 0f ? RoundUnion(lx, ly) : Mathf.Min(lx, ly);
                }

                // v0.45.31: dead ends and lone pieces end with a round end (v0.45.62: a half circle / a circle).
                if (Joins == 1) return Has(RoadJoins.PlusX) ? Cap(-a, b) : Has(RoadJoins.MinusX) ? Cap(a, b) : Has(RoadJoins.PlusY) ? Cap(-b, a) : Cap(b, a);
                if (Joins == 0) return Box(Mathf.Abs(a), Mathf.Abs(b));

                float dx, dy;
                if (Joins == 2)
                {
                    // A straight piece: one band.
                    return Has(RoadJoins.PlusX) ? Mathf.Abs(b) - RoadHalf : Mathf.Abs(a) - RoadHalf;
                }

                // Junctions: each joining street is a band from the middle out (square at the middle, so it doesn't bulge
                // into the opposite side of a T junction).
                // Both ways along an axis = one full band (two half bands would leave a seam at the middle).
                bool px = Has(RoadJoins.PlusX), mx = Has(RoadJoins.MinusX), py = Has(RoadJoins.PlusY), my = Has(RoadJoins.MinusY);
                dx = px && mx ? Mathf.Abs(b) - RoadHalf : px ? Half(a, b) : Half(-a, b);
                dy = py && my ? Mathf.Abs(a) - RoadHalf : py ? Half(b, a) : Half(-b, a);

                // v0.45.62: junctions: the streets merge with rounded corners (a "round union", so the curb and its faces
                // follow the curve; the v0.45.31 corner patch left a straight edge inside the road, drawn as a dark wedge).
                return RoundUnion(dx, dy);
            }

            /// <summary>Two streets merged with a rounded inner corner of radius <see cref="Fillet"/>.</summary>
            private static float RoundUnion(float dx, float dy)
            {
                const float r = Fillet;
                float ux = Mathf.Max(r - dx, 0f), uy = Mathf.Max(r - dy, 0f);
                return Mathf.Max(r, Mathf.Min(dx, dy)) - Mathf.Sqrt(ux * ux + uy * uy);
            }

            // v0.45.62: rounded corners of road ends and bends: half the road's half-width (was 0.3 of 0.64). A full half
            // circle (RoadHalf) was tried and the owner found it "too much curve".
            private const float CapCorner = RoadHalf * 0.5f;

            /// <summary>A rounded rectangle corner: u, v measured outward from where the straight sides end.</summary>
            private static float Rounded(float u, float v)
            {
                float mu = Mathf.Max(u, 0f), mv = Mathf.Max(v, 0f);
                return Mathf.Sqrt(mu * mu + mv * mv) + Mathf.Min(Mathf.Max(u, v), 0f) - CapCorner;
            }

            /// <summary>A dead end: the road runs out past one edge and stops RoadHalf beyond the middle (back = towards the end).</summary>
            private static float Cap(float back, float across) => Rounded(back - (RoadHalf - CapCorner), Mathf.Abs(across) - (RoadHalf - CapCorner));

            private static float Box(float u, float v) => Rounded(u - (RoadHalf - CapCorner), v - (RoadHalf - CapCorner));

            private static float Half(float along, float across) => Mathf.Max(Mathf.Abs(across) - RoadHalf, -along);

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

        /// <summary>
        /// Smooth value noise that repeats every cell (<paramref name="n"/> lattice steps per cell), so pieces join seamlessly.
        /// a, b in tile units (-1..1 per cell); <paramref name="seed"/> picks an independent pattern.
        /// </summary>
        private static float CellNoise(float a, float b, int n, int seed)
        {
            float u = Mathf.Repeat((a + 1f) * 0.5f, 1f) * n, v = Mathf.Repeat((b + 1f) * 0.5f, 1f) * n;
            int i = Mathf.FloorToInt(u), j = Mathf.FloorToInt(v);
            float fu = u - i, fv = v - j;
            fu = fu * fu * (3f - 2f * fu);
            fv = fv * fv * (3f - 2f * fv);
            float H(int x, int y) => Hash(((x % n) + n) % n + seed * 7919, ((y % n) + n) % n + seed * 104729);
            return Mathf.Lerp(Mathf.Lerp(H(i, j), H(i + 1, j), fu), Mathf.Lerp(H(i, j + 1), H(i + 1, j + 1), fu), fv);
        }

        /// <summary>A few octaves of <see cref="CellNoise"/>, 0..1 (about 0.5 on average).</summary>
        private static float Mottle(float a, float b, int baseN, int seed) =>
            CellNoise(a, b, baseN, seed) * 0.55f + CellNoise(a, b, baseN * 2, seed + 1) * 0.3f + CellNoise(a, b, baseN * 4, seed + 2) * 0.15f;

        /// <summary>Per-pixel grain (repeats every cell): -1..1, with rare bright stones and dark pits like real asphalt.</summary>
        private static float Grain(float a, float b, int n)
        {
            float h = Hash(Mathf.FloorToInt(Mathf.Repeat((a + 1f) * 0.5f, 1f) * n) % n + 31, Mathf.FloorToInt(Mathf.Repeat((b + 1f) * 0.5f, 1f) * n) % n + 57);
            if (h > 0.965f) return 1f;   // a light stone in the mix
            if (h < 0.03f) return -1f;   // a small pit
            return (h - 0.5f) * 0.5f;
        }

        /// <summary>The light comes from the top left of the screen, which is +Y (b) in the cell's grid units.</summary>
        private static readonly Vector2 LightDir = new Vector2(0f, 1f);
        /// <summary>Up the screen, in grid units.</summary>
        private static readonly Vector2 ScreenUp = new Vector2(0.7071f, 0.7071f);

        /// <summary>Direction in which the distance to the asphalt grows (from the road towards the pavement), unit length.</summary>
        private static Vector2 Outward(AsphaltShape shape, float a, float b, float d)
        {
            const float e = 0.01f;
            var g = new Vector2(shape.Distance(a + e, b) - d, shape.Distance(a, b + e) - d);
            return g.sqrMagnitude > 1e-10f ? g.normalized : Vector2.zero;
        }

        /// <summary>
        /// v0.45.62: one point of the asphalt road, after the owner's reference: wide asphalt edged by one thick raised curb
        /// that sits on the grass (no slab pavement), the curb running round every bend, dead end and lone piece as a ring.
        /// Returns alpha 0 past the curb (grass shows through), or a soft see-through shadow just outside it.
        /// </summary>
        private static Color AsphaltAt(float a, float b, AsphaltShape shape, int detail)
        {
            float d = shape.Distance(a, b);

            if (d >= CurbOuter)
            {
                // Past the curb: grass. On the side away from the light the raised curb throws a short shadow onto it.
                float od = d - CurbOuter;
                const float shadowWidth = 0.08f;
                if (od >= shadowWidth) return Color.clear;
                var g0 = Outward(shape, a, b, d);
                float away = Mathf.Max(0f, -Vector2.Dot(g0, LightDir)) * 0.6f + Mathf.Max(0f, -Vector2.Dot(g0, ScreenUp)) * 0.4f;
                float k = 1f - od / shadowWidth;
                return new Color(0.06f, 0.10f, 0.04f, 0.5f * away * k * k);
            }

            if (d >= 0f)
            {
                // The curb: a raised concrete band. Its road-side edge and outer edge are bevelled (lit on the side facing the
                // light, shaded on the other), its top is flat with a concrete texture, and it is laid in short stones.
                var g = Outward(shape, a, b, d);
                float up = Vector2.Dot(g, ScreenUp), lit = Vector2.Dot(-g, LightDir);
                float t = d / CurbOuter;
                const float inner = 0.12f, outer = 0.88f;

                // The outer edge facing the viewer: we see the curb's side standing up from the grass.
                // Its height on screen grows smoothly with how much the edge faces the viewer (no notch where it turns away).
                // v0.45.62: a taller side (the walkway stands clearly up from the grass, like the owner's reference).
                float faceStart = 1f - 0.28f * Mathf.Clamp01(-up / 0.7071f);
                if (t > faceStart && up < 0f)
                {
                    float side = (t - faceStart) / (1f - faceStart);
                    var face = Color.Lerp(CurbFace * 0.98f, CurbFace * 0.55f, side) * (0.95f + 0.06f * Mottle(a, b, 24, 11));
                    if (side < 0.12f) face = Color.Lerp(CurbTop * 1.08f, face, side / 0.12f); // the rounded lip catching light
                    face.a = 1f;
                    return face;
                }

                float slope = t < inner ? 1f - t / inner : t > outer ? -(t - outer) / (1f - outer) : 0f; // + rising, - falling
                float shade = 1f + 0.32f * slope * lit;
                if (t < inner) shade += 0.12f * (1f - Mathf.Abs(slope));          // a bright rim along the road-side edge
                float concrete = 0.93f + 0.09f * Mottle(a, b, 24, 11) + 0.035f * Grain(a, b, 140);
                var top = CurbTop * (shade * concrete);
                if (t < 0.05f) top = Color.Lerp(CurbEdge, top, t / 0.05f);         // crisp edge against the road
                // A shallow groove along the top, so the band reads as a stone with two worn edges.
                if (Mathf.Abs(t - 0.5f) < 0.025f) top *= 0.93f;
                float along = shape.Axis == 1 ? a : b;
                // Joints only where the curb runs straight (not round the curve of a dead end).
                bool straight = Mathf.Abs(g.x) > 0.999f || Mathf.Abs(g.y) > 0.999f;
                bool joint = shape.Axis != 0 && straight && Mathf.Repeat((along + 1f) * 4f, 1f) < 0.02f;
                if (joint) top = Color.Lerp(top, SlabJoint * 0.8f, 0.75f);
                top.a = 1f;
                return top;
            }

            // On the road. Next to a curb that is up the screen from here we see the curb's face (a band of shaded stone);
            // every curb also darkens the gutter beside it, and the one on the light side throws a shadow onto the road.
            {
                var g = Outward(shape, a, b, d);
                float up = Vector2.Dot(g, ScreenUp), towardsLight = Vector2.Dot(g, LightDir);
                float faceWidth = 0.03f + 0.13f * Mathf.Max(0f, up); // v0.45.62: a taller step up to the walkway
                float dd = -d;
                if (dd < faceWidth)
                {
                    float k = dd / faceWidth; // 0 at the top of the face, 1 at the road
                    var face = Color.Lerp(CurbFace * 1.0f, CurbFace * 0.6f, k) * (0.95f + 0.06f * Mottle(a, b, 24, 11));
                    if (up <= 0f) face = CurbEdge;
                    face.a = 1f;
                    return face;
                }

                var road = AsphaltSurface(a, b, shape);
                float gutter = dd - faceWidth;
                float occlusion = Mathf.Clamp01(1f - gutter / 0.09f);
                road *= 1f - occlusion * occlusion * (0.22f + 0.14f * Mathf.Max(0f, towardsLight));
                road.a = 1f;

                if (TryIron(a, b, d, shape, detail, out var iron)) return iron;

                float paintWear = Mottle(a, b, 12, 41);
                Color Paint(Color c)
                {
                    // Road paint: a little worn and showing the grain through.
                    float worn = Mathf.Clamp01((paintWear - 0.55f) * 1.2f) * 0.35f;
                    var col = Color.Lerp(c, road, worn) * (0.97f + 0.04f * Grain(a, b, 160));
                    col.a = 1f;
                    return col;
                }

                if (shape.Joins >= 3)
                {
                    // Zebra crossings across each joining street, at the mouth of the junction.
                    if (ZebraAt(shape.Has(RoadJoins.PlusX), a, b) || ZebraAt(shape.Has(RoadJoins.MinusX), -a, b) ||
                        ZebraAt(shape.Has(RoadJoins.PlusY), b, a) || ZebraAt(shape.Has(RoadJoins.MinusY), -b, a))
                        return Paint(Zebra);
                    return road;
                }

                return CentreLineAt(a, b, shape) ? Paint(CentreLine) : road;
            }
        }

        /// <summary>
        /// The bare asphalt: dark grey with soft patches, fine grain with light stones, slightly polished wheel tracks in
        /// each lane and a faint darker strip between the wheels. Repeats every cell, so the pieces join seamlessly.
        /// </summary>
        private static Color AsphaltSurface(float a, float b, AsphaltShape shape)
        {
            float patches = Mottle(a, b, 4, 1);          // big soft light/dark patches
            float fine = Mottle(a, b, 20, 5);            // smaller blotches
            float tone = 0.86f + 0.26f * patches + 0.1f * (fine - 0.5f) + 0.09f * Grain(a, b, 150);

            // Wheel tracks: across the road, cars keep to their lane at 0.4 from the middle; the tyres run either side.
            float across = float.MaxValue;
            if (shape.IsBend)
            {
                float u = shape.Has(RoadJoins.PlusX) ? 1f - a : 1f + a, v = shape.Has(RoadJoins.PlusY) ? 1f - b : 1f + b;
                across = Mathf.Abs(Mathf.Sqrt(u * u + v * v) - 1f);
            }
            else
            {
                if (shape.Has(RoadJoins.PlusX) || shape.Has(RoadJoins.MinusX)) across = Mathf.Min(across, Mathf.Abs(b));
                if (shape.Has(RoadJoins.PlusY) || shape.Has(RoadJoins.MinusY)) across = Mathf.Min(across, Mathf.Abs(a));
                if (shape.Joins >= 3) across = float.MaxValue; // junctions: traffic everywhere, no clear tracks
            }

            if (across < 1f)
            {
                float lane = Mathf.Abs(across - 0.4f);
                float tyre = Mathf.Exp(-Mathf.Pow((lane - 0.14f) / 0.05f, 2f));       // the tyres' polished tracks
                float drip = Mathf.Exp(-Mathf.Pow(lane / 0.04f, 2f));                // oil between the wheels
                tone += 0.05f * tyre * (0.6f + 0.8f * fine) - 0.04f * drip * fine;
            }

            var c = Asphalt * tone;
            c.a = 1f;
            return c;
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
