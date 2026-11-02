using UnityEngine;

namespace LastBlock.Core
{
    /// <summary>
    /// Unity ScriptableObject defining survival balance presets (Inspector-editable + selectable in Main Menu).
    /// </summary>
    [CreateAssetMenu(fileName = "SurvivalBalanceProfile", menuName = "LAST BLOCK/Survival Balance Profile", order = 1)]
    public class SurvivalBalanceProfileSO : ScriptableObject
    {
        public string ProfileId = "hardcore_default";
        public string TitleUk = "Хардкор (Канон ГДД)";
        [TextArea(2, 4)]
        public string DescriptionUk = "Висока ціна помилки, відключення води на 3-й день, електрики на 4-й день, пермасмерть.";

        [Header("Деградація інфраструктури (Фаза 5)")]
        public int WaterShutoffDay = 3;
        public int PowerShutoffDay = 4;
        public float FoodSpoilageMultiplier = 1.0f;

        [Header("Анатомічна медицина та метаболізм")]
        public float BleedRateMultiplier = 1.0f;
        public float InfectionRateMultiplier = 1.0f;
        public float MetabolicDrainMultiplier = 1.0f;

        [Header("ШІ заражених та Адаптивний режисер")]
        public float ZombieDamageMultiplier = 1.0f;
        public float ZombieHearingMultiplier = 1.0f;
        public float HordeIntensityMultiplier = 1.0f;

        public static SurvivalBalanceProfileSO CreateRuntimePreset(int index)
        {
            var so = CreateInstance<SurvivalBalanceProfileSO>();
            switch (index)
            {
                case 0: // Explorer Sandbox (for learning mechanics)
                    so.ProfileId = "explorer";
                    so.TitleUk = "Дослідник (М'який старт)";
                    so.DescriptionUk = "Повільніший голод і кровотеча, вода вимикається на 4-й день. Ідеально для вивчення карти.";
                    so.WaterShutoffDay = 4;
                    so.PowerShutoffDay = 5;
                    so.BleedRateMultiplier = 0.75f;
                    so.InfectionRateMultiplier = 0.75f;
                    so.MetabolicDrainMultiplier = 0.75f;
                    so.ZombieDamageMultiplier = 0.80f;
                    so.HordeIntensityMultiplier = 0.75f;
                    break;

                case 2: // Brutal Realism
                    so.ProfileId = "brutal_realism";
                    so.TitleUk = "Безкомпромісний Реалізм";
                    so.DescriptionUk = "Екстремальна чутливість заражених до звуку, стрімка крововтрата, ранній колапс мереж.";
                    so.WaterShutoffDay = 2;
                    so.PowerShutoffDay = 3;
                    so.FoodSpoilageMultiplier = 1.35f;
                    so.BleedRateMultiplier = 1.35f;
                    so.InfectionRateMultiplier = 1.40f;
                    so.MetabolicDrainMultiplier = 1.20f;
                    so.ZombieDamageMultiplier = 1.30f;
                    so.ZombieHearingMultiplier = 1.25f;
                    so.HordeIntensityMultiplier = 1.40f;
                    break;

                default: // Canonical GDD Hardcore
                    so.ProfileId = "hardcore_default";
                    so.TitleUk = "Хардкор (Канон ГДД)";
                    so.DescriptionUk = "Збалансований симулятор LAST BLOCK: вода до 3-го дня, світло до 4-го, пермасмерть.";
                    break;
            }
            return so;
        }
    }
}
