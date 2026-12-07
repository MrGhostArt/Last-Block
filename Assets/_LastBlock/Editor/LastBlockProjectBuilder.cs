using System.Collections.Generic;
using System.IO;
using LastBlock.Acoustics;
using LastBlock.AI;
using LastBlock.Core;
using LastBlock.Inventory;
using LastBlock.Player;
using LastBlock.UI;
using LastBlock.Vision;
using LastBlock.World;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.Tilemaps;

namespace LastBlock.Editor
{
    /// <summary>
    /// Automated Unity Editor builder that constructs Tile assets, Prefabs, Physics2D matrix,
    /// LastBlockPrototype.unity scene, Build Settings, and Windows Standalone .exe!
    /// </summary>
    public static class LastBlockProjectBuilder
    {
        private const string MainScenePath = "Assets/Scenes/LastBlockPrototype.unity";
        private const string PrefabsDir = "Assets/_LastBlock/Prefabs";
        private const string TilesDir = "Assets/_LastBlock/Tiles";
        private const string ScriptableObjectsDir = "Assets/_LastBlock/ScriptableObjects";

        [MenuItem("LAST BLOCK/1. Build Prototype Scene, Tiles & Prefabs")]
        public static void BuildPrototypeSceneAndAssets()
        {
            EnsureDirectories();
            ReimportAllSpritesCleanly();
            ConfigurePhysics2DMatrix();
            GenerateBalanceScriptableObjects();
            GenerateTilePaletteAssets();
            GenerateCorePrefabs();
            ConstructMainPrototypeScene();
            ConfigureBuildSettings();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[LAST BLOCK] Prototype Scene, ScriptableObjects, Tile Assets, and Prefabs built successfully!");
        }

        [MenuItem("LAST BLOCK/2. Build Windows Standalone (.exe)")]
        public static void BuildWindowsStandalone()
        {
            if (!File.Exists(MainScenePath))
                BuildPrototypeSceneAndAssets();

            string exeDir = Path.Combine(Directory.GetCurrentDirectory(), "Builds", "Windows");
            Directory.CreateDirectory(exeDir);
            string exePath = Path.Combine(exeDir, "LastBlock.exe");

            var options = new BuildPlayerOptions
            {
                scenes = new[] { MainScenePath },
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded)
            {
                Debug.Log($"[LAST BLOCK] Windows Standalone Build SUCCEEDED: {exePath} ({report.summary.totalSize / (1024 * 1024)} MB)");
            }
            else
            {
                Debug.LogError($"[LAST BLOCK] Windows Build FAILED with result: {report.summary.result}");
                if (Application.isBatchMode)
                    EditorApplication.Exit(1);
            }
        }

        /// <summary>
        /// Batch CLI entry point: builds all Editor assets/scenes AND compiles Windows Standalone executable.
        /// </summary>
        public static void BatchSetupAll()
        {
            BuildPrototypeSceneAndAssets();
        }

        public static void BatchSetupAndBuildExe()
        {
            BuildPrototypeSceneAndAssets();
            BuildWindowsStandalone();
        }

        private static void EnsureDirectories()
        {
            Directory.CreateDirectory("Assets/Scenes");
            Directory.CreateDirectory(PrefabsDir);
            Directory.CreateDirectory(TilesDir);
            Directory.CreateDirectory(ScriptableObjectsDir);
        }

        private static void GenerateBalanceScriptableObjects()
        {
            string[] fileNames = { "Balance_0_Explorer.asset", "Balance_1_HardcoreGDD.asset", "Balance_2_BrutalRealism.asset" };
            for (int i = 0; i < 3; i++)
            {
                string path = $"{ScriptableObjectsDir}/{fileNames[i]}";
                if (AssetDatabase.LoadAssetAtPath<SurvivalBalanceProfileSO>(path) == null)
                {
                    var preset = SurvivalBalanceProfileSO.CreateRuntimePreset(i);
                    AssetDatabase.CreateAsset(preset, path);
                }
            }
        }

        private static void ReimportAllSpritesCleanly()
        {
            AssetDatabase.ImportAsset("Assets/Resources/Sprites", ImportAssetOptions.ImportRecursive);
            AssetDatabase.ImportAsset("Assets/Resources/Audio", ImportAssetOptions.ImportRecursive);
            AssetDatabase.ImportAsset("Assets/Resources/Data", ImportAssetOptions.ImportRecursive);
        }

