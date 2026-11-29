using System;
using TownBuilder.Domain;

namespace TownBuilder
{
    /// <summary>
    /// Keeps the town's population up to date (v0.44.0): recounted when a building is added or removed and when one finishes
    /// construction. Rules: <see cref="TownPopulation"/>; residents per building type: <see cref="BuildingDefinition.Residents"/>.
    /// </summary>
    public sealed class PopulationService : IDisposable
    {
        private readonly Town _town;
        private readonly GameContent _content;
        private readonly ConstructionController _construction;

        public PopulationService(Town town, GameContent content, ConstructionController construction = null)
        {
            _town = town;
            _content = content;
            _construction = construction;
            _town.BuildingAdded += OnTownChanged;
            _town.BuildingRemoved += OnTownChanged;
            if (_construction != null && _construction.Sites != null) _construction.Sites.Changed += OnBuilt; // a site starting or finishing
            Recount();
        }

        /// <summary>People living in the town now.</summary>
        public int Current { get; private set; }

        public event Action Changed;

        public int ResidentsOf(string definitionId) =>
            _content != null && _content.TryGetBuilding(definitionId, out var def) ? def.Residents : 0;

        public void Recount()
        {
            int value = TownPopulation.Count(_town.Buildings, ResidentsOf, _construction != null ? _construction.IsBuilt : (Func<string, bool>)null);
            if (value == Current) return;
            Current = value;
            Changed?.Invoke();
        }

        private void OnTownChanged(PlacedBuilding _) => Recount();

        private void OnBuilt(string _) => Recount();

        public void Dispose()
        {
            _town.BuildingAdded -= OnTownChanged;
            _town.BuildingRemoved -= OnTownChanged;
            if (_construction != null && _construction.Sites != null) _construction.Sites.Changed -= OnBuilt;
        }
    }
}
