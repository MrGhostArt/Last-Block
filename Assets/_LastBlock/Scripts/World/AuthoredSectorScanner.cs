using System;
using System.Collections.Generic;
using LastBlock.Core;
using LastBlock.Inventory;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

namespace LastBlock.World
{
    /// <summary>
    /// Scans an authored Tilemap + Prefab hierarchy (Sector7D_AuthoredTemplate cloned at runtime)
    /// into CityGenerator's authoritative WorldGrid, RoofCutawayControllers, ShadowCaster2Ds, lighting, and loot.
    /// </summary>
    public static class AuthoredSectorScanner
    {
        public static void BakeRuntimeWorld(
            Transform runtimeRoot,
            out WorldGrid grid,
            out Vector2 playerSpawnPos,
            List<BuildingInstance> buildings,
            List<WorldContainer> containers,
            List<WorldStation> stations,
            List<Light2D> streetLights,
            List<Vector2> zombieSpawnPoints,
            Dictionary<int, ZombieArchetype> zombieArchetypeOverrides)
        {
            var rng = new System.Random(UnityEngine.Random.Range(1, int.MaxValue));

            Tilemap groundMap = FindTilemap(runtimeRoot, "GroundTilemap");
            Tilemap floorMap = FindTilemap(runtimeRoot, "FloorTilemap");
            Tilemap wallsMap = FindTilemap(runtimeRoot, "WallsTilemap");

            EnsureLitTilemapMaterial(groundMap);
            EnsureLitTilemapMaterial(floorMap);
            EnsureLitTilemapMaterial(wallsMap);

            int width = GameConstants.DefaultCityWidth;
            int height = GameConstants.DefaultCityHeight;
            ExpandBoundsForTilemap(groundMap, ref width, ref height);
            ExpandBoundsForTilemap(floorMap, ref width, ref height);
            ExpandBoundsForTilemap(wallsMap, ref width, ref height);

            grid = new WorldGrid(width, height);

            // 0. Ensure runtime MonoBehaviours are attached cleanly
            RepairAndAttachComponents(runtimeRoot);

            // 1. Scan painted Tilemaps into WorldGrid surfaces & walls
            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    var cell = grid.GetCell(x, y);
                    var pos = new Vector3Int(x, y, 0);

                    TileBase gTile = groundMap != null ? groundMap.GetTile(pos) : null;
                    string gKey = gTile != null ? GetTileKey(gTile) : string.Empty;
                    if (gTile != null)
                        cell.Surface = ClassifyTileSurface(gKey, cell.Surface);

                    TileBase fTile = floorMap != null ? floorMap.GetTile(pos) : null;
                    if (fTile != null)
                        cell.Surface = ClassifyTileSurface(GetTileKey(fTile), SurfaceType.WoodFloor);

                    cell.IsWater = (cell.Surface == SurfaceType.Water);
                    cell.IsDeepWater = cell.IsWater && gKey.Contains("water_deep");

                    TileBase wTile = wallsMap != null ? wallsMap.GetTile(pos) : null;
                    if (wTile != null)
                    {
                        cell.IsWall = true;
                        cell.IsWater = false;
                        cell.IsDeepWater = false;
                        cell.BlocksVision = true;
                    }
                }
            }

            // 2. Scan Doors & Windows FIRST so BuildingZone roof generator knows where portals sit
            var portals = runtimeRoot.GetComponentsInChildren<DoorAndWindowInteractable>(false);
            for (int i = 0; i < portals.Length; i++)
            {
                var portal = portals[i];
                int cx = Mathf.FloorToInt(portal.transform.position.x);
                int cy = Mathf.FloorToInt(portal.transform.position.y);
                if (!grid.InBounds(cx, cy)) continue;

                portal.transform.position = new Vector3(cx + 0.5f, cy + 0.5f, 0f);

                var cell = grid.GetCell(cx, cy);
                cell.IsWall = false;
                cell.BlocksVision = false;
                if (wallsMap != null)
                    wallsMap.SetTile(new Vector3Int(cx, cy, 0), null);

                portal.Initialize(grid, new Vector2Int(cx, cy), portal.IsWindow, portal.IsLocked, preservePreconfiguredState: true);
                cell.Portal = portal;
            }

            // 3. Scan BuildingZones -> assign BuildingIds, generate RoofCutaways & interior ceiling Light2Ds
            var zones = runtimeRoot.GetComponentsInChildren<BuildingZone>(false);
            Array.Sort(zones, (a, b) => a.BuildingId.CompareTo(b.BuildingId));
            var usedIds = new HashSet<int>();
            int nextFallbackId = 0;

