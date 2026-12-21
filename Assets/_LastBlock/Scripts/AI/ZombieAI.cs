using System.Collections.Generic;
using LastBlock.Acoustics;
using LastBlock.Core;
using LastBlock.Inventory;
using LastBlock.Player;
using LastBlock.Vision;
using LastBlock.World;
using UnityEngine;

namespace LastBlock.AI
{
    /// <summary>
    /// Infected agent reacting to Acoustic sound radii, Flashlight beams, Chokepoint barricades, and 90° FoV culling.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer), typeof(Rigidbody2D), typeof(CircleCollider2D))]
    public class ZombieAI : MonoBehaviour
    {
        public ZombieArchetype Archetype = ZombieArchetype.Walker;
        public ZombieState CurrentState { get; private set; } = ZombieState.Wander;

        public float MaxHealth = 80f;
        public float CurrentHealth { get; private set; } = 80f;
        public float MoveSpeed = 2.1f;
        public float AttackDamage = 14f;
        public float HearingMultiplier = 1.0f;

        private WorldGrid _grid;
        private PlayerController _player;
        private FieldOfView2D _fov;
        private SpriteRenderer _sr;
        private SpriteRenderer _shadowSr;
        private Transform _hpBarRoot;
        private SpriteRenderer _hpBgSr;
        private SpriteRenderer _hpFillSr;
        private SpriteRenderer _telegraphSr;
        private Rigidbody2D _rb;

        private readonly List<Vector2> _waypoints = new List<Vector2>();
        private int _waypointIndex;
        private Vector2 _targetInvestigatePos;
        private Vector2 _lastHitDirection = Vector2.right;
        private float _repathTimer;
        private float _attackCooldown;
        private ZombieAttackPhase _attackPhase = ZombieAttackPhase.None;
        private ZombieAttackKind _activeAttackKind = ZombieAttackKind.ClawSwipe;
        private float _attackPhaseTimer;
        private float _windUpTotalDuration;
        private Vector2 _lockedAttackDir = Vector2.right;
        private bool _attackConnected;
        private float _groanTimer;
        private float _alertVocalCooldown;
        private float _footstepTimer;
        private float _closeWarningCooldown;
        private float _staggerTimer;
        private float _hitFlashTimer;
        private float _hpBarVisibleTimer;
        private float _stridePhase;
        private float _stateTimer;
        private readonly Dictionary<Vector2Int, bool> _windowBreakIntent = new Dictionary<Vector2Int, bool>();
        private readonly Dictionary<Vector2Int, float> _windowIgnoreUntil = new Dictionary<Vector2Int, float>();
        private float _windowClimbSoundCooldown;

        public bool IsDead => CurrentState == ZombieState.Dead;
        public bool IsClimbingWindow { get; private set; }
        public ZombieAttackPhase AttackPhase => _attackPhase;
        public ZombieAttackKind ActiveAttackKind => _activeAttackKind;
        public Vector2 LockedAttackDirection => _lockedAttackDir;
        public bool LastAttackConnected => _attackConnected;

        public void Initialize(
            ZombieArchetype archetype,
            WorldGrid grid,
            PlayerController player,
            FieldOfView2D fov)
        {
            Archetype = archetype;
            _grid = grid;
            _player = player;
            _fov = fov;

            _sr = GetComponent<SpriteRenderer>();
            var litShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Lit-Default");
            if (litShader != null) _sr.sharedMaterial = new Material(litShader);

            _shadowSr = ContactShadowUtility.AttachShadow(transform, new Vector2(0.05f, -0.14f), new Vector2(0.94f, 0.64f), 0.50f, 1);
            BuildWorldHealthBar();
            BuildAttackTelegraphIndicator();

            _rb = GetComponent<Rigidbody2D>();
            _rb.gravityScale = 0f;
            _rb.freezeRotation = true;
            _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            _rb.linearDamping = 8f;

            var col = GetComponent<CircleCollider2D>();
            col.radius = 0.34f;
            gameObject.layer = GameConstants.LayerInfected;
            gameObject.tag = "Infected";

            var ySort = gameObject.GetComponent<YSortRenderer>();
            if (ySort == null) ySort = gameObject.AddComponent<YSortRenderer>();

            ConfigureArchetypeStats();
            _groanTimer = Random.Range(8f, 22f);
            PickNewWanderTarget();
        }

        private void ConfigureArchetypeStats()
        {
            switch (Archetype)
            {
                case ZombieArchetype.Walker:
                    MaxHealth = 75f;
                    MoveSpeed = 2.05f;
                    AttackDamage = 13f;
                    HearingMultiplier = 1.0f;
                    _sr.sprite = SpriteRegistry.GetSprite("Entities/zombie_walker");
                    break;

                case ZombieArchetype.Sprinter:
                    MaxHealth = 55f;
                    MoveSpeed = 3.65f;
                    AttackDamage = 16f;
                    HearingMultiplier = 1.25f;
                    _sr.sprite = SpriteRegistry.GetSprite("Entities/zombie_sprinter");
                    break;

                case ZombieArchetype.ArmoredHazmat:
                    MaxHealth = 165f;
                    MoveSpeed = 1.65f;
                    AttackDamage = 22f;
                    HearingMultiplier = 0.85f;
                    _sr.sprite = SpriteRegistry.GetSprite("Entities/zombie_hazmat");
                    break;
            }
            CurrentHealth = MaxHealth;
            _sr.sortingLayerName = GameConstants.SortEntities;
        }

