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

            var importer = (TextureImporter)assetImporter;
            importer.filterMode = FilterMode.Point;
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

            if (assetPath.Contains("fx_circle_ring"))
                importer.spritePixelsPerUnit = 64f;
            else if (assetPath.Contains("fx_white_pixel"))
                importer.spritePixelsPerUnit = 4f;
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
