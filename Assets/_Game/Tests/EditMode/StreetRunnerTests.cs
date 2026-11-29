using System.Collections.Generic;
using NUnit.Framework;
using TownBuilder.Domain;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.1: the street dog's movement rules (sit → stand up → run → slow down → sit → turn round).</summary>
    public sealed class StreetRunnerTests
    {
        private const double Stride = 0.03;  // world units per run frame
        private const double Fps = 24;

        private static RunnerSettings Settings(double length = 9, double start = 4.5, int dir = -1, double? speed = null) => new RunnerSettings
        {
            PathLength = length,
            StartPosition = start,
            StartDirection = dir,
            FramesPerSecond = Fps,
            StridePerFrame = Stride,
            RunSpeed = speed ?? Stride * Fps,
            SitSeconds = 2,
            SlowFactor = 0.5,
            Sit = new FrameClip("sit", 0, 20, false),
            StandUp = new FrameClip("stand_up", 20, 4, false),
            RunStart = new FrameClip("run_start", 24, 14, false),
            Run = new FrameClip("run", 38, 23, true),
            StopFrame = 49,
        };

        [Test]
        public void SitsAndStandsUp_WithoutMoving_ThenRunsTheWayItFaces()
        {
            var r = new StreetRunner(Settings());
            Assert.AreEqual(RunnerState.Sitting, r.State);
            Assert.AreEqual(0, r.Frame);
            double start = r.Position;
            while (r.State == RunnerState.Sitting || r.State == RunnerState.StandingUp)
            {
                Assert.AreEqual(start, r.Position, "no moving while sitting or standing up");
                Assert.That(r.Frame, Is.InRange(0, 23));
                r.Step(1 / 60.0);
            }

            Assert.AreEqual(RunnerState.Starting, r.State);
            for (int i = 0; i < 120; i++) r.Step(1 / 60.0);
            Assert.Less(r.Position, start, "ran towards position 0 (direction -1)");
            Assert.AreEqual(RunnerState.Running, r.State);
            Assert.That(r.Frame, Is.InRange(38, 60));
        }

        [Test]
        public void Sitting_PlaysTheTailWagForwardsAndBackwards_NoJumps()
        {
            var r = new StreetRunner(Settings());
            int previous = r.Frame;
            for (int i = 0; i < 24 * 2; i++)
            {
                r.Step(1 / 24.0);
                if (r.State != RunnerState.Sitting) break;
                Assert.LessOrEqual(System.Math.Abs(r.Frame - previous), 1, $"{previous} → {r.Frame}");
                previous = r.Frame;
            }
        }

        [Test]
        public void WhileRunning_EveryFrameMovesExactlyOneStride_PawsDoNotSlide()
        {
            var r = new StreetRunner(Settings(length: 30, start: 29));
            RunUntil(r, RunnerState.Running);
            int frame = r.Frame;
            double at = r.Position;
            int checkedFrames = 0;
            while (r.State == RunnerState.Running || r.State == RunnerState.Stopping)
            {
                r.Step(1 / 1200.0);
                if (r.Frame == frame || r.State == RunnerState.SittingDown) continue;
                // Measured from frame change to frame change (both at the same phase), so it is exactly the stride.
                Assert.AreEqual(Stride, System.Math.Abs(r.Position - at), Stride * 0.06, $"frame {frame} → {r.Frame} at speed {r.Speed:0.###}");
                frame = r.Frame;
                at = r.Position;
                checkedFrames++;
            }

            Assert.Greater(checkedFrames, 100, "checked full-speed and slowing frames");
        }

        [Test]
        public void RunLoop_PlaysAt24Fps_WhenTheSpeedMatchesTheStride()
        {
            var r = new StreetRunner(Settings(length: 30, start: 29));
            RunUntil(r, RunnerState.Running);
            Assert.AreEqual(24.0, r.FrameRate, 1e-9);
            var custom = new StreetRunner(Settings(length: 30, start: 29, speed: Stride * 12));
            RunUntil(custom, RunnerState.Running);
            Assert.AreEqual(12.0, custom.FrameRate, 1e-9, "a slower speed slows the legs to match");
        }

        [Test]
        public void NearTheEnd_SlowsDown_StopsOnTheStopFrame_SitsDown_AndTurnsRound()
        {
            var r = new StreetRunner(Settings());
            RunUntil(r, RunnerState.Stopping);
            Assert.LessOrEqual(r.Remaining, r.BrakingDistance + Stride);

            var seen = new List<int>();
            double lastSpeed = r.Speed;
            while (r.State == RunnerState.Stopping)
            {
                r.Step(1 / 60.0);
                if (r.State == RunnerState.Stopping)
                {
                    Assert.LessOrEqual(r.Speed, lastSpeed + 1e-9, "only slows down");
                    lastSpeed = r.Speed;
                }

                if (seen.Count == 0 || seen[seen.Count - 1] != r.Frame) seen.Add(r.Frame);
            }

            Assert.AreEqual(RunnerState.SittingDown, r.State);
            Assert.Contains(49, seen, "the run ended on its stop frame");
            Assert.GreaterOrEqual(r.Position, 0, "stopped before the end of the street");
            Assert.AreEqual(0, r.Speed);

            double stoppedAt = r.Position;
            var down = new List<int> { r.Frame };
            while (r.State == RunnerState.SittingDown)
            {
                r.Step(1 / 60.0);
                if (down[down.Count - 1] != r.Frame) down.Add(r.Frame);
                Assert.AreEqual(stoppedAt, r.Position, "no moving while sitting down");
            }

            CollectionAssert.AreEqual(new[] { 23, 22, 21, 20, 19 }, down, "the stand-up frames backwards, then seated");
            Assert.AreEqual(RunnerState.Sitting, r.State);
            Assert.AreEqual(1, r.Direction, "turned round");
            Assert.AreEqual(1, r.Turns);
        }

        [Test]
        public void GoesBackAndForth_StayingOnTheStreet()
        {
            var r = new StreetRunner(Settings());
            double min = double.MaxValue, max = double.MinValue;
            for (int i = 0; i < 60 * 90 && r.Turns < 3; i++)
            {
                r.Step(1 / 60.0);
                min = System.Math.Min(min, r.Position);
                max = System.Math.Max(max, r.Position);
                Assert.That(r.Position, Is.InRange(0.0, 9.0));
            }

            Assert.AreEqual(3, r.Turns, "turned at both ends");
            Assert.Less(min, 4.5 - 3, "covered the street one way");
            Assert.Greater(max, 4.5 + 3, "and the other");
        }

        [Test]
        public void SameResult_WhateverTheFrameRate()
        {
            var a = new StreetRunner(Settings());
            var b = new StreetRunner(Settings());
            var c = new StreetRunner(Settings());
            for (int i = 0; i < 30 * 7; i++) a.Step(1 / 30.0);
            for (int i = 0; i < 144 * 7; i++) b.Step(1 / 144.0);
            c.Step(7.0); // one big hitch
            Assert.AreEqual(a.Position, b.Position, Stride);
            Assert.AreEqual(a.Position, c.Position, Stride);
            Assert.AreEqual(a.State, b.State);
            Assert.LessOrEqual(System.Math.Abs(a.Frame - b.Frame), 1);
        }

        [Test]
        public void ShortStreet_StopsAtTheEnd_WithoutOvershooting()
        {
            var r = new StreetRunner(Settings(length: 0.5, start: 0.25));
            for (int i = 0; i < 60 * 30; i++)
            {
                r.Step(1 / 60.0);
                Assert.That(r.Position, Is.InRange(0.0, 0.5));
            }

            Assert.Greater(r.Turns, 0);
        }

        private static void RunUntil(StreetRunner r, RunnerState state)
        {
            for (int i = 0; i < 60 * 60 && r.State != state; i++) r.Step(1 / 60.0);
            Assert.AreEqual(state, r.State);
        }
    }
}
