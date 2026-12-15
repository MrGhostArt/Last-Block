using System.Collections.Generic;
using UnityEngine;

namespace LastBlock.Core
{
    /// <summary>
    /// Diegetic soundscape & spatial SFX controller (wind, rain, floor creaks, footsteps, dynamic heartbeat).
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        private readonly Dictionary<string, AudioClip> _clips = new Dictionary<string, AudioClip>();
        private readonly List<AudioSource> _sfxPool = new List<AudioSource>();

        private AudioSource _windSource;
        private AudioSource _rainSource;
        private AudioSource _heartbeatSource;
        private Transform _listenerTarget;

        private float _indoorDampening; // 0 = outdoors, 1 = indoors
        private float _heartbeatIntensity; // 0 = calm, 1 = critical low blood/panic
        private WeatherType _currentWeather = WeatherType.Overcast;

        // Global zombie vocal anti-spam & non-repeating variant state
        private static readonly string[] ZombieGroanVariants = { "zombie_groan", "zombie_groan_2", "zombie_groan_3", "zombie_groan_4" };
        private static readonly string[] ZombieAlertVariants = { "zombie_alert", "zombie_alert_2" };
        private static readonly string[] ZombieAttackVariants = { "zombie_attack", "zombie_attack_2" };
        private float _nextGlobalGroanTime;
        private float _nextGlobalAlertTime;
        private float _nextGlobalAttackTime;
        private int _lastGroanIdx = -1;
        private int _lastAlertIdx = -1;
        private int _lastAttackIdx = -1;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            GameInput.EnsureInitialized();
            AudioListener.volume = GameInput.MasterVolume;
            InitializeSources();
        }

        private void InitializeSources()
        {
            _windSource = CreateLoopSource("Ambient_Wind", "wind_loop", 0.28f);
            _rainSource = CreateLoopSource("Ambient_Rain", "rain_loop", 0.0f);
            _heartbeatSource = CreateLoopSource("Diegetic_Heartbeat", "heartbeat_loop", 0.0f);

            for (int i = 0; i < 16; i++)
            {
                var go = new GameObject($"SFX_Pool_{i}");
                go.transform.SetParent(transform, false);
                var src = go.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 0f; // Handled via custom 2D distance attenuation for crisp top-down mix
                _sfxPool.Add(src);
            }
        }

        private AudioSource CreateLoopSource(string objName, string clipKey, float initialVolume)
        {
            var go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            var src = go.AddComponent<AudioSource>();
            src.loop = true;
            src.spatialBlend = 0f;
            src.volume = initialVolume;
            var clip = GetClip(clipKey);
            if (clip != null)
            {
                src.clip = clip;
                src.Play();
            }
            return src;
        }

        public void SetListenerTarget(Transform target) => _listenerTarget = target;
        public void SetIndoorState(bool isIndoors) => _indoorDampening = isIndoors ? 1f : 0f;
        public void SetWeather(WeatherType weather) => _currentWeather = weather;

        public void SetHeartbeatUrgency(float normalizedUrgency)
        {
            _heartbeatIntensity = Mathf.Clamp01(normalizedUrgency);
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime * 3f;
            float indoorMult = Mathf.Lerp(1f, 0.35f, _indoorDampening);
            float ambVol = GameInput.AmbientVolume;

            float targetWind = _currentWeather switch
            {
                WeatherType.ColdStorm => 0.45f,
                WeatherType.LightRain => 0.25f,
                WeatherType.DenseFog => 0.16f,
                _ => 0.22f
            } * indoorMult * ambVol;

            float targetRain = _currentWeather switch
            {
                WeatherType.ColdStorm => 0.50f,
                WeatherType.LightRain => 0.30f,
                _ => 0.0f
            } * indoorMult * ambVol;

            if (_windSource != null)
                _windSource.volume = Mathf.MoveTowards(_windSource.volume, targetWind, dt);
            if (_rainSource != null)
                _rainSource.volume = Mathf.MoveTowards(_rainSource.volume, targetRain, dt);

            if (_heartbeatSource != null)
            {
                float targetHbVol = (_heartbeatIntensity > 0.12f ? Mathf.Lerp(0.08f, 0.68f, _heartbeatIntensity) : 0f) * GameInput.SfxVolume;
                _heartbeatSource.volume = Mathf.MoveTowards(_heartbeatSource.volume, targetHbVol, dt);
                _heartbeatSource.pitch = Mathf.Lerp(0.92f, 1.48f, _heartbeatIntensity);
            }
        }

        public AudioClip GetClip(string clipName)
        {
            if (string.IsNullOrEmpty(clipName)) return null;
            if (_clips.TryGetValue(clipName, out var cached)) return cached;

            var loaded = Resources.Load<AudioClip>($"Audio/{clipName}");
            if (loaded != null)
            {
                _clips[clipName] = loaded;
                return loaded;
            }
            return null;
        }

        public void PlayUi(string clipName = "ui_click", float volume = 0.45f)
        {
            Play2D(clipName, volume, 1f);
        }

        public void Play2D(string clipName, float volume = 0.65f, float pitch = 1f)
        {
            var clip = GetClip(clipName);
            if (clip == null) return;
            var src = GetAvailableSource();
            src.panStereo = 0f;
            src.pitch = pitch;
            src.volume = Mathf.Clamp01(volume * GameInput.SfxVolume);
            src.PlayOneShot(clip);
        }

        public void PlayAtPosition(string clipName, Vector2 worldPos, float baseVolume = 0.75f, float maxHearingDist = 24f, float pitchJitter = 0.07f)
        {
            var clip = GetClip(clipName);
            if (clip == null) return;

            float distFactor = 1f;
            float stereoPan = 0f;
            if (_listenerTarget != null)
            {
                Vector2 listenerPos = _listenerTarget.position;
                float d = Vector2.Distance(listenerPos, worldPos);
                if (d >= maxHearingDist) return;
                distFactor = 1f - Mathf.Pow(d / maxHearingDist, 1.15f);
                float panRange = Mathf.Max(4.2f, maxHearingDist * 0.42f);
                stereoPan = Mathf.Clamp((worldPos.x - listenerPos.x) / panRange, -0.82f, 0.82f);
            }

            var src = GetAvailableSource();
            src.panStereo = stereoPan;
            src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            src.volume = Mathf.Clamp01(baseVolume * distFactor * GameInput.SfxVolume);
            src.PlayOneShot(clip);
        }

        /// <summary>
        /// Plays a varied, archetype-pitched zombie vocalization with global anti-spam throttling
        /// and smooth distance attenuation so nearby hordes never stack into loud repetitive noise.
        /// </summary>
        public bool PlayZombieVocal(
            string kind,
            Vector2 worldPos,
            ZombieArchetype archetype,
            float baseVolume,
            float maxHearingDist,
            bool bypassGlobalThrottle = false)
        {
            if (_listenerTarget != null && Vector2.Distance(_listenerTarget.position, worldPos) >= maxHearingDist)
                return false;

            float now = Time.time;
            string clipName;
            if (kind == "attack")
            {
                if (!bypassGlobalThrottle && now < _nextGlobalAttackTime) return false;
                _nextGlobalAttackTime = now + 0.45f;
                clipName = PickNonRepeating(ZombieAttackVariants, ref _lastAttackIdx);
            }
            else if (kind == "alert")
            {
                if (!bypassGlobalThrottle && now < _nextGlobalAlertTime) return false;
                _nextGlobalAlertTime = now + 1.85f;
                clipName = PickNonRepeating(ZombieAlertVariants, ref _lastAlertIdx);
            }
            else
            {
                if (!bypassGlobalThrottle && now < _nextGlobalGroanTime) return false;
                _nextGlobalGroanTime = now + Random.Range(4.8f, 6.8f);
                clipName = PickNonRepeating(ZombieGroanVariants, ref _lastGroanIdx);
            }

            var clip = GetClip(clipName);
            if (clip == null) return false;

            float distFactor = 1f;
            float stereoPan = 0f;
            if (_listenerTarget != null)
            {
                Vector2 listenerPos = _listenerTarget.position;
                float d = Vector2.Distance(listenerPos, worldPos);
                if (d >= maxHearingDist) return false;
                distFactor = Mathf.Pow(1f - Mathf.Clamp01(d / maxHearingDist), 1.55f);
                float panRange = Mathf.Max(4.2f, maxHearingDist * 0.45f);
                stereoPan = Mathf.Clamp((worldPos.x - listenerPos.x) / panRange, -0.82f, 0.82f);
            }

            float archPitch = archetype switch
            {
                ZombieArchetype.Sprinter => Random.Range(1.06f, 1.22f),
                ZombieArchetype.ArmoredHazmat => Random.Range(0.74f, 0.88f),
                _ => Random.Range(0.90f, 1.08f)
            };

            var src = GetAvailableSource();
            src.panStereo = stereoPan;
            src.pitch = archPitch;
            src.volume = Mathf.Clamp01(baseVolume * distFactor * GameInput.SfxVolume);
            src.PlayOneShot(clip);
            return true;
        }

        private static string PickNonRepeating(string[] pool, ref int lastIdx)
        {
            if (pool == null || pool.Length == 0) return string.Empty;
            if (pool.Length == 1) return pool[0];
            int idx = Random.Range(0, pool.Length);
            if (idx == lastIdx)
                idx = (idx + 1 + Random.Range(0, pool.Length - 1)) % pool.Length;
            lastIdx = idx;
            return pool[idx];
        }

        private AudioSource GetAvailableSource()
        {
            for (int i = 0; i < _sfxPool.Count; i++)
            {
                if (!_sfxPool[i].isPlaying)
                    return _sfxPool[i];
            }
            return _sfxPool[0];
        }
    }
}
