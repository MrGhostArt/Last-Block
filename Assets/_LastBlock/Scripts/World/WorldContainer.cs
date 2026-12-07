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
        public string ContainerTitleUk = "Шафа";
        public bool IsRefrigerated;
        public int BuildingId = -1;
        public bool HasBeenSearched;
        public List<ItemInstance> Items = new List<ItemInstance>();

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
