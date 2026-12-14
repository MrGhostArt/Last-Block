using System.Collections;
using LastBlock.Acoustics;
using LastBlock.Core;
using LastBlock.Inventory;
using LastBlock.Player;
using UnityEngine;

namespace LastBlock.World
{
    /// <summary>
    /// Allows pine trees (prop_tree_pine) to be chopped down using either a Fire Axe or an Improvised Stone Axe
    /// (via [E] interaction or direct melee axe swings), leaving a walkable tree stump and yielding wood planks & branches.
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer))]
    public class ChoppableTree : MonoBehaviour
    {
        public bool IsChopped;
        public float TreeHealth = 90f;

        private WorldGrid _grid;
        private SpriteRenderer _sr;
        private BoxCollider2D _col;
        private Vector3 _baseLocalPos;
        private bool _basePosCaptured;
        private float _nextChopTime;

        public void BindGrid(WorldGrid grid)
        {
            _grid = grid;
            EnsureRefs();
        }

        private void Awake()
        {
            EnsureRefs();
        }

        private void EnsureRefs()
        {
            if (_sr == null) _sr = GetComponent<SpriteRenderer>();
            if (_col == null) _col = GetComponent<BoxCollider2D>();
            if (!_basePosCaptured)
            {
                _baseLocalPos = transform.localPosition;
                _basePosCaptured = true;
            }
        }

        public string GetPromptUk(InventorySystem inv)
        {
            if (IsChopped) return string.Empty;
            bool hasAxe = CraftingSystem.HasAnyWorkingTool(inv, "axe|stone_axe", out var axeTool);
            if (hasAxe && axeTool?.Definition != null)
            {
                int pct = Mathf.Clamp(Mathf.CeilToInt((TreeHealth / 90f) * 100f), 5, 100);
                return $"[E] Рубати дерево ({axeTool.Definition.NameUk}) — {pct}%";
            }
            return "Сосна (потрібна Пожежна або Імпровізована сокира)";
        }

        public bool TryChopStep(PlayerController player)
        {
            if (IsChopped || player == null || player.Inventory == null || player.Health == null)
                return false;

            if (Time.time < _nextChopTime)
                return false;

            if (!CraftingSystem.HasAnyWorkingTool(player.Inventory, "axe|stone_axe", out var axeTool) || axeTool == null)
            {
                GameEvents.RaiseToast("Щоб зрубати дерево, потрібна Пожежна або Імпровізована кам'яна сокира!", MoodleSeverity.Yellow);
                return false;
            }

            bool isFireAxe = axeTool.ItemId == "axe";
            float staminaCost = isFireAxe ? 11f : 13f;
            if (!player.Health.ConsumeStamina(staminaCost))
            {
                GameEvents.RaiseToast("Замало витривалості, щоб махати сокирою!", MoodleSeverity.Yellow);
                return false;
            }

            _nextChopTime = Time.time + (isFireAxe ? 0.65f : 0.72f);
            float chopDamage = isFireAxe ? 34f : 24f;
            float toolWear = isFireAxe ? 4.5f : 7.5f;
            ApplyAxeHitInternal(player.Inventory, axeTool, chopDamage, toolWear);
            return true;
        }

        public bool ReceiveMeleeAxeHit(InventorySystem inv, ItemInstance equippedWeapon)
        {
            if (IsChopped || equippedWeapon == null) return false;
            if (equippedWeapon.ItemId != "axe" && equippedWeapon.ItemId != "stone_axe")
                return false;

            bool isFireAxe = equippedWeapon.ItemId == "axe";
            float chopDamage = isFireAxe ? 36f : 25f;
            float toolWear = isFireAxe ? 3.8f : 6.8f;
            ApplyAxeHitInternal(inv, equippedWeapon, chopDamage, toolWear);
            return true;
        }

        private void ApplyAxeHitInternal(InventorySystem inv, ItemInstance axeTool, float chopDamage, float toolWear)
        {
            EnsureRefs();

            if (axeTool.Definition != null && axeTool.Definition.HasDurability)
            {
                axeTool.Durability = Mathf.Max(0f, axeTool.Durability - toolWear);
                if (axeTool.Durability <= 0.01f)
                    GameEvents.RaiseToast($"Сокира зламалася: {axeTool.Definition.NameUk}!", MoodleSeverity.Red);
                GameEvents.RaiseInventoryChanged();
            }

            TreeHealth -= chopDamage;
            AudioManager.Instance?.PlayAtPosition("barricade_hammer", transform.position, 0.80f, 22f, 0.08f);
            AcousticSystem.Instance?.EmitSound(transform.position, 14.5f, "Рубка дерева", true);

            if (TreeHealth > 0f)
            {
                StopAllCoroutines();
                StartCoroutine(ShakeTreeRoutine());
                return;
            }

            CompleteTreeFelling(inv);
        }

        private void CompleteTreeFelling(InventorySystem inv)
        {
            IsChopped = true;
            TreeHealth = 0f;
            StopAllCoroutines();
            if (_basePosCaptured) transform.localPosition = _baseLocalPos;

            if (_sr != null)
            {
                _sr.sprite = SpriteRegistry.GetSprite("World/prop_tree_stump");
                _sr.sortingLayerName = GameConstants.SortDecals;
                _sr.sortingOrder = 4;
            }

            var ys = GetComponent<YSortRenderer>();
            if (ys != null) ys.enabled = false;

            if (_col != null) _col.enabled = false;
            gameObject.layer = GameConstants.LayerDefault;

            var shadowTr = transform.Find("ContactShadow");
            if (shadowTr != null)
            {
                shadowTr.localPosition = new Vector3(0.03f, -0.05f, 0f);
                shadowTr.localScale = new Vector3(0.65f, 0.45f, 1f);
            }

            if (_grid != null)
            {
                var cell = _grid.GetCellAtWorld(transform.position);
                if (cell != null) cell.IsLowProp = false;
            }

            int planks = Random.Range(2, 4);
            int branches = Random.Range(2, 4);
            GiveOrDrop(inv, "wood_plank", planks);
            GiveOrDrop(inv, "wood_branch", branches);

            GameEvents.RaiseToast($"Дерево зрубано! Отримано Дошки (x{planks}) та Гілки (x{branches}).", MoodleSeverity.Green);
        }

        private void GiveOrDrop(InventorySystem inv, string itemId, int qty)
        {
            var inst = ItemInstance.Create(itemId, qty);
            if (inv == null || !inv.TryAddItem(inst))
            {
                GroundLootDrop.Spawn((Vector2)transform.position + Random.insideUnitCircle * 0.35f, inst);
            }
        }

        private IEnumerator ShakeTreeRoutine()
        {
            for (int i = 0; i < 4; i++)
            {
                float ox = (i % 2 == 0 ? 1f : -1f) * 0.055f;
                transform.localPosition = _baseLocalPos + new Vector3(ox, 0f, 0f);
                yield return new WaitForSeconds(0.035f);
            }
            transform.localPosition = _baseLocalPos;
        }
    }
}
