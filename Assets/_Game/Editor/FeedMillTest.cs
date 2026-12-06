using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using TownBuilder.Domain;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// v0.45.25, Phase 1: a static check of the Feed Mill V1 render from Blender. It has no animation and no production logic,
    /// and it does not replace the game's Feed Mill.
    /// It does three things:
    /// * imports the render into a test folder, keeping its pixels and colours;
    /// * measures the ground footprint (the bottom outline of the model's base slab) in the picture;
    /// * builds <see cref="ScenePath"/> from copies of the town's own grid, roads, camera, input and light, with the new mill
    ///   beside the game's buildings. The town scene is opened only to copy from, and is never saved.
    /// Pixels per unit come from the footprint, not the image size. A 2×2 footprint is 2 world units wide (each cell is 1 unit
    /// wide, 0.5 tall, 128 × 64 px at 128 PPU), so PPU = footprint width in pixels / 2.
    /// The sprite's pivot is the footprint centre (as asked). The game's own buildings use the footprint's bottom corner
    /// (CLAUDE.md rule 8): see <see cref="SortingCheck"/> and the report for what that means for depth sorting.
    /// Menu: Greenly > Tests > Build Feed Mill V1 Test Scene.
    /// Command line: -executeMethod TownBuilder.EditorTools.FeedMillTest.BuildFromCommandLine.
    /// </summary>
    public static class FeedMillTest
    {
        public const string SourceRelative = "3D modal/renders/Feed_Mill_V1_preview.png";
        public const string Folder = "Assets/_Game/Art/Tests/FeedMill_V1";
        public const string SpritePath = Folder + "/Feed_Mill_V1_preview.png";
        public const string ScenePath = "Assets/_Game/Scenes/Tests/FeedMillTest.unity";
        public static readonly Vector2Int Footprint = new Vector2Int(2, 2);
        /// <summary>World width of a footprint's diamond: each grid step moves half a unit sideways.</summary>
        public static float FootprintWorldWidth => (Footprint.x + Footprint.y) * 0.5f;
        public const float GameStartZoom = 6f; // TownSceneController.startOrthographicSize

        // ---------------------------------------------------------------- measuring

        /// <summary>The ground footprint as found in the picture (pixels, y up, origin at the picture's bottom-left).</summary>
        public struct FootprintMeasure
        {
            public int Width, Height;
            public Vector2 Left, Right, Bottom;
            public float LeftSlope, RightSlope;
            /// <summary>Largest distance (px) of a silhouette point from its fitted edge line.</summary>
            public float LeftResidual, RightResidual;
            public int TopOpaqueY;

            public float DiamondWidth => Right.x - Left.x;
            /// <summary>Side corners above the bottom corner, measured.</summary>
            public float HalfHeightMeasured => (Left.y + Right.y) * 0.5f - Bottom.y;
            /// <summary>What a true 2:1 projection gives for this width.</summary>
            public float HalfHeightExpected => DiamondWidth / 4f;
            public float PixelsPerUnit => DiamondWidth / FootprintWorldWidth;
            /// <summary>Footprint centre on the ground (the requested pivot), from the bottom corner and the 2:1 rule.</summary>
            public Vector2 CentrePixels => new Vector2(Bottom.x, Bottom.y + HalfHeightExpected);
            public Vector2 CentrePivot => new Vector2(CentrePixels.x / Width, CentrePixels.y / Height);
            /// <summary>The game's building pivot (bottom corner of the footprint, rule 8).</summary>
            public Vector2 BottomCornerPivot => new Vector2(Bottom.x / Width, Bottom.y / Height);
            public float LeftAngleDegrees => Mathf.Atan(Mathf.Abs(LeftSlope)) * Mathf.Rad2Deg;
            public float RightAngleDegrees => Mathf.Atan(Mathf.Abs(RightSlope)) * Mathf.Rad2Deg;
            /// <summary>Height of the model above the footprint's bottom corner, in world units.</summary>
            public float HeightAboveBottomCornerWorld => (TopOpaqueY - Bottom.y) / PixelsPerUnit;
        }

        /// <summary>The source picture with readable pixels, straight from the file (the imported texture stays unreadable).</summary>
        public static Texture2D LoadPixels(string path)
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(path));
            return tex;
        }

        /// <summary>
        /// Finds the base's bottom outline. Each column's lowest opaque pixel traces the base's two front edges.
        /// The middle 80% of each side gets a straight line (least squares); corners and anti-aliasing stay out of the fit.
        /// The two lines meet at the front (bottom) corner. The outermost columns give the side corners.
        /// </summary>
        public static FootprintMeasure Measure(Texture2D tex, byte alphaThreshold = 128)
        {
            var px = tex.GetPixels32();
            int w = tex.width, h = tex.height;
            int minX = w, maxX = -1, topY = -1;
            var lowest = new int[w];
            for (int x = 0; x < w; x++)
            {
                lowest[x] = -1;
                for (int y = 0; y < h; y++)
                    if (px[y * w + x].a >= alphaThreshold)
                    {
                        lowest[x] = y;
                        break;
                    }

                if (lowest[x] < 0) continue;
                minX = Math.Min(minX, x);
                maxX = Math.Max(maxX, x);
                for (int y = h - 1; y >= 0; y--)
                    if (px[y * w + x].a >= alphaThreshold)
                    {
                        topY = Math.Max(topY, y + 1);
                        break;
                    }
            }

            if (maxX < 0) throw new InvalidOperationException("The picture is empty.");
            float span = maxX + 1 - minX;
            float mid = minX + span / 2f;
            var (la, lb, lr) = Fit(lowest, minX + span * 0.05f, mid - span * 0.05f);
            var (ra, rb, rr) = Fit(lowest, mid + span * 0.05f, maxX + 1 - span * 0.05f);
            float bx = (ra - la) / (lb - rb);
            var m = new FootprintMeasure
            {
                Width = w,
                Height = h,
                LeftSlope = lb,
                RightSlope = rb,
                LeftResidual = lr,
                RightResidual = rr,
                Bottom = new Vector2(bx, la + lb * bx),
                Left = new Vector2(minX, la + lb * minX),
                Right = new Vector2(maxX + 1, ra + rb * (maxX + 1)),
                TopOpaqueY = topY,
            };
            return m;
        }

        private static (float a, float b, float residual) Fit(int[] lowest, float from, float to)
        {
            double n = 0, sx = 0, sy = 0, sxx = 0, sxy = 0;
            var pts = new List<Vector2>();
            for (int x = Mathf.CeilToInt(from); x < to; x++)
            {
                if (lowest[x] < 0) continue;
                double cx = x + 0.5, cy = lowest[x]; // bottom edge of the lowest opaque pixel
                pts.Add(new Vector2((float)cx, (float)cy));
                n++;
                sx += cx;
                sy += cy;
                sxx += cx * cx;
                sxy += cx * cy;
            }

            double b = (n * sxy - sx * sy) / (n * sxx - sx * sx);
            double a = (sy - b * sx) / n;
            float res = pts.Count == 0 ? 0f : pts.Max(p => Mathf.Abs(p.y - (float)(a + b * p.x)));
            return ((float)a, (float)b, res);
        }

        // ---------------------------------------------------------------- import

        public static string FindSource()
        {
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            string path = Path.GetFullPath(Path.Combine(projectRoot, "..", SourceRelative));
            return File.Exists(path) ? path : null;
        }

        /// <summary>Copies the render unchanged and imports it the way the game's building pictures are imported.</summary>
        public static FootprintMeasure Import()
        {
            string source = FindSource();
            Directory.CreateDirectory(Folder);
            if (source != null) File.Copy(source, SpritePath, true);
            else if (!File.Exists(SpritePath)) throw new FileNotFoundException($"{SourceRelative} not found next to the project.");

            var pixels = LoadPixels(SpritePath);
            var m = Measure(pixels);
            UnityEngine.Object.DestroyImmediate(pixels);

            AssetDatabase.ImportAsset(SpritePath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(SpritePath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = m.PixelsPerUnit;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = 1024; // the picture's own size: never scaled down
            importer.textureCompression = TextureImporterCompression.Compressed;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = m.CentrePivot;
            settings.spriteMeshType = SpriteMeshType.Tight; // as the game's buildings
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.format = TextureImporterFormat.ASTC_6x6; // AssetImportGuide: ASTC 6x6
            android.maxTextureSize = 1024;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
            return m;
        }

        // ---------------------------------------------------------------- depth sorting

        /// <summary>
        /// Compares how the game would layer the new mill against neighbouring 1×1 and 2×2 buildings.
        /// It checks two pivots: the footprint centre and the footprint's bottom corner.
        /// The truth is the isometric rule for footprints side by side: B is in front of A when B ends before A starts along
        /// X or along Y. Diagonal pairs that are in front along one axis and behind along the other are skipped: their sprites
        /// hardly overlap. Objects sort by y (Custom Axis (0, 1, 0), lower is in front). An equal y is a tie: the game has no
        /// tie-break, so the order is left to chance. Ties are counted apart from wrong orders.
        /// </summary>
        public static (int cases, int centreWrong, int cornerWrong, int centreTies, int cornerTies) SortingCheck()
        {
            var ax = new Vector2(0.5f, 0.25f);
            var ay = new Vector2(-0.5f, 0.25f);
            var a = new RectInt(0, 0, Footprint.x, Footprint.y);
            float millCorner = (ax * a.x + ay * a.y).y;
            float millCentre = (ax * (a.x + a.width * 0.5f) + ay * (a.y + a.height * 0.5f)).y;
            int cases = 0, centreWrong = 0, cornerWrong = 0, centreTies = 0, cornerTies = 0;
            foreach (int size in new[] { 1, 2 })
            for (int x = -size - 1; x <= a.width + 1; x++)
            for (int y = -size - 1; y <= a.height + 1; y++)
            {
                var b = new RectInt(x, y, size, size);
                if (b.Overlaps(a)) continue;
                bool bFront = b.xMax <= a.xMin || b.yMax <= a.yMin;
                bool aFront = a.xMax <= b.xMin || a.yMax <= b.yMin;
                if (bFront == aFront) continue; // diagonal: no clear order
                cases++;
                float other = (ax * b.x + ay * b.y).y; // every existing building sorts by its bottom corner
                if (Mathf.Approximately(other, millCentre)) centreTies++;
                else if (bFront != other < millCentre) centreWrong++;
                if (Mathf.Approximately(other, millCorner)) cornerTies++;
                else if (bFront != other < millCorner) cornerWrong++;
            }

            return (cases, centreWrong, cornerWrong, centreTies, cornerTies);
        }

        // ---------------------------------------------------------------- scene

        public struct Layout
        {
            public Vector2Int NewMill, OldMill;
            public Vector2Int WalkerFront, WalkerBehind;
        }

        public static string BuildScene()
        {
            var m = Import();
            var town = EditorSceneManager.OpenScene(SceneBuilder.TownPath, OpenSceneMode.Single);
            // Gather the town's terrain, camera, input, light and event system under one object, so one copy keeps their links
            // to each other. The town scene is closed afterwards without saving.
            var bundle = new GameObject("FeedMillTestCopy");
            foreach (var name in new[] { "Grid", "CameraRig", "InputHandler", "GlobalLight2D", "EventSystem" })
            {
                var go = FindInScene(town, name);
                if (go == null) throw new InvalidOperationException($"'{name}' not found in the town scene.");
                go.transform.SetParent(bundle.transform, true);
            }

            var test = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            var copy = UnityEngine.Object.Instantiate(bundle);
            SceneManager.MoveGameObjectToScene(copy, test);
            EditorSceneManager.CloseScene(town, true); // discards the regrouping: the town scene file is untouched
            SceneManager.SetActiveScene(test);
            foreach (var child in copy.transform.Cast<Transform>().ToList()) child.SetParent(null, true);
            UnityEngine.Object.DestroyImmediate(copy);

            // Load assets after the scene changes (opening a scene unloads assets held only by C# references).
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
            var newSprite = AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath);
            var highlight = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CellHighlightPath);
            // Depth-check walkers: the first frame of each rendered walker (the townsfolk pictures were deleted in v0.45.29).
            Sprite FirstFrame(RenderedWalkerImporter.WalkerSpec spec)
            {
                var anim = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(spec.AnimationPath("front"));
                return anim != null && anim.Frames.Count > 0 ? anim.Frames[0] : null;
            }

            var person1 = FirstFrame(RenderedWalkerImporter.Catwalk);
            var person2 = FirstFrame(RenderedWalkerImporter.Texting);

            var gridGo = GameObject.Find("Grid");
            var grid = gridGo.GetComponent<IsoGrid>();
            var unityGrid = gridGo.GetComponent<Grid>();
            var blocked = new[] { "RoadTilemap", "WaterTilemap", "RailTilemap" }
                .Select(n => gridGo.transform.Find(n)?.GetComponent<Tilemap>()).Where(t => t != null).ToList();
            var ground = gridGo.transform.Find("GroundTilemap").GetComponent<Tilemap>();
            var road = gridGo.transform.Find("RoadTilemap").GetComponent<Tilemap>();
            Vector3 CellWorld(float x, float y) =>
                unityGrid.CellToWorld(Vector3Int.zero) + (Vector3)(AxisX(unityGrid) * x + AxisY(unityGrid) * y);

            // The new town's buildings, exactly where a new game puts them.
            var occupied = new HashSet<Vector2Int>();
            var buildingsRoot = new GameObject("Buildings (existing, static)").transform;
            foreach (var s in content.StarterBuildings)
            {
                if (s.building == null || s.building.Sprite == null) continue;
                AddBuilding(buildingsRoot, s.building.DisplayName, s.building.Sprite, CellWorld(s.origin.x, s.origin.y));
                var size = s.building.FootprintSize;
                for (int x = 0; x < size.X; x++)
                for (int y = 0; y < size.Y; y++)
                    occupied.Add(new Vector2Int(s.origin.x + x, s.origin.y + y));
            }

            // Free 2×2 spots on the start land, next to a road, closest to the Town Hall.
            int ps = Mathf.Max(1, content.LandPlotSize);
            var startMin = content.LandStartMin * ps;
            var startMax = (content.LandStartMax + Vector2Int.one) * ps;
            bool Free(Vector2Int c) => c.x >= startMin.x && c.y >= startMin.y && c.x < startMax.x && c.y < startMax.y &&
                                       !occupied.Contains(c) && ground.HasTile((Vector3Int)c) && blocked.All(t => !t.HasTile((Vector3Int)c));
            bool FreeBlock(Vector2Int o) => Free(o) && Free(o + Vector2Int.right) && Free(o + Vector2Int.up) && Free(o + Vector2Int.one);
            bool NearRoad(Vector2Int o)
            {
                for (int x = -1; x <= 2; x++)
                for (int y = -1; y <= 2; y++)
                    if (road.HasTile(new Vector3Int(o.x + x, o.y + y, 0)))
                        return true;
                return false;
            }

            var hall = content.StarterBuildings.FirstOrDefault(s => s.building != null && s.building.Id == "town_hall").origin;
            var spots = new List<Vector2Int>();
            for (int x = startMin.x; x < startMax.x - 1; x++)
            for (int y = startMin.y; y < startMax.y - 1; y++)
                if (FreeBlock(new Vector2Int(x, y)))
                    spots.Add(new Vector2Int(x, y));
            var newMill = spots.Where(NearRoad).OrderBy(o => (o - hall).sqrMagnitude).First();
            foreach (var c in Block(newMill)) occupied.Add(c);
            // The current Feed Mill goes on the nearest free block where neither mill hides the other and no building stands
            // in front of it, so the two can be compared side by side.
            var buildingCells = new HashSet<Vector2Int>(occupied);
            var oldMill = spots.Where(o => FreeBlock(o) && !Block(o).Any(occupied.Contains))
                .Where(o => !Hidden(o, buildingCells) && !Hidden(newMill, new HashSet<Vector2Int>(Block(o))))
                .OrderBy(o => (o - newMill).sqrMagnitude).First();
            foreach (var c in Block(oldMill)) occupied.Add(c);

            var feedMillDef = content.Buildings.First(b => b.Id == "feed_mill");
            AddBuilding(buildingsRoot, "Feed Mill (current game art)", feedMillDef.Sprite, CellWorld(oldMill.x, oldMill.y));

            // The new picture: its pivot is the footprint centre, so it stands on the centre of its 2×2 block.
            var v1 = new GameObject("Feed Mill V1 (test)").AddComponent<SpriteRenderer>();
            v1.sprite = newSprite;
            v1.sortingLayerName = SortingLayers.Objects;
            v1.spriteSortPoint = SpriteSortPoint.Pivot;
            v1.transform.position = CellWorld(newMill.x + Footprint.x * 0.5f, newMill.y + Footprint.y * 0.5f);

            // The game's own footprint highlight under both mills (toggle "Footprint check" off to hide it).
            var check = new GameObject("Footprint check").transform;
            foreach (var (o, colour) in new[] { (newMill, new Color(0.2f, 1f, 0.3f, 0.55f)), (oldMill, new Color(1f, 0.85f, 0.2f, 0.45f)) })
            foreach (var c in Block(o))
            {
                var cell = new GameObject($"Cell {c.x},{c.y}").AddComponent<SpriteRenderer>();
                cell.transform.SetParent(check, false);
                cell.sprite = highlight;
                cell.color = colour;
                cell.sortingLayerName = SortingLayers.WorldUI; // drawn over everything, to check the base against it
                cell.transform.position = CellWorld(c.x + 0.5f, c.y + 0.5f);
            }

            // Two townspeople for depth, on free cells touching the mill: one in front of a front face (overlapping its base),
            // one behind it (partly hidden by the building).
            Vector2Int FirstFree(params Vector2Int[] cells) => cells.Where(Free).DefaultIfEmpty(cells[0]).First();
            var layout = new Layout
            {
                NewMill = newMill, OldMill = oldMill,
                WalkerFront = FirstFree(new Vector2Int(newMill.x, newMill.y - 1), new Vector2Int(newMill.x - 1, newMill.y),
                    new Vector2Int(newMill.x + 1, newMill.y - 1), new Vector2Int(newMill.x - 1, newMill.y + 1)),
                WalkerBehind = FirstFree(new Vector2Int(newMill.x + 1, newMill.y + 2), new Vector2Int(newMill.x + 2, newMill.y + 1),
                    new Vector2Int(newMill.x, newMill.y + 2), new Vector2Int(newMill.x + 2, newMill.y)),
            };
            var walkers = new GameObject("Townspeople (depth check)").transform;
            foreach (var (cell, sprite, label) in new[] { (layout.WalkerFront, person1, "in front"), (layout.WalkerBehind, person2, "behind") })
            {
                var p = new GameObject($"Person ({label})").AddComponent<SpriteRenderer>();
                p.transform.SetParent(walkers, false);
                p.sprite = sprite;
                p.sortingLayerName = SortingLayers.Objects;
                p.spriteSortPoint = SpriteSortPoint.Pivot;
                p.transform.position = CellWorld(cell.x + 0.5f, cell.y + 0.5f);
                p.transform.localScale = new Vector3(0.85f, 0.85f, 1f); // the walkers' size on the roads (SceneBuilder)
            }

            var rig = GameObject.Find("CameraRig").GetComponent<IsoCameraController>();
            var setup = new GameObject("StaticTestScene").AddComponent<StaticTestScene>();
            Vector2 focus = new Vector2(newMill.x + 1f, newMill.y + 1f);
            setup.EditorConfigure(grid, rig, focus, GameStartZoom);
            var cam = rig.TargetCamera;
            Vector3 f = CellWorld(focus.x, focus.y);
            rig.transform.position = new Vector3(f.x, f.y, rig.transform.position.z);
            cam.orthographicSize = GameStartZoom;

            EditorSceneManager.SaveScene(test, ScenePath);
            return Report(m, layout);
        }

        /// <summary>
        /// True when any of <paramref name="cells"/> stands in front of the 2×2 block at <paramref name="o"/> and close enough
        /// on screen to cover it: nearer the camera (lower x + y), at most 8 diagonal steps nearer (about 2 world units, a
        /// building's height), and within 3 cells sideways (x − y) of the block's centre.
        /// </summary>
        private static bool Hidden(Vector2Int o, HashSet<Vector2Int> cells)
        {
            int depth = o.x + o.y + 2; // the block's centre
            int side = o.x - o.y;
            foreach (var c in cells)
            {
                if (Block(o).Contains(c)) continue;
                int nearer = depth - (c.x + c.y);
                if (nearer > 0 && nearer <= 8 && Mathf.Abs(c.x - c.y - side) <= 3) return true;
            }

            return false;
        }

        private static IEnumerable<Vector2Int> Block(Vector2Int o)
        {
            for (int x = 0; x < Footprint.x; x++)
            for (int y = 0; y < Footprint.y; y++)
                yield return new Vector2Int(o.x + x, o.y + y);
        }

        private static Vector2 AxisX(Grid g) => g.CellToWorld(new Vector3Int(1, 0, 0)) - g.CellToWorld(Vector3Int.zero);
        private static Vector2 AxisY(Grid g) => g.CellToWorld(new Vector3Int(0, 1, 0)) - g.CellToWorld(Vector3Int.zero);

        private static void AddBuilding(Transform parent, string name, Sprite sprite, Vector3 anchor)
        {
            // As BuildingView draws a building: Objects layer, sorted by the pivot (the footprint's bottom corner).
            var r = new GameObject(name).AddComponent<SpriteRenderer>();
            r.transform.SetParent(parent, false);
            r.sprite = sprite;
            r.sortingLayerName = SortingLayers.Objects;
            r.spriteSortPoint = SpriteSortPoint.Pivot;
            r.transform.position = anchor;
        }

        private static GameObject FindInScene(Scene scene, string name)
        {
            foreach (var root in scene.GetRootGameObjects())
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name)
                    return t.gameObject;
            return null;
        }

        // ---------------------------------------------------------------- report and screenshots

        public static string Report(FootprintMeasure m, Layout layout)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SpritePath);
            var sb = new StringBuilder();
            sb.AppendLine($"Picture {m.Width}x{m.Height}. Footprint corners (px, y up): left {m.Left}, bottom {m.Bottom}, right {m.Right}.");
            sb.AppendLine($"Edge angles {m.LeftAngleDegrees:F2} / {m.RightAngleDegrees:F2} deg (2:1 = 26.57). Straightness: worst point {m.LeftResidual:F2} / {m.RightResidual:F2} px off the line.");
            sb.AppendLine($"Diamond width {m.DiamondWidth:F1} px -> PPU {m.PixelsPerUnit:F2}. Half height measured {m.HalfHeightMeasured:F1} px, 2:1 expects {m.HalfHeightExpected:F1} px ({(m.HalfHeightMeasured / m.HalfHeightExpected - 1) * 100:F2}%).");
            sb.AppendLine($"Pivot (footprint centre) {m.CentrePixels} px = ({m.CentrePivot.x:F5}, {m.CentrePivot.y:F5}). Bottom-corner pivot would be ({m.BottomCornerPivot.x:F5}, {m.BottomCornerPivot.y:F5}).");
            sb.AppendLine($"Height above the bottom corner {m.HeightAboveBottomCornerWorld:F2} units ({m.HeightAboveBottomCornerWorld * 128:F0} px at game scale).");
            var (cases, centreWrong, cornerWrong, centreTies, cornerTies) = SortingCheck();
            sb.AppendLine($"Depth vs neighbouring buildings ({cases} clear cases): centre pivot wrong in {centreWrong} (ties {centreTies}); " +
                          $"bottom-corner pivot wrong in {cornerWrong} (ties {cornerTies}, as for every 2x2 building in the game).");
            sb.AppendLine($"Layout: new mill at {layout.NewMill}, current Feed Mill at {layout.OldMill}, people at {layout.WalkerFront} (front) and {layout.WalkerBehind} (behind).");
            if (tex != null)
                sb.AppendLine($"Texture {tex.width}x{tex.height} {tex.format}, mipmaps {tex.mipmapCount}, editor memory {Profiler.GetRuntimeMemorySizeLong(tex):N0} bytes; " +
                              $"Android ASTC 6x6 {GearArt.AstcBytes(tex.width, tex.height, 6):N0} bytes; RGBA32 {tex.width * tex.height * 4L:N0} bytes.");
            sb.AppendLine(Comparison());
            return sb.ToString();
        }

        /// <summary>Size of the new mill next to the game's 2×2 buildings: width of the visible picture and height above the footprint, in world units.</summary>
        public static string Comparison()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
            var rows = new List<string>();
            var list = content.Buildings.Where(b => b.FootprintSize.X == 2 && b.FootprintSize.Y == 2 && b.Sprite != null)
                .Select(b => (b.DisplayName, b.Sprite)).ToList();
            list.Insert(0, ("Feed Mill V1 (new)", AssetDatabase.LoadAssetAtPath<Sprite>(SpritePath)));
            foreach (var (name, sprite) in list)
            {
                string path = AssetDatabase.GetAssetPath(sprite);
                var pixels = LoadPixels(path);
                var all = pixels.GetPixels32();
                int w = pixels.width, h = pixels.height, minX = w, maxX = -1, topY = -1;
                for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (all[y * w + x].a >= 128)
                    {
                        minX = Math.Min(minX, x);
                        maxX = Math.Max(maxX, x);
                        topY = Math.Max(topY, y + 1);
                    }

                UnityEngine.Object.DestroyImmediate(pixels);
                // The sprite's ground point: the game's buildings have it at the bottom corner; the new mill at the centre, 0.5 unit higher.
                float groundY = sprite.pivot.y - (name.Contains("V1") ? 0.5f * sprite.pixelsPerUnit : 0f);
                rows.Add($"  {name,-22} width {(maxX + 1 - minX) / sprite.pixelsPerUnit:F2} u, height above front corner {(topY - groundY) / sprite.pixelsPerUnit:F2} u, PPU {sprite.pixelsPerUnit:F1}");
            }

            return "Size comparison (2x2 buildings):\n" + string.Join("\n", rows);
        }

        public static void Capture(string folder)
        {
            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var setup = UnityEngine.Object.FindAnyObjectByType<StaticTestScene>();
            var rig = UnityEngine.Object.FindAnyObjectByType<IsoCameraController>();
            var cam = rig.TargetCamera;
            var grid = UnityEngine.Object.FindAnyObjectByType<Grid>();
            Vector3 focus = grid.CellToWorld(Vector3Int.zero) + (Vector3)(AxisX(grid) * setup.FocusCell.x + AxisY(grid) * setup.FocusCell.y);
            var check = GameObject.Find("Footprint check");
            var oldMill = GameObject.Find("Feed Mill (current game art)");
            Directory.CreateDirectory(folder);

            void Shot(string file, Vector3 at, float size, bool footprint)
            {
                check.SetActive(footprint);
                cam.transform.position = new Vector3(at.x, at.y, cam.transform.position.z);
                cam.orthographicSize = size;
                var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.aspect = 1920f / 1080f;
                cam.Render(); // warm-up: the first batch-mode render can bind the wrong texture
                cam.Render();
                RenderTexture.active = rt;
                var shot = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                shot.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                shot.Apply();
                RenderTexture.active = null;
                cam.targetTexture = null;
                File.WriteAllBytes(Path.Combine(folder, file), shot.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(shot);
                rt.Release();
            }

            Vector3 between = (focus + oldMill.transform.position + new Vector3(0f, 0.5f, 0f)) * 0.5f;
            Shot("Preview_FeedMillV1_Gameplay.png", focus + new Vector3(0f, 0.6f, 0f), GameStartZoom, false);
            Shot("Preview_FeedMillV1_Compare.png", between + new Vector3(0f, 0.6f, 0f), 2.6f, false);
            Shot("Preview_FeedMillV1_Footprint.png", focus + new Vector3(0f, 0.4f, 0f), 1.6f, true);
            Shot("Preview_FeedMillV1_CloseZoom.png", focus + new Vector3(0f, 0.8f, 0f), 1.6f, false);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single); // leave the test scene unsaved
        }

        [MenuItem("Greenly/Tests/Build Feed Mill V1 Test Scene", priority = 80)]
        public static void BuildMenu()
        {
            string report = BuildScene();
            Debug.Log("[FeedMillV1]\n" + report);
            EditorUtility.DisplayDialog("Feed Mill V1", report, "OK");
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                Debug.Log("[FeedMillV1]\n" + BuildScene());
                Capture(Path.Combine(Directory.GetCurrentDirectory(), "Logs"));
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}
