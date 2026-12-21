using System.Collections.Generic;
using LastBlock.Acoustics;
using LastBlock.Core;
using LastBlock.Inventory;
using LastBlock.Vision;
using LastBlock.World;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;

namespace LastBlock.Player
{
    /// <summary>
    /// Core 8-directional Survivor controller integrating Stealth, Surface Acoustics, Flashlight Light2D,
    /// Roof Cutaways, World Interactions, Barricading, Inventory, and 6-Zone Anatomical Health.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer), typeof(Rigidbody2D), typeof(CircleCollider2D))]
    public class PlayerController : MonoBehaviour
    {
        public float BaseWalkSpeed = 3.65f;
        public float SprintMultiplier = 1.55f;
        public float CrouchMultiplier = 0.55f;

        public AnatomicalHealthSystem Health { get; private set; }
        public InventorySystem Inventory { get; private set; }
        public PlayerTelemetryProfile Telemetry { get; private set; }
        public PlayerCombat Combat { get; private set; }
        public WorldGrid WorldGrid { get; private set; }

        public MoveStance CurrentStance { get; private set; } = MoveStance.Walk;
        public Vector2 AimDirection { get; private set; } = Vector2.right;
        public bool IsMoving { get; private set; }
        public bool IsIndoors { get; private set; }
        public bool IsPeekingBuilding { get; private set; }
        public bool IsInWater { get; private set; }
        public bool IsInDeepWater { get; private set; }
        public bool IsNearHeatSource { get; private set; }
        public bool IsFlashlightOn { get; private set; }
        public float FlashlightBattery { get; private set; } = 85f;

        // Two-handed heavy carry (Variant B: Portable Generator)
        public bool IsCarryingGenerator { get; private set; }
        public float CarriedGeneratorFuelHours { get; private set; }
        public string CarriedGeneratorTitleUk { get; private set; } = "Резервний дизель-генератор";

        public bool IsCarryingCrate { get; private set; }
        public string CarriedCrateTitleUk { get; private set; } = "Ящик";
        public List<ItemInstance> CarriedCrateItems { get; } = new List<ItemInstance>();
        public bool IsCarryingHeavyObject => IsCarryingGenerator || IsCarryingCrate;

        public string ActiveInteractionPromptUk { get; private set; } = string.Empty;
        public Transform HighlightedInteractableTransform { get; private set; }
        public string CurrentBuildingNameUk { get; private set; } = string.Empty;
        public string PeekedBuildingNameUk { get; private set; } = string.Empty;
        public WorldContainer OpenWorldContainer { get; set; }
        public bool IsUiBlockingGameplay { get; set; }

        private SpriteRenderer _sr;
        private SpriteRenderer _shadowSr;
        private SpriteRenderer _carriedGeneratorSr;
        private SpriteRenderer _carriedCrateSr;
        private Rigidbody2D _rb;
        private Light2D _flashlight;
        private FieldOfView2D _fov;
        private CityGenerator _city;

        private Vector2 _moveInput;
        private Vector2 _lastRecordedPos;
        private float _footstepTimer;
        private float _decoyCooldown;
        private float _fishingCooldown;
        private float _handsFullToastCooldown;
        private bool _crouchToggled;
        private float _stridePhase;
        private float _bodyImpulseOffset;
        private Vector2 _knockbackVelocity;
        private float _postHitGraceTimer;
        private float _grabSlowTimer;
        private float _blockToastCooldown;
        private float _unarmedAttackVisualTimer;
        private float _currentFovAngle = GameConstants.FovDayAngleDegrees;
        private readonly HashSet<int> _discoveredBuildings = new HashSet<int>();

        public bool IsInLitRoom { get; private set; }
        public bool IsGrabbedByZombie => _grabSlowTimer > 0.01f;
        public float PostHitGraceRemaining => _postHitGraceTimer;

        public void Initialize(CityGenerator city, FieldOfView2D fov)
        {
            _city = city;
            WorldGrid = city.GridData;
            _fov = fov;

            _sr = GetComponent<SpriteRenderer>();
            _sr.sortingLayerName = GameConstants.SortEntities;
            var litShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (litShader != null) _sr.sharedMaterial = new Material(litShader);
            _shadowSr = ContactShadowUtility.AttachShadow(transform, new Vector2(0.05f, -0.14f), new Vector2(0.92f, 0.64f), 0.54f, 2);

            _rb = GetComponent<Rigidbody2D>();
            _rb.gravityScale = 0f;
            _rb.freezeRotation = true;
            _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;

            var col = GetComponent<CircleCollider2D>();
            col.radius = 0.33f;
            gameObject.layer = GameConstants.LayerPlayer;

            if (GetComponent<YSortRenderer>() == null)
                gameObject.AddComponent<YSortRenderer>();

            Telemetry = gameObject.GetOrAddComponent<PlayerTelemetryProfile>();
            Health = gameObject.GetOrAddComponent<AnatomicalHealthSystem>();
            Inventory = gameObject.GetOrAddComponent<InventorySystem>();
            Combat = gameObject.GetOrAddComponent<PlayerCombat>();
            Combat.Initialize(this);

            SetupFlashlight();
            SetupCarriedGeneratorVisual();
            SetupCarriedCrateVisual();
            UpdateEquippedSprite();

            _lastRecordedPos = transform.position;
        }

        private void SetupCarriedGeneratorVisual()
        {
            var existing = transform.Find("CarriedGeneratorVisual");
            if (existing != null) Destroy(existing.gameObject);

            var cgGo = new GameObject("CarriedGeneratorVisual");
            cgGo.transform.SetParent(transform, false);
            cgGo.transform.localPosition = new Vector3(0.38f, 0f, 0f);
            cgGo.transform.localScale = new Vector3(0.68f, 0.68f, 1f);

            _carriedGeneratorSr = cgGo.AddComponent<SpriteRenderer>();
            _carriedGeneratorSr.sprite = SpriteRegistry.GetSprite("World/prop_generator");
            _carriedGeneratorSr.sortingLayerName = GameConstants.SortEntities;
            var litShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (litShader != null) _carriedGeneratorSr.sharedMaterial = new Material(litShader);
            _carriedGeneratorSr.enabled = false;
        }

        private void SetupFlashlight()
        {
            var existing = transform.Find("TacticalFlashlight2D");
            if (existing != null) Destroy(existing.gameObject);

            var flGo = new GameObject("TacticalFlashlight2D");
            flGo.transform.SetParent(transform, false);
            flGo.transform.localPosition = new Vector3(0.25f, 0f, 0f);
            // URP Light2D Point cones orient along local +Y; -90 Z aligns cone with player's +X aim!
            flGo.transform.localEulerAngles = new Vector3(0f, 0f, -90f);

            _flashlight = flGo.AddComponent<Light2D>();
            _flashlight.lightType = Light2D.LightType.Point;
            _flashlight.color = new Color(0.95f, 0.94f, 0.84f, 1f);
            _flashlight.pointLightInnerAngle = 52f;
            _flashlight.pointLightOuterAngle = 112f;
            _flashlight.pointLightInnerRadius = 2.0f;
            _flashlight.pointLightOuterRadius = 13.5f;
            _flashlight.intensity = 1.25f;
            _flashlight.shadowsEnabled = true;
            _flashlight.shadowIntensity = 0.82f;
            _flashlight.enabled = false;
            IsFlashlightOn = false;
        }

        private void SetupCarriedCrateVisual()
        {
            var existing = transform.Find("CarriedCrateVisual");
            if (existing != null) Destroy(existing.gameObject);

            var ccGo = new GameObject("CarriedCrateVisual");
            ccGo.transform.SetParent(transform, false);
            ccGo.transform.localPosition = new Vector3(0.42f, 0f, 0f);
            ccGo.transform.localScale = new Vector3(0.72f, 0.72f, 1f);
            _carriedCrateSr = ccGo.AddComponent<SpriteRenderer>();
            _carriedCrateSr.sprite = SpriteRegistry.GetSprite("World/prop_crate");
            _carriedCrateSr.sortingLayerName = GameConstants.SortEntities;
            var litShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (litShader != null) _carriedCrateSr.sharedMaterial = new Material(litShader);
            _carriedCrateSr.enabled = false;
        }

        public void ResetForNewSurvivor(Vector2 spawnPos, int survivorNumber)
        {
            transform.position = new Vector3(spawnPos.x, spawnPos.y, 0f);
            _lastRecordedPos = spawnPos;
            _crouchToggled = false;
            CurrentStance = MoveStance.Walk;
            FlashlightBattery = 90f;
            IsFlashlightOn = false;
            if (_flashlight != null) _flashlight.enabled = false;
            IsCarryingGenerator = false;
            CarriedGeneratorFuelHours = 0f;
            if (_carriedGeneratorSr != null) _carriedGeneratorSr.enabled = false;
            IsCarryingCrate = false;
            CarriedCrateTitleUk = "Ящик";
            CarriedCrateItems.Clear();
            if (_carriedCrateSr != null) _carriedCrateSr.enabled = false;
            OpenWorldContainer = null;
            _discoveredBuildings.Clear();
            _discoveredBuildings.Add(0); // Starter Cabin already known
            _bodyImpulseOffset = 0f;
            _knockbackVelocity = Vector2.zero;
            _postHitGraceTimer = 0f;
            _grabSlowTimer = 0f;
            _blockToastCooldown = 0f;
            _currentFovAngle = GameConstants.FovDayAngleDegrees;
            IsInLitRoom = false;

            Health.ResetFullHealth();
            Inventory.PopulateStarterLoadout();
            Telemetry.ResetRun(survivorNumber);
            UpdateEquippedSprite();
        }

