using System.Collections.Generic;
using LastBlock.Acoustics;
using LastBlock.Core;
using LastBlock.Inventory;
using UnityEngine;
using UnityEngine.Rendering.Universal;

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

    public enum StationKind
    {
        WaterSink,
        RainBarrel,
        Campfire,
        PortableGenerator
    }

    /// <summary>
    /// Interactive survival stations: Water Sinks (affected by Day 3 water shutoff), Rain Barrels,
    /// Campfires (water boiling, cooking, sterilizing, warmth), and Fuel Generators (powering local lights/fridges).
    /// </summary>
    public class WorldStation : MonoBehaviour
    {
        public StationKind Kind;
        public string TitleUk;
        public bool IsActive;
        public float StoredResourceUnits = 3f; // Water charges or Generator Fuel hours
        public int LinkedBuildingId = -1;

        private SpriteRenderer _sr;
        private Light2D _stationLight;
        private SpriteRenderer _haloSr;
        private float _humTimer;

        public void Initialize(StationKind kind, string titleUk, bool startActive = false, int buildingId = -1)
        {
            Kind = kind;
            TitleUk = titleUk;
            IsActive = startActive;
            LinkedBuildingId = buildingId;
            _sr = GetComponent<SpriteRenderer>();

            if (kind == StationKind.Campfire)
            {
                StoredResourceUnits = startActive ? 6f : 0f;
                var lightGo = new GameObject("CampfireLight2D");
                lightGo.transform.SetParent(transform, false);
                _stationLight = lightGo.AddComponent<Light2D>();
                _stationLight.lightType = Light2D.LightType.Point;
                _stationLight.color = new Color(1.0f, 0.62f, 0.24f, 1f);
                _stationLight.pointLightOuterRadius = 6.8f;
                _stationLight.pointLightInnerRadius = 1.2f;
                _stationLight.intensity = startActive ? 1.25f : 0f;
                _stationLight.shadowsEnabled = true;
                _stationLight.shadowIntensity = 0.72f;

                _haloSr = ContactShadowUtility.AttachLightHalo(
                    transform, Vector2.zero, 4.6f, new Color(1.0f, 0.58f, 0.20f, 0.28f));
                if (_haloSr != null) _haloSr.enabled = startActive;
            }
            else if (kind == StationKind.RainBarrel)
            {
                StoredResourceUnits = 2f;
            }
            else if (kind == StationKind.PortableGenerator)
            {
                StoredResourceUnits = 0f;
            }

            RefreshVisual();
        }

        public string GetPromptUk(bool cityWaterOnline)
        {
            return Kind switch
            {
                StationKind.WaterSink => cityWaterOnline
                    ? "[E] Водопровідний кран (Напитися / Набрати чистої води)"
                    : (StoredResourceUnits > 0.5f ? "[E] Кран вимкнено (Злити залишки технічної води)" : "[E] Водопровід порожній"),
                StationKind.RainBarrel => $"[E] Дощова бочка ({Mathf.FloorToInt(StoredResourceUnits)} порц. технічної води)",
                StationKind.Campfire => IsActive
                    ? $"[E] Вогнище горить ({StoredResourceUnits:F1} год) — Підкинути дошку / Відкрити Крафт [Tab]"
                    : "[E] Згасле вогнище — Розпалити (1x Дошка)",
                StationKind.PortableGenerator => IsActive
                    ? $"[E] Генератор працює (Пальне: {StoredResourceUnits:F1} год) — Вимкнути"
                    : (StoredResourceUnits > 0.2f ? "[E] Запустити генератор" : "[E] Генератор порожній (Заправити каністру бензину)"),
                _ => $"[E] {TitleUk}"
            };
        }

        public void Interact(InventorySystem inv, Player.AnatomicalHealthSystem health, bool cityWaterOnline)
        {
            switch (Kind)
            {
                case StationKind.WaterSink:
                    if (cityWaterOnline)
                    {
                        health.ConsumeNutrition(0f, 35f, 0f, 0f, false);
                        inv.TryAddItem(ItemInstance.Create("clean_water", 1));
                        if (AudioManager.Instance != null) AudioManager.Instance.Play2D("drink_water", 0.65f);
                        GameEvents.RaiseToast("Ви напилися та набрали пляшку чистої води з крана.", MoodleSeverity.Green);
                    }
                    else if (StoredResourceUnits >= 1f)
                    {
                        StoredResourceUnits -= 1f;
                        inv.TryAddItem(ItemInstance.Create("dirty_water", 1));
                        if (AudioManager.Instance != null) AudioManager.Instance.Play2D("drink_water", 0.5f);
                        GameEvents.RaiseToast("Магістраль вимкнено! Злито рештки каламутної води (прокип'ятіть!).", MoodleSeverity.Yellow);
                    }
                    else
                    {
                        GameEvents.RaiseToast("Водопостачання припинено. Труби сухі.", MoodleSeverity.Red);
                    }
                    break;

                case StationKind.RainBarrel:
                    if (StoredResourceUnits >= 1f)
                    {
                        if (inv.TryAddItem(ItemInstance.Create("dirty_water", 1)))
                        {
                            StoredResourceUnits -= 1f;
                            if (AudioManager.Instance != null) AudioManager.Instance.Play2D("drink_water", 0.6f);
                            GameEvents.RaiseToast("Набрано дощову воду. Прокип'ятіть на вогні у меню Крафту [Tab]!", MoodleSeverity.Yellow);
                        }
                    }
                    else
                    {
                        GameEvents.RaiseToast("Бочка порожня. Дочекайтеся дощу.", MoodleSeverity.Yellow);
                    }
                    break;

                case StationKind.Campfire:
                    if (inv.ConsumeItem("wood_plank", 1))
                    {
                        StoredResourceUnits = Mathf.Min(16f, StoredResourceUnits + 5f);
                        IsActive = true;
                        RefreshVisual();
                        GameEvents.RaiseToast("Вогнище розпалено! Зігрівайтеся та кип'ятіть воду у вкладці Крафту [Tab].", MoodleSeverity.Green);
                    }
                    else if (!IsActive)
                    {
                        GameEvents.RaiseToast("Потрібна Дерев'яна дошка (x1), щоб розпалити багаття.", MoodleSeverity.Yellow);
                    }
                    else
                    {
                        GameEvents.RaiseToast("Ви біля вогню. Натисніть [Tab], щоб кип'ятити воду або стерилізувати бинти.", MoodleSeverity.Green);
                    }
                    break;

                case StationKind.PortableGenerator:
                    if (IsActive)
                    {
                        IsActive = false;
                        GameEvents.RaiseToast("Генератор вимкнено (шум припинився).", MoodleSeverity.Yellow);
                    }
                    else if (StoredResourceUnits > 0.2f)
                    {
                        IsActive = true;
                        GameEvents.RaiseToast("Генератор запущено! Увага: гул двигуна приваблює заражених!", MoodleSeverity.Yellow);
                    }
                    else if (inv.ConsumeItem("fuel_can", 1))
                    {
                        StoredResourceUnits = 18f;
                        IsActive = true;
                        GameEvents.RaiseToast("Генератор заправлено й запущено! Живлення будівлі відновлено.", MoodleSeverity.Green);
                    }
                    else
                    {
                        GameEvents.RaiseToast("Немає пального! Знайдіть Каністру бензину на складі або біля авто.", MoodleSeverity.Red);
                    }
                    RefreshVisual();
                    break;
            }
        }

        public void TickStation(float elapsedGameHours, WeatherType weather)
        {
            if (Kind == StationKind.RainBarrel && (weather == WeatherType.LightRain || weather == WeatherType.ColdStorm))
            {
                float fill = weather == WeatherType.ColdStorm ? 0.85f : 0.45f;
                StoredResourceUnits = Mathf.Min(6f, StoredResourceUnits + elapsedGameHours * fill);
            }
            else if ((Kind == StationKind.Campfire || Kind == StationKind.PortableGenerator) && IsActive)
            {
                StoredResourceUnits = Mathf.Max(0f, StoredResourceUnits - elapsedGameHours);
                if (StoredResourceUnits <= 0f)
                {
                    IsActive = false;
                    RefreshVisual();
                }
            }
        }

        private void Update()
        {
            if (Kind == StationKind.Campfire && _stationLight != null)
            {
                if (IsActive)
                {
                    float noise = Mathf.PerlinNoise(Time.unscaledTime * 7.5f, transform.position.x);
                    float flicker = 1.08f + noise * 0.34f;
                    _stationLight.intensity = flicker;
                    _stationLight.enabled = true;
                    if (_haloSr != null)
                    {
                        _haloSr.enabled = true;
                        float s = 4.3f + noise * 0.65f;
                        _haloSr.transform.localScale = new Vector3(s, s, 1f);
                        _haloSr.color = new Color(1.0f, 0.58f, 0.20f, 0.22f + noise * 0.10f);
                    }
                }
                else
                {
                    _stationLight.enabled = false;
                    if (_haloSr != null) _haloSr.enabled = false;
                }
            }
            else if (Kind == StationKind.PortableGenerator && IsActive)
            {
                _humTimer -= Time.deltaTime;
                if (_humTimer <= 0f)
                {
                    _humTimer = 2.0f;
                    if (AcousticSystem.Instance != null)
                        AcousticSystem.Instance.EmitSound(transform.position, 16f, "Гул генератора", false, 0.8f);
                }
            }
        }

        private void RefreshVisual()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) return;
            if (Kind == StationKind.Campfire)
            {
                _sr.sprite = SpriteRegistry.GetSprite(IsActive ? "World/prop_campfire_on" : "World/prop_campfire_off");
            }
        }
    }

    /// <summary>
    /// Defensive wooden spike trap placed in chokepoints (7 Days to Die fortification mechanic).
    /// </summary>
    public class SpikeTrapWorldObject : MonoBehaviour
    {
        public float Durability = 120f;
        private WorldCell _cell;

        public void BindCell(WorldCell cell)
        {
            _cell = cell;
            if (_cell != null) _cell.Trap = this;
        }

        public float TriggerOnInfected()
        {
            Durability -= 32f;
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayAtPosition("melee_hit", transform.position, 0.65f, 20f);
            if (AcousticSystem.Instance != null)
                AcousticSystem.Instance.EmitSound(transform.position, 7f, "Спрацювання пастки", false);

            if (Durability <= 0f)
            {
                if (_cell != null && _cell.Trap == this) _cell.Trap = null;
                Destroy(gameObject);
            }
            return 36f;
        }
    }
}
