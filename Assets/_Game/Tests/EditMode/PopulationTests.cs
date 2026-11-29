using System.Collections.Generic;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>v0.44.0: town population = residents of the finished buildings.</summary>
    public sealed class PopulationTests
    {
        [Test]
        public void CountsResidentsOfFinishedBuildingsOnly()
        {
            var town = new Town(new GridRect(0, 0, 20, 20));
            town.TryAdd("hall", "town_hall", new GridCoord(0, 0), new GridCoord(3, 3), out _);
            town.TryAdd("home1", "cottage", new GridCoord(5, 5), new GridCoord(2, 2), out _);
            town.TryAdd("home2", "cottage", new GridCoord(8, 8), new GridCoord(2, 2), out _);
            town.TryAdd("mill", "bakery", new GridCoord(12, 12), new GridCoord(2, 2), out _);
            var residents = new Dictionary<string, int> { { "town_hall", 30 }, { "cottage", 20 } };
            int Of(string id) => residents.TryGetValue(id, out var n) ? n : 0;

            Assert.AreEqual(70, TownPopulation.Count(town.Buildings, Of));
            Assert.AreEqual(50, TownPopulation.Count(town.Buildings, Of, id => id != "home2"), "a home still being built doesn't count");
            Assert.AreEqual(0, TownPopulation.Count(new PlacedBuilding[0], Of));
        }

        [Test]
        public void Content_GivesHomesAndTheTownHallResidents()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(TownBuilder.EditorTools.ProjectSetup.ContentPath);
            Assert.IsTrue(content.TryGetBuilding("town_hall", out var hall));
            Assert.IsTrue(content.TryGetBuilding("cottage", out var cottage));
            Assert.IsTrue(content.TryGetBuilding("bakery", out var bakery));
            Assert.AreEqual(30, hall.Residents);
            Assert.AreEqual(20, cottage.Residents);
            Assert.AreEqual(0, bakery.Residents);
        }
    }
}
