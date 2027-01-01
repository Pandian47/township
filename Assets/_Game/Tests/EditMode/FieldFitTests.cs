using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>v0.45.50: the field's soil lies on its own grid cell, not half a row higher.</summary>
    public sealed class FieldFitTests
    {
        private const string FieldPath = "Assets/_Game/Art/Buildings/Farming/PH_Building_field.png";

        [Test]
        public void FieldSoil_MatchesItsCell()
        {
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(FieldPath);
            var texture = new Texture2D(2, 2);
            Assert.IsTrue(texture.LoadImage(File.ReadAllBytes(FieldPath)));
            var pixels = texture.GetPixels32();
            int w = texture.width, h = texture.height;
            float scale = w / sprite.rect.width; // the imported texture may be smaller than the file
            float ppu = sprite.pixelsPerUnit * scale;
            Vector2 pivot = sprite.pivot * scale;

            // The soil's left and right corners: its widest row.
            int left = w, right = -1, cornerRow = 0;
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (pixels[y * w + x].a < 128) continue;
                if (x < left) { left = x; cornerRow = y; }
                if (x > right) right = x;
            }

            Assert.AreEqual(1f, (right - left + 1) / ppu, 0.02f, "one cell wide");
            Assert.AreEqual(0.25f, (cornerRow - pivot.y) / ppu, 0.012f, "side corners at the cell's side corners");
            Assert.AreEqual(0f, ((left + right) * 0.5f - pivot.x) / ppu, 0.02f, "centred on the cell");
            Object.DestroyImmediate(texture);
        }
    }
}
