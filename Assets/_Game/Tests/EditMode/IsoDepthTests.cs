using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.6: walkers beside a building are drawn in front of it when they really stand in front.</summary>
    public sealed class IsoDepthTests
    {
        // The starting Cottage: cells 13..14 by 17..18, a picture about 2 cells tall; the main street runs along row 16, in front of it.
        private static readonly GridRect CottageCells = new GridRect(13, 17, 2, 2);
        private static readonly DepthShape Cottage = DepthShape.WithHeight(CottageCells, 8);

        [Test]
        public void OnTheStreet_InFrontOfTheHome_IsDrawnOverIt()
        {
            // Higher on screen than the home's front corner (x + y = 31 > 30), so the plain sort hid the walker behind it.
            Assert.IsTrue(IsoDepth.InFront(14.5, 16.5, CottageCells));
            Assert.IsTrue(IsoDepth.MayOverlap(14.5, 16.5, Cottage));
            Assert.AreEqual(1, IsoDepth.OrderAmong(14.5, 16.5, new[] { Cottage }));
        }

        [Test]
        public void BehindTheHome_KeepsTheNormalSort()
        {
            Assert.IsTrue(IsoDepth.Behind(14.5, 19.5, CottageCells), "farther along Y");
            Assert.IsTrue(IsoDepth.Behind(15.5, 18.0, CottageCells), "farther along X");
            Assert.AreEqual(0, IsoDepth.OrderAmong(14.5, 19.5, new[] { Cottage }));
        }

        [Test]
        public void Beside_OrInTheOpen()
        {
            Assert.IsTrue(IsoDepth.InFront(12.5, 19.5, CottageCells), "to the left side: nearer along X");
            Assert.IsTrue(IsoDepth.InFront(15.5, 16.5, CottageCells), "to the right side: nearer along Y");
            Assert.AreEqual(0, IsoDepth.OrderAmong(30.5, 30.5, new[] { Cottage }), "far away: normal sort");
        }

        [Test]
        public void InFrontOfOne_ButBehindAnother_KeepsTheNormalSort()
        {
            // A shed the walker stands behind (farther along X), close enough for its picture to cover them.
            var shed = DepthShape.WithHeight(new GridRect(12, 15, 2, 2), 8);
            Assert.IsTrue(IsoDepth.Behind(14.5, 16.5, shed.Footprint));
            Assert.AreEqual(0, IsoDepth.OrderAmong(14.5, 16.5, new[] { Cottage, shed }));
        }

        [Test]
        public void SortUp_InFrontOfTheField_ButStillBehindTheShedAcrossTheRoad()
        {
            // The owner's screenshot: a walker on the field side of the street (row 16.86), a field just behind (row 17), the
            // Dairy Shed across the road in front (21..23 by 13..15, front corner 34).
            var field = DepthShape.WithHeight(new GridRect(22, 17, 1, 1), 3);
            var shed = DepthShape.WithHeight(new GridRect(21, 13, 2, 2), 9);
            double up = IsoDepth.SortUp(22.4, 16.86, new[] { field, shed });
            Assert.Less(up, 39, "below the field's front corner (22 + 17): drawn over the field");
            Assert.Greater(up, 34, "above the shed's front corner: the shed is still drawn over the walker");
            Assert.AreEqual(0, IsoDepth.OrderAmong(22.4, 16.86, new[] { field, shed }), "the old on-top switch could not do both");
            Assert.AreEqual(22.4 + 16.86, IsoDepth.SortUp(22.4, 16.86, new DepthShape[0]), 1e-9, "in the open: their own height");
        }

        [Test]
        public void ALowPictureFarBelow_DoesNotCount()
        {
            // The mountain (8..11 by 10..13): the walker on the street is behind it along X, but far above its picture's top.
            var mountain = DepthShape.WithHeight(new GridRect(8, 10, 3, 3), 9);
            Assert.IsFalse(IsoDepth.MayOverlap(14.5, 16.5, mountain), "x + y = 31 is above the mountain's top (18 + 9 = 27)");
            Assert.AreEqual(1, IsoDepth.OrderAmong(14.5, 16.5, new[] { Cottage, mountain }));
        }
    }
}
