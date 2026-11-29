using TownBuilder.Domain;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Keeps an object at a fixed point of the isometric grid (v0.43.0): a cell, plus an offset in cells along the grid's
    /// X and Y axes (0.5 = half a cell). Used for the animated dog beside the street; change the cell or offset in the
    /// Inspector to move it. Cosmetic: it does not occupy the cell, so building and road painting are unaffected.
    /// </summary>
    public sealed class GridSpot : MonoBehaviour
    {
        [SerializeField] private IsoGrid grid;
        [SerializeField] private Vector2Int cell;
        [Tooltip("Offset from the cell centre in cells, along the grid X and Y axes.")]
        [SerializeField] private Vector2 offsetCells;

        public Vector2Int Cell => cell;
        public Vector2 OffsetCells => offsetCells;

        private void Awake() => Apply();

        private void OnValidate() => Apply();

        public void Configure(IsoGrid isoGrid, Vector2Int gridCell, Vector2 offset)
        {
            grid = isoGrid;
            cell = gridCell;
            offsetCells = offset;
            Apply();
        }

        /// <summary>World position of the spot (the character's feet).</summary>
        public Vector3 WorldPoint()
        {
            if (grid == null || grid.UnityGrid == null) return transform.position;
            Vector2 p = (Vector2)grid.CellCenterWorld(new GridCoord(cell.x, cell.y)) + grid.AxisX * offsetCells.x + grid.AxisY * offsetCells.y;
            return new Vector3(p.x, p.y, 0f);
        }

        public void Apply()
        {
            if (grid == null || grid.UnityGrid == null) return;
            transform.position = WorldPoint();
        }
    }
}
