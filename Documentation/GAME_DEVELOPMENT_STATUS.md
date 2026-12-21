# GAME_DEVELOPMENT_STATUS.md: Greenly (code name TownBuilder)

**Technical and functional handover document**

* **Audit date:** 2026-12-04.
* **Project root:** `D:\01-Projects\05-Township\TownBuilder`.
* **Git:** repository `Pandian47/township`, branch `main`, 112 commits.
* **Paths:** relative to the project root. Paths starting `Scripts/`, `Editor/`, `Data/`, `Tests/` or `Art/` are under `Assets/_Game/`.

This is a **read-only audit**. No game code, data, scene or setting was changed to write it.
Values were read from the actual project files: C# source, ScriptableObject `.asset` YAML, `.meta` import settings, `ProjectSettings`, test result XML and `git log`/`git status`.

Every statement is one of the following:

* **Verified**: read from code or data in the project.
* **Documented**: taken from the project's own docs and not checked against code. These are flagged.
* **Not verified / Unknown**: could not be confirmed from files.
* **Observation**: an inference by the auditor. These are flagged.

Where a doc disagrees with the data, the **data wins**, and the conflict is listed in §17.

---

## 1. Project Overview

| Item | Value | Source |
|---|---|---|
| Game name | **Greenly** ("Farm & Town" subtitle). Code name / namespace **TownBuilder**. Renamed at v0.45.4. | `ProjectSettings/ProjectSettings.asset` (productName), main menu in `Editor/SceneBuilder.cs` |
| Concept | Original 2D isometric farming and town-building game. Grow crops, process them in factories, fill orders, train crates and truck loads, expand land, and grow a town. Offline-first, single player. | `CLAUDE.md`, `Documentation/GameDesign.md` |
| Genre | Casual farming / town-builder simulation (mobile) | `GameDesign.md` |
| Target platform | **Android**, landscape. Editor (Windows) for development. | `ProjectSettings`, `AndroidRelease.md` |
| Application id | `com.pandian47.townbuilder` | `ProjectSettings.asset` |
| Version | Working tree **0.45.20 (Android code 72)**. HEAD commit `9948cc2` still holds 0.45.16 (71); the bump to 0.45.20/72 is staged but not committed. Code for v0.45.21–v0.45.23 is present (staged, uncommitted) without a version bump. | `ProjectSettings.asset`, `git diff --cached` |
| Latest APK | `Builds/Android/Greenly-0.45.20-72.apk` (55,459,859 bytes). It does **not** include v0.45.21–23. | `Builds/Android` |
| Engine | **Unity 6000.6.8f1**, C#, **URP 2D** 17.6.0, **Input System** 1.20.1, uGUI 2.6.0 + **TextMeshPro**, ScriptableObjects, offline JSON saves | `Packages/manifest.json`, `CLAUDE.md` |
| Android build | IL2CPP, ARM64 only, min SDK 26, target SDK automatic, .NET Standard 2.1 | `ProjectSettings.asset` |
| Code size | 304 `.cs` files, ~50.5k lines: Runtime+Domain 178 files / 24.5k lines (Domain 40 / 4.4k), Editor 20 / 14.2k, tests 106 / 11.7k | file count |
| Tests | **331 EditMode + 120 PlayMode, all passing** (2026-12-04 run) | `Logs/TestResults-EditMode.xml`, `Logs/TestResults-PlayMode.xml` |
| Owner | A React/TypeScript developer who is new to Unity. The AI agent works under `CLAUDE.md` rules. | `CLAUDE.md` |

### Overall development status

The game is a **feature-rich, playable, single-player offline prototype or early beta**. These systems are implemented and covered by automated tests:

* farming and orchard;
* 7 factories with 13 recipes;
* barn and storage;
* orders, train, delivery truck;
* levels, land expansion with clearing timers, population, happiness;
* tasks, daily reward, achievements, collections, weekend events, seasons;
* road and landscape painting;
* settings, loading screen.

Gaps:

* **No device performance measurements.**
* **Every manual device checklist in the roadmap is unticked.**
* No backend, cloud save, IAP or push notifications.
* Ads are built but switched off.
* No release has gone to Google Play; every item in the release checklist is open.

### Current gameplay loop (verified from code)

1. Plant crops on fields (coins for seeds). They grow on UTC timers.
2. Harvest them into the shared barn, earning XP.
3. Queue recipes in factories. Ingredients are taken at once, and production runs on UTC timers, offline too.
4. Collect the products, earning XP.
5. Spend items on:
   * the **order board** (3 orders), for coins and XP;
   * **train crates** (6 crates, 30-minute trip), for coins, XP and sometimes materials or expansion tools;
   * **truck loads** (from level 11), for coins, XP and materials;
   * or **sell** them in the barn.
6. Coins and tools buy buildings, barn upgrades, factory slots and land plots. Land plots then clear on a timer.
7. Level-ups (XP table) unlock crops, recipes and buildings and pay coins and 1 gem.
8. Meta layer: guide tasks, daily reward, achievements, collections, weekend events, seasonal decorations. Homes earn coins boosted by happiness from nearby decorations.

---

## 2. Technical Architecture

### 2.1 Layering rules (from `CLAUDE.md` and Architecture.md, verified in the asmdefs)

* **Domain** (`Scripts/Domain`, asmdef `TownBuilder.Domain`, `noEngineReferences: true`) holds the pure C# game rules, covered by EditMode tests.
* **Runtime** (`Scripts/*`, asmdef `TownBuilder.Runtime`) holds MonoBehaviours that adapt Domain rules to Unity.
* **Content** is ScriptableObject definitions with a permanent string `id`, registered in `ScriptableObjects/GameContent.asset`.
* **Save** goes through `SaveData` DTOs. Renaming or removing a field needs `SaveMigrator.CurrentVersion++` and a migration.
* **Timers** store UTC timestamps from `IClock`, never countdowns.
* There are **no manager singletons**. `GameRoot` is the only global, and dependencies are passed through `Initialize(...)` or serialized references.
* **Scenes are generated by code** (`Editor/SceneBuilder.cs`). Hand edits to the scenes are lost on rebuild.

### 2.2 Assemblies

| asmdef | References | Notes |
|---|---|---|
| `TownBuilder.Domain` (`Scripts/Domain/`) | none | `noEngineReferences: true` |
| `TownBuilder.Runtime` (`Scripts/`) | Domain, Unity.InputSystem, UnityEngine.UI, Unity.TextMeshPro | rootNamespace `TownBuilder` |
| `TownBuilder.Editor` (`Editor/`) | Domain, Runtime, InputSystem, UI, TMP, URP Runtime, URP 2D Runtime, RP Core, 2D Sprite Editor | Editor only |
| `TownBuilder.Tests.EditMode` | Domain, Runtime, Editor, TestRunner, nunit | `UNITY_INCLUDE_TESTS` |
| `TownBuilder.Tests.PlayMode` | Domain, Runtime, TMP, InputSystem, TestRunner, nunit | `UNITY_INCLUDE_TESTS` |

### 2.3 Folder structure (`Assets/_Game`)

| Folder | Purpose |
|---|---|
| `Animations/` | **Empty.** No Animator or AnimationClip is used. |
| `Art/` | 265 PNGs (~49 MB). Subfolders: AppIcon, Buildings/{Community, Decorations, Farming, Production, Residential}, Characters (Catwalk, Dog, Texting), Collectibles, Crops, Effects, Environment (Tiles, Tiles/Roads, Tiles/TileAssets), Materials, Products, UI (Barn, Build, Daily, Hud, Loading, Production), Vehicles |
| `Audio/` | 11 synthesized placeholder clips |
| `Data/` | ScriptableObject content: Achievements 7, Buildings 31, Collections 3, Crops 6, Events 2, Materials 6, Products 13, Recipes 13, Tasks 40, Text (Credits) |
| `Editor/` | Project setup, scene builder, art generators and importers, preview capture, build tools, economy report |
| `Fonts/` | Fredoka SemiBold and its TMP SDF |
| `Materials/`, `Shaders/` | `SpriteSway` (crop wind) and `SpriteSilhouette` (outline/glow) shaders, UI font materials |
| `Prefabs/` | Buildings (`BuildingView.prefab`), Characters, Crops, UI, World |
| `Scenes/` | `Boot.unity`, `MainMenu.unity`, `Town.unity` (6.1 MB, generated) |
| `ScriptableObjects/` | `GameContent.asset` (catalogue and balance numbers), `AdsConfig.asset`, `SoundLibrary.asset` |
| `Scripts/` | Runtime: Achievements, Ads, Animation, Audio, Building, Camera, Collections, Core, Daily, Dev, Domain, Effects, Events, Factory, Farming, Grid, Input, Inventory, Land, Orders, Progression, SaveSystem, Tasks, Town, Train, Truck, UI, World. **Empty folders:** Economy, Transport, Utilities. |
| `Scripts/Domain/` | Pure rules: Achievements, Animation, Collections, Construction, Daily, Economy, Events, Farming, Grid, Inventory, Land, Loading, Orders, Production, Progression, Save, Tasks, Time, Town, Train, Truck |
| `Settings/` | `UniversalRP.asset`, `Renderer2D.asset`, volume profile |
| `Tests/EditMode` (54 files), `Tests/PlayMode` (52 files) | NUnit tests |

Outside `Assets/_Game`:

* `Documentation/` holds 15 Markdown docs, plus `Images/` and `Store/`.
* `Tools/` holds `build-aab.ps1` and `create-keystore.ps1`.
* `D:\01-Projects\05-Township\Sources` (outside the repo) holds the owner's source art.

### 2.4 Scenes and hierarchy (built by `Editor/SceneBuilder.cs`)

Build order: **Boot → Town** (v0.45.24: the MainMenu scene was removed) (`ProjectSettings/EditorBuildSettings.asset`).

* **Boot** contains:
  * MainCamera;
  * Canvas with the loading screen: picture, VideoPlayer to RenderTexture to RawImage, title, "LOADING…" and a progress bar;
  * `Bootstrapper` (`GameBootstrapper`).
* **Town**:

```
GameManagers/TownSceneController
World/
  Grid (Isometric, cellSize (1,0.5,1)) + IsoGrid
    GroundTilemap  FarmTilemap  RoadTilemap  WaterTilemap  RailTilemap  RailEndsTilemap
    TunnelRoadTilemap  OuterGroundTilemap  OuterWaysTilemap  LockedLandTilemap  PlotGridTilemap
  Buildings, Crops, Decorations, Characters/Dog
  GroundDetails, LandSigns, FootprintHighlights, GlobalLight2D
  SeasonController, StreetLife, TrainMover, LockedForest, LandCliffs, ChimneySmoke, FactoryLife, LandClearingSites
CameraRig (IsoCameraController) / MainCamera (ortho 6)
Systems/
  InputHandler (PointerInput), TownBuildingController, PlacementSystem, FarmingController, ProductionController,
  ConstructionController, TrainController, TruckController, HappinessController, LandscapeController,
  LandController, TownEffects (+SelectionOutline)
UI/Canvas (FloatingTextLayer, ClearingTimerLayer, HUD, all panels) + EventSystem
```

### 2.5 Boot flow and core managers

1. `GameBootstrapper.Start` (`Scripts/Core/GameBootstrapper.cs`) calls `GameRoot.GetOrCreate(content)`. Then `LoadingScreen.Load(Town)` loads the town asynchronously (v0.45.24; there is no main menu) and keeps the loading screen up for at least 2.5 s (`Domain/Loading/LoadingProgress`).
2. `GameRoot` (`Scripts/Core/GameRoot.cs`) is DontDestroyOnLoad with execution order −1000. It:
   * validates the content;
   * creates `JsonSaveStore(persistentDataPath/saves)` and `GameContext(content, store, SystemClock, IAdService)`;
   * adds `GameAudio`;
   * sets `targetFrameRate = 60` and `vSyncCount = 0`.

   Tests can override the save folder, clock and ad service.
3. `GameContext` (`Scripts/Core/GameContext.cs`) holds Content, Ads, Audio, SaveStore, Clock and `ActiveSave`. It provides `StartNewGame()`, `ContinueGame()` and `SaveActive()`.
4. (v0.45.24) No main menu: the Town continues the save, or starts a new town when there is none. Resetting is DEV → New town only.
5. `TownSceneController.Start` (`Scripts/World/TownSceneController.cs`, ~190-line Start) is the **composition root**. In order, it sets up:
   * the save: continue, or a new town when there is none; a save from a newer version is refused (dialog: update, Close game), an unreadable one asks before starting a new town;
   * the grid and `Town`;
   * Wallet and Progress;
   * buildings;
   * construction;
   * land plots;
   * landscape;
   * farm plots and inventory;
   * factories;
   * storage, placement, land, farming, production, progression and construction controllers;
   * population;
   * the order board and service;
   * the task board and service;
   * achievements, weekend events and collections;
   * train and train mover;
   * truck;
   * home coins and happiness;
   * seasons and street life;
   * the camera;
   * audio bridge, daily reward and HUD (14 `Initialize*` calls).