            for (int i = 0; i < zones.Length; i++)
            {
                var zone = zones[i];
                int id = zone.BuildingId;
                if (id < 0 || usedIds.Contains(id))
                {
                    while (usedIds.Contains(nextFallbackId)) nextFallbackId++;
                    id = nextFallbackId;
                    zone.BuildingId = id;
                }
                usedIds.Add(id);

                var rects = zone.GetWorldRects();
                var b = new BuildingInstance
                {
                    Id = id,
                    NameUk = string.IsNullOrWhiteSpace(zone.BuildingNameUk) ? $"Споруда #{id}" : zone.BuildingNameUk,
                    LocationCategory = string.IsNullOrWhiteSpace(zone.LocationCategory) ? "Residential" : zone.LocationCategory,
                    Bounds = zone.GetCombinedBounds(),
                    // Starter cabin & public clinic/store start with lights ON; residential/warehouse/bunker start OFF for exploration & switches!
                    LightsSwitchedOn = id == 0 || zone.LocationCategory == "Pharmacy" || zone.LocationCategory == "Store"
                };

                var roofCtrl = zone.gameObject.GetOrAddComponent<RoofCutawayController>();
                roofCtrl.BuildingId = id;
                roofCtrl.BuildingNameUk = b.NameUk;
                b.RoofController = roofCtrl;

                string roofPath = zone.GetRoofSpritePath();
                Sprite roofSprite = !string.IsNullOrEmpty(roofPath) ? SpriteRegistry.GetSprite(roofPath) : null;
                var coveredCells = new HashSet<Vector2Int>();

                for (int rIdx = 0; rIdx < rects.Count; rIdx++)
                {
                    var rect = rects[rIdx];
                    for (int x = rect.xMin; x < rect.xMax; x++)
                    {
                        for (int y = rect.yMin; y < rect.yMax; y++)
                        {
                            if (!grid.InBounds(x, y)) continue;
                            var cellPos = new Vector2Int(x, y);
                            if (!coveredCells.Add(cellPos)) continue;

                            var cell = grid.GetCell(x, y);
                            TileBase fTileAtCell = floorMap != null ? floorMap.GetTile(new Vector3Int(x, y, 0)) : null;
                            bool isIndoorFloorTile = fTileAtCell != null && !GetTileKey(fTileAtCell).Contains("wood_bridge");
                            bool hasBuildingTile = isIndoorFloorTile ||
                                                   cell.IsWall ||
                                                   cell.Portal != null ||
                                                   (wallsMap != null && wallsMap.GetTile(new Vector3Int(x, y, 0)) != null);

                            if (!hasBuildingTile) continue;

                            cell.BuildingId = id;

                            // Keep exterior doors & windows uncovered by roof so entrances, glass & barricades are clearly visible from outside!
                            bool isExteriorPortal = cell.Portal != null && IsExteriorZoneBoundaryCell(zone, x, y);

                            if (roofSprite != null && !isExteriorPortal)
                            {
                                var rGo = new GameObject($"Roof_{x}_{y}");
                                rGo.transform.SetParent(zone.transform, false);
                                rGo.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
                                var rSr = rGo.AddComponent<SpriteRenderer>();
                                rSr.sprite = roofSprite;
                                rSr.sortingLayerName = GameConstants.SortRoof;
                                rSr.sortingOrder = 10;
                                roofCtrl.RegisterRoofTileRenderer(rSr);
                            }
                        }
                    }

                    if (zone.SpawnInteriorLight)
                    {
                        SpawnBuildingCeilingLights(zone, b, rect, rIdx);
                    }
                }

                if (zone.SpawnInteriorLight)
                {
                    SpawnBuildingLightSwitches(zone, b, grid);
                }

                buildings.Add(b);
            }

            // 4. Orient portals to vertical/horizontal wall runs & generate URP 2D wall ShadowCasters
            var shadowsParent = new GameObject("RuntimeWallShadows").transform;
            shadowsParent.SetParent(runtimeRoot, false);

            for (int x = 0; x < width; x++)
            {
                for (int y = 0; y < height; y++)
                {
                    var cell = grid.GetCell(x, y);
                    if (cell.Portal != null)
                    {
                        bool verticalWall = (grid.GetCell(x, y + 1)?.IsWall ?? false) || (grid.GetCell(x, y - 1)?.IsWall ?? false);
                        bool horizontalWall = (grid.GetCell(x - 1, y)?.IsWall ?? false) || (grid.GetCell(x + 1, y)?.IsWall ?? false);
                        cell.Portal.transform.rotation = Quaternion.Euler(0f, 0f, (verticalWall && !horizontalWall) ? 90f : 0f);
                    }
                    else if (cell.IsWall && x > 0 && y > 0 && x < width - 1 && y < height - 1)
                    {
                        var sGo = new GameObject($"WallShadow_{x}_{y}");
                        sGo.transform.SetParent(shadowsParent, false);
                        sGo.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
                        ShadowCaster2DUtility.AttachBoxShadowCaster(sGo, new Vector2(1f, 1f));
                    }
                }
            }

            // 5. Scan Surface Hazard decals (Broken Glass +30 tiles noise, Puddles x1.55)
            var hazards = runtimeRoot.GetComponentsInChildren<SurfaceHazardMarker>(false);
            for (int i = 0; i < hazards.Length; i++)
            {
                var h = hazards[i];
                var c = grid.GetCellAtWorld(h.transform.position);
                if (c != null && !c.IsWall)
                    c.Surface = h.HazardSurface;
            }

            // 5.5 Water cells are slowly wadeable (no solid shoreline colliders; movement slowdown & wetness handled in runtime controllers)

            // 6. Scan Low Obstacles (furniture, crates, cars, sandbags, trees) -> mark IsLowProp for A*
            var litShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            Material sharedLitMat = litShader != null ? new Material(litShader) : null;

            var boxCols = runtimeRoot.GetComponentsInChildren<BoxCollider2D>(false);
            for (int i = 0; i < boxCols.Length; i++)
            {
                var col = boxCols[i];
                if (col.gameObject.layer != GameConstants.LayerLowObstacles) continue;

                var sr = col.GetComponent<SpriteRenderer>();
                if (sr != null && sharedLitMat != null)
                    sr.sharedMaterial = sharedLitMat;

                Bounds b = col.bounds;
                int xMin = Mathf.FloorToInt(b.min.x + 0.12f);
                int xMax = Mathf.FloorToInt(b.max.x - 0.12f);
                int yMin = Mathf.FloorToInt(b.min.y + 0.12f);
                int yMax = Mathf.FloorToInt(b.max.y - 0.12f);

                for (int cx = xMin; cx <= xMax; cx++)
                {
                    for (int cy = yMin; cy <= yMax; cy++)
                    {
                        var cell = grid.GetCell(cx, cy);
                        if (cell != null && !cell.IsWall && cell.Portal == null)
                            cell.IsLowProp = true;
                    }
                }
            }

            // 7. Scan WorldContainers & AuthoredLootConfigs (CustomOnly first so guaranteed heavy weapons count toward sector cap!)
            var foundContainers = runtimeRoot.GetComponentsInChildren<WorldContainer>(false);
            Array.Sort(foundContainers, (a, b) =>
            {
                var ca = a.GetComponent<AuthoredLootConfig>();
                var cb = b.GetComponent<AuthoredLootConfig>();
                int pa = (ca == null || ca.Preset == LootPresetType.CustomOnly) ? 0 : 1;
                int pb = (cb == null || cb.Preset == LootPresetType.CustomOnly) ? 0 : 1;
                return pa.CompareTo(pb);
            });

