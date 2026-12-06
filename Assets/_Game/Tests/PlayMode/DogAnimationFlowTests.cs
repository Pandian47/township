using System.Collections;
using System.IO;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.0 / v0.43.1: the street dog: sprite sheet animation, running along the starter street and back.</summary>
    public sealed class DogAnimationFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderDogTests", System.Guid.NewGuid().ToString("N"));
            GameRoot.SaveDirectoryOverride = _saveDir;
        }

        [TearDown]
        public void TearDown()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            GameRoot.SaveDirectoryOverride = null;
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }

        [UnityTest]
        public IEnumerator Dog_IsOnTheStreet_DepthSortedLikeEveryoneElse()
        {
            yield return LoadTown();
            var dog = FindDog();
            var sr = dog.Animator.Renderer;
            Assert.AreEqual(SortingLayers.Objects, sr.sortingLayerName);
            Assert.AreEqual(SpriteSortPoint.Pivot, sr.spriteSortPoint, "sorted by its feet, like the walkers and buildings");
            Assert.IsTrue(dog.Animator.DrivenExternally, "the street dog chooses the frames");
            Assert.AreEqual(24f, dog.Animator.FramesPerSecond);

            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var grid = Object.FindAnyObjectByType<IsoGrid>();
            foreach (var end in new[] { dog.StreetStart, dog.StreetEnd, dog.transform.position })
                Assert.IsTrue(scene.StreetLife.IsRoad(grid.WorldToCell(end)), $"{grid.WorldToCell(end)} is not on the street");
            Assert.Greater(Vector3.Distance(dog.StreetStart, dog.StreetEnd), 4f, "a good stretch of street to run along");
        }

        [UnityTest]
        public IEnumerator Dog_RunsAlongTheStreet_LegsMatchTheSpeed_TurnsAtTheEnds()
        {
            yield return LoadTown();
            var dog = FindDog();
            dog.enabled = false; // stepped by hand below
            var runner = dog.Runner;
            Assert.AreEqual(RunnerState.Sitting, runner.State);

            // Default speed = measured stride × 24 fps: the run loop plays at 24 fps.
            Assert.AreEqual(dog.StridePerFrame * 24f, dog.RunSpeed, 1e-4f);

            var a = dog.StreetStart;
            var b = dog.StreetEnd;
            var line = (b - a).normalized;
            const float dt = 1f / 60f;
            bool sawLeft = false, sawRight = false;
            int sortChecks = 0;
            Vector3 previous = dog.transform.position;
            var before = runner.State;
            for (int i = 0; i < 60 * 80 && runner.Turns < 2; i++)
            {
                before = runner.State;
                dog.Step(dt);
                var p = dog.transform.position;
                // On the street line, between its ends.
                var offset = p - a;
                Assert.Less(Vector3.Distance(p, a + line * Vector3.Dot(offset, line)), 0.001f, "stays on the street line");
                Assert.That(Vector3.Dot(offset, line), Is.InRange(-0.001f, Vector3.Distance(a, b) + 0.001f));

                float moved = Vector3.Distance(p, previous);
                bool still = before == runner.State; // whole step in one state
                if (still && (runner.State == RunnerState.Sitting || runner.State == RunnerState.StandingUp || runner.State == RunnerState.SittingDown))
                    Assert.AreEqual(0f, moved, 1e-5f, $"no sliding while {runner.State}");
                if (still && runner.State == RunnerState.Running)
                {
                    Assert.AreEqual(dog.RunSpeed * dt, moved, 1e-4f, "steady speed, frame-rate independent");
                    Assert.That(runner.Frame, Is.InRange(38, 60), "running frames while moving");
                    // Faces the way it moves (the run art faces left).
                    Assert.AreEqual(p.x < previous.x, dog.FacingLeft, "faces its direction of travel");
                    if (dog.FacingLeft) sawLeft = true; else sawRight = true;
                    sortChecks++;
                }

                previous = p;
            }

            Assert.AreEqual(2, runner.Turns, "ran to one end, turned, ran to the other end and turned again");
            Assert.IsTrue(sawLeft && sawRight, "faced both ways");
            Assert.Greater(sortChecks, 100);
        }

        [UnityTest]
        public IEnumerator Dog_FollowsDepthSorting_AsItMoves()
        {
            yield return LoadTown();
            var dog = FindDog();
            dog.enabled = false;
            // Sorting is by the feet's height on screen (custom axis along Y): the renderer's sort point is the moving transform.
            float y0 = dog.transform.position.y;
            while (dog.Runner.State != RunnerState.Running) dog.Step(1f / 60f);
            for (int i = 0; i < 60; i++) dog.Step(1f / 60f);
            Assert.AreNotEqual(y0, dog.transform.position.y, "running along the slanted street changes its sorting height");
            Assert.AreEqual(dog.transform.position, dog.Animator.Renderer.transform.position, "the sprite is drawn at its feet point");
        }

        private static StreetDog FindDog()
        {
            var dog = Object.FindAnyObjectByType<StreetDog>();
            Assert.NotNull(dog, "the Town scene has the dog (import the character sheets, then rebuild the scenes)");
            Assert.AreEqual("Dog", dog.name);
            Assert.NotNull(dog.Runner, "found its street");
            return dog;
        }

        private static IEnumerator LoadTown()
        {
            SceneManager.LoadScene(SceneNames.Town);
            float end = Time.realtimeSinceStartup + 5f;
            while (Time.realtimeSinceStartup < end)
            {
                var c = Object.FindAnyObjectByType<TownSceneController>();
                if (c != null && c.IsReady) yield break;
                yield return null;
            }

            Assert.Fail("Town scene did not initialise");
        }
    }
}
