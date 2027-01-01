using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;
using UnityEngine.UI;
using static TownBuilder.EditorTools.EditorUtil;

namespace TownBuilder.EditorTools
{
    /// <summary>Creates the Boot and Town scenes with their full hierarchy and wired references (v0.45.24: no main menu).</summary>
    public static class SceneBuilder
    {
        public const string ScenesFolder = "Assets/_Game/Scenes";
        public static string BootPath => $"{ScenesFolder}/{SceneNames.Boot}.unity";
        /// <summary>v0.45.24: the old main menu scene; deleted when the scenes are built.</summary>
        public const string OldMainMenuPath = "Assets/_Game/Scenes/MainMenu.unity";
        public static string TownPath => $"{ScenesFolder}/{SceneNames.Town}.unity";

        /// <summary>Map length along grid Y (v0.45.19: 48, was 36: more land at the top).</summary>
        public const int MapSize = 48;

        /// <summary>v0.45.18: map length along grid X (48, was 36). With MapSize the map is 48 x 48 cells.</summary>
        public const int MapSizeX = 48;

        private static readonly Color Green = new Color(0.30f, 0.69f, 0.31f);
        private static readonly Color Red = new Color(0.86f, 0.33f, 0.29f);
        private static readonly Color Blue = new Color(0.25f, 0.55f, 0.85f);
        private static readonly Color Slate = new Color(0.36f, 0.42f, 0.50f);
        private static readonly Color PanelColor = new Color(1f, 0.98f, 0.93f, 0.97f);
        private static readonly Color PillColor = new Color(0.12f, 0.16f, 0.22f, 0.78f);
        private static readonly Color Ink = new Color(0.17f, 0.17f, 0.2f);
        private static readonly Color Dim = new Color(0f, 0f, 0f, 0.45f);

        /// <summary>
        /// Builds missing scenes (or all, when <paramref name="overwrite"/>). Assets are loaded by path AFTER each NewScene,
        /// because opening a scene unloads assets that are only held by C# references.
        /// </summary>
        public static void BuildAll(bool overwrite)
        {
            PlaceholderArtGenerator.EnsureFolder(ScenesFolder);
            if (overwrite || !File.Exists(BootPath)) BuildBoot();
            if (File.Exists(OldMainMenuPath)) AssetDatabase.DeleteAsset(OldMainMenuPath); // the game opens straight into the town
            if (overwrite || !File.Exists(TownPath)) BuildTown();
        }

        private static T LoadRequired<T>(string path) where T : Object
        {
            var asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null) throw new System.InvalidOperationException($"Missing asset {path}. Run the full setup first.");
            return asset;
        }

        private static GameContent LoadContent() => LoadRequired<GameContent>(ProjectSetup.ContentPath);

        // ================================================================== Boot

