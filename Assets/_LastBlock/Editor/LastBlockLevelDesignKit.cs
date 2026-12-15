using System.IO;
using LastBlock.Core;
using LastBlock.Inventory;
using LastBlock.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Tilemaps;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

namespace LastBlock.Editor
{
    /// <summary>
    /// Complete Level Designer Toolkit for LAST BLOCK:
    /// 1. Generates Sector7D_TilePalette.prefab for Window -> 2D -> Tile Palette.
    /// 2. Generates 34 Drag-and-Drop Level Design prefabs in Assets/_LastBlock/Prefabs/LevelDesign.
    /// 3. Unpacks Sector-7D into an editable Scene hierarchy (Sector7D_AuthoredTemplate).
    /// 4. Provides 1-click layer switching, grid-snapping, and layer mistake auto-repair.
    /// </summary>
    [InitializeOnLoad]
    public static class LastBlockLevelDesignKit
    {
        public const string TilesDir = "Assets/_LastBlock/Tiles";
        public const string PaletteAssetPath = "Assets/_LastBlock/Tiles/Sector7D_TilePalette.prefab";
        public const string PaletteUnlitMatPath = "Assets/_LastBlock/Tiles/PaletteUnlit.mat";
        public const string LevelPrefabsDir = "Assets/_LastBlock/Prefabs/LevelDesign";
        public const string AuthoredMapBackupPrefabPath = "Assets/_LastBlock/Prefabs/Sector7D_AuthoredMap.prefab";
        private const string MainScenePath = "Assets/Scenes/LastBlockPrototype.unity";

        static LastBlockLevelDesignKit()
        {
            EditorApplication.delayCall += AutoUpgradeExistingPaletteMaterial;
            EditorApplication.delayCall += AutoRepairDefaultBuildingZonesInScene;
            EditorApplication.delayCall += AutoInstallSurvivalExpansionIfMissing;
        }

        private static void AutoInstallSurvivalExpansionIfMissing()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var city = Object.FindAnyObjectByType<CityGenerator>();
            var template = city != null ? city.FindAuthoredTemplate() : null;
            if (template == null) return;

            bool hasGasStation = template.Find("1_Buildings_Zones/Building_9_GasStation") != null;
            bool hasFuelPumpPrefab = File.Exists($"{LevelPrefabsDir}/LD_Station_FuelPump.prefab");
            if (!hasGasStation)
            {
                InstallGasStationWaterAndForagingTemplate();
            }
            else if (!hasFuelPumpPrefab)
            {
                EnsureNewSpriteTextureImporters();
                EnsureAllTileAssetsAndPalette();
                GenerateLevelDesignPrefabs();
            }
        }

        private static void AutoRepairDefaultBuildingZonesInScene()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
            var city = Object.FindAnyObjectByType<CityGenerator>();
            var template = city != null ? city.FindAuthoredTemplate() : null;
            if (template == null) return;

            var zones = template.GetComponentsInChildren<BuildingZone>(true);
            bool anyNeedsFix = false;
            for (int i = 0; i < zones.Length; i++)
            {
                var z = zones[i];
                if ((z.BuildingId == 0 && z.BuildingNameUk == "Житловий будинок") ||
                    (z.name.StartsWith("Building_1") && Mathf.RoundToInt(z.transform.position.y) != 51) ||
                    (z.name.StartsWith("Building_6") && Mathf.RoundToInt(z.transform.position.x) != 53) ||
                    (z.name.StartsWith("Building_7") && Mathf.RoundToInt(z.transform.position.y) != 31))
                {
                    anyNeedsFix = true;
                    break;
                }
            }

