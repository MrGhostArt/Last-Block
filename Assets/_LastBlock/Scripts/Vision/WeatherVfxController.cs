using LastBlock.Core;
using UnityEngine;

namespace LastBlock.Vision
{
    /// <summary>
    /// Atmospheric 2D particle weather system: slanted rain streaks, desolate ash spores, and storm lightning!
    /// </summary>
    public class WeatherVfxController : MonoBehaviour
    {
        private ParticleSystem _rainPs;
        private ParticleSystem _ashPs;
        private Material _particleMat;
        private float _lightningTimer = 18f;
        private float _lightningFlashBoost;

        public float LightningIntensityBoost => _lightningFlashBoost;

        private void Awake()
        {
            var shader = Shader.Find("Sprites/Default");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            _particleMat = new Material(shader);

            _rainPs = CreateRainSystem();
            _ashPs = CreateAshSporeSystem();
        }

        private ParticleSystem CreateRainSystem()
        {
            var go = new GameObject("WeatherParticles_Rain");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(3f, 9f, 5f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.useUnscaledTime = true;
            main.startLifetime = 1.15f;
            main.startSpeed = 0f;
            main.startSize3D = true;
            main.startSizeX = 0.035f;
            main.startSizeY = 0.42f;
            main.startSizeZ = 1f;
            main.startColor = new Color(0.62f, 0.70f, 0.76f, 0.36f);
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 0f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(28f, 4f, 1f);

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = -3.8f;
            vel.y = -15.5f;
            vel.z = 0f;

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = _particleMat;
            psr.sortingLayerName = GameConstants.SortRoof;
            psr.sortingOrder = 50;
            return ps;
        }

        private ParticleSystem CreateAshSporeSystem()
        {
            var go = new GameObject("WeatherParticles_AshSpores");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0f, 5f);

            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.useUnscaledTime = true;
            main.startLifetime = 4.5f;
            main.startSpeed = 0.35f;
            main.startSize = 0.06f;
            main.startColor = new Color(0.68f, 0.70f, 0.64f, 0.22f);
            main.maxParticles = 120;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 16f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(24f, 16f, 1f);

            var psr = go.GetComponent<ParticleSystemRenderer>();
            psr.sharedMaterial = _particleMat;
            psr.sortingLayerName = GameConstants.SortRoof;
            psr.sortingOrder = 45;
            return ps;
        }

        private void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 cp = cam.transform.position;
                transform.position = new Vector3(cp.x, cp.y, 0f);
            }

            var gm = GameManager.Instance;
            WeatherType weather = gm != null ? gm.CurrentWeather : WeatherType.Overcast;
            bool indoors = gm?.Player != null && gm.Player.IsIndoors;

            if (_rainPs != null)
            {
                var em = _rainPs.emission;
                float targetRate = weather == WeatherType.ColdStorm ? 235f
                    : weather == WeatherType.LightRain ? 105f
                    : (gm != null && !gm.IsGameRunning ? 75f : 0f);
                if (indoors) targetRate *= 0.25f;
                em.rateOverTime = targetRate;
            }

            if (_ashPs != null)
            {
                var em = _ashPs.emission;
                em.rateOverTime = indoors ? 3f : (weather == WeatherType.DenseFog ? 34f : 14f);
            }

            // Distant storm lightning flash
            if (_lightningFlashBoost > 0f)
                _lightningFlashBoost = Mathf.MoveTowards(_lightningFlashBoost, 0f, Time.deltaTime * 2.8f);

            if (weather == WeatherType.ColdStorm && gm != null && gm.IsGameRunning)
            {
                _lightningTimer -= Time.deltaTime;
                if (_lightningTimer <= 0f)
                {
                    _lightningTimer = Random.Range(16f, 34f);
                    _lightningFlashBoost = 0.75f;
                    AudioManager.Instance?.Play2D("shotgun_shot", indoors ? 0.16f : 0.30f, 0.42f);
                }
            }
        }
    }
}
