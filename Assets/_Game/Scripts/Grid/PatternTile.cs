using UnityEngine;
using UnityEngine.Tilemaps;

namespace TownBuilder
{
    /// <summary>
    /// A ground tile whose picture continues across cells (v0.43.2, the grass): it holds <c>Size × Size</c> pictures cut from
    /// one big seamless texture, and each cell shows the piece for its place on the grid (x mod Size, y mod Size). So the
    /// texture flows over the ground with no edge at every cell, and only repeats every <c>Size</c> cells.
    /// The pictures are drawn by the editor tool GrassFieldArt.
    /// </summary>
    [CreateAssetMenu(menuName = "TownBuilder/Pattern Tile", fileName = "PatternTile")]
    public sealed class PatternTile : TileBase
    {
        [Tooltip("Cells along each side of the repeating block.")]
        [SerializeField, Min(1)] private int size = 4;
        [Tooltip("Size × Size pictures, index = (x mod Size) + (y mod Size) × Size.")]
        [SerializeField] private Sprite[] sprites = new Sprite[16];

        public int Size => size;

        /// <summary>The picture of the block's first cell: used for swatches.</summary>
        public Sprite Preview => sprites != null && sprites.Length > 0 ? sprites[0] : null;

        public static int Mod(int v, int m) => ((v % m) + m) % m;

        public Sprite SpriteAt(int x, int y)
        {
            if (sprites == null || sprites.Length == 0 || size <= 0) return null;
            int i = Mod(x, size) + Mod(y, size) * size;
            return i < sprites.Length ? sprites[i] : sprites[0];
        }

        public override void GetTileData(Vector3Int position, ITilemap tilemap, ref TileData tileData)
        {
            tileData.sprite = SpriteAt(position.x, position.y);
            tileData.color = Color.white;
            tileData.flags = TileFlags.LockTransform;
            tileData.colliderType = Tile.ColliderType.None;
        }

#if UNITY_EDITOR
        public void EditorSet(int blockSize, Sprite[] pictures)
        {
            size = blockSize;
            sprites = pictures;
        }
#endif
    }
}