        private static void ConfigurePhysics2DMatrix()
        {
            Physics2D.gravity = Vector2.zero;
            Physics2D.queriesHitTriggers = true;

            // Projectiles fly over LowObstacles (tables, crates, cars) and hit Obstacles (walls, closed doors) & Entities!
            Physics2D.IgnoreLayerCollision(GameConstants.LayerProjectiles, GameConstants.LayerLowObstacles, true);
            Physics2D.IgnoreLayerCollision(GameConstants.LayerProjectiles, GameConstants.LayerProjectiles, true);
            Physics2D.IgnoreLayerCollision(GameConstants.LayerProjectiles, GameConstants.LayerInteractables, true);
        }

        private static void GenerateTilePaletteAssets()
        {
            string[] tileNames =
            {
                "tile_grass", "tile_grass_2", "tile_grass_3", "tile_grass_flowers",
                "tile_dirt", "tile_dirt_2",
                "tile_asphalt", "tile_asphalt_2", "tile_asphalt_cracked",
                "tile_road_line", "tile_road_crosswalk",
                "tile_sidewalk", "tile_sidewalk_cracked",
                "tile_wood_floor", "tile_creaky_wood", "tile_pharmacy_floor", "tile_store_floor",
                "tile_bunker_floor", "wall_brick", "wall_concrete", "wall_wood",
                "roof_shingles", "roof_metal", "roof_concrete"
            };

            foreach (string tName in tileNames)
            {
                string assetPath = $"{TilesDir}/{tName}.asset";
                Tile tile = AssetDatabase.LoadAssetAtPath<Tile>(assetPath);
                if (tile == null)
                {
                    tile = ScriptableObject.CreateInstance<Tile>();
                    AssetDatabase.CreateAsset(tile, assetPath);
                }

                Sprite spr = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Resources/Sprites/Tiles/{tName}.png");
                tile.sprite = spr;
                tile.colliderType = tName.StartsWith("wall_") ? Tile.ColliderType.Grid : Tile.ColliderType.None;
                EditorUtility.SetDirty(tile);
            }
        }

        private static void GenerateCorePrefabs()
        {
            // 1. Player Survivor Prefab
            var pGo = new GameObject("PlayerSurvivor");
            var pSr = pGo.AddComponent<SpriteRenderer>();
            pSr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Resources/Sprites/Entities/player_pistol.png");
            pSr.sortingLayerName = GameConstants.SortEntities;
            var pRb = pGo.AddComponent<Rigidbody2D>();
            pRb.gravityScale = 0f;
            pRb.freezeRotation = true;
            var pCol = pGo.AddComponent<CircleCollider2D>();
            pCol.radius = 0.33f;
            pGo.AddComponent<YSortRenderer>();
            pGo.AddComponent<AnatomicalHealthSystem>();
            pGo.AddComponent<InventorySystem>();
            pGo.AddComponent<PlayerTelemetryProfile>();
            pGo.AddComponent<PlayerCombat>();
            pGo.AddComponent<PlayerController>();
            PrefabUtility.SaveAsPrefabAsset(pGo, $"{PrefabsDir}/PlayerSurvivor.prefab");
            Object.DestroyImmediate(pGo);

            // 2. Infected Archetype Prefabs
            CreateZombiePrefab("Infected_Walker", ZombieArchetype.Walker, "zombie_walker");
            CreateZombiePrefab("Infected_Sprinter", ZombieArchetype.Sprinter, "zombie_sprinter");
            CreateZombiePrefab("Infected_ArmoredHazmat", ZombieArchetype.ArmoredHazmat, "zombie_hazmat");
        }

        private static void CreateZombiePrefab(string prefabName, ZombieArchetype arch, string spriteFile)
        {
            var zGo = new GameObject(prefabName);
            var sr = zGo.AddComponent<SpriteRenderer>();
            sr.sprite = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Resources/Sprites/Entities/{spriteFile}.png");
            sr.sortingLayerName = GameConstants.SortEntities;
            var rb = zGo.AddComponent<Rigidbody2D>();
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            var col = zGo.AddComponent<CircleCollider2D>();
            col.radius = 0.34f;
            zGo.AddComponent<YSortRenderer>();
            var ai = zGo.AddComponent<ZombieAI>();
            ai.Archetype = arch;
            PrefabUtility.SaveAsPrefabAsset(zGo, $"{PrefabsDir}/{prefabName}.prefab");
            Object.DestroyImmediate(zGo);
        }