| Class | Path | Responsibility |
|---|---|---|
| `TownSceneController` | `Scripts/World/` | Composition root, owns domain objects, autosave |
| `TownBuildingController` | `Scripts/Building/` | Spawns and syncs a `BuildingView` per `PlacedBuilding` |
| `PlacementSystem` (545 lines) | `Scripts/Building/` | Tap / select / move / place / rotate / remove state machine, tap interceptors, long-press edit mode |
| `FarmingController`, `ProductionController`, `ConstructionController` | `Scripts/Farming`, `Scripts/Factory`, `Scripts/Building` | Timers, rewards, badges |
| `TrainController` + `TrainMover` (834 lines) | `Scripts/Train/` | Train rules runner and visual train |
| `TruckController` | `Scripts/Truck/` | Truck depot runner (badge only) |
| `LandController` | `Scripts/Land/` | Plots, buying, clearing, locked overlay |
| `LandscapeController` | `Scripts/World/` | Painting roads, paving and ground |
| `SeasonController` | `Scripts/World/` | Seasonal tiles, tints and particles |
| `StreetLife`, `StreetDog` | `Scripts/World/` | Rendered walkers, vehicles, dog |
| `HappinessController`, `PopulationService` | `Scripts/Town/` | Home coins, residents |
| `TownHudController` (480 lines) | `Scripts/UI/` | HUD wiring |
| `TownEffects`, `TownAudioBridge` | `Scripts/Effects/`, `Scripts/Audio/` | Turn events into visuals and sounds |
| Plain C# services | various | `OrderService`, `TaskService`, `AchievementService`, `CollectionService`, `WeekendEventService`, `DailyRewardService`, `StorageService`, `ProgressionService` |

### 2.6 Data models and ScriptableObjects

| Definition class | Path | Key fields |
|---|---|---|
| `ItemDefinition` (base) | `Scripts/Inventory/ItemDefinition.cs` | `id`, `displayName`, `icon`, `sellPrice` |
| `CropDefinition` | `Scripts/Farming/CropDefinition.cs` | `growthStages[]`, `growSeconds`, `nearlyRipeSeconds`, `harvestYield`, `seedCoinCost`, `harvestXp`, `unlockLevel`, `growsOnTree` |
| `ProductDefinition` | `Scripts/Factory/ProductDefinition.cs` | item fields |
| `MaterialDefinition` | `Scripts/Inventory/MaterialDefinition.cs` | item fields, gem price, `expansionTool` |
| `RecipeDefinition` | `Scripts/Factory/RecipeDefinition.cs` | `id`, `output`, `outputAmount`, `ingredients[]`, `durationSeconds`, `xp`, `unlockLevel` |
| `BuildingDefinition` | `Scripts/Building/BuildingDefinition.cs` | `id`, category (0 Community, 1 Residential, 2 Production, 3 Decoration, 4 Farming), footprint, `coinCost`, `buildSeconds`, `buildXp`, `unlockLevel`, `maxCount`, `removable`, `movable`, `showInShop`, `recipes[]`, `storageCapacityBonus`, `residents`, `happiness`, `fruit`, `working` (animation points), season / event flags |
| Task, Achievement, Collection, WeekendEvent definitions | `Data/Tasks`, `Data/Achievements`, `Data/Collections`, `Data/Events` | see §11 |
| `GameContent` | `Scripts/Core/GameContent.cs` → `ScriptableObjects/GameContent.asset` | All content lists plus balance: starting coins and gems, XP table, storage, train, truck, orders, tasks, land, clearing, happiness, starter buildings |
| `AdsConfig` | `ScriptableObjects/AdsConfig.asset` | ads on/off, test mode, ad rules |

### 2.7 Events and communication

* **C# events** (`event Action<…>`): 122 `public event` declarations. The main ones:
  * `Town.BuildingAdded/Moved/Removed`;
  * `PlacementSystem.StateChanged/BuildingTapped/BuildingPlaced/TownModified`;
  * `Wallet.Changed`, `PlayerProgress.Changed/LeveledUp`, `Market.Changed`, `OrderBoard.Changed`;
  * `LandPlots.PlotBought/ClearingFinished/Changed`;
  * `PointerInput.Tapped/LongPressed/LongPressProgress/ZoomRequested/PinchPanned`;
  * `TrainController.Arrived/Emerged/CrateFilled/CrateCollected/HeadingToMountain/Departed/…`;
  * `*.Rewarded`, `*.Notification` (toast text), and a `Modified` event on every service, which triggers autosave.
* **Probe callbacks** (`Func<bool>`): for example `TrainController.PlatformProbe` and `InsideMountainProbe` are set by `TrainMover`.
* **Hidden globals:** besides `GameRoot.Current`, there are the static events `AudioPreferences.Changed` and `MotionPreferences.Changed`.
* There is no message bus or event-aggregator framework.

### 2.8 State management

* Live state sits in Domain objects owned by `TownSceneController`, for example `Wallet`, `PlayerProgress`, `Inventory`, `FarmPlots`, `Factories`, `ConstructionSites`, `LandPlots`, `Train`, `DeliveryTruck`, `OrderBoard` and `TaskBoard`.
* It is mapped to and from `SaveData` by `Scripts/SaveSystem/TownSaveMapper.cs` (593 lines). Details are in §15.

### 2.9 Dependencies and packages (`Packages/manifest.json`)

| Package | Version |
|---|---|
| `com.google.ads.mobile` (OpenUPM scoped registry), with External Dependency Manager | 11.6.0 |
| `com.unity.render-pipelines.universal` | 17.6.0 |
| `com.unity.inputsystem` | 1.20.1 |
| `com.unity.ugui` | 2.6.0 |
| `com.unity.test-framework` | 1.8.0 |
| `com.unity.2d.animation` 16.0.1, `2d.aseprite` 6.0.0, `2d.sprite` 1.0.0, `2d.spriteshape` 16.0.0, `2d.tilemap` 1.0.0, `2d.tilemap.extras` 9.0.1, `2d.tooling` 4.0.1 | |
| `com.unity.ide.visualstudio` | 2.0.26 |

* The only third-party SDK is Google Mobile Ads, approved by the owner.
* There is no IAP, analytics, Firebase, notification or backend package.
* Several built-in modules (physics, ai, xr, umbra and others) appear unused. This was not verified.

---

## 3. World and Map System

| Item | Value | Source |
|---|---|---|
| Playable map | **48 × 48 cells** (`MapSizeX = 48`, `MapSize = 48`; 36 × 36 before v0.45.18–19). At runtime the bounds come from the compressed `GroundTilemap`. | `Editor/SceneBuilder.cs:27,30`, `Scripts/Grid/IsoGrid.cs` |
| Grid | Unity Isometric grid, cellSize (1, 0.5, 1) | `SceneBuilder.cs` |
| Iso axes | AxisX = (0.5, 0.25): grid +X goes up-right on screen. AxisY = (−0.5, 0.25): +Y goes up-left. **2:1 dimetric.** | `IsoGrid.cs:31,34` |
| Tile | 128 × 64 px at **128 pixels per unit**. Cell anchor = bottom corner of the diamond. | `Scripts/Core/GameConstants.cs` |
| Building art width | (w + h) × 64 px. Pivot = bottom corner of the footprint = (h/(w+h), 0). | `AssetImportGuide.md` §1 |
| Footprints | 1×1: field, fruit trees, decorations, silo. 2×2: bakery, barn, chicken coop, cottage, creamery, dairy shed, feed mill, fountain, juice press, sugar mill, truck depot. 2×3: train station. 3×3: town hall, rail mountain. | `Data/Buildings/*.asset` |
| Rotation | `PlacedBuilding.Flipped` swaps the footprint X/Y. The sprite is mirrored (`flipX` or `FlippedSprite`). | Architecture.md §6g6p |
| Sorting | Layers, back to front: Background, Ground, GroundOverlay, Default, **Objects** (pivot sort), Effects, WorldUI. Renderer2D transparency sort = Custom Axis (0,1,0). Walkers near buildings use `Domain/Grid/IsoDepth` and SortingGroups. | `ProjectSettings/TagManager.asset`, `Settings/Renderer2D.asset` |

### 3.1 Placement and collision (verified)

* `IsoGrid.Build()` marks a cell as blocked if it has no ground tile, or has a tile on a blocking tilemap (Water, Road, Rail).
* `Domain/Grid/GridOccupancy` holds the blocked set and the occupant map.
* `Town.CanPlace` (`Scripts/Domain/Town/Town.cs`) returns one of: `Valid`, `InvalidSize`, `OutOfBounds`, `BlockedTerrain`, `Overlap`, `DuplicateId`, `NotFound`, `LockedLand`.
* The land check is `Town.SetLandCheck(LandPlots.IsCellUnlocked)`: buildings may stand only on owned land.
* `maxCount` and `removable` are enforced in `PlacementSystem` (`CanBuildMore`, `RemoveSelected`).
* Landscape painting updates the blocked cells.

### 3.2 Camera (`Scripts/Camera/IsoCameraController.cs`)

| Setting | Value |
|---|---|
| Ortho size min / max / start | 1.6 / 12 (capped further by the map fit) / 6 |
| Pan clamp (v0.45.22, uncommitted) | The view centre is clamped to the land's world **bounding rectangle**, each axis separately ("straight panning", `straightMargin` 0). If the view is wider than the land, it centres. |
| Zoom-out limit | `DiamondView` (`Domain/Grid/DiamondView.cs`, grid-space) × `widestZoomShare` 0.6, with `mapInset` −2.5 |
| Smoothing | zoom 0.08, position 0.05, inertia damping 5, max inertia speed 40, `boundsPadding` 1.5; runs in `LateUpdate` |
| Input | `Scripts/Input/PointerInput.cs`: Enhanced Touch on device, mouse in the editor. Drag threshold max(8 px, 0.06 in × DPI). Long press 0.45 s. Pinch zooms around the finger centre, plus two-finger pan. Wheel step 0.1. Gestures that start over UI are ignored. Drag priority: Placement 100, Landscape 200, camera 0. |

### 3.3 Terrain, roads, railway, water

* **Roads.**
  * Painted on `RoadTilemap` with `JoinedRoadTile`, which picks one of 16 sprites from the neighbour mask. There are 4 road styles × 16 = 64 tiles, and the asphalt is drawn in code.
  * Starter roads appear only on starter land (`SceneBuilder.IsStarterRoad`). The road turn is at column 11 (`ProjectSetup.RoadTurnColumn`).
  * Roads block building. Players paint roads with the Roads & Paths tool, as a route with at most one corner.
* **Railway: three tracks.**
  * The train's track is column 9 (`ProjectSetup.RailColumn`); the extra tracks are columns 8 and 7.
  * Rails run from y 13 (`MountainPortalY`) to 47. `RailEndsTilemap` holds the drawn-only ends at y 12.
  * The **Train Station** is at (10,18), 2×3.
* **Mountain and tunnel.**
  * The mountain (`rail_mountain`, 3×3) is at origin (7,10).
  * The tunnel row is y = 11. `TunnelRoadTilemap` draws road under the bridge for x 6–10.
  * `StreetLife.passageCells` (7,11), (8,11) and (9,11) let walkers and vehicles pass under it, hidden inside the footprint.
  * The train is hidden by a SpriteMask ("PortalMask") as it enters.
* **Water.** One elliptical lake centred at (27, 8), radii 4.5 × 3.5, with sand around it (`SceneBuilder.PaintStarterMap`). Water blocks building.
* **Outer surroundings (v0.45.21–23, uncommitted).**
  * `OuterGroundTilemap` holds seasonal grass for 28 cells (`SceneBuilder.OuterMargin`) around the land: about 8,512 tiles. Roads and rails continue outward on `OuterWaysTilemap`.
  * `Scripts/World/LandCliffs.cs` places 3 rows of cliffs (`Art/Environment/PH_Cliffs.png`, drawn by `Editor/CliffArt.cs`, snow-capped in winter). Beyond the cliffs, wild trees, bushes and rocks are scattered at density 0.3 out to 28 cells.
  * Three-cell corridors stay open where roads and rails leave the map (`Scripts/Domain/Grid/LandEdge.cs`).
  * None of this is playable land.
* **Locked land** shows a cosmetic forest (`Scripts/World/LockedForest.cs`); it blocks nothing. `GroundDetails` scatters pebbles, rocks, flowers and dirt as decoration.

### 3.4 Land expansion (verified)

* **Plots.**
  * The map is split into **3 × 3-cell plots** (`landPlotSize: 3`), so 48 × 48 cells = 16 × 16 plots. GameEconomy.md still says "36×36 map / 12×12 plots"; it is stale.
  * The start area is plots (4,4)–(7,7), which is cells 12–23.
  * Reserved plots, never for sale (the railway side), are `RectInt(0,0,4,12)` and `RectInt(4,8,1,4)` in plot units.
  * **Observation:** the reserved rectangles were sized for the old 12-plot-tall map. On the 48-cell map, plot rows 12–15 of columns 0–3 are **not** reserved. Whether they can be bought next to the railway was not verified at runtime (§17).
* **Buying.**
  * A plot is for sale when it touches owned land or land being cleared. Land opens at **level 3**.
  * The price comes from `ExpansionTable.For(level)` (`Scripts/Domain/Land/ExpansionRequirements.cs`): linear interpolation between rows, clamped at both ends. The price is **frozen when the plot is first offered** (`LandSaveData.offers`).
  * Coins and tools are spent; population is only checked. Missing tools can be bought with gems: Axe 3, Shovel 3, Saw 4 (`Scripts/Land/LandController.cs`).

