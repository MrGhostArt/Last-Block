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
        private float _hordeTimer = 260f;
        private float _ambientRespawnTimer = 60f;

        public int ActiveZombieCount => _activeZombies.Count;
        public IReadOnlyList<ZombieAI> ActiveZombies => _activeZombies;

        public void BindWithoutInitialSpawns(WorldGrid grid, PlayerController player, FieldOfView2D fov)
        {
            ClearAllZombies();
            _grid = grid;
            _player = player;
            _fov = fov;
            NoiseHeatLevel = 0f;
            _hordeTimer = 260f;
            _ambientRespawnTimer = 60f;

            var rootGo = new GameObject("InfectedPopulation");
            rootGo.transform.SetParent(transform, false);
            _zombieRoot = rootGo.transform;
        }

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
            _hordeTimer = 260f;
            _ambientRespawnTimer = 60f;

            var rootGo = new GameObject("InfectedPopulation");
            rootGo.transform.SetParent(transform, false);
            _zombieRoot = rootGo.transform;

            Vector2 playerStart = _player != null ? (Vector2)_player.transform.position : new Vector2(13.5f, 13.5f);

            if (initialSpawnPoints != null)
            {
                var forcedOverrides = GameManager.Instance?.City?.ZombieArchetypeOverrides;
                for (int i = 0; i < initialSpawnPoints.Count; i++)
                {
                    Vector2 sp = initialSpawnPoints[i];
                    bool isForced = forcedOverrides != null && forcedOverrides.TryGetValue(i, out _);

                    // Keep a calm 16.5-tile safe buffer around Starter Cabin unless explicitly forced
                    if (!isForced && Vector2.Distance(sp, playerStart) < 16.5f)
                        continue;

                    if (!TryResolveClearSpawnPosition(sp, out Vector2 clearPos))
                        continue;

                    // Prevent two zombies spawning stacked on top of each other
                    if (IsTooCloseToExistingZombie(clearPos, 1.35f))
                        continue;

                    ZombieArchetype arch = (forcedOverrides != null && forcedOverrides.TryGetValue(i, out var forcedArch))
                        ? forcedArch
                        : ChooseArchetypeForPosition(clearPos, 1);
                    SpawnZombie(clearPos, arch);
                }
            }

            // Ensure newly painted buildings (e.g. South House, Sheds) have sensible local guards even if no marker was placed yet
            PopulateUnguardedBuildingsSensibly(playerStart);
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

            // Ambient population maintenance (calmer pacing for 25-minute survival cycle)
            _ambientRespawnTimer -= dt;
            int targetAmbientCap = Mathf.Clamp(12 + days * 2, 12, 26);
            if (_ambientRespawnTimer <= 0f)
            {
                _ambientRespawnTimer = 52f;
                if (_activeZombies.Count < targetAmbientCap)
                {
                    if (TryPickDistantRoadSpawn(out Vector2 pos))
                        SpawnZombie(pos, ChooseArchetypeForPosition(pos, days));
                }
            }

            // Adaptive Migrating Horde Timer (accelerates when player hoards lots of supplies or fires loud guns!)
            _hordeTimer -= dt * Mathf.Lerp(0.65f, 1.35f, Mathf.Clamp01(AdaptiveThreatRating / 2f));
            if (_hordeTimer <= 0f)
            {
                TriggerMigratingHorde(days);
                _hordeTimer = Mathf.Lerp(270f, 150f, Mathf.Clamp01(AdaptiveThreatRating / 2.2f));
            }
        }

        public void TriggerMigratingHorde(int currentDay)
        {
            if (_player == null || _activeZombies.Count >= 30) return;

            int hordeSize = Mathf.Clamp(Mathf.RoundToInt(2 + AdaptiveThreatRating * 1.8f), 2, 5);
            if (!TryPickDistantRoadSpawn(out Vector2 hordeOrigin)) return;

            int spawned = 0;
            for (int i = 0; i < hordeSize; i++)
            {
                Vector2 offset = Random.insideUnitCircle * 3.0f;
                Vector2 pos = hordeOrigin + offset;
                if (TryResolveClearSpawnPosition(pos, out Vector2 clearPos) && !IsTooCloseToExistingZombie(clearPos, 0.95f))
                {
                    var z = SpawnZombie(clearPos, ChooseArchetypeForPosition(clearPos, currentDay));
                    z.OrderMigrateToward(_player.transform.position + (Vector3)(Random.insideUnitCircle * 6f));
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
            for (int attempt = 0; attempt < 36; attempt++)
            {
                int x = Random.Range(6, _grid.Width - 6);
                int y = Random.Range(6, _grid.Height - 6);
                Vector2 cand = _grid.CellToWorldCenter(x, y);
                float d = Vector2.Distance(cand, playerPos);
                if (d < 25f || d > 46f) continue;

                var cell = _grid.GetCell(x, y);
                if (cell == null || cell.BuildingId != -1 || !cell.IsWalkableForPlayer || cell.Portal != null)
                    continue;

                // Never pop a newly spawned zombie inside the player's active Field of View!
                if (_fov != null && _fov.IsWorldPointVisible(cand))
                    continue;

                if (IsPositionBlockedByPhysics(cand) || IsTooCloseToExistingZombie(cand, 1.5f))
                    continue;

                result = cand;
                return true;
            }
            result = Vector2.zero;
            return false;
        }

        private bool TryResolveClearSpawnPosition(Vector2 desiredWorld, out Vector2 clearWorld)
        {
            clearWorld = desiredWorld;
            if (_grid == null) return false;

            Vector2Int originCell = _grid.WorldToCell(desiredWorld);
            int targetBuildingId = _grid.GetBuildingIdAtWorld(desiredWorld);

            for (int radius = 0; radius <= 3; radius++)
            {
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dy = -radius; dy <= radius; dy++)
                    {
                        if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != radius) continue;
                        int cx = originCell.x + dx;
                        int cy = originCell.y + dy;
                        var cell = _grid.GetCell(cx, cy);
                        if (cell == null || !cell.IsWalkableForPlayer || cell.Portal != null) continue;
                        if (targetBuildingId >= 0 && cell.BuildingId != targetBuildingId) continue;

                        Vector2 center = _grid.CellToWorldCenter(cx, cy);
                        if (IsPositionBlockedByPhysics(center)) continue;

                        clearWorld = center;
                        return true;
                    }
                }
            }
            return false;
        }

        private static bool IsPositionBlockedByPhysics(Vector2 worldPos)
        {
            int mask = (1 << GameConstants.LayerObstacles) | (1 << GameConstants.LayerLowObstacles);
            return Physics2D.OverlapCircle(worldPos, 0.30f, mask) != null;
        }

        private bool IsTooCloseToExistingZombie(Vector2 pos, float minSpacing)
        {
            for (int i = 0; i < _activeZombies.Count; i++)
            {
                var z = _activeZombies[i];
                if (z != null && !z.IsDead && Vector2.Distance(pos, z.transform.position) < minSpacing)
                    return true;
            }
            return false;
        }

        private void PopulateUnguardedBuildingsSensibly(Vector2 playerStart)
        {
            var city = GameManager.Instance != null ? GameManager.Instance.City : null;
            if (city == null || _grid == null) return;

            for (int i = 0; i < city.Buildings.Count; i++)
            {
                var b = city.Buildings[i];
                if (b.Id == 0) continue; // Never spawn inside Starter Cabin
                if (Vector2.Distance(b.Bounds.center, playerStart) < 18f) continue;

                // Check if this building already has at least one zombie inside or within 3 tiles
                bool hasGuard = false;
                for (int zIdx = 0; zIdx < _activeZombies.Count; zIdx++)
                {
                    var z = _activeZombies[zIdx];
                    if (z == null) continue;
                    Vector2 zp = z.transform.position;
                    if (zp.x >= b.Bounds.xMin - 2f && zp.x <= b.Bounds.xMax + 2f &&
                        zp.y >= b.Bounds.yMin - 2f && zp.y <= b.Bounds.yMax + 2f)
                    {
                        hasGuard = true;
                        break;
                    }
                }

                if (hasGuard) continue;

                int area = b.Bounds.width * b.Bounds.height;
                int desiredCount = area >= 100 ? 2 : 1;
                int placed = 0;
                for (int attempt = 0; attempt < 24 && placed < desiredCount; attempt++)
                {
                    int rx = Random.Range(b.Bounds.xMin + 1, b.Bounds.xMax - 1);
                    int ry = Random.Range(b.Bounds.yMin + 1, b.Bounds.yMax - 1);
                    Vector2 cand = _grid.CellToWorldCenter(rx, ry);
                    if (TryResolveClearSpawnPosition(cand, out Vector2 clearPos) && !IsTooCloseToExistingZombie(clearPos, 2.0f))
                    {
                        SpawnZombie(clearPos, ChooseArchetypeForPosition(clearPos, 1));
                        placed++;
                    }
                }
            }
        }
    }
}