        private void OnEnable()
        {
            GameEvents.OnInventoryChanged += UpdateEquippedSprite;
        }

        private void OnDisable()
        {
            GameEvents.OnInventoryChanged -= UpdateEquippedSprite;
        }

        private void Update()
        {
            if (Health == null || Health.IsDead || Time.timeScale <= 0.001f)
            {
                _moveInput = Vector2.zero;
                IsMoving = false;
                return;
            }

            HandleHotkeysAndStance();
            UpdateAimAndVision();
            UpdateEnvironmentAndRoofCutaways();
            ScanNearbyInteractables();
            TickFlashlight(Time.deltaTime);

            float dt = Time.deltaTime;
            if (_decoyCooldown > 0f) _decoyCooldown -= dt;
            if (_fishingCooldown > 0f) _fishingCooldown -= dt;
            if (_handsFullToastCooldown > 0f) _handsFullToastCooldown -= dt;
            if (_unarmedAttackVisualTimer > 0f)
            {
                _unarmedAttackVisualTimer -= dt;
                if (_unarmedAttackVisualTimer <= 0f)
                    UpdateEquippedSprite();
            }
            TickCombatTimers(dt);
            var gm = GameManager.Instance;
            WeatherType weather = gm != null ? gm.CurrentWeather : WeatherType.Overcast;
            Health.SimulateTick(dt, IsMoving, CurrentStance, IsIndoors, IsNearHeatSource, weather, IsInWater, IsInDeepWater);
        }

        private void FixedUpdate()
        {
            if (Health == null || Health.IsDead || _rb == null)
            {
                if (_rb != null) _rb.linearVelocity = Vector2.zero;
                return;
            }

            float stanceMult = CurrentStance switch
            {
                MoveStance.Sprint => SprintMultiplier,
                MoveStance.Crouch => CrouchMultiplier,
                _ => 1.0f
            };

            float bioMult = Health.MovementSpeedMultiplier;
            float weightMult = Inventory != null ? Inventory.WeightSpeedMultiplier : 1.0f;
            float carryMult = IsCarryingGenerator ? 0.62f : (IsCarryingCrate ? ComputeCrateCarrySpeedMultiplier() : 1.0f);
            float grabMult = IsGrabbedByZombie ? 0.45f : 1.0f;
            float waterMult = IsInDeepWater ? 0.38f : (IsInWater ? 0.52f : 1.0f);
            float finalSpeed = BaseWalkSpeed * stanceMult * bioMult * weightMult * carryMult * grabMult * waterMult;

            _rb.linearVelocity = _moveInput * finalSpeed + _knockbackVelocity;
            _knockbackVelocity = Vector2.MoveTowards(_knockbackVelocity, Vector2.zero, Time.fixedDeltaTime * 15.5f);
            IsMoving = _moveInput.sqrMagnitude > 0.01f;

            Vector2 curPos = _rb.position;
            float moved = Vector2.Distance(curPos, _lastRecordedPos);
            if (moved > 0.001f)
            {
                Telemetry?.RecordMovementDelta(moved);
                _lastRecordedPos = curPos;
            }

            if (IsMoving)
            {
                TickFootsteps(Time.fixedDeltaTime, finalSpeed);
            }
            else
            {
                _footstepTimer = 0.08f;
            }
        }

        private void HandleHotkeysAndStance()
        {
            _moveInput = GameInput.GetMoveAxes();

            // Hotbar selection 1..6 + Mouse Scroll
            for (int i = 0; i < InventorySystem.HotbarSize; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                    Inventory?.SelectHotbarSlot(i);
            }

            if (!IsUiBlockingGameplay)
            {
                float scroll = Input.mouseScrollDelta.y;
                if (Mathf.Abs(scroll) > 0.1f && Inventory != null)
                {
                    int dir = scroll > 0 ? -1 : 1;
                    int next = (Inventory.ActiveHotbarIndex + dir + InventorySystem.HotbarSize) % InventorySystem.HotbarSize;
                    Inventory.SelectHotbarSlot(next);
                }
            }

            // Crouch toggle / Sprint hold
            if (GameInput.GetActionDown(GameActionKey.Crouch))
                _crouchToggled = !_crouchToggled;

            if (GameInput.GetActionHeld(GameActionKey.Sprint) && _moveInput.sqrMagnitude > 0.05f && Health.CanSprint && !IsCarryingHeavyObject && !IsGrabbedByZombie && !IsInWater)
            {
                _crouchToggled = false;
                CurrentStance = MoveStance.Sprint;
            }
            else if (_crouchToggled)
            {
                CurrentStance = MoveStance.Crouch;
            }
            else
            {
                CurrentStance = MoveStance.Walk;
            }

            // Flashlight [F]
            if (GameInput.GetActionDown(GameActionKey.Flashlight))
            {
                ToggleFlashlight();
            }

            // Quick Bandage [Q]
            if (GameInput.GetActionDown(GameActionKey.QuickBandage))
            {
                if (IsCarryingHeavyObject)
                {
                    NotifyHandsBusyWithCarry();
                }
                else
                {
                    PerformQuickBandage();
                }
            }

            // Reload [R]
            if (GameInput.GetActionDown(GameActionKey.Reload))
            {
                if (IsCarryingHeavyObject)
                    NotifyHandsBusyWithCarry();
                else
                    Combat?.TryStartReload();
            }

            // Quick Shove [V] & Acoustic Decoy Throw [G]
            if (GameInput.GetActionDown(GameActionKey.QuickShove) && !IsUiBlockingGameplay)
            {
                if (IsCarryingHeavyObject)
                    NotifyHandsBusyWithCarry();
                else
                    Combat?.TryQuickShove();
            }
            if (GameInput.GetActionDown(GameActionKey.ThrowDecoy) && !IsUiBlockingGameplay && _decoyCooldown <= 0f)
            {
                if (IsCarryingHeavyObject)
                {
                    TryDropCarriedObject();
                }
                else
                {
                    _decoyCooldown = 2.5f;
                    Vector2 targetWorld = GameInput.GetMouseWorldPosition(Camera.main);
                    AcousticDecoyProjectile.Throw(transform.position, targetWorld, WorldGrid);
                    AudioManager.Instance?.PlayAtPosition("melee_swing", transform.position, 0.45f, 10f);
                }
            }

            // Right Mouse Button [ПКМ]: pick up nearby generator/crate OR drop carried object!
            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (!IsUiBlockingGameplay && !pointerOverUi && Input.GetMouseButtonDown(1))
            {
                if (IsCarryingHeavyObject)
                {
                    TryDropCarriedObject();
                    return;
                }

                var nearGen = FindNearestGeneratorStation(1.95f);
                if (nearGen != null)
                {
                    TryPickupGenerator(nearGen);
                    return;
                }

                var nearCrate = FindNearestPortableCrate(1.85f);
                if (nearCrate != null)
                {
                    TryPickupCrate(nearCrate);
                    return;
                }

                if (IsNearWaterShore(out var waterPosRmb))
                {
                    TryScoopWaterFromShore(waterPosRmb);
                    return;
                }
            }

            // Interact [E] & Barricade / Pickup Generator or Crate [B]
            if (GameInput.GetActionDown(GameActionKey.Interact))
            {
                bool shiftHeld = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
                ExecuteWorldInteract(shiftHeld);
            }
            if (GameInput.GetActionDown(GameActionKey.Barricade))
            {
                if (IsCarryingHeavyObject)
                    TryDropCarriedObject();
                else
                    ExecuteWorldInteract(true);
            }

            // Primary Combat [LMB] when not clicking UI
            if (!IsUiBlockingGameplay && !pointerOverUi)
            {
                if (IsCarryingHeavyObject)
                {
                    if (Input.GetMouseButtonDown(0))
                        NotifyHandsBusyWithCarry();
                }
                else
                {
                    var eq = Inventory?.GetActiveEquippedItem();
                    bool isAutoRifle = eq?.Definition != null && eq.IdMatches("rifle");
                    if (isAutoRifle ? Input.GetMouseButton(0) : Input.GetMouseButtonDown(0))
                    {
                        Combat?.TryPrimaryAttack();
                    }
                }
            }

            // Close open container if walking away or if a wall/door blocks reach
            if (OpenWorldContainer != null &&
                (Vector2.Distance(transform.position, OpenWorldContainer.transform.position) > 2.2f ||
                 !CanReachInteractable(transform.position, OpenWorldContainer)))
            {
                OpenWorldContainer = null;
            }
        }

        public void TriggerBodyImpulse(float forwardUnits)
        {
            _bodyImpulseOffset = Mathf.Clamp(forwardUnits, -0.22f, 0.24f);
        }

        private void LateUpdate()
        {
            if (_shadowSr != null)
            {
                _shadowSr.transform.position = transform.position + new Vector3(0.05f, -0.13f, 0f);
                _shadowSr.transform.rotation = Quaternion.identity;
            }
            if (_carriedGeneratorSr != null && _carriedGeneratorSr.enabled && _sr != null)
            {
                _carriedGeneratorSr.sortingOrder = _sr.sortingOrder + 2;
            }
            if (_carriedCrateSr != null && _carriedCrateSr.enabled && _sr != null)
            {
                _carriedCrateSr.sortingOrder = _sr.sortingOrder + 2;
            }
        }

