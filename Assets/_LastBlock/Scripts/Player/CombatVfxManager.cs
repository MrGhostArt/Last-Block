using System.Collections.Generic;
using LastBlock.Core;
using LastBlock.World;
using UnityEngine;

namespace LastBlock.Player
{
    /// <summary>
    /// Lightweight pooled/ephemeral 2D combat VFX manager:
    /// melee slash arcs, spinning ejected brass/shotgun casings, wall ricochet sparks, and directional blood sprays.
    /// </summary>
    public class CombatVfxManager : MonoBehaviour
    {
        public static CombatVfxManager Instance { get; private set; }

        private class TransientVfx
        {
            public Transform Tr;
            public SpriteRenderer Sr;
            public Vector2 Velocity;
            public float AngularVelocity;
            public float Damping;
            public float Elapsed;
            public float Lifetime;
            public Vector3 StartScale;
            public Vector3 EndScale;
            public Color StartColor;
            public bool PersistAsDecal;
        }

        private readonly List<TransientVfx> _active = new List<TransientVfx>();

        public static CombatVfxManager EnsureInstance()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("CombatVfxManager");
            if (GameManager.Instance != null)
                go.transform.SetParent(GameManager.Instance.transform, false);
            Instance = go.AddComponent<CombatVfxManager>();
            return Instance;
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        public static void SpawnMeleeSlash(Vector2 origin, Vector2 aimDir, float rangeTiles, Color tint, bool isShove = false)
        {
            var mgr = EnsureInstance();
            var go = new GameObject("MeleeSlashArcVFX");
            CityGenerator.ParentToRuntimeRoot(go);

            float baseAngle = Mathf.Atan2(aimDir.y, aimDir.x) * Mathf.Rad2Deg;
            float startTilt = isShove ? 0f : Random.Range(-16f, 16f);
            go.transform.position = new Vector3(origin.x + aimDir.x * 0.24f, origin.y + aimDir.y * 0.24f, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, baseAngle + startTilt);

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite("Entities/fx_slash_arc", new Vector2(0.25f, 0.5f), 42f);
            sr.sortingLayerName = GameConstants.SortProjectiles;
            sr.sortingOrder = 26;
            sr.color = tint;

            float scaleFactor = Mathf.Clamp(rangeTiles * 0.85f, 0.75f, 1.45f);
            mgr._active.Add(new TransientVfx
            {
                Tr = go.transform,
                Sr = sr,
                Velocity = aimDir * (isShove ? 2.4f : 1.1f),
                AngularVelocity = isShove ? 0f : (Random.value < 0.5f ? -210f : 210f),
                Damping = 6f,
                Lifetime = isShove ? 0.14f : 0.15f,
                StartScale = new Vector3(scaleFactor * 0.72f, scaleFactor * 0.85f, 1f),
                EndScale = new Vector3(scaleFactor * 1.18f, scaleFactor * 1.12f, 1f),
                StartColor = tint
            });
        }

        public static void SpawnGuardDeflectVfx(Vector2 playerPos, Vector2 towardAttacker)
        {
            var mgr = EnsureInstance();
            if (towardAttacker.sqrMagnitude < 0.001f) towardAttacker = Vector2.right;
            towardAttacker.Normalize();

            SpawnMeleeSlash(playerPos + towardAttacker * 0.12f, towardAttacker, 0.82f, new Color(0.96f, 0.84f, 0.42f, 0.85f), true);

            Vector2 impactPos = playerPos + towardAttacker * 0.36f;
            float baseAng = Mathf.Atan2(towardAttacker.y, towardAttacker.x) * Mathf.Rad2Deg;
            for (int i = 0; i < 3; i++)
            {
                var go = new GameObject("GuardSparkVFX");
                CityGenerator.ParentToRuntimeRoot(go);
                go.transform.position = new Vector3(impactPos.x, impactPos.y, 0f);
                float a = (baseAng + Random.Range(-70f, 70f)) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = SpriteRegistry.GetSprite("Entities/fx_spark", new Vector2(0.5f, 0.5f), 36f);
                sr.sortingLayerName = GameConstants.SortProjectiles;
                sr.sortingOrder = 32;
                Color col = i == 0 ? Color.white : new Color(0.98f, 0.80f, 0.34f, 0.95f);
                sr.color = col;

                mgr._active.Add(new TransientVfx
                {
                    Tr = go.transform,
                    Sr = sr,
                    Velocity = dir * Random.Range(2.0f, 4.5f),
                    AngularVelocity = Random.Range(-280f, 280f),
                    Damping = 10f,
                    Lifetime = Random.Range(0.08f, 0.14f),
                    StartScale = Vector3.one * 0.75f,
                    EndScale = Vector3.one * 0.15f,
                    StartColor = col
                });
            }
        }

