using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>What happened when a harvest stroke reached a ripe field or tree.</summary>
    public enum HarvestOutcome
    {
        /// <summary>The crop went into the barn.</summary>
        Harvested,
        /// <summary>Nothing was harvested here (not ripe, not a field...): carry on to the next one.</summary>
        Skipped,
        /// <summary>The barn is full: the rest of the stroke harvests nothing.</summary>
        StopStroke,
    }

    /// <summary>
    /// v0.45.37: one finger stroke with the sickle. Every ripe field or fruit tree the finger passes over is harvested, each one
    /// once (a tree starts growing again right away). A full barn stops the stroke, so the player gets one message and not one
    /// per field. The finger's path is walked with <see cref="SowingStroke.StepsBetween"/>, like sowing.
    /// </summary>
    public sealed class HarvestStroke
    {
        private readonly HashSet<string> _tried = new HashSet<string>();

        /// <summary>Fields and trees harvested so far by this stroke.</summary>
        public int Harvested { get; private set; }

        /// <summary>True once the barn was full: nothing more is harvested until the finger lifts.</summary>
        public bool Stopped { get; private set; }

        /// <summary>
        /// True the first time the stroke reaches this plot (try to harvest it now); false for no plot, a plot already tried in
        /// this stroke, or once the stroke has stopped.
        /// </summary>
        public bool ShouldTry(string plotId) => !Stopped && !string.IsNullOrEmpty(plotId) && _tried.Add(plotId);

        public void Record(HarvestOutcome outcome)
        {
            if (outcome == HarvestOutcome.Harvested) Harvested++;
            else if (outcome == HarvestOutcome.StopStroke) Stopped = true;
        }
    }
}
