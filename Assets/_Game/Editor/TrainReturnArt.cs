using System.IO;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// v0.45.20: the open yellow wagon the train comes back with (Sources/train_return.png, a tight 204 x 168 picture). It is copied
    /// as drawn and sized to match the other wagons: the same width on screen (their box is 102 px wide at 128 px per unit, so this
    /// one is 203 px at 255 per unit) and the same ground point (0.164 units above the wheels' bottom, centred).
    /// </summary>
    public static class TrainReturnArt
    {
        public const string SourceFileName = "train_return.png";
        public const string ArtPath = "Assets/_Game/Art/Vehicles/PH_Vehicle_wagon_return.png";
        public const float PixelsPerUnit = 255f;
        public static readonly Vector2 Pivot = new Vector2(0.5f, 0.256f);

        /// <summary>Copies the picture and sets it up as a sprite. False when the source is missing.</summary>
        public static bool ImportFromSource(string sourceFolder)
        {
            var path = Path.Combine(sourceFolder, SourceFileName);
            if (!File.Exists(path)) return false;
            File.Copy(path, ArtPath, true);
            AssetDatabase.ImportAsset(ArtPath, ImportAssetOptions.ForceUpdate);
            PlaceholderArtGenerator.ConfigureSpriteImporter(ArtPath, Pivot, SpriteMeshType.FullRect, PixelsPerUnit);
            return true;
        }
    }
}