            if (anyNeedsFix)
            {
                CleanMissingScriptsInHierarchy(template);
                AuthoredSectorScanner.RepairAndAttachComponents(template);
                for (int i = 0; i < zones.Length; i++)
                    if (zones[i] != null) EditorUtility.SetDirty(zones[i]);
                EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
                SceneView.RepaintAll();
            }
        }

        private static void AutoUpgradeExistingPaletteMaterial()
        {
            if (Application.isBatchMode || EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!File.Exists(PaletteAssetPath)) return;

            var paletteAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PaletteAssetPath);
            if (paletteAsset == null) return;
            var tr = paletteAsset.GetComponentInChildren<TilemapRenderer>();
            if (tr != null && (tr.sharedMaterial == null || tr.sharedMaterial.name != "PaletteUnlit"))
            {
                EnsureAllTileAssetsAndPalette();
                UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
            }
        }

        [MenuItem("LAST BLOCK/Режим левел-дизайнера/1. Підготувати палітру, префаби та розгорнути карту (1 клік)", priority = 10)]
        public static void SetupFullLevelDesignWorkspace()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[LAST BLOCK] Вийдіть із режиму Play перед розгортанням редактора карти.");
                return;
            }

            EnsureSceneOpen();
            EnsureAllTileAssetsAndPalette();
            GenerateLevelDesignPrefabs();

            var city = Object.FindAnyObjectByType<CityGenerator>();
            if (city == null)
            {
                LastBlockProjectBuilder.BuildPrototypeSceneAndAssets();
                EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
                city = Object.FindAnyObjectByType<CityGenerator>();
            }

            if (city != null)
            {
                if (!city.HasAuthoredTemplate)
                {
                    var savedMapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AuthoredMapBackupPrefabPath);
                    if (savedMapPrefab != null)
                    {
                        var mapInst = (GameObject)PrefabUtility.InstantiatePrefab(savedMapPrefab, city.transform);
                        mapInst.name = CityGenerator.AuthoredTemplateName;
                        PrefabUtility.UnpackPrefabInstance(mapInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                    }
                }

                city.ShowLevelDesignGizmos = true;
                EditorUtility.SetDirty(city);
                SaveAuthoredMapBackup();
            }

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            AssetDatabase.SaveAssets();

            OpenTilePaletteAndSelectLayer("GroundTilemap");
            FocusSceneViewOnSector();
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Object>(LevelPrefabsDir));

            Debug.Log("[LAST BLOCK] Робоче місце левел-дизайнера готове! Малюйте у Tile Palette або перетягуйте префаби з Assets/_LastBlock/Prefabs/LevelDesign.");
        }

        [MenuItem("LAST BLOCK/Режим левел-дизайнера/2. Відкрити Tile Palette (Земля та Дороги)", priority = 20)]
        public static void SelectGroundLayerMenu() => OpenTilePaletteAndSelectLayer("GroundTilemap");

        [MenuItem("LAST BLOCK/Режим левел-дизайнера/3. Відкрити Tile Palette (Підлога кімнат)", priority = 21)]
        public static void SelectFloorLayerMenu() => OpenTilePaletteAndSelectLayer("FloorTilemap");

        [MenuItem("LAST BLOCK/Режим левел-дизайнера/4. Відкрити Tile Palette (Стіни)", priority = 22)]
        public static void SelectWallsLayerMenu() => OpenTilePaletteAndSelectLayer("WallsTilemap");

        [MenuItem("LAST BLOCK/Режим левел-дизайнера/5. Вирівняти об'єкти по сітці та перевірити шари", priority = 30)]
        public static void SnapAllAuthoredObjectsAndRepairLayers()
        {
            var city = Object.FindAnyObjectByType<CityGenerator>();
            var template = city != null ? city.FindAuthoredTemplate() : null;
            if (template == null)
            {
                Debug.LogWarning("[LAST BLOCK] Спочатку розгорніть шаблон карти Sector7D_AuthoredTemplate.");
                return;
            }

            Undo.RegisterFullObjectHierarchyUndo(template.gameObject, "Snap Level Design Objects");

            GenerateLevelDesignPrefabs();
            CleanMissingScriptsInHierarchy(template);
            AuthoredSectorScanner.RepairAndAttachComponents(template);

            int collectedLoose = CollectLooseSceneLevelObjectsIntoTemplate(template);
            int snappedCount = 0;
            int fixedTiles = RepairMisplacedWallAndFloorTiles(template);

            // Snap BuildingZones to integer tile corners
            var zones = template.GetComponentsInChildren<BuildingZone>(true);
            for (int i = 0; i < zones.Length; i++)
            {
                var z = zones[i];
                Vector3 p = z.transform.position;
                Vector3 snapped = new Vector3(Mathf.Round(p.x), Mathf.Round(p.y), 0f);
                if (Vector3.Distance(p, snapped) > 0.001f)
                {
                    z.transform.position = snapped;
                    snappedCount++;
                }
            }

            // Snap Doors, Windows, Containers, Stations, Hazards, Spawns & Props to tile centers (x + 0.5, y + 0.5)
            var allTransforms = template.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                var tr = allTransforms[i];
                if (tr == null || tr == template || tr.parent == template) continue;
                if (tr.GetComponent<Tilemap>() != null || tr.GetComponent<Grid>() != null || tr.GetComponent<BuildingZone>() != null)
                    continue;
                // Skip child sub-parts (shadows, halos, lights, barricade overlays)
                if (tr.parent != null && tr.parent.parent != template)
                    continue;

                Vector3 p = tr.position;
                // 2-tile wide cars snap X to integer boundary (x + 1.0), Y to tile center (y + 0.5)
                bool isWideCar = tr.name.Contains("Car") ||
                                 (tr.GetComponent<BoxCollider2D>() != null && tr.GetComponent<BoxCollider2D>().size.x > 1.4f);

                float targetX = isWideCar ? Mathf.Round(p.x) : Mathf.Floor(p.x) + 0.5f;
                float targetY = Mathf.Floor(p.y) + 0.5f;
                Vector3 snapped = new Vector3(targetX, targetY, 0f);

                if (Vector3.Distance(p, snapped) > 0.001f)
                {
                    tr.position = snapped;
                    snappedCount++;
                }
            }

            SaveAuthoredMapBackup();
            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            SceneView.RepaintAll();
            Debug.Log($"[LAST BLOCK] Зібрано нових об'єктів зі сцени: {collectedLoose}. Вирівняно по сітці: {snappedCount}. Виправлено тайлів між шарами: {fixedTiles}. Карту збережено!");
        }

        /// <summary>
        /// Sweeps any LD_* prefabs or world markers dragged onto the Scene root directly into the proper
        /// subfolder inside Sector7D_AuthoredTemplate so the designer doesn't have to manage Hierarchy parenting manually.
        /// </summary>
        private static int CollectLooseSceneLevelObjectsIntoTemplate(Transform template)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid()) return 0;

            Transform buildingsFolder = template.Find("1_Buildings_Zones") ?? template;
            Transform portalsFolder = template.Find("2_Doors_And_Windows") ?? template;
            Transform containersFolder = template.Find("3_Loot_Containers") ?? template;
            Transform stationsFolder = template.Find("4_Stations_And_Lighting") ?? template;
            Transform propsFolder = template.Find("5_Props_And_Hazards") ?? template;
            Transform spawnsFolder = template.Find("6_Spawns") ?? template;

            int collected = 0;
            var roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                var go = roots[i];
                if (go == null) continue;
                bool isLdNamed = go.name.StartsWith("LD_");
                bool hasLevelComp = go.GetComponent<BuildingZone>() != null ||
                                    go.GetComponent<DoorAndWindowInteractable>() != null ||
                                    go.GetComponent<WorldContainer>() != null ||
                                    go.GetComponent<WorldStation>() != null ||
                                    go.GetComponent<StreetLampMarker>() != null ||
                                    go.GetComponent<SurfaceHazardMarker>() != null ||
                                    go.GetComponent<ForageableNode>() != null ||
                                    go.GetComponent<ChoppableTree>() != null ||
                                    go.GetComponent<ZombieSpawnMarker>() != null ||
                                    go.GetComponent<PlayerSpawnMarker>() != null ||
                                    go.GetComponent<BedRestInteractable>() != null;

                if (!isLdNamed && !hasLevelComp) continue;

                Undo.SetTransformParent(go.transform, GetTargetFolderForObject(
                    go, buildingsFolder, portalsFolder, containersFolder, stationsFolder, propsFolder, spawnsFolder), "Organize Level Object");
                collected++;
            }
            return collected;
        }

        private static Transform GetTargetFolderForObject(
            GameObject go,
            Transform buildings,
            Transform portals,
            Transform containers,
            Transform stations,
            Transform props,
            Transform spawns)
        {
            if (go.GetComponent<BuildingZone>() != null) return buildings;
            if (go.GetComponent<DoorAndWindowInteractable>() != null) return portals;
            if (go.GetComponent<WorldContainer>() != null) return containers;
            if (go.GetComponent<WorldStation>() != null || go.GetComponent<StreetLampMarker>() != null) return stations;
            if (go.GetComponent<ZombieSpawnMarker>() != null || go.GetComponent<PlayerSpawnMarker>() != null) return spawns;
            return props;
        }

        [MenuItem("LAST BLOCK/Режим левел-дизайнера/6. Зберегти карту у сцену та резервний префаб", priority = 31)]
        public static void SaveAuthoredMapBackup()
        {
            var city = Object.FindAnyObjectByType<CityGenerator>();
            var template = city != null ? city.FindAuthoredTemplate() : null;
            if (template == null) return;

            CleanMissingScriptsInHierarchy(template);
            RebindPersistentAssetSpritesInHierarchy(template);
            UnblockWindowPortalsInTemplate(template);

            Directory.CreateDirectory("Assets/_LastBlock/Prefabs");
            // Remove stale .prefab body (preserving .prefab.meta GUID) so Unity writes fresh YAML without orphaned missing-script entries
            if (File.Exists(AuthoredMapBackupPrefabPath))
                File.Delete(AuthoredMapBackupPrefabPath);
            PrefabUtility.SaveAsPrefabAsset(template.gameObject, AuthoredMapBackupPrefabPath);

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
            if (File.Exists(MainScenePath))
                File.Copy(MainScenePath, "Assets/Scenes/SampleScene.unity", overwrite: true);
            AssetDatabase.SaveAssets();
        }

        [MenuItem("LAST BLOCK/Режим левел-дизайнера/🛟 Відновити попередні 111 об'єктів та об'єднати з новими будівлями", priority = 5)]
        public static void RestoreAndMergeSessionObjects()
        {
            if (EditorApplication.isPlaying) return;
            EnsureSceneOpen();
            GenerateLevelDesignPrefabs();

            var city = Object.FindAnyObjectByType<CityGenerator>();
            var template = city != null ? city.FindAuthoredTemplate() : null;
            if (template == null)
            {
                Debug.LogWarning("[LAST BLOCK] Sector7D_AuthoredTemplate не знайдено у сцені.");
                return;
            }

            Undo.RegisterFullObjectHierarchyUndo(template.gameObject, "Restore Previous Session Objects");

            Transform buildingsFolder = template.Find("1_Buildings_Zones") ?? template;
            Transform portalsFolder = template.Find("2_Doors_And_Windows") ?? template;
            Transform containersFolder = template.Find("3_Loot_Containers") ?? template;
            Transform stationsFolder = template.Find("4_Stations_And_Lighting") ?? template;
            Transform propsFolder = template.Find("5_Props_And_Hazards") ?? template;

            // 1. Remove the 6 procedural portals that were replaced with barricaded doors / back door / broken window
            string[] replacedPortals =
            {
                "Window_78_60", "ChokeDoor_57_57", "ChokeDoor_57_70",
                "ChokeDoor_67_54", "ChokeDoor_73_50", "Window_67_60"
            };
            for (int i = 0; i < replacedPortals.Length; i++)
            {
                var oldP = portalsFolder.Find(replacedPortals[i]) ?? template.Find(replacedPortals[i]);
                if (oldP != null) Object.DestroyImmediate(oldP.gameObject);
            }

            // 2. Restore all 111 placed prefabs from 00:24 snapshot (skipping any coordinate that already has that prefab)
            (string prefab, float x, float y, Transform folder)[] items =
            {
                // Cars (19)
                ("LD_Car_Pickup", 27.0f, 42.5f, containersFolder),
                ("LD_Car_Pickup", 42.0f, 18.5f, containersFolder),
                ("LD_Car_Pickup", 42.0f, 86.5f, containersFolder),
                ("LD_Car_Pickup", 43.0f, 83.5f, containersFolder),
                ("LD_Car_Pickup", 45.0f, 18.5f, containersFolder),
                ("LD_Car_Pickup", 46.0f, 86.5f, containersFolder),
                ("LD_Car_Pickup", 47.0f, 18.5f, containersFolder),
                ("LD_Car_Pickup", 84.0f, 41.5f, containersFolder),
                ("LD_Car_Pickup", 86.0f, 45.5f, containersFolder),
                ("LD_Car_Pickup", 86.0f, 47.5f, containersFolder),
                ("LD_Car_Sedan", 31.0f, 43.5f, containersFolder),
                ("LD_Car_Sedan", 43.0f, 19.5f, containersFolder),
                ("LD_Car_Sedan", 44.0f, 58.5f, containersFolder),
                ("LD_Car_Sedan", 44.0f, 85.5f, containersFolder),
                ("LD_Car_Sedan", 46.0f, 19.5f, containersFolder),
                ("LD_Car_Sedan", 46.0f, 83.5f, containersFolder),
                ("LD_Car_Sedan", 61.0f, 42.5f, containersFolder),
                ("LD_Car_Sedan", 84.0f, 45.5f, containersFolder),
                ("LD_Car_Sedan", 85.0f, 43.5f, containersFolder),

                // Barrels & Sandbags (16)
                ("LD_Cover_RustBarrel", 8.5f, 11.5f, propsFolder),
                ("LD_Cover_Sandbags", 6.5f, 43.5f, propsFolder),
                ("LD_Cover_Sandbags", 6.5f, 44.5f, propsFolder),
                ("LD_Cover_Sandbags", 7.5f, 40.5f, propsFolder),
                ("LD_Cover_Sandbags", 7.5f, 41.5f, propsFolder),
                ("LD_Cover_Sandbags", 7.5f, 42.5f, propsFolder),
                ("LD_Cover_Sandbags", 7.5f, 45.5f, propsFolder),
                ("LD_Cover_Sandbags", 7.5f, 46.5f, propsFolder),
                ("LD_Cover_Sandbags", 7.5f, 47.5f, propsFolder),
                ("LD_Cover_Sandbags", 41.5f, 21.5f, propsFolder),
                ("LD_Cover_Sandbags", 42.5f, 21.5f, propsFolder),
                ("LD_Cover_Sandbags", 43.5f, 21.5f, propsFolder),
                ("LD_Cover_Sandbags", 44.5f, 20.5f, propsFolder),
                ("LD_Cover_Sandbags", 45.5f, 21.5f, propsFolder),
                ("LD_Cover_Sandbags", 46.5f, 21.5f, propsFolder),
                ("LD_Cover_Sandbags", 47.5f, 21.5f, propsFolder),

                // Blood decals (19)
                ("LD_Decal_Blood", 7.5f, 44.5f, propsFolder),
                ("LD_Decal_Blood", 32.5f, 43.5f, propsFolder),
                ("LD_Decal_Blood", 42.5f, 84.5f, propsFolder),
                ("LD_Decal_Blood", 43.5f, 18.5f, propsFolder),
                ("LD_Decal_Blood", 44.5f, 19.5f, propsFolder),
                ("LD_Decal_Blood", 44.5f, 36.5f, propsFolder),
                ("LD_Decal_Blood", 44.5f, 63.5f, propsFolder),
                ("LD_Decal_Blood", 46.5f, 84.5f, propsFolder),
                ("LD_Decal_Blood", 54.5f, 49.5f, propsFolder),
                ("LD_Decal_Blood", 54.5f, 53.5f, propsFolder),
                ("LD_Decal_Blood", 56.5f, 52.5f, propsFolder),
                ("LD_Decal_Blood", 57.5f, 53.5f, propsFolder),
                ("LD_Decal_Blood", 59.5f, 43.5f, propsFolder),
                ("LD_Decal_Blood", 59.5f, 59.5f, propsFolder),
                ("LD_Decal_Blood", 61.5f, 54.5f, propsFolder),
                ("LD_Decal_Blood", 61.5f, 58.5f, propsFolder),
                ("LD_Decal_Blood", 82.5f, 44.5f, propsFolder),
                ("LD_Decal_Blood", 85.5f, 41.5f, propsFolder),
                ("LD_Decal_Blood", 86.5f, 44.5f, propsFolder),

                // Doors, Windows & Glass Hazards (9)
                ("LD_Door", 78.5f, 60.5f, portalsFolder),
                ("LD_Door_Barricaded", 57.5f, 57.5f, portalsFolder),
                ("LD_Door_Barricaded", 57.5f, 70.5f, portalsFolder),
                ("LD_Door_Barricaded", 67.5f, 54.5f, portalsFolder),
                ("LD_Door_Barricaded", 73.5f, 50.5f, portalsFolder),
                ("LD_Window_Broken", 67.5f, 60.5f, portalsFolder),
                ("LD_Hazard_BrokenGlass", 59.5f, 49.5f, propsFolder),
                ("LD_Hazard_BrokenGlass", 66.5f, 60.5f, propsFolder),
                ("LD_Hazard_BrokenGlass", 68.5f, 60.5f, propsFolder),

                // Corpses, Fridges, Shelves & Crates (27)
                ("LD_Loot_Corpse", 30.5f, 42.5f, containersFolder),
                ("LD_Loot_Corpse", 43.5f, 82.5f, containersFolder),
                ("LD_Loot_Corpse", 59.5f, 41.5f, containersFolder),
                ("LD_Loot_Corpse", 83.5f, 43.5f, containersFolder),
                ("LD_Loot_Fridge", 62.5f, 35.5f, containersFolder),
                ("LD_Loot_Fridge", 63.5f, 35.5f, containersFolder),
                ("LD_Loot_FuelCrate", 17.5f, 79.5f, containersFolder),
                ("LD_Loot_FuelCrate", 19.5f, 74.5f, containersFolder),
                ("LD_Loot_FuelCrate", 25.5f, 74.5f, containersFolder),
                ("LD_Loot_FuelCrate", 27.5f, 77.5f, containersFolder),
                ("LD_Loot_FuelCrate", 28.5f, 77.5f, containersFolder),
                ("LD_Loot_FuelCrate", 76.5f, 56.5f, containersFolder),
                ("LD_Loot_GroceryShelf", 23.5f, 78.5f, containersFolder),
                ("LD_Loot_GroceryShelf", 53.5f, 27.5f, containersFolder),
                ("LD_Loot_GroceryShelf", 53.5f, 33.5f, containersFolder),
                ("LD_Loot_GroceryShelf", 58.5f, 27.5f, containersFolder),
                ("LD_Loot_GroceryShelf", 58.5f, 33.5f, containersFolder),
                ("LD_Loot_GroceryShelf", 62.5f, 27.5f, containersFolder),
                ("LD_Loot_GroceryShelf", 62.5f, 30.5f, containersFolder),
                ("LD_Loot_GroceryShelf", 62.5f, 33.5f, containersFolder),
                ("LD_Loot_MilitaryCrate", 54.5f, 79.5f, containersFolder),
                ("LD_Loot_MilitaryCrate", 55.5f, 79.5f, containersFolder),
                ("LD_Loot_MilitaryCrate", 65.5f, 71.5f, containersFolder),
                ("LD_Loot_MilitaryCrate", 65.5f, 75.5f, containersFolder),
                ("LD_Loot_WarehouseCrate", 31.5f, 71.5f, containersFolder),
                ("LD_Loot_WarehouseCrate", 31.5f, 72.5f, containersFolder),
                ("LD_Loot_WarehouseCrate", 32.5f, 71.5f, containersFolder),

                // Trees, Bushes, Chair, Scrap Piles (11)
                ("LD_Prop_Bush", 18.5f, 10.5f, propsFolder),
                ("LD_Prop_Chair", 16.5f, 12.5f, propsFolder),
                ("LD_Prop_PineTree", 6.5f, 12.5f, propsFolder),
                ("LD_Prop_PineTree", 6.5f, 16.5f, propsFolder),
                ("LD_Prop_PineTree", 18.5f, 12.5f, propsFolder),
                ("LD_Prop_PineTree", 19.5f, 14.5f, propsFolder),
                ("LD_Prop_PineTree", 18.5f, 16.5f, propsFolder),
                ("LD_Prop_ScrapPile", 26.5f, 43.5f, propsFolder),
                ("LD_Prop_ScrapPile", 43.5f, 20.5f, propsFolder),
                ("LD_Prop_ScrapPile", 44.5f, 84.5f, propsFolder),
                ("LD_Prop_ScrapPile", 85.5f, 44.5f, propsFolder),

                // Campfire, Generators & Streetlamps (10)
                ("LD_Station_Campfire_Lit", 44.5f, 21.5f, stationsFolder),
                ("LD_Station_Generator", 17.5f, 71.5f, stationsFolder),
                ("LD_Station_Generator", 31.5f, 63.5f, stationsFolder),
                ("LD_Station_Generator", 77.5f, 56.5f, stationsFolder),
                ("LD_Streetlamp", 1.5f, 47.5f, stationsFolder),
                ("LD_Streetlamp", 41.5f, 40.5f, stationsFolder),
                ("LD_Streetlamp", 47.5f, 26.5f, stationsFolder),
                ("LD_Streetlamp", 47.5f, 32.5f, stationsFolder),
                ("LD_Streetlamp", 47.5f, 40.5f, stationsFolder),
                ("LD_Streetlamp", 47.5f, 47.5f, stationsFolder),
            };

            int restored = 0;
            for (int i = 0; i < items.Length; i++)
            {
                var entry = items[i];
                if (HasObjectAtPosition(template, entry.x, entry.y, entry.prefab)) continue;

                var pAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{LevelPrefabsDir}/{entry.prefab}.prefab");
                if (pAsset == null) continue;
                var inst = (GameObject)PrefabUtility.InstantiatePrefab(pAsset, entry.folder);
                inst.transform.position = new Vector3(entry.x, entry.y, 0f);
                restored++;
            }

            // 3. Also ensure BuildingZones exist for the user's 2 new buildings (Shed 35,31 & South House 54,9)
            EnsureBuildingZoneIfMissing(buildingsFolder, 7, "Старий сарай", "Warehouse", 35, 31, 4, 4, RoofStyleType.Metal, false);
            EnsureBuildingZoneIfMissing(buildingsFolder, 8, "Південний будинок", "Residential", 54, 9, 12, 9, RoofStyleType.Shingles, true);

            SnapAllAuthoredObjectsAndRepairLayers();
            Debug.Log($"[LAST BLOCK] ВІДНОВЛЕНО {restored} попередніх об'єктів та збережено обидві ваші нові будівлі!");
        }

        private static bool HasObjectAtPosition(Transform root, float x, float y, string prefabPrefix)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            Vector2 target = new Vector2(x, y);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i] == root) continue;
                if (Vector2.Distance(all[i].position, target) < 0.15f && all[i].name.StartsWith(prefabPrefix))
                    return true;
            }
            return false;
        }

        private static void EnsureBuildingZoneIfMissing(
            Transform folder, int id, string nameUk, string cat, int x, int y, int w, int h, RoofStyleType roof, bool interiorLight)
        {
            var existing = folder.GetComponentsInChildren<BuildingZone>(true);
            for (int i = 0; i < existing.Length; i++)
            {
                if (Vector2.Distance(existing[i].OriginTile, new Vector2(x, y)) < 1.5f)
                    return;
            }

            var go = new GameObject($"Building_{id}_{nameUk}");
            go.transform.SetParent(folder, false);
            go.transform.position = new Vector3(x, y, 0f);
            var z = go.AddComponent<BuildingZone>();
            z.BuildingId = id;
            z.BuildingNameUk = nameUk;
            z.LocationCategory = cat;
            z.SizeTiles = new Vector2Int(w, h);
            z.RoofStyle = roof;
            z.SpawnInteriorLight = interiorLight;
        }

        private static void CleanMissingScriptsInHierarchy(Transform root)
        {
            var all = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                var tr = all[i];
                if (tr == null) continue;
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(tr.gameObject);

                // Strip accidental SpikeTrapWorldObject components inherited when WorldInteractables.cs was split
                var staleTrap = tr.GetComponent<SpikeTrapWorldObject>();
                if (staleTrap != null && !tr.name.Contains("SpikeTrap"))
                {
                    Object.DestroyImmediate(staleTrap);
                }

                // Rebind any scene-embedded MonoScript references to their persistent .cs MonoScript assets on disk
                var behaviours = tr.GetComponents<MonoBehaviour>();
                for (int b = 0; b < behaviours.Length; b++)
                {
                    var mb = behaviours[b];
                    if (mb == null) continue;
                    var ms = MonoScript.FromMonoBehaviour(mb);
                    if (ms != null && AssetDatabase.Contains(ms)) continue;

                    string className = mb.GetType().Name;
                    string[] guids = AssetDatabase.FindAssets($"{className} t:MonoScript", new[] { "Assets/_LastBlock" });
                    for (int g = 0; g < guids.Length; g++)
                    {
                        var diskScript = AssetDatabase.LoadAssetAtPath<MonoScript>(AssetDatabase.GUIDToAssetPath(guids[g]));
                        if (diskScript != null && diskScript.GetClass() == mb.GetType())
                        {
                            var so = new SerializedObject(mb);
                            var prop = so.FindProperty("m_Script");
                            if (prop != null)
                            {
                                prop.objectReferenceValue = diskScript;
                                so.ApplyModifiedPropertiesWithoutUndo();
                            }
                            break;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Ensures every SpriteRenderer inside the authored sector references an imported Sprite asset on disk
        /// rather than a transient in-memory Sprite.Create object, preventing null sprites in Sector7D_AuthoredMap.prefab.
        /// </summary>
        public static int RebindPersistentAssetSpritesInHierarchy(Transform root)
        {
            int rebound = 0;
            var renderers = root.GetComponentsInChildren<SpriteRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                var sr = renderers[i];
                if (sr == null) continue;

                if (sr.sprite != null && AssetDatabase.Contains(sr.sprite))
                    continue;

                Sprite diskSprite = null;
                if (sr.sprite != null)
                {
                    if (sr.sprite.texture != null)
                    {
                        string texPath = AssetDatabase.GetAssetPath(sr.sprite.texture);
                        if (!string.IsNullOrEmpty(texPath))
                            diskSprite = AssetDatabase.LoadAssetAtPath<Sprite>(texPath);
                    }
                    if (diskSprite == null && !string.IsNullOrEmpty(sr.sprite.name))
                    {
                        diskSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Resources/Sprites/{sr.sprite.name}.png");
                    }
                }

                if (diskSprite == null)
                {
                    string inferredKey = InferSpriteKeyForObject(sr.gameObject);
                    if (!string.IsNullOrEmpty(inferredKey))
                        diskSprite = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Resources/Sprites/{inferredKey}.png");
                }

                if (diskSprite != null)
                {
                    sr.sprite = diskSprite;
                    EditorUtility.SetDirty(sr);
                    rebound++;
                }
            }
            return rebound;
        }

        private static string InferSpriteKeyForObject(GameObject go)
        {
            string n = go.name;
            if (n == "ContactShadow") return "Entities/fx_shadow_soft";
            if (n.Contains("Halo")) return "Entities/fx_light_halo";
            if (n == "BarricadeOverlay")
            {
                var parentPortal = go.transform.parent != null ? go.transform.parent.GetComponent<DoorAndWindowInteractable>() : null;
                if (parentPortal != null && parentPortal.BarricadeTier > 0)
                    return $"World/barricade_{Mathf.Clamp(parentPortal.BarricadeTier, 1, 3)}";
                return string.Empty;
            }

            var portal = go.GetComponent<DoorAndWindowInteractable>();
            if (portal != null)
            {
                if (portal.IsWindow)
                    return portal.IsGlassBroken ? "World/window_broken" : "World/window_intact";
                return portal.IsOpen ? "World/door_open" : "World/door_closed";
            }

            if (n.Contains("PineTree")) return "World/prop_tree_pine";
            if (n.Contains("TreeStump") || n.Contains("Stump")) return "World/prop_tree_stump";
            if (n.Contains("Reeds")) return "World/prop_reeds";
            if (n.Contains("BerryBush")) return "World/prop_berry_bush_full";
            if (n.Contains("Deadwood")) return "World/prop_deadwood";
            if (n.Contains("SharpStones")) return "World/prop_sharp_stones";
            if (n.Contains("Mushrooms")) return "World/prop_mushrooms";
            if (n.Contains("Herbs")) return "World/prop_herbs";
            if (n.Contains("Bush")) return "World/prop_bush";
            if (n.Contains("Streetlamp") || go.GetComponent<StreetLampMarker>() != null) return "World/prop_streetlamp";
            if (n.Contains("Bed") || go.GetComponent<BedRestInteractable>() != null) return "World/prop_bed";
            if (n.Contains("Pickup")) return "World/car_pickup_olive";
            if (n.Contains("Sedan") || n.Contains("Car")) return "World/car_sedan_rust";
            if (n.Contains("Sandbags")) return "World/prop_sandbags";
            if (n.Contains("Barrel") && !n.Contains("Rain")) return "World/prop_barrel_rust";
            if (n.Contains("Table")) return "World/prop_table_wood";
            if (n.Contains("Chair")) return "World/prop_chair";
            if (n.Contains("Scrap")) return "World/prop_scrap_pile";
            if (n.Contains("Rug")) return "World/decal_rug";
            if (n.Contains("Trash")) return "World/decal_trash";
            if (n.Contains("Blood")) return "Entities/decal_blood_1";

            var hazard = go.GetComponent<SurfaceHazardMarker>();
            if (hazard != null)
                return hazard.HazardSurface == SurfaceType.BrokenGlass ? "Tiles/tile_broken_glass" : "Tiles/tile_puddle";

            var station = go.GetComponent<WorldStation>();
            if (station != null)
            {
                return station.Kind switch
                {
                    StationKind.PortableGenerator => "World/prop_generator",
                    StationKind.FuelPump => "World/prop_fuel_pump",
                    StationKind.WaterSink => "World/prop_sink",
                    StationKind.RainBarrel => "World/prop_rain_barrel",
                    StationKind.Campfire => station.IsActive ? "World/prop_campfire_on" : "World/prop_campfire_off",
                    _ => "World/prop_crate"
                };
            }

            var cont = go.GetComponent<WorldContainer>();
            if (cont != null)
            {
                if (cont.IsRefrigerated || n.Contains("Fridge")) return "World/prop_fridge";
                if (n.Contains("Med") || n.Contains("Safe")) return "World/prop_med_cabinet";
                if (n.Contains("Corpse")) return "World/prop_corpse";
                if (n.Contains("Shelf")) return "World/prop_shelf";
                return "World/prop_crate";
            }

            return string.Empty;
        }

        /// <summary>
        /// Nudges any blocking prop/furniture placed directly on an indoor or outdoor window landing tile
        /// one cell into an adjacent free floor/ground tile so players can vault through every window.
        /// </summary>
        public static int UnblockWindowPortalsInTemplate(Transform template)
        {
            Tilemap wallsMap = null;
            Tilemap floorMap = null;
            var maps = template.GetComponentsInChildren<Tilemap>(true);
            for (int i = 0; i < maps.Length; i++)
            {
                if (maps[i].name == "WallsTilemap") wallsMap = maps[i];
                else if (maps[i].name == "FloorTilemap") floorMap = maps[i];
            }
            if (wallsMap == null) return 0;

            var occupied = new System.Collections.Generic.HashSet<Vector2Int>();
            var blockersByCell = new System.Collections.Generic.Dictionary<Vector2Int, Transform>();

            var allTransforms = template.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < allTransforms.Length; i++)
            {
                var tr = allTransforms[i];
                if (tr == null || tr == template || tr.parent == template) continue;
                if (tr.parent != null && tr.parent.parent != template) continue;
                if (tr.GetComponent<Tilemap>() != null || tr.GetComponent<BuildingZone>() != null) continue;

                var cell = new Vector2Int(Mathf.FloorToInt(tr.position.x), Mathf.FloorToInt(tr.position.y));
                bool isPortal = tr.GetComponent<DoorAndWindowInteractable>() != null;
                var col = tr.GetComponent<Collider2D>();
                bool blocksTile = !isPortal && ((col != null && !col.isTrigger) ||
                                                tr.GetComponent<WorldContainer>() != null ||
                                                tr.GetComponent<WorldStation>() != null ||
                                                tr.GetComponent<BedRestInteractable>() != null);

                if (isPortal || blocksTile)
                    occupied.Add(cell);
                if (blocksTile && !blockersByCell.ContainsKey(cell))
                    blockersByCell[cell] = tr;
            }

            int nudged = 0;
            var portals = template.GetComponentsInChildren<DoorAndWindowInteractable>(true);
            Vector2Int[] searchOffsets =
            {
                new Vector2Int(1, 0), new Vector2Int(-1, 0), new Vector2Int(0, 1), new Vector2Int(0, -1),
                new Vector2Int(1, 1), new Vector2Int(-1, 1), new Vector2Int(1, -1), new Vector2Int(-1, -1),
                new Vector2Int(2, 0), new Vector2Int(-2, 0), new Vector2Int(0, 2), new Vector2Int(0, -2)
            };

            for (int i = 0; i < portals.Length; i++)
            {
                var p = portals[i];
                if (p == null || !p.IsWindow) continue;

                int wx = Mathf.FloorToInt(p.transform.position.x);
                int wy = Mathf.FloorToInt(p.transform.position.y);
                bool verticalWall = wallsMap.HasTile(new Vector3Int(wx, wy + 1, 0)) || wallsMap.HasTile(new Vector3Int(wx, wy - 1, 0));

                Vector2Int[] landings = verticalWall
                    ? new[] { new Vector2Int(wx - 1, wy), new Vector2Int(wx + 1, wy) }
                    : new[] { new Vector2Int(wx, wy - 1), new Vector2Int(wx, wy + 1) };

                // If an interior partition wall forms a T-junction right behind this window, slide the window 1 cell along the wall
                if (wallsMap.HasTile(new Vector3Int(landings[0].x, landings[0].y, 0)) ||
                    wallsMap.HasTile(new Vector3Int(landings[1].x, landings[1].y, 0)))
                {
                    int[] slideSteps = { 1, -1, 2, -2 };
                    for (int s = 0; s < slideSteps.Length; s++)
                    {
                        int nwx = verticalWall ? wx : wx + slideSteps[s];
                        int nwy = verticalWall ? wy + slideSteps[s] : wy;
                        var nCell = new Vector2Int(nwx, nwy);
                        if (occupied.Contains(nCell) || !wallsMap.HasTile(new Vector3Int(nwx, nwy, 0)))
                            continue;

                        Vector2Int l0 = verticalWall ? new Vector2Int(nwx - 1, nwy) : new Vector2Int(nwx, nwy - 1);
                        Vector2Int l1 = verticalWall ? new Vector2Int(nwx + 1, nwy) : new Vector2Int(nwx, nwy + 1);
                        if (wallsMap.HasTile(new Vector3Int(l0.x, l0.y, 0)) || wallsMap.HasTile(new Vector3Int(l1.x, l1.y, 0)))
                            continue;

                        var winTile = wallsMap.GetTile(new Vector3Int(nwx, nwy, 0));
                        wallsMap.SetTile(new Vector3Int(wx, wy, 0), winTile);
                        wallsMap.SetTile(new Vector3Int(nwx, nwy, 0), null);
                        occupied.Remove(new Vector2Int(wx, wy));
                        occupied.Add(nCell);
                        p.transform.position = new Vector3(nwx + 0.5f, nwy + 0.5f, 0f);
                        EditorUtility.SetDirty(p.transform);
                        wx = nwx;
                        wy = nwy;
                        landings = new[] { l0, l1 };
                        nudged++;
                        break;
                    }
                }

                // Reserve both window landing tiles so another prop never moves onto them
                occupied.Add(landings[0]);
                occupied.Add(landings[1]);

                for (int side = 0; side < landings.Length; side++)
                {
                    Vector2Int land = landings[side];
                    if (!blockersByCell.TryGetValue(land, out var blocker) || blocker == null)
                        continue;

                    bool wasIndoor = floorMap != null && floorMap.HasTile(new Vector3Int(land.x, land.y, 0));
                    for (int k = 0; k < searchOffsets.Length; k++)
                    {
                        Vector2Int cand = land + searchOffsets[k];
                        if (occupied.Contains(cand)) continue;
                        if (wallsMap.HasTile(new Vector3Int(cand.x, cand.y, 0))) continue;
                        bool candIndoor = floorMap != null && floorMap.HasTile(new Vector3Int(cand.x, cand.y, 0));
                        if (candIndoor != wasIndoor) continue;

                        blockersByCell.Remove(land);
                        blocker.position = new Vector3(cand.x + 0.5f, cand.y + 0.5f, 0f);
                        EditorUtility.SetDirty(blocker);
                        occupied.Add(cand);
                        blockersByCell[cand] = blocker;
                        nudged++;
                        break;
                    }
                }
            }
            return nudged;
        }

        public static void BatchRepairSceneAndBackupPrefab()
        {
            EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            SaveAuthoredMapBackup();
        }

        private static int RepairMisplacedWallAndFloorTiles(Transform template)
        {
            Tilemap ground = null, floor = null, walls = null;
            var maps = template.GetComponentsInChildren<Tilemap>(true);
            for (int i = 0; i < maps.Length; i++)
            {
                if (maps[i].name == "GroundTilemap") ground = maps[i];
                else if (maps[i].name == "FloorTilemap") floor = maps[i];
                else if (maps[i].name == "WallsTilemap") walls = maps[i];
            }
            if (ground == null || floor == null || walls == null) return 0;

            int moved = 0;
            // Move any wall_* accidentally painted on Ground or Floor up to WallsTilemap
            moved += MoveMatchingTiles(ground, walls, key => key.Contains("wall_"));
            moved += MoveMatchingTiles(floor, walls, key => key.Contains("wall_"));
            // Move non-wall terrain/floor accidentally painted on WallsTilemap down to Floor/Ground
            moved += MoveMatchingTiles(walls, floor, key => key.Contains("floor") || key.Contains("creaky") || key.Contains("wood_bridge"));
            moved += MoveMatchingTiles(walls, ground, key => key.Contains("grass") || key.Contains("asphalt") || key.Contains("road") || key.Contains("dirt") || key.Contains("sidewalk") || key.Contains("water_") || key.Contains("sand_bank"));
            return moved;
        }

        private static int MoveMatchingTiles(Tilemap from, Tilemap to, System.Func<string, bool> predicate)
        {
            int count = 0;
            from.CompressBounds();
            var b = from.cellBounds;
            for (int x = b.xMin; x < b.xMax; x++)
            {
                for (int y = b.yMin; y < b.yMax; y++)
                {
                    var pos = new Vector3Int(x, y, 0);
                    var t = from.GetTile(pos);
                    if (t == null) continue;
                    string key = t.name.ToLowerInvariant();
                    if (predicate(key))
                    {
                        to.SetTile(pos, t);
                        from.SetTile(pos, null);
                        count++;
                    }
                }
            }
            return count;
        }

        public static void OpenTilePaletteAndSelectLayer(string tilemapName)
        {
            EnsureAllTileAssetsAndPalette();
            var paletteGo = AssetDatabase.LoadAssetAtPath<GameObject>(PaletteAssetPath);
            if (paletteGo != null)
                GridPaintingState.palette = paletteGo;

            var city = Object.FindAnyObjectByType<CityGenerator>();
            var template = city != null ? city.FindAuthoredTemplate() : null;
            if (template != null)
            {
                var maps = template.GetComponentsInChildren<Tilemap>(true);
                for (int i = 0; i < maps.Length; i++)
                {
                    if (maps[i].name == tilemapName)
                    {
                        GridPaintingState.scenePaintTarget = maps[i].gameObject;
                        Selection.activeGameObject = maps[i].gameObject;
                        break;
                    }
                }
            }

            EditorApplication.ExecuteMenuItem("Window/2D/Tile Palette");
            FocusSceneTab();
        }

        private static void EnsureSceneOpen()
        {
            var active = EditorSceneManager.GetActiveScene();
            if (active.path != MainScenePath)
            {
                if (!File.Exists(MainScenePath))
                    LastBlockProjectBuilder.BuildPrototypeSceneAndAssets();
                EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            }
        }

        private static void FocusSceneTab()
        {
            EditorWindow.FocusWindowIfItsOpen<SceneView>();
            SceneView.RepaintAll();
        }

        private static void FocusSceneViewOnSector()
        {
            var sv = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            if (sv != null)
            {
                sv.Focus();
                sv.in2DMode = true;
                sv.LookAt(new Vector3(44f, 44f, 0f), Quaternion.identity, 38f, true);
                sv.Repaint();
            }
        }

        public static void EnsureNewSpriteTextureImporters()
        {
            string[] newSpritePaths =
            {
                "Assets/Resources/Sprites/Tiles/tile_water_deep.png",
                "Assets/Resources/Sprites/Tiles/tile_water_shallow.png",
                "Assets/Resources/Sprites/Tiles/tile_sand_bank.png",
                "Assets/Resources/Sprites/Tiles/tile_wood_bridge.png",
                "Assets/Resources/Sprites/World/prop_fuel_pump.png",
                "Assets/Resources/Sprites/World/prop_tree_stump.png",
                "Assets/Resources/Sprites/World/prop_berry_bush_full.png",
                "Assets/Resources/Sprites/World/prop_berry_bush_empty.png",
                "Assets/Resources/Sprites/World/prop_mushrooms.png",
                "Assets/Resources/Sprites/World/prop_herbs.png",
                "Assets/Resources/Sprites/World/prop_deadwood.png",
                "Assets/Resources/Sprites/World/prop_sharp_stones.png",
                "Assets/Resources/Sprites/World/prop_reeds.png",
                "Assets/Resources/Sprites/Icons/icon_empty_fuel_can.png",
                "Assets/Resources/Sprites/Icons/icon_hammer.png",
                "Assets/Resources/Sprites/Icons/icon_stone_hammer.png",
                "Assets/Resources/Sprites/Icons/icon_stone_axe.png",
                "Assets/Resources/Sprites/Icons/icon_fishing_rod.png",
                "Assets/Resources/Sprites/Icons/icon_raw_fish.png",
                "Assets/Resources/Sprites/Icons/icon_cooked_fish.png",
                "Assets/Resources/Sprites/Icons/icon_berries.png",
                "Assets/Resources/Sprites/Icons/icon_mushroom.png",
                "Assets/Resources/Sprites/Icons/icon_cooked_mushroom.png",
                "Assets/Resources/Sprites/Icons/icon_herbs.png",
                "Assets/Resources/Sprites/Icons/icon_herbal_poultice.png",
                "Assets/Resources/Sprites/Icons/icon_wood_branch.png",
                "Assets/Resources/Sprites/Icons/icon_sharp_stone.png"
            };

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            for (int i = 0; i < newSpritePaths.Length; i++)
            {
                var importer = AssetImporter.GetAtPath(newSpritePaths[i]) as TextureImporter;
                if (importer == null) continue;

                bool changed = false;
                if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; changed = true; }
                if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; changed = true; }
                if (Mathf.Abs(importer.spritePixelsPerUnit - 32f) > 0.01f) { importer.spritePixelsPerUnit = 32f; changed = true; }
                if (importer.filterMode != FilterMode.Point) { importer.filterMode = FilterMode.Point; changed = true; }
                if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; changed = true; }
                if (!importer.isReadable) { importer.isReadable = true; changed = true; }

                TextureImporterSettings tis = new TextureImporterSettings();
                importer.ReadTextureSettings(tis);
                if (tis.spriteMeshType != SpriteMeshType.FullRect)
                {
                    tis.spriteMeshType = SpriteMeshType.FullRect;
                    importer.SetTextureSettings(tis);
                    changed = true;
                }

                if (changed)
                    importer.SaveAndReimport();
            }

            SpriteRegistry.ClearCache();
        }

        public static void EnsureAllTileAssetsAndPalette()
        {
            EnsureNewSpriteTextureImporters();
            Directory.CreateDirectory(TilesDir);

            string[] allTileNames =
            {
                "tile_grass", "tile_grass_2", "tile_grass_3", "tile_grass_flowers",
                "tile_dirt", "tile_dirt_2", "tile_sand_bank",
                "tile_water_deep", "tile_water_shallow", "tile_wood_bridge",
                "tile_asphalt", "tile_asphalt_2", "tile_asphalt_cracked",
                "tile_road_line", "tile_road_crosswalk",
                "tile_sidewalk", "tile_sidewalk_cracked",
                "tile_wood_floor", "tile_creaky_wood", "tile_pharmacy_floor", "tile_store_floor",
                "tile_bunker_floor", "tile_broken_glass", "tile_puddle",
                "wall_brick", "wall_concrete", "wall_wood",
                "roof_shingles", "roof_metal", "roof_concrete"
            };

            foreach (string tName in allTileNames)
            {
                string assetPath = $"{TilesDir}/{tName}.asset";
                Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(assetPath);
                if (tile == null)
                {
                    tile = ScriptableObject.CreateInstance<Tile>();
                    AssetDatabase.CreateAsset(tile, assetPath);
                }

                Sprite spr = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Resources/Sprites/Tiles/{tName}.png");
                if (spr == null)
                    spr = SpriteRegistry.GetSprite($"Tiles/{tName}");
                tile.sprite = spr;
                tile.colliderType = tName.StartsWith("wall_") ? Tile.ColliderType.Grid : Tile.ColliderType.None;
                EditorUtility.SetDirty(tile);
            }

            AssetDatabase.SaveAssets();

            // Create or update Sector7D_TilePalette.prefab
            GameObject paletteAsset = AssetDatabase.LoadAssetAtPath<GameObject>(PaletteAssetPath);
            if (paletteAsset == null)
            {
                paletteAsset = GridPaletteUtility.CreateNewPalette(
                    TilesDir,
                    "Sector7D_TilePalette",
                    GridLayout.CellLayout.Rectangle,
                    GridPalette.CellSizing.Automatic,
                    new Vector3(1f, 1f, 0f),
                    GridLayout.CellSwizzle.XYZ);
            }

            if (paletteAsset != null)
            {
                Material unlitMat = GetOrCreatePaletteUnlitMaterial();
                string actualPath = AssetDatabase.GetAssetPath(paletteAsset);
                GameObject contents = PrefabUtility.LoadPrefabContents(actualPath);
                var tm = contents.GetComponentInChildren<Tilemap>();
                var tr = contents.GetComponentInChildren<TilemapRenderer>();
                if (tr != null && unlitMat != null)
                {
                    tr.sharedMaterial = unlitMat;
                }

                if (tm != null)
                {
                    // Remove any stray prefabs accidentally dropped onto the Tile Palette window
                    for (int i = tm.transform.childCount - 1; i >= 0; i--)
                    {
                        Object.DestroyImmediate(tm.transform.GetChild(i).gameObject);
                    }

                    tm.ClearAllTiles();

                    // Row 5: Water, Shore & Wooden Bridges / Piers
                    PaintPaletteRow(tm, 5, new[] { "tile_water_deep", "tile_water_shallow", "tile_sand_bank", "tile_wood_bridge" });
                    // Row 4: Walls
                    PaintPaletteRow(tm, 4, new[] { "wall_brick", "wall_concrete", "wall_wood" });
                    // Row 3: Interior Floors
                    PaintPaletteRow(tm, 3, new[] { "tile_wood_floor", "tile_creaky_wood", "tile_pharmacy_floor", "tile_store_floor", "tile_bunker_floor" });
                    // Row 2: Roads & Sidewalks
                    PaintPaletteRow(tm, 2, new[] { "tile_asphalt", "tile_asphalt_2", "tile_asphalt_cracked", "tile_road_line", "tile_road_crosswalk", "tile_sidewalk", "tile_sidewalk_cracked" });
                    // Row 1: Grass & Dirt
                    PaintPaletteRow(tm, 1, new[] { "tile_grass", "tile_grass_2", "tile_grass_3", "tile_grass_flowers", "tile_dirt", "tile_dirt_2" });
                    // Row 0: Hazards & Roofs
                    PaintPaletteRow(tm, 0, new[] { "tile_broken_glass", "tile_puddle", "roof_shingles", "roof_concrete", "roof_metal" });
                }
                PrefabUtility.SaveAsPrefabAsset(contents, actualPath);
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static Material GetOrCreatePaletteUnlitMaterial()
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(PaletteUnlitMatPath);
            if (mat != null) return mat;

            Shader unlitShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (unlitShader == null)
                unlitShader = Shader.Find("Sprites/Default");
            if (unlitShader == null)
                return AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");

            mat = new Material(unlitShader) { name = "PaletteUnlit" };
            AssetDatabase.CreateAsset(mat, PaletteUnlitMatPath);
            AssetDatabase.SaveAssets();
            return mat;
        }

        private static void PaintPaletteRow(Tilemap tm, int y, string[] tileNames)
        {
            for (int x = 0; x < tileNames.Length; x++)
            {
                var tile = AssetDatabase.LoadAssetAtPath<Tile>($"{TilesDir}/{tileNames[x]}.asset");
                if (tile != null)
                    tm.SetTile(new Vector3Int(x, y, 0), tile);
            }
        }

        public static void GenerateLevelDesignPrefabs()
        {
            Directory.CreateDirectory(LevelPrefabsDir);

            // 1. Zones & Spawns
            CreateBuildingZonePrefab();
            CreatePlayerSpawnPrefab();
            CreateZombieSpawnPrefab("LD_ZombieSpawn_Auto", false, ZombieArchetype.Walker);
            CreateZombieSpawnPrefab("LD_ZombieSpawn_Sprinter", true, ZombieArchetype.Sprinter);
            CreateZombieSpawnPrefab("LD_ZombieSpawn_Hazmat", true, ZombieArchetype.ArmoredHazmat);

            // 2. Doors & Windows (drop directly onto walls!)
            CreatePortalPrefab("LD_Door", false, false, false, 0, "World/door_closed");
            CreatePortalPrefab("LD_Door_Locked", false, true, false, 0, "World/door_closed");
            CreatePortalPrefab("LD_Door_Barricaded", false, false, false, 2, "World/door_closed");
            CreatePortalPrefab("LD_Window", true, false, false, 0, "World/window_intact");
            CreatePortalPrefab("LD_Window_Broken", true, false, true, 0, "World/window_broken");

            // 3. Acoustic Surface Hazards
            CreateHazardPrefab("LD_Hazard_BrokenGlass", "Tiles/tile_broken_glass", SurfaceType.BrokenGlass, 5);
            CreateHazardPrefab("LD_Hazard_Puddle", "Tiles/tile_puddle", SurfaceType.Puddle, 2);

            // 4. Survival Stations & Lighting
            CreateStationPrefab("LD_Station_Generator", StationKind.PortableGenerator, "Резервний дизель-генератор", "World/prop_generator", false);
            CreateStationPrefab("LD_Station_FuelPump", StationKind.FuelPump, "Паливна колонка АЗС", "World/prop_fuel_pump", false);
            CreateStationPrefab("LD_Station_WaterSink", StationKind.WaterSink, "Водопровідний кран", "World/prop_sink", false);
            CreateStationPrefab("LD_Station_RainBarrel", StationKind.RainBarrel, "Бочка дощової води", "World/prop_rain_barrel", false);
            CreateStationPrefab("LD_Station_Campfire_Lit", StationKind.Campfire, "Таборове вогнище", "World/prop_campfire_on", true);
            CreateStationPrefab("LD_Station_Campfire_Off", StationKind.Campfire, "Згасле вогнище", "World/prop_campfire_off", false);
            CreateStreetlampPrefab();
            CreateBedPrefab();

            // 5. Loot Containers & Abandoned Cars
            CreateContainerPrefab("LD_Loot_Fridge", "Холодильник", "World/prop_fridge", true, LootPresetType.RefrigeratorPerishable, false);
            CreateContainerPrefab("LD_Loot_GroceryShelf", "Стелаж продуктів", "World/prop_shelf", false, LootPresetType.GroceryShelf, false);
            CreateContainerPrefab("LD_Loot_GasStationShelf", "Стелаж автотоварів АЗС", "World/prop_shelf", false, LootPresetType.GasStationShelf, false);
            CreateContainerPrefab("LD_Loot_MedCabinet", "Шафа медикаментів", "World/prop_med_cabinet", false, LootPresetType.PharmacyMedCabinet, false);
            CreateContainerPrefab("LD_Loot_SurgicalSafe", "Хірургічний сейф", "World/prop_med_cabinet", false, LootPresetType.SurgicalSafe, false);
            CreateContainerPrefab("LD_Loot_WarehouseCrate", "Ящик будматеріалів", "World/prop_crate", false, LootPresetType.WarehouseMaterials, false);
            CreateContainerPrefab("LD_Loot_FuelCrate", "Паливний резерв", "World/prop_crate", false, LootPresetType.FuelReserve, false);
            CreateContainerPrefab("LD_Loot_MilitaryCrate", "Армійський збройовий ящик", "World/prop_crate", false, LootPresetType.MilitaryArmory, false);
            CreateContainerPrefab("LD_Loot_AmmoCrate", "Армійський ящик боєприпасів", "World/prop_crate", false, LootPresetType.MilitaryAmmoCrate, false);
            CreateContainerPrefab("LD_Loot_ResidentialShelf", "Житлова шафа", "World/prop_shelf", false, LootPresetType.ResidentialRandom, true);
            CreateContainerPrefab("LD_Loot_Corpse", "Тіло загиблого", "World/prop_corpse", false, LootPresetType.SurvivorCorpse, true);
            CreateCarPrefab("LD_Car_Sedan", "World/car_sedan_rust");
            CreateCarPrefab("LD_Car_Pickup", "World/car_pickup_olive");

            // 6. Tactical Cover, Choppable Trees, Shoreline & Foraging Nodes
            CreatePropPrefab("LD_Cover_Sandbags", "World/prop_sandbags", true);
            CreatePropPrefab("LD_Cover_RustBarrel", "World/prop_barrel_rust", true);
            CreatePropPrefab("LD_Cover_TableWood", "World/prop_table_wood", true);
            CreatePropPrefab("LD_Prop_Chair", "World/prop_chair", false);
            CreatePropPrefab("LD_Prop_ScrapPile", "World/prop_scrap_pile", true);
            CreateChoppablePinePrefab("LD_Prop_PineTree", "World/prop_tree_pine");
            CreateDecalPrefab("LD_Prop_TreeStump", "World/prop_tree_stump", 4);
            CreatePropPrefab("LD_Prop_Bush", "World/prop_bush", false, new Vector2(0.5f, 0.35f));
            CreatePropPrefab("LD_Prop_Reeds", "World/prop_reeds", false);
            CreateForagePrefab("LD_Forage_BerryBush", ForageResourceKind.BerryBush, "World/prop_berry_bush_full");
            CreateForagePrefab("LD_Forage_Deadwood", ForageResourceKind.Deadwood, "World/prop_deadwood");
            CreateForagePrefab("LD_Forage_SharpStones", ForageResourceKind.SharpStones, "World/prop_sharp_stones");
            CreateForagePrefab("LD_Forage_Mushrooms", ForageResourceKind.WildMushrooms, "World/prop_mushrooms");
            CreateForagePrefab("LD_Forage_Herbs", ForageResourceKind.MedicinalHerbs, "World/prop_herbs");
            CreateDecalPrefab("LD_Decal_Rug", "World/decal_rug", 0);
            CreateDecalPrefab("LD_Decal_Trash", "World/decal_trash", 2);
            CreateDecalPrefab("LD_Decal_Blood", "Entities/decal_blood_1", 3);

            AssetDatabase.SaveAssets();
        }

        private static Sprite LoadEditorSprite(string relativePath)
        {
            Sprite spr = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Resources/Sprites/{relativePath}.png");
            return spr != null ? spr : SpriteRegistry.GetSprite(relativePath);
        }

        private static void SaveTempPrefab(GameObject go, string fileName)
        {
            PrefabUtility.SaveAsPrefabAsset(go, $"{LevelPrefabsDir}/{fileName}.prefab");
            Object.DestroyImmediate(go);
        }

        private static void CreateBuildingZonePrefab()
        {
            var go = new GameObject("LD_BuildingZone");
            var z = go.AddComponent<BuildingZone>();
            z.BuildingId = 10;
            z.BuildingNameUk = "Нова споруда";
            z.LocationCategory = "Residential";
            z.SizeTiles = new Vector2Int(12, 10);
            z.RoofStyle = RoofStyleType.Concrete;
            SaveTempPrefab(go, "LD_BuildingZone");
        }

        private static void CreatePlayerSpawnPrefab()
        {
            var go = new GameObject("LD_PlayerSpawn");
            go.AddComponent<PlayerSpawnMarker>();
            SaveTempPrefab(go, "LD_PlayerSpawn");
        }

        private static void CreateZombieSpawnPrefab(string name, bool force, ZombieArchetype arch)
        {
            var go = new GameObject(name);
            var zm = go.AddComponent<ZombieSpawnMarker>();
            zm.ForceArchetype = force;
            zm.Archetype = arch;
            SaveTempPrefab(go, name);
        }

        private static void CreatePortalPrefab(string name, bool isWindow, bool isLocked, bool brokenGlass, int barricadeTier, string previewSprite)
        {
            var go = new GameObject(name);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadEditorSprite(previewSprite);
            sr.sortingLayerName = GameConstants.SortEntities;
            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(0.96f, 0.96f);
            var p = go.AddComponent<DoorAndWindowInteractable>();
            p.IsWindow = isWindow;
            p.IsLocked = isLocked;
            p.IsGlassBroken = brokenGlass;
            p.BarricadeTier = barricadeTier;

            if (barricadeTier > 0)
            {
                var barGo = new GameObject("BarricadeOverlay");
                barGo.transform.SetParent(go.transform, false);
                var bSr = barGo.AddComponent<SpriteRenderer>();
                bSr.sprite = LoadEditorSprite($"World/barricade_{Mathf.Clamp(barricadeTier, 1, 3)}");
                bSr.sortingLayerName = GameConstants.SortEntities;
                bSr.sortingOrder = 2;
            }
            SaveTempPrefab(go, name);
        }

        private static void CreateHazardPrefab(string name, string spritePath, SurfaceType hazard, int order)
        {
            var go = new GameObject(name);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadEditorSprite(spritePath);
            sr.sortingLayerName = GameConstants.SortDecals;
            sr.sortingOrder = order;
            var m = go.AddComponent<SurfaceHazardMarker>();
            m.HazardSurface = hazard;
            SaveTempPrefab(go, name);
        }

        private static GameObject BuildBasePropObject(string name, string spritePath, bool blocksMovement)
        {
            var go = new GameObject(name);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadEditorSprite(spritePath);
            sr.sortingLayerName = GameConstants.SortEntities;
            var ys = go.AddComponent<YSortRenderer>();
            ys.IsStaticProp = true;

            bool isTree = spritePath.Contains("tree");
            var shadowGo = new GameObject("ContactShadow");
            shadowGo.transform.SetParent(go.transform, false);
            shadowGo.transform.localPosition = isTree ? new Vector3(0.06f, -0.04f, 0f) : new Vector3(0.04f, -0.14f, 0f);
            shadowGo.transform.localScale = isTree ? new Vector3(1.35f, 0.85f, 1f) : new Vector3(0.95f, 0.62f, 1f);
            var shSr = shadowGo.AddComponent<SpriteRenderer>();
            shSr.sprite = LoadEditorSprite("Entities/fx_shadow_soft");
            shSr.sortingLayerName = GameConstants.SortShadows;
            shSr.color = new Color(0f, 0f, 0f, isTree ? 0.52f : 0.44f);

            if (blocksMovement)
            {
                go.layer = GameConstants.LayerLowObstacles;
                var col = go.AddComponent<BoxCollider2D>();
                col.size = new Vector2(0.82f, 0.72f);
            }
            return go;
        }

        private static void CreateStationPrefab(string name, StationKind kind, string titleUk, string spritePath, bool startActive)
        {
            var go = BuildBasePropObject(name, spritePath, true);
            if (kind == StationKind.FuelPump)
            {
                var col = go.GetComponent<BoxCollider2D>();
                if (col != null)
                {
                    col.size = new Vector2(0.90f, 0.48f);
                    col.offset = new Vector2(0f, 0.02f);
                }
                var shadow = go.transform.Find("ContactShadow");
                if (shadow != null)
                {
                    shadow.localPosition = new Vector3(0.03f, -0.06f, 0f);
                    shadow.localScale = new Vector3(1.0f, 0.48f, 1f);
                }
            }
            var st = go.AddComponent<WorldStation>();
            st.Kind = kind;
            st.TitleUk = titleUk;
            st.IsActive = startActive;
            st.LinkedBuildingId = -1;
            SaveTempPrefab(go, name);
        }

        private static void CreateStreetlampPrefab()
        {
            var go = BuildBasePropObject("LD_Streetlamp", "World/prop_streetlamp", true);
            go.AddComponent<StreetLampMarker>();

            var lGo = new GameObject("StreetLight2D");
            lGo.transform.SetParent(go.transform, false);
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

            SaveTempPrefab(go, "LD_Streetlamp");
        }

        private static void CreateBedPrefab()
        {
            var go = BuildBasePropObject("LD_Bed", "World/prop_bed", true);
            go.AddComponent<BedRestInteractable>();
            SaveTempPrefab(go, "LD_Bed");
        }

        private static void CreateContainerPrefab(string name, string titleUk, string spritePath, bool isFridge, LootPresetType preset, bool loreNote)
        {
            var go = BuildBasePropObject(name, spritePath, true);
            go.tag = "Container";
            var cont = go.AddComponent<WorldContainer>();
            cont.ContainerTitleUk = titleUk;
            cont.IsRefrigerated = isFridge;
            cont.BuildingId = -1;

            var cfg = go.AddComponent<AuthoredLootConfig>();
            cfg.Preset = preset;
            cfg.SpawnLoreNote = loreNote;

            SaveTempPrefab(go, name);
        }

        private static void CreateCarPrefab(string name, string spritePath)
        {
            var go = new GameObject(name);
            go.layer = GameConstants.LayerLowObstacles;
            go.tag = "Container";

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadEditorSprite(spritePath);
            sr.sortingLayerName = GameConstants.SortEntities;
            var ys = go.AddComponent<YSortRenderer>();
            ys.IsStaticProp = true;

            var shadowGo = new GameObject("ContactShadow");
            shadowGo.transform.SetParent(go.transform, false);
            shadowGo.transform.localPosition = new Vector3(0.05f, -0.10f, 0f);
            shadowGo.transform.localScale = new Vector3(2.35f, 1.18f, 1f);
            var shSr = shadowGo.AddComponent<SpriteRenderer>();
            shSr.sprite = LoadEditorSprite("Entities/fx_shadow_soft");
            shSr.sortingLayerName = GameConstants.SortShadows;
            shSr.color = new Color(0f, 0f, 0f, 0.56f);

            var col = go.AddComponent<BoxCollider2D>();
            col.size = new Vector2(1.85f, 0.88f);

            var cont = go.AddComponent<WorldContainer>();
            cont.ContainerTitleUk = "Багажник покинутого авто";
            var cfg = go.AddComponent<AuthoredLootConfig>();
            cfg.Preset = LootPresetType.AbandonedCarTrunk;

            SaveTempPrefab(go, name);
        }

        private static void CreatePropPrefab(string name, string spritePath, bool blocksMovement, Vector2? _ = null)
        {
            var go = BuildBasePropObject(name, spritePath, blocksMovement);
            SaveTempPrefab(go, name);
        }

        private static void CreateChoppablePinePrefab(string name, string spritePath)
        {
            var go = BuildBasePropObject(name, spritePath, true);
            go.AddComponent<ChoppableTree>();
            SaveTempPrefab(go, name);
        }

        private static void CreateForagePrefab(string name, ForageResourceKind kind, string spritePath)
        {
            var go = new GameObject(name);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadEditorSprite(spritePath);
            sr.sortingLayerName = GameConstants.SortEntities;
            var ys = go.AddComponent<YSortRenderer>();
            ys.IsStaticProp = true;

            if (kind == ForageResourceKind.BerryBush)
            {
                var shadowGo = new GameObject("ContactShadow");
                shadowGo.transform.SetParent(go.transform, false);
                shadowGo.transform.localPosition = new Vector3(0.03f, -0.10f, 0f);
                shadowGo.transform.localScale = new Vector3(0.82f, 0.52f, 1f);
                var shSr = shadowGo.AddComponent<SpriteRenderer>();
                shSr.sprite = LoadEditorSprite("Entities/fx_shadow_soft");
                shSr.sortingLayerName = GameConstants.SortShadows;
                shSr.color = new Color(0f, 0f, 0f, 0.38f);
            }

            var trig = go.AddComponent<CircleCollider2D>();
            trig.isTrigger = true;
            trig.radius = 0.48f;

            var node = go.AddComponent<ForageableNode>();
            node.Kind = kind;
            SaveTempPrefab(go, name);
        }

        private static void CreateDecalPrefab(string name, string spritePath, int sortingOrder)
        {
            var go = new GameObject(name);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadEditorSprite(spritePath);
            sr.sortingLayerName = GameConstants.SortDecals;
            sr.sortingOrder = sortingOrder;
            SaveTempPrefab(go, name);
        }

        // ====================================================================
        // EXPANSION INSTALLER: GAS STATION, NW RIVER + BIG ISLAND, SE LAKE & FORAGING
        // ====================================================================

        [MenuItem("LAST BLOCK/Режим левел-дизайнера/7. ⛽🌲 Розмістити заготовку АЗС, річки, озера та збиральництва", priority = 40)]
        public static void InstallGasStationWaterAndForagingTemplate()
        {
            if (EditorApplication.isPlaying)
            {
                Debug.LogWarning("[LAST BLOCK] Вийдіть із режиму Play перед оновленням карти.");
                return;
            }

            EnsureSceneOpen();
            EnsureAllTileAssetsAndPalette();
            GenerateLevelDesignPrefabs();

            var city = Object.FindAnyObjectByType<CityGenerator>();
            var template = city != null ? city.FindAuthoredTemplate() : null;
            if (template == null)
            {
                Debug.LogWarning("[LAST BLOCK] Не знайдено Sector7D_AuthoredTemplate у сцені.");
                return;
            }

            Undo.RegisterFullObjectHierarchyUndo(template.gameObject, "Install Gas Station, River, Lake & Foraging");

            Tilemap groundMap = null, floorMap = null, wallsMap = null;
            var maps = template.GetComponentsInChildren<Tilemap>(true);
            for (int i = 0; i < maps.Length; i++)
            {
                if (maps[i].name == "GroundTilemap") groundMap = maps[i];
                else if (maps[i].name == "FloorTilemap") floorMap = maps[i];
                else if (maps[i].name == "WallsTilemap") wallsMap = maps[i];
            }
            if (groundMap == null || floorMap == null || wallsMap == null) return;

            Transform buildingsFolder = template.Find("1_Buildings_Zones") ?? template;
            Transform portalsFolder = template.Find("2_Doors_And_Windows") ?? template;
            Transform containersFolder = template.Find("3_Loot_Containers") ?? template;
            Transform stationsFolder = template.Find("4_Stations_And_Lighting") ?? template;
            Transform propsFolder = template.Find("5_Props_And_Hazards") ?? template;
            Transform spawnsFolder = template.Find("6_Spawns") ?? template;

            Tile LoadTile(string name) => AssetDatabase.LoadAssetAtPath<Tile>($"{TilesDir}/{name}.asset");
            Tile tGrass = LoadTile("tile_grass");
            Tile tGrass2 = LoadTile("tile_grass_2");
            Tile tDirt = LoadTile("tile_dirt");
            Tile tBank = LoadTile("tile_sand_bank");
            Tile tWaterDeep = LoadTile("tile_water_deep");
            Tile tWaterShallow = LoadTile("tile_water_shallow");
            Tile tBridge = LoadTile("tile_wood_bridge");
            Tile tAsphalt = LoadTile("tile_asphalt");
            Tile tAsphalt2 = LoadTile("tile_asphalt_2");
            Tile tAsphaltCracked = LoadTile("tile_asphalt_cracked");
            Tile tSidewalk = LoadTile("tile_sidewalk");
            Tile tStoreFloor = LoadTile("tile_store_floor");
            Tile tWallConcrete = LoadTile("wall_concrete");

            // Helper: clear previous expansion objects or background trees inside target rects so re-running never duplicates
            ClearObjectsInRect(template, new RectInt(68, 29, 15, 12)); // Gas Station footprint
            ClearObjectsInRect(template, new RectInt(1, 52, 15, 35));  // NW River + Expanded Forest Island
            ClearObjectsInRect(template, new RectInt(73, 2, 14, 10));  // SE Lake + Pier

            // Also remove previous scattered starter foraging nodes tagged with [Exp] prefix
            var allTr = template.GetComponentsInChildren<Transform>(true);
            for (int i = allTr.Length - 1; i >= 0; i--)
            {
                if (allTr[i] != null && allTr[i].name.EndsWith("_Exp"))
                    Object.DestroyImmediate(allTr[i].gameObject);
            }

            // Ensure all existing pine trees in the scene have ChoppableTree attached
            AuthoredSectorScanner.RepairAndAttachComponents(template);

            // ---------------- A. АЗС «НАФТА-7» (X: 68..81, Y: 30..40) ----------------
            for (int x = 68; x <= 81; x++)
            {
                for (int y = 30; y <= 39; y++)
                {
                    floorMap.SetTile(new Vector3Int(x, y, 0), null);
                    wallsMap.SetTile(new Vector3Int(x, y, 0), null);
                    Tile roadTile = ((x + y) % 5 == 0) ? tAsphaltCracked : (((x * 3 + y) % 2 == 0) ? tAsphalt : tAsphalt2);
                    groundMap.SetTile(new Vector3Int(x, y, 0), roadTile);
                }
            }
            // Curb & dual driveway entrances cutting through South sidewalk of East highway (Y = 40)
            for (int x = 69; x <= 72; x++) groundMap.SetTile(new Vector3Int(x, 40, 0), tAsphalt);
            for (int x = 73; x <= 77; x++) groundMap.SetTile(new Vector3Int(x, 40, 0), tSidewalk);
            for (int x = 78; x <= 80; x++) groundMap.SetTile(new Vector3Int(x, 40, 0), tAsphalt2);

            // Concrete island plinth under the 2 Fuel Pumps (X: 69..73, Y: 35)
            for (int x = 69; x <= 73; x++)
                groundMap.SetTile(new Vector3Int(x, 35, 0), tSidewalk);

            // Gas Station Kiosk Building_9 (X: 75..81, Y: 30..35, 7x6 tiles, Metal roof)
            for (int x = 75; x <= 81; x++)
            {
                for (int y = 30; y <= 35; y++)
                {
                    bool border = x == 75 || x == 81 || y == 30 || y == 35;
                    floorMap.SetTile(new Vector3Int(x, y, 0), tStoreFloor);
                    if (border)
                        wallsMap.SetTile(new Vector3Int(x, y, 0), tWallConcrete);
                }
            }

            var b9Zone = SpawnLdPrefab("LD_BuildingZone", buildingsFolder, new Vector3(75f, 30f, 0f), "Building_9_GasStation");
            if (b9Zone != null)
            {
                var bz = b9Zone.GetComponent<BuildingZone>();
                if (bz != null)
                {
                    bz.BuildingId = 9;
                    bz.BuildingNameUk = "АЗС «НАФТА-7»";
                    bz.LocationCategory = "Store";
                    bz.SizeTiles = new Vector2Int(7, 6);
                    bz.RoofStyle = RoofStyleType.Metal;
                    bz.SpawnInteriorLight = true;
                    EditorUtility.SetDirty(bz);
                }
            }

            // Kiosk door & windows (west door facing pumps, west storefront window, north highway window)
            SpawnLdPrefab("LD_Door", portalsFolder, new Vector3(75.5f, 33.5f, 0f), "LD_Door_GasKiosk_Exp");
            SpawnLdPrefab("LD_Window", portalsFolder, new Vector3(75.5f, 31.5f, 0f), "LD_Window_GasKioskWest_Exp");
            SpawnLdPrefab("LD_Window", portalsFolder, new Vector3(78.5f, 35.5f, 0f), "LD_Window_GasKioskNorth_Exp");

            // 2 Fuel Pumps on open forecourt island + streetlamp + parked car + kiosk interior shelves
            var pump1 = SpawnLdPrefab("LD_Station_FuelPump", stationsFolder, new Vector3(70.5f, 35.5f, 0f), "LD_Station_FuelPump_1_Exp");
            var pump2 = SpawnLdPrefab("LD_Station_FuelPump", stationsFolder, new Vector3(72.5f, 35.5f, 0f), "LD_Station_FuelPump_2_Exp");
            if (pump1 != null && pump1.GetComponent<WorldStation>() != null) pump1.GetComponent<WorldStation>().LinkedBuildingId = 9;
            if (pump2 != null && pump2.GetComponent<WorldStation>() != null) pump2.GetComponent<WorldStation>().LinkedBuildingId = 9;

            SpawnLdPrefab("LD_Streetlamp", stationsFolder, new Vector3(68.5f, 39.5f, 0f), "LD_Streetlamp_GasStation_Exp");
            SpawnLdPrefab("LD_Car_Pickup", containersFolder, new Vector3(70.0f, 31.5f, 0f), "LD_Car_Pickup_GasStation_Exp");
            SpawnLdPrefab("LD_Cover_RustBarrel", propsFolder, new Vector3(74.5f, 30.5f, 0f), "LD_Cover_RustBarrel_Gas_Exp");
            SpawnLdPrefab("LD_Hazard_Puddle", propsFolder, new Vector3(71.5f, 37.5f, 0f), "LD_Hazard_Puddle_Gas_Exp");

            SpawnLdPrefab("LD_Loot_GasStationShelf", containersFolder, new Vector3(78.5f, 34.5f, 0f), "LD_Loot_GasStationShelf_1_Exp");
            SpawnLdPrefab("LD_Loot_GasStationShelf", containersFolder, new Vector3(80.5f, 34.5f, 0f), "LD_Loot_GasStationShelf_2_Exp");
            SpawnLdPrefab("LD_Loot_FuelCrate", containersFolder, new Vector3(80.5f, 31.5f, 0f), "LD_Loot_FuelCrate_Gas_Exp");
            SpawnLdPrefab("LD_Cover_TableWood", propsFolder, new Vector3(77.5f, 32.5f, 0f), "LD_Cover_TableWood_GasCounter_Exp");
            SpawnLdPrefab("LD_ZombieSpawn_Auto", spawnsFolder, new Vector3(79.5f, 32.5f, 0f), "LD_ZombieSpawn_GasKiosk_Exp");
            SpawnLdPrefab("LD_ZombieSpawn_Auto", spawnsFolder, new Vector3(71.5f, 38.5f, 0f), "LD_ZombieSpawn_GasForecourt_Exp");

            // ---------------- B. ПІВНІЧНО-ЗАХІДНА РІЧКА + ВЕЛИКИЙ ЛІСОВИЙ ОСТРІВЕЦЬ (X: 1..15, Y: 52..86) ----------------
            for (int x = 1; x <= 15; x++)
            {
                for (int y = 52; y <= 86; y++)
                {
                    floorMap.SetTile(new Vector3Int(x, y, 0), null);
                    float riverCenterX;
                    if (y >= 64)
                    {
                        riverCenterX = 13.4f + 0.65f * Mathf.Sin((y - 64) * 0.28f);
                    }
                    else
                    {
                        float t = (64f - y) / 11.5f; // y=64 -> 0, y=52.5 -> 1
                        riverCenterX = Mathf.Lerp(13.4f, 0.5f, Mathf.Clamp01(t * t * 0.35f + t * 0.65f));
                    }

                    // Smooth distance to curved river centerline
                    float minDist = Mathf.Abs(x - riverCenterX);
                    if (y < 66)
                    {
                        // Also check vertical distance to bend so diagonal curve has uniform width
                        for (int sy = Mathf.Max(52, y - 3); sy <= Mathf.Min(68, y + 3); sy++)
                        {
                            float cx = sy >= 64
                                ? 13.4f + 0.65f * Mathf.Sin((sy - 64) * 0.28f)
                                : Mathf.Lerp(13.4f, 0.5f, Mathf.Clamp01(((64f - sy) / 11.5f) * ((64f - sy) / 11.5f) * 0.35f + ((64f - sy) / 11.5f) * 0.65f));
                            float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - sy) * (y - sy));
                            if (d < minDist) minDist = d;
                        }
                    }

                    var cellPos = new Vector3Int(x, y, 0);
                    if (minDist <= 1.25f)
                        groundMap.SetTile(cellPos, tWaterDeep);
                    else if (minDist <= 2.10f)
                        groundMap.SetTile(cellPos, tWaterShallow);
                    else if (minDist <= 2.95f)
                        groundMap.SetTile(cellPos, tBank);
                    else
                        groundMap.SetTile(cellPos, ((x * 7 + y * 3) % 3 == 0) ? tGrass2 : tGrass);
                }
            }

            // Wooden 2-tile wide bridge across NW river at Y = 68..69 (connects mainland X=15 to Island X=10)
            for (int y = 68; y <= 69; y++)
            {
                for (int x = 11; x <= 15; x++)
                    floorMap.SetTile(new Vector3Int(x, y, 0), tBridge);
                groundMap.SetTile(new Vector3Int(10, y, 0), tDirt);
                groundMap.SetTile(new Vector3Int(9, y, 0), tDirt);
                if (groundMap.GetTile(new Vector3Int(16, y, 0)) != null)
                    groundMap.SetTile(new Vector3Int(15, y, 0), tDirt);
            }

            // Small wooden fishing jetty sticking out into the river from the island side (X: 10..11, Y: 76)
            floorMap.SetTile(new Vector3Int(11, 76, 0), tBridge);
            floorMap.SetTile(new Vector3Int(12, 76, 0), tBridge);

            // Populate Expanded NW Forest Island (X: 2..10, Y: 58..85) with Choppable Pines, Foraging & Hunter Camp
            Vector2Int[] islandPines =
            {
                new Vector2Int(3, 84), new Vector2Int(6, 85), new Vector2Int(9, 83),
                new Vector2Int(2, 80), new Vector2Int(5, 79), new Vector2Int(8, 80),
                new Vector2Int(3, 75), new Vector2Int(7, 74), new Vector2Int(2, 70),
                new Vector2Int(5, 71), new Vector2Int(3, 66), new Vector2Int(6, 64),
                new Vector2Int(2, 61), new Vector2Int(5, 59)
            };
            for (int i = 0; i < islandPines.Length; i++)
                SpawnLdPrefab("LD_Prop_PineTree", propsFolder, new Vector3(islandPines[i].x + 0.5f, islandPines[i].y + 0.5f, 0f), $"LD_Prop_PineTree_Island_{i}_Exp");

            // Hunter's forgotten island clearing (X: 5..7, Y: 76..77)
            SpawnLdPrefab("LD_Station_Campfire_Off", stationsFolder, new Vector3(6.5f, 76.5f, 0f), "LD_Station_Campfire_Island_Exp");
            SpawnLdPrefab("LD_Prop_TreeStump", propsFolder, new Vector3(5.5f, 76.5f, 0f), "LD_Prop_TreeStump_Island_Exp");
            SpawnLdPrefab("LD_Loot_Corpse", containersFolder, new Vector3(4.5f, 77.5f, 0f), "LD_Loot_Corpse_Island_Exp");

            // Rich Island Foraging Nodes (Berries, Mushrooms, Herbs, Deadwood, River Stones & Reeds)
            Vector2Int[] islandBerries = { new Vector2Int(4, 82), new Vector2Int(8, 78), new Vector2Int(4, 68), new Vector2Int(7, 62) };
            for (int i = 0; i < islandBerries.Length; i++)
                SpawnLdPrefab("LD_Forage_BerryBush", propsFolder, new Vector3(islandBerries[i].x + 0.5f, islandBerries[i].y + 0.5f, 0f), $"LD_Forage_BerryBush_Isl_{i}_Exp");

            Vector2Int[] islandDeadwood = { new Vector2Int(6, 82), new Vector2Int(4, 73), new Vector2Int(7, 66), new Vector2Int(3, 63) };
            for (int i = 0; i < islandDeadwood.Length; i++)
                SpawnLdPrefab("LD_Forage_Deadwood", propsFolder, new Vector3(islandDeadwood[i].x + 0.5f, islandDeadwood[i].y + 0.5f, 0f), $"LD_Forage_Deadwood_Isl_{i}_Exp");

            Vector2Int[] islandStones = { new Vector2Int(10, 81), new Vector2Int(10, 73), new Vector2Int(9, 64), new Vector2Int(5, 57) };
            for (int i = 0; i < islandStones.Length; i++)
                SpawnLdPrefab("LD_Forage_SharpStones", propsFolder, new Vector3(islandStones[i].x + 0.5f, islandStones[i].y + 0.5f, 0f), $"LD_Forage_SharpStones_Isl_{i}_Exp");

            SpawnLdPrefab("LD_Forage_Mushrooms", propsFolder, new Vector3(3.5f, 78.5f, 0f), "LD_Forage_Mushrooms_Isl_1_Exp");
            SpawnLdPrefab("LD_Forage_Mushrooms", propsFolder, new Vector3(6.5f, 72.5f, 0f), "LD_Forage_Mushrooms_Isl_2_Exp");
            SpawnLdPrefab("LD_Forage_Herbs", propsFolder, new Vector3(8.5f, 84.5f, 0f), "LD_Forage_Herbs_Isl_1_Exp");
            SpawnLdPrefab("LD_Forage_Herbs", propsFolder, new Vector3(4.5f, 64.5f, 0f), "LD_Forage_Herbs_Isl_2_Exp");

            Vector2Int[] riverReeds = { new Vector2Int(11, 83), new Vector2Int(11, 78), new Vector2Int(11, 71), new Vector2Int(10, 65), new Vector2Int(6, 56) };
            for (int i = 0; i < riverReeds.Length; i++)
                SpawnLdPrefab("LD_Prop_Reeds", propsFolder, new Vector3(riverReeds[i].x + 0.5f, riverReeds[i].y + 0.5f, 0f), $"LD_Prop_Reeds_River_{i}_Exp");

            // ---------------- C. ПІВДЕННО-СХІДНЕ ЛІСОВЕ ОЗЕРО З ПІРСОМ (X: 73..85, Y: 2..11) ----------------
            Vector2 lakeCenter = new Vector2(79.5f, 6.2f);
            for (int x = 73; x <= 85; x++)
            {
                for (int y = 2; y <= 11; y++)
                {
                    floorMap.SetTile(new Vector3Int(x, y, 0), null);
                    float nx = (x + 0.5f - lakeCenter.x) / 5.2f;
                    float ny = (y + 0.5f - lakeCenter.y) / 3.7f;
                    float wobble = 0.08f * Mathf.Sin(x * 0.9f + y * 1.1f);
                    float d = Mathf.Sqrt(nx * nx + ny * ny) + wobble;

                    var pos = new Vector3Int(x, y, 0);
                    if (d <= 0.66f)
                        groundMap.SetTile(pos, tWaterDeep);
                    else if (d <= 0.92f)
                        groundMap.SetTile(pos, tWaterShallow);
                    else if (d <= 1.14f)
                        groundMap.SetTile(pos, tBank);
                }
            }

            // Wooden Fishing Pier extending from NW shore (X: 75..76, Y: 9 -> Y: 7) + dirt trail toward southern camp
            for (int y = 7; y <= 9; y++)
            {
                floorMap.SetTile(new Vector3Int(76, y, 0), tBridge);
            }
            groundMap.SetTile(new Vector3Int(76, 10, 0), tDirt);
            groundMap.SetTile(new Vector3Int(75, 11, 0), tDirt);
            groundMap.SetTile(new Vector3Int(74, 12, 0), tDirt);

            SpawnLdPrefab("LD_Prop_Reeds", propsFolder, new Vector3(74.5f, 6.5f, 0f), "LD_Prop_Reeds_Lake_1_Exp");
            SpawnLdPrefab("LD_Prop_Reeds", propsFolder, new Vector3(83.5f, 8.5f, 0f), "LD_Prop_Reeds_Lake_2_Exp");
            SpawnLdPrefab("LD_Prop_Reeds", propsFolder, new Vector3(78.5f, 2.5f, 0f), "LD_Prop_Reeds_Lake_3_Exp");
            SpawnLdPrefab("LD_Forage_SharpStones", propsFolder, new Vector3(74.5f, 8.5f, 0f), "LD_Forage_SharpStones_Lake_Exp");
            SpawnLdPrefab("LD_Forage_BerryBush", propsFolder, new Vector3(84.5f, 10.5f, 0f), "LD_Forage_BerryBush_Lake_Exp");
            SpawnLdPrefab("LD_Forage_Herbs", propsFolder, new Vector3(73.5f, 4.5f, 0f), "LD_Forage_Herbs_Lake_Exp");

            // ---------------- D. ДОДАТКОВІ ТОЧКИ ЗБИРАЛЬНИЦТВА БІЛЯ СТАРТОВОЇ ХАТИНИ ТА В ЛІСАХ ----------------
            // So the player can find branches & sharp stones on Day 1 to craft improvised stone axe & hammer!
            SpawnLdPrefab("LD_Forage_Deadwood", propsFolder, new Vector3(6.5f, 22.5f, 0f), "LD_Forage_Deadwood_SW1_Exp");
            SpawnLdPrefab("LD_Forage_SharpStones", propsFolder, new Vector3(8.5f, 24.5f, 0f), "LD_Forage_SharpStones_SW1_Exp");
            SpawnLdPrefab("LD_Forage_BerryBush", propsFolder, new Vector3(5.5f, 27.5f, 0f), "LD_Forage_BerryBush_SW1_Exp");
            SpawnLdPrefab("LD_Forage_Deadwood", propsFolder, new Vector3(22.5f, 8.5f, 0f), "LD_Forage_Deadwood_SW2_Exp");
            SpawnLdPrefab("LD_Forage_SharpStones", propsFolder, new Vector3(25.5f, 6.5f, 0f), "LD_Forage_SharpStones_SW2_Exp");
            SpawnLdPrefab("LD_Forage_BerryBush", propsFolder, new Vector3(74.5f, 75.5f, 0f), "LD_Forage_BerryBush_NE1_Exp");
            SpawnLdPrefab("LD_Forage_Deadwood", propsFolder, new Vector3(78.5f, 72.5f, 0f), "LD_Forage_Deadwood_NE1_Exp");
            SpawnLdPrefab("LD_Forage_Mushrooms", propsFolder, new Vector3(82.5f, 78.5f, 0f), "LD_Forage_Mushrooms_NE1_Exp");

            EditorUtility.SetDirty(groundMap);
            EditorUtility.SetDirty(floorMap);
            EditorUtility.SetDirty(wallsMap);

            SaveAuthoredMapBackup();
            SceneView.RepaintAll();
            Debug.Log("[LAST BLOCK] Додано заготовку АЗС «НАФТА-7», Пн-Зх річку зі збільшеним лісовим островом і мостом, Пд-Сх озеро з пірсом та префаби збиральництва!");
        }

        private static GameObject SpawnLdPrefab(string prefabName, Transform parent, Vector3 position, string instanceName)
        {
            var prefabAsset = AssetDatabase.LoadAssetAtPath<GameObject>($"{LevelPrefabsDir}/{prefabName}.prefab");
            if (prefabAsset == null) return null;

            var inst = (GameObject)PrefabUtility.InstantiatePrefab(prefabAsset, parent);
            if (inst == null) return null;
            inst.name = instanceName;
            inst.transform.position = position;
            EditorUtility.SetDirty(inst);
            return inst;
        }

        private static void ClearObjectsInRect(Transform template, RectInt rect)
        {
            var allTr = template.GetComponentsInChildren<Transform>(true);
            for (int i = allTr.Length - 1; i >= 0; i--)
            {
                var tr = allTr[i];
                if (tr == null || tr == template || tr.parent == template) continue;
                if (tr.parent != null && tr.parent.parent != template) continue;
                if (tr.GetComponent<Tilemap>() != null || tr.GetComponent<Grid>() != null) continue;

                int cx = Mathf.FloorToInt(tr.position.x);
                int cy = Mathf.FloorToInt(tr.position.y);
                if (rect.Contains(new Vector2Int(cx, cy)))
                {
                    Object.DestroyImmediate(tr.gameObject);
                }
            }
        }
    }
}
