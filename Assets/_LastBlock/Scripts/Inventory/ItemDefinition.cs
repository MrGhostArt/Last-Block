using System;
using LastBlock.Core;
using UnityEngine;

namespace LastBlock.Inventory
{
    [Serializable]
    public class ItemDefinition
    {
        public string Id;
        public string NameUk;
        public string DescriptionUk;
        public ItemCategory Category;
        public string IconPath;
        public float WeightKg = 0.5f;
        public int MaxStack = 1;
        public bool HasDurability;
        public float MaxDurability = 100f;

        // Food spoilage (Core Loop Phase 5)
        public bool IsPerishable;
        public float ShelfLifeHours = 36f;
        public string SpoiledItemId = "spoiled_food";

        // Nutrition & Vitals
        public float HungerRestore;
        public float ThirstRestore;
        public float EnergyRestore;
        public float HealthDelta;
        public bool CausesSicknessRisk;

        // Medical properties
        public bool IsBandage;
        public BandageQuality BandageType;
        public bool IsDisinfectant;
        public bool IsSuture;
        public bool IsSplint;
        public float PainReduction;
        public float AntibioticPotency;

        // Combat properties (Melee / Ranged)
        public float Damage = 15f;
        public float RangeTiles = 1.45f;
        public float CooldownSec = 0.55f;
        public float StaminaCost = 10f;
        public float KnockbackForce = 3.5f;
        public float NoiseRadiusTiles = 3.5f;
        public AmmoType RequiredAmmo = AmmoType.None;
        public int MagazineSize = 1;
        public int PelletsPerShot = 1;
        public float BaseSpreadDegrees = 3f;
        public float ReloadTimeSec = 1.6f;

        public Sprite GetIcon() => SpriteRegistry.GetSprite(IconPath);
    }

    [Serializable]
    public class ItemInstance
    {
        public string ItemId;
        public int Quantity = 1;
        public float Durability = 100f;
        public float FreshnessHoursRemaining = -1f; // >0 for perishable items
        public int AmmoInMag;
        public string CustomNoteId;

        [NonSerialized] private ItemDefinition _cachedDef;

        public ItemDefinition Definition
        {
            get
            {
                if (_cachedDef == null || _cachedDef.Id != ItemId)
                    _cachedDef = ItemDatabase.Get(ItemId);
                return _cachedDef;
            }
        }

        public float TotalWeightKg => (Definition != null ? Definition.WeightKg : 0.1f) * Mathf.Max(1, Quantity);

        public string DisplayNameUk
        {
            get
            {
                if (ItemId == "recipe_note" && !string.IsNullOrEmpty(CustomNoteId))
                    return CraftingSystem.GetBlueprintDisplayNameUk(CustomNoteId);
                return Definition != null ? Definition.NameUk : ItemId;
            }
        }

        public ItemInstance Clone()
        {
            return new ItemInstance
            {
                ItemId = ItemId,
                Quantity = Quantity,
                Durability = Durability,
                FreshnessHoursRemaining = FreshnessHoursRemaining,
                AmmoInMag = AmmoInMag,
                CustomNoteId = CustomNoteId
            };
        }

        public static ItemInstance Create(string itemId, int qty = 1, string noteId = null)
        {
            var def = ItemDatabase.Get(itemId);
            if (def == null) return null;
            return new ItemInstance
            {
                ItemId = itemId,
                Quantity = Mathf.Clamp(qty, 1, def.MaxStack),
                Durability = def.MaxDurability,
                FreshnessHoursRemaining = def.IsPerishable ? def.ShelfLifeHours : -1f,
                AmmoInMag = def.Category == ItemCategory.RangedWeapon ? Mathf.Max(1, def.MagazineSize / 2) : 0,
                CustomNoteId = noteId
            };
        }
    }
}
