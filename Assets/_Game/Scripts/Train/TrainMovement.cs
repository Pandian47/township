using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Smooth one-dimensional movement of the train along its path: it speeds up with a constant acceleration to its cruising speed and,
    /// when it must stop, slows down with a constant deceleration so that it comes to rest exactly on the target. Frame-rate independent
    /// (everything is integrated with the frame time), no engine objects, so it is easy to test.
    /// </summary>
    public sealed class TrainMovement
    {
        /// <summary>The slowest the train moves while it is still approaching a stopping point (so it always gets there).</summary>
        private const float CrawlSpeed = 0.06f;

        public float Position { get; private set; }

        /// <summary>Current speed in cells per second (always positive; the direction is towards the target).</summary>
        public float Speed { get; private set; }

        /// <summary>Which way the train last moved: +1 or -1 (0 before it moved).</summary>
        public float Direction { get; private set; }

        /// <summary>Puts the train at <paramref name="position"/>, at rest.</summary>
        public void Reset(float position)
        {
            Position = position;
            Speed = 0f;
            Direction = 0f;
        }

        /// <summary>The distance the train needs to stop from its current speed.</summary>
        public float BrakingDistance(float deceleration) => Speed * Speed / (2f * Mathf.Max(0.0001f, deceleration));

        /// <summary>
        /// Moves one frame towards <paramref name="target"/>. With <paramref name="stopAtTarget"/> the train brakes to a halt on it,
        /// otherwise it drives on at speed (the caller hides it or switches state when it passes). True when the target is reached.
        /// </summary>
        public bool Step(float target, float maxSpeed, float acceleration, float deceleration, bool stopAtTarget, float dt)
        {
            float distance = target - Position;
            float remaining = Mathf.Abs(distance);
            if (remaining < 0.0001f)
            {
                Position = target;
                if (stopAtTarget) Speed = 0f;
                return true;
            }

            Direction = Mathf.Sign(distance);
            float wanted = maxSpeed;
            if (stopAtTarget) wanted = Mathf.Min(wanted, Mathf.Sqrt(2f * Mathf.Max(0.0001f, deceleration) * remaining));
            wanted = Mathf.Max(wanted, stopAtTarget ? CrawlSpeed : maxSpeed * 0.1f);

            if (Speed < wanted) Speed = Mathf.Min(wanted, Speed + acceleration * dt);
            else if (stopAtTarget) Speed = wanted; // braking: follow the stopping curve exactly (a constant deceleration), so it arrives at rest
            else Speed = Mathf.Max(wanted, Speed - deceleration * dt);

            float move = Speed * dt;
            if (move >= remaining)
            {
                Position = target;
                if (stopAtTarget) Speed = 0f;
                return true;
            }

            Position += Direction * move;
            return false;
        }
    }
}
