# TownBuilder (working title)

An original 2D isometric farming and town-building game for Android, built AI-first with Unity 6.

> Genre inspiration: town-building and farming simulators. All art, UI, names and mechanics in this project must be original.

## Status: v0.1 playable prototype complete (Milestone 2: farming, barn, bakery, orders and levels) · Milestone 3 steps 1–2 (construction, sound) · v0.5.0

| Feature | State |
|---|---|
| Boot (loading screen) → Town: continues the save, or a new town on first launch (v0.45.24: no main menu; DEV → New town resets) | ✅ |
| 36×36 isometric map (grass, sand, lake, roads) authored in tilemaps | ✅ |
| Camera: drag with inertia, pinch and mouse-wheel zoom, map bounds | ✅ (verify on device) |
| Build shop, placement preview, validation, move, remove | ✅ |
| Coins / gems / level HUD | ✅ |
| Offline JSON save: atomic writes, backup recovery, schema migration, autosave | ✅ |
| AdMob test ads: rewarded "+100 coins", interstitial on Menu, GDPR consent ([Ads.md](Documentation/Ads.md)) | ✅ (test ids) |
| Farming: fields, Wheat/Corn growth timers, harvest, barn capacity, "Finish now" ad | ✅ |
| Barn screen: sell crops for coins, paid barn expansion | ✅ |
| Bakery: Bread / Corn Bread recipes, production queue, tap to collect, "Finish now" ad | ✅ |
| Orders and levels: order board, level curve, level-up rewards and unlocks | ✅ |
| Construction timers with ad / gem speed-up | ✅ |
| Sound effects and music (original placeholders, [Audio.md](Documentation/Audio.md)) | ✅ |
| Visual feedback: selection outline, building pops, floating "+2 Wheat" rewards, top-bar pops | ✅ |
| Sharp TextMeshPro UI text (Liberation Sans, OFL) | ✅ |
| Feed Mill + Soybean: Chicken Feed and Cow Feed (Milestone 4 step 1) | ✅ (placeholder art) |
| Animal buildings: Chicken Coop (eggs), Dairy Shed (milk) (Milestone 4 step 2) | ✅ (placeholder art) |
| Sugarcane + Sugar Mill (Milestone 4 step 3) | ✅ (placeholder art) |
| Sweets and dairy: Cookies, Cake, Creamery (Butter, Cheese) (Milestone 4 step 4) | ✅ (placeholder art) |
| Factory queue upgrades (+1 slot for coins) and an economy balance model with guard-rail tests (Milestone 4 step 5) | ✅ |
| Town tasks: guide + repeatable goals with rewards (Milestone 5 step 1) | ✅ |
| Train Station: train with 6 crates, full-train bonus, travels while the app is closed (Milestone 5 step 2) | ✅ (placeholder art) |
| Building materials (Planks, Bricks, Nails) from train crates and tasks (Milestone 5 step 3) | ✅ (placeholder icons) |
| Land expansion: buy plots around the town with coins + materials (Milestone 5 step 4) | ✅ (placeholder sign) |
| Balance model covers train, materials and land, with guard-rail tests (Milestone 5 step 5) | ✅ |
| Fixed railway + Train Station landmark (opens at level 5); full AI art set | ✅ |
| Developer mode (DEV button) in test APKs: unlock everything, fill barn, finish timers, unlock land | ✅ |
| Ambient life: swaying crops, chimney smoke from working factories, floating badges (Milestone 6 step 1) | ✅ |
| The train drives along the railway: arrives, stops at the station, leaves (Milestone 6 step 2) | ✅ (placeholder train) |
| Townsfolk and cars on the roads (Milestone 6 step 3) | ✅ (placeholder sprites) |
| UI polish: panel transitions, rewards fly to the top bar, button press squash (Milestone 6 step 4) | ✅ |
| Decorations tab: Tree, Flower Bed, Bench, Fence, Fountain (Milestone 6 step 5) | ✅ (placeholder art) |
| Automated tests: 133 EditMode + 57 PlayMode | ✅ |
| First AI art set (buildings, field, crops, items, ground) + `AiArtImporter` tool | ✅ |
| Android build | ⏳ install the Android Build Support module first |

