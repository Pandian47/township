using NUnit.Framework;
using TownBuilder.Domain;
using TownBuilder.EditorTools;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>
    /// v0.44.6: the main road is drawn as asphalt with kerbs, a dashed centre line and crossings at junctions.
    /// v0.45.31: double resolution, round dead ends and bends, rounded junction corners, slab pavements, manholes and drains,
    /// and walkers in the middle of the pavement.
    /// v0.45.62: owner's reference: no slab pavement; one thick raised curb on the grass, round at ends and bends
    /// ("pavement" below = the light curb top), grass showing past it.
    /// </summary>
    public sealed class AsphaltRoadTests
    {
        private const string Folder = "Assets/_Game/Art/Environment/Tiles/Roads";

        private static Color32 Pixel(string path, float u, float v)
        {
            var tex = new Texture2D(2, 2);
            Assert.IsTrue(tex.LoadImage(System.IO.File.ReadAllBytes(path)), path);
            var c = tex.GetPixel((int)(u * tex.width), (int)(v * tex.height));
            Object.DestroyImmediate(tex);
            return c;
        }

        private static Color32 At(int mask, float u, float v) => Pixel($"{Folder}/PH_Road_Road_{mask:00}.png", u, v);

        /// <summary>A point given in the cell's grid units (a along X, b along Y, -1..1), as in RoadTileBuilder.</summary>
        private static Color32 AtGrid(int mask, float a, float b) => At(mask, ((a - b) * 0.5f + 1f) * 0.5f, ((a + b) * 0.5f + 1f) * 0.5f);

        private static bool IsAsphalt(Color32 c) => c.r < 120 && c.g < 120 && c.b < 130 && c.a > 200;
        private static bool IsYellow(Color32 c) => c.r > 200 && c.g > 160 && c.b < 120;
        private static bool IsPavement(Color32 c) => c.r > 150 && c.g > 150 && c.b > 140 && !IsYellow(c) && c.a > 200;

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
                Assert.NotNull(AssetDatabase.LoadAssetAtPath<Sprite>($"{Folder}/PH_Road_Road_{m:00}.png"), $"piece {m}");
            bool white = false;
            for (float a = 0.68f; a < 0.97f; a += 0.01f)
            {
                var c = AtGrid(15, a, 0f);
                white |= c.r > 220 && c.g > 220 && c.b > 220;
            }

            Assert.IsTrue(white, "zebra stripes towards a joining street");
        }

        [Test]
        public void Pieces_AreDoubleResolution()
        {
            var tex = new Texture2D(2, 2);
            tex.LoadImage(System.IO.File.ReadAllBytes($"{Folder}/PH_Road_Road_05.png"));
            Assert.AreEqual(RoadTileBuilder.AsphaltTileWidth, tex.width);
            Object.DestroyImmediate(tex);
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"{Folder}/PH_Road_Road_05.png");
            Assert.AreEqual(1f, sprite.bounds.size.x, 0.01f, "still one cell wide in the world");
        }

        [Test]
        public void DeadEnd_HasARoundedEnd()
        {
            int deadEnd = RoadJoins.PlusX;
            Assert.IsTrue(IsAsphalt(AtGrid(deadEnd, -0.5f, 0f)), "road reaches past the middle");
            Assert.IsTrue(IsPavement(AtGrid(deadEnd, -0.66f, -0.66f)), "the end's corners are rounded off (pavement)");
            Assert.IsTrue(IsPavement(AtGrid(deadEnd, -0.66f, 0.66f)), "both corners");
            Assert.Less(AtGrid(deadEnd, -0.9f, -0.9f).a, 40, "past the round end: grass");
        }

        [Test]
        public void Bend_IsRoundOnBothSides()
        {
            int bend = RoadJoins.PlusX | RoadJoins.PlusY;
            Assert.IsTrue(IsAsphalt(AtGrid(bend, 0f, 0f)) || IsYellow(AtGrid(bend, 0f, 0f)), "road through the middle");
            Assert.Less(AtGrid(bend, -0.9f, -0.9f).a, 40, "rounded outer corner: grass past the curb");
            Assert.IsTrue(IsPavement(AtGrid(bend, -0.8f, -0.2f)), "the curb runs along the outer side");
            Assert.IsTrue(IsPavement(AtGrid(bend, 0.9f, 0.9f)), "pavement in the inner corner");
            Assert.IsTrue(IsAsphalt(AtGrid(bend, 0.95f, 0f)) || IsYellow(AtGrid(bend, 0.95f, 0f)), "joins the +X street");
        }

        [Test]
        public void Crossroads_HasRoundedPavementCorners()
        {
            Assert.IsTrue(IsPavement(AtGrid(15, 0.85f, 0.85f)), "corner pavement");
            Assert.Less(AtGrid(15, 0.66f, 0.66f).r, 140, "the corner is rounded, so the road reaches in here");
        }

        [Test]
        public void StraightPieces_HaveManholeAndDrainLookAlikes()
        {
            foreach (int mask in new[] { RoadJoins.PlusX | RoadJoins.MinusX, RoadJoins.PlusY | RoadJoins.MinusY })
            {
                Assert.IsTrue(RoadTileBuilder.HasDetails(mask));
                for (int d = 1; d <= JoinedRoadTile.DetailsPerPiece; d++)
                    Assert.NotNull(AssetDatabase.LoadAssetAtPath<Sprite>(RoadTileBuilder.DetailPath(mask, d)), $"piece {mask} detail {d}");
            }

            var tile = AssetDatabase.LoadAssetAtPath<JoinedRoadTile>(RoadTileBuilder.TilePath(TownBuilder.Domain.Terrain.Road));
            Assert.NotNull(tile);
            int straight = RoadJoins.PlusX | RoadJoins.MinusX, shown = 0;
            for (int x = 0; x < 20; x++)
                if (tile.SpriteAt(straight, new Vector3Int(x, 3, 0)) != tile.SpriteFor(straight)) shown++;
            Assert.That(shown, Is.InRange(1, 15), "some cells of a long road show a detail, most are plain");
        }

        [Test]
        public void Walkers_WalkOnThePavement()
        {
            float units = RoadTileBuilder.PavementWalkCells * 2f; // cells -> tile units
            Assert.Greater(units, RoadTileBuilder.RoadHalf + RoadTileBuilder.CurbWidth, "off the curb");
            Assert.Less(units, 1f, "inside the cell");
            int straight = RoadJoins.PlusX | RoadJoins.MinusX;
            Assert.IsTrue(IsPavement(AtGrid(straight, 0.1f, units)), "walkers' line is pavement");
            Assert.IsTrue(IsPavement(AtGrid(straight, 0.1f, -units)), "both sides");

            var go = new GameObject("StreetLifeTest");
            try
            {
                var so = new SerializedObject(go.AddComponent<StreetLife>());
                Assert.AreEqual(RoadTileBuilder.PavementWalkCells, so.FindProperty("sidewalkOffset").floatValue, 0.001f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void Variant_IsFixedPerCellAndSpread()
        {
            var counts = new int[3];
            for (int x = -20; x < 20; x++)
            for (int y = -20; y < 20; y++)
            {
                int v = RoadJoins.Variant(new GridCoord(x, y), 2);
                Assert.AreEqual(v, RoadJoins.Variant(new GridCoord(x, y), 2));
                counts[v]++;
            }

            Assert.Greater(counts[0], 900, "most cells plain");
            Assert.That(counts[1], Is.InRange(200, 450));
            Assert.That(counts[2], Is.InRange(200, 450));
            Assert.AreEqual(0, RoadJoins.Variant(new GridCoord(4, 7), 0));
        }
    }
}
