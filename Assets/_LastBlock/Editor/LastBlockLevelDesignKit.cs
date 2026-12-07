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
            CityGenerator.EditorTileAssetResolver = ResolveEditorTileAsset;
            EditorApplication.delayCall += AutoUpgradeExistingPaletteMaterial;
            EditorApplication.delayCall += AutoRepairDefaultBuildingZonesInScene;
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

        private static Tile ResolveEditorTileAsset(string relativePath, Tile.ColliderType colliderType)
        {
            string fileName = Path.GetFileName(relativePath);
            string assetPath = $"{TilesDir}/{fileName}.asset";
            var tile = AssetDatabase.LoadAssetAtPath<Tile>(assetPath);
            if (tile != null) return tile;
            return null;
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
                // NEVER overwrite an existing authored map from the Setup button (prevents accidental Esc/Cancel resets!)
                if (!city.HasAuthoredTemplate)
                {
                    city.UnpackProceduralToAuthoredTemplate(7042);
                }

                city.UseAuthoredSceneMap = true;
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
            moved += MoveMatchingTiles(walls, floor, key => key.Contains("floor") || key.Contains("creaky"));
            moved += MoveMatchingTiles(walls, ground, key => key.Contains("grass") || key.Contains("asphalt") || key.Contains("road") || key.Contains("dirt") || key.Contains("sidewalk"));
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

        public static void EnsureAllTileAssetsAndPalette()
        {
            Directory.CreateDirectory(TilesDir);

            string[] allTileNames =
            {
                "tile_grass", "tile_grass_2", "tile_grass_3", "tile_grass_flowers",
                "tile_dirt", "tile_dirt_2",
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
            CreateStationPrefab("LD_Station_WaterSink", StationKind.WaterSink, "Водопровідний кран", "World/prop_sink", false);
            CreateStationPrefab("LD_Station_RainBarrel", StationKind.RainBarrel, "Бочка дощової води", "World/prop_rain_barrel", false);
            CreateStationPrefab("LD_Station_Campfire_Lit", StationKind.Campfire, "Таборове вогнище", "World/prop_campfire_on", true);
            CreateStationPrefab("LD_Station_Campfire_Off", StationKind.Campfire, "Згасле вогнище", "World/prop_campfire_off", false);
            CreateStreetlampPrefab();
            CreateBedPrefab();

            // 5. Loot Containers & Abandoned Cars
            CreateContainerPrefab("LD_Loot_Fridge", "Холодильник", "World/prop_fridge", true, LootPresetType.RefrigeratorPerishable, false);
            CreateContainerPrefab("LD_Loot_GroceryShelf", "Стелаж продуктів", "World/prop_shelf", false, LootPresetType.GroceryShelf, false);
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

            // 6. Tactical Cover & Set Dressing Props
            CreatePropPrefab("LD_Cover_Sandbags", "World/prop_sandbags", true);
            CreatePropPrefab("LD_Cover_RustBarrel", "World/prop_barrel_rust", true);
            CreatePropPrefab("LD_Cover_TableWood", "World/prop_table_wood", true);
            CreatePropPrefab("LD_Prop_Chair", "World/prop_chair", false);
            CreatePropPrefab("LD_Prop_ScrapPile", "World/prop_scrap_pile", true);
            CreatePropPrefab("LD_Prop_PineTree", "World/prop_tree_pine", true, new Vector2(0.5f, 0.18f));
            CreatePropPrefab("LD_Prop_Bush", "World/prop_bush", false, new Vector2(0.5f, 0.35f));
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

        private static void CreateDecalPrefab(string name, string spritePath, int sortingOrder)
        {
            var go = new GameObject(name);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = LoadEditorSprite(spritePath);
            sr.sortingLayerName = GameConstants.SortDecals;
            sr.sortingOrder = sortingOrder;
            SaveTempPrefab(go, name);
        }
    }
}
