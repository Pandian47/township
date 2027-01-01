# Architecture

TownBuilder (working title) is an offline-first 2D isometric farming and town-building game for Android.
It is built with Unity 6 (6000.6), C#, URP 2D, the Input System, uGUI + TextMeshPro and JSON saves.

This document is the source of truth for how the code is organised. Update it whenever a system is added.

## 1. Layers

```
┌──────────────────────────────────────────────────────────────────────┐
│ TownBuilder.Editor   (Assets/_Game/Editor)        Editor-only tools │
│   ProjectSetup, SceneBuilder, PlaceholderArtGenerator, PreviewCapture│
└───────────────▲──────────────────────────────────────────────────────┘
                │ uses
┌───────────────┴──────────────────────────────────────────────────────┐
│ TownBuilder.Runtime  (Assets/_Game/Scripts)       Unity adapters     │
│   MonoBehaviours, ScriptableObjects, views, input, camera, UI, save  │
└───────────────▲──────────────────────────────────────────────────────┘
                │ uses
┌───────────────┴──────────────────────────────────────────────────────┐
│ TownBuilder.Domain   (Assets/_Game/Scripts/Domain) Pure C# rules     │
│   GridCoord, GridOccupancy, Town, Wallet, PlayerProgress, IClock,    │
│   SaveData DTOs, SaveMigrator. noEngineReferences = true.            │
└──────────────────────────────────────────────────────────────────────┘
```

* **Domain** holds every game rule: what can be placed where, what can be afforded, how saves are versioned.
  It cannot reference `UnityEngine` (the asmdef enforces this), so it can be unit tested without scenes.
* **Runtime** connects the domain to Unity. Views (sprites, UI) subscribe to domain events and never decide rules themselves.
* **Editor** turns the project into a reproducible setup: running *Greenly → Setup → Run Full Setup*
  recreates folders, settings, art placeholders, content assets, prefabs and scenes.
* **Tests** (`Assets/_Game/Tests/EditMode`) cover the domain and the save system.

## 2. Composition (no manager singletons)

```
Boot scene                                                    Town scene (v0.45.24: no main menu)
GameBootstrapper ──creates──► GameRoot (DontDestroyOnLoad)
                               └─ GameContext
                                   ├─ GameContent  (static definitions)
                                   ├─ JsonSaveStore
                                   ├─ IClock       (SystemClock)
                                   └─ ActiveSave   (SaveData snapshot)
                                                              TownSceneController (composition root)
                                                               ├─ continues the save; none → new town; newer/unreadable → dialog
                                                               ├─ builds Town, Wallet, PlayerProgress from ActiveSave
                                                               ├─ IsoGrid.Build()  (reads painted tilemaps)
                                                               ├─ TownBuildingController.Initialize(town)
                                                               ├─ PlacementSystem.Initialize(town, wallet, progress)
                                                               ├─ IsoCameraController.SetWorldBounds(...)
                                                               ├─ TownHudController.Initialize(...)
                                                               └─ autosave (debounced) + save on pause/quit/leave
```

`GameRoot.Current` is the only global access point. Everything else receives dependencies through
`Initialize(...)` calls or serialized Inspector references. Every scene calls `GameRoot.GetOrCreate(content)`,
so Town also runs when opened directly in the Editor.

Since v0.45.24 there is no main menu: Boot's loading screen opens the Town, which continues the save (`ContinueGame`) or
starts a new town when there is none. A save from a newer version is never overwritten: the ConfirmDialog says "please
update" with only Close game. An unreadable save (main and backup) asks "Start a new town?" (New town / Close game).
Resetting the town is developer-only: DEV panel → "New town" (`DevTools.StartNewTown` → `TownSceneController.StartNewTown`).

## 3. Data: definitions vs player state

| Kind | Where | Example | Changes at runtime? |
|---|---|---|---|
| Static definitions | ScriptableObjects in `Assets/_Game/Data/...` | `BuildingDefinition` (id, sprite, footprint, cost, unlock level) | Never |
| Content catalogue | `Assets/_Game/ScriptableObjects/GameContent.asset` | list of definitions, starting coins/gems, starter buildings | Never |
| Player state (live) | Domain objects | `Town`, `Wallet`, `PlayerProgress` | Yes |
| Player state (saved) | `SaveData` DTOs → `persistentDataPath/saves/town.json` | building ids + positions, currencies | Snapshot |

Rules:
* Saves reference content by **stable string id** (`BuildingDefinition.Id`), never by asset name or path. Don't change an id once it has shipped.
* Saves never contain Unity object references.
* Unknown ids or buildings that no longer fit are skipped with a warning while loading. They don't crash the game.

## 4. Isometric grid conventions

* `Grid` cell layout **Isometric**, cell size **(1, 0.5, 1)**, sprites at **128 PPU**, so one 128×64 px tile = one cell.
* Grid X axis points up-right on screen, Y axis up-left.
* `Grid.CellToWorld(cell)` is the **bottom corner** of the cell diamond.
* A building with footprint (w, h) at origin `o` covers cells `o.x … o.x+w-1`, `o.y … o.y+h-1`.
* **Building sprite pivot = bottom corner of its footprint diamond**: `pivot = (h / (w + h), 0)` normalised.
  The view's transform sits exactly on `IsoGrid.FootprintAnchorWorld(origin)`.
* Depth sorting: everything that can overlap (buildings, crops, trees, characters, vehicles) is on sorting layer
  **Objects** with **Sprite Sort Point = Pivot**. The URP 2D Renderer (`Assets/_Game/Settings/Renderer2D.asset`)
  uses **Transparency Sort Mode = Custom Axis (0, 1, 0)**, so lower pivots draw in front.
* The buildable area is authored by painting tilemaps. A cell is buildable if `GroundTilemap` has a tile and
  none of the blocking tilemaps (`WaterTilemap`, `RoadTilemap`) do.

Sorting layers (back to front): `Background`, `Ground`, `GroundOverlay`, `Default`, `Objects`, `Effects`, `WorldUI`.

### Depth sorting (important)

The 2D renderer (`Settings/Renderer2D.asset`) must use **Transparency Sort Mode = Custom Axis** with axis (0, 1, 0), so
sprites lower on screen draw in front. Until v0.24.2 the mode was left at Default by the project template: sorting was
then decided by creation order and only looked right by luck. `ProjectSetup.ConfigureDepthSorting` now enforces it and
`ContentEconomyTests.DepthSorting_IsCustomAxis_AlongY` guards it.

## 5. Input

`PointerInput` turns Enhanced Touch (device) and Mouse (Editor) into gestures:

* **Tap**: press and release without passing the drag threshold (≈0.06 in, DPI-aware).
* **Drag**: handlers registered via `IPointerDragHandler` are asked in priority order. `PlacementSystem` (100) takes the
  drag when it starts on the placement preview. Otherwise `IsoCameraController` (0) pans.
* **Pinch**: zoom around the finger centre, plus two-finger pan. Lifting one finger after a pinch does not start a drag.
* **Mouse wheel**: zoom (Editor).
* Any gesture that **starts over UI** (EventSystem raycast) is ignored by the world.

## 6. Placement state machine

```
Idle ──tap building──► Selected ──Move──► Moving ──Place/Cancel──► Selected
  ▲                       │ Close / tap empty ground
  └───────────────────────┘
Idle ──shop item──► PlacingNew ──Place (pays coins)/Cancel──► Idle
```

Validation always goes through `Town.CanPlace(origin, size, ignoreId)`, which returns `Valid`, `OutOfBounds`,
`BlockedTerrain`, `Overlap` and so on. The preview is tinted red or green and the footprint cells are highlighted.
`BuildingDefinition.maxCount` limits how many of a type the player may own (Town Hall = 1, 0 = unlimited).
`removable = false` protects key buildings from removal.

## 6b. Farming and inventory

* **Domain:** `FarmPlots` holds the crop on each field, keyed by the field's building instance id, using UTC timestamps.
  `Inventory` holds item counts with a capacity (the barn). Both are pure C# and covered by EditMode tests.
* **Content:** `CropDefinition` (grow time, yield, seed cost, XP, 4 stage sprites). A building is a field when
  `BuildingDefinition.isFarmPlot` is set. Storage buildings add `storageCapacityBonus`.
* **Runtime:** `FarmingController` applies costs, yields and XP. It recalculates barn capacity when buildings change,
  draws the crop as a child sprite of the field view (0.001 units lower, so it always sorts just in front of its own field),
  and harvests ripe fields and trees when the sickle is dragged over them (`HarvestBar` → `FieldPanel` → `Harvest`, v0.45.37; a tap only selects).
* **UI:** `FieldPanel` (crop picker / timer / Finish now via `IAdService`), barn pill in `TopBarView`, `ToastView`.
* **Items and barn:** every storable thing derives from `ItemDefinition` (id, name, icon, sell price); `CropDefinition`
  now, products next. `GameContent.TryGetItem` finds any item. `StorageService` owns the barn: capacity = base +
  storage buildings + paid expansions (`StorageUpgrades`, saved as `player.storageLevel`). Selling goes through
  `Market.TrySell`, which updates inventory and wallet together. `BarnPanel` is the screen. v0.42.0: the Barn is a default building (`BuildingDefinition`: not removable, `MaxCount` 1, not in the shop, `OpensBarn`); it is a starter building, and `TownSaveMapper.EnsureFixedBuildings` adds one to older saves that have none. The Barn window (v0.42.0) is a scrolling grid of item pictures with their amounts (most plentiful first) inside a picture frame with a capacity bar and an Upgrade button; tapping an item opens a small sell card (Sell 1 / Sell all). Pictures: `Art/UI/Barn/PH_UI_Barn*.png`, imported from `Sources/modal/barn` (`modal-barn` frame with a see-through hole, `modal-upgrade`, `modal-close`; the importer cuts the last two out with `FloodKey`, because they came on a white background). Tapping it opens `BarnPanel` (`TownHudController.Refresh`; closing the window lets go of the building). The Barn pill in the top bar opens the same window; there is no Barn button in the bottom bar.
* **Saving:** `SaveData.cropPlots` (plot id, crop id, planted-at) and `SaveData.inventory`. Grow duration comes from the
  current CropDefinition at load time, so rebalancing also applies to crops already planted.

## 6c. Production (factories)

* **Domain:** `ProductionQueue` (per factory) runs jobs one after another, using UTC start times. A new job starts when
  the previous one ends, or immediately if idle. Finished jobs wait in their slot until collected, so they still count
  toward the slot limit. `FinishActiveNow` completes the current job and pulls later jobs forward. `Factories` maps
  factory instance id → queue.
* **Content:** `ProductDefinition : ItemDefinition`, and `RecipeDefinition` (output, ingredients, duration, XP, unlock).
  A building is a factory when `BuildingDefinition.recipes` is not empty. `productionSlots` sets the queue size.
* **Runtime:** `ProductionController` takes ingredients from the barn when a recipe is queued. It collects finished
  products into the barn (stopping when the barn is full) and grants XP, and shows a floating product icon above
  factories with something ready. `PlacementSystem` supports several tap interceptors: for example, a
  ready factory collects.
