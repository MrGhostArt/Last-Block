namespace LastBlock.Core
{
    /// <summary>
    /// 6 anatomical body zones as specified in Lab 1, Lab 2 & Lab 3 GDD (DayZ-style medicine).
    /// </summary>
    public enum BodyZone
    {
        Head = 0,
        Torso = 1,
        LeftArm = 2,
        RightArm = 3,
        LeftLeg = 4,
        RightLeg = 5
    }

    public enum WoundType
    {
        Scratch = 0,      // Подряпина
        Laceration = 1,   // Рвана рана
        DeepWound = 2,    // Глибока рана (потребує зашивання!)
        BulletWound = 3,  // Кульове поранення (потребує зашивання!)
        Bite = 4          // Укус зараженого (високий ризик інфекції й кровотечі!)
    }

    public enum BandageQuality
    {
        None = 0,
        DirtyRag = 1,       // Зупиняє кров, але викликає ризик інфекції рани!
        SterileBandage = 2  // Чистий/стерильний перев'язувальний матеріал
    }

    public enum MoveStance
    {
        Crouch = 0,
        Walk = 1,
        Sprint = 2
    }

    public enum SurfaceType
    {
        Grass = 0,
        Dirt = 1,
        Asphalt = 2,
        Concrete = 3,
        WoodFloor = 4,
        CreakyWood = 5,
        CeramicTile = 6,
        BrokenGlass = 7, // +30 tiles acoustic spike per GDD!
        Puddle = 8,
        MetalGrate = 9,
        Water = 10
    }

    public enum ItemCategory
    {
        MeleeWeapon,
        RangedWeapon,
        Ammo,
        Medical,
        Food,
        Water,
        Material,
        Tool,
        Backpack,
        LoreNote
    }

    public enum AmmoType
    {
        None = 0,
        Pistol9mm = 1,
        Shotgun12G = 2,
        Rifle545 = 3
    }

    public enum ZombieArchetype
    {
        Walker = 0,
        Sprinter = 1,
        ArmoredHazmat = 2
    }

    public enum ZombieState
    {
        Idle = 0,
        Wander = 1,
        InvestigateSound = 2,
        InvestigateLight = 3,
        Chase = 4,
        AttackObstacle = 5,
        AttackPlayer = 6,
        Dead = 7
    }

    public enum HitSector
    {
        Front = 0,
        LeftFlank = 1,
        RightFlank = 2,
        Rear = 3
    }

    public enum ZombieAttackPhase
    {
        None = 0,
        WindUp = 1,
        Lunge = 2,
        Recovery = 3
    }

    public enum ZombieAttackKind
    {
        ClawSwipe = 0,
        BiteLunge = 1
    }

    public enum ZombieHitOutcome
    {
        IgnoredGrace = 0,
        GlancingBlock = 1,
        FullWound = 2
    }

    public enum WeatherType
    {
        Overcast = 0,
        LightRain = 1,
        ColdStorm = 2,
        DenseFog = 3
    }

    public enum MoodleSeverity
    {
        None = 0,
        Green = 1,  // Нормальний / позитивний стан
        Yellow = 2, // Увага
        Red = 3     // Критичний стан
    }

    public enum HudHandedness
    {
        RightHanded = 0,
        LeftHanded = 1 // Кастомізація під лівшу (ГДД ЛР №2-3)
    }

    public enum GameActionKey
    {
        Interact,
        Flashlight,
        Reload,
        Barricade,
        QuickShove,
        QuickBandage,
        ThrowDecoy,
        ToggleInventory,
        ToggleMedical,
        ToggleJournal,
        Crouch,
        Sprint
    }

    public static class GameEnumExtensions
    {
        public static string ToUkrainian(this BodyZone zone)
        {
            return zone switch
            {
                BodyZone.Head => "Голова",
                BodyZone.Torso => "Торс",
                BodyZone.LeftArm => "Ліва рука",
                BodyZone.RightArm => "Права рука",
                BodyZone.LeftLeg => "Ліва нога",
                BodyZone.RightLeg => "Права нога",
                _ => zone.ToString()
            };
        }

        public static string ToUkrainian(this WoundType wound)
        {
            return wound switch
            {
                WoundType.Scratch => "Подряпина",
                WoundType.Laceration => "Рвана рана",
                WoundType.DeepWound => "Глибока рана",
                WoundType.BulletWound => "Кульове поранення",
                WoundType.Bite => "Укус зараженого",
                _ => wound.ToString()
            };
        }

        public static string ToUkrainian(this WeatherType weather)
        {
            return weather switch
            {
                WeatherType.Overcast => "Похмуро",
                WeatherType.LightRain => "Мряка / Дощ",
                WeatherType.ColdStorm => "Холодна злива",
                WeatherType.DenseFog => "Густий туман",
                _ => weather.ToString()
            };
        }

        public static string ToUkrainian(this MoveStance stance)
        {
            return stance switch
            {
                MoveStance.Crouch => "Присід (Стелс)",
                MoveStance.Walk => "Крок",
                MoveStance.Sprint => "Біг",
                _ => stance.ToString()
            };
        }

        public static string ToUkrainian(this ZombieArchetype archetype)
        {
            return archetype switch
            {
                ZombieArchetype.Walker => "Блукач",
                ZombieArchetype.Sprinter => "Бігун",
                ZombieArchetype.ArmoredHazmat => "Захищений заражений",
                _ => archetype.ToString()
            };
        }
    }
}
