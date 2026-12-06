using NUnit.Framework;
using TownBuilder.Domain;
using TownBuilder.EditorTools;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.32: the catwalk boy's root-motion turns (90 left/right at junctions and bends, stop and turn back at dead ends).</summary>
    public sealed class WalkManeuverTests
    {
        private static GridCoord C(int x, int y) => new GridCoord(x, y);

        [Test]
        public void Classify_StraightLeftRightAndBack()
        {
            Assert.AreEqual(WalkTurn.Straight, WalkManeuver.Classify(C(0, 0), C(1, 0), C(2, 0)));
            Assert.AreEqual(WalkTurn.Left, WalkManeuver.Classify(C(0, 0), C(1, 0), C(1, 1)), "+X then +Y: anticlockwise");
            Assert.AreEqual(WalkTurn.Right, WalkManeuver.Classify(C(0, 0), C(1, 0), C(1, -1)));
            Assert.AreEqual(WalkTurn.Back, WalkManeuver.Classify(C(0, 0), C(1, 0), C(0, 0)));
            Assert.AreEqual(WalkTurn.Left, WalkManeuver.Classify(C(5, 5), C(5, 4), C(6, 4)), "-Y then +X");
            Assert.AreEqual(WalkTurn.Right, WalkManeuver.Classify(C(5, 5), C(5, 4), C(4, 4)));
        }

        [Test]
        public void StartT_PutsTheClipEndOnTheNewPavementLine()
        {
            const double side = 0.45, forward = 0.42, lateral = 0.31;
            // Walking +X on the right-hand pavement (y offset -side), turning left (+Y): the outer corner, beyond the centre.
            double t = WalkManeuver.StartT(WalkTurn.Left, 1, 0, side, forward);
            Assert.AreEqual(1.0 + side - forward, t, 1e-9);
            // The clip ends at start + forward along X + lateral along Y; the new pavement line (going +Y, right-hand side
            // = +X) is x = centre + side.
            double endX = t + forward; // relative to the previous cell's centre; the turning cell's centre is at 1
            Assert.AreEqual(1.0 + side, endX, 1e-9, "on the outgoing right-hand pavement");
            // Turning right (-Y) from the same pavement: the inner corner, before the centre.
            t = WalkManeuver.StartT(WalkTurn.Right, 1, 0, side, forward);
            Assert.AreEqual(1.0 - side - forward, t, 1e-9);
            Assert.AreEqual(1.0 - side, t + forward, 1e-9, "new pavement line (going -Y, right-hand side = -X)");
            // Left-hand pavement (negative offset) swaps inner and outer.
            Assert.AreEqual(1.0 - side - forward, WalkManeuver.StartT(WalkTurn.Left, 1, 0, -side, forward), 1e-9);
            // Any heading: going -Y and turning left (+X): right-hand side of +X is -Y, against the travel.
            Assert.AreEqual(1.0 + side - forward, WalkManeuver.StartT(WalkTurn.Left, 0, -1, side, forward), 1e-9);
            // Dead end: the stop ends on the dead-end cell's centre.
            Assert.AreEqual(1.0 - 0.17, WalkManeuver.StartT(WalkTurn.Back, 1, 0, side, 0.17), 1e-9);
            Assert.IsTrue(double.IsPositiveInfinity(WalkManeuver.StartT(WalkTurn.Straight, 1, 0, side, forward)));
            Assert.Greater(lateral, 0.0);
        }

        [Test]
        public void PhaseRate_ArrivesOnTheEntryFrame_WithinAFewPercent()
        {
            const int cycle = 14;
            // 3.2 cycles to go from frame 5 to frame 0: 9 frames to the next 0, then whole cycles. Nearest: 9 + 3 x 14 = 51.
            double toGo = 3.2 * cycle;
            double rate = WalkManeuver.PhaseRate(5, 0, cycle, toGo);
            Assert.AreEqual(51.0 / toGo, rate, 1e-9);
            Assert.AreEqual(0.0, WalkManeuver.PhaseError(5 + rate * toGo, 0, cycle), 1e-9, "lands on frame 0");
            // The worst case (half a cycle out) over four cycles of approach stays within about 13%.
            rate = WalkManeuver.PhaseRate(7, 0, cycle, 4 * cycle);
            Assert.That(rate, Is.InRange(0.87, 1.13));
            // Already lined up: rate 1.
            Assert.AreEqual(1.0, WalkManeuver.PhaseRate(0, 0, cycle, 2 * cycle), 1e-9);
            // Clamped when there is too little room; 1 under a quarter frame to go or without an entry frame.
            Assert.AreEqual(WalkManeuver.MinRate, WalkManeuver.PhaseRate(13.5, 0, cycle, 6), 1e-9);
            Assert.AreEqual(WalkManeuver.MaxRate, WalkManeuver.PhaseRate(0.5, 0, cycle, 6), 1e-9);
            Assert.AreEqual(1.0, WalkManeuver.PhaseRate(3, 0, cycle, 0.2));
            Assert.AreEqual(1.0, WalkManeuver.PhaseRate(3, -1, cycle, 30));
        }

        [Test]
        public void PhaseError_IsTheShortWayRound()
        {
            Assert.AreEqual(1.0, WalkManeuver.PhaseError(13, 0, 14), 1e-9);
            Assert.AreEqual(2.0, WalkManeuver.PhaseError(2, 0, 14), 1e-9);
            Assert.AreEqual(0.5, WalkManeuver.PhaseError(28.5, 0, 14), 1e-9);
        }

        /// <summary>The rendered clips: every frame has a root offset, they start where the walk is and the turns really turn.</summary>
        [TestCase("catwalk", "front")]
        [TestCase("catwalk", "back")]
        [TestCase("texting", "front")] // v0.45.33: the texting boy turns the same way
        [TestCase("texting", "back")]
        public void WalkerSheets_HaveRootMotionClips(string walker, string view)
        {
            var spec = walker == "catwalk" ? RenderedWalkerImporter.Catwalk : RenderedWalkerImporter.Texting;
            var anim = AssetDatabase.LoadAssetAtPath<TownBuilder.CharacterAnimation>(spec.AnimationPath(view));
            Assert.NotNull(anim, "import the rendered walkers");
            Assert.IsTrue(anim.TryGetClip("walk", out var walk));
            foreach (var name in new[] { "turn_left", "turn_right", "walk_stop", "turn_back" })
            {
                Assert.IsTrue(anim.TryGetClip(name, out var clip), name);
                Assert.IsTrue(clip.HasRootMotion, $"{name}: a root offset per frame");
                Assert.AreEqual(0f, clip.RootAt(0).magnitude, 1e-3f, $"{name}: offsets start at 0");
                Assert.That(clip.enterWalkFrame, Is.InRange(0, walk.frameCount - 1), name);
                Assert.That(clip.exitWalkFrame, Is.InRange(0, walk.frameCount - 1), name);
                for (int k = 1; k < clip.frameCount; k++)
                    Assert.Less((clip.RootAt(k) - clip.RootAt(k - 1)).magnitude, 12f, $"{name}: no jumps (frame {k})");
            }

            // Seen on screen the front sheet walks to the lower left (-2, -1), the back sheet to the upper left (-2, 1).
            // Left turns end on the left of that line (anticlockwise), right turns on the right; the stop moves him on a
            // little, the turn back takes him the other way.
            anim.TryGetClip("turn_left", out var left);
            anim.TryGetClip("turn_right", out var right);
            anim.TryGetClip("walk_stop", out var stop);
            anim.TryGetClip("turn_back", out var back);
            var fwd = view == "front" ? new UnityEngine.Vector2(-2f, -1f) : new UnityEngine.Vector2(-2f, 1f);
            float Cross(UnityEngine.Vector2 v) => fwd.x * v.y - fwd.y * v.x;
            var l = left.RootAt(left.frameCount);
            var r = right.RootAt(right.frameCount);
            Assert.Greater(Cross(l), 0f, "turn_left ends on his left");
            Assert.Less(Cross(r), 0f, "turn_right ends on his right");
            Assert.Greater(UnityEngine.Vector2.Dot(stop.RootAt(stop.frameCount), fwd), 0f, "the stop moves him on");
            Assert.Less(UnityEngine.Vector2.Dot(back.RootAt(back.frameCount), fwd), 0f, "the turn back takes him back");
            Assert.Greater((l - r).magnitude, 20f, "left and right turns end in different places");
            foreach (var f in anim.Frames)
                Assert.LessOrEqual(System.Math.Max(f.texture.width, f.texture.height), 2048, "Android texture limit (every page)");
        }
    }
}
