using System.Collections.Generic;
using LastBlock.Core;
using LastBlock.Inventory;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastBlock.World
{
    public class BuildingInstance
    {
        public int Id;
        public string NameUk;
        public string LocationCategory; // Residential, Pharmacy, Store, Warehouse, Checkpoint, Cabin
        public RectInt Bounds;
        public RoofCutawayController RoofController;
        public List<Light2D> InteriorLights = new List<Light2D>();
        public List<LightSwitchInteractable> LightSwitches = new List<LightSwitchInteractable>();
        public bool LightsSwitchedOn = true;
        public WorldStation LocalGenerator;
    }

    /// <summary>
    /// Loads and manages the static authored Sector-7D map ('Sector7D_AuthoredTemplate'),
    /// building roof cutaways, dynamic 2D shadow casters, container loot, streetlights, and portable generators.
    /// </summary>
    public class CityGenerator : MonoBehaviour
    {
        public const string AuthoredTemplateName = "Sector7D_AuthoredTemplate";

        [Header("Візуалізація карти в редакторі")]
        [Tooltip("Відображати координатну сітку 10x10 та лінії живлення генераторів у Scene View")]
        public bool ShowLevelDesignGizmos = true;

        public WorldGrid GridData { get; private set; }
        public Vector2 PlayerSpawnPosition { get; private set; }

        private readonly List<BuildingInstance> _buildings = new List<BuildingInstance>();
        private readonly List<WorldContainer> _containers = new List<WorldContainer>();
        private readonly List<WorldStation> _stations = new List<WorldStation>();
        private readonly List<Vector2> _zombieSpawnPoints = new List<Vector2>();
        private readonly Dictionary<int, ZombieArchetype> _zombieArchetypeOverrides = new Dictionary<int, ZombieArchetype>();
        private readonly List<Light2D> _streetLights = new List<Light2D>();

        public IReadOnlyList<BuildingInstance> Buildings => _buildings;
        public IReadOnlyList<WorldContainer> Containers => _containers;
        public IReadOnlyList<WorldStation> Stations => _stations;
        public IReadOnlyList<Vector2> ZombieSpawnPoints => _zombieSpawnPoints;
        public IReadOnlyDictionary<int, ZombieArchetype> ZombieArchetypeOverrides => _zombieArchetypeOverrides;
        public IReadOnlyList<Light2D> StreetLights => _streetLights;

        /// <summary>
        /// Parent for runtime debris (blood, dropped loot, traps, glass) so it is wiped with the sector on a new run.
        /// </summary>
        public static Transform RuntimeRoot { get; private set; }

        public static void ParentToRuntimeRoot(GameObject go)
        {
            if (go != null && RuntimeRoot != null)
                go.transform.SetParent(RuntimeRoot, true);
        }

        private Transform _worldRoot;
        private float _rainSproutAccumulator;
        private static Material _sharedLitSpriteMat;

        private static Material GetSharedLitSpriteMaterial()
        {
            if (_sharedLitSpriteMat == null)
            {
                var litShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
                if (litShader != null)
                    _sharedLitSpriteMat = new Material(litShader);
            }
            return _sharedLitSpriteMat;
        }

        public Transform FindAuthoredTemplate()
        {
            return transform.Find(AuthoredTemplateName);
        }

        public bool HasAuthoredTemplate => FindAuthoredTemplate() != null;

        public void LoadSector()
        {
            ClearExistingSector();

            var template = FindAuthoredTemplate();
            if (template != null)
            {
                if (Application.isPlaying)
                    template.gameObject.SetActive(false);

                var runtimeClone = Instantiate(template.gameObject, transform, false);
                runtimeClone.name = "Sector7D_WorldRoot";
                runtimeClone.SetActive(true);
                _worldRoot = runtimeClone.transform;

                var debrisGo = new GameObject("RuntimeDebris");
                debrisGo.transform.SetParent(_worldRoot, false);
                RuntimeRoot = debrisGo.transform;

                AuthoredSectorScanner.BakeRuntimeWorld(
                    _worldRoot,
                    out var bakedGrid,
                    out var bakedSpawnPos,
                    _buildings,
                    _containers,
                    _stations,
                    _streetLights,
                    _zombieSpawnPoints,
                    _zombieArchetypeOverrides);

                GridData = bakedGrid;
                PlayerSpawnPosition = bakedSpawnPos;
                return;
            }

            // Headless fallback if launched in an empty scene without Sector7D_AuthoredTemplate
            var fallbackRoot = new GameObject("Sector7D_WorldRoot");
            fallbackRoot.transform.SetParent(transform, false);
            _worldRoot = fallbackRoot.transform;
            var fallbackDebris = new GameObject("RuntimeDebris");
            fallbackDebris.transform.SetParent(_worldRoot, false);
            RuntimeRoot = fallbackDebris.transform;
            GridData = new WorldGrid(GameConstants.DefaultCityWidth, GameConstants.DefaultCityHeight);
            PlayerSpawnPosition = new Vector2(13.5f, 13.5f);
        }

        public void ClearExistingSector()
        {
            _buildings.Clear();
            _containers.Clear();
            _stations.Clear();
            _zombieSpawnPoints.Clear();
            _zombieArchetypeOverrides.Clear();
            _streetLights.Clear();

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child.name == "Sector7D_WorldRoot" && child != _worldRoot)
                {
                    if (Application.isPlaying) Destroy(child.gameObject);
                    else DestroyImmediate(child.gameObject);
                }
            }

            if (_worldRoot != null && _worldRoot.name != AuthoredTemplateName)
            {
                if (Application.isPlaying) Destroy(_worldRoot.gameObject);
                else DestroyImmediate(_worldRoot.gameObject);
            }
            _worldRoot = null;
            RuntimeRoot = null;
        }

        private GameObject SpawnProp(string spritePath, int x, int y, bool blocksMovement, Vector2? customPivot = null)
        {
            var cell = GridData?.GetCell(x, y);
            if (cell != null && blocksMovement)
                cell.IsLowProp = true;

            var go = new GameObject($"Prop_{spritePath}_{x}_{y}");
            if (_worldRoot != null)
                go.transform.SetParent(_worldRoot, false);
            go.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite(spritePath, customPivot);
            sr.sortingLayerName = GameConstants.SortEntities;

            var litMat = GetSharedLitSpriteMaterial();
            if (litMat != null)
                sr.sharedMaterial = litMat;

            var ys = go.AddComponent<YSortRenderer>();
            ys.IsStaticProp = true;

            bool isTree = spritePath.Contains("tree");
            ContactShadowUtility.AttachShadow(
                go.transform,
                isTree ? new Vector2(0.06f, -0.04f) : new Vector2(0.04f, -0.14f),
                isTree ? new Vector2(1.35f, 0.85f) : new Vector2(0.95f, 0.62f),
                isTree ? 0.52f : 0.44f);

            if (blocksMovement)
            {
                go.layer = GameConstants.LayerLowObstacles;
                var col = go.AddComponent<BoxCollider2D>();
                col.size = new Vector2(0.82f, 0.72f);
            }
            return go;
        }

        public WorldStation SpawnStation(
            StationKind kind, string titleUk, string spritePath, int x, int y, bool startActive, int buildingId)
        {
            var go = SpawnProp(spritePath, x, y, true);
            var st = go.AddComponent<WorldStation>();
            st.Initialize(kind, titleUk, startActive, buildingId);
            _stations.Add(st);
            return st;
        }

        /// <summary>
        /// Detaches a turned-off PortableGenerator from the world so the player can carry it in both hands.
        /// Clears cell collision and unlinks building backup power cleanly.
        /// </summary>
        public bool PickupGeneratorStation(WorldStation station, out string titleUk, out float remainingFuelHours)
        {
            titleUk = "Резервний дизель-генератор";
            remainingFuelHours = 0f;
            if (station == null || station.Kind != StationKind.PortableGenerator || station.IsActive)
                return false;

            titleUk = string.IsNullOrWhiteSpace(station.TitleUk) ? titleUk : station.TitleUk;
            remainingFuelHours = Mathf.Max(0f, station.StoredResourceUnits);

            for (int i = 0; i < _buildings.Count; i++)
            {
                if (_buildings[i].LocalGenerator == station)
                    _buildings[i].LocalGenerator = null;
            }

            if (GridData != null)
            {
                var cell = GridData.GetCellAtWorld(station.transform.position);
                if (cell != null) cell.IsLowProp = false;
            }

            _stations.Remove(station);
            Destroy(station.gameObject);

            var gm = GameManager.Instance;
            if (gm != null)
                gm.Lighting?.UpdateLighting(gm.HourOfDay, gm.CurrentWeather, gm.IsPowerGridOnline);

            return true;
        }

        /// <summary>
        /// Places a carried PortableGenerator onto the nearest clear tile (front tile first, fallback to player's feet),
        /// preserves remaining fuel, and auto-links it to the enclosing or adjacent building (within 5.5 tiles).
        /// </summary>
        public WorldStation PlaceCarriedGenerator(Vector2 playerPos, Vector2 aimDir, string titleUk, float remainingFuelHours, out string linkedBuildingNameUk)
        {
            linkedBuildingNameUk = string.Empty;
            if (GridData == null) return null;

            Vector2Int frontCell = GridData.WorldToCell(playerPos + aimDir * 1.05f);
            Vector2Int feetCell = GridData.WorldToCell(playerPos);
            Vector2Int chosen = feetCell;
            bool foundSpot = false;

            Vector2Int[] candidates =
            {
                frontCell,
                feetCell,
                frontCell + Vector2Int.up,
                frontCell + Vector2Int.down,
                frontCell + Vector2Int.left,
                frontCell + Vector2Int.right
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                var c = candidates[i];
                var cell = GridData.GetCell(c.x, c.y);
                if (cell != null && !cell.IsWall && !cell.IsLowProp && !cell.IsWater && cell.Portal == null)
                {
                    chosen = c;
                    foundSpot = true;
                    break;
                }
            }

            if (!foundSpot) return null;

            Vector2 worldCenter = GridData.CellToWorldCenter(chosen.x, chosen.y);
            int linkedId = GridData.GetBuildingIdAtWorld(worldCenter);
            if (linkedId < 0)
                linkedId = AuthoredSectorScanner.FindNearestBuildingWithinDistance(_buildings, worldCenter, 5.5f);

            var st = SpawnStation(
                StationKind.PortableGenerator,
                string.IsNullOrWhiteSpace(titleUk) ? "Резервний дизель-генератор" : titleUk,
                "World/prop_generator",
                chosen.x,
                chosen.y,
                false,
                linkedId);

            st.StoredResourceUnits = Mathf.Max(0f, remainingFuelHours);
            ParentToRuntimeRoot(st.gameObject);

            if (linkedId >= 0)
            {
                for (int i = 0; i < _buildings.Count; i++)
                {
                    if (_buildings[i].Id == linkedId)
                    {
                        _buildings[i].LocalGenerator = st;
                        linkedBuildingNameUk = _buildings[i].NameUk;
                        break;
                    }
                }
            }

            return st;
        }

        /// <summary>
        /// Detaches a portable crate container from the world so the player can carry it in both hands with its contents.
        /// </summary>
        public bool PickupCrateContainer(WorldContainer crate, out string titleUk, out List<ItemInstance> contents)
        {
            titleUk = "Ящик";
            contents = new List<ItemInstance>();
            if (crate == null || !crate.InferIsPortableCrate())
                return false;

            titleUk = string.IsNullOrWhiteSpace(crate.ContainerTitleUk) ? titleUk : crate.ContainerTitleUk;
            for (int i = 0; i < crate.Items.Count; i++)
            {
                if (crate.Items[i] != null && crate.Items[i].Quantity > 0)
                    contents.Add(crate.Items[i].Clone());
            }

            if (GridData != null)
            {
                var cell = GridData.GetCellAtWorld(crate.transform.position);
                if (cell != null) cell.IsLowProp = false;
            }

            _containers.Remove(crate);
            if (Application.isPlaying) Destroy(crate.gameObject);
            else DestroyImmediate(crate.gameObject);
            return true;
        }

        /// <summary>
        /// Places a carried crate onto the nearest clear walkable tile (front tile first, fallback around player)
        /// preserving all items stored inside.
        /// </summary>
        public WorldContainer PlaceCarriedCrate(Vector2 playerPos, Vector2 aimDir, string titleUk, IList<ItemInstance> contents)
        {
            if (GridData == null) return null;

            Vector2Int frontCell = GridData.WorldToCell(playerPos + aimDir * 1.05f);
            Vector2Int feetCell = GridData.WorldToCell(playerPos);
            Vector2Int chosen = feetCell;
            bool foundSpot = false;

            Vector2Int[] candidates =
            {
                frontCell,
                feetCell,
                frontCell + Vector2Int.up,
                frontCell + Vector2Int.down,
                frontCell + Vector2Int.left,
                frontCell + Vector2Int.right
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                var c = candidates[i];
                var cell = GridData.GetCell(c.x, c.y);
                if (cell != null && !cell.IsWall && !cell.IsLowProp && !cell.IsWater && cell.Portal == null)
                {
                    chosen = c;
                    foundSpot = true;
                    break;
                }
            }

            if (!foundSpot) return null;
            return SpawnPlacedCrateAtCell(chosen.x, chosen.y, titleUk, contents);
        }

        public WorldContainer SpawnPlacedCrateAtCell(int x, int y, string titleUk, IList<ItemInstance> contents)
        {
            var go = SpawnProp("World/prop_crate", x, y, true);
            go.name = $"PortableCrate_{x}_{y}";
            go.tag = "Container";
            ParentToRuntimeRoot(go);

            var cont = go.AddComponent<WorldContainer>();
            cont.ContainerTitleUk = string.IsNullOrWhiteSpace(titleUk) ? "Ящик" : titleUk;
            cont.IsPortableCrate = true;
            cont.HasBeenSearched = true;
            cont.BuildingId = GridData != null ? GridData.GetBuildingIdAtWorld(go.transform.position) : -1;
            if (contents != null)
            {
                for (int i = 0; i < contents.Count; i++)
                {
                    if (contents[i] != null && contents[i].Definition != null && contents[i].Quantity > 0)
                        cont.Items.Add(contents[i].Clone());
                }
            }
            _containers.Add(cont);
            return cont;
        }

        /// <summary>
        /// Ticks foraging regrowth (berry bushes, deadwood, stones) and dynamically sprouts forest mushrooms
        /// and medicinal herbs near pine trees during rain (Hybrid Foraging).
        /// </summary>
        public void TickEcosystem(float elapsedGameHours, WeatherType weather)
        {
            if (_worldRoot == null || GridData == null) return;

            var nodes = _worldRoot.GetComponentsInChildren<ForageableNode>(false);
            int ephemeralCount = 0;
            for (int i = 0; i < nodes.Length; i++)
            {
                if (nodes[i] == null) continue;
                nodes[i].TickRegrowth(elapsedGameHours, weather);
                if (nodes[i].DestroyWhenHarvested) ephemeralCount++;
            }

            bool isRaining = weather == WeatherType.LightRain || weather == WeatherType.ColdStorm;
            if (!isRaining || ephemeralCount >= 18) return;

            _rainSproutAccumulator += elapsedGameHours * (weather == WeatherType.ColdStorm ? 1.45f : 1.0f);
            while (_rainSproutAccumulator >= 0.85f && ephemeralCount < 18)
            {
                _rainSproutAccumulator -= 0.85f;
                if (TrySproutRainForageNearTrees())
                    ephemeralCount++;
                else
                    break;
            }
        }

        private bool TrySproutRainForageNearTrees()
        {
            var trees = _worldRoot.GetComponentsInChildren<ChoppableTree>(false);
            if (trees.Length == 0) return false;

            int startIdx = Random.Range(0, trees.Length);
            for (int attempt = 0; attempt < 16; attempt++)
            {
                var tree = trees[(startIdx + attempt) % trees.Length];
                if (tree == null || tree.IsChopped) continue;

                Vector2Int tc = GridData.WorldToCell(tree.transform.position);
                int ox = Random.Range(-2, 3);
                int oy = Random.Range(-2, 3);
                if (ox == 0 && oy == 0) oy = -1;

                int cx = tc.x + ox;
                int cy = tc.y + oy;
                var cell = GridData.GetCell(cx, cy);
                if (cell == null || !cell.IsWalkableForPlayer || cell.IsWater || cell.BuildingId >= 0) continue;
                if (cell.Surface != SurfaceType.Grass && cell.Surface != SurfaceType.Dirt) continue;

                Vector2 worldPos = GridData.CellToWorldCenter(cx, cy);
                if (Physics2D.OverlapCircle(worldPos, 0.42f) != null) continue;

                bool spawnMushroom = Random.value < 0.62f;
                var kind = spawnMushroom ? ForageResourceKind.WildMushrooms : ForageResourceKind.MedicinalHerbs;
                var go = new GameObject(spawnMushroom ? $"RainMushroom_{cx}_{cy}" : $"RainHerbs_{cx}_{cy}");
                ParentToRuntimeRoot(go);
                go.transform.position = new Vector3(worldPos.x, worldPos.y, 0f);
                var sr = go.AddComponent<SpriteRenderer>();
                var litMat = GetSharedLitSpriteMaterial();
                if (litMat != null)
                    sr.sharedMaterial = litMat;
                var node = go.AddComponent<ForageableNode>();
                node.InitializeNode(kind, destroyOnHarvest: true);
                return true;
            }
            return false;
        }

        private void OnDrawGizmos()
        {
            if (!ShowLevelDesignGizmos) return;

            int w = GridData != null ? GridData.Width : GameConstants.DefaultCityWidth;
            int h = GridData != null ? GridData.Height : GameConstants.DefaultCityHeight;

            // 1. Draw 10-tile major coordinate grid & sector boundary
            Gizmos.color = new Color(0.85f, 0.88f, 0.82f, 0.14f);
            for (int x = 10; x < w; x += 10)
                Gizmos.DrawLine(new Vector3(x, 0f, 0f), new Vector3(x, h, 0f));
            for (int y = 10; y < h; y += 10)
                Gizmos.DrawLine(new Vector3(0f, y, 0f), new Vector3(w, y, 0f));

            Gizmos.color = new Color(0.95f, 0.65f, 0.25f, 0.55f);
            Gizmos.DrawWireCube(new Vector3(w * 0.5f, h * 0.5f, 0f), new Vector3(w, h, 0.1f));

#if UNITY_EDITOR
            var coordStyle = new GUIStyle(UnityEditor.EditorStyles.miniLabel)
            {
                normal = { textColor = new Color(0.82f, 0.85f, 0.78f, 0.65f) }
            };
            for (int x = 0; x <= w; x += 10)
                UnityEditor.Handles.Label(new Vector3(x + 0.2f, -0.6f, 0f), $"X:{x}", coordStyle);
            for (int y = 10; y <= h; y += 10)
                UnityEditor.Handles.Label(new Vector3(-2.6f, y + 0.2f, 0f), $"Y:{y}", coordStyle);
#endif

            // 2. Draw yellow power-feed lines from Generators to linked BuildingZones
            var zones = GetComponentsInChildren<BuildingZone>(false);
            var stations = GetComponentsInChildren<WorldStation>(false);
            if (zones.Length == 0 || stations.Length == 0) return;

            Gizmos.color = new Color(1.0f, 0.85f, 0.20f, 0.90f);
            for (int i = 0; i < stations.Length; i++)
            {
                var st = stations[i];
                if (st.Kind != StationKind.PortableGenerator) continue;

                BuildingZone linkedZone = null;
                if (st.LinkedBuildingId >= 0)
                {
                    for (int j = 0; j < zones.Length; j++)
                    {
                        if (zones[j].BuildingId == st.LinkedBuildingId)
                        {
                            linkedZone = zones[j];
                            break;
                        }
                    }
                }
                else
                {
                    float bestDist = 5.5f;
                    Vector2 gPos = st.transform.position;
                    for (int j = 0; j < zones.Length; j++)
                    {
                        var b = zones[j].GetCombinedBounds();
                        float dx = Mathf.Max(b.xMin - gPos.x, 0f, gPos.x - b.xMax);
                        float dy = Mathf.Max(b.yMin - gPos.y, 0f, gPos.y - b.yMax);
                        float d = Mathf.Sqrt(dx * dx + dy * dy);
                        if (d <= bestDist)
                        {
                            bestDist = d;
                            linkedZone = zones[j];
                        }
                    }
                }

                if (linkedZone != null)
                {
                    var b = linkedZone.GetCombinedBounds();
                    Vector3 targetCenter = new Vector3(b.center.x, b.center.y, 0f);
                    Gizmos.DrawLine(st.transform.position, targetCenter);
                    Gizmos.DrawSphere(st.transform.position, 0.22f);
                }
            }
        }
    }
}