| Player level | Coins | Population | Axe | Shovel | Saw |
|---|---|---|---|---|---|
| 3 | 40 | 30 | 0 | 0 | 0 |
| 5 | 80 | 40 | 0 | 0 | 0 |
| 8 | 200 | 70 | 1 | 0 | 0 |
| 12 | 500 | 110 | 1 | 1 | 0 |
| 16 | 900 | 160 | 1 | 1 | 1 |
| 20 | 1,400 | 220 | 2 | 1 | 1 |
| 25 | 2,200 | 300 | 2 | 2 | 1 |
| 30 | 3,200 | 400 | 2 | 2 | 2 |
| 40 | 5,200 | 600 | 3 | 3 | 2 |
| 50 | 7,600 | 850 | 4 | 4 | 3 |
| 60 | 10,500 | 1,100 | 5 | 5 | 3 |
| 75 | 15,000 | 1,500 | 6 | 6 | 4 |
| 90 | 21,000 | 1,900 | 7 | 7 | 5 |
| 100 | 26,000 | 2,200 | 8 | 8 | 6 |

Source: `GameContent.asset → landExpansion`. The level-100 row is unreachable, because the max level is 99.

* **Ring tiers** (`landTiers`).
  * Rings 1–4 still list coins (100 / 120 / 300 / 320) and materials (Planks, Nails, Bricks).
  * Since v0.44.3, **only `clearXp` (5 for every ring) is used**. The coin and material values are not charged (`LandController.cs:156,176`).
* **Clearing timer** (`Scripts/Domain/Land/LandClearing.cs`, `GameContent → landClearing`).
  * Duration = base minutes for the player's level band, interpolated inside the band, × difficulty (Easy 1.0, Medium 1.15, Hard 1.3). It is rounded to 5 minutes, at least 5 minutes and at most 120 hours, and frozen at purchase.
  * Difficulty = a deterministic `ObstacleScore` hash + 0.12 × (ring − 1). It is Medium from 0.45 and Hard from 0.8.
  * Finish now costs **4 gems per started hour** (minimum 1).
  * States: ClearingInProgress → ClearingCompleted (waits for a tap, v0.45.2) → Unlocked.

| Levels | Base minutes | Levels | Base minutes |
|---|---|---|---|
| 1–5 | 5–20 | 41–45 | 600–840 |
| 6–10 | 20–60 | 46–50 | 840–1080 |
| 11–15 | 60–120 | 51–55 | 1080–1440 |
| 16–20 | 120–180 | 56–60 | 1440–1800 |
| 21–25 | 180–240 | 61–70 | 1800–2160 |
| 26–30 | 240–360 | 71–80 | 2160–2880 |
| 31–35 | 360–480 | 81–90 | 2880–4320 |
| 36–40 | 480–600 | 91–100 | 4320–5760 |
| | | 101–120 | 5760–7200 (unreachable) |

* **Individual tap-to-clear obstacles (trees or rocks): not implemented.** The forest is cosmetic; clearing is per plot.
* **Construction timers:** see §7.4.

---

## 4. Farming System

### 4.1 Crops (`Data/Crops/*.asset`)

| id | Name | Unlock lvl | Grow time | Seed cost | Yield | Harvest XP | Sell price / unit | Grows on |
|---|---|---|---|---|---|---|---|---|
| wheat | Wheat | 1 | 120 s (2 min) | 0 (free) | 2 | 1 | 2 | Field |
| corn | Corn | 2 | 300 s (5 min) | 3 coins | 3 | 2 | 4 | Field |
| soybean | Soybean | 4 | 480 s (8 min) | 4 coins | 3 | 2 | 6 | Field |
| sugarcane | Sugarcane | 7 | 1140 s (19 min) | 5 coins | 3 | 3 | 8 | Field |
| apple | Apple | 8 | 1800 s (30 min) | – (tree) | 2 | 3 | 18 | Apple Tree |
| cherry | Cherry | 10 | 3600 s (1 h) | – (tree) | 2 | 5 | 26 | Cherry Tree |

* **Seeds** cost coins (`seedCoinCost`). There is no seed item in the inventory.
* **Growth stages.**
  * Field crops have 5 pictures: 4 growing stages plus 1 ready (`CropDefinition.SpriteForProgress`, rule in `Domain/Farming/GrowthStages.cs`).
  * Wheat has 5 (v0.45.41): the 4th shows for the last 30 seconds (`nearlyRipeSeconds` on the crop), the 5th only when it is ready. Drawn in `Sources/wheat_stage1..5.svg`, 512 px per unit.
  * Corn has 5 (v0.45.42): four growing ones of 75 seconds each, the 5th only when it is ready (`Sources/corn_stage1..3.svg`). Pictures 4 and 5 are 9 plants in 3x3 lines.
  * Sugarcane has 5 (v0.45.47, 19 minutes): the 2nd from 13 minutes left, the 3rd from 7, the 4th for the last minute, the 5th only when it is ready. Six clumps of canes, green to golden (`Sources/sugarcane_stage1..3.svg`, `Sources/crop_plants/sugarcane_4..5.svg`).
  * Soybean has 5 (v0.45.48): four growing ones of 2 minutes each, the 5th only when it is ready. 9 bushes in 3x3 lines: sprouts, leaves, flowers with green pods, golden pods (`Sources/soybean_stage1..3.svg`, `Sources/crop_plants/soybean_4..5.svg`).
  * Pictures 4 and 5 of every field crop are sprites made of separate plants (v0.45.43, `Art/Crops/Plants/*.asset`, built by **Greenly > Art > Rebuild swaying crop sprites**, `Editor/CropPlantSprites.cs`), so each plant bends from its own root and the roots never move.
  * Trees have 2 sprites (growing, ready).
* **Animation.**
  * Full-grown field crops (ripe, and the 4th picture) sway in the wind; younger ones stand still (v0.45.41). They use the `TownBuilder/SpriteSway` shader (`Materials/CropSway.mat`). Trees do not sway.
  * There is no frame-by-frame crop animation. Visuals refresh every 0.25 s.
* **Planned crop "Carrot":** listed only in GameEconomy.md "Planned (examples)". Not implemented.

### 4.2 Planting and harvesting logic

| Layer | Class / file |
|---|---|
| Domain | `FarmPlots`, `CropState`, `PlotStage {Empty, Growing, Ready}`: `Scripts/Domain/Farming/FarmPlots.cs` |
| Adapter | `FarmingController`: `Scripts/Farming/FarmingController.cs` (`PlantResult {Planted, NotAField, NotEmpty, Locked, NotEnoughCoins}`) |
| UI | `FieldPanel`, `CropBar`, `CropButtonView` (`Scripts/UI/`) |

* **Plant:** `FarmingController.Plant(plotId, crop)` checks the following, then charges the seed coins:
  * the plot is a field;
  * the field is empty;
  * the player's level ≥ the crop's unlock level.

  Crops can be planted by tapping the crop bar or by **dragging the crop icon onto empty fields**.
* **Harvest:** `TryHarvest` needs a ready crop and room in the barn (`Inventory.CanAdd(yield)`). If the barn is full, a toast appears and the crop stays on the field. Otherwise it adds the yield and XP, raises the reward events and autosaves.

  Tapping a ready field or tree shows the sickle; **dragging the sickle** harvests every ripe field and tree the finger passes over, once per stroke (v0.45.37, `HarvestBar.cs`, `HarvestStroke.cs`). A full barn ends the stroke. Trees regrow straight away (`TryHarvestAndRegrow`).
* **Finish early:**
  * with gems: **1 gem per started minute left**, minimum 1 (`Scripts/Domain/Economy/TimeSkip.cs`);
  * or by watching a rewarded ad (ads are currently off).
* **Offline progression:**
  * `CropState` stores `PlantedAtUnixMs` (UTC) + `GrowDurationMs`, so crops grow while the app is closed.
  * A clock set backwards clamps progress to 0.
  * On load, the grow duration comes from the **current** definition, so a rebalance also affects crops already planted.

### 4.3 Field management (`Data/Buildings/Building_field.asset`)

* Fields cost **20 coins**, are 1×1, build instantly, unlock at level 1 and are limited to **12** (`maxCount`).
* `removable: 0`: fields **cannot be removed** (enforced in `PlacementSystem.RemoveSelected`; the Remove button is hidden). They **can be moved**.
* A new town starts with **3 fields**, at (21,17), (22,17) and (23,17).

---

## 5. Factory and Production System

### 5.1 Factories (`Data/Buildings/*.asset`; a building is a factory when `recipes` is non-empty)

| id | Name | Unlock lvl | Cost (coins) | Build time | Build XP | Footprint | Base slots | Recipes |
|---|---|---|---|---|---|---|---|---|
| bakery | Bakery | 1 | 450 | 120 s | 10 | 2×2 | 3 | Bread, Corn Bread, Cookies, Cake |
| feed_mill | Feed Mill | 4 | 600 | 150 s | 12 | 2×2 | 3 | Chicken Feed, Cow Feed |
| chicken_coop | Chicken Coop | 5 | 800 | 180 s | 14 | 2×2 | 3 | Egg |
| dairy_shed | Dairy Shed | 6 | 1,000 | 240 s | 18 | 2×2 | 3 | Milk |
| sugar_mill | Sugar Mill | 7 | 1,000 | 300 s | 20 | 2×2 | 3 | Sugar |
| creamery | Creamery | 8 | 1,400 | 360 s | 24 | 2×2 | 3 | Butter, Cheese |
| juice_press | Juice Press | 9 | 1,200 | 300 s | 22 | 2×2 | 3 | Apple Juice, Cherry Juice |

* Every factory costs **coins only**; there is no construction-material cost field.
* All factories are removable and movable, with no count limit.
* The **Dairy Shed is also a starter building** (v0.45.5). Its Milk recipe still unlocks at level 6, so it is idle until then (Observation).

### 5.2 Recipes (`Data/Recipes/*.asset`; all output 1 item)

| Recipe id | Product (sell price) | Factory | Inputs | Duration | XP | Unlock lvl |
|---|---|---|---|---|---|---|
| bake_bread | Bread (12) | Bakery | 2 Wheat | 180 s | 3 | 1 |
| bake_corn_bread | Corn Bread (22) | Bakery | 2 Corn + 1 Wheat | 360 s | 5 | 2 |
| bake_cookies | Cookies (62) | Bakery | 2 Wheat + 1 Sugar | 600 s | 7 | 8 |
| bake_cake | Cake (205) | Bakery | 2 Wheat + 2 Egg + 1 Milk + 1 Sugar | 1200 s | 14 | 10 |
| make_chicken_feed | Chicken Feed (16) | Feed Mill | 2 Wheat + 1 Corn | 240 s | 3 | 4 |
| make_cow_feed | Cow Feed (34) | Feed Mill | 2 Corn + 2 Soybean | 420 s | 5 | 5 |
| collect_eggs | Egg (26) | Chicken Coop | 1 Chicken Feed | 360 s | 4 | 5 |
| collect_milk | Milk (52) | Dairy Shed | 1 Cow Feed | 600 s | 6 | 6 |
| make_sugar | Sugar (40) | Sugar Mill | 3 Sugarcane | 480 s | 5 | 7 |
| churn_butter | Butter (72) | Creamery | 1 Milk | 480 s | 6 | 8 |
| make_cheese | Cheese (140) | Creamery | 2 Milk | 900 s | 10 | 9 |
| press_apple_juice | Apple Juice (80) | Juice Press | 3 Apple | 420 s | 6 | 9 |
| press_cherry_juice | Cherry Juice (150) | Juice Press | 3 Cherry + 1 Sugar | 600 s | 9 | 10 |

### 5.3 Production dependency chain

```
Wheat (Field, L1) ─┬─> Bread [Bakery]
                   ├─> Corn Bread [Bakery] <── Corn
                   ├─> Chicken Feed [Feed Mill] <── Corn ──> Egg [Chicken Coop] ─┐
                   ├─> Cookies [Bakery] <── Sugar                                │
                   └─> Cake [Bakery] <── 2 Egg + Milk + Sugar  <─────────────────┘
Corn (Field, L2) ──┬─> Corn Bread, Chicken Feed
                   └─> Cow Feed [Feed Mill] <── Soybean
Soybean (Field, L4) ─> Cow Feed ──> Milk [Dairy Shed] ─┬─> Butter [Creamery]
                                                      ├─> Cheese [Creamery] (2 Milk)
                                                      └─> Cake
Sugarcane (Field, L7) ─> Sugar [Sugar Mill] ─┬─> Cookies, Cake
                                             └─> Cherry Juice
Apple (Apple Tree, L8) ─> Apple Juice [Juice Press]
Cherry (Cherry Tree, L10) + Sugar ─> Cherry Juice [Juice Press]
```

The deepest chain is **Cake** (level 10). It needs three sub-chains: feed → egg, feed → milk, and sugarcane → sugar.

### 5.4 Queues, slots, collection (verified)

| Layer | Class / file |
|---|---|
| Domain | `ProductionJob`, `ProductionQueue`, `Factories`: `Scripts/Domain/Production/ProductionQueue.cs`. `QueueUpgrades`: `Scripts/Domain/Production/QueueUpgrades.cs` |
| Adapter | `ProductionController` (`QueueResult {Queued, NotAFactory, UnknownRecipe, Locked, QueueFull, MissingIngredients}`) |
| UI | `FactoryPanel`, `QueueSlotView`, `RecipeButtonView`, `BeltScroller` |

