using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace LastBlock.Core
{
    /// <summary>
    /// Central pixel-art Sprite and Tile registry (32x32 PPU, Point filtering, zero-null guarantee).
    /// </summary>
    public static class SpriteRegistry
    {
        private static readonly Dictionary<string, Sprite> _sprites = new Dictionary<string, Sprite>();
        private static readonly Dictionary<string, Tile> _tiles = new Dictionary<string, Tile>();
        private static Sprite _whiteSprite;

        public static void ClearCache()
        {
            _sprites.Clear();
            _tiles.Clear();
            _whiteSprite = null;
        }

        public static Sprite WhitePixel
        {
            get
            {
                if (_whiteSprite != null) return _whiteSprite;
                var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
                var cols = new Color32[16];
                for (int i = 0; i < 16; i++) cols[i] = new Color32(255, 255, 255, 255);
                tex.SetPixels32(cols);
                tex.Apply();
                _whiteSprite = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f);
                return _whiteSprite;
            }
        }

        /// <summary>
        /// Loads a pixel-art sprite from Resources/Sprites/{relativePath} with automatic PPU scaling and Point/Bilinear filtering.
        /// </summary>
        public static Sprite GetSprite(string relativePath, Vector2? customPivot = null, float ppu = -1f)
        {
            Vector2 pivot = customPivot ?? new Vector2(0.5f, 0.5f);
            bool isSmoothFx = relativePath.Contains("fx_shadow_soft") ||
                              relativePath.Contains("fx_light_halo") ||
                              relativePath.Contains("fx_slash_arc");
            bool isHiResEntity = relativePath.StartsWith("Entities/player_") ||
                                 relativePath.StartsWith("Entities/zombie_") ||
                                 relativePath.StartsWith("Entities/corpse_");

            if (ppu <= 0f)
            {
                ppu = GetDefaultPpu(relativePath, isHiResEntity);
            }

            string cacheKey = $"{relativePath}_{pivot.x:F2}_{pivot.y:F2}_{ppu:F1}";

            if (_sprites.TryGetValue(cacheKey, out var cached) && cached != null)
                return cached;

            string resPath = $"Sprites/{relativePath}";
            Texture2D tex = Resources.Load<Texture2D>(resPath);
            if (tex != null)
            {
                tex.filterMode = isSmoothFx ? FilterMode.Bilinear : FilterMode.Point;
                tex.wrapMode = TextureWrapMode.Clamp;
                var spr = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, ppu, 0, SpriteMeshType.FullRect);
                spr.name = relativePath;
                _sprites[cacheKey] = spr;
                return spr;
            }

            Sprite directSprite = Resources.Load<Sprite>(resPath);
            if (directSprite != null)
            {
                if (directSprite.texture != null)
                    directSprite.texture.filterMode = isSmoothFx ? FilterMode.Bilinear : FilterMode.Point;
                _sprites[cacheKey] = directSprite;
                return directSprite;
            }

            // Procedural fallback for headless tests or missing keys
            Sprite fallback = CreateProceduralFallback(relativePath, pivot, ppu);
            _sprites[cacheKey] = fallback;
            return fallback;
        }

        private static float GetDefaultPpu(string relativePath, bool isHiResEntity)
        {
            // Normalize player, live zombies, and zombie corpses to consistent human world scale (~0.595 units shoulder width)
            switch (relativePath)
            {
                case "Entities/player_unarmed": return 43.5f;
                case "Entities/player_unarmed_attack": return 48.7f;
                case "Entities/player_pistol": return 42.0f;
                case "Entities/player_melee": return 42.0f;
                case "Entities/player_crowbar": return 40.3f;
                case "Entities/player_axe": return 38.6f;
                case "Entities/player_stone_axe": return 38.6f;
                case "Entities/player_hammer": return 38.6f;
                case "Entities/player_stone_hammer": return 40.3f;
                case "Entities/player_hoe": return 38.6f;
                case "Entities/player_fishing_rod": return 38.6f;
                case "Entities/player_shotgun": return 37.0f;
                case "Entities/player_rifle": return 35.3f;

                case "Entities/zombie_walker": return 52.0f;
                case "Entities/zombie_sprinter": return 53.0f;
                case "Entities/zombie_hazmat": return 53.3f;

                case "Entities/corpse_walker": return 36.0f;
                case "Entities/corpse_sprinter": return 36.0f;
                case "Entities/corpse_hazmat": return 35.0f;

                case "World/prop_light_switch_on": return 78.0f;
                case "World/prop_light_switch_off": return 78.0f;

                default: return isHiResEntity ? 42f : GameConstants.PixelsPerUnit;
            }
        }

        public static Tile GetTile(string relativePath, Tile.ColliderType colliderType = Tile.ColliderType.None)
        {
            string key = $"{relativePath}_{colliderType}";
            if (_tiles.TryGetValue(key, out var cached) && cached != null)
                return cached;

            var tile = ScriptableObject.CreateInstance<Tile>();
            tile.name = relativePath;
            tile.sprite = GetSprite(relativePath, new Vector2(0.5f, 0.5f), GameConstants.PixelsPerUnit);
            tile.color = Color.white;
            tile.colliderType = colliderType;
            _tiles[key] = tile;
            return tile;
        }

        private static Sprite CreateProceduralFallback(string key, Vector2 pivot, float ppu)
        {
            int size = 32;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            int hash = key.GetHashCode();
            Color baseCol = GameConstants.ColorConcrete;
            if (key.Contains("grass")) baseCol = GameConstants.ColorOlive;
            else if (key.Contains("asphalt") || key.Contains("road")) baseCol = GameConstants.ColorWetAsphalt;
            else if (key.Contains("brick") || key.Contains("rust") || key.Contains("wood")) baseCol = GameConstants.ColorRust;
            else if (key.Contains("blood") || key.Contains("med")) baseCol = GameConstants.MoodleRed;
            else if (key.Contains("zombie")) baseCol = new Color(0.42f, 0.52f, 0.38f, 1f);
            else if (key.Contains("player")) baseCol = new Color(0.36f, 0.44f, 0.32f, 1f);

            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool border = x == 0 || y == 0 || x == size - 1 || y == size - 1;
                    float noise = (((x * 37 + y * 17 + hash) & 15) / 15f - 0.5f) * 0.12f;
                    Color c = border ? baseCol * 0.65f : new Color(
                        Mathf.Clamp01(baseCol.r + noise),
                        Mathf.Clamp01(baseCol.g + noise),
                        Mathf.Clamp01(baseCol.b + noise),
                        1f);
                    pixels[y * size + x] = c;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            var s = Sprite.Create(tex, new Rect(0, 0, size, size), pivot, ppu);
            s.name = $"Fallback_{key}";
            return s;
        }
    }
}
