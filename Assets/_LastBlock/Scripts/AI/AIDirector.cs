using System.Collections.Generic;
using LastBlock.Core;
using LastBlock.Player;
using LastBlock.Vision;
using LastBlock.World;
using UnityEngine;

namespace LastBlock.AI
{
    /// <summary>
    /// Adaptive AI Director (Lab 2 Slide 7 & Lab 3 Slide 06/08):
    /// Adjusts migrating horde frequency and composition dynamically based on player resource wealth & noise heat!
    /// </summary>
    public class AIDirector : MonoBehaviour
    {
        private readonly List<ZombieAI> _activeZombies = new List<ZombieAI>();
        private WorldGrid _grid;
        private PlayerController _player;
        private FieldOfView2D _fov;
        private Transform _zombieRoot;

        public float NoiseHeatLevel { get; private set; }
        public float AdaptiveThreatRating { get; private set; }
        private float _hordeTimer = 95f;
        private float _ambientRespawnTimer = 25f;

        public int ActiveZombieCount => _activeZombies.Count;

        private void OnEnable()
        {
            GameEvents.OnSoundEmitted += HandleSoundHeat;
        }

        private void OnDisable()
        {
            GameEvents.OnSoundEmitted -= HandleSoundHeat;
        }

        public void InitializeDirector(
            WorldGrid grid,
            IReadOnlyList<Vector2> initialSpawnPoints,
            PlayerController player,
            FieldOfView2D fov)
        {
            ClearAllZombies();
            _grid = grid;
            _player = player;
            _fov = fov;
            NoiseHeatLevel = 0f;
            _hordeTimer = 95f;

            var rootGo = new GameObject("InfectedPopulation");
            rootGo.transform.SetParent(transform, false);
            _zombieRoot = rootGo.transform;

            if (initialSpawnPoints != null)
            {
                for (int i = 0; i < initialSpawnPoints.Count; i++)
                {
                    Vector2 sp = initialSpawnPoints[i];
                    if (_player != null && Vector2.Distance(sp, _player.transform.position) < 10f)
                        continue;

                    ZombieArchetype arch = ChooseArchetypeForPosition(sp, 1);
                    SpawnZombie(sp, arch);
                }
            }
        }

        public void ClearAllZombies()
        {
            _activeZombies.Clear();
            if (_zombieRoot != null)
            {
                if (Application.isPlaying) Destroy(_zombieRoot.gameObject);
                else DestroyImmediate(_zombieRoot.gameObject);
            }
        }

        private void HandleSoundHeat(SoundEventData sound)
        {
            if (sound.IsPlayerSource && sound.RadiusTiles >= 12f)
            {
                NoiseHeatLevel = Mathf.Min(100f, NoiseHeatLevel + sound.RadiusTiles * 0.45f);
            }
        }

        private void Update()
        {
            if (_player == null || _player.Health == null || _player.Health.IsDead || _grid == null)
                return;

            float dt = Time.deltaTime;
            NoiseHeatLevel = Mathf.Max(0f, NoiseHeatLevel - dt * 1.1f);

            // Prune destroyed zombies
            for (int i = _activeZombies.Count - 1; i >= 0; i--)
            {
                if (_activeZombies[i] == null || _activeZombies[i].IsDead)
                    _activeZombies.RemoveAt(i);
            }

            // Compute Adaptive Threat Rating from Player Inventory Wealth + Days Survived + Noise Heat
            float wealth = _player.Inventory != null ? _player.Inventory.CalculateResourceWealthScore() : 20f;
            int days = _player.Telemetry != null ? _player.Telemetry.DaysSurvived : 1;
            AdaptiveThreatRating = Mathf.Clamp((wealth / 120f) * 0.55f + (days - 1) * 0.18f + (NoiseHeatLevel / 100f) * 0.45f, 0.15f, 2.5f);

            // Ambient population maintenance
            _ambientRespawnTimer -= dt;
            int targetAmbientCap = Mathf.Clamp(16 + days * 3, 16, 36);
            if (_ambientRespawnTimer <= 0f)
            {
                _ambientRespawnTimer = 22f;
                if (_activeZombies.Count < targetAmbientCap)
                {
                    if (TryPickDistantRoadSpawn(out Vector2 pos))
                        SpawnZombie(pos, ChooseArchetypeForPosition(pos, days));
                }
            }

            // Adaptive Migrating Horde Timer (accelerates when player hoards lots of supplies or fires loud guns!)
            _hordeTimer -= dt * Mathf.Lerp(0.75f, 1.85f, Mathf.Clamp01(AdaptiveThreatRating / 2f));
            if (_hordeTimer <= 0f)
            {
                TriggerMigratingHorde(days);
                _hordeTimer = Mathf.Lerp(120f, 65f, Mathf.Clamp01(AdaptiveThreatRating / 2.2f));
            }
        }