* **Queue order:** jobs run **one after another**. A job starts when the previous one ends, or now if the factory is idle. Times are absolute UTC, so production runs while the app is closed.
* **Slots:** 3 base slots, and **finished but uncollected jobs count against the slots**.
* **Extra slots:** the n-th extra slot costs **n × 250 coins** (250 / 500 / 750), up to **3 extra** (6 total). They are saved per building (`extraQueueSlots`), and removing the factory loses them.
* **Ingredients** are removed from the barn when the job is queued.
* **Collect:** `Collect` takes finished jobs oldest first and stops when the barn is full. Products that don't fit **stay in the queue and are not lost**. XP is granted at collection.
* **Tap behaviour:** tapping a factory with ready products collects them; otherwise it opens the window.
* **Finish early:** 1 gem per started minute of the **active** job. Later jobs move forward by the time saved.
* **Removing a factory** deletes its queue, including the ingredients already spent. There is no refund.
* **Factory upgrades: none.** There are no building levels; only extra queue slots.

### 5.5 Idle and production animation (`Scripts/Effects/FactoryLife.cs`, `ChimneySmoke.cs`, `DustPuffs.cs`)

* **Idle:** "Z" letters float up from `sleepPoint`.
* **Working:** a grain or liquid stream (coop, feed mill, juice press, sugar mill), dust puffs (bakery, creamery, dairy shed, feed mill, sugar mill), and chimney smoke (bakery, creamery, juice press, sugar mill).
* **Workers, carriers and squash-and-stretch are switched off on every factory since v0.39.1**, at the owner's request. The code still exists.
* An "item ready" icon bobs above a factory that has finished products.

---

## 6. Animal and Character Systems

### 6.1 Animals and pets

| Topic | Status | Details |
|---|---|---|
| Individual farm animals (feeding, per-animal production) | **Not implemented** | No animal classes exist. |
| Animal buildings | **Implemented as factories** | Chicken Coop: 1 Chicken Feed → 1 Egg in 6 min. Dairy Shed: 1 Cow Feed → 1 Milk in 10 min. "Feeding" = queueing the recipe. No animal sprites move. |
| Street dog | **Cosmetic** | `Scripts/World/StreetDog.cs`, rules in `Scripts/Domain/Animation/StreetRunner.cs`. It runs back and forth along one street through cell (19,16), up to 8 cells each way. It uses a 24 fps sprite sheet (`Art/Characters/Dog/dog_sheet.png`): sit → stand → run → stop → sit, drawn at scale 0.45 (SceneBuilder.DogScale; Dog > Sprite Sheet Animator > Scale), with the run speed matched to its legs (≈0.3 units/s). Not saved, no gameplay. |
| Other pets, fish, bees | **Not implemented** | |

### 6.2 NPCs, vehicles and movement (`Scripts/World/StreetLife.cs`)

| Agent | Count | Movement | Animation | Speed |
|---|---|---|---|---|
| Rendered walkers (catwalk boy C06, texting boy C07) | 1 of each | Random walk on a 4-neighbour road-cell graph, no U-turns except at dead ends (the catwalk boy plays a turn clip); walk 8–20 s, then stop 3–8 s for an activity | Mixamo renders as front/back sprite sheets, mirrored by direction, scale 0.85 | from the measured stride |
| Vehicles | 4, chosen by weight: car 3, van 2, shop van 1.5, ambulance 0.8, fire engine 0.6 | Same road graph, lane offset 0.2; front or back sprite, mirrored | Static sprites | 0.9 cells/s |
| Factory workers | 0 (switched off) | — | — | (walkSpeed 0.32 in code) |
| Clearing-site workers | per plot | Looping motion on the site | Code-driven sprites | n/a |

* **Pathfinding:** none. There is no A* or BFS; movement is a random walk on road cells. Walkers and vehicles go through the tunnel's `passageCells`.
* **Animation technique:** all code-driven sprite swapping. `Scripts/Animation/SpriteSheetAnimator.cs` with `CharacterAnimation` assets made by `Editor/CharacterSheetImporter.cs` and `SpriteSheetSlicer.cs`. **No Animator controllers or `.anim` clips** exist. There are no sprite atlases; the sheets are self-made.
* **Sync:** dog frames are matched to distance travelled (stride ≈ 9.5 atlas px per frame, steps capped at 20 ms). Rendered walkers move at the stride measured in their render, so their feet stay planted.
* **Depth:** every agent has a SortingGroup. `SortAgainstBuildings()` runs every frame using `IsoDepth.SortUp`.
* **Known character issues (code observations):**
  * walkers and vehicles don't collide with or avoid each other, so they can overlap;
  * `StreetLife.Neighbours()` allocates new collections at every cell step (garbage churn);
  * device frame-rate checks are still open.

---

## 7. Village Development

### 7.1 All 31 building definitions (`Data/Buildings/*.asset`)

"–" means the field is absent from the asset, so the C# default applies (0).

| id | Name | Category | Lvl | Coins | Build | XP | Size | Max | Residents | Happiness | Storage | Notes |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| town_hall | Town Hall | Community | 1 | 0 | instant | 0 | 3×3 | 1 | 30 | 0 | – | Starter, not removable |
| cottage | Cottage | Residential | 1 | 150 | 30 s | 5 | 2×2 | ∞ | 20 | 0 | – | Starter; the **only home type** |
| barn | Barn | Community | 1 | 300 | 60 s | 8 | 2×2 | 1 | – | 0 | +50 | Starter, not in shop, not removable, opens the barn |
| bakery | Bakery | Production | 1 | 450 | 120 s | 10 | 2×2 | ∞ | 0 | 0 | – | Factory |
| field | Field | Farming | 1 | 20 | instant | 0 | 1×1 | 12 | 0 | 0 | – | Not removable |
| tree | Tree | Decoration | 1 | 30 | instant | 0 | 1×1 | ∞ | – | 5 | – | Seasonal tints |
| landscape | Landscape | Decoration | 1 | 0 | – | – | 1×1 | – | – | 0 | – | Paint tool (ground) |
| roads_tool | Roads & Paths | Decoration | 1 | 0 | – | – | 1×1 | – | – | 0 | – | Paint tool |
| paving_tool | Paving | Decoration | 1 | 0 | – | – | 1×1 | – | – | 0 | – | Paint tool |
| rail_mountain | Mountain | Community | 1 | 0 | instant | 0 | 3×3 | 1 | – | 0 | – | Starter scenery, fixed |
| festival_lantern | Festival Lantern | Decoration | 1 | 80 | instant | 0 | 1×1 | ∞ | – | 12 | – | Event prize only |
| scarecrow | Scarecrow | Decoration | 1 | 80 | instant | 0 | 1×1 | ∞ | – | 12 | – | Event prize only |
| flower_bed | Flower Bed | Decoration | 2 | 40 | instant | 0 | 1×1 | ∞ | – | 8 | – | |
| tulip_planter | Tulip Planter | Decoration | 2 | 60 | instant | 0 | 1×1 | ∞ | – | 8 | – | Spring only |
| sunflower_patch | Sunflower Patch | Decoration | 2 | 60 | instant | 0 | 1×1 | ∞ | – | 8 | – | Summer only |
| pumpkin_pile | Pumpkin Pile | Decoration | 2 | 60 | instant | 0 | 1×1 | ∞ | – | 8 | – | Autumn only |
| snowman | Snowman | Decoration | 2 | 80 | instant | 0 | 1×1 | ∞ | – | 10 | – | Winter only |
| bench | Bench | Decoration | 3 | 60 | instant | 0 | 1×1 | ∞ | – | 6 | – | |
| silo | Silo | Community | 3 | 250 | 90 s | 6 | 1×1 | ∞ | – | – | +30 | |
| feed_mill | Feed Mill | Production | 4 | 600 | 150 s | 12 | 2×2 | ∞ | 0 | 0 | – | Factory |
| fence | Fence | Decoration | 4 | 15 | instant | 0 | 1×1 | ∞ | – | 2 | – | |
| chicken_coop | Chicken Coop | Farming | 5 | 800 | 180 s | 14 | 2×2 | ∞ | 0 | 0 | – | Factory |
| train_station | Train Station | Community | 5 | 0 | instant | 0 | 2×3 | 1 | – | – | – | Starter landmark, fixed, opens at level 5 |
| dairy_shed | Dairy Shed | Farming | 6 | 1,000 | 240 s | 18 | 2×2 | ∞ | 0 | 0 | – | Factory, also a starter |
| fountain | Fountain | Decoration | 6 | 400 | instant | 0 | 2×2 | ∞ | – | 20 | – | |
| sugar_mill | Sugar Mill | Production | 7 | 1,000 | 300 s | 20 | 2×2 | ∞ | 0 | 0 | – | Factory |
| apple_tree | Apple Tree | Farming | 8 | 250 | instant | 0 | 1×1 | 8 | – | – | – | Orchard |
| creamery | Creamery | Production | 8 | 1,400 | 360 s | 24 | 2×2 | ∞ | 0 | 0 | – | Factory |
| juice_press | Juice Press | Production | 9 | 1,200 | 300 s | 22 | 2×2 | ∞ | 0 | 0 | – | Factory |
| cherry_tree | Cherry Tree | Farming | 10 | 400 | instant | 0 | 1×1 | 8 | – | – | – | Orchard |
| truck_depot | Truck Depot | Community | 11 | 2,500 | 600 s | 30 | 2×2 | 1 | – | – | – | Delivery truck |

**Starter town** (`GameContent.asset → starterBuildings`):

| Building | Position |
|---|---|
| Town Hall | (18,18) |
| 3 Fields | (21–23,17) |
| Train Station | (10,18) |
| Mountain | (7,10) |
| Barn | (12,21) |
| Cottage | (13,17) |
| Dairy Shed | (21,13) |

Starting population: **50** (Town Hall 30 + Cottage 20).

### 7.2 Population (`Scripts/Domain/Town/Population.cs`)

* Population = the sum of `residents` over **finished** buildings. Only the Town Hall (30) and Cottages (20 each, unlimited) have residents.
* Population is a **requirement only**; it is never spent. It gates land plots (§3.4).
* There is no population growth over time. Population grows only by building Cottages.
* The walker count follows the number of homes.

### 7.3 Happiness and home income (`Scripts/Domain/Town/Happiness.cs`, `Scripts/Town/HappinessController.cs`)

* A home's happiness = the sum of `happiness` of decorations within **3 cells** (king-move distance), capped at **100**.
* Coins per hour = **4 × (1 + happiness/100)**, so at most 8.
* Coins are stored for at most **3 hours**. A collect bubble shows from 5 coins. UTC timers, so homes earn offline.

### 7.4 Construction (`Scripts/Domain/Construction/ConstructionSites.cs`, `Scripts/Building/ConstructionController.cs`)

* A building with `buildSeconds > 0` becomes a construction site with UTC start and end times. It gives no production or storage until finished, and grants `buildXp` on completion.
* Finish early with gems (1 gem per started minute) or a rewarded ad (ads currently off).
* **No construction materials** are used; buildings cost coins only.
* **No building upgrade or levelling system.** The only per-building upgrade is factory queue slots.
* **Decorations** (13 kinds including the event and seasonal ones) give happiness. The four seasonal ones are sold only in their season, and the two event-only ones appear in the shop once won.

---

## 8. Economy and Inventory

### 8.1 Currencies (`Scripts/Domain/Economy/Wallet.cs`)

| Currency | Start | Earned from | Spent on |
|---|---|---|---|
| **Coins** | **1,500** | Selling items, orders, train crates, truck loads, level-ups (100 × level), tasks, daily reward, events, collections, home income, rewarded ad (100, ads off). A material reward that doesn't fit in a full barn is paid as 2 × its sell price. | Buildings, seeds, barn expansion, factory slots, land |
| **Gems** (premium) | **20** | Level-up +1, achievement tiers 2 / 4 / 8, daily day 5 (+2), weekend-event milestone 2 (+3), collection chests 3 / 3 / 4, some guide tasks (1–2) | Skipping timers (1 gem per started minute: crops, factories, construction, truck); land clearing (4 per started hour); missing expansion tools (Axe 3, Shovel 3, Saw 4) |
| XP | 0 | Harvest, recipe collection, construction, orders (value × 0.25), train / truck (value / 4), tasks, land clearing (5) | — |

**There is no gem purchase (no IAP package) and no gem store.**

### 8.2 Barn and storage (`Scripts/Domain/Inventory/Inventory.cs`, `Scripts/Inventory/StorageService.cs`)

* **One shared storage** for crops, products and materials. The Silo is not a separate store; it only adds capacity.
* **Capacity** = 50 base + 25 × expansion level + the storage bonuses of **finished** buildings (Barn +50, each Silo +30, silos unlimited). A new town has **100**.
* **Paid expansion** (`StorageUpgrades` in `Scripts/Domain/Economy/Market.cs`): +25 per level, where level n costs **200 × n coins**, up to **10 levels**. The full run costs 11,000 coins for +250. **Coins only**; no materials.
* **When the barn is full:**
  * harvesting is blocked (the crop stays on the field);
  * factory collection stops (products stay in the queue);
  * task claims and train-crate collection that include a material are blocked;
  * daily, event and collection material rewards are paid as coins instead.
* Loading a save ignores capacity, and lowering capacity never destroys items.

### 8.3 Selling (`StorageService.Sell / SellAll` → `Market.TrySell`)

Items are sold only in the Barn window, at a fixed `sellPrice`. There is no dynamic market, no buying of items and no player trading.

