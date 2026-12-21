using System;
using System.Collections.Generic;
using LastBlock.Core;
using LastBlock.Inventory;
using UnityEngine;

namespace LastBlock.World
{
    /// <summary>
    /// Inspector-friendly loot configurator for WorldContainer prefabs placed in Scene View.
    /// </summary>
    [RequireComponent(typeof(WorldContainer))]
    public class AuthoredLootConfig : MonoBehaviour
    {
        public LootPresetType Preset = LootPresetType.CustomOnly;
        public bool SpawnLoreNote;
        public string SpecificLoreNoteId = string.Empty;
        public List<SimpleLootEntry> GuaranteedItems = new List<SimpleLootEntry>();

        public void PopulateContainer(WorldContainer container, string locationCategory, System.Random rng, ref int sectorHeavyWeaponsSpawned)
        {
            if (container == null) return;
            ItemDatabase.EnsureInitialized();
            container.Items.Clear();

            if (Preset == LootPresetType.RefrigeratorPerishable)
                container.IsRefrigerated = true;

            float richness = ResolveDifficultyLootMultiplier();
            AddPresetItems(container.Items, Preset, rng, richness, ref sectorHeavyWeaponsSpawned);

            for (int i = 0; i < GuaranteedItems.Count; i++)
            {
                var entry = GuaranteedItems[i];
                if (string.IsNullOrWhiteSpace(entry.ItemId)) continue;
                string trimmed = entry.ItemId.Trim();
                var inst = ItemInstance.Create(trimmed, Mathf.Max(1, entry.Quantity));
                if (inst != null)
                {
                    container.Items.Add(inst);
                    if (trimmed == "shotgun" || trimmed == "rifle")
                        sectorHeavyWeaponsSpawned++;
                }
            }

            if (SpawnLoreNote)
            {
                string noteId = !string.IsNullOrWhiteSpace(SpecificLoreNoteId)
                    ? SpecificLoreNoteId.Trim()
                    : ItemDatabase.GetRandomNoteForLocation(
                        string.IsNullOrWhiteSpace(locationCategory) ? "Residential" : locationCategory,
                        rng).id;
                var noteItem = ItemInstance.Create("lore_note", 1, noteId);
                if (noteItem != null) container.Items.Add(noteItem);
            }
        }

        private static float ResolveDifficultyLootMultiplier()
        {
            var profile = GameManager.Instance != null ? GameManager.Instance.ActiveBalanceProfile : null;
            if (profile == null) return 1.0f;
            if (profile.ProfileId == "explorer") return 1.28f;
            if (profile.ProfileId == "brutal_realism") return 0.72f;
            return 1.0f;
        }