            int sectorHeavyWeaponsSpawned = 0;
            for (int i = 0; i < foundContainers.Length; i++)
            {
                var cont = foundContainers[i];
                cont.gameObject.tag = "Container";

                int cellBuildingId = grid.GetBuildingIdAtWorld(cont.transform.position);
                if (cellBuildingId >= 0)
                    cont.BuildingId = cellBuildingId;

                string locCategory = ResolveBuildingCategory(buildings, cont.BuildingId);
                var lootCfg = cont.GetComponent<AuthoredLootConfig>();
                if (lootCfg != null)
                {
                    lootCfg.PopulateContainer(cont, locCategory, rng, ref sectorHeavyWeaponsSpawned);
                }
                else
                {
                    for (int j = 0; j < cont.Items.Count; j++)
                    {
                        var id = cont.Items[j]?.ItemId;
                        if (id == "shotgun" || id == "rifle") sectorHeavyWeaponsSpawned++;
                    }
                }

                cont.IsPortableCrate = cont.InferIsPortableCrate();
                containers.Add(cont);
            }

            EnsureAllCraftingBlueprintsExistOnMap(containers, rng);

            // 8. Scan WorldStations (Sinks, Rain Barrels, Campfires, Portable Generators)
            var foundStations = runtimeRoot.GetComponentsInChildren<WorldStation>(false);
            for (int i = 0; i < foundStations.Length; i++)
            {
                var st = foundStations[i];
                int cellBuildingId = grid.GetBuildingIdAtWorld(st.transform.position);

                if (st.LinkedBuildingId < 0)
                {
                    if (cellBuildingId >= 0)
                        st.LinkedBuildingId = cellBuildingId;
                    else if (st.Kind == StationKind.PortableGenerator)
                        st.LinkedBuildingId = FindNearestBuildingWithinDistance(buildings, st.transform.position, 5.5f);
                }

                st.Initialize(st.Kind, st.TitleUk, st.IsActive, st.LinkedBuildingId);

                if (st.Kind == StationKind.PortableGenerator && st.LinkedBuildingId >= 0)
                {
                    var targetBuilding = FindBuildingById(buildings, st.LinkedBuildingId);
                    if (targetBuilding != null)
                        targetBuilding.LocalGenerator = st;
                }

                stations.Add(st);
            }

            // 9. Scan StreetLamps (municipal grid powered until Day 4)
            var lampMarkers = runtimeRoot.GetComponentsInChildren<StreetLampMarker>(false);
            for (int i = 0; i < lampMarkers.Length; i++)
            {
                var marker = lampMarkers[i];
                var lightTr = marker.transform.Find("StreetLight2D");
                Light2D sl;
                if (lightTr == null)
                {
                    var lGo = new GameObject("StreetLight2D");
                    lGo.transform.SetParent(marker.transform, false);
                    lGo.transform.localPosition = new Vector3(0f, -0.6f, 0f);
                    sl = lGo.AddComponent<Light2D>();
                    sl.lightType = Light2D.LightType.Point;
                    sl.color = new Color(1.0f, 0.74f, 0.42f, 1f);
                    sl.pointLightInnerRadius = 0.8f;
                    sl.pointLightOuterRadius = marker.LightRadius;
                    sl.intensity = 0.85f;
                    sl.shadowsEnabled = true;
                    sl.shadowIntensity = 0.6f;
                    sl.enabled = false;
                    var halo = ContactShadowUtility.AttachLightHalo(
                        lGo.transform, Vector2.zero, marker.LightRadius + 0.2f, new Color(1.0f, 0.76f, 0.40f, 0.24f));
                    if (halo != null) halo.enabled = false;
                }
                else
                {
                    sl = lightTr.GetComponent<Light2D>();
                    if (sl != null)
                        sl.pointLightOuterRadius = marker.LightRadius;
                }

                if (sl != null)
                    streetLights.Add(sl);
            }

            // 10. Scan Player & Zombie Spawn Markers
            var playerMarker = runtimeRoot.GetComponentInChildren<PlayerSpawnMarker>(false);
            playerSpawnPos = playerMarker != null
                ? (Vector2)playerMarker.transform.position
                : new Vector2(13.5f, 13.5f);

            var trees = runtimeRoot.GetComponentsInChildren<ChoppableTree>(false);
            for (int i = 0; i < trees.Length; i++)
            {
                trees[i].BindGrid(grid);
            }

