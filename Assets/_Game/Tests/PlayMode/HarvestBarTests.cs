using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.37: ripe fields and fruit trees are harvested by dragging the sickle over them; a tap only shows the sickle.</summary>
    public sealed class HarvestBarTests
    {
        private string _saveDir;
        private TownSceneController _scene;
        private TownBuildingController _views;
        private FieldPanel _panel;
        private CropDefinition _wheat;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderHarvestBarTests", System.Guid.NewGuid().ToString("N"));
            GameRoot.SaveDirectoryOverride = _saveDir;
            GameRoot.ClockOverride = new ManualClock(1_700_000_000_000);
        }

        [TearDown]
        public void TearDown()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            GameRoot.SaveDirectoryOverride = null;
            GameRoot.ClockOverride = null;
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }

        [UnityTest]
        public IEnumerator Tap_ShowsTheSickle_AndDoesNotHarvest()
        {
            yield return LoadTown();
            string field = StarterField();
            Ripen(field);

            _scene.Placement.TapAt(ScreenOf(field));
            yield return null;
            Assert.AreEqual(PlotStage.Ready, _scene.Farming.GetStage(field), "a tap does not harvest any more");
            Assert.AreEqual(0, _scene.Inventory.Count("wheat"));
            Assert.AreEqual(field, _panel.PlotId, "it selects the field");
            Assert.IsTrue(_panel.Harvest.gameObject.activeInHierarchy, "and shows the sickle");
            Assert.IsFalse(_panel.Crops.gameObject.activeSelf, "not the crop bar");
            Assert.IsFalse(_panel.transform.Find("Root").gameObject.activeSelf, "nor the progress panel");
        }

        [UnityTest]
        public IEnumerator DraggingTheSickle_HarvestsEveryRipeFieldItPasses_AndSkipsTheRest()
        {
            yield return LoadTown();
            var fields = VisibleFields(3);
            string first = fields[0], second = fields[1], growing = fields[2];
            yield return null;
            Ripen(first);
            Ripen(second);
            Assert.AreEqual(PlantResult.Planted, _scene.Farming.Plant(growing, _wheat));

            _scene.Placement.SelectBuilding(first);
            yield return null;
            var bar = _panel.Harvest;
            long xp = _scene.Progress.Xp;

            // Letting go over the bar harvests nothing and keeps the bar.
            var e = Begin(bar);
            Assert.IsTrue(bar.IsDragging);
            Assert.IsTrue(bar.CanHarvestAt(ScreenOf(second)));
            Assert.IsFalse(bar.CanHarvestAt(ScreenOf(growing)));
            bar.OnEndDrag(e);
            yield return null;
            Assert.IsFalse(bar.IsDragging);
            Assert.IsTrue(bar.gameObject.activeSelf, "the bar stays when nothing was harvested");
            Assert.AreEqual(0, _scene.Inventory.Count("wheat"));

            // One stroke over all three fields and back to the first, which is empty by then.
            e = Begin(bar);
            Move(bar, e, ScreenOf(first));
            Assert.AreEqual(PlotStage.Empty, _scene.Farming.GetStage(first), "harvested as soon as the finger passes over it");
            yield return null;
            Assert.IsTrue(bar.IsDragging && bar.gameObject.activeSelf, "the sickle stays in the hand");
            Assert.IsFalse(bar.CanHarvestAt(ScreenOf(first)), "an empty field has nothing to harvest");
            Move(bar, e, ScreenOf(growing));
            Move(bar, e, ScreenOf(second));
            Move(bar, e, ScreenOf(first));
            bar.OnEndDrag(e);
            Assert.AreEqual(PlotStage.Empty, _scene.Farming.GetStage(second));
            Assert.AreEqual(PlotStage.Growing, _scene.Farming.GetStage(growing), "an unripe field is left alone");
            Assert.AreEqual(2 * _wheat.HarvestYield, _scene.Inventory.Count("wheat"), "two fields in the barn");
            Assert.AreNotEqual(xp, _scene.Progress.Xp, "with XP");
            yield return null;
            Assert.IsFalse(bar.gameObject.activeSelf, "the bar goes away when the finger lifts");
            Assert.AreEqual(PlacementSystem.Mode.Idle, _scene.Placement.CurrentMode);
        }

        [UnityTest]
        public IEnumerator FullBarn_StopsTheStroke_WithOneMessage()
        {
            yield return LoadTown();
            var fields = VisibleFields(2);
            string first = fields[0], second = fields[1];
            yield return null;
            Ripen(first);
            Ripen(second);
            _scene.Inventory.TryAdd("corn", _scene.Inventory.SiloFreeSpace); // v0.45.55: crops fill the silo
            int messages = 0;
            _scene.Farming.Notification += m => { if (m.Contains("Silo is full")) messages++; };

            _scene.Placement.SelectBuilding(first);
            yield return null;
            var e = Begin(_panel.Harvest);
            Move(_panel.Harvest, e, ScreenOf(first));
            Move(_panel.Harvest, e, ScreenOf(second));
            _panel.Harvest.OnEndDrag(e);
            Assert.AreEqual(1, messages, "one message, not one per field");
            Assert.AreEqual(PlotStage.Ready, _scene.Farming.GetStage(first), "the crops stay on the fields");
            Assert.AreEqual(PlotStage.Ready, _scene.Farming.GetStage(second));
        }

        [UnityTest]
        public IEnumerator FruitTree_IsPickedOncePerStroke_AndRegrows()
        {
            yield return LoadTown();
            _scene.Progress.AddXp(10_000);
            string tree = NewBuilding("apple_tree");
            yield return null;
            GameRoot.Current.Context.Content.TryGetCrop("apple", out var apple);
            Assert.IsTrue(_scene.Farming.FinishNow(tree));

            _scene.Placement.SelectBuilding(tree);
            yield return null;
            Assert.IsTrue(_panel.Harvest.gameObject.activeInHierarchy);
            var e = Begin(_panel.Harvest);
            Move(_panel.Harvest, e, ScreenOf(tree));
            _panel.Harvest.OnEndDrag(e);
            Assert.AreEqual(apple.HarvestYield, _scene.Inventory.Count("apple"));
            Assert.AreEqual(PlotStage.Growing, _scene.Farming.GetStage(tree), "it grows again straight away");
        }

        // ------------------------------------------------------------------ helpers

        private IEnumerator LoadTown()
        {
            SceneManager.LoadScene(SceneNames.Town);
            yield return null;
            float timeout = Time.realtimeSinceStartup + 5f;
            while (Object.FindAnyObjectByType<TownSceneController>() is not { IsReady: true } && Time.realtimeSinceStartup < timeout) yield return null;
            _scene = Object.FindAnyObjectByType<TownSceneController>();
            _views = Object.FindAnyObjectByType<TownBuildingController>();
            _panel = Object.FindAnyObjectByType<FieldPanel>(FindObjectsInactive.Include);
            GameRoot.Current.Context.Content.TryGetCrop("wheat", out _wheat);
            _scene.Wallet.AddCoins(10_000);
        }

        private string StarterField() => _scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;

        private string NewBuilding(string definitionId)
        {
            var before = _scene.Town.Buildings.Select(b => b.InstanceId).ToList();
            GameRoot.Current.Context.Content.TryGetBuilding(definitionId, out var def);
            Assert.IsTrue(_scene.Placement.BeginPlacement(def), definitionId);
            Assert.IsTrue(_scene.Placement.Confirm(), definitionId);
            return _scene.Town.Buildings.First(b => b.DefinitionId == definitionId && !before.Contains(b.InstanceId)).InstanceId;
        }

        private void Ripen(string field)
        {
            Assert.AreEqual(PlantResult.Planted, _scene.Farming.Plant(field, _wheat));
            Assert.IsTrue(_scene.Farming.FinishNow(field));
        }

        /// <summary>Empty fields that no other building hides from the finger; builds more until there are enough.</summary>
        private List<string> VisibleFields(int count)
        {
            var found = _scene.Town.Buildings.Where(b => b.DefinitionId == "field").Select(b => b.InstanceId).Where(id => IsVisible(id, out _)).ToList();
            for (int i = 0; i < 8 && found.Count < count; i++)
            {
                string id = NewBuilding("field");
                if (IsVisible(id, out _)) found.Add(id);
            }

            Assert.GreaterOrEqual(found.Count, count, "enough fields the finger can reach");
            return found;
        }

        private bool IsVisible(string id, out Vector2 point)
        {
            Assert.IsTrue(_views.TryGetView(id, out var view));
            point = Camera.main.WorldToScreenPoint(view.Anchor + new Vector3(0f, 0.25f, 0f)); // the middle: lower down is the edge shared with the field in front
            return _scene.Placement.TryPickBuildingAt(point, out var picked) && picked.InstanceId == id;
        }

        private Vector2 ScreenOf(string id)
        {
            bool visible = IsVisible(id, out var point);
            _scene.Placement.TryPickBuildingAt(point, out var hit);
            _views.TryGetView(id, out var view);
            Assert.IsTrue(visible, $"the test point {point} (field at {view.Anchor}, camera {Camera.main.transform.position}) hits {(hit != null ? $"{hit.DefinitionId} at {hit.Origin}" : "nothing")}");
            return point;
        }

        private static PointerEventData Begin(HarvestBar bar)
        {
            Vector2 from = RectTransformUtility.WorldToScreenPoint(null, bar.transform.position);
            var e = new PointerEventData(EventSystem.current) { pressPosition = from, position = from + new Vector2(0f, 20f) };
            ExecuteEvents.Execute(bar.gameObject, e, ExecuteEvents.beginDragHandler);
            return e;
        }

        private static void Move(HarvestBar bar, PointerEventData e, Vector2 to)
        {
            e.position = to;
            ExecuteEvents.Execute(bar.gameObject, e, ExecuteEvents.dragHandler);
        }
    }
}
