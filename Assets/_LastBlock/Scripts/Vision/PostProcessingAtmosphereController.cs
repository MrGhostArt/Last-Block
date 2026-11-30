using LastBlock.Core;
using LastBlock.Player;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace LastBlock.Vision
{
    /// <summary>
    /// Drives cinematic URP 2D Post-Processing (Bloom, Vignette, Color Grading, Blood-Loss Desaturation,
    /// Film Grain, and Trauma Chromatic Aberration) on a self-contained Global Volume.
    /// </summary>
    public class PostProcessingAtmosphereController : MonoBehaviour
    {
        private Volume _volume;
        private Bloom _bloom;
        private Vignette _vignette;
        private ColorAdjustments _colorAdjustments;
        private FilmGrain _filmGrain;
        private ChromaticAberration _chromatic;
        private Tonemapping _tonemapping;

        private float _traumaPulse;

        private void Awake()
        {
            InitializeVolume();
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerWounded += HandlePlayerWounded;
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerWounded -= HandlePlayerWounded;
        }

        private void HandlePlayerWounded(BodyZone zone, WoundType type)
        {
            _traumaPulse = Mathf.Max(_traumaPulse, 0.55f);
        }

        public void TriggerShockPulse(float strength = 0.55f)
        {
            _traumaPulse = Mathf.Clamp01(Mathf.Max(_traumaPulse, strength));
        }

        public void InitializeVolume()
        {
            _volume = gameObject.GetComponent<Volume>();
            if (_volume == null)
                _volume = gameObject.AddComponent<Volume>();

            _volume.isGlobal = true;
            _volume.priority = 10f;
            _volume.weight = 1f;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "LastBlock_RuntimeAtmosphereProfile";

            // 1. Cinematic Neutral Tonemapping
            _tonemapping = profile.Add<Tonemapping>(true);
            _tonemapping.mode.Override(TonemappingMode.Neutral);

            // 2. Subtle Bloom for muzzle flashes, tracers, campfires, streetlamps & lightning
            _bloom = profile.Add<Bloom>(true);
            _bloom.threshold.Override(0.76f);
            _bloom.intensity.Override(0.95f);
            _bloom.scatter.Override(0.66f);
            _bloom.tint.Override(new Color(1.0f, 0.94f, 0.84f, 1f));

            // 3. Atmospheric Vignette (reacts to night, crouch stealth, and blood loss)
            _vignette = profile.Add<Vignette>(true);
            _vignette.color.Override(new Color(0.03f, 0.035f, 0.04f, 1f));
            _vignette.intensity.Override(0.28f);
            _vignette.smoothness.Override(0.42f);

            // 4. Desaturated Post-Industrial Color Grading & Blood-Loss Grey-Out
            _colorAdjustments = profile.Add<ColorAdjustments>(true);
            _colorAdjustments.postExposure.Override(0.08f);
            _colorAdjustments.contrast.Override(15f);
            _colorAdjustments.saturation.Override(-12f);
            _colorAdjustments.colorFilter.Override(new Color(0.97f, 0.99f, 0.96f, 1f));

            // 5. Subtle 35mm Survival Film Grain
            _filmGrain = profile.Add<FilmGrain>(true);
            _filmGrain.type.Override(FilmGrainLookup.Medium1);
            _filmGrain.intensity.Override(0.16f);
            _filmGrain.response.Override(0.75f);

            // 6. Combat / Pain Shock Chromatic Aberration
            _chromatic = profile.Add<ChromaticAberration>(true);
            _chromatic.intensity.Override(0.02f);

            _volume.sharedProfile = profile;
        }

        private void Update()
        {
            if (_volume == null) return;

            float dt = Time.unscaledDeltaTime;
            if (_traumaPulse > 0f)
                _traumaPulse = Mathf.MoveTowards(_traumaPulse, 0f, dt * 1.6f);

            var gm = GameManager.Instance;
            PlayerController player = gm != null ? gm.Player : null;
            AnatomicalHealthSystem health = player != null ? player.Health : null;

            float bloodRatio = health != null ? Mathf.Clamp01((health.BloodMl - 2200f) / 2600f) : 1f;
            float painNorm = health != null ? Mathf.Clamp01(health.EffectivePain / 100f) : 0f;
            bool crouching = player != null && player.CurrentStance == MoveStance.Crouch;
            bool night = gm != null && gm.IsNightTime;

            if (_colorAdjustments != null)
            {
                // Severe blood loss drains world color down to -68 saturation (DayZ / Zomboid style)
                float targetSat = Mathf.Lerp(-68f, -10f, bloodRatio);
                _colorAdjustments.saturation.value = Mathf.Lerp(_colorAdjustments.saturation.value, targetSat, dt * 4f);
                float targetContrast = night ? 18f : 14f;
                _colorAdjustments.contrast.value = Mathf.Lerp(_colorAdjustments.contrast.value, targetContrast, dt * 3f);
            }

            if (_vignette != null)
            {
                float baseVig = night ? 0.34f : 0.26f;
                if (crouching) baseVig += 0.06f;
                float traumaVig = (1f - bloodRatio) * 0.22f + painNorm * 0.10f + _traumaPulse * 0.14f;
                _vignette.intensity.value = Mathf.Clamp(baseVig + traumaVig, 0.22f, 0.56f);

                Color normalVigCol = new Color(0.02f, 0.025f, 0.03f, 1f);
                Color bloodVigCol = new Color(0.24f, 0.03f, 0.03f, 1f);
                float redBlend = Mathf.Clamp01((1f - bloodRatio) * 0.75f + _traumaPulse * 0.65f);
                _vignette.color.value = Color.Lerp(normalVigCol, bloodVigCol, redBlend);
            }

            if (_chromatic != null)
            {
                float targetChroma = 0.015f + painNorm * 0.12f + _traumaPulse * 0.38f;
                _chromatic.intensity.value = Mathf.Clamp01(targetChroma);
            }
        }
    }
}