| Group | Item: sell price |
|---|---|
| Crops | Wheat 2 · Corn 4 · Soybean 6 · Sugarcane 8 · Apple 18 · Cherry 26 |
| Products | Bread 12 · Chicken Feed 16 · Corn Bread 22 · Egg 26 · Cow Feed 34 · Sugar 40 · Milk 52 · Cookies 62 · Butter 72 · Apple Juice 80 · Cheese 140 · Cherry Juice 150 · Cake 205 |
| Materials | Nails 8 · Planks 10 · Axe 12 · Shovel 12 · Bricks 14 · Saw 14 |

### 8.4 Balancing formulas (verified)

| Formula | Value | Source |
|---|---|---|
| Order reward | coins = round(value × **1.6**) + **5**; XP = max(1, round(value × **0.25**)) | `Scripts/Domain/Orders/Orders.cs` (`OrderGenerator`; **hard-coded**, not in GameContent) |
| Train crate | coins = ceil(value × amount × **1.4**); XP = value × amount / 4; full train +50%; 35% chance of 1 material per crate | `GameContent.asset`, `Scripts/Domain/Train/Train.cs` |
| Truck load | coins = ceil(value × **1.6**); XP = value / 4; full truck +30%; 1 material on every load | `GameContent.asset`, `Scripts/Domain/Truck/DeliveryTruck.cs` |
| Level-up | coins = **100 × new level**; gems = **1** | `Scripts/Progression/ProgressionService.cs` |
| Skip time | 1 gem per started minute, minimum 1 | `Scripts/Domain/Economy/TimeSkip.cs` |
| Clearing skip | 4 gems per started hour, minimum 1 | `ClearingRules.GemCost` |
| Barn expansion | n × 200 coins for +25 | `Market.cs` |
| Queue slot | n × 250 coins | `QueueUpgrades.cs` |
| Land | `ExpansionTable` interpolation by level (§3.4) | `ExpansionRequirements.cs` |
| Home income | 4 × (1 + happiness/100) per hour, capped at 3 h | `Happiness.cs` |

* **Level-based cost scaling:** only for land. **Building costs are flat**: there is no scaling by how many you own and no scaling by level (`PlacementSystem.Confirm` charges the flat `CoinCost`).
* **Balance tooling:**
  * `Editor/EconomyReport.cs` writes `Documentation/EconomyReport.md`, which is currently **stale** for land prices.
  * The guard-rail tests are `Tests/EditMode/BalanceTests.cs` and `ContentEconomyTests.cs`. They check, for example:
    * processing beats selling the ingredients;
    * no recipe is more than 2× the average;
    * key buildings are affordable when they unlock;
    * a level takes 5 min to 2 h of active play.

---

## 9. Level Progression

### 9.1 XP formula (`Scripts/Domain/Progression/LevelCurve.cs`, data in `GameContent.asset`)

* `xpToNextLevel` = **[15, 30, 50, 80, 120, 170, 230, 300, 380, 470]** for levels 1–10.
* After the table: `XpToNext(L) = 470 + (L − 10) × 100` (`xpIncreaseAfterTable: 100`).
* Total XP to reach level L (L ≥ 11) = `1845 + 470·(L−11) + 50·(L−11)·(L−10)`.
* **Max level is 99.** This is the constructor default in `LevelCurve`; it is not configured in content.
* The save stores **total XP**. `PlayerProgress` raises `LeveledUp` once per level, so several levels can be gained at once.

### 9.2 Level-by-level table

* **Unlocks** are read from the `unlockLevel` fields of the building, crop and recipe assets.
* **Population limit** is not a per-level value; it is the sum of homes. The land rows show the **minimum population needed to buy land**.
* The level-up dialog lists only buildings, crops and recipes (`GameContent.UnlocksAtLevel`).

| Lvl | Total XP | XP to next | Level-up reward | New crops | New buildings | New recipes / products | Land plot price at this level | Features |
|---|---|---|---|---|---|---|---|---|
| 1 | 0 | 15 | – | Wheat | Cottage, Bakery, Field, Tree, Roads/Paving/Landscape tools (starters: Town Hall, Barn, Mountain, Station, Dairy Shed) | Bread | – | Orders (1 line), guide tasks, daily reward |
| 2 | 15 | 30 | 200 c + 1 gem | Corn | Flower Bed; seasonal decorations | Corn Bread | – | Orders up to 2 lines (`1 + level/2`) |
| 3 | 45 | 50 | 300 c + 1 gem | – | Silo, Bench | – | 40 c, pop 30 | **Land expansion** |
| 4 | 95 | 80 | 400 c + 1 gem | Soybean | Feed Mill, Fence | Chicken Feed | ~60 c, pop 35 (interpolated) | Orders up to 3 lines |
| 5 | 175 | 120 | 500 c + 1 gem | – | Chicken Coop; Train Station opens | Egg, Cow Feed | 80 c, pop 40 | **Train** |
| 6 | 295 | 170 | 600 c + 1 gem | – | Dairy Shed (shop), Fountain | Milk | interpolated | – |
| 7 | 465 | 230 | 700 c + 1 gem | Sugarcane | Sugar Mill | Sugar | interpolated | – |
| 8 | 695 | 300 | 800 c + 1 gem | Apple (tree) | Apple Tree, Creamery | Cookies, Butter | 200 c, pop 70, 1 Axe | – |
| 9 | 995 | 380 | 900 c + 1 gem | – | Juice Press | Cheese, Apple Juice | interpolated | – |
| 10 | 1,375 | 470 | 1,000 c + 1 gem | Cherry (tree) | Cherry Tree | Cake, Cherry Juice | interpolated | – |
| 11 | 1,845 | 570 | 1,100 c + 1 gem | – | Truck Depot | – | interpolated | **Delivery truck** |
| 12 | 2,415 | 670 | 1,200 c + 1 gem | – | – | – | 500 c, pop 110, Axe + Shovel | – |
| 13–15 | 3,085 / 3,855 / 4,725 | 770 / 870 / 970 | 100 × L + 1 gem | – | – | – | interpolated | – |
| 16 | 5,695 | 1,070 | 1,600 c + 1 gem | – | – | – | 900 c, pop 160, 1 of each tool | – |
| 20 | 10,575 | 1,470 | 2,000 c + 1 gem | – | – | – | 1,400 c, pop 220 | – |
| 25 | 18,925 | 1,970 | 2,500 c + 1 gem | – | – | – | 2,200 c, pop 300 | – |
| 30 | 29,775 | 2,470 | 3,000 c + 1 gem | – | – | – | 3,200 c, pop 400 | – |
| 40 | 58,975 | 3,470 | 4,000 c + 1 gem | – | – | – | 5,200 c, pop 600 | – |
| 50 | 98,175 | 4,470 | 5,000 c + 1 gem | – | – | – | 7,600 c, pop 850 | – |
| 60 | 147,375 | 5,470 | 6,000 c + 1 gem | – | – | – | 10,500 c, pop 1,100 | – |
| 75 | — | — | 7,500 c + 1 gem | – | – | – | 15,000 c, pop 1,500 | – |
| 90 | 354,975 | 8,470 | 9,000 c + 1 gem | – | – | – | 21,000 c, pop 1,900 | – |
| 99 (max) | 434,805 | – | 9,900 c + 1 gem | – | – | – | interpolated toward the level-100 row | – |

* **No content unlocks after level 11.** Only land prices change.
* "Interpolated" rows were not computed exactly here: `ExpansionTable.For(level)` interpolates linearly and rounds away from zero, so exact values need that method.
* XP totals for levels 13–99 come from the closed formula above. Level 75 was not tabulated.

---

## 10. Transportation and Order Systems

### 10.1 Order board (`Scripts/Domain/Orders/Orders.cs`, `Scripts/Orders/OrderService.cs`)

* **3 order slots** (`orderSlots`).
* **Skip:** the slot gets a new order after **60 s** (`orderSkipCooldownSeconds`).
* **Lines:** random 1..min(3, candidates, 1 + level/2), with distinct items.
* **Amount per line:** 1–2 when the unit value is ≥ 10, otherwise 1..(2 + level/2).
* **Candidates:** unlocked crops with a sell price, plus unlocked recipe outputs. The same candidate list is shared by the train and truck.
* **Deliver:** takes the items and pays coins and XP at once; the slot refills immediately.
* There is no order expiry timer.

### 10.2 Train (`Scripts/Domain/Train/Train.cs`, `Scripts/Train/TrainController.cs`, `Scripts/Train/TrainMover.cs`)

* **Opening:** the Train Station is a fixed starter landmark that opens at **level 5**.
* **Rules phases:** Loading → Away → Collecting → Turnaround. A single UTC timestamp is stored.
* **Configuration** (`GameContent.asset`):
  * 6 crates;
  * travel 1800 s (30 min);
  * turnaround 10 s;
  * coin multiplier 1.4, XP divisor 4;
  * full-train bonus 50%;
  * 35% chance of a material per crate.
* **Crate amounts:** 3–6 when the unit value is ≤ 10, 2–3 when ≤ 40, otherwise 1–2 (hard-coded in `TrainCrateGenerator`).
* **Loading:** players load crates through `TrainPanel` only while the train is standing at the platform. "Send train" pays the full-train bonus.
* **Rewards:** when the train returns, the player collects the reward (coins, XP, materials or tools).
* **Visual train** (`TrainMover`, 834 lines, 12-state machine).
  * It runs on column 9 and stops at y 17, with the tunnel portal at y 13 and the map end at y 48. It accelerates and brakes.
  * Scene values: departure speed 2.5, arrival speed 2, wagon spacing 0.82, return-wagon spacing 0.8, tunnel wait 2 s.
  * Engine art is v2 front and back, `EngineScale` 0.58.
  * On the way back the train uses **open yellow wagons** (`Art/Vehicles/PH_Vehicle_wagon_return.png`), each showing its reward icon until collected (v0.45.20).
* **Tunnel:** the train drives into the mountain wagon by wagon (masked by a SpriteMask), waits 2 s, and the next train comes out. The next train arrives only when it is due **and** the previous one is inside the mountain.

### 10.3 Delivery truck (`Scripts/Domain/Truck/DeliveryTruck.cs`, `Scripts/Truck/TruckController.cs`)

* **Opening:** the Truck Depot opens at level 11. It costs 2,500 coins, takes 600 s to build, and only one can be built.
* **Loads:** 3 loads of 2 lines each. Amounts are 5–8 / 3–5 / 2–3 by unit value (hard-coded). Every load includes 1 material.
* **Trip:** 3600 s. Reward: coins × 1.6, XP ÷ 4, +30% for a full truck.
* **States:** AtDepot and Away. "Call back" uses gems or an ad.
* **No moving truck is drawn in the world.** The depot shows only a badge.

### 10.4 Other transport

* **Street vehicles** (4, cosmetic): see §6.2.
* **Construction material rewards:** Planks, Bricks and Nails come from train crates, truck loads, tasks and daily day 5. **They currently have no spending sink** (§17).
* There are no boats, planes or helicopters.

---

## 11. Additional Gameplay Features

| Feature | Status | Details / source |
|---|---|---|
| Daily bonus | **Implemented** | `Domain/Daily/DailyRewardTrack.cs`, `Daily/DailyRewardService.cs`, `UI/DailyRewardDialog.cs`. 5-day calendar: day 1 50c; day 2 80c; day 3 60c + 1 Shovel; day 4 120c; day 5 250c + 2 gems + 1 Bricks. One claim per local day; missing a day resets to day 1. Opens by itself. |
| Achievements | **Implemented** (7) | `Data/Achievements`. 3 tiers each paying 2 / 4 / 8 gems: Green Fingers (crops 50/300/1500), Busy Workshops (products 30/200/1000), Trusted Trader (orders 10/60/250), Freight Master (crates 10/50/200), Town Planner (buildings 5/12/25), Land Owner (plots 8/32/80), Rising Star (level 5/10/15) |
| Collections | **Implemented** (3) | `Data/Collections`. Sets of 5 items, repeatable. Meadow Treasures (harvest, 6%) → 150c + 3 gems + Axe. Workshop Curios (products, 6%) → 200c + 3 gems + Shovel. Market Mementos (orders, 20%) → 250c + 4 gems + Saw |
| Events | **Implemented** (2 weekend events) | `Data/Events`, `Domain/Events/WeekendEvent.cs`. Saturday and Sunday local time, alternating weekly. Harvest Festival (crops: 30 → 150c, 80 → 3 gems + Axe, 150 → 100c + Saw + **Scarecrow**). Market Weekend (orders: 4 / 10 / 18 with the same prizes, plus **Festival Lantern**) |
| Seasons and seasonal decorations | **Implemented** | `Domain/Time/Seasons.cs` (from the local month, northern hemisphere), `World/SeasonController.cs`: grass swap, tree tint, falling petals, leaves or snow, a toast. Cliffs and forest follow the season. 4 seasonal decorations are sold only in season. |
| Orchard | **Implemented** | Apple Tree (level 8) and Cherry Tree (level 10), at most 8 each. They regrow automatically, are tapped to pick, need no seeds, and feed the Juice Press. |
| Shop | **Implemented (build shop only)** | `UI/BuildingShopPanel.cs`: categories Houses / Town / Factories / Farm / Decorations, level gates, max counts, coin prices. **No item market and no gem store.** |
| Quests / tasks | **Implemented** | `Data/Tasks` (40: 21 one-off guide tasks offered in order, 19 repeatable), `Domain/Tasks/TaskBoard.cs`, 3 slots. Rewards are coins, XP, sometimes gems or materials. |
| Tutorial / onboarding | **Partial** | No tutorial system or FTUE code. Onboarding consists of the ordered guide tasks and the daily dialog. |
| Notifications | **Not implemented** (push) | No mobile-notifications package. In-game toasts exist. |
| Ads | **Built, switched off** | Google Mobile Ads 11.6.0. `AdsConfig.adsEnabled: 0`, so `NoAdService` hides every ad button. Only Google **test** IDs are configured. Rewarded ad: 100 coins with a 60 s cooldown. Interstitial on Menu, at most every 180 s. UMP consent. |
| Audio | **Implemented, placeholder clips** | `Scripts/Audio/*`. 10 SFX + 1 music loop, all synthesized. |
| Settings | **Implemented** | `UI/SettingsPanel.cs`: music / SFX volume, Reduce motion, ad consent, privacy link, credits, version (v0.45.24: no main menu button) |
| Land clearing, landscape and road painting, building rotation | **Implemented** | §3 and §13 |
| Dev tools | **Implemented (debug builds only)** | `Scripts/Dev/DevPanel.cs`, enabled with `UNITY_EDITOR` or `TOWNBUILDER_DEVTOOLS` (test APKs) |
| **Not existing** | — | Individual farm animals; pets with gameplay; fishing; mining; a building upgrade system; more house types; IAP / gem store; marketplace or trading; friends, neighbours or co-op; leaderboards; push notifications; cloud save; backend; analytics; a tutorial system; regions or multiple maps; a moving truck vehicle |

