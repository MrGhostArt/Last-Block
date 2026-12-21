using LastBlock.Acoustics;
using LastBlock.AI;
using LastBlock.Inventory;
using LastBlock.Player;
using LastBlock.UI;
using LastBlock.Vision;
using LastBlock.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastBlock.Core
{
    /// <summary>
    /// Master lifecycle coordinator for LAST BLOCK:
    /// Bootstraps world, survival clock, weather, Day 3 Water / Day 4 Power collapse, spoilage, and permadeath.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public SurvivalBalanceProfileSO ActiveBalanceProfile;
        public int ActiveBalanceIndex { get; set; } = 1;
        public int CurrentDay { get; private set; } = 1;
        public float HourOfDay { get; private set; } = 8.5f; // Starts 08:30 AM
        public float TotalElapsedGameHours { get; private set; }
        public WeatherType CurrentWeather { get; private set; } = WeatherType.Overcast;
        public int SurvivorCounter => _survivorCounter;

        public int WaterShutoffDay => ActiveBalanceProfile != null ? ActiveBalanceProfile.WaterShutoffDay : GameConstants.WaterShutoffDay;
        public int PowerShutoffDay => ActiveBalanceProfile != null ? ActiveBalanceProfile.PowerShutoffDay : GameConstants.PowerShutoffDay;
        public bool IsWaterUtilityOnline => CurrentDay < WaterShutoffDay;
        public bool IsPowerGridOnline => CurrentDay < PowerShutoffDay;
        public bool IsNightTime => HourOfDay >= GameConstants.NightStartHour || HourOfDay < GameConstants.DayStartHour;

        public CityGenerator City { get; private set; }
        public PlayerController Player { get; private set; }
        public FieldOfView2D FieldOfView { get; private set; }
        public DayNightLightingController Lighting { get; private set; }
        public WeatherVfxController WeatherVfx { get; private set; }
        public PostProcessingAtmosphereController PostProcessing { get; private set; }
        public AIDirector Director { get; private set; }

        private int _survivorCounter = 1;
        private float _spoilageTickAccumulator;
        private float _weatherDurationHours = 8f;
        private bool _waterShutoffAnnounced;
        private bool _powerShutoffAnnounced;
        private bool _isGameRunning;

        public bool IsGameRunning => _isGameRunning;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoEnsureBootstrap()
        {
            if (FindAnyObjectByType<GameManager>() == null)
            {
                var bootstrapGo = new GameObject("LastBlock_GameManager");
                bootstrapGo.AddComponent<GameManager>();
            }
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            GameInput.EnsureInitialized();
            ItemDatabase.EnsureInitialized();
        }

        private void Start()
        {
            EnsureCoreSceneObjects();
            StartNewSurvivalRun(startPausedOnMenu: true);
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerDied += HandlePermadeath;
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerDied -= HandlePermadeath;
        }

        public void EnsureCoreSceneObjects()
        {
            // 1. Audio & Acoustics
            if (FindAnyObjectByType<AudioManager>() == null)
            {
                var aGo = new GameObject("AudioManager");
                aGo.transform.SetParent(transform, false);
                aGo.AddComponent<AudioManager>();
            }

            if (FindAnyObjectByType<AcousticSystem>() == null)
            {
                var acGo = new GameObject("AcousticSystem");
                acGo.transform.SetParent(transform, false);
                acGo.AddComponent<AcousticSystem>();
            }

            // 2. Main Camera + URP Additional Camera Data
            Camera cam = Camera.main;
            if (cam == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                cam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            if (cam.GetComponent<UniversalAdditionalCameraData>() == null)
            {
                var uacd = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                uacd.renderPostProcessing = true;
            }
            var camFollow = cam.gameObject.GetOrAddComponent<TopDownCameraFollow>();

            // 3. Global Light2D & Day/Night Controller
            Light2D globalLight = null;
            var allLights = UnityObjectExtensions.FindAllObjects<Light2D>();
            for (int i = 0; i < allLights.Length; i++)
            {
                if (allLights[i].lightType == Light2D.LightType.Global)
                {
                    globalLight = allLights[i];
                    break;
                }
            }
            if (globalLight == null)
            {
                var glGo = new GameObject("GlobalLight2D");
                glGo.transform.SetParent(transform, false);
                globalLight = glGo.AddComponent<Light2D>();
                globalLight.lightType = Light2D.LightType.Global;
            }

            if (ActiveBalanceProfile == null)
                ActiveBalanceProfile = SurvivalBalanceProfileSO.CreateRuntimePreset(1);

            Lighting = FindAnyObjectByType<DayNightLightingController>();
            if (Lighting == null)
            {
                var lGo = new GameObject("DayNightLightingController");
                lGo.transform.SetParent(transform, false);
                Lighting = lGo.AddComponent<DayNightLightingController>();
            }

            WeatherVfx = FindAnyObjectByType<WeatherVfxController>();
            if (WeatherVfx == null)
            {
                var wGo = new GameObject("WeatherVfxController");
                wGo.transform.SetParent(transform, false);
                WeatherVfx = wGo.AddComponent<WeatherVfxController>();
            }

            PostProcessing = FindAnyObjectByType<PostProcessingAtmosphereController>();
            if (PostProcessing == null)
            {
                var ppGo = new GameObject("PostProcessingVolume2D");
                ppGo.transform.SetParent(transform, false);
                PostProcessing = ppGo.AddComponent<PostProcessingAtmosphereController>();
            }

            // 4. City Generator
            City = FindAnyObjectByType<CityGenerator>();
            if (City == null)
            {
                var cGo = new GameObject("CityGenerator");
                cGo.transform.SetParent(transform, false);
                City = cGo.AddComponent<CityGenerator>();
            }

            // 5. Raycast FoV 90° & Fog of War
            FieldOfView = FindAnyObjectByType<FieldOfView2D>();
            if (FieldOfView == null)
            {
                var fovGo = new GameObject("RaycastFoV90_FogOfWar");
                fovGo.transform.SetParent(transform, false);
                fovGo.AddComponent<MeshFilter>();
                fovGo.AddComponent<MeshRenderer>();
                FieldOfView = fovGo.AddComponent<FieldOfView2D>();
            }

            // 6. Player Survivor
            Player = FindAnyObjectByType<PlayerController>();
            if (Player == null)
            {
                var pGo = new GameObject("PlayerSurvivor");
                pGo.AddComponent<SpriteRenderer>();
                pGo.AddComponent<Rigidbody2D>();
                pGo.AddComponent<CircleCollider2D>();
                Player = pGo.AddComponent<PlayerController>();
            }
            camFollow.Target = Player.transform;
            if (AudioManager.Instance != null)
                AudioManager.Instance.SetListenerTarget(Player.transform);

            // 7. Adaptive AI Director
            Director = FindAnyObjectByType<AIDirector>();
            if (Director == null)
            {
                var dGo = new GameObject("AdaptiveAIDirector");
                dGo.transform.SetParent(transform, false);
                Director = dGo.AddComponent<AIDirector>();
            }

            // 8. Industrial HUD UI
            if (FindAnyObjectByType<IndustrialHUDController>() == null)
            {
                var uiGo = new GameObject("IndustrialHUD");
                uiGo.AddComponent<IndustrialHUDController>();
            }
        }

        public void StartNewSurvivalRun(bool startPausedOnMenu = false)
        {
            CurrentDay = 1;
            HourOfDay = 8.5f;
            TotalElapsedGameHours = 0f;
            CurrentWeather = WeatherType.Overcast;
            _weatherDurationHours = 7f;
            _waterShutoffAnnounced = false;
            _powerShutoffAnnounced = false;
            _spoilageTickAccumulator = 0f;

            City.LoadSector();
            Lighting.Initialize(FindGlobalLight(), City.Buildings);
            Player.Initialize(City, FieldOfView);
            Player.Health.BindClock(() => (CurrentDay, HourOfDay));
            Player.ResetForNewSurvivor(City.PlayerSpawnPosition, _survivorCounter++);

            FieldOfView.Bind(City.GridData, Player.transform);
            FieldOfView.SetVisionParameters(Vector2.right, GameConstants.FovViewDistance);
            FieldOfView.RebuildFovGeometry(City.PlayerSpawnPosition);

            Director.InitializeDirector(City.GridData, City.ZombieSpawnPoints, Player, FieldOfView);

            var camFollow = Camera.main != null ? Camera.main.GetComponent<TopDownCameraFollow>() : null;
            camFollow?.SnapImmediately();

            Lighting.UpdateLighting(HourOfDay, CurrentWeather, IsPowerGridOnline);
            if (AudioManager.Instance != null)
                AudioManager.Instance.SetWeather(CurrentWeather);

            _isGameRunning = !startPausedOnMenu;
            Time.timeScale = startPausedOnMenu ? 0f : 1f;

            if (!startPausedOnMenu)
            {
                GameEvents.RaiseToast("Карантинний Сектор-7Д. Виживіть якомога довше!", MoodleSeverity.Green);
            }
            GameEvents.RaiseTimeUpdated(CurrentDay, HourOfDay, CurrentWeather);
        }

        public void ResumeGameplay()
        {
            _isGameRunning = true;
            Time.timeScale = 1f;
        }

        public bool SaveAndReturnToMenu()
        {
            bool saved = SaveGameManager.SaveCurrentRun(this);
            _isGameRunning = false;
            Time.timeScale = 0f;
            if (Player != null)
                Player.OpenWorldContainer = null;
            if (saved)
                GameEvents.RaiseToast("Прогрес збережено!", MoodleSeverity.Green);
            return saved;
        }

        public bool LoadSavedSurvivalRun()
        {
            var data = SaveGameManager.ReadSaveData();
            if (data == null) return false;

            ActiveBalanceIndex = Mathf.Clamp(data.BalanceIndex, 0, 2);
            ActiveBalanceProfile = SurvivalBalanceProfileSO.CreateRuntimePreset(ActiveBalanceIndex);
            _survivorCounter = Mathf.Max(2, data.SurvivorCounter);

            CurrentDay = Mathf.Max(1, data.CurrentDay);
            HourOfDay = Mathf.Clamp(data.HourOfDay, 0f, 23.99f);
            TotalElapsedGameHours = Mathf.Max(0f, data.TotalElapsedGameHours);
            CurrentWeather = data.CurrentWeather;
            _weatherDurationHours = 7f;
            _waterShutoffAnnounced = data.WaterShutoffAnnounced || !IsWaterUtilityOnline;
            _powerShutoffAnnounced = data.PowerShutoffAnnounced || !IsPowerGridOnline;
            _spoilageTickAccumulator = 0f;

            City.LoadSector();
            SaveGameManager.ApplyWorldState(this, data);
            Lighting.Initialize(FindGlobalLight(), City.Buildings);

            Player.Initialize(City, FieldOfView);
            Player.Health.BindClock(() => (CurrentDay, HourOfDay));
            Player.ResetForNewSurvivor(new Vector2(data.PlayerX, data.PlayerY), _survivorCounter);

            // Restore Inventory
            int slotCap = InventorySystem.BaseSlotCount + (data.HasBackpackEquipped ? InventorySystem.BackpackBonusSlots : 0);
            var restoredSlots = new ItemInstance[slotCap];
            if (data.InventorySlots != null)
            {
                for (int i = 0; i < data.InventorySlots.Count; i++)
                {
                    var se = data.InventorySlots[i];
                    if (se != null && se.SlotIndex >= 0 && se.SlotIndex < slotCap)
                        restoredSlots[se.SlotIndex] = se.Item;
                }
            }
            Player.Inventory.RestoreSavedState(data.HasBackpackEquipped, data.ActiveHotbarIndex, restoredSlots, data.UnlockedBlueprints);

            // Restore Health & Telemetry & Player Transform/Flashlight/Generator Carry
            Player.Health.RestoreSavedState(
                data.CoreHealth, data.BloodMl, data.Pain, data.PainkillerSuppression,
                data.SystemicSepsis, data.AntibioticShield, data.Stamina,
                data.Hunger, data.Thirst, data.Energy, data.BodyTempC, data.ClothingWetness,
                data.BodyZones);

            Player.Telemetry.RestoreSavedState(
                data.SurvivorCodeName, data.DaysSurvived, data.TotalHoursSurvived, data.DistanceWalkedMeters,
                data.ZombiesNeutralized, data.WalkersKilled, data.SprintersKilled, data.HazmatsKilled,
                data.ShotsFired, data.MeleeStrikes, data.BarricadesBuilt, data.TotalInjuriesSustained,
                data.MedicalChart, data.DiscoveredLoreIds);

            Player.RestoreSavedState(
                new Vector2(data.PlayerX, data.PlayerY),
                new Vector2(data.AimX, data.AimY),
                data.Stance,
                data.IsFlashlightOn,
                data.FlashlightBattery,
                data.IsCarryingGenerator,
                data.CarriedGeneratorTitleUk,
                data.CarriedGeneratorFuelHours,
                data.IsCarryingCrate,
                data.CarriedCrateTitleUk,
                data.CarriedCrateItems);

            FieldOfView.Bind(City.GridData, Player.transform);
            FieldOfView.SetVisionParameters(Player.AimDirection, GameConstants.FovViewDistance);
            FieldOfView.RebuildFovGeometry(Player.transform.position);

            // Restore Zombies
            Director.BindWithoutInitialSpawns(City.GridData, Player, FieldOfView);
            if (data.Zombies != null)
            {
                for (int i = 0; i < data.Zombies.Count; i++)
                {
                    var sz = data.Zombies[i];
                    var z = Director.SpawnZombie(new Vector2(sz.X, sz.Y), sz.Archetype);
                    z.RestoreSavedHealth(sz.CurrentHealth);
                }
            }

            var camFollow = Camera.main != null ? Camera.main.GetComponent<TopDownCameraFollow>() : null;
            camFollow?.SnapImmediately();

            Lighting.UpdateLighting(HourOfDay, CurrentWeather, IsPowerGridOnline);
            if (AudioManager.Instance != null)
                AudioManager.Instance.SetWeather(CurrentWeather);

            _isGameRunning = true;
            Time.timeScale = 1f;
            GameEvents.RaiseToast($"Завантажено збереження: День {CurrentDay} ({data.SurvivorCodeName})", MoodleSeverity.Green);
            GameEvents.RaiseTimeUpdated(CurrentDay, HourOfDay, CurrentWeather);
            return true;
        }

        public void SetPaused(bool paused)
        {
            Time.timeScale = paused ? 0f : 1f;
        }

        private void Update()
        {
            if (!_isGameRunning || Player == null || Player.Health == null || Player.Health.IsDead)
                return;

            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            float secPerGameHour = IsNightTime
                ? GameConstants.NightRealSecondsPerGameHour
                : GameConstants.DayRealSecondsPerGameHour;
            float deltaHours = dt / secPerGameHour;
            AdvanceClockByHours(deltaHours);
        }

        /// <summary>
        /// Advances world clock, weather, food spoilage, stations, and Day 3/4 infrastructure collapse.
        /// </summary>
        public void AdvanceClockByHours(float deltaHours)
        {
            if (deltaHours <= 0f) return;

            TotalElapsedGameHours += deltaHours;
            HourOfDay += deltaHours;
            while (HourOfDay >= 24f)
            {
                HourOfDay -= 24f;
                CurrentDay++;
                CheckInfrastructureCollapseMilestones();
            }

            Player?.Telemetry?.UpdateTimeSurvived(CurrentDay, TotalElapsedGameHours);

            // Weather transitions
            _weatherDurationHours -= deltaHours;
            if (_weatherDurationHours <= 0f)
            {
                RollNextWeather();
            }

            // Spoilage & Stations tick every 0.20 in-game hours
            _spoilageTickAccumulator += deltaHours;
            if (_spoilageTickAccumulator >= 0.20f)
            {
                float step = _spoilageTickAccumulator;
                _spoilageTickAccumulator = 0f;

                Player?.Inventory?.TickFoodSpoilage(step);

                if (City != null)
                {
                    for (int i = 0; i < City.Containers.Count; i++)
                    {
                        var cont = City.Containers[i];
                        if (cont == null) continue;
                        bool powered = IsBuildingPowered(cont.BuildingId);
                        cont.TickSpoilage(step, powered);
                    }

                    for (int i = 0; i < City.Stations.Count; i++)
                    {
                        City.Stations[i]?.TickStation(step, CurrentWeather);
                    }

                    City.TickEcosystem(step, CurrentWeather);
                }
            }

            Lighting?.UpdateLighting(HourOfDay, CurrentWeather, IsPowerGridOnline);
            GameEvents.RaiseTimeUpdated(CurrentDay, HourOfDay, CurrentWeather);
        }

        private bool IsBuildingPowered(int buildingId)
        {
            if (IsPowerGridOnline) return true;
            if (buildingId < 0 || City == null) return false;
            for (int i = 0; i < City.Buildings.Count; i++)
            {
                var b = City.Buildings[i];
                if (b.Id == buildingId && b.LocalGenerator != null && b.LocalGenerator.IsActive)
                    return true;
            }
            return false;
        }

        private void CheckInfrastructureCollapseMilestones()
        {
            if (!_waterShutoffAnnounced && !IsWaterUtilityOnline)
            {
                _waterShutoffAnnounced = true;
                GameEvents.RaiseInfrastructureChanged(IsWaterUtilityOnline, IsPowerGridOnline);
                GameEvents.RaiseToast("ДЕНЬ 3: Міський водопровід вимкнено! Збирайте дощову воду й кип'ятіть на вогні.", MoodleSeverity.Red);
            }

            if (!_powerShutoffAnnounced && !IsPowerGridOnline)
            {
                _powerShutoffAnnounced = true;
                GameEvents.RaiseInfrastructureChanged(IsWaterUtilityOnline, IsPowerGridOnline);
                GameEvents.RaiseToast("ДЕНЬ 4: Електромережа міста згасла! Холодильники знеструмлені — шукайте генератор і пальне.", MoodleSeverity.Red);
            }
        }

        private void RollNextWeather()
        {
            _weatherDurationHours = Random.Range(5f, 10f);
            float r = Random.value;
            CurrentWeather = r < 0.42f ? WeatherType.Overcast
                : r < 0.70f ? WeatherType.LightRain
                : r < 0.86f ? WeatherType.ColdStorm
                : WeatherType.DenseFog;

            if (AudioManager.Instance != null)
                AudioManager.Instance.SetWeather(CurrentWeather);

            GameEvents.RaiseToast($"Погода змінилася: {CurrentWeather.ToUkrainian()}", MoodleSeverity.None);
        }

        public void SetWeatherDebug(WeatherType weather)
        {
            CurrentWeather = weather;
            _weatherDurationHours = 8f;
            if (AudioManager.Instance != null)
                AudioManager.Instance.SetWeather(CurrentWeather);
            Lighting?.UpdateLighting(HourOfDay, CurrentWeather, IsPowerGridOnline);
            GameEvents.RaiseTimeUpdated(CurrentDay, HourOfDay, CurrentWeather);
            GameEvents.RaiseToast($"Погода встановлена: {CurrentWeather.ToUkrainian()}", MoodleSeverity.None);
        }

        private void HandlePermadeath(string causeOfDeathUk)
        {
            _isGameRunning = false;
            Player?.Telemetry?.ArchivePermadeathRun(causeOfDeathUk);
            SaveGameManager.DeleteSaveFile();
            Time.timeScale = 0f;
        }

        private Light2D FindGlobalLight()
        {
            var lights = UnityObjectExtensions.FindAllObjects<Light2D>();
            for (int i = 0; i < lights.Length; i++)
                if (lights[i].lightType == Light2D.LightType.Global) return lights[i];
            return null;
        }
    }
}
