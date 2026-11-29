using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>v0.44.1: the railway side (station, mountain, tracks) is fixed scenery: never for sale.</summary>
    public sealed class ReservedLandTests
    {
        [Test]
        public void ReservedPlots_AreNeverForSale_OthersStillAre()
        {
            var land = new LandPlots(new GridRect(0, 0, 36, 36), 3, new PlotCoord(4, 4), new PlotCoord(7, 7));
            land.InitializeDefault(null);
            Assert.IsTrue(land.IsForSale(new PlotCoord(3, 5)), "west of the start, before reserving");
            land.SetReserved(new[] { new GridRect(0, 0, 4, 12) });
            Assert.IsFalse(land.IsForSale(new PlotCoord(3, 5)));
            Assert.IsTrue(land.IsReserved(new PlotCoord(0, 11)));
            Assert.IsFalse(land.IsReserved(new PlotCoord(4, 3)));
            Assert.IsTrue(land.IsForSale(new PlotCoord(8, 5)), "east of the start: still for sale");
            Assert.IsFalse(land.PlotsForSale().Any(p => p.X < 4));
            Assert.IsFalse(land.BuyWithClearing(new PlotCoord(3, 5), new LandClearing(new PlotCoord(3, 5), PlotDifficulty.Easy, 1, 1, 0)));
            Assert.AreEqual(PlotState.Locked, land.StateOf(new PlotCoord(3, 5), 0));
        }

        [Test]
        public void Content_ReservesTheRailwaySide()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(TownBuilder.EditorTools.ProjectSetup.ContentPath);
            var land = new LandPlots(new GridRect(0, 0, 36, 36), content.LandPlotSize, new PlotCoord(content.LandStartMin.x, content.LandStartMin.y),
                new PlotCoord(content.LandStartMax.x, content.LandStartMax.y));
            land.SetReserved(content.LandReservedAreas());
            // The station (cells 10-11, 18-20) and the mountain (cells 8-10, 10-12) stand on reserved plots.
            Assert.IsTrue(land.IsReserved(land.PlotOf(new GridCoord(10, 18))), "station");
            Assert.IsTrue(land.IsReserved(land.PlotOf(new GridCoord(9, 11))), "mountain");
            Assert.IsTrue(land.IsReserved(land.PlotOf(new GridCoord(13, 30))), "left of the north road");
            Assert.IsFalse(land.IsReserved(land.PlotOf(new GridCoord(26, 18))), "east side stays buyable");
        }
    }
}
