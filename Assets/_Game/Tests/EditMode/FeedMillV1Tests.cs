using System.Linq;
using NUnit.Framework;
using TownBuilder.EditorTools;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace TownBuilder.Tests
{
    /// <summary>
    /// v0.45.25, Phase 1: the static Feed Mill V1 render (Greenly > Tests > Build Feed Mill V1 Test Scene).
    /// Checks the projection and footprint measured from the picture, the import (PPU from the footprint, pivot at the
    /// footprint centre), and the 2×2 alignment on the game grid. Also checks depth sorting against the game's buildings,
    /// and that the test scene stays apart from the game.
    /// </summary>
    public sealed class FeedMillV1Tests
    {
        private static FeedMillTest.FootprintMeasure Measure()
        {
            Assert.IsTrue(System.IO.File.Exists(FeedMillTest.SpritePath), $"{FeedMillTest.SpritePath} missing: build the Feed Mill V1 test scene.");
            var tex = FeedMillTest.LoadPixels(FeedMillTest.SpritePath);
            try { return FeedMillTest.Measure(tex); }
            finally { Object.DestroyImmediate(tex); }
        }

        [Test]
        public void Picture_IsTheUntouchedRender()
        {
            string source = FeedMillTest.FindSource();
            if (source == null) Assert.Ignore("Source render not on this machine.");
            CollectionAssert.AreEqual(System.IO.File.ReadAllBytes(source), System.IO.File.ReadAllBytes(FeedMillTest.SpritePath),
                "the imported file is byte-for-byte the render (no colour or size change)");
        }

        [Test]
        public void Footprint_Is2To1Isometric_WithStraightEdges()
        {
            var m = Measure();
            Assert.AreEqual(26.565f, m.LeftAngleDegrees, 0.5f, "left front edge angle");
            Assert.AreEqual(26.565f, m.RightAngleDegrees, 0.5f, "right front edge angle");
            Assert.Less(m.LeftResidual, 3f, "left edge is straight");
            Assert.Less(m.RightResidual, 3f, "right edge is straight");
            Assert.AreEqual(m.HalfHeightExpected, m.HalfHeightMeasured, m.HalfHeightExpected * 0.01f, "diamond height matches 2:1 within 1%");
            Assert.AreEqual(m.Left.y, m.Right.y, 2f, "side corners level (not tilted)");
            Assert.AreEqual((m.Left.x + m.Right.x) * 0.5f, m.Bottom.x, 2f, "front corner in the middle (square footprint)");
        }

        [Test]
        public void Import_PpuComesFromTheFootprint_AndPivotIsItsCentre()
        {
            var m = Measure();
            var importer = (TextureImporter)AssetImporter.GetAtPath(FeedMillTest.SpritePath);
            Assert.AreEqual(TextureImporterType.Sprite, importer.textureType);
            Assert.AreEqual(SpriteImportMode.Single, importer.spriteImportMode);
            Assert.AreEqual(m.DiamondWidth / 2f, importer.spritePixelsPerUnit, 0.01f, "2×2 footprint = 2 world units wide");
            Assert.IsTrue(importer.alphaIsTransparency);
            Assert.IsFalse(importer.mipmapEnabled);
            Assert.IsFalse(importer.isReadable);
            Assert.AreEqual(FilterMode.Bilinear, importer.filterMode);
            Assert.AreEqual(TextureImporterNPOTScale.None, importer.npotScale, "not resized");
            var android = importer.GetPlatformTextureSettings("Android");
            Assert.IsTrue(android.overridden);
            Assert.AreEqual(TextureImporterFormat.ASTC_6x6, android.format);
            Assert.GreaterOrEqual(android.maxTextureSize, 1024, "full size on phones");

            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(FeedMillTest.SpritePath);
            Assert.AreEqual(m.CentrePixels.x, sprite.pivot.x, 0.5f);
            Assert.AreEqual(m.CentrePixels.y, sprite.pivot.y, 0.5f);
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FeedMillTest.SpritePath);
            Assert.AreEqual(1024, tex.width);
            Assert.AreEqual(1014, tex.height);
        }

        [Test]
        public void Footprint_LinesUpWithA2x2Block_WithinOneGamePixel()
        {
            var m = Measure();
            float ppu = m.PixelsPerUnit;
            Vector2 Local(Vector2 px) => (px - m.CentrePixels) / ppu; // picture point relative to the pivot, world units
            var ax = new Vector2(0.5f, 0.25f);
            var ay = new Vector2(-0.5f, 0.25f);
            Vector2 centre = ax + ay; // a 2×2 block from (0,0): centre at grid point (1,1)
            const float onePixel = 1f / 128f; // one pixel at game scale
            Assert.AreEqual(Vector2.zero.x, (Local(m.Bottom) + centre).x, onePixel, "front corner x");
            Assert.AreEqual(0f, (Local(m.Bottom) + centre).y, onePixel, "front corner y");
            Assert.AreEqual((ay * 2).x, (Local(m.Left) + centre).x, onePixel, "left corner x");
            Assert.AreEqual((ay * 2).y, (Local(m.Left) + centre).y, 2 * onePixel, "left corner y");
            Assert.AreEqual((ax * 2).x, (Local(m.Right) + centre).x, onePixel, "right corner x");
            Assert.AreEqual((ax * 2).y, (Local(m.Right) + centre).y, 2 * onePixel, "right corner y");
        }

        [Test]
        public void DepthSorting_BottomCornerPivot_IsRightForEveryNeighbour()
        {
            var (cases, centreWrong, cornerWrong, centreTies, cornerTies) = FeedMillTest.SortingCheck();
            Assert.Greater(cases, 20);
            Assert.AreEqual(0, cornerWrong, "with the game's pivot (bottom corner) no clear neighbour sorts the wrong way");
            Assert.LessOrEqual(cornerTies, 2, "only the two diagonal corner-touching 1x1 cells tie, as for every 2x2 building");
            Assert.Greater(centreWrong, 0, "the centre pivot (Phase 1 request) sorts some neighbours wrongly: production needs the corner pivot");
            Debug.Log($"[FeedMillV1] depth: {cases} clear neighbour cases; centre pivot wrong {centreWrong} (ties {centreTies}), " +
                      $"bottom-corner pivot wrong {cornerWrong} (ties {cornerTies}).");
        }

        [Test]
        public void Scene_HasTheGameTerrainCameraAndBuildings_AndTheMillOnItsBlock()
        {
            Assert.NotNull(AssetDatabase.LoadAssetAtPath<SceneAsset>(FeedMillTest.ScenePath), "test scene");
            var scene = EditorSceneManager.OpenScene(FeedMillTest.ScenePath, OpenSceneMode.Single);
            try
            {
                var grid = Object.FindAnyObjectByType<Grid>();
                Assert.NotNull(grid);
                Assert.NotNull(Object.FindAnyObjectByType<IsoGrid>());
                var road = grid.transform.Find("RoadTilemap").GetComponent<Tilemap>();
                Assert.Greater(road.GetUsedTilesCount(), 0, "the town's roads");
                Assert.Greater(grid.transform.Find("GroundTilemap").GetComponent<Tilemap>().GetUsedTilesCount(), 0, "the town's ground");
                var rig = Object.FindAnyObjectByType<IsoCameraController>();
                Assert.NotNull(rig, "gameplay camera");
                Assert.NotNull(Object.FindAnyObjectByType<PointerInput>(), "gameplay input (pan and zoom)");
                var setup = Object.FindAnyObjectByType<StaticTestScene>();
                Assert.NotNull(setup);
                Assert.AreEqual(6f, setup.StartOrthographicSize, "the town's start zoom");

                var v1 = GameObject.Find("Feed Mill V1 (test)").GetComponent<SpriteRenderer>();
                Assert.AreEqual(FeedMillTest.SpritePath, AssetDatabase.GetAssetPath(v1.sprite));
                Assert.AreEqual(SortingLayers.Objects, v1.sortingLayerName);
                Vector3 expected = grid.CellToWorld(Vector3Int.zero) + new Vector3(setup.FocusCell.x * 0.5f - setup.FocusCell.y * 0.5f,
                    (setup.FocusCell.x + setup.FocusCell.y) * 0.25f, 0f);
                Assert.AreEqual(expected.x, v1.transform.position.x, 1e-4f, "stands on the centre of its block");
                Assert.AreEqual(expected.y, v1.transform.position.y, 1e-4f);
                Assert.AreEqual(Vector3.one, v1.transform.localScale, "not stretched");

                Vector2Int origin = Vector2Int.RoundToInt(setup.FocusCell) - Vector2Int.one;
                foreach (var c in new[] { origin, origin + Vector2Int.right, origin + Vector2Int.up, origin + Vector2Int.one })
                {
                    Assert.IsFalse(road.HasTile((Vector3Int)c), $"mill block cell {c} is off the road");
                    Assert.IsTrue(grid.transform.Find("GroundTilemap").GetComponent<Tilemap>().HasTile((Vector3Int)c), $"cell {c} on the ground");
                }

                Assert.NotNull(GameObject.Find("Feed Mill (current game art)"), "the game's Feed Mill beside it");
                Assert.Greater(GameObject.Find("Buildings (existing, static)").transform.childCount, 5, "the town's buildings");
            }
            finally
            {
                EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }

        [Test]
        public void Game_IsUnchanged_TestSceneOutOfBuild_FeedMillKeepsItsArt()
        {
            var inBuild = EditorBuildSettings.scenes.Select(s => s.path).ToList();
            CollectionAssert.DoesNotContain(inBuild, FeedMillTest.ScenePath);
            CollectionAssert.AreEqual(new[] { "Assets/_Game/Scenes/Boot.unity", "Assets/_Game/Scenes/Town.unity" }, inBuild);
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(ProjectSetup.ContentPath);
            var feedMill = content.Buildings.First(b => b.Id == "feed_mill");
            // 2027-01-01: the game uses the Feed Mill V4 picture; the old one stays in the project.
            Assert.AreEqual("Assets/_Game/Art/Buildings/Production/Building_feed_mill_v4.png", AssetDatabase.GetAssetPath(feedMill.Sprite));
            Assert.IsTrue(System.IO.File.Exists("Assets/_Game/Art/Buildings/Production/PH_Building_feed_mill.png"), "old Feed Mill picture kept");
        }
    }
}
