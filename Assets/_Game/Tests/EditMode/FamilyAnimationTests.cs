using NUnit.Framework;
using TownBuilder.EditorTools;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>v0.44.7: the strolling family (front and back sprite sheets, white background removed, grid of 6 x 3).</summary>
    public sealed class FamilyAnimationTests
    {
        [TestCase("family_front", "walk", 10)]
        [TestCase("family_front", "talk", 8)]
        [TestCase("family_back", "walk", 6)]
        [TestCase("family_back", "talk", 6)]
        public void Clip_Exists_WithItsFrames(string id, string clip, int count)
        {
            var spec = id == "family_front" ? CharacterSheetImporter.FamilyFront : CharacterSheetImporter.FamilyBack;
            var anim = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(spec.AnimationPath);
            Assert.NotNull(anim, $"{spec.AnimationPath}: import the character sheets");
            Assert.AreEqual(18, anim.Frames.Count);
            Assert.IsTrue(anim.TryGetClip(clip, out var c));
            Assert.AreEqual(count, c.frameCount);
        }

        [Test]
        public void Frames_ShareSizeAndPivot_AndTheBackgroundIsTransparent()
        {
            foreach (var spec in new[] { CharacterSheetImporter.FamilyFront, CharacterSheetImporter.FamilyBack })
            {
                var anim = AssetDatabase.LoadAssetAtPath<CharacterAnimation>(spec.AnimationPath);
                var first = anim.Frames[0];
                foreach (var f in anim.Frames)
                {
                    Assert.AreEqual(first.rect.size, f.rect.size);
                    Assert.AreEqual(first.pivot, f.pivot);
                }

                var tex = new Texture2D(2, 2);
                tex.LoadImage(System.IO.File.ReadAllBytes(spec.AtlasPath));
                var r = first.rect;
                Assert.AreEqual(0, tex.GetPixel((int)r.x + 2, (int)(r.y + r.height) - 3).a, 0.01f, $"{spec.Id}: corner is see-through (white removed)");
                Object.DestroyImmediate(tex);
                float tall = first.rect.height / first.pixelsPerUnit;
                Assert.That(tall, Is.InRange(0.55f, 1f), "a bit taller than the plain townsfolk (0.48)");
            }
        }
    }
}
