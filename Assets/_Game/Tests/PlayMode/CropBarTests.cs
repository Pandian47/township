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
    /// <summary>
    /// v0.42.0: the crop picker of an empty field is a dark bar of big icons with an info card above the pressed one.
    /// v0.45.36: crops are planted only by dragging an icon over the fields (each empty field it passes is planted); a tap does not plant.
    /// </summary>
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
        public IEnumerator EmptyField_ShowsTheCropBar_CardsShowDetails_TapDoesNotPlant_DragPlants()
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

            // v0.45.36: locked crops of the next level are shown in grey (no lock); later levels are hidden.
            var lockedButtons = bar.Buttons.Where(b => !b.IsUnlocked).ToList();
            if (lockedButtons.Count > 0)
            {
                int next = lockedButtons.Min(b => b.Crop.UnlockLevel);
                foreach (var b in lockedButtons)
                {
                    Assert.AreEqual(b.Crop.UnlockLevel == next, b.gameObject.activeSelf, $"{b.Crop.Id} (level {b.Crop.UnlockLevel}) shown only if it is the next level");
                    Assert.IsTrue(b.IsGrey, $"{b.Crop.Id} is drawn in grey");
                    Assert.IsNull(b.transform.Find("Lock"), "no lock picture");
                }
            }

            Assert.IsTrue(bar.Buttons.Where(b => b.IsUnlocked).All(b => b.gameObject.activeSelf && !b.IsGrey), "unlocked crops in colour");
            var barRect = (RectTransform)bar.transform;
            Assert.AreEqual(CropBar.BottomMargin, barRect.anchoredPosition.y, 0.01f, "the bar sits along the bottom of the screen");

            bar.HideCard(wheat); // not the icon the card is for: ignored
            bar.HideCard(locked != null ? locked : paid != null ? paid : wheat);
            Assert.IsFalse(bar.CardVisible);

            // v0.45.36: a tap on the icon does not plant any more.
            var tap = new PointerEventData(EventSystem.current) { position = RectTransformUtility.WorldToScreenPoint(null, wheat.transform.position) };
            ExecuteEvents.Execute(wheat.gameObject, tap, ExecuteEvents.pointerDownHandler);
            ExecuteEvents.Execute(wheat.gameObject, tap, ExecuteEvents.pointerUpHandler);
            ExecuteEvents.Execute(wheat.gameObject, tap, ExecuteEvents.pointerClickHandler);
            yield return null;
            Assert.AreEqual(PlotStage.Empty, scene.Farming.GetStage(field), "a tap only shows the card");
            Assert.IsTrue(bar.gameObject.activeSelf);

            // Dragging it onto the field plants it: the bar goes away and the progress panel takes over.
            Assert.IsTrue(Object.FindAnyObjectByType<TownBuildingController>().TryGetView(field, out var fieldView));
            Vector2 slot = RectTransformUtility.WorldToScreenPoint(null, wheat.transform.position);
            Drag(wheat, slot, Camera.main.WorldToScreenPoint(fieldView.Anchor + new Vector3(0f, 0.15f, 0f)));
            yield return null;
            Assert.AreEqual(PlotStage.Growing, scene.Farming.GetStage(field));
            Assert.IsFalse(bar.gameObject.activeSelf);
        }

        /// <summary>Picks the icon up (upwards, out of the bar), moves the finger through each point in turn and lets go at the last.</summary>
        private static void Drag(CropButtonView button, Vector2 from, params Vector2[] path)
        {
            var e = BeginDrag(button, from);
            foreach (var point in path)
            {
                e.position = point;
                ExecuteEvents.Execute(button.gameObject, e, ExecuteEvents.dragHandler);
            }

            ExecuteEvents.Execute(button.gameObject, e, ExecuteEvents.endDragHandler);
        }

        private static PointerEventData BeginDrag(CropButtonView button, Vector2 from)
        {
            var e = new PointerEventData(EventSystem.current) { pressPosition = from, position = from + new Vector2(0f, 80f) };
            ExecuteEvents.Execute(button.gameObject, e, ExecuteEvents.beginDragHandler);
            return e;
        }

        [UnityTest]
        public IEnumerator DraggingAnIcon_PlantsEveryEmptyFieldItPassesOver()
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

            // 1. While dragging, the copy follows the finger and knows whether it is over an empty field.
            var e = BeginDrag(wheat, slot);
            Assert.IsTrue(bar.IsDraggingCrop);
            Assert.AreEqual("wheat", bar.DraggedCrop.Id);
            Assert.IsTrue(bar.CanDropAt(OnField(otherView)), "an empty field takes the crop");
            Assert.IsFalse(bar.CanDropAt(new Vector2(3f, cam.pixelHeight * 0.5f)), "open ground does not");
            ExecuteEvents.Execute(wheat.gameObject, e, ExecuteEvents.endDragHandler); // let go where it started (over the bar): nothing planted
            Assert.IsFalse(bar.IsDraggingCrop, "the copy is gone after the drop");
            Assert.AreEqual(PlotStage.Empty, scene.Farming.GetStage(selected));
            Assert.AreEqual(PlotStage.Empty, scene.Farming.GetStage(other));
            yield return null;
            Assert.IsTrue(bar.gameObject.activeSelf, "the bar stays when nothing was planted");

            // 2. One stroke over the selected field and on to the other one plants both. The bar stays up while the finger is down,
            //    even once the selected field itself is growing.
            long coins = scene.Wallet.Coins;
            e = BeginDrag(wheat, slot);
            e.position = OnField(selectedView);
            ExecuteEvents.Execute(wheat.gameObject, e, ExecuteEvents.dragHandler);
            Assert.AreEqual(PlotStage.Growing, scene.Farming.GetStage(selected), "planted as soon as the finger passes over it");
            yield return null;
            Assert.IsTrue(bar.IsDraggingCrop && bar.gameObject.activeSelf, "still holding the seed");
            e.position = OnField(otherView);
            ExecuteEvents.Execute(wheat.gameObject, e, ExecuteEvents.dragHandler);
            e.position = OnField(selectedView); // back over the first field: it is not planted twice
            ExecuteEvents.Execute(wheat.gameObject, e, ExecuteEvents.dragHandler);
            ExecuteEvents.Execute(wheat.gameObject, e, ExecuteEvents.endDragHandler);
            Assert.AreEqual(PlotStage.Growing, scene.Farming.GetStage(other), "the next field on the way is planted too");
            Assert.AreEqual(coins - 2 * wheat.Crop.SeedCoinCost, scene.Wallet.Coins, "two fields, two seeds paid");
            yield return null;
            Assert.IsFalse(bar.gameObject.activeSelf, "planting ends the selection when the finger lifts");

            // 3. Fields that are already growing take nothing more.
            scene.Placement.SelectBuilding(other);
            yield return null;
            Assert.IsFalse(bar.gameObject.activeSelf, "a growing field shows its progress, not the crop bar");
            Assert.AreEqual(coins - 2 * wheat.Crop.SeedCoinCost, scene.Wallet.Coins);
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
