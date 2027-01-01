using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.61: developer mode: a walker dropped with the mouse lands on the nearest road.</summary>
    public sealed class WalkerDropTests
    {
        // A street along X (y = 5, x = 2..6) with a side street going up from (4, 5).
        private static readonly GridCoord[] Roads =
        {
            new GridCoord(2, 5), new GridCoord(3, 5), new GridCoord(4, 5), new GridCoord(5, 5), new GridCoord(6, 5),
            new GridCoord(4, 6), new GridCoord(4, 7),
        };

        [Test]
        public void TryNearestRoad_PicksTheClosestCellCentre()
        {
            Assert.IsTrue(WalkerDrop.TryNearestRoad(Roads, 5.5, 5.5, out var onRoad));
            Assert.AreEqual(new GridCoord(5, 5), onRoad, "dropped on a road cell: that cell");

            Assert.IsTrue(WalkerDrop.TryNearestRoad(Roads, 9.2, 5.4, out var pastTheEnd));
            Assert.AreEqual(new GridCoord(6, 5), pastTheEnd, "past the end of the street: its last cell");

            Assert.IsTrue(WalkerDrop.TryNearestRoad(Roads, 4.6, 9.0, out var upTheSide));
            Assert.AreEqual(new GridCoord(4, 7), upTheSide, "off the side street: its nearest cell");
        }

        [Test]
        public void TryNearestRoad_NoRoads_False()
        {
            Assert.IsFalse(WalkerDrop.TryNearestRoad(new GridCoord[0], 1, 1, out _));
            Assert.IsFalse(WalkerDrop.TryNearestRoad(null, 1, 1, out _));
        }

        [Test]
        public void Place_HeadsTheWayThePointLeans()
        {
            var neighbours = new[] { new GridCoord(3, 5), new GridCoord(5, 5) };
            var east = WalkerDrop.Place(new GridCoord(4, 5), neighbours, 4.8, 5.5);
            Assert.AreEqual(new GridCoord(4, 5), east.From);
            Assert.AreEqual(new GridCoord(5, 5), east.To, "towards +X");
            Assert.AreEqual(0.3, east.T, 1e-9, "as far along as the drop point");

            var west = WalkerDrop.Place(new GridCoord(4, 5), neighbours, 4.1, 5.5);
            Assert.AreEqual(new GridCoord(3, 5), west.To, "towards -X");
            Assert.AreEqual(0.4, west.T, 1e-9);
        }

        [Test]
        public void Place_SideFollowsThePavementThePointIsOn()
        {
            var neighbours = new[] { new GridCoord(5, 5) };
            // Walking +X: the right-hand side is -Y (StreetLife.Place: AxisY * -dx).
            Assert.AreEqual(1, WalkerDrop.Place(new GridCoord(4, 5), neighbours, 4.7, 5.2).Side, "-Y side: right-hand pavement");
            Assert.AreEqual(-1, WalkerDrop.Place(new GridCoord(4, 5), neighbours, 4.7, 5.8).Side, "+Y side: left-hand pavement");
            Assert.AreEqual(1, WalkerDrop.Place(new GridCoord(4, 5), neighbours, 4.7, 5.5).Side, "on the line: right-hand");

            // Walking +Y: the right-hand side is +X (AxisX * dy).
            var up = new[] { new GridCoord(4, 6) };
            Assert.AreEqual(1, WalkerDrop.Place(new GridCoord(4, 5), up, 4.8, 5.6).Side);
            Assert.AreEqual(-1, WalkerDrop.Place(new GridCoord(4, 5), up, 4.2, 5.6).Side);
        }

        [Test]
        public void Place_TIsClampedToTheCell()
        {
            var far = WalkerDrop.Place(new GridCoord(4, 5), new[] { new GridCoord(5, 5) }, 7.0, 5.5);
            Assert.AreEqual(WalkerDrop.MaxT, far.T, 1e-9, "never past the next cell");
            var behind = WalkerDrop.Place(new GridCoord(4, 5), new[] { new GridCoord(5, 5) }, 3.0, 5.5);
            Assert.AreEqual(0.0, behind.T, 1e-9, "behind the only way on: from the centre");
        }

        [Test]
        public void Place_LoneCell_StandsOnItsCentre()
        {
            var spot = WalkerDrop.Place(new GridCoord(4, 5), new GridCoord[0], 4.9, 5.1);
            Assert.AreEqual(new GridCoord(4, 5), spot.From);
            Assert.AreEqual(new GridCoord(4, 5), spot.To);
            Assert.AreEqual(0.0, spot.T, 1e-9);
        }
    }
}
