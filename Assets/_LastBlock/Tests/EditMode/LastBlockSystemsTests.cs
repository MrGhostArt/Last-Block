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
            Assert.AreEqual(SurfaceType.Water, AuthoredSectorScanner.ClassifyTileSurface("tile_water_deep", SurfaceType.Grass));
            Assert.AreEqual(SurfaceType.WoodFloor, AuthoredSectorScanner.ClassifyTileSurface("tile_wood_bridge", SurfaceType.Water));
            Assert.AreEqual(SurfaceType.Dirt, AuthoredSectorScanner.ClassifyTileSurface("tile_sand_bank", SurfaceType.Grass));

            var buildings = new List<BuildingInstance>
            {
                new BuildingInstance { Id = 1, Bounds = new RectInt(16, 51, 17, 14) },
                new BuildingInstance { Id = 3, Bounds = new RectInt(50, 24, 16, 13) }
            };
            int nearestToGrocery = AuthoredSectorScanner.FindNearestBuildingWithinDistance(buildings, new Vector2(48.5f, 30.5f), 5.5f);
            Assert.AreEqual(3, nearestToGrocery, "Outdoor generator placed next to Grocery Store must auto-link to Building ID 3.");
        }

        [Test]
        public void DirectionalAnatomy_ClassifiesFrontFlankAndRearHitSectors()
        {
            Vector2 aimEast = Vector2.right;
            Assert.AreEqual(HitSector.Front, AnatomicalHealthSystem.ClassifyIncomingHitSector(aimEast, new Vector2(1f, 0.3f)));
            Assert.AreEqual(HitSector.LeftFlank, AnatomicalHealthSystem.ClassifyIncomingHitSector(aimEast, Vector2.up));
            Assert.AreEqual(HitSector.RightFlank, AnatomicalHealthSystem.ClassifyIncomingHitSector(aimEast, Vector2.down));
            Assert.AreEqual(HitSector.Rear, AnatomicalHealthSystem.ClassifyIncomingHitSector(aimEast, new Vector2(-1f, 0.1f)));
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

        [Test]
        public void SurvivalExpansion_ImprovisedToolsReusableJerrycanAndWaterBlockingWork()
        {
            ItemDatabase.EnsureInitialized();
            Assert.IsNotNull(ItemDatabase.Get("empty_fuel_can"));
            Assert.IsNotNull(ItemDatabase.Get("stone_axe"));
            Assert.IsNotNull(ItemDatabase.Get("stone_hammer"));
            Assert.IsNotNull(ItemDatabase.Get("fishing_rod"));
            Assert.IsNotNull(ItemDatabase.Get("raw_fish"));
            Assert.IsNotNull(ItemDatabase.Get("cooked_fish"));
            Assert.IsNotNull(ItemDatabase.Get("herbal_poultice"));

            var grid = new WorldGrid(16, 16);
            var waterCell = grid.GetCell(5, 5);
            waterCell.Surface = SurfaceType.Water;
            waterCell.IsWater = true;
            waterCell.IsDeepWater = true;
            Assert.IsTrue(waterCell.IsWalkableForPlayer, "River/lake water cells must allow slow wading across.");
            Assert.IsFalse(waterCell.CanPlaceDeployable, "Campfires and traps must not be placed inside water cells.");
            Assert.IsFalse(waterCell.CurrentlyBlocksVision, "Water cells must not block FoV line-of-sight.");

            if (!CanInstantiateUnityGameObjects())
                return;

            var pGo = new GameObject("TestForageSurvivor");
            var inv = pGo.AddComponent<InventorySystem>();
            var health = pGo.AddComponent<AnatomicalHealthSystem>();
            inv.ClearInventory();
            health.ResetFullHealth();

            // Verify zombie Bite wound immediately contaminates limb & can be found for disinfection
            health.ApplyAnatomicalDamage(BodyZone.LeftArm, 18f, WoundType.Bite, false);
            var arm = health.GetZone(BodyZone.LeftArm);
            Assert.AreEqual(1, arm.Wounds.Count);
            Assert.AreEqual(WoundType.Bite, arm.Wounds[0].Type);
            Assert.Greater(arm.MaxLocalInfection, 20f, "Zombie bite must immediately introduce local wound infection.");
            Assert.AreEqual(BodyZone.LeftArm, health.FindMostUrgentUndisinfectedZone());
            health.ResetFullHealth();

            // Verify RoofCutawayController reveals roof when peeking through window/open door
            var roofGo = new GameObject("TestRoof");
            var roof = roofGo.AddComponent<RoofCutawayController>();
            roof.SetRevealed(inside: false, peeking: true, instant: true);
            Assert.IsFalse(roof.IsPlayerInside);
            Assert.IsTrue(roof.IsPlayerPeeking);
            Assert.IsTrue(roof.IsRoofRevealed);
            Assert.AreEqual(0f, roof.CurrentAlpha, 0.01f);
            UnityEngine.Object.DestroyImmediate(roofGo);

            // Craft improvised stone hammer & verify it satisfies hammer requirement
            inv.TryAddItem(ItemInstance.Create("wood_branch", 1));
            inv.TryAddItem(ItemInstance.Create("sharp_stone", 1));
            inv.TryAddItem(ItemInstance.Create("dirty_rag", 1));

            CraftRecipe hammerRecipe = null;
            for (int i = 0; i < CraftingSystem.Recipes.Count; i++)
            {
                if (CraftingSystem.Recipes[i].Id == "craft_stone_hammer")
                {
                    hammerRecipe = CraftingSystem.Recipes[i];
                    break;
                }
            }
            Assert.IsNotNull(hammerRecipe);
            Assert.IsFalse(CraftingSystem.CanCraft(hammerRecipe, inv, false, out _), "Stone hammer must be locked until primitive tools blueprint is learned.");
            Assert.IsTrue(inv.UnlockBlueprint(CraftingSystem.BpPrimitiveTools));
            Assert.IsTrue(CraftingSystem.ExecuteCraft(hammerRecipe, inv, false));
            Assert.IsTrue(CraftingSystem.HasAnyWorkingTool(inv, "hammer|stone_hammer", out _));

            // Refuel generator -> leaves empty_fuel_can -> refill at powered FuelPump -> yields fuel_can
            inv.TryAddItem(ItemInstance.Create("fuel_can", 1));
            var genGo = new GameObject("TestGen");
            genGo.AddComponent<SpriteRenderer>();
            var gen = genGo.AddComponent<WorldStation>();
            gen.Initialize(StationKind.PortableGenerator, "Генератор", false);
            gen.Interact(inv, health, true);
            Assert.IsTrue(gen.IsActive);
            Assert.AreEqual(1, inv.CountItem("empty_fuel_can"), "Refueling generator must return a reusable empty_fuel_can.");

            var pumpGo = new GameObject("TestPump");
            pumpGo.AddComponent<SpriteRenderer>();
            var pump = pumpGo.AddComponent<WorldStation>();
            pump.Initialize(StationKind.FuelPump, "Колонка АЗС", false);
            pump.Interact(inv, health, true);
            Assert.AreEqual(1, inv.CountItem("fuel_can"), "Powered gas station pump must refill empty_fuel_can into fuel_can.");

            UnityEngine.Object.DestroyImmediate(pumpGo);
            UnityEngine.Object.DestroyImmediate(genGo);
            UnityEngine.Object.DestroyImmediate(pGo);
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
            // Place wall at (5, 2) blocking sight along +X from (2.5, 2.5) to (7.5, 2.5)
            grid.GetCell(5, 2).IsWall = true;
            grid.GetCell(5, 2).BlocksVision = true;

            var viewerGo = new GameObject("Viewer");
            viewerGo.transform.position = new Vector3(2.5f, 2.5f, 0f);

            var fovGo = new GameObject("FoV");
            fovGo.AddComponent<MeshFilter>();
            fovGo.AddComponent<MeshRenderer>();
            var fov = fovGo.AddComponent<FieldOfView2D>();
            fov.Bind(grid, viewerGo.transform);
            fov.SetVisionParameters(Vector2.right, 14f); // Aiming +X (East)

            // Point directly ahead before wall -> visible
            Assert.IsTrue(fov.IsWorldPointVisible(new Vector2(4.0f, 2.5f)));
            // Point behind the wall -> hidden
            Assert.IsFalse(fov.IsWorldPointVisible(new Vector2(7.5f, 2.5f)));
            // Point behind player's back (-X) -> hidden in blind spot!
            Assert.IsFalse(fov.IsWorldPointVisible(new Vector2(0.5f, 2.5f)));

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

        [Test]
        public void ZombieAttackCycle_RequiresWindUpCanBeDodgedOutsideConeAndInterruptedByShove()
        {
            if (!CanInstantiateUnityGameObjects())
                Assert.Ignore("Skipping GameObject test in standalone .NET test runner; run via Unity Test Runner.");

            var grid = new WorldGrid(20, 20);
            var playerGo = new GameObject("TestPlayer");
            var player = playerGo.AddComponent<PlayerController>();
            player.EnsureComponentsForTest();
            player.Health.ResetFullHealth();
            playerGo.transform.position = new Vector3(5.90f, 5.00f, 0f);
            player.SetAimDirection(Vector2.left);

            var zombieGo = new GameObject("TestZombie");
            var zombie = zombieGo.AddComponent<ZombieAI>();
            zombie.Initialize(ZombieArchetype.Walker, grid, player, null);
            zombieGo.transform.position = new Vector3(5.00f, 5.00f, 0f);

            // 1. Entering attack range starts WindUp and inflicts ZERO 0-frame damage
            zombie.BeginAttackWindUp(ZombieAttackKind.ClawSwipe);
            Assert.AreEqual(ZombieAttackPhase.WindUp, zombie.AttackPhase);
            Assert.AreEqual(0, player.Health.TotalActiveWoundCount);
            Assert.AreEqual(100f, player.Health.CoreHealth, 0.01f);

            // 2. Advance past 60% of wind-up (direction locks along +X), then player sidesteps 90 degrees north
            zombie.SimulateAttackTick(0.22f);
            playerGo.transform.position = new Vector3(5.00f, 5.92f, 0f);
            zombie.SimulateAttackTick(0.20f); // Completes wind-up and executes lunge along +X

            Assert.IsFalse(zombie.LastAttackConnected, "Sidestepping out of forward lunge cone must dodge the attack.");
            Assert.AreEqual(0, player.Health.TotalActiveWoundCount);
            Assert.AreEqual(100f, player.Health.CoreHealth, 0.01f);

            // Finish lunge + recovery & cooldown
            zombie.SimulateAttackTick(0.20f);
            zombie.SimulateAttackTick(0.50f);

            // 3. Quick-shove interrupts active wind-up before strike lands
            var zombie2Go = new GameObject("TestZombieInterrupt");
            var zombie2 = zombie2Go.AddComponent<ZombieAI>();
            zombie2.Initialize(ZombieArchetype.Walker, grid, player, null);
            zombie2Go.transform.position = new Vector3(5.00f, 5.00f, 0f);
            playerGo.transform.position = new Vector3(5.85f, 5.00f, 0f);

            zombie2.BeginAttackWindUp(ZombieAttackKind.BiteLunge);
            Assert.AreEqual(ZombieAttackPhase.WindUp, zombie2.AttackPhase);
            zombie2.TakeDamage(5f, Vector2.left * 6.5f, isGunshot: false, isShove: true);
            Assert.AreEqual(ZombieAttackPhase.None, zombie2.AttackPhase, "Shoving zombie during wind-up must cancel its attack.");

            UnityEngine.Object.DestroyImmediate(zombie2Go);
            UnityEngine.Object.DestroyImmediate(zombieGo);
            UnityEngine.Object.DestroyImmediate(playerGo);
        }

        [Test]
        public void ZombieDamageRegistration_FrontalMeleeGuardBlocksBleedWhileRearBiteWoundsAndGrabs()
        {
            if (!CanInstantiateUnityGameObjects())
                Assert.Ignore("Skipping GameObject test in standalone .NET test runner; run via Unity Test Runner.");

            var playerGo = new GameObject("TestDefender");
            var player = playerGo.AddComponent<PlayerController>();
            player.EnsureComponentsForTest();
            player.Health.ResetFullHealth();
            player.Inventory.ClearInventory();
            player.Inventory.TryAddItem(ItemInstance.Create("axe", 1));
            player.Inventory.SelectHotbarSlot(0);
            playerGo.transform.position = new Vector3(10f, 10f, 0f);
            player.SetAimDirection(Vector2.right); // Facing East (+X)

            // 1. Frontal ClawSwipe from East (+X) while holding axe & full stamina -> Glancing Block (no bleed!)
            var frontOutcome = player.ReceiveZombieAttack(
                new Vector2(10.85f, 10f),
                14f,
                ZombieAttackKind.ClawSwipe,
                ZombieArchetype.Walker,
                deterministicRoll: 0.25f);

            Assert.AreEqual(ZombieHitOutcome.GlancingBlock, frontOutcome);
            Assert.AreEqual(0, player.Health.TotalActiveWoundCount, "Glancing guard block must not open a bleeding wound.");
            Assert.AreEqual(0f, player.Health.TotalBleedRateMlPerSec, 0.001f);
            Assert.Less(player.Health.Stamina, 100f, "Blocking an attack must consume stamina.");

            // 2. Crowd hit separation: immediate second zombie hit during grace window is ignored for wound stacking
            var crowdSpamOutcome = player.ReceiveZombieAttack(
                new Vector2(9.15f, 10f),
                14f,
                ZombieAttackKind.ClawSwipe,
                ZombieArchetype.Walker,
                deterministicRoll: 0.10f);
            Assert.AreEqual(ZombieHitOutcome.IgnoredGrace, crowdSpamOutcome);
            Assert.AreEqual(0, player.Health.TotalActiveWoundCount);

            // 3. Expire post-hit grace, then strike from Rear (-X blind spot) with BiteLunge -> FullWound + Grab slow!
            player.TickCombatTimers(0.50f);
            var rearBiteOutcome = player.ReceiveZombieAttack(
                new Vector2(9.15f, 10f),
                16f,
                ZombieAttackKind.BiteLunge,
                ZombieArchetype.Sprinter,
                deterministicRoll: 0.20f);

            Assert.AreEqual(ZombieHitOutcome.FullWound, rearBiteOutcome);
            Assert.AreEqual(1, player.Health.TotalActiveWoundCount);
            Assert.Greater(player.Health.TotalBleedRateMlPerSec, 2f);
            Assert.IsTrue(player.IsGrabbedByZombie, "Unblocked BiteLunge must briefly grab and slow the player.");

            var moodles = new List<MoodleEntry>();
            MoodleSystem.EvaluateMoodles(player.Health, player.Inventory, moodles, false, player.IsGrabbedByZombie);
            Assert.IsTrue(moodles.Exists(m => m.Code == "GRAB" && m.Severity == MoodleSeverity.Red));

            player.BreakZombieGrab();
            Assert.IsFalse(player.IsGrabbedByZombie);

            UnityEngine.Object.DestroyImmediate(playerGo);
        }

        [Test]
        public void DayNightDurationAndZombieWindowRules_MatchConfiguredTimingsAndSlowdowns()
        {
            // Day (05:30..20:30 = 15 game hours) -> 15 real minutes = 900s -> 60s/hour
            Assert.AreEqual(60f, GameConstants.DayRealSecondsPerGameHour, 0.05f);
            // Night (20:30..05:30 = 9 game hours) -> 10 real minutes = 600s -> 66.67s/hour
            Assert.AreEqual(66.6667f, GameConstants.NightRealSecondsPerGameHour, 0.05f);

            // Zombie window vaulting must severely slow all archetypes, especially through broken glass
            float walkerOpen = ZombieAI.ComputeWindowClimbSpeedMultiplier(ZombieArchetype.Walker, isGlassBroken: false);
            float walkerBroken = ZombieAI.ComputeWindowClimbSpeedMultiplier(ZombieArchetype.Walker, isGlassBroken: true);
            float sprinterBroken = ZombieAI.ComputeWindowClimbSpeedMultiplier(ZombieArchetype.Sprinter, isGlassBroken: true);
            Assert.Less(walkerOpen, 0.35f);
            Assert.Less(walkerBroken, walkerOpen);
            Assert.Less(sprinterBroken, walkerBroken);

            if (!CanInstantiateUnityGameObjects())
                return;

            var grid = new WorldGrid(16, 16);
            var winGo = new GameObject("TestWindow");
            winGo.AddComponent<SpriteRenderer>();
            winGo.AddComponent<BoxCollider2D>();
            var win = winGo.AddComponent<DoorAndWindowInteractable>();
            win.Initialize(grid, new Vector2Int(6, 6), isWindow: true, isLocked: false);

            // First moderate zombie thump damages glass integrity without instant 1-hit shatter
            bool shatteredFirst = win.ApplyBashDamage(15f, fromZombie: true);
            Assert.IsFalse(shatteredFirst);
            Assert.IsFalse(win.IsGlassBroken);

            // Follow-up thumps shatter the glass and make window passable
            bool shatteredAfter = win.ApplyBashDamage(22f, fromZombie: true);
            Assert.IsTrue(shatteredAfter);
            Assert.IsTrue(win.IsGlassBroken);
            Assert.IsTrue(win.IsPassableWindow);

            UnityEngine.Object.DestroyImmediate(winGo);
        }

        [Test]
        public void ContainerTransferAndCrateCarry_DepositsStackCleanlyAndShowsCarryMoodle()
        {
            if (!CanInstantiateUnityGameObjects())
                return;

            var cGo = new GameObject("LD_Loot_WarehouseCrate");
            var cont = cGo.AddComponent<WorldContainer>();
            cont.ContainerTitleUk = "Ящик будматеріалів";
            Assert.IsTrue(cont.InferIsPortableCrate(), "Wooden crates must be recognized as portable.");

            var p1 = ItemInstance.Create("wood_plank", 3);
            var p2 = ItemInstance.Create("wood_plank", 4);
            Assert.IsTrue(cont.TryDepositItem(p1));
            Assert.IsTrue(cont.TryDepositItem(p2));
            Assert.AreEqual(1, cont.Items.Count, "Depositing matching stackable items should merge into one slot.");
            Assert.AreEqual(7, cont.Items[0].Quantity);

            var hGo = new GameObject("TestCrateCarrier");
            var health = hGo.AddComponent<AnatomicalHealthSystem>();
            var inv = hGo.AddComponent<InventorySystem>();
            health.ResetFullHealth();
            var moodles = new List<MoodleEntry>();
            MoodleSystem.EvaluateMoodles(health, inv, moodles, isCarryingGenerator: false, isGrabbedByZombie: false, isCarryingCrate: true, carriedCrateItemCount: 3);
            Assert.IsTrue(moodles.Exists(m => m.Code == "CARRY_CRATE" && m.Severity == MoodleSeverity.Yellow));

            UnityEngine.Object.DestroyImmediate(hGo);
            UnityEngine.Object.DestroyImmediate(cGo);
        }

        [Test]
        public void DynamicFoV_Threads_Blueprints_And_ScrapForaging_WorkEndToEnd()
        {
            Assert.AreEqual(145f, GameConstants.FovDayAngleDegrees, 0.01f);
            Assert.AreEqual(75f, GameConstants.FovNightAngleDegrees, 0.01f);
            Assert.AreEqual(115f, GameConstants.FovNightFlashlightAngleDegrees, 0.01f);
            Assert.AreEqual(140f, GameConstants.FovNightLitRoomAngleDegrees, 0.01f);

            // Verify every recipe's RequiredBlueprintId (if set) exists in CraftingSystem.Blueprints
            foreach (var r in CraftingSystem.Recipes)
            {
                if (!string.IsNullOrEmpty(r.RequiredBlueprintId))
                {
                    Assert.IsNotNull(CraftingSystem.GetBlueprint(r.RequiredBlueprintId),
                        $"Recipe {r.Id} references unknown blueprint {r.RequiredBlueprintId}");
                }
            }

            if (!CanInstantiateUnityGameObjects())
                return;

            var go = new GameObject("TestBlueprintSurvivor");
            var inv = go.AddComponent<InventorySystem>();
            var health = go.AddComponent<AnatomicalHealthSystem>();
            inv.ClearInventory();
            health.ResetFullHealth();

            // 1. Elementary rag -> threads works immediately without blueprint
            inv.TryAddItem(ItemInstance.Create("dirty_rag", 1));
            var threadRecipe = System.Linq.Enumerable.First(CraftingSystem.Recipes, r => r.Id == "unravel_rag_to_thread");
            Assert.IsTrue(CraftingSystem.ExecuteCraft(threadRecipe, inv, false));
            Assert.AreEqual(3, inv.CountItem("thread"));

            // 2. Wooden spear is locked until BpSpear is learned, then crafts cleanly
            inv.TryAddItem(ItemInstance.Create("wood_branch", 2));
            inv.TryAddItem(ItemInstance.Create("sharp_stone", 1));
            inv.TryAddItem(ItemInstance.Create("knife", 1));
            var spearRecipe = System.Linq.Enumerable.First(CraftingSystem.Recipes, r => r.Id == "craft_wooden_spear");
            Assert.IsFalse(CraftingSystem.CanCraft(spearRecipe, inv, false, out _));
            inv.UnlockBlueprint(CraftingSystem.BpSpear);
            Assert.IsTrue(CraftingSystem.ExecuteCraft(spearRecipe, inv, false));
            Assert.AreEqual(1, inv.CountItem("wooden_spear"));

            // 3. Scrap metal foraging yields scrap_metal
            var scrapGo = new GameObject("TestScrapNode");
            scrapGo.AddComponent<SpriteRenderer>();
            var node = scrapGo.AddComponent<ForageableNode>();
            node.InitializeNode(ForageResourceKind.ScrapMetal, false);
            Assert.IsTrue(node.TryHarvest(inv));
            Assert.GreaterOrEqual(inv.CountItem("scrap_metal"), 1);

            // 4. Dynamic FoV narrowing to 75 deg hides targets at 50 deg off-axis, 145 deg reveals them
            var grid = new WorldGrid(20, 20);
            var viewerGo = new GameObject("ViewerDyn");
            viewerGo.transform.position = new Vector3(5f, 5f, 0f);
            var fovGo = new GameObject("FovDyn");
            fovGo.AddComponent<MeshFilter>();
            fovGo.AddComponent<MeshRenderer>();
            var fov = fovGo.AddComponent<FieldOfView2D>();
            fov.Bind(grid, viewerGo.transform);
            Vector2 target50Deg = new Vector2(5f + Mathf.Cos(50f * Mathf.Deg2Rad) * 5f, 5f + Mathf.Sin(50f * Mathf.Deg2Rad) * 5f);
            fov.SetVisionParameters(Vector2.right, 14f, GameConstants.FovNightAngleDegrees);
            Assert.IsFalse(fov.IsWorldPointVisible(target50Deg));
            fov.SetVisionParameters(Vector2.right, 14f, GameConstants.FovDayAngleDegrees);
            Assert.IsTrue(fov.IsWorldPointVisible(target50Deg));

            UnityEngine.Object.DestroyImmediate(fovGo);
            UnityEngine.Object.DestroyImmediate(viewerGo);
            UnityEngine.Object.DestroyImmediate(scrapGo);
            UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
