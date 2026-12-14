using System.Collections;
using LastBlock.Acoustics;
using LastBlock.AI;
using LastBlock.Core;
using LastBlock.Inventory;
using LastBlock.World;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastBlock.Player
{
    /// <summary>
    /// Handles directional melee arcs, chokepoint quick-shoves, firearm ballistics, spread penalties, and reloading.
    /// </summary>
    public class PlayerCombat : MonoBehaviour
    {
        private PlayerController _player;
        private float _attackCooldown;
        private float _shoveCooldown;
        private bool _isReloading;
        private float _reloadTimer;

        private SpriteRenderer _muzzleFlashSr;
        private Light2D _muzzleLight;

        public bool IsReloading => _isReloading;
        public float ReloadProgressNormalized { get; private set; }
        public float CurrentSpreadDegrees { get; private set; } = 3f;
        private float _shotBloomSpread;

        public void Initialize(PlayerController player)
        {
            _player = player;

            var oldFx = transform.Find("MuzzleFlashFX");
            if (oldFx != null) Destroy(oldFx.gameObject);

            var mfGo = new GameObject("MuzzleFlashFX");
            mfGo.transform.SetParent(transform, false);
            mfGo.transform.localPosition = new Vector3(0.58f, 0.04f, 0f);
            _muzzleFlashSr = mfGo.AddComponent<SpriteRenderer>();
            _muzzleFlashSr.sprite = SpriteRegistry.GetSprite("Entities/fx_muzzle_flash", new Vector2(0.1f, 0.5f), 32f);
            _muzzleFlashSr.sortingLayerName = GameConstants.SortProjectiles;
            _muzzleFlashSr.sortingOrder = 30;
            _muzzleFlashSr.enabled = false;

            _muzzleLight = mfGo.AddComponent<Light2D>();
            _muzzleLight.lightType = Light2D.LightType.Point;
            _muzzleLight.color = new Color(1.0f, 0.78f, 0.35f, 1f);
            _muzzleLight.pointLightOuterRadius = 5.5f;
            _muzzleLight.intensity = 1.8f;
            _muzzleLight.enabled = false;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (_attackCooldown > 0f) _attackCooldown -= dt;
            if (_shoveCooldown > 0f) _shoveCooldown -= dt;
            if (_shotBloomSpread > 0f) _shotBloomSpread = Mathf.MoveTowards(_shotBloomSpread, 0f, dt * 18f);

            if (_player != null && _player.Health != null)
            {
                var activeEq = _player.Inventory?.GetActiveEquippedItem();
                float baseWep = (activeEq?.Definition != null && activeEq.Definition.Category == ItemCategory.RangedWeapon)
                    ? activeEq.Definition.BaseSpreadDegrees
                    : 2.5f;
                float moveSway = _player.IsMoving ? (_player.CurrentStance == MoveStance.Sprint ? 8.5f : 3.5f) : 0f;
                if (_player.CurrentStance == MoveStance.Crouch && !_player.IsMoving) moveSway = -1.2f;
                CurrentSpreadDegrees = Mathf.Clamp(baseWep + _player.Health.AimSpreadPenaltyDegrees + moveSway + _shotBloomSpread, 1.2f, 28f);
            }

            if (_isReloading)
            {
                var eq = _player.Inventory?.GetActiveEquippedItem();
                if (eq?.Definition == null || eq.Definition.Category != ItemCategory.RangedWeapon)
                {
                    _isReloading = false;
                    ReloadProgressNormalized = 0f;
                    return;
                }

                float speedMult = _player.Health != null ? _player.Health.ReloadSpeedMultiplier : 1f;
                float totalTime = Mathf.Max(0.4f, eq.Definition.ReloadTimeSec / Mathf.Max(0.35f, speedMult));
                _reloadTimer += dt;
                ReloadProgressNormalized = Mathf.Clamp01(_reloadTimer / totalTime);

                if (_reloadTimer >= totalTime)
                {
                    CompleteReload(eq);
                }
            }
        }

        public void TryPrimaryAttack()
        {
            if (_isReloading || _attackCooldown > 0f || _player == null || _player.Health.IsDead)
                return;

            var equipped = _player.Inventory?.GetActiveEquippedItem();
            if (equipped?.Definition != null && equipped.Definition.Category == ItemCategory.RangedWeapon)
            {
                FireRangedWeapon(equipped);
            }
            else
            {
                PerformMeleeSwing(equipped);
            }
        }

        public void TryStartReload()
        {
            if (_isReloading || _player?.Inventory == null) return;
            var eq = _player.Inventory.GetActiveEquippedItem();
            if (eq?.Definition == null || eq.Definition.Category != ItemCategory.RangedWeapon)
                return;

            if (eq.AmmoInMag >= eq.Definition.MagazineSize)
                return;

            if (_player.Inventory.CountAmmo(eq.Definition.RequiredAmmo) <= 0)
            {
                GameEvents.RaiseToast("Немає набоїв відповідного калібру в рюкзаку!", MoodleSeverity.Yellow);
                return;
            }

            _isReloading = true;
            _reloadTimer = 0f;
            ReloadProgressNormalized = 0f;

            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayAtPosition("reload_click", transform.position, 0.65f, 16f);
            if (AcousticSystem.Instance != null)
                AcousticSystem.Instance.EmitSound(transform.position, 5.5f, "Перезарядка зброї", true);
        }

        private void CompleteReload(ItemInstance weapon)
        {
            _isReloading = false;
            ReloadProgressNormalized = 0f;
            int needed = weapon.Definition.MagazineSize - weapon.AmmoInMag;
            int loaded = _player.Inventory.ConsumeAmmo(weapon.Definition.RequiredAmmo, needed);
            weapon.AmmoInMag += loaded;
            GameEvents.RaiseInventoryChanged();
        }

        private void FireRangedWeapon(ItemInstance weapon)
        {
            var def = weapon.Definition;
            if (weapon.HasBrokenDurability())
            {
                if (AudioManager.Instance != null) AudioManager.Instance.Play2D("dry_fire", 0.6f);
                GameEvents.RaiseToast("Зброя заклинила через знос! Відремонтуйте у меню Крафту.", MoodleSeverity.Red);
                _attackCooldown = 0.35f;
                return;
            }

            if (weapon.AmmoInMag <= 0)
            {
                if (AudioManager.Instance != null) AudioManager.Instance.Play2D("dry_fire", 0.65f);
                if (AcousticSystem.Instance != null) AcousticSystem.Instance.EmitSound(transform.position, 3.0f, "Осічка", true);
                _attackCooldown = 0.30f;
                TryStartReload();
                return;
            }

            weapon.AmmoInMag--;
            if (def.HasDurability) weapon.Durability = Mathf.Max(0f, weapon.Durability - 0.8f);
            _attackCooldown = def.CooldownSec;
            _player.Telemetry?.RecordShotFired();

            // Calculate total spread: weapon base + pain/arm trauma + movement sway + rapid-fire bloom
            float moveSway = _player.IsMoving ? (_player.CurrentStance == MoveStance.Sprint ? 8.5f : 3.5f) : 0f;
            if (_player.CurrentStance == MoveStance.Crouch && !_player.IsMoving) moveSway = -1.2f;
            float totalSpread = Mathf.Max(0.5f, def.BaseSpreadDegrees + _player.Health.AimSpreadPenaltyDegrees + moveSway + _shotBloomSpread);
            _shotBloomSpread = Mathf.Min(12f, _shotBloomSpread + (def.Id == "shotgun" ? 6.5f : def.Id == "rifle" ? 2.6f : 3.2f));

            Vector2 muzzleOrigin = (Vector2)transform.position + _player.AimDirection * 0.56f;
            float baseAngle = Mathf.Atan2(_player.AimDirection.y, _player.AimDirection.x) * Mathf.Rad2Deg;

            int pellets = Mathf.Max(1, def.PelletsPerShot);
            for (int i = 0; i < pellets; i++)
            {
                float jitter = Random.Range(-totalSpread * 0.5f, totalSpread * 0.5f);
                float rad = (baseAngle + jitter) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                Projectile2D.Spawn(muzzleOrigin, dir, 32f, def.Damage, def.KnockbackForce, def.RangeTiles, _player.WorldGrid);
            }

            bool isShotgun = def.Id == "shotgun";
            CombatVfxManager.SpawnShellCasing((Vector2)transform.position + _player.AimDirection * 0.18f, _player.AimDirection, isShotgun);
            float kick = isShotgun ? 0.24f : (def.Id == "rifle" ? 0.13f : 0.10f);
            TopDownCameraFollow.Instance?.AddRecoilKick(_player.AimDirection, kick);
            _player.TriggerBodyImpulse(-0.13f);

            string sfx = isShotgun ? "shotgun_shot" : def.Id == "rifle" ? "rifle_shot" : "pistol_shot";
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayAtPosition(sfx, muzzleOrigin, 0.92f, 45f);

            if (AcousticSystem.Instance != null)
                AcousticSystem.Instance.EmitSound(muzzleOrigin, def.NoiseRadiusTiles, $"Постріл ({def.NameUk})", true, 1.5f);

            StartCoroutine(FlashMuzzleRoutine());
            GameEvents.RaiseInventoryChanged();
        }

        private IEnumerator FlashMuzzleRoutine()
        {
            if (_muzzleFlashSr != null)
            {
                _muzzleFlashSr.transform.localScale = Vector3.one * Random.Range(0.85f, 1.25f);
                _muzzleFlashSr.enabled = true;
            }
            if (_muzzleLight != null) _muzzleLight.enabled = true;
            yield return new WaitForSeconds(0.055f);
            if (_muzzleFlashSr != null) _muzzleFlashSr.enabled = false;
            if (_muzzleLight != null) _muzzleLight.enabled = false;
        }

        private void PerformMeleeSwing(ItemInstance meleeWeapon)
        {
            bool hasWeapon = meleeWeapon?.Definition != null && meleeWeapon.Definition.Category == ItemCategory.MeleeWeapon && !meleeWeapon.HasBrokenDurability();

            float staminaCost = hasWeapon ? meleeWeapon.Definition.StaminaCost : 9f;
            if (!_player.Health.ConsumeStamina(staminaCost))
            {
                GameEvents.RaiseToast("Недостатньо витривалості для удару!", MoodleSeverity.Yellow);
                return;
            }

            float baseDmg = hasWeapon ? meleeWeapon.Definition.Damage : 11f;
            float dmg = baseDmg * _player.Health.MeleeDamageMultiplier;
            float range = hasWeapon ? meleeWeapon.Definition.RangeTiles : 1.15f;
            float knockback = hasWeapon ? meleeWeapon.Definition.KnockbackForce : 2.8f;
            float noise = hasWeapon ? meleeWeapon.Definition.NoiseRadiusTiles : 2.0f;
            _attackCooldown = hasWeapon ? meleeWeapon.Definition.CooldownSec : 0.48f;

            _player.Telemetry?.RecordMeleeStrike();
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayAtPosition("melee_swing", transform.position, 0.65f, 14f);

            Vector2 origin = transform.position;
            Vector2 aim = _player.AimDirection;
            bool hitAnything = false;

            Color arcTint = hasWeapon && (meleeWeapon.ItemId == "axe" || meleeWeapon.ItemId == "stone_axe")
                ? new Color(1.0f, 0.88f, 0.82f, 0.92f)
                : new Color(0.88f, 0.94f, 1.0f, 0.88f);
            CombatVfxManager.SpawnMeleeSlash(origin, aim, range, arcTint, false);
            _player.TriggerBodyImpulse(0.16f);
            if (!hasWeapon)
                _player.TriggerUnarmedAttackVisual(0.28f);

            // Detect Zombies, Doors/Windows, and Choppable Pine Trees in forward melee arc
            Collider2D[] hits = Physics2D.OverlapCircleAll(origin + aim * (range * 0.45f), range * 0.78f);
            bool choppedTreeThisSwing = false;
            for (int i = 0; i < hits.Length; i++)
            {
                var col = hits[i];
                var zombie = col.GetComponent<ZombieAI>();
                if (zombie != null && !zombie.IsDead)
                {
                    Vector2 toZ = (Vector2)zombie.transform.position - origin;
                    if (Vector2.Angle(aim, toZ) <= 55f || toZ.magnitude < 0.75f)
                    {
                        zombie.TakeDamage(dmg, aim * knockback, false);
                        hitAnything = true;
                    }
                }
                else
                {
                    var portal = col.GetComponent<DoorAndWindowInteractable>();
                    if (portal != null && Vector2.Distance(origin, portal.transform.position) <= 1.45f)
                    {
                        portal.ApplyBashDamage(dmg * 0.75f, false);
                        hitAnything = true;
                        continue;
                    }

                    if (!choppedTreeThisSwing && hasWeapon && (meleeWeapon.ItemId == "axe" || meleeWeapon.ItemId == "stone_axe"))
                    {
                        var tree = col.GetComponent<ChoppableTree>();
                        if (tree != null && !tree.IsChopped && Vector2.Distance(origin, tree.transform.position) <= 1.65f)
                        {
                            if (tree.ReceiveMeleeAxeHit(_player.Inventory, meleeWeapon))
                            {
                                choppedTreeThisSwing = true;
                            }
                        }
                    }
                }
            }

            if (hitAnything)
            {
                if (hasWeapon && meleeWeapon.Definition.HasDurability)
                {
                    meleeWeapon.Durability = Mathf.Max(0f, meleeWeapon.Durability - 1.5f);
                    GameEvents.RaiseInventoryChanged();
                }
                if (AudioManager.Instance != null)
                    AudioManager.Instance.PlayAtPosition("melee_hit", origin + aim * 0.6f, 0.75f, 18f);
                TopDownCameraFollow.Instance?.AddTrauma(0.22f);
                if (AcousticSystem.Instance != null)
                    AcousticSystem.Instance.EmitSound(origin, noise * 1.35f, "Удар ближнього бою", true);
            }
            else if (choppedTreeThisSwing)
            {
                TopDownCameraFollow.Instance?.AddTrauma(0.12f);
            }
            else
            {
                if (AcousticSystem.Instance != null)
                    AcousticSystem.Instance.EmitSound(origin, noise * 0.6f, "Помах зброї", true);
            }
        }

        /// <summary>
        /// Tactical chokepoint shove [V]: pushes zombies out of narrow 1-tile doorways, interrupts wind-ups, and breaks grabs!
        /// </summary>
        public void TryQuickShove()
        {
            if (_shoveCooldown > 0f || _player == null || _player.Health.IsDead) return;

            bool breakingGrab = _player.IsGrabbedByZombie;
            if (!breakingGrab && !_player.Health.ConsumeStamina(12f)) return;
            if (breakingGrab)
            {
                _player.Health.ConsumeStamina(Mathf.Min(8f, _player.Health.Stamina));
                _player.BreakZombieGrab();
            }

            _shoveCooldown = 0.85f;
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayAtPosition("melee_swing", transform.position, 0.6f, 12f);

            Vector2 origin = transform.position;
            Vector2 aim = _player.AimDirection;
            CombatVfxManager.SpawnMeleeSlash(origin, aim, 1.05f, new Color(0.95f, 0.78f, 0.45f, 0.75f), true);
            _player.TriggerBodyImpulse(0.14f);
            _player.TriggerUnarmedAttackVisual(0.25f);
            Collider2D[] hits = Physics2D.OverlapCircleAll(origin + aim * 0.55f, 1.05f, 1 << GameConstants.LayerInfected);
            for (int i = 0; i < hits.Length; i++)
            {
                var z = hits[i].GetComponent<ZombieAI>();
                if (z != null && !z.IsDead)
                {
                    z.TakeDamage(5f, aim * 6.8f, false, isShove: true);
                }
            }
            if (AcousticSystem.Instance != null)
                AcousticSystem.Instance.EmitSound(origin, 3.2f, "Відштовхування", true);
        }
    }

    internal static class ItemDurabilityExtensions
    {
        public static bool HasBrokenDurability(this ItemInstance item)
        {
            return item?.Definition != null && item.Definition.HasDurability && item.Durability <= 0.05f;
        }
    }
}
