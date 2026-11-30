using System.Collections.Generic;
using LastBlock.Core;
using LastBlock.Inventory;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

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
        public WorldStation LocalGenerator;
    }

    /// <summary>
    /// Generates 'Sector-7D: LAST BLOCK' on 32x32 Unity Tilemaps with buildings, chokepoints,
    /// roof cutaways, dynamic 2D shadow casters, procedural interior loot, stations, and hazards.
    /// </summary>
    public class CityGenerator : MonoBehaviour
    {
        public WorldGrid GridData { get; private set; }
        public Vector2 PlayerSpawnPosition { get; private set; }

        private readonly List<BuildingInstance> _buildings = new List<BuildingInstance>();
        private readonly List<WorldContainer> _containers = new List<WorldContainer>();
        private readonly List<WorldStation> _stations = new List<WorldStation>();
        private readonly List<Vector2> _zombieSpawnPoints = new List<Vector2>();

        public IReadOnlyList<BuildingInstance> Buildings => _buildings;
        public IReadOnlyList<WorldContainer> Containers => _containers;
        public IReadOnlyList<WorldStation> Stations => _stations;
        public IReadOnlyList<Vector2> ZombieSpawnPoints => _zombieSpawnPoints;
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

        private readonly List<Light2D> _streetLights = new List<Light2D>();
        private Transform _worldRoot;
        private Tilemap _groundMap;
        private Tilemap _floorMap;
        private Tilemap _wallsMap;
        private System.Random _rng;

        public void GenerateSector(int seed)
        {
            ClearExistingSector();
            _rng = new System.Random(seed);
            int w = GameConstants.DefaultCityWidth;
            int h = GameConstants.DefaultCityHeight;
            GridData = new WorldGrid(w, h);

            CreateTilemapHierarchy();
            PaintTerrainAndRoads(w, h);

            // Build the 7 distinct architectural structures of Sector-7D
            BuildStarterCabin();           // ID 0: Safe Forest Cabin (SW)
            BuildApartmentHouse();         // ID 1: Multi-room Chokepoint House (NW)
            BuildPharmacy();               // ID 2: Pharmacy 'Фарма-7' with broken glass (NE)
            BuildGroceryStore();           // ID 3: Grocery Store 'Продукти' (SE)
            BuildWarehouse();              // ID 4: Industrial Warehouse & Generator (NW North)
            BuildEastTenement();           // ID 5: East Dormitory & Narrow Alley (E)
            BuildMilitaryBunker();         // ID 6: Fortified Checkpoint & Bunker (NE North)

            ScatterStreetPropsCarsAndTrees(w, h);
            BuildPerimeterBoundary(w, h);
            OrientPortalsToWalls();

            PlayerSpawnPosition = new Vector2(13.5f, 13.5f); // Inside Starter Cabin yard/doorway
        }

        public void ClearExistingSector()
        {
            _buildings.Clear();
            _containers.Clear();
            _stations.Clear();
            _zombieSpawnPoints.Clear();
            _streetLights.Clear();

            // Also remove any edit-mode preview root that was saved into the scene
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var child = transform.GetChild(i);
                if (child.name == "Sector7D_WorldRoot" && child != _worldRoot)
                {
                    if (Application.isPlaying) Destroy(child.gameObject);
                    else DestroyImmediate(child.gameObject);
                }
            }

            if (_worldRoot != null)
            {
                if (Application.isPlaying) Destroy(_worldRoot.gameObject);
                else DestroyImmediate(_worldRoot.gameObject);
            }
            _worldRoot = null;
            RuntimeRoot = null;
        }

        /// <summary>
        /// Rotates door/window sprites 90° when they sit inside a vertical wall run (walls above/below).
        /// </summary>
        private void OrientPortalsToWalls()
        {
            for (int x = 0; x < GridData.Width; x++)
            {
                for (int y = 0; y < GridData.Height; y++)
                {
                    var cell = GridData.GetCell(x, y);
                    if (cell?.Portal == null) continue;
                    var up = GridData.GetCell(x, y + 1);
                    var down = GridData.GetCell(x, y - 1);
                    bool verticalWall = (up != null && up.IsWall) || (down != null && down.IsWall);
                    var left = GridData.GetCell(x - 1, y);
                    var right = GridData.GetCell(x + 1, y);
                    bool horizontalWall = (left != null && left.IsWall) || (right != null && right.IsWall);
                    if (verticalWall && !horizontalWall)
                        cell.Portal.transform.rotation = Quaternion.Euler(0f, 0f, 90f);
                }
            }
        }

        private void CreateTilemapHierarchy()
        {
            var rootGo = new GameObject("Sector7D_WorldRoot");
            rootGo.transform.SetParent(transform, false);
            _worldRoot = rootGo.transform;

            var debrisGo = new GameObject("RuntimeDebris");
            debrisGo.transform.SetParent(_worldRoot, false);
            RuntimeRoot = debrisGo.transform;

            var gridGo = new GameObject("TilemapGrid_32x32");
            gridGo.transform.SetParent(_worldRoot, false);
            var grid = gridGo.AddComponent<Grid>();
            grid.cellSize = new Vector3(1f, 1f, 0f);

            _groundMap = CreateTilemapLayer(gridGo.transform, "GroundTilemap", GameConstants.SortGround, 0, false);
            _floorMap = CreateTilemapLayer(gridGo.transform, "FloorTilemap", GameConstants.SortFloor, 0, false);
            _wallsMap = CreateTilemapLayer(gridGo.transform, "WallsTilemap", GameConstants.SortEntities, 0, true);
        }

        private Tilemap CreateTilemapLayer(Transform parent, string name, string sortingLayer, int order, bool withCollider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tm = go.AddComponent<Tilemap>();
            var tr = go.AddComponent<TilemapRenderer>();
            tr.sortingLayerName = sortingLayer;
            tr.sortingOrder = order;
            if (sortingLayer == GameConstants.SortEntities)
                tr.mode = TilemapRenderer.Mode.Individual;

            // Ensure URP 2D Sprite-Lit-Default material is active so dynamic flashlight, muzzle & normal maps illuminate tiles!
            var litShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (litShader != null)
                tr.sharedMaterial = new Material(litShader);

            if (withCollider)
            {
                go.layer = GameConstants.LayerObstacles;
                var rb = go.AddComponent<Rigidbody2D>();
                rb.bodyType = RigidbodyType2D.Static;
                var col = go.AddComponent<TilemapCollider2D>();
                var comp = go.AddComponent<CompositeCollider2D>();
                comp.geometryType = CompositeCollider2D.GeometryType.Polygons;
                col.compositeOperation = Collider2D.CompositeOperation.Merge;
            }
            return tm;
        }

        private void PaintTerrainAndRoads(int w, int h)
        {
            Tile[] grassTiles =
            {
                SpriteRegistry.GetTile("Tiles/tile_grass"),
                SpriteRegistry.GetTile("Tiles/tile_grass_2"),
                SpriteRegistry.GetTile("Tiles/tile_grass_3"),
                SpriteRegistry.GetTile("Tiles/tile_grass_flowers")
            };
            Tile[] dirtTiles =
            {
                SpriteRegistry.GetTile("Tiles/tile_dirt"),
                SpriteRegistry.GetTile("Tiles/tile_dirt_2")
            };
            Tile[] asphaltTiles =
            {
                SpriteRegistry.GetTile("Tiles/tile_asphalt"),
                SpriteRegistry.GetTile("Tiles/tile_asphalt_2"),
                SpriteRegistry.GetTile("Tiles/tile_asphalt_cracked")
            };
            Tile roadLineTile = SpriteRegistry.GetTile("Tiles/tile_road_line");
            Tile crosswalkTile = SpriteRegistry.GetTile("Tiles/tile_road_crosswalk");
            Tile sidewalkTile = SpriteRegistry.GetTile("Tiles/tile_sidewalk");
            Tile sidewalkCrackedTile = SpriteRegistry.GetTile("Tiles/tile_sidewalk_cracked");

            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++)
                {
                    var cell = GridData.GetCell(x, y);
                    bool isHorizRoad = y >= 41 && y <= 46;
                    bool isVertRoad = x >= 42 && x <= 46 && y >= 18;
                    bool isHorizSidewalk = (y == 40 || y == 47);
                    bool isVertSidewalk = (x == 41 || x == 47) && y >= 18 && !isHorizRoad;

                    if (isHorizRoad || isVertRoad)
                    {
                        cell.Surface = SurfaceType.Asphalt;
                        bool isCrosswalk = (isHorizRoad && (x == 39 || x == 40 || x == 48 || x == 49)) ||
                                           (isVertRoad && (y == 39 || y == 40 || y == 48 || y == 49));
                        bool centerStripe = !isCrosswalk && (
                            (isHorizRoad && y == 43 && x % 3 != 0 && !isVertRoad) ||
                            (isVertRoad && x == 44 && y % 3 != 0 && !isHorizRoad));

                        if (isCrosswalk)
                        {
                            _groundMap.SetTile(new Vector3Int(x, y, 0), crosswalkTile);
                        }
                        else if (centerStripe)
                        {
                            _groundMap.SetTile(new Vector3Int(x, y, 0), roadLineTile);
                        }
                        else
                        {
                            double r = _rng.NextDouble();
                            Tile chosenAsphalt = r < 0.62 ? asphaltTiles[0] : (r < 0.86 ? asphaltTiles[1] : asphaltTiles[2]);
                            _groundMap.SetTile(new Vector3Int(x, y, 0), chosenAsphalt);
                        }
                    }
                    else if (isHorizSidewalk || isVertSidewalk)
                    {
                        cell.Surface = SurfaceType.Concrete;
                        Tile sw = _rng.NextDouble() < 0.28 ? sidewalkCrackedTile : sidewalkTile;
                        _groundMap.SetTile(new Vector3Int(x, y, 0), sw);
                    }
                    else
                    {
                        // Dirt path leading from Starter Cabin to main crossroad + campfire clearing (no isolated 1x1 squares!)
                        bool cabinDirtPath = (x >= 13 && x <= 14 && y >= 8 && y < 40) ||
                                             (y >= 18 && y <= 19 && x >= 14 && x <= 41) ||
                                             (Vector2.Distance(new Vector2(x, y), new Vector2(16f, 8f)) <= 2.3f) ||
                                             (x >= 56 && x <= 58 && y >= 66 && y <= 70);
                        if (cabinDirtPath)
                        {
                            cell.Surface = SurfaceType.Dirt;
                            Tile dt = _rng.NextDouble() < 0.45 ? dirtTiles[1] : dirtTiles[0];
                            _groundMap.SetTile(new Vector3Int(x, y, 0), dt);
                        }
                        else
                        {
                            cell.Surface = SurfaceType.Grass;
                            double gr = _rng.NextDouble();
                            Tile gt = gr < 0.46 ? grassTiles[0]
                                : gr < 0.76 ? grassTiles[1]
                                : gr < 0.91 ? grassTiles[2]
                                : grassTiles[3];
                            _groundMap.SetTile(new Vector3Int(x, y, 0), gt);
                        }
                    }
                }
            }
        }

        // --- ARCHITECTURAL BUILDINGS ---

        private void BuildStarterCabin()
        {
            var rect = new RectInt(9, 10, 9, 8);
            var b = CreateBuildingShell(0, "Лісова хатина", "Cabin", rect,
                "Tiles/wall_wood", "Tiles/tile_wood_floor", "Tiles/roof_shingles");

            PlaceDoor(13, 10, false); // South entrance
            PlaceWindow(9, 14);
            PlaceWindow(17, 14);
            PlaceWindow(13, 17);

            var bedGo = SpawnProp("World/prop_bed", 10, 16, true);
            bedGo.AddComponent<BedRestInteractable>();
            SpawnFloorDecal("World/decal_rug", 13.5f, 13.5f, 0f);
            SpawnProp("World/prop_table_wood", 15, 12, true);
            SpawnProp("World/prop_chair", 14, 12, false);
            SpawnStation(StationKind.WaterSink, "Умивальник хатини", "World/prop_sink", 16, 16, false, b.Id);
            SpawnContainer("Схованка мешканця", "World/prop_crate", 10, 11, false, b.Id, new[]
            {
                ItemInstance.Create("wood_plank", 3),
                ItemInstance.Create("nails", 8),
                ItemInstance.Create("dirty_rag", 2),
                ItemInstance.Create("lore_note", 1, ItemDatabase.GetRandomNoteForLocation("Cabin", _rng).id)
            });

            // Outdoor campfire & rain barrel in yard
            SpawnStation(StationKind.Campfire, "Таборове вогнище", "World/prop_campfire_on", 16, 8, true, -1);
            SpawnStation(StationKind.RainBarrel, "Бочка дощової води", "World/prop_rain_barrel", 8, 10, false, -1);
        }

        private void BuildApartmentHouse()
        {
            // Multi-room residential house with 1-tile central chokepoint corridor (Lab 1 Slide 7!)
            var rect = new RectInt(16, 51, 17, 14);
            var b = CreateBuildingShell(1, "Житловий будинок №14", "Residential", rect,
                "Tiles/wall_brick", "Tiles/tile_wood_floor", "Tiles/roof_shingles");

            // Central 1-tile chokepoint corridor at x = 24 (walls at x = 23 and x = 25 with room doors!)
            for (int y = 52; y <= 63; y++)
            {
                if (y == 57) continue; // Cross hall opening
                SetInteriorWall(23, y, "Tiles/wall_wood");
                SetInteriorWall(25, y, "Tiles/wall_wood");
            }
            for (int x = 17; x <= 31; x++)
            {
                if (x >= 23 && x <= 25) continue;
                SetInteriorWall(x, 57, "Tiles/wall_wood");
            }

            // Creaky floorboards in narrow hallway!
            for (int y = 52; y <= 63; y++)
                SetCreakyFloor(24, y);

            // Exterior entrances & windows
            PlaceDoor(24, 51, false); // Front choke door
            PlaceDoor(24, 64, false); // Back door
            PlaceWindow(19, 51);
            PlaceWindow(29, 51);
            PlaceWindow(16, 55);
            PlaceWindow(16, 61);
            PlaceWindow(32, 55);
            PlaceWindow(32, 61);

            // Interior room doors
            PlaceDoor(23, 54, false);
            PlaceDoor(23, 60, false);
            PlaceDoor(25, 54, false);
            PlaceDoor(25, 60, true); // Locked upstairs/study room!

            // Furnishings & loot
            var aptBed = SpawnProp("World/prop_bed", 18, 62, true);
            aptBed.AddComponent<BedRestInteractable>();
            SpawnFloorDecal("World/decal_rug", 28.5f, 54.0f, 0f);
            SpawnProp("World/prop_table_wood", 20, 53, true);
            SpawnProp("World/prop_chair", 19, 53, false);
            SpawnProp("World/prop_table_wood", 28, 62, true);
            SpawnStation(StationKind.WaterSink, "Кухонна мийка", "World/prop_sink", 18, 55, false, b.Id);
            SpawnContainer("Кухонний холодильник", "World/prop_fridge", 20, 55, true, b.Id, new[]
            {
                ItemInstance.Create("fresh_meat", 2),
                ItemInstance.Create("clean_water", 1)
            });
            SpawnContainer("Шафа спальні", "World/prop_shelf", 18, 59, false, b.Id, new[]
            {
                ItemInstance.Create("clothing", 2),
                ItemInstance.Create("painkillers", 1),
                ItemInstance.Create("battery", 1),
                ItemInstance.Create("lore_note", 1, ItemDatabase.GetRandomNoteForLocation("Residential", _rng).id)
            });
            SpawnContainer("Замкнений кабінет", "World/prop_crate", 30, 62, false, b.Id, new[]
            {
                ItemInstance.Create("pistol", 1),
                ItemInstance.Create("ammo_9mm", 18),
                ItemInstance.Create("suture_kit", 1),
                ItemInstance.Create("duct_tape", 2)
            });

            _zombieSpawnPoints.Add(new Vector2(20.5f, 53.5f));
            _zombieSpawnPoints.Add(new Vector2(28.5f, 54.5f));
        }

        private void BuildPharmacy()
        {
            var rect = new RectInt(50, 50, 14, 11);
            var b = CreateBuildingShell(2, "Аптека «ФАРМА-7»", "Pharmacy", rect,
                "Tiles/wall_brick", "Tiles/tile_pharmacy_floor", "Tiles/roof_concrete");

            // Back storage partition wall with locked security door
            for (int x = 51; x <= 62; x++)
                SetInteriorWall(x, 57, "Tiles/wall_concrete");
            PlaceDoor(57, 57, true); // Locked surgical storage!

            PlaceDoor(55, 50, false);
            PlaceWindow(52, 50, brokenStart: true);
            PlaceWindow(59, 50, brokenStart: true);
            PlaceWindow(63, 54);

            // Scatter broken glass shards near shattered pharmacy front windows!
            ScatterBrokenGlassPatch(52, 49);
            ScatterBrokenGlassPatch(52, 51);
            ScatterBrokenGlassPatch(59, 51);

            SpawnContainer("Вітрина медикаментів", "World/prop_med_cabinet", 52, 55, false, b.Id, new[]
            {
                ItemInstance.Create("sterile_bandage", 3),
                ItemInstance.Create("antiseptic", 2),
                ItemInstance.Create("painkillers", 2),
                ItemInstance.Create("lore_note", 1, ItemDatabase.GetRandomNoteForLocation("Pharmacy", _rng).id)
            });
            SpawnContainer("Хірургічний сейф", "World/prop_med_cabinet", 53, 59, false, b.Id, new[]
            {
                ItemInstance.Create("suture_kit", 2),
                ItemInstance.Create("antibiotics", 2),
                ItemInstance.Create("splint", 2),
                ItemInstance.Create("medkit", 1)
            });
            SpawnStation(StationKind.WaterSink, "Лабораторний кран", "World/prop_sink", 61, 59, false, b.Id);

            _zombieSpawnPoints.Add(new Vector2(56.5f, 53.5f));
            _zombieSpawnPoints.Add(new Vector2(60.5f, 58.5f));
        }

        private void BuildGroceryStore()
        {
            var rect = new RectInt(50, 24, 16, 13);
            var b = CreateBuildingShell(3, "Гастроном «ПРОДУКТИ»", "Store", rect,
                "Tiles/wall_brick", "Tiles/tile_store_floor", "Tiles/roof_concrete");

            PlaceDoor(54, 36, false); // North street entrance
            PlaceDoor(62, 24, false); // South delivery exit
            PlaceWindow(52, 36, brokenStart: true);
            PlaceWindow(58, 36);
            PlaceWindow(50, 30);

            ScatterBrokenGlassPatch(52, 35);

            // Narrow shopping aisle shelves creating tactical chokepoints
            SpawnContainer("Стелаж бакалії №1", "World/prop_shelf", 54, 30, false, b.Id, new[]
            {
                ItemInstance.Create("canned_food", 2),
                ItemInstance.Create("clean_water", 2),
                ItemInstance.Create("lore_note", 1, ItemDatabase.GetRandomNoteForLocation("Store", _rng).id)
            });
            SpawnContainer("Стелаж бакалії №2", "World/prop_shelf", 58, 30, false, b.Id, new[]
            {
                ItemInstance.Create("canned_food", 2),
                ItemInstance.Create("battery", 2),
                ItemInstance.Create("duct_tape", 1)
            });
            SpawnContainer("Промисловий холодильник", "World/prop_fridge", 63, 33, true, b.Id, new[]
            {
                ItemInstance.Create("fresh_meat", 3),
                ItemInstance.Create("clean_water", 1)
            });
            SpawnContainer("Ящик підсобки", "World/prop_crate", 63, 26, false, b.Id, new[]
            {
                ItemInstance.Create("crowbar", 1),
                ItemInstance.Create("wood_plank", 2),
                ItemInstance.Create("nails", 6)
            });

            _zombieSpawnPoints.Add(new Vector2(56.5f, 28.5f));
            _zombieSpawnPoints.Add(new Vector2(61.5f, 32.5f));
        }

        private void BuildWarehouse()
        {
            var rect = new RectInt(16, 70, 18, 11);
            var b = CreateBuildingShell(4, "Склад будматеріалів", "Warehouse", rect,
                "Tiles/wall_concrete", "Tiles/tile_sidewalk", "Tiles/roof_metal");

            PlaceDoor(24, 70, false);
            PlaceDoor(33, 75, false);
            PlaceWindow(19, 70);
            PlaceWindow(29, 70);

            SpawnContainer("Палета пиломатеріалів", "World/prop_crate", 18, 78, false, b.Id, new[]
            {
                ItemInstance.Create("wood_plank", 6),
                ItemInstance.Create("nails", 12),
                ItemInstance.Create("axe", 1)
            });
            SpawnContainer("Інструментальний стелаж", "World/prop_shelf", 24, 78, false, b.Id, new[]
            {
                ItemInstance.Create("crowbar", 1),
                ItemInstance.Create("scrap_metal", 5),
                ItemInstance.Create("duct_tape", 3),
                ItemInstance.Create("lore_note", 1, ItemDatabase.GetRandomNoteForLocation("Warehouse", _rng).id)
            });
            SpawnContainer("Паливний резерв", "World/prop_crate", 31, 78, false, b.Id, new[]
            {
                ItemInstance.Create("fuel_can", 2),
                ItemInstance.Create("battery", 2)
            });

            // Outdoor backup generator linked to Pharmacy / Warehouse power!
            var gen = SpawnStation(StationKind.PortableGenerator, "Резервний дизель-генератор", "World/prop_generator", 49, 58, false, 2);
            if (_buildings.Count > 2) _buildings[2].LocalGenerator = gen;

            _zombieSpawnPoints.Add(new Vector2(22.5f, 74.5f));
            _zombieSpawnPoints.Add(new Vector2(29.5f, 74.5f));
        }

        private void BuildEastTenement()
        {
            // Separated from Pharmacy (x=63) by a tense 3-tile narrow alley (x=64..66)!
            var rect = new RectInt(67, 50, 12, 14);
            var b = CreateBuildingShell(5, "Східний гуртожиток", "Residential", rect,
                "Tiles/wall_brick", "Tiles/tile_wood_floor", "Tiles/roof_shingles");

            for (int x = 68; x <= 77; x++)
                if (x != 72) SetInteriorWall(x, 57, "Tiles/wall_wood");

            PlaceDoor(67, 54, false); // Opens right into the narrow alley!
            PlaceDoor(73, 50, false);
            PlaceWindow(67, 60);
            PlaceWindow(78, 54);
            PlaceWindow(78, 60);

            var tenBed = SpawnProp("World/prop_bed", 76, 62, true);
            tenBed.AddComponent<BedRestInteractable>();
            SpawnFloorDecal("World/decal_rug", 73.0f, 53.5f, 0f);
            SpawnProp("World/prop_table_wood", 75, 53, true);
            SpawnProp("World/prop_chair", 74, 53, false);
            SpawnContainer("Похідна сумка", "World/prop_crate", 70, 62, false, b.Id, new[]
            {
                ItemInstance.Create("backpack", 1),
                ItemInstance.Create("ammo_9mm", 16),
                ItemInstance.Create("sterile_bandage", 2),
                ItemInstance.Create("clothing", 1)
            });
            SpawnStation(StationKind.RainBarrel, "Водозбірник гуртожитку", "World/prop_rain_barrel", 66, 63, false, -1);

            _zombieSpawnPoints.Add(new Vector2(65.5f, 56.5f)); // Alley ambush!
            _zombieSpawnPoints.Add(new Vector2(73.5f, 59.5f));
        }

        private void BuildMilitaryBunker()
        {
            var rect = new RectInt(53, 70, 16, 11);
            var b = CreateBuildingShell(6, "Блокпост / Бункер «ПІВНІЧ»", "Checkpoint", rect,
                "Tiles/wall_concrete", "Tiles/tile_bunker_floor", "Tiles/roof_concrete");

            for (int y = 71; y <= 79; y++)
                SetInteriorWall(61, y, "Tiles/wall_concrete");
            PlaceDoor(61, 75, true); // Locked military armory!
            PlaceDoor(57, 70, false);
            PlaceWindow(55, 70);

            // Fortified military sandbag defensive line & fuel drums outside checkpoint entrance
            SpawnProp("World/prop_sandbags", 54, 68, true);
            SpawnProp("World/prop_sandbags", 55, 68, true);
            SpawnProp("World/prop_sandbags", 59, 68, true);
            SpawnProp("World/prop_sandbags", 60, 68, true);
            SpawnProp("World/prop_barrel_rust", 62, 68, true);

            SpawnContainer("Армійський збройовий ящик", "World/prop_crate", 65, 78, false, b.Id, new[]
            {
                ItemInstance.Create("shotgun", 1),
                ItemInstance.Create("ammo_shells", 16),
                ItemInstance.Create("rifle", 1),
                ItemInstance.Create("ammo_rifle", 36),
                ItemInstance.Create("medkit", 1)
            });
            SpawnContainer("Провіант блокпоста", "World/prop_shelf", 55, 78, false, b.Id, new[]
            {
                ItemInstance.Create("mre", 2),
                ItemInstance.Create("antibiotics", 1),
                ItemInstance.Create("suture_kit", 1),
                ItemInstance.Create("lore_note", 1, ItemDatabase.GetRandomNoteForLocation("Checkpoint", _rng).id)
            });

            _zombieSpawnPoints.Add(new Vector2(57.5f, 74.5f));
            _zombieSpawnPoints.Add(new Vector2(64.5f, 74.5f));
            _zombieSpawnPoints.Add(new Vector2(58.5f, 68.5f));
        }

        // --- BUILDING & PROP HELPERS ---

        private BuildingInstance CreateBuildingShell(
            int id, string nameUk, string category, RectInt rect,
            string wallSpritePath, string floorSpritePath, string roofSpritePath)
        {
            var b = new BuildingInstance
            {
                Id = id,
                NameUk = nameUk,
                LocationCategory = category,
                Bounds = rect
            };

            var bGo = new GameObject($"Building_{id}_{nameUk}");
            bGo.transform.SetParent(_worldRoot, false);
            var roofCtrl = bGo.AddComponent<RoofCutawayController>();
            roofCtrl.BuildingId = id;
            roofCtrl.BuildingNameUk = nameUk;
            b.RoofController = roofCtrl;

            Tile wallTile = SpriteRegistry.GetTile(wallSpritePath, Tile.ColliderType.Grid);
            Tile floorTile = SpriteRegistry.GetTile(floorSpritePath, Tile.ColliderType.None);
            Sprite roofSprite = SpriteRegistry.GetSprite(roofSpritePath);

            for (int x = rect.xMin; x < rect.xMax; x++)
            {
                for (int y = rect.yMin; y < rect.yMax; y++)
                {
                    bool isPerimeter = x == rect.xMin || x == rect.xMax - 1 || y == rect.yMin || y == rect.yMax - 1;
                    var cell = GridData.GetCell(x, y);
                    cell.BuildingId = id;
                    cell.Surface = floorSpritePath.Contains("pharmacy") ? SurfaceType.CeramicTile
                        : floorSpritePath.Contains("bunker") ? SurfaceType.MetalGrate
                        : floorSpritePath.Contains("wood") ? SurfaceType.WoodFloor
                        : SurfaceType.Concrete;

                    _floorMap.SetTile(new Vector3Int(x, y, 0), floorTile);

                    if (isPerimeter)
                    {
                        cell.IsWall = true;
                        cell.BlocksVision = true;
                        _wallsMap.SetTile(new Vector3Int(x, y, 0), wallTile);
                        CreateWallShadowBlock(bGo.transform, x, y);
                    }

                    // Roof tile overhead (fades to alpha = 0 on player entry)
                    var rGo = new GameObject($"Roof_{x}_{y}");
                    rGo.transform.SetParent(bGo.transform, false);
                    rGo.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
                    var rSr = rGo.AddComponent<SpriteRenderer>();
                    rSr.sprite = roofSprite;
                    rSr.sortingLayerName = GameConstants.SortRoof;
                    rSr.sortingOrder = 10;
                    roofCtrl.RegisterRoofTileRenderer(rSr);
                }
            }

            // Interior ceiling Light2D (powered until City Power Grid Shutoff on Day 4!)
            var lightGo = new GameObject("InteriorCeilingLight2D");
            lightGo.transform.SetParent(bGo.transform, false);
            lightGo.transform.position = new Vector3(rect.center.x, rect.center.y, 0f);
            var l2d = lightGo.AddComponent<Light2D>();
            l2d.lightType = Light2D.LightType.Point;
            l2d.color = new Color(0.86f, 0.88f, 0.76f, 1f);
            l2d.pointLightOuterRadius = Mathf.Max(rect.width, rect.height) * 0.72f;
            l2d.pointLightInnerRadius = 1.5f;
            l2d.intensity = 0.65f;
            l2d.shadowsEnabled = true;
            l2d.shadowIntensity = 0.65f;
            b.InteriorLights.Add(l2d);

            _buildings.Add(b);
            return b;
        }

        private void SetInteriorWall(int x, int y, string wallSpritePath)
        {
            var cell = GridData.GetCell(x, y);
            if (cell == null) return;
            cell.IsWall = true;
            cell.BlocksVision = true;
            _wallsMap.SetTile(new Vector3Int(x, y, 0), SpriteRegistry.GetTile(wallSpritePath, Tile.ColliderType.Grid));
            CreateWallShadowBlock(_worldRoot, x, y);
        }

        private void CreateWallShadowBlock(Transform parent, int x, int y)
        {
            var sGo = new GameObject($"WallShadow_{x}_{y}");
            sGo.transform.SetParent(parent, false);
            sGo.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
            ShadowCaster2DUtility.AttachBoxShadowCaster(sGo, new Vector2(1f, 1f));
        }

        private void SetCreakyFloor(int x, int y)
        {
            var cell = GridData.GetCell(x, y);
            if (cell == null) return;
            cell.Surface = SurfaceType.CreakyWood;
            _floorMap.SetTile(new Vector3Int(x, y, 0), SpriteRegistry.GetTile("Tiles/tile_creaky_wood"));
        }

        private void PlaceDoor(int x, int y, bool locked)
        {
            ClearWallAt(x, y);
            var cell = GridData.GetCell(x, y);
            var go = new GameObject($"ChokeDoor_{x}_{y}");
            go.transform.SetParent(_worldRoot, false);
            go.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
            go.AddComponent<SpriteRenderer>();
            go.AddComponent<BoxCollider2D>();
            var portal = go.AddComponent<DoorAndWindowInteractable>();
            portal.Initialize(GridData, new Vector2Int(x, y), false, locked);
            cell.Portal = portal;
        }

        private void PlaceWindow(int x, int y, bool brokenStart = false)
        {
            ClearWallAt(x, y);
            var cell = GridData.GetCell(x, y);
            var go = new GameObject($"Window_{x}_{y}");
            go.transform.SetParent(_worldRoot, false);
            go.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
            go.AddComponent<SpriteRenderer>();
            go.AddComponent<BoxCollider2D>();
            var portal = go.AddComponent<DoorAndWindowInteractable>();
            portal.Initialize(GridData, new Vector2Int(x, y), true, false);
            if (brokenStart)
            {
                portal.IsGlassBroken = true;
                portal.IsOpen = true;
                portal.RefreshStateVisuals();
            }
            cell.Portal = portal;
        }

        private void ClearWallAt(int x, int y)
        {
            var cell = GridData.GetCell(x, y);
            if (cell != null)
            {
                cell.IsWall = false;
                cell.BlocksVision = false;
            }
            _wallsMap.SetTile(new Vector3Int(x, y, 0), null);

            // Remove any wall shadow caster placed on this tile
            var shadows = _worldRoot.GetComponentsInChildren<ShadowCaster2D>();
            Vector3 targetPos = new Vector3(x + 0.5f, y + 0.5f, 0f);
            for (int i = 0; i < shadows.Length; i++)
            {
                if (Vector2.Distance(shadows[i].transform.position, targetPos) < 0.1f &&
                    shadows[i].gameObject.name.StartsWith("WallShadow_"))
                {
                    if (Application.isPlaying) Destroy(shadows[i].gameObject);
                    else DestroyImmediate(shadows[i].gameObject);
                }
            }
        }

        private void ScatterBrokenGlassPatch(int x, int y)
        {
            var cell = GridData.GetCell(x, y);
            if (cell == null || cell.IsWall) return;
            cell.Surface = SurfaceType.BrokenGlass;
            var go = new GameObject($"BrokenGlass_{x}_{y}");
            go.transform.SetParent(_worldRoot, false);
            go.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite("Tiles/tile_broken_glass");
            sr.sortingLayerName = GameConstants.SortDecals;
            sr.sortingOrder = 5;
        }

        private GameObject SpawnFloorDecal(string spritePath, float worldX, float worldY, float angleDeg = 0f, int order = 1)
        {
            var go = new GameObject($"Decal_{spritePath}");
            go.transform.SetParent(_worldRoot, false);
            go.transform.position = new Vector3(worldX, worldY, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite(spritePath);
            sr.sortingLayerName = GameConstants.SortDecals;
            sr.sortingOrder = order;
            return go;
        }

        private GameObject SpawnProp(string spritePath, int x, int y, bool blocksMovement, Vector2? customPivot = null)
        {
            var cell = GridData.GetCell(x, y);
            if (cell != null && blocksMovement)
                cell.IsLowProp = true;

            var go = new GameObject($"Prop_{spritePath}_{x}_{y}");
            go.transform.SetParent(_worldRoot, false);
            go.transform.position = new Vector3(x + 0.5f, y + 0.5f, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite(spritePath, customPivot);
            sr.sortingLayerName = GameConstants.SortEntities;

            var litShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (litShader != null)
                sr.sharedMaterial = new Material(litShader);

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

        private WorldContainer SpawnContainer(
            string titleUk, string spritePath, int x, int y, bool isFridge, int buildingId, ItemInstance[] items)
        {
            var go = SpawnProp(spritePath, x, y, true);
            go.tag = "Container";
            var cont = go.AddComponent<WorldContainer>();
            cont.ContainerTitleUk = titleUk;
            cont.IsRefrigerated = isFridge;
            cont.BuildingId = buildingId;
            if (items != null)
            {
                foreach (var it in items)
                    if (it != null) cont.Items.Add(it);
            }
            _containers.Add(cont);
            return cont;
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

        private void ScatterStreetPropsCarsAndTrees(int w, int h)
        {
            // Abandoned lootable vehicles on streets
            SpawnAbandonedCar("World/car_sedan_rust", 26, 44, new[]
            {
                ItemInstance.Create("scrap_metal", 2),
                ItemInstance.Create("dirty_rag", 2),
                ItemInstance.Create("fuel_can", 1)
            });
            SpawnAbandonedCar("World/car_pickup_olive", 58, 42, new[]
            {
                ItemInstance.Create("wood_plank", 3),
                ItemInstance.Create("nails", 6),
                ItemInstance.Create("ammo_9mm", 10)
            });
            SpawnAbandonedCar("World/car_sedan_rust", 43, 60, new[]
            {
                ItemInstance.Create("painkillers", 1),
                ItemInstance.Create("clean_water", 1),
                ItemInstance.Create("battery", 1)
            });

            // Fallen survivor corpse with lore note near crossroad
            SpawnContainer("Тіло розвідника", "World/prop_corpse", 40, 39, false, -1, new[]
            {
                ItemInstance.Create("sterile_bandage", 1),
                ItemInstance.Create("ammo_9mm", 8),
                ItemInstance.Create("lore_note", 1, ItemDatabase.GetRandomNoteForLocation("Residential", _rng).id)
            });

            // Streetlamps & puddles along main road
            for (int x = 12; x < w - 10; x += 12)
            {
                if (x >= 40 && x <= 48) continue;
                var lamp = SpawnProp("World/prop_streetlamp", x, 47, true, new Vector2(0.5f, 0.2f));

                // Sodium streetlight (city grid powered until Day 4 collapse, only at night)
                var lGo = new GameObject("StreetLight2D");
                lGo.transform.SetParent(lamp.transform, false);
                lGo.transform.localPosition = new Vector3(0f, -0.6f, 0f);
                var sl = lGo.AddComponent<Light2D>();
                sl.lightType = Light2D.LightType.Point;
                sl.color = new Color(1.0f, 0.74f, 0.42f, 1f);
                sl.pointLightInnerRadius = 0.8f;
                sl.pointLightOuterRadius = 5.2f;
                sl.intensity = 0.85f;
                sl.shadowsEnabled = true;
                sl.shadowIntensity = 0.6f;
                sl.enabled = false;
                var halo = ContactShadowUtility.AttachLightHalo(
                    lGo.transform, Vector2.zero, 5.4f, new Color(1.0f, 0.76f, 0.40f, 0.24f));
                if (halo != null) halo.enabled = false;
                _streetLights.Add(sl);
            }

            // Rain puddles on asphalt & scattered post-evacuation litter on sidewalks/alleys
            int[,] puddleCoords = { { 31, 42 }, { 38, 45 }, { 45, 35 }, { 50, 44 }, { 43, 53 }, { 64, 43 } };
            for (int p = 0; p < puddleCoords.GetLength(0); p++)
            {
                int px = puddleCoords[p, 0];
                int py = puddleCoords[p, 1];
                var pc = GridData.GetCell(px, py);
                if (pc != null && !pc.IsWall && !pc.IsLowProp)
                {
                    pc.Surface = SurfaceType.Puddle;
                    SpawnFloorDecal("Tiles/tile_puddle", px + 0.5f, py + 0.5f, 0f, 2);
                }
            }

            int[,] trashCoords = { { 36, 40 }, { 48, 47 }, { 53, 49 }, { 65, 52 }, { 24, 49 }, { 41, 33 }, { 56, 37 } };
            for (int t = 0; t < trashCoords.GetLength(0); t++)
            {
                SpawnFloorDecal("World/decal_trash", trashCoords[t, 0] + 0.5f, trashCoords[t, 1] + 0.5f, t * 37f, 2);
            }

            // Pine forest & wild bushes around SW Starter Cabin & perimeter
            for (int x = 4; x < w - 4; x += 3)
            {
                for (int y = 4; y < h - 4; y += 3)
                {
                    var cell = GridData.GetCell(x, y);
                    if (cell == null || cell.BuildingId != -1 || cell.Surface != SurfaceType.Grass) continue;
                    if (Vector2.Distance(new Vector2(x, y), new Vector2(13, 13)) < 7f) continue;

                    bool forestZone = (x < 36 && y < 36) || x < 10 || x > w - 10 || y < 8 || y > h - 6;
                    if (forestZone && _rng.NextDouble() < 0.34)
                    {
                        SpawnProp("World/prop_tree_pine", x, y, true, new Vector2(0.5f, 0.18f));
                    }
                    else if (_rng.NextDouble() < 0.10)
                    {
                        SpawnProp("World/prop_bush", x, y, false, new Vector2(0.5f, 0.35f));
                    }
                }
            }

            // Street patrol zombie spawn coordinates
            _zombieSpawnPoints.Add(new Vector2(34.5f, 43.5f));
            _zombieSpawnPoints.Add(new Vector2(44.5f, 44.5f));
            _zombieSpawnPoints.Add(new Vector2(52.5f, 43.5f));
            _zombieSpawnPoints.Add(new Vector2(44.5f, 30.5f));
            _zombieSpawnPoints.Add(new Vector2(44.5f, 64.5f));
            _zombieSpawnPoints.Add(new Vector2(30.5f, 28.5f));
        }

        private void SpawnAbandonedCar(string spritePath, int x, int y, ItemInstance[] trunkLoot)
        {
            var cell1 = GridData.GetCell(x, y);
            var cell2 = GridData.GetCell(x + 1, y);
            if (cell1 != null) cell1.IsLowProp = true;
            if (cell2 != null) cell2.IsLowProp = true;

            var go = new GameObject($"AbandonedCar_{x}_{y}");
            go.transform.SetParent(_worldRoot, false);
            go.transform.position = new Vector3(x + 1.0f, y + 0.5f, 0f);
            go.layer = GameConstants.LayerLowObstacles;
            go.tag = "Container";

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite(spritePath, new Vector2(0.5f, 0.35f), GameConstants.PixelsPerUnit);
            sr.sortingLayerName = GameConstants.SortEntities;
            var ys = go.AddComponent<YSortRenderer>();
            ys.IsStaticProp = true;
            ContactShadowUtility.AttachShadow(go.transform, new Vector2(0.05f, -0.10f), new Vector2(2.35f, 1.18f), 0.56f);

            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(1.85f, 0.88f);

            var cont = go.AddComponent<WorldContainer>();
            cont.ContainerTitleUk = "Багажник покинутого авто";
            if (trunkLoot != null)
            {
                foreach (var it in trunkLoot)
                    if (it != null) cont.Items.Add(it);
            }
            _containers.Add(cont);
        }

        private void BuildPerimeterBoundary(int w, int h)
        {
            Tile wallTile = SpriteRegistry.GetTile("Tiles/wall_concrete", Tile.ColliderType.Grid);
            for (int x = 0; x < w; x++)
            {
                SetBoundaryCell(x, 0, wallTile);
                SetBoundaryCell(x, h - 1, wallTile);
            }
            for (int y = 0; y < h; y++)
            {
                SetBoundaryCell(0, y, wallTile);
                SetBoundaryCell(w - 1, y, wallTile);
            }
        }

        private void SetBoundaryCell(int x, int y, Tile tile)
        {
            var c = GridData.GetCell(x, y);
            if (c != null)
            {
                c.IsWall = true;
                c.BlocksVision = true;
            }
            _wallsMap.SetTile(new Vector3Int(x, y, 0), tile);
        }
    }
}
