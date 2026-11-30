using System.Collections;
using System.IO;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.44.0: the population pill; a new Cottage adds its residents once built, removing it takes them away.</summary>
    public sealed class PopulationFlowTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderPopulationTests", System.Guid.NewGuid().ToString("N"));
            GameRoot.SaveDirectoryOverride = _saveDir;
        }

        [TearDown]
        public void TearDown()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            GameRoot.SaveDirectoryOverride = null;
            if (Directory.Exists(_saveDir)) Directory.Delete(_saveDir, true);
        }

        [UnityTest]
        public IEnumerator NewCottage_CountsOnceBuilt_AndThePillShowsIt()
        {
            SceneManager.LoadScene(SceneNames.Town);
            float end = Time.realtimeSinceStartup + 5f;
            TownSceneController scene = null;
            while (Time.realtimeSinceStartup < end && (scene == null || !scene.IsReady))
            {
                scene = Object.FindAnyObjectByType<TownSceneController>();
                yield return null;
            }

            Assert.IsTrue(scene != null && scene.IsReady, "Town scene did not initialise");
            var population = scene.Population;
            Assert.NotNull(population);
            Assert.AreEqual(50, population.Current, "a new town: the Town Hall (30) and the starting Cottage (20)");
            var bar = Object.FindAnyObjectByType<TopBarView>();
            Assert.AreEqual("50", bar.PopulationLabel);

            GameRoot.Current.Context.Content.TryGetBuilding("cottage", out var cottage);
            scene.Wallet.AddCoins(10_000);
            Assert.IsTrue(scene.Placement.BeginPlacement(cottage));
            Assert.IsTrue(scene.Placement.Confirm());
            yield return null;
            Assert.AreEqual(50, population.Current, "under construction: nobody lives there yet");

            foreach (var id in new System.Collections.Generic.List<string>(scene.Construction.Sites.Sites.Keys)) scene.Construction.FinishNow(id);
            yield return null;
            Assert.AreEqual(70, population.Current, "built: +20");
            Assert.AreEqual("70", bar.PopulationLabel);
        }
    }
}
