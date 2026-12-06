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
    /// <summary>Milestone 6 step 3: townspeople and cars on the roads.</summary>
    public sealed class StreetLifeFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderStreetTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator PeopleAndCars_MoveAlongTheRoads()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var street = scene.StreetLife;
            Assert.NotNull(street);
            Assert.Greater(street.RoadCellCount, 10, "road graph built from the road tilemap");
            Assert.AreEqual(0, street.People, "v0.45.25: no lone townsfolk, only the family walks");
            Assert.Greater(street.Cars, 0);
            // v0.44.5: five kinds of vehicle (car, van, shop van, ambulance, fire engine).
            Assert.AreEqual(5, street.VehicleTypes.Count);
            Assert.IsTrue(street.VehicleTypes.All(v => v.front != null && v.back != null && v.length < 0.7f), "every type has both pictures; even the fire engine is under 0.7 cells long");

            // v0.44.7: the animated family walks too, changing pictures as its legs move.
            Assert.AreEqual(1, street.Families);
            var firstPicture = street.FamilySprites().First();
            var before = street.Positions().ToList();
            bool pictureChanged = false;
            for (int i = 0; i < 10; i++)
            {
                yield return new WaitForSecondsRealtime(0.1f);
                pictureChanged |= street.FamilySprites().First() != firstPicture;
            }

            var after = street.Positions().ToList();
            Assert.IsTrue(before.Zip(after, (a, b) => Vector3.Distance(a, b)).Any(d => d > 0.05f), "someone moved");
            Assert.IsTrue(pictureChanged, "the family is animated");

            // Everyone stays on (or right beside) a road cell.
            var grid = Object.FindAnyObjectByType<IsoGrid>();
            foreach (var p in after)
            {
                var cell = grid.WorldToCell(p);
                bool nearRoad = street.IsRoad(cell) || street.Neighbours(cell).Count > 0 ||
                                new[] { new GridCoord(cell.X + 1, cell.Y), new GridCoord(cell.X - 1, cell.Y), new GridCoord(cell.X, cell.Y + 1), new GridCoord(cell.X, cell.Y - 1) }
                                    .Any(street.IsRoad);
                Assert.IsTrue(nearRoad, $"walker at {cell} is off the roads");
            }
        }

        [UnityTest]
        public IEnumerator MoreCottages_NoLoneTownsfolk()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            int people = scene.StreetLife.People;
            GameRoot.Current.Context.Content.TryGetBuilding("cottage", out var cottage);
            scene.Wallet.AddCoins(5_000);
            Assert.IsTrue(scene.Placement.BeginPlacement(cottage));
            Assert.IsTrue(scene.Placement.Confirm());
            yield return new WaitForSecondsRealtime(2.3f); // the census runs every 2 s
            // v0.45.25: the owner removed the townsfolk pictures, so a new home adds nobody (it used to add one walker).
            Assert.AreEqual(0, people);
            Assert.AreEqual(0, scene.StreetLife.People);
        }

        /// <summary>
        /// v0.45.26: the catwalk boy walks the roads as a fourth pedestrian next to the family: animated, at the speed his
        /// render measured, always on a road cell, never moving while he turns round, never restarting his walk at a cell.
        /// v0.45.28: the texting boy (C07) the same way, next to him; he has no turn clip and stops to text.
        /// </summary>
        [UnityTest]
        public IEnumerator RenderedWalker_WalksTheRoads_NextToTheFamily()
        {
            yield return LoadTown();
            var street = Object.FindAnyObjectByType<TownSceneController>().StreetLife;
            Assert.AreEqual(1, street.Families, "the family is still there");
            Assert.AreEqual(0, street.People, "no lone townsfolk");
            Assert.AreEqual(2, street.Walkers, "one catwalk boy and one texting boy");
            var firsts = street.WalkerStates().ToList();
            CollectionAssert.AreEquivalent(new[] { "catwalk", "texting" }, firsts.Select(w => w.id).ToArray());
            foreach (var w in firsts)
            {
                Assert.Greater(w.speed, 0.05f, $"{w.id}: speed from the measured stride");
                Assert.Less(w.speed, 0.6f, w.id);
            }

            int n = firsts.Count;
            var sprites = Enumerable.Range(0, n).Select(_ => new System.Collections.Generic.HashSet<Sprite>()).ToArray();
            var states = Enumerable.Range(0, n).Select(_ => new System.Collections.Generic.HashSet<StrollState>()).ToArray();
            var turnSpot = new Vector3?[n];
            var stopSpot = new Vector3?[n];
            var moved = new float[n];
            var last = firsts.Select(w => w.feet).ToArray();
            for (int k = 0; k < 2400; k++) // 120 s of walking
            {
                street.Step(0.05f);
                int i = 0;
                foreach (var s in street.WalkerStates())
                {
                    sprites[i].Add(s.sprite);
                    var g = street.GridPoint(s.feet);
                    Assert.IsTrue(street.IsWalkable(new GridCoord(Mathf.FloorToInt(g.x), Mathf.FloorToInt(g.y))), $"{s.id} off the road at {g}");
                    float step = Vector3.Distance(last[i], s.feet);
                    states[i].Add(s.state);
                    // v0.45.27: stopped (into transition, activity, out of transition): not a hair of movement.
                    if (s.state != StrollState.Walking)
                    {
                        if (stopSpot[i].HasValue) Assert.Less(Vector3.Distance(stopSpot[i].Value, s.feet), 1e-5f, $"{s.id} stands still while stopped");
                        stopSpot[i] = s.feet;
                    }
                    else stopSpot[i] = null;

                    if (s.turning)
                    {
                        if (turnSpot[i].HasValue) Assert.Less(Vector3.Distance(turnSpot[i].Value, s.feet), 1e-4f, $"{s.id} stands still while turning");
                        turnSpot[i] = s.feet;
                    }
                    else
                    {
                        turnSpot[i] = null;
                        Assert.Less(step, 0.2f, $"{s.id}: no teleporting");
                    }

                    moved[i] += step;
                    last[i] = s.feet;
                    i++;
                }
            }

            // v0.45.27: walk 8-20 s, stop 3-8 s: in 120 s they stop several times and walk on again.
            var ends = street.WalkerStates().ToList();
            for (int i = 0; i < n; i++)
            {
                string id = ends[i].id;
                Assert.Greater(sprites[i].Count, 8, $"{id}: the walk animates");
                Assert.GreaterOrEqual(ends[i].stops, 3, $"{id}: stops now and then");
                Assert.IsTrue(states[i].Contains(StrollState.Stopping) && states[i].Contains(StrollState.Activity) && states[i].Contains(StrollState.Starting),
                    $"{id}: into transition, activity and out of transition all played");
                Assert.Greater(moved[i], 3f, $"{id}: walked a fair way");
            }

            Assert.AreEqual(2, street.Walkers, "never duplicated");
            Assert.AreEqual(1, street.Families);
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
