using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// v0.45.26: imports street-walker sheets rendered from a 3D character by <c>Tools/blender/mixamo_walker_sprites.py</c>.
    /// Unlike <see cref="CharacterSheetImporter"/> (hand-drawn sheets of uneven frames), these are already a clean grid:
    /// every cell has the same size and the same ground point, written in the JSON next to the picture. This copies the
    /// picture into the project, slices it on that grid with that pivot and writes a <see cref="CharacterAnimation"/>
    /// (clips "walk" and "turn", and with an idle "stop", "idle" and "start"; v0.45.32: root-motion clips such as "turn_left",
    /// "turn_right", "walk_stop" and "turn_back" with their per-frame root offsets; the measured stride, the frame rate and, as
    /// <see cref="CharacterAnimation.StopFrame"/>, the walk frame where the stop clip begins).
    ///
    /// Menu: Greenly > Art > Import Rendered Walkers... (pick the Sources folder).
    /// Command line: -executeMethod TownBuilder.EditorTools.RenderedWalkerImporter.ImportFromCommandLine -artSource "D:\...\Sources"
    /// [-walkerIds couple_her,couple_him] (v0.45.34: only those walkers).
    /// </summary>
    public static class RenderedWalkerImporter
    {
        /// <summary>Where the rendered sheets are, under the Sources folder.</summary>
        public const string SourceSubfolder = "character/rendered";

        /// <summary>One rendered walker: two sheets (front and back) under <see cref="SourceSubfolder"/>.</summary>
        public sealed class WalkerSpec
        {
            public string Id;
            public string OutputFolder;
            /// <summary>Sheet pixels per world unit: sets the character's size next to the buildings.</summary>
            public float PixelsPerUnit;

            public string AtlasPath(string view) => $"{OutputFolder}/{Id}_{view}_sheet.png";

            /// <summary>v0.45.33: page <paramref name="page"/> (0 = the first) of a sheet too big for one 2048 px texture.</summary>
            public string AtlasPath(string view, int page) => page == 0 ? AtlasPath(view) : $"{OutputFolder}/{Id}_{view}_sheet_p{page + 1}.png";
            public string AnimationPath(string view) => $"{OutputFolder}/{Id}_{view}_animation.asset";
        }

        /// <summary>
        /// The catwalk boy (3D models/C06, a Mixamo character). Rendered at 66 px per metre (about 120 px tall);
        /// 330 px per unit makes him about 0.36 units tall.
        /// </summary>
        public static readonly WalkerSpec Catwalk = new WalkerSpec
        {
            Id = "catwalk",
            OutputFolder = "Assets/_Game/Art/Characters/Catwalk",
            PixelsPerUnit = 330f,
        };

        /// <summary>
        /// v0.45.28: the texting boy (3D models/C07, a Mixamo character: "Happy Walk" In Place, "Texting While Standing").
        /// Walk-only (no turn clip: he just walks back at a dead end); he stops to text ("texting_in", "texting", "texting_out").
        /// Same render scale and pixels per unit as the catwalk boy.
        /// </summary>
        public static readonly WalkerSpec Texting = new WalkerSpec
        {
            Id = "texting",
            OutputFolder = "Assets/_Game/Art/Characters/Texting",
            PixelsPerUnit = 330f,
        };

        /// <summary>
        /// v0.45.34: the talking couple. She (3D models/C09, Ch26: "Catwalk Walk Forward" In Place, "Talking") leads; he
        /// (3D models/C10, Ch23: "Walking" In Place, "Breathing Idle") walks beside her and listens while she talks
        /// ("talking_in" / "talking" / "talking_out" and "listening_in" / "listening" / "listening_out"). Walk-only, like the
        /// first texting boy; same render scale and pixels per unit as the boys.
        /// </summary>
        public static readonly WalkerSpec CoupleHer = new WalkerSpec
        {
            Id = "couple_her",
            OutputFolder = "Assets/_Game/Art/Characters/CoupleHer",
            PixelsPerUnit = 330f,
        };

        /// <summary>v0.45.34: the man of the talking couple (see <see cref="CoupleHer"/>).</summary>
        public static readonly WalkerSpec CoupleHim = new WalkerSpec
        {
            Id = "couple_him",
            OutputFolder = "Assets/_Game/Art/Characters/CoupleHim",
            PixelsPerUnit = 330f,
        };

        public static readonly WalkerSpec[] All = { Catwalk, Texting, CoupleHer, CoupleHim };
        public static readonly string[] Views = { "front", "back" };

        [Serializable]
        private sealed class ClipJson
        {
            public string name;
            public int first;
            public int count;
            public bool loop;
            public float[] rootX = new float[0]; // v0.45.32: root motion, sheet pixels from the first frame (y up)
            public float[] rootY = new float[0];
            public int enterWalkFrame = -1;
            public int exitWalkFrame = -1;
        }

        [Serializable]
        private sealed class SheetJson
        {
            public string id;
            public int cellWidth, cellHeight, columns, rows, frames;
            public int pivotX, pivotY;
            public float framesPerSecond;
            public float stridePixelsPerFrame;
            public bool standIn;
            public int stopWalkFrame = -1; // v0.45.27: the walk frame the stop clip starts from (feet passing)
            public int pages = 1;          // v0.45.33: pictures the frames are spread over (<id>.png, <id>_p2.png, ...)
            public int framesPerPage;
            public ClipJson[] clips;
        }

        [MenuItem("Greenly/Art/Import Rendered Walkers...", priority = 33)]
        public static void ImportMenu()
        {
            string folder = EditorUtility.OpenFolderPanel($"Sources folder (with {SourceSubfolder}/catwalk_front.png, texting_front.png, couple_her_front.png ...)", "", "");
            if (string.IsNullOrEmpty(folder)) return;
            EditorUtility.DisplayDialog("Rendered walkers", ImportAll(folder), "OK");
        }

        public static void ImportFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-artSource");
                if (i < 0 || i + 1 >= args.Length) throw new ArgumentException("Pass -artSource <folder>");
                // v0.45.34: -walkerIds a,b imports only those walkers (the others' assets stay as they are).
                int k = Array.IndexOf(args, "-walkerIds");
                var only = k >= 0 && k + 1 < args.Length ? args[k + 1].Split(',').Select(x => x.Trim()).ToArray() : null;
                Debug.Log("[RenderedWalker] " + ImportAll(args[i + 1], only));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static string ImportAll(string sourceFolder, string[] onlyIds = null)
        {
            var lines = new List<string>();
            foreach (var spec in All)
            if (onlyIds == null || onlyIds.Contains(spec.Id))
            foreach (var view in Views)
            {
                string png = Path.Combine(sourceFolder, SourceSubfolder, $"{spec.Id}_{view}.png");
                string json = Path.ChangeExtension(png, ".json");
                if (!File.Exists(png) || !File.Exists(json)) { lines.Add($"{spec.Id}_{view}: not found ({png})."); continue; }
                lines.Add(Import(spec, view, png, json));
            }

            return string.Join("\n", lines);
        }

        public static string Import(WalkerSpec spec, string view, string png, string jsonFile)
        {
            var meta = JsonUtility.FromJson<SheetJson>(File.ReadAllText(jsonFile));
            if (meta == null || meta.cellWidth <= 0 || meta.frames <= 0) throw new InvalidOperationException($"Bad sheet description: {jsonFile}");
            Directory.CreateDirectory(spec.OutputFolder);
            int pages = Math.Max(1, meta.pages);
            int perPage = pages > 1 && meta.framesPerPage > 0 ? meta.framesPerPage : meta.frames;
            var sprites = new List<Sprite>();
            for (int page = 0; page < pages; page++)
            {
                string source = page == 0 ? png : png.Substring(0, png.Length - 4) + $"_p{page + 1}.png";
                if (!File.Exists(source)) throw new FileNotFoundException($"Sheet page {page + 1} missing", source);
                string atlas = spec.AtlasPath(view, page);
                File.Copy(source, atlas, true);
                AssetDatabase.ImportAsset(atlas, ImportAssetOptions.ForceUpdate);
                int first = page * perPage;
                sprites.AddRange(Slice(spec, atlas, meta, first, Math.Min(perPage, meta.frames - first)));
            }

            var asset = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(spec.AnimationPath(view));
            bool created = asset == null;
            if (created) asset = ScriptableObject.CreateInstance<CharacterAnimation>();
            asset.EditorSet($"{spec.Id}_{view}", sprites.ToArray(), meta.clips.Select(c => new CharacterAnimation.Clip
            {
                name = c.name, firstFrame = c.first, frameCount = c.count, loop = c.loop,
                rootX = c.rootX ?? new float[0], rootY = c.rootY ?? new float[0],
                enterWalkFrame = c.enterWalkFrame, exitWalkFrame = c.exitWalkFrame,
            }).ToList(), meta.framesPerSecond, meta.stridePixelsPerFrame, meta.stopWalkFrame);
            if (created) AssetDatabase.CreateAsset(asset, spec.AnimationPath(view));
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            return $"{spec.Id}_{view}: {sprites.Count} frames" + (pages > 1 ? $" on {pages} pages" : "") + $" ({string.Join(", ", meta.clips.Select(c => $"{c.name} {c.count}"))}), " +
                   $"stride {meta.stridePixelsPerFrame:0.###} px/frame at {meta.framesPerSecond:0.#} fps" + (meta.standIn ? " [STAND-IN walk]" : "");
        }

        /// <summary>Slices one page: frames <paramref name="first"/> .. first + count - 1 of the sheet, named by their sheet index.</summary>
        private static Sprite[] Slice(WalkerSpec spec, string atlas, SheetJson meta, int first, int count)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(atlas);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = spec.PixelsPerUnit;
            importer.alphaIsTransparency = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            // Same as the dog: mipmaps against shimmering outlines when zoomed out, ASTC 4x4 on Android.
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.format = TextureImporterFormat.ASTC_4x4;
            android.maxTextureSize = 2048;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();

            int rows = (count + meta.columns - 1) / meta.columns;
            int height = rows * meta.cellHeight;
            var pivot = new Vector2(meta.pivotX / (float)meta.cellWidth, meta.pivotY / (float)meta.cellHeight);
            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
            provider.InitSpriteEditorDataProvider();
            var existing = provider.GetSpriteRects().ToDictionary(r => r.name, r => r.spriteID);
            var rects = new List<SpriteRect>();
            for (int i = 0; i < count; i++)
            {
                string name = $"{meta.id}_{first + i:00}";
                int col = i % meta.columns, row = i / meta.columns;
                rects.Add(new SpriteRect
                {
                    name = name,
                    rect = new Rect(col * meta.cellWidth, height - (row + 1) * meta.cellHeight, meta.cellWidth, meta.cellHeight),
                    alignment = SpriteAlignment.Custom,
                    pivot = pivot,
                    border = Vector4.zero,
                    spriteID = existing.TryGetValue(name, out var id) ? id : GUID.Generate(),
                });
            }

            provider.SetSpriteRects(rects.ToArray());
            var names = provider.GetDataProvider<ISpriteNameFileIdDataProvider>();
            names?.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
            provider.Apply();
            importer.SaveAndReimport();

            var byName = AssetDatabase.LoadAllAssetsAtPath(atlas).OfType<Sprite>().ToDictionary(s => s.name);
            return Enumerable.Range(first, count).Select(i => byName.TryGetValue($"{meta.id}_{i:00}", out var s) ? s : null).ToArray();
        }
    }
}
