using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TownBuilder.EditorTools;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.43: full-grown field crops are made of separate plants that bend from their own root.</summary>
    public sealed class CropPlantSpriteTests
    {
        [TestCase("corn", 4, 9)]
        [TestCase("corn", 5, 9)]
        [TestCase("wheat", 4, 16)]
        [TestCase("wheat", 5, 16)]
        [TestCase("soybean", 4, 9)]
        [TestCase("soybean", 5, 9)]
        [TestCase("sugarcane", 4, 6)]
        [TestCase("sugarcane", 5, 6)]
        public void EveryPlant_HasItsOwnRootOnTheLineThatNeverMoves(string cropId, int picture, int plants)
        {
            var crop = AssetDatabase.LoadAssetAtPath<CropDefinition>($"Assets/_Game/Data/Crops/Crop_{cropId}.asset");
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(CropPlantSprites.PathFor(cropId, picture));
            Assert.NotNull(sprite);
            float progress = picture == 5 ? 1f : crop.LevelStart(3) + 0.001f;
            Assert.AreSame(sprite, crop.SpriteForProgress(progress), "the crop shows this sprite");
            Assert.IsTrue(crop.SwaysAt(progress));

            var uv = sprite.uv;
            var roots = sprite.vertices.Where((_, i) => Mathf.Abs(uv[i].y - CropPlantSprites.RootLine) < 0.001f).ToArray();
            Assert.AreEqual(plants * 2, roots.Length, "two root corners per plant");
            var feet = new HashSet<Vector2Int>();
            for (int i = 0; i < roots.Length; i += 2)
            {
                var foot = (roots[i] + roots[i + 1]) * 0.5f;
                feet.Add(Vector2Int.RoundToInt(foot * 1000f));
                // Inside the field's diamond: 1 unit wide, 0.5 high, centre 0.2715 above the pivot.
                Assert.Less(Mathf.Abs(foot.x) / 0.5f + Mathf.Abs(foot.y - 0.2715f) / 0.25f, 1f, "the plant stands on the soil");
            }

            Assert.AreEqual(plants, feet.Count, "no two plants on the same spot");
        }

        [Test]
        public void SwayMaterial_UsesTheSameRootLine()
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(ProjectSetup.SwayMaterialPath);
            Assert.AreEqual(CropPlantSprites.RootLine, material.GetFloat("_Root"), 0.0001f);
        }

        [Test]
        public void FruitTrees_StandStill()
        {
            foreach (var id in new[] { "apple", "cherry" })
                Assert.IsFalse(AssetDatabase.LoadAssetAtPath<CropDefinition>($"Assets/_Game/Data/Crops/Crop_{id}.asset").SwaysAt(1f), id);
        }
    }
}
