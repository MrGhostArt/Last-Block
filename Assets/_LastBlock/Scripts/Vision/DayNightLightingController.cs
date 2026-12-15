using System.Collections.Generic;
using LastBlock.Core;
using LastBlock.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastBlock.Vision
{
    /// <summary>
    /// Controls URP Global Light2D across Day/Night & Weather cycles, plus building interior electricity!
    /// </summary>
    public class DayNightLightingController : MonoBehaviour
    {
        private Light2D _globalLight;
        private IReadOnlyList<BuildingInstance> _buildings;

        public float CurrentAmbientBrightness { get; private set; } = 0.8f;

        public void Initialize(Light2D globalLight, IReadOnlyList<BuildingInstance> buildings)
        {
            _globalLight = globalLight;
            _buildings = buildings;
            if (_globalLight != null)
            {
                _globalLight.lightType = Light2D.LightType.Global;
            }
        }

        public void UpdateLighting(float hourOfDay, WeatherType weather, bool cityPowerOnline)
        {
            // Day/Night curve: dark night (21..5), dawn (5..8), overcast day (8..17.5), rust dusk (17.5..21)
            Color nightCol = new Color(0.22f, 0.27f, 0.35f, 1f);
            Color dawnCol = new Color(0.68f, 0.52f, 0.42f, 1f);
            Color dayCol = new Color(0.76f, 0.79f, 0.74f, 1f); // Desaturated olive-concrete overcast
            Color duskCol = new Color(0.72f, 0.46f, 0.34f, 1f); // Rust dusk

            Color targetColor;
            float targetIntensity;

            if (hourOfDay >= 5.0f && hourOfDay < 8.0f)
            {
                float t = (hourOfDay - 5.0f) / 3.0f;
                targetColor = Color.Lerp(nightCol, dawnCol, Mathf.Sin(t * Mathf.PI)) * 0.5f + Color.Lerp(nightCol, dayCol, t) * 0.5f;
                targetIntensity = Mathf.Lerp(0.18f, 0.82f, t);
            }
            else if (hourOfDay >= 8.0f && hourOfDay < 17.5f)
            {
                targetColor = dayCol;
                targetIntensity = 0.84f;
            }
            else if (hourOfDay >= 17.5f && hourOfDay < 21.0f)
            {
                float t = (hourOfDay - 17.5f) / 3.5f;
                targetColor = t < 0.5f ? Color.Lerp(dayCol, duskCol, t * 2f) : Color.Lerp(duskCol, nightCol, (t - 0.5f) * 2f);
                targetIntensity = Mathf.Lerp(0.84f, 0.18f, t);
            }
            else
            {
                targetColor = nightCol;
                targetIntensity = 0.18f;
            }

            // Weather modifiers
            if (weather == WeatherType.ColdStorm)
            {
                targetIntensity *= 0.72f;
                targetColor = Color.Lerp(targetColor, new Color(0.35f, 0.40f, 0.46f, 1f), 0.4f);
            }
            else if (weather == WeatherType.DenseFog)
            {
                targetIntensity *= 0.80f;
            }

            CurrentAmbientBrightness = targetIntensity;

            if (_globalLight != null)
            {
                float lightning = GameManager.Instance?.WeatherVfx != null ? GameManager.Instance.WeatherVfx.LightningIntensityBoost : 0f;
                _globalLight.color = lightning > 0.05f ? Color.Lerp(targetColor, Color.white, lightning * 0.6f) : targetColor;
                _globalLight.intensity = targetIntensity + lightning;
            }

            // Street lights: on at night only while the city grid is alive
            var city = GameManager.Instance != null ? GameManager.Instance.City : null;
            if (city != null)
            {
                bool streetOn = cityPowerOnline && (hourOfDay >= 19.5f || hourOfDay < 6.5f);
                var sls = city.StreetLights;
                for (int i = 0; i < sls.Count; i++)
                {
                    if (sls[i] != null)
                    {
                        sls[i].enabled = streetOn;
                        var haloTr = sls[i].transform.Find("VolumetricHalo");
                        if (haloTr != null)
                        {
                            var hSr = haloTr.GetComponent<SpriteRenderer>();
                            if (hSr != null) hSr.enabled = streetOn;
                        }
                    }
                }
            }

            // Building interior lights (controlled by wall switches AND requires city grid or active local generator!)
            if (_buildings != null)
            {
                for (int i = 0; i < _buildings.Count; i++)
                {
                    var b = _buildings[i];
                    bool hasPower = cityPowerOnline || (b.LocalGenerator != null && b.LocalGenerator.IsActive);
                    bool lightsActive = hasPower && b.LightsSwitchedOn;

                    for (int j = 0; j < b.InteriorLights.Count; j++)
                    {
                        var l = b.InteriorLights[j];
                        if (l == null) continue;
                        l.enabled = lightsActive;
                        if (lightsActive)
                        {
                            // Subtle dying-grid fluorescent flicker before collapse
                            float flicker = cityPowerOnline && Random.value < 0.004f ? 0.42f : 0.88f;
                            l.intensity = flicker;
                        }

                        var haloTr = l.transform.Find("VolumetricHalo");
                        if (haloTr != null)
                        {
                            var hSr = haloTr.GetComponent<SpriteRenderer>();
                            if (hSr != null) hSr.enabled = lightsActive;
                        }
                    }

                    for (int s = 0; s < b.LightSwitches.Count; s++)
                    {
                        if (b.LightSwitches[s] != null)
                            b.LightSwitches[s].RefreshVisual(hasPower, b.LightsSwitchedOn);
                    }
                }
            }
        }
    }
}
