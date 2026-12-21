using LastBlock.Acoustics;
using LastBlock.Core;
using LastBlock.Inventory;
using UnityEngine;

namespace LastBlock.World
{
    public enum ForageResourceKind
    {
        BerryBush = 0,
        Deadwood = 1,
        SharpStones = 2,
        WildMushrooms = 3,
        MedicinalHerbs = 4,
        ScrapMetal = 5
    }

    /// <summary>
    /// Renewable or rain-spawned natural foraging node (berry bushes, deadwood branches, river/forest stones,
    /// wild mushrooms, and medicinal herbs). Supports manual LD prefab placement and dynamic post-rain sprouting.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class ForageableNode : MonoBehaviour
    {
        public ForageResourceKind Kind = ForageResourceKind.BerryBush;
        public bool IsHarvested;
        public float RegrowHoursRemaining;
        public bool DestroyWhenHarvested; // True for ephemeral post-rain mushrooms/herbs

        private SpriteRenderer _sr;
        private CircleCollider2D _triggerCol;

        public void InitializeNode(ForageResourceKind kind, bool destroyOnHarvest = false)
        {
            Kind = kind;
            DestroyWhenHarvested = destroyOnHarvest;
            IsHarvested = false;
            RegrowHoursRemaining = 0f;
            EnsureComponents();
            RefreshVisual();
        }

        private void Awake()
        {
            EnsureComponents();
            RefreshVisual();
        }

        private void EnsureComponents()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_sr != null) _sr.sortingLayerName = GameConstants.SortEntities;

            var ys = GetComponent<YSortRenderer>();
            if (ys == null) ys = gameObject.AddComponent<YSortRenderer>();
            ys.IsStaticProp = true;

            _triggerCol = GetComponent<CircleCollider2D>();
            if (_triggerCol == null)
            {
                var existingBox = GetComponent<BoxCollider2D>();
                if (existingBox == null)
                {
                    _triggerCol = gameObject.AddComponent<CircleCollider2D>();
                    _triggerCol.isTrigger = true;
                    _triggerCol.radius = 0.48f;
                }
            }
        }

        public bool CanHarvest => !IsHarvested;

        public string GetPromptUk()
        {
            if (IsHarvested)
            {
                return Kind switch
                {
                    ForageResourceKind.BerryBush => $"Кущ ягід обібрано (відросте через ~{Mathf.CeilToInt(RegrowHoursRemaining)} год)",
                    _ => string.Empty
                };
            }

            return Kind switch
            {
                ForageResourceKind.BerryBush => "[E] Зібрати лісові ягоди",
                ForageResourceKind.Deadwood => "[E] Зібрати сухе гілля / хмиз",
                ForageResourceKind.SharpStones => "[E] Підібрати гостре каміння",
                ForageResourceKind.WildMushrooms => "[E] Зрізати лісові гриби",
                ForageResourceKind.MedicinalHerbs => "[E] Зібрати лікарські трави",
                ForageResourceKind.ScrapMetal => "[E] Зібрати металобрухт зі звалища",
                _ => "[E] Зібрати ресурс"
            };
        }

        public bool TryHarvest(InventorySystem inv)
        {
            if (IsHarvested || inv == null) return false;

            string itemId;
            int amount;
            float baseRegrowHours;
            string toastUk;

            switch (Kind)
            {
                case ForageResourceKind.BerryBush:
                    itemId = "wild_berries";
                    amount = Random.Range(1, 3);
                    baseRegrowHours = 28f;
                    toastUk = $"Зібрано лісові ягоди (x{amount}).";
                    break;
                case ForageResourceKind.Deadwood:
                    itemId = "wood_branch";
                    amount = Random.Range(1, 3);
                    baseRegrowHours = 22f;
                    toastUk = $"Зібрано міцні гілки / хмиз (x{amount}).";
                    break;
                case ForageResourceKind.SharpStones:
                    itemId = "sharp_stone";
                    amount = Random.Range(1, 3);
                    baseRegrowHours = 30f;
                    toastUk = $"Підібрано гостре каміння (x{amount}).";
                    break;
                case ForageResourceKind.WildMushrooms:
                    itemId = "forest_mushroom";
                    amount = Random.Range(1, 3);
                    baseRegrowHours = 32f;
                    toastUk = $"Зібрано лісові гриби (x{amount}). Підсмажте на вогнищі!";
                    break;
                case ForageResourceKind.ScrapMetal:
                    itemId = "scrap_metal";
                    amount = Random.Range(1, 3);
                    baseRegrowHours = 36f;
                    toastUk = $"Зібрано металобрухт (x{amount}).";
                    break;
                default:
                    itemId = "medicinal_herbs";
                    amount = Random.Range(1, 3);
                    baseRegrowHours = 34f;
                    toastUk = $"Зібрано лікарські трави (x{amount}).";
                    break;
            }

            var item = ItemInstance.Create(itemId, amount);
            if (!inv.TryAddItem(item))
            {
                GroundLootDrop.Spawn((Vector2)transform.position + Random.insideUnitCircle * 0.25f, item);
            }

            AudioManager.Instance?.PlayAtPosition("step_grass", transform.position, 0.55f, 10f);
            AcousticSystem.Instance?.EmitSound(transform.position, 2.4f, "Збиральництво", true);
            GameEvents.RaiseToast(toastUk, MoodleSeverity.Green);

            if (DestroyWhenHarvested)
            {
                Destroy(gameObject);
                return true;
            }

            IsHarvested = true;
            RegrowHoursRemaining = baseRegrowHours;
            RefreshVisual();
            return true;
        }

        public void TickRegrowth(float elapsedGameHours, WeatherType weather)
        {
            if (!IsHarvested || DestroyWhenHarvested) return;

            bool rainHelps = Kind != ForageResourceKind.ScrapMetal && Kind != ForageResourceKind.SharpStones;
            float rainBoost = rainHelps && (weather == WeatherType.LightRain || weather == WeatherType.ColdStorm) ? 2.0f : 1.0f;
            RegrowHoursRemaining -= elapsedGameHours * rainBoost;
            if (RegrowHoursRemaining <= 0f)
            {
                RegrowHoursRemaining = 0f;
                IsHarvested = false;
                RefreshVisual();
            }
        }

        public void RefreshVisual()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) return;

            string spriteKey = Kind switch
            {
                ForageResourceKind.BerryBush => IsHarvested ? "World/prop_berry_bush_empty" : "World/prop_berry_bush_full",
                ForageResourceKind.Deadwood => "World/prop_deadwood",
                ForageResourceKind.SharpStones => "World/prop_sharp_stones",
                ForageResourceKind.WildMushrooms => "World/prop_mushrooms",
                ForageResourceKind.MedicinalHerbs => "World/prop_herbs",
                ForageResourceKind.ScrapMetal => "World/prop_scrap_pile",
                _ => "World/prop_berry_bush_full"
            };

            _sr.sprite = SpriteRegistry.GetSprite(spriteKey);
            if (Kind == ForageResourceKind.BerryBush)
            {
                _sr.enabled = true;
                _sr.color = Color.white;
            }
            else
            {
                _sr.enabled = !IsHarvested;
            }
        }
    }
}