        private void UpdateAimAndVision()
        {
            float dt = Time.deltaTime;
            _bodyImpulseOffset = Mathf.Lerp(_bodyImpulseOffset, 0f, dt * 16f);

            if (IsMoving)
            {
                float rate = CurrentStance == MoveStance.Sprint ? 15.5f : CurrentStance == MoveStance.Crouch ? 6.5f : 10.5f;
                _stridePhase += dt * rate;
            }
            else
            {
                _stridePhase = Mathf.Lerp(_stridePhase, 0f, dt * 8f);
            }

            float strideSwayDeg = IsMoving
                ? Mathf.Sin(_stridePhase) * (CurrentStance == MoveStance.Sprint ? 6.8f : CurrentStance == MoveStance.Crouch ? 2.4f : 4.2f)
                : 0f;

            float breathScale = CurrentStance == MoveStance.Crouch ? 0.93f : 1.0f;
            breathScale += Mathf.Sin(Time.time * 2.6f) * 0.014f + _bodyImpulseOffset * 0.22f;
            transform.localScale = new Vector3(breathScale, breathScale, 1f);

            Vector2 mouseWorld = GameInput.GetMouseWorldPosition(Camera.main);
            Vector2 delta = mouseWorld - (Vector2)transform.position;
            if (delta.sqrMagnitude > 0.002f && !IsUiBlockingGameplay)
            {
                AimDirection = delta.normalized;
                float angle = Mathf.Atan2(AimDirection.y, AimDirection.x) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0f, 0f, angle + strideSwayDeg);
            }

            if (_fov != null)
            {
                float range = GameConstants.FovViewDistance;
                float targetAngle = GameConstants.FovDayAngleDegrees;
                var gm = GameManager.Instance;
                if (gm != null)
                {
                    float daylight01 = gm.Lighting != null
                        ? Mathf.InverseLerp(0.18f, 0.80f, gm.Lighting.CurrentAmbientBrightness)
                        : (gm.IsNightTime ? 0f : 1f);

                    targetAngle = Mathf.Lerp(GameConstants.FovNightAngleDegrees, GameConstants.FovDayAngleDegrees, daylight01);
                    if (IsInLitRoom)
                        targetAngle = Mathf.Max(targetAngle, GameConstants.FovNightLitRoomAngleDegrees);
                    if (IsFlashlightOn)
                        targetAngle = Mathf.Max(targetAngle, GameConstants.FovNightFlashlightAngleDegrees);

                    if (gm.CurrentWeather == WeatherType.DenseFog)
                        range *= 0.68f;
                    if (!IsFlashlightOn && !IsInLitRoom)
                        range *= Mathf.Lerp(0.65f, 1.0f, daylight01);
                }

                float blend = 1f - Mathf.Exp(-7.5f * Time.deltaTime);
                _currentFovAngle = Mathf.Lerp(_currentFovAngle, targetAngle, blend);
                _fov.SetVisionParameters(AimDirection, range, _currentFovAngle);
            }
        }

        private void UpdateEnvironmentAndRoofCutaways()
        {
            if (WorldGrid == null || _city == null) return;

            var standingCell = WorldGrid.GetCellAtWorld(transform.position);
            IsInWater = standingCell != null && standingCell.IsWater;
            IsInDeepWater = standingCell != null && standingCell.IsDeepWater;

            int bId = standingCell != null ? standingCell.BuildingId : -1;
            IsIndoors = bId >= 0;
            IsInLitRoom = false;
            CurrentBuildingNameUk = string.Empty;
            PeekedBuildingNameUk = string.Empty;

            int peekBuildingId = bId < 0 ? FindPeekedBuildingId() : -1;
            IsPeekingBuilding = peekBuildingId >= 0;

            if (AudioManager.Instance != null)
                AudioManager.Instance.SetIndoorState(IsIndoors);

            bool cityPowerOnline = GameManager.Instance != null && GameManager.Instance.IsPowerGridOnline;
            for (int i = 0; i < _city.Buildings.Count; i++)
            {
                var b = _city.Buildings[i];
                bool insideThis = b.Id == bId;
                bool peekingThis = !insideThis && b.Id == peekBuildingId;
                b.RoofController?.SetRevealed(insideThis, peekingThis);
                if (insideThis)
                {
                    CurrentBuildingNameUk = b.NameUk;
                    bool hasPower = cityPowerOnline || (b.LocalGenerator != null && b.LocalGenerator.IsActive);
                    if (hasPower && b.LightsSwitchedOn && (b.InteriorLights.Count > 0 || b.LightSwitches.Count > 0))
                        IsInLitRoom = true;
                    if (_discoveredBuildings.Add(b.Id))
                    {
                        GameEvents.RaiseToast($"Відкрито локацію: {b.NameUk}", MoodleSeverity.Green);
                    }
                }
                else if (peekingThis)
                {
                    PeekedBuildingNameUk = b.NameUk;
                }
            }

            // Check heat sources (active Campfires within 3.8 tiles)
            IsNearHeatSource = false;
            for (int i = 0; i < _city.Stations.Count; i++)
            {
                var st = _city.Stations[i];
                if (st != null && st.Kind == StationKind.Campfire && st.IsActive &&
                    Vector2.Distance(transform.position, st.transform.position) <= 3.8f)
                {
                    IsNearHeatSource = true;
                    break;
                }
            }
        }

