using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.42.0: the lift and the put-down both bump (jump past the height and a squash), wherever the building is put down.</summary>
    public sealed class LiftBumpTests
    {
        private string _saveDir;
        private bool _reduceMotionBefore;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderLiftBumpTests", System.Guid.NewGuid().ToString("N"));
            GameRoot.SaveDirectoryOverride = _saveDir;
            GameRoot.ClockOverride = new ManualClock(1_700_000_000_000);
            _reduceMotionBefore = MotionPreferences.ReduceMotion;
            MotionPreferences.ReduceMotion = false;
        }

        [TearDown]
        public void TearDown()
        {
            MotionPreferences.ReduceMotion = _reduceMotionBefore;
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            GameRoot.SaveDirectoryOverride = null;
            GameRoot.ClockOverride = null;
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }

        private sealed class Samples
        {
            public float MaxLift = float.MinValue, MinLift = float.MaxValue, MaxScaleDelta;
            public bool PopSeen;
            public readonly List<string> Log = new List<string>();
        }

        private static IEnumerator Record(BuildingView view, float seconds, Samples s)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                float lift = view.transform.position.y - view.Anchor.y;
                s.MaxLift = Mathf.Max(s.MaxLift, lift);
                s.MinLift = Mathf.Min(s.MinLift, lift);
                s.MaxScaleDelta = Mathf.Max(s.MaxScaleDelta, Mathf.Abs(view.transform.localScale.x - 1f), Mathf.Abs(view.transform.localScale.y - 1f));
                var pop = view.GetComponent<PopAnimator>();
                if (pop != null && pop.IsPlaying) s.PopSeen = true;
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator Lift_And_PutDown_Bump_InEveryCase()
        {
            SceneManager.LoadScene(SceneNames.Town);
            yield return null;
            float timeout = Time.realtimeSinceStartup + 5f;
            while (Object.FindAnyObjectByType<TownSceneController>() is not { IsReady: true } && Time.realtimeSinceStartup < timeout) yield return null;
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var content = GameRoot.Current.Context.Content;
            content.TryGetBuilding("bakery", out var def);
            scene.Wallet.AddCoins(5000);
            var before = scene.Town.Buildings.Select(b => b.InstanceId).ToList();
            Assert.IsTrue(scene.Placement.BeginPlacement(def));
            Assert.IsTrue(scene.Placement.Confirm());
            string id = scene.Town.Buildings.First(b => b.DefinitionId == "bakery" && !before.Contains(b.InstanceId)).InstanceId;
            scene.Construction.FinishNow(id);
            yield return new WaitForSecondsRealtime(0.6f);
            var views = Object.FindAnyObjectByType<TownBuildingController>();
            Assert.IsTrue(views.TryGetView(id, out var view));
            Assert.IsTrue(scene.Town.TryGet(id, out var placed));
            var origin = placed.Origin;

            // 1. Long press: the lift jumps PAST its height (bump) and the building squashes.
            var lift = new Samples();
            scene.Placement.LongPressAt(Camera.main.WorldToScreenPoint(view.Anchor + new Vector3(0f, 0.3f, 0f)));
            yield return Record(view, 0.6f, lift);
            Debug.Log($"[Bump] lift: max={lift.MaxLift:F3} (height {BuildingView.LiftHeight}) scaleDelta={lift.MaxScaleDelta:F3} pop={lift.PopSeen}");
            Assert.Greater(lift.MaxLift, BuildingView.LiftHeight * 1.2f, "the lift jumps past its final height");
            Assert.IsTrue(lift.PopSeen, "the lift squashes");
            Assert.Greater(lift.MaxScaleDelta, 0.09f, "a visible squash");
            Assert.AreEqual(BuildingView.LiftHeight, view.transform.position.y - view.Anchor.y, 0.001f);

            // 2. Place on the SAME spot: it bumps down just the same.
            var same = new Samples();
            Assert.IsTrue(scene.Placement.Confirm());
            yield return Record(view, 0.7f, same);
            Debug.Log($"[Bump] same spot: min={same.MinLift:F3} scaleDelta={same.MaxScaleDelta:F3} pop={same.PopSeen}");
            Assert.AreEqual(origin, placed.Origin);
            Assert.Less(same.MinLift, -0.04f, "dips into the ground when it lands");
            Assert.IsTrue(same.PopSeen, "lands with a squash");
            Assert.Greater(same.MaxScaleDelta, 0.12f, "stronger than the plain moved pop (0.105)");
            Assert.AreEqual(0f, view.transform.position.y - view.Anchor.y, 0.001f);
            Assert.AreEqual(1f, view.transform.localScale.x, 0.001f);

            // 3. Cancel after a long press also bumps down.
            scene.Placement.LongPressAt(Camera.main.WorldToScreenPoint(view.Anchor + new Vector3(0f, 0.3f, 0f)));
            yield return new WaitForSecondsRealtime(0.5f);
            var cancel = new Samples();
            scene.Placement.Cancel();
            yield return Record(view, 0.7f, cancel);
            Debug.Log($"[Bump] cancel: min={cancel.MinLift:F3} scaleDelta={cancel.MaxScaleDelta:F3} pop={cancel.PopSeen}");
            Assert.IsTrue(cancel.PopSeen, "cancel lands with a squash");
            Assert.Less(cancel.MinLift, -0.01f);
        }
    }
}
