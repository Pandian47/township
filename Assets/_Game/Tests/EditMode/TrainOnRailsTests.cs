using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace TownBuilder.Tests
{
    /// <summary>
    /// v0.45.10: the locomotive's wheels sit on the same rails as the wagons'. The track runs along grid Y, which on screen has a
    /// slope of -0.5; the lowest line of that slope touching a picture's solid pixels is where its wheels meet the rails. Its
    /// intercept (y + 0.5 x, world units from the pivot) moves 0.5 per cell along grid X, so the contact is 2 x intercept cells
    /// from the pivot. Engine and wagons must put that line at the same place.
    /// </summary>
    public sealed class TrainOnRailsTests
    {
        private const string Art = "Assets/_Game/Art/Vehicles/";

        [TestCase("PH_Vehicle_train_engine.png", TrainMover.OwnEngineAcross, "going away")]
        [TestCase("PH_Vehicle_train_engine_back.png", TrainMover.OwnEngineBackAcross, "coming back")]
        public void EngineWheels_MeetTheRails_WhereTheWagonsDo(string engineFile, float engineAcross, string way)
        {
            float wagons = TrainMover.PictureWagonAcross + Contact("PH_Vehicle_wagon_empty.png", TrainMover.PictureWagonScale);
            float engine = engineAcross + Contact(engineFile, TrainMover.EngineScale);
            Assert.AreEqual(wagons, engine, 0.06f, $"engine {way}: its wheels on the wagons' rails (cells across the track)");
        }

        private static float Contact(string file, float scale)
        {
            string path = Art + file;
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            Assert.NotNull(sprite, path);
            var tex = new Texture2D(2, 2);
            tex.LoadImage(System.IO.File.ReadAllBytes(path));
            var px = tex.GetPixels32();
            int w = tex.width, h = tex.height;
            var pivot = sprite.pivot; // pixels from the bottom-left
            var values = new List<float>();
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                if (px[y * w + x].a >= 160)
                    values.Add((y - pivot.y) + 0.5f * (x - pivot.x));
            Object.DestroyImmediate(tex);
            values.Sort();
            float lowest = values[Mathf.Min(25, values.Count - 1)]; // ignore a few stray pixels
            return 2f * lowest / sprite.pixelsPerUnit * scale;
        }
    }
}
