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
            Assert.AreEqual("TownBuilder", titleText.stringValue);
            var sso = new SerializedObject(screen);
            Assert.NotNull(sso.FindProperty("barFill").objectReferenceValue);
            Assert.NotNull(sso.FindProperty("label").objectReferenceValue);
            Assert.AreEqual("Boot", scene.name);
        }
    }
}
