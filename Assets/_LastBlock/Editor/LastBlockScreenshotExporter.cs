using System.Collections.Generic;
using System.IO;
using LastBlock.Core;
using LastBlock.Inventory;
using LastBlock.Player;
using LastBlock.Vision;
using LastBlock.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastBlock.Editor
{
    /// <summary>
    /// Captures 1920x1080 in-engine URP 2D showcase screenshots directly from Sector-7D
    /// (Cabin camp, Crossroads firefight, Night Pharmacy 90-deg flashlight FoV, Military Bunker melee, and HUD).
    /// </summary>
    public static class LastBlockScreenshotExporter
    {
        public static string OutputDir = Path.Combine(Directory.GetCurrentDirectory(), "Screenshots");

        [MenuItem("LAST BLOCK/3. Export Showcase Screenshots (1920x1080)")]
        public static void ExportShowcaseScreenshots()
        {
            Directory.CreateDirectory(OutputDir);
            ItemDatabase.EnsureInitialized();
            SpriteRegistry.ClearCache();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // 1. Setup URP 2D Camera + Global Light + Post-Processing
            var camGo = new GameObject("ShowcaseCamera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 6.2f;
            cam.backgroundColor = new Color(0.025f, 0.032f, 0.040f, 1f);
            cam.transparencySortMode = TransparencySortMode.CustomAxis;
            cam.transparencySortAxis = new Vector3(0f, 1f, 0f);
            var uacd = camGo.AddComponent<UniversalAdditionalCameraData>();
            uacd.renderPostProcessing = true;

            var glGo = new GameObject("GlobalLight2D");
            var globalLight = glGo.AddComponent<Light2D>();
            globalLight.lightType = Light2D.LightType.Global;

            var ppGo = new GameObject("PostProcessingVolume2D");
            var pp = ppGo.AddComponent<PostProcessingAtmosphereController>();
            pp.InitializeVolume();

            // 2. Load static Sector-7D authored map
            var cityGo = new GameObject("CityGenerator");
            var city = cityGo.AddComponent<CityGenerator>();
            var savedMapPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_LastBlock/Prefabs/Sector7D_AuthoredMap.prefab");
            if (savedMapPrefab != null)
            {
                var mapInst = (GameObject)PrefabUtility.InstantiatePrefab(savedMapPrefab, cityGo.transform);
                mapInst.name = CityGenerator.AuthoredTemplateName;
            }
            city.LoadSector();

            var lightCtrlGo = new GameObject("DayNightLighting");
            var lighting = lightCtrlGo.AddComponent<DayNightLightingController>();
            lighting.Initialize(globalLight, city.Buildings);

            var fovGo = new GameObject("RaycastFoV90");
            fovGo.AddComponent<MeshFilter>();
            fovGo.AddComponent<MeshRenderer>();
            var fov = fovGo.AddComponent<FieldOfView2D>();

            // 3. Create staged Survivor & Props root for clean per-shot placement
            var stageRoot = new GameObject("StageActors");
            var playerGo = CreateActor(stageRoot.transform, "Survivor", "Entities/player_rifle", Vector2.zero, 0f);
            var flashlightGo = new GameObject("TacticalFlashlight2D");
            flashlightGo.transform.SetParent(playerGo.transform, false);
            flashlightGo.transform.localPosition = new Vector3(0.28f, 0f, 0f);
            flashlightGo.transform.localEulerAngles = new Vector3(0f, 0f, -90f);
            var flashlight = flashlightGo.AddComponent<Light2D>();
            flashlight.lightType = Light2D.LightType.Point;
            flashlight.color = new Color(0.96f, 0.94f, 0.82f, 1f);
            flashlight.pointLightInnerAngle = 38f;
            flashlight.pointLightOuterAngle = 84f;
            flashlight.pointLightInnerRadius = 2.2f;
            flashlight.pointLightOuterRadius = 14.0f;
            flashlight.intensity = 1.35f;
            flashlight.shadowsEnabled = true;
            flashlight.shadowIntensity = 0.80f;
            flashlight.enabled = false;

            fov.Bind(city.GridData, playerGo.transform);

            // =========================================================================
            // SHOT 1: Forest Starter Cabin Interior Cutaway & Warm Campfire at Dusk
            // =========================================================================
            var transient = new List<GameObject>();
            SetAllRoofs(city, insideBuildingId: 0);
            lighting.UpdateLighting(18.2f, WeatherType.Overcast, true); // Warm rust-amber dusk!
            PositionActor(playerGo, new Vector2(13.5f, 12.2f), 32f, "Entities/player_rifle");
            flashlight.enabled = false;
            fovGo.SetActive(false); // Clear architectural showcase for Shot 1

            transient.Add(CreateActor(stageRoot.transform, "CabinWalker", "Entities/zombie_walker", new Vector2(19.2f, 11.2f), 195f, 0.65f));
            transient.Add(SpawnDecal(stageRoot.transform, "Entities/decal_blood_1", new Vector2(18.0f, 9.6f), 40f));

            SyncYSortAll();
            cam.orthographicSize = 5.6f;
            cam.transform.position = new Vector3(14.2f, 12.6f, -10f);
            SaveCameraPng(cam, Path.Combine(OutputDir, "shot_1_cabin_camp.png"));
            ClearList(transient);

            // =========================================================================
            // SHOT 2: Sector-7D Crossroads Firefight (Tracers, Shells, Blood, Corpses)
            // =========================================================================
            SetAllRoofs(city, insideBuildingId: -1);
            lighting.UpdateLighting(11.0f, WeatherType.Overcast, true);
            Vector2 pPos2 = new Vector2(40.8f, 43.4f);
            Vector2 aim2 = new Vector2(0.96f, 0.28f).normalized;
            float ang2 = Mathf.Atan2(aim2.y, aim2.x) * Mathf.Rad2Deg;
            PositionActor(playerGo, pPos2, ang2, "Entities/player_shotgun");

            fovGo.SetActive(true);
            fovGo.transform.position = pPos2;
            fov.SetVisionParameters(aim2, 16.0f);
            fov.RebuildFovGeometry(pPos2);

            // Muzzle flash + point light + tracers + shells + zombies + fallen corpse
            var mf = SpawnFx(stageRoot.transform, "Entities/fx_muzzle_flash", pPos2 + aim2 * 0.68f, ang2, 1.15f, GameConstants.SortProjectiles, 30);
            var mfLight = mf.AddComponent<Light2D>();
            mfLight.lightType = Light2D.LightType.Point;
            mfLight.color = new Color(1.0f, 0.78f, 0.35f, 1f);
            mfLight.pointLightOuterRadius = 5.0f;
            mfLight.intensity = 1.6f;
            transient.Add(mf);

            for (int b = 0; b < 3; b++)
            {
                float spreadA = (ang2 + (b - 1) * 5.5f) * Mathf.Deg2Rad;
                Vector2 bDir = new Vector2(Mathf.Cos(spreadA), Mathf.Sin(spreadA));
                transient.Add(SpawnTracerStreak(stageRoot.transform, pPos2 + bDir * (1.2f + b * 0.8f), pPos2 + bDir * (3.1f + b * 0.9f)));
            }
            transient.Add(SpawnFx(stageRoot.transform, "Entities/fx_shell_red", pPos2 + new Vector2(0.15f, -0.45f), 52f, 1.1f, GameConstants.SortDecals, 8));
            transient.Add(SpawnFx(stageRoot.transform, "Entities/fx_shell_red", pPos2 + new Vector2(-0.22f, -0.62f), 140f, 1.1f, GameConstants.SortDecals, 8));

            transient.Add(SpawnDecal(stageRoot.transform, "Entities/corpse_walker", new Vector2(44.2f, 42.6f), 18f));
            transient.Add(SpawnDecal(stageRoot.transform, "Entities/decal_blood_3", new Vector2(45.5f, 44.6f), ang2));
            transient.Add(SpawnDecal(stageRoot.transform, "Entities/decal_blood_1", new Vector2(44.0f, 42.5f), 110f));

            var zHit = CreateActor(stageRoot.transform, "HitSprinter", "Entities/zombie_sprinter", new Vector2(45.3f, 44.5f), ang2 + 180f, 0.38f);
            zHit.GetComponent<SpriteRenderer>().color = new Color(1.0f, 0.52f, 0.48f, 1f); // Hit-flash!
            transient.Add(zHit);
            transient.Add(CreateActor(stageRoot.transform, "ChasingWalker", "Entities/zombie_walker", new Vector2(46.8f, 43.4f), 185f, 0.72f));
            transient.Add(CreateActor(stageRoot.transform, "HazmatBoss", "Entities/zombie_hazmat", new Vector2(47.6f, 45.4f), 198f, 0.88f));

            SyncYSortAll();
            cam.orthographicSize = 5.8f;
            cam.transform.position = new Vector3(43.6f, 43.8f, -10f);
            SaveCameraPng(cam, Path.Combine(OutputDir, "shot_2_crossroads_combat.png"));

            // Also generate Shot 5 (Full Tactical HUD + Radar + Reticle) over this live combat frame!
            SaveHudCompositePng(cam, city.GridData, pPos2, aim2, new Vector2(27.0f, 44.5f), Path.Combine(OutputDir, "shot_5_tactical_hud.png"));
            ClearList(transient);

            // =========================================================================
            // SHOT 3: Dusk/Night Raid & 90° Tactical Flashlight outside Pharmacy ФАРМА-7
            // =========================================================================
            SetAllRoofs(city, insideBuildingId: -1);
            lighting.UpdateLighting(20.1f, WeatherType.ColdStorm, true); // Deep twilight + sodium streetlights!
            Vector2 pPos3 = new Vector2(54.2f, 47.4f);
            Vector2 aim3 = new Vector2(0.18f, 0.98f).normalized;
            float ang3 = Mathf.Atan2(aim3.y, aim3.x) * Mathf.Rad2Deg;
            PositionActor(playerGo, pPos3, ang3, "Entities/player_pistol");
            flashlight.enabled = true;
            // Warm volumetric flashlight beam cone sprite for crisp screenshot visibility
            var beamHalo = SpawnFx(stageRoot.transform, "Entities/fx_light_halo", pPos3 + aim3 * 3.8f, ang3, 7.5f, GameConstants.SortProjectiles, 4);
            beamHalo.GetComponent<SpriteRenderer>().color = new Color(1.0f, 0.95f, 0.78f, 0.26f);
            transient.Add(beamHalo);

            fovGo.SetActive(true);
            fovGo.transform.position = pPos3;
            fov.SetVisionParameters(aim3, 13.5f);
            fov.RebuildFovGeometry(pPos3);

            transient.Add(CreateActor(stageRoot.transform, "AlleyHazmat", "Entities/zombie_hazmat", new Vector2(55.2f, 51.2f), -95f, 1.0f));
            transient.Add(CreateActor(stageRoot.transform, "WindowWalker", "Entities/zombie_walker", new Vector2(53.2f, 49.4f), -75f, 0.65f));
            // Acoustic wave ring from shattered pharmacy glass
            var ring = SpawnFx(stageRoot.transform, "Entities/fx_circle_ring", new Vector2(52.5f, 50.0f), 0f, 3.8f, GameConstants.SortWorldUI, 50);
            ring.GetComponent<SpriteRenderer>().color = new Color(0.86f, 0.34f, 0.24f, 0.44f);
            transient.Add(ring);

            SyncYSortAll();
            cam.orthographicSize = 5.6f;
            cam.transform.position = new Vector3(54.5f, 49.2f, -10f);
            SaveCameraPng(cam, Path.Combine(OutputDir, "shot_3_night_pharmacy_fov.png"));
            ClearList(transient);
            flashlight.enabled = false;

            // =========================================================================
            // SHOT 4: Military Checkpoint Bunker «ПІВНІЧ» Melee Axe Strike & Sandbags
            // =========================================================================
            SetAllRoofs(city, insideBuildingId: 6); // Inside/entering Military Checkpoint!
            lighting.UpdateLighting(16.5f, WeatherType.Overcast, true);
            Vector2 pPos4 = new Vector2(56.8f, 68.6f);
            Vector2 aim4 = new Vector2(0.55f, 0.83f).normalized;
            float ang4 = Mathf.Atan2(aim4.y, aim4.x) * Mathf.Rad2Deg;
            PositionActor(playerGo, pPos4, ang4, "Entities/player_axe");
            fovGo.SetActive(false);

            var slash = SpawnFx(stageRoot.transform, "Entities/fx_slash_arc", pPos4 + aim4 * 0.35f, ang4, 1.15f, GameConstants.SortProjectiles, 28);
            slash.GetComponent<SpriteRenderer>().color = new Color(1.0f, 0.90f, 0.82f, 0.95f);
            transient.Add(slash);
            transient.Add(CreateActor(stageRoot.transform, "BunkerSprinter", "Entities/zombie_sprinter", pPos4 + aim4 * 1.15f, ang4 + 180f, 0.25f));
            transient.Add(SpawnDecal(stageRoot.transform, "Entities/corpse_hazmat", new Vector2(58.4f, 71.5f), 65f));
            transient.Add(SpawnDecal(stageRoot.transform, "Entities/decal_blood_3", pPos4 + aim4 * 1.35f, ang4));

            SyncYSortAll();
            cam.orthographicSize = 5.5f;
            cam.transform.position = new Vector3(58.2f, 71.2f, -10f);
            SaveCameraPng(cam, Path.Combine(OutputDir, "shot_4_bunker_melee.png"));
            ClearList(transient);

            // Re-open main prototype scene cleanly without dirtying project
            if (File.Exists("Assets/Scenes/LastBlockPrototype.unity"))
                EditorSceneManager.OpenScene("Assets/Scenes/LastBlockPrototype.unity", OpenSceneMode.Single);

            Debug.Log($"[LAST BLOCK] Exported 5 showcase screenshots (1920x1080) to: {OutputDir}");
        }

        private static GameObject CreateActor(Transform parent, string name, string spriteKey, Vector2 pos, float angleDeg, float hpPct = 1f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite(spriteKey);
            sr.sortingLayerName = GameConstants.SortEntities;
            var litShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (litShader != null) sr.sharedMaterial = new Material(litShader);

            var ys = go.AddComponent<YSortRenderer>();
            ys.UpdateSortOrder();

            var sh = ContactShadowUtility.AttachShadow(go.transform, Vector2.zero, new Vector2(0.95f, 0.64f), 0.54f, 2);
            if (sh != null)
            {
                sh.transform.position = new Vector3(pos.x + 0.05f, pos.y - 0.14f, 0f);
                sh.transform.rotation = Quaternion.identity;
            }

            if (hpPct < 0.99f)
            {
                var barRoot = new GameObject("HpBar");
                barRoot.transform.SetParent(go.transform, false);
                barRoot.transform.position = new Vector3(pos.x, pos.y + 0.58f, 0f);
                barRoot.transform.rotation = Quaternion.identity;

                var bg = new GameObject("Bg").AddComponent<SpriteRenderer>();
                bg.transform.SetParent(barRoot.transform, false);
                bg.sprite = SpriteRegistry.WhitePixel;
                bg.sortingLayerName = GameConstants.SortWorldUI;
                bg.sortingOrder = 40;
                bg.color = new Color(0.08f, 0.09f, 0.10f, 0.88f);
                bg.transform.localScale = new Vector3(0.70f, 0.09f, 1f);

                var fill = new GameObject("Fill").AddComponent<SpriteRenderer>();
                fill.transform.SetParent(barRoot.transform, false);
                fill.sprite = SpriteRegistry.WhitePixel;
                fill.sortingLayerName = GameConstants.SortWorldUI;
                fill.sortingOrder = 41;
                fill.color = GameConstants.MoodleRed;
                fill.transform.localScale = new Vector3(0.66f * hpPct, 0.055f, 1f);
                fill.transform.localPosition = new Vector3(-0.33f * (1f - hpPct), 0f, 0f);
            }
            return go;
        }

        private static void PositionActor(GameObject actor, Vector2 pos, float angleDeg, string spriteKey)
        {
            actor.transform.position = new Vector3(pos.x, pos.y, 0f);
            actor.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            var sr = actor.GetComponent<SpriteRenderer>();
            if (sr != null) sr.sprite = SpriteRegistry.GetSprite(spriteKey);
            var sh = actor.transform.Find("ContactShadow");
            if (sh != null)
            {
                sh.position = new Vector3(pos.x + 0.05f, pos.y - 0.14f, 0f);
                sh.rotation = Quaternion.identity;
            }
        }

        private static GameObject SpawnDecal(Transform parent, string spriteKey, Vector2 pos, float angleDeg)
        {
            var go = new GameObject("StageDecal");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite(spriteKey);
            sr.sortingLayerName = GameConstants.SortDecals;
            sr.sortingOrder = 4;
            return go;
        }

        private static GameObject SpawnFx(Transform parent, string spriteKey, Vector2 pos, float angleDeg, float scale, string layer, int order)
        {
            var go = new GameObject("StageFX");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(pos.x, pos.y, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            go.transform.localScale = new Vector3(scale, scale, 1f);
            var sr = go.AddComponent<SpriteRenderer>();
            float ppu = spriteKey.Contains("circle_ring") ? 64f : 32f;
            sr.sprite = SpriteRegistry.GetSprite(spriteKey, new Vector2(0.5f, 0.5f), ppu);
            sr.sortingLayerName = layer;
            sr.sortingOrder = order;
            return go;
        }

        private static GameObject SpawnTracerStreak(Transform parent, Vector2 from, Vector2 to)
        {
            var go = new GameObject("StageTracer");
            go.transform.SetParent(parent, false);
            Vector2 mid = (from + to) * 0.5f;
            Vector2 diff = to - from;
            float len = diff.magnitude;
            float ang = Mathf.Atan2(diff.y, diff.x) * Mathf.Rad2Deg;
            go.transform.position = new Vector3(mid.x, mid.y, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, ang);
            go.transform.localScale = new Vector3(len, 0.055f, 1f);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.WhitePixel;
            sr.sortingLayerName = GameConstants.SortProjectiles;
            sr.sortingOrder = 25;
            sr.color = new Color(1.0f, 0.88f, 0.44f, 0.92f);
            return go;
        }

        private static void SetAllRoofs(CityGenerator city, int insideBuildingId)
        {
            for (int i = 0; i < city.Buildings.Count; i++)
            {
                var b = city.Buildings[i];
                b.RoofController?.SetPlayerInside(b.Id == insideBuildingId, instant: true);
            }
        }

        private static void SyncYSortAll()
        {
            var sorters = UnityObjectExtensions.FindAllObjects<YSortRenderer>();
            for (int i = 0; i < sorters.Length; i++)
                sorters[i].UpdateSortOrder();
        }

        private static void ClearList(List<GameObject> list)
        {
            for (int i = 0; i < list.Count; i++)
                if (list[i] != null) Object.DestroyImmediate(list[i]);
            list.Clear();
        }

        private static Texture2D RenderCameraToTex(Camera cam, int w = 1920, int h = 1080)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rt.antiAliasing = 1;
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;

            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();

            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            Object.DestroyImmediate(rt);
            return tex;
        }

        private static void SaveCameraPng(Camera cam, string fullPath)
        {
            var tex = RenderCameraToTex(cam, 1920, 1080);
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void SaveHudCompositePng(Camera cam, WorldGrid grid, Vector2 playerPos, Vector2 aimDir, Vector2 carWorldPos, string fullPath)
        {
            // Mark local cells explored for authentic radar rendering
            for (int dx = -24; dx <= 24; dx++)
            {
                for (int dy = -24; dy <= 24; dy++)
                {
                    var c = grid.GetCell(Mathf.RoundToInt(playerPos.x) + dx, Mathf.RoundToInt(playerPos.y) + dy);
                    if (c != null && dx * dx + dy * dy <= 340) c.IsExplored = true;
                }
            }

            var tex = RenderCameraToTex(cam, 1920, 1080);
            int W = 1920, H = 1080;
            Color panelBg = new Color(0.085f, 0.095f, 0.105f, 0.86f);
            Color borderCol = new Color(0.30f, 0.34f, 0.35f, 0.95f);

            // Helper note: Texture2D y=0 is bottom, so convert UI top-down y -> ty = H - y - rectH!
            // 1. Top-Left Compact Vitals Panel
            FillHudPanel(tex, W, H, 14, 14, 298, 168, panelBg, borderCol);
            FillHudRect(tex, W, H, 14, 14, 4, 168, GameConstants.ColorOlive);
            DrawHudBar(tex, W, H, 26, 44, 274, 18, 0.84f, GameConstants.MoodleRed);
            DrawHudBar(tex, W, H, 26, 66, 274, 17, 0.91f, new Color(0.62f, 0.16f, 0.16f, 1f));
            DrawHudBar(tex, W, H, 26, 87, 274, 17, 0.76f, GameConstants.ColorOlive);
            DrawHudBar(tex, W, H, 26, 109, 132, 16, 0.72f, new Color(0.68f, 0.50f, 0.22f, 1f));
            DrawHudBar(tex, W, H, 168, 109, 132, 16, 0.68f, new Color(0.26f, 0.50f, 0.64f, 1f));
            DrawHudBar(tex, W, H, 26, 129, 132, 16, 0.82f, GameConstants.ColorConcrete);
            DrawHudBar(tex, W, H, 168, 129, 132, 16, 0.88f, GameConstants.MoodleYellow);

            // 2. Top-Center Radar Minimap & Infrastructure Card + Objective Banner
            int cx = (W - 344) / 2;
            FillHudPanel(tex, W, H, cx, 14, 344, 148, panelBg, borderCol);
            BlitRadarMinimap(tex, W, H, grid, playerPos, aimDir, cx + 10, 44, 108);
            FillHudRect(tex, W, H, cx + 128, 46, 204, 20, new Color(0.13f, 0.15f, 0.16f, 0.95f));
            FillHudRect(tex, W, H, cx + 128, 46, 6, 20, GameConstants.MoodleGreen);
            FillHudRect(tex, W, H, cx + 128, 70, 204, 20, new Color(0.13f, 0.15f, 0.16f, 0.95f));
            FillHudRect(tex, W, H, cx + 128, 70, 6, 20, GameConstants.MoodleGreen);
            DrawHudBar(tex, W, H, cx + 128, 96, 204, 18, 0.68f, GameConstants.MoodleRed);

            // Active Objective Pill under top-center card
            FillHudPanel(tex, W, H, (W - 500) / 2, 168, 500, 26, new Color(0.08f, 0.095f, 0.105f, 0.84f), borderCol);
            FillHudRect(tex, W, H, (W - 500) / 2, 168, 4, 26, GameConstants.MoodleYellow);

            // 3. Top-Right Quick Nav + Compact Warning Moodles
            int nx = W - 304;
            FillHudPanel(tex, W, H, nx, 14, 290, 70, panelBg, borderCol);
            FillHudPanel(tex, W, H, nx, 92, 290, 38, panelBg, borderCol);
            FillHudRect(tex, W, H, nx, 92, 5, 38, GameConstants.MoodleYellow);
            FillHudPanel(tex, W, H, nx, 134, 290, 38, panelBg, borderCol);
            FillHudRect(tex, W, H, nx, 134, 5, 38, GameConstants.MoodleRed);

            // 4. Bottom 6-Slot Hotbar with Real Pixel-Art Weapon & Medical Icons!
            int hbW = 6 * 68 + 220;
            int hbX = (W - hbW) / 2;
            int hbY = H - 96;
            FillHudPanel(tex, W, H, hbX, hbY, hbW, 80, panelBg, borderCol);
            string[] icons = { "Icons/icon_shotgun", "Icons/icon_axe", "Icons/icon_sterile_bandage", "Icons/icon_medkit", "Icons/icon_canned_food", "Icons/icon_clean_water" };
            for (int s = 0; s < 6; s++)
            {
                int sx = hbX + 10 + s * 66;
                int sy = hbY + 10;
                Color slotFill = s == 0 ? new Color(0.24f, 0.28f, 0.20f, 0.96f) : new Color(0.14f, 0.155f, 0.168f, 0.95f);
                Color slotBorder = s == 0 ? GameConstants.MoodleYellow : borderCol;
                FillHudPanel(tex, W, H, sx, sy, 60, 60, slotFill, slotBorder);
                BlitSpriteIcon(tex, W, H, icons[s], sx + 6, sy + 6, 48);
                if (s <= 1)
                    FillHudRect(tex, W, H, sx + 4, sy + 53, 46, 4, GameConstants.MoodleGreen);
            }

            // 5. Dynamic Tactical Reticle at combat target point
            int retX = 1290, retY = 470, gap = 16, tick = 9;
            Color retCol = new Color(0.95f, 0.96f, 0.86f, 0.95f);
            FillHudRect(tex, W, H, retX - 1, retY - 1, 3, 3, retCol);
            FillHudRect(tex, W, H, retX - gap - tick, retY - 1, tick, 3, retCol);
            FillHudRect(tex, W, H, retX + gap, retY - 1, tick, 3, retCol);
            FillHudRect(tex, W, H, retX - 1, retY - gap - tick, 3, tick, retCol);
            FillHudRect(tex, W, H, retX - 1, retY + gap, 3, tick, retCol);

            tex.Apply();
            File.WriteAllBytes(fullPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        private static void FillHudPanel(Texture2D tex, int W, int H, int uiX, int uiY, int rw, int rh, Color fill, Color border)
        {
            FillHudRect(tex, W, H, uiX, uiY, rw, rh, fill);
            FillHudRect(tex, W, H, uiX, uiY, rw, 1, border);
            FillHudRect(tex, W, H, uiX, uiY + rh - 1, rw, 1, border);
            FillHudRect(tex, W, H, uiX, uiY, 1, rh, border);
            FillHudRect(tex, W, H, uiX + rw - 1, uiY, 1, rh, border);
        }

        private static void DrawHudBar(Texture2D tex, int W, int H, int uiX, int uiY, int rw, int rh, float pct, Color fillCol)
        {
            FillHudPanel(tex, W, H, uiX, uiY, rw, rh, new Color(0.06f, 0.07f, 0.08f, 0.95f), new Color(0.28f, 0.31f, 0.32f, 0.9f));
            int fw = Mathf.RoundToInt((rw - 2) * Mathf.Clamp01(pct));
            if (fw > 0) FillHudRect(tex, W, H, uiX + 1, uiY + 1, fw, rh - 2, fillCol);
        }

        private static void FillHudRect(Texture2D tex, int W, int H, int uiX, int uiY, int rw, int rh, Color col)
        {
            int x0 = Mathf.Clamp(uiX, 0, W);
            int x1 = Mathf.Clamp(uiX + rw, 0, W);
            int y0 = Mathf.Clamp(H - uiY - rh, 0, H);
            int y1 = Mathf.Clamp(H - uiY, 0, H);
            for (int y = y0; y < y1; y++)
            {
                for (int x = x0; x < x1; x++)
                {
                    Color dst = tex.GetPixel(x, y);
                    tex.SetPixel(x, y, Color.Lerp(dst, new Color(col.r, col.g, col.b, 1f), col.a));
                }
            }
        }

        private static void BlitRadarMinimap(Texture2D tex, int W, int H, WorldGrid grid, Vector2 playerPos, Vector2 aimDir, int uiX, int uiY, int sizePx)
        {
            const int span = 52;
            const int half = span / 2;
            Vector2Int pCell = grid.WorldToCell(playerPos);

            for (int py = 0; py < sizePx; py++)
            {
                int ry = (py * span) / sizePx;
                int wy = pCell.y - half + ry;
                for (int px = 0; px < sizePx; px++)
                {
                    int rx = (px * span) / sizePx;
                    int wx = pCell.x - half + rx;
                    Color col;
                    if (rx == half && ry == half)
                    {
                        col = new Color(0.96f, 0.98f, 0.45f, 1f);
                    }
                    else
                    {
                        var cell = grid.GetCell(wx, wy);
                        if (cell == null || !cell.IsExplored)
                            col = new Color(0.055f, 0.065f, 0.075f, 1f);
                        else if (cell.Portal != null)
                            col = cell.Portal.IsWindow ? new Color(0.45f, 0.72f, 0.82f, 1f) : GameConstants.MoodleYellow;
                        else if (cell.IsWall)
                            col = GameConstants.ColorRust;
                        else if (cell.BuildingId >= 0)
                            col = new Color(0.36f, 0.34f, 0.28f, 1f);
                        else if (cell.Surface == SurfaceType.Asphalt || cell.Surface == SurfaceType.Concrete)
                            col = new Color(0.26f, 0.28f, 0.31f, 1f);
                        else
                            col = GameConstants.ColorOliveDark;
                    }
                    int tx = uiX + px;
                    int ty = H - uiY - sizePx + py;
                    if (tx >= 0 && tx < W && ty >= 0 && ty < H)
                        tex.SetPixel(tx, ty, col);
                }
            }
        }

        private static void BlitSpriteIcon(Texture2D tex, int W, int H, string spriteKey, int uiX, int uiY, int sizePx)
        {
            var spr = SpriteRegistry.GetSprite(spriteKey);
            if (spr == null || spr.texture == null) return;
            Texture2D src = spr.texture;
            for (int py = 0; py < sizePx; py++)
            {
                int sy = (py * src.height) / sizePx;
                for (int px = 0; px < sizePx; px++)
                {
                    int sx = (px * src.width) / sizePx;
                    Color sc = src.GetPixel(sx, sy);
                    if (sc.a <= 0.02f) continue;
                    int tx = uiX + px;
                    int ty = H - uiY - sizePx + py;
                    if (tx >= 0 && tx < W && ty >= 0 && ty < H)
                    {
                        Color dst = tex.GetPixel(tx, ty);
                        tex.SetPixel(tx, ty, Color.Lerp(dst, new Color(sc.r, sc.g, sc.b, 1f), sc.a));
                    }
                }
            }
        }
    }
}
