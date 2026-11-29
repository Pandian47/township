using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>v0.44.5: the vehicles on the roads (owner pictures, front and back), smaller than a cell.</summary>
    public sealed class VehicleArtTests
    {
        [TestCase("car", 96)]
        [TestCase("van", 104)]
        [TestCase("shop_van", 104)]
        [TestCase("ambulance", 104)]
        [TestCase("fire_engine", 120)]
        public void Vehicle_HasFrontAndBack_AtItsSize(string id, int widthPx)
        {
            foreach (var side in new[] { "front", "back" })
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/_Game/Art/Vehicles/PH_Vehicle_{id}_{side}.png");
                Assert.NotNull(sprite, $"{id} {side}");
                Assert.AreEqual(widthPx, sprite.rect.width, 2f, $"{id} {side}: width on screen");
                Assert.Less(sprite.rect.width / sprite.pixelsPerUnit, 1f, "narrower than a cell (1 unit)");
                Assert.AreEqual(0f, sprite.pivot.y, 0.5f, "pivot on the ground");
            }
        }
    }
}
