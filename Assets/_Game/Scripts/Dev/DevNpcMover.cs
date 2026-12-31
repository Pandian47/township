using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Developer mode (v0.45.61): press on a walker and drag to pick them up, carry them over the town and let go to drop them
    /// on another road (they land on the nearest road cell and walk on: see <see cref="StreetLife.Drop"/>). Works with the
    /// mouse in the Editor and with a finger in test APKs; never in Google Play builds (<see cref="DevTools.Enabled"/>).
    /// A press that is not on a walker is left to the other drag handlers (moving a building, panning the camera).
    /// Built in code by <see cref="DevPanel"/>.
    /// </summary>
    public sealed class DevNpcMover : MonoBehaviour, IPointerDragHandler
    {
        private PointerInput _pointer;
        private Camera _camera;
        private IsoGrid _grid;
        private StreetLife _street;

        /// <summary>Above moving a building (100) and the camera (0); below landscape painting (200), which owns its drags.</summary>
        public int DragPriority => 150;

        public static DevNpcMover Create(PointerInput pointer, Camera camera, IsoGrid grid, StreetLife street)
        {
            if (!DevTools.Enabled || pointer == null || camera == null || grid == null || street == null) return null;
            var mover = new GameObject("DevNpcMover").AddComponent<DevNpcMover>();
            mover._pointer = pointer;
            mover._camera = camera;
            mover._grid = grid;
            mover._street = street;
            pointer.RegisterDragHandler(mover);
            return mover;
        }

        public bool TryBeginDrag(Vector2 screenPosition) =>
            DevTools.Enabled && _street != null && _street.TryPickUp(World(screenPosition));

        public void Drag(Vector2 screenPosition, Vector2 screenDelta) => _street.Carry(World(screenPosition));

        public void EndDrag(Vector2 screenPosition) => _street.Drop(World(screenPosition));

        private Vector3 World(Vector2 screen) => _grid.ScreenToWorld(_camera, screen);

        private void OnDestroy()
        {
            if (_pointer != null) _pointer.UnregisterDragHandler(this);
        }
    }
}
