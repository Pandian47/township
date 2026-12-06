using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// v0.45.24: the owner's rotating gear (a 2 × 2 sprite sheet, 512 px frames).
    /// The importer does four things:
    /// * slices the sheet into four frames with their pivot in the centre;
    /// * saves a looping <see cref="CharacterAnimation"/> clip, <c>Gear_Rotation</c>, played at 24 fps;
    /// * makes a reusable prefab with a <see cref="SpriteSheetAnimator"/>;
    /// * builds a separate test scene that is not in the build.
    /// It reuses the game's own sprite-sheet animation (no Animator), so the frame shown is worked out from elapsed time: no
    /// drift and no doubled frames. Every frame has the same size and centre pivot, so the gear never moves, scales or jitters.
    /// Menu: Greenly > Art > Import Gear. Command line: -executeMethod TownBuilder.EditorTools.GearArt.ImportFromCommandLine.
    /// </summary>
    public static class GearArt
    {
        public const string SourceName = "gear_spritesheet_2x2.png";
        public const string Folder = "Assets/_Game/Art/Effects/Gear";
        public const string SheetPath = Folder + "/gear_spritesheet_2x2.png";
        public const string AnimationPath = Folder + "/Gear_Rotation.asset";
        public const string PrefabPath = "Assets/_Game/Prefabs/World/Gear.prefab";
        public const string TestScenePath = "Assets/_Game/Scenes/Tests/GearTest.unity";
        public const string ClipName = "rotation";
        public const int Columns = 2, Rows = 2, CellSize = 512, SheetSize = 1024, FrameCount = 4;
        public const float FramesPerSecond = 24f;
        /// <summary>512 px frames at 512 px per unit: one world unit across (a map cell is one unit wide), gear itself ≈ 0.63.</summary>
        public const float PixelsPerUnit = 512f;

        public static string FrameName(int index) => $"Gear_Rotation_{index:00}";

        /// <summary>Where frame <paramref name="index"/> sits in the sheet: top-left, top-right, bottom-left, bottom-right (Unity counts y from the bottom).</summary>
        public static RectInt FrameRect(int index)
        {
            int col = index % Columns, row = index / Columns;
            return new RectInt(col * CellSize, SheetSize - (row + 1) * CellSize, CellSize, CellSize);
        }

        [MenuItem("Greenly/Art/Import Gear", priority = 36)]
        public static void ImportMenu()
        {
            string report = ImportAll(null);
            EditorUtility.DisplayDialog("Gear", report, "OK");
        }

        public static void ImportFromCommandLine()
        {
            try
            {
                string[] args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-gearSource");
                string source = i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
                Debug.Log("[Gear] " + ImportAll(source));
                CaptureTestScene(Path.Combine(Directory.GetCurrentDirectory(), "Logs"));
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>The source sheet: the -gearSource path, Sources/, or the folder above the project.</summary>
        public static string FindSource(string given)
        {
            if (!string.IsNullOrEmpty(given) && File.Exists(given)) return given;
            string projectRoot = Directory.GetParent(Application.dataPath).FullName;
            foreach (var candidate in new[]
                     {
                         Path.Combine(projectRoot, "..", "Sources", SourceName),
                         Path.Combine(projectRoot, "..", SourceName),
                     })
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
            return null;
        }

        /// <summary>Copies (when a source is found) and imports the sheet, then makes the clip, prefab and test scene.</summary>
        public static string ImportAll(string sourcePath)
        {
            string source = FindSource(sourcePath);
            Directory.CreateDirectory(Folder);
            if (source != null) File.Copy(source, SheetPath, true);
            else if (!File.Exists(SheetPath)) throw new FileNotFoundException($"{SourceName} not found next to the project or in Sources.");
            AssetDatabase.ImportAsset(SheetPath, ImportAssetOptions.ForceUpdate);

            var sprites = Slice();
            SaveAnimation(sprites);
            SavePrefab();
            BuildTestScene();
            AssetDatabase.SaveAssets();
            return $"Gear imported from {(source ?? SheetPath)}: {sprites.Length} frames, {FramesPerSecond} fps. {MemoryReport()}";
        }

        private static Sprite[] Slice()
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(SheetPath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = PixelsPerUnit;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.isReadable = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.maxTextureSize = SheetSize;
            importer.textureCompression = TextureImporterCompression.Compressed;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect; // same quad for every frame: nothing to jitter
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
            // The project's phone format (AssetImportGuide): ASTC 6x6, kept at full size.
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.format = TextureImporterFormat.ASTC_6x6;
            android.maxTextureSize = SheetSize;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
            provider.InitSpriteEditorDataProvider();
            var existing = provider.GetSpriteRects().ToDictionary(r => r.name, r => r.spriteID);
            var rects = Enumerable.Range(0, FrameCount).Select(i =>
            {
                var r = FrameRect(i);
                return new SpriteRect
                {
                    name = FrameName(i),
                    rect = new Rect(r.x, r.y, r.width, r.height),
                    alignment = SpriteAlignment.Center,
                    pivot = new Vector2(0.5f, 0.5f),
                    border = Vector4.zero,
                    spriteID = existing.TryGetValue(FrameName(i), out var id) ? id : GUID.Generate(),
                };
            }).ToArray();
            provider.SetSpriteRects(rects);
            provider.GetDataProvider<ISpriteNameFileIdDataProvider>()?.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
            provider.Apply();
            importer.SaveAndReimport();

            var byName = AssetDatabase.LoadAllAssetsAtPath(SheetPath).OfType<Sprite>().ToDictionary(s => s.name);
            return Enumerable.Range(0, FrameCount).Select(i => byName[FrameName(i)]).ToArray();
        }

        private static void SaveAnimation(Sprite[] sprites)
        {
            var asset = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(AnimationPath);
            bool created = asset == null;
            if (created) asset = ScriptableObject.CreateInstance<CharacterAnimation>();
            asset.EditorSet("gear_rotation", sprites, new System.Collections.Generic.List<CharacterAnimation.Clip>
            {
                new CharacterAnimation.Clip { name = ClipName, firstFrame = 0, frameCount = FrameCount, loop = true },
            }, FramesPerSecond);
            if (created) AssetDatabase.CreateAsset(asset, AnimationPath);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
        }

        /// <summary>Puts a playing gear on <paramref name="go"/> (prefab and test scene).</summary>
        public static SpriteSheetAnimator AddGear(GameObject go, CharacterAnimation animation)
        {
            var sr = go.GetComponent<SpriteRenderer>();
            if (sr == null) sr = go.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = SortingLayers.Objects;
            sr.sprite = animation.Frames[0];
            var animator = go.GetComponent<SpriteSheetAnimator>();
            if (animator == null) animator = go.AddComponent<SpriteSheetAnimator>();
            // Loops from the first frame at once (no start delay), at its own size, never mirrored.
            animator.Configure(animation, new[] { ClipName }, FramesPerSecond, 1f, 1f, false, startDelay: 0f);
            return animator;
        }

        private static void SavePrefab()
        {
            var animation = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(AnimationPath);
            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            var go = new GameObject("Gear");
            try
            {
                AddGear(go, animation);
                PrefabUtility.SaveAsPrefabAsset(go, PrefabPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// A small scene of its own (not in the build list): gears over a checker board and over the town's grass, so you can see the transparency.
        /// It shows one big gear, a row at game size, and two gears overlapping.
        /// </summary>
        public static void BuildTestScene()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(TestScenePath));
            var checkerSprite = CheckerSprite();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Load assets after NewScene: opening a scene unloads assets held only by C# references.
            var animation = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(AnimationPath);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            checkerSprite = AssetDatabase.LoadAssetAtPath<Sprite>(CheckerPath);
            var grass = AssetDatabase.LoadAllAssetsAtPath("Assets/_Game/Art/Environment/Tiles/PH_Tile_Grass.png").OfType<Sprite>().FirstOrDefault();

            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 2.2f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.28f, 0.55f, 0.75f);
            camGo.transform.position = new Vector3(0f, 0f, -10f);

            var checker = new GameObject("Checker (transparency)").AddComponent<SpriteRenderer>();
            checker.sprite = checkerSprite;

            // The town's lighting: one global 2D light (URP 2D).
            var light = new GameObject("GlobalLight2D").AddComponent<UnityEngine.Rendering.Universal.Light2D>();
            light.lightType = UnityEngine.Rendering.Universal.Light2D.LightType.Global;
            light.intensity = 1f;
            checker.sortingLayerName = SortingLayers.Background;
            checker.transform.position = new Vector3(-2.2f, 0.4f, 0f);

            if (grass != null)
                for (int x = 0; x < 4; x++)
                for (int y = 0; y < 4; y++)
                {
                    var tile = new GameObject("Grass").AddComponent<SpriteRenderer>();
                    tile.sprite = grass;
                    tile.sortingLayerName = SortingLayers.Ground;
                    tile.transform.position = new Vector3(1.6f + (x - y) * 0.5f, -1.2f + (x + y) * 0.25f, 0f);
                }

            void Place(string name, Vector3 pos, float scale)
            {
                var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                g.name = name;
                g.transform.position = pos;
                g.GetComponent<SpriteSheetAnimator>().Configure(animation, new[] { ClipName }, FramesPerSecond, 1f, scale, false, startDelay: 0f);
            }

            Place("Gear (big, on checker)", new Vector3(-2.2f, 0.4f, 0f), 2.4f);
            Place("Gear (game size, on grass)", new Vector3(1.6f, -0.2f, 0f), 1f);
            Place("Gear (overlap A)", new Vector3(1.2f, 1.2f, 0f), 1.2f);
            Place("Gear (overlap B)", new Vector3(1.75f, 1.35f, 0f), 1.2f);

            EditorSceneManager.SaveScene(scene, TestScenePath);
        }

        public const string CheckerPath = "Assets/_Game/Scenes/Tests/GearTest_Checker.png";

        /// <summary>A grey checker board saved next to the test scene (transparent pixels show it through).</summary>
        private static Sprite CheckerSprite()
        {
            const int size = 256, square = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                tex.SetPixel(x, y, ((x / square + y / square) & 1) == 0 ? new Color(0.92f, 0.92f, 0.92f) : new Color(0.62f, 0.62f, 0.62f));
            File.WriteAllBytes(CheckerPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(CheckerPath, ImportAssetOptions.ForceUpdate);
            var importer = (TextureImporter)AssetImporter.GetAtPath(CheckerPath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 72f;
            importer.filterMode = FilterMode.Point;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Sprite>(CheckerPath);
        }

        /// <summary>
        /// Texture memory: the editor's own copy (measured) and the Android ASTC 6x6 size.
        /// The Android figure is worked out from the format: 16 bytes per 6 × 6 block, no mipmaps.
        /// </summary>
        public static string MemoryReport()
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(SheetPath);
            if (tex == null) return "Texture missing.";
            long editorBytes = Profiler.GetRuntimeMemorySizeLong(tex);
            return $"Texture {tex.width}x{tex.height} {tex.format}, mipmaps {tex.mipmapCount}, editor memory {editorBytes:N0} bytes; " +
                   $"Android ASTC 6x6 {AstcBytes(tex.width, tex.height, 6):N0} bytes; uncompressed RGBA32 would be {tex.width * tex.height * 4L:N0} bytes.";
        }

        public static long AstcBytes(int width, int height, int block) =>
            (long)Math.Ceiling(width / (double)block) * (long)Math.Ceiling(height / (double)block) * 16L;

        /// <summary>Renders the test scene at the four frames of one turn into &lt;folder&gt;/Preview_Gear_Frame{n}.png.</summary>
        public static void CaptureTestScene(string folder)
        {
            EditorSceneManager.OpenScene(TestScenePath, OpenSceneMode.Single);
            var cam = Camera.main;
            var gears = UnityEngine.Object.FindObjectsByType<SpriteSheetAnimator>(FindObjectsSortMode.None);
            Directory.CreateDirectory(folder);
            // Warm-up render: the very first render in batch mode can bind the wrong sprite texture.
            var warm = new RenderTexture(64, 64, 24);
            cam.targetTexture = warm;
            cam.Render();
            cam.targetTexture = null;
            warm.Release();
            for (int f = 0; f < FrameCount; f++)
            {
                foreach (var g in gears)
                {
                    g.Restart();
                    g.Step(f / FramesPerSecond + 0.001f);
                }

                var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.aspect = 1280f / 720f;
                cam.Render();
                RenderTexture.active = rt;
                var shot = new Texture2D(1280, 720, TextureFormat.RGB24, false);
                shot.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
                shot.Apply();
                RenderTexture.active = null;
                cam.targetTexture = null;
                File.WriteAllBytes(Path.Combine(folder, $"Preview_Gear_Frame{f}.png"), shot.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(shot);
                rt.Release();
            }
        }
    }
}
