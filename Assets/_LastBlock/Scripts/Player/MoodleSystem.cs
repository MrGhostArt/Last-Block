using System.Collections.Generic;
using LastBlock.Core;
using LastBlock.Inventory;

namespace LastBlock.Player
{
    public struct MoodleEntry
    {
        public string Code;
        public string TitleUk;
        public string DetailUk;
        public MoodleSeverity Severity;
    }

    /// <summary>
    /// Industrial status moodlets (Green = Normal, Yellow = Attention, Red = Critical).
    /// </summary>
    public static class MoodleSystem
    {
        public static void EvaluateMoodles(
            AnatomicalHealthSystem health,
            InventorySystem inventory,
            List<MoodleEntry> output,
            bool isCarryingGenerator = false,
            bool isGrabbedByZombie = false,
            bool isCarryingCrate = false,
            int carriedCrateItemCount = 0)
        {
            output.Clear();
            if (health == null) return;

            if (isGrabbedByZombie)
            {
                output.Add(new MoodleEntry
                {
                    Code = "GRAB",
                    TitleUk = "ЗАХВАТ ЗОМБІ",
                    DetailUk = "Вас схопили за одяг! Натисніть [V], щоб відштовхнути.",
                    Severity = MoodleSeverity.Red
                });
            }

            if (isCarryingGenerator)
            {
                output.Add(new MoodleEntry
                {
                    Code = "CARRY",
                    TitleUk = "ГЕНЕРАТОР У РУКАХ",
                    DetailUk = "Руки зайняті, біг і зброя недоступні! [ПКМ / B] — поставити на землю.",
                    Severity = MoodleSeverity.Yellow
                });
            }
            else if (isCarryingCrate)
            {
                output.Add(new MoodleEntry
                {
                    Code = "CARRY_CRATE",
                    TitleUk = $"СКРИНЯ В РУКАХ ({carriedCrateItemCount} предм.)",
                    DetailUk = "Руки зайняті, біг і зброя недоступні! [ПКМ / B] — поставити на землю.",
                    Severity = MoodleSeverity.Yellow
                });
            }

            // 1. Bleeding
            float bleed = health.TotalBleedRateMlPerSec;
            if (bleed > 10f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "BLEED",
                    TitleUk = "МАСИВНА КРОВОТЕЧА",
                    DetailUk = $"Втрата {bleed:F1} мл/с! Негайно зашийте або перебинтуйте [Q / H].",
                    Severity = MoodleSeverity.Red
                });
            }
            else if (bleed > 0.1f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "BLEED",
                    TitleUk = "Кровотеча",
                    DetailUk = $"Відкрита рана ({bleed:F1} мл/с). Потрібен бинт.",
                    Severity = MoodleSeverity.Yellow
                });
            }

            // 2. Infection & Sepsis
            float maxLocalInf = 0f;
            foreach (BodyZone z in System.Enum.GetValues(typeof(BodyZone)))
            {
                float inf = health.GetZone(z).MaxLocalInfection;
                if (inf > maxLocalInf) maxLocalInf = inf;
            }

            if (health.SystemicSepsis > 30f || maxLocalInf >= 60f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "SEPSIS",
                    TitleUk = "СЕПСИС / ІНФЕКЦІЯ",
                    DetailUk = "Зараження крові! Обробіть рани спиртом і прийміть антибіотики.",
                    Severity = MoodleSeverity.Red
                });
            }
            else if (maxLocalInf >= 15f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "INFECT",
                    TitleUk = "Запалення рани",
                    DetailUk = "Брудна пов'язка викликає інфекцію. Продезінфікуйте!",
                    Severity = MoodleSeverity.Yellow
                });
            }

            // 3. Fracture
            if (health.HasAnyFracture)
            {
                bool unSplinted = false;
                foreach (BodyZone z in System.Enum.GetValues(typeof(BodyZone)))
                {
                    var zs = health.GetZone(z);
                    if (zs.IsFractured && !zs.IsSplinted) unSplinted = true;
                }
                output.Add(new MoodleEntry
                {
                    Code = "FRACTURE",
                    TitleUk = unSplinted ? "ПЕРЕЛОМ КІСТКИ" : "Шина накладена",
                    DetailUk = unSplinted ? "Різкий біль та втрата рухливості! Накладіть шину." : "Перелом зафіксовано, уникайте перевантажень.",
                    Severity = unSplinted ? MoodleSeverity.Red : MoodleSeverity.Yellow
                });
            }

            // 4. Pain / Shock
            if (health.EffectivePain >= 60f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "PAIN",
                    TitleUk = "БОЛЬОВИЙ ШОК",
                    DetailUk = "Сильний тремор рук, приціл збитий. Прийміть знеболювальне!",
                    Severity = MoodleSeverity.Red
                });
            }
            else if (health.EffectivePain >= 25f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "PAIN",
                    TitleUk = "Біль",
                    DetailUk = "Знижена точність стрільби.",
                    Severity = MoodleSeverity.Yellow
                });
            }

            // 5. Thirst
            if (health.Thirst < 20f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "THIRST",
                    TitleUk = "ЗНЕВОДНЕННЯ",
                    DetailUk = "Критична спрага! Знайдіть або прокип'ятіть воду.",
                    Severity = MoodleSeverity.Red
                });
            }
            else if (health.Thirst < 48f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "THIRST",
                    TitleUk = "Спрага",
                    DetailUk = "Відновлення витривалості сповільнене.",
                    Severity = MoodleSeverity.Yellow
                });
            }

            // 6. Hunger
            if (health.Hunger < 20f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "HUNGER",
                    TitleUk = "ГОЛОДУВАННЯ",
                    DetailUk = "Втрата сил та здоров'я.",
                    Severity = MoodleSeverity.Red
                });
            }
            else if (health.Hunger < 48f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "HUNGER",
                    TitleUk = "Голод",
                    DetailUk = "Час підкріпитися.",
                    Severity = MoodleSeverity.Yellow
                });
            }

            // 7. Wetness & Cold
            if (health.BodyTempC < 35.3f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "COLD",
                    TitleUk = "ГІПОТЕРМІЯ",
                    DetailUk = $"Температура тіла {health.BodyTempC:F1}°C! Зігрійтеся біля вогнища.",
                    Severity = MoodleSeverity.Red
                });
            }
            else if (health.ClothingWetness > 45f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "WET",
                    TitleUk = "Мокрий одяг",
                    DetailUk = $"Вологість {health.ClothingWetness:F0}%. Ризик переохолодження.",
                    Severity = MoodleSeverity.Yellow
                });
            }

            // 8. Encumbrance
            if (inventory != null)
            {
                if (inventory.IsOverencumbered)
                {
                    output.Add(new MoodleEntry
                    {
                        Code = "WEIGHT",
                        TitleUk = "ПЕРЕВАНТАЖЕННЯ",
                        DetailUk = $"Вага {inventory.CurrentWeightKg:F1}/{inventory.MaxWeightKg:F0} кг. Повільний і гучний крок!",
                        Severity = MoodleSeverity.Red
                    });
                }
                else if (inventory.EncumbranceRatio > 0.80f)
                {
                    output.Add(new MoodleEntry
                    {
                        Code = "WEIGHT",
                        TitleUk = "Важкий вантаж",
                        DetailUk = $"Зайнято {inventory.CurrentWeightKg:F1}/{inventory.MaxWeightKg:F0} кг.",
                        Severity = MoodleSeverity.Yellow
                    });
                }
            }

            // 9. Healthy Green Moodle when in optimal state (GDD: Зелений — Нормальний стан)
            if (output.Count == 0 && health.CoreHealth >= 80f)
            {
                output.Add(new MoodleEntry
                {
                    Code = "OK",
                    TitleUk = "СТАБІЛЬНИЙ СТАН",
                    DetailUk = "Показники організму в нормі. Готовий до вилазки.",
                    Severity = MoodleSeverity.Green
                });
            }

            // Sort Red -> Yellow -> Green
            output.Sort((a, b) => b.Severity.CompareTo(a.Severity));
        }
    }
}
