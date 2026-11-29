using NUnit.Framework;
using TownBuilder.Domain;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>v0.44.6: the main road is drawn as asphalt with kerbs, a dashed centre line and crossings at junctions.</summary>
    public sealed class AsphaltRoadTests
    {
        private static Color32 At(int mask, float u, float v)
        {
            var path = $"Assets/_Game/Art/Environment/Tiles/Roads/PH_Road_Road_{mask:00}.png";
            var tex = new Texture2D(2, 2);
            Assert.IsTrue(tex.LoadImage(System.IO.File.ReadAllBytes(path)), path);
            var c = tex.GetPixel((int)(u * tex.width), (int)(v * tex.height));
            Object.DestroyImmediate(tex);
            return c;
        }

        private static bool IsAsphalt(Color32 c) => c.r < 120 && c.g < 120 && c.b < 130 && c.a > 200;
        private static bool IsYellow(Color32 c) => c.r > 200 && c.g > 160 && c.b < 120;

        [Test]
        public void StraightRoad_HasAsphaltAndAYellowCentreLine()
        {
            int straight = RoadJoins.PlusX | RoadJoins.MinusX;
            Assert.IsTrue(IsAsphalt(At(straight, 0.5f, 0.75f)) || IsYellow(At(straight, 0.5f, 0.75f)));
            bool yellow = false;
            for (float t = 0.3f; t < 0.7f; t += 0.02f) yellow |= IsYellow(At(straight, t, t));
            Assert.IsTrue(yellow, "dashes along the road");
        }

        [Test]
        public void Junction_HasZebraCrossing_AndAllSixteenPiecesExist()
        {
            for (int m = 0; m < 16; m++)
                Assert.NotNull(AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/_Game/Art/Environment/Tiles/Roads/PH_Road_Road_{m:00}.png"), $"piece {m}");
            int cross = 15;
            bool white = false;
            for (float t = 0.6f; t < 0.95f; t += 0.01f)
            {
                var c = At(cross, t, 0.5f);
                white |= c.r > 220 && c.g > 220 && c.b > 220;
            }

            Assert.IsTrue(white, "zebra stripes towards a joining street");
        }
    }
}
