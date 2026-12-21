using UnityEngine;

namespace LastBlock.Core
{
    /// <summary>
    /// Global constants matching the LAST BLOCK Game Design Document (32x32 Tilemap, Raycast FoV 90, palette, layers).
    /// </summary>
    public static class GameConstants
    {
        // Spatial & Tilemap Grid (32x32 px = 1 Unity Unit)
        public const int PixelsPerUnit = 32;
        public const float TileSize = 1.0f;
        public const int DefaultCityWidth = 88;
        public const int DefaultCityHeight = 88;
        public const float MetersPerTile = 1.25f; // Used for realistic km telemetry

        // Field of View (Dynamic Day/Night/Flashlight/Lit-Room Raycast FoV)
        public const float FovAngleDegrees = 145f;
        public const float FovDayAngleDegrees = 145f;
        public const float FovNightAngleDegrees = 75f;
        public const float FovNightFlashlightAngleDegrees = 115f;
        public const float FovNightLitRoomAngleDegrees = 140f;
        public const float FovViewDistance = 14.5f;
        public const float CloseSixthSenseRadius = 1.35f;
        public const int FovRayCount = 96;

        // World Degradation Schedule (Core Loop Phase 5)
        public const int WaterShutoffDay = 3;
        public const int PowerShutoffDay = 4;
        // 15 real min Day (05:30..20:30 = 15 game hours) + 10 real min Night (20:30..05:30 = 9 game hours) = 25 min full cycle
        public const float DayStartHour = 5.5f;
        public const float NightStartHour = 20.5f;
        public const float DayDurationRealMinutes = 15f;
        public const float NightDurationRealMinutes = 10f;
        public const float DayRealSecondsPerGameHour = (DayDurationRealMinutes * 60f) / (NightStartHour - DayStartHour); // 60.0s / game hour
        public const float NightRealSecondsPerGameHour = (NightDurationRealMinutes * 60f) / (24f - (NightStartHour - DayStartHour)); // 66.67s / game hour
        public const float RealSecondsPerGameHour = 62.5f; // Average across full 25-minute cycle

        // Physics2D Layer Indices (matching ProjectSettings/TagManager.asset)
        public const int LayerDefault = 0;
        public const int LayerObstacles = 6;
        public const int LayerLowObstacles = 7;
        public const int LayerPlayer = 8;
        public const int LayerInfected = 9;
        public const int LayerInteractables = 10;
        public const int LayerProjectiles = 11;
        public const int LayerRoof = 12;

        public static int VisionBlockerMask => (1 << LayerObstacles);
        public static int MovementBlockerMask => (1 << LayerObstacles) | (1 << LayerLowObstacles);
        public static int ProjectileHitMask => (1 << LayerObstacles) | (1 << LayerInfected) | (1 << LayerPlayer);

        // Sorting Layer Names
        public const string SortGround = "Ground";
        public const string SortFloor = "Floor";
        public const string SortDecals = "Decals";
        public const string SortShadows = "Shadows";
        public const string SortEntities = "Entities";
        public const string SortProjectiles = "Projectiles";
        public const string SortRoof = "Roof";
        public const string SortFogOfWar = "FogOfWar";
        public const string SortWorldUI = "WorldUI";

        // GDD Desaturated Post-Industrial Color System (Olive, Rust, Concrete, Wet Asphalt, Critical)
        public static readonly Color ColorOlive = new Color(0.290f, 0.325f, 0.231f, 1f);        // #4A533B
        public static readonly Color ColorOliveDark = new Color(0.180f, 0.208f, 0.141f, 1f);    // #2E3524
        public static readonly Color ColorRust = new Color(0.545f, 0.271f, 0.157f, 1f);         // #8B4528
        public static readonly Color ColorConcrete = new Color(0.431f, 0.447f, 0.459f, 1f);     // #6E7275
        public static readonly Color ColorConcreteLight = new Color(0.680f, 0.700f, 0.710f, 1f);
        public static readonly Color ColorWetAsphalt = new Color(0.165f, 0.180f, 0.200f, 1f);   // #2A2E33
        public static readonly Color ColorPanelBg = new Color(0.102f, 0.114f, 0.125f, 0.94f);
        public static readonly Color ColorPanelHeader = new Color(0.165f, 0.184f, 0.196f, 0.98f);
        public static readonly Color ColorSlotBg = new Color(0.140f, 0.155f, 0.168f, 0.95f);

        // GDD Industrial Moodle Readability Colors (Green = Normal, Yellow = Attention, Red = Critical)
        public static readonly Color MoodleGreen = new Color(0.310f, 0.520f, 0.280f, 1f);
        public static readonly Color MoodleYellow = new Color(0.820f, 0.580f, 0.180f, 1f);
        public static readonly Color MoodleRed = new Color(0.760f, 0.210f, 0.170f, 1f);
    }
}
