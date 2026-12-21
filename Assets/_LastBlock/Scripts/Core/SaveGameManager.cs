using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using LastBlock.AI;
using LastBlock.Inventory;
using LastBlock.Player;
using LastBlock.World;
using UnityEngine;

namespace LastBlock.Core
{
    [Serializable]
    public class SavedSlotEntry
    {
        public int SlotIndex;
        public ItemInstance Item;
    }

    [Serializable]
    public class SavedPortalState
    {
        public int X;
        public int Y;
        public bool IsOpen;
        public bool IsLocked;
        public bool IsGlassBroken;
        public int BarricadeTier;
        public float BarricadeHealth;
        public float StructureHealth;
        public float GlassIntegrity;
    }

    [Serializable]
    public class SavedContainerState
    {
        public int X;
        public int Y;
        public string TitleUk;
        public bool IsPortableCrate;
        public bool HasBeenSearched;
        public List<ItemInstance> Items = new List<ItemInstance>();
    }

    [Serializable]
    public class SavedStationState
    {
        public int X;
        public int Y;
        public StationKind Kind;
        public string TitleUk;
        public bool IsActive;
        public float StoredResourceUnits;
        public int LinkedBuildingId;
    }

    [Serializable]
    public class SavedBuildingLightState
    {
        public int BuildingId;
        public bool LightsSwitchedOn;
    }

    [Serializable]
    public class SavedZombieState
    {
        public float X;
        public float Y;
        public ZombieArchetype Archetype;
        public float CurrentHealth;
    }

    [Serializable]
    public class SaveGameData
    {
        public int FormatVersion = 1;
        public string SavedAtIso;

        // World Clock & Settings
        public int BalanceIndex = 1;
        public int SurvivorCounter = 2;
        public int CurrentDay = 1;
        public float HourOfDay = 8.5f;
        public float TotalElapsedGameHours;
        public WeatherType CurrentWeather = WeatherType.Overcast;
        public bool WaterShutoffAnnounced;
        public bool PowerShutoffAnnounced;

        // Player Transform & State
        public float PlayerX;
        public float PlayerY;
        public float AimX = 1f;
        public float AimY;
        public MoveStance Stance = MoveStance.Walk;
        public bool IsFlashlightOn;
        public float FlashlightBattery = 100f;
        public bool IsCarryingGenerator;
        public string CarriedGeneratorTitleUk;
        public float CarriedGeneratorFuelHours;
        public bool IsCarryingCrate;
        public string CarriedCrateTitleUk;
        public List<ItemInstance> CarriedCrateItems = new List<ItemInstance>();

        // Health & Vitals
        public float CoreHealth = 100f;
        public float BloodMl = 5000f;
        public float Pain;
        public float PainkillerSuppression;
        public float SystemicSepsis;
        public float AntibioticShield;
        public float Stamina = 100f;
        public float Hunger = 100f;
        public float Thirst = 100f;
        public float Energy = 100f;
        public float BodyTempC = 36.8f;
        public float ClothingWetness;
        public List<BodyZoneStatus> BodyZones = new List<BodyZoneStatus>();

        // Inventory
        public bool HasBackpackEquipped;
        public int ActiveHotbarIndex;
        public List<SavedSlotEntry> InventorySlots = new List<SavedSlotEntry>();
        public List<string> UnlockedBlueprints = new List<string>();

        // Telemetry
        public string SurvivorCodeName = "Вцілілий #01";
        public int DaysSurvived = 1;
        public float TotalHoursSurvived;
        public float DistanceWalkedMeters;
        public int ZombiesNeutralized;
        public int WalkersKilled;
        public int SprintersKilled;
        public int HazmatsKilled;
        public int ShotsFired;
        public int MeleeStrikes;
        public int BarricadesBuilt;
        public int TotalInjuriesSustained;
        public List<MedicalChartRecord> MedicalChart = new List<MedicalChartRecord>();
        public List<string> DiscoveredLoreIds = new List<string>();

        // World State
        public List<SavedPortalState> Portals = new List<SavedPortalState>();
        public List<SavedContainerState> Containers = new List<SavedContainerState>();
        public List<SavedStationState> Stations = new List<SavedStationState>();
        public List<SavedBuildingLightState> BuildingLights = new List<SavedBuildingLightState>();
        public List<SavedZombieState> Zombies = new List<SavedZombieState>();
        public int GridWidth;
        public int GridHeight;
        public string ExploredMaskBase64;
    }