        /// <summary>
        /// Detects when the survivor stands near an unbarricaded window or open door and looks inside,
        /// allowing roof cutaway so the player can see interior rooms, loot, and zombies through the portal.
        /// </summary>
        public int FindPeekedBuildingId()
        {
            if (WorldGrid == null) return -1;

            Vector2 origin = transform.position;
            Vector2Int pc = WorldGrid.WorldToCell(origin);
            int bestBuildingId = -1;
            float bestScore = float.MaxValue;

            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    var cell = WorldGrid.GetCell(pc.x + dx, pc.y + dy);
                    if (cell?.Portal == null || cell.Portal.BlocksVision) continue;

                    Vector2 portalPos = WorldGrid.CellToWorldCenter(pc.x + dx, pc.y + dy);
                    Vector2 toPortal = portalPos - origin;
                    float dist = toPortal.magnitude;
                    if (dist > 2.25f) continue;

                    float angle = dist > 0.05f ? Vector2.Angle(AimDirection, toPortal) : 0f;
                    if (angle > 75f && dist > 1.15f) continue;

                    if (!WorldGrid.HasLineOfSight(origin, portalPos)) continue;

                    int portalBuildingId = ResolvePortalBuildingId(pc.x + dx, pc.y + dy);
                    if (portalBuildingId < 0) continue;

                    float score = dist + (angle / 90f) * 0.8f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestBuildingId = portalBuildingId;
                    }
                }
            }

            return bestBuildingId;
        }

        private int ResolvePortalBuildingId(int px, int py)
        {
            var center = WorldGrid.GetCell(px, py);
            if (center != null && center.BuildingId >= 0) return center.BuildingId;

            int[] ox = { 1, -1, 0, 0 };
            int[] oy = { 0, 0, 1, -1 };
            for (int i = 0; i < 4; i++)
            {
                var nb = WorldGrid.GetCell(px + ox[i], py + oy[i]);
                if (nb != null && nb.BuildingId >= 0)
                    return nb.BuildingId;
            }
            return -1;
        }

        private void TickFootsteps(float fdt, float currentSpeed)
        {
            _footstepTimer -= fdt * Mathf.Clamp(currentSpeed / 3.4f, 0.5f, 1.9f);
            if (_footstepTimer > 0f) return;

            _footstepTimer = 0.42f;
            SurfaceType surface = WorldGrid != null ? WorldGrid.GetSurfaceAtWorld(transform.position) : SurfaceType.Grass;
            float weightMult = Inventory != null ? Inventory.WeightNoiseMultiplier : 1f;
            if (IsCarryingGenerator) weightMult *= 1.45f;
            else if (IsCarryingCrate) weightMult *= 1.25f;
            float soundRadius = AcousticSystem.CalculateFootstepRadius(CurrentStance, surface, weightMult);

            string clip = AcousticSystem.GetSurfaceStepSfx(surface);
            float vol = CurrentStance == MoveStance.Crouch ? 0.28f : CurrentStance == MoveStance.Sprint ? 0.68f : 0.45f;
            if (surface == SurfaceType.BrokenGlass) vol = 0.88f;
            else if (surface == SurfaceType.Water) vol = 0.42f;

            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayAtPosition(clip, transform.position, vol, 20f, 0.1f);
            if (AcousticSystem.Instance != null)
                AcousticSystem.Instance.EmitSound(transform.position, soundRadius, $"Крок ({surface})", true);
        }

        private void ToggleFlashlight()
        {
            if (!IsFlashlightOn && FlashlightBattery <= 0.5f)
            {
                GameEvents.RaiseToast("Батарея ліхтаря розряджена! Використайте Батарейку з інвентарю.", MoodleSeverity.Yellow);
                return;
            }
            IsFlashlightOn = !IsFlashlightOn;
            if (_flashlight != null) _flashlight.enabled = IsFlashlightOn;
            if (AudioManager.Instance != null) AudioManager.Instance.PlayUi("ui_click", 0.5f);
        }

        private void TickFlashlight(float dt)
        {
            if (!IsFlashlightOn) return;
            FlashlightBattery = Mathf.Max(0f, FlashlightBattery - dt * 0.45f);
            if (_flashlight != null)
            {
                _flashlight.intensity = FlashlightBattery < 12f
                    ? (Random.value < 0.15f ? 0.3f : 0.85f)
                    : 1.25f;
            }
            if (FlashlightBattery <= 0f)
            {
                IsFlashlightOn = false;
                if (_flashlight != null) _flashlight.enabled = false;
                GameEvents.RaiseToast("Ліхтар згас — заряд вичерпано!", MoodleSeverity.Red);
            }
        }

        private void PerformQuickBandage()
        {
            var zone = Health.FindMostUrgentBleedingZone();
            if (!zone.HasValue)
            {
                GameEvents.RaiseToast("Відкритих кровотеч немає. Детальний огляд: [H].", MoodleSeverity.Green);
                return;
            }

            if (Inventory.ConsumeItem("sterile_bandage", 1))
            {
                Health.BandageZone(zone.Value, BandageQuality.SterileBandage);
            }
            else if (Inventory.ConsumeItem("dirty_rag", 1))
            {
                Health.BandageZone(zone.Value, BandageQuality.DirtyRag);
            }
            else
            {
                GameEvents.RaiseToast("Немає бинтів чи ганчірок! Порвіть Старий одяг у Крафті [Tab].", MoodleSeverity.Red);
            }
        }

        private Component FindBestInteractableTarget(out float dist)
        {
            dist = 999f;
            Vector2 origin = transform.position;
            Collider2D[] cols = Physics2D.OverlapCircleAll(origin, 1.65f);
            Component best = null;
            float bestScore = 999f;

            for (int i = 0; i < cols.Length; i++)
            {
                var c = cols[i];
                if (c.gameObject == gameObject) continue;

                Component candidate = c.GetComponent<DoorAndWindowInteractable>();
                if (candidate == null) candidate = c.GetComponent<LightSwitchInteractable>();
                if (candidate == null) candidate = c.GetComponent<GroundLootDrop>();
                if (candidate == null) candidate = c.GetComponent<WorldContainer>();
                if (candidate == null) candidate = c.GetComponent<WorldStation>();
                if (candidate == null) candidate = c.GetComponent<BedRestInteractable>();
                if (candidate == null)
                {
                    var forage = c.GetComponent<ForageableNode>();
                    if (forage != null && (forage.CanHarvest || forage.Kind == ForageResourceKind.BerryBush))
                        candidate = forage;
                }
                if (candidate == null)
                {
                    var tree = c.GetComponent<ChoppableTree>();
                    if (tree != null && !tree.IsChopped)
                        candidate = tree;
                }
                if (candidate == null) continue;

                if (!CanReachInteractable(origin, candidate))
                    continue;

                Vector2 toObj = (Vector2)c.transform.position - origin;
                float d = toObj.magnitude;
                float angleBias = Vector2.Angle(AimDirection, toObj) / 180f * 0.65f;
                float priorityPenalty = candidate is ChoppableTree
                    ? (CraftingSystem.HasAnyWorkingTool(Inventory, "axe|stone_axe", out _) ? 0.35f : 0.95f)
                    : candidate is LightSwitchInteractable
                        ? 0.28f
                        : (candidate is ForageableNode fn && !fn.CanHarvest ? 0.85f : 0f);
                float score = d + angleBias + priorityPenalty;
                if (score < bestScore)
                {
                    bestScore = score;
                    dist = d;
                    best = candidate;
                }
            }
            return best;
        }

        private void ScanNearbyInteractables()
        {
            var target = FindBestInteractableTarget(out _);

            if (IsCarryingHeavyObject)
            {
                string carryLabel = IsCarryingGenerator ? "генератор" : "скриню";
                if (target is DoorAndWindowInteractable door && !door.IsWindow && door.BarricadeTier == 0 && !door.IsLocked)
                {
                    HighlightedInteractableTransform = door.transform;
                    ActiveInteractionPromptUk = door.IsOpen
                        ? $"[E] Зачинити двері | [ПКМ / B] Поставити {carryLabel}"
                        : $"[E] Відчинити двері ліктем | [ПКМ / B] Поставити {carryLabel}";
                    return;
                }

                HighlightedInteractableTransform = null;
                ActiveInteractionPromptUk = $"[ПКМ / B / E] Поставити {carryLabel} на землю";
                return;
            }

            if (target == null || (target is ChoppableTree && !CraftingSystem.HasAnyWorkingTool(Inventory, "axe|stone_axe", out _) && IsNearWaterShore(out _)))
            {
                if (IsNearWaterShore(out _))
                {
                    HighlightedInteractableTransform = null;
                    bool hasRod = CraftingSystem.HasAnyWorkingTool(Inventory, "fishing_rod", out _);
                    ActiveInteractionPromptUk = hasRod
                        ? "[E] Рибалити вудкою | [ПКМ / B] Набрати технічної води з водойми"
                        : "[E] Набрати технічної води з водойми (скрафтіть Вудку для риболовлі)";
                    return;
                }
            }

            if (target == null)
            {
                ActiveInteractionPromptUk = string.Empty;
                HighlightedInteractableTransform = null;
                return;
            }
            HighlightedInteractableTransform = target.transform;

            if (target is DoorAndWindowInteractable portal)
            {
                ActiveInteractionPromptUk = portal.GetPromptUk();
            }
            else if (target is LightSwitchInteractable lightSwitch)
            {
                ActiveInteractionPromptUk = lightSwitch.GetPromptUk();
            }
            else if (target is WorldContainer cont)
            {
                int count = cont.Items.Count;
                string crateHint = cont.InferIsPortableCrate() ? " | [B / ПКМ] Підняти скриню" : string.Empty;
                ActiveInteractionPromptUk = $"[E] Обшукати / Покласти: {cont.ContainerTitleUk} ({(count > 0 ? count + " предм." : "порожньо")}){crateHint}";
            }
            else if (target is WorldStation st)
            {
                bool waterOk = GameManager.Instance == null || GameManager.Instance.IsWaterUtilityOnline;
                ActiveInteractionPromptUk = st.GetPromptUk(waterOk);
            }
            else if (target is GroundLootDrop drop)
            {
                ActiveInteractionPromptUk = drop.GetPromptUk();
            }
            else if (target is BedRestInteractable bed)
            {
                ActiveInteractionPromptUk = bed.GetPromptUk();
            }
            else if (target is ForageableNode forage)
            {
                ActiveInteractionPromptUk = forage.GetPromptUk();
            }
            else if (target is ChoppableTree tree)
            {
                ActiveInteractionPromptUk = tree.GetPromptUk(Inventory);
            }
        }

        private void ExecuteWorldInteract(bool secondaryAction)
        {
            var target = FindBestInteractableTarget(out _);

            if (IsCarryingHeavyObject)
            {
                if (!secondaryAction && target is DoorAndWindowInteractable door && !door.IsWindow && door.BarricadeTier == 0 && !door.IsLocked)
                {
                    door.Interact(Inventory, transform);
                    return;
                }
                TryDropCarriedObject();
                return;
            }

            if (secondaryAction)
            {
                // Prioritize nearby PortableGenerator, Door/Window barricading, or Portable Crate!
                var nearGen = FindNearestGeneratorStation(1.95f);
                var nearPortal = target as DoorAndWindowInteractable ?? FindNearestPortal(1.75f);
                var nearCrate = (target is WorldContainer tc && tc.InferIsPortableCrate())
                    ? tc
                    : FindNearestPortableCrate(1.85f);

                if (nearGen != null && (nearPortal == null ||
                    Vector2.Distance(transform.position, nearGen.transform.position) <= Vector2.Distance(transform.position, nearPortal.transform.position) + 0.25f))
                {
                    TryPickupGenerator(nearGen);
                }
                else if (nearCrate != null && (nearPortal == null ||
                    Vector2.Distance(transform.position, nearCrate.transform.position) <= Vector2.Distance(transform.position, nearPortal.transform.position)))
                {
                    TryPickupCrate(nearCrate);
                }
                else if (nearPortal != null)
                {
                    if (nearPortal.TryAddBarricadePlank(Inventory))
                        Telemetry?.RecordBarricadeBuilt();
                }
                else if (IsNearWaterShore(out var waterPosSec))
                {
                    TryScoopWaterFromShore(waterPosSec);
                }
                else
                {
                    GameEvents.RaiseToast("Натисніть [ПКМ / B] біля генератора або скрині для перенесення, або [B] біля вікон/дверей для барикади!", MoodleSeverity.Yellow);
                }
                return;
            }

            bool fallbackToWater = target == null ||
                                   (target is ChoppableTree && !CraftingSystem.HasAnyWorkingTool(Inventory, "axe|stone_axe", out _) && IsNearWaterShore(out _));
            if (fallbackToWater)
            {
                if (IsNearWaterShore(out var waterPos))
                {
                    if (CraftingSystem.HasAnyWorkingTool(Inventory, "fishing_rod", out _))
                        TryFishAtWaterShore(waterPos);
                    else
                        TryScoopWaterFromShore(waterPos);
                }
                return;
            }

            if (target is DoorAndWindowInteractable doorWin)
            {
                doorWin.Interact(Inventory, transform);
            }
            else if (target is LightSwitchInteractable lightSwitch)
            {
                lightSwitch.Interact();
            }
            else if (target is WorldContainer cont)
            {
                cont.HasBeenSearched = true;
                OpenWorldContainer = OpenWorldContainer == cont ? null : cont;
                if (AudioManager.Instance != null) AudioManager.Instance.PlayUi("ui_click", 0.5f);
            }
            else if (target is WorldStation st)
            {
                bool waterOk = GameManager.Instance == null || GameManager.Instance.IsWaterUtilityOnline;
                st.Interact(Inventory, Health, waterOk);
            }
            else if (target is GroundLootDrop drop)
            {
                drop.Pickup(Inventory);
            }
            else if (target is BedRestInteractable bed)
            {
                bed.TrySleep(this);
            }
            else if (target is ForageableNode forage)
            {
                if (!forage.CanHarvest)
                    GameEvents.RaiseToast(forage.GetPromptUk(), MoodleSeverity.Yellow);
                else
                    forage.TryHarvest(Inventory);
            }
            else if (target is ChoppableTree tree)
            {
                tree.TryChopStep(this);
            }
        }

        public void DropInventorySlotToGround(int slotIndex, int amount = 1)
        {
            if (Inventory == null || slotIndex < 0 || slotIndex >= Inventory.Slots.Count) return;
            var item = Inventory.Slots[slotIndex];
            if (item == null) return;

            int dropQty = Mathf.Min(amount, item.Quantity);
            var droppedCopy = item.Clone();
            droppedCopy.Quantity = dropQty;
            GroundLootDrop.Spawn((Vector2)transform.position + AimDirection * 0.45f, droppedCopy);
            Inventory.RemoveSlotAt(slotIndex, dropQty);
        }

        /// <summary>
        /// Transfers an item (1 unit or full stack) from the player's backpack into the currently open container
        /// (crate, fridge, shelf, car trunk, corpse, etc.).
        /// </summary>
        public bool TransferInventorySlotToOpenContainer(int slotIndex, int amount = 1)
        {
            if (Inventory == null || OpenWorldContainer == null) return false;
            if (slotIndex < 0 || slotIndex >= Inventory.Slots.Count) return false;
            var item = Inventory.Slots[slotIndex];
            if (item?.Definition == null || item.Quantity <= 0) return false;

            int moveQty = Mathf.Clamp(amount, 1, item.Quantity);
            var transferCopy = item.Clone();
            transferCopy.Quantity = moveQty;

            bool fullSuccess = OpenWorldContainer.TryDepositItem(transferCopy);
            int moved = moveQty - transferCopy.Quantity;
            if (moved > 0)
            {
                Inventory.RemoveSlotAt(slotIndex, moved);
                AudioManager.Instance?.PlayUi();
                UpdateEquippedSprite();
            }

            if (!fullSuccess)
            {
                GameEvents.RaiseToast($"Контейнер «{OpenWorldContainer.ContainerTitleUk}» заповнений (макс. {WorldContainer.MaxContainerSlots} слотів)!", MoodleSeverity.Yellow);
            }
            return moved > 0;
        }

        /// <summary>
        /// Uses an item from the player's inventory slot (food, water, meds, battery, deployables, lore notes).
        /// </summary>
        public bool UseInventorySlot(int slotIndex, out LoreNoteEntry openedNote)
        {
            openedNote = null;
            if (Inventory == null || slotIndex < 0 || slotIndex >= Inventory.Slots.Count) return false;
            var item = Inventory.Slots[slotIndex];
            if (item?.Definition == null) return false;
            var def = item.Definition;

            switch (def.Category)
            {
                case ItemCategory.MeleeWeapon:
                case ItemCategory.RangedWeapon:
                    if (slotIndex < InventorySystem.HotbarSize)
                        Inventory.SelectHotbarSlot(slotIndex);
                    else
                    {
                        Inventory.SwapSlots(slotIndex, Inventory.ActiveHotbarIndex);
                    }
                    UpdateEquippedSprite();
                    return true;

                case ItemCategory.Food:
                    Health.ConsumeNutrition(def.HungerRestore, def.ThirstRestore, def.EnergyRestore, def.HealthDelta, def.CausesSicknessRisk);
                    if (AudioManager.Instance != null) AudioManager.Instance.Play2D("eat_food", 0.65f);
                    Inventory.RemoveSlotAt(slotIndex, 1);
                    return true;

                case ItemCategory.Water:
                    Health.ConsumeNutrition(0f, def.ThirstRestore, def.EnergyRestore, def.HealthDelta, def.CausesSicknessRisk);
                    if (AudioManager.Instance != null) AudioManager.Instance.Play2D("drink_water", 0.65f);
                    Inventory.RemoveSlotAt(slotIndex, 1);
                    return true;

                case ItemCategory.Medical:
                    return UseMedicalItemQuick(slotIndex, item);

                case ItemCategory.Backpack:
                    if (Inventory.EquipBackpack())
                    {
                        Inventory.RemoveSlotAt(slotIndex, 1);
                        return true;
                    }
                    return false;

                case ItemCategory.LoreNote:
                    if (item.ItemId == "recipe_note")
                    {
                        string bpId = item.CustomNoteId;
                        if (string.IsNullOrEmpty(bpId))
                        {
                            GameEvents.RaiseToast("Ця записка-схема пошкоджена або порожня.", MoodleSeverity.Yellow);
                            return false;
                        }
                        string bpTitle = CraftingSystem.GetBlueprintDisplayNameUk(bpId);
                        if (Inventory.UnlockBlueprint(bpId))
                        {
                            Inventory.RemoveSlotAt(slotIndex, 1);
                            if (AudioManager.Instance != null) AudioManager.Instance.PlayUi("bandage_wrap", 0.45f);
                            GameEvents.RaiseToast($"Вивчено {bpTitle}! Нові рецепти відкрито у [C] Крафт.", MoodleSeverity.Green);
                            return true;
                        }
                        GameEvents.RaiseToast($"Ви вже знаєте: {bpTitle}.", MoodleSeverity.Yellow);
                        return false;
                    }
                    openedNote = ItemDatabase.GetLoreNote(item.CustomNoteId);
                    GameEvents.RaiseLoreNoteRead(openedNote.id);
                    if (AudioManager.Instance != null) AudioManager.Instance.PlayUi("bandage_wrap", 0.35f);
                    return true;

                case ItemCategory.Tool:
                    return UseToolDeployable(slotIndex, item);
            }
            return false;
        }

        private bool UseMedicalItemQuick(int slotIndex, ItemInstance item)
        {
            var def = item.Definition;
            if (def.Id == "medkit")
            {
                var urgent = Health.FindMostUrgentBleedingZone() ?? BodyZone.Torso;
                Health.DisinfectZone(urgent);
                Health.BandageZone(urgent, BandageQuality.SterileBandage);
                Health.TakePainkillers(def.PainReduction);
                Health.ConsumeNutrition(0f, 0f, 0f, def.HealthDelta, false);
                Inventory.RemoveSlotAt(slotIndex, 1);
                GameEvents.RaiseToast("Застосовано індивідуальну аптечку ІФАК.", MoodleSeverity.Green);
                return true;
            }
            if (def.Id == "herbal_poultice")
            {
                var targetZone = Health.FindMostUrgentUndisinfectedZone() ?? Health.FindMostUrgentBleedingZone();
                bool disinfected = targetZone.HasValue && Health.DisinfectZone(targetZone.Value);
                Health.TakePainkillers(def.PainReduction);
                Health.TakeAntibiotics(def.AntibioticPotency);
                Inventory.RemoveSlotAt(slotIndex, 1);
                GameEvents.RaiseToast(
                    disinfected
                        ? $"Прикладено трав'яну припарку ({targetZone.Value.ToUkrainian()}): дезінфекція та зняття болю."
                        : "Прийнято трав'яну припарку (знеболення та підтримка проти інфекції).",
                    MoodleSeverity.Green);
                return true;
            }
            if (def.PainReduction > 0f)
            {
                Health.TakePainkillers(def.PainReduction);
                Inventory.RemoveSlotAt(slotIndex, 1);
                return true;
            }
            if (def.AntibioticPotency > 0f)
            {
                Health.TakeAntibiotics(def.AntibioticPotency);
                Inventory.RemoveSlotAt(slotIndex, 1);
                return true;
            }
            if (def.IsBandage)
            {
                var z = Health.FindMostUrgentBleedingZone();
                if (z.HasValue && Health.BandageZone(z.Value, def.BandageType))
                {
                    Inventory.RemoveSlotAt(slotIndex, 1);
                    return true;
                }
                GameEvents.RaiseToast("Оберіть зону тіла у вікні Медицини [H] для перев'язки.", MoodleSeverity.Yellow);
                return false;
            }
            GameEvents.RaiseToast("Відкрийте вікно Анатомічної медицини [H], щоб застосувати до конкретної зони!", MoodleSeverity.Yellow);
            return false;
        }

        private bool UseToolDeployable(int slotIndex, ItemInstance item)
        {
            if (item.ItemId == "battery")
            {
                FlashlightBattery = Mathf.Min(100f, FlashlightBattery + 65f);
                Inventory.RemoveSlotAt(slotIndex, 1);
                GameEvents.RaiseToast($"Заряд ліхтаря відновлено ({FlashlightBattery:F0}%).", MoodleSeverity.Green);
                return true;
            }

            if (item.ItemId == "campfire_kit" && _city != null && WorldGrid != null)
            {
                Vector2 placePos = (Vector2)transform.position + AimDirection * 1.1f;
                Vector2Int c = WorldGrid.WorldToCell(placePos);
                var cell = WorldGrid.GetCell(c.x, c.y);
                if (cell != null && cell.CanPlaceDeployable)
                {
                    _city.SpawnStation(StationKind.Campfire, "Польове вогнище", "World/prop_campfire_on", c.x, c.y, true, cell.BuildingId);
                    Inventory.RemoveSlotAt(slotIndex, 1);
                    GameEvents.RaiseToast("Розкладено польове вогнище!", MoodleSeverity.Green);
                    return true;
                }
                GameEvents.RaiseToast("Оберіть вільний сухий тайл попереду для вогнища.", MoodleSeverity.Yellow);
                return false;
            }

            if (item.ItemId == "spike_trap_kit" && WorldGrid != null)
            {
                Vector2 placePos = (Vector2)transform.position + AimDirection * 1.0f;
                Vector2Int c = WorldGrid.WorldToCell(placePos);
                var cell = WorldGrid.GetCell(c.x, c.y);
                if (cell != null && cell.CanPlaceDeployable)
                {
                    var go = new GameObject($"SpikeTrap_{c.x}_{c.y}");
                    go.transform.position = new Vector3(c.x + 0.5f, c.y + 0.5f, 0f);
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = SpriteRegistry.GetSprite("World/prop_spike_trap");
                    sr.sortingLayerName = GameConstants.SortDecals;
                    sr.sortingOrder = 6;
                    var trap = go.AddComponent<SpikeTrapWorldObject>();
                    trap.BindCell(cell);
                    Inventory.RemoveSlotAt(slotIndex, 1);
                    if (AudioManager.Instance != null) AudioManager.Instance.Play2D("barricade_hammer", 0.6f);
                    GameEvents.RaiseToast("Встановлено оборонну пастку з кілками!", MoodleSeverity.Green);
                    return true;
                }
                GameEvents.RaiseToast("Оберіть вільний прохід попереду для пастки.", MoodleSeverity.Yellow);
                return false;
            }
            if (item.ItemId == "fishing_rod")
            {
                if (IsNearWaterShore(out var waterPos))
                {
                    TryFishAtWaterShore(waterPos);
                    return true;
                }
                GameEvents.RaiseToast("Підійдіть до берега річки, озера або дерев'яного пірса, щоб закинути вудку!", MoodleSeverity.Yellow);
                return false;
            }
            return false;
        }

        public bool IsNearWaterShore(out Vector2 nearestWaterWorldPos)
        {
            nearestWaterWorldPos = Vector2.zero;
            if (WorldGrid == null) return false;

            Vector2 origin = transform.position;
            Vector2Int pc = WorldGrid.WorldToCell(origin);
            float bestDist = 1.75f;
            bool found = false;

            for (int dx = -2; dx <= 2; dx++)
            {
                for (int dy = -2; dy <= 2; dy++)
                {
                    var cell = WorldGrid.GetCell(pc.x + dx, pc.y + dy);
                    if (cell == null || !cell.IsWater) continue;
                    Vector2 wc = WorldGrid.CellToWorldCenter(pc.x + dx, pc.y + dy);
                    float d = Vector2.Distance(origin, wc);
                    if (d <= bestDist && WorldGrid.HasLineOfSight(origin, wc))
                    {
                        bestDist = d;
                        nearestWaterWorldPos = wc;
                        found = true;
                    }
                }
            }
            return found;
        }

        private void TryScoopWaterFromShore(Vector2 waterPos)
        {
            if (Inventory == null) return;
            var flask = ItemInstance.Create("dirty_water", 1);
            if (!Inventory.TryAddItem(flask))
            {
                GameEvents.RaiseToast("В інвентарі немає місця для фляги з водою!", MoodleSeverity.Yellow);
                return;
            }
            AudioManager.Instance?.PlayAtPosition("drink_water", waterPos, 0.65f, 12f);
            AcousticSystem.Instance?.EmitSound(waterPos, 3.2f, "Набір води з водойми", true);
            GameEvents.RaiseToast("Набрано флягу води з водойми. Прокип'ятіть на багатті перед питтям!", MoodleSeverity.Yellow);
        }

        private void TryFishAtWaterShore(Vector2 waterPos)
        {
            if (_fishingCooldown > 0f)
            {
                GameEvents.RaiseToast("Поплавок ще у воді — зачекайте мить перед наступним закиданням...", MoodleSeverity.Yellow);
                return;
            }
            if (!CraftingSystem.HasAnyWorkingTool(Inventory, "fishing_rod", out _))
            {
                GameEvents.RaiseToast("Потрібна ціла Саморобна вудка!", MoodleSeverity.Yellow);
                return;
            }
            if (!Health.ConsumeStamina(8f))
            {
                GameEvents.RaiseToast("Ви надто виснажені для риболовлі!", MoodleSeverity.Yellow);
                return;
            }

            _fishingCooldown = 1.8f;
            CraftingSystem.DamageWorkingTool(Inventory, "fishing_rod", 7.0f);
            AudioManager.Instance?.PlayAtPosition("drink_water", waterPos, 0.72f, 14f, 0.08f);
            AcousticSystem.Instance?.EmitSound(waterPos, 4.6f, "Сплеск риболовлі", true);

            if (Random.value < 0.78f)
            {
                var fish = ItemInstance.Create("raw_fish", 1);
                if (!Inventory.TryAddItem(fish))
                    GroundLootDrop.Spawn((Vector2)transform.position + AimDirection * 0.35f, fish);
                GameEvents.RaiseToast("Клювання! Ви витягли Свіжу річкову рибу — запечіть її на вогнищі.", MoodleSeverity.Green);
            }
            else
            {
                GameEvents.RaiseToast("Риба зірвалася з гачка! Спробуйте закинути ще раз.", MoodleSeverity.Yellow);
            }
        }

        private bool CanReachInteractable(Vector2 origin, Component target)
        {
            if (target == null) return false;
            Vector2 targetPos = target.transform.position;
            float dist = Vector2.Distance(origin, targetPos);

            // 1. Doors & Windows themselves: reachable unless another wall lies strictly between player and the portal
            if (target is DoorAndWindowInteractable portal)
            {
                if (dist > 1.55f) return false;
                if (WorldGrid != null)
                {
                    Vector2Int startC = WorldGrid.WorldToCell(origin);
                    Vector2Int endC = portal.CellCoords;
                    int steps = Mathf.Max(4, Mathf.CeilToInt(dist * 5f));
                    for (int s = 1; s < steps; s++)
                    {
                        Vector2 sample = Vector2.Lerp(origin, targetPos, s / (float)steps);
                        Vector2Int sc = WorldGrid.WorldToCell(sample);
                        if (sc == startC || sc == endC) continue;
                        var cell = WorldGrid.GetCell(sc.x, sc.y);
                        if (cell != null && cell.IsWall) return false;
                    }
                }
                return true;
            }

            // 1b. Wall-mounted light switches: reachable from inside the room even when mounted flush against a wall collider
            if (target is LightSwitchInteractable lightSwitch)
            {
                if (dist > 1.75f) return false;
                Vector2 probeEnd = Vector2.Lerp(origin, targetPos, 0.80f);
                RaycastHit2D swWallHit = Physics2D.Linecast(origin, probeEnd, 1 << GameConstants.LayerObstacles);
                if (swWallHit.collider != null && swWallHit.collider.gameObject != target.gameObject)
                    return false;
                if (WorldGrid != null)
                {
                    Vector2Int sc = WorldGrid.WorldToCell(origin);
                    var pCell = WorldGrid.GetCell(sc.x, sc.y);
                    bool inSameBuilding = pCell != null && pCell.BuildingId == lightSwitch.BuildingId;
                    bool inOpenDoor = pCell?.Portal != null && !pCell.Portal.IsWindow && pCell.Portal.CanPlayerPassThrough;
                    if (!inSameBuilding && !inOpenDoor)
                        return false;
                }
                return true;
            }

            // 2. Containers, Stations, Beds & Ground Loot: block any solid wall or closed door collider between player and object!
            RaycastHit2D wallHit = Physics2D.Linecast(origin, targetPos, 1 << GameConstants.LayerObstacles);
            if (wallHit.collider != null && wallHit.collider.gameObject != target.gameObject)
                return false;

            if (WorldGrid != null)
            {
                Vector2Int startCell = WorldGrid.WorldToCell(origin);
                Vector2Int endCell = WorldGrid.WorldToCell(targetPos);
                int steps = Mathf.Max(6, Mathf.CeilToInt(dist * 6f));
                bool crossedOpenDoor = false;

                for (int s = 1; s < steps; s++)
                {
                    Vector2 sample = Vector2.Lerp(origin, targetPos, s / (float)steps);
                    Vector2Int sc = WorldGrid.WorldToCell(sample);
                    if (sc == endCell) continue;

                    var cell = WorldGrid.GetCell(sc.x, sc.y);
                    if (cell == null || cell.IsWall) return false;
                    if (cell.Portal != null)
                    {
                        // Never allow looting/using items across windows or closed/barricaded doors!
                        if (cell.Portal.IsWindow || !cell.Portal.CanPlayerPassThrough)
                            return false;
                        crossedOpenDoor = true;
                    }
                }

                // Prevent reaching diagonally across a building perimeter unless standing in/across an open doorway
                int startBld = WorldGrid.GetCell(startCell.x, startCell.y)?.BuildingId ?? -1;
                int endBld = WorldGrid.GetCell(endCell.x, endCell.y)?.BuildingId ?? -1;
                var startPortal = WorldGrid.GetCell(startCell.x, startCell.y)?.Portal;
                if (startPortal != null && !startPortal.IsWindow && startPortal.CanPlayerPassThrough)
                    crossedOpenDoor = true;

                if (startBld != endBld && !crossedOpenDoor)
                    return false;
            }

            return true;
        }

        private WorldStation FindNearestGeneratorStation(float maxRadius)
        {
            if (_city == null) return null;
            WorldStation best = null;
            float bestDist = maxRadius;
            Vector2 origin = transform.position;
            for (int i = 0; i < _city.Stations.Count; i++)
            {
                var st = _city.Stations[i];
                if (st == null || st.Kind != StationKind.PortableGenerator) continue;
                float d = Vector2.Distance(origin, st.transform.position);
                if (d <= bestDist && CanReachInteractable(origin, st))
                {
                    bestDist = d;
                    best = st;
                }
            }
            return best;
        }

        private DoorAndWindowInteractable FindNearestPortal(float maxRadius)
        {
            Collider2D[] cols = Physics2D.OverlapCircleAll(transform.position, maxRadius);
            DoorAndWindowInteractable best = null;
            float bestDist = maxRadius;
            Vector2 origin = transform.position;
            for (int i = 0; i < cols.Length; i++)
            {
                var p = cols[i].GetComponent<DoorAndWindowInteractable>();
                if (p == null) continue;
                float d = Vector2.Distance(origin, p.transform.position);
                if (d <= bestDist && CanReachInteractable(origin, p))
                {
                    bestDist = d;
                    best = p;
                }
            }
            return best;
        }

        private void TryPickupGenerator(WorldStation station)
        {
            if (station == null || _city == null) return;
            if (station.IsActive)
            {
                GameEvents.RaiseToast("Спочатку вимкніть працюючий генератор [E], перш ніж брати його в руки!", MoodleSeverity.Red);
                return;
            }

            if (_city.PickupGeneratorStation(station, out var titleUk, out var fuelHours))
            {
                IsCarryingGenerator = true;
                CarriedGeneratorTitleUk = titleUk;
                CarriedGeneratorFuelHours = fuelHours;
                OpenWorldContainer = null;
                UpdateEquippedSprite();

                AudioManager.Instance?.PlayAtPosition("barricade_hammer", transform.position, 0.55f, 16f);
                AcousticSystem.Instance?.EmitSound(transform.position, 5.5f, "Підняття генератора", true);
                GameEvents.RaiseToast("Ви взяли генератор в обидві руки! Рух повільніший, зброя недоступна. [ПКМ / B] — поставити.", MoodleSeverity.Yellow);
            }
        }

        public bool TryDropCarriedGenerator()
        {
            if (!IsCarryingGenerator || _city == null) return false;

            var placed = _city.PlaceCarriedGenerator(
                transform.position,
                AimDirection,
                CarriedGeneratorTitleUk,
                CarriedGeneratorFuelHours,
                out var linkedBuildingName);

            if (placed == null)
            {
                GameEvents.RaiseToast("Немає вільного місця поруч, щоб поставити генератор!", MoodleSeverity.Yellow);
                return false;
            }

            IsCarryingGenerator = false;
            CarriedGeneratorFuelHours = 0f;
            UpdateEquippedSprite();

            AudioManager.Instance?.PlayAtPosition("barricade_hammer", placed.transform.position, 0.70f, 18f);
            AcousticSystem.Instance?.EmitSound(placed.transform.position, 7.0f, "Встановлення генератора", true);

            if (!string.IsNullOrEmpty(linkedBuildingName))
            {
                GameEvents.RaiseToast($"Генератор встановлено й підключено до мережі: «{linkedBuildingName}»!", MoodleSeverity.Green);
            }
            else
            {
                GameEvents.RaiseToast("Генератор скинуто на землю. Поставте ближче до будівлі (до 5 клітинок), щоб заживити її.", MoodleSeverity.Yellow);
            }
            return true;
        }

        private WorldContainer FindNearestPortableCrate(float maxRadius)
        {
            if (_city == null) return null;
            WorldContainer best = null;
            float bestDist = maxRadius;
            Vector2 origin = transform.position;
            for (int i = 0; i < _city.Containers.Count; i++)
            {
                var c = _city.Containers[i];
                if (c == null || !c.InferIsPortableCrate()) continue;
                float d = Vector2.Distance(origin, c.transform.position);
                if (d <= bestDist && CanReachInteractable(origin, c))
                {
                    bestDist = d;
                    best = c;
                }
            }
            return best;
        }

        private float ComputeCrateCarrySpeedMultiplier()
        {
            float contentWeight = 0f;
            for (int i = 0; i < CarriedCrateItems.Count; i++)
                if (CarriedCrateItems[i] != null) contentWeight += CarriedCrateItems[i].TotalWeightKg;
            return Mathf.Clamp(0.76f - contentWeight * 0.008f, 0.56f, 0.76f);
        }

        public bool TryPickupCrate(WorldContainer crate)
        {
            if (crate == null || _city == null || IsCarryingHeavyObject) return false;
            if (!crate.InferIsPortableCrate())
            {
                GameEvents.RaiseToast("Цей контейнер занадто важкий або закріплений — можна переносити лише скрині та ящики.", MoodleSeverity.Yellow);
                return false;
            }

            if (_city.PickupCrateContainer(crate, out var titleUk, out var contents))
            {
                IsCarryingCrate = true;
                CarriedCrateTitleUk = titleUk;
                CarriedCrateItems.Clear();
                CarriedCrateItems.AddRange(contents);
                OpenWorldContainer = null;
                UpdateEquippedSprite();

                AudioManager.Instance?.PlayAtPosition("barricade_hammer", transform.position, 0.45f, 14f, 0.10f);
                AcousticSystem.Instance?.EmitSound(transform.position, 4.2f, "Підняття скрині", true);
                GameEvents.RaiseToast($"Ви підняли «{titleUk}» ({CarriedCrateItems.Count} предм. усередині). [ПКМ / B] — поставити.", MoodleSeverity.Yellow);
                return true;
            }
            return false;
        }

        public bool TryDropCarriedCrate()
        {
            if (!IsCarryingCrate || _city == null) return false;

            var placed = _city.PlaceCarriedCrate(transform.position, AimDirection, CarriedCrateTitleUk, CarriedCrateItems);
            if (placed == null)
            {
                GameEvents.RaiseToast("Немає вільного місця поруч, щоб поставити скриню!", MoodleSeverity.Yellow);
                return false;
            }

            IsCarryingCrate = false;
            CarriedCrateItems.Clear();
            UpdateEquippedSprite();

            AudioManager.Instance?.PlayAtPosition("barricade_hammer", placed.transform.position, 0.52f, 15f, 0.08f);
            AcousticSystem.Instance?.EmitSound(placed.transform.position, 4.8f, "Встановлення скрині", true);
            GameEvents.RaiseToast($"Скриню «{placed.ContainerTitleUk}» поставлено на землю.", MoodleSeverity.Green);
            return true;
        }

        public bool TryDropCarriedObject()
        {
            if (IsCarryingGenerator) return TryDropCarriedGenerator();
            if (IsCarryingCrate) return TryDropCarriedCrate();
            return false;
        }

        private void NotifyHandsBusyWithCarry()
        {
            if (_handsFullToastCooldown > 0f) return;
            _handsFullToastCooldown = 1.4f;
            string itemLabel = IsCarryingGenerator ? "генератором" : "скринею";
            GameEvents.RaiseToast($"Руки зайняті {itemLabel}! Натисніть [ПКМ] або [B], щоб поставити й звільнити руки.", MoodleSeverity.Red);
        }

        public void TriggerUnarmedAttackVisual(float duration = 0.28f)
        {
            _unarmedAttackVisualTimer = Mathf.Max(_unarmedAttackVisualTimer, duration);
            UpdateEquippedSprite();
        }

        public void UpdateEquippedSprite()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) return;

            if (_carriedGeneratorSr != null)
                _carriedGeneratorSr.enabled = IsCarryingGenerator;
            if (_carriedCrateSr != null)
                _carriedCrateSr.enabled = IsCarryingCrate;

            if (IsCarryingHeavyObject)
            {
                _sr.sprite = SpriteRegistry.GetSprite("Entities/player_unarmed");
                return;
            }

            var eq = Inventory?.GetActiveEquippedItem();
            string spriteKey = _unarmedAttackVisualTimer > 0f
                ? "Entities/player_unarmed_attack"
                : "Entities/player_unarmed";
            if (eq?.Definition != null)
            {
                if (eq.Definition.Category == ItemCategory.MeleeWeapon)
                {
                    spriteKey = eq.ItemId == "axe" ? "Entities/player_axe"
                        : eq.ItemId == "stone_axe" ? "Entities/player_stone_axe"
                        : eq.ItemId == "hammer" ? "Entities/player_hammer"
                        : eq.ItemId == "stone_hammer" ? "Entities/player_stone_hammer"
                        : eq.ItemId == "crowbar" ? "Entities/player_crowbar"
                        : eq.ItemId == "wooden_spear" ? "Entities/player_spear"
                        : "Entities/player_melee";
                }
                else if (eq.Definition.Category == ItemCategory.RangedWeapon)
                {
                    spriteKey = eq.ItemId == "pistol" ? "Entities/player_pistol"
                        : eq.ItemId == "shotgun" ? "Entities/player_shotgun"
                        : "Entities/player_rifle";
                }
                else if (eq.Definition.Category == ItemCategory.Tool && eq.ItemId == "fishing_rod")
                {
                    spriteKey = "Entities/player_fishing_rod";
                }
            }
            _sr.sprite = SpriteRegistry.GetSprite(spriteKey);
        }

        public void RestoreSavedState(
            Vector2 position,
            Vector2 aimDir,
            MoveStance stance,
            bool flashlightOn,
            float flashlightBattery,
            bool carryingGenerator,
            string carriedGenTitleUk,
            float carriedGenFuelHours,
            bool carryingCrate = false,
            string carriedCrateTitleUk = null,
            IList<ItemInstance> carriedCrateItems = null)
        {
            transform.position = new Vector3(position.x, position.y, 0f);
            if (_rb != null)
            {
                _rb.position = position;
                _rb.linearVelocity = Vector2.zero;
            }
            SetAimDirection(aimDir.sqrMagnitude > 0.001f ? aimDir : Vector2.right);
            CurrentStance = stance;
            FlashlightBattery = Mathf.Clamp(flashlightBattery, 0f, 100f);
            IsFlashlightOn = flashlightOn && FlashlightBattery > 0.1f;
            if (_flashlight != null) _flashlight.enabled = IsFlashlightOn;
            IsCarryingGenerator = carryingGenerator;
            CarriedGeneratorTitleUk = carriedGenTitleUk ?? string.Empty;
            CarriedGeneratorFuelHours = Mathf.Max(0f, carriedGenFuelHours);
            IsCarryingCrate = carryingCrate && !carryingGenerator;
            CarriedCrateTitleUk = string.IsNullOrWhiteSpace(carriedCrateTitleUk) ? "Ящик" : carriedCrateTitleUk;
            CarriedCrateItems.Clear();
            if (IsCarryingCrate && carriedCrateItems != null)
            {
                for (int i = 0; i < carriedCrateItems.Count; i++)
                {
                    if (carriedCrateItems[i] != null && carriedCrateItems[i].Definition != null && carriedCrateItems[i].Quantity > 0)
                        CarriedCrateItems.Add(carriedCrateItems[i].Clone());
                }
            }
            OpenWorldContainer = null;
            _grabSlowTimer = 0f;
            _postHitGraceTimer = 0f;
            UpdateEquippedSprite();
        }

        public void SetAimDirection(Vector2 dir)
        {
            if (dir.sqrMagnitude > 0.0001f)
                AimDirection = dir.normalized;
        }

        public void EnsureComponentsForTest()
        {
            Telemetry = gameObject.GetOrAddComponent<PlayerTelemetryProfile>();
            Health = gameObject.GetOrAddComponent<AnatomicalHealthSystem>();
            Inventory = gameObject.GetOrAddComponent<InventorySystem>();
            Combat = gameObject.GetOrAddComponent<PlayerCombat>();
        }

        public void TickCombatTimers(float dt)
        {
            if (_postHitGraceTimer > 0f) _postHitGraceTimer = Mathf.Max(0f, _postHitGraceTimer - dt);
            if (_grabSlowTimer > 0f) _grabSlowTimer = Mathf.Max(0f, _grabSlowTimer - dt);
            if (_blockToastCooldown > 0f) _blockToastCooldown = Mathf.Max(0f, _blockToastCooldown - dt);
        }

        public void BreakZombieGrab()
        {
            _grabSlowTimer = 0f;
        }

        public void ApplyKnockbackImpulse(Vector2 impulseVelocity)
        {
            _knockbackVelocity = Vector2.ClampMagnitude(_knockbackVelocity + impulseVelocity, 5.2f);
        }

        /// <summary>
        /// Directional zombie attack registration:
        /// 1) Post-hit crowd grace window prevents multiple overlapping zombies from stacking wounds in one frame.
        /// 2) Frontal strikes while stamina & hands are available can deflect into a Glancing Guard Block (stamina + bruise, no bleed).
        /// 3) Unblocked hits target directional anatomy (Front -> forearms/chest, Flank -> exposed side limb, Rear -> neck/head/back)
        ///    and BiteLunge briefly grabs/slows the survivor until broken with [V] or expiring.
        /// </summary>
        public ZombieHitOutcome ReceiveZombieAttack(
            Vector2 attackerPos,
            float rawDamage,
            ZombieAttackKind attackKind,
            ZombieArchetype archetype,
            float? deterministicRoll = null)
        {
            if (Health == null || Health.IsDead)
                return ZombieHitOutcome.IgnoredGrace;

            Vector2 toPlayer = (Vector2)transform.position - attackerPos;
            Vector2 pushAwayDir = toPlayer.sqrMagnitude > 0.0001f ? toPlayer.normalized : -AimDirection;
            Vector2 incomingFromDir = -pushAwayDir;

            // Crowd separation grace window prevents 3 clumped zombies from stacking 3 simultaneous bleeding wounds
            if (_postHitGraceTimer > 0f)
            {
                ApplyKnockbackImpulse(pushAwayDir * 1.65f);
                return ZombieHitOutcome.IgnoredGrace;
            }

            HitSector sector = AnatomicalHealthSystem.ClassifyIncomingHitSector(AimDirection, incomingFromDir);
            float roll = deterministicRoll ?? Random.value;

            bool handsFreeToGuard = !IsCarryingHeavyObject
                                    && OpenWorldContainer == null
                                    && !IsUiBlockingGameplay
                                    && (Combat == null || !Combat.IsReloading)
                                    && !IsGrabbedByZombie;

            var equipped = Inventory?.GetActiveEquippedItem();
            bool holdingMelee = equipped?.Definition != null
                                && equipped.Definition.Category == ItemCategory.MeleeWeapon
                                && !equipped.HasBrokenDurability();

            float blockStaminaCost = holdingMelee ? 10f : 15f;
            if (sector == HitSector.Front && handsFreeToGuard && Health.Stamina >= blockStaminaCost)
            {
                float blockChance;
                if (attackKind == ZombieAttackKind.ClawSwipe)
                {
                    blockChance = holdingMelee
                        ? (Health.Stamina >= 35f ? 1.0f : 0.82f)
                        : (Health.Stamina >= 50f ? 0.72f : 0.55f);
                }
                else
                {
                    // Bite lunges are heavy telegraphed attacks: only partially parryable with an active melee weapon
                    blockChance = (holdingMelee && Health.Stamina >= 25f) ? 0.42f : 0f;
                }

                if (roll < blockChance && Health.ConsumeStamina(blockStaminaCost))
                {
                    float sideCross = AimDirection.x * incomingFromDir.y - AimDirection.y * incomingFromDir.x;
                    BodyZone guardArm = holdingMelee
                        ? BodyZone.RightArm
                        : (sideCross >= 0f ? BodyZone.LeftArm : BodyZone.RightArm);

                    Health.ApplyGlancingBlockDamage(guardArm, rawDamage);

                    if (holdingMelee && equipped.Definition.HasDurability)
                    {
                        equipped.Durability = Mathf.Max(0f, equipped.Durability - 0.85f);
                        GameEvents.RaiseInventoryChanged();
                    }

                    _postHitGraceTimer = 0.36f;
                    ApplyKnockbackImpulse(pushAwayDir * 3.1f);
                    TriggerBodyImpulse(-0.12f);
                    CombatVfxManager.SpawnGuardDeflectVfx(transform.position, incomingFromDir);
                    AudioManager.Instance?.PlayAtPosition("melee_hit", (Vector2)transform.position + incomingFromDir * 0.35f, 0.58f, 14f, 0.08f);
                    TopDownCameraFollow.Instance?.AddTrauma(0.14f);

                    if (_blockToastCooldown <= 0f)
                    {
                        _blockToastCooldown = 1.5f;
                        GameEvents.RaiseToast(
                            holdingMelee
                                ? "Удар відбито в блоці зброєю (-витривалість)"
                                : "Ковзний удар прийнято в блок руками (-витривалість)",
                            MoodleSeverity.Yellow);
                    }
                    return ZombieHitOutcome.GlancingBlock;
                }
            }

            // Full anatomical wound registration
            _postHitGraceTimer = 0.40f;
            int zoneSeedRoll = Mathf.Clamp(Mathf.FloorToInt(roll * 99.9f), 0, 99);
            BodyZone zone = Health.PickDirectionalCombatZone(sector, deterministicRoll.HasValue ? new System.Random(zoneSeedRoll + (int)sector * 31) : null);

            float sectorMult = sector == HitSector.Rear ? 1.25f : (sector == HitSector.Front ? 0.95f : 1.08f);
            float finalDamage = rawDamage * sectorMult;

            WoundType wType;
            if (attackKind == ZombieAttackKind.BiteLunge)
            {
                finalDamage *= 1.18f;
                _grabSlowTimer = Mathf.Max(_grabSlowTimer, 0.68f);
                if (sector == HitSector.Rear)
                    wType = roll < 0.55f ? WoundType.Bite : (roll < 0.85f ? WoundType.Laceration : WoundType.DeepWound);
                else
                    wType = roll < 0.45f ? WoundType.Bite : (roll < 0.80f ? WoundType.Laceration : (roll < 0.92f ? WoundType.Scratch : WoundType.DeepWound));
            }
            else
            {
                if (sector == HitSector.Rear)
                    wType = roll < 0.18f ? WoundType.Scratch : (roll < 0.60f ? WoundType.Laceration : (roll < 0.84f ? WoundType.Bite : WoundType.DeepWound));
                else if (sector == HitSector.Front)
                    wType = roll < 0.58f ? WoundType.Scratch : (roll < 0.90f ? WoundType.Laceration : (roll < 0.96f ? WoundType.Bite : WoundType.DeepWound));
                else
                    wType = roll < 0.42f ? WoundType.Scratch : (roll < 0.80f ? WoundType.Laceration : (roll < 0.92f ? WoundType.Bite : WoundType.DeepWound));
            }

            bool canFracture = archetype == ZombieArchetype.ArmoredHazmat && (roll > 0.60f || attackKind == ZombieAttackKind.BiteLunge);
            Health.ApplyAnatomicalDamage(zone, finalDamage, wType, canFracture);

            ApplyKnockbackImpulse(pushAwayDir * (attackKind == ZombieAttackKind.BiteLunge ? 2.1f : 3.8f));
            TriggerBodyImpulse(-0.18f);
            CombatVfxManager.SpawnDirectionalBloodBurst(transform.position, pushAwayDir);
            TopDownCameraFollow.Instance?.AddTrauma(sector == HitSector.Rear || attackKind == ZombieAttackKind.BiteLunge ? 0.46f : 0.34f);
            GameManager.Instance?.PostProcessing?.TriggerShockPulse(sector == HitSector.Rear ? 0.80f : 0.62f);

            if (sector == HitSector.Rear)
                GameEvents.RaiseToast($"УДАР ЗІ СПИНИ ({zone.ToUkrainian()})!", MoodleSeverity.Red);
            else if (attackKind == ZombieAttackKind.BiteLunge)
                GameEvents.RaiseToast("Зомбі вчепився у вас! [V] Відштовхнути!", MoodleSeverity.Red);

            return ZombieHitOutcome.FullWound;
        }
    }

    internal static class ItemIdHelper
    {
        public static bool IdMatches(this ItemInstance inst, string id) => inst != null && inst.ItemId == id;
    }
}
