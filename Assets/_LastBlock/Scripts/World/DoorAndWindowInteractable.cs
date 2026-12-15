using LastBlock.Acoustics;
using LastBlock.Core;
using LastBlock.Inventory;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace LastBlock.World
{
    /// <summary>
    /// Chokepoint 1-tile Door or Window supporting stealth opening, crowbar prying, glass shattering,
    /// 3-tier wooden plank Barricading, and zombie bashing!
    /// </summary>
    [RequireComponent(typeof(SpriteRenderer), typeof(BoxCollider2D))]
    public class DoorAndWindowInteractable : MonoBehaviour
    {
        public bool IsWindow;
        public bool IsOpen;
        public bool IsLocked;
        public bool IsGlassBroken;
        public int BarricadeTier; // 0..3
        public float StructureHealth = 120f;
        public float GlassIntegrity = 32f;
        public float BarricadeHealth;

        public Vector2Int CellCoords;
        private WorldGrid _grid;
        private SpriteRenderer _mainRenderer;
        private SpriteRenderer _barricadeRenderer;
        private BoxCollider2D _collider;
        private ShadowCaster2D _shadowCaster;

        public bool CanPlayerPassThrough => BarricadeTier == 0 && (IsWindow ? (IsOpen || IsGlassBroken) : IsOpen);
        public bool IsPassableWindow => IsWindow && CanPlayerPassThrough;
        public bool BlocksVision => IsWindow ? BarricadeTier >= 2 : !IsOpen;

        public void Initialize(WorldGrid grid, Vector2Int coords, bool isWindow, bool isLocked = false, bool preservePreconfiguredState = false)
        {
            _grid = grid;
            CellCoords = coords;
            IsWindow = isWindow;
            IsLocked = isLocked;
            if (!preservePreconfiguredState)
            {
                IsOpen = false;
                IsGlassBroken = false;
                BarricadeTier = 0;
                BarricadeHealth = 0f;
            }
            else
            {
                BarricadeTier = Mathf.Clamp(BarricadeTier, 0, 3);
                BarricadeHealth = BarricadeTier * 110f;
                if (IsWindow && IsGlassBroken && BarricadeTier == 0)
                    IsOpen = true;
            }
            StructureHealth = isWindow ? 70f : 140f;
            GlassIntegrity = (isWindow && !IsGlassBroken) ? 32f : 0f;

            _mainRenderer = GetComponent<SpriteRenderer>();
            _mainRenderer.sortingLayerName = GameConstants.SortEntities;
            _collider = GetComponent<BoxCollider2D>();
            _collider.size = new Vector2(0.96f, 0.96f);

            var existingBar = transform.Find("BarricadeOverlay");
            GameObject barGo = existingBar != null ? existingBar.gameObject : new GameObject("BarricadeOverlay");
            barGo.transform.SetParent(transform, false);
            barGo.transform.localPosition = new Vector3(0f, 0f, -0.01f);
            _barricadeRenderer = barGo.GetComponent<SpriteRenderer>();
            if (_barricadeRenderer == null) _barricadeRenderer = barGo.AddComponent<SpriteRenderer>();
            _barricadeRenderer.sortingLayerName = GameConstants.SortEntities;

            var ySort = gameObject.GetComponent<YSortRenderer>();
            if (ySort == null) ySort = gameObject.AddComponent<YSortRenderer>();
            ySort.SortingOffset = 5;

            _shadowCaster = gameObject.GetComponent<ShadowCaster2D>();
            if (_shadowCaster == null)
                _shadowCaster = gameObject.AddComponent<ShadowCaster2D>();

            RefreshStateVisuals();
        }

        public string GetPromptUk()
        {
            if (BarricadeTier > 0)
                return $"[B] Зміцнити ({BarricadeTier}/3) | [E+Лом] Розібрати барикаду";

            if (IsWindow)
            {
                if (!IsGlassBroken && !IsOpen)
                    return "[E] Відчинити вікно | [Удар] Розбити скло | [B] Забити дошками";
                return "[E] Перелізти через вікно | [B] Забити дошками";
            }

            if (IsLocked)
                return "[E] Двері замкнені (потрібен Лом)";
            return IsOpen ? "[E] Зачинити двері | [B] Забарикадувати" : "[E] Відчинити двері | [B] Забарикадувати";
        }

        public void Interact(InventorySystem playerInv, Transform playerTransform)
        {
            if (BarricadeTier > 0)
            {
                bool hasCrowbar = playerInv != null && playerInv.CountItem("crowbar") > 0;
                if (!hasCrowbar)
                {
                    GameEvents.RaiseToast("Барикаду забито цвяхами! Потрібен Сталевий лом, щоб зняти дошки.", MoodleSeverity.Yellow);
                    return;
                }
                BarricadeTier--;
                BarricadeHealth = BarricadeTier * 95f;
                playerInv.TryAddItem(ItemInstance.Create("wood_plank", 1), true);
                EmitPortalSound("barricade_hammer", 8f, "Демонтаж барикади");
                RefreshStateVisuals();
                return;
            }

            if (IsWindow)
            {
                if (!IsOpen && !IsGlassBroken)
                {
                    IsOpen = true;
                    EmitPortalSound("door_open", 3.5f, "Вікно");
                    RefreshStateVisuals();
                }
                else if (playerTransform != null)
                {
                    // Vault through window across the 1-tile sill
                    Vector2 delta = (Vector2)transform.position - (Vector2)playerTransform.position;
                    Vector2 targetPos = (Vector2)transform.position + delta.normalized * 0.85f;
                    var destCell = _grid?.GetCellAtWorld(targetPos);
                    if (destCell != null && destCell.IsWalkableForPlayer)
                    {
                        playerTransform.position = new Vector3(targetPos.x, targetPos.y, playerTransform.position.z);
                        EmitPortalSound("step_concrete", IsGlassBroken ? 16f : 4f, "Перелізання вікна");
                    }
                }
                return;
            }

            // Door interaction
            if (IsLocked)
            {
                if (playerInv != null && playerInv.CountItem("crowbar") > 0)
                {
                    IsLocked = false;
                    IsOpen = true;
                    EmitPortalSound("barricade_hammer", 13.5f, "Злам замка ломом");
                    GameEvents.RaiseToast("Замок зламано сталевим ломом!", MoodleSeverity.Green);
                    RefreshStateVisuals();
                }
                else
                {
                    EmitPortalSound("dry_fire", 3.0f, "Смик замкнених дверей");
                    GameEvents.RaiseToast("Двері замкнені! Знайдіть Сталевий лом або розбийте вікно.", MoodleSeverity.Yellow);
                }
                return;
            }

            IsOpen = !IsOpen;
            EmitPortalSound("door_open", 3.8f, IsOpen ? "Відчинення дверей" : "Зачинення дверей");
            RefreshStateVisuals();
        }

        public bool TryAddBarricadePlank(InventorySystem playerInv)
        {
            if (BarricadeTier >= 3)
            {
                GameEvents.RaiseToast("Максимальний рівень барикади (3/3)!", MoodleSeverity.Green);
                return false;
            }
            if (!CraftingSystem.HasAnyWorkingTool(playerInv, "hammer|stone_hammer", out _))
            {
                GameEvents.RaiseToast("Потрібен Будівельний або Імпровізований молоток в інвентарі, щоб забивати барикади!", MoodleSeverity.Yellow);
                return false;
            }
            if (playerInv == null || playerInv.CountItem("wood_plank") < 1 || playerInv.CountItem("nails") < 2)
            {
                GameEvents.RaiseToast("Для барикади потрібна Дерев'яна дошка (x1) та Цвяхи (x2)!", MoodleSeverity.Yellow);
                return false;
            }

            playerInv.ConsumeItem("wood_plank", 1);
            playerInv.ConsumeItem("nails", 2);
            CraftingSystem.DamageWorkingTool(playerInv, "hammer|stone_hammer", 2.5f);
            IsOpen = false;
            BarricadeTier++;
            BarricadeHealth += 110f;
            EmitPortalSound("barricade_hammer", 15f, "Забивання барикади");
            GameEvents.RaiseToast($"Зведено барикаду ({BarricadeTier}/3)!", MoodleSeverity.Green);
            RefreshStateVisuals();
            return true;
        }

        public void SmashWindowGlass(bool fromZombie = false)
        {
            if (!IsWindow || IsGlassBroken) return;
            IsGlassBroken = true;
            IsOpen = true;
            GlassIntegrity = 0f;
            EmitPortalSound("window_break", 28f, "Розбиття віконного скла!", !fromZombie);

            // Scatter broken glass hazard on indoor/outdoor adjacent tiles!
            if (_grid != null)
            {
                Vector2Int[] dirs = { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right };
                foreach (var d in dirs)
                {
                    var adj = _grid.GetCell(CellCoords.x + d.x, CellCoords.y + d.y);
                    if (adj != null && !adj.IsWall && adj.Portal == null)
                    {
                        adj.Surface = SurfaceType.BrokenGlass;
                        SpawnGlassVisual(CellCoords + d);
                        break;
                    }
                }
            }
            RefreshStateVisuals();
        }

        private void SpawnGlassVisual(Vector2Int tilePos)
        {
            var go = new GameObject("ShatteredGlassShards");
            go.transform.position = new Vector3(tilePos.x + 0.5f, tilePos.y + 0.5f, 0f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = SpriteRegistry.GetSprite("Tiles/tile_broken_glass");
            sr.sortingLayerName = GameConstants.SortDecals;
            sr.sortingOrder = 5;
        }

        /// <summary>
        /// Called when infected bash against closed/barricaded chokepoints or player strikes a window/door.
        /// </summary>
        public bool ApplyBashDamage(float damage, bool fromZombie = true)
        {
            if (IsWindow && !IsGlassBroken && BarricadeTier == 0)
            {
                if (!fromZombie)
                {
                    SmashWindowGlass(false);
                    return true;
                }

                GlassIntegrity -= Mathf.Max(1f, damage);
                if (GlassIntegrity <= 0f)
                {
                    SmashWindowGlass(true);
                    return true;
                }

                EmitPortalSound("door_bash", 10.5f, "Стукіт у віконне скло", false);
                return false;
            }

            EmitPortalSound("door_bash", 9.5f, "Удар у двері/барикаду", !fromZombie);

            if (BarricadeTier > 0)
            {
                BarricadeHealth -= damage;
                if (BarricadeHealth <= (BarricadeTier - 1) * 110f)
                {
                    BarricadeTier = Mathf.Max(0, BarricadeTier - 1);
                    if (BarricadeTier == 0) BarricadeHealth = 0f;
                    RefreshStateVisuals();
                }
                return CanPlayerPassThrough;
            }

            if (!IsOpen)
            {
                StructureHealth -= damage;
                if (StructureHealth <= 0f)
                {
                    IsLocked = false;
                    IsOpen = true;
                    EmitPortalSound("barricade_hammer", 18f, "Виламано двері!", false);
                    RefreshStateVisuals();
                    return true;
                }
            }
            return CanPlayerPassThrough;
        }

        private void EmitPortalSound(string clip, float radiusTiles, string label, bool isPlayer = true)
        {
            if (AudioManager.Instance != null)
                AudioManager.Instance.PlayAtPosition(clip, transform.position, 0.72f, 28f);
            if (AcousticSystem.Instance != null)
                AcousticSystem.Instance.EmitSound(transform.position, radiusTiles, label, isPlayer);
        }

        public void RefreshStateVisuals()
        {
            if (_mainRenderer != null)
            {
                if (IsWindow)
                {
                    _mainRenderer.sprite = SpriteRegistry.GetSprite(
                        IsGlassBroken ? "World/window_broken" : "World/window_intact");
                }
                else
                {
                    _mainRenderer.sprite = SpriteRegistry.GetSprite(
                        IsOpen ? "World/door_open" : "World/door_closed");
                }
            }

            if (_barricadeRenderer != null)
            {
                _barricadeRenderer.enabled = BarricadeTier > 0;
                if (BarricadeTier > 0)
                {
                    _barricadeRenderer.sprite = SpriteRegistry.GetSprite($"World/barricade_{Mathf.Clamp(BarricadeTier, 1, 3)}");
                    _barricadeRenderer.sortingOrder = _mainRenderer.sortingOrder + 2;
                }
            }

            bool solidCollider = !CanPlayerPassThrough;
            if (_collider != null)
                _collider.isTrigger = !solidCollider;

            gameObject.layer = solidCollider
                ? (BlocksVision ? GameConstants.LayerObstacles : GameConstants.LayerLowObstacles)
                : GameConstants.LayerInteractables;

            if (_shadowCaster != null)
                _shadowCaster.enabled = BlocksVision;
        }
    }
}