---

## 12. Visual Design and Assets

* **Style** (`Documentation/ArtStyleGuide.md`):
  * original, colourful, premium cartoon look; bright and warm;
  * light from the upper left; right faces 25–30% darker;
  * soft shadows painted inside the footprint; 1–3 px outline at 128 PPU;
  * no pixel art, no photorealism, no text in the art.
  * Palette: grass `#76BA52`, sand `#E8D496`, soil `#966842`, water `#48A0DC`, road `#B0A89E`, UI panel `#FFFAED`, positive `#4DB04F`, negative `#DB544A`.
* **Isometric standard:** 2:1 dimetric, 128 × 64 px tiles, 128 PPU.
  * Building width = (w + h) × 64 px; pivot at the bottom footprint corner.
  * Big pictures use a "Detail" multiplier: 2× or 3× pixels with 2× or 3× PPU (`AiArtImporter.Spec.Detail`).
  * Oversized owner art is fitted by PPU (`DroppedArtFitter`).
* **Sprite import (sampled `.meta`):**
  * Sprite, Bilinear, no mipmaps, Clamp, Normal-quality compression.
  * Android override **ASTC 6×6** on 250 files and **ASTC 4×4** on 11 (for example the forest and dog sheets). Max size 2048 (240 files) or 1024 (25 files).
  * PPU 128, except vehicles 256, the return wagon 255, and some buildings with a Detail PPU (for example the bakery at 753 PPU, the station and mountain at 384).
  * **The new `PH_Cliffs.png` has no Android override** (uncommitted).
* **Naming:** `PH_<Kind>_<id>.png` (Building, Crop, Product, Material, Collectible, Vehicle, Tile, Road, Fx, Icon, UI); `UI_*` for newer UI art. **`PH_` no longer means placeholder**: owner art overwrites the file of the same name so the GUID is kept.
* **Owner art vs generated:**
  * **Owner art:** `Editor/AiArtImporter.cs` imports **156** owner files from `D:\01-Projects\05-Township\Sources`. These cover all buildings, crops, products, materials, collectibles, decorations, walkers, vehicles, the train, icons, ground tiles, and the Build, Daily, Barn and Production UI.
  * **Other owner importers:** app icon, loading picture and video, return wagon, dog sprite sheet, rendered walkers.
  * **Generated in code:** about 100 files, including:
    * effects;
    * seasonal grass;
    * the forest and ground details;
    * cliffs and clearing sites;
    * the 64 road autotiles;
    * some icons;
    * all audio.
  * Whether every one of the 156 files currently holds owner art was not checked visually.
* **Counts:** 265 PNGs. Buildings: 5 Farming, 7 Production, 4 Community, 1 Residential, 17 Decorations. Plus Crops 20, Products 15, Collectibles 15, Vehicles 18, Tiles 21 + 64 roads, UI 49, Characters 7.
* **Sprite atlases: none** (Sprite Packer mode is V2, but no `.spriteatlas` exists). Crop sway needs each crop to be its own texture. The forest, cliffs, ground details and clearing sites are multi-sprite sheets.
* **Animation:** all code-driven (§6.2), plus:
  * a sway shader;
  * `FloatBob` and `PopAnimator`;
  * season particles;
  * UI transitions;
  * the loading video (`Art/UI/Loading/UI_LoadingVideo.mp4`, 1280 × 720, 10 s, via VideoPlayer).

  No Animator is used.
* **Lighting and shadows:** one Global Light2D (intensity 1). No Shadow Caster 2D; shadows are painted into the art, plus a runtime "lift shadow" in edit mode.
* **Rendering:** URP 2D (`Settings/UniversalRP.asset`: HDR on, MSAA off, SRP Batcher on). Renderer2D sorts by Custom Axis (0,1,0). Shaders: `SpriteSway`, `SpriteSilhouette`.
* **Fonts:** Fredoka SemiBold (TMP SDF), with Liberation Sans fallback.
* **Optimization in place:**
  * ASTC compression;
  * no mipmaps on sprites;
  * shared multi-sprite sheets for scenery;
  * PPU-based sizing instead of resizing source art.

---

## 13. UI/UX System

* **Global setup.**
  * uGUI + TMP, built entirely in code by `Editor/SceneBuilder.cs`.
  * Canvas Screen Space Overlay. CanvasScaler: Scale With Screen Size, **1920 × 1080**, match 0.5.
  * `SafeAreaFitter` is used in all three scenes. Input goes through `InputSystemUIInputModule`.
* **Interaction feel.**
  * `PressScale` on every button.
  * `PanelTransition`: windows pop in at 0.3 s and bottom bars slide up. "Reduce motion" makes them instant.
  * `BackButtonHandler` closes the top window, otherwise asks before quitting.

| UI | Script (`Scripts/UI/`) | Opens from |
|---|---|---|
| Loading screen (picture, video, title, bar) | `LoadingScreen.cs` | App start |
| Open straight into the town (no main menu, v0.45.24) | `TownSceneController.cs` | After Boot |
| HUD top bar (level star and XP bar, coins, gems, population, barn, menu) | `TopBarView.cs`, `TownHudController.cs` | Always |
| Bottom bar (Ad +100 [hidden], Goals, Orders, Build) | `TownHudController.cs` | Idle state |
| Tasks list (3 tasks, Claim) | `TasksPanel.cs` | Clipboard button |
| Build shop (5 category cards → building cards with price) | `BuildingShopPanel.cs`, `ShopCategoryCardView.cs`, `ShopItemView.cs` | Build button |
| Placement / edit bar (info, Remove, Rotate, Cancel, Place) and "Edit mode" pill | `TownHudController`, `PlacementSystem` | Shop purchase, or long press 0.45 s on a building |
| Selection bar (Move / Rotate / Remove / Close) | `TownHudController` | Tap a building without its own window |
| Factory window (baskets queue, padlock slot purchase, collect tray, recipes, conveyor belt, gem finish) | `FactoryPanel.cs`, `QueueSlotView.cs`, `RecipeButtonView.cs`, `BeltScroller.cs` | Tap a factory |
| Field crop bar (scrolling icons, info card, drag onto fields; timer and Finish now; sickle to drag for harvesting) | `FieldPanel.cs`, `CropBar.cs`, `HarvestBar.cs` | Tap a field or tree |
| Construction panel | `ConstructionPanel.cs` | Tap a site |
| Barn window (item grid, capacity, Upgrade, Sell 1 / Sell all) | `BarnPanel.cs`, `BarnItemView.cs` | Barn pill or Barn building |
| Orders board | `OrdersPanel.cs`, `OrderCardView.cs` | Orders button |
| Train window (crates, Load, Send; away timer, Call now) | `TrainPanel.cs`, `TrainCrateView.cs` | Tap the station |
| Truck window | `TruckPanel.cs`, `TruckLoadView.cs` | Tap the depot |
| Home panel (happiness, coins/h, Collect) | `HomePanel.cs` | Tap a Cottage |
| Land: Expansion Conditions (requirement cards, BUY tools, EXPAND) | `LandPanel.cs`, `ExpansionCardView.cs` | Tap land for sale |
| Clearing timers in the world and "!" bubble | `ClearingTimerLayer.cs` | Automatic |
| Landscape / road / paving paint bar (styles, eraser, undo, flip corner) | `LandscapePanel.cs` | Build → Decorations tools |
| Level-up popup (queued) | `LevelUpDialog.cs` | On level-up |
| Daily reward | `DailyRewardDialog.cs` | Automatic |
| Achievements ("Goals") | `AchievementsPanel.cs` | Goals button |
| Collections | `CollectionsPanel.cs` | Chest button |
| Weekend event | `EventPanel.cs` | Event button (weekends) |
| Settings | `SettingsPanel.cs` | Menu button |
| Confirm dialog, Quit dialog | `ConfirmDialog.cs`, `BackButtonHandler.cs` | Various |
| Toast (1.6 s + 0.4 s fade, **no queue**) | `ToastView.cs` | Service `Notification` events |
| Feedback layers | `FloatingTextLayer`, `RewardFlyer`, `TapGlow`, `TapPill`, `PopAnimator`, `SelectionOutline`, `FloatBob` | Automatic |

* **Touch.**
  * Tap / long press: tap = press and release under the drag threshold. Long press (0.45 s) lifts the building into edit mode, ready to drag.
  * Drag pans the camera with inertia.
  * Pinch zooms between ortho 1.6 and 12, with a two-finger pan.
  * Crops can be dragged onto fields. Roads are drawn by tap-and-drag.
  * Gestures that start on the UI are ignored by the world.
* **Mobile responsiveness:**
  * reference 1920 × 1080 with match 0.5, plus safe area;
  * the loading screen was checked at 16:9, 20:9 and 4:3 in editor previews.
  * **Not verified on real devices**: every device checklist is unticked.
* **Known UI/UX issues:**
  * the toast overwrites itself (no queue);
  * ad buttons and "(watch ad)" texts are still in code while ads are off;
  * the bottom bar hides while placing or selecting;
  * there is no tutorial;
  * the README, PlaytestGuide and store screenshots show old versions.

---

## 14. Performance and Optimization

### 14.1 Measured (from files)

* **APK size:** 0.45.20-72 = 55,459,859 bytes. Earlier: 0.45.5-70 = 48.6 MB, 0.42.0-66 = 46.0 MB, 0.9.0 = 37.2 MB.
* **Test run times:** EditMode 331 tests in 1.85 s; PlayMode 120 tests in 118.7 s.
* **Asset sizes:** `Town.unity` 6.1 MB (tilemaps baked in); art 265 PNGs, 49 MB on disk.
* **No frame-time, draw-call, batch, memory or battery measurements exist** in the project, docs or logs. The roadmap device check "Frame rate stays smooth (target 60 FPS)" is unticked.

### 14.2 Implementation facts

* **Timers:** `Domain/Time/IClock` (`UtcNowUnixMs`); all game timers are absolute UTC timestamps. Controllers poll every 0.25–0.5 s, and the season check runs every 2 s.
* **Frame rate:** `targetFrameRate` 60, vSync off.
* **Per-frame scripts:** 51 runtime files have `Update` or `LateUpdate`. `BuildingView` and `FloatBob` run once per instance. Many are throttled with refresh intervals.
* **Pooling:** hand-written `Stack`/`List` pools in ChimneySmoke, DustPuffs, FactoryLife, FloatingTextLayer, ClearingTimerLayer, RewardFlyer and FootprintHighlighter. `UnityEngine.Pool.ObjectPool` is not used.
* **Batching:** SRP Batcher is on. There are no sprite atlases; the multi-sprite sheets act as shared textures.

### 14.3 Potential risks (estimates, not measured)

1. **Sprite renderer count** (all on the Objects layer, pivot-sorted, created once with no culling):
   * LandCliffs ≈ **3,000** renderers (3 cliff rows plus about 30% of about 7,900 outer cells);
   * LockedForest ≈ 1,000–2,600;
   * GroundDetails ≈ 25% of grass cells;
   * the outer grass tilemap ≈ 8.5k tiles.

   **Device profiling is required.** Possible mitigations, not implemented: combine scenery into larger sprites or tilemaps, lower the density, or cull off-screen objects.
2. `StreetLife.SortAgainstBuildings` runs every frame: O(agents × buildings), cheap today with about 15 agents.
3. `SeasonController.TintTrees` calls `FindObjectsByType<BuildingView>` every 2 s.
4. `GroundDetails.Refresh` scans every 0.5 s.
5. Garbage churn: `StreetLife.Neighbours` allocates at every cell step; LINQ in the truck generator (called rarely).
6. 60 FPS with vSync off: battery and heat on low-end phones are untested.
7. **Memory leaks:** **not verified.** 28 runtime scripts implement `OnDestroy` (where event unsubscription usually happens). Event subscriptions were not audited systematically, and memory was never profiled.

