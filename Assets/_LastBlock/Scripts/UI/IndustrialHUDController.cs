using System;
using System.Collections.Generic;
using LastBlock.Acoustics;
using LastBlock.Core;
using LastBlock.Inventory;
using LastBlock.Player;
using LastBlock.World;
using UnityEngine;

namespace LastBlock.UI
{
    public enum ActiveModalWindow
    {
        None = 0,
        MainMenu = 1,
        InventoryAndCraft = 2,
        AnatomicalMedicine = 3,
        ProfileAndJournal = 4,
        SettingsAndKeys = 5,
        PermadeathMemorial = 6
    }

    /// <summary>
    /// Complete industrial monochrome + Olive/Rust/Concrete survival HUD & UI suite:
    /// - Status Moodlets (Green / Yellow / Red)
    /// - 6-Zone Anatomical Medicine Paperdoll
    /// - Grid + Weight Inventory, Container Looting & Crafting
    /// - Biometrics, Combat Ledger, Medical Chart & Lore Journal
    /// - Left-Handed UI Mirroring & Live Custom Hotkey Rebinding
    /// - Tactical Sector Minimap & Permadeath Memorial
    /// </summary>
    public class IndustrialHUDController : MonoBehaviour
    {
        private class ToastEntry
        {
            public string Text;
            public MoodleSeverity Severity;
            public float RemainingSec;
        }

        public ActiveModalWindow CurrentModal { get; private set; } = ActiveModalWindow.MainMenu;

        private readonly List<MoodleEntry> _moodles = new List<MoodleEntry>();
        private readonly List<ToastEntry> _toasts = new List<ToastEntry>();

        private int _selectedInvSlot = 0;
        private BodyZone _selectedBodyZone = BodyZone.Torso;
        private int _journalSubTab = 0; // 0 = Stats, 1 = Medical Chart, 2 = Lore Notes, 3 = Memorial
        private LoreNoteEntry _activeReadingNote;
        private GameActionKey? _awaitingRebindAction;
        private int _selectedBalanceIndex = 1; // 0 = Explorer, 1 = Hardcore GDD, 2 = Brutal Realism
        private bool _showLabDemoTools;

        private Vector2 _craftScroll;
        private Vector2 _medWoundScroll;
        private Vector2 _medLogScroll;
        private Vector2 _loreScroll;
        private Vector2 _settingsScroll;

        // Cached textures & styles
        private bool _stylesInitialized;
        private Font _uiFont;
        private Texture2D _texPanelBg;
        private Texture2D _texHeaderBg;
        private Texture2D _texSlotBg;
        private Texture2D _texSlotSelected;
        private Texture2D _texButtonNormal;
        private Texture2D _texButtonHover;
        private Texture2D _texWhite;
        private Texture2D _minimapTex;
        private float _minimapRefreshTimer;

        // Procedural realistic anatomical body silhouette (220x360) for Medical Modal
        private const int BodyTexW = 220;
        private const int BodyTexH = 360;
        private Texture2D _bodySilhouetteTex;
        private sbyte[] _bodyZoneMask;
        private byte[] _bodyShadeMask;
        private bool[] _bodyOutlineMask;
        private Color32[] _bodyPixels;
        private float _bodyTexRefreshTimer;

        private GUIStyle _panelStyle;
        private GUIStyle _headerLabelStyle;
        private GUIStyle _bodyLabelStyle;
        private GUIStyle _smallLabelStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _titleBannerStyle;

        private void OnEnable()
        {
            GameEvents.OnToastMessage += HandleToast;
            GameEvents.OnPlayerDied += HandlePlayerDied;
        }

        private void OnDisable()
        {
            GameEvents.OnToastMessage -= HandleToast;
            GameEvents.OnPlayerDied -= HandlePlayerDied;
            Cursor.visible = true;
        }

        private void HandleToast(string msg, MoodleSeverity sev)
        {
            _toasts.Insert(0, new ToastEntry { Text = msg, Severity = sev, RemainingSec = 5.5f });
            if (_toasts.Count > 6) _toasts.RemoveAt(_toasts.Count - 1);
        }

        private void HandlePlayerDied(string causeUk)
        {
            CurrentModal = ActiveModalWindow.PermadeathMemorial;
        }

        private void Update()
        {
            float udt = Time.unscaledDeltaTime;
            for (int i = _toasts.Count - 1; i >= 0; i--)
            {
                _toasts[i].RemainingSec -= udt;
                if (_toasts[i].RemainingSec <= 0f)
                    _toasts.RemoveAt(i);
            }

            var gm = GameManager.Instance;
            var player = gm != null ? gm.Player : null;
            if (player == null) return;

            // Auto-open Inventory/Loot window when player opens a WorldContainer with [E]
            if (player.OpenWorldContainer != null && CurrentModal == ActiveModalWindow.None)
            {
                CurrentModal = ActiveModalWindow.InventoryAndCraft;
            }
            else if (player.OpenWorldContainer == null && CurrentModal == ActiveModalWindow.InventoryAndCraft && Input.GetKeyDown(KeyCode.Escape))
            {
                CurrentModal = ActiveModalWindow.None;
            }

            if (CurrentModal == ActiveModalWindow.MainMenu || CurrentModal == ActiveModalWindow.PermadeathMemorial)
            {
                player.IsUiBlockingGameplay = true;
                return;
            }

            // Window toggle hotkeys when not capturing a keybind
            if (!_awaitingRebindAction.HasValue)
            {
                if (Input.GetKeyDown(KeyCode.Escape))
                {
                    if (CurrentModal != ActiveModalWindow.None)
                    {
                        player.OpenWorldContainer = null;
                        CurrentModal = ActiveModalWindow.None;
                        gm.SetPaused(false);
                    }
                    else
                    {
                        CurrentModal = ActiveModalWindow.SettingsAndKeys;
                        gm.SetPaused(true);
                    }
                    AudioManager.Instance?.PlayUi();
                }
                else if (GameInput.GetActionDown(GameActionKey.ToggleInventory))
                {
                    ToggleGameplayModal(ActiveModalWindow.InventoryAndCraft, player);
                }
                else if (GameInput.GetActionDown(GameActionKey.ToggleMedical))
                {
                    ToggleGameplayModal(ActiveModalWindow.AnatomicalMedicine, player);
                }
                else if (GameInput.GetActionDown(GameActionKey.ToggleJournal))
                {
                    ToggleGameplayModal(ActiveModalWindow.ProfileAndJournal, player);
                }
            }

            MoodleSystem.EvaluateMoodles(player.Health, player.Inventory, _moodles, player.IsCarryingGenerator, player.IsGrabbedByZombie);

            _minimapRefreshTimer -= udt;
            if (_minimapRefreshTimer <= 0f && gm.City?.GridData != null)
            {
                _minimapRefreshTimer = 0.45f;
                RefreshMinimapTexture(gm.City.GridData, player.transform.position);
            }
        }

        private void ToggleGameplayModal(ActiveModalWindow target, PlayerController player)
        {
            if (CurrentModal == ActiveModalWindow.SettingsAndKeys)
                GameManager.Instance?.SetPaused(false);

            if (CurrentModal == target)
            {
                CurrentModal = ActiveModalWindow.None;
                player.OpenWorldContainer = null;
            }
            else
            {
                CurrentModal = target;
            }
            AudioManager.Instance?.PlayUi();
        }

        private void EnsureStyles()
        {
            if (_stylesInitialized && _texWhite != null) return;
            _stylesInitialized = true;

            _uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Segoe UI", "Arial", "Tahoma" }, 15);
            _texWhite = MakeSolidTex(Color.white);
            _texPanelBg = MakeBorderedTex(32, 32, GameConstants.ColorPanelBg, new Color(0.32f, 0.35f, 0.33f, 0.95f));
            _texHeaderBg = MakeBorderedTex(32, 32, GameConstants.ColorPanelHeader, GameConstants.ColorOlive);
            _texSlotBg = MakeBorderedTex(32, 32, GameConstants.ColorSlotBg, new Color(0.28f, 0.30f, 0.32f, 1f));
            _texSlotSelected = MakeBorderedTex(32, 32, new Color(0.24f, 0.28f, 0.20f, 0.98f), GameConstants.MoodleYellow);
            _texButtonNormal = MakeBorderedTex(32, 32, new Color(0.19f, 0.22f, 0.20f, 0.96f), GameConstants.ColorConcrete);
            _texButtonHover = MakeBorderedTex(32, 32, GameConstants.ColorOlive, new Color(0.78f, 0.80f, 0.72f, 1f));

            _panelStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = _texPanelBg, textColor = Color.white },
                border = new RectOffset(2, 2, 2, 2),
                padding = new RectOffset(10, 10, 10, 10)
            };

            _headerLabelStyle = new GUIStyle(GUI.skin.label)
            {
                font = _uiFont,
                fontSize = 15,
                fontStyle = FontStyle.Bold,
                normal = { textColor = new Color(0.86f, 0.88f, 0.82f, 1f) }
            };

            _bodyLabelStyle = new GUIStyle(GUI.skin.label)
            {
                font = _uiFont,
                fontSize = 13,
                wordWrap = true,
                normal = { textColor = new Color(0.78f, 0.80f, 0.78f, 1f) }
            };