        private void OnEnable()
        {
            GameEvents.OnSoundEmitted += HandleSoundEmitted;
        }

        private void OnDisable()
        {
            GameEvents.OnSoundEmitted -= HandleSoundEmitted;
        }

        private void HandleSoundEmitted(SoundEventData sound)
        {
            if (IsDead || (!sound.IsPlayerSource && sound.RadiusTiles < 12f)) return;

            float dist = Vector2.Distance(transform.position, sound.Position);
            float profileHearing = GameManager.Instance?.ActiveBalanceProfile != null
                ? GameManager.Instance.ActiveBalanceProfile.ZombieHearingMultiplier
                : 1.0f;
            float effectiveRadius = sound.RadiusTiles * HearingMultiplier * profileHearing;

            // Solid walls & closed doors muffle sound propagation by ~42%!
            if (_grid != null && !_grid.HasLineOfSight(sound.Position, transform.position))
                effectiveRadius *= 0.58f;

            if (dist <= effectiveRadius)
            {
                _targetInvestigatePos = sound.Position;
                if (CurrentState != ZombieState.Chase)
                {
                    if (CurrentState != ZombieState.InvestigateSound && AudioManager.Instance != null && dist < 13f && _alertVocalCooldown <= 0f)
                    {
                        if (AudioManager.Instance.PlayZombieVocal("groan", transform.position, Archetype, 0.24f, 13f))
                            _alertVocalCooldown = 12f;
                    }

                    CurrentState = ZombieState.InvestigateSound;
                    _stateTimer = 10f;
                    _repathTimer = 0f;
                }
            }
        }

        /// <summary>
        /// Direct alert trigger used by Adaptive AI Director for migrating hordes.
        /// </summary>
        public void RestoreSavedHealth(float health)
        {
            CurrentHealth = Mathf.Clamp(health, 1f, MaxHealth);
        }

        public void OrderMigrateToward(Vector2 destination)
        {
            if (IsDead) return;
            _targetInvestigatePos = destination;
            CurrentState = ZombieState.InvestigateSound;
            _stateTimer = 22f;
            _repathTimer = 0f;
        }

        private void BuildWorldHealthBar()
        {
            var root = new GameObject("ZombieHealthBar");
            root.transform.SetParent(transform, false);
            _hpBarRoot = root.transform;

            var bgGo = new GameObject("Bg");
            bgGo.transform.SetParent(_hpBarRoot, false);
            bgGo.transform.localScale = new Vector3(0.68f, 0.08f, 1f);
            _hpBgSr = bgGo.AddComponent<SpriteRenderer>();
            _hpBgSr.sprite = SpriteRegistry.WhitePixel;
            _hpBgSr.sortingLayerName = GameConstants.SortWorldUI;
            _hpBgSr.sortingOrder = 40;
            _hpBgSr.color = new Color(0.08f, 0.09f, 0.10f, 0.86f);

            var fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(_hpBarRoot, false);
            fillGo.transform.localScale = new Vector3(0.64f, 0.05f, 1f);
            _hpFillSr = fillGo.AddComponent<SpriteRenderer>();
            _hpFillSr.sprite = SpriteRegistry.WhitePixel;
            _hpFillSr.sortingLayerName = GameConstants.SortWorldUI;
            _hpFillSr.sortingOrder = 41;
            _hpFillSr.color = GameConstants.MoodleRed;

            _hpBgSr.enabled = false;
            _hpFillSr.enabled = false;
        }

        private void BuildAttackTelegraphIndicator()
        {
            var old = transform.Find("AttackTelegraphArc");
            if (old != null) Destroy(old.gameObject);

            var go = new GameObject("AttackTelegraphArc");
            go.transform.SetParent(transform, false);
            _telegraphSr = go.AddComponent<SpriteRenderer>();
            _telegraphSr.sprite = SpriteRegistry.GetSprite("Entities/fx_slash_arc", new Vector2(0.25f, 0.5f), 42f);
            _telegraphSr.sortingLayerName = GameConstants.SortProjectiles;
            _telegraphSr.sortingOrder = 20;
            _telegraphSr.enabled = false;
        }

        private void Update()
        {
            if (IsDead) return;

            float dt = Time.deltaTime;

            // Enforce 90° Raycast FoV visibility culling: zombies behind player's back or behind walls are unseen!
            bool visible = _fov == null || _fov.IsWorldPointVisible(transform.position);
            if (_sr != null) _sr.enabled = visible;
            if (_shadowSr != null)
            {
                _shadowSr.enabled = visible;
                if (visible)
                {
                    _shadowSr.transform.position = transform.position + new Vector3(0.05f, -0.13f, 0f);
                    _shadowSr.transform.rotation = Quaternion.identity;
                }
            }

            if (_hitFlashTimer > 0f)
            {
                _hitFlashTimer -= dt;
                if (_sr != null)
                    _sr.color = _hitFlashTimer > 0f ? new Color(1.0f, 0.48f, 0.44f, 1f) : Color.white;
            }
            else if (_sr != null && _attackPhase == ZombieAttackPhase.WindUp && _activeAttackKind == ZombieAttackKind.BiteLunge)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 24f);
                _sr.color = Color.Lerp(Color.white, new Color(1.0f, 0.62f, 0.58f, 1f), pulse * 0.65f);
            }
            else if (_sr != null && _sr.color != Color.white)
            {
                _sr.color = Color.white;
            }

