using System;
using UnityEngine;

namespace LastBlock.World
{
    public enum RoofStyleType
    {
        Shingles = 0,
        Concrete = 1,
        Metal = 2,
        None = 3
    }

    public enum LootPresetType
    {
        CustomOnly = 0,
        CabinStarter = 1,
        ResidentialRandom = 2,
        PharmacyMedCabinet = 3,
        SurgicalSafe = 4,
        GroceryShelf = 5,
        RefrigeratorPerishable = 6,
        WarehouseMaterials = 7,
        FuelReserve = 8,
        MilitaryArmory = 9,
        AbandonedCarTrunk = 10,
        SurvivorCorpse = 11,
        MilitaryAmmoCrate = 12,
        GasStationShelf = 13
    }

    [Serializable]
    public struct SimpleLootEntry
    {
        [Tooltip("ID предмета з ItemDatabase (напр. pistol, ammo_9mm, fuel_can, wood_plank, sterile_bandage)")]
        public string ItemId;
        [Min(1)]
        public int Quantity;

        public SimpleLootEntry(string itemId, int quantity)
        {
            ItemId = itemId;
            Quantity = Mathf.Max(1, quantity);
        }
    }
}
