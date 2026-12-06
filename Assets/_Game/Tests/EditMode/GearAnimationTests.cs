using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using TownBuilder.EditorTools;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>
    /// v0.45.24: the rotating gear (Greenly > Art > Import Gear).
    /// Checks the import settings, the frame order and that every frame shares one size and centre pivot.
    /// Also checks the 24 fps seamless loop, and that playing it never moves or scales the gear.
    /// Finally it checks that the test scene stays out of the build.
    /// </summary>
    public sealed class GearAnimationTests
    {
        private static TextureImporter Importer()
        {
            var importer = AssetImporter.GetAtPath(GearArt.SheetPath) as TextureImporter;
            Assert.NotNull(importer, $"{GearArt.SheetPath} missing: run Greenly > Art > Import Gear.");
            return importer;
        }

        private static CharacterAnimation Animation()
        {
            var anim = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(GearArt.AnimationPath);
            Assert.NotNull(anim, $"{GearArt.AnimationPath} missing.");
            return anim;
        }

        [Test]
        public void Sheet_UsesTheRequestedImportSettings()
        {
            var importer = Importer();
            Assert.AreEqual(TextureImporterType.Sprite, importer.textureType);
            Assert.AreEqual(SpriteImportMode.Multiple, importer.spriteImportMode);
            Assert.AreEqual(FilterMode.Bilinear, importer.filterMode);
            Assert.IsTrue(importer.alphaIsTransparency, "alpha is transparency");
            Assert.AreEqual(TextureImporterAlphaSource.FromInput, importer.alphaSource);
            Assert.IsFalse(importer.mipmapEnabled, "no mipmaps");
            Assert.IsFalse(importer.isReadable, "Read/Write off");
            Assert.AreEqual(1024, importer.maxTextureSize);

            var android = importer.GetPlatformTextureSettings("Android");
            Assert.IsTrue(android.overridden, "Android override");
            Assert.AreEqual(TextureImporterFormat.ASTC_6x6, android.format);
            Assert.AreEqual(1024, android.maxTextureSize, "kept at full size on phones");

            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(GearArt.SheetPath);
            Assert.AreEqual(1024, tex.width);
            Assert.AreEqual(1024, tex.height);
            Assert.AreEqual(1, tex.mipmapCount);
        }

        [Test]
        public void Frames_AreTheFourCells_InReadingOrder_WithCentrePivots()
        {
            var frames = Animation().Frames;
            Assert.AreEqual(4, frames.Count);
            // Top-left, top-right, bottom-left, bottom-right (Unity's y counts from the bottom of the sheet).
            var expected = new[] { new Rect(0, 512, 512, 512), new Rect(512, 512, 512, 512), new Rect(0, 0, 512, 512), new Rect(512, 0, 512, 512) };
            for (int i = 0; i < 4; i++)
            {
                Assert.NotNull(frames[i], $"frame {i}");
                Assert.AreEqual(GearArt.FrameName(i), frames[i].name);
                Assert.AreEqual(expected[i], frames[i].rect, $"frame {i} rect");
                Assert.AreEqual(new Vector2(256, 256), frames[i].pivot, $"frame {i} pivot (centre)");
                Assert.AreEqual(GearArt.PixelsPerUnit, frames[i].pixelsPerUnit);
            }
        }

        [Test]
        public void Frames_ShareOneSizeAndCentre_SoSwappingNeverMovesTheGear()
        {
            var frames = Animation().Frames;
            var b0 = frames[0].bounds;
            foreach (var f in frames)
            {
                Assert.AreEqual(b0.center.x, f.bounds.center.x, 1e-5f);
                Assert.AreEqual(b0.center.y, f.bounds.center.y, 1e-5f);
                Assert.AreEqual(b0.size.x, f.bounds.size.x, 1e-5f);
                Assert.AreEqual(b0.size.y, f.bounds.size.y, 1e-5f);
            }
        }

        [Test]
        public void Clip_IsOneSeamlessLoop_At24Fps()
        {
            var anim = Animation();
            Assert.AreEqual(24f, anim.FramesPerSecond);
            Assert.IsTrue(anim.TryGetClip(GearArt.ClipName, out var clip));
            Assert.AreEqual(0, clip.firstFrame);
            Assert.AreEqual(4, clip.frameCount);
            Assert.IsTrue(clip.loop);

            var seq = anim.BuildSequence(new[] { GearArt.ClipName });
            Assert.IsTrue(seq.Loops);
            // Frame k shows from k/24 s: 0,1,2,3,0,1,... for ever, never a doubled or skipped frame at the wrap.
            for (int k = 0; k < 24 * 10; k++)
                Assert.AreEqual(k % 4, seq.AtTime(k / 24.0, 24).Frame, $"frame at {k}/24 s");
        }

        [Test]
        public void Prefab_PlaysTheClip_WithoutMovingScalingOrSkipping()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(GearArt.PrefabPath);
            Assert.NotNull(prefab, $"{GearArt.PrefabPath} missing.");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                var animator = go.GetComponent<SpriteSheetAnimator>();
                var sr = go.GetComponent<SpriteRenderer>();
                Assert.NotNull(animator);
                Assert.NotNull(sr);
                Assert.AreSame(Animation(), animator.AnimationAsset);
                Assert.AreEqual(24f, animator.FramesPerSecond);
                Assert.AreEqual(1f, animator.PlaybackSpeed);
                Assert.AreEqual(0f, animator.StartDelaySeconds);
                Assert.AreEqual(SortingLayers.Objects, sr.sortingLayerName);
                Assert.IsFalse(sr.flipX, "keeps the art's isometric facing");

                var pos = go.transform.position;
                var scale = go.transform.localScale;
                var rot = go.transform.rotation;
                animator.Restart();
                var frames = Animation().Frames.ToList();
                int last = frames.IndexOf(sr.sprite);
                Assert.AreEqual(0, last, "starts on the first frame");

                // Two seconds of uneven phone frames (between 30 and 90 fps): the picture only ever steps to the next frame.
                var rng = new System.Random(5);
                double t = 0;
                int changes = 0;
                while (t < 2.0)
                {
                    float dt = (float)(1.0 / (30 + rng.Next(61)));
                    animator.Step(dt);
                    t += dt;
                    int now = frames.IndexOf(sr.sprite);
                    if (now != last)
                    {
                        Assert.AreEqual((last + 1) % 4, now, $"after {t:F3} s");
                        changes++;
                        last = now;
                    }

                    Assert.AreEqual(pos, go.transform.position, "no movement");
                    Assert.AreEqual(scale, go.transform.localScale, "no scaling");
                    Assert.AreEqual(rot, go.transform.rotation, "no rotation of the object");
                }

                Assert.AreEqual(48, changes, 1, "24 frames a second");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void TestScene_Exists_AndStaysOutOfTheBuild()
        {
            Assert.NotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(GearArt.TestScenePath), "test scene");
            var inBuild = EditorBuildSettings.scenes.Select(s => s.path).ToList();
            CollectionAssert.DoesNotContain(inBuild, GearArt.TestScenePath);
            CollectionAssert.AreEqual(new List<string>
            {
                "Assets/_Game/Scenes/Boot.unity", "Assets/_Game/Scenes/Town.unity",
            }, inBuild, "the game's scenes are unchanged");
        }

        [Test]
        public void AndroidTexture_IsAboutHalfAMegabyte()
        {
            // ASTC 6x6: 16 bytes per 6 × 6 block; 1024 px is 171 blocks each way; one level (no mipmaps).
            Assert.AreEqual(467_856L, GearArt.AstcBytes(1024, 1024, 6));
        }
    }
}
