using System;

namespace TownBuilder.Domain
{
    /// <summary>
    /// v0.45.34: two rendered walkers who walk the streets side by side as a pair (the talking couple). The leader walks the
    /// route and keeps the shared walk/stop schedule; the companion goes exactly where she goes, a little across the pavement.
    /// Their walks have different strides and cycle lengths, so:
    /// <list type="bullet">
    /// <item>the companion's walk is played at the frame rate that makes his stride cover the leader's speed (no foot sliding:
    /// <see cref="CompanionFps"/>);</item>
    /// <item>they stop together only when both are on their own stop frame (each one's stop clip starts from that pose), so
    /// while the leader wants to stop the companion's walk is played a few percent faster or slower to arrive on his stop frame
    /// when she arrives on hers (<see cref="CompanionRate"/>, <see cref="InStep"/>).</item>
    /// </list>
    /// Walk frames are counted from the walk clip's first frame (0 .. cycle - 1). Engine-free, tested in EditMode.
    /// </summary>
    public static class WalkingPair
    {
        /// <summary>How far (walk frames, either way round) the companion may be from his stop frame when they stop.</summary>
        public const double MaxStopError = 1.0;

        /// <summary>How many of the leader's next stop frames the companion may aim at (the soonest he reaches nearest rate 1).</summary>
        public const int Horizon = 6;

        /// <summary>The companion's walk is played at most this much slower or faster to line up (barely visible).</summary>
        public const double GentleMinRate = 0.88, GentleMaxRate = 1.12;

        /// <summary>
        /// The companion's walk frame rate: his stride (world units per walk frame) covering the leader's speed (world units per
        /// second). 0 when either is unknown.
        /// </summary>
        public static double CompanionFps(double leaderWorldPerSecond, double companionStrideWorld)
        {
            if (leaderWorldPerSecond <= 0.0 || companionStrideWorld <= 0.0) return 0.0;
            return leaderWorldPerSecond / companionStrideWorld;
        }

        /// <summary>Seconds until the leader's walk (at <paramref name="leaderPhase"/>, playing at <paramref name="leaderFps"/>) is next on her stop frame.</summary>
        public static double SecondsToLeaderStop(double leaderPhase, int leaderStop, int leaderCycle, double leaderFps)
        {
            if (leaderCycle <= 0 || leaderStop < 0 || leaderFps <= 0.0) return double.PositiveInfinity;
            return Mod(leaderStop - leaderPhase, leaderCycle) / leaderFps;
        }

        /// <summary>
        /// The companion's walk playback rate (1 = as computed by <see cref="CompanionFps"/>) that brings him to his stop frame
        /// when the leader next reaches hers. Within <see cref="WalkManeuver.MinRate"/>..<see cref="WalkManeuver.MaxRate"/>.
        /// </summary>
        public static double CompanionRate(double leaderPhase, int leaderStop, int leaderCycle, double leaderFps,
            double companionPhase, int companionStop, int companionCycle, double companionFps)
        {
            double seconds = SecondsToLeaderStop(leaderPhase, leaderStop, leaderCycle, leaderFps);
            if (double.IsInfinity(seconds) || companionFps <= 0.0 || companionCycle <= 0 || companionStop < 0) return 1.0;
            // Aim at the soonest of her next few stop frames he can reach on his own stop frame within the gentle limits
            // (a big phase difference is made up over several of her steps); if none, the one closest to rate 1.
            // (Always the soonest reachable one: aiming further ahead every time would never arrive.)
            double need = Mod(companionStop - companionPhase, companionCycle);
            double best = 1.0, bestErr = double.MaxValue;
            for (int j = 0; j < Horizon; j++)
            {
                double framesToGo = (seconds + j * leaderCycle / leaderFps) * companionFps;
                if (framesToGo < 0.25) continue;
                double k = Math.Max(0.0, Math.Round((framesToGo - need) / companionCycle));
                double rate = (need + k * companionCycle) / framesToGo;
                if (rate >= GentleMinRate && rate <= GentleMaxRate) return rate;
                double err = Math.Abs(rate - 1.0);
                if (err < bestErr - 1e-9) { best = rate; bestErr = err; }
            }

            return Math.Max(WalkManeuver.MinRate, Math.Min(WalkManeuver.MaxRate, best));
        }

        /// <summary>True when the companion's walk is close enough to his stop frame to stop with the leader (no pop).</summary>
        public static bool InStep(double companionPhase, int companionStop, int companionCycle) =>
            companionStop < 0 || WalkManeuver.PhaseError(companionPhase, companionStop, companionCycle) <= MaxStopError;

        private static double Mod(double a, double m) => ((a % m) + m) % m;
    }
}
