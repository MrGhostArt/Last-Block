using System.Collections.Generic;
using LastBlock.Core;
using LastBlock.World;
using UnityEngine;

namespace LastBlock.Acoustics
{
    /// <summary>
    /// Simulates acoustic echo propagation in tile radii with wall/door attenuation:
    /// 1. Subtle tactical stealth ring around the player's feet (no screen-filling footstep spam).
    /// 2. Crisp 72-ray wall-occluded vector echo pulses on loud events (sprint, glass, gunshots, decoys, generators).
    /// </summary>
    public class AcousticSystem : MonoBehaviour
    {
        public static AcousticSystem Instance { get; private set; }

        private const int WaveRaySegments = 72;
        private const int StealthRingSegments = 48;

        private class ActiveEchoWave
        {
            public GameObject Go;
            public LineRenderer Line;
            public Vector2 Origin;
            public float[] MaxRayRadii;
            public float Elapsed;
            public float Duration;
            public Color BaseColor;
        }

        private readonly List<ActiveEchoWave> _waves = new List<ActiveEchoWave>();
        private Material _lineMaterial;
        private LineRenderer _stealthRing;
        private float _smoothedStealthRingRadius = 0.7f;
        private float _lastPlayerWaveSpawnTime = -10f;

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
            EnsureLineMaterial();
            BuildStealthFootprintRing();
        }

        private void EnsureLineMaterial()
        {
            if (_lineMaterial != null) return;
            Shader sh = Shader.Find("Sprites/Default");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            _lineMaterial = new Material(sh);
        }

        private void BuildStealthFootprintRing()
        {
            var go = new GameObject("TacticalStealthRing");
            go.transform.SetParent(transform, false);
            _stealthRing = ConfigureRingLineRenderer(go, StealthRingSegments, 0.032f, 48);
            _stealthRing.enabled = false;
        }

