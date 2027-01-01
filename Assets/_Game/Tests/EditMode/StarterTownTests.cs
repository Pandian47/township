using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using TownBuilder.EditorTools;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.5: a new town starts with one home (Cottage) and one Dairy Shed, on the starting land, clear of roads.
    /// New towns also start with one Feed Mill, placed the same way.</summary>
    public sealed class StarterTownTests
    {
        [TestCase("cottage")]
        [TestCase("dairy_shed")]
        [TestCase("feed_mill")]
        public void NewTown_HasOne(string id)
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
            Assert.AreEqual(1, content.StarterBuildings.Count(s => s.building != null && s.building.Id == id));
        }

        [Test]
        public void FeedMill_CannotBeRemoved_ButCanBeMoved()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
            Assert.IsTrue(content.TryGetBuilding("feed_mill", out var mill));
            Assert.IsFalse(mill.Removable, "the starting Feed Mill stays in the town");
            Assert.IsTrue(mill.Movable, "it can still be moved");
        }

        [Test]
        public void StarterBuildings_DoNotOverlap_AndHomeAndShedStandOnStarterLandOffTheRoad()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
            var used = new HashSet<Vector2Int>();
            foreach (var s in content.StarterBuildings.Where(s => s.building != null))
            {
                var size = s.building.FootprintSize;
                bool extra = s.building.Id == "cottage" || s.building.Id == "dairy_shed" || s.building.Id == "feed_mill";
                for (int x = 0; x < size.X; x++)
                for (int y = 0; y < size.Y; y++)
                {
                    var c = new Vector2Int(s.origin.x + x, s.origin.y + y);
                    Assert.IsTrue(used.Add(c), $"{s.building.Id} overlaps another starting building at {c}");
                    if (!extra) continue;
                    Assert.IsTrue(SceneBuilder.IsStarterLand(c.x, c.y, content), $"{s.building.Id} at {c} is outside the starting land");
                    Assert.IsFalse(SceneBuilder.IsStarterRoad(c.x, c.y, content), $"{s.building.Id} at {c} is on the road");
                }
            }
        }
    }
}
