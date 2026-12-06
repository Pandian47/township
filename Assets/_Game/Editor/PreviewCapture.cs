using System;
using System.IO;
using System.Linq;
using TownBuilder.Domain;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Terrain = TownBuilder.Domain.Terrain;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// Renders the Town scene with a sample layout to a PNG, without entering Play mode and without saving the scene.
    /// Used to verify art conventions (pivots, isometric alignment, depth sorting) after importing new assets.
    /// Output: &lt;project&gt;/Temp/TownPreview.png (menu) or the path after -previewOut (command line).
    /// </summary>
    public static class PreviewCapture
    {
        /// <summary>Store screenshots: no DEV button, no green placement footprint.</summary>
        private static bool _storeMode;

        [MenuItem("Greenly/Debug/Capture Town Preview", priority = 40)]
        public static void CaptureMenu()
        {
            var path = Capture(Path.Combine(Directory.GetCurrentDirectory(), "Temp", "TownPreview.png"));
            EditorUtility.RevealInFinder(path);
        }

        public static void CaptureFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string output = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp", "TownPreview.png");
                Capture(output);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Command line (v0.45.10): the train standing at the station, both ways round, into &lt;-previewOut&gt;.</summary>
        public static void CaptureTrainFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp");
                Capture(Path.Combine(folder, "Preview_Town_Station.png"), HudState.Station);
                Capture(Path.Combine(folder, "Preview_Town_StationReturned.png"), HudState.StationReturned);
                // v0.45.13: the train out in the open (past the station), close on the engine and the first wagon, both ways.
                CaptureTrainJoin(Path.Combine(folder, "Train_Join_Away.png"), 1f);
                CaptureTrainJoin(Path.Combine(folder, "Train_Join_Back.png"), -1f);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static void CaptureTrainJoin(string outputPath, float facing)
        {
            var scene = EditorSceneManager.OpenScene(SceneBuilder.TownPath, OpenSceneMode.Single);
            var grid = UnityEngine.Object.FindAnyObjectByType<IsoGrid>();
            grid.Build();
            var cam = UnityEngine.Object.FindAnyObjectByType<Camera>();
            var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
            if (canvas != null) canvas.gameObject.SetActive(false);
            var mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
            mover.PreviewAt(25f, facing: facing);
            var p = mover.EnginePosition;
            // Between the engine and its neighbouring wagon: down-right of the engine leading away, up-left of it coming back.
            var along = (Vector3)(grid.AxisY * (facing > 0f ? -0.9f : 0.9f));
            cam.transform.position = new Vector3(p.x + along.x, p.y + along.y + 0.25f, -10f);
            cam.orthographicSize = 0.9f;
            Render(cam, outputPath, 1280, 720);
            EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
        }

        private static bool _newTown;
        private static Vector2? _edgeLook;

        /// <summary>Command line (v0.45.21): the cliff wall round the land, at two edges and in winter, into &lt;-previewOut&gt;.</summary>
        public static void CaptureEdgeFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp");
                _newTown = true;
                _edgeLook = new Vector2(36f, 52f); // the top-left edge, past the railway
                Capture(Path.Combine(folder, "Preview_Edge_TopLeft.png"), HudState.None);
                _edgeLook = new Vector2(-6f, 20f); // the bottom-left edge, where the road leaves
                Capture(Path.Combine(folder, "Preview_Edge_BottomLeft.png"), HudState.None);
                _edgeLook = new Vector2(62f, 30f); // far out towards the right corner, in winter: no empty sea
                Capture(Path.Combine(folder, "Preview_Edge_Winter.png"), HudState.Winter);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
            finally
            {
                _newTown = false;
                _edgeLook = null;
            }
        }

        /// <summary>Command line (v0.45.5): the town a new game starts with, into &lt;-previewOut&gt;/Preview_Town_New.png.</summary>
        public static void CaptureNewTownFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp");
                _newTown = true;
                Capture(Path.Combine(folder, "Preview_Town_New.png"), HudState.Idle);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
            finally
            {
                _newTown = false;
            }
        }

        public static string Capture(string outputPath, HudState hud = HudState.None)
        {
            var scene = EditorSceneManager.OpenScene(SceneBuilder.TownPath, OpenSceneMode.Single);
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
            var prefab = AssetDatabase.LoadAssetAtPath<BuildingView>(ProjectSetup.BuildingPrefabPath);
            var grid = UnityEngine.Object.FindAnyObjectByType<IsoGrid>();
            var cam = UnityEngine.Object.FindAnyObjectByType<Camera>();
            var highlighter = UnityEngine.Object.FindAnyObjectByType<FootprintHighlighter>();
            grid.Build();

            var layout = new (string id, int x, int y)[]
            {
                ("town_hall", 18, 18), ("cottage", 13, 19), ("cottage", 13, 22), ("barn", 20, 12),
                ("bakery", 17, 12), ("silo", 24, 19), ("cottage", 18, 22), ("feed_mill", 23, 12), ("chicken_coop", 21, 23), ("dairy_shed", 24, 22), ("sugar_mill", 27, 21), ("creamery", 27, 17), ("train_station", 10, 18), ("tree", 15, 17), ("tree", 15, 19), ("flower_bed", 17, 21), ("bench", 21, 21), ("fountain", 13, 13), ("rail_mountain", ProjectSetup.MountainOrigin.x, ProjectSetup.MountainOrigin.y),
                ("field", 21, 17), ("field", 22, 17), ("field", 23, 17), ("field", 24, 17),
                ("apple_tree", 25, 17), ("cherry_tree", 26, 17), ("apple_tree", 25, 18), ("cherry_tree", 26, 18), ("juice_press", 17, 24),
                ("field", 21, 18), ("field", 22, 18), ("field", 23, 18), ("field", 24, 18),
            };

            // v0.45.5: the new-town preview shows only what a new game starts with.
            if (_newTown) layout = content.StarterBuildings.Where(st => st.building != null)
                .Select(st => (st.building.Id, st.origin.x, st.origin.y)).ToArray();

            if (hud == HudState.Autumn) layout = layout.Append(("pumpkin_pile", 17, 15)).Append(("tree", 19, 15)).ToArray();
            if (hud == HudState.Winter) layout = layout.Append(("snowman", 17, 15)).Append(("tree", 19, 15)).ToArray();

            // Crop stage per field (index into growth sprites; -1 = empty) to check crop art and depth sorting.
            var cropStages = new (string crop, float progress)[]
            {
                ("wheat", 0f), ("wheat", 0.4f), ("wheat", 0.8f), ("wheat", 1f),
                ("corn", 0f), ("corn", 0.4f), ("corn", 0.8f), ("corn", 1f),
            };
            int fieldIndex = 0;

            var town = new Town(grid.Bounds, grid.BlockedCells);
            foreach (var (id, x, y) in layout)
            {
                var def = content.Buildings.First(b => b.Id == id);
                var result = town.TryAdd(Guid.NewGuid().ToString("N"), id, new GridCoord(x, y), def.FootprintSize, out _);
                if (result != PlacementResult.Valid) Debug.LogWarning($"[Preview] {id} at ({x},{y}): {result}");
                var view = UnityEngine.Object.Instantiate(prefab);
                view.Setup(id, def);
                view.SetAnchor(grid.FootprintAnchorWorld(new GridCoord(x, y)));

                if (def.IsFarmPlot && fieldIndex < cropStages.Length && content.TryGetCrop(cropStages[fieldIndex].crop, out var crop))
                {
                    // Same setup as FarmingController.GetCropRenderer.
                    var cropGo = new GameObject("Crop");
                    cropGo.transform.SetParent(view.transform, false);
                    cropGo.transform.localPosition = new Vector3(0f, -FarmingController.CropSortOffset, 0f);
                    var sr = cropGo.AddComponent<SpriteRenderer>();
                    sr.sortingLayerName = SortingLayers.Objects;
                    sr.spriteSortPoint = SpriteSortPoint.Pivot;
                    sr.sprite = crop.SpriteForProgress(cropStages[fieldIndex].progress);
                    var sway = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.SwayMaterialPath);
                    if (sway != null) sr.sharedMaterial = sway;
                    fieldIndex++;
                }
            }

            // v0.43.2: ground details on the empty grass (none under the sample buildings).
            var details = UnityEngine.Object.FindAnyObjectByType<GroundDetails>();
            if (details != null)
            {
                details.Build();
                details.Refresh(c => town.TryGetAt(c, out _));
            }

            // Show a placement preview (bakery) on free grass.
            var bakery = content.Buildings.First(b => b.Id == "bakery");
            var previewOrigin = new GridCoord(10, 24);
            if ((!_storeMode || hud == HudState.Placing) && hud != HudState.Landscape && hud != HudState.MillLife && !_newTown)
                highlighter.ShowEdit(previewOrigin, bakery.FootprintSize, true, new Color(0.04f, 0.2f, 0f, 0.5f), new Color(1f, 0.3f, 0.3f, 0.6f));
            if (hud == HudState.Placing)
            {
                var ghost = UnityEngine.Object.Instantiate(prefab);
                ghost.Setup("preview", bakery);
                ghost.SetAnchor(grid.FootprintAnchorWorld(previewOrigin));
                ghost.SetTint(new Color(1f, 1f, 1f, 0.85f));
            }

            // Land: start area + plots under the sample buildings are owned; the rest is darkened with "for sale" signs.
            if (hud != HudState.None)
            {
                var land = new LandPlots(grid.Bounds, content.LandPlotSize, new PlotCoord(content.LandStartMin.x, content.LandStartMin.y),
                    new PlotCoord(content.LandStartMax.x, content.LandStartMax.y));
                land.SetReserved(content.LandReservedAreas());
                var occupied = town.Buildings.SelectMany(b => Enumerable.Range(0, b.Size.X * b.Size.Y)
                    .Select(i => new GridCoord(b.Origin.X + i % b.Size.X, b.Origin.Y + i / b.Size.X)));
                land.InitializeDefault(occupied);
                var landController = UnityEngine.Object.FindAnyObjectByType<LandController>();
                if (hud == HudState.Clearing)
                {
                    // v0.43.8: two plots being cleared (one easy, one hard), part-way through.
                    long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    var rules = content.LandClearing.ToRules();
                    var forSale = land.PlotsForSale().Take(2).ToList();
                    for (int i = 0; i < forSale.Count; i++)
                    {
                        var difficulty = i == 0 ? PlotDifficulty.Easy : PlotDifficulty.Hard;
                        long duration = rules.DurationMs(i == 0 ? 4 : 14, difficulty);
                        land.BuyWithClearing(forSale[i], new LandClearing(forSale[i], difficulty, 4, duration, now - duration * (i == 0 ? 3 : 1) / 5));
                    }

                    _previewClearingNow = now;
                }

                landController.PreviewPaint(land);
                UnityEngine.Object.FindAnyObjectByType<LockedForest>()?.Build(land, town, null);
                landController.PreviewPlotGrid(hud == HudState.Placing);
            }

            var center = grid.FootprintCenterWorld(new GridCoord(17, 18), new GridCoord(3, 3));
            cam.transform.position = new Vector3(center.x, center.y, -10f);
            cam.orthographicSize = 6.5f;

            // Working factories: a smoke plume (puffs at different ages) from every chimney (not in the animation frames,
            // where a frozen plume would look odd).
            if (hud != HudState.None && hud != HudState.MillLife)
            {
                var smoke = UnityEngine.Object.FindAnyObjectByType<ChimneySmoke>();
                foreach (var v in UnityEngine.Object.FindObjectsByType<BuildingView>().Where(v => v.Definition != null && v.Definition.HasChimney))
                    for (int p = 0; p < 4; p++) smoke.Emit(v, 0.12f + p * 0.55f);
            }

            if (hud == HudState.Clearing)
            {
                CaptureClearing(cam, outputPath);
                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
                return outputPath;
            }

            if (hud == HudState.Dog)
            {
                CaptureDogFrames(cam, outputPath);
                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
                return outputPath;
            }

            if (hud == HudState.MillLife)
            {
                CaptureMillFrames(cam, outputPath);
                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
                return outputPath;
            }

            if (hud != HudState.None) PrepareTownHud(cam, content, bakery, hud);
            if (hud == HudState.Landscape)
            {
                // v0.36.0: checker tiles around the fountain, a brick lane joining a dirt path, a meadow, and a stone road
                // being drawn (green route + flag) with the Roads & paths bar open.
                var map = new LandscapeMap();
                for (int x = 12; x <= 15; x++)
                for (int y = 12; y <= 15; y++)
                    if (x < 13 || x > 14 || y < 13 || y > 14) map.Set(new GridCoord(x, y), Terrain.CheckerTiles);
                for (int y = 12; y <= 16; y++) map.Set(new GridCoord(16, y), Terrain.BrickLane);
                for (int x = 12; x <= 15; x++) map.Set(new GridCoord(x, 16), Terrain.DirtPath);
                for (int x = 12; x <= 14; x++)
                for (int y = 17; y <= 18; y++)
                    map.Set(new GridCoord(x, y), Terrain.Meadow);
                var landscape = UnityEngine.Object.FindAnyObjectByType<LandscapeController>();
                landscape.ApplySaved(map);
                landscape.ShowRoutePreview(RoadRoute.Path(new GridCoord(21, 14), new GridCoord(24, 16), true), true);
                var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
                var bar = Find(canvas, "LandscapePanel");
                bar.transform.Find("Root").gameObject.SetActive(true);
                Find(canvas, "BottomNavigation").SetActive(false);
                Find(canvas, "TasksPanel").SetActive(false);
                bar.GetComponent<LandscapePanel>().Render(LandscapeTool.Roads, Terrain.Road, false, true, true, true);
            }

            if (hud == HudState.Tap)
            {
                // v0.42.0: a Cottage just after it was tapped: the white glow around it and the dust at its base (no HUD).
                bool reduceTap = MotionPreferences.ReduceMotion;
                MotionPreferences.ReduceMotion = false;
                var outline = UnityEngine.Object.FindAnyObjectByType<SelectionOutline>();
                var glow = new GameObject("TapGlow").AddComponent<TapGlow>();
                glow.Initialize(outline != null ? outline.SilhouetteMaterial : null);
                var dust = new GameObject("DustPuffs").AddComponent<DustPuffs>();
                var cottage = UnityEngine.Object.FindObjectsByType<BuildingView>().First(v => v.Definition != null && v.Definition.Id == "cottage");
                glow.Play(cottage);
                dust.Play(cottage);
                glow.Step(0.09f);
                dust.Step(0.22f);
                MotionPreferences.ReduceMotion = reduceTap;
            }

            if (hud == HudState.Lift || hud == HudState.Hold)
            {
                // v0.42.0: the Feed Mill picked up (shadow, corner arrows, Edit mode) / being held (yellow arrow above it).
                bool reduce = MotionPreferences.ReduceMotion;
                MotionPreferences.ReduceMotion = true; // instant lift, no stretch
                var mill = UnityEngine.Object.FindObjectsByType<BuildingView>().First(v => v.Definition != null && v.Definition.Id == "feed_mill");
                var millOrigin = new GridCoord(23, 12);
                highlighter.Hide();
                if (hud == HudState.Lift)
                {
                    mill.SetLifted(true);
                    highlighter.ShowEdit(millOrigin, mill.Definition.FootprintSize, true, new Color(0.04f, 0.2f, 0f, 0.5f), new Color(1f, 0.3f, 0.3f, 0.6f), mill);
                    var hudCanvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
                    Find(hudCanvas, "PlacementActionBar").SetActive(true);
                    Find(hudCanvas, "EditModePill").SetActive(true);
                    Find(hudCanvas, "BottomNavigation").SetActive(false);
                }
                else
                {
                    new GameObject("HoldCue").AddComponent<LiftCue>().Show(mill, 1f);
                }

                MotionPreferences.ReduceMotion = reduce;
            }

            if (hud == HudState.Station || hud == HudState.StationArriving || hud == HudState.StationReturned)
            {
                // The Train Station on its own with its 2 x 3 footprint cells under it (red), the camera close: shows how a new picture
                // lines up with the grid and the railway.
                var station = UnityEngine.Object.FindObjectsByType<BuildingView>().First(v => v.Definition != null && v.Definition.Id == "train_station");
                var mountain = UnityEngine.Object.FindObjectsByType<BuildingView>().First(v => v.Definition != null && v.Definition.Id == "rail_mountain");
                foreach (var v in UnityEngine.Object.FindObjectsByType<BuildingView>())
                    if (v != station && !(hud == HudState.StationArriving && v == mountain)) v.gameObject.SetActive(false);
                var stationCanvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
                if (stationCanvas != null) stationCanvas.gameObject.SetActive(false);
                var stationDef = station.Definition;
                highlighter.Show(new GridCoord(10, 18), stationDef.FootprintSize, new Color(1f, 0.15f, 0.15f, 0.4f));
                var sb = station.SpriteRenderer.bounds;
                cam.transform.position = new Vector3(sb.center.x, sb.center.y - 0.2f, -10f);
                cam.orthographicSize = 2.6f;

                // The train beside it: standing (wagon looks: loaded, loaded, items ready, missing, missing) or arriving (blue wagons).
                var mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
                if (mover != null)
                {
                    if (hud == HudState.StationArriving)
                    {
                        // Half out of the mountain: front end 60% of the way along its length past the portal.
                        mover.PreviewAt(mover.PortalY - mover.PreviewTrainLength * 0.4f, arriving: true);
                        var m = mountain.SpriteRenderer.bounds;
                        cam.orthographicSize = 6.2f;
                        cam.transform.position = new Vector3((m.center.x + sb.center.x) * 0.5f, (m.center.y + sb.center.y) * 0.5f, -10f);
                    }
                    else
                    {
                        mover.PreviewAt(mover.StopY, facing: hud == HudState.StationReturned ? -1f : 1f);
                        cam.orthographicSize = 4.6f;
                        cam.transform.position += new Vector3(-1.2f, 0.4f, 0f);
                    }
                }
            }

            if (hud == HudState.Autumn || hud == HudState.Winter)
            {
                UnityEngine.Object.FindAnyObjectByType<SeasonController>()?.Apply(hud == HudState.Autumn ? Season.Autumn : Season.Winter, cam);
                details?.Refresh(c => town.TryGetAt(c, out _)); // no flowers out of season
                UnityEngine.Object.FindAnyObjectByType<LockedForest>()?.PreviewSeason(hud == HudState.Autumn ? Season.Autumn : Season.Winter);
            }
            // v0.45.21: the cliff wall round the land (placed at runtime; built here for the preview).
            var cliffs = UnityEngine.Object.FindAnyObjectByType<LandCliffs>();
            if (cliffs != null)
            {
                cliffs.Build();
                cliffs.SetSeason(hud == HudState.Winter ? Season.Winter : hud == HudState.Autumn ? Season.Autumn : Season.Spring, force: true);
            }

            if (_edgeLook.HasValue)
            {
                var canvasEdge = UnityEngine.Object.FindAnyObjectByType<Canvas>();
                if (canvasEdge != null) canvasEdge.gameObject.SetActive(false);
                Vector2 look = (Vector2)grid.FootprintAnchorWorld(new GridCoord(0, 0)) + grid.AxisX * _edgeLook.Value.x + grid.AxisY * _edgeLook.Value.y;
                cam.orthographicSize = 4.5f;
                // The same limit the game puts on panning: the view stays inside the land's box on screen.
                var gb = grid.Bounds;
                Vector2 o = grid.FootprintAnchorWorld(new GridCoord(gb.MinX, gb.MinY));
                Vector2 ex = grid.AxisX * gb.Width, ey = grid.AxisY * gb.Height;
                float loX = o.x + Mathf.Min(0f, ex.x + ey.x, ex.x, ey.x), hiX = o.x + Mathf.Max(0f, ex.x + ey.x, ex.x, ey.x);
                float loY = o.y + Mathf.Min(0f, ex.y + ey.y, ex.y, ey.y), hiY = o.y + Mathf.Max(0f, ex.y + ey.y, ex.y, ey.y);
                float hw = cam.orthographicSize * cam.aspect, hh = cam.orthographicSize;
                look.x = Mathf.Clamp(look.x, loX + hw, hiX - hw);
                look.y = Mathf.Clamp(look.y, loY + hh, hiY - hh);
                cam.transform.position = new Vector3(look.x, look.y, -10f);
            }

            Render(cam, outputPath);

            // Discard the temporary objects: reopen the scene from disk.
            EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
            return outputPath;
        }

        private static long _previewClearingNow;

        /// <summary>Command line (v0.43.8): two land-clearing sites with their countdown bars (still + 2 s of frames) into &lt;-previewOut&gt;.</summary>
        public static void CaptureClearingFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp");
                Capture(Path.Combine(folder, "Clearing"), HudState.Clearing);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static void CaptureClearing(Camera cam, string folder)
        {
            var landController = UnityEngine.Object.FindAnyObjectByType<LandController>();
            var land = landController.Land;
            var forest = UnityEngine.Object.FindAnyObjectByType<LockedForest>();
            forest?.Refresh();
            var sites = UnityEngine.Object.FindAnyObjectByType<LandClearingSites>();
            var timers = UnityEngine.Object.FindAnyObjectByType<ClearingTimerLayer>();
            var hudCanvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
            if (hudCanvas != null) AttachCanvas(hudCanvas, cam);
            sites.PreviewShow(land, 0f);
            var first = land.Clearings.First();
            var centre = sites.PlotTop(first.Plot) - new Vector3(0f, 0.75f, 0f);
            cam.transform.position = new Vector3(centre.x, centre.y + 0.3f, -10f);
            cam.orthographicSize = 2.4f;
            Directory.CreateDirectory(folder);
            for (int k = 0; k < 48; k++)
            {
                sites.PreviewShow(land, k / 24f);
                timers.Refresh(0f);
                if (k % 2 == 0) Render(cam, Path.Combine(folder, $"frame_{k / 2:000}.png"), 960, 540);
            }

            sites.PreviewShow(land, 1f);
            timers.Refresh(0f);
            Render(cam, Path.Combine(folder, "..", "Clearing_Still.png"));

            // v0.45.2: the same site once its time is up: the "!" bubble waits for a tap.
            long now = landController.NowUnixMs;
            var ready = land.Clearings.Select(c => c.Plot.Equals(first.Plot)
                ? new LandClearing(c.Plot, c.Difficulty, c.LevelAtPurchase, c.DurationMs, now - c.DurationMs - 1_000) : c).ToList();
            land.RestoreClearings(ready);
            sites.PreviewShow(land, 1f);
            for (int k = 0; k < 3; k++) timers.Refresh(0.1f);
            Render(cam, Path.Combine(folder, "..", "Clearing_Ready.png"));
        }

        public enum HudState { None, Idle, Shop, Placing, Field, Barn, Factory, Orders, Construction, Effects, Train, Land, ShopDecorations, Daily, Goals, ShopFarm, ShopCards, Event, Truck, Home, Collections, Autumn, Winter, Landscape, Settings, Credits, Tasks, MillLife, Quit, Rotate, Lift, Hold, Tap, Station, StationArriving, StationReturned, BarnSell, Dog, Clearing }

        /// <summary>
        /// Command line (v0.43.0): the street dog's animation at 24 fps, close up, into &lt;-previewOut&gt;/Dog (frame_000.png ...),
        /// plus Dog_Wide.png showing it next to the street and buildings. Stitch the frames with ffmpeg to check smoothness.
        /// </summary>
        public static void CaptureDogFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp");
                Capture(Path.Combine(folder, "Dog"), HudState.Dog);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Command line (v0.44.7): the walking family, followed by the camera for 4 s at 12 fps, into &lt;-previewOut&gt;/Family.</summary>
        public static void CaptureFamilyFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp");
                var scene = EditorSceneManager.OpenScene(SceneBuilder.TownPath, OpenSceneMode.Single);
                var grid = UnityEngine.Object.FindAnyObjectByType<IsoGrid>();
                grid.Build();
                var cam = UnityEngine.Object.FindAnyObjectByType<Camera>();
                var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
                if (canvas != null) canvas.gameObject.SetActive(false);
                var street = UnityEngine.Object.FindAnyObjectByType<StreetLife>();
                street.PreviewPopulate(4, 2, 7);
                var dir = Path.Combine(folder, "Family");
                Directory.CreateDirectory(dir);
                cam.orthographicSize = 1.2f;
                for (int k = 0; k < 48; k++)
                {
                    var p = street.FamilyPosition() ?? Vector3.zero;
                    cam.transform.position = new Vector3(p.x, p.y + 0.4f, -10f);
                    Render(cam, Path.Combine(dir, $"frame_{k:000}.png"), 960, 540);
                    street.Step(1f / 12f);
                }

                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Command line (v0.45.26): the rendered walker (catwalk boy) next to the family, into &lt;-previewOut&gt;/Walker:
        /// Close (camera fixed where he starts, 24 fps: feet against the road), Follow (camera on him, 12 fps, 20 s, includes
        /// corners and any dead-end turn) and Together.png (the family and him side by side, for size).
        /// </summary>
        public static void CaptureWalkerFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp");
                var scene = EditorSceneManager.OpenScene(SceneBuilder.TownPath, OpenSceneMode.Single);
                var grid = UnityEngine.Object.FindAnyObjectByType<IsoGrid>();
                grid.Build();
                var cam = UnityEngine.Object.FindAnyObjectByType<Camera>();
                var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
                if (canvas != null) canvas.gameObject.SetActive(false);
                var street = UnityEngine.Object.FindAnyObjectByType<StreetLife>();
                street.PreviewPopulate(0, 2, 11);
                if (street.Walkers == 0) throw new InvalidOperationException("No rendered walker: import the rendered walkers and rebuild the scenes.");
                // v0.45.28: -walkerId texting films the texting boy (default: the first walker, the catwalk boy).
                int wi = Array.IndexOf(args, "-walkerId");
                string walkerId = wi >= 0 && wi + 1 < args.Length ? args[wi + 1] : street.WalkerStates().First().id;
                Func<(string id, Sprite sprite, bool flipX, Vector3 feet, bool turning, int turns, float speed, TownBuilder.Domain.StrollState state, int stops)> me =
                    () => street.WalkerStates().First(x => x.id == walkerId);
                var dir = Path.Combine(folder, wi >= 0 ? "Walker_" + walkerId : "Walker");
                Directory.CreateDirectory(Path.Combine(dir, "Close"));
                Directory.CreateDirectory(Path.Combine(dir, "Follow"));

                // Together: put the camera between the family and the walker if they are near, else two shots.
                var w = me().feet;
                var f = street.FamilyPosition() ?? w;
                cam.orthographicSize = 0.6f;
                cam.transform.position = new Vector3(w.x, w.y + 0.25f, -10f);
                Render(cam, Path.Combine(dir, "Walker_Close.png"), 960, 540);
                cam.transform.position = new Vector3(f.x, f.y + 0.25f, -10f);
                Render(cam, Path.Combine(dir, "Family_Close.png"), 960, 540);

                cam.orthographicSize = 0.5f;
                var home = me().feet;
                for (int k = 0; k < 36; k++)
                {
                    cam.transform.position = new Vector3(home.x, home.y + 0.2f, -10f);
                    Render(cam, Path.Combine(dir, "Close", $"frame_{k:000}.png"), 960, 540);
                    street.Step(1f / 24f);
                }

                cam.orthographicSize = 1.2f;
                int turns = me().turns;
                for (int k = 0; k < 240; k++)
                {
                    var p = me().feet;
                    cam.transform.position = new Vector3(p.x, p.y + 0.4f, -10f);
                    if (k % 2 == 0) Render(cam, Path.Combine(dir, "Follow", $"frame_{k / 2:000}.png"), 960, 540);
                    street.Step(1f / 12f);
                }

                var s = me();
                Debug.Log($"[Preview] Walker {s.id}: speed {s.speed:0.###} cells/s, turns {s.turns - turns} in 20 s, stops {s.stops}");

                // v0.45.27: a stop: walk up to it, then a fixed camera through stop, idle and start, back into the walk (12 fps).
                var stopDir = Path.Combine(dir, "Stop");
                Directory.CreateDirectory(stopDir);
                int stops = s.stops;
                for (int k = 0; k < 12 * 60 && me().stops == stops; k++) street.Step(1f / 12f);
                var at = me();
                if (at.stops > stops)
                {
                    cam.orthographicSize = 0.5f;
                    cam.transform.position = new Vector3(at.feet.x, at.feet.y + 0.2f, -10f);
                    int frame = 0;
                    var log = new System.Text.StringBuilder();
                    for (int k = 0; k < 12 * 12; k++)
                    {
                        var st = me();
                        log.Append($"{frame}:{st.state} ");
                        Render(cam, Path.Combine(stopDir, $"frame_{frame++:000}.png"), 960, 540);
                        if (st.state == TownBuilder.Domain.StrollState.Walking && k > 12) break;
                        street.Step(1f / 12f);
                    }

                    for (int k = 0; k < 12; k++)
                    {
                        Render(cam, Path.Combine(stopDir, $"frame_{frame++:000}.png"), 960, 540);
                        street.Step(1f / 12f);
                    }

                    Debug.Log("[Preview] Stop states " + log);
                }
                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static void CaptureDogFrames(Camera cam, string folder)
        {
            // v0.43.1: the dog runs along the street. Close: a fixed camera where it starts (paws against the cobbles: no sliding),
            // 24 fps from standing up into the run. Wide: the whole trip, slowing down, sitting, turning and running back (every 3rd frame).
            var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
            if (canvas != null) canvas.gameObject.SetActive(false);
            var dog = UnityEngine.Object.FindAnyObjectByType<StreetDog>();
            if (dog == null) throw new InvalidOperationException("No dog in the Town scene: import the character sheets and rebuild the scenes.");
            if (!dog.Build()) throw new InvalidOperationException("The dog found no street (or the animation has no measured stride).");
            Directory.CreateDirectory(folder);
            const float dt = 1f / 24f;
            Debug.Log($"[Preview] Dog: run speed {dog.RunSpeed:0.###} u/s, stride {dog.StridePerFrame:0.####} u/frame, street {Vector3.Distance(dog.StreetStart, dog.StreetEnd):0.##} u");

            // Wide shot of where it stands, then the close run start.
            var home = dog.transform.position;
            cam.transform.position = new Vector3(home.x, home.y + 0.9f, -10f);
            cam.orthographicSize = 2.2f;
            Render(cam, Path.Combine(folder, "..", "Dog_Wide.png"));

            var close = Path.Combine(folder, "Close");
            Directory.CreateDirectory(close);
            cam.orthographicSize = 0.55f;
            int frame = 0;
            while (dog.Runner.State == TownBuilder.Domain.RunnerState.Sitting) dog.Step(dt); // skip the sit
            for (int k = 0; k < 60; k++)
            {
                cam.transform.position = new Vector3(home.x - 0.55f, home.y - 0.1f, -10f);
                Render(cam, Path.Combine(close, $"frame_{frame++:000}.png"), 960, 540);
                dog.Step(dt);
            }

            var wide = Path.Combine(folder, "Trip");
            Directory.CreateDirectory(wide);
            var a = dog.StreetStart; var b = dog.StreetEnd;
            var mid = (a + b) * 0.5f;
            cam.transform.position = new Vector3(mid.x, mid.y + 0.3f, -10f);
            cam.orthographicSize = Mathf.Abs(b.x - a.x) * 0.5f / cam.aspect * 1.15f + 0.4f;
            frame = 0;
            int turns = dog.Runner.Turns;
            for (int k = 0; k < 24 * 40 && dog.Runner.Turns < turns + 2; k++)
            {
                if (k % 3 == 0) Render(cam, Path.Combine(wide, $"frame_{frame++:000}.png"), 960, 540);
                dog.Step(dt);
            }
        }

        /// <summary>
        /// Command line (v0.37.0): animation frames of the Feed Mill, idle then working, into &lt;-previewOut&gt;/MillLife
        /// (frame_000.png ...). Stitch them into a GIF with ffmpeg to check the working animation.
        /// </summary>
        public static void CaptureMillLifeFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp");
                int b = Array.IndexOf(args, "-buildings");
                var ids = b >= 0 && b + 1 < args.Length ? args[b + 1].Split(',') : new[] { "feed_mill" };
                foreach (var id in ids)
                {
                    _lifeBuilding = id;
                    Capture(Path.Combine(folder, id == "feed_mill" ? "MillLife" : $"Life_{id}"), HudState.MillLife);
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static string _lifeBuilding = "feed_mill";

        private static void CaptureMillFrames(Camera cam, string folder)
        {
            var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
            if (canvas != null) canvas.gameObject.SetActive(false);
            var mill = UnityEngine.Object.FindObjectsByType<BuildingView>().First(v => v.Definition != null && v.Definition.Id == _lifeBuilding);
            var life = UnityEngine.Object.FindAnyObjectByType<FactoryLife>();
            var b = mill.SpriteRenderer.bounds;
            // Show the mill on its own: hide buildings standing in front of it (the sample barn hides the door side).
            foreach (var other in UnityEngine.Object.FindObjectsByType<BuildingView>())
                if (other != mill && other.SpriteRenderer.bounds.Intersects(b) && other.transform.position.y < mill.transform.position.y)
                    other.gameObject.SetActive(false);
            cam.transform.position = new Vector3(b.center.x, b.center.y - 0.05f, -10f);
            cam.orthographicSize = 1.15f;
            Directory.CreateDirectory(folder);
            const float dt = 1f / 15f;
            int frame = 0;
            life.SetState(mill, FactoryLife.State.Idle);
            for (int k = 0; k < 45; k++) { life.Step(dt); Render(cam, Path.Combine(folder, $"frame_{frame++:000}.png")); }
            life.SetState(mill, FactoryLife.State.Working);
            for (int k = 0; k < 90; k++) { life.Step(dt); Render(cam, Path.Combine(folder, $"frame_{frame++:000}.png")); }
        }


        /// <summary>
        /// Command line (v0.35.0): Google Play phone screenshots, 1920x1080, without the DEV button, into the folder after
        /// -storeOut (default Documentation/Store).
        /// </summary>
        public static void CaptureStoreFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-storeOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Documentation", "Store");
                _storeMode = true;
                Capture(Path.Combine(folder, "Store_01_Town.png"), HudState.Idle);
                Capture(Path.Combine(folder, "Store_02_Build.png"), HudState.ShopCards);
                Capture(Path.Combine(folder, "Store_03_Factory.png"), HudState.Factory);
                Capture(Path.Combine(folder, "Store_04_Train.png"), HudState.Train);
                Capture(Path.Combine(folder, "Store_05_Winter.png"), HudState.Winter);
                Capture(Path.Combine(folder, "Store_06_Goals.png"), HudState.Goals);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
            finally
            {
                _storeMode = false;
            }
        }

        /// <summary>Command line: renders the Town (idle, shop, placing) with UI into the folder after -previewOut.</summary>
        public static void CaptureUiFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp");
                Capture(Path.Combine(folder, "Preview_Town_Idle.png"), HudState.Idle);
                Capture(Path.Combine(folder, "Preview_Town_Shop.png"), HudState.Shop);
                Capture(Path.Combine(folder, "Preview_Town_Decorations.png"), HudState.ShopDecorations);
                Capture(Path.Combine(folder, "Preview_Town_ShopFarm.png"), HudState.ShopFarm);
                Capture(Path.Combine(folder, "Preview_Town_ShopCards.png"), HudState.ShopCards);
                Capture(Path.Combine(folder, "Preview_Town_Event.png"), HudState.Event);
                Capture(Path.Combine(folder, "Preview_Town_Truck.png"), HudState.Truck);
                Capture(Path.Combine(folder, "Preview_Town_Home.png"), HudState.Home);
                Capture(Path.Combine(folder, "Preview_Town_Collections.png"), HudState.Collections);
                Capture(Path.Combine(folder, "Preview_Town_Autumn.png"), HudState.Autumn);
                Capture(Path.Combine(folder, "Preview_Town_Winter.png"), HudState.Winter);
                Capture(Path.Combine(folder, "Preview_Town_Landscape.png"), HudState.Landscape);
                Capture(Path.Combine(folder, "Preview_Town_Placing.png"), HudState.Placing);
                Capture(Path.Combine(folder, "Preview_Town_Field.png"), HudState.Field);
                Capture(Path.Combine(folder, "Preview_Town_Barn.png"), HudState.Barn);
                Capture(Path.Combine(folder, "Preview_Town_BarnSell.png"), HudState.BarnSell);
                Capture(Path.Combine(folder, "Preview_Town_Factory.png"), HudState.Factory);
                Capture(Path.Combine(folder, "Preview_Town_Orders.png"), HudState.Orders);
                Capture(Path.Combine(folder, "Preview_Town_Construction.png"), HudState.Construction);
                Capture(Path.Combine(folder, "Preview_Town_Effects.png"), HudState.Effects);
                Capture(Path.Combine(folder, "Preview_Town_Train.png"), HudState.Train);
                Capture(Path.Combine(folder, "Preview_Town_Land.png"), HudState.Land);
                Capture(Path.Combine(folder, "Preview_Town_Daily.png"), HudState.Daily);
                Capture(Path.Combine(folder, "Preview_Town_Goals.png"), HudState.Goals);
                Capture(Path.Combine(folder, "Preview_Town_Settings.png"), HudState.Settings);
                Capture(Path.Combine(folder, "Preview_Town_Credits.png"), HudState.Credits);
                Capture(Path.Combine(folder, "Preview_Town_Tasks.png"), HudState.Tasks);
                Capture(Path.Combine(folder, "Preview_Town_Quit.png"), HudState.Quit);
                Capture(Path.Combine(folder, "Preview_Town_Rotate.png"), HudState.Rotate);
                Capture(Path.Combine(folder, "Preview_Town_Lift.png"), HudState.Lift);
                Capture(Path.Combine(folder, "Preview_Town_Hold.png"), HudState.Hold);
                Capture(Path.Combine(folder, "Preview_Town_Tap.png"), HudState.Tap);
                Capture(Path.Combine(folder, "Preview_Town_Station.png"), HudState.Station);
                Capture(Path.Combine(folder, "Preview_Town_StationArriving.png"), HudState.StationArriving);
                Capture(Path.Combine(folder, "Preview_Town_StationReturned.png"), HudState.StationReturned);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Command line (v0.45.0): the Boot loading screen at 16:9, a wide 20:9 phone and a 4:3 tablet, into &lt;-previewOut&gt;.</summary>
        public static void CaptureLoadingFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-previewOut");
                string folder = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Directory.GetCurrentDirectory(), "Temp");
                var scene = EditorSceneManager.OpenScene(SceneBuilder.BootPath, OpenSceneMode.Single);
                var cam = UnityEngine.Object.FindAnyObjectByType<Camera>();
                var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
                AttachCanvas(canvas, cam);
                var fill = (RectTransform)Find(canvas, "Fill").transform;
                fill.anchorMax = new Vector2(0.62f, 1f);
                Find(canvas, "Loading").GetComponentInChildren<TMPro.TMP_Text>().text = "LOADING..<alpha=#00>.";
                foreach (var (name, w, h) in new[] { ("16x9", 1920, 1080), ("20x9", 2400, 1080), ("4x3", 1440, 1080) })
                {
                    var rt = new RenderTexture(w, h, 24);
                    cam.targetTexture = rt;
                    cam.aspect = (float)w / h;
                    Canvas.ForceUpdateCanvases();
                    var fitter = canvas.GetComponentInChildren<UnityEngine.UI.AspectRatioFitter>();
                    if (fitter != null) { fitter.enabled = false; fitter.enabled = true; }
                    Canvas.ForceUpdateCanvases();
                    cam.targetTexture = null;
                    rt.Release();
                    Render(cam, Path.Combine(folder, $"Preview_Loading_{name}.png"), w, h);
                }

                EditorSceneManager.OpenScene(scene.path, OpenSceneMode.Single);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        private static void PrepareTownHud(Camera cam, GameContent content, BuildingDefinition placing, HudState state)
        {
            var canvas = UnityEngine.Object.FindAnyObjectByType<Canvas>();
            AttachCanvas(canvas, cam);

            var wallet = new Wallet(1350, 20);
            var progress = new PlayerProgress(1, 6, content.CreateLevelCurve());
            var barn = new Inventory(50); barn.TryAdd("wheat", 12); barn.TryAdd("corn", 6);
            UnityEngine.Object.FindAnyObjectByType<TopBarView>().Bind(wallet, progress, barn);
            // v0.44.0: population of the sample town (its Town Hall and three Cottages).
            var sampleTown = new Town(new GridRect(0, 0, 36, 36));
            sampleTown.TryAdd("hall", "town_hall", new GridCoord(18, 18), new GridCoord(3, 3), out _);
            for (int i = 0; i < 3; i++) sampleTown.TryAdd($"home{i}", "cottage", new GridCoord(2 + 3 * i, 2), new GridCoord(2, 2), out _);
            UnityEngine.Object.FindAnyObjectByType<TopBarView>().BindPopulation(new PopulationService(sampleTown, content));

            var taskRows = canvas.GetComponentsInChildren<TaskRowView>(true);
            taskRows[0].Show("Harvest 6 Wheat", 4, 6, "+20 coins  +3 XP", false);
            taskRows[1].Show("Build a Bakery", 1, 1, "+40 coins  +5 XP", true);
            taskRows[2].Show("Make 2 Bread", 0, 2, "+30 coins  +4 XP", false);
            // Tasks button with "1 ready" badge; the list itself only in the Tasks preview (closed by default since v0.35.2).
            var tasksPanel = Find(canvas, "TasksPanel").transform;
            tasksPanel.Find("TasksButton/Badge").gameObject.SetActive(true);
            tasksPanel.Find("TasksButton/Badge/Text").GetComponent<TMPro.TMP_Text>().text = "1";
            tasksPanel.Find("Root").gameObject.SetActive(state == HudState.Tasks);

            Find(canvas, "PlacementActionBar").SetActive(state == HudState.Placing);
            Find(canvas, "SelectionActionBar").SetActive(false);
            Find(canvas, "BottomNavigation").SetActive(state == HudState.Idle || state == HudState.Settings || state == HudState.Tasks || state == HudState.Quit);
            if (_storeMode) Find(canvas, "DevPanel").SetActive(false);
            if (state == HudState.Quit) Find(canvas, "QuitDialog").transform.Find("Root").gameObject.SetActive(true);
            if (state == HudState.Rotate)
            {
                // v0.40.0: the Feed Mill turned (mirrored), selected, with Move / Rotate / Remove in the bar.
                var mill = UnityEngine.Object.FindObjectsByType<BuildingView>().First(v => v.Definition != null && v.Definition.Id == "feed_mill");
                mill.SetFacing(true);
                var bar = Find(canvas, "SelectionActionBar");
                bar.SetActive(true);
                bar.transform.Find("Name").GetComponent<TMPro.TMP_Text>().text = "Feed Mill";
            }

            if (state == HudState.Settings || state == HudState.Credits)
            {
                var root = Find(canvas, "SettingsPanel").transform.Find("Root").gameObject;
                root.SetActive(true);
                root.transform.Find("Window/Body/Version").GetComponent<TMPro.TMP_Text>().text = $"Version {PlayerSettings.bundleVersion}";
                root.transform.Find("Window/Body/Links/PrivacyOptionsButton").gameObject.SetActive(false); // only in GDPR regions
                var credits = root.transform.Find("CreditsRoot").gameObject;
                credits.SetActive(state == HudState.Credits);
                var source = AssetDatabase.LoadAssetAtPath<TextAsset>(SceneBuilder.CreditsTextPath);
                credits.transform.Find("CreditsWindow/Viewport/Content").GetComponent<TMPro.TMP_Text>().text =
                    source.text.Replace("{version}", PlayerSettings.bundleVersion);
            }
            if (state == HudState.Idle) { var m = UnityEngine.Object.FindAnyObjectByType<TrainMover>(); m?.PreviewAt(m.StopY); } // train standing at the platform
            if (state == HudState.Idle) UnityEngine.Object.FindAnyObjectByType<StreetLife>()?.PreviewPopulate(8, 6);

            if (state == HudState.Placing)
            {
                Find(canvas, "PlacementActionBar").transform.Find("Info").GetComponent<TMPro.TMP_Text>().text =
                    $"{placing.DisplayName}  -  {placing.CoinCost:N0} coins\nDrag or tap to position";
            }

            if (state == HudState.Construction)
            {
                var selection = Find(canvas, "SelectionActionBar");
                selection.SetActive(true);
                selection.transform.Find("Name").GetComponent<TMPro.TMP_Text>().text = "Bakery";
                var root = Find(canvas, "ConstructionPanel").transform.Find("Root").gameObject;
                root.SetActive(true);
                root.transform.Find("Title/Text").GetComponent<TMPro.TMP_Text>().text = "Bakery: under construction";
                root.transform.Find("Status/Text").GetComponent<TMPro.TMP_Text>().text = "Ready in 1m 12s";
                root.transform.Find("Buttons/AdButton/Label").GetComponent<TMPro.TMP_Text>().text = "Finish now\n(watch ad)";
                root.transform.Find("Buttons/GemsButton/Label").GetComponent<TMPro.TMP_Text>().text = "Finish now\n2 gems"; // same format as ConstructionPanel

                // Hammer badge above the bakery, like ConstructionController does.
                var icon = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.ConstructionIconPath);
                var bakeryView = UnityEngine.Object.FindObjectsByType<BuildingView>().First(v => v.Definition != null && v.Definition.Id == "bakery");
                var go = new GameObject("ConstructionIcon");
                go.transform.SetParent(bakeryView.transform, false);
                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = icon;
                sr.sortingLayerName = SortingLayers.WorldUI;
                float top = bakeryView.SpriteRenderer.bounds.max.y - bakeryView.transform.position.y;
                go.transform.localPosition = new Vector3(bakeryView.SpriteRenderer.bounds.center.x - bakeryView.transform.position.x, top + 0.3f, 0f);
                go.transform.localScale = Vector3.one * 0.5f;
            }

            if (state == HudState.Goals)
            {
                // Some progress: one tier ready, one finished, the rest on the way.
                var panel = UnityEngine.Object.FindAnyObjectByType<AchievementsPanel>(FindObjectsInactive.Include);
                var book = new AchievementBook(content.Achievements.Select(a => a.ToSpec()));
                book.Restore(new[]
                {
                    new System.Collections.Generic.KeyValuePair<AchievementKind, long>(AchievementKind.HarvestCrops, 342),
                    new System.Collections.Generic.KeyValuePair<AchievementKind, long>(AchievementKind.MakeProducts, 120),
                    new System.Collections.Generic.KeyValuePair<AchievementKind, long>(AchievementKind.DeliverOrders, 23),
                    new System.Collections.Generic.KeyValuePair<AchievementKind, long>(AchievementKind.LoadCrates, 4),
                    new System.Collections.Generic.KeyValuePair<AchievementKind, long>(AchievementKind.OwnBuildings, 9),
                    new System.Collections.Generic.KeyValuePair<AchievementKind, long>(AchievementKind.BuyLand, 1),
                    new System.Collections.Generic.KeyValuePair<AchievementKind, long>(AchievementKind.ReachLevel, 16),
                }, new[]
                {
                    new System.Collections.Generic.KeyValuePair<string, int>("harvest_crops", 1),
                    new System.Collections.Generic.KeyValuePair<string, int>("make_products", 1),
                    new System.Collections.Generic.KeyValuePair<string, int>("deliver_orders", 1),
                    new System.Collections.Generic.KeyValuePair<string, int>("own_buildings", 1),
                    new System.Collections.Generic.KeyValuePair<string, int>("reach_level", 3),
                });
                Find(canvas, "AchievementsPanel").transform.Find("Root").gameObject.SetActive(true);
                panel.Render(book, content);
            }

            if (state == HudState.Daily)
            {
                // Day 3 waiting: days 1-2 claimed.
                var dialog = Find(canvas, "DailyRewardDialog").GetComponent<DailyRewardDialog>();
                dialog.transform.Find("Root").gameObject.SetActive(true);
                dialog.Render(content.DailyRewards, 2, true);
            }

            if (state == HudState.Land)
            {
                // v0.44.4: the Expansion Conditions window for a level-20 plot (our table): coins, axe, shovel met; saw and people not.
                var panel = Find(canvas, "LandPanel").GetComponent<LandPanel>();
                var root = panel.transform.Find("Root").gameObject;
                root.SetActive(true);
                var r = content.LandExpansion.ToTable().For(20);
                Sprite Icon(string id) => content.TryGetItem(id, out var item) ? item.Icon : null;
                var template = root.GetComponentsInChildren<ExpansionCardView>(true).First();
                var rowT = template.transform.parent;
                var shown = new (string key, Sprite icon, long have, long need, bool ok, bool buy)[]
                {
                    ("coins", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath), 9250, r.Coins, true, false),
                    ("axe", Icon("axe"), 3, r.Axes, true, false),
                    ("shovel", Icon("shovel"), 1, r.Shovels, true, false),
                    ("saw", Icon("saw"), 0, r.Saws, false, true),
                    ("population", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.PeopleIconPath), 190, r.Population, false, false),
                };
                foreach (var c in shown)
                {
                    var card = UnityEngine.Object.Instantiate(template, rowT);
                    card.gameObject.SetActive(true);
                    card.Show(c.key, c.icon, c.have, c.need, c.ok, c.buy ? "BUY  4" : null, c.buy ? () => { } : (System.Action)null);
                }

                var frameRt = (RectTransform)root.transform.Find("Frame");
                frameRt.sizeDelta = new Vector2(2f * 70f + 5 * 210f + 4 * 24f, frameRt.sizeDelta.y);
                frameRt.Find("Info/Text").GetComponent<TMPro.TMP_Text>().text = "Not enough people yet: build more houses to grow your town.";
                frameRt.Find("Info/Text").GetComponent<TMPro.TMP_Text>().color = new Color(0.78f, 0.24f, 0.16f);
                frameRt.Find("ExpandButton").GetComponent<UnityEngine.UI.Button>().interactable = false;
            }

            if (state == HudState.Train)
            {
                // The train standing at the platform, the station panel with sample crates (two loaded).
                var mover = UnityEngine.Object.FindAnyObjectByType<TrainMover>();
                if (mover != null) mover.PreviewAt(mover.StopY);
                var selection = Find(canvas, "SelectionActionBar");
                selection.SetActive(true);
                selection.transform.Find("Name").GetComponent<TMPro.TMP_Text>().text = "Train Station";
                var root = Find(canvas, "TrainPanel").transform.Find("Root").gameObject;
                root.SetActive(true);
                root.transform.Find("Status/Text").GetComponent<TMPro.TMP_Text>().text = "Loaded 2/6";
                root.transform.Find("CallButton").gameObject.SetActive(false);
                root.transform.Find("SendButton/Label").GetComponent<TMPro.TMP_Text>().text = "Send train" + System.Environment.NewLine + "(no bonus)";
                var samples = new (string id, int amount, int have, long coins, long xp, bool loaded)[]
                {
                    ("wheat", 5, 12, 14, 2, true), ("bread", 2, 2, 34, 6, true), ("corn", 4, 1, 23, 4, false),
                    ("egg", 2, 0, 73, 13, false), ("chicken_feed", 3, 3, 68, 12, false), ("sugar", 2, 0, 112, 20, false),
                };
                var views = root.GetComponentsInChildren<TrainCrateView>(true);
                for (int i = 0; i < views.Length; i++)
                {
                    var sample = samples[i];
                    content.TryGetItem(sample.id, out var item);
                    string bonus = i == 2 ? "+1 Planks" : i == 5 ? "+1 Bricks" : null;
                    views[i].Show(item != null ? item.Icon : null, content.ItemName(sample.id), sample.amount, sample.have,
                        sample.coins, sample.xp, sample.loaded, null, bonus);
                }
            }

            if (state == HudState.Effects)
            {
                // Selected cottage with its outline, plus reward labels as they appear right after a harvest / collect.
                var views = UnityEngine.Object.FindObjectsByType<BuildingView>();
                var cottage = views.First(v => v.Definition != null && v.Definition.Id == "cottage");
                var selection = Find(canvas, "SelectionActionBar");
                selection.SetActive(true);
                selection.transform.Find("Name").GetComponent<TMPro.TMP_Text>().text = cottage.Definition.DisplayName;

                var layer = UnityEngine.Object.FindAnyObjectByType<FloatingTextLayer>(FindObjectsInactive.Include);
                var xpColor = new Color(0.6f, 0.88f, 1f);
                content.TryGetCrop("wheat", out var wheat);
                content.TryGetItem("bread", out var bread);
                var field = views.Where(v => v.Definition != null && v.Definition.IsFarmPlot).OrderByDescending(v => v.transform.position.x).First();
                var bakeryView = views.First(v => v.Definition != null && v.Definition.Id == "bakery");
                layer.Spawn(TopOf(field), new[] { new FloatingLine("+2 Wheat", Color.white, wheat.Icon), new FloatingLine("+1 XP", xpColor) });
                layer.Spawn(TopOf(bakeryView), new[] { new FloatingLine("+1 Bread", Color.white, bread.Icon), new FloatingLine("+3 XP", xpColor) });
                layer.Advance(0.35f); // past the pop-in
            }

            if (state == HudState.Orders)
            {
                var root = Find(canvas, "OrdersPanel").transform.Find("Root").gameObject;
                root.SetActive(true);
                barn.TryAdd("bread", 1);
                var cards = root.GetComponentsInChildren<OrderCardView>(true);
                var samples = new[]
                {
                    new Order(new[] { new OrderLine("bread", 2), new OrderLine("wheat", 4) }, 55, 7),
                    new Order(new[] { new OrderLine("wheat", 3) }, 15, 2),
                    new Order(new[] { new OrderLine("bread", 1) }, 24, 3, availableAtUnixMs: 45_000),
                };
                for (int i = 0; i < cards.Length; i++)
                    cards[i].Show(samples[i], 0, i == 1, content, barn);
            }

            if (state == HudState.Factory)
            {
                var selection = Find(canvas, "SelectionActionBar");
                selection.SetActive(true);
                selection.transform.Find("Name").GetComponent<TMPro.TMP_Text>().text = "Bakery";
                var root = Find(canvas, "FactoryPanel").transform.Find("Root").gameObject;
                root.SetActive(true);
                content.TryGetBuilding("bakery", out var bakeryDef);
                var template = root.GetComponentsInChildren<RecipeButtonView>(true).First();
                foreach (var recipe in bakeryDef.Recipes)
                {
                    var b = UnityEngine.Object.Instantiate(template, template.transform.parent);
                    b.gameObject.SetActive(true);
                    b.Bind(recipe, null);
                    b.Refresh(true, recipe.Id == "bake_bread", false);
                }

                var slots = root.GetComponentsInChildren<QueueSlotView>(true);
                var icon0 = bakeryDef.Recipes[0].Output.Icon;
                slots[0].ShowReady(icon0);
                slots[1].ShowActive(icon0, 0.4f, "1m 48s");
                slots[2].ShowWaiting(bakeryDef.Recipes[1].Output.Icon);
                for (int s = 3; s < slots.Length; s++) slots[s].gameObject.SetActive(false);
                var inner = root.transform.Find("Window/Inner");
                inner.Find("Slots/AddSlotButton/PricePill/Label/Text").GetComponent<TMPro.TMP_Text>().text = "250";
                inner.Find("QueueTitle/Text").GetComponent<TMPro.TMP_Text>().text = "Queue 3/3";
                inner.Find("CollectTray/CollectButton/Label").GetComponent<TMPro.TMP_Text>().text = "Collect (1)";
                var trayIcon = inner.Find("CollectTray/Icon").GetComponent<UnityEngine.UI.Image>();
                trayIcon.sprite = icon0;
                trayIcon.preserveAspect = true;
                inner.Find("Actions/FinishNowButton").gameObject.SetActive(false); // ads are off (v0.40.1)
                inner.Find("Actions/GemsButton/Label").GetComponent<TMPro.TMP_Text>().text = "Finish now" + System.Environment.NewLine + "2 gems";
            }

            if (state == HudState.Barn || state == HudState.BarnSell)
            {
                // A well-stocked barn (more than fits on the screen, so the scrolling grid shows), with the Barn panel wired to it.
                var big = new Inventory(900);
                int amount = 130;
                foreach (var item in content.Crops.Cast<ItemDefinition>().Concat(content.Products).Concat(content.Materials).Where(i => i != null && i.CanBeSold).Take(30))
                {
                    big.TryAdd(item.Id, amount);
                    amount = Math.Max(3, amount * 3 / 4);
                }

                var storage = new StorageService(new Town(new GridRect(0, 0, 36, 36)), big, wallet, new StorageUpgrades(Math.Max(0, content.StorageExpansionMaxLevel - 1), content.StorageExpansionCapacity,
                    content.StorageExpansionBaseCost, content.StorageExpansionMaxLevel), content, id => true);
                var barnPanel = Find(canvas, "BarnPanel").GetComponent<BarnPanel>();
                barnPanel.Initialize(storage, content);
                barnPanel.Open();
                if (state == HudState.BarnSell) barnPanel.OpenDetail(big.Items.OrderByDescending(p => p.Value).First().Key);
            }

            if (state == HudState.Field)
            {
                // v0.42.0: an empty field shows the dark crop bar, with the info card above the pressed icon (no HUD wiring in previews,
                // so the bar is created here the same way FieldPanel does it).
                var fieldContainer = (RectTransform)Find(canvas, "FieldPanel").transform;
                var bar = CropBar.Create(fieldContainer, TMPro.TMP_Settings.defaultFontAsset,
                    AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath),
                    AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.UiArtFolder + "/PH_Icon_Barn.png"),
                    AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.LockIconPath));
                bar.Bind(content.Crops.Where(c => !c.GrowsOnTree), null, null, null, null);
                bar.SetShown(true);
                Canvas.ForceUpdateCanvases();
                bar.ShowCard(bar.Buttons.First(btn => btn.Crop.Id == "corn"));
            }

            if (state == HudState.Collections && content.Collections.Count > 0)
            {
                // Meadow set complete (ready), Workshop 3/5 with a spare, Market 1/5.
                var book = new CollectionBook(content.Collections.Select(c => c.ToSpec()));
                foreach (var item in content.Collections[0].Items) book.Add(item.id);
                book.Add(content.Collections[0].Items[0].id);
                if (content.Collections.Count > 1) for (int i = 0; i < 3; i++) book.Add(content.Collections[1].Items[i].id, i == 1 ? 2 : 1);
                if (content.Collections.Count > 2) book.Add(content.Collections[2].Items[3].id);
                Find(canvas, "CollectionsPanel").transform.Find("Root").gameObject.SetActive(true);
                Find(canvas, "CollectionsPanel").GetComponent<CollectionsPanel>().Render(book, content);
            }

            if (state == HudState.Home)
            {
                var selection = Find(canvas, "SelectionActionBar");
                selection.SetActive(true);
                selection.transform.Find("Name").GetComponent<TMPro.TMP_Text>().text = "Cottage";
                Find(canvas, "HomePanel").transform.Find("Root").gameObject.SetActive(true);
                Find(canvas, "HomePanel").GetComponent<HomePanel>().Render("Cottage", 45, TownHappiness.CoinsPerHour(content.HomeCoinsPerHour, 45),
                    content.HomeCoinsMaxHours, content.HappinessRadius, 11);
            }

            if (state == HudState.Truck)
            {
                // Truck parked with three mixed loads: the first already loaded, the second ready, the third short.
                var selection = Find(canvas, "SelectionActionBar");
                selection.SetActive(true);
                selection.transform.Find("Name").GetComponent<TMPro.TMP_Text>().text = "Truck Depot";
                var root = Find(canvas, "TruckPanel").transform.Find("Root").gameObject;
                root.SetActive(true);
                root.transform.Find("Status/Text").GetComponent<TMPro.TMP_Text>().text = "Loaded 1/3. Earnings are paid when the truck comes back.";
                Sprite Icon(string id) => content.TryGetItem(id, out var item) ? item.Icon : null;
                var views = root.GetComponentsInChildren<TruckLoadView>(true);
                string nl = System.Environment.NewLine;
                views[0].Show(new[] { (Icon("bread"), "Bread  6/6", true), (Icon("egg"), "Egg  4/4", true) }, "+187 coins  +16 XP" + nl + "+1 Planks", true, true, null);
                views[1].Show(new[] { (Icon("corn"), "Corn  8/8", true), (Icon("milk"), "Milk  3/3", true) }, "+301 coins  +27 XP" + nl + "+1 Bricks", false, true, null);
                views[2].Show(new[] { (Icon("cookies"), "Cookies  1/3", false), (Icon("wheat"), "Wheat  7/7", true) }, "+320 coins  +28 XP" + nl + "+1 Nails", false, false, null);
                root.transform.Find("SendButton/Label").GetComponent<TMPro.TMP_Text>().text = "Send truck";
                root.transform.Find("CallButton").gameObject.SetActive(false);
                root.transform.Find("GemsButton").gameObject.SetActive(false);
            }

            if (state == HudState.Event && content.WeekendEvents.Count > 0)
            {
                // Harvest Festival, Saturday afternoon: prize 1 claimed, prize 2 ready, prize 3 on the way.
                var ev = content.WeekendEvents[0];
                var p = new EventProgress();
                p.Begin(20771, ev.Id, ev.Goals);
                p.AddPoints(95);
                p.TryClaim(0);
                Find(canvas, "EventPanel").GetComponent<EventPanel>().PreviewRender(ev, p, "1d 9h");
            }

            if (state == HudState.Idle && content.WeekendEvents.Count > 0)
            {
                var ev = content.WeekendEvents[0];
                var p = new EventProgress();
                p.Begin(20771, ev.Id, ev.Goals);
                p.AddPoints(35);
                var panel = Find(canvas, "EventPanel").GetComponent<EventPanel>();
                panel.PreviewRender(ev, p, "1d 9h");
                Find(canvas, "EventPanel").transform.Find("Root").gameObject.SetActive(false);
            }

            if (state == HudState.ShopCards)
            {
                var shopRoot = Find(canvas, "BuildingShopPanel").transform.Find("Root").gameObject;
                shopRoot.SetActive(true);
                shopRoot.transform.Find("Window").gameObject.SetActive(false);
                shopRoot.transform.Find("CardsWindow").gameObject.SetActive(true);
                var shopPanel = Find(canvas, "BuildingShopPanel").GetComponent<BuildingShopPanel>();
                shopPanel.BuildCards(content);
                // Level 6 with the starting coins: some categories have things to build, the orchard is still locked.
                shopPanel.RefreshCards(content, 6, d => d.UnlockLevel <= 6 && d.CoinCost <= wallet.Coins && d.MaxCount != 1);
            }

            if (state == HudState.Shop || state == HudState.ShopDecorations || state == HudState.ShopFarm)
            {
                var category = state == HudState.ShopDecorations ? BuildingCategory.Decoration
                    : state == HudState.ShopFarm ? BuildingCategory.Farming : BuildingCategory.Production;
                var shopRoot = Find(canvas, "BuildingShopPanel").transform.Find("Root").gameObject;
                shopRoot.SetActive(true);
                shopRoot.transform.Find("CardsWindow").gameObject.SetActive(false);
                var shopPanel = Find(canvas, "BuildingShopPanel").GetComponent<BuildingShopPanel>();
                shopRoot.transform.Find("Window").gameObject.SetActive(true);
                shopPanel.SetTitle(category);
                var template = shopRoot.GetComponentsInChildren<ShopItemView>(true).First();
                foreach (var def in content.Buildings.Where(d => d.ShowInShop && !d.EventOnly && (!d.IsSeasonal || d.Season == Season.Autumn) && d.Category == category).OrderByDescending(d => d.IsLandscapeTool).ThenBy(d => d.IsLandscapeTool ? d.LandscapeToolOrder : 0))
                {
                    var item = UnityEngine.Object.Instantiate(template, template.transform.parent);
                    item.gameObject.SetActive(true);
                    item.Bind(def, null);
                    bool landmarkOrOne = def.MaxCount == 1 && def.Category != BuildingCategory.Production;
                    item.Refresh(progress.IsUnlocked(def.UnlockLevel), wallet.CanAffordCoins(def.CoinCost), landmarkOrOne, landmarkOrOne ? 1 : 0);
                }
            }
        }

        private static Vector3 TopOf(BuildingView view)
        {
            var b = view.SpriteRenderer.bounds;
            return new Vector3(b.center.x, b.max.y + 0.15f, 0f);
        }

        private static GameObject Find(Canvas canvas, string name) =>
            canvas.GetComponentsInChildren<Transform>(true).First(t => t.name == name).gameObject;

        private static void AttachCanvas(Canvas canvas, Camera cam)
        {
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 5f;
            canvas.sortingLayerName = SortingLayers.WorldUI; // in-game the HUD is an overlay canvas, always on top
            canvas.sortingOrder = 100;
        }

        private static void Render(Camera cam, string outputPath, int width = 1920, int height = 1080)
        {
            var rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            cam.targetTexture = rt;
            cam.aspect = (float)width / height;
            Canvas.ForceUpdateCanvases();
            var floating = UnityEngine.Object.FindAnyObjectByType<FloatingTextLayer>();
            if (floating != null)
            {
                floating.RefreshPositions(); // labels follow world points: re-project for the render size
                Canvas.ForceUpdateCanvases();
            }

            UnityEngine.Rendering.SortingGroup.UpdateAllSortingGroups(); // groups added this frame (FactoryLife workers)
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();
            RenderTexture.active = previous;
            cam.targetTexture = null;

            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
            File.WriteAllBytes(outputPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release();
            Debug.Log($"[Preview] Saved {outputPath}");
        }
    }
}
