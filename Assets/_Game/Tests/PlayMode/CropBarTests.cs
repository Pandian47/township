using System.Collections;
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
    /// <summary>v0.42.0: the crop picker of an empty field is a dark bar of big icons with an info card above the pressed one.</summary>
    public sealed class CropBarTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderCropBarTests", System.Guid.NewGuid().ToString("N"));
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

        [Test]
        public void FormatShort_IsCompact()
        {
            Assert.AreEqual("45S", FieldPanel.FormatShort(45_000));
            Assert.AreEqual("2M", FieldPanel.FormatShort(120_000));
            Assert.AreEqual("2M 30S", FieldPanel.FormatShort(150_000));
            Assert.AreEqual("1H", FieldPanel.FormatShort(3_600_000));
            Assert.AreEqual("1H 30M", FieldPanel.FormatShort(5_400_000));
        }

        [UnityTest]
        public IEnumerator EmptyField_ShowsTheCropBar_CardsShowDetails_TapPlants()
        {
            SceneManager.LoadScene(SceneNames.Town);
            yield return null;
            float timeout = Time.realtimeSinceStartup + 5f;
            while (Object.FindAnyObjectByType<TownSceneController>() is not { IsReady: true } && Time.realtimeSinceStartup < timeout) yield return null;
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            string field = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;
            var panel = Object.FindAnyObjectByType<FieldPanel>(FindObjectsInactive.Include);
            Assert.IsNotNull(panel.Crops, "the bar is built when the HUD starts");
            Assert.IsFalse(panel.Crops.gameObject.activeSelf, "hidden until a field is selected");

            scene.Placement.SelectBuilding(field);
            yield return null;
            var bar = panel.Crops;
            Assert.AreEqual(field, panel.PlotId);
            Assert.IsTrue(bar.gameObject.activeInHierarchy, "an empty field shows the crop bar");
            Assert.IsFalse(panel.transform.Find("Root").gameObject.activeSelf, "and not the cream progress panel");
            Assert.AreEqual(content.Crops.Count(c => !c.GrowsOnTree), bar.Buttons.Count);
            Assert.IsFalse(bar.CardVisible);

            // Pressing the wheat icon: card with its name, "Free", barn stock and grow time.
            var wheat = bar.Buttons.First(b => b.Crop.Id == "wheat");
            Assert.IsTrue(wheat.Interactable);
            bar.ShowCard(wheat);
            Assert.IsTrue(bar.CardVisible);
            Assert.AreEqual(wheat.Crop.DisplayName, bar.CardTitle);
            Assert.AreEqual(wheat.Crop.SeedCoinCost > 0 ? wheat.Crop.SeedCoinCost.ToString() : "Free", bar.CardPrice);
            Assert.AreEqual(scene.Inventory.Count("wheat").ToString(), bar.CardStock);
            Assert.AreEqual(FieldPanel.FormatShort(wheat.Crop.GrowDurationMs), bar.CardTime);

            // A crop that costs coins shows the price number; a locked one says when it unlocks.
            var paid = bar.Buttons.FirstOrDefault(b => b.IsUnlocked && b.Crop.SeedCoinCost > 0);
            if (paid != null)
            {
                bar.ShowCard(paid);
                Assert.AreEqual(paid.Crop.SeedCoinCost.ToString(), bar.CardPrice);
            }

            var locked = bar.Buttons.FirstOrDefault(b => !b.IsUnlocked);
            if (locked != null)
            {
                bar.ShowCard(locked);
                StringAssert.Contains($"level {locked.Crop.UnlockLevel}", bar.CardPrice);
                Assert.IsFalse(locked.Interactable, "a locked crop can't be planted");
            }

            bar.HideCard(wheat); // not the icon the card is for: ignored
            bar.HideCard(locked != null ? locked : paid != null ? paid : wheat);
            Assert.IsFalse(bar.CardVisible);

            // A tap plants it: the bar goes away and the progress panel takes over.
            wheat.Click();
            yield return null;
            Assert.AreEqual(PlotStage.Growing, scene.Farming.GetStage(field));
            Assert.IsFalse(bar.gameObject.activeSelf);
        }

        private static void Drag(CropButtonView button, Vector2 from, Vector2 to)
        {
            var es = EventSystem.current;
            var e = new PointerEventData(es) { pressPosition = from, position = from + new Vector2(0f, 80f) }; // dragged upwards, out of the bar
            ExecuteEvents.Execute(button.gameObject, e, ExecuteEvents.beginDragHandler);
            e.position = to;
            ExecuteEvents.Execute(button.gameObject, e, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(button.gameObject, e, ExecuteEvents.endDragHandler);
        }

        [UnityTest]
        public IEnumerator DraggingAnIcon_PlantsTheEmptyFieldItIsDroppedOn_AnyField()
        {
            SceneManager.LoadScene(SceneNames.Town);
            yield return null;
            float timeout = Time.realtimeSinceStartup + 5f;
            while (Object.FindAnyObjectByType<TownSceneController>() is not { IsReady: true } && Time.realtimeSinceStartup < timeout) yield return null;
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            var views = Object.FindAnyObjectByType<TownBuildingController>();
            var panel = Object.FindAnyObjectByType<FieldPanel>(FindObjectsInactive.Include);

            // Two empty fields: the starter one (selected) and a new one somewhere else.
            string selected = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;
            var before = scene.Town.Buildings.Select(b => b.InstanceId).ToList();
            content.TryGetBuilding("field", out var fieldDef);
            scene.Wallet.AddCoins(5000);
            Assert.IsTrue(scene.Placement.BeginPlacement(fieldDef));
            Assert.IsTrue(scene.Placement.Confirm());
            string other = scene.Town.Buildings.First(b => b.DefinitionId == "field" && !before.Contains(b.InstanceId)).InstanceId;
            yield return null;
            Assert.IsTrue(views.TryGetView(other, out var otherView));
            Assert.IsTrue(views.TryGetView(selected, out var selectedView));
            var cam = Camera.main;
            Vector2 OnField(BuildingView v) => cam.WorldToScreenPoint(v.Anchor + new Vector3(0f, 0.15f, 0f));

            scene.Placement.SelectBuilding(selected);
            yield return null;
            var bar = panel.Crops;
            var wheat = bar.Buttons.First(b => b.Crop.Id == "wheat");
            Vector2 slot = RectTransformUtility.WorldToScreenPoint(null, wheat.transform.position);

            // 1. Let go over nothing plantable (open ground): nothing is planted, the bar stays.
            Drag(wheat, slot, new Vector2(3f, cam.pixelHeight * 0.5f));
            Assert.IsFalse(bar.IsDraggingCrop, "the copy is gone after the drop");
            Assert.AreEqual(PlotStage.Empty, scene.Farming.GetStage(selected));
            Assert.AreEqual(PlotStage.Empty, scene.Farming.GetStage(other));
            Assert.IsTrue(bar.gameObject.activeSelf, "the bar stays when nothing was planted");

            // 2. While dragging, the copy follows the finger and knows whether it is over an empty field.
            var e = new PointerEventData(EventSystem.current) { pressPosition = slot, position = slot + new Vector2(0f, 80f) };
            ExecuteEvents.Execute(wheat.gameObject, e, ExecuteEvents.beginDragHandler);
            Assert.IsTrue(bar.IsDraggingCrop);
            Assert.AreEqual("wheat", bar.DraggedCrop.Id);
            Assert.IsTrue(bar.CanDropAt(OnField(otherView)), "an empty field takes the crop");
            Assert.IsFalse(bar.CanDropAt(new Vector2(3f, cam.pixelHeight * 0.5f)), "open ground does not");
            ExecuteEvents.Execute(wheat.gameObject, e, ExecuteEvents.endDragHandler); // let go where it started: nothing planted
            Assert.IsFalse(bar.IsDraggingCrop);

            // 3. Drop it on the OTHER empty field: that field is planted, the selected one is not.
            Drag(wheat, slot, OnField(otherView));
            Assert.AreEqual(PlotStage.Growing, scene.Farming.GetStage(other), "the field it was dropped on is planted");
            Assert.AreEqual(PlotStage.Empty, scene.Farming.GetStage(selected), "the selected field is not");
            yield return null;
            Assert.IsFalse(bar.gameObject.activeSelf, "planting ends the selection, like the tap does");

            // 4. A field that is already growing takes nothing more.
            scene.Placement.SelectBuilding(selected);
            yield return null;
            Drag(wheat, slot, OnField(otherView));
            Assert.AreEqual(PlotStage.Empty, scene.Farming.GetStage(selected));
            Assert.AreEqual(PlotStage.Growing, scene.Farming.GetStage(other));
        }

        [UnityTest]
        public IEnumerator Chevrons_ScrollTheRow_WhenItIsWiderThanTheBar()
        {
            SceneManager.LoadScene(SceneNames.Town);
            yield return null;
            float timeout = Time.realtimeSinceStartup + 5f;
            while (Object.FindAnyObjectByType<TownSceneController>() is not { IsReady: true } && Time.realtimeSinceStartup < timeout) yield return null;
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            string field = scene.Town.Buildings.First(b => b.DefinitionId == "field").InstanceId;
            var panel = Object.FindAnyObjectByType<FieldPanel>(FindObjectsInactive.Include);
            scene.Placement.SelectBuilding(field);
            yield return null;
            yield return null;

            var bar = panel.Crops;
            Assert.Greater(bar.ViewportWidth, 800f, "the bar has room for several icons");
            Assert.LessOrEqual(bar.ContentWidth, bar.ViewportWidth + 1f, "a handful of crops fits without scrolling");
        }
    }
}
