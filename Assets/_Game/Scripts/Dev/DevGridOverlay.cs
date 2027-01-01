using System.Collections.Generic;
using TownBuilder.Domain;
using UnityEngine;

namespace TownBuilder
{
    /// <summary>
    /// Developer mode (v0.45.49): shows the map's boxes. Thin lines = grid cells, thick orange lines = land plots (both on the
    /// ground), purple = the cells each building stands on (drawn over the building, so its size can be counted).
    /// Built in code, switched by <see cref="DevPanel"/>, off when the town opens. v0.45.53: the three kinds of lines are switched
    /// one by one (Cells, Land, Buildings).
    /// </summary>
    public sealed class DevGridOverlay : MonoBehaviour
    {
        private const float CellLine = 0.014f;
        private const float PlotLine = 0.045f;
        private const float FootprintLine = 0.035f;
        private static readonly Color CellColor = new Color(0.08f, 0.12f, 0.3f, 0.45f); // dark: also readable on snow
        private static readonly Color PlotColor = new Color(1f, 0.5f, 0.05f, 0.95f);
        private static readonly Color FootprintColor = new Color(0.75f, 0.1f, 0.85f, 0.95f);
        private static readonly Color FootprintInner = new Color(0.75f, 0.1f, 0.85f, 0.6f);

        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Color> _colors = new List<Color>();
        private readonly List<int> _indices = new List<int>();
        private IsoGrid _grid;
        private Town _town;
        private LandPlots _land;
        private Material _material;
        private Mesh _cells;
        private Mesh _plots;
        private Mesh _footprints;

        /// <summary>Any of the lines is shown.</summary>
        public bool IsShown => gameObject.activeSelf;

        public bool ShowsCells => IsShown && _cells != null && Layer(_cells).activeSelf;
        public bool ShowsLand => IsShown && _plots != null && Layer(_plots).activeSelf;
        public bool ShowsBuildings => IsShown && _footprints != null && Layer(_footprints).activeSelf;

        public static DevGridOverlay Create(IsoGrid grid, Town town, LandPlots land)
        {
            var overlay = new GameObject("DevGridOverlay").AddComponent<DevGridOverlay>();
            overlay._grid = grid;
            overlay._town = town;
            overlay._land = land;
            overlay._material = new Material(Shader.Find("Sprites/Default"));
            overlay._cells = overlay.AddLayer("Cells", SortingLayers.GroundOverlay);
            overlay._plots = overlay.AddLayer("Plots", SortingLayers.GroundOverlay);
            overlay._footprints = overlay.AddLayer("Footprints", SortingLayers.Effects);
            overlay.BuildGround();
            town.BuildingAdded += overlay.OnTownChanged;
            town.BuildingMoved += overlay.OnTownChanged;
            town.BuildingRemoved += overlay.OnTownChanged;
            overlay.gameObject.SetActive(false);
            return overlay;
        }

        /// <summary>All three kinds of lines on or off.</summary>
        public void SetShown(bool shown) => SetLayers(shown, shown, shown);

        /// <summary>Grid cells, land plots and building boxes, each on or off.</summary>
        public void SetLayers(bool cells, bool land, bool buildings)
        {
            Layer(_cells).SetActive(cells);
            Layer(_plots).SetActive(land);
            Layer(_footprints).SetActive(buildings);
            gameObject.SetActive(cells || land || buildings);
            if (buildings) BuildFootprints();
        }

        private GameObject Layer(Mesh mesh) => transform.Find(mesh.name.Substring("DevGrid".Length)).gameObject;

        private void OnTownChanged(PlacedBuilding building)
        {
            if (ShowsBuildings) BuildFootprints();
        }

        private void OnDestroy()
        {
            if (_town != null)
            {
                _town.BuildingAdded -= OnTownChanged;
                _town.BuildingMoved -= OnTownChanged;
                _town.BuildingRemoved -= OnTownChanged;
            }

            Destroy(_material);
            Destroy(_cells);
            Destroy(_plots);
            Destroy(_footprints);
        }

        // ------------------------------------------------------------------ Lines

        private void BuildGround()
        {
            var b = _grid.Bounds;
            Lines(b, 1, CellLine, CellColor);
            Fill(_cells);
            Lines(b, Mathf.Max(1, _land.PlotSize), PlotLine, PlotColor);
            Fill(_plots);
        }

        private void BuildFootprints()
        {
            foreach (var building in _town.Buildings)
            {
                var area = new GridRect(building.Origin.X, building.Origin.Y, building.Size.X, building.Size.Y);
                Lines(area, 1, CellLine * 1.5f, FootprintInner);
                Line(area.MinX, area.MinY, area.MaxX, area.MinY, FootprintLine, FootprintColor);
                Line(area.MinX, area.MaxY, area.MaxX, area.MaxY, FootprintLine, FootprintColor);
                Line(area.MinX, area.MinY, area.MinX, area.MaxY, FootprintLine, FootprintColor);
                Line(area.MaxX, area.MinY, area.MaxX, area.MaxY, FootprintLine, FootprintColor);
            }

            Fill(_footprints);
        }

        /// <summary>Lines across the whole area, one every <paramref name="step"/> cells, plus its far edges.</summary>
        private void Lines(GridRect area, int step, float width, Color color)
        {
            for (int x = area.MinX; x < area.MaxX; x += step) Line(x, area.MinY, x, area.MaxY, width, color);
            for (int y = area.MinY; y < area.MaxY; y += step) Line(area.MinX, y, area.MaxX, y, width, color);
            Line(area.MaxX, area.MinY, area.MaxX, area.MaxY, width, color);
            Line(area.MinX, area.MaxY, area.MaxX, area.MaxY, width, color);
        }

        /// <summary>A flat strip between two cell corners.</summary>
        private void Line(int x0, int y0, int x1, int y1, float width, Color color)
        {
            Vector2 a = _grid.FootprintAnchorWorld(new GridCoord(x0, y0)), b = _grid.FootprintAnchorWorld(new GridCoord(x1, y1));
            var along = (b - a).normalized;
            var side = new Vector2(-along.y, along.x) * (width * 0.5f);
            a -= along * (width * 0.5f); // corners meet without a gap
            b += along * (width * 0.5f);
            int v = _vertices.Count;
            _vertices.Add(a - side);
            _vertices.Add(a + side);
            _vertices.Add(b + side);
            _vertices.Add(b - side);
            for (int i = 0; i < 4; i++) _colors.Add(color);
            _indices.Add(v); _indices.Add(v + 1); _indices.Add(v + 2);
            _indices.Add(v); _indices.Add(v + 2); _indices.Add(v + 3);
        }

        private void Fill(Mesh mesh)
        {
            mesh.Clear();
            mesh.SetVertices(_vertices);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_indices, 0);
            _vertices.Clear();
            _colors.Clear();
            _indices.Clear();
        }

        private Mesh AddLayer(string layerName, string sortingLayer)
        {
            var go = new GameObject(layerName);
            go.transform.SetParent(transform, false);
            var mesh = new Mesh { name = "DevGrid" + layerName, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = _material;
            r.sortingLayerName = sortingLayer;
            r.sortingOrder = 100;
            return mesh;
        }
    }
}