            _smallLabelStyle = new GUIStyle(GUI.skin.label)
            {
                font = _uiFont,
                fontSize = 11,
                wordWrap = true,
                normal = { textColor = new Color(0.66f, 0.69f, 0.68f, 1f) }
            };

            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                font = _uiFont,
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(2, 2, 2, 2),
                normal = { background = _texButtonNormal, textColor = new Color(0.90f, 0.92f, 0.88f, 1f) },
                hover = { background = _texButtonHover, textColor = Color.white },
                active = { background = _texSlotSelected, textColor = Color.white }
            };

            _titleBannerStyle = new GUIStyle(GUI.skin.label)
            {
                font = _uiFont,
                fontSize = 28,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(0.88f, 0.90f, 0.84f, 1f) }
            };
        }

        private void OnGUI()
        {
            EnsureStyles();

            // Capture live custom keybind press
            if (_awaitingRebindAction.HasValue && Event.current != null && Event.current.type == EventType.KeyDown)
            {
                KeyCode pressed = Event.current.keyCode;
                if (pressed != KeyCode.None && pressed != KeyCode.Escape)
                {
                    GameInput.Rebind(_awaitingRebindAction.Value, pressed);
                    GameEvents.RaiseToast($"Призначено клавішу [{pressed}]", MoodleSeverity.Green);
                }
                _awaitingRebindAction = null;
                Event.current.Use();
            }

            // Uniform aspect-ratio-safe UI scaling (prevents stretched text/icons on non-16:9 Game Views!)
            float uiScale = Mathf.Clamp(Mathf.Min(Screen.width / 1920f, Screen.height / 1080f), 0.5f, 2.5f);
            float refW = Screen.width / uiScale;
            float refH = Screen.height / uiScale;
            Matrix4x4 prevMatrix = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(uiScale, uiScale, 1f));

            var gm = GameManager.Instance;
            var player = gm != null ? gm.Player : null;

            // Low-blood / pain atmospheric crimson screen vignette
            if (player?.Health != null && !player.Health.IsDead && CurrentModal != ActiveModalWindow.MainMenu)
            {
                DrawTraumaVignette(player.Health, refW, refH);
            }

            if (CurrentModal == ActiveModalWindow.MainMenu)
            {
                Cursor.visible = true;
                DrawMainMenuModal(refW, refH);
                GUI.matrix = prevMatrix;
                return;
            }

            if (CurrentModal == ActiveModalWindow.PermadeathMemorial)
            {
                Cursor.visible = true;
                DrawPermadeathMemorialModal(refW, refH, player);
                GUI.matrix = prevMatrix;
                return;
            }

            bool mouseInHudRect = false;
            if (player != null)
            {
                if (CurrentModal == ActiveModalWindow.None)
                {
                    DrawWorldInteractionMarker(uiScale, refH, player);
                }
                mouseInHudRect = DrawGameplayHud(refW, refH, gm, player);
            }

            // Active Modal Window
            switch (CurrentModal)
            {
                case ActiveModalWindow.InventoryAndCraft:
                    DrawInventoryAndCraftingModal(refW, refH, player);
                    mouseInHudRect = true;
                    break;
                case ActiveModalWindow.AnatomicalMedicine:
                    DrawAnatomicalMedicineModal(refW, refH, player);
                    mouseInHudRect = true;
                    break;
                case ActiveModalWindow.ProfileAndJournal:
                    DrawProfileAndJournalModal(refW, refH, gm, player);
                    mouseInHudRect = true;
                    break;
                case ActiveModalWindow.SettingsAndKeys:
                    DrawSettingsAndKeybindsModal(refW, refH, gm, player);
                    mouseInHudRect = true;
                    break;
            }

            bool showTacticalCrosshair = CurrentModal == ActiveModalWindow.None && !mouseInHudRect && player != null;
            Cursor.visible = !showTacticalCrosshair;
            if (showTacticalCrosshair)
            {
                DrawTacticalReticle(player);
            }

            DrawToastNotifications(refW, refH);

            if (player != null)
                player.IsUiBlockingGameplay = CurrentModal != ActiveModalWindow.None || mouseInHudRect;

            GUI.matrix = prevMatrix;
        }

        // ====================================================================
        // 1. PERSISTENT GAMEPLAY HUD (WITH LEFT/RIGHT HANDEDNESS MIRRORING!)
        // ====================================================================

        private bool DrawGameplayHud(float refW, float refH, GameManager gm, PlayerController player)
        {
            Vector2 guiMouse = Event.current != null ? Event.current.mousePosition : new Vector2(-999, -999);
            bool hovered = false;
            bool leftHanded = GameInput.Handedness == HudHandedness.LeftHanded;

            // A. Compact Vitals Panel (Top-Left for RightHanded, Top-Right for LeftHanded)
            Rect vitalsRect = leftHanded
                ? new Rect(refW - 312f, 14f, 298f, 168f)
                : new Rect(14f, 14f, 298f, 168f);
            DrawSolidRect(vitalsRect, new Color(0.085f, 0.095f, 0.105f, 0.84f));
            DrawRectOutline(vitalsRect, new Color(0.28f, 0.31f, 0.32f, 0.9f), 1f);
            DrawSolidRect(new Rect(vitalsRect.x, vitalsRect.y, 4f, vitalsRect.height), GameConstants.ColorOlive);
            hovered |= vitalsRect.Contains(guiMouse);

            var h = player.Health;
            GUI.Label(new Rect(vitalsRect.x + 12, vitalsRect.y + 6, 278, 20),
                $"БІОМОНІТОР // {player.Telemetry.SurvivorCodeName}", _headerLabelStyle);

            DrawBar(new Rect(vitalsRect.x + 12, vitalsRect.y + 30, 276, 18),
                $"ЗДОРОВ'Я: {h.CoreHealth:F0}/100", h.CoreHealth / 100f, GameConstants.MoodleRed);
            DrawBar(new Rect(vitalsRect.x + 12, vitalsRect.y + 52, 276, 17),
                $"КРОВ: {h.BloodMl:F0} мл", h.BloodMl / 5000f, new Color(0.62f, 0.16f, 0.16f, 1f));
            DrawBar(new Rect(vitalsRect.x + 12, vitalsRect.y + 73, 276, 17),
                $"ВИТРИВАЛІСТЬ: {h.Stamina:F0}%", h.Stamina / 100f, GameConstants.ColorOlive);
            DrawBar(new Rect(vitalsRect.x + 12, vitalsRect.y + 95, 134, 16),
                $"СИТІСТЬ: {h.Hunger:F0}%", h.Hunger / 100f, new Color(0.68f, 0.50f, 0.22f, 1f));
            DrawBar(new Rect(vitalsRect.x + 154, vitalsRect.y + 95, 134, 16),
                $"ВОДА: {h.Thirst:F0}%", h.Thirst / 100f, new Color(0.26f, 0.50f, 0.64f, 1f));
            DrawBar(new Rect(vitalsRect.x + 12, vitalsRect.y + 115, 134, 16),
                $"ЕНЕРГІЯ: {h.Energy:F0}%", h.Energy / 100f, GameConstants.ColorConcrete);
            DrawBar(new Rect(vitalsRect.x + 154, vitalsRect.y + 115, 134, 16),
                $"ЛІХТАР [F]: {player.FlashlightBattery:F0}%", player.FlashlightBattery / 100f,
                player.IsFlashlightOn ? GameConstants.MoodleYellow : GameConstants.ColorConcrete);

            string envLine = $"{h.BodyTempC:F1}°C • Волог: {h.ClothingWetness:F0}% • {(player.IsInWater ? "У воді" : player.CurrentStance.ToUkrainian())}";
            GUI.Label(new Rect(vitalsRect.x + 12, vitalsRect.y + 138, 276, 24), envLine, _smallLabelStyle);

            // B. Sleek Center-Top Sector Clock, Tactical Radar & Objective Banner
            Rect clockRect = new Rect((refW - 344f) * 0.5f, 14f, 344f, 148f);
            DrawSolidRect(clockRect, new Color(0.085f, 0.095f, 0.105f, 0.84f));
            DrawRectOutline(clockRect, new Color(0.28f, 0.31f, 0.32f, 0.9f), 1f);
            hovered |= clockRect.Contains(guiMouse);

            int hh = Mathf.FloorToInt(gm.HourOfDay) % 24;
            int mm = Mathf.FloorToInt((gm.HourOfDay - Mathf.Floor(gm.HourOfDay)) * 60f);
            GUI.Label(new Rect(clockRect.x + 12, clockRect.y + 6, 320, 20),
                $"СЕКТОР-7Д  •  ДЕНЬ {gm.CurrentDay}  •  {hh:D2}:{mm:D2}  ({gm.CurrentWeather.ToUkrainian()})", _headerLabelStyle);

            // Zoomed local Radar square on left of center card
            Rect mapRect = new Rect(clockRect.x + 10, clockRect.y + 30, 108, 108);
            DrawSolidRect(mapRect, new Color(0.05f, 0.06f, 0.07f, 1f));
            if (_minimapTex != null)
                GUI.DrawTexture(mapRect, _minimapTex, ScaleMode.StretchToFill);
            DrawRectOutline(mapRect, GameConstants.ColorOlive, 1f);

            // Infrastructure & Acoustics next to Minimap
            float infoX = clockRect.x + 128;
            DrawStatusPill(new Rect(infoX, clockRect.y + 32, 204, 20),
                gm.IsWaterUtilityOnline ? "ВОДА: АКТИВНА" : "ВОДА: ВИМКНЕНО",
                gm.IsWaterUtilityOnline ? GameConstants.MoodleGreen : GameConstants.MoodleRed);

            DrawStatusPill(new Rect(infoX, clockRect.y + 56, 204, 20),
                gm.IsPowerGridOnline ? "СВІТЛО: АКТИВНЕ" : "СВІТЛО: КОЛАПС",
                gm.IsPowerGridOnline ? GameConstants.MoodleGreen : GameConstants.MoodleRed);

            float noiseR = AcousticSystem.Instance != null ? AcousticSystem.Instance.LastPlayerSoundRadius : 0f;
            Color noiseCol = noiseR >= 25f ? GameConstants.MoodleRed : noiseR >= 8f ? GameConstants.MoodleYellow : GameConstants.MoodleGreen;
            DrawBar(new Rect(infoX, clockRect.y + 82, 204, 18),
                $"ШУМ: {noiseR:F1} м", Mathf.Clamp01(noiseR / 45f), noiseCol);

            string locState = player.IsIndoors && !string.IsNullOrEmpty(player.CurrentBuildingNameUk)
                ? $"📍 {player.CurrentBuildingNameUk}"
                : player.IsPeekingBuilding && !string.IsNullOrEmpty(player.PeekedBuildingNameUk)
                    ? $"👁 Огляд: {player.PeekedBuildingNameUk}"
                    : player.IsInWater
                        ? (player.IsInDeepWater ? "🌊 Глибока вода (брід)" : "🌊 Мілководдя (брід)")
                        : "📍 Вулиці Сектора-7Д";
            GUI.Label(new Rect(infoX, clockRect.y + 106, 206, 28), locState, _smallLabelStyle);

            // Active Survival Objective Pill directly below top-center card
            string objectiveText = EvaluateCurrentObjectiveUk(gm, player);
            Rect objRect = new Rect((refW - 500f) * 0.5f, clockRect.yMax + 6f, 500f, 26f);
            DrawSolidRect(objRect, new Color(0.08f, 0.095f, 0.105f, 0.80f));
            Color objAccent = h.FindMostUrgentBleedingZone().HasValue ? GameConstants.MoodleRed : GameConstants.MoodleYellow;
            DrawSolidRect(new Rect(objRect.x, objRect.y, 4f, objRect.height), objAccent);
            GUI.Label(new Rect(objRect.x + 10f, objRect.y + 4f, objRect.width - 16f, 20f), objectiveText, _smallLabelStyle);

            // C. Quick Navigation & Compact Status Moodlets (Opposite side of Vitals!)
            float navX = leftHanded ? 14f : refW - 304f;
            Rect navRect = new Rect(navX, 14f, 290f, 70f);
            DrawSolidRect(navRect, new Color(0.085f, 0.095f, 0.105f, 0.84f));
            DrawRectOutline(navRect, new Color(0.28f, 0.31f, 0.32f, 0.9f), 1f);
            hovered |= navRect.Contains(guiMouse);

            if (GUI.Button(new Rect(navX + 8, 20, 134, 25), $"[{GameInput.GetBoundKey(GameActionKey.ToggleInventory)}] Інвентар", _buttonStyle))
                ToggleGameplayModal(ActiveModalWindow.InventoryAndCraft, player);
            if (GUI.Button(new Rect(navX + 148, 20, 134, 25), $"[{GameInput.GetBoundKey(GameActionKey.ToggleMedical)}] Медицина ({h.TotalActiveWoundCount})", _buttonStyle))
                ToggleGameplayModal(ActiveModalWindow.AnatomicalMedicine, player);
            if (GUI.Button(new Rect(navX + 8, 50, 134, 25), $"[{GameInput.GetBoundKey(GameActionKey.ToggleJournal)}] Журнал", _buttonStyle))
                ToggleGameplayModal(ActiveModalWindow.ProfileAndJournal, player);
            if (GUI.Button(new Rect(navX + 148, 50, 134, 25), "[Esc] Меню", _buttonStyle))
            {
                CurrentModal = ActiveModalWindow.SettingsAndKeys;
                gm.SetPaused(true);
            }

            // Compact Status Moodlets Stack (only show Yellow/Red warnings + up to 5 items so screen stays clean!)
            float moodleY = 92f;
            int shownMoodles = 0;
            for (int i = 0; i < _moodles.Count && shownMoodles < 5; i++)
            {
                var m = _moodles[i];
                if (m.Severity == MoodleSeverity.Green && _moodles.Count > 1) continue;
                Rect mr = new Rect(navX, moodleY, 290f, 38f);
                DrawSolidRect(mr, new Color(0.085f, 0.095f, 0.105f, 0.82f));
                Color sevCol = GetSeverityColor(m.Severity);
                DrawSolidRect(new Rect(mr.x, mr.y, 5f, mr.height), sevCol);
                GUI.Label(new Rect(mr.x + 12, mr.y + 2, 272, 18), m.TitleUk, _headerLabelStyle);
                GUI.Label(new Rect(mr.x + 12, mr.y + 18, 272, 18), m.DetailUk, _smallLabelStyle);
                moodleY += 42f;
                shownMoodles++;
            }

            // D. Interaction Prompt above Hotbar
            if (!string.IsNullOrEmpty(player.ActiveInteractionPromptUk))
            {
                Rect promptRect = new Rect((refW - 660f) * 0.5f, refH - 146f, 660f, 34f);
                GUI.Box(promptRect, GUIContent.none, _panelStyle);
                DrawSolidRect(new Rect(promptRect.x, promptRect.y, 4f, promptRect.height), GameConstants.MoodleYellow);
                GUI.Label(new Rect(promptRect.x + 12, promptRect.y + 7, 636, 22), player.ActiveInteractionPromptUk, _headerLabelStyle);
            }

            // Reloading bar
            if (player.Combat != null && player.Combat.IsReloading)
            {
                Rect relRect = new Rect((refW - 280f) * 0.5f, refH - 178f, 280f, 22f);
                DrawBar(relRect, "ПЕРЕЗАРЯДКА ЗБРОЇ...", player.Combat.ReloadProgressNormalized, GameConstants.MoodleYellow);
            }

            // E. Bottom 6-Slot Hotbar + Active Weapon Telemetry
            float hotbarW = 6 * 68f + 220f;
            float hotbarX = leftHanded ? refW - hotbarW - 24f : 24f;
            if (!leftHanded) hotbarX = (refW - hotbarW) * 0.5f; // Centered standard, left/right shift when mirrored

            Rect hotbarPanel = new Rect(hotbarX, refH - 96f, hotbarW, 80f);
            GUI.Box(hotbarPanel, GUIContent.none, _panelStyle);
            hovered |= hotbarPanel.Contains(guiMouse);

            var inv = player.Inventory;
            for (int i = 0; i < InventorySystem.HotbarSize; i++)
            {
                Rect slotRect = new Rect(hotbarPanel.x + 10 + i * 66f, hotbarPanel.y + 10f, 60f, 60f);
                bool active = inv.ActiveHotbarIndex == i;
                GUI.DrawTexture(slotRect, active ? _texSlotSelected : _texSlotBg);

                var item = i < inv.Slots.Count ? inv.Slots[i] : null;
                if (item?.Definition != null)
                {
                    DrawSpriteGui(new Rect(slotRect.x + 8, slotRect.y + 8, 44, 44), item.Definition.GetIcon());
                    if (item.Quantity > 1)
                        GUI.Label(new Rect(slotRect.x + 34, slotRect.y + 40, 26, 18), $"x{item.Quantity}", _smallLabelStyle);
                    if (item.Definition.HasDurability)
                    {
                        float durPct = Mathf.Clamp01(item.Durability / item.Definition.MaxDurability);
                        DrawSolidRect(new Rect(slotRect.x + 4, slotRect.y + 53, 52 * durPct, 4),
                            durPct > 0.35f ? GameConstants.MoodleGreen : GameConstants.MoodleRed);
                    }
                }
                GUI.Label(new Rect(slotRect.x + 4, slotRect.y + 2, 18, 16), $"{i + 1}", _smallLabelStyle);

                if (GUI.Button(slotRect, GUIContent.none, GUIStyle.none))
                {
                    inv.SelectHotbarSlot(i);
                    if (item?.Definition != null && item.Definition.Category != ItemCategory.MeleeWeapon &&
                        item.Definition.Category != ItemCategory.RangedWeapon)
                    {
                        if (player.UseInventorySlot(i, out var note) && note != null)
                        {
                            _activeReadingNote = note;
                            _journalSubTab = 2;
                            CurrentModal = ActiveModalWindow.ProfileAndJournal;
                        }
                    }
                }
            }

            // Equipped weapon info box inside hotbar
            float wInfoX = hotbarPanel.x + 14 + InventorySystem.HotbarSize * 66f;
            var eq = inv.GetActiveEquippedItem();
            if (eq?.Definition != null)
            {
                GUI.Label(new Rect(wInfoX, hotbarPanel.y + 10, 196, 20), eq.Definition.NameUk, _headerLabelStyle);
                if (eq.Definition.Category == ItemCategory.RangedWeapon)
                {
                    int reserve = inv.CountAmmo(eq.Definition.RequiredAmmo);
                    GUI.Label(new Rect(wInfoX, hotbarPanel.y + 32, 196, 20),
                        $"Набої: {eq.AmmoInMag}/{eq.Definition.MagazineSize} (+{reserve}) [R]", _bodyLabelStyle);
                    GUI.Label(new Rect(wInfoX, hotbarPanel.y + 52, 196, 18),
                        $"Розкид: {(eq.Definition.BaseSpreadDegrees + h.AimSpreadPenaltyDegrees):F1}° | Стан: {eq.Durability:F0}%", _smallLabelStyle);
                }
                else
                {
                    GUI.Label(new Rect(wInfoX, hotbarPanel.y + 34, 196, 36),
                        $"Вага: {inv.CurrentWeightKg:F1}/{inv.MaxWeightKg:F0} кг\n[V] Поштовх | [Q] Бинт", _smallLabelStyle);
                }
            }
            else
            {
                GUI.Label(new Rect(wInfoX, hotbarPanel.y + 12, 196, 20), "Без зброї (Рукопаш)", _headerLabelStyle);
                GUI.Label(new Rect(wInfoX, hotbarPanel.y + 34, 196, 36),
                    $"Вага: {inv.CurrentWeightKg:F1}/{inv.MaxWeightKg:F0} кг\n[ЛКМ] Удар | [V] Поштовх", _smallLabelStyle);
            }

            return hovered;
        }

        // ====================================================================
        // 2. MODAL: GRID INVENTORY + CONTAINER LOOT + SURVIVAL CRAFTING
        // ====================================================================

        private void DrawInventoryAndCraftingModal(float refW, float refH, PlayerController player)
        {
            Rect win = new Rect((refW - 1080f) * 0.5f, (refH - 660f) * 0.5f, 1080f, 660f);
            GUI.Box(win, GUIContent.none, _panelStyle);
            DrawHeaderBar(new Rect(win.x, win.y, win.width, 38f), "ІНВЕНТАР, РЕСУРСИ ТА ВИЖИВАННЯ", () =>
            {
                player.OpenWorldContainer = null;
                CurrentModal = ActiveModalWindow.None;
            });

            var inv = player.Inventory;
            float leftX = win.x + 18f;
            float topY = win.y + 52f;

            // Weight bar
            Color wCol = inv.IsOverencumbered ? GameConstants.MoodleRed : inv.EncumbranceRatio > 0.8f ? GameConstants.MoodleYellow : GameConstants.ColorOlive;
            DrawBar(new Rect(leftX, topY, 490f, 24f),
                $"ЗАВАНТАЖЕНІСТЬ: {inv.CurrentWeightKg:F2} / {inv.MaxWeightKg:F1} кг {(inv.HasBackpackEquipped ? "(Рюкзак РД)" : "(Базовий)")}",
                Mathf.Clamp01(inv.CurrentWeightKg / inv.MaxWeightKg), wCol);

            // Slot Grid (4 columns x 6 rows max = 24 slots)
            int cols = 6;
            float slotSize = 74f;
            float gap = 8f;
            for (int i = 0; i < inv.MaxSlots; i++)
            {
                int r = i / cols;
                int c = i % cols;
                Rect sr = new Rect(leftX + c * (slotSize + gap), topY + 38f + r * (slotSize + gap), slotSize, slotSize);
                bool sel = _selectedInvSlot == i;
                GUI.DrawTexture(sr, sel ? _texSlotSelected : _texSlotBg);

                var item = inv.Slots[i];
                if (item?.Definition != null)
                {
                    DrawSpriteGui(new Rect(sr.x + 11, sr.y + 8, 52, 52), item.Definition.GetIcon());
                    if (item.Quantity > 1)
                        GUI.Label(new Rect(sr.x + 42, sr.y + 52, 30, 18), $"x{item.Quantity}", _headerLabelStyle);
                    if (item.Definition.IsPerishable && item.FreshnessHoursRemaining > 0f)
                    {
                        Color fCol = item.FreshnessHoursRemaining < 8f ? GameConstants.MoodleRed : GameConstants.MoodleGreen;
                        DrawSolidRect(new Rect(sr.x + 4, sr.y + 66, 66 * Mathf.Clamp01(item.FreshnessHoursRemaining / item.Definition.ShelfLifeHours), 4), fCol);
                    }
                }
                if (i < InventorySystem.HotbarSize)
                    GUI.Label(new Rect(sr.x + 4, sr.y + 2, 24, 16), $"[{i + 1}]", _smallLabelStyle);

                if (GUI.Button(sr, GUIContent.none, GUIStyle.none))
                {
                    if (Event.current.button == 1 && item != null)
                    {
                        UseSelectedSlot(player, i);
                    }
                    _selectedInvSlot = i;
                }
            }

            // Selected Item Inspector below Grid
            Rect inspRect = new Rect(leftX, topY + 380f, 490f, 206f);
            GUI.Box(inspRect, GUIContent.none, _panelStyle);
            var selItem = (_selectedInvSlot >= 0 && _selectedInvSlot < inv.Slots.Count) ? inv.Slots[_selectedInvSlot] : null;
            if (selItem?.Definition != null)
            {
                GUI.Label(new Rect(inspRect.x + 12, inspRect.y + 8, 466, 22),
                    $"{selItem.Definition.NameUk}  ({selItem.TotalWeightKg:F2} кг)", _headerLabelStyle);
                string extra = selItem.Definition.IsPerishable && selItem.FreshnessHoursRemaining > 0
                    ? $"\nСвіжість: ще {selItem.FreshnessHoursRemaining:F1} год."
                    : selItem.Definition.HasDurability ? $"\nМіцність: {selItem.Durability:F0}/{selItem.Definition.MaxDurability:F0}" : "";
                GUI.Label(new Rect(inspRect.x + 12, inspRect.y + 34, 466, 96),
                    selItem.Definition.DescriptionUk + extra, _bodyLabelStyle);

                if (GUI.Button(new Rect(inspRect.x + 12, inspRect.y + 148, 152, 36), "Використати / Взяти", _buttonStyle))
                {
                    UseSelectedSlot(player, _selectedInvSlot);
                }
                if (GUI.Button(new Rect(inspRect.x + 172, inspRect.y + 148, 152, 36), "У швидкий слот [1]", _buttonStyle))
                {
                    inv.SwapSlots(_selectedInvSlot, inv.ActiveHotbarIndex);
                    _selectedInvSlot = inv.ActiveHotbarIndex;
                }
                if (GUI.Button(new Rect(inspRect.x + 332, inspRect.y + 148, 144, 36), "Викинути (x1)", _buttonStyle))
                {
                    player.DropInventorySlotToGround(_selectedInvSlot, 1);
                }
            }
            else
            {
                GUI.Label(new Rect(inspRect.x + 12, inspRect.y + 16, 460, 60),
                    "Оберіть предмет у сітці (ПКМ — швидке використання).", _bodyLabelStyle);
            }

            // RIGHT COLUMN:Either Open World Container OR Survival Crafting
            float rightX = win.x + 530f;
            Rect rightRect = new Rect(rightX, topY, 532f, 586f);
            GUI.Box(rightRect, GUIContent.none, _panelStyle);

            if (player.OpenWorldContainer != null)
            {
                DrawOpenContainerPanel(rightRect, player, player.OpenWorldContainer);
            }
            else
            {
                DrawCraftingPanel(rightRect, player);
            }
        }

        private void UseSelectedSlot(PlayerController player, int slotIdx)
        {
            if (player.UseInventorySlot(slotIdx, out var note) && note != null)
            {
                _activeReadingNote = note;
                _journalSubTab = 2;
                CurrentModal = ActiveModalWindow.ProfileAndJournal;
            }
        }

        private void DrawOpenContainerPanel(Rect area, PlayerController player, WorldContainer cont)
        {
            GUI.Label(new Rect(area.x + 14, area.y + 10, 340, 24),
                $"ОБШУК: {cont.ContainerTitleUk.ToUpper()}", _headerLabelStyle);

            if (GUI.Button(new Rect(area.x + 360, area.y + 8, 158, 28), "Забрати все", _buttonStyle))
            {
                for (int i = cont.Items.Count - 1; i >= 0; i--)
                {
                    if (player.Inventory.TryAddItem(cont.Items[i]))
                        cont.Items.RemoveAt(i);
                }
            }

            if (cont.IsRefrigerated)
            {
                bool powered = GameManager.Instance != null && GameManager.Instance.IsPowerGridOnline;
                GUI.Label(new Rect(area.x + 14, area.y + 38, 490, 20),
                    powered ? "Холодильна камера працює (продукти зберігають свіжість)." : "Знеструмлено! Їжа всередині швидко псується.",
                    _smallLabelStyle);
            }

            float y = area.y + 68f;
            if (cont.Items.Count == 0)
            {
                GUI.Label(new Rect(area.x + 14, y, 400, 30), "Контейнер порожній.", _bodyLabelStyle);
            }
            else
            {
                for (int i = 0; i < cont.Items.Count; i++)
                {
                    var it = cont.Items[i];
                    if (it?.Definition == null) continue;
                    Rect row = new Rect(area.x + 12, y, 508f, 54f);
                    GUI.DrawTexture(row, _texSlotBg);
                    DrawSpriteGui(new Rect(row.x + 8, row.y + 7, 40, 40), it.Definition.GetIcon());
                    GUI.Label(new Rect(row.x + 58, row.y + 6, 310, 20),
                        $"{it.Definition.NameUk} x{it.Quantity} ({it.TotalWeightKg:F2} кг)", _headerLabelStyle);
                    GUI.Label(new Rect(row.x + 58, row.y + 26, 310, 22), it.Definition.DescriptionUk, _smallLabelStyle);

                    if (GUI.Button(new Rect(row.x + 382, row.y + 11, 116, 32), "Взяти", _buttonStyle))
                    {
                        if (player.Inventory.TryAddItem(it))
                        {
                            cont.Items.RemoveAt(i);
                            AudioManager.Instance?.PlayUi();
                            break;
                        }
                    }
                    y += 60f;
                }
            }

            if (GUI.Button(new Rect(area.x + 14, area.y + area.height - 44f, 220f, 32f), "Перейти до Крафту ->", _buttonStyle))
            {
                player.OpenWorldContainer = null;
            }
        }

        private void DrawCraftingPanel(Rect area, PlayerController player)
        {
            string heatStatus = player.IsNearHeatSource ? "ВОГНИЩЕ ПОРУЧ (Активне)" : "Немає вогню поруч";
            GUI.Label(new Rect(area.x + 14, area.y + 10, 330, 22), "КРАФТ, КИП'ЯТІННЯ ТА РЕМОНТ", _headerLabelStyle);
            DrawStatusPill(new Rect(area.x + 315, area.y + 8, 204, 24), heatStatus,
                player.IsNearHeatSource ? GameConstants.MoodleGreen : GameConstants.ColorConcrete);

            if (GUI.Button(new Rect(area.x + 14, area.y + 40, 504, 30),
                "Відремонтувати зброю в руках (1x Скотч або 2x Металобрухт)", _buttonStyle))
            {
                CraftingSystem.TryRepairEquippedWeapon(player.Inventory);
            }

            var recipes = CraftingSystem.Recipes;
            Rect viewRect = new Rect(area.x + 10, area.y + 78, 512f, 496f);
            Rect contentRect = new Rect(0, 0, 490f, recipes.Count * 82f + 10f);
            _craftScroll = GUI.BeginScrollView(viewRect, _craftScroll, contentRect);

            for (int i = 0; i < recipes.Count; i++)
            {
                var r = recipes[i];
                Rect card = new Rect(4, i * 82f, 482f, 76f);
                bool canMake = CraftingSystem.CanCraft(r, player.Inventory, player.IsNearHeatSource, out string failReason);
                GUI.DrawTexture(card, canMake ? _texSlotSelected : _texSlotBg);

                var resDef = ItemDatabase.Get(r.ResultItemId);
                if (resDef != null)
                    DrawSpriteGui(new Rect(card.x + 8, card.y + 14, 46, 46), resDef.GetIcon());

                GUI.Label(new Rect(card.x + 62, card.y + 6, 296, 20), r.TitleUk, _headerLabelStyle);

                string ingText = "";
                for (int k = 0; k < r.Ingredients.Count; k++)
                {
                    var ing = r.Ingredients[k];
                    var d = ItemDatabase.Get(ing.ItemId);
                    ingText += $"{(k > 0 ? " + " : "")}{d?.NameUk ?? ing.ItemId} ({player.Inventory.CountItem(ing.ItemId)}/{ing.Count})";
                }
                if (r.RequiresHeatSource) ingText += " [Вогонь]";

                GUI.Label(new Rect(card.x + 62, card.y + 26, 296, 44),
                    $"{ingText}\n{(canMake ? r.DescriptionUk : failReason)}", _smallLabelStyle);

                if (GUI.Button(new Rect(card.x + 368, card.y + 20, 104, 36), "Створити", _buttonStyle))
                {
                    CraftingSystem.ExecuteCraft(r, player.Inventory, player.IsNearHeatSource);
                }
            }

            GUI.EndScrollView();
        }

        // ====================================================================
        // 3. MODAL: 6-ZONE ANATOMICAL MEDICINE PAPERDOLL (DAYZ SYSTEM)
        // ====================================================================

        private void DrawAnatomicalMedicineModal(float refW, float refH, PlayerController player)
        {
            Rect win = new Rect((refW - 960f) * 0.5f, (refH - 620f) * 0.5f, 960f, 620f);
            GUI.Box(win, GUIContent.none, _panelStyle);
            DrawHeaderBar(new Rect(win.x, win.y, win.width, 38f),
                "АНАТОМІЧНА МЕДИЦИНА (6 ЗОН ТІЛА) ТА ХІРУРГІЯ", () => CurrentModal = ActiveModalWindow.None);

            var h = player.Health;
            var inv = player.Inventory;

            // Left Side: Realistic Anatomical Human Silhouette Paperdoll (Project Zomboid / DayZ clinical style)
            Rect bodyBox = new Rect(win.x + 20, win.y + 54, 380, 546);
            GUI.Box(bodyBox, GUIContent.none, _panelStyle);
            GUI.Label(new Rect(bodyBox.x + 14, bodyBox.y + 10, 352, 22), "АНАТОМІЧНА СХЕМА ТІЛА (КЛІК ПО ЗОНІ)", _headerLabelStyle);

            Rect figureStage = new Rect(bodyBox.x + 12, bodyBox.y + 36, 356, 376);
            DrawSolidRect(figureStage, new Color(0.068f, 0.080f, 0.090f, 0.96f));
            DrawRectOutline(figureStage, new Color(0.24f, 0.28f, 0.29f, 0.9f), 1f);

            // Subtle clinical grid lines behind silhouette
            for (int gx = 1; gx < 8; gx++)
                DrawSolidRect(new Rect(figureStage.x + gx * (figureStage.width / 8f), figureStage.y + 1, 1f, figureStage.height - 2), new Color(1f, 1f, 1f, 0.03f));
            for (int gy = 1; gy < 9; gy++)
                DrawSolidRect(new Rect(figureStage.x + 1, figureStage.y + gy * (figureStage.height / 9f), figureStage.width - 2, 1f), new Color(1f, 1f, 1f, 0.03f));

            UpdateBodySilhouetteTexture(h);
            Rect silRect = new Rect(figureStage.x + (figureStage.width - 216f) * 0.5f, figureStage.y + 10f, 216f, 354f);
            if (_bodySilhouetteTex != null)
                GUI.DrawTexture(silRect, _bodySilhouetteTex, ScaleMode.StretchToFill);

            // Direct clickable anatomical hitboxes over the silhouette
            DrawBodySilhouetteHitbox(new Rect(silRect.x + silRect.width * 0.36f, silRect.y + silRect.height * 0.01f, silRect.width * 0.28f, silRect.height * 0.19f), BodyZone.Head);
            DrawBodySilhouetteHitbox(new Rect(silRect.x + silRect.width * 0.31f, silRect.y + silRect.height * 0.20f, silRect.width * 0.38f, silRect.height * 0.30f), BodyZone.Torso);
            DrawBodySilhouetteHitbox(new Rect(silRect.x + silRect.width * 0.07f, silRect.y + silRect.height * 0.20f, silRect.width * 0.24f, silRect.height * 0.41f), BodyZone.LeftArm);
            DrawBodySilhouetteHitbox(new Rect(silRect.x + silRect.width * 0.69f, silRect.y + silRect.height * 0.20f, silRect.width * 0.24f, silRect.height * 0.41f), BodyZone.RightArm);
            DrawBodySilhouetteHitbox(new Rect(silRect.x + silRect.width * 0.29f, silRect.y + silRect.height * 0.50f, silRect.width * 0.21f, silRect.height * 0.48f), BodyZone.LeftLeg);
            DrawBodySilhouetteHitbox(new Rect(silRect.x + silRect.width * 0.50f, silRect.y + silRect.height * 0.50f, silRect.width * 0.21f, silRect.height * 0.48f), BodyZone.RightLeg);

            // Compact PZ-style clinical callout pills around the silhouette for instant readability & easy clicking
            DrawBodyCalloutTag(new Rect(figureStage.x + 8, figureStage.y + 12, 114, 42), BodyZone.Head, h,
                new Vector2(figureStage.x + 122, figureStage.y + 33), new Vector2(silRect.x + silRect.width * 0.46f, silRect.y + silRect.height * 0.10f));
            DrawBodyCalloutTag(new Rect(figureStage.x + figureStage.width - 122, figureStage.y + 12, 114, 42), BodyZone.Torso, h,
                new Vector2(figureStage.x + figureStage.width - 122, figureStage.y + 33), new Vector2(silRect.x + silRect.width * 0.54f, silRect.y + silRect.height * 0.31f));
            DrawBodyCalloutTag(new Rect(figureStage.x + 8, figureStage.y + 148, 98, 46), BodyZone.LeftArm, h,
                new Vector2(figureStage.x + 106, figureStage.y + 170), new Vector2(silRect.x + silRect.width * 0.22f, silRect.y + silRect.height * 0.40f));
            DrawBodyCalloutTag(new Rect(figureStage.x + figureStage.width - 106, figureStage.y + 148, 98, 46), BodyZone.RightArm, h,
                new Vector2(figureStage.x + figureStage.width - 106, figureStage.y + 170), new Vector2(silRect.x + silRect.width * 0.78f, silRect.y + silRect.height * 0.40f));
            DrawBodyCalloutTag(new Rect(figureStage.x + 8, figureStage.y + 286, 102, 46), BodyZone.LeftLeg, h,
                new Vector2(figureStage.x + 110, figureStage.y + 308), new Vector2(silRect.x + silRect.width * 0.39f, silRect.y + silRect.height * 0.73f));
            DrawBodyCalloutTag(new Rect(figureStage.x + figureStage.width - 110, figureStage.y + 286, 102, 46), BodyZone.RightLeg, h,
                new Vector2(figureStage.x + figureStage.width - 110, figureStage.y + 308), new Vector2(silRect.x + silRect.width * 0.61f, silRect.y + silRect.height * 0.73f));

            // On-body visual wound/bandage/fracture markers
            DrawLimbOverlayMarker(new Vector2(silRect.x + silRect.width * 0.50f, silRect.y + silRect.height * 0.10f), BodyZone.Head, h);
            DrawLimbOverlayMarker(new Vector2(silRect.x + silRect.width * 0.50f, silRect.y + silRect.height * 0.34f), BodyZone.Torso, h);
            DrawLimbOverlayMarker(new Vector2(silRect.x + silRect.width * 0.19f, silRect.y + silRect.height * 0.41f), BodyZone.LeftArm, h);
            DrawLimbOverlayMarker(new Vector2(silRect.x + silRect.width * 0.81f, silRect.y + silRect.height * 0.41f), BodyZone.RightArm, h);
            DrawLimbOverlayMarker(new Vector2(silRect.x + silRect.width * 0.39f, silRect.y + silRect.height * 0.70f), BodyZone.LeftLeg, h);
            DrawLimbOverlayMarker(new Vector2(silRect.x + silRect.width * 0.61f, silRect.y + silRect.height * 0.70f), BodyZone.RightLeg, h);

            // Systemic Overview under silhouette
            GUI.Label(new Rect(bodyBox.x + 14, bodyBox.y + 422, 352, 114),
                $"Крововтрата: {h.TotalBleedRateMlPerSec:F1} мл/с  |  Об'єм крові: {h.BloodMl:F0} мл\n" +
                $"Больовий шок: {h.EffectivePain:F0}%  |  Системний сепсис: {h.SystemicSepsis:F0}%\n" +
                $"Швидкість руху: {(h.MovementSpeedMultiplier * 100f):F0}%  |  Штраф прицілу: +{h.AimSpreadPenaltyDegrees:F1}°\n" +
                $"Температура тіла: {h.BodyTempC:F1}°C  |  Вологість: {h.ClothingWetness:F0}%",
                _bodyLabelStyle);

            // Right Side: Selected Zone Diagnostics & Surgical Procedures
            Rect diagBox = new Rect(win.x + 416, win.y + 54, 524, 546);
            GUI.Box(diagBox, GUIContent.none, _panelStyle);

            var zs = h.GetZone(_selectedBodyZone);
            GUI.Label(new Rect(diagBox.x + 16, diagBox.y + 12, 490, 24),
                $"ОБРАНА ЗОНА: {_selectedBodyZone.ToUkrainian().ToUpper()}  (Цілісність: {zs.ZoneHealth:F0}%)", _headerLabelStyle);

            DrawBar(new Rect(diagBox.x + 16, diagBox.y + 42, 490, 20),
                $"Стан тканин: {zs.ZoneHealth:F0}/100", zs.ZoneHealth / 100f, GetSeverityColor(zs.GetZoneSeverity()));

            Rect woundsArea = new Rect(diagBox.x + 14, diagBox.y + 70, 496, 206);
            float contentH = (zs.IsFractured ? 36f : 0f) + Mathf.Max(40f, zs.Wounds.Count * 68f + 6f);
            _medWoundScroll = GUI.BeginScrollView(woundsArea, _medWoundScroll, new Rect(0, 0, 476, contentH));

            float wy = 2f;
            if (zs.IsFractured)
            {
                DrawStatusPill(new Rect(2, wy, 470, 28),
                    zs.IsSplinted ? "ПЕРЕЛОМ КІСТКИ (Накладено шину — зростається)" : "ПЕРЕЛОМ КІНЦІВКИ! Потрібна фіксуюча шина!",
                    zs.IsSplinted ? GameConstants.MoodleYellow : GameConstants.MoodleRed);
                wy += 34f;
            }

            if (zs.Wounds.Count == 0 && !zs.IsFractured)
            {
                GUI.Label(new Rect(6, wy + 4, 464, 34), "Ушкоджень у цій анатомічній зоні не виявлено. Стан задовільний.", _bodyLabelStyle);
            }
            else
            {
                for (int i = 0; i < zs.Wounds.Count; i++)
                {
                    var w = zs.Wounds[i];
                    Rect wr = new Rect(2, wy, 470, 62);
                    GUI.DrawTexture(wr, _texSlotBg);
                    Color stripeCol = w.Type == WoundType.Bite ? new Color(0.92f, 0.14f, 0.14f, 1f)
                        : w.Type == WoundType.DeepWound || w.Type == WoundType.BulletWound ? GameConstants.MoodleRed
                        : w.Type == WoundType.Laceration ? new Color(0.88f, 0.42f, 0.16f, 1f)
                        : GameConstants.MoodleYellow;
                    DrawSolidRect(new Rect(wr.x, wr.y, 5f, wr.height), stripeCol);

                    string bState = w.Bandage == BandageQuality.SterileBandage ? "Стерильний бинт"
                        : w.Bandage == BandageQuality.DirtyRag ? "Брудна ганчірка [!]"
                        : "НЕ ПЕРЕВ'ЯЗАНО";
                    string sutureTxt = w.RequiresSuture ? (w.IsSutured ? " | Зашито" : " | ПОТРІБНІ ШВИ!") : "";
                    string biteHint = w.Type == WoundType.Bite && !w.IsDisinfected ? " [ДЕЗІНФІКУЙТЕ!]" : "";
                    GUI.Label(new Rect(wr.x + 12, wr.y + 4, 452, 20),
                        $"{w.Type.ToUkrainian().ToUpper()} — {bState}{sutureTxt}{biteHint}", _headerLabelStyle);
                    GUI.Label(new Rect(wr.x + 12, wr.y + 26, 452, 32),
                        $"Кровотеча: {w.EffectiveBleedMlPerSec:F1} мл/с | Дезінфекція: {(w.IsDisinfected ? "Так" : "Ні")}\n" +
                        $"Локальна інфекція: {w.LocalInfection:F0}% | Загоєння: {w.HealProgress:F0}%",
                        _smallLabelStyle);
                    wy += 68f;
                }
            }
            GUI.EndScrollView();

            // Surgical & Medical Action Buttons
            float btnY = diagBox.y + 308f;
            GUI.Label(new Rect(diagBox.x + 16, btnY - 24, 490, 22), "ДОСТУПНІ МЕДИЧНІ МАНІПУЛЯЦІЇ:", _headerLabelStyle);

            int disinfCount = inv.CountItem("antiseptic") + inv.CountItem("herbal_poultice");
            if (GUI.Button(new Rect(diagBox.x + 16, btnY, 240, 36),
                $"1. Дезінфікувати рану ({disinfCount})", _buttonStyle))
            {
                if (inv.CountItem("antiseptic") > 0 && h.DisinfectZone(_selectedBodyZone))
                {
                    inv.ConsumeItem("antiseptic", 1);
                }
                else if (inv.CountItem("herbal_poultice") > 0 && h.DisinfectZone(_selectedBodyZone))
                {
                    inv.ConsumeItem("herbal_poultice", 1);
                    h.TakePainkillers(24f);
                    h.TakeAntibiotics(18f);
                    GameEvents.RaiseToast("Рану оброблено трав'яною припаркою!", MoodleSeverity.Green);
                }
                else
                {
                    GameEvents.RaiseToast("Немає антисептика чи трав'яної припарки, або зона не потребує обробки.", MoodleSeverity.Yellow);
                }
            }

            if (GUI.Button(new Rect(diagBox.x + 266, btnY, 240, 36),
                $"2. Зашити глибоку рану ({inv.CountItem("suture_kit")})", _buttonStyle))
            {
                if (inv.CountItem("suture_kit") > 0 && h.SutureZone(_selectedBodyZone))
                    inv.ConsumeItem("suture_kit", 1);
                else
                    GameEvents.RaiseToast("Немає шовного набору або немає глибоких ран у цій зоні.", MoodleSeverity.Yellow);
            }

            if (GUI.Button(new Rect(diagBox.x + 16, btnY + 44, 240, 36),
                $"3. Стерильний бинт ({inv.CountItem("sterile_bandage")})", _buttonStyle))
            {
                if (inv.CountItem("sterile_bandage") > 0 && h.BandageZone(_selectedBodyZone, BandageQuality.SterileBandage))
                    inv.ConsumeItem("sterile_bandage", 1);
                else
                    GameEvents.RaiseToast("Немає стерильного бинта або відкритих ран.", MoodleSeverity.Yellow);
            }

            if (GUI.Button(new Rect(diagBox.x + 266, btnY + 44, 240, 36),
                $"4. Брудна ганчірка ({inv.CountItem("dirty_rag")}) [!]", _buttonStyle))
            {
                if (inv.CountItem("dirty_rag") > 0 && h.BandageZone(_selectedBodyZone, BandageQuality.DirtyRag))
                    inv.ConsumeItem("dirty_rag", 1);
                else
                    GameEvents.RaiseToast("Немає ганчірок або відкритих ран.", MoodleSeverity.Yellow);
            }

            if (GUI.Button(new Rect(diagBox.x + 16, btnY + 88, 240, 36),
                $"5. Накласти шину ({inv.CountItem("splint")})", _buttonStyle))
            {
                if (inv.CountItem("splint") > 0 && h.ApplySplint(_selectedBodyZone))
                    inv.ConsumeItem("splint", 1);
                else
                    GameEvents.RaiseToast("Потрібна шина та наявний перелом у цій зоні.", MoodleSeverity.Yellow);
            }

            if (GUI.Button(new Rect(diagBox.x + 266, btnY + 88, 240, 36),
                $"6. Прийняти знеболювальне ({inv.CountItem("painkillers")})", _buttonStyle))
            {
                if (inv.ConsumeItem("painkillers", 1)) h.TakePainkillers();
                else GameEvents.RaiseToast("Знеболювальне відсутнє в рюкзаку!", MoodleSeverity.Yellow);
            }

            if (GUI.Button(new Rect(diagBox.x + 16, btnY + 132, 490, 36),
                $"7. Прийняти антибіотики проти сепсису ({inv.CountItem("antibiotics")})", _buttonStyle))
            {
                if (inv.ConsumeItem("antibiotics", 1)) h.TakeAntibiotics();
                else GameEvents.RaiseToast("Антибіотики відсутні! Шукайте в Аптеці «Фарма-7».", MoodleSeverity.Yellow);
            }
        }

        private void DrawBodySilhouetteHitbox(Rect r, BodyZone zone)
        {
            if (GUI.Button(r, GUIContent.none, GUIStyle.none))
            {
                _selectedBodyZone = zone;
                _bodyTexRefreshTimer = 0f;
                AudioManager.Instance?.PlayUi();
            }
        }

        private void DrawBodyCalloutTag(Rect r, BodyZone zone, AnatomicalHealthSystem h, Vector2 lineFrom, Vector2 lineTo)
        {
            var status = h.GetZone(zone);
            Color col = GetSeverityColor(status.GetZoneSeverity());
            bool selected = _selectedBodyZone == zone;

            // Subtle horizontal/stepped leader line to body part
            DrawSolidRect(new Rect(Mathf.Min(lineFrom.x, lineTo.x), lineFrom.y, Mathf.Abs(lineTo.x - lineFrom.x), 1f),
                new Color(col.r, col.g, col.b, selected ? 0.85f : 0.40f));

            DrawSolidRect(r, selected
                ? new Color(col.r * 0.42f, col.g * 0.42f, col.b * 0.42f, 0.94f)
                : new Color(0.11f, 0.125f, 0.135f, 0.90f));
            DrawSolidRect(new Rect(r.x, r.y, 4f, r.height), col);
            DrawRectOutline(r, selected ? Color.white : new Color(col.r, col.g, col.b, 0.55f), selected ? 1.5f : 1f);

            string shortName = zone switch
            {
                BodyZone.LeftArm => "Л. рука",
                BodyZone.RightArm => "П. рука",
                BodyZone.LeftLeg => "Л. нога",
                BodyZone.RightLeg => "П. нога",
                _ => zone.ToUkrainian()
            };

            string tagBadge = GetZoneShortWoundTag(status);
            string line2 = string.IsNullOrEmpty(tagBadge) ? $"{status.ZoneHealth:F0}% ОК" : $"{status.ZoneHealth:F0}% • {tagBadge}";
            GUI.Label(new Rect(r.x + 8, r.y + 4, r.width - 10, 18), shortName, _headerLabelStyle);
            GUI.Label(new Rect(r.x + 8, r.y + 22, r.width - 10, 18), line2, _smallLabelStyle);

            if (GUI.Button(r, GUIContent.none, GUIStyle.none))
            {
                _selectedBodyZone = zone;
                _bodyTexRefreshTimer = 0f;
                AudioManager.Instance?.PlayUi();
            }
        }

        private void DrawLimbOverlayMarker(Vector2 pos, BodyZone zone, AnatomicalHealthSystem h)
        {
            var status = h.GetZone(zone);
            if (status.Wounds.Count == 0 && !status.IsFractured) return;

            bool hasBite = false;
            bool allBandaged = status.Wounds.Count > 0;
            for (int i = 0; i < status.Wounds.Count; i++)
            {
                if (status.Wounds[i].Type == WoundType.Bite) hasBite = true;
                if (status.Wounds[i].Bandage == BandageQuality.None) allBandaged = false;
            }

            float pulse = status.HasOpenBleeding ? (0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 8f)) : 1f;
            Color badgeCol = hasBite ? new Color(0.95f, 0.12f, 0.12f, pulse)
                : status.HasOpenBleeding ? new Color(0.86f, 0.18f, 0.15f, pulse)
                : status.IsFractured && !status.IsSplinted ? GameConstants.MoodleRed
                : allBandaged ? new Color(0.86f, 0.88f, 0.84f, 0.92f)
                : GameConstants.MoodleYellow;

            string symbol = hasBite ? "У" : status.IsFractured ? "П" : allBandaged ? "+" : "!";
            Rect dot = new Rect(pos.x - 9f, pos.y - 9f, 18f, 18f);
            DrawSolidRect(dot, badgeCol);
            DrawRectOutline(dot, Color.black, 1f);
            GUI.Label(new Rect(dot.x + 4f, dot.y + 1f, 12f, 16f), symbol, _smallLabelStyle);
        }

        private static string GetZoneShortWoundTag(BodyZoneStatus status)
        {
            if (status.IsFractured && !status.IsSplinted) return "ПЕРЕЛОМ";
            for (int i = 0; i < status.Wounds.Count; i++)
                if (status.Wounds[i].Type == WoundType.Bite) return "УКУС!";
            if (status.HasOpenBleeding) return "КРОВ";
            if (status.Wounds.Count > 0) return status.Wounds[0].Type switch
            {
                WoundType.DeepWound => "ГЛИБ.",
                WoundType.Laceration => "РВАНА",
                WoundType.Scratch => "ПОДР.",
                _ => $"РАНИ:{status.Wounds.Count}"
            };
            if (status.IsFractured) return "ШИНА";
            return string.Empty;
        }

        private void EnsureBodySilhouetteMasks()
        {
            if (_bodyZoneMask != null && _bodySilhouetteTex != null) return;

            _bodySilhouetteTex = new Texture2D(BodyTexW, BodyTexH, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            _bodyZoneMask = new sbyte[BodyTexW * BodyTexH];
            _bodyShadeMask = new byte[BodyTexW * BodyTexH];
            _bodyOutlineMask = new bool[BodyTexW * BodyTexH];
            _bodyPixels = new Color32[BodyTexW * BodyTexH];

            for (int y = 0; y < BodyTexH; y++)
            {
                float v = 1f - (y / (float)(BodyTexH - 1)); // 0 = top of head, 1 = bottom of feet
                for (int x = 0; x < BodyTexW; x++)
                {
                    float u = (x / (float)(BodyTexW - 1)) * 2f - 1f; // -1..+1
                    int idx = y * BodyTexW + x;
                    EvaluateAnatomicalSilhouette(u, v, out sbyte zoneId, out float sdf);

                    if (sdf <= 0f)
                    {
                        _bodyZoneMask[idx] = zoneId;
                        float depth = Mathf.Clamp01(-sdf * 18f);
                        float directionalLight = Mathf.Clamp01(0.76f - u * 0.22f - (v - 0.35f) * 0.14f);
                        float contour = 0.56f + 0.44f * Mathf.Sqrt(depth);

                        // Subtle anatomical muscle / rib / joint definition
                        float detail = 1f;
                        if (zoneId == (sbyte)BodyZone.Torso)
                        {
                            float sternum = Mathf.Exp(-Mathf.Pow(u * 26f, 2f)) * (v > 0.23f && v < 0.44f ? 0.10f : 0f);
                            float pec = Mathf.Exp(-Mathf.Pow((v - 0.295f) * 48f, 2f)) * (Mathf.Abs(u) < 0.14f ? 0.08f : 0f);
                            float collar = Mathf.Exp(-Mathf.Pow((v - 0.215f + Mathf.Abs(u) * 0.06f) * 65f, 2f)) * (Mathf.Abs(u) < 0.17f ? 0.08f : 0f);
                            detail -= (sternum + pec + collar);
                        }
                        else if (zoneId == (sbyte)BodyZone.Head)
                        {
                            float neckShadow = Mathf.Exp(-Mathf.Pow((v - 0.158f) * 52f, 2f)) * 0.14f;
                            detail -= neckShadow;
                        }
                        else if (zoneId == (sbyte)BodyZone.LeftLeg || zoneId == (sbyte)BodyZone.RightLeg)
                        {
                            float knee = Mathf.Exp(-Mathf.Pow((v - 0.695f) * 42f, 2f)) * 0.09f;
                            detail -= knee;
                        }

                        float shade = Mathf.Clamp01(contour * directionalLight * detail);
                        _bodyShadeMask[idx] = (byte)Mathf.RoundToInt(shade * 255f);
                        _bodyOutlineMask[idx] = sdf > -0.015f;
                    }
                    else
                    {
                        _bodyZoneMask[idx] = -1;
                        _bodyShadeMask[idx] = 0;
                        _bodyOutlineMask[idx] = false;
                    }
                }
            }
        }

        private static void EvaluateAnatomicalSilhouette(float u, float v, out sbyte zoneId, out float bestSdf)
        {
            float dHead = SdfSmoothUnion(
                SdfEllipse(u, v, 0f, 0.082f, 0.132f, 0.064f),
                SdfEllipse(u, v, 0f, 0.122f, 0.098f, 0.044f), 0.018f);
            dHead = Mathf.Min(dHead, SdfEllipse(Mathf.Abs(u), v, 0.128f, 0.092f, 0.022f, 0.024f));
            float dNeck = SdfCapsule(u, v, 0f, 0.148f, 0f, 0.194f, 0.060f);
            dHead = SdfSmoothUnion(dHead, dNeck, 0.014f);

            float dShoulders = SdfCapsule(u, v, -0.22f, 0.218f, 0.22f, 0.218f, 0.048f);
            float dChest = SdfTaperedCapsule(u, v, 0f, 0.232f, 0f, 0.375f, 0.205f, 0.155f);
            float dPelvis = SdfTaperedCapsule(u, v, 0f, 0.375f, 0f, 0.488f, 0.155f, 0.188f);
            float dTorso = SdfSmoothUnion(SdfSmoothUnion(dShoulders, dChest, 0.022f), dPelvis, 0.022f);

            // Arms (slightly angled outward in relaxed anatomical standing pose)
            float dLArm = EvaluateArmSdf(u, v, -1f);
            float dRArm = EvaluateArmSdf(u, v, 1f);

            // Legs (natural stance with slight gap between thighs and calves)
            float dLLeg = EvaluateLegSdf(u, v, -1f);
            float dRLeg = EvaluateLegSdf(u, v, 1f);

            bestSdf = dHead;
            zoneId = (sbyte)BodyZone.Head;

            if (dTorso < bestSdf) { bestSdf = dTorso; zoneId = (sbyte)BodyZone.Torso; }
            if (dLArm < bestSdf) { bestSdf = dLArm; zoneId = (sbyte)BodyZone.LeftArm; }
            if (dRArm < bestSdf) { bestSdf = dRArm; zoneId = (sbyte)BodyZone.RightArm; }
            if (dLLeg < bestSdf) { bestSdf = dLLeg; zoneId = (sbyte)BodyZone.LeftLeg; }
            if (dRLeg < bestSdf) { bestSdf = dRLeg; zoneId = (sbyte)BodyZone.RightLeg; }

            // Clean anatomical cut boundaries between adjacent zones
            if (bestSdf <= 0f)
            {
                if (v < 0.190f) zoneId = (sbyte)BodyZone.Head;
                else if (v >= 0.495f) zoneId = u < 0f ? (sbyte)BodyZone.LeftLeg : (sbyte)BodyZone.RightLeg;
                else if (Mathf.Abs(u) > 0.218f && v >= 0.190f && v <= 0.62f)
                    zoneId = u < 0f ? (sbyte)BodyZone.LeftArm : (sbyte)BodyZone.RightArm;
            }
        }

        private static float EvaluateArmSdf(float u, float v, float side)
        {
            float su = u * side; // positive on active arm side
            float deltoid = SdfEllipse(su, v, 0.258f, 0.238f, 0.072f, 0.048f);
            float upper = SdfTaperedCapsule(su, v, 0.275f, 0.245f, 0.348f, 0.382f, 0.062f, 0.050f);
            float forearm = SdfTaperedCapsule(su, v, 0.348f, 0.382f, 0.415f, 0.515f, 0.049f, 0.036f);
            float hand = SdfEllipse(su, v, 0.432f, 0.552f, 0.042f, 0.044f);
            float thumb = SdfCapsule(su, v, 0.402f, 0.532f, 0.376f, 0.558f, 0.016f);
            float arm = SdfSmoothUnion(SdfSmoothUnion(deltoid, upper, 0.015f), forearm, 0.012f);
            return SdfSmoothUnion(arm, SdfSmoothUnion(hand, thumb, 0.008f), 0.010f);
        }

        private static float EvaluateLegSdf(float u, float v, float side)
        {
            float su = u * side;
            float thigh = SdfTaperedCapsule(su, v, 0.106f, 0.485f, 0.128f, 0.695f, 0.088f, 0.064f);
            float calf = SdfTaperedCapsule(su, v, 0.128f, 0.695f, 0.136f, 0.905f, 0.062f, 0.040f);
            float calfMuscle = SdfEllipse(su, v, 0.140f, 0.768f, 0.058f, 0.052f);
            float foot = SdfTaperedCapsule(su, v, 0.136f, 0.912f, 0.172f, 0.955f, 0.040f, 0.032f);
            float leg = SdfSmoothUnion(thigh, SdfSmoothUnion(calf, calfMuscle, 0.016f), 0.015f);
            return SdfSmoothUnion(leg, foot, 0.012f);
        }

        private static float SdfEllipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx;
            float dy = (y - cy) / ry;
            float k = Mathf.Sqrt(dx * dx + dy * dy);
            return (k - 1f) * Mathf.Min(rx, ry);
        }

        private static float SdfCapsule(float x, float y, float ax, float ay, float bx, float by, float r)
        {
            float pax = x - ax, pay = y - ay;
            float bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / Mathf.Max(0.00001f, bax * bax + bay * bay));
            float dx = pax - bax * h;
            float dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy) - r;
        }

        private static float SdfTaperedCapsule(float x, float y, float ax, float ay, float bx, float by, float rA, float rB)
        {
            float pax = x - ax, pay = y - ay;
            float bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / Mathf.Max(0.00001f, bax * bax + bay * bay));
            float dx = pax - bax * h;
            float dy = pay - bay * h;
            return Mathf.Sqrt(dx * dx + dy * dy) - Mathf.Lerp(rA, rB, h);
        }

        private static float SdfSmoothUnion(float d1, float d2, float k)
        {
            float h = Mathf.Clamp01(0.5f + 0.5f * (d2 - d1) / k);
            return Mathf.Lerp(d2, d1, h) - k * h * (1f - h);
        }

        private void UpdateBodySilhouetteTexture(AnatomicalHealthSystem h)
        {
            EnsureBodySilhouetteMasks();
            _bodyTexRefreshTimer -= Time.unscaledDeltaTime;
            if (_bodyTexRefreshTimer > 0f) return;
            _bodyTexRefreshTimer = 0.08f;

            var zoneBaseColors = new Color[6];
            float pulse = 0.84f + 0.16f * Mathf.Sin(Time.unscaledTime * 6.5f);
            for (int z = 0; z < 6; z++)
            {
                var status = h.GetZone((BodyZone)z);
                MoodleSeverity sev = status.GetZoneSeverity();
                Color c = sev switch
                {
                    MoodleSeverity.Red => new Color(0.84f * pulse, 0.20f, 0.17f, 1f),
                    MoodleSeverity.Yellow => new Color(0.84f, 0.60f, 0.20f, 1f),
                    _ => new Color(0.36f, 0.58f, 0.34f, 1f)
                };
                if ((BodyZone)z == _selectedBodyZone)
                {
                    c = Color.Lerp(c, Color.white, 0.18f);
                }
                zoneBaseColors[z] = c;
            }

            sbyte selId = (sbyte)_selectedBodyZone;
            for (int y = 0; y < BodyTexH; y++)
            {
                for (int x = 0; x < BodyTexW; x++)
                {
                    int idx = y * BodyTexW + x;
                    sbyte zid = _bodyZoneMask[idx];
                    if (zid < 0)
                    {
                        _bodyPixels[idx] = new Color32(0, 0, 0, 0);
                        continue;
                    }

                    // Detect inter-zone seam or outer edge for crisp clinical anatomy outline
                    bool isSeam = _bodyOutlineMask[idx];
                    if (!isSeam && x > 0 && x < BodyTexW - 1 && y > 0 && y < BodyTexH - 1)
                    {
                        if (_bodyZoneMask[idx - 1] != zid || _bodyZoneMask[idx + 1] != zid ||
                            _bodyZoneMask[idx - BodyTexW] != zid || _bodyZoneMask[idx + BodyTexW] != zid)
                        {
                            isSeam = true;
                        }
                    }

                    if (isSeam)
                    {
                        _bodyPixels[idx] = zid == selId
                            ? new Color32(246, 248, 240, 255)
                            : new Color32(18, 22, 24, 245);
                        continue;
                    }

                    float shade = _bodyShadeMask[idx] / 255f;
                    Color baseCol = zoneBaseColors[zid];
                    byte r = (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.r * shade * 255f), 0, 255);
                    byte g = (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.g * shade * 255f), 0, 255);
                    byte b = (byte)Mathf.Clamp(Mathf.RoundToInt(baseCol.b * shade * 255f), 0, 255);
                    _bodyPixels[idx] = new Color32(r, g, b, 248);
                }
            }

            _bodySilhouetteTex.SetPixels32(_bodyPixels);
            _bodySilhouetteTex.Apply();
        }

        // ====================================================================
        // 4. MODAL: SURVIVOR PROFILE, TELEMETRY, MEDICAL CHART & LORE JOURNAL
        // ====================================================================

        private void DrawProfileAndJournalModal(float refW, float refH, GameManager gm, PlayerController player)
        {
            Rect win = new Rect((refW - 960f) * 0.5f, (refH - 620f) * 0.5f, 960f, 620f);
            GUI.Box(win, GUIContent.none, _panelStyle);
            DrawHeaderBar(new Rect(win.x, win.y, win.width, 38f),
                "ОСОБОВА СПРАВА ВЦІЛІЛОГО, МЕДИЧНИЙ ЛИСТ ТА АРХІВ СЕКТОРА", () => CurrentModal = ActiveModalWindow.None);

            float tabY = win.y + 48f;
            if (GUI.Button(new Rect(win.x + 20, tabY, 220, 32), "1. Біометрика і Бойовий облік", _buttonStyle)) _journalSubTab = 0;
            if (GUI.Button(new Rect(win.x + 248, tabY, 220, 32), "2. Медичний лист травм", _buttonStyle)) _journalSubTab = 1;
            if (GUI.Button(new Rect(win.x + 476, tabY, 220, 32), "3. Записки мешканців", _buttonStyle)) _journalSubTab = 2;
            if (GUI.Button(new Rect(win.x + 704, tabY, 236, 32), "4. Меморіал (Рекорди)", _buttonStyle)) _journalSubTab = 3;

            Rect body = new Rect(win.x + 20, win.y + 90f, 920f, 510f);
            GUI.Box(body, GUIContent.none, _panelStyle);

            var t = player.Telemetry;
            if (_journalSubTab == 0)
            {
                float threat = gm.Director != null ? gm.Director.AdaptiveThreatRating : 0f;
                GUI.Label(new Rect(body.x + 20, body.y + 16, 880, 460),
                    $"ПОЗИВНИЙ: {t.SurvivorCodeName}   |   ЛОКАЦІЯ: Карантинний Сектор-7Д\n\n" +
                    $"--- [ БІОМЕТРИКА ТА ВИТРИВАЛІСТЬ ] ---\n" +
                    $"• Прожито днів: {t.DaysSurvived} (Загалом годин: {t.TotalHoursSurvived:F1} год)\n" +
                    $"• Пройдена дистанція: {t.DistanceWalkedKm:F2} км ({t.DistanceWalkedMeters:F0} м)\n\n" +
                    $"--- [ БОЙОВИЙ ОБЛІК ] ---\n" +
                    $"• Нейтралізовано заражених загалом: {t.ZombiesNeutralized}\n" +
                    $"  - Блукачів: {t.WalkersKilled}  |  Бігунів: {t.SprintersKilled}  |  Захищених (Hazmat): {t.HazmatsKilled}\n" +
                    $"• Здійснено пострілів: {t.ShotsFired}  |  Ударів ближнього бою: {t.MeleeStrikes}\n" +
                    $"• Зведено барикад на вікнах/дверях: {t.BarricadesBuilt}\n\n" +
                    $"--- [ АДАПТИВНИЙ ШІ-РЕЖИСЕР (AI DIRECTOR) ] ---\n" +
                    $"• Індекс забезпеченості ресурсами: {player.Inventory.CalculateResourceWealthScore():F1}\n" +
                    $"• Поточний коефіцієнт тиску орд: {threat:F2}x  |  Активних заражених у секторі: {(gm.Director != null ? gm.Director.ActiveZombieCount : 0)}",
                    _bodyLabelStyle);
            }
            else if (_journalSubTab == 1)
            {
                GUI.Label(new Rect(body.x + 16, body.y + 10, 880, 24),
                    $"ІСТОРІЯ ХВОРОБИ ТА ПЕРЕНЕСЕНИХ ТРАВМ (Всього поранень: {t.TotalInjuriesSustained})", _headerLabelStyle);

                Rect view = new Rect(body.x + 14, body.y + 42, 892, 452);
                Rect content = new Rect(0, 0, 868, Mathf.Max(452f, t.MedicalChart.Count * 30f));
                _medLogScroll = GUI.BeginScrollView(view, _medLogScroll, content);
                for (int i = 0; i < t.MedicalChart.Count; i++)
                {
                    var rec = t.MedicalChart[i];
                    GUI.Label(new Rect(6, i * 28f, 860, 26),
                        $"[День {rec.Day}, {rec.TimeFormatted}] [{rec.ZoneUk}] — {rec.EventTextUk}", _bodyLabelStyle);
                }
                GUI.EndScrollView();
            }
            else if (_journalSubTab == 2)
            {
                DrawLoreJournalSubtab(body, t);
            }
            else
            {
                DrawMemorialHistorySubtab(body, t);
            }
        }

        private void DrawLoreJournalSubtab(Rect body, PlayerTelemetryProfile t)
        {
            var allNotes = ItemDatabase.LoreNotes;
            Rect listView = new Rect(body.x + 12, body.y + 12, 320, 486);
            Rect listContent = new Rect(0, 0, 296, allNotes.Count * 42f);
            _loreScroll = GUI.BeginScrollView(listView, _loreScroll, listContent);

            for (int i = 0; i < allNotes.Count; i++)
            {
                var n = allNotes[i];
                bool unlocked = t.HasDiscoveredLoreNote(n.id) || i < 2; // First 2 starter briefings readable immediately
                string btnTitle = unlocked ? n.title : $"[Не знайдено — {n.locationType}]";
                if (GUI.Button(new Rect(2, i * 40f, 292, 36), btnTitle, _buttonStyle) && unlocked)
                {
                    _activeReadingNote = n;
                }
            }
            GUI.EndScrollView();

            Rect reader = new Rect(body.x + 344, body.y + 12, 564, 486);
            GUI.Box(reader, GUIContent.none, _panelStyle);
            var showNote = _activeReadingNote ?? (allNotes.Count > 0 ? allNotes[0] : null);
            if (showNote != null)
            {
                GUI.Label(new Rect(reader.x + 16, reader.y + 14, 530, 26), showNote.title, _headerLabelStyle);
                GUI.Label(new Rect(reader.x + 16, reader.y + 42, 530, 22),
                    $"Локація: {showNote.locationType}  |  День колапсу: {showNote.dayWritten}  |  Автор: {showNote.author}", _smallLabelStyle);
                GUI.Label(new Rect(reader.x + 16, reader.y + 76, 530, 390), showNote.body, _bodyLabelStyle);
            }
        }

        private void DrawMemorialHistorySubtab(Rect body, PlayerTelemetryProfile t)
        {
            var mem = t.MemorialHistory;
            GUI.Label(new Rect(body.x + 18, body.y + 14, 880, 26),
                $"РЕКОРДИ ПЕРМАСМЕРТІ: Найдовше виживання: {mem.BestDaysRecord} дн. | Дистанція: {mem.BestDistanceKmRecord:F2} км | Цілей: {mem.BestKillsRecord}",
                _headerLabelStyle);

            if (mem.Runs.Count == 0)
            {
                GUI.Label(new Rect(body.x + 18, body.y + 52, 600, 30), "Жоден вцілілий ще не загинув у цьому архіві.", _bodyLabelStyle);
                return;
            }

            for (int i = 0; i < Mathf.Min(mem.Runs.Count, 10); i++)
            {
                var r = mem.Runs[i];
                GUI.Label(new Rect(body.x + 18, body.y + 50 + i * 42f, 880, 40),
                    $"{i + 1}. {r.SurvivorName} ({r.DateRecordedIso}) — Прожито: {r.DaysSurvived} дн. ({r.DistanceKm:F2} км), Знищено: {r.ZombiesNeutralized}, Травм: {r.TotalInjuriesSustained}\n   Причина смерті: {r.CauseOfDeathUk}",
                    _smallLabelStyle);
            }
        }

        // ====================================================================
        // 5. MODAL: SETTINGS, LEFT-HANDED UI, CUSTOM HOTKEYS & LAB 4 DEMO TOOLS
        // ====================================================================

        private void DrawSettingsAndKeybindsModal(float refW, float refH, GameManager gm, PlayerController player)
        {
            float winH = _showLabDemoTools ? 770f : 660f;
            Rect win = new Rect((refW - 860f) * 0.5f, Mathf.Max(10f, (refH - winH) * 0.5f), 860f, winH);
            GUI.Box(win, GUIContent.none, _panelStyle);
            DrawHeaderBar(new Rect(win.x, win.y, win.width, 38f), "ПАУЗА // НАЛАШТУВАННЯ МОДУЛЬНОГО UI ТА КЕРУВАННЯ", () =>
            {
                CurrentModal = ActiveModalWindow.None;
                gm.SetPaused(false);
            });

            float x = win.x + 24f;
            float y = win.y + 52f;

            // Handedness toggle (GDD Lab 2 & Lab 3: Кастомізація під лівшу!)
            string handText = GameInput.Handedness == HudHandedness.LeftHanded
                ? "Режим компонування UI: ДЛЯ ЛІВШІ (Дзеркальний HUD)"
                : "Режим компонування UI: СТАНДАРТНИЙ (Правша)";
            if (GUI.Button(new Rect(x, y, 480, 34), handText, _buttonStyle))
            {
                GameInput.SetHandedness(GameInput.Handedness == HudHandedness.RightHanded
                    ? HudHandedness.LeftHanded : HudHandedness.RightHanded);
            }

            if (GUI.Button(new Rect(x + 496, y, 316, 34),
                $"Акустичні хвилі: {(GameInput.ShowAcousticRings ? "УВІМКНЕНО" : "ВИМКНЕНО")}", _buttonStyle))
            {
                GameInput.SetShowAcousticRings(!GameInput.ShowAcousticRings);
            }

            y += 46f;
            GUI.Label(new Rect(x, y, 220, 24), $"Гучність звуку: {(GameInput.MasterVolume * 100f):F0}%", _bodyLabelStyle);
            float newVol = GUI.HorizontalSlider(new Rect(x + 220, y + 6, 320, 20), GameInput.MasterVolume, 0f, 1f);
            if (Mathf.Abs(newVol - GameInput.MasterVolume) > 0.01f)
                GameInput.SetMasterVolume(newVol);

            if (GUI.Button(new Rect(x + 560, y - 4, 252, 30), "Скинути клавіші за замовч.", _buttonStyle))
            {
                GameInput.SetDefaults();
                GameInput.SaveSettings();
            }

            // Custom Keybind List
            y += 38f;
            GUI.Label(new Rect(x, y, 600, 22), "ІНДИВІДУАЛЬНІ ГАРЯЧІ КЛАВІШІ (Натисніть кнопку, щоб перепризначити):", _headerLabelStyle);
            y += 28f;

            float scrollH = _showLabDemoTools ? 190f : 280f;
            Rect keyScrollRect = new Rect(x, y, 812f, scrollH);
            var actions = (GameActionKey[])Enum.GetValues(typeof(GameActionKey));
            Rect keyContent = new Rect(0, 0, 788f, actions.Length * 36f);
            _settingsScroll = GUI.BeginScrollView(keyScrollRect, _settingsScroll, keyContent);

            for (int i = 0; i < actions.Length; i++)
            {
                var act = actions[i];
                Rect row = new Rect(4, i * 35f, 780f, 31f);
                GUI.DrawTexture(row, _texSlotBg);
                GUI.Label(new Rect(row.x + 12, row.y + 6, 460, 20), GameInput.GetActionLabelUkrainian(act), _bodyLabelStyle);

                bool waiting = _awaitingRebindAction.HasValue && _awaitingRebindAction.Value == act;
                string btnTxt = waiting ? "[Натисніть клавішу...]" : GameInput.GetBoundKey(act).ToString();
                if (GUI.Button(new Rect(row.x + 520, row.y + 3, 248, 25), btnTxt, _buttonStyle))
                {
                    _awaitingRebindAction = act;
                }
            }
            GUI.EndScrollView();

            // Prototype Verification / Lab 4 Defense Demonstration Controls
            float demoY = y + scrollH + 12f;
            if (GUI.Button(new Rect(x, demoY, 812, 28),
                _showLabDemoTools ? "▼ Сховати панель тестування систем (Демонстрація механік ГДД)" : "▶ Панель тестування систем (Швидка демонстрація механік ГДД)", _buttonStyle))
            {
                _showLabDemoTools = !_showLabDemoTools;
            }

            if (_showLabDemoTools && player != null)
            {
                demoY += 32f;
                // Row 1: Time, Trauma, AI Horde
                if (GUI.Button(new Rect(x, demoY, 264, 30), "+24 год (Колапс Води/Світла)", _buttonStyle))
                    gm.AdvanceClockByHours(24f);
                if (GUI.Button(new Rect(x + 274, demoY, 264, 30), "Тест: Рана + Перелом", _buttonStyle))
                    player.Health.ApplyAnatomicalDamage(BodyZone.LeftLeg, 24f, WoundType.DeepWound, true);
                if (GUI.Button(new Rect(x + 548, demoY, 264, 30), "Тест: Мігруюча орда ШІ", _buttonStyle))
                    gm.Director?.TriggerMigratingHorde(gm.CurrentDay);

                demoY += 34f;
                // Row 2: Medkit, Arsenal, Full Healing
                if (GUI.Button(new Rect(x, demoY, 264, 30), "Видати медпакет (Шов, Шина, Спирт)", _buttonStyle))
                {
                    player.Inventory.TryAddItem(ItemInstance.Create("suture_kit", 2));
                    player.Inventory.TryAddItem(ItemInstance.Create("splint", 2));
                    player.Inventory.TryAddItem(ItemInstance.Create("antiseptic", 2));
                    player.Inventory.TryAddItem(ItemInstance.Create("sterile_bandage", 4));
                    player.Inventory.TryAddItem(ItemInstance.Create("painkillers", 2));
                    player.Inventory.TryAddItem(ItemInstance.Create("antibiotics", 2));
                    GameEvents.RaiseToast("Медичний набір додано в інвентар", MoodleSeverity.Green);
                }
                if (GUI.Button(new Rect(x + 274, demoY, 264, 30), "Видати арсенал (Рушниця, Лом)", _buttonStyle))
                {
                    player.Inventory.TryAddItem(ItemInstance.Create("shotgun", 1));
                    player.Inventory.TryAddItem(ItemInstance.Create("ammo_shells", 18));
                    player.Inventory.TryAddItem(ItemInstance.Create("crowbar", 1));
                    player.Inventory.TryAddItem(ItemInstance.Create("acoustic_decoy", 4));
                    GameEvents.RaiseToast("Арсенал додано в інвентар", MoodleSeverity.Green);
                }
                if (GUI.Button(new Rect(x + 548, demoY, 264, 30), "Повне одужання (Очистити травми)", _buttonStyle))
                {
                    player.Health.ResetFullHealth();
                    GameEvents.RaiseToast("Усі рани, переломи та сепсис усунуто", MoodleSeverity.Green);
                }

                demoY += 34f;
                // Row 3: Weather & Survival gear
                if (GUI.Button(new Rect(x, demoY, 264, 30), "Погода: Холодна злива", _buttonStyle))
                    gm.SetWeatherDebug(WeatherType.ColdStorm);
                if (GUI.Button(new Rect(x + 274, demoY, 264, 30), "Погода: Густий туман", _buttonStyle))
                    gm.SetWeatherDebug(WeatherType.DenseFog);
                if (GUI.Button(new Rect(x + 548, demoY, 264, 30), "Матеріали, Пальне & Рюкзак", _buttonStyle))
                {
                    player.Inventory.TryAddItem(ItemInstance.Create("wood_plank", 10));
                    player.Inventory.TryAddItem(ItemInstance.Create("nails", 20));
                    player.Inventory.TryAddItem(ItemInstance.Create("gasoline_can", 2));
                    player.Inventory.EquipBackpack();
                    GameEvents.RaiseToast("Будматеріали та рюкзак споряджено", MoodleSeverity.Green);
                }
            }

            // Bottom Pause Actions
            float botY = win.y + win.height - 52f;
            if (GUI.Button(new Rect(x, botY, 250, 36), "Продовжити виживання", _buttonStyle))
            {
                CurrentModal = ActiveModalWindow.None;
                gm.SetPaused(false);
            }
            if (GUI.Button(new Rect(x + 280, botY, 250, 36), "Головне меню", _buttonStyle))
            {
                CurrentModal = ActiveModalWindow.MainMenu;
            }
            if (GUI.Button(new Rect(x + 560, botY, 252, 36), "Вийти з гри", _buttonStyle))
            {
                Application.Quit();
            }
        }

        // ====================================================================
        // 6. MAIN MENU & PERMADEATH MEMORIAL SCREENS
        // ====================================================================

        private void DrawMainMenuModal(float refW, float refH)
        {
            // Translucent dark tint so the live Sector-7D rainy drone flyover shines right behind the menu!
            DrawSolidRect(new Rect(0, 0, refW, refH), new Color(0.025f, 0.032f, 0.040f, 0.52f));

            Rect card = new Rect((refW - 680f) * 0.5f, (refH - 504f) * 0.5f, 680f, 504f);
            GUI.Box(card, GUIContent.none, _panelStyle);
            DrawSolidRect(new Rect(card.x, card.y, card.width, 6f), GameConstants.ColorRust);

            GUI.Label(new Rect(card.x + 20, card.y + 28, card.width - 40, 40),
                "LAST BLOCK // ОСТАННІЙ КВАРТАЛ", _titleBannerStyle);
            GUI.Label(new Rect(card.x + 40, card.y + 74, card.width - 80, 48),
                "2D Top-Down Hardcore Survival Sandbox  •  Сектор-7Д\nОгляд Raycast 90° • Анатомічна медицина (6 зон) • Акустика • Пермасмерть",
                _bodyLabelStyle);

            float cx = card.x + 110f;
            float y = card.y + 130f;

            GUI.Label(new Rect(cx, y, 460f, 22f), "Рівень складності виживання:", _smallLabelStyle);
            y += 24f;
            string[] diffLabels = { "Дослідник", "Хардкор (ГДД)", "Реалізм" };
            for (int d = 0; d < 3; d++)
            {
                string prefix = _selectedBalanceIndex == d ? "■ " : "  ";
                if (GUI.Button(new Rect(cx + d * 156f, y, 148f, 28f), prefix + diffLabels[d], _buttonStyle))
                {
                    _selectedBalanceIndex = d;
                    if (GameManager.Instance != null)
                        GameManager.Instance.ActiveBalanceProfile = SurvivalBalanceProfileSO.CreateRuntimePreset(d);
                }
            }

            y += 40f;
            if (GUI.Button(new Rect(cx, y, 460, 44), "ПОЧАТИ НОВЕ ВИЖИВАННЯ", _buttonStyle))
            {
                if (GameManager.Instance != null)
                {
                    GameManager.Instance.ActiveBalanceProfile = SurvivalBalanceProfileSO.CreateRuntimePreset(_selectedBalanceIndex);
                    GameManager.Instance.StartNewSurvivalRun(startPausedOnMenu: false);
                }
                CurrentModal = ActiveModalWindow.None;
                AudioManager.Instance?.PlayUi();
            }

            y += 52f;
            if (GameManager.Instance != null && GameManager.Instance.Player != null && !GameManager.Instance.Player.Health.IsDead)
            {
                if (GUI.Button(new Rect(cx, y, 460, 38), "ПРОДОВЖИТИ ПОТОЧНУ СЕСІЮ", _buttonStyle))
                {
                    GameManager.Instance.ResumeGameplay();
                    CurrentModal = ActiveModalWindow.None;
                    AudioManager.Instance?.PlayUi();
                }
                y += 46f;
            }

            // Brief Controls Legend
            Rect helpBox = new Rect(card.x + 36, y, card.width - 72, 148f);
            GUI.DrawTexture(helpBox, _texSlotBg);
            GUI.Label(new Rect(helpBox.x + 14, helpBox.y + 10, helpBox.width - 28, 128),
                "КЕРУВАННЯ ВИЖИВАННЯМ:\n" +
                "• [WASD] Рух  |  [Shift] Біг  |  [C / Ctrl] Стелс-присід  |  [Миша] Огляд 90° та Приціл\n" +
                "• [ЛКМ] Атака / Постріл  |  [R] Перезарядка  |  [V] Поштовх  |  [G] Шумова приманка  |  [F] Ліхтар\n" +
                "• [E] Взаємодія / Обшук / Двері / Ліжко  |  [B] Барикадувати вікно або двері дошками\n" +
                "• [Tab / I] Інвентар і Крафт  |  [H] Анатомічна медицина (6 зон)  |  [Q] Швидкий бинт  |  [J] Журнал",
                _smallLabelStyle);

            GUI.Label(new Rect(card.x + 36, card.y + card.height - 32, card.width - 72, 22),
                "КН-24-3 • Ткачук Олексій, Тончук Артемій, Білоіваненко Костянтин • Unity 2D Prototype",
                _smallLabelStyle);
        }

        private void DrawPermadeathMemorialModal(float refW, float refH, PlayerController player)
        {
            DrawSolidRect(new Rect(0, 0, refW, refH), new Color(0.08f, 0.02f, 0.02f, 0.92f));

            Rect card = new Rect((refW - 720f) * 0.5f, (refH - 520f) * 0.5f, 720f, 520f);
            GUI.Box(card, GUIContent.none, _panelStyle);
            DrawSolidRect(new Rect(card.x, card.y, card.width, 8f), GameConstants.MoodleRed);

            GUI.Label(new Rect(card.x + 20, card.y + 24, card.width - 40, 40),
                "ВИ ЗАГИНУЛИ // ПЕРМАСМЕРТЬ", _titleBannerStyle);

            if (player != null)
            {
                var t = player.Telemetry;
                GUI.Label(new Rect(card.x + 40, card.y + 84, card.width - 80, 290),
                    $"ПРИЧИНА СМЕРТІ: {player.Health.CauseOfDeathUk}\n\n" +
                    $"ПІДСУМКОВИЙ ЛИСТ ВЦІЛІЛОГО ({t.SurvivorCodeName}):\n" +
                    $"• Прожито днів у Секторі-7Д: {t.DaysSurvived} ({t.TotalHoursSurvived:F1} год)\n" +
                    $"• Подолана дистанція: {t.DistanceWalkedKm:F2} км\n" +
                    $"• Нейтралізовано заражених: {t.ZombiesNeutralized}\n" +
                    $"• Перенесено анатомічних травм: {t.TotalInjuriesSustained}\n" +
                    $"• Зведено барикад: {t.BarricadesBuilt}\n\n" +
                    $"РЕКОРД АРХІВУ: {t.MemorialHistory.BestDaysRecord} дн.  |  {t.MemorialHistory.BestDistanceKmRecord:F2} км  |  {t.MemorialHistory.BestKillsRecord} цілей",
                    _bodyLabelStyle);
            }

            if (GUI.Button(new Rect(card.x + 140, card.y + 400, 440, 46), "ПОЧАТИ НОВЕ ВИЖИВАННЯ (НОВИЙ ПЕРСОНАЖ)", _buttonStyle))
            {
                GameManager.Instance?.StartNewSurvivalRun(startPausedOnMenu: false);
                CurrentModal = ActiveModalWindow.None;
            }

            if (GUI.Button(new Rect(card.x + 140, card.y + 456, 440, 38), "Повернутися до Головного меню", _buttonStyle))
            {
                CurrentModal = ActiveModalWindow.MainMenu;
            }
        }

        // ====================================================================
        // DRAWING HELPERS & MINIMAP RENDERER
        // ====================================================================

        private void DrawToastNotifications(float refW, float refH)
        {
            float y = refH - 210f;
            for (int i = 0; i < _toasts.Count; i++)
            {
                var t = _toasts[i];
                Rect r = new Rect(refW - 456f, y, 436f, 34f);
                GUI.Box(r, GUIContent.none, _panelStyle);
                DrawSolidRect(new Rect(r.x, r.y, 5f, r.height), GetSeverityColor(t.Severity));
                GUI.Label(new Rect(r.x + 12, r.y + 7, 416, 22), t.Text, _smallLabelStyle);
                y -= 38f;
            }
        }

        private void DrawTraumaVignette(AnatomicalHealthSystem h, float refW, float refH)
        {
            float bloodRatio = 1f - Mathf.Clamp01((h.BloodMl - 1200f) / 3000f);
            float painRatio = h.EffectivePain / 100f * 0.5f;
            float pulse = (Mathf.Sin(Time.unscaledTime * 5.5f) * 0.5f + 0.5f);
            float alpha = Mathf.Clamp(Mathf.Max(bloodRatio, painRatio) * (0.22f + pulse * 0.16f), 0f, 0.42f);
            if (alpha <= 0.02f) return;

            Color c = new Color(0.55f, 0.06f, 0.05f, alpha);
            DrawSolidRect(new Rect(0, 0, refW, 28f), c);
            DrawSolidRect(new Rect(0, refH - 28f, refW, 28f), c);
            DrawSolidRect(new Rect(0, 28f, 28f, refH - 56f), c);
            DrawSolidRect(new Rect(refW - 28f, 28f, 28f, refH - 56f), c);
        }

        private string EvaluateCurrentObjectiveUk(GameManager gm, PlayerController player)
        {
            var h = player.Health;
            var inv = player.Inventory;
            if (h != null && h.FindMostUrgentBleedingZone().HasValue)
                return "⚠ ТЕРМІНОВО: Зупиніть кровотечу бинтом [Q] або у вікні Медицини [H]!";

            if (inv != null)
            {
                bool hasCrowbarOrGun = inv.CountItem("crowbar") > 0 || inv.CountItem("pistol") > 0 ||
                                       inv.CountItem("shotgun") > 0 || inv.CountItem("rifle") > 0;
                if (!hasCrowbarOrGun)
                    return "ЦІЛЬ: Обшукайте Гастроном або Склад будматеріалів, щоб знайти Сталевий лом чи зброю";

                if (inv.CountItem("sterile_bandage") + inv.CountItem("medkit") < 2)
                    return "ЦІЛЬ: Поповніть медикаменти в Аптеці «ФАРМА-7» (північний схід перехрестя)";

                if (gm != null && !gm.IsWaterUtilityOnline && inv.CountItem("clean_water") == 0)
                    return "ЦІЛЬ: Водопровід вимкнено — зберіть дощову воду в бочці та прокип'ятіть біля вогнища [Tab]";

                if (gm != null && !gm.IsPowerGridOnline && inv.CountItem("fuel_can") > 0)
                    return "ЦІЛЬ: Електромережа впала — запустіть резервний дизель-генератор біля Аптеки";

                if (inv.CountItem("shotgun") == 0 && inv.CountItem("rifle") == 0)
                    return "ЦІЛЬ: Пробийтеся з ломом до зброярні військового Блокпоста «ПІВНІЧ»";
            }

            return "ЦІЛЬ: Утримуйте Сектор-7Д, зводьте барикади [B] у вузьких проходах та переживіть ніч";
        }

        private void DrawWorldInteractionMarker(float uiScale, float refH, PlayerController player)
        {
            var targetTr = player.HighlightedInteractableTransform;
            Camera cam = Camera.main;
            if (targetTr == null || cam == null) return;

            Vector3 sp = cam.WorldToScreenPoint(targetTr.position);
            if (sp.z <= 0f) return;

            float gx = sp.x / uiScale;
            float gy = refH - (sp.y / uiScale);
            float pulse = 0.85f + Mathf.Sin(Time.unscaledTime * 6.5f) * 0.15f;
            float half = 18f * pulse;
            Color bracketCol = new Color(0.95f, 0.72f, 0.24f, 0.92f);

            // Corner target brackets around world interactable
            DrawSolidRect(new Rect(gx - half, gy - half, 7f, 2f), bracketCol);
            DrawSolidRect(new Rect(gx - half, gy - half, 2f, 7f), bracketCol);
            DrawSolidRect(new Rect(gx + half - 7f, gy - half, 7f, 2f), bracketCol);
            DrawSolidRect(new Rect(gx + half - 2f, gy - half, 2f, 7f), bracketCol);
            DrawSolidRect(new Rect(gx - half, gy + half - 2f, 7f, 2f), bracketCol);
            DrawSolidRect(new Rect(gx - half, gy + half - 7f, 2f, 7f), bracketCol);
            DrawSolidRect(new Rect(gx + half - 7f, gy + half - 2f, 7f, 2f), bracketCol);
            DrawSolidRect(new Rect(gx + half - 2f, gy + half - 7f, 2f, 7f), bracketCol);

            // Floating [E] badge above object
            Rect badge = new Rect(gx - 15f, gy - half - 24f, 30f, 20f);
            DrawSolidRect(badge, new Color(0.08f, 0.09f, 0.10f, 0.92f));
            DrawRectOutline(badge, bracketCol, 1f);
            GUI.Label(new Rect(badge.x + 5f, badge.y + 1f, 24f, 18f), "[E]", _headerLabelStyle);
        }

        private void DrawTacticalReticle(PlayerController player)
        {
            if (Event.current == null) return;
            Vector2 m = Event.current.mousePosition;

            float spread = player.Combat != null ? player.Combat.CurrentSpreadDegrees : 3f;
            float gap = Mathf.Clamp(5f + spread * 1.65f, 6f, 42f);
            float tickLen = 7f;

            var eq = player.Inventory?.GetActiveEquippedItem();
            bool isRanged = eq?.Definition != null && eq.Definition.Category == ItemCategory.RangedWeapon;
            Color retCol = spread > 12f
                ? new Color(0.95f, 0.36f, 0.28f, 0.92f)
                : isRanged
                    ? new Color(0.92f, 0.96f, 0.86f, 0.92f)
                    : new Color(0.84f, 0.88f, 0.80f, 0.78f);

            // Center precision dot + 4 dynamic spread ticks
            DrawSolidRect(new Rect(m.x - 1f, m.y - 1f, 2f, 2f), retCol);
            DrawSolidRect(new Rect(m.x - gap - tickLen, m.y - 1f, tickLen, 2f), retCol);
            DrawSolidRect(new Rect(m.x + gap, m.y - 1f, tickLen, 2f), retCol);
            DrawSolidRect(new Rect(m.x - 1f, m.y - gap - tickLen, 2f, tickLen), retCol);
            DrawSolidRect(new Rect(m.x - 1f, m.y + gap, 2f, tickLen), retCol);

            if (player.Combat != null && player.Combat.IsReloading)
            {
                Rect rBar = new Rect(m.x - 24f, m.y + gap + 12f, 48f, 5f);
                DrawSolidRect(rBar, new Color(0f, 0f, 0f, 0.8f));
                DrawSolidRect(new Rect(rBar.x, rBar.y, rBar.width * player.Combat.ReloadProgressNormalized, rBar.height), GameConstants.MoodleYellow);
            }
            else if (isRanged)
            {
                string ammoTxt = eq.AmmoInMag > 0 ? $"{eq.AmmoInMag}/{eq.Definition.MagazineSize}" : "[R]";
                Color prev = GUI.color;
                GUI.color = eq.AmmoInMag > 0 ? new Color(0.9f, 0.92f, 0.86f, 0.88f) : GameConstants.MoodleRed;
                GUI.Label(new Rect(m.x + gap + 10f, m.y + 4f, 64f, 18f), ammoTxt, _smallLabelStyle);
                GUI.color = prev;
            }
        }

        private void RefreshMinimapTexture(WorldGrid grid, Vector2 playerPos)
        {
            const int radarSpan = 52; // Zoomed ±26 tiles local tactical radar!
            const int halfSpan = radarSpan / 2;
            if (_minimapTex == null || _minimapTex.width != radarSpan || _minimapTex.height != radarSpan)
            {
                _minimapTex = new Texture2D(radarSpan, radarSpan, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp
                };
            }

            var pixels = new Color32[radarSpan * radarSpan];
            Vector2Int pCell = grid.WorldToCell(playerPos);

            for (int ry = 0; ry < radarSpan; ry++)
            {
                int wy = pCell.y - halfSpan + ry;
                for (int rx = 0; rx < radarSpan; rx++)
                {
                    int wx = pCell.x - halfSpan + rx;
                    var cell = grid.GetCell(wx, wy);
                    Color col;
                    if (cell == null || (!cell.IsExplored && Vector2Int.Distance(new Vector2Int(wx, wy), pCell) > 6f))
                    {
                        col = new Color(0.055f, 0.065f, 0.075f, 1f);
                    }
                    else if (cell.Portal != null)
                    {
                        col = cell.Portal.IsWindow ? new Color(0.45f, 0.72f, 0.82f, 1f) : GameConstants.MoodleYellow;
                    }
                    else if (cell.IsWall)
                    {
                        col = GameConstants.ColorRust;
                    }
                    else if (cell.BuildingId >= 0)
                    {
                        col = new Color(0.36f, 0.34f, 0.28f, 1f);
                    }
                    else if (cell.IsWater || cell.Surface == SurfaceType.Water)
                    {
                        col = cell.IsDeepWater
                            ? new Color(0.09f, 0.24f, 0.44f, 1f)
                            : new Color(0.17f, 0.42f, 0.62f, 1f);
                    }
                    else if (cell.Surface == SurfaceType.WoodFloor)
                    {
                        col = new Color(0.46f, 0.34f, 0.22f, 1f);
                    }
                    else if (cell.Surface == SurfaceType.Asphalt || cell.Surface == SurfaceType.Concrete)
                    {
                        col = new Color(0.26f, 0.28f, 0.31f, 1f);
                    }
                    else if (cell.Surface == SurfaceType.Dirt)
                    {
                        col = new Color(0.32f, 0.26f, 0.20f, 1f);
                    }
                    else
                    {
                        col = GameConstants.ColorOliveDark;
                    }
                    pixels[ry * radarSpan + rx] = col;
                }
            }

            // Player bright marker at center + aim direction pip
            pixels[halfSpan * radarSpan + halfSpan] = new Color32(245, 252, 120, 255);
            var player = GameManager.Instance != null ? GameManager.Instance.Player : null;
            if (player != null)
            {
                int ax = Mathf.Clamp(halfSpan + Mathf.RoundToInt(player.AimDirection.x * 2f), 0, radarSpan - 1);
                int ay = Mathf.Clamp(halfSpan + Mathf.RoundToInt(player.AimDirection.y * 2f), 0, radarSpan - 1);
                pixels[ay * radarSpan + ax] = new Color32(255, 255, 255, 255);
            }

            _minimapTex.SetPixels32(pixels);
            _minimapTex.Apply();
        }

        private void DrawHeaderBar(Rect r, string title, Action onClose)
        {
            GUI.DrawTexture(r, _texHeaderBg);
            GUI.Label(new Rect(r.x + 14, r.y + 8, r.width - 100, 24), title, _headerLabelStyle);
            if (GUI.Button(new Rect(r.x + r.width - 84, r.y + 5, 76, 28), "Закрити", _buttonStyle))
            {
                onClose?.Invoke();
                AudioManager.Instance?.PlayUi();
            }
        }

        private void DrawBar(Rect r, string label, float normalized, Color fillCol)
        {
            DrawSolidRect(r, new Color(0.08f, 0.09f, 0.10f, 0.95f));
            float w = Mathf.Clamp01(normalized) * (r.width - 2f);
            if (w > 0.5f)
                DrawSolidRect(new Rect(r.x + 1f, r.y + 1f, w, r.height - 2f), fillCol);
            DrawRectOutline(r, new Color(0.32f, 0.35f, 0.36f, 0.9f), 1f);
            GUI.Label(new Rect(r.x + 6f, r.y + 1f, r.width - 10f, r.height), label, _smallLabelStyle);
        }

        private void DrawStatusPill(Rect r, string text, Color indicatorCol)
        {
            DrawSolidRect(r, new Color(0.12f, 0.13f, 0.14f, 0.95f));
            DrawSolidRect(new Rect(r.x, r.y, 6f, r.height), indicatorCol);
            GUI.Label(new Rect(r.x + 12f, r.y + 3f, r.width - 16f, r.height), text, _smallLabelStyle);
        }

        private void DrawSolidRect(Rect r, Color col)
        {
            Color prev = GUI.color;
            GUI.color = col;
            GUI.DrawTexture(r, _texWhite);
            GUI.color = prev;
        }

        private void DrawRectOutline(Rect r, Color col, float thickness)
        {
            DrawSolidRect(new Rect(r.x, r.y, r.width, thickness), col);
            DrawSolidRect(new Rect(r.x, r.y + r.height - thickness, r.width, thickness), col);
            DrawSolidRect(new Rect(r.x, r.y, thickness, r.height), col);
            DrawSolidRect(new Rect(r.x + r.width - thickness, r.y, thickness, r.height), col);
        }

        private static void DrawSpriteGui(Rect rect, Sprite sprite)
        {
            if (sprite == null || sprite.texture == null) return;
            Texture2D tex = sprite.texture;
            Rect tr = sprite.textureRect;
            Rect uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);
            GUI.DrawTextureWithTexCoords(rect, tex, uv, true);
        }

        private static Color GetSeverityColor(MoodleSeverity sev)
        {
            return sev switch
            {
                MoodleSeverity.Red => GameConstants.MoodleRed,
                MoodleSeverity.Yellow => GameConstants.MoodleYellow,
                MoodleSeverity.Green => GameConstants.MoodleGreen,
                _ => GameConstants.ColorConcrete
            };
        }

        private static Texture2D MakeSolidTex(Color col)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            t.SetPixels(new[] { col, col, col, col });
            t.Apply();
            return t;
        }

        private static Texture2D MakeBorderedTex(int w, int h, Color fill, Color border)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var cols = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    cols[y * w + x] = edge ? border : fill;
                }
            }
            t.SetPixels(cols);
            t.Apply();
            return t;
        }
    }
}
