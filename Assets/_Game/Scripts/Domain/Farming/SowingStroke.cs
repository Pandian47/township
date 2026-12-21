using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>What happened when a sowing stroke reached a field.</summary>
    public enum SowOutcome
    {
        /// <summary>The field was planted.</summary>
        Planted,
        /// <summary>Nothing was planted here (not a field, already growing...): carry on to the next field.</summary>
        Skipped,
        /// <summary>No field can be planted with this crop any more (out of coins, locked): the rest of the stroke plants nothing.</summary>
        StopStroke,
    }

    /// <summary>
    /// v0.45.36: one finger stroke that sows a crop across fields. The player picks a seed up from the crop bar and drags it over
    /// the fields; every empty field the finger passes over is planted, each one once. The stroke remembers which fields it has
    /// already tried and stops for good after a failure that no other field would avoid (not enough coins). The finger can move
    /// far between two frames, so the path between two finger positions is walked in small steps (<see cref="StepsBetween"/>)
    /// and no field in between is skipped.
    /// </summary>
    public sealed class SowingStroke
    {
        /// <summary>Screen pixels between two points tested along the finger's path (a field is far wider than this).</summary>
        public const float DefaultSpacing = 24f;

        private readonly HashSet<string> _tried = new HashSet<string>();

        public SowingStroke(string cropId)
        {
            CropId = cropId;
        }

        public string CropId { get; }

        /// <summary>Fields planted so far by this stroke.</summary>
        public int Planted { get; private set; }

        /// <summary>True once a failure ended the stroke: nothing more is planted until the finger lifts.</summary>
        public bool Stopped { get; private set; }

        /// <summary>
        /// True the first time the stroke reaches this field (try to plant it now); false for no field, a field already tried in
        /// this stroke, or once the stroke has stopped.
        /// </summary>
        public bool ShouldTry(string plotId) => !Stopped && !string.IsNullOrEmpty(plotId) && _tried.Add(plotId);

        public void Record(SowOutcome outcome)
        {
            if (outcome == SowOutcome.Planted) Planted++;
            else if (outcome == SowOutcome.StopStroke) Stopped = true;
        }

        /// <summary>
        /// How many points to test on the way from one finger position to the next: at least 1 (the new position), more when the
        /// finger moved further than <paramref name="spacing"/>. Point i of n is at from + (to - from) * i / n, for i = 1..n.
        /// </summary>
        public static int StepsBetween(float fromX, float fromY, float toX, float toY, float spacing = DefaultSpacing)
        {
            if (spacing <= 0f) return 1;
            double dx = toX - fromX;
            double dy = toY - fromY;
            double distance = Math.Sqrt(dx * dx + dy * dy);
            return Math.Max(1, (int)Math.Ceiling(distance / spacing));
        }
    }
}
