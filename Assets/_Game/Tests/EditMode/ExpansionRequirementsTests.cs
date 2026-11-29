using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>v0.44.3: land prices by level (our own table), frozen per plot when first offered, saved.</summary>
    public sealed class ExpansionRequirementsTests
    {
        private static readonly ExpansionTable Table = new ExpansionTable(new[]
        {
            new ExpansionRow(3, new ExpansionRequirement(40, 30, 0, 0, 0)),
            new ExpansionRow(13, new ExpansionRequirement(540, 130, 2, 1, 0)),
        }, 3);

        [Test]
        public void Table_InterpolatesAndRounds_ClampsAtTheEnds()
        {
            Assert.AreEqual(new ExpansionRequirement(40, 30, 0, 0, 0), Table.For(1), "below the first row");
            Assert.AreEqual(new ExpansionRequirement(290, 80, 1, 1, 0), Table.For(8), "halfway (0.5 shovels rounds up)");
            Assert.AreEqual(new ExpansionRequirement(540, 130, 2, 1, 0), Table.For(99), "above the last row");
            Assert.AreEqual(3, Table.UnlockLevel);
        }

        [Test]
        public void Content_TableStartsCheap_AndGrows()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(TownBuilder.EditorTools.ProjectSetup.ContentPath);
            var table = content.LandExpansion.ToTable();
            var first = table.For(table.UnlockLevel);
            Assert.AreEqual(0, first.Axes + first.Shovels + first.Saws, "coins only at first");
            Assert.LessOrEqual(first.Population, 30, "a new town (Town Hall: 30) can buy its first plots");
            long lastCoins = 0;
            int lastPeople = 0, lastTools = 0;
            foreach (var row in table.Rows)
            {
                var r = row.Requirement;
                Assert.GreaterOrEqual(r.Coins, lastCoins);
                Assert.GreaterOrEqual(r.Population, lastPeople);
                Assert.GreaterOrEqual(r.Axes + r.Shovels + r.Saws, lastTools);
                lastCoins = r.Coins;
                lastPeople = r.Population;
                lastTools = r.Axes + r.Shovels + r.Saws;
            }

            Assert.Greater(lastTools, 0, "tools are needed later on");
        }

        [Test]
        public void Offers_AreFrozen_AndGoneOnceBought()
        {
            var land = new LandPlots(new GridRect(0, 0, 36, 36), 3, new PlotCoord(4, 4), new PlotCoord(7, 7));
            land.InitializeDefault(null);
            int level = 3;
            land.AssignOffers(_ => Table.For(level));
            var plot = land.PlotsForSale().First();
            Assert.IsTrue(land.TryGetOffer(plot, out var price));
            level = 13;
            Assert.AreEqual(0, land.AssignOffers(_ => Table.For(level)), "already priced");
            land.TryGetOffer(plot, out var again);
            Assert.AreEqual(price, again, "levelling up does not change it");

            Assert.IsTrue(land.BuyWithClearing(plot, new LandClearing(plot, PlotDifficulty.Easy, 13, 1, 0)));
            Assert.IsFalse(land.TryGetOffer(plot, out _));
            Assert.AreEqual(1, land.Expansions);
            Assert.Greater(land.AssignOffers(_ => Table.For(level)), 0, "plots newly for sale get the price of the day");
        }

        [Test]
        public void Offers_AndExpansions_SurviveSaveAndLoad()
        {
            var land = new LandPlots(new GridRect(0, 0, 36, 36), 3, new PlotCoord(4, 4), new PlotCoord(7, 7));
            land.InitializeDefault(null);
            land.AssignOffers(_ => new ExpansionRequirement(123, 45, 1, 2, 3));
            var plot = land.PlotsForSale().First();
            land.BuyWithClearing(plot, new LandClearing(plot, PlotDifficulty.Easy, 3, 1, 0));
            var save = NewGameFactory.Create(0, 0, 0);
            TownSaveMapper.WriteLand(save, land);

            var loaded = new LandPlots(new GridRect(0, 0, 36, 36), 3, new PlotCoord(4, 4), new PlotCoord(7, 7));
            TownSaveMapper.LoadLand(save, new Town(new GridRect(0, 0, 36, 36)), loaded);
            Assert.AreEqual(1, loaded.Expansions);
            Assert.AreEqual(land.Offers.Count, loaded.Offers.Count);
            var other = land.Offers.Keys.First();
            Assert.IsTrue(loaded.TryGetOffer(other, out var r));
            Assert.AreEqual(new ExpansionRequirement(123, 45, 1, 2, 3), r);
        }
    }
}
