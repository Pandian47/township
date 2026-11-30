using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.42.0: tapping a building bumps it and puffs dust at its base; every building but factories and farms also shows a name pill.</summary>
    public sealed class TapFeedbackTests
    {
        private string _saveDir;
        private bool _reduceBefore;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderTapFeedbackTests", System.Guid.NewGuid().ToString("N"));
            GameRoot.SaveDirectoryOverride = _saveDir;
            GameRoot.ClockOverride = new ManualClock(1_700_000_000_000);
            _reduceBefore = MotionPreferences.ReduceMotion;
            MotionPreferences.ReduceMotion = false;
        }

        [TearDown]
        public void TearDown()
        {
            MotionPreferences.ReduceMotion = _reduceBefore;
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            GameRoot.SaveDirectoryOverride = null;
            GameRoot.ClockOverride = null;
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }

        private static string Build(TownSceneController scene, string buildingId)
        {
            GameRoot.Current.Context.Content.TryGetBuilding(buildingId, out var def);
            var before = scene.Town.Buildings.Select(b => b.InstanceId).ToList();
            Assert.IsTrue(scene.Placement.BeginPlacement(def), buildingId);
            Assert.IsTrue(scene.Placement.Confirm());
            string id = scene.Town.Buildings.First(b => b.DefinitionId == buildingId && !before.Contains(b.InstanceId)).InstanceId;
            scene.Construction.FinishNow(id);
            return id;
        }

        private static Vector2 ScreenPointOf(BuildingView view) =>
            Camera.main.WorldToScreenPoint(view.Anchor + new Vector3(0f, 0.3f, 0f));

        [UnityTest]
        public IEnumerator Tap_Bumps_PuffsDust_AndShowsPill_ExceptOnFactories()
        {
            SceneManager.LoadScene(SceneNames.Town);
            yield return null;
            float timeout = Time.realtimeSinceStartup + 5f;
            while (Object.FindAnyObjectByType<TownSceneController>() is not { IsReady: true } && Time.realtimeSinceStartup < timeout) yield return null;
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            TestTown.RemoveStarterExtras(scene);
            scene.Wallet.AddCoins(5000);
            string cottage = Build(scene, "cottage");
            string bakery = Build(scene, "bakery");
            yield return new WaitForSecondsRealtime(0.6f);
            var views = Object.FindAnyObjectByType<TownBuildingController>();
            Assert.IsTrue(views.TryGetView(cottage, out var cottageView));
            Assert.IsTrue(views.TryGetView(bakery, out var bakeryView));
            var effects = scene.Effects;
            Assert.IsNotNull(effects.Dust);
            Assert.IsNotNull(effects.Pill);

            // 1. A cottage: bump + dust + pill with its name and happiness.
            scene.Placement.TapAt(ScreenPointOf(cottageView));
            yield return null;
            Assert.IsTrue(cottageView.GetComponent<PopAnimator>() is { IsPlaying: true }, "the tapped building bumps");
            Assert.Greater(effects.Dust.ActiveCount, 5, "dust puffs up around its base");
            Assert.AreEqual(1, effects.Glow.ActiveCount, "a white glow flashes around it");
            Assert.Greater(effects.Glow.RimCount, 0);
            Assert.IsTrue(effects.Pill.IsShown, "the pill shows");
            Assert.AreEqual("Cottage", effects.Pill.Title);
            StringAssert.StartsWith("Happiness", effects.Pill.Value);

            // The squash really changes the picture's scale for a moment.
            float maxDelta = 0f;
            float end = Time.realtimeSinceStartup + 0.45f;
            while (Time.realtimeSinceStartup < end)
            {
                maxDelta = Mathf.Max(maxDelta, Mathf.Abs(cottageView.transform.localScale.x - 1f));
                yield return null;
            }

            Assert.Greater(maxDelta, 0.02f, "a visible bump");
            yield return new WaitForSecondsRealtime(0.4f); // the glow lasts 0.6 s
            Assert.AreEqual(0, effects.Glow.ActiveCount, "the glow has faded away and cleaned up");
            Assert.AreEqual(0, effects.Glow.RimCount);

            // 2. A factory: bump + dust, but no pill (its window opens instead).
            scene.Placement.Cancel();
            effects.Pill.Hide();
            yield return new WaitForSecondsRealtime(1.0f);
            scene.Placement.TapAt(ScreenPointOf(bakeryView));
            yield return null;
            Assert.IsTrue(bakeryView.GetComponent<PopAnimator>() is { IsPlaying: true }, "factories bump too");
            Assert.Greater(effects.Dust.ActiveCount, 5);
            Assert.IsFalse(effects.Pill.IsShown, "no pill on a factory");
            Assert.AreEqual(0, effects.Glow.ActiveCount, "no white glow on a factory (homes and decorations only)");

            // 3. Reduce motion: no bump, no dust; the pill (just text) still shows.
            scene.Placement.Cancel();
            yield return new WaitForSecondsRealtime(1.0f);
            MotionPreferences.ReduceMotion = true;
            Assert.AreEqual(0, effects.Dust.ActiveCount);
            var popBefore = cottageView.GetComponent<PopAnimator>();
            scene.Placement.TapAt(ScreenPointOf(cottageView));
            yield return null;
            Assert.AreEqual(0, effects.Dust.ActiveCount, "no dust with Reduce motion");
            Assert.AreEqual(0, effects.Glow.ActiveCount, "no glow with Reduce motion");
            Assert.IsFalse(popBefore != null && popBefore.IsPlaying, "no bump with Reduce motion");
            Assert.IsTrue(effects.Pill.IsShown);
        }
    }
}
