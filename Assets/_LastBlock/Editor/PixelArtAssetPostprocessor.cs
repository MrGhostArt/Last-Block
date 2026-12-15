using System.IO;
using LastBlock.Core;
using UnityEditor;
using UnityEngine;

namespace LastBlock.Editor
{
    /// <summary>
    /// Ensures all generated 2D pixel-art sprites import cleanly at 32 PPU, Point filtering, Uncompressed,
    /// with Normal Maps linked as Secondary Textures (_NormalMap) for URP 2D Lighting!
    /// </summary>
    public class PixelArtAssetPostprocessor : AssetPostprocessor
    {
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith("Assets/Resources/Sprites/"))
                return;

            bool isSmoothFx = assetPath.Contains("fx_shadow_soft") ||
                              assetPath.Contains("fx_light_halo") ||
                              assetPath.Contains("fx_slash_arc") ||
                              assetPath.Contains("menu_bg_");
            bool isHiResEntity = assetPath.Contains("/player_") ||
                                 assetPath.Contains("/zombie_") ||
                                 assetPath.Contains("/corpse_");

            var importer = (TextureImporter)assetImporter;
            importer.filterMode = isSmoothFx ? FilterMode.Bilinear : FilterMode.Point;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.npotScale = TextureImporterNPOTScale.None;

            if (assetPath.EndsWith("_n.png"))
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.convertToNormalmap = false;
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.isReadable = true;

            if (assetPath.Contains("fx_circle_ring") || assetPath.Contains("fx_shadow_soft") || assetPath.Contains("fx_light_halo"))
                importer.spritePixelsPerUnit = 64f;
            else if (assetPath.Contains("fx_white_pixel"))
                importer.spritePixelsPerUnit = 4f;
            else if (isHiResEntity)
                importer.spritePixelsPerUnit = 42f;
            else
                importer.spritePixelsPerUnit = GameConstants.PixelsPerUnit;

            // Link URP 2D Normal Map if a matching _n.png exists alongside wall sprites
            string normalPath = assetPath.Replace(".png", "_n.png");
            if (File.Exists(normalPath))
            {
                var normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
                if (normalTex != null)
                {
                    importer.secondarySpriteTextures = new[]
                    {
                        new SecondarySpriteTexture
                        {
                            name = "_NormalMap",
                            texture = normalTex
                        }
                    };
                }
            }
        }
    }
}
