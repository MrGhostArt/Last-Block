using System.Collections.Generic;
using LastBlock.Core;
using UnityEngine;

namespace LastBlock.Inventory
{
    public class CraftIngredient
    {
        public string ItemId;
        public int Count;

        public CraftIngredient(string id, int count)
        {
            ItemId = id;
            Count = count;
        }
    }

    public class CraftRecipe
    {
        public string Id;
        public string TitleUk;
        public string DescriptionUk;
        public List<CraftIngredient> Ingredients = new List<CraftIngredient>();
        public string RequiredToolItemId; // Optional non-consumed tool (e.g. knife)
        public bool RequiresHeatSource;    // True for water boiling, cooking, rag sterilization
        public string ResultItemId;
        public int ResultCount = 1;
        public float NoiseRadius = 2.5f;
    }

    /// <summary>
    /// Survival crafting, water boiling, wound-dressing sterilization, weapon repair, and fortification prep.
    /// </summary>
    public static class CraftingSystem
    {
        private static List<CraftRecipe> _recipes;

        public static IReadOnlyList<CraftRecipe> Recipes
        {
            get
            {
                if (_recipes == null) BuildRecipes();
                return _recipes;
            }
        }

        private static void BuildRecipes()
        {
            _recipes = new List<CraftRecipe>
            {
                new CraftRecipe
                {
                    Id = "boil_water",
                    TitleUk = "Прокип'ятити технічну воду",
                    DescriptionUk = "Знезаражує брудну воду на багатті або робочій плиті.",
                    Ingredients = { new CraftIngredient("dirty_water", 1) },
                    RequiresHeatSource = true,
                    ResultItemId = "clean_water",
                    ResultCount = 1,
                    NoiseRadius = 1.8f
                },
                new CraftRecipe
                {
                    Id = "cook_meat",
                    TitleUk = "Засмажити свіже м'ясо",
                    DescriptionUk = "Термічна обробка м'яса подовжує термін придатності й підвищує поживність.",
                    Ingredients = { new CraftIngredient("fresh_meat", 1) },
                    RequiresHeatSource = true,
                    ResultItemId = "cooked_meat",
                    ResultCount = 1,
                    NoiseRadius = 2.2f
                },
                new CraftRecipe
                {
                    Id = "boil_sterile_rag",
                    TitleUk = "Прокип'ятити ганчірку (стерилізація)",
                    DescriptionUk = "Кип'ятіння перетворює брудну ганчірку на стерильний перев'язувальний бинт.",
                    Ingredients = { new CraftIngredient("dirty_rag", 1) },
                    RequiresHeatSource = true,
                    ResultItemId = "sterile_bandage",
                    ResultCount = 1,
                    NoiseRadius = 1.5f
                },
                new CraftRecipe
                {
                    Id = "alcohol_sterile_rag",
                    TitleUk = "Стерилізувати ганчірки спиртом (x2)",
                    DescriptionUk = "Обробка двох ганчірок антисептиком без потреби у вогнищі.",
                    Ingredients = { new CraftIngredient("dirty_rag", 2), new CraftIngredient("antiseptic", 1) },
                    RequiresHeatSource = false,
                    ResultItemId = "sterile_bandage",
                    ResultCount = 2,
                    NoiseRadius = 1.5f
                },
                new CraftRecipe
                {
                    Id = "tear_clothing",
                    TitleUk = "Порвати старий одяг на ганчірки (x3)",
                    DescriptionUk = "Отримання перев'язувальної тканини зі старого одягу.",
                    Ingredients = { new CraftIngredient("clothing", 1) },
                    RequiresHeatSource = false,
                    ResultItemId = "dirty_rag",
                    ResultCount = 3,
                    NoiseRadius = 2.5f
                },
                new CraftRecipe
                {
                    Id = "craft_splint",
                    TitleUk = "Змайструвати шину від переломів",
                    DescriptionUk = "Поєднує дерев'яну планку та тканину для фіксації зламаної кінцівки.",
                    Ingredients = { new CraftIngredient("wood_plank", 1), new CraftIngredient("dirty_rag", 2) },
                    RequiresHeatSource = false,
                    ResultItemId = "splint",
                    ResultCount = 1,
                    NoiseRadius = 3.0f
                },
                new CraftRecipe
                {
                    Id = "craft_campfire",
                    TitleUk = "Зібрати набір для багаття",
                    DescriptionUk = "Дозволяє розкласти вогнище будь-де для обігріву та кип'ятіння води.",
                    Ingredients = { new CraftIngredient("wood_plank", 2), new CraftIngredient("dirty_rag", 1) },
                    RequiresHeatSource = false,
                    ResultItemId = "campfire_kit",
                    ResultCount = 1,
                    NoiseRadius = 3.5f
                },
                new CraftRecipe
                {
                    Id = "craft_spike_trap",
                    TitleUk = "Виготовити пастку з кілками",
                    DescriptionUk = "Оборонна барикадна пастка для вузьких коридорів і входів.",
                    Ingredients = { new CraftIngredient("wood_plank", 2), new CraftIngredient("nails", 4) },
                    RequiresHeatSource = false,
                    ResultItemId = "spike_trap_kit",
                    ResultCount = 1,
                    NoiseRadius = 6.5f
                }
            };
        }

