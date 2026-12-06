using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>What a strolling pedestrian is doing now (v0.45.27).</summary>
    public enum StrollState
    {
        /// <summary>On the move along the road (the only state that moves them).</summary>
        Walking,
        /// <summary>Playing the walk-to-activity transition, standing still.</summary>
        Stopping,
        /// <summary>Doing the activity (standing idle; later thinking, waving...), standing still.</summary>
        Activity,
        /// <summary>Playing the activity-to-walk transition, standing still.</summary>
        Starting,
    }

    /// <summary>
    /// One thing a strolling pedestrian stops to do (v0.45.27). Only "idle" exists today; thinking, looking around, waving,
    /// talking, stretching and so on are more entries with their own clips, durations and weights: nothing else changes.
    /// </summary>
    public sealed class StrollActivity
    {
        public readonly string Id;
        public readonly double MinSeconds, MaxSeconds;
        /// <summary>How often it is picked compared with the others.</summary>
        public readonly double Weight;
        /// <summary>Length of the transition into it (walk to activity) and out of it (activity to walk).</summary>
        public readonly double EnterSeconds, ExitSeconds;

        public StrollActivity(string id, double minSeconds, double maxSeconds, double weight, double enterSeconds, double exitSeconds)
        {
            Id = id;
            MinSeconds = Math.Max(0.0, Math.Min(minSeconds, maxSeconds));
            MaxSeconds = Math.Max(MinSeconds, maxSeconds);
            Weight = Math.Max(0.0, weight);
            EnterSeconds = Math.Max(0.0, enterSeconds);
            ExitSeconds = Math.Max(0.0, exitSeconds);
        }
    }

    /// <summary>
    /// v0.45.27: when a strolling pedestrian walks and when they stop for an activity. Walk for a random time, then, once
    /// the view says it is a good moment (a valid spot on the road, the right step), stop: transition in, the activity for a
    /// random time, transition out, walk again for a new random time. Every duration is drawn independently.
    /// Pure rules: the view moves the character only while <see cref="Moves"/>, and picks clips from <see cref="State"/>.
    /// </summary>
    public sealed class StrollSchedule
    {
        private readonly double _minWalk, _maxWalk;
        private readonly List<StrollActivity> _activities;
        private readonly Random _random;

        public StrollState State { get; private set; } = StrollState.Walking;
        /// <summary>The activity being done (null while walking).</summary>
        public StrollActivity Activity { get; private set; }
        /// <summary>Seconds spent in the current state.</summary>
        public double TimeInState { get; private set; }
        /// <summary>Seconds of walking left before they want to stop (can go below 0 while they look for a good spot).</summary>
        public double WalkLeft { get; private set; }
        /// <summary>Seconds of the activity left.</summary>
        public double ActivityLeft { get; private set; }
        /// <summary>How many times they have stopped (tests).</summary>
        public int Stops { get; private set; }

        public StrollSchedule(double minWalkSeconds, double maxWalkSeconds, IEnumerable<StrollActivity> activities, Random random)
        {
            _minWalk = Math.Max(0.0, Math.Min(minWalkSeconds, maxWalkSeconds));
            _maxWalk = Math.Max(_minWalk, maxWalkSeconds);
            _activities = new List<StrollActivity>();
            if (activities != null)
                foreach (var a in activities)
                    if (a != null && a.Weight > 0.0)
                        _activities.Add(a);
            _random = random ?? new Random();
            WalkLeft = Draw(_minWalk, _maxWalk);
        }

        public bool Moves => State == StrollState.Walking;

        /// <summary>True when the walk time is up and there is something to stop for: the view should stop at the next good spot.</summary>
        public bool WantsToStop => State == StrollState.Walking && WalkLeft <= 0.0 && _activities.Count > 0;

        /// <summary>Starts walking with part of a walk already done (spreads several walkers out at the start).</summary>
        public void SkipWalk(double seconds) => WalkLeft -= Math.Max(0.0, seconds);

        /// <summary>Stops for a randomly picked activity (only when <see cref="WantsToStop"/>).</summary>
        public bool Stop()
        {
            if (!WantsToStop) return false;
            Activity = Pick();
            ActivityLeft = Draw(Activity.MinSeconds, Activity.MaxSeconds);
            Stops++;
            Enter(Activity.EnterSeconds > 0.0 ? StrollState.Stopping : StrollState.Activity);
            return true;
        }

        /// <summary>
        /// v0.45.33: stops now for a given activity for <paramref name="minSeconds"/>..<paramref name="maxSeconds"/> (the view
        /// asks: e.g. standing a moment before crossing a road). False when not walking. Afterwards a new walk time is drawn.
        /// </summary>
        public bool StopFor(StrollActivity activity, double minSeconds, double maxSeconds)
        {
            if (State != StrollState.Walking || activity == null) return false;
            Activity = activity;
            ActivityLeft = Draw(Math.Max(0.0, Math.Min(minSeconds, maxSeconds)), Math.Max(minSeconds, maxSeconds));
            Stops++;
            Enter(Activity.EnterSeconds > 0.0 ? StrollState.Stopping : StrollState.Activity);
            return true;
        }

        /// <summary>v0.45.33: the activity with this id, or null.</summary>
        public StrollActivity Find(string id) => _activities.Find(a => a.Id == id);

        public void Tick(double dt)
        {
            if (dt <= 0.0) return;
            TimeInState += dt;
            switch (State)
            {
                case StrollState.Walking:
                    WalkLeft -= dt;
                    break;
                case StrollState.Stopping:
                    if (TimeInState >= Activity.EnterSeconds) Enter(StrollState.Activity, TimeInState - Activity.EnterSeconds);
                    break;
                case StrollState.Activity:
                    ActivityLeft -= dt;
                    if (ActivityLeft <= 0.0) Enter(Activity.ExitSeconds > 0.0 ? StrollState.Starting : StrollState.Walking);
                    break;
                case StrollState.Starting:
                    if (TimeInState >= Activity.ExitSeconds) Enter(StrollState.Walking, TimeInState - Activity.ExitSeconds);
                    break;
            }

            // A zero-length activity or a long tick can pass through several states.
            if (State == StrollState.Activity && ActivityLeft <= 0.0) Tick(1e-9);
        }

        private void Enter(StrollState state, double carried = 0.0)
        {
            State = state;
            TimeInState = 0.0;
            if (state == StrollState.Walking)
            {
                Activity = null;
                WalkLeft = Draw(_minWalk, _maxWalk) - carried;
            }
            else if (state == StrollState.Activity)
            {
                ActivityLeft -= carried;
            }
        }

        private StrollActivity Pick()
        {
            double total = 0.0;
            foreach (var a in _activities) total += a.Weight;
            double r = _random.NextDouble() * total;
            foreach (var a in _activities)
            {
                r -= a.Weight;
                if (r <= 0.0) return a;
            }

            return _activities[_activities.Count - 1];
        }

        private double Draw(double min, double max) => min + _random.NextDouble() * (max - min);
    }
}