            UpdateTelegraphVisual(visible);

            if (_hpBarVisibleTimer > 0f)
                _hpBarVisibleTimer -= dt;

            if (_hpBarRoot != null)
            {
                bool showHp = visible && _hpBarVisibleTimer > 0f && CurrentHealth < MaxHealth;
                _hpBgSr.enabled = showHp;
                _hpFillSr.enabled = showHp;
                if (showHp)
                {
                    _hpBarRoot.position = transform.position + new Vector3(0f, 0.56f, 0f);
                    _hpBarRoot.rotation = Quaternion.identity;
                    float pct = Mathf.Clamp01(CurrentHealth / Mathf.Max(1f, MaxHealth));
                    _hpFillSr.transform.localScale = new Vector3(0.64f * pct, 0.05f, 1f);
                    _hpFillSr.transform.localPosition = new Vector3(-0.32f * (1f - pct), 0f, 0f);
                }
            }

            if (_attackCooldown > 0f) _attackCooldown -= dt;
            if (_staggerTimer > 0f)
            {
                _staggerTimer -= dt;
                return;
            }

            CheckSpikeTrapUnderfoot();
            if (_attackPhase != ZombieAttackPhase.None)
            {
                SimulateAttackTick(dt);
            }
            else
            {
                UpdatePerceptionAndState(dt);
            }
            UpdateGroanAmbience(dt, visible);
        }

        private void FixedUpdate()
        {
            if (IsDead || _staggerTimer > 0f) return;
            ExecuteMovementFixed(Time.fixedDeltaTime);
        }

        private void UpdatePerceptionAndState(float dt)
        {
            if (_player == null || _player.Health == null || _player.Health.IsDead)
            {
                if (CurrentState == ZombieState.Chase) CurrentState = ZombieState.Wander;
                return;
            }

            Vector2 myPos = transform.position;
            Vector2 playerPos = _player.transform.position;
            float distToPlayer = Vector2.Distance(myPos, playerPos);

            // 1. Visual detection (stealth crouch & darkness reduce range; active flashlight increases it!)
            float sightRange = _player.CurrentStance == MoveStance.Crouch ? 5.2f : 9.8f;
            if (_player.IsFlashlightOn) sightRange += 4.5f;

            Vector2 facing = transform.right;
            float angleToPlayer = Vector2.Angle(facing, playerPos - myPos);
            bool inZombieVisionCone = distToPlayer <= sightRange && (angleToPlayer <= 68f || distToPlayer < 2.1f);

            if (inZombieVisionCone && _grid != null && _grid.HasLineOfSight(myPos, playerPos))
            {
                if (CurrentState != ZombieState.Chase && AudioManager.Instance != null && _alertVocalCooldown <= 0f)
                {
                    if (AudioManager.Instance.PlayZombieVocal("alert", myPos, Archetype, 0.36f, 15f))
                        _alertVocalCooldown = 14f;
                }

                CurrentState = ZombieState.Chase;
                _targetInvestigatePos = playerPos;
                _stateTimer = 8f;
            }
            // 2. Flashlight beam attraction even when player is outside direct cone!
            else if (_player.IsFlashlightOn && distToPlayer < 13.5f && CurrentState != ZombieState.Chase)
            {
                Vector2 beamPoint = playerPos + _player.AimDirection * 4.5f;
                if (Vector2.Distance(myPos, beamPoint) < 5.5f && (_grid == null || _grid.HasLineOfSight(myPos, beamPoint)))
                {
                    CurrentState = ZombieState.InvestigateLight;
                    _targetInvestigatePos = playerPos;
                    _stateTimer = 6f;
                }
            }

            if (CurrentState == ZombieState.Chase)
            {
                if (_grid != null && _grid.HasLineOfSight(myPos, playerPos) && distToPlayer < sightRange * 1.35f)
                {
                    _targetInvestigatePos = playerPos;
                    _stateTimer = 6f;
                }
                else
                {
                    _stateTimer -= dt;
                    if (_stateTimer <= 0f)
                        CurrentState = ZombieState.InvestigateSound;
                }

                // Telegraphed melee wind-up instead of 0-frame instant hitscan aura
                if (_attackCooldown <= 0f && distToPlayer <= 1.02f && (_grid == null || _grid.HasLineOfSight(myPos, playerPos)))
                {
                    BeginAttackWindUp();
                }
            }
            else if (CurrentState == ZombieState.InvestigateSound || CurrentState == ZombieState.InvestigateLight)
            {
                _stateTimer -= dt;
                if (Vector2.Distance(myPos, _targetInvestigatePos) < 0.85f || _stateTimer <= 0f)
                {
                    CurrentState = ZombieState.Wander;
                    PickNewWanderTarget();
                }
            }
            else
            {
                _stateTimer -= dt;
                if (_stateTimer <= 0f || Vector2.Distance(myPos, _targetInvestigatePos) < 0.8f)
                {
                    PickNewWanderTarget();
                }
            }
        }

        private void ExecuteMovementFixed(float fdt)
        {
            if (_attackPhase != ZombieAttackPhase.None)
            {
                if (_attackPhase == ZombieAttackPhase.WindUp)
                {
                    _rb.linearVelocity = Vector2.Lerp(_rb.linearVelocity, -_lockedAttackDir * 0.32f, fdt * 12f);
                    float lockAng = Mathf.Atan2(_lockedAttackDir.y, _lockedAttackDir.x) * Mathf.Rad2Deg;
                    transform.rotation = Quaternion.Lerp(transform.rotation, Quaternion.Euler(0f, 0f, lockAng), fdt * 14f);
                }
                else if (_attackPhase == ZombieAttackPhase.Lunge)
                {
                    _rb.linearVelocity = Vector2.MoveTowards(_rb.linearVelocity, Vector2.zero, fdt * 18f);
                }
                else
                {
                    _rb.linearVelocity = Vector2.zero;
                }
                return;
            }

            Vector2 myPos = _rb.position;

            // Check if blocked by an adjacent closed Door or Barricaded/Intact Window!
            DoorAndWindowInteractable blockingPortal = FindBlockingPortalAhead(myPos);
            if (blockingPortal != null && !blockingPortal.CanPlayerPassThrough)
            {
                _rb.linearVelocity = Vector2.zero;
                IsClimbingWindow = false;

                // Calm wandering zombies stay inside their room instead of destroying level barricades unprovoked!
                if (CurrentState == ZombieState.Wander || CurrentState == ZombieState.Idle)
                {
                    PickNewWanderTarget();
                    _repathTimer = 0f;
                    return;
                }

                // Zombies can only break intact/barricaded windows if they decide they want to!
                if (blockingPortal.IsWindow && !EvaluateZombieWindowBreakDesire(blockingPortal))
                {
                    if (CurrentState != ZombieState.Chase)
                    {
                        CurrentState = ZombieState.Wander;
                        PickNewWanderTarget();
                    }
                    else
                    {
                        // Nudge away from ignored window so A* looks for a door or alternate route
                        Vector2 away = (myPos - (Vector2)blockingPortal.transform.position).normalized;
                        _rb.linearVelocity = away * (MoveSpeed * 0.45f);
                    }
                    _repathTimer = 0.25f;
                    return;
                }

                if (_attackCooldown <= 0f)
                {
                    _attackCooldown = blockingPortal.IsWindow ? 1.30f : 1.15f;
                    blockingPortal.ApplyBashDamage(AttackDamage * 1.15f, true);
                }
                return;
            }

            _repathTimer -= fdt;
            if (_repathTimer <= 0f)
            {
                _repathTimer = CurrentState == ZombieState.Chase ? 0.35f : 0.95f;
                GridPathfinder2D.TryFindPath(_grid, myPos, _targetInvestigatePos, _waypoints);
                _waypointIndex = 0;
            }

            Vector2 steerTarget = _targetInvestigatePos;
            if (_waypointIndex < _waypoints.Count)
            {
                steerTarget = _waypoints[_waypointIndex];
                if (Vector2.Distance(myPos, steerTarget) < 0.35f)
                {
                    _waypointIndex++;
                    if (_waypointIndex < _waypoints.Count)
                        steerTarget = _waypoints[_waypointIndex];
                }
            }

            Vector2 dir = steerTarget - myPos;
            if (dir.sqrMagnitude > 0.04f)
            {
                dir.Normalize();
                float speedMult = CurrentState == ZombieState.Wander ? 0.45f
                    : (CurrentState == ZombieState.InvestigateSound || CurrentState == ZombieState.InvestigateLight) ? 0.80f
                    : 1.0f;

                var standingCell = _grid != null ? _grid.GetCellAtWorld(myPos) : null;
                if (standingCell != null && standingCell.IsWater)
                    speedMult *= standingCell.IsDeepWater ? 0.42f : 0.56f;

                // Slow zombies noticeably while clambering/vaulting through open or broken windows!
                DoorAndWindowInteractable climbingWindow = ResolveActivePassableWindow(myPos, standingCell, blockingPortal);
                IsClimbingWindow = climbingWindow != null;
                if (IsClimbingWindow)
                {
                    speedMult *= ComputeWindowClimbSpeedMultiplier(Archetype, climbingWindow.IsGlassBroken);
                    _windowClimbSoundCooldown -= fdt;
                    if (_windowClimbSoundCooldown <= 0f && AudioManager.Instance != null)
                    {
                        _windowClimbSoundCooldown = 0.65f;
                        string climbClip = climbingWindow.IsGlassBroken ? "step_glass" : "step_wood_creak";
                        AudioManager.Instance.PlayAtPosition(climbClip, climbingWindow.transform.position, 0.52f, 15f, 0.10f);
                    }
                }

                float moveSpd = MoveSpeed * speedMult;
                _rb.linearVelocity = dir * moveSpd;
                _stridePhase += fdt * moveSpd * (Archetype == ZombieArchetype.Sprinter ? 5.8f : 4.2f);
                UpdateZombieFootsteps(fdt, myPos, moveSpd);
                float gaitSway = Archetype == ZombieArchetype.Sprinter
                    ? Mathf.Sin(_stridePhase) * 9.5f
                    : Mathf.Sin(_stridePhase) * 6.5f + Mathf.Cos(_stridePhase * 0.5f) * 3.0f;
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + gaitSway;
                transform.rotation = Quaternion.Lerp(transform.rotation, Quaternion.Euler(0f, 0f, angle), fdt * 11f);
            }
            else
            {
                IsClimbingWindow = false;
                _rb.linearVelocity = Vector2.zero;
            }
        }

        public static float ComputeWindowClimbSpeedMultiplier(ZombieArchetype archetype, bool isGlassBroken)
        {
            if (isGlassBroken)
                return archetype == ZombieArchetype.Sprinter ? 0.19f : 0.23f;
            return archetype == ZombieArchetype.Sprinter ? 0.25f : 0.30f;
        }

        public bool EvaluateZombieWindowBreakDesire(DoorAndWindowInteractable window, float? deterministicRoll = null)
        {
            if (window == null || !window.IsWindow || window.CanPlayerPassThrough)
                return false;

            if (CurrentState == ZombieState.Wander || CurrentState == ZombieState.Idle)
                return false;

            Vector2Int key = window.CellCoords;
            float now = Time.time;

            if (!deterministicRoll.HasValue && _windowIgnoreUntil.TryGetValue(key, out float ignoreUntil) && now < ignoreUntil)
            {
                // Allow a fresh decision only if the zombie just entered active Chase
                if (CurrentState != ZombieState.Chase)
                    return false;
            }

            if (!deterministicRoll.HasValue && _windowBreakIntent.TryGetValue(key, out bool cachedWants))
                return cachedWants;

            float desireChance = CurrentState == ZombieState.Chase ? 0.72f : 0.30f;
            float roll = deterministicRoll ?? Random.value;
            bool wantsToBreak = roll < desireChance;

            if (!deterministicRoll.HasValue)
            {
                if (wantsToBreak)
                {
                    _windowBreakIntent[key] = true;
                    _windowIgnoreUntil.Remove(key);
                }
                else
                {
                    _windowBreakIntent.Remove(key);
                    _windowIgnoreUntil[key] = now + 11f;
                }
            }
            return wantsToBreak;
        }

        private DoorAndWindowInteractable ResolveActivePassableWindow(
            Vector2 myPos,
            WorldCell standingCell,
            DoorAndWindowInteractable aheadPortal)
        {
            if (standingCell?.Portal != null && standingCell.Portal.IsPassableWindow)
                return standingCell.Portal;

            if (aheadPortal != null && aheadPortal.IsPassableWindow &&
                Vector2.Distance(myPos, aheadPortal.transform.position) <= 0.68f)
                return aheadPortal;

            if (_grid != null && _waypointIndex < _waypoints.Count)
            {
                var wpCell = _grid.GetCellAtWorld(_waypoints[_waypointIndex]);
                if (wpCell?.Portal != null && wpCell.Portal.IsPassableWindow &&
                    Vector2.Distance(myPos, wpCell.Portal.transform.position) <= 0.68f)
                    return wpCell.Portal;
            }
            return null;
        }

        private DoorAndWindowInteractable FindBlockingPortalAhead(Vector2 myPos)
        {
            if (_grid == null) return null;
            Vector2 ahead = myPos + (Vector2)transform.right * 0.68f;
            var cell = _grid.GetCellAtWorld(ahead);
            return cell?.Portal;
        }

        public void BeginAttackWindUp(ZombieAttackKind? forcedKind = null)
        {
            if (_attackCooldown > 0f || _player?.Health == null || _player.Health.IsDead)
                return;

            Vector2 myPos = transform.position;
            Vector2 toPlayer = (Vector2)_player.transform.position - myPos;
            _lockedAttackDir = toPlayer.sqrMagnitude > 0.0001f ? toPlayer.normalized : (Vector2)transform.right;

            if (forcedKind.HasValue)
            {
                _activeAttackKind = forcedKind.Value;
            }
            else
            {
                Vector2 incomingOnPlayer = (myPos - (Vector2)_player.transform.position).normalized;
                HitSector sector = AnatomicalHealthSystem.ClassifyIncomingHitSector(_player.AimDirection, incomingOnPlayer);
                float biteChance = sector == HitSector.Rear ? 0.45f : 0.28f;
                _activeAttackKind = Random.value < biteChance ? ZombieAttackKind.BiteLunge : ZombieAttackKind.ClawSwipe;
            }

            if (_activeAttackKind == ZombieAttackKind.BiteLunge)
            {
                _windUpTotalDuration = Archetype == ZombieArchetype.Sprinter ? 0.34f
                    : Archetype == ZombieArchetype.ArmoredHazmat ? 0.52f
                    : 0.44f;
            }
            else
            {
                _windUpTotalDuration = Archetype == ZombieArchetype.Sprinter ? 0.24f
                    : Archetype == ZombieArchetype.ArmoredHazmat ? 0.44f
                    : 0.34f;
            }

            _attackPhase = ZombieAttackPhase.WindUp;
            _attackPhaseTimer = _windUpTotalDuration;
            _attackConnected = false;
            CurrentState = ZombieState.AttackPlayer;

            float angle = Mathf.Atan2(_lockedAttackDir.y, _lockedAttackDir.x) * Mathf.Rad2Deg;
            transform.rotation = Quaternion.Euler(0f, 0f, angle);

            if (AudioManager.Instance != null)
            {
                string kind = _activeAttackKind == ZombieAttackKind.BiteLunge ? "alert" : "groan";
                float vol = _activeAttackKind == ZombieAttackKind.BiteLunge ? 0.32f : 0.24f;
                AudioManager.Instance.PlayZombieVocal(kind, myPos, Archetype, vol, 13f);
            }
        }

        /// <summary>
        /// Advances the 3-phase zombie melee attack cycle (WindUp -> Lunge cone check -> Recovery).
        /// Exposed for deterministic EditMode combat tests.
        /// </summary>
        public void SimulateAttackTick(float dt)
        {
            if (_attackPhase == ZombieAttackPhase.None) return;

            if (_player == null || _player.Health == null || _player.Health.IsDead)
            {
                CancelActiveAttack(false);
                CurrentState = ZombieState.Wander;
                return;
            }

            _attackPhaseTimer -= dt;

            if (_attackPhase == ZombieAttackPhase.WindUp)
            {
                float progress = 1f - Mathf.Clamp01(_attackPhaseTimer / Mathf.Max(0.01f, _windUpTotalDuration));
                // Track only slowly during the first half of wind-up; lock direction completely during final 45% so sidesteps dodge cleanly!
                if (progress < 0.55f)
                {
                    Vector2 toPlayer = (Vector2)_player.transform.position - (Vector2)transform.position;
                    if (toPlayer.sqrMagnitude > 0.001f && (_grid == null || _grid.HasLineOfSight(transform.position, _player.transform.position)))
                    {
                        float curAng = Mathf.Atan2(_lockedAttackDir.y, _lockedAttackDir.x) * Mathf.Rad2Deg;
                        float targetAng = Mathf.Atan2(toPlayer.y, toPlayer.x) * Mathf.Rad2Deg;
                        float nextAng = Mathf.MoveTowardsAngle(curAng, targetAng, 75f * dt) * Mathf.Deg2Rad;
                        _lockedAttackDir = new Vector2(Mathf.Cos(nextAng), Mathf.Sin(nextAng));
                    }
                }

                if (_attackPhaseTimer <= 0f)
                {
                    ExecuteLungeStrike();
                }
            }
            else if (_attackPhase == ZombieAttackPhase.Lunge)
            {
                if (_attackPhaseTimer <= 0f)
                {
                    _attackPhase = ZombieAttackPhase.Recovery;
                    _attackPhaseTimer = _attackConnected ? 0.24f : 0.38f;
                    _attackCooldown = Archetype == ZombieArchetype.Sprinter ? 0.72f : 1.02f;
                    if (_rb != null) _rb.linearVelocity = Vector2.zero;
                }
            }
            else if (_attackPhase == ZombieAttackPhase.Recovery)
            {
                if (_attackPhaseTimer <= 0f)
                {
                    _attackPhase = ZombieAttackPhase.None;
                    if (CurrentState == ZombieState.AttackPlayer)
                        CurrentState = ZombieState.Chase;
                }
            }
        }

        private void ExecuteLungeStrike()
        {
            if (_telegraphSr != null) _telegraphSr.enabled = false;

            _attackPhase = ZombieAttackPhase.Lunge;
            _attackPhaseTimer = 0.12f;

            Vector2 myPos = transform.position;
            if (_rb != null)
            {
                float lungeSpeed = _activeAttackKind == ZombieAttackKind.BiteLunge ? 4.4f : 3.3f;
                _rb.linearVelocity = _lockedAttackDir * lungeSpeed;
            }

            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayZombieVocal("attack", myPos, Archetype, 0.40f, 14f, bypassGlobalThrottle: false);

            float maxReach = _activeAttackKind == ZombieAttackKind.BiteLunge ? 1.14f : 1.06f;
            float maxHalfAngle = _activeAttackKind == ZombieAttackKind.BiteLunge ? 32f : 38f;
            Color slashTint = _activeAttackKind == ZombieAttackKind.BiteLunge
                ? new Color(0.96f, 0.20f, 0.18f, 0.90f)
                : new Color(0.95f, 0.62f, 0.24f, 0.82f);
            CombatVfxManager.SpawnMeleeSlash(myPos, _lockedAttackDir, maxReach, slashTint, false);

            // Real forward-cone hit registration at the moment of lunge
            Vector2 playerPos = _player.transform.position;
            Vector2 toPlayer = playerPos - myPos;
            float dist = toPlayer.magnitude;
            float angleOff = dist > 0.001f ? Vector2.Angle(_lockedAttackDir, toPlayer) : 0f;
            bool clearLoS = _grid == null || _grid.HasLineOfSight(myPos, playerPos);

            if (dist <= maxReach && (angleOff <= maxHalfAngle || dist < 0.32f) && clearLoS)
            {
                _attackConnected = true;
                _player.ReceiveZombieAttack(myPos, AttackDamage, _activeAttackKind, Archetype);
            }
            else
            {
                _attackConnected = false;
            }
        }

        private void UpdateTelegraphVisual(bool visibleInFov)
        {
            if (_telegraphSr == null) return;
            if (!visibleInFov || _attackPhase != ZombieAttackPhase.WindUp)
            {
                _telegraphSr.enabled = false;
                return;
            }

            _telegraphSr.enabled = true;
            float progress = 1f - Mathf.Clamp01(_attackPhaseTimer / Mathf.Max(0.01f, _windUpTotalDuration));
            float baseAngle = Mathf.Atan2(_lockedAttackDir.y, _lockedAttackDir.x) * Mathf.Rad2Deg;
            _telegraphSr.transform.position = transform.position + (Vector3)(_lockedAttackDir * (0.28f + progress * 0.14f));
            _telegraphSr.transform.rotation = Quaternion.Euler(0f, 0f, baseAngle);

            float scale = Mathf.Lerp(0.58f, _activeAttackKind == ZombieAttackKind.BiteLunge ? 1.05f : 0.92f, progress);
            _telegraphSr.transform.localScale = new Vector3(scale, scale, 1f);
            _telegraphSr.color = _activeAttackKind == ZombieAttackKind.BiteLunge
                ? new Color(0.98f, 0.18f, 0.16f, Mathf.Lerp(0.32f, 0.80f, progress))
                : new Color(1.00f, 0.64f, 0.20f, Mathf.Lerp(0.24f, 0.64f, progress));
        }

        private void CancelActiveAttack(bool interruptedByShove)
        {
            if (_attackPhase == ZombieAttackPhase.None) return;
            _attackPhase = ZombieAttackPhase.None;
            _attackPhaseTimer = 0f;
            _attackConnected = false;
            if (_telegraphSr != null) _telegraphSr.enabled = false;
            _attackCooldown = interruptedByShove ? 0.68f : 0.52f;
        }

        private void CheckSpikeTrapUnderfoot()
        {
            if (_grid == null) return;
            var cell = _grid.GetCellAtWorld(transform.position);
            if (cell?.Trap != null && _staggerTimer <= 0f)
            {
                float dmg = cell.Trap.TriggerOnInfected();
                TakeDamage(dmg, -(Vector2)transform.right * 2.5f, false);
            }
        }

        public void TakeDamage(float damage, Vector2 knockbackImpulse, bool isGunshot, bool isShove = false)
        {
            if (IsDead) return;

            if (Archetype == ZombieArchetype.ArmoredHazmat && !isGunshot)
                damage *= 0.75f; // Hazmat suit resists light melee slashes

            bool interruptedAttack = _attackPhase == ZombieAttackPhase.WindUp || _attackPhase == ZombieAttackPhase.Lunge;
            if (_attackPhase != ZombieAttackPhase.None)
                CancelActiveAttack(isShove);

            CurrentHealth -= damage;
            _staggerTimer = interruptedAttack ? (isShove ? 0.42f : 0.25f) : (isShove ? 0.30f : 0.18f);
            _hitFlashTimer = 0.095f;
            _hpBarVisibleTimer = 3.2f;
            if (_sr != null) _sr.color = new Color(1.0f, 0.45f, 0.40f, 1f);
            if (knockbackImpulse.sqrMagnitude > 0.001f)
                _lastHitDirection = knockbackImpulse.normalized;

            if (_rb != null)
            {
                _rb.linearVelocity = Vector2.zero;
                _rb.AddForce(knockbackImpulse, ForceMode2D.Impulse);
            }

            CombatVfxManager.SpawnDirectionalBloodBurst(transform.position, _lastHitDirection);
            SpawnBloodSplatter(transform.position);

            if (CurrentHealth <= 0f)
            {
                Die();
            }
            else if (_player != null)
            {
                CurrentState = ZombieState.Chase;
                _targetInvestigatePos = _player.transform.position;
                _stateTimer = 10f;
            }
        }

        private void Die()
        {
            CurrentState = ZombieState.Dead;
            GameEvents.RaiseZombieNeutralized(Archetype, transform.position);

            // Always leave persistent fallen corpse rotated along impact direction (with pocket loot ~50% of time or blueprint drop)
            bool dropBlueprint = Random.value < 0.18f;
            SpawnBloodSplatter(transform.position);
            SpawnFallenCorpse(dropBlueprint || Random.value < 0.50f, dropBlueprint);

            Destroy(gameObject);
        }

        private void SpawnBloodSplatter(Vector2 pos)
        {
            var go = new GameObject("BloodSplatter");
            CityGenerator.ParentToRuntimeRoot(go);
            go.transform.position = new Vector3(pos.x + Random.Range(-0.2f, 0.2f), pos.y + Random.Range(-0.2f, 0.2f), 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite(Random.value < 0.5f ? "Entities/decal_blood_1" : "Entities/decal_blood_2");
            sr.sortingLayerName = GameConstants.SortDecals;
            sr.sortingOrder = 2;
            Destroy(go, 180f);
        }

        private void SpawnFallenCorpse(bool withPocketLoot, bool includeBlueprintNote = false)
        {
            var go = new GameObject("FallenInfectedCorpse");
            CityGenerator.ParentToRuntimeRoot(go);
            go.transform.position = transform.position;
            float fallAngle = Mathf.Atan2(_lastHitDirection.y, _lastHitDirection.x) * Mathf.Rad2Deg + Random.Range(-18f, 18f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, fallAngle);

            string corpseSprite = Archetype == ZombieArchetype.ArmoredHazmat ? "Entities/corpse_hazmat"
                : Archetype == ZombieArchetype.Sprinter ? "Entities/corpse_sprinter"
                : "Entities/corpse_walker";

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite(corpseSprite);
            sr.sortingLayerName = GameConstants.SortDecals;
            sr.sortingOrder = 4;

            if (withPocketLoot)
            {
                go.layer = GameConstants.LayerInteractables;
                go.tag = "Container";

                var col = go.AddComponent<CircleCollider2D>();
                col.radius = 0.48f;
                col.isTrigger = true;

                var cont = go.AddComponent<WorldContainer>();
                cont.ContainerTitleUk = $"Тіло ({Archetype.ToUkrainian()})";

                if (Archetype == ZombieArchetype.ArmoredHazmat)
                {
                    cont.Items.Add(ItemInstance.Create("sterile_bandage", 1));
                    cont.Items.Add(ItemInstance.Create("antibiotics", 1));
                }
                else
                {
                    cont.Items.Add(ItemInstance.Create("dirty_rag", Random.Range(1, 3)));
                    if (Random.value < 0.38f) cont.Items.Add(ItemInstance.Create("painkillers", 1));
                    if (Random.value < 0.28f) cont.Items.Add(ItemInstance.Create("ammo_9mm", Random.Range(4, 9)));
                }

                if (includeBlueprintNote)
                {
                    string bpId = CraftingSystem.GetRandomBlueprintForZombie(_player != null ? _player.Inventory : null);
                    var bpItem = ItemInstance.Create("recipe_note", 1, bpId);
                    if (bpItem != null) cont.Items.Add(bpItem);
                }
            }
            Destroy(go, 240f);
        }

        private void PickNewWanderTarget()
        {
            _stateTimer = Random.Range(4.5f, 9f);
            Vector2 cur = transform.position;
            int myBuildingId = _grid != null ? _grid.GetBuildingIdAtWorld(cur) : -1;

            for (int i = 0; i < 12; i++)
            {
                float radius = myBuildingId >= 0 ? 3.4f : 5.2f;
                Vector2 cand = cur + Random.insideUnitCircle * radius;
                var cell = _grid?.GetCellAtWorld(cand);
                if (cell != null && cell.IsWalkableForPlayer && cell.BuildingId == myBuildingId && _grid.HasLineOfSight(cur, cand))
                {
                    _targetInvestigatePos = cand;
                    return;
                }
            }
            _targetInvestigatePos = cur;
        }

        private void UpdateZombieFootsteps(float fdt, Vector2 myPos, float moveSpd)
        {
            if (_player == null || AudioManager.Instance == null || moveSpd < 0.25f) return;

            float distToPlayer = Vector2.Distance(myPos, _player.transform.position);
            if (distToPlayer > 14.5f) return;

            _footstepTimer -= fdt * Mathf.Clamp(moveSpd / 2.2f, 0.55f, 2.2f);
            if (_footstepTimer > 0f) return;

            _footstepTimer = Archetype == ZombieArchetype.Sprinter ? 0.34f : 0.48f;
            SurfaceType surface = _grid != null ? _grid.GetSurfaceAtWorld(myPos) : SurfaceType.Grass;
            string clip = AcousticSystem.GetSurfaceStepSfx(surface);

            bool activePursuit = CurrentState == ZombieState.Chase || CurrentState == ZombieState.InvestigateSound || CurrentState == ZombieState.InvestigateLight;
            float vol = activePursuit
                ? (Archetype == ZombieArchetype.ArmoredHazmat ? 0.62f : Archetype == ZombieArchetype.Sprinter ? 0.56f : 0.48f)
                : 0.32f;
            if (surface == SurfaceType.BrokenGlass) vol = 0.85f;
            else if (surface == SurfaceType.Water) vol = 0.52f;

            AudioManager.Instance.PlayAtPosition(clip, myPos, vol, 14.5f, 0.12f);
        }

        private void UpdateGroanAmbience(float dt, bool visibleToPlayer)
        {
            if (AudioManager.Instance == null) return;
            if (_closeWarningCooldown > 0f) _closeWarningCooldown -= dt;
            if (_alertVocalCooldown > 0f) _alertVocalCooldown -= dt;

            Vector2 myPos = transform.position;
            float distToPlayer = _player != null ? Vector2.Distance(myPos, _player.transform.position) : 999f;
            bool pursuing = CurrentState == ZombieState.Chase || CurrentState == ZombieState.AttackPlayer;
            bool investigating = CurrentState == ZombieState.InvestigateSound || CurrentState == ZombieState.InvestigateLight;

            // Quiet, clear close-range warning when an unseen zombie sneaks right behind you
            if (!visibleToPlayer && (pursuing || investigating) && distToPlayer <= 4.2f && _closeWarningCooldown <= 0f)
            {
                _closeWarningCooldown = 9.0f;
                _groanTimer = Random.Range(6.0f, 10.5f);
                string warnKind = (Archetype == ZombieArchetype.Sprinter || distToPlayer <= 2.4f) ? "alert" : "groan";
                AudioManager.Instance.PlayZombieVocal(warnKind, myPos, Archetype, 0.38f, 13f, bypassGlobalThrottle: true);
                return;
            }

            // Cap timer gently when entering close chase without spamming
            if (pursuing && distToPlayer <= 6.5f && _groanTimer > 7.5f)
                _groanTimer = Random.Range(3.2f, 6.2f);

            _groanTimer -= dt;
            if (_groanTimer <= 0f)
            {
                if (pursuing && distToPlayer <= 7.0f)
                {
                    _groanTimer = Random.Range(6.5f, 11.5f);
                    AudioManager.Instance.PlayZombieVocal("groan", myPos, Archetype, 0.32f, 15f);
                }
                else if (pursuing)
                {
                    _groanTimer = Random.Range(8.5f, 14.5f);
                    AudioManager.Instance.PlayZombieVocal("groan", myPos, Archetype, 0.26f, 15f);
                }
                else if (investigating)
                {
                    _groanTimer = Random.Range(10.0f, 18.0f);
                    AudioManager.Instance.PlayZombieVocal("groan", myPos, Archetype, 0.24f, 13f);
                }
                else
                {
                    _groanTimer = Random.Range(15.0f, 28.0f);
                    AudioManager.Instance.PlayZombieVocal("groan", myPos, Archetype, 0.18f, 11f);
                }
            }
        }
    }
}