---

## 15. Save System and Backend

* **Format:** JSON via `JsonUtility` (pretty-printed) at `Application.persistentDataPath/saves/town.json` (`Scripts/SaveSystem/JsonSaveStore.cs`, `Scripts/Core/GameRoot.cs`).
* **Crash-safe writes:** the game writes `town.json.tmp`, then `File.Replace` swaps it in and keeps `town.json.bak`. Load falls back to the backup.
* **Autosave:** debounced 2 s after any `Modified` event. It also saves on pause, quit, the back-button quit and returning to the menu. Device settings (volume, reduce motion) are stored in PlayerPrefs.
* **Data structure** (`Scripts/Domain/Save/SaveData.cs`): `schemaVersion`, `createdAtUnixMs`, `savedAtUnixMs`, and:

| Field | Contents |
|---|---|
| `player` | level, xp, coins, gems, storageLevel |
| `buildings[]` | instanceId, definitionId, x, y, constructionEndsAtUnixMs, extraQueueSlots, flipped |
| `inventory[]` | itemId, amount |
| `cropPlots[]` | plotInstanceId, cropId, plantedAtUnixMs |
| `productionJobs[]` | factoryInstanceId, recipeId, startUnixMs |
| `orders[]`, `tasks[]`, `completedTaskIds[]` | order board and task state |
| `train` | state, arrivesAtUnixMs, crates[] |
| `truck` | state, returnsAtUnixMs, loads[], cargo |
| `homeCoins[]`, `lastSeason`, `landscape[]` | home income, season toast, painted landscape |
| `land` | ownedPlots, plotSize, clearing[], offers[], expansions |
| `daily` | lastClaimDay, streak |
| `achievements` | counters, claimed |
| `events` | key, eventId, points, claimed, unlockedDecorations |
| `collections` | itemIds, counts, setIds, completions |

* **Offline progression:** crops, factories, construction, train, truck, home coins (capped at 3 h) and land clearing all follow from the stored UTC timestamps. Durations are re-read from the current definitions on load.
* **Timestamps:** `SystemClock` = `DateTimeOffset.UtcNow`. Daily, event and season logic use the local date. The device clock is trusted.
* **Migration:** `Scripts/Domain/Save/SaveMigrator.cs`, `CurrentVersion = 2`.
  * One step: v1 → v2 (v0.43.4) sets `land.plotSize = 6` so old 6×6 plots convert.
  * `Sanitize()` repairs nulls, negative values and duplicates.
  * A save from a newer version is refused.
* **Not implemented:** cloud save, backend, authentication or accounts, multiplayer or social, server time, server-side validation, analytics.
  * These are planned as **Milestone 9: Backend** (`DevelopmentRoadmap.md`), which needs the owner's approval of a service (Firebase or Play Games saved games are mentioned as options).
* **Anti-cheat:** only `Sanitize`. The roadmap accepts clock-change cheating until server time exists.

---

## 16. Complete Feature Status Matrix

Testing status describes **automated** tests. "Device: not verified" means the roadmap's manual device checklist for that feature is unticked.

