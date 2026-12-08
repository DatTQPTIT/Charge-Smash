using UnityEngine;
using UnityEditor;
using System.IO;

namespace ChargeAndSmash.Editor
{
    public class AssetGenerator
    {
        [MenuItem("Charge & Smash/Generate Sprites")]
        public static void GenerateAllSprites()
        {
            Directory.CreateDirectory("Assets/Sprites");

            Color transparent = new Color(0, 0, 0, 0);

            // 1. Hammer Sprite
            Texture2D hammerTex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            Color wood = new Color(0.55f, 0.35f, 0.2f, 1f);
            Color metal = new Color(0.32f, 0.35f, 0.4f, 1f);
            Color metalDark = new Color(0.2f, 0.22f, 0.26f, 1f);
            Color blueCap = new Color(0.15f, 0.45f, 0.85f, 1f);

            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                    hammerTex.SetPixel(x, y, transparent);

            for (int i = 0; i < 70; i++)
            {
                int cx = 20 + i;
                int cy = 20 + i;
                for (int dx = -4; dx <= 4; dx++)
                {
                    for (int dy = -4; dy <= 4; dy++)
                    {
                        if (dx * dx + dy * dy <= 16)
                        {
                            int px = Mathf.Clamp(cx + dx, 0, 127);
                            int py = Mathf.Clamp(cy + dy, 0, 127);
                            hammerTex.SetPixel(px, py, wood);
                        }
                    }
                }
            }

            for (int x = 65; x <= 120; x++)
            {
                for (int y = 65; y <= 120; y++)
                {
                    int u = (x - 90) + (y - 90);
                    int v = -(x - 90) + (y - 90);
                    if (Mathf.Abs(u) <= 24 && Mathf.Abs(v) <= 18)
                    {
                        hammerTex.SetPixel(x, y, v > 12 ? blueCap : (Mathf.Abs(u) > 20 || Mathf.Abs(v) > 14 ? metalDark : metal));
                    }
                }
            }
            hammerTex.Apply();
            SaveTextureAsPNG(hammerTex, "Assets/Sprites/HammerSprite.png");

            // 2. Rock Sprite
            Texture2D rockTex = new Texture2D(96, 96, TextureFormat.RGBA32, false);
            Color rockBase = new Color(0.92f, 0.91f, 0.86f, 1f);
            Color rockOutline = new Color(0.2f, 0.22f, 0.25f, 1f);
            Color rockFacet = new Color(0.82f, 0.8f, 0.72f, 1f);

            for (int y = 0; y < 96; y++)
                for (int x = 0; x < 96; x++)
                    rockTex.SetPixel(x, y, transparent);

            Vector2 center = new Vector2(48, 48);
            for (int y = 10; y < 86; y++)
            {
                for (int x = 10; x < 86; x++)
                {
                    Vector2 pos = new Vector2(x, y);
                    float d = Vector2.Distance(pos, center);
                    float angle = Mathf.Atan2(pos.y - center.y, pos.x - center.x);
                    float rMod = 34 + Mathf.Sin(angle * 5) * 4 + Mathf.Cos(angle * 3) * 3;

                    if (d <= rMod)
                    {
                        bool isBorder = d >= rMod - 3.5f;
                        if (isBorder)
                        {
                            rockTex.SetPixel(x, y, rockOutline);
                        }
                        else
                        {
                            bool facet = (x - center.x) > (y - center.y) * 0.5f;
                            rockTex.SetPixel(x, y, facet ? rockFacet : rockBase);
                        }
                    }
                }
            }
            rockTex.Apply();
            SaveTextureAsPNG(rockTex, "Assets/Sprites/RockSprite.png");

            // 3. Heart Sprite
            Texture2D heartTex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            Color heartColor = new Color(0.9f, 0.2f, 0.25f, 1f);
            Color heartDark = new Color(0.6f, 0.1f, 0.15f, 1f);

            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    float nx = (x - 32) / 28f;
                    float ny = (y - 34) / 28f;
                    float f = Mathf.Pow(nx * nx + ny * ny - 0.7f, 3) - nx * nx * Mathf.Pow(ny, 3);
                    if (f <= 0)
                    {
                        heartTex.SetPixel(x, y, ny < -0.2f ? heartDark : heartColor);
                    }
                    else
                    {
                        heartTex.SetPixel(x, y, transparent);
                    }
                }
            }
            heartTex.Apply();
            SaveTextureAsPNG(heartTex, "Assets/Sprites/HeartSprite.png");

            // 4. Belt Rollers Track
            Texture2D beltTex = new Texture2D(128, 32, TextureFormat.RGBA32, false);
            Color beltBg = new Color(0.75f, 0.78f, 0.82f, 1f);
            Color rollerDark = new Color(0.35f, 0.38f, 0.42f, 1f);
            Color rollerLight = new Color(0.6f, 0.63f, 0.68f, 1f);

