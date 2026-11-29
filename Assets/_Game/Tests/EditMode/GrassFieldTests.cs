using System.IO;
using NUnit.Framework;
using TownBuilder.Domain;
using TownBuilder.EditorTools;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>v0.43.2: the flowing grass (one texture over 4 × 4 cells) and the ground details' rules.</summary>
    public sealed class GrassFieldTests
    {
        [Test]
        public void PatternTile_PicksThePieceForItsPlaceOnTheGrid_AlsoBelowZero()
        {
            Assert.AreEqual(0, PatternTile.Mod(0, 4));
            Assert.AreEqual(3, PatternTile.Mod(-1, 4));
            Assert.AreEqual(1, PatternTile.Mod(9, 4));
            var tile = GrassFieldArt.LoadTile(Season.Spring);
            Assert.NotNull(tile, "grass pattern tile missing: run the setup");
            Assert.AreEqual(4, tile.Size);
            Assert.AreSame(tile.SpriteAt(1, 2), tile.SpriteAt(5, 6), "repeats every 4 cells");
            Assert.AreSame(tile.SpriteAt(-1, -1), tile.SpriteAt(3, 3));
            Assert.AreNotSame(tile.SpriteAt(0, 0), tile.SpriteAt(1, 0), "neighbours show different pieces");
        }

        [Test]
        public void EverySeason_Has16CellSizedPieces()
        {
            foreach (Season s in System.Enum.GetValues(typeof(Season)))
            {
                var tile = GrassFieldArt.LoadTile(s);
                Assert.NotNull(tile, s.ToString());
                for (int y = 0; y < 4; y++)
                for (int x = 0; x < 4; x++)
                {
                    var sp = tile.SpriteAt(x, y);
                    Assert.NotNull(sp, $"{s} {x},{y}");
                    Assert.AreEqual(new Vector2(128, 64), sp.rect.size);
                    Assert.AreEqual(128f, sp.pixelsPerUnit);
                }
            }
        }

        [Test]
        public void Grass_FlowsAcrossCells_NoVisibleEdges()
        {
            // Along each shared edge, the colour just inside one cell matches the colour just inside its neighbour.
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(File.ReadAllBytes(GrassFieldArt.AtlasPath(Season.Spring)));
            var tile = GrassFieldArt.LoadTile(Season.Spring);
            Color At(int cx, int cy, float dx, float dy)
            {
                var r = tile.SpriteAt(cx, cy).rect;
                return tex.GetPixel((int)(r.x + 64 + dx), (int)(r.y + 32 + dy));
            }

            float worst = 0f, total = 0f;
            int n = 0;
            for (int cy = 0; cy < 4; cy++)
            for (int cx = 0; cx < 4; cx++)
            for (float k = 0.15f; k < 0.9f; k += 0.1f)
            {
                // Shared edge with the +X neighbour: from the cell's right corner (64, 0) to its top corner (0, 32).
                float ex = 64f * (1f - k), ey = 32f * k;
                var inside = At(cx, cy, ex - 2.5f, ey - 2.5f);
                var across = At(cx + 1, cy, ex - 64f + 2.5f, ey - 32f + 2.5f); // the same spot seen from the neighbour, just inside it
                float d = Mathf.Abs(inside.r - across.r) + Mathf.Abs(inside.g - across.g) + Mathf.Abs(inside.b - across.b);
                worst = Mathf.Max(worst, d);
                total += d;
                n++;
            }

            Object.DestroyImmediate(tex);
            Assert.Less(total / n, 0.06f, "on average the two sides of an edge look the same");
            Assert.Less(worst, 0.5f, "no hard break at any edge");
        }

        [Test]
        public void Details_FollowTheSeasons()
        {
            Assert.IsTrue(GroundDetails.SeasonAllows(GroundDetails.Kind.Flowers, Season.Spring));
            Assert.IsTrue(GroundDetails.SeasonAllows(GroundDetails.Kind.Flowers, Season.Summer));
            Assert.IsFalse(GroundDetails.SeasonAllows(GroundDetails.Kind.Flowers, Season.Autumn));
            Assert.IsFalse(GroundDetails.SeasonAllows(GroundDetails.Kind.Dirt, Season.Winter), "under the snow");
            Assert.IsTrue(GroundDetails.SeasonAllows(GroundDetails.Kind.Pebbles, Season.Winter));
            Assert.IsTrue(GroundDetails.SeasonAllows(GroundDetails.Kind.Rock, Season.Winter));
        }

        [Test]
        public void DetailSprites_Exist()
        {
            Assert.AreEqual(3, GrassFieldArt.LoadDetails(GrassFieldArt.PebbleNames).Length);
            Assert.AreEqual(1, GrassFieldArt.LoadDetails(GrassFieldArt.RockNames).Length);
            Assert.AreEqual(3, GrassFieldArt.LoadDetails(GrassFieldArt.FlowerNames).Length);
            Assert.AreEqual(2, GrassFieldArt.LoadDetails(GrassFieldArt.DirtNames).Length);
        }
    }
}