| Feature | Implementation Status | Testing Status | Related Scripts | Dependencies | Known Issues | Remaining Work |
|---|---|---|---|---|---|---|
| Boot + loading screen (picture + video) | Completed | EditMode (LoadingProgress, LoadingScreenScene); device: not verified | `Core/GameBootstrapper`, `UI/LoadingScreen` | VideoPlayer | Video transcoded outside Unity (ffmpeg) | Device check |
| Continue on launch / new town (DEV only) | Completed | PlayMode (TownFlow, DevToolsFlow) | `World/TownSceneController` | Save system | — | — |
| Isometric grid, placement, collision | Completed | EditMode (Town, Rotate) + PlayMode | `Grid/IsoGrid`, `Domain/Town/Town`, `Building/PlacementSystem` | Tilemaps | — | — |
| Long-press edit mode, move, rotate, remove | Completed | PlayMode (RotateFlow, LiftBump, RealMouseLift, TapFeedback) | `PlacementSystem`, `Input/PointerInput` | — | Roadmap v0.42.0 checklist says "not built yet" (stale) | Device check |
| Camera pan / zoom, stay on land | Completed (straight clamp uncommitted, v0.45.22) | EditMode (DiamondView) + PlayMode (CameraInsideMap) | `Camera/IsoCameraController`, `Domain/Grid/DiamondView` | — | Docs list stale `mapInset` | Commit; device feel check |
| Map 48×48 + outer surroundings, cliffs | Completed in code, **uncommitted** (v0.45.21–23) | EditMode (LandEdge) + PlayMode (camera); edge previews checked | `World/LandCliffs`, `Domain/Grid/LandEdge`, `Editor/CliffArt`, `Editor/SceneBuilder` | ForestArt sprites | ~3,000 extra renderers (performance unmeasured); cliff PNG lacks ASTC override | Commit, version bump, device profiling |
| Farming (4 field crops) | Completed | EditMode (Farming) + PlayMode (FarmingFlow, CropBar) | `Domain/Farming/FarmPlots`, `Farming/FarmingController`, `UI/FieldPanel`, `UI/CropBar` | Inventory, Wallet | Docs say fields are removable (they aren't) | — |
| Orchard (apple, cherry trees) | Completed | EditMode (FruitTree) + PlayMode (OrchardFlow) | `FarmingController` | — | — | — |
| Factories + recipes (7 / 13) | Completed | EditMode (Production, ContentEconomy) + PlayMode (several flows) | `Domain/Production/*`, `Factory/ProductionController`, `UI/FactoryPanel` | Inventory | Removing a factory loses queued ingredients | — |
| Queue slot upgrades | Completed | EditMode + PlayMode | `Domain/Production/QueueUpgrades` | Wallet | — | — |
| Factory life animation | Partially Implemented (workers and squash switched off) | PlayMode (FactoryLife) | `Effects/FactoryLife`, `ChimneySmoke`, `DustPuffs` | — | Device checklists still describe workers | Decide whether to remove the unused worker code |
| Animal buildings (coop, dairy) | Completed (as factories) | PlayMode (AnimalFlow) | Building assets | Feed Mill | Starter Dairy Shed idle until level 6 | — |
| Individual animals | Not Started | — | — | — | — | — |
| Barn / storage / selling | Completed | EditMode (Market, DefaultBarn) + PlayMode | `Domain/Inventory/Inventory`, `Inventory/StorageService`, `UI/BarnPanel` | — | — | — |
| Construction timers | Completed | EditMode (Construction, TimeSkip) + PlayMode | `Domain/Construction/*`, `Building/ConstructionController` | — | — | — |
| Building upgrades | Not Started | — | — | — | — | — |
| Levels + level-up rewards | Completed | EditMode (Progression) + PlayMode (OrdersFlow) | `Domain/Progression/LevelCurve`, `Progression/ProgressionService`, `UI/LevelUpDialog` | — | No content after level 11; max 99 is a code default | Content for levels 12+ |
| Orders | Completed | EditMode (Progression) + PlayMode (OrdersFlow) | `Domain/Orders/Orders`, `Orders/OrderService` | — | Balance numbers hard-coded | Move to GameContent |
| Train (station, crates, tunnel, return wagons) | Completed | EditMode (Train, TrainMovement, TrainOnRails) + PlayMode (TrainFlow) | `Domain/Train/Train`, `Train/TrainController`, `Train/TrainMover` | Orders candidates | `TrainMover` code defaults stale (mapEndY 36) | Device check |
| Delivery truck | Partially Implemented (logic + UI done; no vehicle in the world) | EditMode (DeliveryTruck) + PlayMode (TruckFlow) | `Domain/Truck/DeliveryTruck`, `Truck/TruckController`, `UI/TruckPanel` | — | Badge only | Optional visual truck |
| Land expansion + clearing | Completed | EditMode (Land*, Expansion*) + PlayMode (Land* flows) | `Domain/Land/*`, `Land/LandController`, `UI/LandPanel` | Population, tools | Reserved plots sized for the old 36-cell map; tier coins and materials unused | Verify reserved plots on the 48 map |
| Population | Completed | EditMode + PlayMode | `Domain/Town/Population` | — | One house type only | More housing |
| Happiness + home coins | Completed | EditMode + PlayMode | `Domain/Town/Happiness`, `Town/HappinessController`, `UI/HomePanel` | Decorations | — | — |
| Decorations (incl. seasonal and event) | Completed | PlayMode (DecorationsFlow) | Building assets, `SeasonController` | — | — | — |
| Roads / paving / landscape painting | Completed | EditMode (Landscape, AsphaltRoad, StarterRoad) + PlayMode | `World/LandscapeController`, `UI/LandscapePanel` | — | — | — |
| Tasks / guide quests | Completed | EditMode (TaskBoard, ContentEconomy) + PlayMode | `Domain/Tasks/TaskBoard`, `Tasks/TaskService` | — | Station guide task at level 6 vs station unlock 5 | — |
| Daily reward | Completed | EditMode + PlayMode | `Domain/Daily/*`, `UI/DailyRewardDialog` | — | Docs say 7 days / day-3 Planks (stale) | — |
| Achievements | Completed | EditMode + PlayMode | `Data/Achievements`, `Scripts/Achievements/*` | — | — | — |
| Collections | Completed | EditMode + PlayMode | `Data/Collections`, `Scripts/Collections/*` | — | — | — |
| Weekend events | Completed | EditMode + PlayMode | `Domain/Events/WeekendEvent`, `UI/EventPanel` | — | Only 2 events | More events |
| Seasons | Completed | EditMode + PlayMode | `Domain/Time/Seasons`, `World/SeasonController` | — | `FindObjectsByType` every 2 s | — |
| Street life (walkers, vehicles, dog) | Completed (cosmetic) | EditMode (StreetRunner, StrollSchedule, VehicleArt) + PlayMode (StreetLifeFlow, StreetDepthFlow, DogAnimationFlow) | `World/StreetLife`, `World/StreetDog`, `Animation/SpriteSheetAnimator` | — | No avoidance; GC allocations | — |
| Settings, audio | Completed (placeholder audio) | PlayMode (SettingsFlow, AudioFlow) | `UI/SettingsPanel`, `Audio/*` | — | Synthesized placeholder sounds | Final audio |
| Ads (rewarded, interstitial, consent) | Partially Implemented (built, disabled, test IDs) | PlayMode (TownFlow ads off, rewarded) | `Scripts/Ads/*`, `AdsConfig.asset` | Google Mobile Ads 11.6.0 | Privacy policy still describes ads | Owner decision; real IDs |
| Tutorial | Prototype Only (guide tasks) | TasksFlow | `TaskService` | — | No guided UI | Design an FTUE |
| Push notifications | Not Started | — | — | Would need a package (owner approval) | — | — |
| IAP / gem store | Not Started | — | — | Would need a package (owner approval) | — | — |
| Cloud save / backend / accounts / analytics | Planned (Milestone 9) | — | `IClock` ready for a server clock | Owner approval | — | Everything |
| Multiplayer / social | Not Started | — | — | Backend | — | — |
| Multiple regions / maps | Not Started | — | — | — | Map size lives only in the editor | — |
| Android release (AAB, store listing) | Partially Implemented (build tooling only) | — | `Editor/BuildTools`, `Tools/build-aab.ps1` | Play account, keystore | Every release checklist item open; no feature graphic; privacy policy draft | Release work |

---

## 17. Known Bugs and Technical Debt

| # | Severity | Category | Issue | Evidence |
|---|---|---|---|---|
| 1 | **High** | Performance risk | Several thousand pivot-sorted SpriteRenderers for scenery (cliffs ~3,000, forest, details) with no culling. Never profiled on a device. | `World/LandCliffs.cs`, `LockedForest.cs`, `GroundDetails.cs` |
| 2 | **High** | Process | No device verification recorded: every roadmap device checklist is unticked. | `DevelopmentRoadmap.md` |
| 3 | **High** | Release | Uncommitted v0.45.21–23 work (staged). The version is not bumped (HEAD 0.45.16/71, working tree 0.45.20/72). No git tags. | `git status`, `ProjectSettings.asset` |
| 4 | **Medium** | Economy design | Planks, Bricks and Nails have **no spending sink** since v0.44.3, but tasks, the train, the truck and the daily reward still pay them out. | `LandController.cs:156,176` |
| 5 | **Medium** | Progression | No content unlocks after **level 11**. Max level 99 comes from a code default, so the level-100 land row and the clearing bands for levels 101–120 are unreachable. | `LevelCurve.cs`, `GameContent.asset` |
| 6 | **Medium** | Possible bug (not verified at runtime) | Reserved railway-side land plots `RectInt(0,0,4,12)` were sized for the old 36-cell (12-plot) map. On the 48-cell map, plot rows 12–15 of columns 0–3 are not reserved. | `GameContent.asset → landReservedPlots` |
| 7 | **Medium** | Architecture / rule breach | Hard-coded balance numbers in C# (breaks CLAUDE.md rule 4): order multiplier 1.6 / +5 / XP 0.25; train and truck amount ranges; street-life stop chances. | `Domain/Orders/Orders.cs`, `Domain/Train/Train.cs`, `Domain/Truck/DeliveryTruck.cs` |
| 8 | **Medium** | Maintainability | Huge editor generators: `SceneBuilder.cs` 2,985 lines, `PlaceholderArtGenerator.cs` 2,744, `ProjectSetup.cs` 1,514 (holds content seeds and art coordinates). The generated `Town.unity` is 6.1 MB, and hand edits are lost on rebuild. | Line counts |
| 9 | **Medium** | Architecture | `TownSceneController.Start` is ~190 lines of ordered initialization; `TownHudController` has 14 `Initialize*` methods. Ordering is fragile. | `World/TownSceneController.cs` |
| 10 | **Medium** | Duplicate / stale values | `railColumn 9` is serialized on both TrainMover and LandscapeController. `StreetDog.homeCell` duplicates `SceneBuilder.DogCell`. `TrainMover` code defaults are stale (mapEndY 36; the scene sets 48). The map size lives only in the editor. | `Town.unity`, `TrainMover.cs` |
| 11 | **Medium** | Documentation | Docs disagree with data in several places: level-up reward 50× vs 100×; fields removable; starter buildings; the Dairy Shed's price; daily day 3 reward and 5 vs 7 days; clearing XP; the station's level; stale land prices in EconomyReport.md; camera `mapInset`; AndroidRelease version history stops at code 68; `README.md` and `PlaytestGuide.md` stale; roadmap has nothing after v0.42. | §4–§11 |
| 12 | **Medium** | Release / legal | Privacy policy is a draft (old name "TownBuilder", unfilled placeholders, describes ads that are off). No feature graphic; store screenshots predate v0.42. | `Documentation/PrivacyPolicy.md`, `Documentation/Store/` |
| 13 | **Low** | Gameplay | The starter Dairy Shed can't make Milk until level 6. | `Recipe_collect_milk.asset` |
| 14 | **Low** | Gameplay | Removing a factory loses queued jobs and their spent ingredients, with no refund. Removing buildings gives no coin refund. | `Factories.Remove`, `PlacementSystem` |
| 15 | **Low** | Content data | The `build_train_station` guide task unlocks at level 6, but the station opens at level 5. | `Data/Tasks` |
| 16 | **Low** | Asset | `PH_Cliffs.png` has no Android ASTC override. | `.meta` |
| 17 | **Low** | Performance | GC allocations in `StreetLife.Neighbours`; `FindObjectsByType` every 2 s in `SeasonController`; per-frame depth sorting of agents. | Code |
| 18 | **Low** | UX | The toast has no queue, so messages overwrite each other. Ad buttons and texts remain while ads are off. | `ToastView.cs` |
| 19 | **Low** | Architecture | Hidden static events (`AudioPreferences.Changed`, `MotionPreferences.Changed`). Empty folders (`Animations`, `Scripts/Economy`, `Scripts/Transport`, `Scripts/Utilities`). | `Scripts/Core` |
| 20 | **Low** | Security / anti-cheat | Device clock trusted; no save integrity check. Accepted until a backend exists. | `IClock.cs`, roadmap |
| 21 | **Low** | Tooling | No CI. Tests run only by hand in batch mode, with the Editor closed. | — |
| — | Critical | — | **No critical (crash or data-loss) bug was found** by code reading, and all 451 automated tests pass. | Test XML |

**Possible blockers for future development:**

* scenery performance on low-end phones;
* a backend needs the owner's approval of an SDK (CLAUDE.md rule 9);
* map size and layout constants are spread between `SceneBuilder`, `ProjectSetup` and scene-serialized values, which makes multiple regions harder.

---

## 18. Future Development and Reusability

* **Remaining milestones:**
  * The roadmap lists only **Milestone 9: Backend**: accounts, cloud saves with conflict resolution, server time behind `IClock`, a server-validated economy, analytics. It needs the owner's approval.
  * Release work is open in `ReleaseChecklist.md`: version 1.0.0, AAB, store listing, privacy policy, closed test with 12 testers for 14 days.
* **Previously planned or discussed, not implemented:**
  * Carrot crop (GameEconomy "Planned (examples)");
  * moving the train's balance into data;
  * a real truck vehicle;
  * real ads (owner turned them off).
* **Recommended order** (auditor's recommendation):
  1. commit and version the current work;
  2. profile on a real device and fix the scenery cost;
  3. resolve the economy gaps (material sink, content after level 11, reserved plots);
  4. move hard-coded balance numbers into GameContent;
  5. a tutorial / FTUE;
  6. release preparation (privacy policy, store assets, closed test);
  7. after owner approval: backend, cloud save, IAP, push notifications.
* **Reusable systems.** The following are generic and data-driven:
  * `ItemDefinition` / `RecipeDefinition` / `BuildingDefinition`;
  * the production queue, `IClock` timers and construction sites;
  * the task board, achievements, collections and weekend events;
  * land plots with an expansion table;
  * the save mapper with migrations;
  * placement and occupancy;
  * the sprite-sheet animator.

  New crops, products, factories, decorations, tasks and events are mostly **new `.asset` files plus art**, usually seeded by `Editor/ProjectSetup.cs`.
* **Needs refactoring before major growth:**
  * split `SceneBuilder` and `ProjectSetup`;
  * move balance numbers to data;
  * a composition / registration pattern for `TownSceneController`;
  * a sprite strategy for scenery (atlas, combined meshes or culling).
* **Multiple regions:** **not ready.**
  * There is one Town scene, map size and layout constants live in editor code, and the save holds a single town.
  * The Domain layer (Town, LandPlots, FarmPlots, etc.) is instance-based and could support several towns. The scene generation, `GameContext.ActiveSave` and `TownSaveMapper` would need changes.
* **New mechanics without a rebuild:** feasible for content-shaped features (new factories, crops, events, decorations, achievements) and for new Domain services wired in `TownSceneController`. New UI must be added to `SceneBuilder`, because UI is generated in code.
* **Dependencies between future features:**
  * cloud save, accounts and anti-cheat all depend on the backend;
  * IAP depends on owner approval and a store account;
  * multiplayer depends on the backend;
  * more housing tiers and population goals depend on content beyond level 11;
  * a material sink is needed before materials become meaningful again.

---

## 19. Supporting References

### 19.1 Key files

| Topic | File |
|---|---|
| Working rules | `CLAUDE.md` |
| Architecture notes (per version, most complete) | `Documentation/Architecture.md` (907 lines) |
| Economy design (partly stale) | `Documentation/GameEconomy.md`, `EconomyReport.md` |
| Roadmap | `Documentation/DevelopmentRoadmap.md` |
| Art rules | `Documentation/ArtStyleGuide.md`, `AssetImportGuide.md`, `ArtPrompts.md` |
| Release | `Documentation/AndroidRelease.md`, `ReleaseChecklist.md`, `Ads.md`, `PrivacyPolicy.md` |
| Content catalogue and balance | `Assets/_Game/ScriptableObjects/GameContent.asset`, `Scripts/Core/GameContent.cs` |
| Composition root | `Scripts/World/TownSceneController.cs` |
| Scene and UI generation | `Editor/SceneBuilder.cs`, `Editor/ProjectSetup.cs` |
| Art import | `Editor/AiArtImporter.cs`, `Editor/CharacterSheetImporter.cs` |
| Previews | `Editor/PreviewCapture.cs` (`CaptureUiFromCommandLine`, `CaptureEdgeFromCommandLine`, `CaptureTrainFromCommandLine`, `CaptureStoreFromCommandLine`, …) |
| Builds | `Editor/BuildTools.cs`, `Tools/build-aab.ps1` (secrets read at run time, never stored) |

### 19.2 How to verify (from `CLAUDE.md`; the Unity Editor must be closed)

```bash
UNITY="/c/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe"
"$UNITY" -batchmode -quit -projectPath . -executeMethod TownBuilder.EditorTools.ProjectSetup.RunFromCommandLine -rebuildScenes -logFile Logs/setup.log
"$UNITY" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults Logs/TestResults-EditMode.xml -logFile Logs/tests.log
"$UNITY" -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults Logs/TestResults-PlayMode.xml -logFile Logs/tests-play.log
"$UNITY" -batchmode -quit -projectPath . -executeMethod TownBuilder.EditorTools.PreviewCapture.CaptureUiFromCommandLine -previewOut Logs -logFile Logs/preview.log
```

Never use `-nographics` for setup or preview runs (textures import blank).

### 19.3 Code examples

Timers as UTC timestamps (`Scripts/Domain/Farming/FarmPlots.cs`, simplified):

```csharp
// CropState: never a countdown, always absolute UTC times from IClock
public long PlantedAtUnixMs;
public long GrowDurationMs;
public float Progress(long nowUnixMs) =>
    Math.Clamp((nowUnixMs - PlantedAtUnixMs) / (float)GrowDurationMs, 0f, 1f);
```

Order reward (`Scripts/Domain/Orders/Orders.cs`, values hard-coded):

```csharp
coins = (int)Math.Round(value * 1.6) + 5;
xp    = Math.Max(1, (int)Math.Round(value * 0.25));
```

Level curve (`Scripts/Domain/Progression/LevelCurve.cs`):

```csharp
// table = [15,30,50,80,120,170,230,300,380,470], extra = 100, maxLevel default 99
XpToNext(L) = L <= 10 ? table[L-1] : 470 + (L - 10) * 100;
```

(These snippets show the logic in short form and are not exact copies of the source.)

### 19.4 Screenshots and previews (paths only; not embedded)

* **Most current:** `Logs/Preview_*.png`, 1920 × 1080, dated 2026-12-01 to 12-04. `Logs/` is git-ignored, so these exist only on the development machine.
  * Town states: `Preview_Town_Idle`, `_New`, `_Shop`, `_ShopCards`, `_ShopFarm`, `_Placing`, `_Lift`, `_Hold`, `_Tap`, `_Rotate`, `_Field`, `_Factory`, `_Barn`, `_BarnSell`, `_Orders`, `_Train`, `_Station`, `_StationArriving`, `_StationReturned`, `_Truck`, `_Land`, `_Landscape`, `_Construction`, `_Home`, `_Tasks`, `_Goals`, `_Collections`, `_Daily`, `_Event`, `_Settings`, `_Credits`, `_Quit`, `_Effects`, `_Decorations`, `_Autumn`, `_Winter`.
  * Also `Preview_MainMenu`, `Preview_Loading_16x9`, `_20x9`, `_4x3`, `Preview_Mountain_Wide`, `_Zoom`, `Preview_Tracks_Zoom`, `Preview_RoadArch_Zoom`, and `Preview_Edge_TopLeft`, `_BottomLeft`, `_Winter` (map surroundings).
* **Older, in git:**
  * `Documentation/Images/` holds 30 PNG previews from before v0.42, plus `Factories_Life.gif` and `FeedMill_Life.gif`.
  * `Documentation/Store/Store_01..06_*.png` are from v0.40 and use the old look.
* To regenerate them, run the `PreviewCapture` commands in §19.2.

---

## 20. Final Development Summary

**What has been developed** (verified in code and data):

* A complete offline single-player farming and town-building loop on a 48 × 48 isometric map:
  * 6 crops (4 field, 2 orchard trees);
  * 7 factories with 13 recipes, production queues and paid extra slots;
  * one shared barn with paid expansion and silos;
  * order board, train (6 crates, 30-minute trip, animated through a mountain tunnel on a three-track railway), delivery truck (logic and UI);
  * XP levels with an unlock table up to level 11;
  * land expansion with level-based prices, tools, population gates and clearing timers;
  * population, happiness and home income;
  * 13 decoration types including seasonal and event prizes;
  * road, paving and landscape painting;
  * tasks, daily reward, achievements, collections, weekend events and seasons;
  * cosmetic street life;
  * settings, loading screen with video, main menu, and JSON saves with backup and migration.

**What is currently working:**

* All of the above passes **451 automated tests** (331 EditMode, 120 PlayMode) as of 2026-12-04.
* A test APK (0.45.20-72) builds.
* Offline progression works for every timer.

**What is incomplete:**

* No content after level 11.
* Materials (Planks, Bricks, Nails) have no use.
* The truck has no in-world vehicle.
* Factory worker animations are switched off.
* There are no individual animals, building upgrades, extra house types or tutorial.
* Ads are disabled, with test IDs only.
* There are no IAP, push notifications, backend, cloud save, analytics or multiple regions.
* The newest map surroundings, cliffs and straight panning are uncommitted and not version-bumped.
* Release paperwork (privacy policy, store assets, closed test) is open.

**What has been tested:**

* Domain rules (EditMode) and end-to-end scene flows (PlayMode) for every implemented system.
* Balance guard-rail tests.
* Editor preview captures of the main screens.

**What remains unverified:**

* Real-device behaviour: frame rate, memory, battery, touch feel, safe areas on notched phones, and different aspect ratios on hardware.
* Scenery performance with several thousand sprites.
* Whether the reserved railway plots on the 48-cell map behave as intended.
* Whether all 156 owner-art files currently hold final owner art.
* The AdMob flow on a device.

**What should be developed next** (recommendation):

1. Commit and version v0.45.21–23, and build a test APK.
2. Profile on a low-end Android phone and reduce the scenery cost if needed.
3. Fix the economy gaps: material sink, content past level 11, reserved-plot check, and move hard-coded order, train and truck numbers into `GameContent`.
4. Refresh the stale docs (GameEconomy, GameDesign, README, PlaytestGuide, AndroidRelease history).
5. Add a light tutorial.
6. Prepare the release: privacy policy, store screenshots and feature graphic, closed test.
7. Only with the owner's approval: backend (Milestone 9), cloud save, IAP and notifications.
