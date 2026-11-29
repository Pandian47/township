using System;
using System.Collections.Generic;

namespace TownBuilder.Domain
{
    /// <summary>
    /// The town's population (v0.44.0): the people living in its buildings. Each building type has a number of residents
    /// (homes most, the Town Hall some, most other buildings none); a building only counts once it is built (not while it is
    /// a construction site). Population is a requirement (e.g. for land expansion), never spent.
    /// </summary>
    public static class TownPopulation
    {
        /// <param name="residentsOf">Residents of a building type (definition id), 0 if none.</param>
        /// <param name="isBuilt">Whether a building (instance id) is finished; null = all are.</param>
        public static int Count(IEnumerable<PlacedBuilding> buildings, Func<string, int> residentsOf, Func<string, bool> isBuilt = null)
        {
            if (buildings == null || residentsOf == null) return 0;
            long total = 0;
            foreach (var b in buildings)
            {
                if (b == null || (isBuilt != null && !isBuilt(b.InstanceId))) continue;
                total += Math.Max(0, residentsOf(b.DefinitionId));
            }

            return (int)Math.Min(int.MaxValue, total);
        }
    }
}