    /// <summary>
    /// Full JSON persistence for LAST BLOCK survival runs (save on exit to menu, continue across sessions).
    /// </summary>
    public static class SaveGameManager
    {
        public static string SaveFilePath => Path.Combine(Application.persistentDataPath, "last_block_save_v1.json");

        public static bool HasSaveFile()
        {
            try { return File.Exists(SaveFilePath); }
            catch (Exception) { return false; }
        }

        public static void DeleteSaveFile()
        {
            try
            {
                if (File.Exists(SaveFilePath))
                    File.Delete(SaveFilePath);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SaveGameManager] Failed to delete save file: {e.Message}");
            }
        }

        public static bool TryGetSaveSummary(out int day, out float hour, out string survivorName)
        {
            day = 1;
            hour = 8.5f;
            survivorName = string.Empty;
            if (!HasSaveFile()) return false;
            try
            {
                string json = File.ReadAllText(SaveFilePath);
                var data = JsonUtility.FromJson<SaveGameData>(json);
                if (data == null) return false;
                day = Mathf.Max(1, data.CurrentDay);
                hour = Mathf.Clamp(data.HourOfDay, 0f, 23.99f);
                survivorName = string.IsNullOrWhiteSpace(data.SurvivorCodeName) ? "Вцілілий" : data.SurvivorCodeName;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static SaveGameData CaptureState(GameManager gm)
        {
            if (gm == null || gm.Player == null || gm.Player.Health == null || gm.Player.Health.IsDead)
                return null;

            var player = gm.Player;
            var h = player.Health;
            var inv = player.Inventory;
            var tel = player.Telemetry;

            var data = new SaveGameData
            {
                SavedAtIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                BalanceIndex = gm.ActiveBalanceIndex,
                SurvivorCounter = gm.SurvivorCounter,
                CurrentDay = gm.CurrentDay,
                HourOfDay = gm.HourOfDay,
                TotalElapsedGameHours = gm.TotalElapsedGameHours,
                CurrentWeather = gm.CurrentWeather,
                WaterShutoffAnnounced = !gm.IsWaterUtilityOnline,
                PowerShutoffAnnounced = !gm.IsPowerGridOnline,

                PlayerX = player.transform.position.x,
                PlayerY = player.transform.position.y,
                AimX = player.AimDirection.x,
                AimY = player.AimDirection.y,
                Stance = player.CurrentStance,
                IsFlashlightOn = player.IsFlashlightOn,
                FlashlightBattery = player.FlashlightBattery,
                IsCarryingGenerator = player.IsCarryingGenerator,
                CarriedGeneratorTitleUk = player.CarriedGeneratorTitleUk,
                CarriedGeneratorFuelHours = player.CarriedGeneratorFuelHours,
                IsCarryingCrate = player.IsCarryingCrate,
                CarriedCrateTitleUk = player.CarriedCrateTitleUk,

                CoreHealth = h.CoreHealth,
                BloodMl = h.BloodMl,
                Pain = h.Pain,
                PainkillerSuppression = h.PainkillerSuppression,
                SystemicSepsis = h.SystemicSepsis,
                AntibioticShield = h.AntibioticShield,
                Stamina = h.Stamina,
                Hunger = h.Hunger,
                Thirst = h.Thirst,
                Energy = h.Energy,
                BodyTempC = h.BodyTempC,
                ClothingWetness = h.ClothingWetness
            };

            if (player.IsCarryingCrate)
            {
                for (int i = 0; i < player.CarriedCrateItems.Count; i++)
                {
                    if (player.CarriedCrateItems[i] != null)
                        data.CarriedCrateItems.Add(player.CarriedCrateItems[i].Clone());
                }
            }

            foreach (BodyZone z in Enum.GetValues(typeof(BodyZone)))
            {
                var st = h.GetZone(z);
                var copy = new BodyZoneStatus
                {
                    Zone = z,
                    ZoneHealth = st.ZoneHealth,
                    IsFractured = st.IsFractured,
                    IsSplinted = st.IsSplinted
                };
                for (int w = 0; w < st.Wounds.Count; w++)
                {
                    var srcW = st.Wounds[w];
                    copy.Wounds.Add(new WoundInstance
                    {
                        Type = srcW.Type,
                        Bandage = srcW.Bandage,
                        IsSutured = srcW.IsSutured,
                        IsDisinfected = srcW.IsDisinfected,
                        LocalInfection = srcW.LocalInfection,
                        HealProgress = srcW.HealProgress
                    });
                }
                data.BodyZones.Add(copy);
            }

            if (inv != null)
            {
                data.HasBackpackEquipped = inv.HasBackpackEquipped;
                data.ActiveHotbarIndex = inv.ActiveHotbarIndex;
                for (int i = 0; i < inv.Slots.Count; i++)
                {
                    if (inv.Slots[i] != null)
                        data.InventorySlots.Add(new SavedSlotEntry { SlotIndex = i, Item = inv.Slots[i].Clone() });
                }
                foreach (var bpId in inv.UnlockedBlueprints)
                    data.UnlockedBlueprints.Add(bpId);
            }

            if (tel != null)
            {
                data.SurvivorCodeName = tel.SurvivorCodeName;
                data.DaysSurvived = tel.DaysSurvived;
                data.TotalHoursSurvived = tel.TotalHoursSurvived;
                data.DistanceWalkedMeters = tel.DistanceWalkedMeters;
                data.ZombiesNeutralized = tel.ZombiesNeutralized;
                data.WalkersKilled = tel.WalkersKilled;
                data.SprintersKilled = tel.SprintersKilled;
                data.HazmatsKilled = tel.HazmatsKilled;
                data.ShotsFired = tel.ShotsFired;
                data.MeleeStrikes = tel.MeleeStrikes;
                data.BarricadesBuilt = tel.BarricadesBuilt;
                data.TotalInjuriesSustained = tel.TotalInjuriesSustained;
                for (int i = 0; i < tel.MedicalChart.Count; i++)
                    data.MedicalChart.Add(tel.MedicalChart[i]);
                foreach (var loreId in tel.DiscoveredLoreNotes)
                    data.DiscoveredLoreIds.Add(loreId);
            }

            if (gm.City != null)
            {
                var grid = gm.City.GridData;
                if (grid != null)
                {
                    data.GridWidth = grid.Width;
                    data.GridHeight = grid.Height;
                    int totalCells = grid.Width * grid.Height;
                    byte[] bits = new byte[(totalCells + 7) / 8];
                    for (int y = 0; y < grid.Height; y++)
                    {
                        for (int x = 0; x < grid.Width; x++)
                        {
                            var cell = grid.GetCell(x, y);
                            if (cell == null) continue;
                            if (cell.IsExplored)
                            {
                                int idx = y * grid.Width + x;
                                bits[idx >> 3] |= (byte)(1 << (idx & 7));
                            }
                            if (cell.Portal != null)
                            {
                                var p = cell.Portal;
                                data.Portals.Add(new SavedPortalState
                                {
                                    X = p.CellCoords.x,
                                    Y = p.CellCoords.y,
                                    IsOpen = p.IsOpen,
                                    IsLocked = p.IsLocked,
                                    IsGlassBroken = p.IsGlassBroken,
                                    BarricadeTier = p.BarricadeTier,
                                    BarricadeHealth = p.BarricadeHealth,
                                    StructureHealth = p.StructureHealth,
                                    GlassIntegrity = p.GlassIntegrity
                                });
                            }
                        }
                    }
                    data.ExploredMaskBase64 = Convert.ToBase64String(bits);
                }

                for (int i = 0; i < gm.City.Containers.Count; i++)
                {
                    var cont = gm.City.Containers[i];
                    if (cont == null) continue;
                    var sc = new SavedContainerState
                    {
                        X = Mathf.FloorToInt(cont.transform.position.x),
                        Y = Mathf.FloorToInt(cont.transform.position.y),
                        TitleUk = cont.ContainerTitleUk,
                        IsPortableCrate = cont.InferIsPortableCrate(),
                        HasBeenSearched = cont.HasBeenSearched
                    };
                    for (int k = 0; k < cont.Items.Count; k++)
                    {
                        if (cont.Items[k] != null)
                            sc.Items.Add(cont.Items[k].Clone());
                    }
                    data.Containers.Add(sc);
                }

                for (int i = 0; i < gm.City.Stations.Count; i++)
                {
                    var st = gm.City.Stations[i];
                    if (st == null) continue;
                    data.Stations.Add(new SavedStationState
                    {
                        X = Mathf.FloorToInt(st.transform.position.x),
                        Y = Mathf.FloorToInt(st.transform.position.y),
                        Kind = st.Kind,
                        TitleUk = st.TitleUk,
                        IsActive = st.IsActive,
                        StoredResourceUnits = st.StoredResourceUnits,
                        LinkedBuildingId = st.LinkedBuildingId
                    });
                }

                for (int i = 0; i < gm.City.Buildings.Count; i++)
                {
                    var b = gm.City.Buildings[i];
                    data.BuildingLights.Add(new SavedBuildingLightState
                    {
                        BuildingId = b.Id,
                        LightsSwitchedOn = b.LightsSwitchedOn
                    });
                }
            }

            if (gm.Director != null)
            {
                var zs = gm.Director.ActiveZombies;
                for (int i = 0; i < zs.Count; i++)
                {
                    var z = zs[i];
                    if (z == null || z.IsDead) continue;
                    data.Zombies.Add(new SavedZombieState
                    {
                        X = z.transform.position.x,
                        Y = z.transform.position.y,
                        Archetype = z.Archetype,
                        CurrentHealth = z.CurrentHealth
                    });
                }
            }

            return data;
        }

        public static bool SaveCurrentRun(GameManager gm)
        {
            var data = CaptureState(gm);
            if (data == null) return false;
            try
            {
                string json = JsonUtility.ToJson(data, true);
                File.WriteAllText(SaveFilePath, json, Encoding.UTF8);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveGameManager] Save failed: {e.Message}");
                return false;
            }
        }

        public static SaveGameData ReadSaveData()
        {
            if (!HasSaveFile()) return null;
            try
            {
                string json = File.ReadAllText(SaveFilePath, Encoding.UTF8);
                return JsonUtility.FromJson<SaveGameData>(json);
            }
            catch (Exception e)
            {
                Debug.LogError($"[SaveGameManager] Load failed: {e.Message}");
                return null;
            }
        }

        public static void ApplyWorldState(GameManager gm, SaveGameData data)
        {
            if (gm == null || gm.City == null || data == null) return;
            var grid = gm.City.GridData;

            // 1. Explored grid cells & doors/windows
            if (grid != null)
            {
                if (!string.IsNullOrEmpty(data.ExploredMaskBase64) &&
                    data.GridWidth == grid.Width && data.GridHeight == grid.Height)
                {
                    try
                    {
                        byte[] bits = Convert.FromBase64String(data.ExploredMaskBase64);
                        for (int y = 0; y < grid.Height; y++)
                        {
                            for (int x = 0; x < grid.Width; x++)
                            {
                                int idx = y * grid.Width + x;
                                int byteIdx = idx >> 3;
                                if (byteIdx < bits.Length && (bits[byteIdx] & (1 << (idx & 7))) != 0)
                                    grid.GetCell(x, y).IsExplored = true;
                            }
                        }
                    }
                    catch (Exception) { }
                }

                for (int i = 0; i < data.Portals.Count; i++)
                {
                    var sp = data.Portals[i];
                    var cell = grid.GetCell(sp.X, sp.Y);
                    if (cell?.Portal == null) continue;
                    var p = cell.Portal;
                    p.IsOpen = sp.IsOpen;
                    p.IsLocked = sp.IsLocked;
                    p.IsGlassBroken = sp.IsGlassBroken;
                    p.BarricadeTier = Mathf.Clamp(sp.BarricadeTier, 0, 3);
                    p.BarricadeHealth = sp.BarricadeHealth;
                    p.StructureHealth = sp.StructureHealth;
                    p.GlassIntegrity = sp.GlassIntegrity;
                    p.RefreshStateVisuals();
                }
            }

            // 2. Containers (including moved / placed portable crates!)
            var containerMap = new Dictionary<(int, int), WorldContainer>();
            for (int i = 0; i < gm.City.Containers.Count; i++)
            {
                var c = gm.City.Containers[i];
                if (c == null) continue;
                var key = (Mathf.FloorToInt(c.transform.position.x), Mathf.FloorToInt(c.transform.position.y));
                if (!containerMap.ContainsKey(key))
                    containerMap[key] = c;
            }
            var matchedContainers = new HashSet<WorldContainer>();
            var movedCrates = new List<SavedContainerState>();
            for (int i = 0; i < data.Containers.Count; i++)
            {
                var sc = data.Containers[i];
                if (containerMap.TryGetValue((sc.X, sc.Y), out var target))
                {
                    matchedContainers.Add(target);
                    target.HasBeenSearched = sc.HasBeenSearched;
                    target.Items.Clear();
                    for (int k = 0; k < sc.Items.Count; k++)
                    {
                        var it = sc.Items[k];
                        if (it != null && !string.IsNullOrEmpty(it.ItemId) && it.Definition != null)
                            target.Items.Add(it.Clone());
                    }
                }
                else if (sc.IsPortableCrate)
                {
                    movedCrates.Add(sc);
                }
            }
            // Remove authored portable crates that were carried away before saving
            for (int i = gm.City.Containers.Count - 1; i >= 0; i--)
            {
                var c = gm.City.Containers[i];
                if (c != null && c.InferIsPortableCrate() && !matchedContainers.Contains(c))
                    gm.City.PickupCrateContainer(c, out _, out _);
            }
            // Re-spawn moved portable crates at their saved tile with their saved items
            for (int i = 0; i < movedCrates.Count; i++)
            {
                var mc = movedCrates[i];
                gm.City.SpawnPlacedCrateAtCell(mc.X, mc.Y, mc.TitleUk, mc.Items);
            }

            // 3. Stations (including moved portable generators & runtime campfires)
            var savedGenerators = new List<SavedStationState>();
            var stationMap = new Dictionary<(int, int, StationKind), WorldStation>();
            for (int i = 0; i < gm.City.Stations.Count; i++)
            {
                var st = gm.City.Stations[i];
                if (st == null) continue;
                stationMap[(Mathf.FloorToInt(st.transform.position.x), Mathf.FloorToInt(st.transform.position.y), st.Kind)] = st;
            }

            var matchedGenerators = new HashSet<WorldStation>();
            for (int i = 0; i < data.Stations.Count; i++)
            {
                var ss = data.Stations[i];
                if (stationMap.TryGetValue((ss.X, ss.Y, ss.Kind), out var existing))
                {
                    existing.IsActive = ss.IsActive;
                    existing.StoredResourceUnits = ss.StoredResourceUnits;
                    existing.LinkedBuildingId = ss.LinkedBuildingId;
                    existing.Initialize(ss.Kind, ss.TitleUk, ss.IsActive, ss.LinkedBuildingId);
                    if (ss.Kind == StationKind.PortableGenerator)
                        matchedGenerators.Add(existing);
                }
                else if (ss.Kind == StationKind.PortableGenerator)
                {
                    savedGenerators.Add(ss);
                }
                else if (ss.Kind == StationKind.Campfire)
                {
                    var camp = gm.City.SpawnStation(
                        StationKind.Campfire,
                        string.IsNullOrWhiteSpace(ss.TitleUk) ? "Таборове вогнище" : ss.TitleUk,
                        ss.IsActive ? "World/prop_campfire_on" : "World/prop_campfire_off",
                        ss.X, ss.Y, ss.IsActive, ss.LinkedBuildingId);
                    camp.StoredResourceUnits = ss.StoredResourceUnits;
                    CityGenerator.ParentToRuntimeRoot(camp.gameObject);
                }
            }

            // Remove authored generators that were picked up / moved away before saving
            for (int i = gm.City.Stations.Count - 1; i >= 0; i--)
            {
                var st = gm.City.Stations[i];
                if (st != null && st.Kind == StationKind.PortableGenerator && !matchedGenerators.Contains(st))
                {
                    st.IsActive = false;
                    gm.City.PickupGeneratorStation(st, out _, out _);
                }
            }

            // Spawn moved generators at their saved locations and re-link buildings
            for (int i = 0; i < savedGenerators.Count; i++)
            {
                var sg = savedGenerators[i];
                var placed = gm.City.SpawnStation(
                    StationKind.PortableGenerator,
                    string.IsNullOrWhiteSpace(sg.TitleUk) ? "Резервний дизель-генератор" : sg.TitleUk,
                    "World/prop_generator",
                    sg.X, sg.Y, sg.IsActive, sg.LinkedBuildingId);
                placed.StoredResourceUnits = sg.StoredResourceUnits;
                CityGenerator.ParentToRuntimeRoot(placed.gameObject);
                if (sg.LinkedBuildingId >= 0)
                {
                    for (int bIdx = 0; bIdx < gm.City.Buildings.Count; bIdx++)
                    {
                        if (gm.City.Buildings[bIdx].Id == sg.LinkedBuildingId)
                        {
                            gm.City.Buildings[bIdx].LocalGenerator = placed;
                            break;
                        }
                    }
                }
            }

            // 4. Building Light Switches
            for (int i = 0; i < data.BuildingLights.Count; i++)
            {
                var bl = data.BuildingLights[i];
                for (int bIdx = 0; bIdx < gm.City.Buildings.Count; bIdx++)
                {
                    if (gm.City.Buildings[bIdx].Id == bl.BuildingId)
                    {
                        gm.City.Buildings[bIdx].LightsSwitchedOn = bl.LightsSwitchedOn;
                        break;
                    }
                }
            }
        }
    }
}