        public static void SpawnShellCasing(Vector2 weaponPos, Vector2 aimDir, bool isShotgunShell)
        {
            var mgr = EnsureInstance();
            if (mgr._active.Count > 80) return;

            var go = new GameObject(isShotgunShell ? "ShotgunHull" : "BrassCasing");
            CityGenerator.ParentToRuntimeRoot(go);

            // Eject to the right-rear of the firearm receiver
            Vector2 rightPerp = new Vector2(aimDir.y, -aimDir.x);
            Vector2 ejectDir = (rightPerp * Random.Range(0.75f, 1.15f) - aimDir * Random.Range(0.15f, 0.45f)).normalized;
            go.transform.position = new Vector3(weaponPos.x, weaponPos.y, 0f);
            go.transform.rotation = Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite(isShotgunShell ? "Entities/fx_shell_red" : "Entities/fx_shell_brass", new Vector2(0.5f, 0.5f), 28f);
            sr.sortingLayerName = GameConstants.SortDecals;
            sr.sortingOrder = 6;

            mgr._active.Add(new TransientVfx
            {
                Tr = go.transform,
                Sr = sr,
                Velocity = ejectDir * Random.Range(2.4f, 4.1f),
                AngularVelocity = Random.Range(-720f, 720f),
                Damping = 8.5f,
                Lifetime = 0.42f,
                StartScale = Vector3.one,
                EndScale = Vector3.one,
                StartColor = Color.white,
                PersistAsDecal = true
            });
        }

        public static void SpawnWallImpactSparks(Vector2 hitPoint, Vector2 incomingDir)
        {
            var mgr = EnsureInstance();
            Vector2 reflect = -incomingDir;
            float baseAng = Mathf.Atan2(reflect.y, reflect.x) * Mathf.Rad2Deg;

            for (int i = 0; i < 4; i++)
            {
                var go = new GameObject("ImpactSpark");
                CityGenerator.ParentToRuntimeRoot(go);
                go.transform.position = new Vector3(hitPoint.x, hitPoint.y, 0f);
                float a = (baseAng + Random.Range(-52f, 52f)) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = SpriteRegistry.GetSprite("Entities/fx_spark", new Vector2(0.5f, 0.5f), 36f);
                sr.sortingLayerName = GameConstants.SortProjectiles;
                sr.sortingOrder = 32;
                Color col = i == 0 ? Color.white : new Color(1.0f, 0.82f, 0.36f, 1f);
                sr.color = col;

                mgr._active.Add(new TransientVfx
                {
                    Tr = go.transform,
                    Sr = sr,
                    Velocity = dir * Random.Range(2.5f, 6.2f),
                    AngularVelocity = Random.Range(-360f, 360f),
                    Damping = 10f,
                    Lifetime = Random.Range(0.08f, 0.16f),
                    StartScale = Vector3.one * Random.Range(0.65f, 1.05f),
                    EndScale = Vector3.one * 0.15f,
                    StartColor = col
                });
            }
        }

