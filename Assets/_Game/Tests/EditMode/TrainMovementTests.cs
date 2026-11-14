using NUnit.Framework;
using UnityEngine;

namespace TownBuilder.Tests
{
    public sealed class TrainMovementTests
    {
        private static int Drive(TrainMovement movement, float target, float maxSpeed, bool stop, out float peak, float dt = 1f / 60f)
        {
            peak = 0f;
            for (int frames = 1; frames <= 20_000; frames++)
            {
                bool done = movement.Step(target, maxSpeed, 1.2f, 1.5f, stop, dt);
                peak = Mathf.Max(peak, movement.Speed);
                if (done) return frames;
            }

            return -1;
        }

        [Test]
        public void Movement_SpeedsUpSmoothly_ThenBrakesOntoTheTarget()
        {
            var movement = new TrainMovement();
            movement.Reset(0f);
            float last = 0f, lastSpeed = 0f, maxJump = 0f;
            bool done = false;
            for (int i = 0; i < 20_000 && !done; i++)
            {
                done = movement.Step(20f, 2.5f, 1.2f, 1.5f, true, 1f / 60f);
                maxJump = Mathf.Max(maxJump, Mathf.Abs(movement.Speed - lastSpeed));
                Assert.GreaterOrEqual(movement.Position, last - 0.0001f, "never goes backwards");
                last = movement.Position;
                lastSpeed = movement.Speed;
            }

            Assert.IsTrue(done);
            Assert.AreEqual(20f, movement.Position, 0.0001f, "stops exactly on the stopping point");
            Assert.AreEqual(0f, movement.Speed, 0.0001f, "and is standing still");
            Assert.Less(maxJump, 0.1f, "the speed changes a little every frame, never in a jump");
        }

        [Test]
        public void Movement_ReachesTheCruisingSpeed_WhenThereIsRoom()
        {
            var movement = new TrainMovement();
            movement.Reset(0f);
            Drive(movement, 40f, 2.5f, true, out float peak);
            Assert.AreEqual(2.5f, peak, 0.001f);
        }

        [Test]
        public void Movement_ShortTrip_NeverGetsAsFastAsCruising_ButStillStopsExactly()
        {
            var movement = new TrainMovement();
            movement.Reset(0f);
            int frames = Drive(movement, 1.5f, 2.5f, true, out float peak);
            Assert.Greater(frames, 0);
            Assert.Less(peak, 2.5f);
            Assert.AreEqual(1.5f, movement.Position, 0.0001f);
        }

        [Test]
        public void Movement_DrivesBackwards_ToTheSamePoint()
        {
            var movement = new TrainMovement();
            movement.Reset(40f);
            Drive(movement, 16f, 2f, true, out _);
            Assert.AreEqual(16f, movement.Position, 0.0001f);
            Assert.AreEqual(-1f, movement.Direction);
        }

        [Test]
        public void Movement_PassingThrough_DoesNotSlowDown()
        {
            var movement = new TrainMovement();
            movement.Reset(0f);
            for (int i = 0; i < 20_000; i++)
            {
                if (movement.Step(30f, 2.5f, 1.2f, 1.5f, false, 1f / 60f)) break;
                if (movement.Position > 25f) Assert.AreEqual(2.5f, movement.Speed, 0.001f, "still at full speed when it passes the exit");
            }

            Assert.AreEqual(30f, movement.Position, 0.0001f);
        }

        [Test]
        public void Movement_IsIndependentOfTheFrameRate()
        {
            float Time(float dt)
            {
                var movement = new TrainMovement();
                movement.Reset(0f);
                int frames = Drive(movement, 24f, 2.5f, true, out _, dt);
                return frames * dt;
            }

            Assert.AreEqual(Time(1f / 120f), Time(1f / 20f), 0.5f, "20 fps and 120 fps take the same time");
        }

        [Test]
        public void Path_PlacesEveryPointByDistance_AlsoBeyondItsEnds()
        {
            var straight = new TrainPath(new[] { new Vector2(9f, 13f), new Vector2(9f, 60f) });
            Assert.AreEqual(47f, straight.Length, 0.0001f);
            Assert.AreEqual(new Vector2(9f, 13f), straight.PointAt(0f));
            Assert.AreEqual(new Vector2(9f, 33f), straight.PointAt(20f));
            Assert.AreEqual(new Vector2(9f, 8f), straight.PointAt(-5f), "before the start: inside the mountain");
            Assert.AreEqual(new Vector2(9f, 70f), straight.PointAt(57f), "past the end: beyond the visible railway");
            Assert.AreEqual(new Vector2(0f, 1f), straight.DirectionAt(10f));

            // Wagons are the locomotive's distance minus a spacing: always on the same line, always the same gap.
            for (float head = 0f; head < 40f; head += 3.7f)
                for (int wagon = 1; wagon <= 5; wagon++)
                    Assert.AreEqual(wagon * 0.9f, Vector2.Distance(straight.PointAt(head), straight.PointAt(head - wagon * 0.9f)), 0.0001f);
        }

        [Test]
        public void Path_FollowsBends()
        {
            var bent = new TrainPath(new[] { new Vector2(0f, 0f), new Vector2(0f, 10f), new Vector2(10f, 10f) });
            Assert.AreEqual(20f, bent.Length, 0.0001f);
            Assert.AreEqual(new Vector2(0f, 5f), bent.PointAt(5f));
            Assert.AreEqual(new Vector2(5f, 10f), bent.PointAt(15f));
            Assert.AreEqual(new Vector2(1f, 0f), bent.DirectionAt(15f));
            Assert.Throws<System.ArgumentException>(() => new TrainPath(new[] { new Vector2(1f, 1f) }));
        }
    }
}