        private static void BuildBoot()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var content = LoadContent();
            CreateCamera("MainCamera", null, new Color(0.55f, 0.8f, 0.95f), 5f);
            var loading = BuildLoadingScreen();
            var boot = Go("Bootstrapper");
            var bootstrapper = boot.AddComponent<GameBootstrapper>();
            Wire(bootstrapper, ("content", content), ("loadingScreen", loading));
            EditorSceneManager.SaveScene(scene, BootPath);
        }

        /// <summary>
        /// v0.45.0 loading screen: the farm picture filling the screen (kept to its top edge, so wider or taller phones
        /// crop the bottom or the sides, never the sign), the game title on the wooden sign, and LOADING with a bar at
        /// the bottom of the safe area.
        /// </summary>
        private static LoadingScreen BuildLoadingScreen()
        {
            var ui = Go("UI");
            var canvas = CreateCanvas(ui.transform);
            Object.DestroyImmediate(canvas.GetComponent<ButtonSounds>());
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);

            var backdrop = Stretch("Backdrop", canvas.transform);
            AddImage(backdrop, new Color(0.47f, 0.7f, 0.36f), rounded: false, raycast: false);

            var picture = MakeRect("Picture", canvas.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(LoadingScreenArt.ArtPath);
            if (sprite != null)
            {
                var image = AddImage(picture, Color.white, rounded: false, raycast: false);
                image.sprite = sprite;
                var fitter = picture.gameObject.AddComponent<AspectRatioFitter>();
                fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
                fitter.aspectRatio = sprite.rect.width / sprite.rect.height;
            }
            else
            {
                Debug.LogWarning($"[SceneBuilder] {LoadingScreenArt.ArtPath} missing: import Sources/{LoadingScreenArt.SourceFileName} (Greenly > Art > Import AI Art Folder).");
            }

            // v0.45.8: the loading video over the picture, same size and crop (the picture shows until its first frame is ready).
            var clip = AssetDatabase.LoadAssetAtPath<UnityEngine.Video.VideoClip>(LoadingScreenArt.VideoPath);
            UnityEngine.Video.VideoPlayer player = null;
            RawImage videoImage = null;
            if (clip != null)
            {
                var videoRect = Stretch("Video", picture);
                videoImage = videoRect.gameObject.AddComponent<RawImage>();
                videoImage.raycastTarget = false;
                videoImage.enabled = false;
                player = ui.AddComponent<UnityEngine.Video.VideoPlayer>();
                player.clip = clip;
                player.playOnAwake = false;
                player.isLooping = false;
                player.renderMode = UnityEngine.Video.VideoRenderMode.RenderTexture;
                player.audioOutputMode = LoadingScreenArt.VideoAudio
                    ? UnityEngine.Video.VideoAudioOutputMode.Direct
                    : UnityEngine.Video.VideoAudioOutputMode.None;
            }

            // The title sits on the sign's boards, placed in shares of the picture so it follows the picture's scaling.
            // With the video: on the video's (smaller, swaying) sign.
            var size = LoadingScreenArt.PictureSize;
            var boards = LoadingScreenArt.SignBoards;
            var videoBoard = LoadingScreenArt.VideoSignBoard;
            var sign = clip != null
                ? MakeRect("SignTitle", picture, new Vector2(videoBoard.xMin, 1f - videoBoard.yMax), new Vector2(videoBoard.xMax, 1f - videoBoard.yMin),
                    new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero)
                : MakeRect("SignTitle", picture, new Vector2(boards.xMin / size.x, 1f - boards.yMax / size.y),
                    new Vector2(boards.xMax / size.x, 1f - boards.yMin / size.y), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var titleFade = sign.gameObject.AddComponent<CanvasGroup>();
            titleFade.blocksRaycasts = false;
            var title = Label(sign, "Text", ProjectSetup.ProductName, 120, TextAnchor.MiddleCenter, new Color(1f, 0.93f, 0.62f), FontStyle.Bold);
            title.enableAutoSizing = true;
            title.fontSizeMin = 40;
            title.fontSizeMax = 120;
            title.margin = new Vector4(24f, 8f, 24f, 8f);
            if (outline != null) title.fontSharedMaterial = outline;

            var safe = Stretch("SafeArea", canvas.transform);
            safe.gameObject.AddComponent<SafeAreaFitter>();
            var bottomFade = safe.gameObject.AddComponent<CanvasGroup>();
            bottomFade.blocksRaycasts = false;
            var labelRect = MakeRect("Loading", safe, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 92), new Vector2(700, 100));
            var label = Label(labelRect, "Text", "LOADING", 72, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            label.characterSpacing = 4f;
            label.richText = true; // the not-yet-shown dots are see-through (<alpha>) so the word never moves
            label.textWrappingMode = TextWrappingModes.NoWrap;
            if (outline != null) label.fontSharedMaterial = outline;

            var bar = MakeRect("Bar", safe, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 50), new Vector2(720, 40));
            AddImage(bar, new Color(0.24f, 0.15f, 0.08f, 0.9f), raycast: false);
            var track = Stretch("Track", bar, 6f);
            AddImage(track, new Color(0.12f, 0.08f, 0.04f, 0.85f), raycast: false);
            var fill = MakeRect("Fill", track, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            AddImage(fill, new Color(0.55f, 0.85f, 0.25f), raycast: false);
            var shine = MakeRect("Shine", fill, new Vector2(0f, 0.55f), Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-8f, -4f));
            AddImage(shine, new Color(1f, 1f, 1f, 0.25f), raycast: false);

            var screen = ui.AddComponent<LoadingScreen>();
            Wire(screen, ("barFill", fill), ("label", label));
            if (clip != null)
            {
                Wire(screen, ("video", player), ("videoImage", videoImage), ("signTitle", sign));
                WireArray(screen, "fadeWithVideo", titleFade, bottomFade);
                var so = new SerializedObject(screen);
                so.FindProperty("signSway").animationCurveValue = LoadingScreenArt.SwayCurve();
                so.FindProperty("fadeStart").floatValue = LoadingScreenArt.VideoFadeStart;
                so.FindProperty("fadeEnd").floatValue = LoadingScreenArt.VideoFadeEnd;
                so.FindProperty("videoAudio").boolValue = LoadingScreenArt.VideoAudio;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                Debug.LogWarning($"[SceneBuilder] {LoadingScreenArt.VideoPath} missing: the loading screen shows the picture only.");
            }

            return screen;
        }

        public const string CreditsTextPath = "Assets/_Game/Data/Text/Credits.txt";

        /// <summary>
        /// Quit dialog + phone back button (v0.39.0): wooden frame with the LEAVING? sign, a friendly message, green Stay
        /// and red Quit. <see cref="BackButtonHandler"/> opens it when the back button is pressed with nothing else open.
        /// </summary>
        private static BackButtonHandler BuildQuitDialog(Transform canvas)
        {
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);
            var container = Stretch("QuitDialog", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);
            var frame = BuildShopFrame(root, "Window", "LEAVING?", out _, out var close, out _, new Vector2(1120, 640));
            var message = Label(MakeRect("Message", frame, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -60), new Vector2(-160, -150)),
                "Text", "Leaving already?\nYour town is saved and will be waiting for you.", 44, TextAnchor.MiddleCenter, new Color(0.40f, 0.24f, 0.10f));
            var buttons = MakeRect("Buttons", frame, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 70), new Vector2(-160, 130));
            HRow(buttons, 60, TextAnchor.MiddleCenter);
            var stay = MakeButton(buttons, "StayButton", "Stay", new Vector2(360, 130), Green, out var stayLabel, 56);
            var quit = MakeButton(buttons, "QuitButton", "Quit", new Vector2(360, 130), Red, out var quitLabel, 56);
            if (outline != null)
            {
                stayLabel.fontSharedMaterial = outline;
                quitLabel.fontSharedMaterial = outline;
            }

            var handler = container.gameObject.AddComponent<BackButtonHandler>();
            Wire(handler, ("quitRoot", root.gameObject), ("stayButton", stay), ("quitButton", quit), ("closeButton", close), ("messageText", message));
            root.gameObject.SetActive(false);
            return handler;
        }

        /// <summary>
        /// Settings window (v0.35.0) of the town: wooden frame with the SETTINGS sign, music and sound sliders, reduce motion,
        /// Privacy policy / Credits / Privacy and ads buttons, version (v0.45.24: no Main menu button). Credits is a second
        /// framed window with the scrolling credits and font licence.
        /// </summary>
        private static SettingsPanel BuildSettingsPanel(Transform canvas)
        {
            var container = Stretch("SettingsPanel", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);
            var frame = BuildShopFrame(root, "Window", "SETTINGS", out _, out var close, out _, new Vector2(1240, 960));

            var body = Stretch("Body", frame);
            body.offsetMin = new Vector2(80, 60);
            body.offsetMax = new Vector2(-80, -130);
            VColumn(body, 22, TextAnchor.UpperCenter);
            var music = SliderRow(body, "Music");
            var sfx = SliderRow(body, "Sound effects");
            var reduceMotion = MakeButton(body, "ReduceMotionButton", "Reduce motion: Off", new Vector2(460, 90), Slate, out var reduceMotionLabel, 36);

            var links = MakeRect("Links", body, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980, 100));
            Prefer(links, 980, 100);
            HRow(links, 24, TextAnchor.MiddleCenter);
            var policy = MakeButton(links, "PrivacyPolicyButton", "Privacy policy", new Vector2(310, 100), Blue, 36);
            var credits = MakeButton(links, "CreditsButton", "Credits", new Vector2(250, 100), Blue, 36);
            var consent = MakeButton(links, "PrivacyOptionsButton", "Privacy & ads", new Vector2(310, 100), Slate, 36);

            var message = Label(body, "Message", "", 30, TextAnchor.MiddleCenter, new Color(0.6f, 0.25f, 0.1f));
            Prefer(message, 980, 70);
            var version = Label(body, "Version", "Version", 26, TextAnchor.MiddleCenter, new Color(0.45f, 0.42f, 0.38f));
            Prefer(version, 980, 40);

            // Credits: a second framed window over the settings, with the credits text scrolling up and down.
            var creditsRoot = Stretch("CreditsRoot", root);
            AddImage(creditsRoot, Dim, rounded: false);
            var creditsFrame = BuildShopFrame(creditsRoot, "CreditsWindow", "CREDITS", out _, out var creditsClose, out _, new Vector2(1600, 900));
            var viewport = Stretch("Viewport", creditsFrame);
            viewport.offsetMin = new Vector2(70, 60);
            viewport.offsetMax = new Vector2(-70, -120);
            viewport.gameObject.AddComponent<RectMask2D>();
            AddImage(viewport, new Color(1f, 1f, 1f, 0f), rounded: false); // invisible, catches drags
            var content = MakeRect("Content", viewport, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, 100));
            var creditsText = AddText(content.gameObject, "Credits", 28, TextAnchor.UpperLeft, Ink);
            creditsText.margin = new Vector4(10f, 10f, 10f, 30f);
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.inertia = true;
            scroll.decelerationRate = 0.12f;
            scroll.scrollSensitivity = 30f;

            var panel = container.gameObject.AddComponent<SettingsPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("musicSlider", music), ("sfxSlider", sfx), ("closeButton", close),
                ("reduceMotionButton", reduceMotion), ("reduceMotionLabel", reduceMotionLabel),
                ("privacyOptionsButton", consent), ("privacyPolicyButton", policy), ("creditsButton", credits),
                ("messageText", message), ("versionText", version), ("creditsRoot", creditsRoot.gameObject), ("creditsText", creditsText),
                ("creditsCloseButton", creditsClose), ("creditsScroll", scroll),
                ("creditsSource", AssetDatabase.LoadAssetAtPath<TextAsset>(CreditsTextPath)));
            creditsRoot.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
            return panel;
        }

        private static Slider SliderRow(RectTransform parent, string label)
        {
            var row = MakeRect($"{label}Row", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760, 90));
            Prefer(row, 760, 90);
            HRow(row, 30, TextAnchor.MiddleLeft);
            var text = Label(row, "Label", label, 40, TextAnchor.MiddleLeft, Ink);
            Prefer(text, 300, 80);

            var resources = new DefaultControls.Resources
            {
                standard = RoundedSprite,
                background = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Background.psd"),
                knob = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd"),
            };
            var sliderGo = DefaultControls.CreateSlider(resources);
            sliderGo.name = "Slider";
            sliderGo.transform.SetParent(row, false);
            Prefer(sliderGo.transform, 420, 50);
            var slider = sliderGo.GetComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0.8f;
            return slider;
        }

        // ================================================================== Town

        private static void BuildTown()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var content = LoadContent();
            var buildingPrefab = LoadRequired<BuildingView>(ProjectSetup.BuildingPrefabPath);
            var art = PlaceholderArtGenerator.LoadExisting();

            // --- GameManagers
            var managers = Go("GameManagers");
            var sceneController = Go("TownSceneController", managers.transform).AddComponent<TownSceneController>();

            // --- World
            var world = Go("World");
            var gridGo = Go("Grid", world.transform);
            var grid = gridGo.AddComponent<Grid>();
            grid.cellLayout = GridLayout.CellLayout.Isometric;
            grid.cellSize = new Vector3(1f, 0.5f, 1f);
            grid.cellSwizzle = GridLayout.CellSwizzle.XYZ;

            var ground = CreateTilemap("GroundTilemap", gridGo.transform, 0);
            var farm = CreateTilemap("FarmTilemap", gridGo.transform, 1);
            var road = CreateTilemap("RoadTilemap", gridGo.transform, 2);
            var water = CreateTilemap("WaterTilemap", gridGo.transform, 3);
            var rail = CreateTilemap("RailTilemap", gridGo.transform, 2);
            // v0.45.9: the extra tracks' last piece reaches into the mountain picture; drawn only (not blocking: the mountain stands there).
            var railEnds = CreateTilemap("RailEndsTilemap", gridGo.transform, 2);
            // v0.45.16: the road on under the mountain's bridge (drawn only, under the real road; the rock hides the rest).
            var tunnelRoad = CreateTilemap("TunnelRoadTilemap", gridGo.transform, 1);
            // v0.45.23: ground round the land out to the camera's reach (not playable: the grid's bounds come from the ground
            // tilemap), with the road and railway drawn on out through it.
            var outerGround = CreateTilemap("OuterGroundTilemap", gridGo.transform, 0);
            var outerWays = CreateTilemap("OuterWaysTilemap", gridGo.transform, 2);
            PaintStarterMap(ground, road, water, art);
            PaintRailway(rail, road, water);
            PaintRailEnds(railEnds);
            PaintTunnelRoad(tunnelRoad);
            PaintOuterGround(outerGround, outerWays, road, rail, art);

            var isoGrid = gridGo.AddComponent<IsoGrid>();
            Wire(isoGrid, ("grid", grid), ("groundTilemap", ground));
            WireArray(isoGrid, "blockingTilemaps", water, road, rail);

            var buildingsRoot = Go("Buildings", world.transform);
            Go("Crops", world.transform);
            Go("Decorations", world.transform);
            var characters = Go("Characters", world.transform);
            BuildStreetDog(characters.transform, isoGrid, road);
            // v0.43.2: pebbles, rocks, flowers and dirt patches scattered on the grass (only where it is plain and empty).
            Go("GroundDetails", world.transform).AddComponent<GroundDetails>().EditorConfigure(sceneController, ground, new[] { road, water, rail, farm },
                GrassFieldArt.LoadDetails(GrassFieldArt.PebbleNames), GrassFieldArt.LoadDetails(GrassFieldArt.RockNames),
                GrassFieldArt.LoadDetails(GrassFieldArt.FlowerNames), GrassFieldArt.LoadDetails(GrassFieldArt.DirtNames));
            var lockedLand = CreateTilemap("LockedLandTilemap", gridGo.transform, -1);
            lockedLand.GetComponent<TilemapRenderer>().sortingLayerName = SortingLayers.GroundOverlay;
            var landSigns = Go("LandSigns", world.transform);
            // v0.43.4: dashed plot outlines (edit mode), over the locked-land shading.
            var plotGrid = CreateTilemap("PlotGridTilemap", gridGo.transform, 1);
            plotGrid.GetComponent<TilemapRenderer>().sortingLayerName = SortingLayers.GroundOverlay;
            plotGrid.gameObject.SetActive(false);
            var highlightsGo = Go("FootprintHighlights", world.transform);
            var highlighter = highlightsGo.AddComponent<FootprintHighlighter>();
            Wire(highlighter, ("grid", isoGrid), ("cellSprite", art.CellHighlight));

            var lightGo = Go("GlobalLight2D", world.transform);
            var light = lightGo.AddComponent<Light2D>();
            light.lightType = Light2D.LightType.Global;
            light.intensity = 1f;
            ApplyLightToAllSortingLayers(light);

            // --- Camera
            var rig = Go("CameraRig");
            var cam = CreateCamera("MainCamera", rig.transform, new Color(0.28f, 0.55f, 0.75f), 6f);
            var cameraController = rig.AddComponent<IsoCameraController>();

            // --- Systems
            var systems = Go("Systems");
            var input = Go("InputHandler", systems.transform).AddComponent<PointerInput>();
            var buildingController = Go("TownBuildingController", systems.transform).AddComponent<TownBuildingController>();
            var placement = Go("PlacementSystem", systems.transform).AddComponent<PlacementSystem>();

            Wire(cameraController, ("targetCamera", cam), ("pointerInput", input));
            Wire(buildingController, ("grid", isoGrid), ("buildingPrefab", buildingPrefab), ("buildingsRoot", buildingsRoot.transform));
            Wire(placement, ("worldCamera", cam), ("pointerInput", input), ("grid", isoGrid), ("buildings", buildingController),
                ("highlighter", highlighter));
            var farming = Go("FarmingController", systems.transform).AddComponent<FarmingController>();
            var production = Go("ProductionController", systems.transform).AddComponent<ProductionController>();
            var construction = Go("ConstructionController", systems.transform).AddComponent<ConstructionController>();
            var train = Go("TrainController", systems.transform).AddComponent<TrainController>();
            var truck = Go("TruckController", systems.transform).AddComponent<TruckController>();
            var homes = Go("HappinessController", systems.transform).AddComponent<HappinessController>();
            var seasons = Go("SeasonController", world.transform).AddComponent<SeasonController>();
            var landscape = Go("LandscapeController", systems.transform).AddComponent<LandscapeController>();
            var seasonArt = PlaceholderArtGenerator.LoadSeasonArt();
            Wire(seasons, ("groundTilemap", ground), ("buildings", buildingController), ("placement", placement));
            var outerGroundMap = GameObject.Find("OuterGroundTilemap")?.GetComponent<Tilemap>();
            if (outerGroundMap != null) WireArray(seasons, "extraGroundTilemaps", outerGroundMap);
            WireArray(seasons, "grassTiles", seasonArt.Grass);
            WireArray(seasons, "fallingSprites", seasonArt.Falling);
            WireArray(seasons, "treeSprites", seasonArt.Trees);
            var streetLife = Go("StreetLife", world.transform).AddComponent<StreetLife>();
            Wire(landscape, ("grid", isoGrid), ("pointerInput", input), ("placement", placement), ("seasons", seasons), ("streetLife", streetLife),
                ("groundTilemap", ground), ("roadTilemap", road), ("waterTilemap", water), ("railTilemap", rail),
                ("cellSprite", art.CellHighlight), ("flagSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.RouteFlagPath)));
            WireArray(landscape, "tiles", PlaceholderArtGenerator.LoadLandscapeTiles());
            // v0.45.6: the street dog is drawn in front of buildings it stands in front of, like the townspeople.
            // v0.45.15: townspeople and vehicles drive and walk through the mountain's tunnel.
            {
                var m = ProjectSetup.MountainOrigin;
                int row = m.y + ProjectSetup.MountainSize / 2;
                var so = new SerializedObject(streetLife);
                var cells = so.FindProperty("passageCells");
                cells.arraySize = ProjectSetup.MountainSize;
                for (int i = 0; i < ProjectSetup.MountainSize; i++) cells.GetArrayElementAtIndex(i).vector2IntValue = new Vector2Int(m.x + i, row);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            var streetDog = Object.FindAnyObjectByType<StreetDog>();
            if (streetDog != null) WireArray(streetLife, "alsoSort", streetDog.GetComponent<SpriteRenderer>());
            Wire(streetLife, ("grid", isoGrid), ("roadTilemap", road),
                ("carFront", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CarFrontPath)),
                ("carBack", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CarBackPath)));
            // v0.44.5: vehicle types (owner pictures; a type without pictures is left out).
            StreetLife.VehicleType V(string id, string file, float widthPx, float lengthShare, float weight)
            {
                float cells = widthPx / 64f;
                return new StreetLife.VehicleType
                {
                    id = id, weight = weight, length = cells * lengthShare, width = cells * (1f - lengthShare),
                    front = AssetDatabase.LoadAssetAtPath<Sprite>($"{PlaceholderArtGenerator.VehiclesArtFolder}/PH_Vehicle_{file}_front.png"),
                    back = AssetDatabase.LoadAssetAtPath<Sprite>($"{PlaceholderArtGenerator.VehiclesArtFolder}/PH_Vehicle_{file}_back.png"),
                };
            }

            var vehicleTypes = new[]
            {
                V("car", "car", 52f, 13f / 20f, 3f), V("van", "van", 56f, 13f / 20f, 2f), V("shop_van", "shop_van", 56f, 13f / 20f, 1.5f),
                V("ambulance", "ambulance", 56f, 13f / 20f, 0.8f), V("fire_engine", "fire_engine", 64f, 15f / 22f, 0.6f),
            }.Where(v => v.front != null).ToArray();
            var typesProp = new SerializedObject(streetLife);
            var arr = typesProp.FindProperty("vehicleTypes");
            arr.arraySize = vehicleTypes.Length;
            for (int i = 0; i < vehicleTypes.Length; i++)
            {
                var e = arr.GetArrayElementAtIndex(i);
                e.FindPropertyRelative("id").stringValue = vehicleTypes[i].id;
                e.FindPropertyRelative("front").objectReferenceValue = vehicleTypes[i].front;
                e.FindPropertyRelative("back").objectReferenceValue = vehicleTypes[i].back;
                e.FindPropertyRelative("length").floatValue = vehicleTypes[i].length;
                e.FindPropertyRelative("width").floatValue = vehicleTypes[i].width;
                e.FindPropertyRelative("weight").floatValue = vehicleTypes[i].weight;
            }

            typesProp.ApplyModifiedPropertiesWithoutUndo();
            // v0.45.26: the catwalk boy (a Mixamo character rendered to sprites, see RenderedWalkerImporter). Left out until imported.
            // v0.45.28: + the texting boy (C07), the same way. Each walker type is left out until its sheets are imported.
            {
                var so = new SerializedObject(streetLife);
                var walkers = so.FindProperty("walkerTypes");
                walkers.arraySize = 0;
                // v0.45.34: + the talking couple (C09 + C10). She leads and stops to talk; he (Count 0: never alone) walks beside her
                // and listens: his activity has her activity's id, with his own clips.
                foreach (var (spec, count, activity, companion) in new[]
                         {
                             (RenderedWalkerImporter.Catwalk, CatwalkWalkers, (id: "idle", clip: "idle", enter: "stop", exit: "start"), ""),
                             (RenderedWalkerImporter.Texting, TextingWalkers, (id: "texting", clip: "texting", enter: "texting_in", exit: "texting_out"), ""),
                             (RenderedWalkerImporter.CoupleHer, Couples, (id: "talking", clip: "talking", enter: "talking_in", exit: "talking_out"),
                                 RenderedWalkerImporter.CoupleHim.Id),
                             (RenderedWalkerImporter.CoupleHim, 0, (id: "talking", clip: "listening", enter: "listening_in", exit: "listening_out"), ""),
                         })
                {
                    var front = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(spec.AnimationPath("front"));
                    var back = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(spec.AnimationPath("back"));
                    if (front == null) continue;
                    walkers.arraySize++;
                    var e = walkers.GetArrayElementAtIndex(walkers.arraySize - 1);
                    e.FindPropertyRelative("id").stringValue = spec.Id;
                    e.FindPropertyRelative("front").objectReferenceValue = front;
                    e.FindPropertyRelative("back").objectReferenceValue = back;
                    e.FindPropertyRelative("count").intValue = count;
                    // v0.45.26: 0.85, the size the owner chose for the boys. v0.45.35: the couple a little bigger (owner's correction).
                    bool couple = spec == RenderedWalkerImporter.CoupleHer || spec == RenderedWalkerImporter.CoupleHim;
                    e.FindPropertyRelative("scale").floatValue = couple ? CoupleScale : 0.85f;
                    // v0.45.34: she walks a touch slower (0.92), so his walk, played to keep up with her, is not hurried (1.09x).
                    e.FindPropertyRelative("animationSpeed").floatValue = spec == RenderedWalkerImporter.CoupleHer ? 0.92f : 1f;
                    e.FindPropertyRelative("walkFrameAfterTurn").intValue = 8; // (only used with a turn clip: the catwalk boy)
                    // v0.45.27: walk 8-20 s, stop 3-8 s (the activity's loop, between its "into" and "out of" clips), repeat.
                    e.FindPropertyRelative("walkSeconds").vector2Value = new Vector2(8f, 20f);
                    // v0.45.34: the pair: he walks beside her across the pavement (she on the outer side). v0.45.35: 0.18 cells (was 0.1), room to face each other.
                    e.FindPropertyRelative("companionId").stringValue = companion;
                    // v0.45.65: 0.12: both fit on the raised walkway (0.31-0.49 cells out); at 0.18 he walked on the asphalt's edge.
                    e.FindPropertyRelative("companionGap").floatValue = 0.12f;
                    // v0.45.64: at a crossing about half the time they stand at the kerb a moment (their own activity) before
                    // crossing; the rest cross straight away. (Only walkers with root-motion turns can; a pair never waits.)
                    // Set here: fields of a new array element start empty, not at the class's defaults.
                    e.FindPropertyRelative("crossingActivity").stringValue = companion == "" && count > 0 ? activity.id : "";
                    e.FindPropertyRelative("crossingWaitSeconds").vector2Value = new Vector2(1f, 2.5f);
                    e.FindPropertyRelative("crossingWaitChance").floatValue = 0.5f;
                    var acts = e.FindPropertyRelative("activities");
                    // v0.45.35: the couple's clips come turned to each side only ("talking_L", "talking_R").
                    bool has = front.TryGetClip(activity.clip, out _) || front.TryGetClip(activity.clip + "_L", out _);
                    acts.arraySize = has ? 1 : 0;
                    if (has)
                    {
                        var act = acts.GetArrayElementAtIndex(0);
                        act.FindPropertyRelative("id").stringValue = activity.id;
                        act.FindPropertyRelative("clip").stringValue = activity.clip;
                        act.FindPropertyRelative("enterClip").stringValue = activity.enter;
                        act.FindPropertyRelative("exitClip").stringValue = activity.exit;
                        act.FindPropertyRelative("seconds").vector2Value = new Vector2(3f, 8f);
                        act.FindPropertyRelative("weight").floatValue = 1f;
                        act.FindPropertyRelative("fps").floatValue = 8f; // rendered every 3rd frame of the 24 fps clip
                    }
                }

                so.ApplyModifiedPropertiesWithoutUndo();
            }
            var mover = Go("TrainMover", world.transform).AddComponent<TrainMover>();
            Wire(mover, ("grid", isoGrid), ("train", train),
                ("trainSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.TrainSpritePath)),
                // Optional: the locomotive on its own (train_engine.png through the art importer). Without it the engine is cut from the train picture.
                ("engineSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.TrainEngineSpritePath)),
                // Optional: the locomotive facing down-right for the way back (train_engine_back.png). Without it the engine trails behind its wagons.
                ("engineBackSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.TrainEngineBackSpritePath)),
                // Optional: the wagon pictures (train_wagon_*.png through the art importer). Without them the wagons are drawn in code.
                ("wagonEmpty", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.WagonEmptyPath)),
                ("wagonAvailable", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.WagonAvailablePath)),
                ("wagonLoaded", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.WagonLoadedPath)),
                ("wagonCap", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.WagonCapPath)),
                ("wagonReturn", AssetDatabase.LoadAssetAtPath<Sprite>(TrainReturnArt.ArtPath)),
                ("coinIcon", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath)));
            {
                // Preview cargo: the building materials the train brings back.
                var cargoContent = LoadContent();
                var icons = new List<Object>();
                foreach (var id in new[] { "axe", "saw", "shovel" })
                    if (cargoContent.TryGetItem(id, out var item) && item.Icon != null) icons.Add(item.Icon);
                icons.Add(AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath));
                WireArray(mover, "previewCargo", icons.ToArray());
            }
            SetInt(mover, "railColumn", ProjectSetup.RailColumn);
            SetFloat(mover, "portalY", ProjectSetup.MountainPortalY);
            SetFloat(mover, "mapEndY", MapSize);
            SetFloat(mover, "stopY", ProjectSetup.TrainStationOrigin.y + (ProjectSetup.TrainStationHeight - PlaceholderArtGenerator.TrainLengthCells) * 0.5f);
            var land = Go("LandController", systems.transform).AddComponent<LandController>();
            Wire(land, ("grid", isoGrid), ("placement", placement), ("lockedTilemap", lockedLand), ("signsRoot", landSigns.transform),
                ("lockedTile", AssetDatabase.LoadAssetAtPath<TileBase>(PlaceholderArtGenerator.TileAssetPath(PlaceholderArtGenerator.LockedTileName))),
                ("saleSign", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.SaleSignPath)), ("plotGridTilemap", plotGrid));
            WireArray(land, "plotEdgeSprites", GrassFieldArt.LoadPlotEdges());
            // v0.43.6: wild forest on land not bought yet (cleared plot by plot as land is bought).
            var forestKinds = ((LockedForest.Kind[])System.Enum.GetValues(typeof(LockedForest.Kind)))
                .Select(k => new LockedForest.KindSprites { kind = k, seasons = ForestArt.Load(ForestArt.Kinds[(int)k]) }).ToArray();
            Go("LockedForest", world.transform).AddComponent<LockedForest>().EditorConfigure(sceneController, land, ground,
                new[] { road, water, rail, farm }, forestKinds);
            // v0.45.21: a cliff wall round the land (gaps where the road and railway leave the map).
            // v0.45.23: a thick cliff band, then wild trees and rocks out to the edge of the outer ground.
            var wildKinds = new[] { "pine_a", "pine_b", "tree_round_a", "tree_round_b", "bush_a", "rock" }
                .Select(k => new LandCliffs.SeasonSprites { seasons = ForestArt.Load(k) }).ToArray();
            Go("LandCliffs", world.transform).AddComponent<LandCliffs>().EditorConfigure(isoGrid, sceneController,
                new[] { road, rail }, CliffArt.Load(false), CliffArt.Load(true), wildKinds, OuterMargin);
            Wire(train, ("buildings", buildingController),
                ("lockIcon", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.LockIconPath)));
            Wire(truck, ("buildings", buildingController),
                ("truckIcon", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.TruckIconPath)));
            Wire(homes, ("buildings", buildingController), ("placement", placement),
                ("coinIcon", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath)));
            Wire(construction, ("buildings", buildingController), ("placement", placement),
                ("constructionIcon", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.ConstructionIconPath)));
            Wire(production, ("buildings", buildingController), ("placement", placement));
            Wire(farming, ("buildings", buildingController),
                ("cropMaterial", AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.SwayMaterialPath)));
            var smoke = Go("ChimneySmoke", world.transform).AddComponent<ChimneySmoke>();
            Wire(smoke, ("buildings", buildingController), ("production", production),
                ("puffSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.SmokePuffPath)));
            var life = Go("FactoryLife", world.transform).AddComponent<FactoryLife>();
            Wire(life, ("buildings", buildingController), ("production", production),
                ("sleepSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.SleepZPath)),
                ("grainSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.GrainPath)),
                ("dustSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.SmokePuffPath)),
                ("sackSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CarrySackPath)));
            var effectsGo = Go("TownEffects", systems.transform);
            var effects = effectsGo.AddComponent<TownEffects>();
            var outline = effectsGo.AddComponent<SelectionOutline>();
            Wire(outline, ("silhouetteMaterial", AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.SilhouetteMaterialPath)));

            // --- UI
            var uiRoot = Go("UI");
            var canvas = CreateCanvas(uiRoot.transform);
            CreateEventSystem(uiRoot.transform);
            var floatingText = BuildFloatingTextLayer(canvas, cam);
            // v0.43.8: building sites on plots being cleared, and their countdown bars (behind the panels, like the floating labels).
            var clearingSites = Go("LandClearingSites", world.transform).AddComponent<LandClearingSites>();
            clearingSites.EditorConfigure(land, isoGrid, cam, sceneController, floatingText, new LandClearingSites.SiteSprites
            {
                truck = ClearingSiteArt.Load("truck"), crane = ClearingSiteArt.Load("crane"), log = ClearingSiteArt.Load("log"),
                bulldozer = ClearingSiteArt.Load("bulldozer"), worker = ClearingSiteArt.Load("worker"),
                workerJackhammer = ClearingSiteArt.Load("worker_jackhammer"), barrier = ClearingSiteArt.Load("barrier"),
                glow = ClearingSiteArt.Load("glow"), sign = ClearingSiteArt.Load("sign"), logPile = ClearingSiteArt.Load("log_pile"),
                dirt = ClearingSiteArt.Load("dirt"), puff = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.SmokePuffPath),
                pine = ForestArt.Load("pine_a"), roundTree = ForestArt.Load("tree_round_a"), rock = ForestArt.Load("rock"),
            });
            var timerRect = Stretch("ClearingTimerLayer", canvas.transform);
            timerRect.SetSiblingIndex(floatingText.transform.GetSiblingIndex() + 1);
            timerRect.gameObject.AddComponent<ClearingTimerLayer>().EditorConfigure(land, clearingSites, cam,
                ClearingSiteArt.Load("bar"), ClearingSiteArt.Load("clock"), UIFontAsset,
                AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath));
            var hud = BuildTownHud(canvas);
            Wire(effects,
                ("buildings", buildingController),
                ("placement", placement),
                ("farming", farming),
                ("production", production),
                ("construction", construction),
                ("train", train),
                ("selectionOutline", outline),
                ("floatingText", floatingText));

            // Audio: music and sound effects are played by the persistent GameAudio on GameRoot (see GameAudio.cs).

            Wire(sceneController,
                ("fallbackContent", content),
                ("grid", isoGrid),
                ("cameraController", cameraController),
                ("buildings", buildingController),
                ("placement", placement),
                ("farming", farming),
                ("production", production),
                ("construction", construction),
                ("hud", hud),
                ("effects", effects),
                ("trainController", train),
                ("truckController", truck),
                ("happinessController", homes),
                ("seasonController", seasons),
                ("landscapeController", landscape),
                ("landController", land),
                ("trainMover", mover),
                ("streetLife", streetLife));

            EditorSceneManager.SaveScene(scene, TownPath);
        }

        /// <summary>
        /// The fixed railway: one grid column across the whole map, along the Train Station's front-left side. Skips road
        /// crossings, water and the station itself. Rail cells block building.
        /// </summary>
        private static void SetInt(Object target, string field, int value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// v0.45.9: one more track piece for each extra track, just inside the mountain's far edge, so the tracks run into the
        /// mountain picture (its second arch) instead of stopping on the grass in front of it. Only drawn: nothing is built
        /// on these cells (the mountain stands on them).
        /// </summary>
        private static void PaintRailEnds(Tilemap railEnds)
        {
            var tile = AssetDatabase.LoadAssetAtPath<TileBase>(PlaceholderArtGenerator.TileAssetPath(PlaceholderArtGenerator.RailTileName));
            var cells = ProjectSetup.ExtraRailColumns.Select(x => new Vector3Int(x, ProjectSetup.MountainPortalY - 1, 0)).ToArray();
            railEnds.SetTiles(cells, Enumerable.Repeat(tile, cells.Length).ToArray());
            railEnds.RefreshAllTiles();
            railEnds.CompressBounds();
            EditorUtility.SetDirty(railEnds);
        }

        /// <summary>
        /// v0.45.16: road pieces on the tunnel row under the mountain, so the road runs on under the mountain picture's bridge
        /// (seen through its opening; the rock covers the rest) instead of ending at its foot. Drawn only, under the real road
        /// (the cell beyond each side joins them up and is covered by the real road); the mountain stands on these cells.
        /// </summary>
        private static void PaintTunnelRoad(Tilemap tunnelRoad)
        {
            TileBase tile = AssetDatabase.LoadAssetAtPath<JoinedRoadTile>(RoadTileBuilder.TilePath(TownBuilder.Domain.Terrain.Road));
            if (tile == null) return;
            var m = ProjectSetup.MountainOrigin;
            int row = m.y + ProjectSetup.MountainSize / 2;
            var cells = new List<Vector3Int>();
            for (int x = m.x - 1; x <= m.x + ProjectSetup.MountainSize; x++) cells.Add(new Vector3Int(x, row, 0));
            tunnelRoad.SetTiles(cells.ToArray(), Enumerable.Repeat(tile, cells.Count).ToArray());
            tunnelRoad.RefreshAllTiles();
            tunnelRoad.CompressBounds();
            EditorUtility.SetDirty(tunnelRoad);
        }

        /// <summary>How many cells round the land the surroundings go (the camera never sees past them).</summary>
        public const int OuterMargin = 28;

        /// <summary>
        /// v0.45.23: grass all round the land out to <see cref="OuterMargin"/> cells (swapped for the season's grass like the land), and
        /// the road and the railway carried straight on out from where they leave the map, drawn only.
        /// </summary>
        private static void PaintOuterGround(Tilemap outer, Tilemap ways, Tilemap road, Tilemap rail, PlaceholderArtGenerator.Result art)
        {
            var cells = new List<Vector3Int>();
            for (int x = -OuterMargin; x < MapSizeX + OuterMargin; x++)
            for (int y = -OuterMargin; y < MapSize + OuterMargin; y++)
                if (x < 0 || y < 0 || x >= MapSizeX || y >= MapSize) cells.Add(new Vector3Int(x, y, 0));
            outer.SetTiles(cells.ToArray(), Enumerable.Repeat(art.Grass, cells.Count).ToArray());

            var wayCells = new List<Vector3Int>();
            var wayTiles = new List<TileBase>();
            foreach (var (map, tile) in new[] { (road, road.GetTile(new Vector3Int(0, 0, 0))), (rail, (TileBase)null) })
            {
                for (int x = 0; x < MapSizeX; x++)
                for (int y = 0; y < MapSize; y++)
                {
                    var c = new Vector3Int(x, y, 0);
                    var t = map.GetTile(c);
                    if (t == null) continue;
                    int dx = x == 0 ? -1 : x == MapSizeX - 1 ? 1 : 0;
                    int dy = dx != 0 ? 0 : y == 0 ? -1 : y == MapSize - 1 ? 1 : 0;
                    if (dx == 0 && dy == 0) continue;
                    for (int k = 1; k <= OuterMargin; k++)
                    {
                        wayCells.Add(new Vector3Int(x + dx * k, y + dy * k, 0));
                        wayTiles.Add(t);
                    }
                }
            }

            ways.SetTiles(wayCells.ToArray(), wayTiles.ToArray());
            foreach (var m in new[] { outer, ways })
            {
                m.RefreshAllTiles();
                m.CompressBounds();
                EditorUtility.SetDirty(m);
            }
        }

        private static void PaintRailway(Tilemap rail, Tilemap road, Tilemap water)
        {
            var tile = AssetDatabase.LoadAssetAtPath<TileBase>(PlaceholderArtGenerator.TileAssetPath(PlaceholderArtGenerator.RailTileName));
            var station = ProjectSetup.TrainStationOrigin;
            var cells = new List<Vector3Int>();
            // v0.45.9: three parallel tracks (the train's and two more), all from the mountain's far edge to the map edge.
            foreach (int x in ProjectSetup.RailColumns)
            for (int y = 0; y < MapSize; y++)
            {
                var cell = new Vector3Int(x, y, 0);
                bool underStation = x >= station.x && x < station.x + 2 && y >= station.y && y < station.y + ProjectSetup.TrainStationHeight;
                bool beyondMountain = y < ProjectSetup.MountainPortalY; // the track starts at the mountain's far edge
                if (underStation || beyondMountain || road.HasTile(cell) || water.HasTile(cell)) continue;
                cells.Add(cell);
            }

            rail.SetTiles(cells.ToArray(), Enumerable.Repeat(tile, cells.Count).ToArray());
            rail.RefreshAllTiles();
            rail.CompressBounds();
            EditorUtility.SetDirty(rail);
        }

        /// <summary>
        /// The starter roads. The main street runs along row 16 and up column 16. v0.43.7: its west end no longer runs past the
        /// mountain: at column 12 it turns down to the mountain's middle row (the row of the tunnel in the mountain picture) and goes
        /// under the mountain to the map edge. Cells under the mountain have no road tile (a landmark can't stand on road); the
        /// picture's own tunnel and road pieces join the two ends.
        /// </summary>
        public static bool IsStarterRoad(int x, int y) => IsStarterRoad(x, y, AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath));

        /// <summary>
        /// v0.45.3: the starter roads lie only on land the player starts with (the start plots) and on the fixed railway side
        /// (reserved plots). Plots for sale (the forest) have no road; once bought, the player lays roads there with the Roads tool.
        /// The turn from the tunnel is at column 11, on the railway side, so no road cell falls in a plot for sale.
        /// </summary>
        public static bool IsStarterRoad(int x, int y, GameContent content)
        {
            var m = ProjectSetup.MountainOrigin;
            int tunnelRow = m.y + ProjectSetup.MountainSize / 2;
            int turnColumn = ProjectSetup.RoadTurnColumn; // v0.45.14: fixed (railway side, right of the tracks); the road runs along the tunnel row into the mountain
            bool underMountain = x >= m.x && x < m.x + ProjectSetup.MountainSize && y >= m.y && y < m.y + ProjectSetup.MountainSize;
            if (underMountain) return false;
            bool route = (y == 16 && x >= turnColumn && x <= 30)          // main street
                         || (x == 16 && y >= 16)                          // street up past the Town Hall
                         || (x == turnColumn && y >= tunnelRow && y <= 16) // the turn down to the tunnel
                         || (y == tunnelRow && x <= turnColumn);           // through the mountain to the map edge
            return route && IsStarterLand(x, y, content);
        }

        /// <summary>True for cells in the start plots or the reserved (fixed) plots of <paramref name="content"/>.</summary>
        public static bool IsStarterLand(int x, int y, GameContent content)
        {
            if (content == null) return true;
            int size = Mathf.Max(1, content.LandPlotSize);
            var plot = new Vector2Int(x / size, y / size);
            Vector2Int min = content.LandStartMin, max = content.LandStartMax;
            if (plot.x >= min.x && plot.x <= max.x && plot.y >= min.y && plot.y <= max.y) return true;
            foreach (var r in content.LandReservedPlots)
                if (r.Contains(plot)) return true;
            return false;
        }

        private static void PaintStarterMap(Tilemap ground, Tilemap road, Tilemap water, PlaceholderArtGenerator.Result art)
        {
            // Small starter island. Designers can repaint it freely with the Tile Palette; the game reads it at runtime.
            var groundCells = new List<Vector3Int>();
            var groundTiles = new List<TileBase>();
            var roadCells = new List<Vector3Int>();
            var waterCells = new List<Vector3Int>();

            var lakeCenter = new Vector2(27f, 8f);
            var starterContent = LoadContent();
            for (int x = 0; x < MapSizeX; x++)
            {
                for (int y = 0; y < MapSize; y++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    float lake = Mathf.Pow((x - lakeCenter.x) / 4.5f, 2) + Mathf.Pow((y - lakeCenter.y) / 3.5f, 2);
                    if (lake <= 1f)
                    {
                        waterCells.Add(cell);
                        continue;
                    }

                    groundCells.Add(cell);
                    groundTiles.Add(lake <= 1.7f ? art.Sand : art.Grass);

                    bool isRoad = IsStarterRoad(x, y, starterContent);
                    if (isRoad) roadCells.Add(cell);
                }
            }

            ground.SetTiles(groundCells.ToArray(), groundTiles.ToArray());
            // Joined road tiles (v0.36.0): kerbs only where a road ends or turns.
            TileBase roadTile = AssetDatabase.LoadAssetAtPath<JoinedRoadTile>(RoadTileBuilder.TilePath(TownBuilder.Domain.Terrain.Road));
            if (roadTile == null) roadTile = art.Road;
            road.SetTiles(roadCells.ToArray(), Enumerable.Repeat(roadTile, roadCells.Count).ToArray());
            water.SetTiles(waterCells.ToArray(), Enumerable.Repeat<TileBase>(art.Water, waterCells.Count).ToArray());

            foreach (var map in new[] { ground, road, water })
            {
                map.RefreshAllTiles();
                map.CompressBounds();
                EditorUtility.SetDirty(map);
            }

            Debug.Log($"[SceneBuilder] Painted ground={ground.GetUsedTilesCount()} types, cells {ground.cellBounds.size}, " +
                      $"water cells={waterCells.Count}, road cells={roadCells.Count}, ground has (0,0): {ground.HasTile(Vector3Int.zero)}");
        }

        // v0.43.0: the animated dog. v0.43.1: it runs along the starter street (road row y = 16) in front of the Town Hall, up to
        // DogRunCells each way from DogCell, sitting down and turning round at each end. Change these, or the Dog object's StreetDog
        // and SpriteSheetAnimator in the Inspector, to move or tune it.
        /// <summary>v0.45.26: how many catwalk boys walk the roads (StreetLife > Walker Types > Count in the Inspector).</summary>
        public const int CatwalkWalkers = 1;
        /// <summary>v0.45.28: how many texting boys (C07) walk the roads.</summary>
        public const int TextingWalkers = 1;
        /// <summary>v0.45.34: how many talking couples (C09 + C10) walk the roads (she leads; he walks beside her).</summary>
        public const int Couples = 1;
        /// <summary>v0.45.35: the couple's size on screen (the boys are 0.85).</summary>
        public const float CoupleScale = 1f;

        public static readonly Vector2Int DogCell = new Vector2Int(19, 16);
        public const float DogSideOffsetCells = -0.42f;
        public const int DogRunCells = 8;
        public const float DogFramesPerSecond = 24f;
        public const float DogPlaybackSpeed = 1f;
        public const float DogScale = 0.45f; // v0.45.30: sitting about 0.13 units tall, under half the boys (0.31); the run speed follows
        public const float DogRunSpeed = 0f; // 0 = matched to the legs (measured stride × frame rate)
        public const float DogSitSeconds = 2.5f;

        private static void BuildStreetDog(Transform parent, IsoGrid grid, Tilemap road)
        {
            var animation = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(CharacterSheetImporter.Dog.AnimationPath);
            if (animation == null || animation.Frames.Count == 0)
            {
                Debug.LogWarning($"[SceneBuilder] No dog animation at {CharacterSheetImporter.Dog.AnimationPath}: run Greenly > Art > Import Character Sprite Sheets first. The town is built without the dog.");
                return;
            }

            var go = Go("Dog", parent);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = SortingLayers.Objects; // depth-sorted with buildings and walkers by its feet (the pivot)
            sr.spriteSortPoint = SpriteSortPoint.Pivot;
            sr.sprite = animation.Frames[0];
            var animator = go.AddComponent<SpriteSheetAnimator>();
            animator.Configure(animation, CharacterSheetImporter.DogSequence, DogFramesPerSecond, DogPlaybackSpeed, DogScale, mirror: false);
            var dog = go.AddComponent<StreetDog>();
            dog.Configure(grid, road, DogCell, DogSideOffsetCells, DogRunCells, DogRunSpeed, DogSitSeconds);
            // Where it starts (sitting on its home cell), so the scene shows it there before Play.
            Vector2 p = (Vector2)grid.CellCenterWorld(new TownBuilder.Domain.GridCoord(DogCell.x, DogCell.y)) + grid.AxisY * DogSideOffsetCells;
            go.transform.position = new Vector3(p.x, p.y, 0f);
        }

        public const string BuildButtonArtPath = "Assets/_Game/Art/UI/Hud/UI_BuildButton.png";

        private static Tilemap CreateTilemap(string name, Transform parent, int order)
        {
            var go = Go(name, parent);
            var tilemap = go.AddComponent<Tilemap>();
            var renderer = go.AddComponent<TilemapRenderer>();
            renderer.sortingLayerName = SortingLayers.Ground;
            renderer.sortingOrder = order;
            renderer.mode = TilemapRenderer.Mode.Chunk;
            return tilemap;
        }

        private static void ApplyLightToAllSortingLayers(Light2D light)
        {
            var so = new SerializedObject(light);
            var prop = so.FindProperty("m_ApplyToSortingLayers");
            if (prop == null) return;
            var layers = SortingLayer.layers;
            prop.arraySize = layers.Length;
            for (int i = 0; i < layers.Length; i++) prop.GetArrayElementAtIndex(i).intValue = layers[i].id;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static TownHudController BuildTownHud(Canvas canvas)
        {
            var safe = Stretch("SafeArea", canvas.transform);
            safe.gameObject.AddComponent<SafeAreaFitter>();

            // --- Top bar
            // Left: level star + XP bar. Right: coins, gems, barn, then the round menu button.
            var topBarRect = MakeRect("TopBar", safe, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -16), new Vector2(-48, 120));
            var levelText = LevelBadge(topBarRect, out var xpFill, out var xpText, out var levelPill);

            var right = MakeRect("RightGroup", topBarRect, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(1420, 120));
            HRow(right, 26, TextAnchor.MiddleRight);
            var coinsText = Pill(right, "CoinsPill", 280, PlaceholderArtGenerator.CoinIconPath);
            var gemsText = Pill(right, "GemsPill", 210, PlaceholderArtGenerator.GemIconPath);
            var populationText = Pill(right, "PopulationPill", 220, PlaceholderArtGenerator.PeopleIconPath); // v0.44.0
            var barnText = Pill(right, "BarnPill", 270, PlaceholderArtGenerator.UiArtFolder + "/PH_Icon_Barn.png");
            var menuButton = MakeButton(right, "MenuButton", "", new Vector2(104, 104), new Color(0.18f, 0.52f, 0.95f), 30);
            var menuImg = menuButton.GetComponent<Image>();
            menuImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CirclePath);
            menuImg.type = Image.Type.Simple;
            var menuIcon = MakeRect("Icon", (RectTransform)menuButton.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(54, 45));
            var menuIconImg = menuIcon.gameObject.AddComponent<Image>();
            menuIconImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.MenuIconPath);
            menuIconImg.raycastTarget = false;

            var barnPill = barnText.transform.parent.gameObject;
            var barnPillButton = barnPill.AddComponent<Button>();
            barnPillButton.targetGraphic = barnPill.GetComponent<Image>();
            var topBar = topBarRect.gameObject.AddComponent<TopBarView>();
            Wire(topBar, ("levelText", levelText), ("coinsText", coinsText), ("gemsText", gemsText), ("barnText", barnText),
                ("populationText", populationText),
                ("xpFill", xpFill), ("xpText", xpText));

            // --- Bottom navigation
            var nav = MakeRect("BottomNavigation", safe, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-30, 30), new Vector2(1336, 130));
            HRow(nav, 24, TextAnchor.LowerRight);
            var adButton = MakeButton(nav, "RewardedAdButton", "Watch ad\n+100 coins", new Vector2(300, 120), new Color(0.95f, 0.65f, 0.15f), out var adLabel, 34);
            var rewarded = adButton.gameObject.AddComponent<RewardedCoinsButton>();
            Wire(rewarded, ("button", adButton), ("label", adLabel));
            var goalsButton = MakeButton(nav, "GoalsButton", "Goals", new Vector2(200, 120), new Color(0.13f, 0.58f, 0.6f));
            var goalsBadge = MakeRect("Badge", (RectTransform)goalsButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(-14, -10), new Vector2(54, 54));
            AddImage(goalsBadge, Red, raycast: false);
            var goalsBadgeText = Label(goalsBadge, "Text", "1", 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            var ordersButton = MakeButton(nav, "OrdersButton", "Orders", new Vector2(220, 120), new Color(0.55f, 0.35f, 0.7f));
            // v0.43.3: the Build button is a picture (cream tile with a hard hat, Sources/build.png through the art importer), no text.
            // Without the picture it stays the green "Build" button.
            var buildSprite = AssetDatabase.LoadAssetAtPath<Sprite>(BuildButtonArtPath);
            Button buildButton;
            if (buildSprite != null)
            {
                var buildRect = MakeRect("BuildButton", nav, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150, 140));
                Prefer(buildRect, 150, 140);
                var buildImage = buildRect.gameObject.AddComponent<Image>();
                buildImage.sprite = buildSprite;
                buildImage.preserveAspect = true;
                buildButton = buildRect.gameObject.AddComponent<Button>();
                buildButton.targetGraphic = buildImage;
                var buildColors = buildButton.colors;
                buildColors.pressedColor = new Color(0.88f, 0.88f, 0.88f, 1f);
                buildButton.colors = buildColors;
            }
            else
            {
                buildButton = MakeButton(nav, "BuildButton", "Build", new Vector2(260, 120), Green, 48);
            }

            // --- Placement bar
            var placementBar = MakeRect("PlacementActionBar", safe, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 30), new Vector2(1400, 160));
            AddImage(placementBar, PanelColor);
            HRow(placementBar, 24, TextAnchor.MiddleCenter, 24);
            var placementInfo = Label(placementBar, "Info", "", 34, TextAnchor.MiddleLeft, Ink);
            Prefer(placementInfo, 460, 120);
            var removeEdit = MakeButton(placementBar, "RemoveButton", "Remove", new Vector2(190, 110), new Color(0.55f, 0.16f, 0.16f));
            var rotatePlacement = MakeButton(placementBar, "RotateButton", "Rotate", new Vector2(180, 110), new Color(0.13f, 0.58f, 0.6f));
            var cancelPlacement = MakeButton(placementBar, "CancelButton", "Cancel", new Vector2(180, 110), Red);
            var confirmPlacement = MakeButton(placementBar, "ConfirmButton", "Place", new Vector2(180, 110), Green);

            // --- "Edit mode" pill (top centre, while a placed building is being moved)
            var editPill = MakeRect("EditModePill", safe, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -150), new Vector2(460, 96));
            AddImage(editPill, new Color(0.12f, 0.16f, 0.2f, 0.9f), raycast: false);
            Label(editPill, "Text", "Edit mode", 48, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            editPill.gameObject.SetActive(false);

            // --- Selection bar
            var selectionBar = MakeRect("SelectionActionBar", safe, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 30), new Vector2(1200, 150));
            AddImage(selectionBar, PanelColor);
            HRow(selectionBar, 24, TextAnchor.MiddleCenter, 22);
            var selectionName = Label(selectionBar, "Name", "", 42, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
            Prefer(selectionName, 320, 100);
            var moveButton = MakeButton(selectionBar, "MoveButton", "Move", new Vector2(180, 100), Blue);
            var rotateButton = MakeButton(selectionBar, "RotateButton", "Rotate", new Vector2(180, 100), new Color(0.13f, 0.58f, 0.6f));
            var removeButton = MakeButton(selectionBar, "RemoveButton", "Remove", new Vector2(190, 100), Red);
            var deselectButton = MakeButton(selectionBar, "CloseButton", "Close", new Vector2(170, 100), Slate);

            // --- Town tasks (top-left, under the top bar)
            var tasksPanel = BuildTasksPanel(safe);

            // --- Farming: field panel (above the selection bar) and toast
            var fieldPanel = BuildFieldPanel(safe);
            var factoryPanel = BuildFactoryPanel(safe);
            // The production window darkens the town but not the selection bar (Move / Rotate / Remove stay usable).
            factoryPanel.transform.SetSiblingIndex(selectionBar.GetSiblingIndex());
            var trainPanel = BuildTrainPanel(safe);
            var truckPanel = BuildTruckPanel(safe);
            var landPanel = BuildLandPanel(safe);
            var constructionPanel = BuildConstructionPanel(safe);
            var homePanel = BuildHomePanel(safe);
            var toast = BuildToast(safe);

            // --- Barn screen
            var barnPanel = BuildBarnPanel(canvas.transform);
            var ordersPanel = BuildOrdersPanel(canvas.transform);

            // --- Shop
            var shop = BuildShop(canvas.transform);

            // --- Confirm dialog (last = drawn on top)
            var dialog = CreateConfirmDialog(canvas.transform);
            var levelUp = BuildLevelUpDialog(canvas.transform);
            var achievements = BuildAchievementsPanel(canvas.transform, goalsButton, goalsBadge.gameObject, goalsBadgeText);
            var eventPanel = BuildEventPanel(canvas.transform, safe);
            var collectionsPanel = BuildCollectionsPanel(canvas.transform, safe);
            var landscapePanel = BuildLandscapePanel(safe, nav.gameObject, tasksPanel.gameObject);
            tasksPanel.transform.SetAsLastSibling(); // the open list covers the Event button under it
            var daily = BuildDailyRewardDialog(canvas.transform);
            var settingsPanel = BuildSettingsPanel(canvas.transform);
            var rewardLayer = Stretch("RewardFlyLayer", canvas.transform);
            var rewardFlyer = rewardLayer.gameObject.AddComponent<RewardFlyer>();
            Wire(rewardFlyer, ("coinsTarget", (RectTransform)coinsText.transform.parent), ("gemsTarget", (RectTransform)gemsText.transform.parent),
                ("xpTarget", levelPill),
                ("coinSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath)),
                ("gemSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.GemIconPath)),
                ("xpSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.XpIconPath)));
            var devPanel = BuildDevPanel(canvas.transform);
            var backHandler = BuildQuitDialog(canvas.transform); // last: drawn on top, handles the phone's back button

            // Every panel and action bar fades/slides in when shown.
            foreach (var t in canvas.GetComponentsInChildren<Transform>(true))
                if (t.name == "Root" || t.name == "SelectionActionBar" || t.name == "PlacementActionBar")
                    t.gameObject.AddComponent<PanelTransition>();

            var hud = canvas.gameObject.AddComponent<TownHudController>();
            Wire(hud,
                ("fieldPanel", fieldPanel),
                ("factoryPanel", factoryPanel),
                ("trainPanel", trainPanel),
                ("truckPanel", truckPanel),
                ("landPanel", landPanel),
                ("constructionPanel", constructionPanel),
                ("homePanel", homePanel),
                ("barnPanel", barnPanel),
                ("ordersPanel", ordersPanel),
                ("ordersButton", ordersButton),
                ("levelUpDialog", levelUp),
                ("barnPillButton", barnPillButton),
                ("toast", toast),
                ("topBar", topBar),
                ("shopPanel", shop),
                ("confirmDialog", dialog),
                ("tasksPanel", tasksPanel),
                ("devPanel", devPanel),
                ("dailyDialog", daily),
                ("achievementsPanel", achievements),
                ("eventPanel", eventPanel),
                ("collectionsPanel", collectionsPanel),
                ("landscapePanel", landscapePanel),
                ("rewardFlyer", rewardFlyer),
                ("bottomNavigation", nav.gameObject),
                ("buildButton", buildButton),
                ("rewardedCoinsButton", rewarded),
                ("menuButton", menuButton),
                ("settingsPanel", settingsPanel),
                ("backButton", backHandler),
                ("placementBar", placementBar.gameObject),
                ("placementInfoText", placementInfo),
                ("confirmPlacementButton", confirmPlacement),
                ("cancelPlacementButton", cancelPlacement),
                ("rotatePlacementButton", rotatePlacement),
                ("removeEditButton", removeEdit),
                ("editModePill", editPill.gameObject),
                ("rotateButton", rotateButton),
                ("selectionBar", selectionBar.gameObject),
                ("selectionNameText", selectionName),
                ("moveButton", moveButton),
                ("removeButton", removeButton),
                ("deselectButton", deselectButton));
            return hud;
        }

        private static OrdersPanel BuildOrdersPanel(Transform canvas)
        {
            var container = Stretch("OrdersPanel", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);

            var window = MakeRect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1640, 820));
            AddImage(window, PanelColor);
            var titleRect = MakeRect("Title", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -18), new Vector2(-80, 80));
            Label(titleRect, "Text", "Orders", 54, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
            var subRect = MakeRect("Subtitle", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -92), new Vector2(-80, 44));
            Label(subRect, "Text", "Deliver goods for more coins than selling them, plus XP to level up.", 30, TextAnchor.MiddleLeft,
                new Color(0.35f, 0.35f, 0.35f));

            var close = MakeButton(window, "CloseButton", "X", new Vector2(90, 90), Red, 44);
            var closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-20, -16);

            var row = MakeRect("Cards", window, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            row.offsetMin = new Vector2(30, 30);
            row.offsetMax = new Vector2(-30, -150);
            HRow(row, 30, TextAnchor.MiddleCenter);

            var cards = new OrderCardView[3];
            for (int c = 0; c < cards.Length; c++)
            {
                var card = MakeRect($"Order{c + 1}", row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(500, 620));
                AddImage(card, Color.white);
                Prefer(card, 500, 620);

                var icons = new Image[3];
                var texts = new TMP_Text[3];
                for (int r = 0; r < 3; r++)
                {
                    var line = MakeRect($"Line{r + 1}", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -24 - r * 108), new Vector2(-40, 96));
                    var iconRect = MakeRect("Icon", line, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(96, 96));
                    icons[r] = iconRect.gameObject.AddComponent<Image>();
                    icons[r].raycastTarget = false;
                    var textRect = MakeRect("Text", line, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(112, 0), new Vector2(-112, 0));
                    texts[r] = AddText(textRect.gameObject, "", 34, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
                }

                var rewardRect = MakeRect("Reward", card, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 140), new Vector2(-40, 60));
                var reward = Label(rewardRect, "Text", "+0 coins", 34, TextAnchor.MiddleCenter, Ink, FontStyle.Bold);

                var waitRect = MakeRect("Waiting", card, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(440, 160));
                var waiting = Label(waitRect, "Text", "New order in", 38, TextAnchor.MiddleCenter, new Color(0.45f, 0.45f, 0.45f));

                var buttons = MakeRect("Buttons", card, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 20), new Vector2(-40, 110));
                HRow(buttons, 16, TextAnchor.MiddleCenter);
                var skip = MakeButton(buttons, "SkipButton", "Skip", new Vector2(140, 100), Slate, 32);
                var deliver = MakeButton(buttons, "DeliverButton", "Deliver", new Vector2(260, 100), Green, 38);

                var view = card.gameObject.AddComponent<OrderCardView>();
                Wire(view, ("rewardText", reward), ("waitingText", waiting), ("deliverButton", deliver), ("skipButton", skip));
                WireArray(view, "rowIcons", icons);
                WireArray(view, "rowTexts", texts);
                cards[c] = view;
            }

            var panel = container.gameObject.AddComponent<OrdersPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("closeButton", close));
            WireArray(panel, "cards", cards);
            root.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>
        /// Weekend event: an orange button on the left of the town (under the tasks) and the event window with three
        /// prize rows. Both are hidden on weekdays (EventPanel shows them during an event).
        /// </summary>
        private static EventPanel BuildEventPanel(Transform canvas, RectTransform safe)
        {
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);
            var brown = new Color(0.40f, 0.24f, 0.10f);
            var orange = new Color(0.97f, 0.55f, 0.12f);

            // --- Button in the town
            var buttonRect = MakeRect("EventButton", safe, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30, -546), new Vector2(330, 118));
            var buttonBg = AddImage(buttonRect, orange);
            var open = buttonRect.gameObject.AddComponent<Button>();
            open.targetGraphic = buttonBg;
            var star = MakeRect("Icon", buttonRect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(50, 0), new Vector2(92, 92));
            var starImg = star.gameObject.AddComponent<Image>();
            starImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.GemIconPath);
            starImg.preserveAspect = true;
            starImg.raycastTarget = false;
            var bTitle = Label(MakeRect("Title", buttonRect, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(46, -4), new Vector2(-110, 0)),
                "Text", "Event", 30, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);
            bTitle.enableAutoSizing = true;
            bTitle.fontSizeMin = 20;
            bTitle.fontSizeMax = 32;
            bTitle.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            if (outline != null) bTitle.fontSharedMaterial = outline;
            var bTimer = Label(MakeRect("Timer", buttonRect, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(46, 6), new Vector2(-110, 0)),
                "Text", "1d 4h", 28, TextAnchor.MiddleLeft, new Color(1f, 0.97f, 0.85f), FontStyle.Bold);
            var badge = MakeRect("Badge", buttonRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-6, -6), new Vector2(54, 54));
            var badgeImg = badge.gameObject.AddComponent<Image>();
            badgeImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CirclePath);
            badgeImg.color = new Color(0.90f, 0.17f, 0.14f);
            badgeImg.raycastTarget = false;
            var badgeText = Label(badge, "Text", "!", 34, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            if (outline != null) badgeText.fontSharedMaterial = outline;
            badge.gameObject.SetActive(false);
            buttonRect.gameObject.SetActive(false);

            // --- Window
            var container = Stretch("EventPanel", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);
            var frame = MakeRect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -20), new Vector2(1360, 880));
            AddImage(frame, orange);
            var inner = Stretch("Inner", frame, 14f);
            AddImage(inner, new Color(1f, 0.96f, 0.86f));

            var title = Label(MakeRect("Title", inner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -16), new Vector2(-260, 90)),
                "Text", "Harvest Festival", 64, TextAnchor.MiddleCenter, new Color(0.88f, 0.42f, 0.08f), FontStyle.Bold);
            var desc = Label(MakeRect("Description", inner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -104), new Vector2(-160, 56)),
                "Text", "", 32, TextAnchor.MiddleCenter, brown);
            var timer = Label(MakeRect("Timer", inner, new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(60, -170), new Vector2(-60, 56)),
                "Text", "Ends in 1d 4h", 36, TextAnchor.MiddleLeft, new Color(0.80f, 0.20f, 0.12f), FontStyle.Bold);
            var points = Label(MakeRect("Points", inner, new Vector2(0.5f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-60, -170), new Vector2(-60, 56)),
                "Text", "", 36, TextAnchor.MiddleRight, brown, FontStyle.Bold);

            var close = MakeButton(frame, "CloseButton", "", new Vector2(120, 120), Red, 44);
            var closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(0.5f, 0.5f);
            closeRect.anchoredPosition = new Vector2(-40, -36);
            var closeSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/Build/UI_CloseButton.png");
            if (closeSprite != null)
            {
                var closeImg = close.GetComponent<Image>();
                closeImg.sprite = closeSprite;
                closeImg.type = Image.Type.Simple;
                closeImg.preserveAspect = true;
                closeImg.color = Color.white;
            }
            else
            {
                close.GetComponentInChildren<TMP_Text>().text = "X";
            }

            var rows = new EventPrizeRowView[3];
            for (int i = 0; i < rows.Length; i++)
            {
                var row = MakeRect($"Prize{i + 1}", inner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -250 - i * 196), new Vector2(-100, 176));
                var bg = AddImage(row, Color.white, raycast: false);
                var step = Label(MakeRect("Step", row, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(30, -18), new Vector2(300, 60)),
                    "Text", "Prize 1", 42, TextAnchor.MiddleLeft, brown, FontStyle.Bold);
                var barBg = MakeRect("Bar", row, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(30, 40), new Vector2(380, 30));
                AddImage(barBg, new Color(0.82f, 0.78f, 0.7f), raycast: false);
                var fill = AddImage(Stretch("Fill", barBg, 3f), new Color(0.97f, 0.55f, 0.12f), raycast: false);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                var progress = Label(MakeRect("Progress", row, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(424, 30), new Vector2(220, 50)),
                    "Text", "0/30", 34, TextAnchor.MiddleLeft, brown, FontStyle.Bold);

                var iconRect = MakeRect("RewardIcon", row, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(680, 0), new Vector2(130, 130));
                var icon = iconRect.gameObject.AddComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                var reward = Label(MakeRect("Reward", row, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(760, 0), new Vector2(-1000, -20)),
                    "Text", "150 coins", 34, TextAnchor.MiddleLeft, brown, FontStyle.Bold);

                var claim = MakeButton(row, "ClaimButton", "Claim", new Vector2(200, 96), Green, 38);
                var claimRect = (RectTransform)claim.transform;
                claimRect.anchorMin = claimRect.anchorMax = claimRect.pivot = new Vector2(1f, 0.5f);
                claimRect.anchoredPosition = new Vector2(-24, 0);
                var done = Label(MakeRect("Done", row, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-24, 0), new Vector2(200, 80)),
                    "Text", "Claimed", 38, TextAnchor.MiddleCenter, new Color(0.25f, 0.55f, 0.2f), FontStyle.Bold);

                var view = row.gameObject.AddComponent<EventPrizeRowView>();
                Wire(view, ("background", bg), ("stepText", step), ("progressText", progress), ("progressFill", fill), ("rewardIcon", icon),
                    ("rewardText", reward), ("claimButton", claim), ("doneText", done));
                rows[i] = view;
            }

            var panel = container.gameObject.AddComponent<EventPanel>();
            Wire(panel, ("buttonRoot", buttonRect.gameObject), ("openButton", open), ("buttonTitle", bTitle), ("buttonTimer", bTimer),
                ("badge", badge.gameObject), ("panelRoot", root.gameObject), ("closeButton", close), ("titleText", title),
                ("descriptionText", desc), ("timerText", timer), ("pointsText", points),
                ("coinSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath)),
                ("gemSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.GemIconPath)));
            WireArray(panel, "rows", rows);
            root.gameObject.SetActive(false);
            return panel;
        }

        private static AchievementsPanel BuildAchievementsPanel(Transform canvas, Button openButton, GameObject badge, TMP_Text badgeText)
        {
            const int rowCount = 7;
            const float rowHeight = 112f, gap = 10f;
            var container = Stretch("AchievementsPanel", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);
            var window = MakeRect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(1500, 130 + rowCount * (rowHeight + gap) + 20));
            AddImage(window, PanelColor);

            Label(MakeRect("Title", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -18), new Vector2(-80, 80)),
                "Text", "Goals", 54, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
            Label(MakeRect("Subtitle", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(200, -18), new Vector2(-480, 80)),
                "Text", "Long-term goals. Each tier pays gems.", 30, TextAnchor.MiddleLeft, new Color(0.45f, 0.42f, 0.38f));
            var close = MakeButton(window, "CloseButton", "X", new Vector2(90, 90), Red, 44);
            var closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = closeRect.pivot = new Vector2(1f, 1f);
            closeRect.anchoredPosition = new Vector2(-20, -16);

            var rows = new AchievementRowView[rowCount];
            for (int i = 0; i < rowCount; i++)
            {
                var row = MakeRect($"Achievement{i + 1}", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0, -120 - i * (rowHeight + gap)), new Vector2(-60, rowHeight));
                var back = AddImage(row, Color.white, raycast: false);

                var name = Label(MakeRect("Name", row, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(20, -8), new Vector2(420, 50)),
                    "Text", "Name", 34, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
                var tier = Label(MakeRect("Tier", row, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(20, 10), new Vector2(420, 40)),
                    "Text", "Tier 1 of 3", 26, TextAnchor.MiddleLeft, new Color(0.45f, 0.42f, 0.38f));
                var goal = Label(MakeRect("Goal", row, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(450, -8), new Vector2(560, 50)),
                    "Text", "Goal", 30, TextAnchor.MiddleLeft, Ink);

                var barBg = MakeRect("Bar", row, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(450, 22), new Vector2(380, 20));
                AddImage(barBg, new Color(0.82f, 0.78f, 0.7f), raycast: false);
                var fill = AddImage(Stretch("Fill", barBg, 2f), Green, raycast: false);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;
                var progress = Label(MakeRect("Progress", row, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(845, 12), new Vector2(200, 40)),
                    "Text", "0/10", 26, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);

                var reward = Label(MakeRect("Reward", row, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-210, 0), new Vector2(170, 50)),
                    "Text", "+2 gems", 30, TextAnchor.MiddleRight, new Color(0.2f, 0.45f, 0.75f), FontStyle.Bold);
                var claim = MakeButton(row, "ClaimButton", "Claim", new Vector2(170, 80), Green, 34);
                var claimRect = (RectTransform)claim.transform;
                claimRect.anchorMin = claimRect.anchorMax = claimRect.pivot = new Vector2(1f, 0.5f);
                claimRect.anchoredPosition = new Vector2(-20, 0);

                var view = row.gameObject.AddComponent<AchievementRowView>();
                Wire(view, ("background", back), ("nameText", name), ("goalText", goal), ("tierText", tier), ("progressText", progress),
                    ("rewardText", reward), ("progressFill", fill), ("claimButton", claim));
                rows[i] = view;
            }

            var panel = container.gameObject.AddComponent<AchievementsPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("openButton", openButton), ("closeButton", close), ("badge", badge), ("badgeText", badgeText));
            WireArray(panel, "rows", rows);
            badge.SetActive(false);
            root.gameObject.SetActive(false);
            return panel;
        }

        // Daily bonus window (v0.42.0). The positions below are in pixels of the supplied window picture (Sources/daily-rewards/reward-bg.png);
        // the imported (trimmed) window starts at (DailyOriginX, DailyOriginY) in that picture and is drawn DailyScale times as big.
        private const float DailyOriginX = 192f, DailyOriginY = 32f, DailyWidth = 1310f, DailyHeight = 837f, DailyScale = 1.2f; // v0.45.1: 1.07 -> 1.2 (bigger window, about 93% of the screen height)
        private const string DailyArt = "Assets/_Game/Art/UI/Daily/";

        private static DailyRewardDialog BuildDailyRewardDialog(Transform canvas)
        {
            Sprite Load(string file)
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(DailyArt + file);
                if (sprite == null) throw new System.InvalidOperationException($"Missing {DailyArt}{file}: import Sources/daily-rewards through Greenly > Art > Import AI Art Folder first.");
                return sprite;
            }

            var windowSprite = Load("PH_UI_RewardWindow.png");
            var sceneSprite = Load("PH_UI_RewardScene.png");
            var cardSprite = Load("PH_UI_RewardCard.png");
            var todaySprite = Load("PH_UI_RewardToday.png");
            var tickSprite = Load("PH_UI_RewardTick.png");
            var lockedSprite = Load("PH_UI_RewardLocked.png");
            var closeSprite = Load("PH_UI_RewardClose.png");
            var chestSprite = Load("PH_UI_RewardChest.png");
            var claimSprite = Load("PH_UI_RewardClaim.png");

            float S(float v) => v * DailyScale;
            var topLeft = new Vector2(0f, 1f);
            RectTransform At(Transform parent, string name, float x, float y, float w, float h) =>
                MakeRect(name, parent, topLeft, topLeft, topLeft, new Vector2(S(x), -S(y)), new Vector2(S(w), S(h)));
            Image Picture(RectTransform rt, Sprite sprite)
            {
                var img = rt.gameObject.AddComponent<Image>();
                img.sprite = sprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
                return img;
            }

            var container = Stretch("DailyRewardDialog", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);
            var window = MakeRect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(S(DailyWidth), S(DailyHeight)));

            // The scene picture goes first: the window picture has a see-through hole (x 233..1462, y 212..829) that shows it, and its
            // frame hides the picture's edges, so the picture is a little bigger than the hole.
            const float holeX = 233f, holeY = 212f, holeW = 1230f, holeH = 618f, overlap = 6f;
            float sceneW = holeW + 2f * overlap, sceneH = sceneW * sceneSprite.rect.height / sceneSprite.rect.width;
            Picture(At(window, "Scene", holeX - overlap - DailyOriginX, holeY + holeH * 0.5f - sceneH * 0.5f - DailyOriginY, sceneW, sceneH), sceneSprite);
            Picture(Stretch("Frame", window), windowSprite);

            var backs = new Image[5];
            var days = new TMP_Text[5];
            var icons = new Image[5];
            var amounts = new TMP_Text[5];
            var ticks = new GameObject[5];
            var ribbons = new GameObject[5];
            var plates = new GameObject[5];
            var claims = new Button[5];
            var brown = new Color(0.52f, 0.36f, 0.22f);
            for (int i = 0; i < 5; i++)
            {
                const float cardW = 265f, cardH = 258f;
                var card = At(window, $"Day{i + 1}", 250f + 235f * i - DailyOriginX, 563f - DailyOriginY, cardW, cardH);
                backs[i] = Picture(card, cardSprite);
                days[i] = Label(At(card, "Day", 36f, 12f, 200f, 44f), "Text", $"Day {i + 1}", 32, TextAnchor.MiddleCenter, brown, FontStyle.Bold);
                icons[i] = Picture(At(card, "Icon", 95f, 50f, 80f, 80f), null);
                amounts[i] = Label(At(card, "Amount", 36f, 128f, 200f, 60f), "Text", "", 24, TextAnchor.UpperCenter, brown, FontStyle.Bold);
                ticks[i] = Picture(At(card, "Tick", 80f, 80f, 112f, 90f), tickSprite).gameObject;
                plates[i] = Picture(At(card, "Locked", 36f, 196f, 200f, 71f), lockedSprite).gameObject;
                ribbons[i] = Picture(At(card, "TodayRibbon", 17f, -36f, 230f, 72f), todaySprite).gameObject;
                // The Claim button is the picture itself ("CLAIM" is drawn into it); it hangs a little below the card like the reference.
                var claimRect = At(card, "ClaimButton", 46f, 190f, 180f, 83f);
                var claimImage = claimRect.gameObject.AddComponent<Image>();
                claimImage.sprite = claimSprite;
                claimImage.preserveAspect = true;
                var claim = claimRect.gameObject.AddComponent<Button>();
                claim.targetGraphic = claimImage;
                claims[i] = claim;
            }

            // The close button covers the one drawn into the window picture (centre (1409, 118), 68 px across).
            var close = new GameObject("CloseButton", typeof(RectTransform), typeof(Image), typeof(Button));
            close.layer = LayerMask.NameToLayer("UI");
            var closeRect = (RectTransform)close.transform;
            closeRect.SetParent(window, false);
            closeRect.anchorMin = closeRect.anchorMax = topLeft;
            closeRect.pivot = new Vector2(0.5f, 0.5f);
            closeRect.sizeDelta = new Vector2(S(74f), S(74f));
            closeRect.anchoredPosition = new Vector2(S(1409f - DailyOriginX), -S(118f - DailyOriginY));
            var closeImage = close.GetComponent<Image>();
            closeImage.sprite = closeSprite;
            closeImage.preserveAspect = true;
            var closeButton = close.GetComponent<Button>();
            closeButton.targetGraphic = closeImage;

            var dialog = container.gameObject.AddComponent<DailyRewardDialog>();
            Wire(dialog, ("dialogRoot", root.gameObject), ("closeButton", closeButton),
                ("coinSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath)),
                ("gemSprite", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.GemIconPath)),
                ("chestSprite", chestSprite));
            WireArray(dialog, "cardBackgrounds", backs);
            WireArray(dialog, "dayTexts", days);
            WireArray(dialog, "icons", icons);
            WireArray(dialog, "amountTexts", amounts);
            WireArray(dialog, "ticks", ticks);
            WireArray(dialog, "todayRibbons", ribbons);
            WireArray(dialog, "lockedPlates", plates);
            WireArray(dialog, "claimButtons", claims);
            root.gameObject.SetActive(false);
            return dialog;
        }

        private static LevelUpDialog BuildLevelUpDialog(Transform canvas)
        {
            var container = Stretch("LevelUpDialog", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);
            var window = MakeRect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900, 560));
            AddImage(window, new Color(1f, 0.95f, 0.75f));

            var titleRect = MakeRect("Title", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -40), new Vector2(-60, 130));
            var title = Label(titleRect, "Text", "Level 2!", 96, TextAnchor.MiddleCenter, new Color(0.85f, 0.45f, 0.1f), FontStyle.Bold);
            var rewardsRect = MakeRect("Rewards", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -190), new Vector2(-60, 70));
            var rewards = Label(rewardsRect, "Text", "+100 coins", 44, TextAnchor.MiddleCenter, Ink, FontStyle.Bold);
            var unlocksRect = MakeRect("Unlocks", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -270), new Vector2(-80, 120));
            var unlocks = Label(unlocksRect, "Text", "New: Corn", 38, TextAnchor.MiddleCenter, Ink);

            var ok = MakeButton(window, "OkButton", "Great!", new Vector2(320, 110), Green, 44);
            var okRect = (RectTransform)ok.transform;
            okRect.anchorMin = okRect.anchorMax = okRect.pivot = new Vector2(0.5f, 0f);
            okRect.anchoredPosition = new Vector2(0, 40);

            var dialog = container.gameObject.AddComponent<LevelUpDialog>();
            Wire(dialog, ("dialogRoot", root.gameObject), ("titleText", title), ("rewardsText", rewards), ("unlocksText", unlocks), ("okButton", ok));
            root.gameObject.SetActive(false);
            return dialog;
        }

        // Barn window (v0.42.0). Positions are in pixels of the imported window picture (1500 x 1078): the items show through its
        // see-through hole, the capacity sits in its bottom slot, the Upgrade button overlaps the slot's right end.
        private const float BarnScale = 0.88f;
        private const string BarnArt = "Assets/_Game/Art/UI/Barn/";

        private static BarnPanel BuildBarnPanel(Transform canvas)
        {
            Sprite Load(string file)
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(BarnArt + file);
                if (sprite == null) throw new System.InvalidOperationException($"Missing {BarnArt}{file}: import Sources/modal/barn through Greenly > Art > Import AI Art Folder first.");
                return sprite;
            }

            var windowSprite = Load("PH_UI_BarnWindow.png");
            var upgradeSprite = Load("PH_UI_BarnUpgrade.png");
            var closeSprite = Load("PH_UI_BarnClose.png");

            float S(float v) => v * BarnScale;
            var topLeft = new Vector2(0f, 1f);
            RectTransform At(Transform parent, string name, float x, float y, float w, float h) =>
                MakeRect(name, parent, topLeft, topLeft, topLeft, new Vector2(S(x), -S(y)), new Vector2(S(w), S(h)));
            var brown = new Color(0.50f, 0.25f, 0.12f);

            var container = Stretch("BarnPanel", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);
            var window = MakeRect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(S(1500f), S(1078f)));

            // The cream panel the items sit on (the frame's hole is see-through).
            AddImage(At(window, "Backing", 30f, 256f, 1440f, 640f), new Color(1f, 0.97f, 0.88f), raycast: false);

            // Items: a scrolling grid under the frame (the frame hides what scrolls past the hole's edges).
            var items = At(window, "Items", 34f, 260f, 1432f, 516f); // v0.45.58: the upgrade needs strip sits under it
            var itemsHit = items.gameObject.AddComponent<Image>();
            itemsHit.color = new Color(0f, 0f, 0f, 0f);
            items.gameObject.AddComponent<RectMask2D>();
            var content = MakeRect("Content", items, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
            var grid = content.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(S(1432f / 6f), S(214f));
            grid.spacing = new Vector2(0f, S(6f));
            grid.padding = new RectOffset(0, 0, Mathf.RoundToInt(S(18f)), Mathf.RoundToInt(S(18f)));
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.childAlignment = TextAnchor.UpperLeft;
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 6;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var scroll = items.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = items;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.scrollSensitivity = 40f;

            // Item cell template: the picture with its amount under it.
            var template = MakeRect("ItemTemplate", content, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(S(1432f / 6f), S(214f)));
            var templateImage = template.gameObject.AddComponent<Image>();
            templateImage.color = new Color(0f, 0f, 0f, 0f);
            var cellButton = template.gameObject.AddComponent<Button>();
            cellButton.targetGraphic = templateImage;
            cellButton.transition = Selectable.Transition.None;
            var iconRect = MakeRect("Icon", template, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -S(8f)), new Vector2(S(140f), S(140f)));
            var icon = iconRect.gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var amountRect = MakeRect("Amount", template, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, S(2f)), new Vector2(0, S(64f)));
            var amountText = Label(amountRect, "Text", "0", 46, TextAnchor.MiddleCenter, brown, FontStyle.Bold);
            amountText.raycastTarget = false;
            var itemView = template.gameObject.AddComponent<BarnItemView>();
            Wire(itemView, ("icon", icon), ("amountText", amountText), ("button", cellButton));
            template.gameObject.SetActive(false);

            var emptyRect = At(window, "Empty", 134f, 480f, 1232f, 200f);
            var empty = Label(emptyRect, "Text", "Your barn is empty.\nHarvest crops to fill it.", 44, TextAnchor.MiddleCenter, new Color(0.55f, 0.42f, 0.3f), FontStyle.Bold);

            // The frame on top.
            var frame = Stretch("Frame", window);
            var frameImage = frame.gameObject.AddComponent<Image>();
            frameImage.sprite = windowSprite;
            frameImage.preserveAspect = true;
            frameImage.raycastTarget = false;

            var title = Label(At(window, "Title", 300f, 62f, 900f, 120f), "Text", "Barn", 84, TextAnchor.MiddleCenter, brown, FontStyle.Bold);

            // Capacity (left of the Upgrade button, in the bottom slot) and the cost note under it.
            var capacity = Label(At(window, "Capacity", 280f, 936f, 600f, 52f), "Text", "Capacity: 0/0", 44, TextAnchor.MiddleCenter, brown, FontStyle.Bold);
            capacity.richText = true;
            capacity.textWrappingMode = TextWrappingModes.NoWrap;
            var note = Label(At(window, "UpgradeNote", 280f, 984f, 600f, 34f), "Text", "", 26, TextAnchor.MiddleCenter, new Color(0.6f, 0.4f, 0.25f), FontStyle.Bold);

            // v0.45.58: what the next upgrade needs: a row of material pictures with have/need under the items.
            var needs = At(window, "UpgradeNeeds", 40f, 780f, 1420f, 112f);
            AddImage(needs, new Color(0.95f, 0.88f, 0.72f), raycast: false);
            Label(MakeRect("Label", needs, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(S(24f), 0f), new Vector2(S(330f), 0f)),
                "Text", "Upgrade needs:", 38, TextAnchor.MiddleLeft, brown, FontStyle.Bold).raycastTarget = false;
            var needsRow = MakeRect("Row", needs, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(S(360f), 0f), new Vector2(-S(380f), 0f));
            HRow(needsRow, 24, TextAnchor.MiddleLeft);
            var needIcons = new Image[5];
            var needTexts = new TMP_Text[5];
            for (int i = 0; i < 5; i++)
            {
                var cell = MakeRect($"Need{i}", needsRow, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(S(190f), S(100f)));
                var cellLayout = cell.gameObject.AddComponent<LayoutElement>();
                cellLayout.preferredWidth = S(190f);
                cellLayout.preferredHeight = S(100f);
                var iconR = MakeRect("Icon", cell, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(S(88f), S(88f)));
                needIcons[i] = iconR.gameObject.AddComponent<Image>();
                needIcons[i].preserveAspect = true;
                needIcons[i].raycastTarget = false;
                needTexts[i] = Label(MakeRect("Count", cell, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(S(92f), 0f), new Vector2(-S(92f), 0f)),
                    "Text", "0/0", 38, TextAnchor.MiddleLeft, brown, FontStyle.Bold);
                needTexts[i].richText = true;
                needTexts[i].raycastTarget = false;
            }

            var upgradeRect = At(window, "ExpandButton", 889f, 918f, 340f, 112f);
            var upgradeImage = upgradeRect.gameObject.AddComponent<Image>();
            upgradeImage.sprite = upgradeSprite;
            upgradeImage.preserveAspect = true;
            var upgrade = upgradeRect.gameObject.AddComponent<Button>();
            upgrade.targetGraphic = upgradeImage;
            var upgradeColors = upgrade.colors;
            upgradeColors.disabledColor = new Color(0.62f, 0.62f, 0.62f, 1f);
            upgrade.colors = upgradeColors;

            var closeRect = At(window, "CloseButton", 1376f, 28f, 100f, 100f);
            var closeImage = closeRect.gameObject.AddComponent<Image>();
            closeImage.sprite = closeSprite;
            closeImage.preserveAspect = true;
            var close = closeRect.gameObject.AddComponent<Button>();
            close.targetGraphic = closeImage;

            // The sell card: opens over the window when an item is tapped.
            var detail = Stretch("Detail", root); // over the whole screen, so its dimming has no square corners
            var backdropImage = detail.gameObject.AddComponent<Image>();
            backdropImage.color = new Color(0f, 0f, 0f, 0.40f);
            var backdrop = detail.gameObject.AddComponent<Button>();
            backdrop.targetGraphic = backdropImage;
            backdrop.transition = Selectable.Transition.None;
            var card = MakeRect("Card", detail, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, S(20f)), new Vector2(S(640f), S(560f)));
            AddImage(card, new Color(1f, 0.95f, 0.8f));
            var cardBlock = card.gameObject.AddComponent<Button>(); // absorbs taps on the card so they do not close it
            cardBlock.targetGraphic = card.GetComponent<Image>();
            cardBlock.transition = Selectable.Transition.None;
            var detailIconRect = MakeRect("Icon", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -S(28f)), new Vector2(S(190f), S(190f)));
            var detailIcon = detailIconRect.gameObject.AddComponent<Image>();
            detailIcon.preserveAspect = true;
            detailIcon.raycastTarget = false;
            var detailName = Label(MakeRect("Name", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -S(228f)), new Vector2(-S(40f), S(70f))),
                "Text", "Item", 54, TextAnchor.MiddleCenter, brown, FontStyle.Bold);
            var detailInfo = Label(MakeRect("Info", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -S(296f)), new Vector2(-S(40f), S(56f))),
                "Text", "x0", 34, TextAnchor.MiddleCenter, new Color(0.45f, 0.32f, 0.2f), FontStyle.Bold);
            var sellRow = MakeRect("Buttons", card, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, S(28f)), new Vector2(-S(40f), S(130f)));
            HRow(sellRow, 16, TextAnchor.MiddleCenter);
            var sellOne = MakeButton(sellRow, "SellOneButton", "Sell 1", new Vector2(S(250f), S(120f)), Blue, 38);
            var sellAll = MakeButton(sellRow, "SellAllButton", "Sell all", new Vector2(S(290f), S(120f)), Green, out var sellAllLabel, 34);
            var detailCloseRect = MakeRect("CloseButton", card, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-S(12f), -S(12f)), new Vector2(S(80f), S(80f)));
            var detailCloseImage = detailCloseRect.gameObject.AddComponent<Image>();
            detailCloseImage.sprite = closeSprite;
            detailCloseImage.preserveAspect = true;
            var detailClose = detailCloseRect.gameObject.AddComponent<Button>();
            detailClose.targetGraphic = detailCloseImage;

            var panel = container.gameObject.AddComponent<BarnPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("capacityText", capacity), ("upgradeNote", note), ("scroll", scroll),
                ("itemsParent", content), ("itemTemplate", itemView), ("emptyText", empty), ("titleText", title), ("expandButton", upgrade), ("closeButton", close),
                ("detailRoot", detail.gameObject), ("detailBackdrop", backdrop), ("detailClose", detailClose), ("detailIcon", detailIcon),
                ("detailName", detailName), ("detailInfo", detailInfo), ("detailSellOne", sellOne), ("detailSellAll", sellAll),
                ("detailSellAllLabel", sellAllLabel), ("needsRoot", needs.gameObject));
            WireArray(panel, "needIcons", needIcons);
            WireArray(panel, "needTexts", needTexts);
            detail.gameObject.SetActive(false);
            root.gameObject.SetActive(false);
            return panel;
        }

        private static ConstructionPanel BuildConstructionPanel(RectTransform safe)
        {
            var container = Stretch("ConstructionPanel", safe);
            var root = MakeRect("Root", container, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 196), new Vector2(1100, 220));
            AddImage(root, PanelColor);

            var titleRect = MakeRect("Title", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -10), new Vector2(-48, 54));
            var title = Label(titleRect, "Text", "Building: under construction", 36, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
            var statusRect = MakeRect("Status", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24, -72), new Vector2(440, 56));
            var status = Label(statusRect, "Text", "Ready in 1m 00s", 34, TextAnchor.MiddleLeft, Ink);
            var barBg = MakeRect("ProgressBar", root, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24, 34), new Vector2(440, 36));
            AddImage(barBg, new Color(0.82f, 0.78f, 0.7f), raycast: false);
            var fillRect = Stretch("Fill", barBg, 4f);
            var fill = AddImage(fillRect, new Color(0.95f, 0.65f, 0.15f), raycast: false);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillAmount = 0.4f;

            var buttons = MakeRect("Buttons", root, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24, 20), new Vector2(580, 130));
            HRow(buttons, 16, TextAnchor.MiddleRight);
            var ad = MakeButton(buttons, "AdButton", "Finish now", new Vector2(280, 120), new Color(0.95f, 0.65f, 0.15f), out var adLabel, 30);
            var gems = MakeButton(buttons, "GemsButton", "Finish now", new Vector2(280, 120), new Color(0.3f, 0.6f, 0.85f), out var gemsLabel, 30);

            var panel = container.gameObject.AddComponent<ConstructionPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("titleText", title), ("statusText", status), ("progressFill", fill),
                ("adButton", ad), ("adLabel", adLabel), ("gemsButton", gems), ("gemsLabel", gemsLabel));
            root.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>
        /// v0.41.0 production window: our wooden window (as the Build screen) over the darkened town. Sign = factory name,
        /// ‹ › step through your factories. Top: the Collect tray (left) and the shelf of baskets = the queue (right), with
        /// the padlock basket that buys another slot. Middle right: Finish now buttons. Bottom: the products.
        /// </summary>
        private static FactoryPanel BuildFactoryPanel(RectTransform safe)
        {
            var container = Stretch("FactoryPanel", safe);
            var root = Stretch("Root", container);
            var dimImage = AddImage(root, Dim, rounded: false);
            var dimmer = root.gameObject.AddComponent<Button>();
            dimmer.targetGraphic = dimImage;
            dimmer.transition = Selectable.Transition.None;
            var frame = BuildShopFrame(root, "Window", "BAKERY", out var inner, out var close, out var title, new Vector2(1560, 500));
            frame.anchoredPosition = new Vector2(0, 195); // the product tray sits below, clear of the selection bar
            var arrowColor = new Color(0.95f, 0.6f, 0.15f);
            var previous = MakeButton(frame, "PreviousButton", "<", new Vector2(104, 104), arrowColor, out _, 60);
            var next = MakeButton(frame, "NextButton", ">", new Vector2(104, 104), arrowColor, out _, 60);
            foreach (var (b, x) in new[] { (previous, -440f), (next, 440f) })
            {
                var r = (RectTransform)b.transform;
                r.anchorMin = r.anchorMax = new Vector2(0.5f, 1f);
                r.pivot = new Vector2(0.5f, 0.5f);
                r.anchoredPosition = new Vector2(x, -4);
                var img = b.GetComponent<Image>();
                img.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CirclePath);
                img.type = Image.Type.Simple;
                img.color = arrowColor;
            }

            Sprite Production(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);
            var basketSprite = Production(PlaceholderArtGenerator.BasketPath);
            var lockedSprite = Production(PlaceholderArtGenerator.LockedBasketPath);
            var ringSprite = Production(PlaceholderArtGenerator.RingPath);
            var glowSprite = Production(PlaceholderArtGenerator.GlowPath);
            var circleSprite = Production(PlaceholderArtGenerator.CirclePath);
            var woodSprite = Production(PlaceholderArtGenerator.WoodPath);

            // Output machine (top left): a teal cabinet with a ready lamp, an output screen that shows the product that
            // just came out (or the factory itself, faded), a chute and the Collect button.
            var tray = MakeRect("CollectTray", inner, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24, -64), new Vector2(270, 270));
            AddImage(tray, new Color(0.08f, 0.22f, 0.26f));
            var cabinet = Stretch("Cabinet", tray, 6f);
            AddImage(cabinet, new Color(0.16f, 0.40f, 0.45f), raycast: false);
            foreach (var x in new[] { 18f, 252f })
                foreach (var y in new[] { -18f, -252f })
                {
                    var rivet = MakeRect("Rivet", tray, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), new Vector2(x, y), new Vector2(10, 10));
                    var rivetImg = rivet.gameObject.AddComponent<Image>();
                    rivetImg.sprite = circleSprite;
                    rivetImg.color = new Color(0.72f, 0.85f, 0.86f);
                    rivetImg.raycastTarget = false;
                }

            var trayLabel = Label(MakeRect("Title", tray, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(-14, -8), new Vector2(-110, 40)),
                "Text", "Ready", 28, TextAnchor.MiddleLeft, new Color(1f, 0.95f, 0.8f), FontStyle.Bold);
            trayLabel.raycastTarget = false;
            var lampRing = MakeRect("Lamp", tray, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-34, -28), new Vector2(36, 36));
            var lampRingImg = lampRing.gameObject.AddComponent<Image>();
            lampRingImg.sprite = circleSprite;
            lampRingImg.color = new Color(0.06f, 0.15f, 0.18f);
            lampRingImg.raycastTarget = false;
            var lampLight = MakeRect("Light", lampRing, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(26, 26));
            var lamp = lampLight.gameObject.AddComponent<Image>();
            lamp.sprite = circleSprite;
            lamp.color = new Color(0.35f, 0.4f, 0.42f);
            lamp.raycastTarget = false;

            var screen = MakeRect("Screen", tray, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -50), new Vector2(222, 112));
            AddImage(screen, new Color(0.05f, 0.13f, 0.16f), raycast: false);
            var screenGlass = Stretch("Glass", screen, 4f);
            AddImage(screenGlass, new Color(0.10f, 0.25f, 0.29f), raycast: false);
            var trayGlow = MakeRect("Glow", tray, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -106), new Vector2(150, 150));
            var trayGlowImg = trayGlow.gameObject.AddComponent<Image>();
            trayGlowImg.sprite = glowSprite;
            trayGlowImg.color = new Color(1f, 0.85f, 0.3f, 0.7f);
            trayGlowImg.raycastTarget = false;
            var collectIconRect = MakeRect("Icon", tray, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -106), new Vector2(92, 92));
            var collectIcon = collectIconRect.gameObject.AddComponent<Image>();
            collectIcon.preserveAspect = true;
            collectIcon.raycastTarget = false;

            // Chute under the screen.
            var chute = MakeRect("Chute", tray, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -166), new Vector2(150, 12));
            AddImage(chute, new Color(0.04f, 0.10f, 0.12f), raycast: false);

            var collect = MakeButton(tray, "CollectButton", "Collect", new Vector2(226, 64), Green, out var collectLabel, 30);
            var collectRect = (RectTransform)collect.transform;
            collectRect.anchorMin = collectRect.anchorMax = new Vector2(0.5f, 0f);
            collectRect.pivot = new Vector2(0.5f, 0f);
            collectRect.anchoredPosition = new Vector2(0, 16);
            collectLabel.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            collectLabel.enableAutoSizing = true;
            collectLabel.fontSizeMin = 20;
            collectLabel.fontSizeMax = 30;

            // Shelf of baskets (top right).
            var queueTitleRect = MakeRect("QueueTitle", inner, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(318, -64), new Vector2(400, 44));
            var queueTitle = Label(queueTitleRect, "Text", "Queue 0/3", 30, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
            // Conveyor belt under the baskets: dark frame, clipped moving belt strip, a roller at each end.
            var shelf = MakeRect("Shelf", inner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, 36));
            shelf.offsetMin = new Vector2(310, shelf.offsetMin.y);
            shelf.offsetMax = new Vector2(-20, shelf.offsetMax.y);
            shelf.anchoredPosition = new Vector2(shelf.anchoredPosition.x, -314);
            AddImage(shelf, new Color(0.10f, 0.11f, 0.13f), raycast: false);
            var beltClip = Stretch("BeltClip", shelf, 3f);
            beltClip.gameObject.AddComponent<RectMask2D>();
            var beltStrip = Stretch("Strip", beltClip);
            var beltImg = beltStrip.gameObject.AddComponent<Image>();
            beltImg.sprite = Production(PlaceholderArtGenerator.BeltPath);
            beltImg.type = Image.Type.Tiled;
            beltImg.raycastTarget = false;
            if (beltImg.sprite == null) beltImg.color = new Color(0.25f, 0.27f, 0.30f);
            foreach (var (name, anchorX) in new[] { ("RollerLeft", 0f), ("RollerRight", 1f) })
            {
                var roller = MakeRect(name, shelf, new Vector2(anchorX, 0.5f), new Vector2(anchorX, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44, 44));
                var rollerImg = roller.gameObject.AddComponent<Image>();
                rollerImg.sprite = circleSprite;
                rollerImg.color = new Color(0.62f, 0.65f, 0.70f);
                rollerImg.raycastTarget = false;
                var hub = MakeRect("Hub", roller, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(16, 16));
                var hubImg = hub.gameObject.AddComponent<Image>();
                hubImg.sprite = circleSprite;
                hubImg.color = new Color(0.30f, 0.32f, 0.36f);
                hubImg.raycastTarget = false;
            }

            var belt = shelf.gameObject.AddComponent<BeltScroller>();
            Wire(belt, ("strip", beltStrip));

            var slotsRow = MakeRect("Slots", inner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0, 210));
            slotsRow.offsetMin = new Vector2(318, slotsRow.offsetMin.y);
            slotsRow.offsetMax = new Vector2(-28, slotsRow.offsetMax.y);
            slotsRow.anchoredPosition = new Vector2(slotsRow.anchoredPosition.x, -112);
            HRow(slotsRow, 10, TextAnchor.LowerLeft);

            // Base 3 slots + up to 3 bought ones (GameContent.maxExtraQueueSlots).
            var slotViews = new QueueSlotView[6];
            for (int i = 0; i < slotViews.Length; i++)
            {
                var slot = MakeRect($"Slot{i + 1}", slotsRow, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150, 210));
                Prefer(slot, 150, 210);
                var basketRect = MakeRect("Basket", slot, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0, 125));
                var basket = basketRect.gameObject.AddComponent<Image>();
                basket.sprite = basketSprite;
                basket.preserveAspect = true;
                basket.raycastTarget = false;
                var glowRect = MakeRect("Glow", slot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -62), new Vector2(150, 150));
                var glow = glowRect.gameObject.AddComponent<Image>();
                glow.sprite = glowSprite;
                glow.raycastTarget = false;
                var ringRect = MakeRect("Ring", slot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -62), new Vector2(116, 116));
                var ringBack = ringRect.gameObject.AddComponent<Image>();
                ringBack.sprite = ringSprite;
                ringBack.color = new Color(0.36f, 0.21f, 0.09f, 0.35f);
                ringBack.raycastTarget = false;
                var fillRect = Stretch("Fill", ringRect);
                var fill = fillRect.gameObject.AddComponent<Image>();
                fill.sprite = ringSprite;
                fill.color = Green;
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Radial360;
                fill.fillOrigin = (int)Image.Origin360.Top;
                fill.fillClockwise = true;
                fill.raycastTarget = false;
                var slotIconRect = MakeRect("Icon", slot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -62), new Vector2(92, 92));
                var slotIcon = slotIconRect.gameObject.AddComponent<Image>();
                slotIcon.raycastTarget = false;
                var statusRect = MakeRect("Status", slot, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 26), new Vector2(-24, 40));
                var status = Label(statusRect, "Text", "Empty", 24, TextAnchor.MiddleCenter, new Color(1f, 0.97f, 0.9f), FontStyle.Bold);
                var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);
                if (outline != null) status.fontSharedMaterial = outline;
                status.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                var view = slot.gameObject.AddComponent<QueueSlotView>();
                Wire(view, ("background", basket), ("icon", slotIcon), ("statusText", status), ("progressFill", fill), ("glow", glow));
                slotViews[i] = view;
            }

            // Padlock basket: buy another slot.
            var addSlotRect = MakeRect("AddSlotButton", slotsRow, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150, 210));
            Prefer(addSlotRect, 150, 210);
            var lockedRect = MakeRect("Basket", addSlotRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0, 125));
            var locked = lockedRect.gameObject.AddComponent<Image>();
            locked.sprite = lockedSprite;
            locked.preserveAspect = true;
            var addSlot = addSlotRect.gameObject.AddComponent<Button>();
            addSlot.targetGraphic = locked;
            // Price on a dark pill with a coin, above the padlock basket.
            var pill = MakeRect("PricePill", addSlotRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -16), new Vector2(146, 54));
            AddImage(pill, new Color(0.22f, 0.13f, 0.06f, 0.85f), raycast: false);
            var coinRect = MakeRect("Coin", pill, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(4, 0), new Vector2(46, 46));
            var coin = coinRect.gameObject.AddComponent<Image>();
            coin.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath);
            coin.preserveAspect = true;
            coin.raycastTarget = false;
            var priceRect = MakeRect("Label", pill, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            priceRect.offsetMin = new Vector2(52, 2);
            priceRect.offsetMax = new Vector2(-8, -2);
            var addSlotLabel = Label(priceRect, "Text", "250", 30, TextAnchor.MiddleCenter, new Color(1f, 0.93f, 0.6f), FontStyle.Bold);
            addSlotLabel.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            addSlotLabel.enableAutoSizing = true;
            addSlotLabel.fontSizeMin = 18;
            addSlotLabel.fontSizeMax = 30;

            // Finish-now buttons (under the shelf, right).
            var actions = MakeRect("Actions", inner, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-130, -352), new Vector2(700, 80));
            HRow(actions, 12, TextAnchor.MiddleRight);
            var finish = MakeButton(actions, "FinishNowButton", "Finish now", new Vector2(250, 76), new Color(0.95f, 0.65f, 0.15f), out var finishLabel, 24);
            var factoryGems = MakeButton(actions, "GemsButton", "Finish now\n1 gem", new Vector2(230, 76), new Color(0.3f, 0.6f, 0.85f), out var factoryGemsLabel, 24);

            // Products: their own wooden tray under the window, big round buttons (scroll sideways when there are many).
            var products = MakeRect("Products", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -208), new Vector2(1180, 236));
            AddImage(products, new Color(0.30f, 0.17f, 0.07f));
            var productsWood = Stretch("Wood", products, 5f);
            var productsWoodImg = productsWood.gameObject.AddComponent<Image>();
            productsWoodImg.sprite = woodSprite;
            productsWoodImg.type = Image.Type.Tiled;
            productsWoodImg.raycastTarget = false;
            var productsInner = Stretch("Inner", products, 18f);
            AddImage(productsInner, new Color(1f, 0.96f, 0.86f));
            var recipesViewport = Stretch("RecipesViewport", productsInner, 6f);
            var recipes = HorizontalScrollList(recipesViewport, "Recipes", 14);
            // Centred: a factory with two products shows them in the middle of the tray (many still scroll).
            recipes.anchorMin = new Vector2(0.5f, 0f);
            recipes.anchorMax = new Vector2(0.5f, 1f);
            recipes.pivot = new Vector2(0.5f, 0.5f);
            recipes.anchoredPosition = Vector2.zero;

            var template = MakeRect("RecipeTemplate", recipes, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(250, 188));
            var bg = AddImage(template, new Color(1f, 1f, 1f, 0f));
            Prefer(template, 250, 188);
            var button = template.gameObject.AddComponent<Button>();
            button.targetGraphic = bg;
            var badgeRect = MakeRect("Badge", template, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -56), new Vector2(112, 112));
            var badge = badgeRect.gameObject.AddComponent<Image>();
            badge.sprite = circleSprite;
            badge.color = new Color(0.78f, 0.92f, 0.62f);
            badge.raycastTarget = false;
            var iconRect = MakeRect("Icon", template, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -56), new Vector2(90, 90));
            var icon = iconRect.gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var nameRect = MakeRect("Name", template, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 50), new Vector2(-8, 34));
            var nameText = Label(nameRect, "Text", "Product", 26, TextAnchor.MiddleCenter, Ink, FontStyle.Bold);
            var ingRect = MakeRect("Ingredients", template, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 0), new Vector2(-8, 52));
            var ingText = Label(ingRect, "Text", "", 21, TextAnchor.MiddleCenter, Ink);
            ingText.enableAutoSizing = true; // long recipes (Cake) shrink to fit the badge
            ingText.fontSizeMin = 14;
            ingText.fontSizeMax = 21;
            var recipeView = template.gameObject.AddComponent<RecipeButtonView>();
            Wire(recipeView, ("button", button), ("icon", icon), ("nameText", nameText), ("ingredientsText", ingText));
            template.gameObject.SetActive(false);

            var flyLayer = Stretch("FlyLayer", root);

            var panel = container.gameObject.AddComponent<FactoryPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("titleText", title), ("queueTitleText", queueTitle),
                ("closeButton", close), ("dimmerButton", dimmer), ("previousButton", previous), ("nextButton", next),
                ("flyLayer", flyLayer), ("collectIcon", collectIcon), ("collectGlow", trayGlow.gameObject),
                ("collectLamp", lamp), ("belt", belt),
                ("recipesParent", recipes), ("recipeTemplate", recipeView), ("collectButton", collect), ("collectLabel", collectLabel),
                ("finishNowButton", finish), ("finishNowLabel", finishLabel), ("gemsButton", factoryGems), ("gemsLabel", factoryGemsLabel),
                ("addSlotButton", addSlot), ("addSlotLabel", addSlotLabel));
            WireArray(panel, "slots", slotViews);
            root.gameObject.SetActive(false);
            return panel;
        }

        private static FieldPanel BuildFieldPanel(RectTransform safe)
        {
            var container = Stretch("FieldPanel", safe);
            var root = MakeRect("Root", container, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 196), new Vector2(1100, 260));
            AddImage(root, PanelColor);

            var titleRect = MakeRect("Title", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -10), new Vector2(-48, 54));
            var title = Label(titleRect, "Text", "Field", 38, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);

            // Growing / ready
            var growing = MakeRect("Growing", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            growing.offsetMin = new Vector2(24, 16);
            growing.offsetMax = new Vector2(-24, -66);
            var statusRect = MakeRect("Status", growing, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0, -10), new Vector2(520, 70));
            var status = Label(statusRect, "Text", "", 36, TextAnchor.MiddleLeft, Ink);
            var barBg = MakeRect("ProgressBar", growing, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0, 30), new Vector2(520, 36));
            AddImage(barBg, new Color(0.82f, 0.78f, 0.7f), raycast: false);
            var fillRect = Stretch("Fill", barBg, 4f);
            var fill = AddImage(fillRect, Green, raycast: false);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillAmount = 0.3f;
            var action = MakeButton(growing, "ActionButton", "Finish now", new Vector2(250, 140), new Color(0.95f, 0.65f, 0.15f), out var actionLabel, 30);
            var actionRect = (RectTransform)action.transform;
            actionRect.anchorMin = actionRect.anchorMax = actionRect.pivot = new Vector2(1f, 0.5f);
            actionRect.anchoredPosition = new Vector2(-262, 0);
            var fieldGems = MakeButton(growing, "GemsButton", "Finish now\n1 gem", new Vector2(250, 140), new Color(0.3f, 0.6f, 0.85f), out var fieldGemsLabel, 30);
            var fieldGemsRect = (RectTransform)fieldGems.transform;
            fieldGemsRect.anchorMin = fieldGemsRect.anchorMax = fieldGemsRect.pivot = new Vector2(1f, 0.5f);
            fieldGemsRect.anchoredPosition = Vector2.zero;
            growing.gameObject.SetActive(false);

            var panel = container.gameObject.AddComponent<FieldPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("titleText", title), ("growingView", growing.gameObject), ("statusText", status), ("progressFill", fill),
                ("actionButton", action), ("actionLabel", actionLabel), ("gemsButton", fieldGems), ("gemsLabel", fieldGemsLabel),
                ("font", UIFontAsset),
                ("coinIcon", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath)),
                ("barnIcon", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.UiArtFolder + "/PH_Icon_Barn.png")),
                ("grayscaleMaterial", AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIGrayscaleMaterialPath)));
            root.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>Developer mode: "DEV" button bottom-left + a panel of testing shortcuts (hidden in Google Play builds).</summary>
        private static DevPanel BuildDevPanel(Transform canvas)
        {
            var container = Stretch("DevPanel", canvas);
            var open = MakeButton(container, "DevButton", "DEV", new Vector2(110, 76), new Color(0.55f, 0.2f, 0.6f), 30);
            var openRect = (RectTransform)open.transform;
            openRect.anchorMin = openRect.anchorMax = openRect.pivot = new Vector2(0f, 0f);
            openRect.anchoredPosition = new Vector2(30, 30); // bottom-left corner: clear of every window's close button

            // v0.45.53: the DEV toolbox (owner's pick, "Design B"): a wooden board with a green ribbon, ten big tiles, grid-line
            // switches and a hold-to-use New town button. Art: Tools/ui/dev_toolbox_art.py.
            const string dev = "Assets/_Game/Art/UI/Dev/";
            const string ui = "Assets/_Game/Art/UI/";
            Sprite Art(string path) => AssetDatabase.LoadAssetAtPath<Sprite>(path);
            var brown = new Color(0.36f, 0.24f, 0.13f);

            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);
            var window = MakeRect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -20), new Vector2(1040, 640));
            var board = window.gameObject.AddComponent<Image>();
            board.sprite = Art(dev + "PH_Dev_Board.png");

            var ribbon = MakeRect("Ribbon", window, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(520, 120));
            ribbon.gameObject.AddComponent<Image>().sprite = Art(dev + "PH_Dev_Ribbon.png");
            var ribbonText = AddText(MakeRect("Title", ribbon, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0, 8), new Vector2(-140, -40)).gameObject,
                "DEV TOOLBOX", 46, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            ribbonText.raycastTarget = false;

            var closeRect = MakeRect("CloseButton", window, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-14, -10), new Vector2(92, 92));
            var closeImage = closeRect.gameObject.AddComponent<Image>();
            closeImage.sprite = Art(dev + "PH_Dev_Close.png");
            var close = closeRect.gameObject.AddComponent<Button>();
            close.targetGraphic = closeImage;

            var tiles = MakeRect("Tiles", window, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -100), new Vector2(950, 390));
            var grid = tiles.gameObject.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(176, 188);
            grid.spacing = new Vector2(17, 14);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 5;
            grid.childAlignment = TextAnchor.UpperCenter;

            Button Tile(string name, string title, string line, Color color, string icon)
            {
                var rt = MakeRect(name, tiles, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                var image = rt.gameObject.AddComponent<Image>();
                image.sprite = Art(dev + "PH_Dev_Tile.png");
                image.color = color;
                var button = rt.gameObject.AddComponent<Button>();
                button.targetGraphic = image;
                var shine = Stretch("Shine", rt).gameObject.AddComponent<Image>();
                shine.sprite = Art(dev + "PH_Dev_TileShine.png");
                shine.raycastTarget = false;
                var disc = MakeRect("Disc", rt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -10), new Vector2(96, 96));
                var discImage = disc.gameObject.AddComponent<Image>();
                discImage.sprite = Art(dev + "PH_Dev_Disc.png");
                discImage.raycastTarget = false;
                var iconImage = MakeRect("Icon", disc, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 3), new Vector2(68, 68)).gameObject.AddComponent<Image>();
                iconImage.sprite = Art(icon);
                iconImage.preserveAspect = true;
                iconImage.raycastTarget = false;
                var titleText = AddText(MakeRect("Label", rt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 52), new Vector2(-12, 40)).gameObject,
                    title, 29, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
                titleText.enableAutoSizing = true;
                titleText.fontSizeMin = 20;
                titleText.fontSizeMax = 29;
                titleText.raycastTarget = false;
                var lineText = AddText(MakeRect("Line", rt, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 22), new Vector2(-12, 30)).gameObject,
                    line, 19, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.92f), FontStyle.Bold);
                lineText.enableAutoSizing = true;
                lineText.fontSizeMin = 14;
                lineText.fontSizeMax = 19;
                lineText.raycastTarget = false;
                return button;
            }

            var coins = Tile("CoinsButton", "Coins", "+10k, +100 gems", new Color(0.96f, 0.69f, 0.16f), ui + "PH_Icon_Coin.png");
            var fillBarn = Tile("FillBarnButton", "Fill barn", "+10 each item", new Color(0.63f, 0.43f, 0.27f), ui + "PH_Icon_Barn.png");
            var levelUp = Tile("LevelUpButton", "Level up", "+1", new Color(0.26f, 0.52f, 0.84f), ui + "PH_Icon_Level.png");
            var unlockAll = Tile("UnlockAllButton", "Unlock all", $"level {DevTools.UnlockAllLevel}", new Color(0.26f, 0.52f, 0.84f), ui + "PH_Icon_Lock.png");
            var land = Tile("UnlockLandButton", "All land", "unlock", new Color(0.30f, 0.69f, 0.31f), dev + "PH_DevIcon_Land.png");
            var finish = Tile("FinishTimersButton", "Finish timers", "+ train, truck", new Color(0.30f, 0.69f, 0.31f), dev + "PH_DevIcon_Timers.png");
            var dailyAgain = Tile("DailyAgainButton", "Daily reward", "again", new Color(0.56f, 0.33f, 0.71f), ui + "PH_Icon_Chest.png");
            var startEvent = Tile("DevEventButton", "Weekend", "start event", new Color(0.94f, 0.51f, 0.16f), dev + "PH_DevIcon_Event.png");
            var findItem = Tile("DevCollectionButton", "Collection", "find an item", new Color(0f, 0.59f, 0.53f), dev + "PH_DevIcon_Search.png");
            var nextSeason = Tile("DevSeasonButton", "Season", "next (test)", new Color(0.43f, 0.59f, 0.24f), dev + "PH_DevIcon_Season.png");

            // Bottom strip: grid-line switches, then New town (held down).
            var strip = MakeRect("Bottom", window, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 50), new Vector2(950, 76));
            AddImage(strip, new Color(0.92f, 0.86f, 0.74f));
            var gridLabel = AddText(MakeRect("GridLabel", strip, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24, 0), new Vector2(150, 50)).gameObject,
                "Grid lines", 28, TextAnchor.MiddleLeft, brown, FontStyle.Bold);
            gridLabel.raycastTarget = false;
            Button Switch(string name, string label, float x, float width = 118)
            {
                var b = MakeButton(strip, name, label, new Vector2(width, 50), new Color(0.8f, 0.76f, 0.68f), 22);
                var rt = (RectTransform)b.transform;
                rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
                rt.anchoredPosition = new Vector2(x, 0);
                return b;
            }

            // v0.45.61: narrower grid switches and New town, to make room for the NPC X-ray switch.
            var gridCells = Switch("GridCellsButton", "Cells", 232);
            var gridLand = Switch("GridLandButton", "Land", 356);
            var gridBuildings = Switch("GridBuildingsButton", "Buildings", 480);
            var npcXray = Switch("NpcXrayButton", "NPC X-ray", 620, 134);

            var newTownRect = MakeRect("DevNewTownButton", strip, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-14, 0), new Vector2(232, 60));
            var newTownImage = AddImage(newTownRect, new Color(1f, 0.93f, 0.92f));
            newTownRect.gameObject.AddComponent<Outline>().effectColor = Red;
            newTownRect.GetComponent<Outline>().effectDistance = new Vector2(3, -3);
            var fill = MakeRect("Fill", newTownRect, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            AddImage(fill, new Color(Red.r, Red.g, Red.b, 0.45f), rounded: false, raycast: false);
            var newTownTitle = AddText(MakeRect("Label", newTownRect, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -2), Vector2.zero).gameObject,
                "New town", 26, TextAnchor.MiddleCenter, new Color(0.75f, 0.2f, 0.16f), FontStyle.Bold);
            newTownTitle.raycastTarget = false;
            var newTownLine = AddText(MakeRect("Line", newTownRect, Vector2.zero, new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 4), Vector2.zero).gameObject,
                "hold to delete this town", 16, TextAnchor.MiddleCenter, new Color(0.75f, 0.35f, 0.3f), FontStyle.Bold);
            newTownLine.raycastTarget = false;
            var newTown = newTownRect.gameObject.AddComponent<DevHoldButton>();
            Wire(newTown, ("fill", fill));
            newTownImage.raycastTarget = true;

            var panel = container.gameObject.AddComponent<DevPanel>();
            Wire(panel, ("openButton", open), ("panelRoot", root.gameObject), ("closeButton", close), ("coinsButton", coins),
                ("levelUpButton", levelUp), ("unlockAllButton", unlockAll), ("fillBarnButton", fillBarn),
                ("finishTimersButton", finish), ("unlockLandButton", land), ("dailyAgainButton", dailyAgain), ("eventButton", startEvent),
                ("collectionButton", findItem), ("seasonButton", nextSeason), ("newTownButton", newTown),
                ("gridCellsButton", gridCells), ("gridLandButton", gridLand), ("gridBuildingsButton", gridBuildings),
                ("npcXrayButton", npcXray));
            root.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>
        /// v0.44.4: the Expansion Conditions window. A cream rounded window with a darker rim over a dimmed town, a brown title,
        /// a warm brown well holding one cream card per requirement (icon, have/need, a tick when met, BUY for missing tools),
        /// and a big green EXPAND button. The window's width is set by LandPanel from the number of cards.
        /// </summary>
        private static LandPanel BuildLandPanel(RectTransform safe)
        {
            var brown = new Color(0.45f, 0.26f, 0.12f);
            var cream = new Color(1f, 0.96f, 0.86f);
            var rim = new Color(0.84f, 0.62f, 0.36f);
            var well = new Color(0.62f, 0.41f, 0.22f);
            var cardColor = new Color(1f, 0.98f, 0.91f);

            var container = Stretch("LandPanel", safe);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false); // dims the town and blocks taps behind the window

            const float height = 660f;
            var frameRect = MakeRect("Frame", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 10), new Vector2(1000, height));
            var rimRect = MakeRect("Rim", frameRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(20, 20));
            AddImage(rimRect, rim);
            var body = MakeRect("Body", frameRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            AddImage(body, cream);

            var title = Label(MakeRect("Title", frameRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -26), new Vector2(-160, 80)),
                "Text", "EXPANSION CONDITIONS", 54, TextAnchor.MiddleCenter, brown, FontStyle.Bold);
            title.enableAutoSizing = true;
            title.fontSizeMin = 34;
            title.fontSizeMax = 54;

            // The well with the cards.
            var wellRect = MakeRect("Well", frameRect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -118), new Vector2(-70, 330));
            AddImage(wellRect, well);
            var row = MakeRect("Cards", wellRect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var layout = HRow(row, 24, TextAnchor.MiddleCenter);

            var card = MakeRect("CardTemplate", row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(210, 290));
            Prefer(card, 210, 290);
            AddImage(card, cardColor, raycast: false);
            var iconRect = MakeRect("Icon", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -18), new Vector2(124, 124));
            var icon = iconRect.gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            var amount = Label(MakeRect("Amount", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -148), new Vector2(-16, 56)),
                "Text", "0/0", 40, TextAnchor.MiddleCenter, brown, FontStyle.Bold);
            amount.richText = true;
            amount.enableAutoSizing = true;
            amount.fontSizeMin = 22;
            amount.fontSizeMax = 40;
            var checkRect = MakeRect("Check", card, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-18, -18), new Vector2(64, 54));
            var check = checkRect.gameObject.AddComponent<Image>();
            check.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/Daily/PH_UI_RewardTick.png");
            check.preserveAspect = true;
            check.raycastTarget = false;
            if (check.sprite == null) check.color = Green;
            var buy = MakeButton(card, "BuyButton", "BUY", new Vector2(176, 64), Green, out var buyLabel, 30);
            var buyRect = (RectTransform)buy.transform;
            buyRect.anchorMin = buyRect.anchorMax = buyRect.pivot = new Vector2(0.5f, 0f);
            buyRect.anchoredPosition = new Vector2(0, 14);
            Object.DestroyImmediate(buy.GetComponent<LayoutElement>());
            var cardView = card.gameObject.AddComponent<ExpansionCardView>();
            Wire(cardView, ("icon", icon), ("amountText", amount), ("check", checkRect.gameObject), ("buyButton", buy), ("buyLabel", buyLabel));
            card.gameObject.SetActive(false);

            var info = Label(MakeRect("Info", frameRect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 160), new Vector2(-80, 48)),
                "Text", "", 28, TextAnchor.MiddleCenter, brown, FontStyle.Bold);
            info.enableAutoSizing = true;
            info.fontSizeMin = 18;
            info.fontSizeMax = 28;

            var expand = MakeButton(frameRect, "ExpandButton", "EXPAND", new Vector2(420, 120), Green, out var expandLabel, 56);
            var expandRect = (RectTransform)expand.transform;
            expandRect.anchorMin = expandRect.anchorMax = expandRect.pivot = new Vector2(0.5f, 0f);
            expandRect.anchoredPosition = new Vector2(0, 30);
            Object.DestroyImmediate(expand.GetComponent<LayoutElement>());

            var closeRect = MakeRect("CloseButton", frameRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-14, -14), new Vector2(104, 104));
            var closeImage = closeRect.gameObject.AddComponent<Image>();
            closeImage.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/Barn/PH_UI_BarnClose.png");
            closeImage.preserveAspect = true;
            if (closeImage.sprite == null) closeImage.color = Red;
            var close = closeRect.gameObject.AddComponent<Button>();
            close.targetGraphic = closeImage;

            var panel = container.gameObject.AddComponent<LandPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("frame", frameRect), ("titleText", title), ("infoText", info), ("cardsRow", row),
                ("cardTemplate", cardView), ("expandButton", expand), ("expandLabel", expandLabel), ("closeButton", close),
                ("coinIcon", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath)),
                ("populationIcon", AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.PeopleIconPath)));
            root.gameObject.SetActive(false);
            return panel;
        }

        private static TrainPanel BuildTrainPanel(RectTransform safe)
        {
            var container = Stretch("TrainPanel", safe);
            var root = MakeRect("Root", container, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 196), new Vector2(1640, 340));
            AddImage(root, PanelColor);

            var titleRect = MakeRect("Title", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24, -10), new Vector2(600, 54));
            var title = Label(titleRect, "Text", "Train Station", 38, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
            var statusRect = MakeRect("Status", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -10), new Vector2(-700, 54));
            var status = Label(statusRect, "Text", "", 32, TextAnchor.MiddleCenter, Ink, FontStyle.Bold);

            var row = MakeRect("Crates", root, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            row.offsetMin = new Vector2(24, 16);
            row.offsetMax = new Vector2(24 + 6 * 200 + 5 * 10, -72);
            HRow(row, 10, TextAnchor.MiddleLeft);

            var crates = new TrainCrateView[6];
            for (int i = 0; i < crates.Length; i++)
            {
                var card = MakeRect($"Crate{i + 1}", row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(200, 250));
                Prefer(card, 200, 250);
                var bg = AddImage(card, Color.white, raycast: false);
                var material = Label(MakeRect("Material", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -2), new Vector2(-8, 26)),
                    "Text", "", 19, TextAnchor.MiddleCenter, new Color(0.62f, 0.38f, 0.12f), FontStyle.Bold);
                var iconRect = MakeRect("Icon", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -26), new Vector2(-50, 70));
                var icon = iconRect.gameObject.AddComponent<Image>();
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                var name = Label(MakeRect("Name", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -98), new Vector2(-12, 32)),
                    "Text", "", 23, TextAnchor.MiddleCenter, Ink, FontStyle.Bold);
                var have = Label(MakeRect("Have", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -130), new Vector2(-12, 28)),
                    "Text", "", 22, TextAnchor.MiddleCenter, Ink);
                var reward = Label(MakeRect("Reward", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -158), new Vector2(-8, 28)),
                    "Text", "", 19, TextAnchor.MiddleCenter, new Color(0.45f, 0.42f, 0.38f));
                var load = MakeButton(card, "LoadButton", "Load", new Vector2(170, 52), Green, 28);
                var loadRect = (RectTransform)load.transform;
                loadRect.anchorMin = loadRect.anchorMax = loadRect.pivot = new Vector2(0.5f, 0f);
                loadRect.anchoredPosition = new Vector2(0, 10);
                var view = card.gameObject.AddComponent<TrainCrateView>();
                Wire(view, ("background", bg), ("icon", icon), ("nameText", name), ("haveText", have), ("rewardText", reward), ("loadButton", load),
                    ("materialText", material));
                crates[i] = view;
            }

            var send = MakeButton(root, "SendButton", "Send train", new Vector2(300, 130), Blue, out var sendLabel, 32);
            var sendRect = (RectTransform)send.transform;
            sendRect.anchorMin = sendRect.anchorMax = sendRect.pivot = new Vector2(1f, 0.5f);
            sendRect.anchoredPosition = new Vector2(-30, -30);
            var call = MakeButton(root, "CallButton", "Call now", new Vector2(320, 130), new Color(0.95f, 0.65f, 0.15f), out var callLabel, 30);
            var callRect = (RectTransform)call.transform;
            callRect.anchorMin = callRect.anchorMax = callRect.pivot = new Vector2(0.5f, 0.5f);
            callRect.anchoredPosition = new Vector2(0, -40);

            var panel = container.gameObject.AddComponent<TrainPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("titleText", title), ("statusText", status), ("cratesRow", row.gameObject),
                ("sendButton", send), ("sendLabel", sendLabel), ("callButton", call), ("callLabel", callLabel));
            WireArray(panel, "crates", crates);
            root.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>
        /// Collections: a round chest button under the menu button (badge = sets ready to complete) and the window with
        /// one row per collection: name, where it's found, five item slots, reward, Complete.
        /// </summary>
        private static CollectionsPanel BuildCollectionsPanel(Transform canvas, RectTransform safe)
        {
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);
            var brown = new Color(0.40f, 0.24f, 0.10f);

            var open = MakeButton(safe, "CollectionsButton", "", new Vector2(104, 104), new Color(0.62f, 0.38f, 0.22f), 30);
            var openRect = (RectTransform)open.transform;
            openRect.anchorMin = openRect.anchorMax = openRect.pivot = new Vector2(1f, 1f);
            openRect.anchoredPosition = new Vector2(-24, -150);
            var openImg = open.GetComponent<Image>();
            openImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CirclePath);
            openImg.type = Image.Type.Simple;
            var chest = MakeRect("Icon", openRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70, 70));
            var chestImg = chest.gameObject.AddComponent<Image>();
            chestImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.ChestIconPath);
            chestImg.preserveAspect = true;
            chestImg.raycastTarget = false;
            var badge = MakeRect("Badge", openRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-8, -8), new Vector2(46, 46));
            var badgeImg = badge.gameObject.AddComponent<Image>();
            badgeImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CirclePath);
            badgeImg.color = new Color(0.90f, 0.17f, 0.14f);
            badgeImg.raycastTarget = false;
            var badgeText = Label(badge, "Text", "1", 28, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            if (outline != null) badgeText.fontSharedMaterial = outline;
            badge.gameObject.SetActive(false);

            var container = Stretch("CollectionsPanel", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);
            var window = MakeRect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1640, 930));
            AddImage(window, new Color(0.62f, 0.38f, 0.22f));
            var inner = Stretch("Inner", window, 14f);
            AddImage(inner, new Color(1f, 0.96f, 0.86f));
            Label(MakeRect("Title", inner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(40, -14), new Vector2(-300, 80)),
                "Text", "Collections", 58, TextAnchor.MiddleLeft, brown, FontStyle.Bold);
            Label(MakeRect("Subtitle", inner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(420, -14), new Vector2(-600, 80)),
                "Text", "Rare finds turn up now and then. Find all five to complete a set.", 30, TextAnchor.MiddleLeft, new Color(0.45f, 0.42f, 0.38f));
            var close = MakeButton(window, "CloseButton", "", new Vector2(110, 110), Red, 44);
            var closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(0.5f, 0.5f);
            closeRect.anchoredPosition = new Vector2(-34, -34);
            var closeSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/_Game/Art/UI/Build/UI_CloseButton.png");
            if (closeSprite != null)
            {
                var closeImg = close.GetComponent<Image>();
                closeImg.sprite = closeSprite;
                closeImg.type = Image.Type.Simple;
                closeImg.preserveAspect = true;
                closeImg.color = Color.white;
            }
            else
            {
                close.GetComponentInChildren<TMP_Text>().text = "X";
            }

            var rows = new CollectionRowView[3];
            for (int i = 0; i < rows.Length; i++)
            {
                var row = MakeRect($"Collection{i + 1}", inner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -108 - i * 266), new Vector2(-60, 252));
                var bg = AddImage(row, Color.white, raycast: false);
                var name = Label(MakeRect("Name", row, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(22, -6), new Vector2(-300, 50)),
                    "Text", "Meadow Treasures", 36, TextAnchor.MiddleLeft, brown, FontStyle.Bold);
                var source = Label(MakeRect("Source", row, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(22, -54), new Vector2(-300, 36)),
                    "Text", "", 25, TextAnchor.MiddleLeft, new Color(0.45f, 0.42f, 0.38f));
                var icons = new Image[5];
                var counts = new TMP_Text[5];
                var names = new TMP_Text[5];
                for (int s = 0; s < 5; s++)
                {
                    var slot = MakeRect($"Slot{s + 1}", row, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(22 + s * 228, 12), new Vector2(214, 148));
                    AddImage(slot, new Color(0.95f, 0.91f, 0.82f), raycast: false);
                    var iconRect = MakeRect("Icon", slot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -6), new Vector2(96, 96));
                    icons[s] = iconRect.gameObject.AddComponent<Image>();
                    icons[s].preserveAspect = true;
                    icons[s].raycastTarget = false;
                    counts[s] = Label(MakeRect("Count", slot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8, -6), new Vector2(60, 34)),
                        "Text", "", 26, TextAnchor.MiddleRight, brown, FontStyle.Bold);
                    names[s] = Label(MakeRect("Name", slot, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 6), new Vector2(-10, 36)),
                        "Text", "?", 22, TextAnchor.MiddleCenter, brown, FontStyle.Bold);
                    names[s].enableAutoSizing = true;
                    names[s].fontSizeMin = 16;
                    names[s].fontSizeMax = 22;
                    names[s].textWrappingMode = TMPro.TextWrappingModes.NoWrap;
                }

                var reward = Label(MakeRect("Reward", row, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22, -20), new Vector2(330, 70)),
                    "Text", "Reward: 150 coins + 3 gems", 26, TextAnchor.MiddleCenter, new Color(0.2f, 0.45f, 0.75f), FontStyle.Bold);
                var complete = MakeButton(row, "CompleteButton", "Complete", new Vector2(300, 100), Green, 36);
                var completeRect = (RectTransform)complete.transform;
                completeRect.anchorMin = completeRect.anchorMax = completeRect.pivot = new Vector2(1f, 0f);
                completeRect.anchoredPosition = new Vector2(-36, 24);

                var view = row.gameObject.AddComponent<CollectionRowView>();
                Wire(view, ("background", bg), ("nameText", name), ("sourceText", source), ("rewardText", reward), ("completeButton", complete));
                WireArray(view, "slotIcons", icons);
                WireArray(view, "slotCounts", counts);
                WireArray(view, "slotNames", names);
                rows[i] = view;
            }

            var panel = container.gameObject.AddComponent<CollectionsPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("openButton", open), ("closeButton", close), ("badge", badge.gameObject), ("badgeText", badgeText));
            WireArray(panel, "rows", rows);
            root.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>
        /// Landscape tool bar (v0.36.0): title, hint, Flip corner (roads), up to five style slots, Eraser, Undo, the red
        /// button (remove the pending road / cancel) and the green button (build the road / done).
        /// </summary>
        private static LandscapePanel BuildLandscapePanel(RectTransform safe, params GameObject[] hide)
        {
            const int slotCount = 5;
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);
            var brown = new Color(0.40f, 0.24f, 0.10f);
            var container = Stretch("LandscapePanel", safe);
            var root = MakeRect("Root", container, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 24), new Vector2(1640, 250));
            AddImage(root, new Color(0.30f, 0.17f, 0.07f));
            var inner = Stretch("Inner", root, 8f);
            AddImage(inner, new Color(1f, 0.96f, 0.86f));
            var title = Label(MakeRect("Title", inner, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24, -8), new Vector2(420, 54)),
                "Text", "Roads & paths", 40, TextAnchor.MiddleLeft, brown, FontStyle.Bold);
            var hint = Label(MakeRect("Hint", inner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(460, -8), new Vector2(-720, 54)),
                "Text", "", 26, TextAnchor.MiddleLeft, new Color(0.45f, 0.42f, 0.38f));
            hint.enableAutoSizing = true;
            hint.fontSizeMin = 18;
            hint.fontSizeMax = 26;

            var flip = MakeButton(inner, "FlipButton", "Flip corner", new Vector2(220, 56), Blue, 28);
            var flipRect = (RectTransform)flip.transform;
            flipRect.anchorMin = flipRect.anchorMax = flipRect.pivot = new Vector2(1f, 1f);
            flipRect.anchoredPosition = new Vector2(-18, -8);

            var sprites = PlaceholderArtGenerator.LoadLandscapeSprites();
            Image Slot(string name, float x, string label, out Button button, out Image picture, out TMP_Text text)
            {
                var slot = MakeRect(name, inner, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(x, 14), new Vector2(156, 164));
                var frame = AddImage(slot, Color.white);
                button = slot.gameObject.AddComponent<Button>();
                button.targetGraphic = frame;
                var pic = MakeRect("Tile", slot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -14), new Vector2(132, 66));
                picture = pic.gameObject.AddComponent<Image>();
                picture.preserveAspect = true;
                picture.raycastTarget = false;
                text = Label(MakeRect("Name", slot, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 10), new Vector2(-10, 60)),
                    "Text", label, 26, TextAnchor.MiddleCenter, brown, FontStyle.Bold);
                text.enableAutoSizing = true;
                text.fontSizeMin = 18;
                text.fontSizeMax = 26;
                return frame;
            }

            var slots = new Button[slotCount];
            var frames = new Image[slotCount];
            var pictures = new Image[slotCount];
            var names = new TMP_Text[slotCount];
            for (int i = 0; i < slotCount; i++)
                frames[i] = Slot($"Slot{i + 1}", 24 + i * 168, "Style", out slots[i], out pictures[i], out names[i]);
            var eraserFrame = Slot("EraserSlot", 24 + slotCount * 168 + 10, "Eraser", out var eraser, out var eraserPic, out _);
            eraserPic.sprite = sprites[(int)TownBuilder.Domain.Terrain.Grass] as Sprite;
            var cross = Label(MakeRect("Cross", eraserPic.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(80, 66)),
                "Text", "X", 54, TextAnchor.MiddleCenter, new Color(0.86f, 0.33f, 0.29f), FontStyle.Bold);
            if (outline != null) cross.fontSharedMaterial = outline;

            var undo = MakeButton(inner, "UndoButton", "Undo", new Vector2(150, 150), Slate, 36);
            var undoRect = (RectTransform)undo.transform;
            undoRect.anchorMin = undoRect.anchorMax = undoRect.pivot = new Vector2(0f, 0f);
            undoRect.anchoredPosition = new Vector2(24 + (slotCount + 1) * 168 + 24, 18);

            var cancel = MakeButton(inner, "CancelButton", "X", new Vector2(150, 150), Red, out var cancelLabel, 60);
            var cancelRect = (RectTransform)cancel.transform;
            cancelRect.anchorMin = cancelRect.anchorMax = cancelRect.pivot = new Vector2(1f, 0f);
            cancelRect.anchoredPosition = new Vector2(-196, 18);
            var done = MakeButton(inner, "DoneButton", "Done", new Vector2(170, 150), Green, out var doneLabel, 40);
            var doneRect = (RectTransform)done.transform;
            doneRect.anchorMin = doneRect.anchorMax = doneRect.pivot = new Vector2(1f, 0f);
            doneRect.anchoredPosition = new Vector2(-18, 18);
            if (outline != null)
            {
                cancelLabel.fontSharedMaterial = outline;
                doneLabel.fontSharedMaterial = outline;
                undo.GetComponentInChildren<TMP_Text>().fontSharedMaterial = outline;
                flip.GetComponentInChildren<TMP_Text>().fontSharedMaterial = outline;
            }

            var panel = container.gameObject.AddComponent<LandscapePanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("titleText", title), ("hintText", hint), ("eraserButton", eraser), ("eraserFrame", eraserFrame),
                ("undoButton", undo), ("flipButton", flip), ("cancelButton", cancel), ("cancelLabel", cancelLabel), ("doneButton", done), ("doneLabel", doneLabel));
            WireArray(panel, "slots", slots);
            WireArray(panel, "slotFrames", frames);
            WireArray(panel, "slotPictures", pictures);
            WireArray(panel, "slotNames", names);
            WireArray(panel, "terrainSprites", sprites);
            WireArray(panel, "hideWhilePainting", hide);
            root.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>Home panel: name, happiness bar + %, what it earns, a decoration hint, Collect.</summary>
        private static HomePanel BuildHomePanel(RectTransform safe)
        {
            var container = Stretch("HomePanel", safe);
            var root = MakeRect("Root", container, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 196), new Vector2(1240, 270));
            AddImage(root, PanelColor);
            var title = Label(MakeRect("Title", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24, -10), new Vector2(500, 54)),
                "Text", "Cottage", 38, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
            var happy = Label(MakeRect("Happiness", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24, -72), new Vector2(300, 48)),
                "Text", "Happiness 0%", 32, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
            var barBg = MakeRect("Bar", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(330, -82), new Vector2(560, 30));
            AddImage(barBg, new Color(0.82f, 0.78f, 0.7f), raycast: false);
            var fill = AddImage(Stretch("Fill", barBg, 3f), Green, raycast: false);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            var info = Label(MakeRect("Info", root, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(24, 18), new Vector2(-340, 120)),
                "Text", "", 27, TextAnchor.UpperLeft, new Color(0.40f, 0.36f, 0.32f));
            var collect = MakeButton(root, "CollectButton", "Collect", new Vector2(260, 150), new Color(0.95f, 0.72f, 0.15f), out var collectLabel, 32);
            var collectRect = (RectTransform)collect.transform;
            collectRect.anchorMin = collectRect.anchorMax = collectRect.pivot = new Vector2(1f, 0.5f);
            collectRect.anchoredPosition = new Vector2(-24, -10);

            var panel = container.gameObject.AddComponent<HomePanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("titleText", title), ("happinessText", happy), ("happinessFill", fill), ("infoText", info),
                ("collectButton", collect), ("collectLabel", collectLabel));
            root.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>Truck Depot panel: status line, three load cards (two item lines each), Send / Call back buttons.</summary>
        private static TruckPanel BuildTruckPanel(RectTransform safe)
        {
            var container = Stretch("TruckPanel", safe);
            var root = MakeRect("Root", container, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 196), new Vector2(1640, 360));
            AddImage(root, PanelColor);

            Label(MakeRect("Title", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24, -10), new Vector2(400, 54)),
                "Text", "Truck Depot", 38, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
            var status = Label(MakeRect("Status", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(150, -10), new Vector2(-700, 54)),
                "Text", "", 28, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);

            var row = MakeRect("Loads", root, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            row.offsetMin = new Vector2(24, 16);
            row.offsetMax = new Vector2(24 + 3 * 400 + 2 * 14, -72);
            HRow(row, 14, TextAnchor.MiddleLeft);

            var loads = new TruckLoadView[3];
            for (int i = 0; i < loads.Length; i++)
            {
                var card = MakeRect($"Load{i + 1}", row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 260));
                Prefer(card, 400, 260);
                var bg = AddImage(card, Color.white, raycast: false);
                var icons = new Image[2];
                var texts = new TMP_Text[2];
                for (int l = 0; l < 2; l++)
                {
                    var iconRect = MakeRect($"Icon{l + 1}", card, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14, -12 - l * 66), new Vector2(60, 60));
                    icons[l] = iconRect.gameObject.AddComponent<Image>();
                    icons[l].preserveAspect = true;
                    icons[l].raycastTarget = false;
                    texts[l] = Label(MakeRect($"Line{l + 1}", card, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(84, -12 - l * 66), new Vector2(-96, 60)),
                        "Text", "", 26, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
                }

                var reward = Label(MakeRect("Reward", card, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(14, 10), new Vector2(-200, 100)),
                    "Text", "", 22, TextAnchor.MiddleLeft, new Color(0.45f, 0.42f, 0.38f));
                var loadButton = MakeButton(card, "LoadButton", "Load", new Vector2(160, 70), Green, 30);
                var loadRect = (RectTransform)loadButton.transform;
                loadRect.anchorMin = loadRect.anchorMax = loadRect.pivot = new Vector2(1f, 0f);
                loadRect.anchoredPosition = new Vector2(-14, 14);
                var loaded = Label(MakeRect("Loaded", card, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-14, 14), new Vector2(160, 70)),
                    "Text", "Loaded", 30, TextAnchor.MiddleCenter, new Color(0.25f, 0.55f, 0.2f), FontStyle.Bold);

                var view = card.gameObject.AddComponent<TruckLoadView>();
                Wire(view, ("background", bg), ("rewardText", reward), ("loadButton", loadButton), ("loadedText", loaded));
                WireArray(view, "lineIcons", icons);
                WireArray(view, "lineTexts", texts);
                loads[i] = view;
            }

            var send = MakeButton(root, "SendButton", "Send truck", new Vector2(320, 130), Blue, out var sendLabel, 32);
            var sendRect = (RectTransform)send.transform;
            sendRect.anchorMin = sendRect.anchorMax = sendRect.pivot = new Vector2(1f, 0.5f);
            sendRect.anchoredPosition = new Vector2(-30, -30);
            var call = MakeButton(root, "CallButton", "Call back", new Vector2(300, 130), new Color(0.95f, 0.65f, 0.15f), out var callLabel, 30);
            var callRect = (RectTransform)call.transform;
            callRect.anchorMin = callRect.anchorMax = callRect.pivot = new Vector2(0.5f, 0.5f);
            callRect.anchoredPosition = new Vector2(-170, -40);
            var gems = MakeButton(root, "GemsButton", "Call back\n1 gem", new Vector2(300, 130), new Color(0.3f, 0.6f, 0.85f), out var gemsLabel, 30);
            var gemsRect = (RectTransform)gems.transform;
            gemsRect.anchorMin = gemsRect.anchorMax = gemsRect.pivot = new Vector2(0.5f, 0.5f);
            gemsRect.anchoredPosition = new Vector2(170, -40);

            var panel = container.gameObject.AddComponent<TruckPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("statusText", status), ("loadsRow", row.gameObject),
                ("sendButton", send), ("sendLabel", sendLabel), ("callButton", call), ("callLabel", callLabel),
                ("gemsButton", gems), ("gemsLabel", gemsLabel));
            WireArray(panel, "loads", loads);
            root.gameObject.SetActive(false);
            return panel;
        }

        private static TasksPanel BuildTasksPanel(RectTransform safe)
        {
            const float width = 470f, rowHeight = 96f;
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);

            // v0.35.2: closed by default; a round Tasks button (left, mirrors the Collections chest on the right) opens it.
            var container = MakeRect("TasksPanel", safe, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24, -150),
                new Vector2(104 + 14 + width, 52 + 3 * (rowHeight + 8) + 12));
            var open = MakeButton(container, "TasksButton", "", new Vector2(104, 104), new Color(0.30f, 0.62f, 0.35f), 30);
            var openRect = (RectTransform)open.transform;
            openRect.anchorMin = openRect.anchorMax = openRect.pivot = new Vector2(0f, 1f);
            openRect.anchoredPosition = Vector2.zero;
            var openImg = open.GetComponent<Image>();
            openImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CirclePath);
            openImg.type = Image.Type.Simple;
            var icon = MakeRect("Icon", openRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 2), new Vector2(68, 68));
            var iconImg = icon.gameObject.AddComponent<Image>();
            iconImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.TasksIconPath);
            iconImg.preserveAspect = true;
            iconImg.raycastTarget = false;
            var badge = MakeRect("Badge", openRect, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-8, -8), new Vector2(46, 46));
            var badgeImg = badge.gameObject.AddComponent<Image>();
            badgeImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CirclePath);
            badgeImg.color = new Color(0.90f, 0.17f, 0.14f);
            badgeImg.raycastTarget = false;
            var badgeText = Label(badge, "Text", "1", 28, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            if (outline != null) badgeText.fontSharedMaterial = outline;
            badge.gameObject.SetActive(false);

            var root = MakeRect("Root", container, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(118, 0), new Vector2(width, 0));
            AddImage(root, new Color(PanelColor.r, PanelColor.g, PanelColor.b, 0.94f), raycast: false);

            var titleRect = MakeRect("Title", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -6), new Vector2(-28, 44));
            Label(titleRect, "Text", "Tasks", 30, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);

            var rows = new TaskRowView[3];
            for (int i = 0; i < rows.Length; i++)
            {
                var row = MakeRect($"Task{i + 1}", root, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
                    new Vector2(0, -52 - i * (rowHeight + 8)), new Vector2(-24, rowHeight));
                AddImage(row, Color.white, raycast: false);

                var title = Label(MakeRect("Title", row, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(14, -6), new Vector2(-150, 40)),
                    "Text", "Task", 27, TextAnchor.MiddleLeft, Ink, FontStyle.Bold);
                var progress = Label(MakeRect("Progress", row, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14, -6), new Vector2(120, 40)),
                    "Text", "0/1", 26, TextAnchor.MiddleRight, Ink, FontStyle.Bold);

                var barBg = MakeRect("Bar", row, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14, 38), new Vector2(290, 12));
                AddImage(barBg, new Color(0.82f, 0.78f, 0.7f), raycast: false);
                var fill = AddImage(Stretch("Fill", barBg, 2f), Green, raycast: false);
                fill.type = Image.Type.Filled;
                fill.fillMethod = Image.FillMethod.Horizontal;

                var reward = Label(MakeRect("Reward", row, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(14, 6), new Vector2(300, 30)),
                    "Text", "", 21, TextAnchor.MiddleLeft, new Color(0.45f, 0.42f, 0.38f));

                var claim = MakeButton(row, "ClaimButton", "Claim", new Vector2(124, 66), Green, 30);
                var claimRect = (RectTransform)claim.transform;
                claimRect.anchorMin = claimRect.anchorMax = claimRect.pivot = new Vector2(1f, 0.5f);
                claimRect.anchoredPosition = new Vector2(-12, -6);

                var view = row.gameObject.AddComponent<TaskRowView>();
                Wire(view, ("titleText", title), ("progressText", progress), ("rewardText", reward), ("progressFill", fill), ("claimButton", claim));
                rows[i] = view;
            }

            var panel = container.gameObject.AddComponent<TasksPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("openButton", open), ("badge", badge.gameObject), ("badgeText", badgeText));
            WireArray(panel, "rows", rows);
            root.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>
        /// Turns <paramref name="viewport"/> into a sideways-scrolling list (clipped, drag/fling with elastic edges) and
        /// returns the content row that cards are added to. The content grows with the number of cards.
        /// </summary>
        private static RectTransform HorizontalScrollList(RectTransform viewport, string contentName, float spacing)
        {
            viewport.gameObject.AddComponent<RectMask2D>();
            AddImage(viewport, new Color(1f, 1f, 1f, 0f), rounded: false); // invisible, but catches drags between cards

            var content = MakeRect(contentName, viewport, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
            HRow(content, spacing, TextAnchor.MiddleLeft);
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = viewport;
            scroll.horizontal = true;
            scroll.vertical = false;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.inertia = true;
            scroll.decelerationRate = 0.12f;
            scroll.scrollSensitivity = 30f;
            return content;
        }

        /// <summary>Full-screen layer behind the rest of the HUD for "+2 Wheat" labels (first child = drawn first).</summary>
        private static FloatingTextLayer BuildFloatingTextLayer(Canvas canvas, Camera cam)
        {
            var rect = Stretch("FloatingTextLayer", canvas.transform);
            var layer = rect.gameObject.AddComponent<FloatingTextLayer>();
            Wire(layer, ("worldCamera", cam), ("font", UIFontAsset),
                ("fontMaterial", AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath)));
            return layer;
        }

        private static ToastView BuildToast(RectTransform safe)
        {
            var rect = MakeRect("Toast", safe, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 560), new Vector2(1000, 84));
            AddImage(rect, new Color(0.1f, 0.12f, 0.16f, 0.85f), raycast: false);
            var text = Label(rect, "Text", "", 38, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            var group = rect.gameObject.AddComponent<CanvasGroup>();
            group.alpha = 0f; // invisible until the first message
            group.blocksRaycasts = false;
            var toast = rect.gameObject.AddComponent<ToastView>();
            Wire(toast, ("messageText", text));
            return toast;
        }

        /// <summary>
        /// Top-bar pill: a dark rounded bar with a big icon overlapping its left end and the number right-aligned
        /// (white with an outline). The layout reserves room for the icon sticking out on the left.
        /// </summary>
        private static TMP_Text Pill(RectTransform parent, string name, float width, string iconPath)
        {
            var slot = MakeRect(name + "Slot", parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(width + 40, 110));
            Prefer(slot, width + 40, 110);
            var rt = MakeRect(name, slot, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(width, 70));
            AddImage(rt, PillColor);
            var text = Label(rt, "Text", "-", 46, TextAnchor.MiddleRight, Color.white, FontStyle.Bold);
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);
            if (outline != null) text.fontSharedMaterial = outline;
            var textRect = (RectTransform)text.transform;
            textRect.offsetMin = new Vector2(70, 0);
            textRect.offsetMax = new Vector2(-22, 0);

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(iconPath);
            if (sprite != null)
            {
                var iconRect = MakeRect("Icon", rt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(6, 0), new Vector2(108, 108));
                var icon = iconRect.gameObject.AddComponent<Image>();
                icon.sprite = sprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
            }

            return text;
        }

        /// <summary>Level star with the level number in it, overlapping a blue XP bar (with "x/y XP" on it).</summary>
        private static TMP_Text LevelBadge(RectTransform topBar, out Image xpFill, out TMP_Text xpText, out RectTransform pill)
        {
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);
            pill = MakeRect("LevelPill", topBar, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(64, 0), new Vector2(330, 62));
            AddImage(pill, PillColor);
            var fillArea = Stretch("Bar", pill, 7f);
            AddImage(fillArea, new Color(0.10f, 0.22f, 0.38f, 0.9f), raycast: false);
            xpFill = AddImage(Stretch("Fill", fillArea, 0f), new Color(0.20f, 0.66f, 1f), raycast: false);
            xpFill.type = Image.Type.Filled;
            xpFill.fillMethod = Image.FillMethod.Horizontal;
            xpFill.fillAmount = 0.4f;
            var shine = MakeRect("Shine", xpFill.rectTransform, new Vector2(0f, 0.55f), new Vector2(1f, 0.9f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            AddImage(shine, new Color(1f, 1f, 1f, 0.25f), rounded: false, raycast: false);
            xpText = Label(MakeRect("XpText", pill, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(30, 0), new Vector2(-70, 0)),
                "Text", "0/15 XP", 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            if (outline != null) xpText.fontSharedMaterial = outline;

            var star = MakeRect("Star", pill, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-6, 2), new Vector2(124, 124));
            var starImg = star.gameObject.AddComponent<Image>();
            starImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.UiArtFolder + "/PH_Icon_Level.png");
            starImg.preserveAspect = true;
            starImg.raycastTarget = false;
            var level = Label(MakeRect("Level", star, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(0, -6), Vector2.zero),
                "Text", "1", 50, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            if (outline != null) level.fontSharedMaterial = outline;
            return level;
        }

        private static BuildingShopPanel BuildShop(Transform canvas)
        {
            var container = Stretch("BuildingShopPanel", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);

            // --- Screen 2: one category's buildings, in the same full window (sign = category name).
            var brown = new Color(0.40f, 0.24f, 0.10f);
            var window = BuildShopFrame(root, "Window", "HOUSES", out var listInner, out var close, out var listTitle);
            var back = MakeButton(window, "BackButton", "<", new Vector2(120, 120), new Color(0.18f, 0.52f, 0.95f), 64);
            var backRect = (RectTransform)back.transform;
            backRect.anchorMin = backRect.anchorMax = new Vector2(0f, 1f);
            backRect.pivot = new Vector2(0.5f, 0.5f);
            backRect.anchoredPosition = new Vector2(40, -18);
            var backImg = back.GetComponent<Image>();
            backImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CirclePath);
            backImg.type = Image.Type.Simple;
            var backOutline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);
            if (backOutline != null) back.GetComponentInChildren<TMP_Text>().fontSharedMaterial = backOutline;

            var viewport = MakeRect("Viewport", listInner, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            viewport.offsetMin = new Vector2(24, 20);
            viewport.offsetMax = new Vector2(-24, -86);
            var items = HorizontalScrollList(viewport, "Items", 22);
            items.GetComponent<HorizontalLayoutGroup>().padding = new RectOffset(6, 6, 0, 0);

            // Building card template (cloned per building by BuildingShopPanel).
            var template = MakeRect("ItemTemplate", items, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 700));
            Prefer(template, 400, 700);
            var bg = AddImage(template, new Color(1f, 0.985f, 0.94f), raycast: false);
            var cardShadow = template.gameObject.AddComponent<Shadow>();
            cardShadow.effectColor = new Color(0.45f, 0.30f, 0.15f, 0.35f);
            cardShadow.effectDistance = new Vector2(0f, -7f);

            var nameText = Label(MakeRect("Name", template, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -14), new Vector2(-30, 96)),
                "Text", "Name", 40, TextAnchor.MiddleCenter, brown, FontStyle.Bold);
            nameText.enableAutoSizing = true;
            nameText.fontSizeMin = 26;
            nameText.fontSizeMax = 40;
            var countText = Label(MakeRect("Count", template, new Vector2(0f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(24, -116), new Vector2(-24, 48)),
                "Text", "0/1", 32, TextAnchor.MiddleLeft, brown, FontStyle.Bold);
            var bonusText = Label(MakeRect("Bonus", template, new Vector2(0.4f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24, -116), new Vector2(0, 48)),
                "Text", "", 30, TextAnchor.MiddleRight, new Color(0.2f, 0.5f, 0.2f), FontStyle.Bold);
            bonusText.enableAutoSizing = true;
            bonusText.fontSizeMin = 20;
            bonusText.fontSizeMax = 30;
            bonusText.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            var line = MakeRect("Line", template, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -170), new Vector2(-40, 3));
            AddImage(line, new Color(0.85f, 0.78f, 0.64f), rounded: false, raycast: false);

            var iconRect = MakeRect("Icon", template, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -186), new Vector2(340, 330));
            var icon = iconRect.gameObject.AddComponent<Image>();
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            var buy = MakeButton(template, "BuyButton", "", new Vector2(320, 110), Green, 44);
            var buyRect = (RectTransform)buy.transform;
            buyRect.anchorMin = buyRect.anchorMax = buyRect.pivot = new Vector2(0.5f, 0f);
            buyRect.anchoredPosition = new Vector2(0, 30);
            var coinRect = MakeRect("Coin", buyRect, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(64, 0), new Vector2(76, 76));
            var coin = coinRect.gameObject.AddComponent<Image>();
            coin.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CoinIconPath);
            coin.preserveAspect = true;
            coin.raycastTarget = false;
            var priceText = buy.GetComponentInChildren<TMP_Text>();
            var priceRect = (RectTransform)priceText.transform;
            priceRect.offsetMin = new Vector2(100, 0);
            priceRect.offsetMax = new Vector2(-16, 0);
            priceText.text = "450";
            priceText.alignment = TMPro.TextAlignmentOptions.Center;
            if (backOutline != null) priceText.fontSharedMaterial = backOutline;
            var statusText = Label(MakeRect("Status", template, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 30), new Vector2(-30, 110)),
                "Text", "Built", 38, TextAnchor.MiddleCenter, brown, FontStyle.Bold);

            var itemView = template.gameObject.AddComponent<ShopItemView>();
            Wire(itemView, ("button", buy), ("icon", icon), ("nameText", nameText), ("priceText", priceText), ("countText", countText),
                ("bonusText", bonusText), ("statusText", statusText), ("background", bg));
            template.gameObject.SetActive(false);

            var cards = BuildShopCardsScreen(root, out var cardsParent, out var cardTemplate, out var cardsClose);

            var panel = container.gameObject.AddComponent<BuildingShopPanel>();
            Wire(panel, ("panelRoot", root.gameObject), ("itemsParent", items), ("itemTemplate", itemView), ("closeButton", close),
                ("listTitle", listTitle), ("listScreen", window.gameObject), ("backButton", back),
                ("cardsScreen", cards), ("cardsParent", cardsParent), ("cardTemplate", cardTemplate), ("cardsCloseButton", cardsClose),
                ("scroll", viewport.GetComponent<ScrollRect>()));
            WireArray(panel, "cardRibbons", RibbonArtNames.Select(n => (Object)AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/_Game/Art/UI/Build/UI_Ribbon_{n}.png")).ToArray());
            WireArray(panel, "cardPictures", CardArtNames.Select(n => (Object)AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/_Game/Art/UI/Build/UI_Card_{n}.png")).ToArray());
            root.gameObject.SetActive(false);
            return panel;
        }

        /// <summary>
        /// Build screen 1 (v0.27.4, owner's design): a blue-framed cream window with a striped awning, the wooden BUILD
        /// sign, a round close button, and one card per category (ribbon, picture, "N buildings", badge), leaves in the
        /// bottom corners. Art: Art/UI/Build (AI images, see ArtPrompts.md) + awning/badge drawn in code.
        /// </summary>
        /// <summary>
        /// The Build windows' shared frame (our own look): wooden frame, green-and-white awning, wooden title sign, leaves
        /// in the bottom corners, round close button. Returns the frame; <paramref name="inner"/> is the cream panel.
        /// </summary>
        private static RectTransform BuildShopFrame(RectTransform root, string windowName, string title, out RectTransform inner, out Button close,
            out TMP_Text signText, Vector2? size = null)
        {
            Sprite Ui(string file) => AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/_Game/Art/UI/Build/{file}.png");
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);

            // Wooden frame: dark outline, plank texture, a darker inner edge, then the cream panel.
            var frame = MakeRect(windowName, root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, -40),
                size ?? new Vector2(1820, 930));
            AddImage(frame, new Color(0.30f, 0.17f, 0.07f));
            var wood = Stretch("Wood", frame, 5f);
            var woodImg = wood.gameObject.AddComponent<Image>();
            woodImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.WoodPath);
            woodImg.type = Image.Type.Tiled;
            woodImg.raycastTarget = false;
            if (woodImg.sprite == null) woodImg.color = new Color(0.72f, 0.46f, 0.22f);
            var rim = Stretch("InnerEdge", frame, 26f);
            AddImage(rim, new Color(0.36f, 0.21f, 0.09f), raycast: false);
            inner = Stretch("Inner", frame, 31f);
            AddImage(inner, new Color(1f, 0.96f, 0.86f));

            var awning = MakeRect("Awning", frame, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -26), new Vector2(-62, 72));
            var awningImg = awning.gameObject.AddComponent<Image>();
            awningImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.AwningPath);
            awningImg.type = Image.Type.Tiled;
            awningImg.raycastTarget = false;

            // Leaves in the bottom corners (the right one mirrored).
            var leaves = Ui("UI_CornerLeaves");
            foreach (var (name, anchor, pos, flip) in new[] { ("LeavesLeft", new Vector2(0f, 0f), new Vector2(36, 34), 1f), ("LeavesRight", new Vector2(1f, 0f), new Vector2(-36, 34), -1f) })
            {
                var r = MakeRect(name, frame, anchor, anchor, new Vector2(0.5f, 0.5f), pos, new Vector2(160, 139));
                var img = r.gameObject.AddComponent<Image>();
                img.sprite = leaves;
                img.preserveAspect = true;
                img.raycastTarget = false;
                img.enabled = leaves != null;
                r.localScale = new Vector3(flip, 1f, 1f);
            }

            // Wooden sign with the title, poking out above the window.
            var sign = MakeRect("Sign", frame, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -4), new Vector2(680, 164));
            var signImg = sign.gameObject.AddComponent<Image>();
            signImg.sprite = Ui("UI_BuildSign");
            signImg.preserveAspect = true;
            signImg.raycastTarget = false;
            if (signImg.sprite == null) signImg.color = new Color(0.85f, 0.5f, 0.2f);
            signText = Label(MakeRect("Title", sign, new Vector2(0.2f, 0f), new Vector2(0.8f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, 4), Vector2.zero),
                "Text", title, 84, TextAnchor.MiddleCenter, new Color(1f, 0.95f, 0.85f), FontStyle.Bold);
            if (outline != null) signText.fontSharedMaterial = outline;
            signText.textWrappingMode = TMPro.TextWrappingModes.NoWrap; // long names ("DECORATIONS") shrink instead of wrapping
            signText.enableAutoSizing = true;
            signText.fontSizeMin = 40;
            signText.fontSizeMax = 84;


            close = MakeButton(frame, "CloseButton", "", new Vector2(130, 130), Red, 44);
            var closeRect = (RectTransform)close.transform;
            closeRect.anchorMin = closeRect.anchorMax = new Vector2(1f, 1f);
            closeRect.pivot = new Vector2(0.5f, 0.5f);
            closeRect.anchoredPosition = new Vector2(-40, -18);
            var closeSprite = Ui("UI_CloseButton");
            if (closeSprite != null)
            {
                var closeImg = close.GetComponent<Image>();
                closeImg.sprite = closeSprite;
                closeImg.type = Image.Type.Simple;
                closeImg.preserveAspect = true;
                closeImg.color = Color.white;
            }
            else
            {
                close.GetComponentInChildren<TMP_Text>().text = "X";
            }

            return frame;
        }

        private static GameObject BuildShopCardsScreen(RectTransform root, out Transform cardsParent, out ShopCategoryCardView cardTemplate,
            out Button close)
        {
            Sprite Ui(string file) => AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/_Game/Art/UI/Build/{file}.png");
            var outline = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.UIFontOutlineMaterialPath);
            var brown = new Color(0.40f, 0.24f, 0.10f);

            var frame = BuildShopFrame(root, "CardsWindow", "BUILD", out var inner, out close, out _);

            Label(MakeRect("Subtitle", inner, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -96), new Vector2(-200, 56)),
                "Text", "What would you like to build?", 42, TextAnchor.MiddleCenter, brown, FontStyle.Bold);

            var row = MakeRect("Cards", inner, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 56), new Vector2(1740, 590));
            HRow(row, 20, TextAnchor.MiddleCenter);
            cardsParent = row;

            // Card template (cloned per category by BuildingShopPanel).
            var card = MakeRect("CardTemplate", row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(332, 570));
            Prefer(card, 332, 570);
            var cardBg = AddImage(card, new Color(1f, 0.985f, 0.94f));
            var shadow = card.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.45f, 0.30f, 0.15f, 0.35f);
            shadow.effectDistance = new Vector2(0f, -7f);
            var button = card.gameObject.AddComponent<Button>();
            button.targetGraphic = cardBg;

            var pictureRect = MakeRect("Picture", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -62), new Vector2(306, 324));
            var picture = pictureRect.gameObject.AddComponent<Image>();
            picture.preserveAspect = true;
            picture.raycastTarget = false;

            var lockRect = Stretch("Lock", pictureRect, 6f);
            AddImage(lockRect, new Color(0.1f, 0.08f, 0.06f, 0.5f), raycast: false);
            var lockIconRect = MakeRect("Icon", lockRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(110, 110));
            var lockIcon = lockIconRect.gameObject.AddComponent<Image>();
            lockIcon.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.LockIconPath);
            lockIcon.preserveAspect = true;
            lockIcon.raycastTarget = false;
            lockRect.gameObject.SetActive(false);

            var ribbonRect = MakeRect("Ribbon", card, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, -8), new Vector2(372, 164));
            var ribbon = ribbonRect.gameObject.AddComponent<Image>();
            ribbon.sprite = Ui("UI_Ribbon_Blue");
            ribbon.preserveAspect = true;
            ribbon.raycastTarget = false;
            var title = Label(MakeRect("Title", ribbonRect, new Vector2(0.14f, 0.38f), new Vector2(0.86f, 0.9f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero),
                "Text", "HOUSES", 38, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            title.enableAutoSizing = true;
            title.fontSizeMin = 24;
            title.fontSizeMax = 44;
            title.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            if (outline != null) title.fontSharedMaterial = outline;

            var info = Label(MakeRect("Info", card, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 40), new Vector2(-20, 80)),
                "Text", "3 buildings", 46, TextAnchor.MiddleCenter, brown, FontStyle.Bold);

            var badge = MakeRect("Badge", card, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-36, -118), new Vector2(80, 80));
            var badgeImg = badge.gameObject.AddComponent<Image>();
            badgeImg.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PlaceholderArtGenerator.CirclePath);
            badgeImg.color = new Color(0.90f, 0.17f, 0.14f);
            badgeImg.raycastTarget = false;
            var badgeText = Label(badge, "Text", "1", 42, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
            if (outline != null) badgeText.fontSharedMaterial = outline;
            badge.gameObject.SetActive(false);

            cardTemplate = card.gameObject.AddComponent<ShopCategoryCardView>();
            Wire(cardTemplate, ("button", button), ("ribbon", ribbon), ("titleText", title), ("picture", picture), ("infoText", info),
                ("badge", badge.gameObject), ("badgeText", badgeText), ("lockOverlay", lockRect.gameObject));
            card.gameObject.SetActive(false);
            return frame.gameObject;
        }

        /// <summary>Category art for the Build cards, in BuildingShopPanel.TabOrder.</summary>
        private static readonly string[] CardArtNames = { "Houses", "Town", "Factories", "Farm", "Decorations" };
        private static readonly string[] RibbonArtNames = { "Blue", "Yellow", "Orange", "Green", "Pink" };

        private static ConfirmDialog CreateConfirmDialog(Transform canvas)
        {
            var container = Stretch("ConfirmDialog", canvas);
            var root = Stretch("Root", container);
            AddImage(root, Dim, rounded: false);

            var window = MakeRect("Window", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(860, 420));
            AddImage(window, PanelColor);
            var messageRect = MakeRect("Message", window, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -30), new Vector2(-80, 220));
            var message = Label(messageRect, "Text", "Are you sure?", 40, TextAnchor.MiddleCenter, Ink);

            var buttons = MakeRect("Buttons", window, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 30), new Vector2(-80, 120));
            HRow(buttons, 40, TextAnchor.MiddleCenter);
            var cancel = MakeButton(buttons, "CancelButton", "Cancel", new Vector2(280, 110), Slate);
            var confirm = MakeButton(buttons, "ConfirmButton", "OK", new Vector2(280, 110), Red, out var confirmLabel);

            var dialog = container.gameObject.AddComponent<ConfirmDialog>();
            Wire(dialog, ("dialogRoot", root.gameObject), ("messageText", message), ("confirmButton", confirm),
                ("confirmLabel", confirmLabel), ("cancelButton", cancel));
            root.gameObject.SetActive(false);
            return dialog;
        }

        // ================================================================== Shared

        private static Camera CreateCamera(string name, Transform parent, Color background, float orthographicSize)
        {
            var go = Go(name, parent);
            go.tag = "MainCamera";
            go.transform.localPosition = new Vector3(0f, 0f, -10f);
            var cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = orthographicSize;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = background;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 100f;
            go.AddComponent<AudioListener>();
            return cam;
        }

        private static Canvas CreateCanvas(Transform parent)
        {
            var go = new GameObject("Canvas", typeof(RectTransform));
            go.layer = LayerMask.NameToLayer("UI");
            go.transform.SetParent(parent, false);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            go.AddComponent<ButtonSounds>();
            return canvas;
        }

        private static void CreateEventSystem(Transform parent)
        {
            var go = Go("EventSystem", parent);
            go.AddComponent<EventSystem>();
            var module = go.AddComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }
    }
}