* **UI:** `FactoryPanel` (recipe cards, queue slots, Collect, Finish now via `IAdService`).
* **Saving:** `SaveData.productionJobs` (factory id, recipe id, start time), in queue order.

## 6d. Levels and orders

* **Domain:** `LevelCurve` (XP per level, cumulative thresholds). `PlayerProgress` (with a curve) levels up
  automatically in `AddXp` and fires `LeveledUp` once per level gained. A loaded level that is behind its XP is
  repaired, and a level ahead is kept. `OrderBoard`, `Order`, `OrderLine` and `OrderGenerator` are pure and seedable.
  `TryDeliver` takes the items and pays coins + XP in one step.
* **Runtime:** `ProgressionService` pays level-up rewards and reports unlocks (`GameContent.UnlocksAtLevel`).
  `OrderService` fills empty slots with orders for unlocked items, and handles delivering and skipping.
* **UI:** `OrdersPanel` + `OrderCardView`, `LevelUpDialog` (queues several level-ups), XP progress in `TopBarView`.
* **Saving:** `SaveData.orders` (slot, item ids, amounts, rewards, available-at). Level and XP were already in `player`.

## 6e. Construction

* **Domain:** `ConstructionSites` maps instance id → `ConstructionSite` (UTC start and duration). A building without
  an entry is complete. `TakeFinished` returns each finished site exactly once, so XP is granted once.
* **Runtime:** `ConstructionController` starts a site on `PlacementSystem.BuildingPlaced` (new purchases only),
  shows the hammer badge, completes sites (XP, toast, `Completed` event) and handles finishing with an ad or gems.
  `StorageService` and `ProductionController` treat buildings under construction as inactive.
* **Saving:** `BuildingSaveData.constructionEndsAtUnixMs` (0 = built). Duration comes from the current definition.
* **Ads threading:** every AdMob/UMP callback goes through `MobileAdsEventExecutor.ExecuteInUpdate`, so game code
  always runs on Unity's main thread.

## 6f. Audio

`GameAudio` (persistent, on GameRoot) plays the music loop and sound effects by `SoundId` from `SoundLibrary`.
`TownAudioBridge` maps Town events to sounds, and `ButtonSounds` adds the tap sound to every button. See Audio.md.

## 6g. Visual feedback (effects)

`TownEffects` (on the `Systems/TownEffects` object) is the one place that turns Town events into effects,
like `TownAudioBridge` does for sound. Gameplay controllers only raise events:

* `Rewarded(WorldReward)` on Farming (harvest), Production (collect) and Construction (finished): building id,
  items gained, XP. `TownEffects` pops the building and shows "+2 Wheat / +1 XP" via `FloatingTextLayer`.
* `PlacementSystem.BuildingPlaced` and `Town.BuildingMoved` → pop. `PlacementSystem.StateChanged` → `SelectionOutline`
  is hidden (v0.42.0: a selected building no longer gets the yellow rim; the tap shows `TapGlow`, a white glow, instead).

Pieces (all in `Scripts/Effects`):

* `PopAnimator`: short squash-and-stretch (buildings, scaled around the footprint pivot) or uniform pop (UI pills).
  Added to a transform on demand; always returns it to its original scale.
* `SelectionOutline` (no longer shown, it still supplies the flat-colour material for `TapGlow`): 8 offset copies of the building's sprites drawn as a flat colour by
  `Shaders/SpriteSilhouette.shader` (material `Materials/SpriteSilhouette.mat`, created by setup), hidden inside the
  building by a `SpriteMask`, on the **Effects** sorting layer. Works with any final art, with no extra textures.
* `FloatingTextLayer`: full-screen layer at the back of the HUD canvas (panels draw over it). Labels follow their
  world point every frame, rise and fade over 1.5 s, pooled.
* `TopBarView` pops a pill when its value goes up (coins, gems, XP, barn).

Effects are cosmetic only: no state, nothing saved, and gameplay works the same without them.

## 6g2. Factory queue upgrades

`QueueUpgrades` (Domain) prices the next slot; `Factories` keeps the bought extra slots per factory and applies them in
`GetOrCreate(id, baseSlots)` (base from the definition + extras), so a content change to the base slot count still works.
`ProductionController.TryAddSlot` charges the wallet and raises `SlotAdded` (sound + pop via the bridges).
Saved in `BuildingSaveData.extraQueueSlots` (written by `TownSaveMapper.WriteProduction`, capped to the content maximum on load).

## 6g3. Town tasks

`TaskBoard` (Domain) holds the active tasks (`TaskSpec` + progress), records progress (`Record(kind, targetId, amount)`),
claims completed tasks and refills slots (guide tasks in order, then random repeatables; `alreadyDone` skips "Build X"
when X exists). `TaskDefinition` assets are the content (`GameContent.Tasks`, order matters). `TaskService` maps events
to progress: `FarmingController.Rewarded` → Harvest, `ProductionController.Rewarded` → Collect, `OrderService.Delivered` → Deliver,
`PlacementSystem.BuildingPlaced` → Build; it pays rewards on `Claim` and refills on level-up. Saved in `SaveData.tasks` and
`completedTaskIds`. UI: `TasksPanel` + `TaskRowView` (top-left of the HUD). Since v0.35.2 the list is closed by default:
a round Tasks button (clipboard icon, red badge = tasks ready to claim) toggles it, and every other HUD button closes it
(`TownHudController.InitializeTasks` adds `TasksPanel.Close` to their clicks).

## 6g4. Train

`Train` (Domain) is the rules and what is saved: a `TrainPhase` (Loading, Away, Collecting, Turnaround, saved as 1, 0, 2, 3 in
`SaveData.train.state`) plus the crates and one UTC timestamp (`ArrivesAtUnixMs`): a train comes out of the mountain with crates
(`UpdateTurnaround`) → the player loads them (`TryFill`, items taken once, the reward is only marked `RewardPending`) → `SendOff` →
Away until the time → `UpdateArrival` → Collecting: `TryCollect` pays one crate's reward once → `BeginTurnaround` (nothing pending)
→ Turnaround until its time → next train. A new town (nothing saved) starts in Turnaround, due at 0. Crates saved by older versions
were paid when they were loaded and are never `RewardPending`. `TrainCrateGenerator` builds crates from `OrderService.Candidates()`.
`TrainController` runs it only while a finished Train Station exists: it pays the full-train bonus at sending and the crate rewards
at collecting (a material only if the barn has room), starts the turnaround when everything is collected (or at once when nothing was
loaded) and brings out the next train once it is due **and** the last one is out of sight inside the mountain (`InsideMountainProbe`,
set by the mover; `PlatformProbe` says the train stands still so the panel only loads and collects then). It keeps the station's own
picture and raises Arrived / Emerged / CrateFilled / CrateCollected / HeadingToMountain / Departed / Rewarded (sound + floating coins).
`TrainPanel` opens when the station is selected. Saved in `SaveData.train`.

The station is a **landmark** (`BuildingDefinition.movable = false`, `showInShop = false`, a non-movable starter building).
`TownSaveMapper.EnsureFixedBuildings` puts every landmark at its starter spot on load (old saves get it; a player building
in the way moves to the nearest free spot), and `LoadBuildings` relocates rather than drops a building whose cell became
blocked. The railway is the `RailTilemap` (a blocking tilemap painted by `SceneBuilder.PaintRailway`). The station is
closed (padlock badge, "Opens at level N") until the player reaches its unlock level.

## 6g5. Building materials

`MaterialDefinition : ItemDefinition` (`GameContent.Materials`, found by `TryGetItem`), so the barn, selling and saving
work like any item. `TrainCrate` may carry `MaterialId`/`MaterialAmount` (generator option); `TrainController.Fill` adds it.
`TaskDefinition.rewardMaterial` is paid by `TaskService.Claim`, which refuses to claim into a full barn.
`TaskKind.LoadCrates` counts `TrainController.CrateFilled`.

## 6g6. Land expansion

`LandPlots` (Domain) splits the map into plots, owns the start area, sells plots next to owned land (`IsForSale`, `Buy`)
and answers `IsCellUnlocked`. `Town.SetLandCheck` makes `CanPlace/TryAdd/TryMove` return `PlacementResult.LockedLand`
for unowned cells (set after saved buildings load, so nothing is ever removed). `LandController` paints the
`LockedLandTilemap` overlay (GroundOverlay layer, order −1) and the "for sale" signs, listens to
`PlacementSystem.GroundTapped`, and buys plots (prices: `GameContent.landTiers` per ring). `LandPanel` shows the price.
Saved in `SaveData.land.ownedPlots` ("x_y"); empty = initialise (start area + plots under buildings).

## 6g6b. Daily reward (Milestone 7 step 1)

