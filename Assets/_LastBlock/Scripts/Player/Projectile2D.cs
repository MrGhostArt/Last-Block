using LastBlock.AI;
using LastBlock.Core;
using LastBlock.World;
using UnityEngine;

namespace LastBlock.Player
{
    /// <summary>
    /// High-velocity ballistic bullet/pellet with luminous tracer trail, wall ricochet sparks,
    /// range falloff, window shattering, and directional zombie impact.
    /// </summary>
    public class Projectile2D : MonoBehaviour
    {
        private static Material _sharedTrailMat;

        private Vector2 _velocity;
        private float _damage;
        private float _knockback;
        private float _maxDistance;
        private float _traveled;
        private WorldGrid _grid;

        public static void Spawn(
            Vector2 origin,
            Vector2 direction,
            float speed,
            float damage,
            float knockback,
            float rangeTiles,
            WorldGrid grid)
        {
            var go = new GameObject("BallisticProjectile");
            CityGenerator.ParentToRuntimeRoot(go);
            go.transform.position = new Vector3(origin.x, origin.y, 0f);
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            go.transform.rotation = Quaternion.Euler(0f, 0f, angle);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite("Entities/fx_bullet", new Vector2(0.75f, 0.5f), 32f);
            sr.sortingLayerName = GameConstants.SortProjectiles;
            sr.sortingOrder = 24;

            // Crisp glowing ballistic tracer streak
            var trail = go.AddComponent<TrailRenderer>();
            if (_sharedTrailMat == null)
            {
                var sh = Shader.Find("Sprites/Default");
                if (sh == null) sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                _sharedTrailMat = new Material(sh);
            }
            trail.sharedMaterial = _sharedTrailMat;
            trail.sortingLayerName = GameConstants.SortProjectiles;
            trail.sortingOrder = 20;
            trail.time = 0.055f;
            trail.startWidth = 0.065f;
            trail.endWidth = 0.005f;
            trail.minVertexDistance = 0.08f;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.startColor = new Color(1.0f, 0.90f, 0.52f, 0.88f);
            trail.endColor = new Color(1.0f, 0.55f, 0.18f, 0.0f);

            var proj = go.AddComponent<Projectile2D>();
            proj._velocity = direction.normalized * speed;
            proj._damage = damage;
            proj._knockback = knockback;
            proj._maxDistance = rangeTiles;
            proj._grid = grid;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            Vector2 cur = transform.position;
            Vector2 step = _velocity * dt;
            float stepDist = step.magnitude;
            if (stepDist <= 0.0001f) return;

            Vector2 dir = step / stepDist;

            // Raycast against Infected and Solid Obstacles
            int mask = (1 << GameConstants.LayerInfected) | (1 << GameConstants.LayerObstacles);
            RaycastHit2D hit = Physics2D.CircleCast(cur, 0.09f, dir, stepDist, mask);
            if (hit.collider != null)
            {
                var zombie = hit.collider.GetComponent<ZombieAI>();
                if (zombie != null && !zombie.IsDead)
                {
                    float rangeFalloff = Mathf.Lerp(1.0f, 0.72f, _traveled / Mathf.Max(1f, _maxDistance));
                    zombie.TakeDamage(_damage * rangeFalloff, dir * _knockback, true);
                    if (AudioManager.Instance != null)
                        AudioManager.Instance.PlayAtPosition("melee_hit", hit.point, 0.55f, 20f);
                    Destroy(gameObject);
                    return;
                }

                var portal = hit.collider.GetComponent<DoorAndWindowInteractable>();
                if (portal != null)
                {
                    if (portal.IsWindow && !portal.IsGlassBroken)
                    {
                        portal.SmashWindowGlass();
                        TopDownCameraFollow.Instance?.AddTrauma(0.24f);
                        // Bullet pierces shattered window pane!
                    }
                    else
                    {
                        portal.ApplyBashDamage(_damage * 0.6f, false);
                        CombatVfxManager.SpawnWallImpactSparks(hit.point, dir);
                        Destroy(gameObject);
                        return;
                    }
                }
                else
                {
                    CombatVfxManager.SpawnWallImpactSparks(hit.point, dir);
                    Destroy(gameObject);
                    return;
                }
            }

            Vector2 next = cur + step;
            var cell = _grid?.GetCellAtWorld(next);
            if (cell != null && cell.IsWall)
            {
                CombatVfxManager.SpawnWallImpactSparks(cur + dir * (stepDist * 0.6f), dir);
                Destroy(gameObject);
                return;
            }

            // Intact window panes (LowObstacles layer) shatter when a bullet passes through them
            if (cell != null && cell.Portal != null && cell.Portal.IsWindow && !cell.Portal.IsGlassBroken)
            {
                cell.Portal.SmashWindowGlass();
                TopDownCameraFollow.Instance?.AddTrauma(0.24f);
                _damage *= 0.8f;
            }
            else if (cell != null && cell.Portal != null && cell.Portal.BarricadeTier > 0)
            {
                cell.Portal.ApplyBashDamage(_damage * 0.5f, false);
                CombatVfxManager.SpawnWallImpactSparks(next, dir);
                Destroy(gameObject);
                return;
            }

            transform.position = new Vector3(next.x, next.y, 0f);
            _traveled += stepDist;
            if (_traveled >= _maxDistance)
            {
                Destroy(gameObject);
            }
        }
    }
}