        private static void AddPresetItems(
            List<ItemInstance> target,
            LootPresetType preset,
            System.Random rng,
            float richness,
            ref int sectorHeavyWeaponsSpawned)
        {
            void Add(string id, int qty)
            {
                var item = ItemInstance.Create(id, qty);
                if (item != null) target.Add(item);
            }

            void AddBlueprint(params string[] preferredIds)
            {
                string bpId = CraftingSystem.GetRandomBlueprintId(rng, preferredIds);
                var bpItem = ItemInstance.Create("recipe_note", 1, bpId);
                if (bpItem != null) target.Add(bpItem);
            }

            bool Roll(double baseChance) => rng.NextDouble() < (baseChance * richness);

            switch (preset)
            {
                case LootPresetType.CabinStarter:
                    Add("wood_plank", rng.Next(2, 4));
                    Add("nails", rng.Next(4, 9));
                    Add("dirty_rag", rng.Next(1, 3));
                    break;

                case LootPresetType.ResidentialRandom:
                    if (rng.NextDouble() > 0.82 * richness) break;
                    if (Roll(0.60)) Add("clothing", 1);
                    if (Roll(0.42)) Add("canned_food", 1);
                    else if (Roll(0.35)) Add("clean_water", 1);
                    if (Roll(0.35)) Add("painkillers", 1);
                    else if (Roll(0.32)) Add("battery", 1);
                    if (Roll(0.16)) AddBlueprint(CraftingSystem.BpPrimitiveTools, CraftingSystem.BpSpear, CraftingSystem.BpFishing);
                    if (target.Count == 0) Add("dirty_rag", rng.Next(1, 3));
                    break;

                case LootPresetType.PharmacyMedCabinet:
                    Add("sterile_bandage", rng.Next(1, 3));
                    if (Roll(0.58)) Add("antiseptic", 1);
                    if (Roll(0.52)) Add("painkillers", rng.Next(1, 3));
                    if (Roll(0.22)) Add("antibiotics", 1);
                    if (Roll(0.24)) AddBlueprint(CraftingSystem.BpFieldMed);
                    break;

                case LootPresetType.SurgicalSafe:
                    Add("suture_kit", 1);
                    Add("antibiotics", 1);
                    Add("splint", 1);
                    if (Roll(0.70)) Add("medkit", 1);
                    if (Roll(0.40)) AddBlueprint(CraftingSystem.BpFieldMed);
                    break;

                case LootPresetType.GroceryShelf:
                    double shelfRoll = rng.NextDouble();
                    if (shelfRoll > 0.78 * richness)
                    {
                        if (rng.NextDouble() < 0.45) Add("spoiled_food", 1);
                        break;
                    }
                    if (Roll(0.55)) Add("canned_food", 1);
                    if (Roll(0.50)) Add("clean_water", 1);
                    if (Roll(0.22)) Add(rng.NextDouble() < 0.5 ? "battery" : "duct_tape", 1);
                    if (target.Count == 0)
                        Add(rng.NextDouble() < 0.55 ? "canned_food" : "clean_water", 1);
                    break;

                case LootPresetType.RefrigeratorPerishable:
                    Add("fresh_meat", rng.Next(1, 3));
                    if (Roll(0.45)) Add("clean_water", 1);
                    break;

                case LootPresetType.WarehouseMaterials:
                    Add("wood_plank", rng.Next(2, 5));
                    Add("nails", rng.Next(4, 9));
                    if (Roll(0.48)) Add("scrap_metal", rng.Next(1, 3));
                    if (Roll(0.34)) Add("duct_tape", 1);
                    if (Roll(0.32)) Add("hammer", 1);
                    else if (Roll(0.18)) Add(rng.NextDouble() < 0.65 ? "crowbar" : "axe", 1);
                    if (Roll(0.18)) AddBlueprint(CraftingSystem.BpSmithing, CraftingSystem.BpDefense, CraftingSystem.BpPrimitiveTools);
                    break;

                case LootPresetType.FuelReserve:
                    if (Roll(0.45)) Add("fuel_can", 1);
                    else Add("empty_fuel_can", 1);
                    if (Roll(0.50)) Add("battery", 1);
                    else Add("scrap_metal", rng.Next(1, 3));
                    if (Roll(0.28)) Add("duct_tape", 1);
                    if (Roll(0.14)) AddBlueprint(CraftingSystem.BpSmithing);
                    break;

                case LootPresetType.GasStationShelf:
                    Add("empty_fuel_can", 1);
                    if (Roll(0.38)) Add("fuel_can", 1);
                    if (Roll(0.55)) Add("canned_food", 1);
                    if (Roll(0.45)) Add("clean_water", 1);
                    if (Roll(0.40)) Add("duct_tape", 1);
                    if (Roll(0.35)) Add("battery", 1);
                    if (Roll(0.22)) AddBlueprint(CraftingSystem.BpSmithing, CraftingSystem.BpFishing);
                    break;

                case LootPresetType.MilitaryArmory:
                    if (sectorHeavyWeaponsSpawned < 2 && (sectorHeavyWeaponsSpawned == 0 || Roll(0.45)))
                    {
                        bool spawnShotgun = rng.NextDouble() < 0.5;
                        if (spawnShotgun)
                        {
                            Add("shotgun", 1);
                            Add("ammo_shells", rng.Next(8, 15));
                        }
                        else
                        {
                            Add("rifle", 1);
                            Add("ammo_rifle", rng.Next(18, 31));
                        }
                        if (Roll(0.55)) Add("medkit", 1);
                        sectorHeavyWeaponsSpawned++;
                    }
                    else
                    {
                        RollMilitaryAmmoAndRations(rng, richness, Add);
                    }
                    break;

                case LootPresetType.MilitaryAmmoCrate:
                    RollMilitaryAmmoAndRations(rng, richness, Add);
                    break;

                case LootPresetType.AbandonedCarTrunk:
                    if (rng.NextDouble() > 0.68 * richness) break;
                    if (Roll(0.52)) Add("scrap_metal", rng.Next(1, 3));
                    if (Roll(0.45)) Add("dirty_rag", rng.Next(1, 3));
                    if (Roll(0.14)) Add("fuel_can", 1);
                    else if (Roll(0.26)) Add("empty_fuel_can", 1);
                    else if (Roll(0.24)) Add("ammo_9mm", rng.Next(4, 9));
                    else if (Roll(0.16)) Add("hammer", 1);
                    else if (Roll(0.18)) Add("painkillers", 1);
                    if (target.Count == 0) Add("dirty_rag", 1);
                    break;

                case LootPresetType.SurvivorCorpse:
                    if (Roll(0.65)) Add("sterile_bandage", 1);
                    else Add("dirty_rag", 1);
                    if (Roll(0.60)) Add("ammo_9mm", rng.Next(4, 9));
                    if (Roll(0.32)) Add("painkillers", 1);
                    if (Roll(0.28)) AddBlueprint();
                    break;
            }
        }

        private static void RollMilitaryAmmoAndRations(System.Random rng, float richness, Action<string, int> addFn)
        {
            double r = rng.NextDouble();
            if (r < 0.40) addFn("ammo_9mm", rng.Next(8, 16));
            else if (r < 0.72) addFn("ammo_shells", rng.Next(5, 10));
            else addFn("ammo_rifle", rng.Next(10, 20));

            if (rng.NextDouble() < 0.45 * richness) addFn("mre", 1);
            if (rng.NextDouble() < 0.35 * richness) addFn("sterile_bandage", rng.Next(1, 3));
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.95f, 0.78f, 0.25f, 0.85f);
            Gizmos.DrawWireCube(transform.position, new Vector3(0.92f, 0.92f, 0.05f));
        }
    }
}