        private LineRenderer ConfigureRingLineRenderer(GameObject go, int segments, float width, int sortOrder)
        {
            EnsureLineMaterial();
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.positionCount = segments;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.numCapVertices = 2;
            lr.numCornerVertices = 2;
            lr.sharedMaterial = _lineMaterial;
            lr.sortingLayerName = GameConstants.SortWorldUI;
            lr.sortingOrder = sortOrder;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            return lr;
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
                SurfaceType.Water => 1.75f,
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
                SurfaceType.Water => "drink_water",
                _ => "step_concrete"
            };
        }

        public void EmitSound(Vector2 position, float radiusTiles, string label, bool isPlayerSource = true, float intensity = 1f)
        {
            if (radiusTiles <= 0.2f) return;

            if (isPlayerSource)
            {
                LastPlayerSoundRadius = Mathf.Max(LastPlayerSoundRadius, radiusTiles);
                _radiusDecayTimer = 0.65f;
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

            // Only emit expanding echo waves for genuinely loud noises (creaky wood, puddles, sprint, glass, shots, decoys)
            // instead of spamming giant rings on every normal quiet step!
            if (GameInput.ShowAcousticRings && radiusTiles >= 7.2f)
            {
                if (isPlayerSource && radiusTiles < 14f && Time.time - _lastPlayerWaveSpawnTime < 0.55f)
                    return;

                if (isPlayerSource) _lastPlayerWaveSpawnTime = Time.time;
                SpawnWallAwareEchoWave(position, radiusTiles, isPlayerSource);
            }
        }

        private void SpawnWallAwareEchoWave(Vector2 origin, float radiusTiles, bool isPlayer)
        {
            if (_waves.Count >= 10) return;

            var go = new GameObject("AcousticEchoWave");
            go.transform.SetParent(transform, false);

            float lineWidth = radiusTiles >= 24f ? 0.068f : 0.046f;
            var lr = ConfigureRingLineRenderer(go, WaveRaySegments, lineWidth, 50);

            Color c = radiusTiles >= 24f
                ? new Color(0.92f, 0.28f, 0.20f, 0.58f)   // Critical gunshot / shattered glass
                : isPlayer
                    ? new Color(0.88f, 0.72f, 0.28f, 0.40f) // Player loud sprint / creak / bash
                    : new Color(0.78f, 0.56f, 0.24f, 0.36f); // World generator hum / zombie bash

            WorldGrid grid = GameManager.Instance?.City?.GridData;
            float[] maxRadii = new float[WaveRaySegments];

            // Cap visual wave expansion to viewport-friendly range while showing wall occlusion clearly
            float visualMaxRadius = Mathf.Min(radiusTiles, 22f);

            for (int i = 0; i < WaveRaySegments; i++)
            {
                float angle = (i / (float)WaveRaySegments) * Mathf.PI * 2f;
                Vector2 dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                maxRadii[i] = ComputeWallMuffledDistance(grid, origin, dir, visualMaxRadius);
                lr.SetPosition(i, new Vector3(origin.x, origin.y, 0f));
            }

            lr.startColor = c;
            lr.endColor = c;

            _waves.Add(new ActiveEchoWave
            {
                Go = go,
                Line = lr,
                Origin = origin,
                MaxRayRadii = maxRadii,
                Elapsed = 0f,
                Duration = Mathf.Clamp(0.38f + visualMaxRadius * 0.018f, 0.40f, 0.82f),
                BaseColor = c
            });
        }

        /// <summary>
        /// Steps along WorldGrid: once sound hits a solid wall or closed door, remaining propagation
        /// behind the obstacle is attenuated to 58% (matching ZombieAI hearing occlusion).
        /// </summary>
        private static float ComputeWallMuffledDistance(WorldGrid grid, Vector2 origin, Vector2 dir, float maxDist)
        {
            if (grid == null) return maxDist;

            const float step = 0.45f;
            Vector2Int startCell = grid.WorldToCell(origin);
            for (float d = 0.5f; d <= maxDist; d += step)
            {
                Vector2 p = origin + dir * d;
                Vector2Int c = grid.WorldToCell(p);
                if (c == startCell) continue;

                var cell = grid.GetCell(c.x, c.y);
                if (cell == null || cell.CurrentlyBlocksVision)
                {
                    float remaining = maxDist - d;
                    return d + remaining * 0.35f;
                }
            }
            return maxDist;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_radiusDecayTimer > 0f)
                _radiusDecayTimer -= dt;
            else
                LastPlayerSoundRadius = Mathf.MoveTowards(LastPlayerSoundRadius, 0f, dt * 18f);

            UpdateStealthFootprintRing(dt);
            UpdateEchoWaves(dt);
        }

        private void UpdateStealthFootprintRing(float dt)
        {
            if (_stealthRing == null) return;

            var gm = GameManager.Instance;
            var player = gm != null ? gm.Player : null;
            if (!GameInput.ShowAcousticRings || player == null || player.Health == null || player.Health.IsDead || !gm.IsGameRunning)
            {
                _stealthRing.enabled = false;
                return;
            }

            _stealthRing.enabled = true;

            float targetVisRadius = player.CurrentStance switch
            {
                MoveStance.Crouch => 0.58f,
                MoveStance.Sprint => 1.45f,
                _ => 0.92f
            };
            if (LastPlayerSoundRadius > 7.5f)
                targetVisRadius = Mathf.Max(targetVisRadius, Mathf.Clamp(LastPlayerSoundRadius * 0.11f, 1.1f, 2.1f));

            _smoothedStealthRingRadius = Mathf.Lerp(_smoothedStealthRingRadius, targetVisRadius, dt * 10f);

            Color ringColor;
            if (LastPlayerSoundRadius >= 18f)
                ringColor = GameConstants.MoodleRed;
            else if (player.CurrentStance == MoveStance.Sprint || LastPlayerSoundRadius >= 7.5f)
                ringColor = GameConstants.MoodleYellow;
            else if (player.CurrentStance == MoveStance.Crouch)
                ringColor = GameConstants.MoodleGreen;
            else
                ringColor = new Color(0.72f, 0.76f, 0.72f, 1f);

            ringColor.a = player.IsMoving || LastPlayerSoundRadius > 1.5f ? 0.36f : 0.12f;
            _stealthRing.startColor = ringColor;
            _stealthRing.endColor = ringColor;

            Vector2 center = player.transform.position;
            for (int i = 0; i < StealthRingSegments; i++)
            {
                float a = (i / (float)StealthRingSegments) * Mathf.PI * 2f;
                _stealthRing.SetPosition(i, new Vector3(
                    center.x + Mathf.Cos(a) * _smoothedStealthRingRadius,
                    center.y + Mathf.Sin(a) * _smoothedStealthRingRadius,
                    0f));
            }
        }

        private void UpdateEchoWaves(float dt)
        {
            for (int i = _waves.Count - 1; i >= 0; i--)
            {
                var w = _waves[i];
                w.Elapsed += dt;
                float t = Mathf.Clamp01(w.Elapsed / w.Duration);
                if (t >= 1f || w.Go == null)
                {
                    if (w.Go != null) Destroy(w.Go);
                    _waves.RemoveAt(i);
                    continue;
                }

                float eased = 1f - Mathf.Pow(1f - t, 2.4f);
                for (int s = 0; s < WaveRaySegments; s++)
                {
                    float a = (s / (float)WaveRaySegments) * Mathf.PI * 2f;
                    float r = Mathf.Max(0.25f, w.MaxRayRadii[s] * eased);
                    w.Line.SetPosition(s, new Vector3(
                        w.Origin.x + Mathf.Cos(a) * r,
                        w.Origin.y + Mathf.Sin(a) * r,
                        0f));
                }

                Color c = w.BaseColor;
                c.a = w.BaseColor.a * (1f - t);
                w.Line.startColor = c;
                w.Line.endColor = c;
            }
        }
    }
}
