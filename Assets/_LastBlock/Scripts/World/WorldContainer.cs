using System.Collections.Generic;
using LastBlock.Inventory;
using UnityEngine;

namespace LastBlock.World
{
    /// <summary>
    /// Lootable world container (shelves, pharmacy cabinets, fridges, car trunks, fallen survivors).
    /// Powered refrigerators slow perishable spoilage by 85%!
    /// </summary>
    public class WorldContainer : MonoBehaviour
    {
        public const int MaxContainerSlots = 24;

        public string ContainerTitleUk = "Шафа";
        public bool IsRefrigerated;
        public bool IsPortableCrate;
        public int BuildingId = -1;
        public bool HasBeenSearched;
        public List<ItemInstance> Items = new List<ItemInstance>();

        public float TotalContentsWeightKg
        {
            get
            {
                float sum = 0f;
                for (int i = 0; i < Items.Count; i++)
                {
                    if (Items[i] != null)
                        sum += Items[i].TotalWeightKg;
                }
                return sum;
            }
        }

        public bool InferIsPortableCrate()
        {
            if (IsPortableCrate) return true;
            if (IsRefrigerated) return false;
            var sr = GetComponent<SpriteRenderer>();
            string spr = (sr != null && sr.sprite != null) ? sr.sprite.name.ToLowerInvariant() : string.Empty;
            string n = gameObject.name.ToLowerInvariant();
            string title = (ContainerTitleUk ?? string.Empty).ToLowerInvariant();
            if (spr.Contains("car_") || n.Contains("car_") || n.Contains("corpse") || spr.Contains("corpse") ||
                spr.Contains("fridge") || spr.Contains("shelf") || spr.Contains("med_cabinet"))
                return false;
            return spr.Contains("prop_crate") || n.Contains("crate") ||
                   title.Contains("ящик") || title.Contains("скриня") ||
                   title.Contains("резерв") || title.Contains("провіант") ||
                   title.Contains("схованка") || title.Contains("сумка");
        }

        /// <summary>
        /// Deposits an item stack from the player's inventory into this container, stacking into matching slots first.
        /// Returns true if the full incoming quantity was deposited.
        /// </summary>
        public bool TryDepositItem(ItemInstance incoming)
        {
            if (incoming == null || incoming.Definition == null || incoming.Quantity <= 0)
                return false;

            int remaining = incoming.Quantity;

            // Stack into existing matching slots first
            if (incoming.Definition.MaxStack > 1)
            {
                for (int i = 0; i < Items.Count && remaining > 0; i++)
                {
                    var s = Items[i];
                    if (s != null && s.ItemId == incoming.ItemId && s.Quantity < incoming.Definition.MaxStack)
                    {
                        int space = incoming.Definition.MaxStack - s.Quantity;
                        int transfer = Mathf.Min(space, remaining);
                        s.Quantity += transfer;
                        remaining -= transfer;
                    }
                }
            }

            if (remaining <= 0)
            {
                incoming.Quantity = 0;
                return true;
            }

            if (Items.Count >= MaxContainerSlots)
            {
                incoming.Quantity = remaining;
                return false;
            }

            var copy = incoming.Clone();
            copy.Quantity = remaining;
            Items.Add(copy);
            incoming.Quantity = 0;
            return true;
        }

        public void TickSpoilage(float elapsedGameHours, bool hasElectricity)
        {
            if (elapsedGameHours <= 0f) return;
            float rate = (IsRefrigerated && hasElectricity) ? 0.15f : 1.0f;

            for (int i = 0; i < Items.Count; i++)
            {
                var item = Items[i];
                if (item?.Definition == null || !item.Definition.IsPerishable) continue;
                item.FreshnessHoursRemaining -= elapsedGameHours * rate;
                if (item.FreshnessHoursRemaining <= 0f)
                {
                    Items[i] = ItemInstance.Create(item.Definition.SpoiledItemId, item.Quantity);
                }
            }
        }
    }
}