        public static void SpawnDirectionalBloodBurst(Vector2 hitPos, Vector2 hitDir)
        {
            var mgr = EnsureInstance();
            if (hitDir.sqrMagnitude < 0.001f) hitDir = Vector2.right;
            hitDir.Normalize();
            float baseAng = Mathf.Atan2(hitDir.y, hitDir.x) * Mathf.Rad2Deg;

            // Directional blood cone decal on floor behind target
            var decalGo = new GameObject("DirectionalBloodSpray");
            CityGenerator.ParentToRuntimeRoot(decalGo);
            decalGo.transform.position = new Vector3(hitPos.x + hitDir.x * 0.22f, hitPos.y + hitDir.y * 0.22f, 0f);
            decalGo.transform.rotation = Quaternion.Euler(0f, 0f, baseAng + Random.Range(-14f, 14f));
            var dSr = decalGo.AddComponent<SpriteRenderer>();
            dSr.sprite = SpriteRegistry.GetSprite("Entities/decal_blood_3");
            dSr.sortingLayerName = GameConstants.SortDecals;
            dSr.sortingOrder = 3;
            Destroy(decalGo, 180f);

            // Airborne blood droplets
            for (int i = 0; i < 5; i++)
            {
                var go = new GameObject("BloodDropletVFX");
                CityGenerator.ParentToRuntimeRoot(go);
                go.transform.position = new Vector3(hitPos.x, hitPos.y, 0f);
                float a = (baseAng + Random.Range(-38f, 38f)) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));

                var sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = SpriteRegistry.WhitePixel;
                sr.sortingLayerName = GameConstants.SortProjectiles;
                sr.sortingOrder = 22;
                Color col = i % 2 == 0 ? new Color(0.72f, 0.12f, 0.10f, 0.95f) : new Color(0.45f, 0.07f, 0.06f, 0.92f);
                sr.color = col;

                float sz = Random.Range(0.08f, 0.15f);
                mgr._active.Add(new TransientVfx
                {
                    Tr = go.transform,
                    Sr = sr,
                    Velocity = dir * Random.Range(2.2f, 5.8f),
                    AngularVelocity = Random.Range(-180f, 180f),
                    Damping = 9f,
                    Lifetime = Random.Range(0.14f, 0.26f),
                    StartScale = new Vector3(sz, sz, 1f),
                    EndScale = new Vector3(sz * 0.35f, sz * 0.35f, 1f),
                    StartColor = col
                });
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            for (int i = _active.Count - 1; i >= 0; i--)
            {
                var fx = _active[i];
                if (fx.Tr == null)
                {
                    _active.RemoveAt(i);
                    continue;
                }

                fx.Elapsed += dt;
                float t = Mathf.Clamp01(fx.Elapsed / Mathf.Max(0.01f, fx.Lifetime));

                fx.Tr.position += (Vector3)(fx.Velocity * dt);
                fx.Velocity = Vector2.MoveTowards(fx.Velocity, Vector2.zero, fx.Velocity.magnitude * fx.Damping * dt);
                if (Mathf.Abs(fx.AngularVelocity) > 0.1f)
                {
                    fx.Tr.Rotate(0f, 0f, fx.AngularVelocity * dt);
                    fx.AngularVelocity = Mathf.Lerp(fx.AngularVelocity, 0f, dt * fx.Damping);
                }

                fx.Tr.localScale = Vector3.Lerp(fx.StartScale, fx.EndScale, t);

                if (!fx.PersistAsDecal && fx.Sr != null)
                {
                    Color c = fx.StartColor;
                    c.a = fx.StartColor.a * (1f - t * t);
                    fx.Sr.color = c;
                }

                if (t >= 1f)
                {
                    if (fx.PersistAsDecal)
                    {
                        if (fx.Sr != null) fx.Sr.color = new Color(0.82f, 0.80f, 0.74f, 0.78f);
                        Destroy(fx.Tr.gameObject, 75f);
                    }
                    else
                    {
                        Destroy(fx.Tr.gameObject);
                    }
                    _active.RemoveAt(i);
                }
            }
        }
    }
}
