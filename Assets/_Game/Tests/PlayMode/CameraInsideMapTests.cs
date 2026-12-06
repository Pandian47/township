using System.Collections;
using System.IO;
using NUnit.Framework;
using TownBuilder.Domain;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.17: zoomed all the way out and panned to every corner, the view still shows only the land.</summary>
    public sealed class CameraInsideMapTests
    {
        private string _saveDir;

        [SetUp]
        public void SetUp()
        {
            if (GameRoot.Current != null) Object.DestroyImmediate(GameRoot.Current.gameObject);
            _saveDir = Path.Combine(Path.GetTempPath(), "TownBuilderCameraTests", System.Guid.NewGuid().ToString("N"));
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
        public IEnumerator ZoomedOut_AndPannedToEachCorner_TheViewStaysOnTheLand()
        {
            SceneManager.LoadScene(SceneNames.Town);
            float end = Time.realtimeSinceStartup + 5f;
            TownSceneController scene = null;
            while (Time.realtimeSinceStartup < end && (scene == null || !scene.IsReady))
            {
                scene = Object.FindAnyObjectByType<TownSceneController>();
                yield return null;
            }

            Assert.IsTrue(scene != null && scene.IsReady, "town loads");
            var cameraController = Object.FindAnyObjectByType<IsoCameraController>();
            var cam = Camera.main;
            var grid = Object.FindAnyObjectByType<IsoGrid>();
            var map = grid.WorldBounds();
            double a = map.width * 0.5, b = map.height * 0.5;
            Assert.AreEqual(48, grid.Bounds.Width, "v0.45.18: the map is longer towards the top and right");

            float size = cameraController.MaxSizeNow;
            Assert.Less(size, map.height * 0.5f, "can't zoom out as far as the bounding rectangle would allow");
            foreach (var push in new[] { new Vector2(100, 0), new Vector2(-100, 0), new Vector2(0, 100), new Vector2(0, -100),
                         new Vector2(60, 40), new Vector2(-60, -40), new Vector2(60, -40), new Vector2(-60, 40) })
            {
                cameraController.SnapTo(map.center, size);
                cameraController.PanBy(push);
                var p = cameraController.TargetPosition;
                float hw = size * cam.aspect;
                Assert.IsTrue(p.x - hw >= map.xMin - 0.01f && p.x + hw <= map.xMax + 0.01f && p.y - size >= map.yMin - 0.01f && p.y + size <= map.yMax + 0.01f,
                    $"zoomed out, pushed {push}: the view stays within the land's rectangle");
            }

            // v0.45.22: straight panning: pushing straight up (or across) moves only that way, no sliding along the edge.
            foreach (var push in new[] { new Vector2(0, 100), new Vector2(0, -100), new Vector2(100, 0), new Vector2(-100, 0) })
            {
                var start = map.center + new Vector2(push.x != 0 ? 0f : 3f, push.y != 0 ? 0f : 1.5f);
                cameraController.SnapTo(start, 3f);
                cameraController.PanBy(push);
                var p = cameraController.TargetPosition;
                if (push.x == 0) Assert.AreEqual(start.x, p.x, 0.001f, $"pushed {push}: straight, no sideways slide");
                else Assert.AreEqual(start.y, p.y, 0.001f, $"pushed {push}: straight, no up or down slide");
            }

            // Zoomed all the way out there is still room to pan towards the top, bottom, left and right.
            foreach (var push in new[] { new Vector2(0, 100), new Vector2(0, -100), new Vector2(-100, 0), new Vector2(100, 0) })
            {
                cameraController.SnapTo(map.center, size);
                cameraController.PanBy(push);
                float moved = (cameraController.TargetPosition - map.center).magnitude;
                Assert.Greater(moved, push.y != 0 ? b * 0.25 : a * 0.25, $"zoomed out, the view moves towards {push}");
            }

            // Zoomed in: the view can reach right up to each edge of the land.
            cameraController.SnapTo(map.center, 2f);
            cameraController.PanBy(new Vector2(100, 0));
            Assert.Greater(cameraController.TargetPosition.x - map.center.x, a * 0.4, "zoomed in, you can still pan far towards a corner");

            // v0.45.30: the closest zoom is 1.0 (was 1.6), it holds, and panning there still stops at the land.
            Assert.AreEqual(1f, cameraController.MinSize, 0.001f, "closest zoom");
            cameraController.SnapTo(map.center, 0.1f);
            Assert.AreEqual(cameraController.MinSize, cam.orthographicSize, 0.001f, "can't zoom closer than the closest zoom");
            foreach (var push in new[] { new Vector2(100, 0), new Vector2(-100, 0), new Vector2(0, 100), new Vector2(0, -100) })
            {
                cameraController.SnapTo(map.center, 0.1f);
                cameraController.PanBy(push);
                var p = cameraController.TargetPosition;
                float s = cameraController.MinSize, hw = s * cam.aspect;
                Assert.IsTrue(p.x - hw >= map.xMin - 0.01f && p.x + hw <= map.xMax + 0.01f && p.y - s >= map.yMin - 0.01f && p.y + s <= map.yMax + 0.01f,
                    $"zoomed right in, pushed {push}: the view stays within the land's rectangle");
            }
            yield return null;
        }
    }
}