![Town preview](Documentation/Images/Preview_Town_Placing.png)

## Requirements

* **Unity 6000.6.8f1** (Unity Hub). Add the modules **Android Build Support**, **Android SDK & NDK Tools** and **OpenJDK**.
* Git.

## Getting started

1. Unity Hub → **Add project from disk** → select this folder.
2. Open `Assets/_Game/Scenes/Boot.unity` and press **Play**. Town also runs when opened directly.
3. Controls in the Editor: left-drag to pan, mouse wheel to zoom, click to select. On a device: drag, pinch, tap.

### Useful menus

| Menu | What it does |
|---|---|
| Greenly → Setup → Run Full Setup | Recreates missing folders, settings, placeholder art, content assets, prefab and scenes (keeps existing files) |
| Greenly → Setup → Rebuild Scenes | Regenerates the three scenes (overwrites manual scene edits) |
| Greenly → Setup → Reimport Art | Force-reimports everything under `Art/` |
| Greenly → Saves → Open Save Folder / Delete Local Save | Inspect or reset the Editor save |
| Greenly → Debug → Capture Town Preview | Renders `Temp/TownPreview.png` to check art alignment and sorting |
| Window → General → Test Runner | Run EditMode and PlayMode tests |

### Command line (CI or agents)

```bash
UNITY="/c/Program Files/Unity/Hub/Editor/6000.6.8f1/Editor/Unity.exe"
"$UNITY" -batchmode -quit -projectPath . -executeMethod TownBuilder.EditorTools.ProjectSetup.RunFromCommandLine -logFile Logs/setup.log
"$UNITY" -batchmode -projectPath . -runTests -testPlatform EditMode -testResults Logs/TestResults-EditMode.xml -logFile Logs/tests.log
"$UNITY" -batchmode -projectPath . -runTests -testPlatform PlayMode -testResults Logs/TestResults-PlayMode.xml -logFile Logs/tests-play.log
```

Don't pass `-nographics` to the setup or preview commands. Textures imported without a GPU come out blank.
Close the Editor before running batch commands on this project.

### Android build (after installing the module)

1. File → Build Profiles → Android → **Switch Platform**.
2. Player settings are already set: `com.pandian47.townbuilder` (permanent Play Store id), IL2CPP, ARM64, min API 26, Vulkan + GLES3, Landscape Left.
3. Connect a phone with USB debugging enabled → **Build And Run** (APK for testing; enable *Build App Bundle* for Google Play).
4. Work through the device checklist in `Documentation/DevelopmentRoadmap.md` (Milestone 1 acceptance).

## Project layout

```
Assets/_Game/
  Art/            sprites (file names keep the PH_ prefix) and tile assets
  Data/           BuildingDefinition assets (static content)
  Editor/         ProjectSetup, SceneBuilder, PlaceholderArtGenerator, PreviewCapture
  Prefabs/        BuildingView prefab
  Scenes/         Boot, Town
  ScriptableObjects/GameContent.asset   content catalogue and new-game values
  Scripts/
    Domain/       pure C# rules (no UnityEngine): grid, town, wallet, saves
    Core/ Input/ Camera/ Grid/ Building/ SaveSystem/ UI/ World/   Unity layer
    Farming/ Factory/ Inventory/ Economy/ Progression/ Orders/ Transport/   (next milestones)
  Settings/       URP 2D renderer, pipeline asset, input actions
  Tests/          EditMode + PlayMode
Documentation/    Architecture, GameDesign, ArtStyleGuide, AssetImportGuide, GameEconomy, DevelopmentRoadmap
CLAUDE.md         rules for AI coding agents working in this repo
```

Start with [Documentation/Architecture.md](Documentation/Architecture.md).
