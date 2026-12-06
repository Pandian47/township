using System.Linq;
using NUnit.Framework;
using TownBuilder.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.0: the Boot scene shows the loading screen (picture, title on the sign, LOADING and a bar).</summary>
    public sealed class LoadingScreenSceneTests
    {
        [Test]
        public void Picture_IsImported_AsAFullUiSprite()
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(LoadingScreenArt.ArtPath);
            Assert.NotNull(sprite, "import Sources/loading_screen.png");
            Assert.AreEqual(16f / 9f, sprite.rect.width / sprite.rect.height, 0.01f);
        }

        [Test]
        public void Video_IsImported_AndWired_WithTheTitleOnTheVideosSign()
        {
            var clip = AssetDatabase.LoadAssetAtPath<UnityEngine.Video.VideoClip>(LoadingScreenArt.VideoPath);
            Assert.NotNull(clip, "import Sources/loading_screen.mp4");
            Assert.That(clip.length, Is.InRange(9.0, 11.0), "about 10 seconds");
            Assert.AreEqual(16f / 9f, clip.width / (float)clip.height, 0.01f, "same shape as the picture");

            EditorSceneManager.OpenScene(SceneBuilder.BootPath, OpenSceneMode.Single);
            var screen = Object.FindAnyObjectByType<LoadingScreen>();
            var so = new SerializedObject(screen);
            var player = (UnityEngine.Video.VideoPlayer)so.FindProperty("video").objectReferenceValue;
            Assert.NotNull(player);
            Assert.AreEqual(clip, player.clip);
            Assert.IsFalse(player.isLooping, "plays once, then the menu opens");
            Assert.AreEqual(LoadingScreenArt.VideoAudio, so.FindProperty("videoAudio").boolValue, "sound follows LoadingScreenArt.VideoAudio");
            Assert.AreEqual(LoadingScreenArt.VideoAudio ? UnityEngine.Video.VideoAudioOutputMode.Direct : UnityEngine.Video.VideoAudioOutputMode.None,
                player.audioOutputMode, "muted video has no audio output");
            Assert.NotNull(so.FindProperty("videoImage").objectReferenceValue);
            Assert.AreEqual(2, so.FindProperty("fadeWithVideo").arraySize, "title and LOADING fade with the video");
            Assert.Greater(so.FindProperty("signSway").animationCurveValue.length, 30, "the measured sway, every 0.25 s");

            var title = (RectTransform)so.FindProperty("signTitle").objectReferenceValue;
            var board = LoadingScreenArt.VideoSignBoard;
            Assert.AreEqual(board.xMin, title.anchorMin.x, 0.001f, "on the video's sign");
            Assert.AreEqual(board.xMax, title.anchorMax.x, 0.001f);
            Assert.AreEqual(1f - board.yMax, title.anchorMin.y, 0.001f);
        }

        [Test]
        public void BootScene_HasTheLoadingScreen_WiredToTheBootstrapper()
        {
            var scene = EditorSceneManager.OpenScene(SceneBuilder.BootPath, OpenSceneMode.Single);
            var boot = Object.FindAnyObjectByType<GameBootstrapper>();
            var screen = Object.FindAnyObjectByType<LoadingScreen>();
            Assert.NotNull(boot);
            Assert.NotNull(screen);
            var so = new SerializedObject(boot);
            Assert.AreEqual(screen, so.FindProperty("loadingScreen").objectReferenceValue);

            var all = screen.GetComponentsInChildren<Transform>(true);
            var picture = all.First(t => t.name == "Picture");
            Assert.AreEqual(AspectRatioFitter.AspectMode.EnvelopeParent, picture.GetComponent<AspectRatioFitter>().aspectMode, "fills any screen");
            Assert.AreEqual(1f, ((RectTransform)picture).pivot.y, "kept to the top: the sign is never cropped");
            var titleText = all.First(t => t.name == "SignTitle").GetComponentsInChildren<MonoBehaviour>()
                .Select(c => new SerializedObject(c).FindProperty("m_text")).First(p => p != null);
            Assert.AreEqual("Greenly", titleText.stringValue);
            var sso = new SerializedObject(screen);
            Assert.NotNull(sso.FindProperty("barFill").objectReferenceValue);
            Assert.NotNull(sso.FindProperty("label").objectReferenceValue);
            Assert.AreEqual("Boot", scene.name);
        }
    }
}
