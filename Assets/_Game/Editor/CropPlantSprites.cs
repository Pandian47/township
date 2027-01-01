using System.Collections.Generic;
using System.IO;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.U2D;

namespace TownBuilder.EditorTools
{
    /// <summary>
    /// Full-grown crops that move in the wind (v0.45.43). One picture of the whole field can only shift as a whole, so the back
    /// rows would slide over the soil. Here each plant is its own strip of the sprite's mesh, and every strip's root lies on the
    /// same line of the texture (<see cref="RootLine"/>): the SpriteSway shader bends what is above that line and never moves the
    /// root. Still one sprite and one renderer per field.
    /// Textures: Art/Crops/PH_Plants_*.png, three plants side by side (drawn in Sources/crop_plants/*.svg).
    /// </summary>
    public static class CropPlantSprites
    {
        public const string Folder = "Assets/_Game/Art/Crops/Plants";
        /// <summary>Where the plants stand in the texture (0 = bottom, 1 = top). Must match _Root of the CropSway material.</summary>
        public const float RootLine = 0.125f;
        private const int Variants = 3;
        private const float PixelsPerUnit = 512f;
        private const float FieldCentreY = 278f / 1024f; // above the pivot (the field's bottom corner)
        private static readonly float[] Rungs = { 0f, RootLine, 0.42f, 0.7f, 1f }; // more rungs = a softer bend

        private struct Plant
        {
            public float X, Y; // foot, in world units from the pivot
            public int Variant;
            public bool Flip;
        }

        public static string PathFor(string cropId, int picture) => $"{Folder}/PH_Crop_{cropId}_{picture}.asset";

        [MenuItem("Greenly/Art/Rebuild swaying crop sprites")]
        public static void BuildAll()
        {
            Directory.CreateDirectory(Folder);
            Build("corn", 4, Corn(front: 2));
            Build("corn", 5, Corn(front: 2));
            Build("wheat", 4, Wheat());
            Build("wheat", 5, Wheat());
            Build("soybean", 4, Soybean());
            Build("soybean", 5, Soybean());
            Build("sugarcane", 4, Sugarcane());
            Build("sugarcane", 5, Sugarcane());
            AssetDatabase.SaveAssets();
        }

        /// <summary>3 x 3 plants in even lines, back to front. The plants in the side corners are the small ones.</summary>
        private static List<Plant> Corn(int front)
        {
            var plants = Grid(3, 170f / 1024f, -26f / 1024f);
            for (int i = 0; i < plants.Count; i++)
            {
                var p = plants[i];
                bool side = i == 3 || i == 5;
                p.Variant = side ? 1 : i == plants.Count - 1 ? front : 0;
                p.Flip = i == 1 || i == 5 || i == 7 || i == 8;
                plants[i] = p;
            }

            return plants;
        }

        /// <summary>3 x 3 bushes in even lines, on the same spots as the younger pictures.</summary>
        private static List<Plant> Soybean()
        {
            var plants = Grid(3, 170f / 1024f, -26f / 1024f);
            for (int i = 0; i < plants.Count; i++)
            {
                var p = plants[i];
                p.Variant = i % Variants;
                p.Flip = i % 2 == 1;
                plants[i] = p;
            }

            return plants;
        }

        /// <summary>Six clumps of canes in two rows of three along the furrows, on the same spots as the younger pictures.</summary>
        private static List<Plant> Sugarcane()
        {
            var spots = new[] { (20, 130), (-120, 60), (260, 10), (-260, -10), (120, -60), (-20, -130) }; // from the centre, in 1/1024 unit
            var plants = new List<Plant>();
            for (int i = 0; i < spots.Length; i++)
            {
                plants.Add(new Plant
                {
                    X = spots[i].Item1 / 1024f, Y = FieldCentreY + (spots[i].Item2 - 24) / 1024f, Variant = i % Variants, Flip = i % 2 == 1
                });
            }

            return plants;
        }

        private static List<Plant> Wheat()
        {
            var plants = Grid(4, 112.64f / 1024f, -14f / 1024f);
            for (int i = 0; i < plants.Count; i++)
            {
                var p = plants[i];
                p.Variant = i % Variants;
                p.Flip = i % 4 == 1 || i % 4 == 2;
                plants[i] = p;
            }

            return plants;
        }

        /// <summary>Feet of n x n plants along the field's two directions, sorted back to front and left to right.</summary>
        private static List<Plant> Grid(int n, float step, float footOffset)
        {
            var plants = new List<Plant>();
            for (int sum = 0; sum <= 2 * (n - 1); sum++)
            {
                for (int i = 0; i < n; i++)
                {
                    int j = sum - i;
                    if (j < 0 || j >= n) continue;
                    plants.Add(new Plant { X = (i - j) * step, Y = FieldCentreY - (sum - (n - 1)) * step * 0.5f + footOffset });
                }
            }

            return plants;
        }

        private static void Build(string cropId, int picture, List<Plant> plants)
        {
            string texturePath = $"Assets/_Game/Art/Crops/PH_Plants_{cropId}_{picture}.png";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (texture == null) throw new FileNotFoundException("Missing plant strip", texturePath);

            int rows = Rungs.Length;
            var vertices = new NativeArray<Vector3>(plants.Count * rows * 2, Allocator.Temp);
            var uvs = new NativeArray<Vector2>(vertices.Length, Allocator.Temp);
            var indices = new NativeArray<ushort>(plants.Count * (rows - 1) * 6, Allocator.Temp);
            float halfWidth = texture.width / (float)Variants / PixelsPerUnit * 0.5f;
            float height = texture.height / PixelsPerUnit;
            int v = 0, t = 0;
            foreach (var plant in plants)
            {
                float left = plant.Variant / (float)Variants, right = (plant.Variant + 1) / (float)Variants;
                if (plant.Flip) (left, right) = (right, left);
                for (int row = 0; row < rows; row++)
                {
                    float y = plant.Y + (Rungs[row] - RootLine) * height;
                    vertices[v] = new Vector3(plant.X - halfWidth, y, 0f);
                    uvs[v] = new Vector2(left, Rungs[row]);
                    vertices[v + 1] = new Vector3(plant.X + halfWidth, y, 0f);
                    uvs[v + 1] = new Vector2(right, Rungs[row]);
                    if (row < rows - 1)
                    {
                        indices[t++] = (ushort)v; indices[t++] = (ushort)(v + 2); indices[t++] = (ushort)(v + 1);
                        indices[t++] = (ushort)(v + 1); indices[t++] = (ushort)(v + 2); indices[t++] = (ushort)(v + 3);
                    }

                    v += 2;
                }
            }

            // The sprite's own rectangle is only used for its size on screen (culling), so it covers the whole field.
            var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0f),
                texture.width / 1.6f, 0, SpriteMeshType.FullRect);
            sprite.name = $"PH_Crop_{cropId}_{picture}";
            sprite.SetVertexCount(vertices.Length);
            sprite.SetVertexAttribute(VertexAttribute.Position, vertices);
            sprite.SetVertexAttribute(VertexAttribute.TexCoord0, uvs);
            sprite.SetIndices(indices);

            string path = PathFor(cropId, picture);
            var existing = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (existing != null) EditorUtility.CopySerialized(sprite, existing); // keeps the guid
            else AssetDatabase.CreateAsset(sprite, path);
        }
    }
}
