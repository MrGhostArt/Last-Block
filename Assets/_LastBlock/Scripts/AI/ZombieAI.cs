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
        private Rigidbody2D _rb;

        private readonly List<Vector2> _waypoints = new List<Vector2>();
        private int _waypointIndex;
        private Vector2 _targetInvestigatePos;
        private Vector2 _lastHitDirection = Vector2.right;
        private float _repathTimer;
        private float _attackCooldown;
        private float _groanTimer;
        private float _staggerTimer;
        private float _hitFlashTimer;
        private float _hpBarVisibleTimer;
        private float _stridePhase;
        private float _stateTimer;

        public bool IsDead => CurrentState == ZombieState.Dead;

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
            _groanTimer = Random.Range(3f, 11f);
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
                    if (CurrentState != ZombieState.InvestigateSound && AudioManager.Instance != null && dist < 18f)
                        AudioManager.Instance.PlayAtPosition("zombie_alert", transform.position, 0.50f, 18f);

                    CurrentState = ZombieState.InvestigateSound;
                    _stateTimer = 10f;
                    _repathTimer = 0f;
                }
            }
        }

        /// <summary>
        /// Direct alert trigger used by Adaptive AI Director for migrating hordes.
        /// </summary>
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
            UpdatePerceptionAndState(dt);
            UpdateGroanAmbience(dt);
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
                if (CurrentState != ZombieState.Chase && AudioManager.Instance != null)
                    AudioManager.Instance.PlayAtPosition("zombie_alert", myPos, 0.65f, 20f);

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

                // Melee bite/claw attack on player
                if (distToPlayer <= 0.98f && (_grid == null || _grid.HasLineOfSight(myPos, playerPos)))
                {
                    TryAttackPlayer();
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
            Vector2 myPos = _rb.position;

            // Check if blocked by an adjacent closed Door or Barricaded Window!
            DoorAndWindowInteractable blockingPortal = FindBlockingPortalAhead(myPos);
            if (blockingPortal != null && !blockingPortal.CanPlayerPassThrough)
            {
                _rb.linearVelocity = Vector2.zero;

                // Calm wandering zombies stay inside their room instead of destroying level barricades unprovoked!
                if (CurrentState == ZombieState.Wander || CurrentState == ZombieState.Idle)
                {
                    PickNewWanderTarget();
                    _repathTimer = 0f;
                    return;
                }

                if (_attackCooldown <= 0f)
                {
                    _attackCooldown = 1.15f;
                    blockingPortal.ApplyBashDamage(AttackDamage * 1.2f, true);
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

                float moveSpd = MoveSpeed * speedMult;
                _rb.linearVelocity = dir * moveSpd;
                _stridePhase += fdt * moveSpd * (Archetype == ZombieArchetype.Sprinter ? 5.8f : 4.2f);
                float gaitSway = Archetype == ZombieArchetype.Sprinter
                    ? Mathf.Sin(_stridePhase) * 9.5f
                    : Mathf.Sin(_stridePhase) * 6.5f + Mathf.Cos(_stridePhase * 0.5f) * 3.0f;
                float angle = Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + gaitSway;
                transform.rotation = Quaternion.Lerp(transform.rotation, Quaternion.Euler(0f, 0f, angle), fdt * 11f);
            }
            else
            {
                _rb.linearVelocity = Vector2.zero;
            }
        }

        private DoorAndWindowInteractable FindBlockingPortalAhead(Vector2 myPos)
        {
            if (_grid == null) return null;
            Vector2 ahead = myPos + (Vector2)transform.right * 0.68f;
            var cell = _grid.GetCellAtWorld(ahead);
            return cell?.Portal;
        }

        private void TryAttackPlayer()
        {
            if (_attackCooldown > 0f || _player?.Health == null) return;
            _attackCooldown = Archetype == ZombieArchetype.Sprinter ? 0.85f : 1.20f;

            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayAtPosition("zombie_attack", transform.position, 0.78f, 18f);

            BodyZone zone = _player.Health.PickRandomCombatZone();
            float roll = Random.value;
            WoundType wType = roll < 0.45f ? WoundType.Scratch
                : roll < 0.82f ? WoundType.Laceration
                : WoundType.DeepWound;

            bool canFracture = Archetype == ZombieArchetype.ArmoredHazmat && roll > 0.65f;
            _player.Health.ApplyAnatomicalDamage(zone, AttackDamage, wType, canFracture);
            TopDownCameraFollow.Instance?.AddTrauma(0.38f);
            GameManager.Instance?.PostProcessing?.TriggerShockPulse(0.65f);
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

        public void TakeDamage(float damage, Vector2 knockbackImpulse, bool isGunshot)
        {
            if (IsDead) return;

            if (Archetype == ZombieArchetype.ArmoredHazmat && !isGunshot)
                damage *= 0.75f; // Hazmat suit resists light melee slashes

            CurrentHealth -= damage;
            _staggerTimer = 0.18f;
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

            // Always leave persistent fallen corpse rotated along impact direction (with pocket loot ~50% of time)
            SpawnBloodSplatter(transform.position);
            SpawnFallenCorpse(Random.value < 0.50f);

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

        private void SpawnFallenCorpse(bool withPocketLoot)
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

        private void UpdateGroanAmbience(float dt)
        {
            _groanTimer -= dt;
            if (_groanTimer <= 0f)
            {
                _groanTimer = Random.Range(7f, 16f);
                if (AudioManager.Instance != null)
                    AudioManager.Instance.PlayAtPosition("zombie_groan", transform.position, 0.38f, 14f);
            }
        }
    }
}
