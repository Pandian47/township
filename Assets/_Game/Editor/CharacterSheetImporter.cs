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
    /// Turns a character sprite sheet (frames of different sizes, packed with no grid) into a game-ready animation (v0.43.0):
    /// an atlas where every frame has the same cell size and the same pivot (the ground point under the character), and a
    /// <see cref="CharacterAnimation"/> asset with the named clips.
    ///
    /// Steps: find the frames (<see cref="SpriteSheetSlicer.Detect"/>), line every frame up with the one before it
    /// (<see cref="SpriteSheetSlicer.Register"/>, so nothing jitters), put the feet on one ground line, close the loop so its last
    /// frame flows into its first, and draw each frame into its cell at a reduced size (exact box averaging of the
    /// original pixels with premultiplied alpha: transparency and edges are preserved, nothing is resampled twice).
    ///
    /// Menu: TownBuilder > Art > Import Character Sprite Sheets... (pick the Sources folder).
    /// Command line: -executeMethod TownBuilder.EditorTools.CharacterSheetImporter.ImportFromCommandLine -artSource "D:\...\Sources"
    /// </summary>
    public static class CharacterSheetImporter
    {
        /// <summary>How the clip's frames are placed vertically.</summary>
        public enum Grounding
        {
            /// <summary>Feet always on the ground (sitting, standing): the lowest pixel of every frame sits on the ground line.</summary>
            Feet,
            /// <summary>Body kept steady (running): frames follow the measured alignment, so legs swing and the body may leave the ground,
            /// but no frame goes below the ground; the clip's lowest frame touches it.</summary>
            Body,
        }

        public sealed class ClipSpec
        {
            public string Name;
            public int First;
            public int Count;
            public bool Loop;
            public Grounding Ground;

            public ClipSpec(string name, int first, int count, bool loop, Grounding ground)
            {
                Name = name;
                First = first;
                Count = count;
                Loop = loop;
                Ground = ground;
            }

            public int End => First + Count;
        }

        public sealed class SheetSpec
        {
            public string Id;
            /// <summary>Paths tried under the art source folder (the first that exists is used).</summary>
            public string[] Sources;
            public string OutputFolder;
            /// <summary>The atlas is this many times smaller than the sheet (whole number, so the box average is exact).</summary>
            public int Downscale = 4;
            /// <summary>Atlas pixels per world unit at scale 1 (sets the character's size next to buildings).</summary>
            public float PixelsPerUnit = 384f;
            /// <summary>Empty border around each cell (atlas pixels): keeps neighbours apart when zoomed out (mipmaps) or compressed.</summary>
            public int Padding = 16;
            public float FramesPerSecond = 24f;
            public ClipSpec[] Clips;
            /// <summary>v0.44.7: the sheet has a plain white background (no transparency): remove the white touching the edges.</summary>
            public bool KeyWhite;
            /// <summary>v0.44.7: frames are laid out on a grid and one frame is several separate figures: group blobs by cell.</summary>
            public int GridColumns, GridRows;

            public string AtlasPath => $"{OutputFolder}/{Id}_sheet.png";
            public string AnimationPath => $"{OutputFolder}/{Id}_animation.asset";
        }

        /// <summary>
        /// The dog (dog1.png, 70 frames on 8 rows). Found by analysing the sheet:
        /// frames 0-19 sitting (tail wag, head turn), 20-23 standing up, 24-37 starting to run, 38-60 one full running stride;
        /// 61-69 repeat 38-46 (frame 61 matches frame 38 at 98 %), so the loop is 38-60 and the repeats are left out.
        /// </summary>
        public static readonly SheetSpec Dog = new SheetSpec
        {
            Id = "dog",
            Sources = new[] { "character/sptite-sheet/dog1.png", "character/sprite-sheet/dog1.png", "character/dog1.png" },
            OutputFolder = "Assets/_Game/Art/Characters/Dog",
            Clips = new[]
            {
                new ClipSpec("sit", 0, 20, false, Grounding.Feet),
                new ClipSpec("stand_up", 20, 4, false, Grounding.Feet),
                new ClipSpec("run_start", 24, 14, false, Grounding.Body),
                new ClipSpec("run", 38, 23, true, Grounding.Body),
            },
        };

        /// <summary>
        /// v0.44.7: a strolling family (man, woman and their small dog, one group per frame), seen from the front (walking towards
        /// the viewer) and from the back (walking away). 6 x 3 frames each, white background. Front: frames 0-9 walking, 10-17
        /// talking; back: 0-5 walking, 6-11 standing, 12-17 turning to chat.
        /// </summary>
        public static readonly SheetSpec FamilyFront = new SheetSpec
        {
            Id = "family_front",
            Sources = new[] { "character/sptite-sheet/characters_front_spritesheet.png", "character/sprite-sheet/characters_front_spritesheet.png" },
            OutputFolder = "Assets/_Game/Art/Characters/Family",
            Downscale = 3, PixelsPerUnit = 200f, FramesPerSecond = 10f, KeyWhite = true, GridColumns = 6, GridRows = 3,
            Clips = new[]
            {
                new ClipSpec("talk", 10, 8, false, Grounding.Feet),
                new ClipSpec("walk", 0, 10, true, Grounding.Feet),
            },
        };

        public static readonly SheetSpec FamilyBack = new SheetSpec
        {
            Id = "family_back",
            Sources = new[] { "character/sptite-sheet/characters_back_spritesheet_v2.png", "character/sprite-sheet/characters_back_spritesheet_v2.png" },
            OutputFolder = "Assets/_Game/Art/Characters/Family",
            Downscale = 3, PixelsPerUnit = 200f, FramesPerSecond = 10f, KeyWhite = true, GridColumns = 6, GridRows = 3,
            Clips = new[]
            {
                new ClipSpec("idle", 6, 6, false, Grounding.Feet),
                new ClipSpec("talk", 12, 6, false, Grounding.Feet),
                new ClipSpec("walk", 0, 6, true, Grounding.Feet),
            },
        };

        public static readonly SheetSpec[] All = { Dog, FamilyFront, FamilyBack };

        /// <summary>The play order the dog's animator uses.</summary>
        public static readonly string[] DogSequence = { "sit", "stand_up", "run_start", "run" };

        [MenuItem("TownBuilder/Art/Import Character Sprite Sheets...", priority = 32)]
        public static void ImportMenu()
        {
            string folder = EditorUtility.OpenFolderPanel("Sources folder (with character/sptite-sheet/dog1.png)", "", "");
            if (string.IsNullOrEmpty(folder)) return;
            EditorUtility.DisplayDialog("Character sheets", ImportAll(folder), "OK");
        }

        public static void ImportFromCommandLine()
        {
            try
            {
                var args = Environment.GetCommandLineArgs();
                int i = Array.IndexOf(args, "-artSource");
                if (i < 0 || i + 1 >= args.Length) throw new ArgumentException("Pass -artSource <folder>");
                Debug.Log("[CharacterSheet] " + ImportAll(args[i + 1]));
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static string ImportAll(string sourceFolder)
        {
            var lines = new List<string>();
            foreach (var spec in All)
            {
                var file = spec.Sources.Select(s => Path.Combine(sourceFolder, s)).FirstOrDefault(File.Exists);
                if (file == null) { lines.Add($"{spec.Id}: no source sheet found (looked for {string.Join(", ", spec.Sources)})."); continue; }
                lines.Add(Import(spec, file));
            }

            return string.Join("\n", lines);
        }

        // ------------------------------------------------------------------ Import

        /// <summary>A frame's place in the shared space (sheet pixels, y down, ground at y = 0).</summary>
        public struct Placement
        {
            public int X, Y;
        }

        public sealed class Layout
        {
            public SpriteSheetSlicer.Result Sheet;
            public Placement[] Placements;
            public int UsedFrames;
            public float LoopSeam;      // how well the frame after the loop matches its first frame (0..1), -1 if unknown
            public int PivotX;          // shared-space x of the pivot
        }

        public static string Import(SheetSpec spec, string sourceFile)
        {
            var started = DateTime.Now;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!tex.LoadImage(File.ReadAllBytes(sourceFile))) throw new InvalidOperationException($"Not a picture: {sourceFile}");
            int w = tex.width, h = tex.height;
            var bottomUp = tex.GetPixels32();
            UnityEngine.Object.DestroyImmediate(tex);

            // Rows top-down, like the picture on screen.
            var pixels = new Color32[w * h];
            var alpha = new byte[w * h];
            for (int y = 0; y < h; y++)
            {
                Array.Copy(bottomUp, (h - 1 - y) * w, pixels, y * w, w);
                for (int x = 0; x < w; x++) alpha[y * w + x] = pixels[y * w + x].a;
            }

            if (spec.KeyWhite) KeyWhiteBackground(pixels, alpha, w, h);
            var sheet = spec.GridColumns > 0 && spec.GridRows > 0
                ? SpriteSheetSlicer.DetectGrid(alpha, w, h, spec.GridColumns, spec.GridRows)
                : SpriteSheetSlicer.Detect(alpha, w, h);
            var layout = Arrange(spec, sheet);
            var info = WriteAtlas(spec, layout, pixels);
            var sprites = SliceAtlas(spec, layout, info);
            SaveAnimation(spec, sprites, info.Stride, info.StopFrame);

            return $"{spec.Id}: {sheet.Frames.Count} frames found ({sheet.SplitBlobs} touching groups split, {sheet.JoinedBits} loose bits joined), " +
                   $"{layout.UsedFrames} used, loop seam match {layout.LoopSeam:P0}, run stride {info.Stride:0.##} px/frame, stop frame {info.StopFrame}, cell {info.CellW}x{info.CellH} px, pivot {info.Pivot.x:0.###},{info.Pivot.y:0.###}, " +
                   $"clips {string.Join(", ", spec.Clips.Select(c => $"{c.Name} {c.First}-{c.End - 1}{(c.Loop ? " (loop)" : "")}"))} " +
                   $"→ {spec.AtlasPath} in {(DateTime.Now - started).TotalSeconds:0.0} s.";
        }

        /// <summary>
        /// Removes a plain white background (v0.44.7): near-white pixels connected to the sheet's edge become transparent; pixels
        /// next to them get a soft alpha with the white unmixed from their colour. White inside the drawings (eyes, shoes) stays.
        /// </summary>
        public static void KeyWhiteBackground(Color32[] px, byte[] alpha, int w, int h)
        {
            bool White(Color32 c) => Math.Min(c.r, Math.Min(c.g, c.b)) > 226 && Math.Max(c.r, Math.Max(c.g, c.b)) - Math.Min(c.r, Math.Min(c.g, c.b)) < 28;
            var bg = new bool[w * h];
            var stack = new Stack<int>();
            void Seed(int i) { if (!bg[i] && White(px[i])) { bg[i] = true; stack.Push(i); } }
            for (int x = 0; x < w; x++) { Seed(x); Seed((h - 1) * w + x); }
            for (int y = 0; y < h; y++) { Seed(y * w); Seed(y * w + w - 1); }
            while (stack.Count > 0)
            {
                int i = stack.Pop();
                int x = i % w, y = i / w;
                if (x > 0) Seed(i - 1);
                if (x < w - 1) Seed(i + 1);
                if (y > 0) Seed(i - w);
                if (y < h - 1) Seed(i + w);
            }

            for (int i = 0; i < px.Length; i++)
            {
                if (bg[i]) { px[i] = new Color32(0, 0, 0, 0); alpha[i] = 0; continue; }
                int x = i % w, y = i / w;
                bool edge = (x > 0 && bg[i - 1]) || (x < w - 1 && bg[i + 1]) || (y > 0 && bg[i - w]) || (y < h - 1 && bg[i + w]);
                if (!edge) { alpha[i] = 255; px[i].a = 255; continue; }
                var c = px[i];
                float a = Mathf.Clamp01((255f - Math.Min(c.r, Math.Min(c.g, c.b))) / 60f);
                a = Mathf.Max(a, 0.35f);
                byte U(byte v) => (byte)Mathf.Clamp(Mathf.RoundToInt((v - (1f - a) * 255f) / a), 0, 255);
                px[i] = new Color32(U(c.r), U(c.g), U(c.b), (byte)Mathf.RoundToInt(a * 255f));
                alpha[i] = px[i].a;
            }
        }

        /// <summary>Lines the frames up (see the class summary). Pure maths on the detected sheet, so it is unit-tested.</summary>
        public static Layout Arrange(SheetSpec spec, SpriteSheetSlicer.Result sheet)
        {
            int used = spec.Clips.Max(c => c.End);
            if (sheet.Frames.Count < used)
                throw new InvalidOperationException($"{spec.Id}: the sheet has {sheet.Frames.Count} frames but the clips need {used}.");

            var frames = sheet.Frames;
            // 1. Chain: each frame placed where it overlays the previous one best.
            var px = new int[used];
            var py = new int[used];
            for (int i = 1; i < used; i++)
            {
                var (dx, dy) = SpriteSheetSlicer.Register(sheet, frames[i - 1], frames[i], out _);
                px[i] = px[i - 1] + dx;
                py[i] = py[i - 1] + dy;
            }

            // 2. Close the loop: spread the small mismatch between "after the last frame" and "the first frame" over the loop.
            float seam = -1f;
            var loop = spec.Clips.LastOrDefault(c => c.Loop);
            if (loop != null && loop.End < frames.Count && loop.Count > 1)
            {
                var (ndx, ndy) = SpriteSheetSlicer.Register(sheet, frames[loop.End - 1], frames[loop.End], out _);
                var (sdx, sdy) = SpriteSheetSlicer.Register(sheet, frames[loop.First], frames[loop.End], out seam);
                // Where the loop's first frame should be when it follows the last one, minus where it is.
                float ex = (px[loop.End - 1] + ndx - sdx) - px[loop.First];
                float ey = (py[loop.End - 1] + ndy - sdy) - py[loop.First];
                for (int k = loop.First; k < loop.End; k++)
                {
                    float share = (k - loop.First) / (float)loop.Count;
                    px[k] -= Mathf.RoundToInt(ex * share);
                    py[k] -= Mathf.RoundToInt(ey * share);
                }
            }

            // 3. Ground line at y = 0 (y grows downwards; a frame's bottom is y + height).
            var place = new Placement[used];
            for (int i = 0; i < used; i++) place[i] = new Placement { X = px[i], Y = py[i] };
            foreach (var c in spec.Clips)
            {
                if (c.Ground == Grounding.Feet)
                {
                    for (int k = c.First; k < c.End; k++) place[k].Y = -frames[k].Height;
                    continue;
                }

                // Body clips keep their measured motion; the loop's lowest frame touches the ground.
                var reference = spec.Clips.LastOrDefault(l => l.Loop && l.Ground == Grounding.Body) ?? c;
                int lowest = Enumerable.Range(reference.First, reference.Count).Max(k => py[k] + frames[k].Height);
                // A clip leading into the loop (starting to run) may reach below that ground: lift it, easing the lift off evenly
                // to nothing where the loop starts, so the feet never sink and the body never hops.
                float lift = 0f;
                if (c != reference)
                    for (int k = c.First; k < c.End; k++)
                    {
                        int sink = py[k] + frames[k].Height - lowest;
                        if (sink > 0) lift = Mathf.Max(lift, sink * c.Count / (float)(c.End - k));
                    }

                for (int k = c.First; k < c.End; k++)
                {
                    int y = py[k] - lowest - Mathf.CeilToInt(lift * (c.End - k) / c.Count);
                    place[k].Y = Math.Min(y, -frames[k].Height); // never below the ground
                }
            }

            // 4. Contact (v0.43.1): with the body held steady, a running frame's lowest paw can hang above the ground (up to ~20 % of the
            //    dog's height), which looks like floating once the dog moves. Lower every body frame by a smoothed amount: the smallest
            //    gap of it and its neighbours, averaged with the neighbours' (the loop wraps). That is never more than the frame's own
            //    gap (nothing sinks), puts paws that are down on the ground, and changes little from frame to frame (no hopping);
            //    what is left is the real moment in the air of a gallop.
            bool IsBody(int k) => spec.Clips.Any(c => c.Ground == Grounding.Body && k >= c.First && k < c.End);
            int Gap(int k) => k < 0 || k >= used || !IsBody(k) ? 0 : -(place[k].Y + frames[k].Height);
            int Prev(int k) => loop != null && k == loop.First ? loop.End - 1 : k - 1;
            int Next(int k) => loop != null && k == loop.End - 1 ? loop.First : Math.Min(k + 1, used - 1);
            var lowestGap = new Dictionary<int, int>();
            for (int k = 0; k < used; k++)
                if (IsBody(k)) lowestGap[k] = Math.Min(Gap(Prev(k)), Math.Min(Gap(k), Gap(Next(k))));
            int Low(int k) => lowestGap.TryGetValue(k, out var v) ? v : 0;
            var drop = new Dictionary<int, int>();
            foreach (var k in lowestGap.Keys)
                drop[k] = Math.Min(Gap(k), (int)Math.Floor((Low(Prev(k)) + Low(k) + Low(Next(k))) / 3f));
            foreach (var kv in drop) place[kv.Key].Y += Math.Max(0, kv.Value);

            // 5. Pivot: the middle of the loop's (or the last clip's) frames, on the ground.
            var pivotClip = loop ?? spec.Clips.Last();
            int minX = Enumerable.Range(pivotClip.First, pivotClip.Count).Min(k => place[k].X);
            int maxX = Enumerable.Range(pivotClip.First, pivotClip.Count).Max(k => place[k].X + frames[k].Width);

            return new Layout { Sheet = sheet, Placements = place, UsedFrames = used, LoopSeam = seam, PivotX = (minX + maxX) / 2 };
        }

        private static AtlasInfo WriteAtlas(SheetSpec spec, Layout layout, Color32[] pixels)
        {
            var sheet = layout.Sheet;
            int ds = spec.Downscale;
            int used = layout.UsedFrames;

            // Shared canvas (sheet pixels), snapped to the downscale so every frame lands on the same sub-grid; its bottom is the ground.
            int minX = int.MaxValue, minY = int.MaxValue, maxX = int.MinValue;
            for (int i = 0; i < used; i++)
            {
                var f = sheet.Frames[i];
                minX = Math.Min(minX, layout.Placements[i].X);
                minY = Math.Min(minY, layout.Placements[i].Y);
                maxX = Math.Max(maxX, layout.Placements[i].X + f.Width);
            }

            // (SpriteRenderer.flipX mirrors around the pivot, so the pivot need not be in the middle of the cell.)
            int canvasX0 = FloorTo(minX, ds);
            int canvasX1 = CeilTo(maxX, ds);
            int canvasY0 = FloorTo(minY, ds);
            const int canvasY1 = 0;
            int contentW = (canvasX1 - canvasX0) / ds, contentH = (canvasY1 - canvasY0) / ds;
            int cellW = contentW + 2 * spec.Padding;
            int cellH = contentH + 2 * spec.Padding;

            int columns = Math.Max(1, Math.Min(used, 2048 / cellW));
            int rows = (used + columns - 1) / columns;
            int atlasW = columns * cellW, atlasH = rows * cellH;
            if (atlasH > 4096) throw new InvalidOperationException($"{spec.Id}: atlas {atlasW}x{atlasH} is too big; raise Downscale.");

            var atlas = new Color32[atlasW * atlasH];
            var acc = new float[contentW * contentH * 4];
            float inv = 1f / (ds * ds * 255f);
            for (int i = 0; i < used; i++)
            {
                Array.Clear(acc, 0, acc.Length);
                var f = sheet.Frames[i];
                var p = layout.Placements[i];
                for (int y = f.Y0; y < f.Y1; y++)
                {
                    int cy = (y - f.Y0 + p.Y - canvasY0) / ds;
                    for (int x = f.X0; x < f.X1; x++)
                    {
                        int s = y * sheet.Width + x;
                        if (sheet.Labels[s] != f.Label) continue;
                        var c = pixels[s];
                        int cx = (x - f.X0 + p.X - canvasX0) / ds;
                        int d = (cy * contentW + cx) * 4;
                        float a = c.a * inv;
                        acc[d] += c.r * a;
                        acc[d + 1] += c.g * a;
                        acc[d + 2] += c.b * a;
                        acc[d + 3] += a;
                    }
                }

                int col = i % columns, row = i / columns;
                for (int v = 0; v < contentH; v++)
                for (int u = 0; u < contentW; u++)
                {
                    int d = (v * contentW + u) * 4;
                    float a = acc[d + 3];
                    if (a <= 0f) continue;
                    int ax = col * cellW + spec.Padding + u;
                    int ay = atlasH - 1 - (row * cellH + spec.Padding + v); // texture rows go up
                    atlas[ay * atlasW + ax] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(acc[d] / a), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(acc[d + 1] / a), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(acc[d + 2] / a), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255));
                }
            }

            PlaceholderArtGenerator.EnsureFolder(spec.OutputFolder);
            var outTex = new Texture2D(atlasW, atlasH, TextureFormat.RGBA32, false);
            outTex.SetPixels32(atlas);
            outTex.Apply();
            File.WriteAllBytes(spec.AtlasPath, outTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(outTex);
            AssetDatabase.ImportAsset(spec.AtlasPath, ImportAssetOptions.ForceUpdate);

            // Masks of the finished frames (cell pixels, rows top-down), for the measurements below.
            bool[] CellMask(int i)
            {
                var m = new bool[cellW * cellH];
                int col = i % columns, row = i / columns;
                for (int y = 0; y < cellH; y++)
                for (int x = 0; x < cellW; x++)
                    m[y * cellW + x] = atlas[(atlasH - 1 - (row * cellH + y)) * atlasW + col * cellW + x].a >= 128;
                return m;
            }

            var loop = spec.Clips.LastOrDefault(c => c.Loop);
            var standing = spec.Clips.LastOrDefault(c => c.Ground == Grounding.Feet && (loop == null || c.End <= loop.First));
            float stride = 0f;
            int stopFrame = -1;
            if (loop != null)
            {
                var masks = Enumerable.Range(loop.First, loop.Count).Select(CellMask).ToList();
                stride = MeasureStride(masks, cellW, cellH, cellH - spec.Padding);
                if (standing != null)
                {
                    var stand = CellMask(standing.End - 1);
                    stopFrame = loop.First + Enumerable.Range(0, loop.Count).OrderByDescending(k => Overlap(stand, masks[k])).First();
                }
            }

            return new AtlasInfo
            {
                Stride = stride, StopFrame = stopFrame,
                CellW = cellW, CellH = cellH, Columns = columns, Height = atlasH,
                // Normalised inside a cell: the pivot's column, and the ground line just above the bottom padding.
                Pivot = new Vector2(((layout.PivotX - canvasX0) / (float)ds + spec.Padding) / cellW, spec.Padding / (float)cellH),
            };
        }

        private struct AtlasInfo
        {
            public int CellW, CellH, Columns, Height;
            public Vector2 Pivot;
            public float Stride;
            public int StopFrame;
        }

        /// <summary>
        /// How far the ground slides under the character per frame of its run loop (atlas pixels), so movement can match the legs.
        /// A paw on the ground stays put in the world while the body moves on, so in the (body-steady) frames it slides backwards
        /// by exactly the distance travelled. For each speed candidate, the paws at the bottom of every frame are shifted by it and
        /// compared with the next frame's paws; the speed that keeps the most paws in place over the whole loop wins (frames
        /// with a paw on the ground count most), refined between whole pixels. Uses only the bottom few rows of each frame.
        /// </summary>
        public static float MeasureStride(IReadOnlyList<bool[]> loopMasks, int w, int h, int groundRow, int band = 5)
        {
            int n = loopMasks.Count;
            if (n < 2) return 0f;
            var paws = new List<(int bottom, HashSet<int> pts)>();
            foreach (var m in loopMasks)
            {
                int bottom = -1;
                for (int y = h - 1; y >= 0 && bottom < 0; y--)
                for (int x = 0; x < w; x++)
                    if (m[y * w + x]) { bottom = y; break; }
                var pts = new HashSet<int>();
                for (int y = Math.Max(0, bottom - band + 1); y <= bottom; y++)
                for (int x = 0; x < w; x++)
                    if (m[y * w + x]) pts.Add((x + w) | ((bottom - y) << 16)); // x, rows up from the frame's own bottom
                paws.Add((bottom, pts));
            }

            int range = w / 4;
            var score = new float[2 * range + 1];
            for (int v = -range; v <= range; v++)
            {
                float total = 0f;
                for (int i = 0; i < n; i++)
                {
                    var a = paws[i];
                    var b = paws[(i + 1) % n];
                    if (a.pts.Count == 0 || b.pts.Count == 0) continue;
                    int gap = Math.Max(groundRow - 1 - a.bottom, groundRow - 1 - b.bottom);
                    float weight = 1f / (1f + Math.Max(0, gap) / 4f);
                    int inter = 0;
                    foreach (int p in a.pts)
                        if (b.pts.Contains(p + v)) inter++;
                    total += weight * inter / Math.Min(a.pts.Count, b.pts.Count);
                }

                score[v + range] = total;
            }

            int best = 0;
            for (int i = 1; i < score.Length; i++)
                if (score[i] > score[best]) best = i;
            float refined = best - range;
            if (best > 0 && best < score.Length - 1)
            {
                float l = score[best - 1], c = score[best], r = score[best + 1];
                float den = l - 2f * c + r;
                if (Math.Abs(den) > 1e-6f) refined += Mathf.Clamp(0.5f * (l - r) / den, -0.5f, 0.5f);
            }

            return Math.Abs(refined);
        }

        private static float Overlap(bool[] a, bool[] b)
        {
            int inter = 0, union = 0;
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] && b[i]) inter++;
                if (a[i] || b[i]) union++;
            }

            return union == 0 ? 0f : inter / (float)union;
        }

        private static Sprite[] SliceAtlas(SheetSpec spec, Layout layout, AtlasInfo info)
        {
            int cellW = info.CellW, cellH = info.CellH;
            var importer = (TextureImporter)AssetImporter.GetAtPath(spec.AtlasPath);
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = spec.PixelsPerUnit;
            importer.alphaIsTransparency = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            // Mipmaps (trilinear) stop the thin outlines shimmering when the camera is zoomed out; the cell padding keeps
            // neighbouring frames from bleeding into each other at the small mip levels.
            importer.mipmapEnabled = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect; // no tight-mesh trimming of soft edges
            settings.spriteGenerateFallbackPhysicsShape = false;
            importer.SetTextureSettings(settings);
            var android = importer.GetPlatformTextureSettings("Android");
            android.overridden = true;
            android.format = TextureImporterFormat.ASTC_4x4; // highest-quality ASTC: crisp outlines
            android.maxTextureSize = 2048;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var provider = factory.GetSpriteEditorDataProviderFromObject(importer);
            provider.InitSpriteEditorDataProvider();
            var existing = provider.GetSpriteRects().ToDictionary(r => r.name, r => r.spriteID);
            var rects = new List<SpriteRect>();
            for (int i = 0; i < layout.UsedFrames; i++)
            {
                string name = FrameName(spec, i);
                int col = i % info.Columns, row = i / info.Columns;
                rects.Add(new SpriteRect
                {
                    name = name,
                    rect = new Rect(col * cellW, info.Height - (row + 1) * cellH, cellW, cellH),
                    alignment = SpriteAlignment.Custom,
                    pivot = info.Pivot,
                    border = Vector4.zero,
                    spriteID = existing.TryGetValue(name, out var id) ? id : GUID.Generate(),
                });
            }

            provider.SetSpriteRects(rects.ToArray());
            var names = provider.GetDataProvider<ISpriteNameFileIdDataProvider>();
            names?.SetNameFileIdPairs(rects.Select(r => new SpriteNameFileIdPair(r.name, r.spriteID)));
            provider.Apply();
            importer.SaveAndReimport();

            var sprites = AssetDatabase.LoadAllAssetsAtPath(spec.AtlasPath).OfType<Sprite>().ToDictionary(s => s.name);
            return Enumerable.Range(0, layout.UsedFrames).Select(i => sprites.TryGetValue(FrameName(spec, i), out var s) ? s : null).ToArray();
        }

        public static string FrameName(SheetSpec spec, int index) => $"{spec.Id}_{index:00}";

        private static void SaveAnimation(SheetSpec spec, Sprite[] sprites, float stride, int stopFrame)
        {
            var asset = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(spec.AnimationPath);
            bool created = asset == null;
            if (created) asset = ScriptableObject.CreateInstance<CharacterAnimation>();
            asset.EditorSet(spec.Id, sprites, spec.Clips.Select(c => new CharacterAnimation.Clip
            {
                name = c.Name, firstFrame = c.First, frameCount = c.Count, loop = c.Loop,
            }).ToList(), spec.FramesPerSecond, stride, stopFrame);
            if (created) AssetDatabase.CreateAsset(asset, spec.AnimationPath);
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
        }

        private static int FloorTo(int v, int step) => (int)Math.Floor(v / (double)step) * step;
        private static int CeilTo(int v, int step) => (int)Math.Ceiling(v / (double)step) * step;
    }
}
