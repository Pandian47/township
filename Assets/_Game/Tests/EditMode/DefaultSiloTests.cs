using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.54: the Silo is a default building like the Barn: one per town, not in the shop.</summary>
    public sealed class DefaultSiloTests
    {
        [Test]
        public void OldSaveWithSeveralSilos_KeepsOne_AndTheRestBecomeBarnSpace()
        {
            var save = NewGameFactory.Create(0, 100, 0);
            save.schemaVersion = 2;
            save.buildings.Add(new BuildingSaveData { instanceId = "s1", definitionId = "silo", x = 5, y = 6 });
            save.buildings.Add(new BuildingSaveData { instanceId = "s2", definitionId = "silo" });
            save.buildings.Add(new BuildingSaveData { instanceId = "s3", definitionId = "silo" });
            save.tasks.Add(new TaskSaveData { slot = 0, taskId = "guide_build_silo" });
            int others = save.buildings.Count - 3;

            Assert.AreEqual(MigrationStatus.Migrated, SaveMigrator.Migrate(save));
            Assert.AreEqual(SaveMigrator.CurrentVersion, save.schemaVersion);
            var silos = save.buildings.Where(b => b.definitionId == "silo").ToList();
            Assert.AreEqual(1, silos.Count, "one silo stays");
            Assert.AreEqual("s1", silos[0].instanceId, "the first one, where the player put it");
            Assert.AreEqual(others + 1, save.buildings.Count, "other buildings stay");
            Assert.AreEqual(2 * DefaultSilo.SpacePerSilo, save.player.keptSiloStorage);
            Assert.IsFalse(save.tasks.Any(t => t.taskId == "guide_build_silo"));
        }

        [Test]
        public void SaveWithOneOrNoSilo_GetsNoExtraSpace()
        {
            var save = NewGameFactory.Create(0, 100, 0);
            save.schemaVersion = 2;
            save.buildings.Add(new BuildingSaveData { instanceId = "s1", definitionId = "silo" });
            SaveMigrator.Migrate(save);
            Assert.AreEqual(0, save.player.keptSiloStorage);
            Assert.AreEqual(1, save.buildings.Count(b => b.definitionId == "silo"));
        }

        [Test]
        public void Content_SiloIsADefaultBuilding_LikeTheBarn()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>("Assets/_Game/ScriptableObjects/GameContent.asset");
            Assert.IsTrue(content.TryGetBuilding("silo", out var silo));
            Assert.IsFalse(silo.ShowInShop, "not in the Town shop");
            Assert.IsFalse(silo.Removable);
            Assert.AreEqual(1, silo.MaxCount);
            Assert.IsTrue(silo.Movable, "can still be moved");
            Assert.IsTrue(silo.IsSilo, "tapping it opens the Silo window");
            Assert.AreEqual(1, content.StarterBuildings.Count(s => s.building == silo), "every new town starts with one");
            Assert.IsFalse(content.Tasks.Any(t => t != null && t.Id == "guide_build_silo"), "no build-a-silo task");
            Assert.IsTrue(content.Tasks.All(t => t != null), "no missing tasks");
        }
    }
}
