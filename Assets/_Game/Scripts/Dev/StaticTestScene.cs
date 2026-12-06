#if UNITY_EDITOR || TOWNBUILDER_DEVTOOLS
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// v0.45.25: sets up the gameplay camera in an art test scene (for example <c>Scenes/Tests/FeedMillTest.unity</c>) the way
    /// <c>TownSceneController</c> does in the town. It builds the grid, sets the camera's map bounds and zoom limits, and starts
    /// over the building under test at the game's start zoom.
    /// It loads no save and runs no game rules. Only compiled in the Editor and test APKs, and test scenes are never in the build.
    /// </summary>
    public sealed class StaticTestScene : MonoBehaviour
    {
        [SerializeField] private IsoGrid grid;
        [SerializeField] private IsoCameraController cameraController;
        [Tooltip("Grid point the camera starts over (may be fractional).")]
        [SerializeField] private Vector2 focusCell;
        [Tooltip("The town's start zoom (TownSceneController.startOrthographicSize).")]
        [SerializeField] private float startOrthographicSize = 6f;

        public Vector2 FocusCell => focusCell;
        public float StartOrthographicSize => startOrthographicSize;

        private void Start()
        {
            if (grid == null || cameraController == null) return;
            grid.Build();
            cameraController.SetWorldBounds(grid.WorldBounds());
            var gb = grid.Bounds;
            Vector2 origin = grid.FootprintAnchorWorld(new Domain.GridCoord(0, 0));
            cameraController.SetMapGrid(origin, grid.AxisX, grid.AxisY, new RectInt(gb.MinX, gb.MinY, gb.Width, gb.Height));
            cameraController.SnapTo(origin + grid.AxisX * focusCell.x + grid.AxisY * focusCell.y, startOrthographicSize);
        }

#if UNITY_EDITOR
        public void EditorConfigure(IsoGrid isoGrid, IsoCameraController controller, Vector2 focus, float startSize)
        {
            grid = isoGrid;
            cameraController = controller;
            focusCell = focus;
            startOrthographicSize = startSize;
        }
#endif
    }
}
#endif