            var zMarkers = runtimeRoot.GetComponentsInChildren<ZombieSpawnMarker>(false);
            zombieArchetypeOverrides.Clear();
            for (int i = 0; i < zMarkers.Length; i++)
            {
                int idx = zombieSpawnPoints.Count;
                zombieSpawnPoints.Add(zMarkers[i].transform.position);
                if (zMarkers[i].ForceArchetype)
                    zombieArchetypeOverrides[idx] = zMarkers[i].Archetype;
            }
        }

        /// <summary>
        /// Safeguard pass: guarantees BuildingZone, WorldStation, WorldContainer, AuthoredLootConfig, BedRestInteractable,
        /// StreetLampMarker, SurfaceHazardMarker, and SpawnMarkers are present on authored objects.
        /// </summary>
        public static void RepairAndAttachComponents(Transform runtimeRoot)
        {
            var allTr = runtimeRoot.GetComponentsInChildren<Transform>(false);
            for (int i = 0; i < allTr.Length; i++)
            {
                var tr = allTr[i];
                if (tr == null || tr == runtimeRoot) continue;
                GameObject go = tr.gameObject;
                string n = go.name;

                // BuildingZones (Building_0..Building_8): always enforce exact alignment for canonical named buildings
                if (n.StartsWith("Building_"))
                {
                    var bz = go.GetOrAddComponent<BuildingZone>();
                    ConfigureRecoveredBuildingZone(bz, n, Mathf.RoundToInt(tr.position.x), Mathf.RoundToInt(tr.position.y));
                    continue;
                }
                if (n.StartsWith("LD_BuildingZone"))
                {
                    go.GetOrAddComponent<BuildingZone>();
                    continue;
                }

                var sr = go.GetComponent<SpriteRenderer>();
                string spr = (sr != null && sr.sprite != null) ? sr.sprite.name : string.Empty;
                string key = (n + "_" + spr).ToLowerInvariant();

                // Spawns
                if (n.StartsWith("PlayerSpawn") || n.StartsWith("LD_PlayerSpawn"))
                {
                    go.GetOrAddComponent<PlayerSpawnMarker>();
                    continue;
                }
                if (n.StartsWith("ZombieSpawn") || n.StartsWith("LD_ZombieSpawn"))
                {
                    var zm = go.GetOrAddComponent<ZombieSpawnMarker>();
                    if (key.Contains("sprinter")) { zm.ForceArchetype = true; zm.Archetype = ZombieArchetype.Sprinter; }
                    else if (key.Contains("hazmat")) { zm.ForceArchetype = true; zm.Archetype = ZombieArchetype.ArmoredHazmat; }
                    continue;
                }

                // Stations
                if (key.Contains("prop_generator") || n.StartsWith("LD_Station_Generator"))
                {
                    var st = go.GetOrAddComponent<WorldStation>();
                    st.Kind = StationKind.PortableGenerator;
                    if (string.IsNullOrWhiteSpace(st.TitleUk)) st.TitleUk = "Резервний дизель-генератор";
                    continue;
                }
                if (key.Contains("prop_sink") || n.StartsWith("LD_Station_WaterSink"))
                {
                    var st = go.GetOrAddComponent<WorldStation>();
                    st.Kind = StationKind.WaterSink;
                    if (string.IsNullOrWhiteSpace(st.TitleUk)) st.TitleUk = "Водопровідний кран";
                    continue;
                }
                if (key.Contains("prop_rain_barrel") || n.StartsWith("LD_Station_RainBarrel"))
                {
                    var st = go.GetOrAddComponent<WorldStation>();
                    st.Kind = StationKind.RainBarrel;
                    if (string.IsNullOrWhiteSpace(st.TitleUk)) st.TitleUk = "Бочка дощової води";
                    continue;
                }
                if (key.Contains("prop_campfire") || n.StartsWith("LD_Station_Campfire"))
                {
                    var st = go.GetOrAddComponent<WorldStation>();
                    st.Kind = StationKind.Campfire;
                    if (string.IsNullOrWhiteSpace(st.TitleUk)) st.TitleUk = "Таборове вогнище";
                    if (!key.Contains("_off")) st.IsActive = true;
                    continue;
                }
                if (key.Contains("prop_fuel_pump") || n.StartsWith("LD_Station_FuelPump"))
                {
                    var st = go.GetOrAddComponent<WorldStation>();
                    st.Kind = StationKind.FuelPump;
                    if (string.IsNullOrWhiteSpace(st.TitleUk)) st.TitleUk = "Паливна колонка АЗС";
                    continue;
                }

                // Choppable Pine Trees & Natural Foraging Nodes
                if (key.Contains("prop_tree_pine") || n.StartsWith("LD_Prop_PineTree"))
                {
                    go.GetOrAddComponent<ChoppableTree>();
                    var treeCol = go.GetComponent<BoxCollider2D>();
                    if (treeCol != null)
                    {
                        treeCol.offset = Vector2.zero;
                        treeCol.size = new Vector2(0.52f, 0.50f);
                    }
                    continue;
                }
                if (key.Contains("berry_bush") || n.StartsWith("LD_Forage_BerryBush"))
                {
                    var fn = go.GetOrAddComponent<ForageableNode>();
                    fn.Kind = ForageResourceKind.BerryBush;
                    fn.RefreshVisual();
                    continue;
                }
                if (key.Contains("prop_deadwood") || n.StartsWith("LD_Forage_Deadwood"))
                {
                    var fn = go.GetOrAddComponent<ForageableNode>();
                    fn.Kind = ForageResourceKind.Deadwood;
                    fn.RefreshVisual();
                    continue;
                }
                if (key.Contains("prop_sharp_stones") || n.StartsWith("LD_Forage_SharpStones"))
                {
                    var fn = go.GetOrAddComponent<ForageableNode>();
                    fn.Kind = ForageResourceKind.SharpStones;
                    fn.RefreshVisual();
                    continue;
                }
                if (key.Contains("prop_mushrooms") || n.StartsWith("LD_Forage_Mushrooms"))
                {
                    var fn = go.GetOrAddComponent<ForageableNode>();
                    fn.Kind = ForageResourceKind.WildMushrooms;
                    fn.RefreshVisual();
                    continue;
                }
                if (key.Contains("prop_herbs") || n.StartsWith("LD_Forage_Herbs"))
                {
                    var fn = go.GetOrAddComponent<ForageableNode>();
                    fn.Kind = ForageResourceKind.MedicinalHerbs;
                    fn.RefreshVisual();
                    continue;
                }
                if (key.Contains("prop_scrap_pile") || n.StartsWith("LD_Forage_ScrapMetal") || n.StartsWith("LD_Prop_ScrapPile"))
                {
                    var oldBox = go.GetComponent<BoxCollider2D>();
                    if (oldBox != null) UnityEngine.Object.DestroyImmediate(oldBox);
                    go.layer = GameConstants.LayerDefault;
                    var triggerCol = go.GetComponent<CircleCollider2D>();
                    if (triggerCol == null) triggerCol = go.AddComponent<CircleCollider2D>();
                    triggerCol.isTrigger = true;
                    triggerCol.radius = 0.48f;
                    var fn = go.GetOrAddComponent<ForageableNode>();
                    fn.Kind = ForageResourceKind.ScrapMetal;
                    fn.RefreshVisual();
                    continue;
                }

                // Bed & Streetlamp & Hazards
                if (key.Contains("prop_bed") || n.StartsWith("LD_Bed"))
                {
                    go.GetOrAddComponent<BedRestInteractable>();
                    continue;
                }
                if (key.Contains("prop_streetlamp") || n.StartsWith("LD_Streetlamp"))
                {
                    go.GetOrAddComponent<StreetLampMarker>();
                    var lampCol = go.GetComponent<BoxCollider2D>();
                    if (lampCol != null)
                    {
                        lampCol.offset = Vector2.zero;
                        lampCol.size = new Vector2(0.42f, 0.42f);
                    }
                    continue;
                }
                if (key.Contains("broken_glass") || n.StartsWith("LD_Hazard_BrokenGlass"))
                {
                    go.GetOrAddComponent<SurfaceHazardMarker>().HazardSurface = SurfaceType.BrokenGlass;
                    continue;
                }
                if (key.Contains("tile_puddle") || n.StartsWith("LD_Hazard_Puddle"))
                {
                    go.GetOrAddComponent<SurfaceHazardMarker>().HazardSurface = SurfaceType.Puddle;
                    continue;
                }

                // Containers & Cars
                bool isContainer = go.CompareTag("Container") ||
                                   n.StartsWith("LD_Loot_") ||
                                   n.StartsWith("LD_Car_") ||
                                   n.StartsWith("AbandonedCar") ||
                                   key.Contains("prop_fridge") ||
                                   key.Contains("prop_med_cabinet") ||
                                   key.Contains("prop_shelf") ||
                                   key.Contains("prop_crate") ||
                                   key.Contains("prop_corpse");
                if (isContainer)
                {
                    go.tag = "Container";
                    if (n.StartsWith("AbandonedCar") || n.StartsWith("LD_Car_") || key.Contains("car_"))
                    {
                        var carCol = go.GetComponent<BoxCollider2D>();
                        if (carCol != null && carCol.offset.sqrMagnitude > 0.0001f)
                            carCol.offset = Vector2.zero;
                    }
                    var cont = go.GetOrAddComponent<WorldContainer>();
                    var cfg = go.GetOrAddComponent<AuthoredLootConfig>();
                    bool needsPresetInference = cont.Items.Count == 0 && cfg.Preset == LootPresetType.CustomOnly && cfg.GuaranteedItems.Count == 0;
                    if (needsPresetInference)
                    {
                        int cx = Mathf.FloorToInt(tr.position.x);
                        int cy = Mathf.FloorToInt(tr.position.y);

                        // Key progression stashes from Sector-7D landmarks
                        if (cx == 10 && cy == 11)
                        {
                            cont.ContainerTitleUk = "Схованка мешканця";
                            cfg.Preset = LootPresetType.CabinStarter;
                            cfg.SpawnLoreNote = true;
                        }
                        else if (cx == 30 && cy == 62)
                        {
                            cont.ContainerTitleUk = "Замкнений кабінет";
                            cfg.Preset = LootPresetType.CustomOnly;
                            cfg.GuaranteedItems.Add(new SimpleLootEntry("pistol", 1));
                            cfg.GuaranteedItems.Add(new SimpleLootEntry("ammo_9mm", 16));
                            cfg.GuaranteedItems.Add(new SimpleLootEntry("suture_kit", 1));
                        }
                        else if (cx == 70 && cy == 62)
                        {
                            cont.ContainerTitleUk = "Похідна сумка";
                            cfg.Preset = LootPresetType.CustomOnly;
                            cfg.GuaranteedItems.Add(new SimpleLootEntry("backpack", 1));
                            cfg.GuaranteedItems.Add(new SimpleLootEntry("sterile_bandage", 2));
                            cfg.GuaranteedItems.Add(new SimpleLootEntry("ammo_9mm", 12));
                        }
                        else if (cx == 53 && cy == 59)
                        {
                            cont.ContainerTitleUk = "Хірургічний сейф";
                            cfg.Preset = LootPresetType.SurgicalSafe;
                        }
                        else if (cx == 65 && cy == 78)
                        {
                            cont.ContainerTitleUk = "Армійський збройовий ящик";
                            cfg.Preset = LootPresetType.MilitaryArmory;
                        }
                        else if (cx == 55 && cy == 78)
                        {
                            cont.ContainerTitleUk = "Провіант блокпоста";
                            cfg.Preset = LootPresetType.MilitaryAmmoCrate;
                            cfg.SpawnLoreNote = true;
                        }
                        else if (cx == 31 && cy == 78)
                        {
                            cont.ContainerTitleUk = "Паливний резерв";
                            cfg.Preset = LootPresetType.FuelReserve;
                        }
                        else if ((cx == 54 && cy == 30) || (cx == 58 && cy == 30))
                        {
                            cont.ContainerTitleUk = "Стелаж бакалії";
                            cfg.Preset = LootPresetType.GroceryShelf;
                        }
                        else if (key.Contains("fridge")) { cont.ContainerTitleUk = "Холодильник"; cont.IsRefrigerated = true; cfg.Preset = LootPresetType.RefrigeratorPerishable; }
                        else if (key.Contains("gasstation")) { cont.ContainerTitleUk = "Стелаж автотоварів АЗС"; cfg.Preset = LootPresetType.GasStationShelf; }
                        else if (key.Contains("groceryshelf")) { cont.ContainerTitleUk = "Стелаж продуктів"; cfg.Preset = LootPresetType.GroceryShelf; }
                        else if (key.Contains("surgicalsafe")) { cont.ContainerTitleUk = "Хірургічний сейф"; cfg.Preset = LootPresetType.SurgicalSafe; }
                        else if (key.Contains("med_cabinet") || key.Contains("medcabinet")) { cont.ContainerTitleUk = "Шафа медикаментів"; cfg.Preset = LootPresetType.PharmacyMedCabinet; cfg.SpawnLoreNote = true; }
                        else if (key.Contains("fuelcrate")) { cont.ContainerTitleUk = "Паливний резерв"; cfg.Preset = LootPresetType.FuelReserve; }
                        else if (key.Contains("ammocrate")) { cont.ContainerTitleUk = "Ящик боєприпасів"; cfg.Preset = LootPresetType.MilitaryAmmoCrate; }
                        else if (key.Contains("militarycrate")) { cont.ContainerTitleUk = "Армійський ящик"; cfg.Preset = LootPresetType.MilitaryArmory; }
                        else if (key.Contains("warehousecrate") || key.Contains("prop_crate")) { cont.ContainerTitleUk = "Ящик будматеріалів"; cfg.Preset = LootPresetType.WarehouseMaterials; }
                        else if (key.Contains("corpse")) { cont.ContainerTitleUk = "Тіло загиблого"; cfg.Preset = LootPresetType.SurvivorCorpse; cfg.SpawnLoreNote = true; }
                        else if (key.Contains("car_") || key.Contains("abandonedcar")) { cont.ContainerTitleUk = "Багажник покинутого авто"; cfg.Preset = LootPresetType.AbandonedCarTrunk; }
                        else { cont.ContainerTitleUk = "Житлова шафа"; cfg.Preset = LootPresetType.ResidentialRandom; cfg.SpawnLoreNote = true; }
                    }
                }
            }
        }

        private static void ConfigureRecoveredBuildingZone(BuildingZone z, string objName, int x, int y)
        {
            if (objName.StartsWith("Building_0"))
            { z.transform.position = new Vector3(9f, 10f, 0f); z.BuildingId = 0; z.BuildingNameUk = "Лісова хатина"; z.LocationCategory = "Cabin"; z.SizeTiles = new Vector2Int(9, 8); z.RoofStyle = RoofStyleType.Shingles; z.SpawnInteriorLight = true; }
            else if (objName.StartsWith("Building_1"))
            { z.transform.position = new Vector3(16f, 51f, 0f); z.BuildingId = 1; z.BuildingNameUk = "Житловий будинок №14"; z.LocationCategory = "Residential"; z.SizeTiles = new Vector2Int(17, 14); z.RoofStyle = RoofStyleType.Shingles; z.SpawnInteriorLight = true; }
            else if (objName.StartsWith("Building_2"))
            { z.transform.position = new Vector3(50f, 50f, 0f); z.BuildingId = 2; z.BuildingNameUk = "Аптека «ФАРМА-7»"; z.LocationCategory = "Pharmacy"; z.SizeTiles = new Vector2Int(14, 11); z.RoofStyle = RoofStyleType.Concrete; z.SpawnInteriorLight = true; }
            else if (objName.StartsWith("Building_3"))
            { z.transform.position = new Vector3(50f, 24f, 0f); z.BuildingId = 3; z.BuildingNameUk = "Гастроном «ПРОДУКТИ»"; z.LocationCategory = "Store"; z.SizeTiles = new Vector2Int(16, 13); z.RoofStyle = RoofStyleType.Concrete; z.SpawnInteriorLight = true; }
            else if (objName.StartsWith("Building_4"))
            { z.transform.position = new Vector3(16f, 70f, 0f); z.BuildingId = 4; z.BuildingNameUk = "Склад будматеріалів"; z.LocationCategory = "Warehouse"; z.SizeTiles = new Vector2Int(18, 11); z.RoofStyle = RoofStyleType.Metal; z.SpawnInteriorLight = true; }
            else if (objName.StartsWith("Building_5"))
            { z.transform.position = new Vector3(67f, 50f, 0f); z.BuildingId = 5; z.BuildingNameUk = "Східний гуртожиток"; z.LocationCategory = "Residential"; z.SizeTiles = new Vector2Int(12, 14); z.RoofStyle = RoofStyleType.Shingles; z.SpawnInteriorLight = true; }
            else if (objName.StartsWith("Building_6"))
            { z.transform.position = new Vector3(53f, 70f, 0f); z.BuildingId = 6; z.BuildingNameUk = "Блокпост / Бункер «ПІВНІЧ»"; z.LocationCategory = "Checkpoint"; z.SizeTiles = new Vector2Int(16, 11); z.RoofStyle = RoofStyleType.Concrete; z.SpawnInteriorLight = true; }
            else if (objName.StartsWith("Building_7"))
            { z.transform.position = new Vector3(35f, 31f, 0f); z.BuildingId = 7; z.BuildingNameUk = "Старий сарай"; z.LocationCategory = "Warehouse"; z.SizeTiles = new Vector2Int(4, 4); z.RoofStyle = RoofStyleType.Metal; z.SpawnInteriorLight = false; }
            else if (objName.StartsWith("Building_8"))
            { z.transform.position = new Vector3(54f, 9f, 0f); z.BuildingId = 8; z.BuildingNameUk = "Південний будинок"; z.LocationCategory = "Residential"; z.SizeTiles = new Vector2Int(12, 9); z.RoofStyle = RoofStyleType.Shingles; z.SpawnInteriorLight = true; }
            else if (objName.StartsWith("Building_9"))
            { z.transform.position = new Vector3(75f, 30f, 0f); z.BuildingId = 9; z.BuildingNameUk = "АЗС «НАФТА-7»"; z.LocationCategory = "Store"; z.SizeTiles = new Vector2Int(7, 6); z.RoofStyle = RoofStyleType.Metal; z.SpawnInteriorLight = true; }
        }

        private static void SpawnBuildingCeilingLights(BuildingZone zone, BuildingInstance b, RectInt rect, int rectIndex)
        {
            Color lampColor = b.LocationCategory switch
            {
                "Pharmacy" => new Color(0.82f, 0.94f, 0.96f, 1f),
                "Store" => new Color(0.92f, 0.94f, 0.86f, 1f),
                "Checkpoint" => new Color(0.84f, 0.90f, 0.82f, 1f),
                "Warehouse" => new Color(0.96f, 0.84f, 0.62f, 1f),
                _ => new Color(1.00f, 0.86f, 0.66f, 1f) // Warm residential/cabin tungsten
            };

            var lampPositions = new List<Vector2>();
            if (rect.width >= 12 && rect.width >= rect.height)
            {
                lampPositions.Add(new Vector2(rect.xMin + rect.width * 0.30f, rect.center.y));
                lampPositions.Add(new Vector2(rect.xMin + rect.width * 0.70f, rect.center.y));
            }
            else if (rect.height >= 10)
            {
                lampPositions.Add(new Vector2(rect.center.x, rect.yMin + rect.height * 0.30f));
                lampPositions.Add(new Vector2(rect.center.x, rect.yMin + rect.height * 0.70f));
            }
            else
            {
                lampPositions.Add(rect.center);
            }

            float outerRadius = lampPositions.Count > 1
                ? Mathf.Max(rect.width, rect.height) * 0.56f
                : Mathf.Max(rect.width, rect.height) * 0.78f;
            outerRadius = Mathf.Clamp(outerRadius, 4.8f, 11.5f);

            for (int k = 0; k < lampPositions.Count; k++)
            {
                var lightGo = new GameObject($"InteriorCeilingLight2D_{rectIndex}_{k}");
                lightGo.transform.SetParent(zone.transform, false);
                lightGo.transform.position = new Vector3(lampPositions[k].x, lampPositions[k].y, 0f);
                var l2d = lightGo.AddComponent<Light2D>();
                l2d.lightType = Light2D.LightType.Point;
                l2d.color = lampColor;
                l2d.pointLightOuterRadius = outerRadius;
                l2d.pointLightInnerRadius = 1.6f;
                l2d.intensity = 0.88f;
                l2d.shadowsEnabled = true;
                l2d.shadowIntensity = 0.55f;

                var halo = ContactShadowUtility.AttachLightHalo(
                    lightGo.transform,
                    Vector2.zero,
                    outerRadius * 0.42f,
                    new Color(lampColor.r, lampColor.g, lampColor.b, 0.16f));
                if (halo != null) halo.enabled = b.LightsSwitchedOn;

                b.InteriorLights.Add(l2d);
            }
        }

        private static void SpawnBuildingLightSwitches(BuildingZone zone, BuildingInstance b, WorldGrid grid)
        {
            if (grid == null) return;

            var switchPlacements = new List<(Vector2 pos, float rotZ)>();
            var bounds = b.Bounds;
            Vector2Int[] cardinals = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };

            // Place a compact wall-mounted light switch flush on the interior wall beside each exterior door (up to 2 switches)
            for (int x = bounds.xMin; x < bounds.xMax; x++)
            {
                for (int y = bounds.yMin; y < bounds.yMax; y++)
                {
                    var cell = grid.GetCell(x, y);
                    if (cell == null || cell.BuildingId != b.Id || cell.Portal == null || cell.Portal.IsWindow)
                        continue;

                    if (!IsExteriorZoneBoundaryCell(zone, x, y))
                        continue;

                    // Find the inward direction from the exterior door into the room
                    for (int d = 0; d < cardinals.Length; d++)
                    {
                        Vector2Int inwardDir = cardinals[d];
                        int ix = x + inwardDir.x;
                        int iy = y + inwardDir.y;
                        var inward = grid.GetCell(ix, iy);
                        if (inward == null || inward.BuildingId != b.Id || inward.IsWall || inward.Portal != null)
                            continue;

                        // Mount flush on the interior face of the wall tile directly beside the doorframe
                        Vector2 perp = new Vector2(-inwardDir.y, inwardDir.x);
                        var sideA = grid.GetCell(x + (int)perp.x, y + (int)perp.y);
                        var sideB = grid.GetCell(x - (int)perp.x, y - (int)perp.y);

                        Vector2 candPos;
                        float rotZ = Mathf.Atan2(inwardDir.y, inwardDir.x) * Mathf.Rad2Deg + 90f;
                        int sideAx = x + (int)perp.x;
                        int sideAy = y + (int)perp.y;
                        int sideBx = x - (int)perp.x;
                        int sideBy = y - (int)perp.y;
                        bool sideAValid = sideA != null && sideA.IsWall &&
                                          IsInteriorOpenForSwitch(grid, sideAx + inwardDir.x, sideAy + inwardDir.y, b.Id);
                        bool sideBValid = sideB != null && sideB.IsWall &&
                                          IsInteriorOpenForSwitch(grid, sideBx + inwardDir.x, sideBy + inwardDir.y, b.Id);
                        if (sideAValid)
                        {
                            Vector2 wallCenter = new Vector2(sideAx + 0.5f, sideAy + 0.5f);
                            candPos = wallCenter + (Vector2)inwardDir * 0.56f - perp * 0.14f;
                        }
                        else if (sideBValid)
                        {
                            Vector2 wallCenter = new Vector2(sideBx + 0.5f, sideBy + 0.5f);
                            candPos = wallCenter + (Vector2)inwardDir * 0.56f + perp * 0.14f;
                        }
                        else
                        {
                            // Fallback if no unobstructed adjacent wall tile: mount on the inward edge of the door tile
                            candPos = new Vector2(x + 0.5f, y + 0.5f) + (Vector2)inwardDir * 0.56f;
                        }

                        bool tooClose = false;
                        for (int s = 0; s < switchPlacements.Count; s++)
                        {
                            if (Vector2.Distance(switchPlacements[s].pos, candPos) < 4.5f)
                            {
                                tooClose = true;
                                break;
                            }
                        }
                        if (!tooClose)
                            switchPlacements.Add((candPos, rotZ));
                        break;
                    }
                }
            }

            // Fallback: if no exterior door was detected, place one switch on an interior wall edge
            if (switchPlacements.Count == 0)
            {
                for (int x = bounds.xMin + 1; x < bounds.xMax - 1 && switchPlacements.Count == 0; x++)
                {
                    for (int y = bounds.yMin + 1; y < bounds.yMax - 1 && switchPlacements.Count == 0; y++)
                    {
                        var cell = grid.GetCell(x, y);
                        if (cell != null && cell.BuildingId == b.Id && !cell.IsWall && cell.Portal == null)
                            switchPlacements.Add((new Vector2(x + 0.5f, y + 0.94f), 0f));
                    }
                }
            }

            for (int i = 0; i < Mathf.Min(2, switchPlacements.Count); i++)
            {
                var swGo = new GameObject($"LightSwitch_{b.Id}_{i}");
                swGo.transform.SetParent(zone.transform, false);
                swGo.transform.position = new Vector3(switchPlacements[i].pos.x, switchPlacements[i].pos.y, 0f);
                swGo.transform.rotation = Quaternion.Euler(0f, 0f, switchPlacements[i].rotZ);
                var sw = swGo.AddComponent<LightSwitchInteractable>();
                sw.Initialize(b.Id, b.NameUk, b.LightsSwitchedOn);
                b.LightSwitches.Add(sw);
            }
        }

        private static bool IsInteriorOpenForSwitch(WorldGrid grid, int x, int y, int buildingId)
        {
            var cell = grid.GetCell(x, y);
            return cell != null && cell.BuildingId == buildingId && !cell.IsWall;
        }

        private static bool IsExteriorZoneBoundaryCell(BuildingZone zone, int x, int y)
        {
            return !zone.ContainsCell(x + 1, y) ||
                   !zone.ContainsCell(x - 1, y) ||
                   !zone.ContainsCell(x, y + 1) ||
                   !zone.ContainsCell(x, y - 1);
        }

        public static int FindNearestBuildingWithinDistance(IReadOnlyList<BuildingInstance> buildings, Vector2 worldPos, float maxTileGap)
        {
            int bestId = -1;
            float bestDist = maxTileGap;
            for (int i = 0; i < buildings.Count; i++)
            {
                var b = buildings[i];
                float dx = Mathf.Max(b.Bounds.xMin - worldPos.x, 0f, worldPos.x - b.Bounds.xMax);
                float dy = Mathf.Max(b.Bounds.yMin - worldPos.y, 0f, worldPos.y - b.Bounds.yMax);
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                if (dist <= bestDist)
                {
                    bestDist = dist;
                    bestId = b.Id;
                }
            }
            return bestId;
        }

        private static BuildingInstance FindBuildingById(IReadOnlyList<BuildingInstance> buildings, int id)
        {
            for (int i = 0; i < buildings.Count; i++)
            {
                if (buildings[i].Id == id) return buildings[i];
            }
            return null;
        }

        private static string ResolveBuildingCategory(IReadOnlyList<BuildingInstance> buildings, int id)
        {
            var b = FindBuildingById(buildings, id);
            return b != null ? b.LocationCategory : "Residential";
        }

        private static Tilemap FindTilemap(Transform root, string name)
        {
            var maps = root.GetComponentsInChildren<Tilemap>(true);
            for (int i = 0; i < maps.Length; i++)
            {
                if (maps[i].gameObject.name == name)
                    return maps[i];
            }
            return null;
        }

        private static void EnsureLitTilemapMaterial(Tilemap map)
        {
            if (map == null) return;
            var tr = map.GetComponent<TilemapRenderer>();
            if (tr == null) return;
            var litShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (litShader != null)
                tr.sharedMaterial = new Material(litShader);
        }

        private static void ExpandBoundsForTilemap(Tilemap map, ref int width, ref int height)
        {
            if (map == null) return;
            map.CompressBounds();
            var b = map.cellBounds;
            if (b.size.x > 0 && b.xMax > width) width = b.xMax;
            if (b.size.y > 0 && b.yMax > height) height = b.yMax;
        }

        private static string GetTileKey(TileBase tileBase)
        {
            if (tileBase == null) return string.Empty;
            if (tileBase is Tile t && t.sprite != null && !string.IsNullOrEmpty(t.sprite.name))
                return (tileBase.name + "_" + t.sprite.name).ToLowerInvariant();
            return tileBase.name.ToLowerInvariant();
        }

        public static SurfaceType ClassifyTileSurface(string key, SurfaceType fallback)
        {
            if (string.IsNullOrEmpty(key)) return fallback;
            if (key.Contains("water_")) return SurfaceType.Water;
            if (key.Contains("wood_bridge")) return SurfaceType.WoodFloor;
            if (key.Contains("sand_bank")) return SurfaceType.Dirt;
            if (key.Contains("broken_glass")) return SurfaceType.BrokenGlass;
            if (key.Contains("puddle")) return SurfaceType.Puddle;
            if (key.Contains("creaky")) return SurfaceType.CreakyWood;
            if (key.Contains("pharmacy")) return SurfaceType.CeramicTile;
            if (key.Contains("bunker")) return SurfaceType.MetalGrate;
            if (key.Contains("wood_floor")) return SurfaceType.WoodFloor;
            if (key.Contains("sidewalk") || key.Contains("store_floor") || key.Contains("concrete")) return SurfaceType.Concrete;
            if (key.Contains("asphalt") || key.Contains("road")) return SurfaceType.Asphalt;
            if (key.Contains("dirt")) return SurfaceType.Dirt;
            if (key.Contains("grass")) return SurfaceType.Grass;
            return fallback;
        }

        private static void EnsureAllCraftingBlueprintsExistOnMap(List<WorldContainer> containers, System.Random rng)
        {
            if (containers == null || containers.Count == 0) return;

            var existingBps = new HashSet<string>();
            for (int i = 0; i < containers.Count; i++)
            {
                var c = containers[i];
                if (c == null) continue;
                for (int k = 0; k < c.Items.Count; k++)
                {
                    var it = c.Items[k];
                    if (it != null && it.ItemId == "recipe_note" && !string.IsNullOrEmpty(it.CustomNoteId))
                        existingBps.Add(it.CustomNoteId);
                }
            }

            var allBps = CraftingSystem.Blueprints;
            for (int b = 0; b < allBps.Count; b++)
            {
                string bpId = allBps[b].BlueprintId;
                if (existingBps.Contains(bpId)) continue;

                // Pick a thematically matching container first; fall back to any container
                var candidates = new List<WorldContainer>();
                for (int i = 0; i < containers.Count; i++)
                {
                    var c = containers[i];
                    if (c == null) continue;
                    var cfg = c.GetComponent<AuthoredLootConfig>();
                    LootPresetType preset = cfg != null ? cfg.Preset : LootPresetType.CustomOnly;

                    bool match = bpId switch
                    {
                        CraftingSystem.BpFieldMed => preset == LootPresetType.PharmacyMedCabinet || preset == LootPresetType.SurgicalSafe,
                        CraftingSystem.BpSmithing => preset == LootPresetType.WarehouseMaterials || preset == LootPresetType.GasStationShelf || preset == LootPresetType.FuelReserve,
                        CraftingSystem.BpDefense => preset == LootPresetType.MilitaryArmory || preset == LootPresetType.MilitaryAmmoCrate || preset == LootPresetType.WarehouseMaterials,
                        CraftingSystem.BpFishing => preset == LootPresetType.ResidentialRandom || preset == LootPresetType.GroceryShelf || preset == LootPresetType.GasStationShelf,
                        CraftingSystem.BpSpear => preset == LootPresetType.ResidentialRandom || preset == LootPresetType.SurvivorCorpse || preset == LootPresetType.WarehouseMaterials,
                        _ => preset == LootPresetType.CabinStarter || preset == LootPresetType.ResidentialRandom || preset == LootPresetType.SurvivorCorpse
                    };
                    if (match) candidates.Add(c);
                }

                var targetList = candidates.Count > 0 ? candidates : containers;
                var chosen = targetList[rng.Next(targetList.Count)];
                var noteItem = ItemInstance.Create("recipe_note", 1, bpId);
                if (chosen != null && noteItem != null)
                {
                    chosen.Items.Add(noteItem);
                    existingBps.Add(bpId);
                }
            }
        }
    }
}
