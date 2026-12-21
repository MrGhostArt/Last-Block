using System.Collections.Generic;
using LastBlock.Core;
using UnityEngine;

namespace LastBlock.Inventory
{
    /// <summary>
    /// Grid + Weight survival inventory with food spoilage, backpack expansion, and hotbar management.
    /// </summary>
    public class InventorySystem : MonoBehaviour
    {
        public const int BaseSlotCount = 16;
        public const int BackpackBonusSlots = 8;
        public const float BaseMaxWeightKg = 22.0f;
        public const float BackpackBonusWeightKg = 12.0f;
        public const int HotbarSize = 6;

        private readonly List<ItemInstance> _slots = new List<ItemInstance>();
        private readonly HashSet<string> _unlockedBlueprints = new HashSet<string>();
        public bool HasBackpackEquipped { get; private set; }
        public int ActiveHotbarIndex { get; private set; }

        public int MaxSlots => BaseSlotCount + (HasBackpackEquipped ? BackpackBonusSlots : 0);
        public float MaxWeightKg => BaseMaxWeightKg + (HasBackpackEquipped ? BackpackBonusWeightKg : 0f);

        public IReadOnlyList<ItemInstance> Slots => _slots;
        public IReadOnlyCollection<string> UnlockedBlueprints => _unlockedBlueprints;

        public bool HasBlueprint(string blueprintId)
        {
            return string.IsNullOrEmpty(blueprintId) || _unlockedBlueprints.Contains(blueprintId);
        }

        public bool UnlockBlueprint(string blueprintId)
        {
            if (string.IsNullOrEmpty(blueprintId)) return false;
            bool added = _unlockedBlueprints.Add(blueprintId);
            if (added) GameEvents.RaiseInventoryChanged();
            return added;
        }