`DailyRewardTrack` (Domain) counts claims per whole local day index: `CanClaim(today)`, `Claim(today)` returns the
calendar slot (streak continues when the last claim was yesterday, otherwise restarts), `LocalDay(utcMs, offsetMs)`.
`DailyRewardService` (Scripts/Daily) works out today from `IClock` + the device's time-zone offset, pays the
`GameContent.dailyRewards` entry (materials into the barn, coins instead when it's full) and raises `Claimed`.
`DailyRewardDialog` (v0.42.0, "Daily bonus!" window) draws one chevron card per calendar day over the scene picture: a green tick for claimed days,
a TODAY ribbon + reward + Claim button on today's card, a Locked plate on days to come, a chest on the last day (the main reward). `Render(entries,
today, canClaim)` is public so previews and tests can show any state. The pictures are `Art/UI/Daily/PH_UI_Reward*.png`, imported from
`Sources/daily-rewards` (`reward-bg` = window frame with a see-through hole, `reward-banner` = the scene behind it, `reward-plain` = card,
`reward-today`, `reward-tick`, `reward-locked`, `reward-close`, `reward-box` = chest). It opens on load when a reward is waiting and re-checks every 30 s for a new day.
Saved in `SaveData.daily` (`lastClaimDay`, `streak`).

## 6g6c. Achievements (Milestone 7 step 2)

`AchievementBook` (Domain) keeps one counter per `AchievementKind` (`Add` for event counts, `RaiseTo` for
"highest so far" values like level and buildings owned) and the claimed tiers per achievement id; it raises
`GoalReached` once when a counter crosses the next unclaimed goal. `AchievementDefinition` (ScriptableObject, GameContent →
Achievements) holds the name, kind and tiers (goal + gems). `AchievementService` (Scripts/Achievements) listens to farming,
production, orders, placement, the train, land and level-ups, syncs the "highest so far" counters on load, and pays gems on
`Claim`. `AchievementsPanel` is the Goals screen + the Goals button badge. Saved in `SaveData.achievements`
(counters by kind name, claimed tiers by id).

## 6g6d. Fruit trees (Milestone 7 step 3)

A fruit tree is a building whose `BuildingDefinition.fruit` points at a `CropDefinition` with `growsOnTree = true`.
It reuses farming: the fruit is a crop in `FarmPlots` keyed by the tree's instance id (saved in `cropPlots` like a
field's crop). `FarmingController.EnsureTreeGrowing` starts it when the tree is added (or loaded without a crop), and
`TryHarvest` calls `FarmPlots.TryHarvestAndRegrow`, which keeps the crop and restarts its timer. The fruit's growth
sprites are the whole tree (unripe / ripe fruit), drawn in place of the plain tree sprite, without the crop sway.
`FieldPanel` shows a selected tree's timer (and leaves tree fruit out of the field crop picker).
Placeholder tree art is drawn from `tree.png` by `PlaceholderArtGenerator.CreateFruitTree/CreateFruitStages`.

## 6g7. Ambient life (Milestone 6 step 1)

* **Crop sway (v0.45.43):** full-grown crops with `CropDefinition.swaysWhenGrown` (all field crops; rule in `GrowthStages.SwaysAt`) use
  `Materials/CropSway.mat` (`Shaders/SpriteSway.shader`, Universal2D pass). Their sprites (`Art/Crops/Plants/*.asset`, built by
  `Editor/CropPlantSprites.cs`) have one mesh strip per plant, all with the root on the same texture line (`_Root`): only what is
  above that line bends, so roots never move. Relies on each crop sprite being its own texture (no atlas).
* **Chimney smoke:** `BuildingDefinition.chimney` = chimney top on the sprite (0–1 from bottom-left; 0,0 = none), set by
  setup from measurements of the AI art (`ProjectSetup.ChimneyPoints`) and editable in the Inspector. `ChimneySmoke`
  (World/ChimneySmoke) scans for factories with an active job twice a second and emits pooled puff sprites on the Effects layer.
* **Floating badges:** `FloatBob.Place(transform, pos)` replaces direct `localPosition` writes for the ready, hammer and padlock badges.
* **Train cycle (v0.42.0):** `TrainMover` draws the train from the rules once per frame (no coroutines): `State` is the 12-state
  `TrainState` enum (WaitingForLoading, Loading, ReadyToSend, Departing, Traveling, Returning, ArrivingAtStation,
  WaitingForCollection, DepartingToMountain, EnteringTunnel, InsideTunnel, ReturningFromMountain), derived from the rules' phase and
  its own driving state, so a save always restores into the right place (Loading/Collecting: standing at the platform; Away: out of
  sight; Turnaround: inside the mountain; a train that is due while the app is closed simply drives in on loading). Cycle: a new train
  comes out of the mountain with empty boxes and stops at the platform → loaded → **Send keeps it visible**: it accelerates and drives
  forward (+Y, up-left) until the whole train is beyond `mapEndY + exitMargin`, only then is it hidden → travel time → it comes back
  from the same end along the same railway and brakes onto the exact stopping point → rewards collected wagon by wagon (the lid lifts
  off) → it drives to the mountain and goes into the tunnel wagon by wagon → inside, wait `tunnelWaitDuration` → the next train comes
  out. Positions are **distances along a `TrainPath`** (waypoints in grid cells, extended in a straight line past both ends); the
  locomotive is at the front distance and wagon k is that minus its spacing, so every wagon follows the same route. `TrainMovement`
  integrates speed (cruise `departureSpeed` / `arrivalSpeed`, `acceleration`, `deceleration`, braking onto the target). The tunnel is
  a `SpriteMask` on the far side of `portalY` that the train renders inside of; the mountain draws over the part still behind it.
  Facing: the locomotive picture faces up-left; going back down-right it shows the optional `train_engine_back` picture at the
  lower end, or without it trails behind its wagons (reversing). Everything is tunable on the `TrainMover` in the Inspector; `SpeedMultiplier`
  and the clock make tests fast. Station on top: the train is drawn one sorting step above the station where it stands beside it.
* **Moving train (step 2, older):** the first version of `TrainMover` listened to `Arrived/Departed` and moved one sprite from
  `enterFromY` to `stopY` and on to `exitToY`. Replaced by the cycle above; the station building
  always keeps its own empty-platform picture (v0.24.2: the combined "station with train" image was removed).
  Visual only; crates can be loaded while it is still rolling in.
* **Street life (step 3):** `StreetLife` (World/StreetLife) builds a graph from the `RoadTilemap` cells and moves pooled
  agents cell to cell (no U-turns except at dead ends). People: `3 + Residential buildings` (max 10), sidewalk offset,
  random short stops, sprite flipped to face the way they walk. Cars (2): right-hand lane; car sprites are drawn along the
  grid X axis and mirrored for the Y axis; front sprite when driving towards the viewer (−X/−Y), back sprite otherwise.
  Objects layer with pivot sorting. No colliders, so taps go straight through.

## 6g8. UI polish (Milestone 6 step 4)

* `PanelTransition`: added by the scene builder to every panel `Root` and the action bars. On `OnEnable` (play mode only)
  it fades a CanvasGroup in and either pops the `Window` child (0.9 → 1.03 → 1) or slides the panel up 60 px. Closing is instant.
* `RewardFlyer` (canvas layer `RewardFlyLayer`, above the panels): watches `Wallet.Changed` / `PlayerProgress.Changed` and
  flies 1–8 pooled icons on a curved path from the last tap (Input System `Pointer`, last 1.2 s) or the screen centre to
  the Coins / Gems / Level pill. Increases only.
* `PressScale`: added by `ButtonSounds` to every button (except top-bar pills): squash to 0.93 while pressed.

## 6g9. Decorations (Milestone 6 step 5)

Decorations are ordinary `BuildingDefinition`s with `category = Decoration` (no recipes, no build time, `maxCount` 0), so
placement, moving, saving and land rules all apply unchanged. `BuildingShopPanel` has one tab per `BuildingCategory`
with something for sale (v0.27.2: Houses, Town, Factories, Farm, Decorations; order in `BuildingShopPanel.TabOrder`),
cloned at runtime from a `ShopTabView` template with the picture of the category's first building.
v0.32.1: both screens are full windows built by `SceneBuilder.BuildShopFrame` (wooden frame, awning, sign, close); the
category window's sign shows the category name, Back returns, and big `ShopItemView` cards (built/max, bonus, picture,
price button or "Level N" / "Built" / "Max") scroll sideways. The category tabs were removed.
v0.27.3: the shop opens on a **category screen** first (`ShopCategoryCardView` cards: coloured ribbon, one of the
category's buildings in a meadow scene from `PlaceholderArtGenerator.CreateBuildScreenArt`, "N buildings" or the
unlock level, and a badge counting what can be built right now). Tapping a card opens that category's list; Back returns.
The layout, names and art are our own; we don't copy another game's store screen (CLAUDE.md rule 10).
v0.27.4 (owner's design): blue-framed window with a tiled awning (`PlaceholderArtGenerator.AwningPath`), wooden BUILD
sign, round close button, ribbon + picture per category (`BuildingShopPanel.cardRibbons/cardPictures`, AI art in
`Art/UI/Build`, imported with `AiArtImporter` Kind.Ui), red round badges. Top-bar pills have icons (level star, coin,
gem, barn).

## 6g6e. Weekend events (Milestone 7 step 4)

`WeekendCalendar` (Domain) turns a local day index into a weekday, the weekend's key (its Saturday) and the rotation
index. `EventProgress` (Domain) holds the key, event id, points and claimed prizes; `Begin` resets it for a new weekend.
`EventDefinition` (ScriptableObject) = name, description, `pointsFrom` (an `AchievementKind`), three `EventMilestone`s
(goal, coins, gems, optional event-only decoration). `WeekendEventService` (Scripts/Events) picks the event from the
calendar (`Tick`, called every second by `EventPanel`), counts harvests / products / orders, pays prizes, keeps the
set of unlocked decorations and filters the shop (`BuildingShopPanel.SetListingFilter`). `EventPanel` = the town button
+ window. DEV "Start weekend event now" runs one from today for two days. Saved in `SaveData.events`.

## 6g6p. Rotating buildings (v0.40.0)

`PlacedBuilding.Flipped` (Domain) + `PlacedBuilding.SizeFor(size, flipped)` (footprint X/Y swap). `Town.TryAdd(...,
flipped)`, `Town.TryMove(id, origin, flipped?)`, `Town.TryRotate(id)` (refused if the turned footprint doesn't fit).
Saved as `BuildingSaveData.flipped` (new field, old saves = false). `BuildingView.SetFacing`: the definition's optional
`FlippedSprite`, else the normal sprite with `flipX` (mirrored around the pivot = the footprint's bottom corner, which
matches the swapped footprint). `BuildingView.PointLocal(point)` maps effect points (chimney, grain, dust, Z) onto the
current facing. `PlacementSystem.Rotate()` turns the move/placement preview (Confirm keeps it, Cancel restores it) or a
selected building in place; `PointerInput.LongPressed` (0.45 s still) → `PlacementSystem` picks the building up into
Moving, and the release is no tap. HUD: Rotate buttons in the selection and placement bars. Art: `<id>_l.png` /
`<id>_r.png` in Sources import as the normal and rotated pictures (the right one with the footprint swapped); without
`_r`, the building rotates by mirroring.

## 6g6q. Oversized pictures fit their plot (v0.40.2)

`SpriteFit.ForFootprint(sprite, footprint)` (Scripts/Building): when a building picture's visible part is more than
`Tolerance` (1.15x) wider than its footprint diamond ((X + Y) / 2 cells), it returns a runtime sprite over the same
texture and rectangle with a higher pixels-per-unit (visible width = plot width) and the pivot moved to the bottom-centre
of the visible part. The visible part is read from the sprite's Tight mesh. Cached per sprite and plot width (turning
keeps it). `BuildingView.FacingSprite` / `Fitted(...)` and the seasonal tree pictures go through it, so `PointLocal`,
outlines and hit tests use the fitted sprite. The AI art importer still gives the sharpest and lightest result.
Editor side, `DroppedArtFitter` (AssetPostprocessor) handles large building pictures put straight into the Art folder:
`AiArtImporter.TryMeasureDropped` measures them like the importer (lower 40% walls, alpha >= 0.5) and sets the
importer's pixels-per-unit and pivot; faint haze (alpha < 32) is cleared and the texture capped at 1024 px. Such
sprites are not 128 px per cell, so `SpriteFit` leaves them alone.

## 6g6r. Production window (v0.41.0)

`FactoryPanel` is a modal window built by `SceneBuilder.BuildFactoryPanel` with the Build screen's wooden frame
(`BuildShopFrame`): a dimmer (Button → `CloseRequested`), the sign (factory name), ‹ › (`NavigateRequested(id)`, the HUD
selects that factory, order = `ProductionController.BuiltFactoryIds`), the Collect tray, a shelf of `QueueSlotView`
baskets (radial progress ring, gold glow + one bounce when a job turns ready, `Pop()`), the padlock basket (+1 slot) and
the product badges (`RecipeButtonView`). The window's container sits just below the selection bar, so Move / Rotate /
Remove stay usable. Queuing flies a copy of the product icon (`FlyLayer`) into the target basket. Game rules are unchanged
(`ProductionController` / Domain). `PanelTransition` now grows windows from 0.92 with a small overshoot (0.3 s) and has
`Close(onClosed)` (reverse, 0.18 s); `MotionPreferences.ReduceMotion` (PlayerPrefs, Settings button) makes it instant and
skips flying icons, pops and bounces. Art: `PH_UI_Basket/BasketLocked/Ring/Glow` drawn by `PlaceholderArtGenerator`;
owner art via the importer (`production_basket`, `production_basket_locked`).
v0.42.0: tap and long press no longer mix. `TownHudController.Refresh` shows the Move/Rotate/Remove `selectionBar` only for a
selected building that has no window of its own; a building with a window (factory, field, house, station, depot,
construction) shows just the window. Long press goes straight to `Mode.Moving` ("Edit mode": pill `editModePill`,
placement bar with `removeEditButton`); `PlacementSystem.OnLongPressed` suppresses `StateChanged` for the in-between
Selected state so the window never flashes; `RemoveSelected` also works in Moving (it puts the building back first).
v0.42.0 edit-mode look: `BuildingView.SetLifted` raises a picked-up building (about 75% of the way up in 0.1 s, easing just past its height and settling by 0.4 s, with a small
`PopAnimator` squash; putting it down falls in 0.12 s, dips about a third of the height into the ground and eases back out smoothly with a small landing squash; times measured from
the reference recording; drawn in front, Anchor stays on the ground; instant with Reduce motion). `FootprintHighlighter.ShowEdit` draws one soft diamond shadow and a lime
(red when blocked) corner arrow under each lower edge instead of cell tiles. `PointerInput.LongPressProgress` drives
`LiftCue`, the yellow arrow above the building during the hold. Tapping another building in edit mode places the held one
(or sends it back to its old spot when blocked) and picks the tapped one up; Place and Cancel end edit mode (no window).
`CueSprites` draws its pictures in code (signed distance shapes), so there are no art files for them.
v0.42.0 tap feedback: `PlacementSystem.BuildingTapped` (raised for any building tapped in Idle/Selected mode, before the tap is handled) drives `TownEffects.OnBuildingTapped`: a gentle `PopAnimator` squash (`tapPopStrength`), `TapGlow` (a soft white rim made from offset sprite copies like `SelectionOutline`, 0.6 s; homes and decorations only), `DustPuffs` (a dozen cloud sprites drifting out from the footprint's front edges) and `TapPill` (a dark name pill under the building, shown for everything except factories and farms, which open their own window; homes add "Happiness N", happiness decorations "+N happiness"). Bump, glow and dust are skipped with Reduce motion. `CueSprites.Puff` and `CueSprites.Pill` are drawn in code too. Device check needed: how the glow, dust and pill look and feel on a phone.
v0.41.1: the products moved to their own wooden tray (`Root/Products`) under a shorter window; empty baskets show no
ring; the +1 slot price is a coin pill. `DroppedArtFitter` (version 2) also resets a picture that is normal-size again
to 128 px per cell and the importer's pivot (`AiArtImporter.TryStandardSettings`): before, a normal picture that replaced
a large one kept the large one's fit and was drawn ~6x too small.
The output area is a machine: `CollectTray` is a teal cabinet with a lamp (`collectLamp`: green while a product is ready),
an output screen (Glow + Icon, the factory itself faded when nothing is ready), a chute and the Collect button. The shelf
is a conveyor belt (`BeltScroller` slides a tiled `PH_UI_Belt` strip, clipped by a mask, while the factory is working;
still with Reduce motion). `-only a,b` limits an importer run to those sources.

## 6g6o. Phone back button and quit dialog (v0.39.0)

`BackButtonHandler` (Scripts/UI, one per scene on the canvas, built by `SceneBuilder.BuildQuitDialog` as the last
child so it draws on top) reads the back button (Input System `Keyboard.escapeKey`, which Android's back button maps
to). Order: quit dialog open → close it; otherwise press the top-most active Back/Close/Cancel/Deselect button in the
canvas (later in the hierarchy = drawn on top; a BackButton in the same window wins, so the shop steps back to its
categories; DEV buttons ignored); nothing open → show the quit dialog ("LEAVING?", Stay / Quit). Quit calls
`BeforeQuit` (the town's `SaveNow`, set by `TownSceneController`) and then `QuitApplication` (`Application.Quit`,
replaceable in tests). New windows only need a button named CloseButton (or BackButton) to work with it.

## 6g6n. Living production buildings (v0.37.0, Feed Mill first)

`WorkingAnimation` (Scripts/Building) on `BuildingDefinition.Working`: points 0-1 on the sprite (like the chimney
point) for the idle sleep letters, a falling stream (chute tip, fall distance, colour), dust puffs, a carrier's walk
(from → to, carrying a sack one way), a worker on the spot, and the rumble strength. `ProjectSetup.WorkingAnimations`
holds the measured values (re-measure if the art changes; setup rewrites them every run).

`FactoryLife` (Scripts/Effects) scans `ProductionController.BuiltFactoryIds()` / `IsWorking(id)` twice a second and
shows each factory idle (Z letters) or working (grain stream, dust; workers and squash-and-stretch are still supported but switched off for every building since v0.39.1 at the owner's request; rumble is skipped
while a `PopAnimator` plays). Particles are pooled sprites on the Effects layer; workers are children of the building
with a `SortingGroup`, so they are drawn in front of their own building but behind buildings in front of it. Everything
is driven by `Step(dt)` so the editor preview can render frames:
`PreviewCapture.CaptureMillLifeFromCommandLine -previewOut Logs` → `Logs/MillLife/frame_*.png`
(`Documentation/Images/FeedMill_Life.gif`). To add another building, measure its points and add it to
`ProjectSetup.WorkingAnimations`. v0.38.0 added Bakery, Sugar Mill, Creamery, Juice Press, Chicken Coop and Dairy Shed;
`-buildings bakery,sugar_mill,...` renders frames for any of them into `Logs/Life_<id>`
(`Documentation/Images/Factories_Life.gif`).

## 6g6m. Roads, paving and landscape tools (v0.36.0)

Domain (`Domain/Town/Landscape.cs`): `Terrain` gained DirtPath, BrickLane, Boardwalk, CheckerTiles, StoneSlabs, Meadow
(appended; saved by name, no migration). `LandscapeTool` (Ground/Roads/Paving), `LandscapePalette` (styles per tool and
their names), `TerrainRules.IsRoad/IsPaving/IsBlocking` (all roads block), `RoadRoute.Path` (grid route with at most one
corner), `RoadJoins.Mask` (which sides touch a road), and `LandscapeEdit` strokes (`BeginStroke/EndStroke`,
`UndoLastStroke`) plus `Check` (dry run for the route preview).

`JoinedRoadTile` (Scripts/Grid) is a `TileBase` with 16 sprites indexed by the neighbour mask; it refreshes its four
neighbours. `RoadTileBuilder` (Editor) draws the 16 kerbed pictures per road style from the flat tile PNG into
`Art/Environment/Tiles/Roads` (ProjectSetup: missing ones; AiArtImporter: styles whose texture was imported). The
starter map's roads use the joined Stone road tile.

`LandscapeController.Begin(tool)`: paving/ground paint freehand (one stroke per drag or tap); roads draw a pending
route (`SetRoute`, `FlipCorner`, `LayRoute`, `DiscardRoute`) shown with the cell highlight sprites (green/red) and a flag
(`PH_RouteFlag`). `Confirm` = lay route or Done; `Back` = discard route or Cancel; `SelectEraser`; `Undo`.
`LandscapePanel` renders the bar from the controller state (`Render(...)`, also used by the editor preview).
Three seeds: `roads_tool`, `paving_tool`, `landscape` (`BuildingDefinition.LandscapeTool`, shop order Roads, Paving,
Landscape).

## 6g6l. Settings, credits, app icon, store screenshots (v0.35.0, launch prep)

`SettingsPanel` (Scripts/UI) is the town's settings window, built by `SceneBuilder.BuildSettingsPanel` in the
wooden Build-window frame (`BuildShopFrame` now takes an optional size): music/sound sliders (`AudioPreferences`),
Privacy policy (opens `AdsConfig.PrivacyPolicyUrl`, or explains it isn't set yet), Credits (a second framed window
scrolling `Data/Text/Credits.txt`, `{version}` replaced), Privacy & ads (UMP form, only when
`IAdService.PrivacyOptionsRequired`) and the version. The town's round menu button opens it. (v0.45.24: the Main
menu button and `MainMenuController` were removed with the main menu.)

`AppIconTools` (Editor) draws a placeholder `Art/AppIcon/AppIcon.png` (1024²) or imports `app_icon.png` from the art
Sources folder (centre square, scaled, opaque), and sets it as the default icon. Unity 6.6 has only adaptive icons on
Android (min SDK 26), whose launcher shows the middle two thirds of the layer, so the adaptive background
`AppIcon_Adaptive.png` is the same picture shrunk to 75 % with its edge pixels stretched outwards (about 89 % of the
picture stays visible); the foreground layer is transparent. Called from `ProjectSetup.Run` and `AiArtImporter.Import`.

`PreviewCapture.CaptureStoreFromCommandLine` (-storeOut, default `Documentation/Store`) renders six 1920×1080 store
screenshots without the DEV button and without the green placement footprint.

## 6g6k. Landscape painting (v0.34.0)

`LandscapeEdit` (Domain): one paint session (before/after per cell, rules: editable = own land and not the railway;
water/road never under a building). `LandscapeMap` (Domain): the saved painted cells. `TerrainRules.IsBlocking`.
`LandscapeController` (Scripts/World) is an `IPointerDragHandler` (priority 200, only while painting) and listens to taps;
it sets tiles on the ground / road / water tilemaps, updates `GridOccupancy.SetBlocked`, and suspends placement taps
(`PlacementSystem.TapsSuspended`). Saved cells are painted before `IsoGrid.Build` on load so blocking is right.
`StreetLife.RefreshRoads` re-reads roads after Done. The shop card is a `BuildingDefinition` with `landscapeTool` (never
placed; `PlacementSystem.BeginPlacement` refuses it). `LandscapePanel` is the paint bar. Saved in `SaveData.landscape`.

## 6g6j. Seasons (Milestone 8 step 4)

`SeasonCalendar` (Domain): month → `Season`, `At(utcMs, offsetMs)`, `Next`. `SeasonController` (Scripts/World) checks the
season every 2 s, swaps the grass tile on the ground tilemap (`Tilemap.SwapTile`, other tiles untouched), swaps the
decoration tree's sprite, and runs a small pool of falling sprites that wraps around the camera view. Seasonal decorations
have `BuildingDefinition.seasonal/season`; the shop hides them out of season via `BuildingShopPanel.AddListingFilter`
(filters from events and seasons add up). `SaveData.lastSeason` remembers the announced season. Season grass and trees
are recoloured from the current grass/tree art by `PlaceholderArtGenerator.CreateSeasonArt` (delete them to regenerate
after new art). DEV "Next season (test)".

## 6g6i. Collections (Milestone 8 step 3)

`CollectionBook` (Domain): `CollectionSetSpec`s (id, source `AchievementKind`, drop chance, item ids), item counts,
completions, `Roll(source, random)` (one item of a set fed by that source, at its chance), `TryComplete` (uses one of
each). `CollectionDefinition` (ScriptableObject) holds names, icons and rewards. `CollectionService` rolls on harvest /
factory collect / delivered order, pays on Complete, has a DEV `DevFindItem`. `CollectionsPanel` + `CollectionRowView`
are the window; the chest button sits under the menu button. Saved in `SaveData.collections`.

## 6g6h. Happiness and home coins (Milestone 8 step 2)

`TownHappiness` (Domain): footprint gap distance, a home's happiness from `HappinessSource`s within a radius (capped at
100), coins per hour (base × (1 + happiness/100)). `HomeCoins` (Domain): last-collected time per home, pending coins up to
a cap, `Collect`. `BuildingDefinition.happiness` is set per decoration. `HappinessController` (Scripts/Town) tracks
finished Residential buildings, shows coin bubbles, collects on tap (tap interceptor) and raises `Rewarded` for the
floating "+coins". `HomePanel` is the selected home's panel. Saved in `SaveData.homeCoins`.

## 6g6g. Delivery truck (Milestone 8 step 1)

`DeliveryTruck` (Domain): AtDepot / Away, `TruckLoad`s of several `TruckLine`s, `TryLoad` (all lines or nothing),
`SendOff` (needs one load; the earnings become the `Cargo`), `UpdateReturn` (hands over the cargo and parks with new loads),
`ReturnNow`. `TruckLoadGenerator` picks different items per load from the order candidates. `TruckController`
(Scripts/Truck) runs it at the finished Truck Depot, pays the cargo on return (coins, XP, materials into the barn),
shows the badge, and calls back with ads or gems. `TruckPanel` + `TruckLoadView` are the depot panel. Saved in
`SaveData.truck` (state, return time, loads, cargo). DEV "Unlock everything" now goes to level 12.

## 6g6f. Skipping waits with gems (v0.29.1)

`TimeSkip.GemCost(remainingMs)` (Domain) is the one price rule: 1 gem per started minute, at least 1. It is used by
`ConstructionSites.GemCostToFinish`, `FarmingController.GemCostToFinish/FinishWithGems` (crops and fruit) and
`ProductionController.GemCostToFinish/FinishWithGems` (the active job; later jobs move up). `FieldPanel` and
`FactoryPanel` show the blue gems button next to the ad button.

## 6g6s. Sprite sheet character animation (v0.43.0)

* `Domain/Animation/FrameSequence`: clips played in order, the last one looping; the frame is a pure function of
  elapsed time × fps (no drift, no skipped frames). EditMode tests: `FrameSequenceTests`.
* `CharacterAnimation` (ScriptableObject): frames + named clips, made by `Editor/CharacterSheetImporter`
  (frame detection in `Editor/SpriteSheetSlicer`, tests `SpriteSheetSlicerTests`, `DogAnimationAssetTests`).
* `SpriteSheetAnimator` (on a SpriteRenderer): plays a clip order; Inspector settings: frames per second (24),
  playback speed, scale, flip, start delay, replay-after (testing). Only swaps the sprite when the frame changes.
* `GridSpot`: keeps an object at a grid cell + offset (in cells). Cosmetic, occupies nothing.
* v0.43.1, the dog runs along the street: `Domain/Animation/StreetRunner` (tests `StreetRunnerTests`) is the state machine
  sit → stand up → start (speeding up) → run → slow down near the end → stop on the run frame closest to standing
  (`CharacterAnimation.StopFrame`) → sit down (stand-up frames backwards) → turn round → sit → back. While running, every
  run frame moves exactly one **stride** (`CharacterAnimation.RunStridePixels`, measured by the importer from how far the
  paws slide per frame, ~9.5 atlas px), and the run's frame rate is speed ÷ stride, so paws never slide, also while slowing.
  Delta-time based, cut into ≤ 20 ms steps (same result at any frame rate). Running frames are lowered where a paw is down
  (smoothed, so no hopping): no floating.
* `World/StreetDog` (on the Town's `World/Characters/Dog`, built by `SceneBuilder.BuildStreetDog`) finds the street on the
  road tilemap (the row or column through `DogCell` (19,16), up to `DogRunCells` 8 each way), moves the dog along it on the
  near edge, mirrors it to face its way (the run art faces left), and shows the runner's frame through `SpriteSheetAnimator`
  (`DrivenExternally`). Inspector: Run Speed (0 = matched to the legs: stride × fps × playback speed ≈ 0.66 u/s), Sit Seconds,
  Slow Down To; frame rate, playback speed and scale stay on the animator. Objects layer, pivot sort: depth follows the feet.
* Preview: `PreviewCapture.CaptureDogFromCommandLine -previewOut Logs` → `Logs/Dog/Close` (24 fps run start), `Logs/Dog/Trip` (whole trip) + `Logs/Dog_Wide.png`.

## 6g6t. Flowing grass and ground details (v0.43.2)

* Grass used to squeeze a whole grass picture into every 128 × 64 tile, which looked like fine noise repeated per cell.
  Now `Editor/GrassFieldArt` draws (in code, original art) one seamless grass texture spread over a **4 × 4 block of cells**:
  calm base green, soft low-contrast leafy tufts, gentle light/shade. `Grid/PatternTile` (a `TileBase`) shows each cell its
  piece (x mod 4, y mod 4), so the grass continues across cells with no edges. One per season (`PH_Tile_GrassField[_Season]`);
  the starter map, `SeasonController` and the landscape painter all use them (falling back to the old tile if missing).
* `World/GroundDetails` scatters pebbles, mossy rocks, flower clumps and dirt patches (one atlas, `PH_GroundDetails.png`) in a
  fixed pattern; each shows only on plain empty grass (not on roads, water, rails, fields, painted styles or under buildings)
  and in the right season (flowers spring/summer, no dirt under snow). Ground sorting layer, order 1. Chances per kind,
  seed and jitter are Inspector settings. Tests: `GrassFieldTests`, `GroundDetailsFlowTests`.
* Redraw after changing the drawing code: **Greenly > Art > Redraw Grass And Ground Details**, then rebuild the scenes.

## 6g6u. Smaller land plots and edit-mode plot outlines (v0.43.4)

* Plots are 3 × 3 cells (`GameContent.landPlotSize`, start plots 4–7). `ProjectSetup.ConfigureLand` moves 6 × 6 content to it and
  re-prices the rings; the Land Owner goal tiers are scaled ×4.
* Saves: `LandSaveData.plotSize` (save schema **v2**; the v1 → v2 step marks old saves as 6). `TownSaveMapper.LoadLand` converts
  land saved with another plot size with `LandPlots.PlotsInside` (same ground, nothing gained or lost when the sizes divide).
* `LandController` draws dashed plot outlines on `PlotGridTilemap` (GroundOverlay, over the locked shading) while
  `PlacementSystem` is placing or moving (edit mode), only round land not bought yet (a border shows when either side is locked; redrawn when land is bought). Pictures: `GrassFieldArt` → `PH_PlotEdges.png` (16 edge combinations; each
  border is drawn once, by the cell on its low side). Tests: `LandPlotSizeTests`, `PlotGridFlowTests`.

## 6g6v. Forest on land not bought yet (v0.43.6)

* `World/LockedForest` plants one thing per grass cell of the map (round trees, pines, bushes, stumps, rocks, the odd pond; 12 %
  left open, 30 % get extra undergrowth) in a fixed pattern, and shows it only on locked land, never on a for-sale sign's cell.
  Buying land (`LandPlots.Changed`) clears it; seasons (`SeasonController.Changed`) swap the pictures. Not on roads, water, rails,
  fields, the lake shore or under landmarks. Objects layer, pivot at the foot (ponds: Ground layer, flat). Cosmetic, not saved.
* Art: `Editor/ForestArt` → `PH_Forest.png` (9 kinds × 4 seasons, tight meshes). Redraw: Greenly > Art > Redraw Forest.
* The locked-land overlay is now a light plain tint (no hatching). Tests: `ForestArtTests`, `LockedForestFlowTests`.
* Device check: about a thousand sprites on a new map (one atlas, so they batch); watch the frame rate on low-end phones.

## 6g6w. Land clearing after purchase (v0.43.8)

* Rules: `Domain/Land/LandClearing.cs` — `PlotState` (Locked, AvailableForPurchase, ClearingInProgress, ClearingCompleted,
  Unlocked), `LandClearing` (plot, difficulty, level at purchase, duration, start; completion = start + duration),
  `ClearingRules` (level bands, difficulty, rounding/cap, gem price, "1D 12H" format). `LandPlots.BuyWithClearing`,
  `CompleteDue(now)` (idempotent, `ClearingFinished` once per plot), `FinishNow`, `RestoreClearings`. Cells of a plot being
  cleared are not unlocked, so nothing can be built, farmed, paved or decorated there. Tests: `LandClearingTests`.
* Settings: `GameContent.landClearing` (`Land/LandClearingSettings`); XP per ring in `LandTier.clearXp`.
* Save: `LandSaveData.clearing` (plot, difficulty, level, duration, start). Remaining = max(0, end − UTC now): offline time counts.
* `LandController`: buying starts the clearing (time frozen), checks twice a second and on load (`CompleteDue` → XP, toast,
  `ClearingCompleted`, save), `FinishWithGems`; tapping a site raises `ClearingTapped` → the HUD's confirm dialog.
* `World/LandClearingSites`: the building site per plot (truck + crane + log, bulldozer, workers incl. jackhammer, barriers with
  blinking lamps, sign, log pile, dirt, last trees/rocks; more on harder plots), looping motion, paused off screen, dust puffs +
  "Land cleared!" when done. Art: `Editor/ClearingSiteArt` → `PH_ClearingSite.png` (Greenly > Art > Redraw Clearing Site).
* `UI/ClearingTimerLayer`: a pooled countdown bar per site (dark track, blue masked fill eased to the real progress, golden
  clock, outlined white time), nudged apart when bars overlap. `LockedForest` hides on plots being cleared.
* Preview: `PreviewCapture.CaptureClearingFromCommandLine -previewOut Logs` → `Logs/Clearing_Still.png` + `Logs/Clearing/`.
  Tests: `LandClearingFlowTests` (two at once, level-up, finish with gems), `LandFlowTests` (buy, restart, finish).
* Not done: server time (the game is offline-first, so the device clock is trusted, as for every other timer).

## 6g6za. Land prices by level (v0.44.3)

* `Domain/Land/ExpansionRequirements.cs`: `ExpansionRequirement` (coins, population, axes, shovels, saws), `ExpansionTable`
  (rows by level, interpolated). `LandPlots` keeps a frozen price per plot on offer (`AssignOffers`, `TryGetOffer`,
  `RestoreOffers`) and the purchase count `Expansions`. Settings: `GameContent.landExpansion` (`Land/LandExpansionSettings`:
  unlock level, rows, plot overrides). Save: `LandSaveData.offers`, `expansions`.
* `LandController`: `RequirementFor`, `IsLevelReached`, `HasPopulation` (population from `PopulationService` via
  `SetPopulation`), `CanAfford`; `TryBuy` checks all, then pays coins + tools in one go. `LandTier` only gives clearing XP.
* `LandPanel` (v0.44.4: the Expansion Conditions window, built by `SceneBuilder.BuildLandPanel`): pooled
  `ExpansionCardView` cards per requirement, width from the card count, BUY → the HUD's `ConfirmDialog` →
  `LandController.BuyMissingTools` (exactly the missing ones, gems + barn space checked first), EXPAND → `TryBuy`.
  Tests: `ExpansionWindowFlowTests`. Tests: `ExpansionRequirementsTests`, `LandRequirementsFlowTests`, `LandFlowTests`.

## 6g6z. Expansion tools (v0.44.2)

* `MaterialDefinition.expansionTool` / `gemPrice`; seeds axe, shovel, saw (`ProjectSetup.MaterialSeeds`, icons
  `PlaceholderArtGenerator.RenderToolIcon`, importer specs for owner art). `Inventory/MaterialReward` (`Give`: barn or coins
  when full; `GemCost`: price × missing). `EventMilestone.material`, `CollectionDefinition.rewardMaterial`; the services take
  the inventory. `ProjectSetup.ConfigureToolRewards` fills daily/event/collection rewards. Tests: `ExpansionToolsTests`.

## 6g6y. Fixed land (v0.44.1)

* `LandPlots.SetReserved(plot rectangles)` / `IsReserved`: never for sale (no sign, no outline, `BuyWithClearing` refuses).
  `GameContent.landReservedPlots` (set by `ProjectSetup.ConfigureLand`), applied in `TownSceneController` and the previews.
  Land already owned there stays owned. Tests: `ReservedLandTests`.

## 6g6zw. Feed Mill V1 static test (v0.45.25, Phase 1)

* `Editor/FeedMillTest` (Greenly > Tests > Build Feed Mill V1 Test Scene, or
  `-executeMethod TownBuilder.EditorTools.FeedMillTest.BuildFromCommandLine -previewOut Logs`) copies the Blender render
  `3D modal/renders/Feed_Mill_V1_preview.png` byte for byte to `Art/Tests/FeedMill_V1/`. It is not used by the game: the
  `feed_mill` definition keeps `PH_Building_feed_mill`.
* The footprint is measured from the picture (`Measure`): the lowest opaque pixel of each column, a straight line fitted to
  each front edge, and the bottom corner where they meet. Result: 2:1 (26.57°), edges within 0.25 px of straight, diamond
  928 px wide, so PPU 464 (2×2 = 2 world units). The pivot is the footprint centre (512, 279.5) px = (0.5, 0.2756), as Phase 1
  asked. Production should use the bottom corner (0.5, 0.0468), rule 8. With the centre pivot some neighbours sort wrongly
  (`SortingCheck`).
* Import: Sprite Single, Tight, Bilinear, no mipmaps, Read/Write off, NPOT none, Android ASTC 6x6 at 1024 (462,384 bytes).
* `Scenes/Tests/FeedMillTest.unity` (not in the build) is a copy of the town's Grid, CameraRig, input, light and event system.
  It holds the starter buildings as static sprites, the V1 mill, the current Feed Mill on an unobstructed block for comparison,
  footprint highlights ("Footprint check") and two people for depth. `Dev/StaticTestScene` sets up the gameplay camera
  (bounds, start zoom 6) at play. Previews: `Logs/Preview_FeedMillV1_*.png`. Tests: `FeedMillV1Tests`.

## 6g6zv. Rotating gear sprite sheet (v0.45.24)

* `Editor/GearArt` (Greenly > Art > Import Gear, or `-executeMethod TownBuilder.EditorTools.GearArt.ImportFromCommandLine`) copies the owner's
  `gear_spritesheet_2x2.png` (from `-gearSource`, `Sources/` or the folder above the project) to `Art/Effects/Gear/`.
* The import is: Sprite, Multiple, four 512 px cells named `Gear_Rotation_00..03` in the order top-left, top-right, bottom-left,
  bottom-right. Pivot is the centre, FullRect mesh, 512 PPU (about 0.63 of a cell wide). Bilinear, alpha is transparency, no mipmaps,
  Read/Write off, max 1024, Android ASTC 6x6 at 1024 (467,856 bytes).
* It reuses the game's sprite-sheet animation, not an Animator: `Gear_Rotation.asset` is a `CharacterAnimation` with one looping clip
  `rotation` (frames 0-3, 24 fps). The prefab `Prefabs/World/Gear.prefab` is a SpriteRenderer (Objects layer) with a
  `SpriteSheetAnimator` (no start delay, scale 1, not mirrored). The frame comes from elapsed time, so no frames are skipped or doubled
  at any device frame rate. Every frame has the same size and centre, so the gear never moves or jitters.
* The test scene `Scenes/Tests/GearTest.unity` is not in the build. It holds gears over a checker board, over grass, and overlapping.
  The import also writes `Logs/Preview_Gear_Frame0..3.png`. Tests: `GearAnimationTests`.

## 6g6zu. Cliff wall round the land (v0.45.21)

* `Editor/CliffArt` draws the cliffs in code (`Art/Environment/PH_Cliffs.png`): four clusters of beige rock stacks, plain and
  snow-capped. `World/LandCliffs` (built at Start) places one on every cell of the ring round the land
  (`Domain/Grid/LandEdge.WallCells`), moved `edgeInset` 0.6 cells in so they stand on the edge, with random variant, size,
  mirror and jitter; gaps (and a cell either side) where the road and rail tilemaps reach the map edge. Snowy in winter.
* v0.45.22: the camera pans straight: the view centre is clamped to the land's bounding rectangle (`straightMargin` 0),
  each axis on its own, so dragging at a limit stops instead of sliding along the angled edge; at the corner tips the
  cliffs and some water show. The zoom-out limit still comes from `DiamondView` (`widestZoomShare`).
  Preview: `PreviewCapture.CaptureEdgeFromCommandLine`. Tests: `LandEdgeTests`.
* v0.45.23: no empty sea. `SceneBuilder.PaintOuterGround` fills `OuterGroundTilemap` with grass for `OuterMargin` (28) cells
  all round the land (not playable: the grid's bounds come from the ground tilemap; `SeasonController.extraGroundTilemaps`
  swaps it with the season) and draws the road and rails on out from where they leave the map (`OuterWaysTilemap`).
  `LandCliffs` now stands `cliffRows` (3) rows of cliffs, then scatters wild trees, bushes and rocks (`wildDensity` 0.3,
  season sprites from `ForestArt`) out to the margin, leaving 3-cell corridors along the exits (`LandEdge.Outside`/`Corridors`).
  The furthest the camera can see (corner of the land's bounding box) is 24 cells out, inside the margin. The edge preview
  clamps its camera the same way the game does.

## 6g6zt. The train comes back with open wagons (v0.45.20)

* `Sources/train_return.png` (an open yellow wagon) through `TrainReturnArt` (255 px per unit, pivot (0.5, 0.256): same width
  and ground point as the other wagons) to `Art/Vehicles/PH_Vehicle_wagon_return.png`, wired as `TrainMover.wagonReturn`.
* While the train is coming back, waiting to be collected and driving off into the mountain, every wagon is the open yellow
  one; each shows what its crate brings inside (`TrainController.RewardIconFor`: its building material's icon, or `coinIcon`
  for coins and XP only) until it is collected. Loading still uses the closed wagons and lids. Previews use `previewCargo`.
  The open wagons are smaller, so they sit closer together: `returnWagonSpacing` 0.8 cells. The closed wagons moved closer too:
  `wagonSpacing` 0.92 to 0.82, with `EngineLeadPull` 0.3 to 0.2 so the engine keeps its small gap.
  Test: `TrainFlowTests.FullCycle_...` (open wagons, item per crate, gone once collected).

## 6g6zs. Bigger map towards the top and right (v0.45.18)

* `SceneBuilder.MapSizeX` 48 (was 36; `MapSize` 36 along Y): 12 more cells along grid X, which moves the top-right edge out.
  Existing cells keep their coordinates, so saves are unchanged; the new land is locked forest with plots for sale.
  v0.45.19: `MapSize` (grid Y) 36 to 48 too, so the top corner moves out: the map is 48 x 48. The railway and the train's
  exit follow the new map edge.
* `DiamondView` now works in grid space (any grid rectangle, not just a symmetric diamond): `IsoCameraController.SetMapGrid`
  (from `TownSceneController`) gives it the grid; `mapInset` is in cells (0.5). The game starts centred over the start land.
  Tests: `DiamondViewTests` (incl. the longer map), `CameraInsideMapTests`.

## 6g6zr. Camera stays on the land (v0.45.17)

* The map is a diamond on screen; the camera used to stay inside its bounding rectangle, so the corners and a wide zoom showed
  the sea. `Domain/Grid/DiamondView` keeps the whole view inside the diamond (all four view corners): `MaxHalfHeight` caps the
  zoom-out, `Clamp` moves the view centre to the nearest allowed point (it slides along the edges). `IsoCameraController`
  uses it when `stayInsideMap` is on (default), with the diamond shrunk by `mapInset` (0.35 world units) so the jagged land
  edge never shows. The widest zoom is `widestZoomShare` (0.6) of the view that just fills the diamond, so there is
  always room to pan to the top, left, right and bottom. Tests: `DiamondViewTests`, `CameraInsideMapTests`.

## 6g6zq. Mountain v2 with a road bridge (v0.45.16)

* `Sources/rail_mountain_v2.png` (on a magenta panel: `KeyMagenta`) replaces the mountain picture. Its road arch is an open
  bridge. Measured placement: `MountainOrigin` (7, 10) and `NudgeCells` (-0.17, -0.64) put its three rail arches on the
  tracks (columns 7, 8, 9) and the bridge over the tunnel row. `SceneBuilder.PaintTunnelRoad` draws the road on under the
  mountain (`TunnelRoadTilemap`, drawn only, under the real road), seen through the bridge; the rock hides the rest.
* Walkers inside a footprint are no longer hidden or lifted in front (`IsoDepth.SortUp` skips it): the normal sort puts them
  behind the picture, so they are seen under the bridge and hidden by the rock.

## 6g6zp. Through the tunnel (v0.45.15)

* No road is drawn under the mountain (it stands there), so the street network was split and nobody went through the
  tunnel. `StreetLife.passageCells` (set by `SceneBuilder`: the mountain's cells on the tunnel row) join the road network
  without drawing anything: walkers and vehicles walk and drive through, and nobody starts there. Whoever
  is inside a building's footprint (`IsoDepth.Inside`) is hidden, so they disappear into the mountain on one side and come
  out of its road arch on the other. Test: `StreetDepthFlowTests.Tunnel_JoinsTheRoad_AndHidesWhoeverIsInsideTheMountain`.

## 6g6zo. Mountain lined up with the tracks (v0.45.14)

* `ProjectSetup.MountainOrigin` (8, 10) to (6, 10): the mountain picture has three rail arches about one cell apart on its
  far face; measured from the picture (arch centres against its pivot, and the rails' drawn centre 0.88 cells from the
  column edge), at x = 6 the three tracks (columns 7, 8, 9) run into the three arches. The setup moves the mountain in
  existing content (and saves follow, as it is a fixed landmark). The starter road's turn no longer follows the mountain:
  `ProjectSetup.RoadTurnColumn` 11; the road runs along the tunnel row into the mountain's far side and out of its road arch.
  Tests: `MountainSceneryTests`, `StarterRoadTests`, `TrainFlowTests`.

## 6g6zn. New engine pictures (v0.45.11)

* `Sources/train_engine_back_v2.png` (going away, on a magenta panel with see-through edges) and `train_engine_front_v2.png`
  (coming back, already facing down-right, transparent) replace the earlier pictures in the same two engine sprites. The
  importer's new `KeyMagenta` option removes the magenta panel and its purple fringe and keeps the largest shape (stray marks
  go). Re-measured on the rails: `OwnEngineAcross` 1.02, `OwnEngineBackAcross` 0.94 (`TrainOnRailsTests`).
  v0.45.12: smaller (`EngineScale` 0.68 to 0.58), on the rails at `OwnEngineAcross` 1.00 / `OwnEngineBackAcross` 0.93.
  v0.45.13: along the track the pictures don't fill their 2-cell slot evenly: leading away the engine is pulled
  `EngineLeadPull` 0.3 cells towards the wagons (no gap), coming back the wagons are pushed `EngineBackPush` 0.55 cells
  further (no overlap). Preview: `Train_Join_Away.png` / `Train_Join_Back.png` (`CaptureTrainFromCommandLine`).

## 6g6zm. Engine on the rails (v0.45.10)

* `TrainMover.OwnEngineAcross` (1.10, going away) and `OwnEngineBackAcross` (0.96, coming back) replace the old 0.74 for
  both: measured from the pictures so the engine's wheels meet the same rails as the wagons' (`PictureWagonAcross` 1.145).
  The lowest line along the track (screen slope -0.5) touching a picture's solid pixels is where its wheels meet the rails;
  `TrainOnRailsTests` re-measures it, so a new engine or wagon picture that would sit off the rails fails the test.
  Preview: `PreviewCapture.CaptureTrainFromCommandLine` (`Preview_Town_Station.png`, `Preview_Town_StationReturned.png`).

## 6g6zl. Three-track railway (v0.45.9)

* `ProjectSetup.ExtraRailColumns` (8, 7): two more tracks beside the train's track (`RailColumn` 9), on the side away from
  the station, painted by `SceneBuilder.PaintRailway` from the mountain's far edge to the map edge (they block building like
  the main track). `PaintRailEnds` draws one more piece of each just inside the mountain on `RailEndsTilemap` (drawn only,
  not blocking, since the mountain stands there) so they run into the mountain picture. The train keeps using column 9.
  Test: `TrainFlowTests` (mountain and track checks).

## 6g6zk. Loading video (v0.45.8)

* `Sources/loading_screen.mp4` (10 s, the loading picture animated) is copied by `LoadingScreenArt.ImportVideoFromSource`
  (art importer, `-only loading_video`) to `Art/UI/Loading/UI_LoadingVideo.mp4`. The project copy was then re-encoded once
  with ffmpeg to H.264 Constrained Baseline + AAC-LC (the source is High profile; Unity's own transcoding fails in batch
  mode on Windows). After a new source video, redo it:
  `ffmpeg -i Sources/loading_screen.mp4 -c:v libx264 -profile:v baseline -level 3.1 -pix_fmt yuv420p -crf 21 -preset slow -r 24
  -color_primaries bt709 -color_trc bt709 -colorspace bt709 -c:a aac -profile:a aac_low -b:a 128k -ar 44100 -movflags +faststart
  Assets/_Game/Art/UI/Loading/UI_LoadingVideo.mp4`.
* Boot scene: a `VideoPlayer` renders into a RenderTexture shown by a RawImage over the picture (same envelope crop); the
  picture shows until the first frame is ready, and stays if the video can't play. `LoadingScreen` fills the bar over the
  clip's length, sways the title with the video's sign (`LoadingScreenArt.VideoSignBoard` / `VideoSignSway`, measured every
  0.25 s), fades the title, LOADING and bar with the video's fade (8.6-9.6 s), then opens the town (v0.45.24; was the
  menu). Once the town has loaded, a tap skips the rest. Sound plays at the music volume. Tests: `LoadingScreenSceneTests`,
  `TownFlowTests.Boot_OpensTheTownDirectly_WithANewTownOnFirstLaunch`.

## 6g6zj. Fields can't be removed (v0.45.7)

* The field definition is not removable (`ProjectSetup` seed and an update for existing content via
  `BuildingDefinition.EditorSetRemovable`). Fields can still be moved; the Remove button is greyed out for them, like the
  Town Hall and Barn. Test: `FarmingFlowTests.Fields_CanNotBeRemoved_AndKeepTheirCrop`.

## 6g6zi. Walkers in front of buildings (v0.45.6)

* The Objects layer sorts by the screen height of each pivot; a building's pivot is its front corner, so a walker beside a
  big building (higher on screen than that corner but standing in front of it) was hidden behind it. `Domain/Grid/IsoDepth`
  decides on the grid: in front when nearer the viewer along X or Y; a building's picture height comes from its sprite.
* Walkers and vehicles: each holder has a `SortingGroup`. `StreetLife.SortAgainstBuildings` (every step) moves
  the holder down to `IsoDepth.SortUp` (just below the front corner of every building the walker stands in front of and
  overlaps) and the picture back up by the same amount, so it is drawn where the walker stands but sorted in front of those
  buildings and still behind the ones it is behind (e.g. in front of a field, behind the Dairy Shed across the road).
* The street dog (`alsoSort`): sorting order 1 when in front of every building it overlaps (`IsoDepth.OrderAmong`).
  Tests: `IsoDepthTests`, `StreetDepthFlowTests`.

## 6g6zh. A home and a Dairy Shed from the start (v0.45.5)

* `ProjectSetup.StarterExtras`: every new town also starts with one Cottage (13, 17) and one Dairy Shed (21, 13), added to
  `GameContent.starterBuildings` by the setup (once). They are ordinary buildings (movable, removable); older saves are not
  changed. A new town has 50 residents (Town Hall 30 + Cottage 20). Play-mode tests written for the bare town call
  `TestTown.RemoveStarterExtras` first. Preview: `PreviewCapture.CaptureNewTownFromCommandLine` (`Preview_Town_New.png`).
  Tests: `StarterTownTests`, `TownFlowTests.NewTown_HasStarterTownHall_AndStartingCoins`, `PopulationFlowTests`.

## 6g6zg. Starter roads only on starter land (v0.45.3)

* `SceneBuilder.IsStarterRoad(x, y, content)` keeps the starter streets only where `IsStarterLand` is true: the start plots
  (`GameContent.LandStartMin/Max`) and the reserved railway-side plots. Plots for sale (the forest) get no road; the player lays
  roads there with the Roads tool after buying them. The turn from the tunnel is now at column 11 (the tunnel mouth, railway
  side). Saved road edits sit on top of the scene map, so old saves need no migration (a starter road on a plot bought
  earlier disappears and can be redrawn). Tests: `StarterRoadTests`, `MountainSceneryTests`.

## 6g6zf. Tap to finish cleared land (v0.45.2)

* A plot whose clearing time runs out is no longer handed over by itself: it stays in `PlotState.ClearingCompleted` with its
  site still working, and `ClearingTimerLayer` swaps the countdown for a bobbing white bubble with a yellow "!" (a button).
  Tapping the bubble or the plot calls `LandController.Collect` → `LandPlots.Collect` (only when due, once): the plot is owned,
  the site goes in a puff of dust, "Land cleared! +XP" floats up and the XP icons fly to the XP bar (`RewardFlyer`).
  `LandController.CheckReady` (load and twice a second) raises `ClearingReady` once per plot. Finish-with-gems still hands
  over at once. No save change: a ready plot is still a saved clearing. Preview: `Logs/Clearing_Ready.png`
  (`CaptureClearingFromCommandLine`). Tests: `LandClearingTests.Collect_OnlyWhenTheTimeIsUp_AndOnce`, `LandClearingFlowTests`.

## 6g6ze. Loading screen (v0.45.0)

* Owner picture `Sources/loading_screen.png` (1920 x 1080 farm scene with a blank wooden sign) is copied as drawn by
  `LoadingScreenArt.ImportFromSource` (part of the art importer; `-only loading_screen`) to `Art/UI/Loading/UI_LoadingScreen.png`.
* Boot scene (`SceneBuilder.BuildLoadingScreen`): the picture fills the screen (`AspectRatioFitter` EnvelopeParent, pivot at the
  top, so wide phones crop the bottom and tablets the sides, never the sign); the title (the game name, Greenly since v0.45.4) sits on the sign's
  boards (`LoadingScreenArt.SignBoards`, in picture pixels); LOADING with animated dots and a green bar at the bottom of the safe area.
* `GameBootstrapper` runs `LoadingScreen.Load(Town)` (v0.45.24; was MainMenu): async load with activation held back; the bar follows
  `Domain/Loading/LoadingProgress` (never ahead of the real load, never backwards, at least 2.5 s on screen).
  Preview: `PreviewCapture.CaptureLoadingFromCommandLine` (16:9, 20:9, 4:3). Tests: `LoadingProgressTests`, `LoadingScreenSceneTests`.

## 6g6zd. Strolling family (v0.44.7, deleted in v0.45.29)

* The family (man, woman and their dog in one sprite-sheet frame) and the four placeholder townsfolk (`PH_Person_1-4`) were
  deleted with their sheets, importer entries (`CharacterSheetImporter.FamilyFront/Back`, the white-background key and
  `SpriteSheetSlicer.DetectGrid`), generator and tests. The roads' pedestrians are the rendered walkers (`StreetLife.walkerTypes`);
  the yellow street dog (`StreetDog`) is separate and stays.

## 6g6zc. Asphalt road (v0.44.6)

* `RoadTileBuilder.RenderAsphalt` draws the main road style (Terrain.Road) in code: dark asphalt, a light raised kerb with a
  darker face on every side without a road and kerb corners between joining streets, a dashed yellow centre line through
  straight pieces, bends and dead ends, and zebra crossings at junctions (3-4 joins). The other road styles keep their kerbs.
  Redraw: delete `Tiles/Roads/PH_Road_Road_*.png` and run the setup. Tests: `AsphaltRoadTests`.
* v0.45.31 redraw (our own art, after an owner look reference): 256x128 pictures at 256 px per unit (still one cell; older
  128 px pictures are redrawn by the setup). The outline is a distance field in the cell's grid units (`AsphaltShape`):
  each joining street is a band of half-width `RoadHalf` (0.64) with a round end in the middle; dead ends and lone pieces end square with rounded corners and
  a thick raised curb; a bend is a quarter ring round its corner; junction and inner-bend pavement corners are rounded
  (`Fillet`). Outside the asphalt: a raised curb stone (`CurbWidth`, shaded face on the side facing the viewer) and slab pavement
  (half-cell slabs, joints on the cell edges so tiles join). Dashes are half a cell with half-cell gaps (a dash across every cell
  edge) and follow the bend's curve; junctions have zebra crossings and crossroads a manhole. Straight pieces have look-alikes
  (`PH_Road_Road_05/10_Manhole|Drains.png`) in `JoinedRoadTile.details`, picked per cell by `RoadJoins.Variant` (about 1 cell in 5
  each); only the picture changes, not the road data or saves. Walkers walk at `StreetLife.sidewalkOffset` 0.453 cells
  (`RoadTileBuilder.PavementWalkCells`, was 0.36 on the kerb). Preview: `-executeMethod
  TownBuilder.EditorTools.RoadTileBuilder.PreviewFromCommandLine` writes `Logs/Preview_Roads.png` and `_Close.png`.
  Known limit: the 4-neighbour mask means two roads laid side by side still get a curb between them.

## 6g6zb. Vehicles (v0.44.5)

* `StreetLife.vehicleTypes`: car, van, shop van, ambulance, fire engine (owner pictures, front = driving towards the viewer,
  back = driving away; mirrored along Y), each with its length/width in cells (lane centring) and a weight (ambulance and fire
  engine rarer). 4 vehicles on the roads. Importer specs size them on screen: car 96 px (was 128), vans and ambulance 104,
  fire engine 120. v0.44.8: half that (car 52, vans/ambulance 56, fire engine 64 px at 128 px per cell, imported at double detail),
  lane offset 0.2, drive speed 0.9 cells/s (was 1.9). Tests: `VehicleArtTests`, `StreetLifeFlowTests`.

## 6g6x. Population (v0.44.0)

* `Domain/Town/Population.cs` (`TownPopulation.Count`): residents of finished buildings. `BuildingDefinition.residents`
  (Town Hall 30, Cottage 20 from `ProjectSetup`). `Town/PopulationService` recounts on buildings added/removed and on
  construction sites starting/finishing; `TownSceneController.Population`; top bar `PopulationPill` (`TopBarView.BindPopulation`).
* Not saved: always recounted from the buildings. Tests: `PopulationTests`, `PopulationFlowTests`.

## 6h0. Game font

UI text uses **Fredoka SemiBold** (`Fonts/Fredoka-SemiBold SDF.asset`, a dynamic TMP font asset made by
`ProjectSetup.EnsureGameFont`; LiberationSans is its fallback). `EditorUtil.AddText` picks it automatically and skips
TMP's synthetic bold for it. Outlined text uses `Materials/UIFont Outline Rounded.mat`. Licence: ThirdPartyLicenses.md. Placeholder art: `PlaceholderArtGenerator.CreateDecoration` (setup seeds with `Deco`).

## 6h. UI text (TextMeshPro)

All UI text is TextMeshPro (`TMP_Text` fields, `TextMeshProUGUI` components). Never add legacy `UnityEngine.UI.Text`.

* TMP is part of the UI package (`com.unity.ugui`) that the project already uses, so no extra package was added.
  Its essential resources (settings, SDF shaders, default font) live in `Assets/TextMesh Pro/` and are committed.
* Font: **Liberation Sans SDF** (SIL Open Font License, bundled with TMP), path in `ProjectSetup.UIFontAssetPath`.
  `Materials/UIFont Outline.mat` is an outline + soft shadow preset of it, used by the floating reward labels.
* Scene text is created by `EditorUtil.AddText/Label`. Button labels auto-size down to 60% so long labels fit.
  Bold uses `characterSpacing -4` because TMP's synthetic bold is wide.
* Setup imports the TMP resources on the first run. Batch mode imports packages asynchronously, so a fresh clone
  without `Assets/TextMesh Pro/` must import them with `-importPackage` first (see AssetImportGuide.md, section 6).

## 6i. Developer mode (test builds only)

`DevTools` (Scripts/Dev) holds testing shortcuts (currency, level up, unlock all, fill barn, finish timers, unlock land,
daily reward again);
`DevPanel` is the purple DEV button + panel in the HUD. `DevTools.Enabled` is true only in the Editor and when compiled
with `TOWNBUILDER_DEVTOOLS`, which `BuildTools.BuildApk` passes (`extraScriptingDefines`). `BuildAab` does not, so the
Google Play bundle has no DEV button. With a field or tree selected the button opens `DevLevelBar` (v0.45.45): pick a crop and a
growth level, and the field shows it at once (`FarmingController.DevShowLevel` → `FarmPlots.JumpTo`). "Show grid lines" (`DevGridOverlay`,
v0.45.49) draws every cell, land plot and building footprint. v0.45.53: the panel is the "DEV toolbox" (owner's Design B): a
wooden board with ten tiles, three grid-line switches (Cells, Land, Buildings: `DevGridOverlay.SetLayers`) and a New town button
that must be held for 1.5 s (`DevHoldButton`). Built by `SceneBuilder.BuildDevPanel`; art in `Art/UI/Dev`, drawn by
`Tools/ui/dev_toolbox_art.py`. Shortcuts use the normal systems (rewards, events, saving).

## 7. Save system

* v0.45.54: save schema v3. The Silo is a default building like the Barn (one per town, not in the shop, can't be removed); its
  guide task is gone. `DefaultSilo` keeps the first silo of an older save and turns each extra one into `player.keptSiloStorage`
  (30 each). Towns without one get it added on load.
* v0.45.55: two stores. `Inventory` keeps field crops (`GameContent.IsSiloItem`: crops that don't grow on trees) in the silo and
  everything else in the barn, each with its own space (`Capacity`/`Total` = barn, `SiloCapacity`/`SiloTotal` = silo;
  `CanAdd(itemId, n)` checks the right one). Silo space = `baseSiloCapacity` + the Silo building's bonus (`BuildingDefinition.isSilo`)
  + `keptSiloStorage`. Tapping the Silo opens `BarnPanel` as the Silo window (`Open(silo: true)`). The save format is unchanged.
* v0.45.56 (owner's size reference): the Barn, factories and animal farms stand on 3 x 3 cells (`ProjectSetup.BigBuildings`), homes
  stay 2 x 2 and fields 1 x 1. Pictures are refitted by `DroppedArtFitter` (import spec width 384). In older towns a building
  that no longer fits is moved to the nearest free spot on load (`TownSaveMapper`).
* v0.45.57: homes are drawn at 70% of their 2 x 2 plot, centred (`AiArtImporter.HomeScale`, `Spec.VisualScale`), so they are
  about half the Barn's width like the owner's reference; the plot stays 2 x 2 (a small yard).

* `JsonSaveStore` writes `town.json.tmp`, flushes it to disk, then `File.Replace`s it over `town.json`, keeping the old file as `town.json.bak`.
* On load, if `town.json` is unreadable it falls back to `.bak` (`LoadStatus.LoadedFromBackup`).
* `SaveData.schemaVersion` + `SaveMigrator` upgrade old saves step by step. A save from a **newer** version is
  refused (never overwritten).
* `SaveMigrator.Sanitize` repairs negative currencies, missing lists, duplicate or missing instance ids.
* Saves happen 2 s after a player action (debounced), on `OnApplicationPause(true)`, on quit and when returning to the menu.
* Timers (crops, factories, construction) will store **absolute UTC timestamps** from `IClock`, never countdowns,
  so progress continues while the app is closed. When online features arrive, `IClock` gets a server-time implementation.
* Device settings (volume) live in `PlayerPrefs` through `AudioPreferences`, not in the town save.

## 8. Adding a new system (checklist)

1. Rules and state go in **Domain** (pure C#) with EditMode tests.
2. Static content becomes a **ScriptableObject definition** with a stable `id`, registered in `GameContent`.
3. Saved state gets **new fields in SaveData** (adding is backward compatible; renaming needs a schema bump plus a migration step).
4. A **Runtime** controller is initialised by `TownSceneController`, and views subscribe to domain events.
5. UI gets a view script with serialized references. Extend `SceneBuilder` if the scene is generated.
6. Update this document and `DevelopmentRoadmap.md`.

## 9. Differences from the original ChatGPT plan (and why)

| ChatGPT plan | Implemented | Reason |
|---|---|---|
| `GameManager`, `SaveManager`, `InventoryManager`, `EconomyManager` objects in the scene | One `GameRoot`/`GameContext` + per-scene `TownSceneController`. Rules live in pure C# classes | The plan also said "avoid unnecessary singletons". This keeps systems testable and makes dependencies explicit. |
| Single scripts assembly | Three assemblies: Domain (engine-free), Runtime, Editor, plus Tests | The compiler enforces the separation of logic and rendering, compiles faster and allows fast unit tests. |
| "Isometric or Isometric Z as Y" | **Isometric** + Custom Axis (0,1,0) sorting + pivot-sorted Objects layer | Flat map with no height levels. This is the simplest correct depth sorting for buildings. |
| Characters on their own sorting layer | Characters share the **Objects** layer | Characters must sort in depth against buildings. A separate layer would always draw them on top. |
| Sorting order per object | Sort by pivot Y | No manual order numbers to maintain. |
| Manual project setup | `ProjectSetup` editor script (menu + command line) | The setup is reproducible and reviewable, with no forgotten clicks. |
| TextMeshPro UI | **TextMeshPro** since v0.7.0 (Milestone 3 step 4) | Started on legacy `Text` to keep batch setup simple; switched once the core loop worked. See section 6h. |
| "Don't use placeholder art" | Generated placeholder sprites (`PH_*`) that follow the final conventions | Lets the code and pipeline be verified before AI art exists. Replace PNGs one by one (see AssetImportGuide.md). |

### Barn upgrades with materials (v0.45.58)
Barn upgrades cost coins **and** barn materials (owner's design: materials can't be bought with coins, so upgrading takes play).
Rules live in `Domain/Economy/Market.cs` (`StorageUpgrades`), numbers in `GameContent` (Storage header), set by `ProjectSetup.ConfigureBarnUpgrades`:
max level 50 (was 10); space +25 per level, +5 more every 10 levels; coins = 200 x (level+1) + 20 x level²;
materials = Bolt, Hinge, Varnish, Planks, Bricks in that order: the first 2 kinds at first, one more every 5 levels, 1 of each plus 1 more every 5 levels.
Bolt, Hinge and Varnish are new materials (icons from `Tools/ui/barn_material_art.py`); like all materials they drop from train crates and the truck.
The Barn window shows an "Upgrade needs" row (picture + have/need, red when short). Upgrade stays tappable and says what is missing.

### Owner's building sizes (v0.45.59)
A home (Cottage) and a field are 1 x 1; the Town Hall (four homes) and the Dairy Shed are 2 x 2; the Barn, factories and other farms stay 3 x 3.
`ProjectSetup.OwnerSizes` sets the footprints. The Cottage and Town Hall pictures keep their pixels and are drawn smaller (`Spec.VisualScale`: 1/2 and 2/3);
the Dairy Shed is measured to its 2 x 2 plot. Shrinking never overlaps, so old towns keep every building where it was.
v0.45.60 (owner): the factories and other farm buildings (Bakery, Feed Mill, Sugar Mill, Creamery, Juice Press, Chicken Coop, Truck Depot) are 2 x 2 as well; only the Barn stays 3 x 3.