        public static bool CanCraft(CraftRecipe recipe, InventorySystem inv, bool isNearHeatSource, out string failReason)
        {
            failReason = string.Empty;
            if (recipe == null || inv == null)
            {
                failReason = "Недоступно";
                return false;
            }

            if (recipe.RequiresHeatSource && !isNearHeatSource)
            {
                failReason = "Потрібне активне багаття або плита поруч!";
                return false;
            }

            if (!string.IsNullOrEmpty(recipe.RequiredToolItemId) && inv.CountItem(recipe.RequiredToolItemId) <= 0)
            {
                var toolDef = ItemDatabase.Get(recipe.RequiredToolItemId);
                failReason = $"Потрібен інструмент: {toolDef?.NameUk ?? recipe.RequiredToolItemId}";
                return false;
            }

            for (int i = 0; i < recipe.Ingredients.Count; i++)
            {
                var ing = recipe.Ingredients[i];
                if (inv.CountItem(ing.ItemId) < ing.Count)
                {
                    var def = ItemDatabase.Get(ing.ItemId);
                    failReason = $"Не вистачає: {def?.NameUk ?? ing.ItemId} ({inv.CountItem(ing.ItemId)}/{ing.Count})";
                    return false;
                }
            }

            return true;
        }

        public static bool ExecuteCraft(CraftRecipe recipe, InventorySystem inv, bool isNearHeatSource)
        {
            if (!CanCraft(recipe, inv, isNearHeatSource, out var reason))
            {
                GameEvents.RaiseToast(reason, MoodleSeverity.Yellow);
                return false;
            }

            for (int i = 0; i < recipe.Ingredients.Count; i++)
            {
                inv.ConsumeItem(recipe.Ingredients[i].ItemId, recipe.Ingredients[i].Count);
            }

            var output = ItemInstance.Create(recipe.ResultItemId, recipe.ResultCount);
            inv.TryAddItem(output, true);

            if (AudioManager.Instance != null)
                AudioManager.Instance.Play2D("bandage_wrap", 0.55f);

            GameEvents.RaiseToast($"Виготовлено: {output.Definition.NameUk} x{recipe.ResultCount}", MoodleSeverity.Green);
            return true;
        }

        /// <summary>
        /// Repairs the currently equipped melee/ranged weapon using scrap metal or duct tape.
        /// </summary>
        public static bool TryRepairEquippedWeapon(InventorySystem inv)
        {
            var eq = inv?.GetActiveEquippedItem();
            if (eq?.Definition == null || !eq.Definition.HasDurability)
            {
                GameEvents.RaiseToast("Візьміть у руки зброю для ремонту.", MoodleSeverity.Yellow);
                return false;
            }

            if (eq.Durability >= eq.Definition.MaxDurability - 1f)
            {
                GameEvents.RaiseToast("Спорядження у відмінному стані.", MoodleSeverity.Green);
                return false;
            }

            bool usedTape = inv.ConsumeItem("duct_tape", 1);
            bool usedScrap = !usedTape && inv.ConsumeItem("scrap_metal", 2);
            if (!usedTape && !usedScrap)
            {
                GameEvents.RaiseToast("Для ремонту потрібен Армований скотч (x1) або Металобрухт (x2).", MoodleSeverity.Yellow);
                return false;
            }

            eq.Durability = Mathf.Min(eq.Definition.MaxDurability, eq.Durability + 45f);
            if (AudioManager.Instance != null)
                AudioManager.Instance.Play2D("barricade_hammer", 0.5f);
            GameEvents.RaiseToast($"Відремонтовано: {eq.Definition.NameUk}", MoodleSeverity.Green);
            GameEvents.RaiseInventoryChanged();
            return true;
        }
    }
}
