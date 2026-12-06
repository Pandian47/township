using System;
using System.Collections.Generic;
using NUnit.Framework;
using TownBuilder.Domain;
using TownBuilder.EditorTools;
using UnityEditor;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.27: walking and standing idle for rendered walkers (the catwalk boy).</summary>
    public sealed class StrollScheduleTests
    {
        private static StrollActivity Idle(double min = 3, double max = 8) => new StrollActivity("idle", min, max, 1, 0.25, 0.25);

        [Test]
        public void Walks_ForTheWalkTime_ThenWantsToStop()
        {
            var s = new StrollSchedule(8, 20, new[] { Idle() }, new Random(1));
            Assert.AreEqual(StrollState.Walking, s.State);
            Assert.That(s.WalkLeft, Is.InRange(8.0, 20.0));
            double walk = s.WalkLeft;
            s.Tick(walk - 0.01);
            Assert.IsFalse(s.WantsToStop);
            s.Tick(0.02);
            Assert.IsTrue(s.WantsToStop);
            Assert.IsTrue(s.Moves, "keeps walking until the view finds a good spot");
        }

        [Test]
        public void Stop_GoesThroughTransition_Activity_Transition_BackToWalking()
        {
            var s = new StrollSchedule(8, 20, new[] { Idle() }, new Random(2));
            s.Tick(s.WalkLeft + 0.01);
            Assert.IsTrue(s.Stop());
            Assert.AreEqual(StrollState.Stopping, s.State);
            Assert.IsFalse(s.Moves);
            Assert.AreEqual("idle", s.Activity.Id);
            double idle = s.ActivityLeft;
            Assert.That(idle, Is.InRange(3.0, 8.0));
            s.Tick(0.26);
            Assert.AreEqual(StrollState.Activity, s.State);
            s.Tick(idle - 0.02);
            Assert.AreEqual(StrollState.Activity, s.State);
            s.Tick(0.03);
            Assert.AreEqual(StrollState.Starting, s.State);
            Assert.IsFalse(s.Moves);
            s.Tick(0.26);
            Assert.AreEqual(StrollState.Walking, s.State);
            Assert.IsTrue(s.Moves);
            Assert.That(s.WalkLeft, Is.InRange(7.9, 20.0), "a fresh walk time");
            Assert.AreEqual(1, s.Stops);
        }

        [Test]
        public void Durations_AreDrawnIndependently_EachCycle()
        {
            var s = new StrollSchedule(8, 20, new[] { Idle() }, new Random(3));
            var walks = new HashSet<int>();
            var idles = new HashSet<int>();
            for (int i = 0; i < 20; i++)
            {
                walks.Add((int)(s.WalkLeft * 100));
                s.Tick(s.WalkLeft + 0.001);
                Assert.IsTrue(s.Stop());
                idles.Add((int)(s.ActivityLeft * 100));
                Assert.That(s.ActivityLeft, Is.InRange(3.0, 8.0));
                for (int k = 0; k < 2000 && !s.Moves; k++) s.Tick(0.05);
                Assert.IsTrue(s.Moves);
            }

            Assert.Greater(walks.Count, 15, "walk times vary");
            Assert.Greater(idles.Count, 15, "idle times vary");
        }

        [Test]
        public void NoActivities_NeverStops()
        {
            var s = new StrollSchedule(1, 2, new StrollActivity[0], new Random(4));
            s.Tick(100);
            Assert.IsFalse(s.WantsToStop);
            Assert.IsFalse(s.Stop());
            Assert.IsTrue(s.Moves);
        }

        [Test]
        public void Activities_PickedByWeight()
        {
            var acts = new[] { new StrollActivity("idle", 1, 1, 3, 0, 0), new StrollActivity("wave", 1, 1, 1, 0, 0), new StrollActivity("never", 1, 1, 0, 0, 0) };
            var s = new StrollSchedule(0, 0, acts, new Random(5));
            var count = new Dictionary<string, int> { ["idle"] = 0, ["wave"] = 0 };
            for (int i = 0; i < 400; i++)
            {
                s.Tick(0.001);
                Assert.IsTrue(s.Stop());
                count[s.Activity.Id]++;
                s.Tick(2.0); // the activity (1 s) and both zero-length transitions
                Assert.IsTrue(s.Moves);
            }

            Assert.That(count["idle"], Is.InRange(240, 360));
            Assert.That(count["wave"], Is.InRange(40, 160));
        }

        [TestCase("catwalk_front")]
        [TestCase("catwalk_back")]
        public void CatwalkSheets_HaveIdleAndTransitions(string id)
        {
            string view = id.EndsWith("front") ? "front" : "back";
            var anim = AssetDatabase.LoadAssetAtPath<TownBuilder.CharacterAnimation>(RenderedWalkerImporter.Catwalk.AnimationPath(view));
            Assert.NotNull(anim, "import the rendered walkers");
            // v0.45.32: the old 180-degree "turn" gave way to the root-motion clips (see WalkManeuverTests).
            foreach (var clip in new[] { "walk", "stop", "idle", "start", "turn_left", "turn_right", "walk_stop", "turn_back" })
                Assert.IsTrue(anim.TryGetClip(clip, out var c) && c.frameCount > 0 && c.firstFrame + c.frameCount <= anim.Frames.Count, clip);
            anim.TryGetClip("walk", out var walk);
            Assert.That(anim.StopFrame, Is.InRange(walk.firstFrame, walk.firstFrame + walk.frameCount - 1), "the walk frame the stop starts from");
            anim.TryGetClip("stop", out var stop);
            Assert.That(stop.frameCount / anim.FramesPerSecond, Is.InRange(0.2f, 0.35f), "walk to idle in 0.2-0.35 s");
            anim.TryGetClip("start", out var start);
            Assert.That(start.frameCount / anim.FramesPerSecond, Is.InRange(0.2f, 0.35f), "idle to walk in 0.2-0.35 s");
            foreach (var s in anim.Frames) Assert.NotNull(s);
        }

        /// <summary>v0.45.28: the texting boy (C07): walk, then "texting_in", "texting", "texting_out"; v0.45.33: and the turns.</summary>
        [TestCase("front")]
        [TestCase("back")]
        public void TextingSheets_HaveWalkAndTextingClips(string view)
        {
            var anim = AssetDatabase.LoadAssetAtPath<TownBuilder.CharacterAnimation>(RenderedWalkerImporter.Texting.AnimationPath(view));
            Assert.NotNull(anim, "import the rendered walkers");
            // v0.45.33: and the root-motion turns (see WalkManeuverTests).
            foreach (var clip in new[] { "walk", "texting_in", "texting", "texting_out", "turn_left", "turn_right", "walk_stop", "turn_back" })
                Assert.IsTrue(anim.TryGetClip(clip, out var c) && c.frameCount > 0 && c.firstFrame + c.frameCount <= anim.Frames.Count, clip);
            Assert.IsFalse(anim.TryGetClip("turn", out _), "no old 180-degree turn clip");
            anim.TryGetClip("walk", out var walk);
            Assert.That(anim.StopFrame, Is.InRange(walk.firstFrame, walk.firstFrame + walk.frameCount - 1));
            anim.TryGetClip("texting_in", out var into);
            Assert.That(into.frameCount / anim.FramesPerSecond, Is.InRange(0.2f, 0.35f));
            anim.TryGetClip("texting", out var loop);
            Assert.That(loop.frameCount / 8f, Is.InRange(8f, 12.5f), "a texting loop of 8-12 s at 8 fps");
            foreach (var s in anim.Frames)
            {
                Assert.NotNull(s);
                Assert.LessOrEqual(System.Math.Max(s.texture.width, s.texture.height), 2048, "Android texture limit (every page)");
            }
        }
    }
}
