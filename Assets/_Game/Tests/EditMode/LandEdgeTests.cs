using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.21: the cliff wall round the land, with gaps where roads and the railway leave the map.</summary>
    public sealed class LandEdgeTests
    {
        [Test]
        public void Wall_IsTheRingJustOutsideTheLand()
        {
            var cells = LandEdge.WallCells(4, 3, null);
            Assert.AreEqual(2 * (4 + 2) + 2 * 3, cells.Count, "two long sides with corners, two short sides");
            foreach (var c in cells)
                Assert.IsTrue(c.X == -1 || c.Y == -1 || c.X == 4 || c.Y == 3, $"{c} is on the ring");
            Assert.AreEqual(cells.Count, cells.Distinct().Count(), "no cell twice");
        }

        [Test]
        public void Exits_LeaveAGap_WithAClearCellEitherSide()
        {
            var exit = LandEdge.ExitBeyond(new GridCoord(0, 11), 48, 48);
            Assert.AreEqual(new GridCoord(-1, 11), exit, "a road leaving at the left edge");
            var cells = LandEdge.WallCells(48, 48, new[] { exit });
            foreach (int y in new[] { 10, 11, 12 }) Assert.IsFalse(cells.Contains(new GridCoord(-1, y)), $"open at {y}");
            Assert.IsTrue(cells.Contains(new GridCoord(-1, 14)), "the wall goes on beyond the gap");
        }

        [Test]
        public void ExitBeyond_EachSide()
        {
            Assert.AreEqual(new GridCoord(5, -1), LandEdge.ExitBeyond(new GridCoord(5, 0), 48, 48));
            Assert.AreEqual(new GridCoord(48, 7), LandEdge.ExitBeyond(new GridCoord(47, 7), 48, 48));
            Assert.AreEqual(new GridCoord(8, 48), LandEdge.ExitBeyond(new GridCoord(8, 47), 48, 48), "the railway at the top-left edge");
        }
    }
}
