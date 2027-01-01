using System;

namespace TownBuilder.Domain
{
    /// <summary>Which growth picture a crop shows. The last picture always means "ripe: can be harvested".</summary>
    public static class GrowthStages
    {
        /// <summary>
        /// Index of the picture for a growth progress of 0..1. The last one is only shown when the crop is ripe. With
        /// <paramref name="nearlyRipeSeconds"/> above 0 (v0.45.41) the one before it is shown for that many seconds before the crop
        /// is ripe, and the earlier pictures share the time before that equally; with 0 all growing pictures share the time equally.
        /// -1 when there are no pictures.
        /// </summary>
        public static int IndexFor(float progress, int stageCount, int growSeconds, int nearlyRipeSeconds = 0)
        {
            if (stageCount <= 0) return -1;
            int ripe = stageCount - 1;
            if (ripe == 0 || progress >= 1f) return ripe;
            float total = Math.Max(1, growSeconds);
            float elapsed = Math.Max(0f, progress) * total;
            int sharing = ripe; // pictures that share the time equally
            float shared = total;
            if (nearlyRipeSeconds > 0 && ripe >= 2)
            {
                sharing = ripe - 1;
                shared = Math.Max(0f, total - nearlyRipeSeconds);
                if (elapsed >= shared) return ripe - 1;
            }

            return Math.Min(sharing - 1, (int)(elapsed / shared * sharing));
        }

        /// <summary>Growth progress (0..1) at which a picture first shows: the opposite of <see cref="IndexFor"/>.</summary>
        public static float StartOf(int index, int stageCount, int growSeconds, int nearlyRipeSeconds = 0)
        {
            int ripe = stageCount - 1;
            if (index <= 0 && ripe > 0) return 0f;
            if (index >= ripe) return 1f;
            if (nearlyRipeSeconds <= 0 || ripe < 2) return (float)index / ripe;
            float total = Math.Max(1, growSeconds);
            float shared = Math.Max(0f, total - nearlyRipeSeconds);
            return index == ripe - 1 ? shared / total : shared * index / (ripe - 1) / total;
        }

        /// <summary>
        /// True when the crop moves in the wind (v0.45.41): only full-grown plants do, so the ripe picture and, for a crop that
        /// has one, the "nearly ripe" picture before it (wheat: 4th and 5th). Younger plants stand still.
        /// </summary>
        public static bool SwaysAt(float progress, int stageCount, int growSeconds, int nearlyRipeSeconds = 0)
        {
            int index = IndexFor(progress, stageCount, growSeconds, nearlyRipeSeconds);
            if (index < 0) return false;
            int first = nearlyRipeSeconds > 0 && stageCount >= 3 ? stageCount - 2 : stageCount - 1;
            return index >= first;
        }
    }
}