        public float CurrentWeightKg
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < _slots.Count; i++)
                {
                    if (_slots[i] != null)
                        sum += _slots[i].TotalWeightKg;
                }
                return sum;
            }
        }

        public float EncumbranceRatio => MaxWeightKg > 0.01f ? CurrentWeightKg / MaxWeightKg : 0f;
        public bool IsOverencumbered => CurrentWeightKg > MaxWeightKg;

        /// <summary>
        /// Movement speed multiplier due to heavy load (1.0 normal, down to 0.45 when severely overloaded).
        /// </summary>
        public float WeightSpeedMultiplier
        {
            get
            {
                float r = EncumbranceRatio;
                if (r <= 0.75f) return 1.0f;
                if (r <= 1.0f) return Mathf.Lerp(1.0f, 0.85f, (r - 0.75f) / 0.25f);
                return Mathf.Clamp(1.0f - (r - 0.85f) * 0.75f, 0.42f, 0.85f);
            }
        }

        /// <summary>
        /// Extra acoustic footstep noise caused by heavy rattling gear.
        /// </summary>
        public float WeightNoiseMultiplier => EncumbranceRatio > 0.85f ? Mathf.Lerp(1.0f, 1.45f, EncumbranceRatio - 0.85f) : 1.0f;

        private void Awake()
        {
            ItemDatabase.EnsureInitialized();
            EnsureSlotCapacity();
        }

        public void EnsureSlotCapacity()
        {
            while (_slots.Count < MaxSlots)
                _slots.Add(null);
        }

        public void ClearInventory()
        {
            _slots.Clear();
            _unlockedBlueprints.Clear();
            HasBackpackEquipped = false;
            ActiveHotbarIndex = 0;
            EnsureSlotCapacity();
            GameEvents.RaiseInventoryChanged();
        }

        public void PopulateStarterLoadout()
        {
            ClearInventory();
            TryAddItem(ItemInstance.Create("knife", 1));
            TryAddItem(ItemInstance.Create("pistol", 1));
            TryAddItem(ItemInstance.Create("ammo_9mm", 14));
            TryAddItem(ItemInstance.Create("sterile_bandage", 2));
            TryAddItem(ItemInstance.Create("antiseptic", 1));
            TryAddItem(ItemInstance.Create("clean_water", 1));
            TryAddItem(ItemInstance.Create("canned_food", 1));
            ActiveHotbarIndex = 0;
            GameEvents.RaiseInventoryChanged();
        }

        public ItemInstance GetActiveEquippedItem()
        {
            EnsureSlotCapacity();
            if (ActiveHotbarIndex < 0 || ActiveHotbarIndex >= HotbarSize || ActiveHotbarIndex >= _slots.Count)
                return null;
            return _slots[ActiveHotbarIndex];
        }

        public void SelectHotbarSlot(int index)
        {
            if (index < 0 || index >= HotbarSize) return;
            ActiveHotbarIndex = index;
            GameEvents.RaiseInventoryChanged();
        }

        public bool EquipBackpack()
        {
            if (HasBackpackEquipped) return false;
            HasBackpackEquipped = true;
            EnsureSlotCapacity();
            GameEvents.RaiseToast("Екіпіровано штурмовий рюкзак (+8 слотів, +12 кг)", MoodleSeverity.Green);
            GameEvents.RaiseInventoryChanged();
            return true;
        }

        /// <summary>
        /// Adds an item respecting slot limits and hard carry ceiling (135% absolute overload cap).
        /// </summary>
        public bool TryAddItem(ItemInstance incoming, bool allowSlightOverload = true)
        {
            if (incoming == null || incoming.Definition == null || incoming.Quantity <= 0)
                return false;

            EnsureSlotCapacity();

            float hardCap = allowSlightOverload ? MaxWeightKg * 1.35f : MaxWeightKg;
            if (CurrentWeightKg + incoming.TotalWeightKg > hardCap + 0.001f)
            {
                GameEvents.RaiseToast("Перевантаження! Недостатньо місця за вагою.", MoodleSeverity.Red);
                return false;
            }

            // Auto-equip backpack if player picks one up and doesn't wear one yet
            if (incoming.Definition.Category == ItemCategory.Backpack && !HasBackpackEquipped)
            {
                EquipBackpack();
                return true;
            }

            // Stack into existing matching slots first
            if (incoming.Definition.MaxStack > 1)
            {
                for (int i = 0; i < MaxSlots; i++)
                {
                    var s = _slots[i];
                    if (s != null && s.ItemId == incoming.ItemId && s.Quantity < incoming.Definition.MaxStack)
                    {
                        int space = incoming.Definition.MaxStack - s.Quantity;
                        int transfer = Mathf.Min(space, incoming.Quantity);
                        s.Quantity += transfer;
                        incoming.Quantity -= transfer;
                        if (incoming.Quantity <= 0)
                        {
                            GameEvents.RaiseInventoryChanged();
                            return true;
                        }
                    }
                }
            }

            // Place remainder in empty slots
            for (int i = 0; i < MaxSlots; i++)
            {
                if (_slots[i] == null)
                {
                    _slots[i] = incoming.Clone();
                    incoming.Quantity = 0;
                    GameEvents.RaiseInventoryChanged();
                    return true;
                }
            }

            GameEvents.RaiseToast("Інвентар заповнений! Немає вільних слотів.", MoodleSeverity.Yellow);
            return false;
        }

        public int CountItem(string itemId)
        {
            EnsureSlotCapacity();
            int total = 0;
            for (int i = 0; i < MaxSlots; i++)
            {
                if (_slots[i] != null && _slots[i].ItemId == itemId)
                    total += _slots[i].Quantity;
            }
            return total;
        }

        public int CountAmmo(AmmoType ammoType)
        {
            if (ammoType == AmmoType.None) return 0;
            EnsureSlotCapacity();
            int total = 0;
            for (int i = 0; i < MaxSlots; i++)
            {
                var s = _slots[i];
                if (s?.Definition != null && s.Definition.Category == ItemCategory.Ammo && s.Definition.RequiredAmmo == ammoType)
                    total += s.Quantity;
            }
            return total;
        }

        public int ConsumeAmmo(AmmoType ammoType, int needed)
        {
            if (ammoType == AmmoType.None || needed <= 0) return 0;
            EnsureSlotCapacity();
            int taken = 0;
            for (int i = 0; i < MaxSlots && taken < needed; i++)
            {
                var s = _slots[i];
                if (s?.Definition != null && s.Definition.Category == ItemCategory.Ammo && s.Definition.RequiredAmmo == ammoType)
                {
                    int grab = Mathf.Min(needed - taken, s.Quantity);
                    s.Quantity -= grab;
                    taken += grab;
                    if (s.Quantity <= 0) _slots[i] = null;
                }
            }
            if (taken > 0) GameEvents.RaiseInventoryChanged();
            return taken;
        }

        public bool ConsumeItem(string itemId, int amount = 1)
        {
            if (CountItem(itemId) < amount) return false;
            int remaining = amount;
            for (int i = MaxSlots - 1; i >= 0 && remaining > 0; i--)
            {
                var s = _slots[i];
                if (s != null && s.ItemId == itemId)
                {
                    int grab = Mathf.Min(remaining, s.Quantity);
                    s.Quantity -= grab;
                    remaining -= grab;
                    if (s.Quantity <= 0) _slots[i] = null;
                }
            }
            GameEvents.RaiseInventoryChanged();
            return true;
        }

        public void RemoveSlotAt(int slotIndex, int amount = 1)
        {
            EnsureSlotCapacity();
            if (slotIndex < 0 || slotIndex >= MaxSlots || _slots[slotIndex] == null) return;
            _slots[slotIndex].Quantity -= amount;
            if (_slots[slotIndex].Quantity <= 0)
                _slots[slotIndex] = null;
            GameEvents.RaiseInventoryChanged();
        }

        public void RestoreSavedState(bool hasBackpack, int activeHotbarIndex, IList<ItemInstance> savedSlots, IList<string> unlockedBlueprints = null)
        {
            _slots.Clear();
            _unlockedBlueprints.Clear();
            HasBackpackEquipped = hasBackpack;
            ActiveHotbarIndex = Mathf.Clamp(activeHotbarIndex, 0, HotbarSize - 1);
            EnsureSlotCapacity();
            if (savedSlots != null)
            {
                int count = Mathf.Min(MaxSlots, savedSlots.Count);
                for (int i = 0; i < count; i++)
                {
                    var s = savedSlots[i];
                    _slots[i] = (s != null && !string.IsNullOrEmpty(s.ItemId) && s.Definition != null) ? s.Clone() : null;
                }
            }
            if (unlockedBlueprints != null)
            {
                for (int i = 0; i < unlockedBlueprints.Count; i++)
                {
                    if (!string.IsNullOrEmpty(unlockedBlueprints[i]))
                        _unlockedBlueprints.Add(unlockedBlueprints[i]);
                }
            }
            GameEvents.RaiseInventoryChanged();
        }

        public void SwapSlots(int indexA, int indexB)
        {
            EnsureSlotCapacity();
            if (indexA < 0 || indexA >= MaxSlots || indexB < 0 || indexB >= MaxSlots || indexA == indexB)
                return;
            (_slots[indexA], _slots[indexB]) = (_slots[indexB], _slots[indexA]);
            GameEvents.RaiseInventoryChanged();
        }

        /// <summary>
        /// Advances perishable food spoilage over in-game hours (Core Loop Phase 5).
        /// </summary>
        public void TickFoodSpoilage(float elapsedGameHours)
        {
            if (elapsedGameHours <= 0f) return;
            EnsureSlotCapacity();
            bool anySpoiled = false;

            for (int i = 0; i < MaxSlots; i++)
            {
                var item = _slots[i];
                if (item?.Definition == null || !item.Definition.IsPerishable) continue;

                item.FreshnessHoursRemaining -= elapsedGameHours;
                if (item.FreshnessHoursRemaining <= 0f)
                {
                    int qty = item.Quantity;
                    _slots[i] = ItemInstance.Create(item.Definition.SpoiledItemId, qty);
                    anySpoiled = true;
                }
            }

            if (anySpoiled)
            {
                GameEvents.RaiseToast("Свіжа їжа в рюкзаку зіпсувалася!", MoodleSeverity.Yellow);
                GameEvents.RaiseInventoryChanged();
            }
        }

        /// <summary>
        /// Calculates wealth metric for the Adaptive AI Director (Lab 2 & Lab 3).
        /// </summary>
        public float CalculateResourceWealthScore()
        {
            EnsureSlotCapacity();
            float score = 0f;
            for (int i = 0; i < MaxSlots; i++)
            {
                var s = _slots[i];
                if (s?.Definition == null) continue;
                score += s.Definition.Category switch
                {
                    ItemCategory.RangedWeapon => 18f,
                    ItemCategory.Ammo => s.Quantity * 0.6f,
                    ItemCategory.Medical => s.Quantity * 4.5f,
                    ItemCategory.Food => s.ItemId == "spoiled_food" ? 0f : s.Quantity * 3.5f,
                    ItemCategory.Water => s.ItemId == "clean_water" ? s.Quantity * 4.0f : s.Quantity * 1.5f,
                    ItemCategory.MeleeWeapon => 6f,
                    _ => s.Quantity * 1.0f
                };
            }
            return score;
        }
    }
}
