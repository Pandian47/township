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
    /// <summary>Milestone 6 step 3: walkers and cars on the roads.</summary>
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
        public IEnumerator WalkersAndCars_MoveAlongTheRoads()
        {
            yield return LoadTown();
            var scene = Object.FindAnyObjectByType<TownSceneController>();
            var street = scene.StreetLife;
            Assert.NotNull(street);
            Assert.Greater(street.RoadCellCount, 10, "road graph built from the road tilemap");
            Assert.Greater(street.Cars, 0);
            // v0.44.5: five kinds of vehicle (car, van, shop van, ambulance, fire engine).
            Assert.AreEqual(5, street.VehicleTypes.Count);
            Assert.IsTrue(street.VehicleTypes.All(v => v.front != null && v.back != null && v.length < 0.7f), "every type has both pictures; even the fire engine is under 0.7 cells long");

            // v0.45.29: the only pedestrians are the rendered walkers (the family and the townsfolk were deleted).
            Assert.AreEqual(street.Walkers + street.Cars, street.Positions().Count(), "nobody else walks the roads");
            Assert.IsNull(GameObject.Find("Family"), "no family");
            var before = street.Positions().ToList();
            yield return new WaitForSecondsRealtime(1f);
            var after = street.Positions().ToList();
            Assert.IsTrue(before.Zip(after, (a, b) => Vector3.Distance(a, b)).Any(d => d > 0.05f), "someone moved");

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

        /// <summary>
        /// v0.45.26: the catwalk boy walks the roads: animated, at the speed his
        /// render measured, always on a road cell, never moving while he turns round, never restarting his walk at a cell.
        /// v0.45.28: the texting boy (C07) the same way, next to him; he has no turn clip and stops to text.
        /// </summary>
        [UnityTest]
        public IEnumerator RenderedWalkers_WalkTheRoads()
        {
            yield return LoadTown();
            var street = Object.FindAnyObjectByType<TownSceneController>().StreetLife;
            // v0.45.34: + the talking couple (she leads, he walks beside her).
            Assert.AreEqual(4, street.Walkers, "one catwalk boy, one texting boy and one couple");
            var firsts = street.WalkerStates().ToList();
            CollectionAssert.AreEquivalent(new[] { "catwalk", "texting", "couple_her", "couple_him" }, firsts.Select(w => w.id).ToArray());
            var pair = street.Pairs().Single();
            Assert.AreEqual(("couple_her", "couple_him"), (pair.leader, pair.companion), "she leads, he is her companion");
            var talking = ClipSprites(street, "couple_her", "talking");
            var listening = ClipSprites(street, "couple_him", "listening");
            Assert.Greater(talking.Count, 20, "her Talking loop");
            Assert.Greater(listening.Count, 20, "his Breathing Idle loop");
            int her = firsts.FindIndex(w => w.id == "couple_her"), him = firsts.FindIndex(w => w.id == "couple_him");
            int pairActivityFrames = 0;
            float widest = 0f, gapSum = 0f;
            int gapCount = 0;
            foreach (var w in firsts)
            {
                Assert.Greater(w.speed, 0.05f, $"{w.id}: speed from the measured stride");
                Assert.Less(w.speed, 0.6f, w.id);
            }

            int n = firsts.Count;
            var sprites = Enumerable.Range(0, n).Select(_ => new System.Collections.Generic.HashSet<Sprite>()).ToArray();
            var states = Enumerable.Range(0, n).Select(_ => new System.Collections.Generic.HashSet<StrollState>()).ToArray();
            var turnFrames = new int[n];
            float worstOff = 0f;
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
                    // v0.45.32: a Turn 90 on the inside of a bend may graze the pavement's inner corner (the cell corner
                    // itself): allowed up to OffRoadTolerance cells past a road cell's edge, and the worst is logged.
                    float off = OffRoad(street, g);
                    worstOff = Mathf.Max(worstOff, off);
                    Assert.LessOrEqual(off, OffRoadTolerance, $"{s.id} off the road at {g}: {street.DescribeWalker(s.id)}");
                    float step = Vector3.Distance(last[i], s.feet);
                    states[i].Add(s.state);
                    // v0.45.27: stopped (into transition, activity, out of transition): not a hair of movement.
                    if (s.state != StrollState.Walking)
                    {
                        if (stopSpot[i].HasValue) Assert.Less(Vector3.Distance(stopSpot[i].Value, s.feet), 1e-5f, $"{s.id} stands still while stopped");
                        stopSpot[i] = s.feet;
                    }
                    else stopSpot[i] = null;

                    // v0.45.32: the catwalk boy's turns carry him along with their root motion (no more turning on the spot);
                    // nobody ever jumps, turning or not.
                    Assert.Less(step, 0.2f, $"{s.id}: no teleporting");
                    if (s.turning) turnFrames[i]++;

                    moved[i] += step;
                    last[i] = s.feet;
                    i++;
                }

                // v0.45.34: the couple: always side by side, stopped together; while stopped she talks and he listens.
                var now = street.WalkerStates().ToList();
                Assert.AreEqual(now[her].state, now[him].state, "they walk and stop together");
                Assert.AreEqual(now[her].stops, now[him].stops);
                var p = street.Pairs().Single();
                float gap = Vector2.Distance(street.GridPoint(p.leaderFeet), street.GridPoint(p.companionFeet));
                Assert.Less(gap, 0.3f, "side by side, never apart");
                widest = Mathf.Max(widest, gap);
                if (now[her].state == StrollState.Walking) { gapSum += gap; gapCount++; }
                if (now[her].state == StrollState.Activity)
                {
                    Assert.IsTrue(talking.Contains(now[her].sprite), "she talks");
                    Assert.IsTrue(listening.Contains(now[him].sprite), "he listens");
                    // v0.45.35: they turn to face each other: always opposite quarter turns (same sheet, same mirroring).
                    var sides = street.PairFaceSides().Single();
                    Assert.IsTrue(sides.leaderSide != "" && sides.companionSide != "" && sides.leaderSide != sides.companionSide,
                        $"face each other: she {sides.leaderSide}, he {sides.companionSide}");
                    pairActivityFrames++;
                }
            }

            Assert.Greater(pairActivityFrames, 0, "the couple stopped to talk");
            Debug.Log($"[StreetLife] couple: {StopsOf(street, "couple_her")} stops, gap {gapSum / Mathf.Max(1, gapCount):0.###} cells on average walking, widest {widest:0.###}");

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

            // v0.45.32: the catwalk boy turns at junctions and bends with Turn 90 Left/Right, and at dead ends stops then
            // turns back (Walk Stop is always followed by Start Turn 180 Left). v0.45.33: the texting boy too (his own clips);
            // the counts are for both.
            int corners = street.MovesPlayed("turn_left") + street.MovesPlayed("turn_right");
            Assert.Greater(corners, 0, "a walker turned at a junction or bend with a turn clip");
            int stops = street.MovesPlayed("walk_stop"), backs = street.MovesPlayed("turn_back");
            Assert.That(stops - backs, Is.InRange(0, 1), "every Walk Stop at a dead end goes on into the turn back");
            Assert.LessOrEqual(street.WorstEntryError, 1f, "every clip starts within a frame of the walk frame it continues (no pop)");
            Assert.Greater(turnFrames[firsts.FindIndex(w => w.id == "catwalk")] + turnFrames[firsts.FindIndex(w => w.id == "texting")], 0, "turning shows");
            foreach (var id in new[] { "catwalk", "texting" })
                Debug.Log($"[StreetLife] {id}: left {street.MovesPlayed(id, "turn_left")}, right {street.MovesPlayed(id, "turn_right")}, " +
                          $"dead-end stops {street.MovesPlayed(id, "walk_stop")}, turn backs {street.MovesPlayed(id, "turn_back")}");
            Debug.Log($"[StreetLife] walker turns: left {street.MovesPlayed("turn_left")}, right {street.MovesPlayed("turn_right")}, " +
                      $"dead-end stops {stops}, turn backs {backs}, corners skipped {street.TurnsSkipped}, worst entry {street.WorstEntryError:0.##} frames; furthest past a road cell's edge {worstOff:0.###} cells");

            Assert.AreEqual(4, street.Walkers, "never duplicated");
        }

        private static int StopsOf(StreetLife street, string id) => street.WalkerStates().First(w => w.id == id).stops;

        /// <summary>v0.45.34: every picture of a walker type's clip, in both sheets (v0.45.35: and its turned versions).</summary>
        private static System.Collections.Generic.HashSet<Sprite> ClipSprites(StreetLife street, string walkerId, string clip)
        {
            var set = new System.Collections.Generic.HashSet<Sprite>();
            var type = street.WalkerTypes.First(t => t.id == walkerId);
            foreach (var sheet in new[] { type.front, type.back })
            foreach (var name in new[] { clip, clip + "_L", clip + "_R" }) // v0.45.35: turned to face each other
                if (sheet != null && sheet.TryGetClip(name, out var c))
                    for (int f = c.firstFrame; f < c.firstFrame + c.frameCount; f++)
                        set.Add(sheet.Frames[f]);
            return set;
        }

        /// <summary>v0.45.32: how far (cells) a ground point is from the nearest walkable cell (0 on one).</summary>
        private static float OffRoad(StreetLife street, Vector2 g)
        {
            int cx = Mathf.FloorToInt(g.x), cy = Mathf.FloorToInt(g.y);
            float best = float.MaxValue;
            for (int x = cx - 1; x <= cx + 1; x++)
            for (int y = cy - 1; y <= cy + 1; y++)
            {
                if (!street.IsWalkable(new GridCoord(x, y))) continue;
                float dx = Mathf.Max(0f, Mathf.Max(x - g.x, g.x - (x + 1))), dy = Mathf.Max(0f, Mathf.Max(y - g.y, g.y - (y + 1)));
                best = Mathf.Min(best, Mathf.Sqrt(dx * dx + dy * dy));
            }

            return best;
        }

        /// <summary>v0.45.63: vehicles in the same lane queue: over a minute of traffic none drives into or over the one ahead.</summary>
        [UnityTest]
        public IEnumerator Vehicles_QueueInTheirLane_NeverOverlap()
        {
            yield return LoadTown();
            var street = Object.FindAnyObjectByType<TownSceneController>().StreetLife;
            Assert.Greater(street.Cars, 1);
            int checkedPairs = 0;
            for (int step = 0; step < 1500; step++)
            {
                street.Step(0.05f);
                if (step < 100) continue; // the random start positions may overlap; give them time to sort themselves out
                var cars = street.CarBodies().ToList();
                for (int i = 0; i < cars.Count; i++)
                for (int j = 0; j < cars.Count; j++)
                {
                    if (i == j) continue;
                    var a = cars[i];
                    var b = cars[j];
                    if (a.DirX * b.DirX + a.DirY * b.DirY < 0.9) continue; // same direction only
                    a.Local(b.X, b.Y, out double ahead, out double right);
                    if (ahead <= 0.0 || System.Math.Abs(right) > 0.1) continue; // b ahead in a's lane
                    checkedPairs++;
                    Assert.GreaterOrEqual(ahead, a.HalfLength + b.HalfLength - 0.02,
                        $"vehicle overlaps the one ahead in its lane at step {step} (gap {ahead:0.###})");
                }
            }

            Assert.Greater(street.Cars, 1);
            // v0.45.65: nobody blocks the road for ever (the talking couple once stood with one of them on the asphalt).
            Assert.Less(street.LongestCarWait, 12f, "a vehicle was held up too long: a jam");
            TestContext.WriteLine($"longest wait {street.LongestCarWait:0.#} s, same-lane pairs checked {checkedPairs}, stops {street.TrafficStops}, for pedestrians {street.PedestrianStops}");
        }

        /// <summary>v0.45.64: some walkers stand at the kerb a moment before crossing, others cross straight away.</summary>
        [UnityTest]
        public IEnumerator Walkers_SometimesWaitAtTheKerb_BeforeCrossing()
        {
            yield return LoadTown();
            var street = Object.FindAnyObjectByType<TownSceneController>().StreetLife;
            Assert.IsTrue(street.WalkerTypes.Any(w => w.count > 0 && w.crossingActivity != "" && w.crossingWaitChance > 0f && w.crossingWaitChance < 1f),
                "a walker type that waits at the kerb only some of the time");
            for (int step = 0; step < 3000; step++) street.Step(0.05f);
            Assert.Greater(street.MovesPlayed("crossing_wait"), 0, "someone stood at the kerb before crossing");
            TestContext.WriteLine($"kerb waits {street.MovesPlayed("crossing_wait")}, turns {street.MovesPlayed("turn_left") + street.MovesPlayed("turn_right")}");
        }

        /// <summary>v0.45.65: every vehicle keeps its wheels on the asphalt (0.31 cells either side of the middle), never on the curb.</summary>
        [UnityTest]
        public IEnumerator Vehicles_StayOnTheAsphalt()
        {
            yield return LoadTown();
            var street = Object.FindAnyObjectByType<TownSceneController>().StreetLife;
            foreach (var v in street.VehicleTypes)
            {
                float lane = street.LaneFor(v);
                Assert.LessOrEqual(lane + v.width * 0.5f, 0.31f, $"{v.id}: outer side on the curb");
                Assert.GreaterOrEqual(lane, 0.1f, $"{v.id}: still keeps to its own half of the road");
            }
        }

        private const float OffRoadTolerance = 0.06f;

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
