using System;
using System.Collections.Generic;
using LastBlock.Acoustics;
using LastBlock.AI;
using LastBlock.Core;
using LastBlock.Inventory;
using LastBlock.Player;
using LastBlock.Vision;
using LastBlock.World;
using NUnit.Framework;
using UnityEngine;

namespace LastBlock.Tests
{
    public class LastBlockSystemsTests
    {
        [SetUp]
        public void SetUp()
        {
            GameEvents.ClearAll();
            ItemDatabase.EnsureInitialized();
            GameInput.SetDefaults();
        }

        private static bool CanInstantiateUnityGameObjects()
        {
            try
            {
                var test = new GameObject("RuntimeCheck");
                UnityEngine.Object.DestroyImmediate(test);
                return true;
            }
            catch (System.Security.SecurityException)
            {
                return false;
            }
        }

        // ====================================================================
        // PURE LOGIC TESTS (Execute and pass in both CLI dotnet test and Unity Test Runner)
        // ====================================================================

        [Test]
        public void Acoustics_StepOnBrokenGlassCarries30TilesFartherThanGrass()
        {
            float grassWalk = AcousticSystem.CalculateFootstepRadius(MoveStance.Walk, SurfaceType.Grass, 1.0f);
            float glassWalk = AcousticSystem.CalculateFootstepRadius(MoveStance.Walk, SurfaceType.BrokenGlass, 1.0f);

            Assert.AreEqual(30.0f, glassWalk - grassWalk, 0.05f,
                "GDD Lab 2 requirement: footsteps on broken glass carry 30 tiles farther than on grass!");
        }

        [Test]
        public void Acoustics_SprintFootstepsMakeDoubleNoiseOfCrouch()
        {
            float crouchGrass = AcousticSystem.CalculateFootstepRadius(MoveStance.Crouch, SurfaceType.Grass, 1.0f);
            float sprintGrass = AcousticSystem.CalculateFootstepRadius(MoveStance.Sprint, SurfaceType.Grass, 1.0f);

            Assert.Greater(sprintGrass, crouchGrass * 2.0f,
                "Sprinting must be significantly louder than stealth crouching to encourage tactical movement.");
        }

        [Test]
        public void Acoustics_HeavyLoadIncreasesFootstepNoise()
        {
            float normalWalk = AcousticSystem.CalculateFootstepRadius(MoveStance.Walk, SurfaceType.Grass, 1.0f);
            float heavyWalk = AcousticSystem.CalculateFootstepRadius(MoveStance.Walk, SurfaceType.Grass, 1.45f);

            Assert.Greater(heavyWalk, normalWalk,
                "Heavy inventory encumbrance must increase footstep acoustic radius.");
        }

        [Test]
        public void GridPathfinder_RoutesAroundSolidWallObstacles()
        {
            var grid = new WorldGrid(20, 20);
            // Vertical wall blocking x=10 from y=0..14, leaving opening at y=15
            for (int y = 0; y <= 14; y++)
            {
                grid.GetCell(10, y).IsWall = true;
            }

            var path = new List<Vector2>();
            bool found = GridPathfinder2D.TryFindPath(grid, new Vector2(6.5f, 6.5f), new Vector2(14.5f, 6.5f), path);
            Assert.IsTrue(found, "A* pathfinder must discover navigable bypass around solid wall.");
            Assert.Greater(path.Count, 5);
        }

        [Test]
        public void ItemDatabase_AllItemsAreRegisteredAndHaveNonZeroWeight()
        {
            ItemDatabase.EnsureInitialized();
            var all = ItemDatabase.All;
            Assert.Greater(all.Count, 20, "Item database must register complete survival arsenal, medical items and materials.");

            foreach (var kvp in all)
            {
                var def = kvp.Value;
                Assert.IsFalse(string.IsNullOrWhiteSpace(def.Id), "Item Id must not be empty.");
                Assert.IsFalse(string.IsNullOrWhiteSpace(def.NameUk), $"Item {def.Id} must have Ukrainian name.");
                Assert.Greater(def.WeightKg, 0.001f, $"Item {def.Id} must have non-zero weight for encumbrance calculations.");
            }
        }

