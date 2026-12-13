using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Titanica
{
    namespace EditorTools
    {
        /// <summary>
        /// Draws Pip, the helper dragon, as 64x64 pixel art from simple shapes, then auto-outlines and shades it.
        /// Eight frames: wing up or down, eyes open or shut, mouth shut or open. Index = wing * 4 + blink * 2 + mouth.
        /// </summary>
        public static class DragonArt
        {
            public const string Folder = "Assets/UI/Dragon";
            const int Size = 64;

            const byte Empty = 0, Outline = 1, Body = 2, Shade = 3, Belly = 4, Wing = 5, Rib = 6, Horn = 7,
                White = 8, Pupil = 9, Mouth = 10, Blush = 11, Spike = 12, Light = 13;

            static readonly Color32[] Palette =
            {
                new Color32(0, 0, 0, 0),
                new Color32(34, 20, 31, 255),
                new Color32(69, 184, 140, 255),
                new Color32(43, 128, 107, 255),
                new Color32(255, 220, 133, 255),
                new Color32(250, 133, 77, 255),
                new Color32(199, 77, 51, 255),
                new Color32(255, 242, 209, 255),
                new Color32(255, 255, 255, 255),
                new Color32(31, 20, 46, 255),
                new Color32(158, 31, 56, 255),
                new Color32(255, 140, 153, 255),
                new Color32(255, 158, 56, 255),
                new Color32(128, 222, 168, 255)
            };

            [MenuItem("Titanica/Rebuild Dragon Sprites")]
            public static Sprite[] Build()
            {
                if (!AssetDatabase.IsValidFolder(Folder))
                    AssetDatabase.CreateFolder("Assets/UI", "Dragon");

                var sprites = new Sprite[8];
                for (int wing = 0; wing < 2; wing++)
                {
                    for (int blink = 0; blink < 2; blink++)
                    {
                        for (int mouth = 0; mouth < 2; mouth++)
                        {
                            int index = wing * 4 + blink * 2 + mouth;
                            byte[,] grid = Draw(wing == 1, blink == 1, mouth == 1);
                            string path = Folder + "/Pip_" + index + ".png";
                            File.WriteAllBytes(path, ToTexture(grid, 1).EncodeToPNG());
                            AssetDatabase.ImportAsset(path);
                            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                            importer.textureType = TextureImporterType.Sprite;
                            importer.spriteImportMode = SpriteImportMode.Single;
                            importer.filterMode = FilterMode.Point;
                            importer.mipmapEnabled = false;
                            importer.alphaIsTransparency = true;
                            importer.textureCompression = TextureImporterCompression.Uncompressed;
                            importer.spritePixelsPerUnit = 64f;
                            importer.SaveAndReimport();
                            sprites[index] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                        }
                    }
                }

                return sprites;
            }

            /// <summary>A big preview of one frame, for checking the art by eye.</summary>
            public static void Preview(string path, bool wingDown, bool blink, bool mouth, int scale)
            {
                File.WriteAllBytes(path, ToTexture(Draw(wingDown, blink, mouth), scale).EncodeToPNG());
            }

            static Texture2D ToTexture(byte[,] grid, int scale)
            {
                var tex = new Texture2D(Size * scale, Size * scale, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        Color32 c = Palette[grid[x, y]];
                        for (int sy = 0; sy < scale; sy++)
                        {
                            for (int sx = 0; sx < scale; sx++)
                                tex.SetPixel(x * scale + sx, y * scale + sy, c);
                        }
                    }
                }

                tex.Apply();
                return tex;
            }

            delegate bool Shape(float x, float y);

            static Shape Ellipse(float cx, float cy, float rx, float ry)
            {
                return (x, y) =>
                {
                    float dx = (x - cx) / rx;
                    float dy = (y - cy) / ry;
                    return dx * dx + dy * dy <= 1f;
                };
            }

            static Shape Poly(params float[] xy)
            {
                return (x, y) =>
                {
                    bool inside = false;
                    int n = xy.Length / 2;
                    for (int i = 0, j = n - 1; i < n; j = i++)
                    {
                        float xi = xy[i * 2], yi = xy[i * 2 + 1];
                        float xj = xy[j * 2], yj = xy[j * 2 + 1];
                        if ((yi > y) != (yj > y) && x < (xj - xi) * (y - yi) / (yj - yi) + xi)
                            inside = !inside;
                    }

                    return inside;
                };
            }

            static void Fill(byte[,] g, Shape shape, byte color, bool ring = false)
            {
                if (ring)
                {
                    // Outline where this part overlaps something already drawn, so overlapping parts stay readable.
                    var edge = new List<Vector2Int>();
                    for (int y = 0; y < Size; y++)
                    {
                        for (int x = 0; x < Size; x++)
                        {
                            if (g[x, y] == Empty || shape(x + 0.5f, y + 0.5f))
                                continue;
                            if (shape(x + 1.5f, y + 0.5f) || shape(x - 0.5f, y + 0.5f) || shape(x + 0.5f, y + 1.5f) || shape(x + 0.5f, y - 0.5f))
                                edge.Add(new Vector2Int(x, y));
                        }
                    }

                    foreach (Vector2Int p in edge)
                        g[p.x, p.y] = Outline;
                }

                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        if (shape(x + 0.5f, y + 0.5f))
                            g[x, y] = color;
                    }
                }
            }

            static void FillOnto(byte[,] g, Shape shape, byte color, byte only)
            {
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        if (g[x, y] == only && shape(x + 0.5f, y + 0.5f))
                            g[x, y] = color;
                    }
                }
            }

            static void Line(byte[,] g, int x0, int y0, int x1, int y1, byte color)
            {
                int dx = Mathf.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
                int dy = -Mathf.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
                int err = dx + dy;
                while (true)
                {
                    Set(g, x0, y0, color);
                    if (x0 == x1 && y0 == y1)
                        break;
                    int e2 = 2 * err;
                    if (e2 >= dy) { err += dy; x0 += sx; }
                    if (e2 <= dx) { err += dx; y0 += sy; }
                }
            }

            static void Set(byte[,] g, int x, int y, byte color)
            {
                if (x >= 0 && y >= 0 && x < Size && y < Size)
                    g[x, y] = color;
            }

            static byte[,] Draw(bool wingDown, bool blink, bool mouthOpen)
            {
                var g = new byte[Size, Size];

                // Wing, behind everything.
                if (!wingDown)
                {
                    Fill(g, Poly(24, 30, 9, 55, 15, 50, 18, 57, 22, 48, 28, 53, 30, 33), Wing);
                    Line(g, 24, 31, 10, 53, Rib);
                    Line(g, 24, 31, 18, 55, Rib);
                    Line(g, 25, 31, 27, 51, Rib);
                }
                else
                {
                    Fill(g, Poly(24, 31, 3, 38, 9, 34, 4, 28, 12, 29, 10, 21, 28, 26), Wing);
                    Line(g, 24, 30, 5, 37, Rib);
                    Line(g, 24, 29, 6, 28, Rib);
                    Line(g, 24, 28, 11, 23, Rib);
                }

                // Tail curling back and up, with a spade tip.
                Fill(g, Ellipse(16, 14, 5.5f, 4.5f), Body);
                Fill(g, Ellipse(11, 13, 4.2f, 3.6f), Body);
                Fill(g, Ellipse(7, 15, 3.2f, 3.2f), Body);
                Fill(g, Ellipse(5, 19, 2.6f, 2.8f), Body);
                Fill(g, Ellipse(5, 22, 2f, 2.2f), Body);
                Fill(g, Poly(5, 22, 1, 27, 6, 31, 9, 26), Spike, true);

                // Back spikes peek over the spine.
                Fill(g, Poly(13, 23, 15, 31, 19, 25), Spike);
                Fill(g, Poly(19, 27, 22, 35, 25, 29), Spike);
                Fill(g, Poly(26, 31, 29, 38, 31, 32), Spike);

                // Legs and feet.
                Fill(g, Ellipse(18, 9, 4.2f, 4.5f), Body);
                Fill(g, Ellipse(30, 9, 3.8f, 4.5f), Body);
                Fill(g, Ellipse(19, 5, 5f, 2.6f), Body, true);
                Fill(g, Ellipse(31, 5, 4.6f, 2.6f), Body, true);
                Set(g, 23, 4, Horn); Set(g, 24, 5, Horn);
                Set(g, 35, 4, Horn); Set(g, 36, 5, Horn);

                // Round body and belly.
                Fill(g, Ellipse(24, 17, 11f, 10f), Body, true);
                FillOnto(g, Ellipse(28.5f, 15f, 6.2f, 8.2f), Belly, Body);
                // Belly plates.
                for (int x = 22; x <= 35; x++)
                {
                    if (g[x, 11] == Belly) g[x, 11] = Rib;
                    if (g[x, 15] == Belly) g[x, 15] = Rib;
                    if (g[x, 19] == Belly) g[x, 19] = Rib;
                }

                // Little arm held up in front.
                Fill(g, Ellipse(34, 20, 3.2f, 2.6f), Body, true);
                Set(g, 37, 21, Horn); Set(g, 37, 19, Horn);

                // Neck, horns, head, snout.
                Fill(g, Ellipse(33, 28, 6f, 9f), Body);
                Fill(g, Poly(34, 44, 39, 47, 30, 57, 31, 50), Horn, true);
                Fill(g, Poly(41, 47, 46, 46, 45, 58), Horn, true);
                Fill(g, Ellipse(41, 37, 11f, 10.5f), Body, true);
                Fill(g, Ellipse(50.5f, 32.5f, 8.5f, 6f), Body);

                Shading(g);

                // Face.
                if (!blink)
                {
                    Fill(g, Ellipse(43.5f, 40f, 3.6f, 4.6f), White, true);
                    Fill(g, Ellipse(44.8f, 39.6f, 1.9f, 3.1f), Pupil);
                    Set(g, 45, 42, White);
                    Set(g, 44, 41, White);
                }
                else
                {
                    Line(g, 40, 39, 47, 39, Outline);
                    Set(g, 40, 40, Outline);
                    Set(g, 47, 40, Outline);
                }

                // A cocky brow. Pip is cool, not cute. Mostly.
                Line(g, 40, 46, 46, 45, Outline);
                Fill(g, Ellipse(38.5f, 32.5f, 2.6f, 1.6f), Blush);
                Set(g, 55, 35, Outline);
                Set(g, 56, 35, Outline);

                if (!mouthOpen)
                {
                    Line(g, 45, 30, 47, 29, Outline);
                    Line(g, 47, 29, 57, 29, Outline);
                    Set(g, 50, 28, White);
                }
                else
                {
                    Fill(g, Ellipse(51.5f, 28.5f, 5.2f, 3.2f), Mouth, true);
                    Set(g, 49, 31, White);
                    Set(g, 54, 31, White);
                    Fill(g, Ellipse(51.5f, 26.8f, 2.4f, 1.1f), Blush);
                }

                OutlineEdges(g);
                return g;
            }

            /// <summary>Rim shade on the lower right of body-coloured areas, a light on the upper left.</summary>
            static void Shading(byte[,] g)
            {
                var result = (byte[,])g.Clone();
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        if (g[x, y] != Body)
                            continue;
                        if (!IsSkin(g, x + 2, y - 2))
                            result[x, y] = Shade;
                        else if (!IsSkin(g, x - 2, y + 2) && !IsSkin(g, x - 1, y + 3))
                            result[x, y] = Light;
                    }
                }

                System.Array.Copy(result, g, result.Length);
            }

            static bool IsSkin(byte[,] g, int x, int y)
            {
                if (x < 0 || y < 0 || x >= Size || y >= Size)
                    return false;
                byte c = g[x, y];
                return c == Body || c == Belly || c == Shade || c == Light || c == Rib;
            }

            static void OutlineEdges(byte[,] g)
            {
                var edge = new List<Vector2Int>();
                for (int y = 0; y < Size; y++)
                {
                    for (int x = 0; x < Size; x++)
                    {
                        if (g[x, y] != Empty)
                            continue;
                        if (Solid(g, x + 1, y) || Solid(g, x - 1, y) || Solid(g, x, y + 1) || Solid(g, x, y - 1))
                            edge.Add(new Vector2Int(x, y));
                    }
                }

                foreach (Vector2Int p in edge)
                    g[p.x, p.y] = Outline;
            }

            static bool Solid(byte[,] g, int x, int y)
            {
                return x >= 0 && y >= 0 && x < Size && y < Size && g[x, y] != Empty && g[x, y] != Outline;
            }
        }
    }
}
