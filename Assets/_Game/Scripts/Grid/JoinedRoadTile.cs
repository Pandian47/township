using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TownBuilder
{
    /// <summary>
    /// A road tile that joins up with the roads next to it (v0.36.0): 16 pictures, one per combination of neighbours,
    /// with a kerb on every side that doesn't touch another road (see <see cref="RoadJoins"/> for the bit order).
    /// Any road style counts as a neighbour, so different styles meet without a kerb between them.
    /// The pictures are drawn by the editor tool RoadTileBuilder from the style's flat tile.
    /// v0.45.31: optional look-alike pictures per piece (a manhole, drains), picked per cell by <see cref="RoadJoins.Variant"/>.
    /// They only change the picture: the road data and saves are the same.
    /// </summary>
    [CreateAssetMenu(menuName = "Greenly/Joined Road Tile", fileName = "JoinedRoadTile")]
    public sealed class JoinedRoadTile : TileBase
    {
        /// <summary>Look-alike pictures per piece (index = mask * DetailsPerPiece + detail - 1).</summary>
        public const int DetailsPerPiece = 2;

        [Tooltip("16 pictures, index = neighbour mask (+X=1, +Y=2, -X=4, -Y=8).")]
        [SerializeField] private Sprite[] sprites = new Sprite[16];

        [Tooltip("Optional details per piece (index = mask * 2 + detail - 1), e.g. a manhole or drains. Empty = none.")]
        [SerializeField] private Sprite[] details = new Sprite[0];

        /// <summary>The picture with no neighbours (kerbs all round): used for swatches.</summary>
        public Sprite Preview => SpriteFor(0);

        public Sprite SpriteFor(int mask) => sprites != null && mask >= 0 && mask < sprites.Length ? sprites[mask] : null;

        /// <summary>The picture for a piece at a cell: the plain piece, or one of its details if that cell gets one.</summary>
        public Sprite SpriteAt(int mask, Vector3Int position)
        {
            var plain = SpriteFor(mask) ?? SpriteFor(0);
            if (details == null || details.Length < (mask + 1) * DetailsPerPiece) return plain;
            int count = 0;
            for (int d = 0; d < DetailsPerPiece; d++) if (details[mask * DetailsPerPiece + d] != null) count = d + 1;
            int pick = RoadJoins.Variant(new GridCoord(position.x, position.y), count);
            return pick > 0 ? details[mask * DetailsPerPiece + pick - 1] ?? plain : plain;
        }

        public static int MaskAt(ITilemap tilemap, Vector3Int position) =>
            RoadJoins.Mask(new GridCoord(position.x, position.y), c => tilemap.GetTile(new Vector3Int(c.X, c.Y, position.z)) is JoinedRoadTile);

        public override void RefreshTile(Vector3Int position, ITilemap tilemap)
        {
            tilemap.RefreshTile(position);
            foreach (var offset in new[] { Vector3Int.right, Vector3Int.up, Vector3Int.left, Vector3Int.down })
            {
                var neighbour = position + offset;
                if (tilemap.GetTile(neighbour) is JoinedRoadTile) tilemap.RefreshTile(neighbour);
            }
        }

        public override void GetTileData(Vector3Int position, ITilemap tilemap, ref TileData tileData)
        {
            tileData.sprite = SpriteAt(MaskAt(tilemap, position), position);
            tileData.color = Color.white;
            tileData.flags = TileFlags.LockTransform;
            tileData.colliderType = Tile.ColliderType.None;
        }

#if UNITY_EDITOR
        public void EditorSetSprites(Sprite[] value) => sprites = value;
        public void EditorSetDetails(Sprite[] value) => details = value ?? new Sprite[0];
#endif
    }
}