        [Test]
        public void Crafting_EveryRecipeHasValidInputsAndOutputsRegisteredInItemDatabase()
        {
            ItemDatabase.EnsureInitialized();
            var recipes = CraftingSystem.Recipes;
            Assert.Greater(recipes.Count, 5, "Crafting system must define survival recipes.");

            foreach (var r in recipes)
            {
                var resultDef = ItemDatabase.Get(r.ResultItemId);
                Assert.IsNotNull(resultDef, $"Recipe result {r.ResultItemId} must exist in ItemDatabase.");
                Assert.Greater(r.ResultCount, 0, $"Recipe {r.Id} must produce at least 1 item.");

                foreach (var ing in r.Ingredients)
                {
                    var ingDef = ItemDatabase.Get(ing.ItemId);
                    Assert.IsNotNull(ingDef, $"Recipe {r.Id} requires ingredient {ing.ItemId} which must exist in ItemDatabase.");
                    Assert.Greater(ing.Count, 0, $"Recipe {r.Id} ingredient {ing.ItemId} count must be positive.");
                }
            }
        }

        [Test]
        public void WorldGrid_InitializationAndBoundsCheck()
        {
            var grid = new WorldGrid(64, 64);
            Assert.AreEqual(64, grid.Width);
            Assert.AreEqual(64, grid.Height);

            Assert.IsTrue(grid.InBounds(0, 0));
            Assert.IsTrue(grid.InBounds(63, 63));
            Assert.IsFalse(grid.InBounds(-1, 0));
            Assert.IsFalse(grid.InBounds(64, 64));

            var cell = grid.GetCell(10, 10);
            Assert.IsNotNull(cell);
            Assert.IsTrue(cell.IsWalkableForPlayer);
            cell.IsWall = true;
            Assert.IsFalse(cell.IsWalkableForPlayer);
        }

        [Test]
        public void LevelDesignScanner_ClassifiesPaintedTileSurfacesAndGeneratorLinks()
        {
            Assert.AreEqual(SurfaceType.BrokenGlass, AuthoredSectorScanner.ClassifyTileSurface("tile_broken_glass", SurfaceType.Grass));
            Assert.AreEqual(SurfaceType.CreakyWood, AuthoredSectorScanner.ClassifyTileSurface("tile_creaky_wood", SurfaceType.Grass));
            Assert.AreEqual(SurfaceType.CeramicTile, AuthoredSectorScanner.ClassifyTileSurface("tile_pharmacy_floor", SurfaceType.Grass));
            Assert.AreEqual(SurfaceType.Asphalt, AuthoredSectorScanner.ClassifyTileSurface("tile_asphalt_cracked", SurfaceType.Grass));
            Assert.AreEqual(SurfaceType.Concrete, AuthoredSectorScanner.ClassifyTileSurface("tile_store_floor", SurfaceType.Grass));

            var buildings = new List<BuildingInstance>
            {
                new BuildingInstance { Id = 1, Bounds = new RectInt(16, 51, 17, 14) },
                new BuildingInstance { Id = 3, Bounds = new RectInt(50, 24, 16, 13) }
            };
            int nearestToGrocery = AuthoredSectorScanner.FindNearestBuildingWithinDistance(buildings, new Vector2(48.5f, 30.5f), 5.5f);
            Assert.AreEqual(3, nearestToGrocery, "Outdoor generator placed next to Grocery Store must auto-link to Building ID 3.");
        }

        [Test]
        public void GeneratorCarryAndLootRebalance_ShowCarryMoodleAndCapSectorHeavyWeapons()
        {
            if (!CanInstantiateUnityGameObjects())
                Assert.Ignore("Skipping GameObject test in standalone .NET test runner; run via Unity Test Runner.");

            var go = new GameObject("TestCarryAndLoot");
            var health = go.AddComponent<AnatomicalHealthSystem>();
            var inv = go.AddComponent<InventorySystem>();
            health.ResetFullHealth();

            var moodles = new List<MoodleEntry>();
            MoodleSystem.EvaluateMoodles(health, inv, moodles, isCarryingGenerator: true);
            Assert.IsTrue(moodles.Exists(m => m.Code == "CARRY" && m.Severity == MoodleSeverity.Yellow),
                "Carrying a generator in both hands must display the yellow CARRY moodle.");

            // Verify 5 MilitaryArmory crates never exceed the 2-heavy-weapon cap across the sector
            var rng = new System.Random(7042);
            int heavyWeaponsSpawned = 0;
            int totalHeavyCountInCrates = 0;
            for (int i = 0; i < 5; i++)
            {
                var cGo = new GameObject($"Crate_{i}");
                var cont = cGo.AddComponent<WorldContainer>();
                var cfg = cGo.AddComponent<AuthoredLootConfig>();
                cfg.Preset = LootPresetType.MilitaryArmory;
                cfg.PopulateContainer(cont, "Checkpoint", rng, ref heavyWeaponsSpawned);

                for (int j = 0; j < cont.Items.Count; j++)
                {
                    string id = cont.Items[j].ItemId;
                    if (id == "shotgun" || id == "rifle")
                        totalHeavyCountInCrates++;
                }
                UnityEngine.Object.DestroyImmediate(cGo);
            }

            Assert.LessOrEqual(totalHeavyCountInCrates, 2, "Sector-wide heavy firearms from MilitaryArmory crates must be capped at 2.");
            UnityEngine.Object.DestroyImmediate(go);
        }

