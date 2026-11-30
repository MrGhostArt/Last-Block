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
        public bool IsNearHeatSource { get; private set; }
        public bool IsFlashlightOn { get; private set; }
        public float FlashlightBattery { get; private set; } = 85f;

        public string ActiveInteractionPromptUk { get; private set; } = string.Empty;
        public Transform HighlightedInteractableTransform { get; private set; }
        public string CurrentBuildingNameUk { get; private set; } = string.Empty;
        public WorldContainer OpenWorldContainer { get; set; }
        public bool IsUiBlockingGameplay { get; set; }

        private SpriteRenderer _sr;
        private SpriteRenderer _shadowSr;
        private Rigidbody2D _rb;
        private Light2D _flashlight;
        private FieldOfView2D _fov;
        private CityGenerator _city;

        private Vector2 _moveInput;
        private Vector2 _lastRecordedPos;
        private float _footstepTimer;
        private float _decoyCooldown;
        private bool _crouchToggled;
        private float _stridePhase;
        private float _bodyImpulseOffset;
        private readonly HashSet<int> _discoveredBuildings = new HashSet<int>();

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
            UpdateEquippedSprite();

            _lastRecordedPos = transform.position;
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
            _flashlight.pointLightInnerAngle = 38f;
            _flashlight.pointLightOuterAngle = 84f;
            _flashlight.pointLightInnerRadius = 2.0f;
            _flashlight.pointLightOuterRadius = 13.5f;
            _flashlight.intensity = 1.25f;
            _flashlight.shadowsEnabled = true;
            _flashlight.shadowIntensity = 0.82f;
            _flashlight.enabled = false;
            IsFlashlightOn = false;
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
            OpenWorldContainer = null;
            _discoveredBuildings.Clear();
            _discoveredBuildings.Add(0); // Starter Cabin already known
            _bodyImpulseOffset = 0f;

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
            var gm = GameManager.Instance;
            WeatherType weather = gm != null ? gm.CurrentWeather : WeatherType.Overcast;
            Health.SimulateTick(dt, IsMoving, CurrentStance, IsIndoors, IsNearHeatSource, weather);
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
            float finalSpeed = BaseWalkSpeed * stanceMult * bioMult * weightMult;

            _rb.linearVelocity = _moveInput * finalSpeed;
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

            if (GameInput.GetActionHeld(GameActionKey.Sprint) && _moveInput.sqrMagnitude > 0.05f && Health.CanSprint)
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
                PerformQuickBandage();
            }

            // Reload [R]
            if (GameInput.GetActionDown(GameActionKey.Reload))
            {
                Combat?.TryStartReload();
            }

            // Quick Shove [V] & Acoustic Decoy Throw [G]
            if (GameInput.GetActionDown(GameActionKey.QuickShove) && !IsUiBlockingGameplay)
            {
                Combat?.TryQuickShove();
            }
            if (GameInput.GetActionDown(GameActionKey.ThrowDecoy) && !IsUiBlockingGameplay && _decoyCooldown <= 0f)
            {
                _decoyCooldown = 2.5f;
                Vector2 targetWorld = GameInput.GetMouseWorldPosition(Camera.main);
                AcousticDecoyProjectile.Throw(transform.position, targetWorld, WorldGrid);
                AudioManager.Instance?.PlayAtPosition("melee_swing", transform.position, 0.45f, 10f);
            }

            // Interact [E] & Barricade [B]
            if (GameInput.GetActionDown(GameActionKey.Interact))
            {
                ExecuteWorldInteract(false);
            }
            if (GameInput.GetActionDown(GameActionKey.Barricade))
            {
                ExecuteWorldInteract(true);
            }

            // Primary Combat [LMB] when not clicking UI
            bool pointerOverUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            if (!IsUiBlockingGameplay && !pointerOverUi)
            {
                var eq = Inventory?.GetActiveEquippedItem();
                bool isAutoRifle = eq?.Definition != null && eq.IdMatches("rifle");
                if (isAutoRifle ? Input.GetMouseButton(0) : Input.GetMouseButtonDown(0))
                {
                    Combat?.TryPrimaryAttack();
                }
            }

            // Close open container if walking away
            if (OpenWorldContainer != null && Vector2.Distance(transform.position, OpenWorldContainer.transform.position) > 2.4f)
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
                var gm = GameManager.Instance;
                if (gm != null)
                {
                    if (gm.CurrentWeather == WeatherType.DenseFog) range *= 0.68f;
                    if (gm.IsNightTime && !IsFlashlightOn) range *= 0.65f;
                }
                _fov.SetVisionParameters(AimDirection, range);
            }
        }

        private void UpdateEnvironmentAndRoofCutaways()
        {
            if (WorldGrid == null || _city == null) return;

            int bId = WorldGrid.GetBuildingIdAtWorld(transform.position);
            IsIndoors = bId >= 0;
            CurrentBuildingNameUk = string.Empty;
            if (AudioManager.Instance != null)
                AudioManager.Instance.SetIndoorState(IsIndoors);

            for (int i = 0; i < _city.Buildings.Count; i++)
            {
                var b = _city.Buildings[i];
                bool insideThis = b.Id == bId;
                b.RoofController?.SetPlayerInside(insideThis);
                if (insideThis)
                {
                    CurrentBuildingNameUk = b.NameUk;
                    if (_discoveredBuildings.Add(b.Id))
                    {
                        GameEvents.RaiseToast($"Відкрито локацію: {b.NameUk}", MoodleSeverity.Green);
                    }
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

        private void TickFootsteps(float fdt, float currentSpeed)
        {
            _footstepTimer -= fdt * Mathf.Clamp(currentSpeed / 3.4f, 0.5f, 1.9f);
            if (_footstepTimer > 0f) return;

            _footstepTimer = 0.42f;
            SurfaceType surface = WorldGrid != null ? WorldGrid.GetSurfaceAtWorld(transform.position) : SurfaceType.Grass;
            float weightMult = Inventory != null ? Inventory.WeightNoiseMultiplier : 1f;
            float soundRadius = AcousticSystem.CalculateFootstepRadius(CurrentStance, surface, weightMult);

            string clip = AcousticSystem.GetSurfaceStepSfx(surface);
            float vol = CurrentStance == MoveStance.Crouch ? 0.28f : CurrentStance == MoveStance.Sprint ? 0.68f : 0.45f;
            if (surface == SurfaceType.BrokenGlass) vol = 0.88f;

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
                if (candidate == null) candidate = c.GetComponent<GroundLootDrop>();
                if (candidate == null) candidate = c.GetComponent<WorldContainer>();
                if (candidate == null) candidate = c.GetComponent<WorldStation>();
                if (candidate == null) candidate = c.GetComponent<BedRestInteractable>();
                if (candidate == null) continue;

                Vector2 toObj = (Vector2)c.transform.position - origin;
                float d = toObj.magnitude;
                float angleBias = Vector2.Angle(AimDirection, toObj) / 180f * 0.65f;
                float score = d + angleBias;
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
            else if (target is WorldContainer cont)
            {
                int count = cont.Items.Count;
                ActiveInteractionPromptUk = $"[E] Обшукати: {cont.ContainerTitleUk} ({(count > 0 ? count + " предм." : "порожньо")})";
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
        }

        private void ExecuteWorldInteract(bool barricadeAction)
        {
            var target = FindBestInteractableTarget(out _);
            if (target == null) return;

            if (barricadeAction)
            {
                if (target is DoorAndWindowInteractable portal)
                {
                    if (portal.TryAddBarricadePlank(Inventory))
                        Telemetry?.RecordBarricadeBuilt();
                }
                else
                {
                    GameEvents.RaiseToast("Барикадувати можна лише вікна та двері!", MoodleSeverity.Yellow);
                }
                return;
            }

            if (target is DoorAndWindowInteractable doorWin)
            {
                doorWin.Interact(Inventory, transform);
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
                if (cell != null && cell.IsWalkableForPlayer && cell.Portal == null)
                {
                    _city.SpawnStation(StationKind.Campfire, "Польове вогнище", "World/prop_campfire_on", c.x, c.y, true, cell.BuildingId);
                    Inventory.RemoveSlotAt(slotIndex, 1);
                    GameEvents.RaiseToast("Розкладено польове вогнище!", MoodleSeverity.Green);
                    return true;
                }
                GameEvents.RaiseToast("Оберіть вільний тайл попереду для вогнища.", MoodleSeverity.Yellow);
                return false;
            }

            if (item.ItemId == "spike_trap_kit" && WorldGrid != null)
            {
                Vector2 placePos = (Vector2)transform.position + AimDirection * 1.0f;
                Vector2Int c = WorldGrid.WorldToCell(placePos);
                var cell = WorldGrid.GetCell(c.x, c.y);
                if (cell != null && cell.IsWalkableForPlayer && cell.Trap == null)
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
            return false;
        }

        public void UpdateEquippedSprite()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_sr == null) return;

            var eq = Inventory?.GetActiveEquippedItem();
            string spriteKey = "Entities/player_unarmed";
            if (eq?.Definition != null)
            {
                if (eq.Definition.Category == ItemCategory.MeleeWeapon)
                    spriteKey = eq.ItemId == "axe" ? "Entities/player_axe" : "Entities/player_melee";
                else if (eq.Definition.Category == ItemCategory.RangedWeapon)
                    spriteKey = eq.ItemId == "pistol" ? "Entities/player_pistol"
                        : eq.ItemId == "shotgun" ? "Entities/player_shotgun"
                        : "Entities/player_rifle";
            }
            _sr.sprite = SpriteRegistry.GetSprite(spriteKey);
        }
    }

    internal static class ItemIdHelper
    {
        public static bool IdMatches(this ItemInstance inst, string id) => inst != null && inst.ItemId == id;
    }
}
