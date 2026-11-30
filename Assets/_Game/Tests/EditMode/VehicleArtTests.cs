using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>v0.44.5: the vehicles on the roads (owner pictures, front and back), smaller than a cell.</summary>
    public sealed class VehicleArtTests
    {
        [TestCase("car", 52)]
        [TestCase("van", 56)]
        [TestCase("shop_van", 56)]
        [TestCase("ambulance", 56)]
        [TestCase("fire_engine", 64)]
        public void Vehicle_HasFrontAndBack_AtItsSize(string id, int widthPx)
        {
            foreach (var side in new[] { "front", "back" })
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/_Game/Art/Vehicles/PH_Vehicle_{id}_{side}.png");
                Assert.NotNull(sprite, $"{id} {side}");
                Assert.AreEqual(widthPx, sprite.rect.width * 128f / sprite.pixelsPerUnit, 2f, $"{id} {side}: width on screen (in 128 px per cell)");
                Assert.LessOrEqual(sprite.rect.width / sprite.pixelsPerUnit, 0.55f, "about half a road cell (1 unit) wide");
                Assert.AreEqual(0f, sprite.pivot.y, 0.5f, "pivot on the ground");
            }
        }
    }
}
