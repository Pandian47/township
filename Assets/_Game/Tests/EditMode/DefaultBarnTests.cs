using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>The Barn is a default building (v0.42.0): in every town, one only, not sold, not removable, opens the Barn window.</summary>
    public sealed class DefaultBarnTests
    {
        private const string ContentPath = "Assets/_Game/ScriptableObjects/GameContent.asset";
        private GameContent _content;

        [SetUp]
        public void SetUp()
        {
            _content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            Assert.NotNull(_content, "Run Greenly > Setup > Run Full Setup");
        }

        [Test]
        public void Content_BarnIsDefault_NotInTheShop_NotRemovable_OneOnly_OpensTheBarnWindow()
        {
            Assert.IsTrue(_content.TryGetBuilding("barn", out var barn));
            Assert.IsFalse(barn.ShowInShop);
            Assert.IsFalse(barn.Removable);
            Assert.AreEqual(1, barn.MaxCount);
            Assert.IsTrue(barn.Movable);
            Assert.IsTrue(barn.OpensBarn);
            Assert.Greater(barn.StorageCapacityBonus, 0, "it still holds the harvest");
            Assert.AreEqual(1, _content.StarterBuildings.Count(s => s.building == barn), "every new town starts with it");
        }

        [Test]
        public void OnlyTheBarn_OpensTheBarnWindow_AndOnlyTheSiloIsASilo()
        {
            Assert.AreEqual(new[] { "barn" }, _content.Buildings.Where(b => b != null && b.OpensBarn).Select(b => b.Id).ToArray());
            Assert.AreEqual(new[] { "silo" }, _content.Buildings.Where(b => b != null && b.IsSilo).Select(b => b.Id).ToArray());
        }

        [Test]
        public void OldSave_WithoutABarn_GetsOne_OnItsStartingSpot_OrTheNearestFreeOne()
        {
            _content.TryGetBuilding("barn", out var barn);
            var starter = _content.StarterBuildings.Single(s => s.building == barn);
            var spot = new GridCoord(starter.origin.x, starter.origin.y);

            var town = new Town(new GridRect(0, 0, 36, 36));
            TownSaveMapper.EnsureFixedBuildings(town, _content, new List<string>());
            Assert.AreEqual(1, town.CountOf("barn"), "added");
            Assert.AreEqual(spot, town.Buildings.Single(b => b.DefinitionId == "barn").Origin, "on its starting spot");

            // Run again (every load does): still one.
            TownSaveMapper.EnsureFixedBuildings(town, _content, new List<string>());
            Assert.AreEqual(1, town.CountOf("barn"));

            // Something stands on the spot: the Barn goes to the nearest free place instead of being lost.
            var crowded = new Town(new GridRect(0, 0, 36, 36));
            Assert.AreEqual(PlacementResult.Valid, crowded.TryAdd("blocker", "cottage", spot, new GridCoord(2, 2), out _));
            var warnings = new List<string>();
            TownSaveMapper.EnsureFixedBuildings(crowded, _content, warnings);
            Assert.AreEqual(1, crowded.CountOf("barn"));
            Assert.AreNotEqual(spot, crowded.Buildings.Single(b => b.DefinitionId == "barn").Origin);
        }

        [Test]
        public void OldSave_WhereThePlayerBuiltABarn_KeepsItWhereItIs_AndGetsNoSecondOne()
        {
            _content.TryGetBuilding("barn", out var barn);
            var town = new Town(new GridRect(0, 0, 36, 36));
            Assert.AreEqual(PlacementResult.Valid, town.TryAdd("mine", "barn", new GridCoord(20, 5), barn.FootprintSize, out _));
            TownSaveMapper.EnsureFixedBuildings(town, _content, new List<string>());
            Assert.AreEqual(1, town.CountOf("barn"));
            Assert.AreEqual(new GridCoord(20, 5), town.Buildings.Single(b => b.DefinitionId == "barn").Origin);
        }
    }
}