            for (int y = 0; y < 32; y++)
            {
                for (int x = 0; x < 128; x++)
                {
                    if (y <= 4 || y >= 27)
                    {
                        beltTex.SetPixel(x, y, rollerDark);
                    }
                    else
                    {
                        int slot = (x / 8) % 2;
                        beltTex.SetPixel(x, y, slot == 0 ? rollerLight : beltBg);
                    }
                }
            }
            beltTex.Apply();
            SaveTextureAsPNG(beltTex, "Assets/Sprites/BeltTrackSprite.png");

            // 5. Target Zone Circle Sprite (Bright Yellow / Cyan Target Ring)
            Texture2D targetTex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            Color yellowBorder = new Color(1.0f, 0.84f, 0.0f, 1.0f); // Bright Gold/Yellow border
            Color cyanRing = new Color(0.0f, 0.9f, 1.0f, 0.85f);     // Bright Cyan ring
            Color centerDot = new Color(1.0f, 0.2f, 0.2f, 1.0f);     // Red center dot
            Color innerFill = new Color(0.0f, 0.85f, 1.0f, 0.3f);     // Semi-transparent cyan fill

            Vector2 tCenter = new Vector2(64, 64);
            for (int y = 0; y < 128; y++)
            {
                for (int x = 0; x < 128; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), tCenter);
                    if (dist <= 60)
                    {
                        if (dist >= 52)
                        {
                            targetTex.SetPixel(x, y, yellowBorder);
                        }
                        else if (dist >= 44)
                        {
                            targetTex.SetPixel(x, y, cyanRing);
                        }
                        else if (dist <= 8)
                        {
                            targetTex.SetPixel(x, y, centerDot);
                        }
                        else
                        {
                            targetTex.SetPixel(x, y, innerFill);
                        }
                    }
                    else
                    {
                        targetTex.SetPixel(x, y, transparent);
                    }
                }
            }
            targetTex.Apply();
            SaveTextureAsPNG(targetTex, "Assets/Sprites/TargetZoneCircleSprite.png");

            // 6. Cracked Rock Sprite (For Weak Smash feedback)
            Texture2D crackedTex = new Texture2D(96, 96, TextureFormat.RGBA32, false);
            for (int y = 0; y < 96; y++)
                for (int x = 0; x < 96; x++)
                    crackedTex.SetPixel(x, y, rockTex.GetPixel(x, y));

            // Draw jagged cracks across the rock
            Color crackColor = new Color(0.12f, 0.12f, 0.15f, 1f);
            int[] crackPtsX = { 48, 46, 50, 44, 46, 38, 34, 30, 50, 56, 62, 68 };
            int[] crackPtsY = { 75, 66, 56, 48, 38, 30, 24, 18, 48, 40, 32, 22 };
            for (int i = 0; i < crackPtsX.Length; i++)
            {
                int cx = crackPtsX[i];
                int cy = crackPtsY[i];
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        if (crackedTex.GetPixel(cx + dx, cy + dy).a > 0.5f)
                            crackedTex.SetPixel(cx + dx, cy + dy, crackColor);
            }
            crackedTex.Apply();
            SaveTextureAsPNG(crackedTex, "Assets/Sprites/CrackedRockSprite.png");

            // 7. Charge Ring Sprite (Clean timing ring)
            Texture2D ringTex = new Texture2D(128, 128, TextureFormat.RGBA32, false);
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                    ringTex.SetPixel(x, y, transparent);

            Vector2 rCenter = new Vector2(64, 64);
            Color ringColor = new Color(1.0f, 1.0f, 1.0f, 0.95f);
            Color ringGlow = new Color(0.2f, 0.8f, 1.0f, 0.4f);
            for (int y = 0; y < 128; y++)
            {
                for (int x = 0; x < 128; x++)
                {
                    float dist = Vector2.Distance(new Vector2(x, y), rCenter);
                    if (dist >= 50 && dist <= 58)
                    {
                        ringTex.SetPixel(x, y, ringColor);
                    }
                    else if (dist >= 46 && dist <= 62)
                    {
                        ringTex.SetPixel(x, y, ringGlow);
                    }
                }
            }
            ringTex.Apply();
            SaveTextureAsPNG(ringTex, "Assets/Sprites/ChargeRingSprite.png");

            AssetDatabase.Refresh();

            SetSpriteImporter("Assets/Sprites/HammerSprite.png");
            SetSpriteImporter("Assets/Sprites/RockSprite.png");
            SetSpriteImporter("Assets/Sprites/CrackedRockSprite.png");
            SetSpriteImporter("Assets/Sprites/HeartSprite.png");
            SetSpriteImporter("Assets/Sprites/BeltTrackSprite.png");
            SetSpriteImporter("Assets/Sprites/TargetZoneCircleSprite.png");
            SetSpriteImporter("Assets/Sprites/ChargeRingSprite.png");
        }

        private static void SaveTextureAsPNG(Texture2D tex, string path)
        {
            byte[] bytes = tex.EncodeToPNG();
            File.WriteAllBytes(path, bytes);
        }

        private static void SetSpriteImporter(string path)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.filterMode = FilterMode.Bilinear;
                importer.SaveAndReimport();
            }
        }
    }
}