        // ====================================================================
        // ENGINE COMPONENT TESTS (Run inside Unity Editor Test Runner)
        // ====================================================================

        [Test]
        public void AnatomicalMedicine_DeepWoundRequiresSutureAndDirtyRagCausesInfection()
        {
            if (!CanInstantiateUnityGameObjects())
                Assert.Ignore("Skipping GameObject test in standalone .NET test runner; run via Unity Test Runner.");

            var go = new GameObject("TestSurvivor");
            go.AddComponent<PlayerTelemetryProfile>();
            var health = go.AddComponent<AnatomicalHealthSystem>();
            health.ResetFullHealth();

            // Inflict deep wound on Left Arm
            health.ApplyAnatomicalDamage(BodyZone.LeftArm, 20f, WoundType.DeepWound, false);
            var arm = health.GetZone(BodyZone.LeftArm);
            Assert.AreEqual(1, arm.Wounds.Count);
            Assert.IsTrue(arm.HasUnsuturedDeepWound);
            Assert.Greater(health.TotalBleedRateMlPerSec, 10f);

            // Bandaging a deep wound with a Dirty Rag WITHOUT suturing leaves residual oozing AND causes infection!
            health.BandageZone(BodyZone.LeftArm, BandageQuality.DirtyRag);
            Assert.Greater(health.TotalBleedRateMlPerSec, 1.0f, "Unsutured deep wound should still ooze slightly.");
            Assert.Greater(arm.MaxLocalInfection, 10f, "Dirty rag on undisinfected wound must contaminate it.");

            // Suturing + disinfecting + sterile bandage stops all bleeding cleanly
            Assert.IsTrue(health.SutureZone(BodyZone.LeftArm));
            Assert.IsTrue(health.DisinfectZone(BodyZone.LeftArm));
            Assert.IsTrue(health.BandageZone(BodyZone.LeftArm, BandageQuality.SterileBandage));
            Assert.AreEqual(0f, health.TotalBleedRateMlPerSec, 0.01f);

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void AnatomicalMedicine_LegFractureBlocksSprintUntilHealedAndSplintRestoresMobility()
        {
            if (!CanInstantiateUnityGameObjects())
                Assert.Ignore("Skipping GameObject test in standalone .NET test runner; run via Unity Test Runner.");

            var go = new GameObject("TestFracture");
            var health = go.AddComponent<AnatomicalHealthSystem>();
            health.ResetFullHealth();

            Assert.IsTrue(health.CanSprint);
            health.ApplyAnatomicalDamage(BodyZone.RightLeg, 25f, WoundType.Laceration, canFracture: true);

            var rLeg = health.GetZone(BodyZone.RightLeg);
            Assert.IsTrue(rLeg.IsFractured);
            Assert.IsFalse(health.CanSprint);

            float speedUnsplinted = health.MovementSpeedMultiplier;
            Assert.IsTrue(health.ApplySplint(BodyZone.RightLeg));
            float speedSplinted = health.MovementSpeedMultiplier;
            Assert.Greater(speedSplinted, speedUnsplinted, "Splinting fracture must improve movement speed.");

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Inventory_EnforcesSlotsWeightBackpackExpansionAndFoodSpoilage()
        {
            if (!CanInstantiateUnityGameObjects())
                Assert.Ignore("Skipping GameObject test in standalone .NET test runner; run via Unity Test Runner.");

            var go = new GameObject("TestInv");
            var inv = go.AddComponent<InventorySystem>();
            inv.ClearInventory();

            Assert.AreEqual(InventorySystem.BaseSlotCount, inv.MaxSlots);
            Assert.AreEqual(InventorySystem.BaseMaxWeightKg, inv.MaxWeightKg, 0.01f);

            // Picking up backpack auto-equips and expands slots & weight limit
            Assert.IsTrue(inv.TryAddItem(ItemInstance.Create("backpack", 1)));
            Assert.IsTrue(inv.HasBackpackEquipped);
            Assert.AreEqual(InventorySystem.BaseSlotCount + InventorySystem.BackpackBonusSlots, inv.MaxSlots);

            // Add perishable fresh meat and simulate 35 hours -> turns into spoiled_food
            Assert.IsTrue(inv.TryAddItem(ItemInstance.Create("fresh_meat", 2)));
            Assert.AreEqual(2, inv.CountItem("fresh_meat"));
            inv.TickFoodSpoilage(35f);
            Assert.AreEqual(0, inv.CountItem("fresh_meat"));
            Assert.AreEqual(2, inv.CountItem("spoiled_food"));

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void Crafting_BoilingWaterRequiresActiveHeatSource()
        {
            if (!CanInstantiateUnityGameObjects())
                Assert.Ignore("Skipping GameObject test in standalone .NET test runner; run via Unity Test Runner.");

            var go = new GameObject("TestCraft");
            var inv = go.AddComponent<InventorySystem>();
            inv.ClearInventory();
            inv.TryAddItem(ItemInstance.Create("dirty_water", 1));

            CraftRecipe boilRecipe = null;
            foreach (var r in CraftingSystem.Recipes)
            {
                if (r.Id == "boil_water") boilRecipe = r;
            }
            Assert.IsNotNull(boilRecipe);

            // Cannot boil without heat source
            Assert.IsFalse(CraftingSystem.CanCraft(boilRecipe, inv, isNearHeatSource: false, out _));
            // Can boil when near lit campfire
            Assert.IsTrue(CraftingSystem.ExecuteCraft(boilRecipe, inv, isNearHeatSource: true));
            Assert.AreEqual(0, inv.CountItem("dirty_water"));
            Assert.AreEqual(1, inv.CountItem("clean_water"));

            UnityEngine.Object.DestroyImmediate(go);
        }

        [Test]
        public void RaycastFoV90_HidesBlindSpotBehindBackAndBehindWalls()
        {
            if (!CanInstantiateUnityGameObjects())
                Assert.Ignore("Skipping GameObject test in standalone .NET test runner; run via Unity Test Runner.");

            var grid = new WorldGrid(30, 30);
            // Place wall at (15, 10) blocking sight along +X from (10.5, 10.5) to (18.5, 10.5)
            grid.GetCell(15, 10).IsWall = true;
            grid.GetCell(15, 10).BlocksVision = true;

            var viewerGo = new GameObject("Viewer");
            viewerGo.transform.position = new Vector3(10.5f, 10.5f, 0f);

            var fovGo = new GameObject("FoV");
            fovGo.AddComponent<MeshFilter>();
            fovGo.AddComponent<MeshRenderer>();
            var fov = fovGo.AddComponent<FieldOfView2D>();
            fov.Bind(grid, viewerGo.transform);
            fov.SetVisionParameters(Vector2.right, 14f); // Aiming +X (East)

            // Point directly ahead before wall -> visible
            Assert.IsTrue(fov.IsWorldPointVisible(new Vector2(13.5f, 10.5f)));
            // Point behind the wall -> hidden
            Assert.IsFalse(fov.IsWorldPointVisible(new Vector2(18.5f, 10.5f)));
            // Point behind player's back (-X, 5 tiles away) -> hidden in blind spot!
            Assert.IsFalse(fov.IsWorldPointVisible(new Vector2(5.5f, 10.5f)));

            UnityEngine.Object.DestroyImmediate(fovGo);
            UnityEngine.Object.DestroyImmediate(viewerGo);
        }

        [Test]
        public void TelemetryAndMoodles_TrackBiometricsKillsInjuriesAndColorSeverities()
        {
            if (!CanInstantiateUnityGameObjects())
                Assert.Ignore("Skipping GameObject test in standalone .NET test runner; run via Unity Test Runner.");

            var go = new GameObject("TestProfile");
            var profile = go.AddComponent<PlayerTelemetryProfile>();
            var health = go.AddComponent<AnatomicalHealthSystem>();
            var inv = go.AddComponent<InventorySystem>();
            profile.ResetRun(1);
            health.ResetFullHealth();

            var moodles = new List<MoodleEntry>();
            MoodleSystem.EvaluateMoodles(health, inv, moodles);
            Assert.AreEqual(1, moodles.Count);
            Assert.AreEqual(MoodleSeverity.Green, moodles[0].Severity, "Healthy state must show Green moodle.");

            // Record distance & kill & wound
            profile.RecordMovementDelta(800f); // 800 * 1.25m = 1000m = 1.0 km
            Assert.AreEqual(1.0f, profile.DistanceWalkedKm, 0.01f);

            // OnEnable event subscriptions don't run in EditMode tests, so record directly
            profile.RecordZombieNeutralized(ZombieArchetype.Sprinter);
            Assert.AreEqual(1, profile.ZombiesNeutralized);
            Assert.AreEqual(1, profile.SprintersKilled);

            health.ApplyAnatomicalDamage(BodyZone.Torso, 25f, WoundType.DeepWound, false);
            MoodleSystem.EvaluateMoodles(health, inv, moodles);
            Assert.AreEqual(MoodleSeverity.Red, moodles[0].Severity, "Severe bleed must show Critical Red moodle.");

            UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