        private static void ConstructMainPrototypeScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Main Camera (URP 2D + CustomAxis Y-Sort + TopDownCameraFollow)
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(13.5f, 13.5f, -10f);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 7.5f;
            cam.backgroundColor = new Color(0.03f, 0.035f, 0.04f, 1f);
            cam.transparencySortMode = TransparencySortMode.CustomAxis;
            cam.transparencySortAxis = new Vector3(0f, 1f, 0f);
            camGo.AddComponent<AudioListener>();
            var uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = true;
            var follow = camGo.AddComponent<TopDownCameraFollow>();

            // 2. Global Light2D
            var glGo = new GameObject("GlobalLight2D");
            var gl = glGo.AddComponent<Light2D>();
            gl.lightType = Light2D.LightType.Global;
            gl.color = new Color(0.76f, 0.79f, 0.74f, 1f);
            gl.intensity = 0.84f;

            // 3. GameManager & Subsystem Hierarchy
            var gmGo = new GameObject("LastBlock_GameManager");
            var gm = gmGo.AddComponent<GameManager>();
            gm.ActiveBalanceProfile = AssetDatabase.LoadAssetAtPath<SurvivalBalanceProfileSO>(
                $"{ScriptableObjectsDir}/Balance_1_HardcoreGDD.asset");

            var audioGo = new GameObject("AudioManager");
            audioGo.transform.SetParent(gmGo.transform, false);
            audioGo.AddComponent<AudioManager>();

            var acousticGo = new GameObject("AcousticSystem");
            acousticGo.transform.SetParent(gmGo.transform, false);
            acousticGo.AddComponent<AcousticSystem>();

            var lightingGo = new GameObject("DayNightLightingController");
            lightingGo.transform.SetParent(gmGo.transform, false);
            lightingGo.AddComponent<DayNightLightingController>();

            var weatherGo = new GameObject("WeatherVfxController");
            weatherGo.transform.SetParent(gmGo.transform, false);
            weatherGo.AddComponent<WeatherVfxController>();

            var ppGo = new GameObject("PostProcessingVolume2D");
            ppGo.transform.SetParent(gmGo.transform, false);
            ppGo.AddComponent<PostProcessingAtmosphereController>();

            var vfxGo = new GameObject("CombatVfxManager");
            vfxGo.transform.SetParent(gmGo.transform, false);
            vfxGo.AddComponent<CombatVfxManager>();

            var cityGo = new GameObject("CityGenerator");
            cityGo.transform.SetParent(gmGo.transform, false);
            var cityGen = cityGo.AddComponent<CityGenerator>();

            var savedMapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_LastBlock/Prefabs/Sector7D_AuthoredMap.prefab");
            if (savedMapPrefab != null)
            {
                var mapInst = (GameObject)PrefabUtility.InstantiatePrefab(savedMapPrefab, cityGo.transform);
                mapInst.name = CityGenerator.AuthoredTemplateName;
                PrefabUtility.UnpackPrefabInstance(mapInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                cityGen.UseAuthoredSceneMap = true;
            }

            var directorGo = new GameObject("AdaptiveAIDirector");
            directorGo.transform.SetParent(gmGo.transform, false);
            directorGo.AddComponent<AIDirector>();

            var fovGo = new GameObject("RaycastFoV90_FogOfWar");
            fovGo.transform.SetParent(gmGo.transform, false);
            fovGo.AddComponent<MeshFilter>();
            fovGo.AddComponent<MeshRenderer>();
            fovGo.AddComponent<FieldOfView2D>();

            // 4. Player Survivor Instance
            var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabsDir}/PlayerSurvivor.prefab");
            GameObject playerInst = playerPrefab != null
                ? (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab)
                : new GameObject("PlayerSurvivor");
            playerInst.transform.position = new Vector3(13.5f, 13.5f, 0f);
            follow.Target = playerInst.transform;

            // 5. Industrial HUD & EventSystem
            var hudGo = new GameObject("IndustrialHUD");
            hudGo.AddComponent<IndustrialHUDController>();

            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();

            EditorSceneManager.SaveScene(scene, MainScenePath);
        }

        private static void ConfigureBuildSettings()
        {
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(MainScenePath, true)
            };
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
