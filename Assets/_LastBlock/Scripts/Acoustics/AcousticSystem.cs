using System.Collections.Generic;
using LastBlock.Core;
using UnityEngine;

namespace LastBlock.Acoustics
{
    /// <summary>
    /// Simulates acoustic echo propagation in tile radii and renders subtle diegetic sound rings (Lab 1-3 GDD).
    /// </summary>
    public class AcousticSystem : MonoBehaviour
    {
        public static AcousticSystem Instance { get; private set; }

        private class ActiveRing
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public float Elapsed;
            public float Duration;
            public float TargetWorldDiameter;
            public Color BaseColor;
        }

        private readonly List<ActiveRing> _rings = new List<ActiveRing>();
        public float LastPlayerSoundRadius { get; private set; }
        private float _radiusDecayTimer;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        /// <summary>
        /// Deterministic footstep acoustic radius calculation.
        /// Per Lab 2 GDD: stepping on broken glass carries +30 tiles farther than grass!
        /// </summary>
        public static float CalculateFootstepRadius(MoveStance stance, SurfaceType surface, float weightMultiplier = 1.0f)
        {
            float baseStanceRadius = stance switch
            {
                MoveStance.Crouch => 1.6f,
                MoveStance.Walk => 4.2f,
                MoveStance.Sprint => 10.5f,
                _ => 4.2f
            };

            if (surface == SurfaceType.BrokenGlass)
            {
                float grassRef = baseStanceRadius * 0.70f;
                float glassSpike = stance == MoveStance.Crouch ? 12.0f : 30.0f;
                return (grassRef + glassSpike) * weightMultiplier;
            }

            float surfaceMult = surface switch
            {
                SurfaceType.Grass => 0.70f,
                SurfaceType.Dirt => 0.85f,
                SurfaceType.WoodFloor => 1.05f,
                SurfaceType.Concrete => 1.15f,
                SurfaceType.Asphalt => 1.15f,
                SurfaceType.CeramicTile => 1.20f,
                SurfaceType.Puddle => 1.55f,
                SurfaceType.MetalGrate => 1.65f,
                SurfaceType.CreakyWood => 2.15f,
                _ => 1.0f
            };

            return baseStanceRadius * surfaceMult * weightMultiplier;
        }

        public static string GetSurfaceStepSfx(SurfaceType surface)
        {
            return surface switch
            {
                SurfaceType.Grass => "step_grass",
                SurfaceType.Dirt => "step_grass",
                SurfaceType.CreakyWood => "step_wood_creak",
                SurfaceType.WoodFloor => "step_concrete",
                SurfaceType.BrokenGlass => "step_glass",
                _ => "step_concrete"
            };
        }

        public void EmitSound(Vector2 position, float radiusTiles, string label, bool isPlayerSource = true, float intensity = 1f)
        {
            if (radiusTiles <= 0.2f) return;

            if (isPlayerSource)
            {
                LastPlayerSoundRadius = Mathf.Max(LastPlayerSoundRadius, radiusTiles);
                _radiusDecayTimer = 0.75f;
            }

            var data = new SoundEventData
            {
                Position = position,
                RadiusTiles = radiusTiles,
                Intensity = intensity,
                Label = label,
                IsPlayerSource = isPlayerSource
            };

            GameEvents.RaiseSoundEmitted(data);

            if (GameInput.ShowAcousticRings && radiusTiles >= 2.2f)
            {
                SpawnVisualRing(position, radiusTiles, isPlayerSource);
            }
        }

        private void SpawnVisualRing(Vector2 pos, float radiusTiles, bool isPlayer)
        {
            if (_rings.Count >= 18) return;

            var go = new GameObject("AcousticWaveRing");
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite("Entities/fx_circle_ring", new Vector2(0.5f, 0.5f), 64f);
            sr.sortingLayerName = GameConstants.SortWorldUI;
            sr.sortingOrder = 50;

            Color c = radiusTiles >= 25f
                ? new Color(0.86f, 0.30f, 0.22f, 0.48f)
                : isPlayer
                    ? new Color(0.75f, 0.78f, 0.72f, 0.28f)
                    : new Color(0.82f, 0.58f, 0.22f, 0.34f);

            sr.color = c;

            _rings.Add(new ActiveRing
            {
                Transform = go.transform,
                Renderer = sr,
                Elapsed = 0f,
                Duration = Mathf.Clamp(0.32f + radiusTiles * 0.015f, 0.35f, 1.05f),
                TargetWorldDiameter = radiusTiles * 2f,
                BaseColor = c
            });
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_radiusDecayTimer > 0f)
            {
                _radiusDecayTimer -= dt;
            }
            else
            {
                LastPlayerSoundRadius = Mathf.MoveTowards(LastPlayerSoundRadius, 0f, dt * 18f);
            }

            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                var r = _rings[i];
                r.Elapsed += dt;
                float t = Mathf.Clamp01(r.Elapsed / r.Duration);
                if (t >= 1f || r.Transform == null)
                {
                    if (r.Transform != null) Destroy(r.Transform.gameObject);
                    _rings.RemoveAt(i);
                    continue;
                }

                float eased = 1f - Mathf.Pow(1f - t, 2.2f);
                float scale = Mathf.Max(0.2f, r.TargetWorldDiameter * eased);
                r.Transform.localScale = new Vector3(scale, scale, 1f);

                Color c = r.BaseColor;
                c.a = r.BaseColor.a * (1f - t);
                r.Renderer.color = c;
            }
        }
    }
}
