using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>
    /// v0.45.36: which locked items a picker shows ahead of time. Only the items of the next level to unlock are shown (in grey);
    /// the ones further away stay hidden until then, so the player sees what comes next without a long row of locks.
    /// </summary>
    public static class UnlockPreview
    {
        /// <summary>The lowest unlock level among the locked items, or null when nothing is locked.</summary>
        public static int? NextLevel(IEnumerable<int> lockedUnlockLevels)
        {
            int? next = null;
            if (lockedUnlockLevels == null) return null;
            foreach (int level in lockedUnlockLevels)
                if (next == null || level < next.Value) next = level;
            return next;
        }

        /// <summary>Shown in the picker: every unlocked item, and the locked ones of the next level.</summary>
        public static bool IsShown(bool unlocked, int unlockLevel, int? nextLevel) => unlocked || (nextLevel.HasValue && unlockLevel == nextLevel.Value);
    }
}
