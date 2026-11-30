using System.IO;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// v0.45.0: the loading screen picture (Sources/loading_screen.png, a full 16:9 scene with a blank wooden sign).
    /// It is copied as drawn (no background removal) and becomes a UI sprite. The sign's board is given in pixels of the
    /// 1920 x 1080 picture so the Boot scene can write the game title on it.
    /// </summary>
    public static class LoadingScreenArt
    {
        public const string SourceFileName = "loading_screen.png";
        public const string Folder = "Assets/_Game/Art/UI/Loading";
        public const string ArtPath = Folder + "/UI_LoadingScreen.png";

        /// <summary>Picture size the positions below are measured on.</summary>
        public static readonly Vector2 PictureSize = new Vector2(1920f, 1080f);

        /// <summary>The writable part of the sign's boards (x from the left, y from the top, in picture pixels).</summary>
        public static readonly Rect SignBoards = new Rect(615f, 70f, 700f, 165f);

        /// <summary>Copies the picture into the project and sets it up as a UI sprite. False when the source is missing.</summary>
        public static bool ImportFromSource(string sourceFolder)
        {
            var path = Path.Combine(sourceFolder, SourceFileName);
            if (!File.Exists(path)) return false;
            PlaceholderArtGenerator.EnsureFolder(Folder);
            File.Copy(path, ArtPath, true);
            AssetDatabase.ImportAsset(ArtPath, ImportAssetOptions.ForceUpdate);
            PlaceholderArtGenerator.ConfigureSpriteImporter(ArtPath, new Vector2(0.5f, 0.5f), SpriteMeshType.FullRect);
            var importer = (TextureImporter)AssetImporter.GetAtPath(ArtPath);
            importer.alphaIsTransparency = false;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
            return true;
        }
    }
}
