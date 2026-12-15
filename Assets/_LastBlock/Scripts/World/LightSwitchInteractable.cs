using LastBlock.Acoustics;
using LastBlock.Core;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastBlock.World
{
    /// <summary>
    /// Wall/door-side electrical light switch that toggles interior ceiling lights for its building.
    /// Requires municipal grid power (before Day 4) or an active linked PortableGenerator.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer), typeof(CircleCollider2D))]
    public class LightSwitchInteractable : MonoBehaviour
    {
        public int BuildingId = -1;
        public string BuildingNameUk = "Приміщення";

        private SpriteRenderer _sr;
        private Light2D _ledLight;
        private bool _lastPowered = true;
        private bool _lastSwitchedOn;

        public void Initialize(int buildingId, string buildingNameUk, bool startSwitchedOn)
        {
            BuildingId = buildingId;
            BuildingNameUk = string.IsNullOrWhiteSpace(buildingNameUk) ? $"Споруда #{buildingId}" : buildingNameUk;

            gameObject.layer = GameConstants.LayerInteractables;
            _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) _sr = gameObject.AddComponent<SpriteRenderer>();
            _sr.sortingLayerName = GameConstants.SortEntities;
            _sr.sortingOrder = 18;

            var col = GetComponent<CircleCollider2D>();
            if (col == null) col = gameObject.AddComponent<CircleCollider2D>();
            col.isTrigger = true;
            col.radius = 0.48f;

            var existingLed = transform.Find("SwitchLedLight");
            GameObject ledGo = existingLed != null ? existingLed.gameObject : new GameObject("SwitchLedLight");
            ledGo.transform.SetParent(transform, false);
            ledGo.transform.localPosition = Vector3.zero;
            _ledLight = ledGo.GetComponent<Light2D>();
            if (_ledLight == null) _ledLight = ledGo.AddComponent<Light2D>();
            _ledLight.lightType = Light2D.LightType.Point;
            _ledLight.pointLightInnerRadius = 0.08f;
            _ledLight.pointLightOuterRadius = 0.72f;
            _ledLight.shadowsEnabled = false;

            bool powered = IsBuildingPowered();
            RefreshVisual(powered, startSwitchedOn);
        }

        public BuildingInstance ResolveBuilding()
        {
            var city = GameManager.Instance != null ? GameManager.Instance.City : null;
            if (city == null) return null;
            for (int i = 0; i < city.Buildings.Count; i++)
            {
                if (city.Buildings[i].Id == BuildingId)
                    return city.Buildings[i];
            }
            return null;
        }

        public bool IsBuildingPowered()
        {
            var gm = GameManager.Instance;
            if (gm == null) return true;
            if (gm.IsPowerGridOnline) return true;
            var b = ResolveBuilding();
            return b != null && b.LocalGenerator != null && b.LocalGenerator.IsActive;
        }

        public string GetPromptUk()
        {
            var b = ResolveBuilding();
            bool powered = IsBuildingPowered();
            bool isOn = b != null && b.LightsSwitchedOn;

            if (!powered)
                return $"[E] Вимикач світла ({BuildingNameUk}) — немає електрики";
            return isOn
                ? $"[E] Вимкнути світло ({BuildingNameUk})"
                : $"[E] Увімкнути світло ({BuildingNameUk})";
        }

        public void Interact()
        {
            var b = ResolveBuilding();
            if (b == null) return;

            b.LightsSwitchedOn = !b.LightsSwitchedOn;

            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayAtPosition("light_switch", transform.position, 0.72f, 12f, 0.06f);
            if (AcousticSystem.Instance != null)
                AcousticSystem.Instance.EmitSound(transform.position, 2.4f, "Клацання вимикача", true);

            bool powered = IsBuildingPowered();
            RefreshVisual(powered, b.LightsSwitchedOn);

            var gm = GameManager.Instance;
            if (gm != null && gm.Lighting != null)
                gm.Lighting.UpdateLighting(gm.HourOfDay, gm.CurrentWeather, gm.IsPowerGridOnline);

            if (!powered)
            {
                GameEvents.RaiseToast($"Вимикач клацнув, але у «{BuildingNameUk}» немає напруги. Потрібен генератор!", MoodleSeverity.Yellow);
            }
            else
            {
                GameEvents.RaiseToast(
                    b.LightsSwitchedOn
                        ? $"Освітлення увімкнено: {BuildingNameUk}"
                        : $"Освітлення вимкнено: {BuildingNameUk}",
                    MoodleSeverity.None);
            }
        }

        public void RefreshVisual(bool hasPower, bool isSwitchedOn)
        {
            _lastPowered = hasPower;
            _lastSwitchedOn = isSwitchedOn;

            if (_sr != null)
            {
                _sr.sprite = SpriteRegistry.GetSprite(isSwitchedOn && hasPower
                    ? "World/prop_light_switch_on"
                    : "World/prop_light_switch_off");
            }

            if (_ledLight != null)
            {
                _ledLight.enabled = hasPower;
                if (hasPower)
                {
                    _ledLight.color = isSwitchedOn
                        ? new Color(0.55f, 1.0f, 0.58f, 1f)
                        : new Color(1.0f, 0.34f, 0.24f, 1f);
                    _ledLight.intensity = isSwitchedOn ? 0.42f : 0.28f;
                }
            }
        }

        public bool LastPowered => _lastPowered;
        public bool LastSwitchedOn => _lastSwitchedOn;
    }
}
