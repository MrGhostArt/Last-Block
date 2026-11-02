using LastBlock.Acoustics;
using LastBlock.AI;
using LastBlock.Core;
using LastBlock.Inventory;
using LastBlock.Player;
using UnityEngine;

namespace LastBlock.World
{
    /// <summary>
    /// Physical item dropped onto the ground — allows stashing supplies inside player bases!
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer), typeof(CircleCollider2D))]
    public class GroundLootDrop : MonoBehaviour
    {
        public ItemInstance Item;

        public static GroundLootDrop Spawn(Vector2 worldPos, ItemInstance item)
        {
            if (item == null || item.Definition == null) return null;

            var go = new GameObject($"GroundItem_{item.ItemId}");
            Vector2 jitter = Random.insideUnitCircle * 0.22f;
            go.transform.position = new Vector3(worldPos.x + jitter.x, worldPos.y + jitter.y, 0f);
            go.layer = GameConstants.LayerInteractables;

            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = item.Definition.GetIcon();
            sr.sortingLayerName = GameConstants.SortEntities;
            go.transform.localScale = new Vector3(0.68f, 0.68f, 1f);

            var ys = go.AddComponent<YSortRenderer>();
            ys.SortingOffset = -8;
            ys.IsStaticProp = true;

            var col = go.AddComponent<CircleCollider2D>();
            col.radius = 0.45f;
            col.isTrigger = true;

            var drop = go.AddComponent<GroundLootDrop>();
            drop.Item = item.Clone();
            return drop;
        }

        public string GetPromptUk()
        {
            if (Item?.Definition == null) return string.Empty;
            return $"[E] Підібрати: {Item.Definition.NameUk} x{Item.Quantity}";
        }

        public void Pickup(InventorySystem inv)
        {
            if (Item == null || inv == null) return;
            if (inv.TryAddItem(Item))
            {
                AudioManager.Instance?.PlayUi("bandage_wrap", 0.4f);
                Destroy(gameObject);
            }
        }
    }

    /// <summary>
    /// Interactive Bed in houses/cabins allowing tactical 4-hour rest to recover Energy and advance healing!
    /// </summary>
    public class BedRestInteractable : MonoBehaviour
    {
        public string GetPromptUk() => "[E] Ліжко: Відпочити 3 години (Відновлення енергії)";

        public void TrySleep(PlayerController player)
        {
            if (player == null || player.Health == null) return;

            // Block sleep if zombies are actively nearby
            Collider2D[] threats = Physics2D.OverlapCircleAll(transform.position, 8.5f, 1 << GameConstants.LayerInfected);
            for (int i = 0; i < threats.Length; i++)
            {
                var z = threats[i].GetComponent<ZombieAI>();
                if (z != null && !z.IsDead)
                {
                    GameEvents.RaiseToast("Небезпечно спати! Поруч чути заражених!", MoodleSeverity.Red);
                    return;
                }
            }

            if (player.Health.TotalBleedRateMlPerSec > 0.1f)
            {
                GameEvents.RaiseToast("Спочатку зупиніть відкриту кровотечу перед сном!", MoodleSeverity.Red);
                return;
            }

            player.Health.ConsumeNutrition(-14f, -18f, 65f, 8f, false);
            GameManager.Instance?.AdvanceClockByHours(3.0f);
            AudioManager.Instance?.Play2D("bandage_wrap", 0.45f, 0.8f);
            GameEvents.RaiseToast("Ви перепочили 3 години. Сили відновлено.", MoodleSeverity.Green);
        }
    }

    /// <summary>
    /// Thrown acoustic decoy pebble/can [G]: lures infected away from chokepoints using sound propagation!
    /// </summary>
    public class AcousticDecoyProjectile : MonoBehaviour
    {
        private Vector2 _start;
        private Vector2 _target;
        private float _duration;
        private float _elapsed;

        public static void Throw(Vector2 start, Vector2 target, WorldGrid grid)
        {
            Vector2 dir = target - start;
            float dist = Mathf.Clamp(dir.magnitude, 1.5f, 9.0f);
            Vector2 norm = dir.sqrMagnitude > 0.001f ? dir.normalized : Vector2.right;

            // Stop short if hitting wall
            float maxClearDist = dist;
            if (grid != null)
            {
                for (float d = 0.5f; d <= dist; d += 0.35f)
                {
                    var cell = grid.GetCellAtWorld(start + norm * d);
                    if (cell != null && cell.IsWall)
                    {
                        maxClearDist = Mathf.Max(0.4f, d - 0.4f);
                        break;
                    }
                }
            }

            Vector2 finalTarget = start + norm * maxClearDist;
            var go = new GameObject("AcousticDecoyCan");
            go.transform.position = new Vector3(start.x, start.y, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite("Icons/icon_canned_food");
            sr.sortingLayerName = GameConstants.SortProjectiles;
            sr.sortingOrder = 25;
            go.transform.localScale = new Vector3(0.42f, 0.42f, 1f);

            var decoy = go.AddComponent<AcousticDecoyProjectile>();
            decoy._start = start;
            decoy._target = finalTarget;
            decoy._duration = Mathf.Clamp(maxClearDist * 0.065f, 0.18f, 0.55f);
        }

        private void Update()
        {
            _elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(_elapsed / _duration);
            Vector2 groundPos = Vector2.Lerp(_start, _target, t);
            float arcHeight = Mathf.Sin(t * Mathf.PI) * 0.65f;
            transform.position = new Vector3(groundPos.x, groundPos.y + arcHeight, 0f);
            transform.Rotate(0f, 0f, Time.deltaTime * 520f);

            if (t >= 1f)
            {
                AudioManager.Instance?.PlayAtPosition("reload_click", _target, 0.82f, 26f, 0.15f);
                AcousticSystem.Instance?.EmitSound(_target, 17.5f, "Шумова приманка", true, 1.2f);
                Destroy(gameObject);
            }
        }
    }
}