        public void TriggerMigratingHorde(int currentDay)
        {
            if (_player == null || _activeZombies.Count >= 42) return;

            int hordeSize = Mathf.Clamp(Mathf.RoundToInt(2 + AdaptiveThreatRating * 2.5f), 2, 7);
            if (!TryPickDistantRoadSpawn(out Vector2 hordeOrigin)) return;

            int spawned = 0;
            for (int i = 0; i < hordeSize; i++)
            {
                Vector2 offset = Random.insideUnitCircle * 2.5f;
                Vector2 pos = hordeOrigin + offset;
                var cell = _grid.GetCellAtWorld(pos);
                if (cell != null && cell.IsWalkableForPlayer)
                {
                    var z = SpawnZombie(pos, ChooseArchetypeForPosition(pos, currentDay));
                    z.OrderMigrateToward(_player.transform.position + (Vector3)(Random.insideUnitCircle * 5f));
                    spawned++;
                }
            }

            if (spawned > 0)
            {
                GameEvents.RaiseToast($"ШІ-Режисер: Помічено мігруючу групу заражених ({spawned} ціл.) у секторі!", MoodleSeverity.Yellow);
            }
        }

        public ZombieAI SpawnZombie(Vector2 worldPos, ZombieArchetype archetype)
        {
            var go = new GameObject($"Infected_{archetype}");
            if (_zombieRoot != null) go.transform.SetParent(_zombieRoot, false);
            go.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
            go.AddComponent<SpriteRenderer>();
            go.AddComponent<Rigidbody2D>();
            go.AddComponent<CircleCollider2D>();
            var z = go.AddComponent<ZombieAI>();
            z.Initialize(archetype, _grid, _player, _fov);
            _activeZombies.Add(z);
            return z;
        }

        private ZombieArchetype ChooseArchetypeForPosition(Vector2 pos, int day)
        {
            // Checkpoint area (NE) spawns Armored Hazmat & Sprinters
            if (pos.x > 50f && pos.y > 66f)
                return Random.value < 0.45f ? ZombieArchetype.ArmoredHazmat : ZombieArchetype.Sprinter;

            float roll = Random.value;
            float sprinterChance = Mathf.Clamp(0.16f + (day - 1) * 0.06f, 0.16f, 0.40f);
            float hazmatChance = Mathf.Clamp(0.06f + (day - 1) * 0.04f, 0.06f, 0.22f);

            if (roll < hazmatChance) return ZombieArchetype.ArmoredHazmat;
            if (roll < hazmatChance + sprinterChance) return ZombieArchetype.Sprinter;
            return ZombieArchetype.Walker;
        }

        private bool TryPickDistantRoadSpawn(out Vector2 result)
        {
            Vector2 playerPos = _player != null ? (Vector2)_player.transform.position : new Vector2(20, 20);
            for (int attempt = 0; attempt < 25; attempt++)
            {
                int x = Random.Range(8, _grid.Width - 8);
                int y = Random.Range(8, _grid.Height - 8);
                Vector2 cand = _grid.CellToWorldCenter(x, y);
                float d = Vector2.Distance(cand, playerPos);
                if (d < 19f || d > 38f) continue;

                var cell = _grid.GetCell(x, y);
                if (cell != null && cell.BuildingId == -1 && cell.IsWalkableForPlayer)
                {
                    result = cand;
                    return true;
                }
            }
            result = Vector2.zero;
            return false;
        }
    }
}
