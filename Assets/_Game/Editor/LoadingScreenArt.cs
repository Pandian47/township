using System.IO;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// v0.45.0: the loading screen picture (Sources/loading_screen.png, a full 16:9 scene with a blank wooden sign).
    /// It is copied as drawn (no background removal) and becomes a UI sprite. The sign's board is given in pixels of the
    /// 1920 x 1080 picture so the Boot scene can write the game title on it.
    /// v0.45.8: the loading video (Sources/loading_screen.mp4, 10 s, 1280 x 720, the same scene animated) plays over the
    /// picture. Its sign is a little smaller than the picture's and sways gently; it was measured every 0.25 s
    /// (wood-coloured pixels in the top of each frame) so the title can follow it.
    /// </summary>
    public static class LoadingScreenArt
    {
        public const string SourceFileName = "loading_screen.png";
        public const string VideoSourceFileName = "loading_screen.mp4";
        public const string Folder = "Assets/_Game/Art/UI/Loading";
        public const string ArtPath = Folder + "/UI_LoadingScreen.png";
        public const string VideoPath = Folder + "/UI_LoadingVideo.mp4";

        /// <summary>
        /// v0.45.24: the loading video's sound. Off for now (the video plays silently). To turn it on: set this to true,
        /// then rebuild the scenes; the sound then plays at the player's Music volume.
        /// </summary>
        public const bool VideoAudio = false;

        /// <summary>Picture size the positions below are measured on.</summary>
        public static readonly Vector2 PictureSize = new Vector2(1920f, 1080f);

        /// <summary>The writable part of the sign's boards (x from the left, y from the top, in picture pixels).</summary>
        public static readonly Rect SignBoards = new Rect(615f, 70f, 700f, 165f);

        /// <summary>The video's sign board as shares of the frame (x from the left, y from the top), at the middle of its sway.</summary>
        public static readonly Rect VideoSignBoard = new Rect(0.358f, 0.075f, 0.29f, 0.12f);

        /// <summary>How far the video's sign sways sideways (share of the frame width) at 0.25 s, 0.5 s, ... (measured).</summary>
        public static readonly float[] VideoSignSway =
        {
            -0.0030f, -0.0061f, -0.0030f, 0.0032f, 0.0048f, 0.0017f, -0.0061f, -0.0093f, -0.0030f, 0.0032f, 0.0095f, 0.0032f,
            -0.0030f, -0.0061f, -0.0093f, -0.0030f, 0.0032f, 0.0095f, 0.0048f, 0.0032f, -0.0030f, -0.0093f, -0.0030f, 0.0001f,
            0.0048f, 0.0095f, 0.0032f, -0.0030f, -0.0061f, -0.0093f, -0.0030f, 0.0032f, 0.0032f, 0.0095f, 0.0032f,
        };

        /// <summary>The video fades to black between these times (seconds); the title fades with it.</summary>
        public const float VideoFadeStart = 8.6f, VideoFadeEnd = 9.6f;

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

        /// <summary>v0.45.8: copies the loading video into the project (a VideoClip; kept as H.264, which Android plays). False when missing.</summary>
        public static bool ImportVideoFromSource(string sourceFolder)
        {
            var path = Path.Combine(sourceFolder, VideoSourceFileName);
            if (!File.Exists(path)) return false;
            PlaceholderArtGenerator.EnsureFolder(Folder);
            File.Copy(path, VideoPath, true);
            AssetDatabase.ImportAsset(VideoPath, ImportAssetOptions.ForceUpdate);
            // Kept as is (Unity's own transcoding fails in batch mode on Windows). The project copy was re-encoded once with
            // ffmpeg to H.264 Baseline + AAC-LC (phone-friendly); see Architecture.md 6g6zk to redo that after a new source.
            return true;
        }

        /// <summary>The sway as a curve over the video's time (seconds → share of the frame width).</summary>
        public static AnimationCurve SwayCurve()
        {
            var curve = new AnimationCurve();
            curve.AddKey(0f, 0f);
            for (int i = 0; i < VideoSignSway.Length; i++) curve.AddKey(0.25f * (i + 1), VideoSignSway[i]);
            for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
            return curve;
        }
    }
}
