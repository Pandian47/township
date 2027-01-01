using System;
using System.Collections.Generic;
using System.Linq;
using TownBuilder.Domain;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// One-click (or command-line) project foundation:
    ///   folders, Android player settings, placeholder art + tiles, building definitions, GameContent,
    ///   building prefab, Boot/Town scenes and build settings.
    /// Safe to re-run: existing art, definitions and scenes are kept unless you choose "Rebuild Scenes".
    ///
    /// Command line:
    ///   Unity.exe -batchmode -quit -projectPath &lt;path&gt; -executeMethod TownBuilder.EditorTools.ProjectSetup.RunFromCommandLine
    /// </summary>
    public static class ProjectSetup
    {
        public const string Root = "Assets/_Game";
        public const string ApplicationId = "com.pandian47.townbuilder";
        public const string CompanyName = "Pandian47";
        public const string ProductName = "Greenly"; // v0.45.4: the game's name (code name TownBuilder)
        public const string ContentPath = Root + "/ScriptableObjects/GameContent.asset";
        public const string BuildingPrefabPath = Root + "/Prefabs/Buildings/BuildingView.prefab";
        /// <summary>TextMeshPro's bundled font (Liberation Sans, SIL Open Font License). Swap for the final game font later.</summary>
        public const string UIFontAssetPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";
        private const string TmpEssentialsPackage = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";
        public const string UIFontOutlineMaterialPath = Root + "/Materials/UIFont Outline Rounded.mat";
        /// <summary>Game font (Fredoka SemiBold, SIL Open Font License, from Google Fonts; see Documentation/ThirdPartyLicenses.md).</summary>
        public const string GameFontPath = Root + "/Fonts/Fredoka-SemiBold.ttf";
        public const string GameFontAssetPath = Root + "/Fonts/Fredoka-SemiBold SDF.asset";
        public const string SilhouetteShaderPath = Root + "/Shaders/SpriteSilhouette.shader";
        public const string SilhouetteMaterialPath = Root + "/Materials/SpriteSilhouette.mat";
        public const string SwayShaderPath = Root + "/Shaders/SpriteSway.shader";
        public const string SwayMaterialPath = Root + "/Materials/CropSway.mat";
        public const string UIGrayscaleShaderPath = Root + "/Shaders/UIGrayscale.shader";
        public const string UIGrayscaleMaterialPath = Root + "/Materials/UIGrayscale.mat";

        /// <summary>Chimney tops measured on the v0.1 AI art (0-1 from the sprite's bottom-left). Re-measure if the art changes.</summary>
        private static readonly Dictionary<string, Vector2> ChimneyPoints = new Dictionary<string, Vector2>
        {
            { "bakery", new Vector2(0.805f, 0.92f) },
            { "feed_mill", Vector2.zero },                 // v0.40.0 art (cottage mill): no chimney
            { "sugar_mill", new Vector2(0.637f, 0.965f) },
            { "creamery", new Vector2(0.655f, 0.97f) },
            { "juice_press", new Vector2(0.545f, 0.975f) }, // v0.43.1 art: the tall pipe left of the apple sign
        };

        private static readonly string[] Folders =
        {
            "Art/Buildings/Residential", "Art/Buildings/Production", "Art/Buildings/Community", "Art/Crops",
            "Art/Environment/Tiles/TileAssets", "Art/Characters", "Art/Vehicles", "Art/Decorations", "Art/UI",
            "Animations", "Audio", "Fonts", "Materials", "Shaders",
            "Prefabs/World", "Prefabs/Buildings", "Prefabs/Crops", "Prefabs/Characters", "Prefabs/UI",
            "Scenes", "Data/Buildings", "Data/Crops", "Data/Products", "Data/Recipes", "Data/Tasks", "Data/Materials", "Data/Achievements",
            "ScriptableObjects", "Settings", "Tests/EditMode", "Tests/PlayMode",
        };

        private struct BuildingSeed
        {
            public string Id, Name, Folder;
            public BuildingCategory Category;
            public int W, H, HeightPx, Unlock, Cost, MaxCount, StorageBonus, BuildSeconds, BuildXp;
            public bool Removable, FarmPlot;
            /// <summary>Landmark: fixed place in every town, not movable, not sold in the shop.</summary>
            public bool Fixed;
            /// <summary>Only in the shop after a weekend-event prize unlocked it.</summary>
            public bool EventOnly;
            /// <summary>Decorations: happiness for homes nearby.</summary>
            public int Happy;
            /// <summary>Seasonal decoration: only sold in this season.</summary>
            public Season? SeasonOnly;
            /// <summary>Not a building: a free landscape tool card (Roads, Paving or Ground painting).</summary>
            public bool Landscape;
            public LandscapeTool Tool;
            /// <summary>Decoration: drawn by PlaceholderArtGenerator.CreateDecoration (not as a box building).</summary>
            public PlaceholderArtGenerator.DecorationStyle? Deco;
            /// <summary>Fruit tree: drawn from the decoration tree with fruit; <see cref="Fruit"/> grows on it by itself.</summary>
            public PlaceholderArtGenerator.FruitStyle? Tree;
            public string Fruit;
            public Color32 Wall, Roof;
        }

        private struct CropSeed
        {
            public string Id, Name;
            public PlaceholderArtGenerator.CropStyle Style;
            public int GrowSeconds, NearlyRipeSeconds, Yield, SeedCost, Xp, Unlock, SellPrice;
            /// <summary>Tree fruit: growth sprites are the whole tree; the icon is drawn separately.</summary>
            public PlaceholderArtGenerator.FruitStyle? Tree;
            public PlaceholderArtGenerator.ProductStyle Icon;
        }

        // Example balance values (not taken from any existing game). Tune them in the assets.
        private static readonly CropSeed[] CropSeeds =
        {
            new CropSeed { Id = "wheat", Name = "Wheat", Style = PlaceholderArtGenerator.CropStyle.Wheat,
                GrowSeconds = 120, NearlyRipeSeconds = 30, Yield = 2, SeedCost = 0, Xp = 1, Unlock = 1, SellPrice = 2 },
            new CropSeed { Id = "corn", Name = "Corn", Style = PlaceholderArtGenerator.CropStyle.Corn,
                GrowSeconds = 300, NearlyRipeSeconds = 75, Yield = 3, SeedCost = 3, Xp = 2, Unlock = 2, SellPrice = 4 },
            // Milestone 4 step 1: feed ingredient.
            new CropSeed { Id = "soybean", Name = "Soybean", Style = PlaceholderArtGenerator.CropStyle.Soybean,
                GrowSeconds = 480, NearlyRipeSeconds = 120, Yield = 3, SeedCost = 4, Xp = 2, Unlock = 4, SellPrice = 6 },
            // Milestone 4 step 3: sugar ingredient.
            new CropSeed { Id = "sugarcane", Name = "Sugarcane", Style = PlaceholderArtGenerator.CropStyle.Sugarcane,
                GrowSeconds = 1140, NearlyRipeSeconds = 60, Yield = 3, SeedCost = 5, Xp = 3, Unlock = 7, SellPrice = 8 },
            // Milestone 7 step 3: orchard fruit (grows on trees, regrows after every harvest, no seeds).
            new CropSeed { Id = "apple", Name = "Apple", Tree = PlaceholderArtGenerator.FruitStyle.Apple, Icon = PlaceholderArtGenerator.ProductStyle.Apple,
                GrowSeconds = 1800, Yield = 2, SeedCost = 0, Xp = 3, Unlock = 8, SellPrice = 18 },
            new CropSeed { Id = "cherry", Name = "Cherry", Tree = PlaceholderArtGenerator.FruitStyle.Cherry, Icon = PlaceholderArtGenerator.ProductStyle.Cherry,
                GrowSeconds = 3600, Yield = 2, SeedCost = 0, Xp = 5, Unlock = 10, SellPrice = 26 },
        };

        /// <summary>Fixed Train Station spot (2x3 footprint). Its platform track lies along its front-left side, over the railway.</summary>
        public static readonly Vector2Int TrainStationOrigin = new Vector2Int(10, 18);
        public const int TrainStationHeight = 3;

        /// <summary>The railway: every cell of this grid column (except road crossings and water) is track. It runs along
        /// the station's front-left side, so the station's own platform track lies on top of it.</summary>
        public const int RailColumn = 9;

        /// <summary>
        /// v0.45.9: two more tracks beside the train's track, on the side away from the station (a three-track railway).
        /// They run from the mountain's far edge to the map edge like the main track; the train keeps using <see cref="RailColumn"/>.
        /// </summary>
        public static readonly int[] ExtraRailColumns = { 8, 7 };

        /// <summary>Every track column: the train's first, then the extra ones.</summary>
        public static int[] RailColumns => new[] { RailColumn }.Concat(ExtraRailColumns).ToArray();

        /// <summary>
        /// The mountain where the railway ends (3x3, fixed like the station). The track starts at its far edge: trains come out of the
        /// mountain and are hidden inside it again when sent off.
        /// </summary>
        public static readonly Vector2Int MountainOrigin = new Vector2Int(7, 10); // v0.45.16: the v2 picture: its rail arches on the three tracks and its road bridge over the road (cell 6 of the tunnel row)

        /// <summary>v0.45.14: where the starter road turns from the main street down to the tunnel row (no longer tied to the mountain).</summary>
        public const int RoadTurnColumn = 11;
        public const int MountainSize = 3;

        /// <summary>Grid Y of the mountain's far edge: the first track cell, and the line where trains appear and disappear.</summary>
        public static int MountainPortalY => MountainOrigin.y + MountainSize;

        // Fields placed in a new town, next to the Town Hall.
        /// <summary>v0.45.5: one home and one Dairy Shed in every new town: the home west of the crossroads (north of the main
        /// street), the Dairy Shed across the main street from the fields. New towns also start with one Feed Mill, beside the
        /// Dairy Shed.</summary>
        public static readonly (string id, Vector2Int origin)[] StarterExtras =
        {
            ("cottage", new Vector2Int(13, 17)),
            ("dairy_shed", new Vector2Int(21, 13)),
            ("feed_mill", new Vector2Int(19, 13)),
        };

        private static readonly Vector2Int[] StarterFieldOrigins ={ new Vector2Int(21, 17), new Vector2Int(22, 17), new Vector2Int(23, 17) };

        // First content set for Milestone 1. Balance values are placeholders; tune them in the assets afterwards.
        private static readonly BuildingSeed[] Seeds =
        {
            new BuildingSeed { Id = "town_hall", Name = "Town Hall", Category = BuildingCategory.Community, Folder = "Community",
                W = 2, H = 2, HeightPx = 150, Unlock = 1, Cost = 0, Removable = false, MaxCount = 1,
                Wall = new Color32(240, 226, 196, 255), Roof = new Color32(70, 120, 190, 255) },
            new BuildingSeed { Id = "cottage", Name = "Cottage", Category = BuildingCategory.Residential, Folder = "Residential",
                W = 1, H = 1, HeightPx = 80, Unlock = 1, Cost = 150, Removable = true, BuildSeconds = 30, BuildXp = 5,
                Wall = new Color32(250, 236, 200, 255), Roof = new Color32(214, 92, 70, 255) },
            new BuildingSeed { Id = "barn", Name = "Barn", Category = BuildingCategory.Community, Folder = "Production",
                W = 3, H = 3, HeightPx = 110, Unlock = 1, Cost = 300, Removable = false, MaxCount = 1, StorageBonus = 50, BuildSeconds = 60, BuildXp = 8,
                Wall = new Color32(190, 72, 56, 255), Roof = new Color32(120, 84, 64, 255) },
            new BuildingSeed { Id = "bakery", Name = "Bakery", Category = BuildingCategory.Production, Folder = "Production",
                W = 2, H = 2, HeightPx = 95, Unlock = 1, Cost = 450, Removable = true, BuildSeconds = 120, BuildXp = 10,
                Wall = new Color32(246, 214, 160, 255), Roof = new Color32(226, 140, 50, 255) },
            new BuildingSeed { Id = "silo", Name = "Silo", Category = BuildingCategory.Community, Folder = "Production",
                W = 1, H = 1, HeightPx = 140, Unlock = 1, Cost = 250, Removable = false, MaxCount = 1, StorageBonus = 30, BuildSeconds = 90, BuildXp = 6,
                Wall = new Color32(186, 196, 206, 255), Roof = new Color32(120, 136, 150, 255) },
            new BuildingSeed { Id = "feed_mill", Name = "Feed Mill", Category = BuildingCategory.Production, Folder = "Production",
                W = 2, H = 2, HeightPx = 125, Unlock = 4, Cost = 600, Removable = false, BuildSeconds = 150, BuildXp = 12,
                Wall = new Color32(200, 168, 120, 255), Roof = new Color32(96, 132, 78, 255) },
            new BuildingSeed { Id = "sugar_mill", Name = "Sugar Mill", Category = BuildingCategory.Production, Folder = "Production",
                W = 2, H = 2, HeightPx = 130, Unlock = 7, Cost = 1000, Removable = true, BuildSeconds = 300, BuildXp = 20,
                Wall = new Color32(214, 200, 176, 255), Roof = new Color32(150, 70, 90, 255) },
            new BuildingSeed { Id = "creamery", Name = "Creamery", Category = BuildingCategory.Production, Folder = "Production",
                W = 2, H = 2, HeightPx = 100, Unlock = 8, Cost = 1400, Removable = true, BuildSeconds = 360, BuildXp = 24,
                Wall = new Color32(250, 244, 226, 255), Roof = new Color32(90, 150, 200, 255) },
            // Milestone 5 step 2: the train.
            new BuildingSeed { Id = "train_station", Name = "Train Station", Category = BuildingCategory.Community, Folder = "Community",
                W = 2, H = 3, HeightPx = 95, Unlock = 5, Cost = 0, Removable = false, MaxCount = 1, Fixed = true,
                Wall = new Color32(220, 196, 150, 255), Roof = new Color32(60, 110, 140, 255) },
            // v0.42.0: the mountain at the end of the railway (a fixed landmark, no shop, no moving, no selling).
            new BuildingSeed { Id = "rail_mountain", Name = "Mountain", Category = BuildingCategory.Community, Folder = "Community",
                W = 3, H = 3, HeightPx = 150, Unlock = 1, Cost = 0, Removable = false, MaxCount = 1, Fixed = true,
                Wall = new Color32(190, 168, 120, 255), Roof = new Color32(236, 240, 244, 255) },
            // Milestone 4 step 2: animal buildings (factories that turn feed into animal products).
            new BuildingSeed { Id = "chicken_coop", Name = "Chicken Coop", Category = BuildingCategory.Farming, Folder = "Farming",
                W = 2, H = 2, HeightPx = 70, Unlock = 5, Cost = 800, Removable = true, BuildSeconds = 180, BuildXp = 14,
                Wall = new Color32(236, 220, 186, 255), Roof = new Color32(176, 96, 64, 255) },
            new BuildingSeed { Id = "dairy_shed", Name = "Dairy Shed", Category = BuildingCategory.Farming, Folder = "Farming",
                W = 2, H = 2, HeightPx = 90, Unlock = 6, Cost = 1000, Removable = true, BuildSeconds = 240, BuildXp = 18,
                Wall = new Color32(246, 246, 240, 255), Roof = new Color32(70, 70, 76, 255) },
            new BuildingSeed { Id = "field", Name = "Field", Category = BuildingCategory.Farming, Folder = "Farming",
                W = 1, H = 1, Unlock = 1, Cost = 20, Removable = false, MaxCount = 12, FarmPlot = true }, // v0.45.7: fields stay

            // Milestone 7 step 3: the orchard (instant, up to 8 of each) and the Juice Press.
            new BuildingSeed { Id = "apple_tree", Name = "Apple Tree", Category = BuildingCategory.Farming, Folder = "Farming",
                W = 1, H = 1, Unlock = 8, Cost = 250, Removable = true, MaxCount = 8, Tree = PlaceholderArtGenerator.FruitStyle.Apple, Fruit = "apple" },
            new BuildingSeed { Id = "cherry_tree", Name = "Cherry Tree", Category = BuildingCategory.Farming, Folder = "Farming",
                W = 1, H = 1, Unlock = 10, Cost = 400, Removable = true, MaxCount = 8, Tree = PlaceholderArtGenerator.FruitStyle.Cherry, Fruit = "cherry" },
            // Milestone 8 step 1: the delivery truck's depot.
            new BuildingSeed { Id = "truck_depot", Name = "Truck Depot", Category = BuildingCategory.Community, Folder = "Community",
                W = 2, H = 2, HeightPx = 95, Unlock = 11, Cost = 2500, Removable = true, MaxCount = 1, BuildSeconds = 600, BuildXp = 30,
                Wall = new Color32(214, 196, 170, 255), Roof = new Color32(56, 120, 176, 255) },
            new BuildingSeed { Id = "juice_press", Name = "Juice Press", Category = BuildingCategory.Production, Folder = "Production",
                W = 2, H = 2, HeightPx = 105, Unlock = 9, Cost = 1200, Removable = true, BuildSeconds = 300, BuildXp = 22,
                Wall = new Color32(238, 220, 180, 255), Roof = new Color32(120, 170, 70, 255) },

            // Milestone 6 step 5: decorations (instant, no limit, purely for looks). Example prices.
            // v0.36.0: three free landscape tools, first in Decorations.
            new BuildingSeed { Id = "roads_tool", Name = "Roads & Paths", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 1, Cost = 0, Removable = false, Landscape = true, Tool = LandscapeTool.Roads },
            new BuildingSeed { Id = "paving_tool", Name = "Paving", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 1, Cost = 0, Removable = false, Landscape = true, Tool = LandscapeTool.Paving },
            new BuildingSeed { Id = "landscape", Name = "Landscape", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 1, Cost = 0, Removable = false, Landscape = true, Tool = LandscapeTool.Ground },
            new BuildingSeed { Id = "tree", Name = "Tree", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 1, Cost = 30, Removable = true, Deco = PlaceholderArtGenerator.DecorationStyle.Tree, Happy = 5 },
            new BuildingSeed { Id = "flower_bed", Name = "Flower Bed", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 2, Cost = 40, Removable = true, Deco = PlaceholderArtGenerator.DecorationStyle.FlowerBed, Happy = 8 },
            new BuildingSeed { Id = "bench", Name = "Bench", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 3, Cost = 60, Removable = true, Deco = PlaceholderArtGenerator.DecorationStyle.Bench, Happy = 6 },
            new BuildingSeed { Id = "fence", Name = "Fence", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 4, Cost = 15, Removable = true, Deco = PlaceholderArtGenerator.DecorationStyle.Fence, Happy = 2 },
            new BuildingSeed { Id = "fountain", Name = "Fountain", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 2, H = 2, Unlock = 6, Cost = 400, Removable = true, Deco = PlaceholderArtGenerator.DecorationStyle.Fountain, Happy = 20 },
            // Milestone 8 step 4: seasonal decorations (sold only in their season).
            new BuildingSeed { Id = "tulip_planter", Name = "Tulip Planter", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 2, Cost = 60, Removable = true, Deco = PlaceholderArtGenerator.DecorationStyle.TulipPlanter, Happy = 8, SeasonOnly = Season.Spring },
            new BuildingSeed { Id = "sunflower_patch", Name = "Sunflower Patch", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 2, Cost = 60, Removable = true, Deco = PlaceholderArtGenerator.DecorationStyle.Sunflowers, Happy = 8, SeasonOnly = Season.Summer },
            new BuildingSeed { Id = "pumpkin_pile", Name = "Pumpkin Pile", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 2, Cost = 60, Removable = true, Deco = PlaceholderArtGenerator.DecorationStyle.PumpkinPile, Happy = 8, SeasonOnly = Season.Autumn },
            new BuildingSeed { Id = "snowman", Name = "Snowman", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 2, Cost = 80, Removable = true, Deco = PlaceholderArtGenerator.DecorationStyle.Snowman, Happy = 10, SeasonOnly = Season.Winter },
            // Milestone 7 step 4: event-only decorations (weekend event prizes).
            new BuildingSeed { Id = "scarecrow", Name = "Scarecrow", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 1, Cost = 80, Removable = true, EventOnly = true, Deco = PlaceholderArtGenerator.DecorationStyle.Scarecrow, Happy = 12 },
            new BuildingSeed { Id = "festival_lantern", Name = "Festival Lantern", Category = BuildingCategory.Decoration, Folder = "Decorations",
                W = 1, H = 1, Unlock = 1, Cost = 80, Removable = true, EventOnly = true, Deco = PlaceholderArtGenerator.DecorationStyle.Lantern, Happy = 12 },
        };

        [MenuItem("Greenly/Setup/Run Full Setup", priority = 0)]
        public static void RunFullSetupMenu()
        {
            Run(overwriteScenes: false);
            EditorUtility.DisplayDialog("Greenly", "Setup finished. Open Assets/_Game/Scenes/Boot.unity and press Play.", "OK");
        }

        [MenuItem("Greenly/Setup/Rebuild Scenes (overwrites scene edits)", priority = 1)]
        public static void RebuildScenesMenu()
        {
            if (!EditorUtility.DisplayDialog("Rebuild scenes?",
                    "Boot and Town will be regenerated. Manual changes to those scenes are lost.", "Rebuild", "Cancel"))
                return;
            Run(overwriteScenes: true);
        }

        [MenuItem("Greenly/Setup/Reimport Art", priority = 2)]
        public static void ReimportArt()
        {
            AssetDatabase.ImportAsset($"{Root}/Art", ImportAssetOptions.ImportRecursive | ImportAssetOptions.ForceUpdate);
        }

        [MenuItem("Greenly/Saves/Open Save Folder", priority = 20)]
        public static void OpenSaveFolder()
        {
            var dir = System.IO.Path.Combine(Application.persistentDataPath, GameRoot.SaveFolderName);
            System.IO.Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }

        [MenuItem("Greenly/Saves/Delete Local Save", priority = 21)]
        public static void DeleteSave()
        {
            if (!EditorUtility.DisplayDialog("Delete save?", "Deletes the Editor's local town save (and its backup).", "Delete", "Cancel")) return;
            new JsonSaveStore(System.IO.Path.Combine(Application.persistentDataPath, GameRoot.SaveFolderName)).Delete();
        }

        public static void RunFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                if (args.Contains("-reimportArt")) ReimportArt();
                Run(args.Contains("-rebuildScenes"));
                Debug.Log("[ProjectSetup] Completed successfully.");
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void Run(bool overwriteScenes)
        {
            CreateFolders();
            EnsureTextMeshPro();
            EnsureGameFont();
            ConfigurePlayerSettings();
            ConfigureDepthSorting();

            var art = PlaceholderArtGenerator.Generate(Seeds.Where(s => !s.FarmPlot && s.Deco == null && s.Tree == null && !s.Landscape).Select(s => new PlaceholderArtGenerator.BuildingArtSpec
            {
                Id = s.Id, Folder = $"{PlaceholderArtGenerator.BuildingsArtFolder}/{s.Folder}", FootprintX = s.W, FootprintY = s.H,
                HeightPx = s.HeightPx, Wall = s.Wall, Roof = s.Roof,
            }));
            PlaceholderArtGenerator.EnsureFolder(PlaceholderArtGenerator.FarmingBuildingsFolder);
            PlaceholderArtGenerator.EnsureFolder(PlaceholderArtGenerator.CropsArtFolder);
            foreach (var s in Seeds.Where(s => s.FarmPlot)) art.Buildings[s.Id] = PlaceholderArtGenerator.CreateFieldSprite();
            foreach (var s in Seeds.Where(s => s.Deco != null))
                art.Buildings[s.Id] = PlaceholderArtGenerator.CreateDecoration(s.Id, s.Deco.Value, s.W, s.H);
            foreach (var s in Seeds.Where(s => s.Landscape))
                art.Buildings[s.Id] = PlaceholderArtGenerator.CreateLandscapeIcon(s.Tool);
            PlaceholderArtGenerator.CreatePavementTile();
            PlaceholderArtGenerator.CreateLandscapeStyleTiles();
            RoadTileBuilder.BuildAll();
            PlaceholderArtGenerator.CreateRouteFlag();
            PlaceholderArtGenerator.CreateFactoryLifeSprites();
            foreach (var s in Seeds.Where(s => s.Tree != null))
                art.Buildings[s.Id] = PlaceholderArtGenerator.CreateFruitTree(s.Id, s.Tree.Value);
            PlaceholderArtGenerator.CreateConstructionIcon();
            PlaceholderArtGenerator.CreateLockedTile();
            PlaceholderArtGenerator.CreateRailTile();
            PlaceholderArtGenerator.CreateLockIcon();
            PlaceholderArtGenerator.CreateSmokePuff();
            PlaceholderArtGenerator.CreateTrainSprite();
            PlaceholderArtGenerator.CreateRewardIcons();
            PlaceholderArtGenerator.CreatePeopleIcon(); // v0.44.0: the population pill
            PlaceholderArtGenerator.CreateCarSprite(true);
            PlaceholderArtGenerator.CreateCarSprite(false);
            PlaceholderArtGenerator.CreateSaleSign();
            PlaceholderArtGenerator.CreateBuildScreenArt();
            PlaceholderArtGenerator.CreateTruckIcon();
            PlaceholderArtGenerator.CreateChestIcon();
            PlaceholderArtGenerator.CreateTasksIcon();
            PlaceholderArtGenerator.CreateSeasonArt();
            GrassFieldArt.Generate(); // v0.43.2: flowing grass (all seasons) and the ground details
            ForestArt.Generate();     // v0.43.6: the forest on land not bought yet
            CliffArt.Generate();      // v0.45.21: the cliff wall round the land
            ClearingSiteArt.Generate(); // v0.43.8: the land-clearing site and its countdown bar
            AppIconTools.EnsureAndApply();
            PlaceholderArtGenerator.EnsureFolder(PlaceholderArtGenerator.UiArtFolder + "/Build");

            CreateContent(art);
            ConfigureShopCategories();
            RemoveSiloTask();
            ConfigureBigBuildings();
            CreateCrops();
            ConfigureOrchard();
            CreateProduction();
            CreateMaterials();
            ConfigureBarnUpgrades(); // v0.45.58: after the materials exist
            ConfigureLand();
            ConfigureDailyRewards();
            CreateAchievements();
            CreateWeekendEvents();
            CreateCollections();
            ConfigureToolRewards(); // v0.44.2: after the calendar, events and collections exist
            CreateTasks();
            ConfigureAds();
            ConfigureAudio();
            ConfigureEffects();
            CreateBuildingPrefab();
            AssetDatabase.SaveAssets();

            SceneBuilder.BuildAll(overwriteScenes);
            ConfigureBuildScenes();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void CreateFolders()
        {
            foreach (var f in Folders) PlaceholderArtGenerator.EnsureFolder($"{Root}/{f}");
        }

        public const string Renderer2DPath = Root + "/Settings/Renderer2D.asset";

        /// <summary>
        /// Isometric depth sorting: sprites lower on screen draw in front (Transparency Sort Mode = Custom Axis, axis 0,1,0),
        /// on the 2D renderer and as the project-wide fallback. Every Objects-layer sprite sorts by its pivot.
        /// </summary>
        private static void ConfigureDepthSorting()
        {
            const int customAxis = 3; // TransparencySortMode.CustomAxis
            var renderer = AssetDatabase.LoadMainAssetAtPath(Renderer2DPath);
            if (renderer != null)
            {
                var so = new SerializedObject(renderer);
                so.FindProperty("m_TransparencySortMode").intValue = customAxis;
                so.FindProperty("m_TransparencySortAxis").vector3Value = new Vector3(0f, 1f, 0f);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(renderer);
            }
            else
            {
                Debug.LogError($"[Setup] 2D renderer not found at {Renderer2DPath}: depth sorting not configured.");
            }

            GraphicsSettings.transparencySortMode = TransparencySortMode.CustomAxis;
            GraphicsSettings.transparencySortAxis = new Vector3(0f, 1f, 0f);
        }

        private static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = CompanyName;
            PlayerSettings.productName = ProductName;
            // Version is owned by Player Settings (bump it per release). Only set it on a brand-new project.
            if (string.IsNullOrEmpty(PlayerSettings.bundleVersion) || PlayerSettings.bundleVersion == "1.0")
                PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.colorSpace = ColorSpace.Linear;

            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;

            var android = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(android, ApplicationId);
            PlayerSettings.SetScriptingBackend(android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApiCompatibilityLevel(android, ApiCompatibilityLevel.NET_Standard);
            PlayerSettings.Android.bundleVersionCode = Math.Max(1, PlayerSettings.Android.bundleVersionCode);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLES3 });
        }

        private static GameContent CreateContent(PlaceholderArtGenerator.Result art)
        {
            var definitions = new List<BuildingDefinition>();
            foreach (var s in Seeds)
            {
                var path = $"{Root}/Data/Buildings/Building_{s.Id}.asset";
                var def = AssetDatabase.LoadAssetAtPath<BuildingDefinition>(path);
                if (def == null)
                {
                    def = ScriptableObject.CreateInstance<BuildingDefinition>();
                    def.EditorConfigure(s.Id, s.Name, s.Category, art.Buildings[s.Id], new Vector2Int(s.W, s.H), s.Unlock, s.Cost, s.Removable, s.MaxCount);
                    def.EditorConfigureConstruction(s.BuildSeconds, s.BuildXp);
                    if (s.Fixed) def.EditorConfigureLandmark(false, false);
                    AssetDatabase.CreateAsset(def, path);
                }
                // v0.44.0: town population. The Town Hall houses the first townsfolk; every Cottage adds a family block.
                int residents = s.Id == "town_hall" ? TownHallResidents : s.Id == "cottage" ? CottageResidents : 0;
                if (def.Residents != residents)
                {
                    def.EditorSetResidents(residents);
                    EditorUtility.SetDirty(def);
                }

                // v0.43.7: the mountain is scenery: taps go to the (locked) ground under it.
                bool tappable = s.Id != "rail_mountain";
                if (def.Tappable != tappable)
                {
                    def.EditorSetTappable(tappable);
                    EditorUtility.SetDirty(def);
                }

                if (def.Sprite == null)
                {
                    def.EditorConfigure(def.Id, def.DisplayName, def.Category, art.Buildings[s.Id],
                        new Vector2Int(def.FootprintSize.X, def.FootprintSize.Y), def.UnlockLevel, def.CoinCost, def.Removable, def.MaxCount);
                    EditorUtility.SetDirty(def);
                }

                if (s.Landscape && (!def.IsLandscapeTool || def.LandscapeTool != s.Tool))
                {
                    def.EditorSetLandscapeTool(s.Tool);
                    EditorUtility.SetDirty(def);
                }

                if (s.SeasonOnly != null && !def.IsSeasonal)
                {
                    def.EditorSetSeason(s.SeasonOnly.Value);
                    EditorUtility.SetDirty(def);
                }

                if (s.Happy > 0 && def.Happiness == 0)
                {
                    def.EditorSetHappiness(s.Happy);
                    EditorUtility.SetDirty(def);
                }

                if (s.EventOnly && !def.EventOnly)
                {
                    def.EditorSetEventOnly(true);
                    EditorUtility.SetDirty(def);
                }

                // Gameplay roles added in later milestones: only fill them in when still at their defaults.
                bool rolesMissing = (s.FarmPlot && !def.IsFarmPlot) || (s.StorageBonus > 0 && def.StorageCapacityBonus == 0);
                if (rolesMissing)
                {
                    def.EditorConfigureRoles(s.FarmPlot || def.IsFarmPlot, Math.Max(s.StorageBonus, def.StorageCapacityBonus));
                    EditorUtility.SetDirty(def);
                }

                definitions.Add(def);
            }

            var contentPath = ContentPath;
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(contentPath);
            var field = definitions.First(d => d.Id == "field");
            if (content == null)
            {
                content = ScriptableObject.CreateInstance<GameContent>();
                var townHall = definitions.First(d => d.Id == "town_hall");
                var starters = new List<StarterBuilding> { new StarterBuilding { building = townHall, origin = new Vector2Int(18, 18) } };
                starters.AddRange(StarterFieldOrigins.Select(o => new StarterBuilding { building = field, origin = o }));
                var newBarn = definitions.First(d => d.Id == "barn");
                ConfigureBarnDefinition(newBarn);
                starters.Add(new StarterBuilding { building = newBarn, origin = BarnOrigin });
                content.EditorConfigure(definitions, starters);
                AssetDatabase.CreateAsset(content, contentPath);
                return content;
            }

            // Existing content: add new seed buildings (keep designer-added ones and their order).
            var merged = content.Buildings.Where(b => b != null).ToList();
            foreach (var def in definitions)
                if (!merged.Contains(def)) merged.Add(def);
            content.EditorSetBuildings(merged);

            if (!content.StarterBuildings.Any(s => s.building == field))
            {
                var starters = content.StarterBuildings.ToList();
                starters.AddRange(StarterFieldOrigins.Select(o => new StarterBuilding { building = field, origin = o }));
                content.EditorSetStarters(starters);
            }

            // The Train Station is a landmark at a fixed spot beside the railway.
            var station = definitions.First(d => d.Id == "train_station");
            if (!content.StarterBuildings.Any(s => s.building == station))
            {
                var starters = content.StarterBuildings.ToList();
                starters.Add(new StarterBuilding { building = station, origin = TrainStationOrigin });
                content.EditorSetStarters(starters);
            }

            // The mountain at the end of the railway: also a landmark at a fixed spot.
            var mountain = definitions.First(d => d.Id == "rail_mountain");
            if (!content.StarterBuildings.Any(s => s.building == mountain))
            {
                var starters = content.StarterBuildings.ToList();
                starters.Add(new StarterBuilding { building = mountain, origin = MountainOrigin });
                content.EditorSetStarters(starters);
            }
            else if (content.StarterBuildings.First(s => s.building == mountain).origin != MountainOrigin)
            {
                // v0.45.14: a mountain at an older spot moves to the current one (saves follow: it is a fixed landmark).
                var starters = content.StarterBuildings.Select(s => s.building == mountain
                    ? new StarterBuilding { building = mountain, origin = MountainOrigin } : s).ToList();
                content.EditorSetStarters(starters);
            }

            // v0.45.7: fields can't be removed (they can still be moved). Existing content is updated here.
            if (field.Removable)
            {
                field.EditorSetRemovable(false);
                EditorUtility.SetDirty(field);
            }

            // The Feed Mill can't be removed (new towns start with one; it can still be moved). Existing content is updated here.
            var feedMill = definitions.FirstOrDefault(d => d.Id == "feed_mill");
            if (feedMill != null && feedMill.Removable)
            {
                feedMill.EditorSetRemovable(false);
                EditorUtility.SetDirty(feedMill);
            }

            // v0.45.5: a new town also starts with one Cottage (home) and one Dairy Shed, on free spots in the starting land.
            // Ordinary buildings: the player can move or remove them, and older saves are not changed.
            foreach (var (id, origin) in StarterExtras)
            {
                var def = definitions.FirstOrDefault(d => d.Id == id);
                if (def == null || content.StarterBuildings.Any(s => s.building == def)) continue;
                var starters = content.StarterBuildings.ToList();
                starters.Add(new StarterBuilding { building = def, origin = origin });
                content.EditorSetStarters(starters);
            }

            // The Barn is a default building like the Town Hall: every town starts with one, it is not in the shop and cannot be removed.
            ConfigureDefaultBarn(content, definitions.First(d => d.Id == "barn"));
            ConfigureDefaultSilo(content, definitions.First(d => d.Id == DefaultSilo.SiloId));

            EditorUtility.SetDirty(content);
            return content;
        }

        /// <summary>Where the starting Barn stands: a free 2 x 2 spot at the west edge of the starting land, out of the way of the first buildings.</summary>
        public static readonly Vector2Int BarnOrigin = new Vector2Int(12, 21);

        /// <summary>
        /// v0.42.0: the Barn is a default building (like the Town Hall): in every town from the start, one only, not sold in the shop,
        /// not removable (it can still be moved), and tapping it opens the Barn window. Old content is upgraded here.
        /// </summary>
        private static void ConfigureDefaultBarn(GameContent content, BuildingDefinition barn)
        {
            ConfigureBarnDefinition(barn);

            var current = content.StarterBuildings.Where(s => s.building == barn).ToList();
            if (current.Count != 1 || current[0].origin != BarnOrigin)
            {
                var starters = content.StarterBuildings.Where(s => s.building != barn).ToList();
                starters.Add(new StarterBuilding { building = barn, origin = BarnOrigin });
                content.EditorSetStarters(starters);
            }
        }

        /// <summary>Where the starting Silo stands: next to the Barn.</summary>
        public static readonly Vector2Int SiloOrigin = new Vector2Int(15, 22); // v0.45.56: beside the 3 x 3 Barn

        /// <summary>
        /// v0.45.54 (owner's request): the Silo is a default building like the Barn: one in every town from the start, not in the
        /// shop, not removable (it can be moved), +30 silo space, and tapping it opens the Silo window (v0.45.55: field crops are kept
        /// in the silo, everything else in the barn). Older towns get one added.
        /// </summary>
        private static void ConfigureDefaultSilo(GameContent content, BuildingDefinition silo)
        {
            if (silo.Removable || silo.MaxCount != 1 || silo.ShowInShop || silo.OpensBarn || !silo.IsSilo || silo.UnlockLevel != 1)
            {
                silo.EditorConfigure(silo.Id, silo.DisplayName, silo.Category, silo.Sprite,
                    new Vector2Int(silo.FootprintSize.X, silo.FootprintSize.Y), 1, silo.CoinCost, false, 1);
                silo.EditorConfigureLandmark(true, false);
                silo.EditorSetOpensBarn(false);
                silo.EditorSetIsSilo(true); // v0.45.55: crops are kept in the silo, with its own window
                EditorUtility.SetDirty(silo);
            }

            var current = content.StarterBuildings.Where(s => s.building == silo).ToList();
            if (current.Count == 1 && current[0].origin == SiloOrigin) return;
            var starters = content.StarterBuildings.Where(s => s.building != silo).ToList();
            starters.Add(new StarterBuilding { building = silo, origin = SiloOrigin });
            content.EditorSetStarters(starters);
        }

        private static void ConfigureBarnDefinition(BuildingDefinition barn)
        {
            if (!barn.Removable && barn.MaxCount == 1 && !barn.ShowInShop && barn.OpensBarn) return;
            barn.EditorConfigure(barn.Id, barn.DisplayName, barn.Category, barn.Sprite,
                new Vector2Int(barn.FootprintSize.X, barn.FootprintSize.Y), barn.UnlockLevel, barn.CoinCost, false, 1);
            barn.EditorConfigureLandmark(true, false);
            barn.EditorSetOpensBarn(true);
            EditorUtility.SetDirty(barn);
        }

        private struct ProductSeed
        {
            public string Id, Name;
            public PlaceholderArtGenerator.ProductStyle Style;
            public int SellPrice;
        }

        private struct RecipeSeed
        {
            public string Id, ProductId, FactoryId;
            public (string item, int amount)[] Ingredients;
            public int Seconds, Xp, Unlock;
        }

        // Example values (not from any existing game).
        private static readonly ProductSeed[] ProductSeeds =
        {
            new ProductSeed { Id = "bread", Name = "Bread", Style = PlaceholderArtGenerator.ProductStyle.Bread, SellPrice = 12 },
            new ProductSeed { Id = "corn_bread", Name = "Corn Bread", Style = PlaceholderArtGenerator.ProductStyle.CornBread, SellPrice = 22 },
            new ProductSeed { Id = "chicken_feed", Name = "Chicken Feed", Style = PlaceholderArtGenerator.ProductStyle.ChickenFeed, SellPrice = 16 },
            new ProductSeed { Id = "cow_feed", Name = "Cow Feed", Style = PlaceholderArtGenerator.ProductStyle.CowFeed, SellPrice = 34 },
            new ProductSeed { Id = "egg", Name = "Egg", Style = PlaceholderArtGenerator.ProductStyle.Egg, SellPrice = 26 },
            new ProductSeed { Id = "milk", Name = "Milk", Style = PlaceholderArtGenerator.ProductStyle.Milk, SellPrice = 52 },
            new ProductSeed { Id = "sugar", Name = "Sugar", Style = PlaceholderArtGenerator.ProductStyle.Sugar, SellPrice = 40 },
            // Milestone 4 step 4: sweets and dairy.
            new ProductSeed { Id = "cookies", Name = "Cookies", Style = PlaceholderArtGenerator.ProductStyle.Cookies, SellPrice = 62 },
            new ProductSeed { Id = "cake", Name = "Cake", Style = PlaceholderArtGenerator.ProductStyle.Cake, SellPrice = 205 },
            new ProductSeed { Id = "butter", Name = "Butter", Style = PlaceholderArtGenerator.ProductStyle.Butter, SellPrice = 72 },
            new ProductSeed { Id = "cheese", Name = "Cheese", Style = PlaceholderArtGenerator.ProductStyle.Cheese, SellPrice = 140 },
            // Milestone 7 step 3: juices.
            new ProductSeed { Id = "apple_juice", Name = "Apple Juice", Style = PlaceholderArtGenerator.ProductStyle.AppleJuice, SellPrice = 80 },
            new ProductSeed { Id = "cherry_juice", Name = "Cherry Juice", Style = PlaceholderArtGenerator.ProductStyle.CherryJuice, SellPrice = 150 },
        };

        private static readonly RecipeSeed[] RecipeSeeds =
        {
            new RecipeSeed { Id = "bake_bread", ProductId = "bread", FactoryId = "bakery",
                Ingredients = new[] { ("wheat", 2) }, Seconds = 180, Xp = 3, Unlock = 1 },
            new RecipeSeed { Id = "bake_corn_bread", ProductId = "corn_bread", FactoryId = "bakery",
                Ingredients = new[] { ("corn", 2), ("wheat", 1) }, Seconds = 360, Xp = 5, Unlock = 2 },
            new RecipeSeed { Id = "make_chicken_feed", ProductId = "chicken_feed", FactoryId = "feed_mill",
                Ingredients = new[] { ("wheat", 2), ("corn", 1) }, Seconds = 240, Xp = 3, Unlock = 4 },
            new RecipeSeed { Id = "make_cow_feed", ProductId = "cow_feed", FactoryId = "feed_mill",
                Ingredients = new[] { ("corn", 2), ("soybean", 2) }, Seconds = 420, Xp = 5, Unlock = 5 },
            new RecipeSeed { Id = "collect_eggs", ProductId = "egg", FactoryId = "chicken_coop",
                Ingredients = new[] { ("chicken_feed", 1) }, Seconds = 360, Xp = 4, Unlock = 5 },
            new RecipeSeed { Id = "collect_milk", ProductId = "milk", FactoryId = "dairy_shed",
                Ingredients = new[] { ("cow_feed", 1) }, Seconds = 600, Xp = 6, Unlock = 6 },
            new RecipeSeed { Id = "make_sugar", ProductId = "sugar", FactoryId = "sugar_mill",
                Ingredients = new[] { ("sugarcane", 3) }, Seconds = 480, Xp = 5, Unlock = 7 },
            new RecipeSeed { Id = "bake_cookies", ProductId = "cookies", FactoryId = "bakery",
                Ingredients = new[] { ("wheat", 2), ("sugar", 1) }, Seconds = 600, Xp = 7, Unlock = 8 },
            new RecipeSeed { Id = "bake_cake", ProductId = "cake", FactoryId = "bakery",
                Ingredients = new[] { ("wheat", 2), ("egg", 2), ("milk", 1), ("sugar", 1) }, Seconds = 1200, Xp = 14, Unlock = 10 },
            new RecipeSeed { Id = "churn_butter", ProductId = "butter", FactoryId = "creamery",
                Ingredients = new[] { ("milk", 1) }, Seconds = 480, Xp = 6, Unlock = 8 },
            new RecipeSeed { Id = "make_cheese", ProductId = "cheese", FactoryId = "creamery",
                Ingredients = new[] { ("milk", 2) }, Seconds = 900, Xp = 10, Unlock = 9 },
            new RecipeSeed { Id = "press_apple_juice", ProductId = "apple_juice", FactoryId = "juice_press",
                Ingredients = new[] { ("apple", 3) }, Seconds = 420, Xp = 6, Unlock = 9 },
            new RecipeSeed { Id = "press_cherry_juice", ProductId = "cherry_juice", FactoryId = "juice_press",
                Ingredients = new[] { ("cherry", 3), ("sugar", 1) }, Seconds = 600, Xp = 9, Unlock = 10 },
        };

        private const int DefaultFactorySlots = 3;

        private static void CreateProduction()
        {
            PlaceholderArtGenerator.EnsureFolder(PlaceholderArtGenerator.ProductsArtFolder);
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);

            var products = content.Products.Where(p => p != null).ToList();
            foreach (var s in ProductSeeds)
            {
                var path = $"{Root}/Data/Products/Product_{s.Id}.asset";
                var product = AssetDatabase.LoadAssetAtPath<ProductDefinition>(path);
                if (product == null)
                {
                    product = ScriptableObject.CreateInstance<ProductDefinition>();
                    product.EditorConfigure(s.Id, s.Name, PlaceholderArtGenerator.CreateProductIcon(s.Id, s.Style), s.SellPrice);
                    AssetDatabase.CreateAsset(product, path);
                }

                if (!products.Contains(product)) products.Add(product);
            }

            var recipes = content.Recipes.Where(r => r != null).ToList();
            var byFactory = new Dictionary<string, List<RecipeDefinition>>();
            foreach (var s in RecipeSeeds)
            {
                var path = $"{Root}/Data/Recipes/Recipe_{s.Id}.asset";
                var recipe = AssetDatabase.LoadAssetAtPath<RecipeDefinition>(path);
                if (recipe == null)
                {
                    recipe = ScriptableObject.CreateInstance<RecipeDefinition>();
                    var output = products.First(p => p.Id == s.ProductId);
                    var ingredients = s.Ingredients.Select(i =>
                    {
                        content.TryGetItem(i.item, out var item);
                        if (item == null) item = products.FirstOrDefault(p => p.Id == i.item);
                        return new Ingredient { item = item, amount = i.amount };
                    }).ToList();
                    recipe.EditorConfigure(s.Id, output, 1, ingredients, s.Seconds, s.Xp, s.Unlock);
                    AssetDatabase.CreateAsset(recipe, path);
                }

                if (!recipes.Contains(recipe)) recipes.Add(recipe);
                if (!byFactory.TryGetValue(s.FactoryId, out var list)) byFactory[s.FactoryId] = list = new List<RecipeDefinition>();
                list.Add(recipe);
            }

            content.EditorSetProduction(products, recipes);
            EditorUtility.SetDirty(content);

            // Give each seeded factory its seed recipes. Existing factories keep their recipes, order and slot count;
            // seed recipes they don't have yet (added in a later milestone) are appended.
            foreach (var pair in byFactory)
            {
                if (!content.TryGetBuilding(pair.Key, out var factory)) continue;
                if (!factory.IsFactory)
                {
                    factory.EditorConfigureFactory(pair.Value, DefaultFactorySlots);
                    EditorUtility.SetDirty(factory);
                    continue;
                }

                var merged = factory.Recipes.Where(r => r != null).ToList();
                var missing = pair.Value.Where(r => !merged.Contains(r)).ToList();
                if (missing.Count == 0) continue;
                merged.AddRange(missing);
                factory.EditorConfigureFactory(merged, factory.ProductionSlots);
                EditorUtility.SetDirty(factory);
            }
        }

        private struct TaskSeed
        {
            public string Id, Target;
            public TaskKind Kind;
            public int Amount, Unlock, Coins, Xp, Gems;
            public bool Repeatable;
            public string Material;
            public int MaterialAmount;

            public TaskSeed(string id, TaskKind kind, string target, int amount, int unlock, int coins, int xp, int gems = 0, bool repeatable = false,
                string material = null, int materialAmount = 0)
            {
                Id = id; Kind = kind; Target = target; Amount = amount; Unlock = unlock;
                Coins = coins; Xp = xp; Gems = gems; Repeatable = repeatable;
                Material = material; MaterialAmount = materialAmount;
            }
        }

        // Milestone 5 step 1. One-off guide tasks first (shown in this order), then repeatable ones. Example values.
        private static readonly TaskSeed[] TaskSeeds =
        {
            new TaskSeed("guide_harvest_wheat", TaskKind.Harvest, "wheat", 4, 1, 20, 3),
            new TaskSeed("guide_build_bakery", TaskKind.Build, "bakery", 1, 1, 40, 5),
            new TaskSeed("guide_bake_bread", TaskKind.Collect, "bread", 2, 1, 30, 4),
            new TaskSeed("guide_deliver_orders", TaskKind.Deliver, null, 2, 1, 40, 5),
            new TaskSeed("guide_build_barn", TaskKind.Build, "barn", 1, 1, 40, 5),
            new TaskSeed("guide_harvest_corn", TaskKind.Harvest, "corn", 6, 2, 30, 4),
            new TaskSeed("guide_build_flower_bed", TaskKind.Build, "flower_bed", 1, 2, 30, 4),
            new TaskSeed("guide_build_feed_mill", TaskKind.Build, "feed_mill", 1, 4, 60, 8, 1),
            new TaskSeed("guide_build_chicken_coop", TaskKind.Build, "chicken_coop", 1, 5, 60, 8, 1),
            new TaskSeed("guide_collect_eggs", TaskKind.Collect, "egg", 3, 5, 60, 6),
            new TaskSeed("guide_build_dairy_shed", TaskKind.Build, "dairy_shed", 1, 6, 80, 10, 1),
            new TaskSeed("guide_build_train_station", TaskKind.Build, "train_station", 1, 6, 80, 10, 1),
            new TaskSeed("guide_build_sugar_mill", TaskKind.Build, "sugar_mill", 1, 7, 80, 10, 1),
            new TaskSeed("guide_build_creamery", TaskKind.Build, "creamery", 1, 8, 100, 12, 1),
            new TaskSeed("guide_bake_cake", TaskKind.Collect, "cake", 1, 10, 150, 15, 2),

            new TaskSeed("harvest_wheat", TaskKind.Harvest, "wheat", 10, 1, 25, 4, repeatable: true),
            new TaskSeed("bake_bread", TaskKind.Collect, "bread", 3, 1, 35, 5, repeatable: true),
            new TaskSeed("deliver_orders", TaskKind.Deliver, null, 3, 2, 60, 6, repeatable: true),
            new TaskSeed("harvest_corn", TaskKind.Harvest, "corn", 9, 2, 35, 5, repeatable: true),
            new TaskSeed("make_chicken_feed", TaskKind.Collect, "chicken_feed", 3, 4, 45, 6, repeatable: true),
            new TaskSeed("harvest_soybean", TaskKind.Harvest, "soybean", 6, 4, 40, 5, repeatable: true),
            new TaskSeed("collect_eggs", TaskKind.Collect, "egg", 4, 5, 70, 8, repeatable: true),
            new TaskSeed("collect_milk", TaskKind.Collect, "milk", 3, 6, 100, 9, repeatable: true),
            new TaskSeed("make_sugar", TaskKind.Collect, "sugar", 2, 7, 90, 9, repeatable: true),
            new TaskSeed("bake_cookies", TaskKind.Collect, "cookies", 2, 8, 120, 10, repeatable: true),
            new TaskSeed("churn_butter", TaskKind.Collect, "butter", 2, 8, 120, 10, repeatable: true),
            new TaskSeed("make_cheese", TaskKind.Collect, "cheese", 1, 9, 120, 10, repeatable: true),

            // Milestone 5 step 3: tasks that pay building materials.
            new TaskSeed("guide_load_crates", TaskKind.LoadCrates, null, 3, 5, 60, 8, material: "planks", materialAmount: 2),
            new TaskSeed("orders_for_planks", TaskKind.Deliver, null, 2, 3, 30, 4, repeatable: true, material: "planks", materialAmount: 1),
            new TaskSeed("bread_for_nails", TaskKind.Collect, "bread", 4, 3, 30, 4, repeatable: true, material: "nails", materialAmount: 1),
            new TaskSeed("corn_for_bricks", TaskKind.Harvest, "corn", 12, 4, 30, 5, repeatable: true, material: "bricks", materialAmount: 1),
            new TaskSeed("load_crates", TaskKind.LoadCrates, null, 4, 5, 60, 8, repeatable: true, material: "bricks", materialAmount: 1),

            // Milestone 5 step 4.
            new TaskSeed("guide_buy_land", TaskKind.BuyLand, null, 1, 3, 50, 6, material: "planks", materialAmount: 1),

            // Milestone 7 step 3: the orchard.
            new TaskSeed("guide_plant_apple_tree", TaskKind.Build, "apple_tree", 1, 8, 60, 8),
            new TaskSeed("guide_build_juice_press", TaskKind.Build, "juice_press", 1, 9, 100, 12, 1),
            new TaskSeed("pick_apples", TaskKind.Harvest, "apple", 4, 8, 60, 6, repeatable: true),
            new TaskSeed("press_apple_juice", TaskKind.Collect, "apple_juice", 2, 9, 120, 10, repeatable: true),
            new TaskSeed("pick_cherries", TaskKind.Harvest, "cherry", 4, 10, 90, 8, repeatable: true),

            // Milestone 8 step 1.
            new TaskSeed("guide_build_truck_depot", TaskKind.Build, "truck_depot", 1, 11, 150, 15, 2),
        };

        private struct MaterialSeed
        {
            public string Id, Name;
            public PlaceholderArtGenerator.ProductStyle Style;
            public int SellPrice;
            public bool Tool;
            public int GemPrice;
        }

        // Milestone 5 step 3. Sell prices are low on purpose: materials are worth more when spent on land.
        private static readonly MaterialSeed[] MaterialSeeds =
        {
            new MaterialSeed { Id = "planks", Name = "Planks", Style = PlaceholderArtGenerator.ProductStyle.Planks, SellPrice = 10 },
            new MaterialSeed { Id = "bricks", Name = "Bricks", Style = PlaceholderArtGenerator.ProductStyle.Bricks, SellPrice = 14 },
            new MaterialSeed { Id = "nails", Name = "Nails", Style = PlaceholderArtGenerator.ProductStyle.Nails, SellPrice = 8 },
            // v0.44.2: expansion tools (land expansion). Gem prices are example values.
            new MaterialSeed { Id = "axe", Name = "Axe", Style = PlaceholderArtGenerator.ProductStyle.Axe, SellPrice = 12, Tool = true, GemPrice = 3 },
            new MaterialSeed { Id = "shovel", Name = "Shovel", Style = PlaceholderArtGenerator.ProductStyle.Shovel, SellPrice = 12, Tool = true, GemPrice = 3 },
            new MaterialSeed { Id = "saw", Name = "Saw", Style = PlaceholderArtGenerator.ProductStyle.Saw, SellPrice = 14, Tool = true, GemPrice = 4 },
            // v0.45.58: barn materials (owner's design: barn upgrades need materials, not only coins). Icons drawn by
            // Tools/ui/barn_material_art.py; the Style is only a stand-in if a picture is missing.
            new MaterialSeed { Id = "bolt", Name = "Bolt", Style = PlaceholderArtGenerator.ProductStyle.Nails, SellPrice = 10 },
            new MaterialSeed { Id = "hinge", Name = "Hinge", Style = PlaceholderArtGenerator.ProductStyle.Nails, SellPrice = 10 },
            new MaterialSeed { Id = "varnish", Name = "Varnish", Style = PlaceholderArtGenerator.ProductStyle.Planks, SellPrice = 12 },
        };

        private static readonly (string Id, string Name, AchievementKind Kind, int[] Goals)[] AchievementSeeds =
        {
            ("harvest_crops", "Green Fingers", AchievementKind.HarvestCrops, new[] { 50, 300, 1500 }),
            ("make_products", "Busy Workshops", AchievementKind.MakeProducts, new[] { 30, 200, 1000 }),
            ("deliver_orders", "Trusted Trader", AchievementKind.DeliverOrders, new[] { 10, 60, 250 }),
            ("load_crates", "Freight Master", AchievementKind.LoadCrates, new[] { 10, 50, 200 }),
            ("own_buildings", "Town Planner", AchievementKind.OwnBuildings, new[] { 5, 12, 25 }),
            ("buy_land", "Land Owner", AchievementKind.BuyLand, new[] { 8, 32, 80 }), // v0.43.4: plots are a quarter of the old size
            ("reach_level", "Rising Star", AchievementKind.ReachLevel, new[] { 5, 10, 15 }),
        };

        private static readonly (string Id, string Name, AchievementKind Source, float Chance, int Coins, int Gems,
            (string id, string name, PlaceholderArtGenerator.CollectibleShape shape, Color32 colour)[] Items)[] CollectionSeeds =
        {
            ("meadow_treasures", "Meadow Treasures", AchievementKind.HarvestCrops, 0.06f, 150, 3, new[]
            {
                ("lucky_clover", "Lucky Clover", PlaceholderArtGenerator.CollectibleShape.Leaf, new Color32(80, 170, 70, 255)),
                ("golden_acorn", "Golden Acorn", PlaceholderArtGenerator.CollectibleShape.Acorn, new Color32(220, 170, 50, 255)),
                ("blue_feather", "Blue Feather", PlaceholderArtGenerator.CollectibleShape.Feather, new Color32(70, 130, 220, 255)),
                ("smooth_pebble", "Smooth Pebble", PlaceholderArtGenerator.CollectibleShape.Pebble, new Color32(150, 150, 160, 255)),
                ("dewdrop_bead", "Dewdrop Bead", PlaceholderArtGenerator.CollectibleShape.Drop, new Color32(120, 210, 240, 255)),
            }),
            ("workshop_curios", "Workshop Curios", AchievementKind.MakeProducts, 0.06f, 200, 3, new[]
            {
                ("brass_cog", "Brass Cog", PlaceholderArtGenerator.CollectibleShape.Cog, new Color32(200, 160, 70, 255)),
                ("copper_button", "Copper Button", PlaceholderArtGenerator.CollectibleShape.Button, new Color32(190, 110, 60, 255)),
                ("glass_marble", "Glass Marble", PlaceholderArtGenerator.CollectibleShape.Marble, new Color32(80, 160, 230, 255)),
                ("silver_thimble", "Silver Thimble", PlaceholderArtGenerator.CollectibleShape.Thimble, new Color32(190, 195, 205, 255)),
                ("lucky_horseshoe", "Lucky Horseshoe", PlaceholderArtGenerator.CollectibleShape.Horseshoe, new Color32(120, 120, 130, 255)),
            }),
            ("market_mementos", "Market Mementos", AchievementKind.DeliverOrders, 0.2f, 250, 4, new[]
            {
                ("old_coin", "Old Coin", PlaceholderArtGenerator.CollectibleShape.Button, new Color32(225, 185, 60, 255)),
                ("postage_stamp", "Postage Stamp", PlaceholderArtGenerator.CollectibleShape.Stamp, new Color32(210, 70, 60, 255)),
                ("ribbon_bow", "Ribbon Bow", PlaceholderArtGenerator.CollectibleShape.Bow, new Color32(235, 110, 170, 255)),
                ("pocket_watch", "Pocket Watch", PlaceholderArtGenerator.CollectibleShape.Watch, new Color32(200, 200, 210, 255)),
                ("glass_star", "Glass Star", PlaceholderArtGenerator.CollectibleShape.Star, new Color32(250, 210, 70, 255)),
            }),
        };

        /// <summary>Collections (existing assets are kept as they are) with code-drawn item icons.</summary>
        private static void CreateCollections()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            PlaceholderArtGenerator.EnsureFolder(Root + "/Data/Collections");
            var list = content.Collections.Where(c => c != null).ToList();
            foreach (var seed in CollectionSeeds)
            {
                var path = $"{Root}/Data/Collections/Collection_{seed.Id}.asset";
                var def = AssetDatabase.LoadAssetAtPath<CollectionDefinition>(path);
                if (def == null)
                {
                    var items = seed.Items.Select(i => new CollectionItem
                    {
                        id = i.id, displayName = i.name, icon = PlaceholderArtGenerator.CreateCollectibleIcon(i.id, i.shape, i.colour),
                    }).ToList();
                    def = ScriptableObject.CreateInstance<CollectionDefinition>();
                    def.EditorConfigure(seed.Id, seed.Name, seed.Source, seed.Chance, items, seed.Coins, seed.Gems);
                    AssetDatabase.CreateAsset(def, path);
                }

                if (!list.Contains(def)) list.Add(def);
            }

            content.EditorSetCollections(list);
            EditorUtility.SetDirty(content);
        }

        /// <summary>Weekend events (existing assets are kept as they are). Example prizes; edit each Event asset.</summary>
        private static void CreateWeekendEvents()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            PlaceholderArtGenerator.EnsureFolder(Root + "/Data/Events");
            BuildingDefinition B(string id) => content.TryGetBuilding(id, out var b) ? b : null;
            var seeds = new[]
            {
                ("harvest_festival", "Harvest Festival", "Bring in the harvest! Every crop you harvest this weekend counts.", AchievementKind.HarvestCrops,
                    new List<EventMilestone>
                    {
                        new EventMilestone { goal = 30, coins = 150 },
                        new EventMilestone { goal = 80, gems = 3 },
                        new EventMilestone { goal = 150, coins = 100, decoration = B("scarecrow") },
                    }),
                ("market_weekend", "Market Weekend", "The town market is open! Every order you deliver this weekend counts.", AchievementKind.DeliverOrders,
                    new List<EventMilestone>
                    {
                        new EventMilestone { goal = 4, coins = 150 },
                        new EventMilestone { goal = 10, gems = 3 },
                        new EventMilestone { goal = 18, coins = 100, decoration = B("festival_lantern") },
                    }),
            };

            var list = content.WeekendEvents.Where(e => e != null).ToList();
            foreach (var (id, name, text, kind, steps) in seeds)
            {
                var path = $"{Root}/Data/Events/Event_{id}.asset";
                var def = AssetDatabase.LoadAssetAtPath<EventDefinition>(path);
                if (def == null)
                {
                    def = ScriptableObject.CreateInstance<EventDefinition>();
                    def.EditorConfigure(id, name, text, kind, steps);
                    AssetDatabase.CreateAsset(def, path);
                }

                if (!list.Contains(def)) list.Add(def);
            }

            content.EditorSetWeekendEvents(list);
            EditorUtility.SetDirty(content);
        }

        /// <summary>Gems per tier (tier 1, 2, 3). Example values; edit each Achievement asset.</summary>
        private static readonly int[] AchievementTierGems = { 2, 4, 8 };

        /// <summary>Achievement assets (existing ones are kept as they are) and their order in GameContent.</summary>
        private static void CreateAchievements()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            var list = content.Achievements.Where(a => a != null).ToList();
            foreach (var s in AchievementSeeds)
            {
                var path = $"{Root}/Data/Achievements/Achievement_{s.Id}.asset";
                var def = AssetDatabase.LoadAssetAtPath<AchievementDefinition>(path);
                if (def == null)
                {
                    def = ScriptableObject.CreateInstance<AchievementDefinition>();
                    var tiers = s.Goals.Select((g, i) => new AchievementTier { goal = g, gems = AchievementTierGems[Mathf.Min(i, AchievementTierGems.Length - 1)] }).ToList();
                    def.EditorConfigure(s.Id, s.Name, s.Kind, tiers);
                    AssetDatabase.CreateAsset(def, path);
                }

                else if (s.Kind == AchievementKind.BuyLand && def.Tiers.Count > 0 && def.Tiers[0].goal == 2)
                {
                    // v0.43.4: the old 6 × 6 plot goals (2, 8, 20) → four times as many of the smaller plots.
                    var tiers = s.Goals.Select((g, i) => new AchievementTier { goal = g, gems = i < def.Tiers.Count ? def.Tiers[i].gems : AchievementTierGems[Mathf.Min(i, AchievementTierGems.Length - 1)] }).ToList();
                    def.EditorConfigure(def.Id, def.DisplayName, def.Kind, tiers);
                    EditorUtility.SetDirty(def);
                }

                if (!list.Contains(def)) list.Add(def);
            }

            content.EditorSetAchievements(list);
            EditorUtility.SetDirty(content);
        }

        /// <summary>
        /// Daily reward calendar: five days, the last one the "main reward" (the window says so). Set up when none exists, and when it is still the old
        /// seven-day example (v0.42.0 changed the window to five days); a calendar you edited to another length is left alone.
        /// Example values; edit in GameContent → Daily reward.
        /// </summary>
        private static void ConfigureDailyRewards()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            if (content.DailyRewards.Count != 0 && content.DailyRewards.Count != 7) return;
            MaterialDefinition M(string id) => content.TryGetItem(id, out var item) ? item as MaterialDefinition : null;
            content.EditorSetDailyRewards(new List<DailyRewardEntry>
            {
                new DailyRewardEntry { coins = 50 },
                new DailyRewardEntry { coins = 80 },
                new DailyRewardEntry { coins = 60, material = M("planks"), materialAmount = 1 },
                new DailyRewardEntry { coins = 120 },
                new DailyRewardEntry { coins = 250, gems = 2, material = M("bricks"), materialAmount = 1 }, // the main reward: the chest
            });
            EditorUtility.SetDirty(content);
        }

        /// <summary>
        /// v0.44.2: expansion tools as rewards: day 3 of the daily calendar gives a shovel; the second weekend-event prize an axe and
        /// the last one a saw; every collection chest one tool (axe, shovel, saw in turn). Only where no tool is set yet.
        /// </summary>
        private static void ConfigureToolRewards()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            MaterialDefinition M(string id) => content.TryGetItem(id, out var item) ? item as MaterialDefinition : null;
            var tools = new[] { M("axe"), M("shovel"), M("saw") };
            if (tools.Any(t => t == null)) return;

            var daily = content.DailyRewards;
            if (daily.Count >= 3 && !daily.Any(d => d.material != null && d.material.IsExpansionTool))
            {
                daily[2].material = M("shovel");
                daily[2].materialAmount = 1;
                EditorUtility.SetDirty(content);
            }

            foreach (var e in content.WeekendEvents.Where(e => e != null))
            {
                var milestones = e.Milestones;
                if (milestones.Count < 2 || milestones.Any(m => m.material != null)) continue;
                milestones[1].material = M("axe");
                milestones[1].materialAmount = 1;
                milestones[milestones.Count - 1].material = M("saw");
                milestones[milestones.Count - 1].materialAmount = 1;
                EditorUtility.SetDirty(e);
            }

            int i = 0;
            foreach (var c in content.Collections.Where(c => c != null))
            {
                if (c.RewardMaterial == null)
                {
                    c.EditorSetRewardMaterial(tools[i % tools.Length], 1);
                    EditorUtility.SetDirty(c);
                }

                i++;
            }
        }

        /// <summary>v0.43.4: land plots are 3 × 3 cells (were 6 × 6); the start area (plots 4-7) covers the same cells as before (12-23).</summary>
        public const int LandPlotSize = 3;

        /// <summary>v0.44.0: people living in the Town Hall and in each Cottage (example values; edit the building assets).</summary>
        public const int TownHallResidents = 30;
        public const int CottageResidents = 20;

        /// <summary>
        /// Land plots and prices per ring. Set when none are set yet, and when the plots were still 6 × 6 (a plot is now a quarter of the
        /// ground, so prices are about a quarter, and there are twice as many rings). Example values; tune in GameContent → Land expansion.
        /// </summary>
        private static void ConfigureLand()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            if (content.LandReservedPlots.Count == 0)
            {
                content.EditorSetLandReservedPlots(new List<RectInt> { new RectInt(0, 0, 4, 12), new RectInt(4, 8, 1, 4) });
                EditorUtility.SetDirty(content);
            }

            bool resized = content.LandPlotSize != LandPlotSize;
            if (resized) content.EditorSetLandPlots(LandPlotSize, new Vector2Int(4, 4), new Vector2Int(7, 7));
            if (content.LandTiers.Count > 0 && !resized) return;
            MaterialDefinition M(string id) => content.TryGetItem(id, out var item) ? item as MaterialDefinition : null;
            MaterialCost Cost(string id, int amount) => new MaterialCost { material = M(id), amount = amount };
            content.EditorSetLandTiers(new List<LandTier>
            {
                new LandTier { unlockLevel = 3, coins = 100, clearXp = 5, materials = new List<MaterialCost> { Cost("planks", 1) } },               // ring 1
                new LandTier { unlockLevel = 3, coins = 120, clearXp = 6, materials = new List<MaterialCost> { Cost("nails", 1) } },                // ring 2
                new LandTier { unlockLevel = 9, coins = 300, clearXp = 10, materials = new List<MaterialCost> { Cost("planks", 1), Cost("bricks", 1) } }, // ring 3
                new LandTier { unlockLevel = 9, coins = 320, clearXp = 12, materials = new List<MaterialCost> { Cost("bricks", 1), Cost("nails", 1) } },  // ring 4 and beyond
            });
            EditorUtility.SetDirty(content);
        }

        private static void CreateMaterials()
        {
            PlaceholderArtGenerator.EnsureFolder(PlaceholderArtGenerator.MaterialsArtFolder);
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            var materials = content.Materials.Where(m => m != null).ToList();
            foreach (var s in MaterialSeeds)
            {
                var path = $"{Root}/Data/Materials/Material_{s.Id}.asset";
                var material = AssetDatabase.LoadAssetAtPath<MaterialDefinition>(path);
                if (material == null)
                {
                    material = ScriptableObject.CreateInstance<MaterialDefinition>();
                    material.EditorConfigure(s.Id, s.Name, PlaceholderArtGenerator.CreateMaterialIcon(s.Id, s.Style), s.SellPrice);
                    AssetDatabase.CreateAsset(material, path);
                }

                var icon = PlaceholderArtGenerator.CreateMaterialIcon(s.Id, s.Style); // redraws a missing icon (kept when it exists)
                if (material.Icon == null && icon != null)
                {
                    material.EditorConfigure(material.Id, material.DisplayName, icon, material.SellPrice);
                    EditorUtility.SetDirty(material);
                }
                if (s.Tool && !material.IsExpansionTool)
                {
                    material.EditorSetTool(true, s.GemPrice);
                    EditorUtility.SetDirty(material);
                }

                if (!materials.Contains(material)) materials.Add(material);
            }

            content.EditorSetMaterials(materials);
            EditorUtility.SetDirty(content);
        }

        /// <summary>Creates missing task assets and appends them to GameContent (keeps existing ones and their order).</summary>
        private static void CreateTasks()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            var tasks = content.Tasks.Where(t => t != null).ToList();
            foreach (var s in TaskSeeds)
            {
                var path = $"{Root}/Data/Tasks/Task_{s.Id}.asset";
                var task = AssetDatabase.LoadAssetAtPath<TaskDefinition>(path);
                if (task == null)
                {
                    ItemDefinition item = null;
                    BuildingDefinition building = null;
                    if (s.Kind == TaskKind.Build) content.TryGetBuilding(s.Target, out building);
                    else if (s.Target != null) content.TryGetItem(s.Target, out item);
                    if (s.Target != null && item == null && building == null)
                    {
                        Debug.LogError($"[Setup] Task {s.Id}: unknown target '{s.Target}'");
                        continue;
                    }

                    task = ScriptableObject.CreateInstance<TaskDefinition>();
                    task.EditorConfigure(s.Id, s.Kind, item, building, s.Amount, s.Unlock, s.Repeatable, s.Coins, s.Xp, s.Gems);
                    if (s.Material != null && content.TryGetItem(s.Material, out var reward) && reward is MaterialDefinition material)
                        task.EditorSetMaterialReward(material, s.MaterialAmount);
                    AssetDatabase.CreateAsset(task, path);
                }

                if (!tasks.Contains(task)) tasks.Add(task);
            }

            content.EditorSetTasks(tasks);
            EditorUtility.SetDirty(content);
        }

        private static void CreateCrops()
        {
            var crops = new List<CropDefinition>();
            foreach (var s in CropSeeds)
            {
                var path = $"{Root}/Data/Crops/Crop_{s.Id}.asset";
                var crop = AssetDatabase.LoadAssetAtPath<CropDefinition>(path);
                if (crop == null)
                {
                    crop = ScriptableObject.CreateInstance<CropDefinition>();
                    var stages = s.Tree != null
                        ? PlaceholderArtGenerator.CreateFruitStages(s.Id, s.Tree.Value)
                        : PlaceholderArtGenerator.CreateCropStages(s.Id, s.Style);
                    // Field crops: pictures 4 and 5 are made of separate plants that move in the wind (v0.45.43).
                    var grown = AssetDatabase.LoadAssetAtPath<Sprite>(CropPlantSprites.PathFor(s.Id, 4));
                    var ripe = AssetDatabase.LoadAssetAtPath<Sprite>(CropPlantSprites.PathFor(s.Id, 5));
                    bool sways = grown != null && ripe != null;
                    if (sways) stages = new[] { stages[0], stages[1], stages[2], grown, ripe };
                    crop.EditorConfigure(s.Id, s.Name, stages, s.GrowSeconds, s.Yield, s.SeedCost, s.Xp, s.Unlock, s.SellPrice, s.NearlyRipeSeconds, sways);
                    if (s.Tree != null) crop.EditorConfigureTreeFruit(PlaceholderArtGenerator.CreateProductIcon(s.Id, s.Icon));
                    AssetDatabase.CreateAsset(crop, path);
                }

                // v0.45.38: a drawn icon (Art/Crops/PH_Icon_<id>.png) replaces the shrunk picture of the ripe field.
                var icon = AssetDatabase.LoadAssetAtPath<Sprite>($"{Root}/Art/Crops/PH_Icon_{s.Id}.png");
                if (icon != null && crop.Icon != icon)
                {
                    crop.EditorSetIcon(icon);
                    EditorUtility.SetDirty(crop);
                }

                crops.Add(crop);
            }

            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            var merged = content.Crops.Where(c => c != null).ToList();
            foreach (var c in crops)
                if (!merged.Contains(c)) merged.Add(c);
            content.EditorSetCrops(merged);
            EditorUtility.SetDirty(content);
        }

        /// <summary>
        /// v0.27.2: storage buildings (Barn, Silo) moved from Production to Community, so the shop's Factories tab
        /// only has factories. Only changes them while they are still in Production (keeps later designer edits).
        /// </summary>
        private static void ConfigureShopCategories()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            foreach (var id in new[] { "barn", "silo" })
            {
                if (!content.TryGetBuilding(id, out var def) || def.Category != BuildingCategory.Production) continue;
                def.EditorSetCategory(BuildingCategory.Community);
                EditorUtility.SetDirty(def);
            }
        }

        /// <summary>
        /// v0.45.54: the Silo is a default building now (one in every town, like the Barn), so its "build a silo" guide task is gone.
        /// </summary>
        private static void RemoveSiloTask()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            var tasks = content.Tasks.Where(t => t != null && t.Id != DefaultSilo.TaskId).ToList();
            if (tasks.Count != content.Tasks.Count)
            {
                content.EditorSetTasks(tasks);
                EditorUtility.SetDirty(content);
            }

            AssetDatabase.DeleteAsset($"{Root}/Data/Tasks/Task_{DefaultSilo.TaskId}.asset");
        }

        /// <summary>
        /// v0.45.56 (owner's size reference): the Barn, the factories and the animal farms stand on 3 x 3 cells (were 2 x 2), so they
        /// look bigger than homes (2 x 2) and fields (1 x 1). Their pictures are refitted to the wider plot on import.
        /// Old towns: a building that no longer fits where it stood is moved to the nearest free spot when the town loads.
        /// </summary>
        /// <summary>v0.45.58: barn upgrades need Bolts, Hinges and Varnish as well as coins, go up to level 50 and add more space as they go.</summary>
        /// Low levels ask for the first two; one more kind joins every 5 levels (Varnish, then Planks, then Bricks).
        public static readonly string[] BarnMaterials = { "bolt", "hinge", "varnish", "planks", "bricks" };

        private static void ConfigureBarnUpgrades()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            var materials = BarnMaterials.Select(id => content.Materials.FirstOrDefault(m => m != null && m.Id == id)).Where(m => m != null).ToList();
            if (materials.Count == 0 || (content.StorageUpgradeMaterials.Count == materials.Count && content.StorageExpansionMaxLevel == 50)) return;
            content.EditorConfigureStorageUpgrades(50, 10, 5, materials, 1, 5);
            EditorUtility.SetDirty(content);
        }

        /// <summary>v0.45.59 (owner): a home and a field are 1 x 1; the Town Hall (four homes) and the Dairy Shed are 2 x 2.</summary>
        public static readonly (string id, int size)[] OwnerSizes = { ("cottage", 1), ("field", 1), ("town_hall", 2), ("dairy_shed", 2),
            // v0.45.60 (owner): factories and the other farm buildings are 2 x 2 too (the Town Hall's size); the Barn stays 3 x 3.
            ("bakery", 2), ("feed_mill", 2), ("sugar_mill", 2), ("creamery", 2), ("chicken_coop", 2), ("truck_depot", 2), ("juice_press", 2) };

        public static readonly string[] BigBuildings = { "barn" }; // v0.45.60: only the Barn stays 3 x 3

        private static void ConfigureBigBuildings()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            foreach (var id in BigBuildings)
            {
                if (!content.TryGetBuilding(id, out var def) || (def.FootprintSize.X == 3 && def.FootprintSize.Y == 3)) continue;
                def.EditorConfigure(def.Id, def.DisplayName, def.Category, def.Sprite, new Vector2Int(3, 3), def.UnlockLevel, def.CoinCost,
                    def.Removable, def.MaxCount);
                EditorUtility.SetDirty(def);
            }

            foreach (var (id, size) in OwnerSizes)
            {
                if (!content.TryGetBuilding(id, out var def) || (def.FootprintSize.X == size && def.FootprintSize.Y == size)) continue;
                def.EditorConfigure(def.Id, def.DisplayName, def.Category, def.Sprite, new Vector2Int(size, size), def.UnlockLevel, def.CoinCost,
                    def.Removable, def.MaxCount);
                EditorUtility.SetDirty(def);
            }
        }

        /// <summary>Links each fruit tree to its fruit (only when not set yet).</summary>
        private static void ConfigureOrchard()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            foreach (var s in Seeds.Where(s => s.Fruit != null))
            {
                if (!content.TryGetBuilding(s.Id, out var tree) || tree.IsFruitTree) continue;
                if (!content.TryGetCrop(s.Fruit, out var fruit))
                {
                    Debug.LogError($"[Setup] {s.Id}: unknown fruit '{s.Fruit}'");
                    continue;
                }

                tree.EditorSetFruit(fruit);
                EditorUtility.SetDirty(tree);
            }
        }

        public const string AdsConfigPath = Root + "/ScriptableObjects/AdsConfig.asset";

        /// <summary>Generates placeholder sounds + music (if missing) and links the SoundLibrary from GameContent.</summary>
        /// <summary>
        /// Imports TextMeshPro's essential resources (settings, shaders, default font) once. They ship inside the
        /// UI package (com.unity.ugui) already in the project, so no new package is added.
        /// </summary>
        private static void EnsureTextMeshPro()
        {
            if (AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(UIFontAssetPath) != null) return;
            string package = System.IO.Path.GetFullPath(TmpEssentialsPackage);
            if (!System.IO.File.Exists(package)) throw new InvalidOperationException($"TMP essentials not found at {package}");
            // Package import finishes after this method returns, so setup has to run again afterwards.
            // Command line alternative: Unity.exe -batchmode -quit -projectPath . -importPackage "<that package>"
            AssetDatabase.ImportPackage(package, false);
            throw new InvalidOperationException("Importing TextMeshPro essential resources now. Run setup again once the import has finished.");
        }

        /// <summary>
        /// Working animations (v0.37.0), measured on the current AI art (0-1 from the sprite's bottom-left). Re-measure if
        /// the art changes. These are the source of truth: setup writes them every run.
        /// </summary>
        private static readonly Dictionary<string, WorkingAnimation> WorkingAnimations = new Dictionary<string, WorkingAnimation>
        {
            {
                // 2027-01-01: Feed Mill V4 art (blue barn, grain grinder with a chute into a sack, white silo; rotates by mirroring).
                "feed_mill", new WorkingAnimation
                {
                    enabled = true,
                    sleepPoint = new Vector2(0.57f, 0.84f),     // the roof vent
                    streamPoint = new Vector2(0.675f, 0.352f),  // the end of the grinder's chute
                    streamFall = 0.03f,                         // into the open sack
                    streamColor = new Color(1f, 0.82f, 0.4f),
                    dustPoint = new Vector2(0.685f, 0.34f),     // the sack's mouth
                    dustColor = new Color(0.98f, 0.9f, 0.62f, 0.7f),
                    rumble = 0f,
                }
            },
            // v0.38.0: the other production buildings.
            {
                "bakery", new WorkingAnimation
                {
                    enabled = true,
                    sleepPoint = new Vector2(0.35f, 0.47f),     // above the door
                    dustPoint = new Vector2(0.72f, 0.34f),      // warm steam from the display
                    dustColor = new Color(1f, 0.98f, 0.94f, 0.75f),
                    rumble = 0f,
                }
            },
            {
                "sugar_mill", new WorkingAnimation
                {
                    enabled = true,
                    sleepPoint = new Vector2(0.36f, 0.50f),     // above the press
                    streamPoint = new Vector2(0.335f, 0.245f),  // the spout
                    streamFall = 0.12f,                         // into the bucket
                    streamColor = new Color(0.98f, 0.94f, 0.78f),
                    dustPoint = new Vector2(0.80f, 0.14f),      // splashes under the water wheel
                    dustColor = new Color(0.78f, 0.92f, 1f, 0.7f),
                    rumble = 0f,
                }
            },
            {
                "creamery", new WorkingAnimation
                {
                    enabled = true,
                    sleepPoint = new Vector2(0.32f, 0.53f),     // above the arch
                    dustPoint = new Vector2(0.425f, 0.48f),     // the butter churn
                    dustColor = new Color(1f, 0.99f, 0.92f, 0.8f),
                    rumble = 0f,
                }
            },
            {
                "juice_press", new WorkingAnimation
                {
                    enabled = true,
                    sleepPoint = new Vector2(0.55f, 0.50f),     // above the door
                    streamPoint = new Vector2(0.19f, 0.30f),    // the barrel tap
                    streamFall = 0.08f,                         // into the bottle
                    streamColor = new Color(0.86f, 0.12f, 0.16f),
                    rumble = 0f,
                }
            },
            {
                "chicken_coop", new WorkingAnimation
                {
                    enabled = true,
                    sleepPoint = new Vector2(0.41f, 0.55f),     // the coop door
                    streamPoint = new Vector2(0.225f, 0.37f),   // the feeder
                    streamFall = 0.05f,
                    streamColor = new Color(1f, 0.82f, 0.3f),
                    rumble = 0f,
                }
            },
            {
                "dairy_shed", new WorkingAnimation
                {
                    enabled = true,
                    sleepPoint = new Vector2(0.27f, 0.52f),     // above the stable door
                    dustPoint = new Vector2(0.40f, 0.18f),      // hay at the trough
                    dustColor = new Color(0.96f, 0.86f, 0.42f, 0.65f),
                    rumble = 0f,
                }
            },
        };

        private static void ConfigureWorkingAnimations()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            foreach (var pair in WorkingAnimations)
            {
                if (!content.TryGetBuilding(pair.Key, out var def)) continue;
                def.EditorSetWorking(pair.Value);
                EditorUtility.SetDirty(def);
            }
        }

        /// <summary>Sets the chimney points above on their factories (the list is the source of truth: re-measure after new art).</summary>
        private static void ConfigureChimneys()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            foreach (var pair in ChimneyPoints)
            {
                if (!content.TryGetBuilding(pair.Key, out var def) || def.ChimneyPoint == pair.Value) continue;
                def.EditorSetChimney(pair.Value);
                EditorUtility.SetDirty(def);
            }
        }

        /// <summary>Material for the selection outline (flat-colour sprite silhouette), created once.</summary>
        private static void ConfigureEffects()
        {
            CreateFontOutlineMaterial();
            ConfigureChimneys();
            ConfigureWorkingAnimations();
            if (AssetDatabase.LoadAssetAtPath<Material>(SwayMaterialPath) == null)
            {
                var sway = AssetDatabase.LoadAssetAtPath<Shader>(SwayShaderPath);
                if (sway != null) AssetDatabase.CreateAsset(new Material(sway) { name = "CropSway" }, SwayMaterialPath);
                else Debug.LogError($"[Setup] Missing shader {SwayShaderPath}");
            }

            // v0.45.36: grey icons for crops of the next level in the crop bar.
            if (AssetDatabase.LoadAssetAtPath<Material>(UIGrayscaleMaterialPath) == null)
            {
                var grey = AssetDatabase.LoadAssetAtPath<Shader>(UIGrayscaleShaderPath);
                if (grey != null) AssetDatabase.CreateAsset(new Material(grey) { name = "UIGrayscale" }, UIGrayscaleMaterialPath);
                else Debug.LogError($"[Setup] Missing shader {UIGrayscaleShaderPath}");
            }

            if (AssetDatabase.LoadAssetAtPath<Material>(SilhouetteMaterialPath) != null) return;
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(SilhouetteShaderPath);
            if (shader == null)
            {
                Debug.LogError($"[Setup] Missing shader {SilhouetteShaderPath}");
                return;
            }

            AssetDatabase.CreateAsset(new Material(shader) { name = "SpriteSilhouette" }, SilhouetteMaterialPath);
        }

        /// <summary>
        /// Outline + soft shadow variant of the UI font material, for text drawn over the world ("+2 Wheat").
        /// The mobile TMP shader only draws outlines/underlays when their keywords are on, so it's a separate preset.
        /// </summary>
        /// <summary>
        /// TextMeshPro font asset for the game font (created once from the .ttf). Dynamic, with the basic Latin
        /// characters already in the atlas; LiberationSans is the fallback for anything Fredoka doesn't have.
        /// </summary>
        private static void EnsureGameFont()
        {
            if (AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(GameFontAssetPath) != null) return;
            var font = AssetDatabase.LoadAssetAtPath<Font>(GameFontPath);
            if (font == null) return; // no game font: UI keeps LiberationSans

            var asset = TMPro.TMP_FontAsset.CreateFontAsset(font, 90, 9, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 1024, 1024,
                TMPro.AtlasPopulationMode.Dynamic, true);
            asset.name = "Fredoka-SemiBold SDF";
            AssetDatabase.CreateAsset(asset, GameFontAssetPath);
            asset.atlasTextures[0].name = asset.name + " Atlas";
            AssetDatabase.AddObjectToAsset(asset.atlasTextures[0], asset);
            asset.material.name = asset.name + " Material";
            AssetDatabase.AddObjectToAsset(asset.material, asset);

            var chars = new System.Text.StringBuilder();
            for (char c = ' '; c <= '~'; c++) chars.Append(c);
            chars.Append("·×–—…é");
            asset.TryAddCharacters(chars.ToString());

            var fallback = AssetDatabase.LoadAssetAtPath<TMPro.TMP_FontAsset>(UIFontAssetPath);
            if (fallback != null) asset.fallbackFontAssetTable = new List<TMPro.TMP_FontAsset> { fallback };
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
        }

        private static void CreateFontOutlineMaterial()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(UIFontOutlineMaterialPath) != null) return;
            var font = EditorUtil.UIFontAsset;
            if (font == null || font.material == null) return;

            var mat = new Material(font.material) { name = "UIFont Outline" };
            mat.EnableKeyword("OUTLINE_ON");
            mat.EnableKeyword("UNDERLAY_ON");
            mat.SetFloat("_FaceDilate", 0.2f);
            mat.SetFloat("_OutlineWidth", 0.25f);
            mat.SetColor("_OutlineColor", new Color(0.22f, 0.13f, 0.06f, 1f));
            mat.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.45f));
            mat.SetFloat("_UnderlayOffsetX", 0.3f);
            mat.SetFloat("_UnderlayOffsetY", -0.6f);
            mat.SetFloat("_UnderlaySoftness", 0.15f);
            AssetDatabase.CreateAsset(mat, UIFontOutlineMaterialPath);
        }

        private static void ConfigureAudio()
        {
            var library = PlaceholderAudioGenerator.CreateLibrary();
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            var so = new SerializedObject(content);
            var prop = so.FindProperty("soundLibrary");
            if (prop.objectReferenceValue == null)
            {
                prop.objectReferenceValue = library;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        /// <summary>
        /// Creates AdsConfig (test ad units), links it from GameContent, and puts Google's TEST app id into the
        /// Google Mobile Ads settings if none is set yet. Replace both with your real ids before release.
        /// </summary>
        private static void ConfigureAds()
        {
            var config = AssetDatabase.LoadAssetAtPath<AdsConfig>(AdsConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<AdsConfig>();
                AssetDatabase.CreateAsset(config, AdsConfigPath);
            }

            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            var so = new SerializedObject(content);
            var prop = so.FindProperty("adsConfig");
            if (prop.objectReferenceValue == null)
            {
                prop.objectReferenceValue = config;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            var settingsType = Type.GetType("GoogleMobileAds.Editor.GoogleMobileAdsSettings, GoogleMobileAds.Editor");
            var load = settingsType?.GetMethod("LoadInstance",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            if (load == null)
            {
                Debug.LogWarning("[ProjectSetup] Google Mobile Ads plugin not found; set the AdMob app id manually.");
                return;
            }

            var settings = (UnityEngine.Object)load.Invoke(null, null);
            var settingsSo = new SerializedObject(settings);
            var appId = settingsSo.FindProperty("adMobAndroidAppId");
            if (appId != null && string.IsNullOrWhiteSpace(appId.stringValue))
            {
                appId.stringValue = AdsConfig.GoogleTestAppIdAndroid;
                settingsSo.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(settings);
                Debug.Log("[ProjectSetup] AdMob Android app id set to Google's TEST id.");
            }
        }

        private static BuildingView CreateBuildingPrefab()
        {
            var path = BuildingPrefabPath;
            var existing = AssetDatabase.LoadAssetAtPath<BuildingView>(path);
            if (existing != null) return existing;

            var go = new GameObject("BuildingView");
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = SortingLayers.Objects;
            sr.spriteSortPoint = SpriteSortPoint.Pivot;
            var view = go.AddComponent<BuildingView>();
            EditorUtil.Wire(view, ("spriteRenderer", sr));
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            UnityEngine.Object.DestroyImmediate(go);
            return prefab.GetComponent<BuildingView>();
        }

        private static void ConfigureBuildScenes()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(SceneBuilder.BootPath, true),
                new EditorBuildSettingsScene(SceneBuilder.TownPath, true),
            };
        }
    }
}
