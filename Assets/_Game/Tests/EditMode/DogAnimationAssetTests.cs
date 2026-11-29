using System.IO;
using System.Linq;
using NUnit.Framework;
using TownBuilder.EditorTools;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>
    /// v0.43.0: the imported dog animation (Sources/character/sptite-sheet/dog1.png through TownBuilder > Art > Import Character Sprite Sheets).
    /// Checks the clips, that every frame shares one size and pivot, that feet touch the ground, and that consecutive frames
    /// are already lined up (no jitter).
    /// </summary>
    public sealed class DogAnimationAssetTests
    {
        private static CharacterAnimation Load()
        {
            var anim = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(CharacterSheetImporter.Dog.AnimationPath);
            Assert.NotNull(anim, $"{CharacterSheetImporter.Dog.AnimationPath} missing: import the character sprite sheets.");
            return anim;
        }

        [Test]
        public void Clips_AreSitStandUpRunStartAndALoopingRun()
        {
            var anim = Load();
            Assert.AreEqual("dog", anim.Id);
            Assert.AreEqual(61, anim.Frames.Count, "frames 0-60 are used; 61-69 repeat the run and are left out");
            Assert.AreEqual(24f, anim.FramesPerSecond);
            string Describe(string n) => anim.TryGetClip(n, out var c) ? $"{c.firstFrame}+{c.frameCount}{(c.loop ? " loop" : "")}" : "missing";
            Assert.AreEqual("0+20", Describe("sit"));
            Assert.AreEqual("20+4", Describe("stand_up"));
            Assert.AreEqual("24+14", Describe("run_start"));
            Assert.AreEqual("38+23 loop", Describe("run"));
            var seq = anim.BuildSequence(CharacterSheetImporter.DogSequence);
            Assert.AreEqual(4, seq.Clips.Count);
            Assert.IsTrue(seq.Loops);
        }

        [Test]
        public void EveryFrame_HasTheSameSizeAndPivot()
        {
            var anim = Load();
            var first = anim.Frames[0];
            Assert.NotNull(first);
            foreach (var s in anim.Frames)
            {
                Assert.NotNull(s);
                Assert.AreEqual(first.rect.size, s.rect.size, s.name);
                Assert.AreEqual(first.pivot, s.pivot, s.name);
                Assert.AreEqual(first.pixelsPerUnit, s.pixelsPerUnit, s.name);
                Assert.AreSame(first.texture, s.texture, "one atlas, so frame changes never switch textures");
            }

            // Next to a 62 px townsperson (0.48 units) the sitting dog is a bit over half their height, the running dog under a cell long.
            float sitHeight = Opaque(anim, 0).height / first.pixelsPerUnit;
            float runLength = Opaque(anim, 45).width / first.pixelsPerUnit;
            Assert.That(sitHeight, Is.InRange(0.22f, 0.36f), "sitting height in world units");
            Assert.That(runLength, Is.InRange(0.28f, 0.5f), "running length in world units");
        }

        [Test]
        public void Feet_StayOnTheGround_AndRunningNeverSinksBelowIt()
        {
            var anim = Load();
            int ground = Mathf.RoundToInt(anim.Frames[0].pivot.y);
            for (int i = 0; i < 24; i++)
                Assert.That(Opaque(anim, i).yMin, Is.InRange(ground - 1, ground + 1), $"sitting/standing frame {i}: feet on the ground");

            int lowestRun = int.MaxValue;
            for (int i = 24; i < 61; i++)
            {
                int bottom = (int)Opaque(anim, i).yMin;
                Assert.GreaterOrEqual(bottom, ground - 1, $"running frame {i} goes below the ground");
                if (i >= 38) lowestRun = Mathf.Min(lowestRun, bottom);
            }

            Assert.That(lowestRun, Is.InRange(ground - 1, ground + 1), "the run loop touches the ground");
        }

        [Test]
        public void ConsecutiveFrames_AreAlreadyLinedUp_NoJitter()
        {
            var anim = Load();
            var masks = Enumerable.Range(0, anim.Frames.Count).Select(i => Mask(anim, i)).ToArray();
            int w = (int)anim.Frames[0].rect.width, h = (int)anim.Frames[0].rect.height;
            // The loop's wrap (60 → 38) counts too.
            var pairs = Enumerable.Range(24, 36).Select(i => (i, i + 1)).Append((60, 38));
            foreach (var (a, b) in pairs)
            {
                float atZero = Iou(masks[a], masks[b], w, h, 0, 0);
                // Sideways only: running frames are deliberately lowered a little where a paw is down (v0.43.1), a gentle up-down bob.
                float best = atZero;
                for (int dx = -3; dx <= 3; dx++)
                    best = Mathf.Max(best, Iou(masks[a], masks[b], w, h, dx, 0));
                Assert.GreaterOrEqual(atZero, best - 0.04f, $"frames {a} → {b} would line up better shifted sideways (jitter)");
            }
        }

        [Test]
        public void RunStride_AndStopFrame_AreMeasured()
        {
            var anim = Load();
            // Measured from the paws: about 10 atlas pixels of ground per run frame (40 in the original sheet).
            Assert.That(anim.RunStridePixels, Is.InRange(7f, 14f), "run stride (atlas px per frame)");
            Assert.That(anim.RunStrideWorld, Is.InRange(0.015f, 0.04f));
            Assert.That(anim.StopFrame, Is.InRange(38, 60), "the run stops on a frame of its loop");
        }

        [Test]
        public void RunningPaws_DoNotHangFarAboveTheGround()
        {
            var anim = Load();
            int ground = Mathf.RoundToInt(anim.Frames[0].pivot.y);
            float total = 0f;
            for (int i = 38; i < 61; i++)
            {
                float gap = Opaque(anim, i).yMin - ground;
                Assert.LessOrEqual(gap, 16f, $"run frame {i} floats");
                total += gap;
            }

            Assert.LessOrEqual(total / 23f, 8f, "on average the paws are near the ground (only the gallop's moment in the air is off it)");
        }

        // ------------------------------------------------------------------ Helpers

        private static Color32[] _atlas;
        private static int _atlasW;

        private static Color32 Pixel(int x, int y)
        {
            if (_atlas == null)
            {
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.LoadImage(File.ReadAllBytes(CharacterSheetImporter.Dog.AtlasPath)); // the uncompressed picture, as written
                _atlas = tex.GetPixels32();
                _atlasW = tex.width;
                Object.DestroyImmediate(tex);
            }

            return _atlas[y * _atlasW + x];
        }

        /// <summary>The opaque part of a frame, in pixels relative to its cell's bottom-left corner.</summary>
        private static Rect Opaque(CharacterAnimation anim, int frame)
        {
            var r = anim.Frames[frame].rect;
            int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
            for (int y = 0; y < (int)r.height; y++)
            for (int x = 0; x < (int)r.width; x++)
            {
                if (Pixel((int)r.x + x, (int)r.y + y).a < 24) continue;
                x0 = Mathf.Min(x0, x);
                y0 = Mathf.Min(y0, y);
                x1 = Mathf.Max(x1, x + 1);
                y1 = Mathf.Max(y1, y + 1);
            }

            Assert.Greater(x1, 0, $"frame {frame} is empty");
            return Rect.MinMaxRect(x0, y0, x1, y1);
        }

        private static bool[] Mask(CharacterAnimation anim, int frame)
        {
            var r = anim.Frames[frame].rect;
            int w = (int)r.width, h = (int)r.height;
            var m = new bool[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                m[y * w + x] = Pixel((int)r.x + x, (int)r.y + y).a >= 128;
            return m;
        }

        private static float Iou(bool[] a, bool[] b, int w, int h, int dx, int dy)
        {
            int inter = 0, ca = 0, cb = 0;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                bool va = a[y * w + x];
                int bx = x + dx, by = y + dy;
                bool vb = bx >= 0 && by >= 0 && bx < w && by < h && b[by * w + bx];
                if (va) ca++;
                if (b[y * w + x]) cb++;
                if (va && vb) inter++;
            }

            return inter / (float)Mathf.Max(1, ca + cb - inter);
        }
    }
}
