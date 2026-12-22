namespace TownBuilder.Domain
{
    /// <summary>
    /// v0.45.54: the Silo is a default building like the Barn (one in every town, not sold in the shop). A town saved with more
    /// than one keeps the first; each extra one becomes <see cref="SpacePerSilo"/> barn space
    /// (<see cref="PlayerSaveData.keptSiloStorage"/>), so no one has less room than before. Its old guide task is dropped.
    /// </summary>
    public static class DefaultSilo
    {
        public const string SiloId = "silo";
        public const string TaskId = "guide_build_silo";
        public const int SpacePerSilo = 30;

        public static void Apply(SaveData data)
        {
            if (data?.buildings == null) return;
            data.player ??= new PlayerSaveData();
            bool kept = false;
            int removed = data.buildings.RemoveAll(b =>
            {
                if (b == null || b.definitionId != SiloId) return false;
                if (!kept) { kept = true; return false; }
                return true;
            });
            data.player.keptSiloStorage += removed * SpacePerSilo;
            data.tasks?.RemoveAll(t => t != null && t.taskId == TaskId);
        }
    }
}
