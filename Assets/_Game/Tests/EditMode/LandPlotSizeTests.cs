using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.4: land plots of 3 × 3 cells (were 6 × 6), old saves converted, dashed plot outlines in edit mode.</summary>
    public sealed class LandPlotSizeTests
    {
        private static readonly GridRect Map = new GridRect(0, 0, 36, 36);

        [Test]
        public void Content_Uses3CellPlots_AndTheStartAreaStillCoversCells12To23()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(TownBuilder.EditorTools.ProjectSetup.ContentPath);
            Assert.AreEqual(3, content.LandPlotSize);
            var land = new LandPlots(Map, content.LandPlotSize, new PlotCoord(content.LandStartMin.x, content.LandStartMin.y),
                new PlotCoord(content.LandStartMax.x, content.LandStartMax.y));
            land.InitializeDefault(null);
            Assert.AreEqual(16, land.Owned.Count);
            Assert.IsTrue(land.IsCellUnlocked(new GridCoord(12, 12)));
            Assert.IsTrue(land.IsCellUnlocked(new GridCoord(23, 23)));
            Assert.IsFalse(land.IsCellUnlocked(new GridCoord(11, 12)));
            Assert.IsFalse(land.IsCellUnlocked(new GridCoord(24, 23)));
            Assert.Greater(content.LandTiers.Count, 1, "prices for several rings");
        }

        [Test]
        public void OldSixCellLand_BecomesExactlyTheSameGround()
        {
            var land = new LandPlots(Map, 3, new PlotCoord(4, 4), new PlotCoord(7, 7));
            var old = new[] { new PlotCoord(2, 2), new PlotCoord(3, 2), new PlotCoord(2, 3), new PlotCoord(3, 3), new PlotCoord(4, 2) };
            var converted = land.PlotsInside(old, 6);
            Assert.AreEqual(old.Length * 4, converted.Count, "each old plot is four new ones");
            land.Restore(converted);
            for (int x = 0; x < 36; x++)
            for (int y = 0; y < 36; y++)
            {
                bool wasOwned = old.Any(p => x / 6 == p.X && y / 6 == p.Y);
                Assert.AreEqual(wasOwned, land.IsCellUnlocked(new GridCoord(x, y)), $"cell {x},{y}");
            }
        }

        [Test]
        public void VersionOneSaves_AreMarkedAsSixCellPlots()
        {
            var save = NewGameFactory.Create(0, 100, 0);
            save.schemaVersion = 1;
            save.land.ownedPlots.Add("2_2");
            save.land.plotSize = 0;
            Assert.AreEqual(MigrationStatus.Migrated, SaveMigrator.Migrate(save));
            Assert.AreEqual(6, save.land.plotSize);
            Assert.AreEqual(SaveMigrator.CurrentVersion, save.schemaVersion);
        }

        [Test]
        public void PlotOutlines_DrawEveryBorderOnce()
        {
            Assert.AreEqual(1 | 2, LandController.EdgeMask(new GridCoord(0, 0), Map, 3), "map corner: both low sides");
            Assert.AreEqual(0, LandController.EdgeMask(new GridCoord(1, 1), Map, 3), "inside a plot: nothing");
            Assert.AreEqual(1, LandController.EdgeMask(new GridCoord(3, 4), Map, 3), "on a plot's -X border");
            Assert.AreEqual(2, LandController.EdgeMask(new GridCoord(4, 6), Map, 3), "on a plot's -Y border");
            Assert.AreEqual(4 | 8, LandController.EdgeMask(new GridCoord(35, 35), Map, 3), "far map corner closes the outline");
            // Only land not bought yet is outlined: here everything with x < 12 is locked.
            bool Locked(GridCoord c) => c.X < 12;
            Assert.AreEqual(1 | 2, LandController.EdgeMask(new GridCoord(3, 3), Map, 3, Locked), "locked plot: outlined");
            Assert.AreEqual(1, LandController.EdgeMask(new GridCoord(12, 4), Map, 3, Locked), "owned cell next to locked land: the shared border shows");
            Assert.AreEqual(0, LandController.EdgeMask(new GridCoord(15, 15), Map, 3, Locked), "owned land: no lines");
            Assert.AreEqual(0, LandController.EdgeMask(new GridCoord(35, 35), Map, 3, Locked), "owned map corner: no lines");
            var sprites = TownBuilder.EditorTools.GrassFieldArt.LoadPlotEdges();
            Assert.AreEqual(16, sprites.Length);
            Assert.IsTrue(sprites.Skip(1).All(s => s != null), "a picture for every edge combination");
        }
    }
}
