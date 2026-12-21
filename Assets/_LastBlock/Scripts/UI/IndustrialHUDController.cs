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
        private bool _showMainMenuAudio;
        private bool _hasCachedSaveSummary;
        private bool _cachedHasSave;
        private int _cachedSaveDay;
        private float _cachedSaveHour;
        private string _cachedSaveSurvivor = string.Empty;

        private Vector2 _craftScroll;
        private Vector2 _containerScroll;
        private Vector2 _medWoundScroll;
        private Vector2 _medLogScroll;
        private Vector2 _loreScroll;
        private Vector2 _settingsScroll;

        // Cached textures & styles (Tactical Open-Backpack & Field-Kit Theme)
        private bool _stylesInitialized;
        private Font _uiFont;
        private Font _bodyFont;
        private Texture2D _texPanelBg;
        private Texture2D _texHeaderBg;
        private Texture2D _texSlotBg;
        private Texture2D _texSlotSelected;
        private Texture2D _texButtonNormal;
        private Texture2D _texButtonHover;
        private Texture2D _texMenuBtnNormal;
        private Texture2D _texMenuBtnHover;
        private Texture2D _texMenuBtnPrimary;
        private Texture2D _texMenuScrim;
        private Texture2D _texMenuFireGlow;
        private Texture2D _texMenuMist;
        private Texture2D _texMenuCampfireBg;
        private Texture2D _texWhite;
        private Texture2D _texCanvasBg;
        private Texture2D _texCanvasFlap;
        private Texture2D _texPocketRecess;
        private Texture2D _texPocketSelected;
        private Texture2D _texPocketLocked;
        private Texture2D _texLeatherStrap;
        private Texture2D _texParchmentBg;
        private Texture2D _texMedPouchBg;
        private Texture2D _texCrateBg;
        private Texture2D _texBackpackClosed;
        private Texture2D _texBackpackOpen;
        private Texture2D _texMedBadgeEcg;
        private Texture2D _minimapTex;
        private float _minimapRefreshTimer;
        private bool _showMainMenuControls;

        // Backpack opening animation & PZ-style medical RMB context menu
        private ActiveModalWindow _lastTrackedModal = ActiveModalWindow.MainMenu;
        private float _backpackOpenAnim = 1f;
        private bool _medContextOpen;
        private Vector2 _medContextPos;
        private BodyZone _medContextZone = BodyZone.Torso;

        private struct MedContextAction
        {
            public string Label;
            public Action Execute;
        }

        // Procedural anatomical body silhouette (200x350) for Medical Modal
        private const int BodyTexW = 200;
        private const int BodyTexH = 350;
        private Texture2D _bodySilhouetteTex;
        private sbyte[] _bodyZoneMask;
        private bool[] _bodyOuterEdgeMask;
        private bool[] _bodyZoneSeamMask;
        private Color32[] _bodyPixels;
        private float _bodyTexRefreshTimer;

        private GUIStyle _panelStyle;
        private GUIStyle _headerLabelStyle;
        private GUIStyle _headerCenteredStyle;
        private GUIStyle _bodyLabelStyle;
        private GUIStyle _smallLabelStyle;
        private GUIStyle _smallWrapStyle;
        private GUIStyle _smallCenteredStyle;
        private GUIStyle _barLabelStyle;
        private GUIStyle _slotCountStyle;
        private GUIStyle _buttonStyle;
        private GUIStyle _menuButtonStyle;
        private GUIStyle _menuPrimaryButtonStyle;
        private GUIStyle _titleBannerStyle;
        private GUIStyle _menuTitleStyle;
        private GUIStyle _menuSubtitleStyle;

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

            MoodleSystem.EvaluateMoodles(
                player.Health,
                player.Inventory,
                _moodles,
                player.IsCarryingGenerator,
                player.IsGrabbedByZombie,
                player.IsCarryingCrate,
                player.CarriedCrateItems.Count);

            _minimapRefreshTimer -= udt;
            if (_minimapRefreshTimer <= 0f && gm.City?.GridData != null)
            {
                _minimapRefreshTimer = 0.45f;
                RefreshMinimapTexture(gm.City.GridData, player.transform.position);
            }

            if (_lastTrackedModal != CurrentModal)
            {
                if (CurrentModal == ActiveModalWindow.InventoryAndCraft)
                {
                    _backpackOpenAnim = 0f;
                }
                if (CurrentModal != ActiveModalWindow.AnatomicalMedicine)
                {
                    _medContextOpen = false;
                }
                _lastTrackedModal = CurrentModal;
            }

            if (CurrentModal == ActiveModalWindow.InventoryAndCraft && _backpackOpenAnim < 1f)
            {
                _backpackOpenAnim = Mathf.MoveTowards(_backpackOpenAnim, 1f, udt / 0.38f);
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

            // Crisp industrial/survival Cyrillic font stack (Bahnschrift for headers/UI, Segoe UI for clean body text)
            _uiFont = Font.CreateDynamicFontFromOSFont(new[] { "Bahnschrift", "Segoe UI Semibold", "Segoe UI", "Trebuchet MS", "Arial" }, 15);
            _bodyFont = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Trebuchet MS", "Tahoma", "Arial" }, 13);
            _texWhite = MakeSolidTex(Color.white);
            _texPanelBg = MakeWeaveTex(32, 32, new Color(0.115f, 0.130f, 0.112f, 0.96f), new Color(0.30f, 0.34f, 0.27f, 0.96f), 0.014f);
            _texHeaderBg = MakeWeaveTex(32, 32, new Color(0.180f, 0.210f, 0.155f, 0.98f), new Color(0.45f, 0.48f, 0.36f, 1f), 0.016f);
            _texSlotBg = MakePocketTex(32, 32, new Color(0.115f, 0.132f, 0.110f, 0.96f), new Color(0.26f, 0.29f, 0.24f, 1f));
            _texSlotSelected = MakePocketTex(32, 32, new Color(0.22f, 0.27f, 0.18f, 0.98f), new Color(0.84f, 0.65f, 0.24f, 1f));
            _texButtonNormal = MakeBorderedTex(32, 32, new Color(0.19f, 0.22f, 0.17f, 0.96f), new Color(0.44f, 0.46f, 0.38f, 1f));
            _texButtonHover = MakeBorderedTex(32, 32, new Color(0.30f, 0.35f, 0.24f, 0.98f), new Color(0.86f, 0.72f, 0.34f, 1f));

            // Sleek dark-charcoal & warm-ember main menu button textures (distinct from backpack UI)
            _texMenuBtnNormal = MakeBorderedTex(32, 32, new Color(0.075f, 0.088f, 0.100f, 0.84f), new Color(0.26f, 0.30f, 0.34f, 0.88f));
            _texMenuBtnHover = MakeBorderedTex(32, 32, new Color(0.16f, 0.13f, 0.10f, 0.94f), new Color(0.92f, 0.56f, 0.24f, 1f));
            _texMenuBtnPrimary = MakeBorderedTex(32, 32, new Color(0.44f, 0.22f, 0.11f, 0.94f), new Color(0.95f, 0.60f, 0.28f, 1f));
            _texMenuScrim = MakeHorizontalGradientTex(128, 4, new Color(0.025f, 0.032f, 0.042f, 0.88f), new Color(0.025f, 0.032f, 0.042f, 0.0f));
            _texMenuFireGlow = MakeRadialGlowTex(128, new Color(1.0f, 0.50f, 0.14f, 1f));
            _texMenuMist = MakeRadialGlowTex(128, new Color(0.56f, 0.66f, 0.76f, 1f));
            _texMenuCampfireBg = Resources.Load<Texture2D>("Sprites/UI/menu_bg_campfire");

            // Tactile open-backpack canvas, flap, stitched pockets, leather & dossier textures
            _texCanvasBg = MakeWeaveTex(32, 32, new Color(0.175f, 0.205f, 0.145f, 0.98f), new Color(0.10f, 0.12f, 0.08f, 1f), 0.024f);
            _texCanvasFlap = MakeWeaveTex(32, 32, new Color(0.225f, 0.260f, 0.182f, 0.99f), new Color(0.36f, 0.40f, 0.29f, 1f), 0.022f);
            _texPocketRecess = MakePocketTex(32, 32, new Color(0.100f, 0.118f, 0.088f, 0.98f), new Color(0.28f, 0.32f, 0.23f, 0.95f));
            _texPocketSelected = MakePocketTex(32, 32, new Color(0.245f, 0.285f, 0.175f, 0.99f), new Color(0.88f, 0.68f, 0.26f, 1f));
            _texPocketLocked = MakeWeaveTex(32, 32, new Color(0.110f, 0.125f, 0.098f, 0.72f), new Color(0.22f, 0.24f, 0.19f, 0.75f), 0.015f);
            _texLeatherStrap = MakeWeaveTex(16, 16, new Color(0.255f, 0.175f, 0.115f, 1f), new Color(0.15f, 0.10f, 0.06f, 1f), 0.018f);
            _texParchmentBg = MakeWeaveTex(32, 32, new Color(0.155f, 0.146f, 0.122f, 0.98f), new Color(0.38f, 0.34f, 0.26f, 0.95f), 0.014f);
            _texMedPouchBg = MakeWeaveTex(32, 32, new Color(0.128f, 0.142f, 0.138f, 0.98f), new Color(0.55f, 0.22f, 0.20f, 0.95f), 0.018f);
            _texCrateBg = MakeWeaveTex(32, 32, new Color(0.148f, 0.136f, 0.116f, 0.98f), new Color(0.36f, 0.32f, 0.25f, 0.95f), 0.020f);

            var zeroPad = new RectOffset(0, 0, 0, 0);

            _panelStyle = new GUIStyle(GUI.skin.box)
            {
                normal = { background = _texPanelBg, textColor = Color.white },
                border = new RectOffset(2, 2, 2, 2),
                padding = new RectOffset(10, 10, 10, 10)
            };

            _headerLabelStyle = new GUIStyle(GUI.skin.label)
            {
                font = _uiFont,
                fontSize = 14,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Clip,
                padding = zeroPad,
                margin = zeroPad,
                normal = { textColor = new Color(0.92f, 0.93f, 0.88f, 1f) }
            };

            _headerCenteredStyle = new GUIStyle(_headerLabelStyle)
            {
                alignment = TextAnchor.MiddleCenter
            };

            _bodyLabelStyle = new GUIStyle(GUI.skin.label)
            {
                font = _bodyFont,
                fontSize = 13,
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                padding = zeroPad,
                margin = zeroPad,
                normal = { textColor = new Color(0.84f, 0.86f, 0.83f, 1f) }
            };

            _smallLabelStyle = new GUIStyle(GUI.skin.label)
            {
                font = _bodyFont,
                fontSize = 11,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Clip,
                padding = zeroPad,
                margin = zeroPad,
                normal = { textColor = new Color(0.76f, 0.79f, 0.76f, 1f) }
            };

            _smallWrapStyle = new GUIStyle(_smallLabelStyle)
            {
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                fontSize = 12
            };

            _smallCenteredStyle = new GUIStyle(_smallLabelStyle)
            {
                alignment = TextAnchor.MiddleCenter
            };

            _barLabelStyle = new GUIStyle(GUI.skin.label)
            {
                font = _uiFont,
                fontSize = 11,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false,
                clipping = TextClipping.Clip,
                padding = zeroPad,
                margin = zeroPad,
                normal = { textColor = new Color(0.96f, 0.97f, 0.94f, 1f) }
            };

            _slotCountStyle = new GUIStyle(GUI.skin.label)
            {
                font = _uiFont,
                fontSize = 12,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.LowerRight,
                wordWrap = false,
                padding = zeroPad,
                margin = zeroPad,
                normal = { textColor = new Color(0.96f, 0.96f, 0.90f, 1f) }
            };

            _buttonStyle = new GUIStyle(GUI.skin.button)
            {
                font = _uiFont,
                fontSize = 13,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false,
                clipping = TextClipping.Clip,
                border = new RectOffset(2, 2, 2, 2),
                padding = new RectOffset(6, 6, 0, 0),
                normal = { background = _texButtonNormal, textColor = new Color(0.92f, 0.93f, 0.89f, 1f) },
                hover = { background = _texButtonHover, textColor = Color.white },
                active = { background = _texSlotSelected, textColor = Color.white }
            };

            _menuButtonStyle = new GUIStyle(_buttonStyle)
            {
                fontSize = 14,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(18, 12, 0, 0),
                normal = { background = _texMenuBtnNormal, textColor = new Color(0.88f, 0.90f, 0.92f, 1f) },
                hover = { background = _texMenuBtnHover, textColor = new Color(1f, 0.96f, 0.88f, 1f) },
                active = { background = _texMenuBtnPrimary, textColor = Color.white }
            };

            _menuPrimaryButtonStyle = new GUIStyle(_menuButtonStyle)
            {
                fontSize = 15,
                normal = { background = _texMenuBtnPrimary, textColor = new Color(1f, 0.97f, 0.92f, 1f) },
                hover = { background = _texMenuBtnHover, textColor = Color.white },
                active = { background = _texMenuBtnPrimary, textColor = Color.white }
            };

            _titleBannerStyle = new GUIStyle(GUI.skin.label)
            {
                font = _uiFont,
                fontSize = 28,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                padding = zeroPad,
                margin = zeroPad,
                normal = { textColor = new Color(0.92f, 0.93f, 0.88f, 1f) }
            };

            _menuTitleStyle = new GUIStyle(GUI.skin.label)
            {
                font = _uiFont,
                fontSize = 46,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                padding = zeroPad,
                margin = zeroPad,
                normal = { textColor = new Color(0.96f, 0.95f, 0.91f, 1f) }
            };

            _menuSubtitleStyle = new GUIStyle(GUI.skin.label)
            {
                font = _bodyFont,
                fontSize = 13,
                alignment = TextAnchor.UpperLeft,
                wordWrap = true,
                padding = zeroPad,
                margin = zeroPad,
                normal = { textColor = new Color(0.76f, 0.80f, 0.84f, 0.92f) }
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

            // A. Biometric Field Wrist-Monitor (Top-Left for RightHanded, Top-Right for LeftHanded)
            Rect vitalsRect = leftHanded
                ? new Rect(refW - 316f, 14f, 302f, 174f)
                : new Rect(14f, 14f, 302f, 174f);
            GUI.DrawTexture(vitalsRect, _texPanelBg);
            DrawRectOutline(vitalsRect, new Color(0.36f, 0.40f, 0.31f, 0.95f), 1.5f);
            DrawSolidRect(new Rect(vitalsRect.x, vitalsRect.y, 7f, vitalsRect.height), GameConstants.ColorOlive);
            DrawStitchedBorder(new Rect(vitalsRect.x + 8f, vitalsRect.y + 3f, vitalsRect.width - 11f, vitalsRect.height - 6f), new Color(0.45f, 0.49f, 0.36f, 0.35f));
            DrawRivets(vitalsRect, new Color(0.68f, 0.56f, 0.30f, 0.85f));
            hovered |= vitalsRect.Contains(guiMouse);

            var h = player.Health;
            GUI.Label(new Rect(vitalsRect.x + 15, vitalsRect.y + 6, 278, 22),
                $"ПОЛЬОВИЙ МОНІТОР // {player.Telemetry.SurvivorCodeName}", _headerLabelStyle);

            DrawBar(new Rect(vitalsRect.x + 14, vitalsRect.y + 32, 276, 18),
                $"ЗДОРОВ'Я: {h.CoreHealth:F0}/100", h.CoreHealth / 100f, GameConstants.MoodleRed);
            DrawBar(new Rect(vitalsRect.x + 14, vitalsRect.y + 54, 276, 17),
                $"КРОВ: {h.BloodMl:F0} мл", h.BloodMl / 5000f, new Color(0.62f, 0.16f, 0.16f, 1f));
            DrawBar(new Rect(vitalsRect.x + 14, vitalsRect.y + 75, 276, 17),
                $"ВИТРИВАЛІСТЬ: {h.Stamina:F0}%", h.Stamina / 100f, GameConstants.ColorOlive);
            DrawBar(new Rect(vitalsRect.x + 14, vitalsRect.y + 97, 134, 17),
                $"СИТІСТЬ: {h.Hunger:F0}%", h.Hunger / 100f, new Color(0.68f, 0.50f, 0.22f, 1f));
            DrawBar(new Rect(vitalsRect.x + 156, vitalsRect.y + 97, 134, 17),
                $"ВОДА: {h.Thirst:F0}%", h.Thirst / 100f, new Color(0.26f, 0.50f, 0.64f, 1f));
            DrawBar(new Rect(vitalsRect.x + 14, vitalsRect.y + 118, 134, 17),
                $"ЕНЕРГІЯ: {h.Energy:F0}%", h.Energy / 100f, GameConstants.ColorConcrete);
            DrawBar(new Rect(vitalsRect.x + 156, vitalsRect.y + 118, 134, 17),
                $"ЛІХТАР [F]: {player.FlashlightBattery:F0}%", player.FlashlightBattery / 100f,
                player.IsFlashlightOn ? GameConstants.MoodleYellow : GameConstants.ColorConcrete);

            string envLine = $"{h.BodyTempC:F1}°C  |  Вологість: {h.ClothingWetness:F0}%  |  {(player.IsInWater ? "У воді" : player.CurrentStance.ToUkrainian())}";
            GUI.Label(new Rect(vitalsRect.x + 14, vitalsRect.y + 144, 276, 20), envLine, _smallLabelStyle);

            // B. Rugged Field GPS Case (Center-Top Sector Clock, Tactical Radar & Objective Strip)
            Rect clockRect = new Rect((refW - 366f) * 0.5f, 14f, 366f, 152f);
            GUI.DrawTexture(clockRect, _texPanelBg);
            DrawRectOutline(clockRect, new Color(0.38f, 0.42f, 0.34f, 0.95f), 1.5f);
            DrawRivets(clockRect, new Color(0.56f, 0.58f, 0.54f, 0.80f));
            hovered |= clockRect.Contains(guiMouse);

            int hh = Mathf.FloorToInt(gm.HourOfDay) % 24;
            int mm = Mathf.FloorToInt((gm.HourOfDay - Mathf.Floor(gm.HourOfDay)) * 60f);
            string phaseTag = gm.IsNightTime ? "НІЧ" : "ДЕНЬ";
            GUI.Label(new Rect(clockRect.x + 14, clockRect.y + 6, 338, 22),
                $"ДЕНЬ {gm.CurrentDay}  •  {hh:D2}:{mm:D2} ({phaseTag})  •  {gm.CurrentWeather.ToUkrainian()}", _headerLabelStyle);

            // Zoomed local Radar square on left of center card
            Rect mapRect = new Rect(clockRect.x + 12, clockRect.y + 32, 108, 108);
            DrawSolidRect(mapRect, new Color(0.05f, 0.06f, 0.07f, 1f));
            if (_minimapTex != null)
                GUI.DrawTexture(mapRect, _minimapTex, ScaleMode.StretchToFill);
            DrawRectOutline(mapRect, new Color(0.42f, 0.56f, 0.34f, 0.95f), 1.5f);

            // Infrastructure & Acoustics next to Minimap
            float infoX = clockRect.x + 130;
            DrawStatusPill(new Rect(infoX, clockRect.y + 33, 222, 20),
                gm.IsWaterUtilityOnline ? "ВОДА: АКТИВНА" : "ВОДА: ВИМКНЕНО",
                gm.IsWaterUtilityOnline ? GameConstants.MoodleGreen : GameConstants.MoodleRed);

            DrawStatusPill(new Rect(infoX, clockRect.y + 57, 222, 20),
                gm.IsPowerGridOnline ? "СВІТЛО: МЕРЕЖА АКТИВНА" : "СВІТЛО: КОЛАПС (ГЕНЕРАТОР)",
                gm.IsPowerGridOnline ? GameConstants.MoodleGreen : GameConstants.MoodleRed);

            float noiseR = AcousticSystem.Instance != null ? AcousticSystem.Instance.LastPlayerSoundRadius : 0f;
            Color noiseCol = noiseR >= 25f ? GameConstants.MoodleRed : noiseR >= 8f ? GameConstants.MoodleYellow : GameConstants.MoodleGreen;
            DrawBar(new Rect(infoX, clockRect.y + 83, 222, 18),
                $"ШУМ: {noiseR:F1} м", Mathf.Clamp01(noiseR / 45f), noiseCol);

            string locState = player.IsIndoors && !string.IsNullOrEmpty(player.CurrentBuildingNameUk)
                ? $"ЛОКАЦІЯ: {player.CurrentBuildingNameUk}"
                : player.IsPeekingBuilding && !string.IsNullOrEmpty(player.PeekedBuildingNameUk)
                    ? $"ОГЛЯД: {player.PeekedBuildingNameUk}"
                    : player.IsInWater
                        ? (player.IsInDeepWater ? "ВОДА: Глибокий брід" : "ВОДА: Мілководдя")
                        : "ЛОКАЦІЯ: Вулиці Сектора-7Д";
            GUI.Label(new Rect(infoX, clockRect.y + 108, 222, 28), locState, _smallWrapStyle);

            // Active Survival Objective Pill directly below top-center card
            string objectiveText = EvaluateCurrentObjectiveUk(gm, player);
            Rect objRect = new Rect((refW - 540f) * 0.5f, clockRect.yMax + 6f, 540f, 26f);
            DrawSolidRect(objRect, new Color(0.10f, 0.115f, 0.095f, 0.90f));
            Color objAccent = h.FindMostUrgentBleedingZone().HasValue ? GameConstants.MoodleRed : GameConstants.MoodleYellow;
            DrawSolidRect(new Rect(objRect.x, objRect.y, 5f, objRect.height), objAccent);
            DrawRectOutline(objRect, new Color(0.32f, 0.35f, 0.28f, 0.85f), 1f);
            GUI.Label(new Rect(objRect.x + 12f, objRect.y, objRect.width - 18f, objRect.height), objectiveText, _smallLabelStyle);

            // C. Field-Kit Quick Clips & Compact Status Moodlets (Opposite side of Vitals!)
            float navX = leftHanded ? 14f : refW - 310f;
            Rect navRect = new Rect(navX, 14f, 296f, 74f);
            GUI.DrawTexture(navRect, _texCanvasFlap);
            DrawRectOutline(navRect, new Color(0.42f, 0.46f, 0.34f, 0.95f), 1.5f);
            DrawStitchedBorder(new Rect(navRect.x + 3f, navRect.y + 3f, navRect.width - 6f, navRect.height - 6f), new Color(0.68f, 0.62f, 0.42f, 0.32f));
            hovered |= navRect.Contains(guiMouse);

            if (GUI.Button(new Rect(navX + 8, 20, 138, 27), $"[{GameInput.GetBoundKey(GameActionKey.ToggleInventory)}] Рюкзак", _buttonStyle))
                ToggleGameplayModal(ActiveModalWindow.InventoryAndCraft, player);
            if (GUI.Button(new Rect(navX + 150, 20, 138, 27), $"[{GameInput.GetBoundKey(GameActionKey.ToggleMedical)}] Аптечка ({h.TotalActiveWoundCount})", _buttonStyle))
                ToggleGameplayModal(ActiveModalWindow.AnatomicalMedicine, player);
            if (GUI.Button(new Rect(navX + 8, 51, 138, 27), $"[{GameInput.GetBoundKey(GameActionKey.ToggleJournal)}] Блокнот", _buttonStyle))
                ToggleGameplayModal(ActiveModalWindow.ProfileAndJournal, player);
            if (GUI.Button(new Rect(navX + 150, 51, 138, 27), "[Esc] Меню", _buttonStyle))
            {
                CurrentModal = ActiveModalWindow.SettingsAndKeys;
                gm.SetPaused(true);
            }

            // Compact Status Moodlets Stack (only show Yellow/Red warnings + up to 5 items so screen stays clean!)
            float moodleY = 96f;
            int shownMoodles = 0;
            for (int i = 0; i < _moodles.Count && shownMoodles < 5; i++)
            {
                var m = _moodles[i];
                if (m.Severity == MoodleSeverity.Green && _moodles.Count > 1) continue;
                Rect mr = new Rect(navX, moodleY, 296f, 38f);
                DrawSolidRect(mr, new Color(0.10f, 0.112f, 0.098f, 0.88f));
                Color sevCol = GetSeverityColor(m.Severity);
                DrawSolidRect(new Rect(mr.x, mr.y, 5f, mr.height), sevCol);
                DrawRectOutline(mr, new Color(0.30f, 0.33f, 0.28f, 0.8f), 1f);
                GUI.Label(new Rect(mr.x + 12, mr.y + 2, 276, 18), m.TitleUk, _headerLabelStyle);
                GUI.Label(new Rect(mr.x + 12, mr.y + 18, 276, 18), m.DetailUk, _smallLabelStyle);
                moodleY += 42f;
                shownMoodles++;
            }

            // D. Interaction Prompt above Tactical Belt
            if (!string.IsNullOrEmpty(player.ActiveInteractionPromptUk))
            {
                Rect promptRect = new Rect((refW - 680f) * 0.5f, refH - 156f, 680f, 36f);
                GUI.DrawTexture(promptRect, _texCanvasFlap);
                DrawSolidRect(new Rect(promptRect.x, promptRect.y, 6f, promptRect.height), GameConstants.MoodleYellow);
                DrawRectOutline(promptRect, new Color(0.75f, 0.60f, 0.25f, 0.85f), 1f);
                GUI.Label(new Rect(promptRect.x + 14, promptRect.y, 654, promptRect.height), player.ActiveInteractionPromptUk, _headerLabelStyle);
            }

            // Reloading bar
            if (player.Combat != null && player.Combat.IsReloading)
            {
                Rect relRect = new Rect((refW - 280f) * 0.5f, refH - 188f, 280f, 22f);
                DrawBar(relRect, "ПЕРЕЗАРЯДКА ЗБРОЇ...", player.Combat.ReloadProgressNormalized, GameConstants.MoodleYellow);
            }

            // E. Bottom Tactical Belt Pouches (6 Quick-Access Pouches + Backpack Pouch Button + Active Holster)
            float hotbarW = 6 * 68f + 312f;
            float hotbarX = leftHanded ? refW - hotbarW - 24f : (refW - hotbarW) * 0.5f;

            // Olive webbing belt strap running behind the pouches
            DrawSolidRect(new Rect(hotbarX - 14f, refH - 64f, hotbarW + 28f, 22f), new Color(0.14f, 0.17f, 0.11f, 0.94f));
            DrawSolidRect(new Rect(hotbarX - 14f, refH - 61f, hotbarW + 28f, 2f), new Color(0.45f, 0.42f, 0.26f, 0.55f));
            DrawSolidRect(new Rect(hotbarX - 14f, refH - 46f, hotbarW + 28f, 2f), new Color(0.45f, 0.42f, 0.26f, 0.55f));

            Rect hotbarPanel = new Rect(hotbarX, refH - 102f, hotbarW, 88f);
            GUI.DrawTexture(hotbarPanel, _texCanvasBg);
            DrawRectOutline(hotbarPanel, new Color(0.36f, 0.40f, 0.29f, 0.95f), 1.5f);
            DrawStitchedBorder(new Rect(hotbarPanel.x + 4f, hotbarPanel.y + 4f, hotbarPanel.width - 8f, hotbarPanel.height - 8f), new Color(0.65f, 0.58f, 0.38f, 0.35f));
            hovered |= hotbarPanel.Contains(guiMouse);

            var inv = player.Inventory;
            for (int i = 0; i < InventorySystem.HotbarSize; i++)
            {
                Rect slotRect = new Rect(hotbarPanel.x + 12 + i * 66f, hotbarPanel.y + 14f, 60f, 62f);
                bool active = inv.ActiveHotbarIndex == i;
                GUI.DrawTexture(slotRect, active ? _texPocketSelected : _texPocketRecess);
                // Top pouch flap & brass snap stud
                DrawSolidRect(new Rect(slotRect.x + 2, slotRect.y + 2, slotRect.width - 4, 8f),
                    active ? new Color(0.34f, 0.38f, 0.22f, 0.9f) : new Color(0.19f, 0.22f, 0.16f, 0.85f));
                DrawSolidRect(new Rect(slotRect.x + slotRect.width * 0.5f - 2.5f, slotRect.y + 4f, 5f, 4f),
                    active ? new Color(0.92f, 0.74f, 0.30f, 1f) : new Color(0.55f, 0.50f, 0.36f, 0.85f));

                var item = i < inv.Slots.Count ? inv.Slots[i] : null;
                if (item?.Definition != null)
                {
                    DrawSpriteGui(new Rect(slotRect.x + 9, slotRect.y + 12, 42, 42), item.Definition.GetIcon());
                    if (item.Quantity > 1)
                        GUI.Label(new Rect(slotRect.x + 4, slotRect.y + 4, slotRect.width - 8, slotRect.height - 13), $"x{item.Quantity}", _slotCountStyle);
                    if (item.Definition.HasDurability)
                    {
                        float durPct = Mathf.Clamp01(item.Durability / item.Definition.MaxDurability);
                        DrawSolidRect(new Rect(slotRect.x + 4, slotRect.y + 55, 52 * durPct, 4),
                            durPct > 0.35f ? GameConstants.MoodleGreen : GameConstants.MoodleRed);
                    }
                }
                GUI.Label(new Rect(slotRect.x + 4, slotRect.y + 1, 18, 14), $"{i + 1}", _smallLabelStyle);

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

            // Clickable Mini-Backpack Quick-Open Pouch right on the tactical belt!
            float packBtnX = hotbarPanel.x + 14 + InventorySystem.HotbarSize * 66f;
            Rect packBtnRect = new Rect(packBtnX, hotbarPanel.y + 12f, 82f, 64f);
            GUI.DrawTexture(packBtnRect, _texCanvasFlap);
            DrawRectOutline(packBtnRect, inv.IsOverencumbered ? GameConstants.MoodleRed : new Color(0.76f, 0.60f, 0.28f, 0.9f), 1.5f);
            DrawBuckleStrap(new Rect(packBtnRect.x + 14f, packBtnRect.y + 2f, 8f, 20f));
            DrawBuckleStrap(new Rect(packBtnRect.x + packBtnRect.width - 22f, packBtnRect.y + 2f, 8f, 20f));
            GUI.Label(new Rect(packBtnRect.x + 2f, packBtnRect.y + 25f, 78f, 16f), "РЮКЗАК", _smallCenteredStyle);
            GUI.Label(new Rect(packBtnRect.x + 2f, packBtnRect.y + 42f, 78f, 16f), $"{inv.CurrentWeightKg:F1}/{inv.MaxWeightKg:F0} кг", _smallCenteredStyle);
            if (GUI.Button(packBtnRect, GUIContent.none, GUIStyle.none))
                ToggleGameplayModal(ActiveModalWindow.InventoryAndCraft, player);

            // Equipped weapon holster card inside belt
            float wInfoX = packBtnRect.xMax + 10f;
            var eq = inv.GetActiveEquippedItem();
            if (eq?.Definition != null)
            {
                GUI.Label(new Rect(wInfoX, hotbarPanel.y + 10, 204, 22), eq.DisplayNameUk, _headerLabelStyle);
                if (eq.Definition.Category == ItemCategory.RangedWeapon)
                {
                    int reserve = inv.CountAmmo(eq.Definition.RequiredAmmo);
                    GUI.Label(new Rect(wInfoX, hotbarPanel.y + 34, 204, 20),
                        $"Набої: {eq.AmmoInMag}/{eq.Definition.MagazineSize} (+{reserve}) [R]", _smallLabelStyle);
                    GUI.Label(new Rect(wInfoX, hotbarPanel.y + 54, 204, 18),
                        $"Розкид: {(eq.Definition.BaseSpreadDegrees + h.AimSpreadPenaltyDegrees):F1}°  |  Стан: {eq.Durability:F0}%", _smallLabelStyle);
                }
                else
                {
                    GUI.Label(new Rect(wInfoX, hotbarPanel.y + 34, 204, 38),
                        $"Слоти: {inv.MaxSlots} ({(inv.HasBackpackEquipped ? "РД-54" : "Сумка")})\n[V] Поштовх  |  [Q] Бинт", _smallWrapStyle);
                }
            }
            else
            {
                GUI.Label(new Rect(wInfoX, hotbarPanel.y + 10, 204, 22), "Вільні руки (Рукопаш)", _headerLabelStyle);
                GUI.Label(new Rect(wInfoX, hotbarPanel.y + 34, 204, 38),
                    $"Слоти: {inv.MaxSlots} ({(inv.HasBackpackEquipped ? "РД-54" : "Сумка")})\n[ЛКМ] Удар  |  [V] Поштовх", _smallWrapStyle);
            }

            return hovered;
        }

        // ====================================================================
        // 2. MODAL: OPEN TACTICAL BACKPACK + CONTAINER LOOT / FIELD WORKSHOP
        // ====================================================================

        private void DrawInventoryAndCraftingModal(float refW, float refH, PlayerController player)
        {
            // Subtle backdrop dim so the open rucksack pops cleanly over the world
            DrawSolidRect(new Rect(0f, 0f, refW, refH), new Color(0.02f, 0.025f, 0.02f, 0.58f));

            if (_texBackpackClosed == null)
                _texBackpackClosed = Resources.Load<Texture2D>("Sprites/UI/backpack_closed");
            if (_texBackpackOpen == null)
                _texBackpackOpen = Resources.Load<Texture2D>("Sprites/UI/backpack_open_frame");

            float packArtW = 740f;
            float packArtH = 940f;
            float rightW = 540f;
            float rightH = 740f;
            float totalW = packArtW + 18f + rightW;
            float startX = (refW - totalW) * 0.5f;
            float packArtY = Mathf.Max(14f, (refH - packArtH) * 0.5f);
            Rect packArtRect = new Rect(startX, packArtY, packArtW, packArtH);

            var inv = player.Inventory;
            float anim = Mathf.Clamp01(_backpackOpenAnim);

            // Smooth backpack opening animation: closed rucksack unbuckles & opens into open cavity
            if (anim < 1f && _texBackpackClosed != null && _texBackpackOpen != null)
            {
                float closedPhase = Mathf.Clamp01(anim / 0.48f);
                float openFade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((anim - 0.30f) / 0.35f));
                float closedScale = Mathf.Lerp(0.84f, 1.03f, Mathf.SmoothStep(0f, 1f, closedPhase));
                float liftY = Mathf.Lerp(26f, -6f, Mathf.SmoothStep(0f, 1f, closedPhase));

                if (openFade > 0.01f)
                {
                    Color prev = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, openFade);
                    GUI.DrawTexture(packArtRect, _texBackpackOpen, ScaleMode.StretchToFill);
                    GUI.color = prev;
                }

                float closedAlpha = 1f - openFade;
                if (closedAlpha > 0.01f)
                {
                    float cw = packArtW * closedScale;
                    float ch = packArtH * closedScale;
                    Rect closedRect = new Rect(
                        packArtRect.x + (packArtW - cw) * 0.5f,
                        packArtRect.y + (packArtH - ch) * 0.5f + liftY,
                        cw, ch);
                    Color prev = GUI.color;
                    GUI.color = new Color(1f, 1f, 1f, closedAlpha);
                    GUI.DrawTexture(closedRect, _texBackpackClosed, ScaleMode.StretchToFill);
                    GUI.color = prev;
                }

                if (anim < 0.45f)
                    return;
            }
            else if (_texBackpackOpen != null)
            {
                GUI.DrawTexture(packArtRect, _texBackpackOpen, ScaleMode.StretchToFill);
            }
            else
            {
                GUI.DrawTexture(packArtRect, _texCanvasBg);
                DrawRectOutline(packArtRect, new Color(0.08f, 0.10f, 0.06f, 1f), 2.5f);
            }

            float contentAlpha = anim < 1f ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((anim - 0.45f) / 0.55f)) : 1f;
            Color savedGuiColor = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, contentAlpha);

            // Stitched Velcro Name Patch & Close button on the rolled-up top flap
            Rect flapHeader = new Rect(packArtRect.x + 134f, packArtRect.y + 92f, 472f, 42f);
            DrawSolidRect(new Rect(flapHeader.x, flapHeader.y + 3f, 368f, 36f), new Color(0.10f, 0.12f, 0.08f, 0.92f));
            DrawRectOutline(new Rect(flapHeader.x, flapHeader.y + 3f, 368f, 36f), new Color(0.56f, 0.50f, 0.34f, 0.9f), 1f);
            string bagTitle = inv.HasBackpackEquipped
                ? "РЮКЗАК РД-54 (24 СЛОТИ)"
                : "ПОХІДНИЙ РЮКЗАК (16 СЛОТІВ)";
            GUI.Label(new Rect(flapHeader.x + 10f, flapHeader.y + 3f, 348f, 36f), bagTitle, _headerCenteredStyle);

            if (GUI.Button(new Rect(flapHeader.xMax - 94f, flapHeader.y + 5f, 94f, 32f), "Закрити", _buttonStyle))
            {
                player.OpenWorldContainer = null;
                CurrentModal = ActiveModalWindow.None;
                AudioManager.Instance?.PlayUi();
            }

            // Open backpack recessed interior cavity (fits cleanly inside the stitched canvas opening)
            float innerX = packArtRect.x + 134f;
            float innerW = 472f;
            float curY = packArtRect.y + 224f;
            float cavityBottom = packArtRect.y + 826f;

            // Military Stencil Load / Weight Tag
            Color wCol = inv.IsOverencumbered ? GameConstants.MoodleRed : inv.EncumbranceRatio > 0.8f ? GameConstants.MoodleYellow : GameConstants.ColorOlive;
            DrawBar(new Rect(innerX, curY, innerW, 22f),
                $"ВАГА: {inv.CurrentWeightKg:F2} / {inv.MaxWeightKg:F1} кг • {(inv.IsOverencumbered ? "ПЕРЕВАНТАЖЕННЯ!" : "В нормі")}",
                Mathf.Clamp01(inv.CurrentWeightKg / inv.MaxWeightKg), wCol);
            curY += 28f;

            // --- COMPARTMENT 1: TOP ZIPPER QUICK-ACCESS POUCH (SLOTS 1..6) ---
            DrawZipperStrip(new Rect(innerX, curY, innerW, 8f));
            curY += 10f;
            GUI.Label(new Rect(innerX + 2f, curY, innerW, 16f), "ШВИДКА КИШЕНЯ НА БЛИСКАВЦІ (ПОЯС [1–6])", _smallLabelStyle);
            curY += 17f;

            int cols = 6;
            float slotSize = 72f;
            float gap = 8f;

            Rect quickPocketBg = new Rect(innerX - 4f, curY - 3f, innerW + 8f, slotSize + 6f);
            DrawSolidRect(quickPocketBg, new Color(0.08f, 0.095f, 0.068f, 0.72f));
            DrawRectOutline(quickPocketBg, new Color(0.42f, 0.46f, 0.32f, 0.7f), 1f);

            for (int c = 0; c < InventorySystem.HotbarSize; c++)
            {
                Rect sr = new Rect(innerX + c * (slotSize + gap), curY, slotSize, slotSize);
                DrawBackpackSlot(sr, inv, player, c, isQuickSlot: true);
            }
            curY += slotSize + 12f;

            // --- COMPARTMENT 2: MAIN RUCKSACK CAVITY (SLOTS 7..16) + EXPANDED RD-54 LOWER POUCH (SLOTS 17..24) ---
            string rmbHint = player.OpenWorldContainer != null
                ? "ПКМ — У КОНТЕЙНЕР, SHIFT+ПКМ — СТЕК"
                : "ПКМ — ВИКОРИСТАТИ";
            GUI.Label(new Rect(innerX + 2f, curY, innerW, 16f),
                inv.HasBackpackEquipped
                    ? $"ОСНОВНИЙ ВІДСІК РЮКЗАКА ({rmbHint})"
                    : $"ОСНОВНИЙ ВІДСІК ({rmbHint})",
                _smallLabelStyle);
            curY += 17f;

            float mainRowsH = 3 * slotSize + 2 * gap + 8f;
            Rect mainCavityBg = new Rect(innerX - 4f, curY - 3f, innerW + 8f, mainRowsH);
            DrawSolidRect(mainCavityBg, new Color(0.075f, 0.090f, 0.066f, 0.78f));
            DrawStitchedBorder(mainCavityBg, new Color(0.54f, 0.50f, 0.36f, 0.45f));

            // Always show 24 total grid positions (slots 6..23): slots 16..23 appear as locked expansion pouch until RD-54 backpack is equipped!
            for (int i = InventorySystem.HotbarSize; i < InventorySystem.BaseSlotCount + InventorySystem.BackpackBonusSlots; i++)
            {
                int gridIdx = i - InventorySystem.HotbarSize;
                int r = gridIdx / cols;
                int c = gridIdx % cols;
                Rect sr = new Rect(innerX + c * (slotSize + gap), curY + r * (slotSize + gap), slotSize, slotSize);

                if (i < inv.MaxSlots)
                {
                    DrawBackpackSlot(sr, inv, player, i, isQuickSlot: false);
                }
                else
                {
                    GUI.DrawTexture(sr, _texPocketLocked);
                    DrawRectOutline(sr, new Color(0.28f, 0.30f, 0.24f, 0.65f), 1f);
                    GUI.Label(sr, "ЗАКР.", _smallCenteredStyle);
                }
            }

            if (!inv.HasBackpackEquipped)
            {
                Rect lockBanner = new Rect(innerX + 158f, curY + 2 * (slotSize + gap) + 20f, 310f, 30f);
                DrawSolidRect(lockBanner, new Color(0.14f, 0.12f, 0.08f, 0.94f));
                DrawRectOutline(lockBanner, new Color(0.75f, 0.58f, 0.24f, 0.85f), 1f);
                GUI.Label(lockBanner, "Знайдіть Рюкзак РД (+8 слотів, +12 кг)", _smallCenteredStyle);
            }

            curY += mainRowsH + 8f;

            // --- BOTTOM ATTACHED UTILITY POCKET: SELECTED ITEM INSPECTOR ---
            Rect inspRect = new Rect(innerX - 4f, curY, innerW + 8f, Mathf.Max(136f, cavityBottom - curY));
            GUI.DrawTexture(inspRect, _texCanvasFlap);
            DrawRectOutline(inspRect, new Color(0.45f, 0.48f, 0.34f, 0.9f), 1.5f);
            DrawStitchedBorder(new Rect(inspRect.x + 3f, inspRect.y + 3f, inspRect.width - 6f, inspRect.height - 6f), new Color(0.72f, 0.66f, 0.44f, 0.35f));

            var selItem = (_selectedInvSlot >= 0 && _selectedInvSlot < inv.Slots.Count) ? inv.Slots[_selectedInvSlot] : null;
            if (selItem?.Definition != null)
            {
                Rect iconBox = new Rect(inspRect.x + 10f, inspRect.y + 10f, 60f, 60f);
                GUI.DrawTexture(iconBox, _texPocketRecess);
                DrawSpriteGui(new Rect(iconBox.x + 6f, iconBox.y + 6f, 48f, 48f), selItem.Definition.GetIcon());

                GUI.Label(new Rect(inspRect.x + 78f, inspRect.y + 8f, inspRect.width - 88f, 22f),
                    $"{selItem.DisplayNameUk}  •  {selItem.TotalWeightKg:F2} кг (x{selItem.Quantity})", _headerLabelStyle);
                string extra = selItem.Definition.IsPerishable && selItem.FreshnessHoursRemaining > 0
                    ? $" | Свіж.: {selItem.FreshnessHoursRemaining:F1}г"
                    : selItem.Definition.HasDurability ? $" | Міцн.: {selItem.Durability:F0}/{selItem.Definition.MaxDurability:F0}" : "";
                GUI.Label(new Rect(inspRect.x + 78f, inspRect.y + 30f, inspRect.width - 88f, 58f),
                    selItem.Definition.DescriptionUk + extra, _smallWrapStyle);

                float btnY = inspRect.yMax - 38f;
                float btnGap = 6f;
                float btnW = (inspRect.width - 20f - btnGap * 2f) / 3f;
                if (player.OpenWorldContainer != null)
                {
                    if (GUI.Button(new Rect(inspRect.x + 10f, btnY, btnW, 30f), "Покласти (x1)", _buttonStyle))
                    {
                        player.TransferInventorySlotToOpenContainer(_selectedInvSlot, 1);
                    }
                    if (selItem.Quantity > 1)
                    {
                        if (GUI.Button(new Rect(inspRect.x + 10f + btnW + btnGap, btnY, btnW, 30f), $"Все (x{selItem.Quantity})", _buttonStyle))
                        {
                            player.TransferInventorySlotToOpenContainer(_selectedInvSlot, selItem.Quantity);
                        }
                    }
                    else
                    {
                        string useLabel = selItem.ItemId == "recipe_note" ? "Вивчити" : "Використати";
                        if (GUI.Button(new Rect(inspRect.x + 10f + btnW + btnGap, btnY, btnW, 30f), useLabel, _buttonStyle))
                        {
                            UseSelectedSlot(player, _selectedInvSlot);
                        }
                    }
                    if (GUI.Button(new Rect(inspRect.x + 10f + (btnW + btnGap) * 2f, btnY, btnW, 30f), "Викинути (x1)", _buttonStyle))
                    {
                        player.DropInventorySlotToGround(_selectedInvSlot, 1);
                        AudioManager.Instance?.PlayUi();
                    }
                }
                else
                {
                    string useLabel = selItem.ItemId == "recipe_note" ? "Вивчити" : "Використати";
                    if (GUI.Button(new Rect(inspRect.x + 10f, btnY, btnW, 30f), useLabel, _buttonStyle))
                    {
                        UseSelectedSlot(player, _selectedInvSlot);
                    }
                    if (GUI.Button(new Rect(inspRect.x + 10f + btnW + btnGap, btnY, btnW, 30f), $"На пояс [{inv.ActiveHotbarIndex + 1}]", _buttonStyle))
                    {
                        inv.SwapSlots(_selectedInvSlot, inv.ActiveHotbarIndex);
                        _selectedInvSlot = inv.ActiveHotbarIndex;
                        AudioManager.Instance?.PlayUi();
                    }
                    if (GUI.Button(new Rect(inspRect.x + 10f + (btnW + btnGap) * 2f, btnY, btnW, 30f), "Викинути (x1)", _buttonStyle))
                    {
                        player.DropInventorySlotToGround(_selectedInvSlot, 1);
                        AudioManager.Instance?.PlayUi();
                    }
                }
            }
            else
            {
                string emptyHint = player.OpenWorldContainer != null
                    ? "Оберіть предмет у рюкзаку, щоб покласти у контейнер.\nПКМ — x1 | Shift + ПКМ — весь стек."
                    : "Оберіть комірку для огляду предмета.\nПКМ по предмету — швидке використання.";
                GUI.Label(new Rect(inspRect.x + 14f, inspRect.y + 18f, inspRect.width - 28f, 60f), emptyHint, _bodyLabelStyle);
            }

            // --- RIGHT SIDE: OPEN CRATE / LOOT COMPARTMENT OR FIELD WORKSHOP MAT ---
            float rightX = packArtRect.xMax + 18f;
            float rightY = Mathf.Max(20f, (refH - rightH) * 0.5f);
            Rect rightRect = new Rect(rightX, rightY, rightW, rightH);

            if (player.OpenWorldContainer != null)
            {
                GUI.DrawTexture(rightRect, _texCrateBg);
                DrawRectOutline(rightRect, new Color(0.46f, 0.39f, 0.28f, 0.95f), 2f);
                DrawRivets(rightRect, new Color(0.62f, 0.56f, 0.44f, 0.85f));
                DrawOpenContainerPanel(rightRect, player, player.OpenWorldContainer);
            }
            else
            {
                GUI.DrawTexture(rightRect, _texPanelBg);
                DrawRectOutline(rightRect, new Color(0.36f, 0.42f, 0.34f, 0.95f), 2f);
                DrawStitchedBorder(new Rect(rightRect.x + 5f, rightRect.y + 5f, rightRect.width - 10f, rightRect.height - 10f), new Color(0.55f, 0.62f, 0.46f, 0.32f));
                DrawCraftingPanel(rightRect, player);
            }

            GUI.color = savedGuiColor;
        }

        private void DrawBackpackSlot(Rect sr, InventorySystem inv, PlayerController player, int slotIdx, bool isQuickSlot)
        {
            bool sel = _selectedInvSlot == slotIdx;
            GUI.DrawTexture(sr, sel ? _texPocketSelected : _texPocketRecess);

            if (isQuickSlot)
            {
                DrawSolidRect(new Rect(sr.x + 2f, sr.y + 2f, sr.width - 4f, 14f), new Color(0.18f, 0.22f, 0.14f, 0.72f));
                GUI.Label(new Rect(sr.x + 5f, sr.y + 1f, 30f, 16f), $"[{slotIdx + 1}]", _smallLabelStyle);
            }

            var item = slotIdx < inv.Slots.Count ? inv.Slots[slotIdx] : null;
            if (item?.Definition != null)
            {
                float iconSize = isQuickSlot
                    ? Mathf.Min(sr.width - 26f, sr.height - 28f)
                    : Mathf.Min(sr.width - 20f, sr.height - 22f);
                float iconX = sr.x + (sr.width - iconSize) * 0.5f;
                float iconY = isQuickSlot
                    ? sr.y + 18f
                    : sr.y + (sr.height - 8f - iconSize) * 0.5f;
                DrawSpriteGui(new Rect(iconX, iconY, iconSize, iconSize), item.Definition.GetIcon());
                if (item.Quantity > 1)
                    GUI.Label(new Rect(sr.x + 4f, sr.y + 4f, sr.width - 9f, sr.height - 13f), $"x{item.Quantity}", _slotCountStyle);
                if (item.Definition.IsPerishable && item.FreshnessHoursRemaining > 0f)
                {
                    Color fCol = item.FreshnessHoursRemaining < 8f ? GameConstants.MoodleRed : GameConstants.MoodleGreen;
                    DrawSolidRect(new Rect(sr.x + 5f, sr.y + sr.height - 8f, (sr.width - 10f) * Mathf.Clamp01(item.FreshnessHoursRemaining / item.Definition.ShelfLifeHours), 4f), fCol);
                }
                else if (item.Definition.HasDurability)
                {
                    float durPct = Mathf.Clamp01(item.Durability / Mathf.Max(1f, item.Definition.MaxDurability));
                    DrawSolidRect(new Rect(sr.x + 5f, sr.y + sr.height - 8f, (sr.width - 10f) * durPct, 4f),
                        durPct > 0.35f ? GameConstants.MoodleGreen : GameConstants.MoodleRed);
                }
            }

            if (GUI.Button(sr, GUIContent.none, GUIStyle.none))
            {
                if (Event.current.button == 1 && item != null)
                {
                    if (player.OpenWorldContainer != null)
                    {
                        bool shift = Event.current.shift;
                        player.TransferInventorySlotToOpenContainer(slotIdx, shift ? item.Quantity : 1);
                    }
                    else
                    {
                        UseSelectedSlot(player, slotIdx);
                    }
                }
                else
                {
                    AudioManager.Instance?.PlayUi();
                }
                _selectedInvSlot = slotIdx;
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
            // Metal crate latch header bar
            DrawSolidRect(new Rect(area.x + 2f, area.y + 2f, area.width - 4f, 44f), new Color(0.20f, 0.18f, 0.14f, 0.96f));
            DrawSolidRect(new Rect(area.x + 2f, area.y + 44f, area.width - 4f, 2f), new Color(0.56f, 0.48f, 0.34f, 0.85f));
            GUI.Label(new Rect(area.x + 16, area.y + 2f, area.width - 196f, 42f),
                $"ВІДКРИТО: {cont.ContainerTitleUk.ToUpper()}", _headerLabelStyle);

            if (GUI.Button(new Rect(area.xMax - 174f, area.y + 9f, 160f, 28f), "Забрати все в рюкзак", _buttonStyle))
            {
                for (int i = cont.Items.Count - 1; i >= 0; i--)
                {
                    if (player.Inventory.TryAddItem(cont.Items[i]))
                        cont.Items.RemoveAt(i);
                }
                AudioManager.Instance?.PlayUi();
            }

            float y = area.y + 54f;
            DrawStatusPill(new Rect(area.x + 14f, y, area.width - 28f, 22f),
                $"МІСТКІСТЬ: {cont.Items.Count}/{WorldContainer.MaxContainerSlots} слотів  •  Вага: {cont.TotalContentsWeightKg:F1} кг  (ПКМ по рюкзаку — покласти)",
                GameConstants.ColorOlive);
            y += 28f;

            if (cont.IsRefrigerated)
            {
                bool powered = GameManager.Instance != null && GameManager.Instance.IsPowerGridOnline;
                DrawStatusPill(new Rect(area.x + 14f, y, area.width - 28f, 22f),
                    powered ? "Холодильна камера працює (продукти свіжі)" : "Знеструмлено! Їжа всередині швидко псується",
                    powered ? GameConstants.MoodleGreen : GameConstants.MoodleRed);
                y += 28f;
            }

            float listH = (area.yMax - 56f) - y;
            if (cont.Items.Count == 0)
            {
                GUI.Label(new Rect(area.x + 16, y + 8f, area.width - 32f, 46f),
                    "Контейнер порожній.\nНатисніть ПКМ по предмету в рюкзаку або кнопку «Покласти», щоб скласти речі сюди.", _bodyLabelStyle);
            }
            else
            {
                Rect viewRect = new Rect(area.x + 12f, y, area.width - 24f, Mathf.Max(60f, listH));
                Rect contentRect = new Rect(0f, 0f, viewRect.width - 20f, cont.Items.Count * 62f + 6f);
                _containerScroll = GUI.BeginScrollView(viewRect, _containerScroll, contentRect);

                for (int i = 0; i < cont.Items.Count; i++)
                {
                    var it = cont.Items[i];
                    if (it?.Definition == null) continue;
                    Rect row = new Rect(2f, i * 62f, contentRect.width - 4f, 56f);
                    GUI.DrawTexture(row, _texPocketRecess);
                    DrawSpriteGui(new Rect(row.x + 8f, row.y + 8f, 40f, 40f), it.Definition.GetIcon());
                    GUI.Label(new Rect(row.x + 58f, row.y + 6f, row.width - 178f, 20f),
                        $"{it.DisplayNameUk} x{it.Quantity} ({it.TotalWeightKg:F2} кг)", _headerLabelStyle);
                    GUI.Label(new Rect(row.x + 58f, row.y + 27f, row.width - 178f, 22f), it.Definition.DescriptionUk, _smallLabelStyle);

                    if (GUI.Button(new Rect(row.xMax - 114f, row.y + 12f, 106f, 32f), "У рюкзак", _buttonStyle))
                    {
                        if (player.Inventory.TryAddItem(it))
                        {
                            cont.Items.RemoveAt(i);
                            AudioManager.Instance?.PlayUi();
                            break;
                        }
                    }
                }

                GUI.EndScrollView();
            }

            float botBtnY = area.yMax - 46f;
            if (GUI.Button(new Rect(area.x + 14f, botBtnY, 236f, 32f), "Польова майстерня (Крафт) ->", _buttonStyle))
            {
                player.OpenWorldContainer = null;
                AudioManager.Instance?.PlayUi();
            }

            if (cont.InferIsPortableCrate())
            {
                if (GUI.Button(new Rect(area.xMax - 238f, botBtnY, 224f, 32f), "Підняти скриню в руки [B]", _buttonStyle))
                {
                    if (player.TryPickupCrate(cont))
                    {
                        CurrentModal = ActiveModalWindow.None;
                    }
                }
            }
        }

        private void DrawCraftingPanel(Rect area, PlayerController player)
        {
            string heatStatus = player.IsNearHeatSource ? "ВОГНИЩЕ ПОРУЧ (Активне)" : "Немає вогню поруч";
            int unlockedBpCount = player.Inventory != null ? player.Inventory.UnlockedBlueprints.Count : 0;
            int totalBpCount = CraftingSystem.Blueprints.Count;
            DrawSolidRect(new Rect(area.x + 2f, area.y + 2f, area.width - 4f, 44f), new Color(0.16f, 0.19f, 0.14f, 0.96f));
            DrawSolidRect(new Rect(area.x + 2f, area.y + 44f, area.width - 4f, 2f), new Color(0.46f, 0.50f, 0.36f, 0.85f));
            GUI.Label(new Rect(area.x + 16, area.y + 12, area.width - 248f, 22), $"МАЙСТЕРНЯ • СХЕМИ {unlockedBpCount}/{totalBpCount}", _headerLabelStyle);
            DrawStatusPill(new Rect(area.xMax - 224f, area.y + 10f, 210f, 24f), heatStatus,
                player.IsNearHeatSource ? GameConstants.MoodleGreen : GameConstants.ColorConcrete);

            if (GUI.Button(new Rect(area.x + 14, area.y + 54, area.width - 28f, 32),
                "Польовий ремонт зброї в руках (1x Скотч або 2x Металобрухт)", _buttonStyle))
            {
                CraftingSystem.TryRepairEquippedWeapon(player.Inventory);
            }

            var allRecipes = CraftingSystem.Recipes;
            var orderedRecipes = new List<CraftRecipe>(allRecipes.Count);
            for (int i = 0; i < allRecipes.Count; i++)
                if (CraftingSystem.IsRecipeUnlocked(allRecipes[i], player.Inventory))
                    orderedRecipes.Add(allRecipes[i]);
            for (int i = 0; i < allRecipes.Count; i++)
                if (!CraftingSystem.IsRecipeUnlocked(allRecipes[i], player.Inventory))
                    orderedRecipes.Add(allRecipes[i]);

            float viewY = area.y + 94f;
            float viewH = area.height - 108f;
            Rect viewRect = new Rect(area.x + 12f, viewY, area.width - 24f, viewH);
            const float cardH = 90f;
            const float cardStride = 96f;
            Rect contentRect = new Rect(0, 0, viewRect.width - 22f, orderedRecipes.Count * cardStride + 10f);
            _craftScroll = GUI.BeginScrollView(viewRect, _craftScroll, contentRect);

            for (int i = 0; i < orderedRecipes.Count; i++)
            {
                var r = orderedRecipes[i];
                bool unlocked = CraftingSystem.IsRecipeUnlocked(r, player.Inventory);
                Rect card = new Rect(4, i * cardStride, contentRect.width - 8f, cardH);
                string failReason;
                bool canMake = CraftingSystem.CanCraft(r, player.Inventory, player.IsNearHeatSource, out failReason);
                if (!unlocked) canMake = false;

                Color prevColor = GUI.color;
                if (!unlocked) GUI.color = new Color(0.66f, 0.68f, 0.72f, 0.85f);
                GUI.DrawTexture(card, canMake ? _texPocketSelected : _texPocketRecess);

                var resDef = ItemDatabase.Get(r.ResultItemId);
                if (resDef != null)
                    DrawSpriteGui(new Rect(card.x + 8, card.y + 22, 46, 46), resDef.GetIcon());

                string titleLabel = unlocked ? r.TitleUk : $"[ЗАБЛОКОВАНО] {r.TitleUk}";
                GUI.Label(new Rect(card.x + 62, card.y + 6, card.width - 182f, 20), titleLabel, _headerLabelStyle);

                string ingText = "";
                for (int k = 0; k < r.Ingredients.Count; k++)
                {
                    var ing = r.Ingredients[k];
                    var d = ItemDatabase.Get(ing.ItemId);
                    ingText += $"{(k > 0 ? " + " : "")}{d?.NameUk ?? ing.ItemId} ({player.Inventory.CountItem(ing.ItemId)}/{ing.Count})";
                }
                if (!string.IsNullOrEmpty(r.RequiredToolItemId))
                    ingText += $" [{CraftingSystem.FormatToolRequirementUk(r.RequiredToolItemId)}]";
                if (r.RequiresHeatSource) ingText += " [Вогонь]";

                GUI.Label(new Rect(card.x + 62, card.y + 26, card.width - 182f, 58),
                    unlocked ? $"{ingText}\n{(canMake ? r.DescriptionUk : failReason)}" : $"{failReason}\n{ingText}",
                    _smallWrapStyle);

                bool prevEnabled = GUI.enabled;
                GUI.enabled = unlocked;
                if (GUI.Button(new Rect(card.xMax - 112f, card.y + 27, 102, 36), unlocked ? "Створити" : "Закрито", _buttonStyle))
                {
                    CraftingSystem.ExecuteCraft(r, player.Inventory, player.IsNearHeatSource);
                }
                GUI.enabled = prevEnabled;
                GUI.color = prevColor;
            }

            GUI.EndScrollView();
        }

        // ====================================================================
        // 3. MODAL: 6-ZONE ANATOMICAL MEDICINE PAPERDOLL (DAYZ SYSTEM)
        // ====================================================================

        private void DrawAnatomicalMedicineModal(float refW, float refH, PlayerController player)
        {
            DrawSolidRect(new Rect(0f, 0f, refW, refH), new Color(0.02f, 0.02f, 0.02f, 0.56f));
            Rect win = new Rect((refW - 976f) * 0.5f, (refH - 634f) * 0.5f, 976f, 634f);
            GUI.DrawTexture(win, _texPanelBg);
            DrawRectOutline(win, new Color(0.28f, 0.46f, 0.36f, 0.96f), 2f);
            DrawStitchedBorder(new Rect(win.x + 6f, win.y + 6f, win.width - 12f, win.height - 12f), new Color(0.40f, 0.62f, 0.48f, 0.32f));

            // Tactical Medical Header with ECG Pulse Badge (replaces white cross on red background)
            DrawHeaderBar(new Rect(win.x + 44f, win.y + 2f, win.width - 46f, 40f),
                "МЕДИЧНИЙ ОГЛЯД // АНАТОМІЧНА МЕДИЦИНА (6 ЗОН)", () =>
                {
                    _medContextOpen = false;
                    CurrentModal = ActiveModalWindow.None;
                });
            Rect ecgBadge = new Rect(win.x + 2f, win.y + 2f, 42f, 40f);
            if (_texMedBadgeEcg == null)
                _texMedBadgeEcg = Resources.Load<Texture2D>("Sprites/UI/med_badge_ecg");
            if (_texMedBadgeEcg != null)
            {
                GUI.DrawTexture(ecgBadge, _texMedBadgeEcg, ScaleMode.StretchToFill);
            }
            else
            {
                DrawSolidRect(ecgBadge, new Color(0.14f, 0.24f, 0.19f, 1f));
                DrawRectOutline(ecgBadge, new Color(0.36f, 0.68f, 0.50f, 0.9f), 1.5f);
                DrawSolidRect(new Rect(ecgBadge.x + 6f, ecgBadge.y + 20f, 30f, 2f), new Color(0.45f, 0.95f, 0.62f, 1f));
            }

            var h = player.Health;
            var inv = player.Inventory;

            // Precompute floating RMB context menu rect so underlying hitboxes & buttons don't steal clicks from it
            List<MedContextAction> contextMenuActions = _medContextOpen
                ? BuildAvailableMedActions(inv, h, _medContextZone)
                : null;
            Rect contextMenuRect = _medContextOpen
                ? GetMedicalContextMenuRect(refW, refH, contextMenuActions.Count)
                : Rect.zero;
            bool pointerInMedMenu = _medContextOpen && Event.current != null && contextMenuRect.Contains(Event.current.mousePosition);

            // Left Side: Realistic Anatomical Human Silhouette Paperdoll (Project Zomboid LMB inspect / RMB treat)
            Rect bodyBox = new Rect(win.x + 20, win.y + 56, 384, 558);
            GUI.DrawTexture(bodyBox, _texPocketRecess);
            DrawRectOutline(bodyBox, new Color(0.32f, 0.36f, 0.35f, 0.9f), 1f);
            GUI.Label(new Rect(bodyBox.x + 14, bodyBox.y + 10, 356, 22), "СХЕМА ТІЛА (ЛКМ — ОГЛЯД, ПКМ — ЛІКУВАТИ)", _headerLabelStyle);

            Rect figureStage = new Rect(bodyBox.x + 12, bodyBox.y + 36, 356, 376);
            DrawSolidRect(figureStage, new Color(0.068f, 0.080f, 0.090f, 0.96f));
            DrawRectOutline(figureStage, new Color(0.24f, 0.28f, 0.29f, 0.9f), 1f);

            // Subtle clinical grid lines behind silhouette
            for (int gx = 1; gx < 8; gx++)
                DrawSolidRect(new Rect(figureStage.x + gx * (figureStage.width / 8f), figureStage.y + 1, 1f, figureStage.height - 2), new Color(1f, 1f, 1f, 0.03f));
            for (int gy = 1; gy < 9; gy++)
                DrawSolidRect(new Rect(figureStage.x + 1, figureStage.y + gy * (figureStage.height / 9f), figureStage.width - 2, 1f), new Color(1f, 1f, 1f, 0.03f));

            UpdateBodySilhouetteTexture(h);
            Rect silRect = new Rect(figureStage.x + (figureStage.width - 200f) * 0.5f, figureStage.y + 13f, 200f, 350f);
            if (_bodySilhouetteTex != null)
                GUI.DrawTexture(silRect, _bodySilhouetteTex, ScaleMode.StretchToFill);

            // Direct clickable anatomical hitboxes matching the exact 200x350 silhouette coordinates (LMB = inspect, RMB = Zomboid context menu)
            DrawBodySilhouetteHitbox(new Rect(silRect.x + 74f, silRect.y + 12f, 52f, 58f), BodyZone.Head, pointerInMedMenu);
            DrawBodySilhouetteHitbox(new Rect(silRect.x + 64f, silRect.y + 70f, 72f, 122f), BodyZone.Torso, pointerInMedMenu);
            DrawBodySilhouetteHitbox(new Rect(silRect.x + 22f, silRect.y + 76f, 44f, 134f), BodyZone.LeftArm, pointerInMedMenu);
            DrawBodySilhouetteHitbox(new Rect(silRect.x + 134f, silRect.y + 76f, 44f, 134f), BodyZone.RightArm, pointerInMedMenu);
            DrawBodySilhouetteHitbox(new Rect(silRect.x + 62f, silRect.y + 192f, 38f, 150f), BodyZone.LeftLeg, pointerInMedMenu);
            DrawBodySilhouetteHitbox(new Rect(silRect.x + 100f, silRect.y + 192f, 38f, 150f), BodyZone.RightLeg, pointerInMedMenu);

            // Compact PZ-style clinical callout pills flanking the silhouette (LMB = inspect, RMB = Zomboid context menu)
            DrawBodyCalloutTag(new Rect(figureStage.x + 6, figureStage.y + 16, 98, 42), BodyZone.Head, h,
                new Vector2(figureStage.x + 104, figureStage.y + 37), new Vector2(silRect.x + 84f, silRect.y + 37f), pointerInMedMenu);
            DrawBodyCalloutTag(new Rect(figureStage.x + figureStage.width - 104, figureStage.y + 16, 98, 42), BodyZone.Torso, h,
                new Vector2(figureStage.x + figureStage.width - 104, figureStage.y + 37), new Vector2(silRect.x + 114f, silRect.y + 92f), pointerInMedMenu);
            DrawBodyCalloutTag(new Rect(figureStage.x + 6, figureStage.y + 138, 92, 46), BodyZone.LeftArm, h,
                new Vector2(figureStage.x + 98, figureStage.y + 160), new Vector2(silRect.x + 54f, silRect.y + 148f), pointerInMedMenu);
            DrawBodyCalloutTag(new Rect(figureStage.x + figureStage.width - 98, figureStage.y + 138, 92, 46), BodyZone.RightArm, h,
                new Vector2(figureStage.x + figureStage.width - 98, figureStage.y + 160), new Vector2(silRect.x + 146f, silRect.y + 148f), pointerInMedMenu);
            DrawBodyCalloutTag(new Rect(figureStage.x + 6, figureStage.y + 276, 96, 46), BodyZone.LeftLeg, h,
                new Vector2(figureStage.x + 102, figureStage.y + 298), new Vector2(silRect.x + 78f, silRect.y + 272f), pointerInMedMenu);
            DrawBodyCalloutTag(new Rect(figureStage.x + figureStage.width - 102, figureStage.y + 276, 96, 46), BodyZone.RightLeg, h,
                new Vector2(figureStage.x + figureStage.width - 102, figureStage.y + 298), new Vector2(silRect.x + 122f, silRect.y + 272f), pointerInMedMenu);

            // On-body visual wound/bandage/fracture markers
            DrawLimbOverlayMarker(new Vector2(silRect.x + 100f, silRect.y + 38f), BodyZone.Head, h);
            DrawLimbOverlayMarker(new Vector2(silRect.x + 100f, silRect.y + 130f), BodyZone.Torso, h);
            DrawLimbOverlayMarker(new Vector2(silRect.x + 52f, silRect.y + 145f), BodyZone.LeftArm, h);
            DrawLimbOverlayMarker(new Vector2(silRect.x + 148f, silRect.y + 145f), BodyZone.RightArm, h);
            DrawLimbOverlayMarker(new Vector2(silRect.x + 81f, silRect.y + 258f), BodyZone.LeftLeg, h);
            DrawLimbOverlayMarker(new Vector2(silRect.x + 119f, silRect.y + 258f), BodyZone.RightLeg, h);

            // Systemic Overview under silhouette
            GUI.Label(new Rect(bodyBox.x + 14, bodyBox.y + 422, 352, 114),
                $"Крововтрата: {h.TotalBleedRateMlPerSec:F1} мл/с  |  Об'єм крові: {h.BloodMl:F0} мл\n" +
                $"Больовий шок: {h.EffectivePain:F0}%  |  Системний сепсис: {h.SystemicSepsis:F0}%\n" +
                $"Швидкість руху: {(h.MovementSpeedMultiplier * 100f):F0}%  |  Штраф прицілу: +{h.AimSpreadPenaltyDegrees:F1}°\n" +
                $"Температура тіла: {h.BodyTempC:F1}°C  |  Вологість: {h.ClothingWetness:F0}%",
                _bodyLabelStyle);

            // Right Side: Selected Zone Diagnostics & Dynamic Inventory-Only Medical Actions
            Rect diagBox = new Rect(win.x + 416, win.y + 56, 540, 558);
            GUI.Box(diagBox, GUIContent.none, _panelStyle);

            var zs = h.GetZone(_selectedBodyZone);
            GUI.Label(new Rect(diagBox.x + 16, diagBox.y + 12, 508, 24),
                $"ОБРАНА ЗОНА: {_selectedBodyZone.ToUkrainian().ToUpper()}  (Цілісність: {zs.ZoneHealth:F0}%)", _headerLabelStyle);

            DrawBar(new Rect(diagBox.x + 16, diagBox.y + 42, 508, 20),
                $"Стан тканин: {zs.ZoneHealth:F0}/100", zs.ZoneHealth / 100f, GetSeverityColor(zs.GetZoneSeverity()));

            Rect woundsArea = new Rect(diagBox.x + 14, diagBox.y + 70, 512, 214);
            float contentH = (zs.IsFractured ? 36f : 0f) + Mathf.Max(40f, zs.Wounds.Count * 68f + 6f);
            _medWoundScroll = GUI.BeginScrollView(woundsArea, _medWoundScroll, new Rect(0, 0, 492, contentH));

            float wy = 2f;
            if (zs.IsFractured)
            {
                DrawStatusPill(new Rect(2, wy, 486, 28),
                    zs.IsSplinted ? "ПЕРЕЛОМ КІСТКИ (Накладено шину — зростається)" : "ПЕРЕЛОМ КІНЦІВКИ! Потрібна фіксуюча шина!",
                    zs.IsSplinted ? GameConstants.MoodleYellow : GameConstants.MoodleRed);
                wy += 34f;
            }

            if (zs.Wounds.Count == 0 && !zs.IsFractured)
            {
                GUI.Label(new Rect(6, wy + 4, 480, 34), "Ушкоджень у цій анатомічній зоні не виявлено. Стан задовільний.", _bodyLabelStyle);
            }
            else
            {
                for (int i = 0; i < zs.Wounds.Count; i++)
                {
                    var w = zs.Wounds[i];
                    Rect wr = new Rect(2, wy, 486, 62);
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
                    GUI.Label(new Rect(wr.x + 12, wr.y + 4, 468, 20),
                        $"{w.Type.ToUkrainian().ToUpper()} — {bState}{sutureTxt}{biteHint}", _headerLabelStyle);
                    GUI.Label(new Rect(wr.x + 12, wr.y + 26, 468, 32),
                        $"Кровотеча: {w.EffectiveBleedMlPerSec:F1} мл/с | Дезінфекція: {(w.IsDisinfected ? "Так" : "Ні")}\n" +
                        $"Локальна інфекція: {w.LocalInfection:F0}% | Загоєння: {w.HealProgress:F0}%",
                        _smallWrapStyle);
                    wy += 68f;
                }
            }
            GUI.EndScrollView();

            // Project Zomboid-style: show ONLY medicines actually present in inventory (count > 0)
            float btnY = diagBox.y + 308f;
            GUI.Label(new Rect(diagBox.x + 16, btnY - 26f, 508, 22), "МЕДИКАМЕНТИ В РЮКЗАКУ (АБО ПКМ ПО ЗОНІ ТІЛА):", _headerLabelStyle);

            var availableActions = BuildAvailableMedActions(inv, h, _selectedBodyZone);
            if (availableActions.Count == 0)
            {
                Rect emptyBox = new Rect(diagBox.x + 16f, btnY + 4f, 508f, 54f);
                DrawSolidRect(emptyBox, new Color(0.08f, 0.095f, 0.09f, 0.78f));
                DrawRectOutline(emptyBox, new Color(0.28f, 0.34f, 0.31f, 0.7f), 1f);
                GUI.Label(emptyBox, "У рюкзаку немає доступних медикаментів.\nЗнайдіть бинти, антисептик, шини або ліки.", _smallCenteredStyle);
            }
            else
            {
                float colW = 248f;
                float colGap = 12f;
                for (int i = 0; i < availableActions.Count; i++)
                {
                    int col = i % 2;
                    int row = i / 2;
                    Rect br = new Rect(diagBox.x + 16f + col * (colW + colGap), btnY + row * 42f, colW, 34f);
                    if (pointerInMedMenu)
                    {
                        GUI.Box(br, availableActions[i].Label, _buttonStyle);
                    }
                    else if (GUI.Button(br, availableActions[i].Label, _buttonStyle))
                    {
                        availableActions[i].Execute();
                        _bodyTexRefreshTimer = 0f;
                        AudioManager.Instance?.PlayUi();
                    }
                }
            }

            // Floating Project Zomboid-style RMB Context Menu over body parts
            if (_medContextOpen)
            {
                DrawMedicalContextMenu(contextMenuRect, contextMenuActions);
            }
        }

        private List<MedContextAction> BuildAvailableMedActions(InventorySystem inv, AnatomicalHealthSystem h, BodyZone zone)
        {
            var list = new List<MedContextAction>();
            if (inv == null || h == null) return list;

            int antiseptic = inv.CountItem("antiseptic");
            if (antiseptic > 0)
            {
                list.Add(new MedContextAction
                {
                    Label = $"Дезінфікувати ({antiseptic})",
                    Execute = () =>
                    {
                        if (h.DisinfectZone(zone)) inv.ConsumeItem("antiseptic", 1);
                        else GameEvents.RaiseToast("У цій зоні немає ран, що потребують дезінфекції.", MoodleSeverity.Yellow);
                    }
                });
            }

            int poultice = inv.CountItem("herbal_poultice");
            if (poultice > 0)
            {
                list.Add(new MedContextAction
                {
                    Label = $"Трав'яна припарка ({poultice})",
                    Execute = () =>
                    {
                        if (h.DisinfectZone(zone))
                        {
                            inv.ConsumeItem("herbal_poultice", 1);
                            h.TakePainkillers(24f);
                            h.TakeAntibiotics(18f);
                            GameEvents.RaiseToast("Рану оброблено трав'яною припаркою!", MoodleSeverity.Green);
                        }
                        else GameEvents.RaiseToast("У цій зоні немає ран для припарки.", MoodleSeverity.Yellow);
                    }
                });
            }

            int suture = inv.CountItem("suture_kit");
            if (suture > 0)
            {
                list.Add(new MedContextAction
                {
                    Label = $"Зашити рану ({suture})",
                    Execute = () =>
                    {
                        if (h.SutureZone(zone)) inv.ConsumeItem("suture_kit", 1);
                        else GameEvents.RaiseToast("У цій зоні немає глибоких ран для швів.", MoodleSeverity.Yellow);
                    }
                });
            }

            int threadCount = inv.CountItem("thread");
            if (threadCount >= 2)
            {
                list.Add(new MedContextAction
                {
                    Label = $"Зашити нитками (2/{threadCount}) [!]",
                    Execute = () =>
                    {
                        if (h.SutureZoneWithThread(zone)) inv.ConsumeItem("thread", 2);
                        else GameEvents.RaiseToast("У цій зоні немає глибоких ран для швів.", MoodleSeverity.Yellow);
                    }
                });
            }

            int sterile = inv.CountItem("sterile_bandage");
            if (sterile > 0)
            {
                list.Add(new MedContextAction
                {
                    Label = $"Стерильний бинт ({sterile})",
                    Execute = () =>
                    {
                        if (h.BandageZone(zone, BandageQuality.SterileBandage)) inv.ConsumeItem("sterile_bandage", 1);
                        else GameEvents.RaiseToast("У цій зоні немає відкритих ран.", MoodleSeverity.Yellow);
                    }
                });
            }

            int rag = inv.CountItem("dirty_rag");
            if (rag > 0)
            {
                list.Add(new MedContextAction
                {
                    Label = $"Брудна ганчірка ({rag}) [!]",
                    Execute = () =>
                    {
                        if (h.BandageZone(zone, BandageQuality.DirtyRag)) inv.ConsumeItem("dirty_rag", 1);
                        else GameEvents.RaiseToast("У цій зоні немає відкритих ран.", MoodleSeverity.Yellow);
                    }
                });
            }

            int splint = inv.CountItem("splint");
            if (splint > 0)
            {
                list.Add(new MedContextAction
                {
                    Label = $"Накласти шину ({splint})",
                    Execute = () =>
                    {
                        if (h.ApplySplint(zone)) inv.ConsumeItem("splint", 1);
                        else GameEvents.RaiseToast("У цій зоні немає перелому.", MoodleSeverity.Yellow);
                    }
                });
            }

            int medkit = inv.CountItem("medkit");
            if (medkit > 0)
            {
                list.Add(new MedContextAction
                {
                    Label = $"Аптечка ІФАК ({medkit})",
                    Execute = () =>
                    {
                        bool used = false;
                        if (h.DisinfectZone(zone)) used = true;
                        if (h.SutureZone(zone)) used = true;
                        if (h.BandageZone(zone, BandageQuality.SterileBandage)) used = true;
                        if (h.ApplySplint(zone)) used = true;
                        if (used)
                        {
                            inv.ConsumeItem("medkit", 1);
                            h.TakePainkillers(30f);
                            GameEvents.RaiseToast($"Аптечку ІФАК застосовано до зони: {zone.ToUkrainian()}!", MoodleSeverity.Green);
                        }
                        else GameEvents.RaiseToast("Ця зона не потребує лікування аптечкою.", MoodleSeverity.Yellow);
                    }
                });
            }

            int painkillers = inv.CountItem("painkillers");
            if (painkillers > 0)
            {
                list.Add(new MedContextAction
                {
                    Label = $"Знеболювальне ({painkillers})",
                    Execute = () =>
                    {
                        if (inv.ConsumeItem("painkillers", 1)) h.TakePainkillers();
                    }
                });
            }

            int antibiotics = inv.CountItem("antibiotics");
            if (antibiotics > 0)
            {
                list.Add(new MedContextAction
                {
                    Label = $"Антибіотики ({antibiotics})",
                    Execute = () =>
                    {
                        if (inv.ConsumeItem("antibiotics", 1)) h.TakeAntibiotics();
                    }
                });
            }

            return list;
        }

        private Rect GetMedicalContextMenuRect(float refW, float refH, int actionCount)
        {
            const float menuW = 248f;
            const float rowH = 30f;
            const float headerH = 26f;
            int rowCount = Mathf.Max(1, actionCount);
            float menuH = headerH + rowCount * rowH + 10f;
            float mx = Mathf.Clamp(_medContextPos.x, 8f, refW - menuW - 8f);
            float my = Mathf.Clamp(_medContextPos.y, 8f, refH - menuH - 8f);
            return new Rect(mx, my, menuW, menuH);
        }

        private void DrawMedicalContextMenu(Rect menuRect, List<MedContextAction> actions)
        {
            const float rowH = 30f;
            const float headerH = 26f;

            DrawSolidRect(new Rect(menuRect.x + 3f, menuRect.y + 3f, menuRect.width, menuRect.height), new Color(0f, 0f, 0f, 0.55f));
            DrawSolidRect(menuRect, new Color(0.10f, 0.125f, 0.115f, 0.98f));
            DrawRectOutline(menuRect, new Color(0.42f, 0.68f, 0.52f, 0.95f), 1.5f);

            Rect hdr = new Rect(menuRect.x + 1f, menuRect.y + 1f, menuRect.width - 2f, headerH);
            DrawSolidRect(hdr, new Color(0.16f, 0.23f, 0.19f, 1f));
            GUI.Label(new Rect(hdr.x + 8f, hdr.y + 3f, hdr.width - 16f, hdr.height - 4f),
                $"ЛІКУВАТИ: {_medContextZone.ToUkrainian().ToUpper()}", _headerLabelStyle);

            if (actions == null || actions.Count == 0)
            {
                GUI.Label(new Rect(menuRect.x + 10f, menuRect.y + headerH + 6f, menuRect.width - 20f, rowH),
                    "Немає медикаментів у рюкзаку", _smallLabelStyle);
            }
            else
            {
                for (int i = 0; i < actions.Count; i++)
                {
                    Rect itemRect = new Rect(menuRect.x + 5f, menuRect.y + headerH + 5f + i * rowH, menuRect.width - 10f, rowH - 2f);
                    if (GUI.Button(itemRect, actions[i].Label, _buttonStyle))
                    {
                        actions[i].Execute();
                        _medContextOpen = false;
                        _bodyTexRefreshTimer = 0f;
                        AudioManager.Instance?.PlayUi();
                        return;
                    }
                }
            }

            if (Event.current != null && Event.current.type == EventType.MouseDown && !menuRect.Contains(Event.current.mousePosition))
            {
                _medContextOpen = false;
            }
        }

        private void DrawBodySilhouetteHitbox(Rect r, BodyZone zone, bool blockPointerInput)
        {
            if (blockPointerInput) return;
            Event ev = Event.current;
            if (ev != null && ev.type == EventType.MouseDown && (ev.button == 0 || ev.button == 1) && r.Contains(ev.mousePosition))
            {
                _selectedBodyZone = zone;
                _bodyTexRefreshTimer = 0f;
                if (ev.button == 1)
                {
                    _medContextZone = zone;
                    _medContextPos = ev.mousePosition;
                    _medContextOpen = true;
                }
                else
                {
                    _medContextOpen = false;
                }
                AudioManager.Instance?.PlayUi();
                ev.Use();
            }
        }

        private void DrawBodyCalloutTag(Rect r, BodyZone zone, AnatomicalHealthSystem h, Vector2 lineFrom, Vector2 lineTo, bool blockPointerInput)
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

            if (blockPointerInput) return;
            Event ev = Event.current;
            if (ev != null && ev.type == EventType.MouseDown && (ev.button == 0 || ev.button == 1) && r.Contains(ev.mousePosition))
            {
                _selectedBodyZone = zone;
                _bodyTexRefreshTimer = 0f;
                if (ev.button == 1)
                {
                    _medContextZone = zone;
                    _medContextPos = ev.mousePosition;
                    _medContextOpen = true;
                }
                else
                {
                    _medContextOpen = false;
                }
                AudioManager.Instance?.PlayUi();
                ev.Use();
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
            GUI.Label(dot, symbol, _smallCenteredStyle);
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

        private static readonly float[,] HeadOuterProfile =
        {
            { 16f,  7.0f }, { 19f, 13.0f }, { 24f, 15.5f }, { 32f, 16.0f },
            { 35f, 18.0f }, { 42f, 17.6f }, { 45f, 14.8f }, { 52f, 13.0f },
            { 58f, 10.2f }, { 64f, 10.2f }, { 70f, 11.2f }, { 75f, 17.5f }
        };

        private static readonly float[,] TorsoOuterProfile =
        {
            {  68f, 10.8f }, {  73f, 20.5f }, {  79f, 34.0f }, {  87f, 40.0f },
            {  98f, 37.5f }, { 112f, 32.0f }, { 126f, 28.0f }, { 142f, 24.5f },
            { 156f, 26.0f }, { 170f, 30.5f }, { 184f, 32.5f }, { 194f, 32.0f }
        };

        private static readonly float[,] LegOuterProfile =
        {
            { 186f, 32.5f }, { 204f, 32.5f }, { 224f, 30.5f }, { 246f, 26.0f },
            { 258f, 24.0f }, { 270f, 26.5f }, { 284f, 26.5f }, { 304f, 22.5f },
            { 320f, 18.5f }, { 330f, 20.5f }, { 335f, 25.0f }, { 338f, 25.5f }
        };

        private static readonly float[,] LegInnerProfile =
        {
            { 188f, 0.0f }, { 194f, 2.4f }, { 206f, 3.8f }, { 230f, 5.0f },
            { 254f, 6.8f }, { 270f, 6.5f }, { 288f, 7.0f }, { 310f, 8.5f },
            { 326f, 8.0f }, { 333f, 6.5f }, { 338f, 6.0f }
        };

        private static float SampleSmoothCurve(float y, float[,] pts)
        {
            int n = pts.GetLength(0);
            if (y <= pts[0, 0]) return pts[0, 1];
            if (y >= pts[n - 1, 0]) return pts[n - 1, 1];
            for (int i = 0; i < n - 1; i++)
            {
                float y0 = pts[i, 0], y1 = pts[i + 1, 0];
                if (y >= y0 && y <= y1)
                {
                    float t = (y - y0) / (y1 - y0);
                    t = t * t * (3f - 2f * t);
                    return Mathf.Lerp(pts[i, 1], pts[i + 1, 1], t);
                }
            }
            return 0f;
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
            _bodyOuterEdgeMask = new bool[BodyTexW * BodyTexH];
            _bodyZoneSeamMask = new bool[BodyTexW * BodyTexH];
            _bodyPixels = new Color32[BodyTexW * BodyTexH];

            for (int ty = 0; ty < BodyTexH; ty++)
            {
                // Texture2D y=0 is bottom; map to top-down pixel coordinates (0 = top of head, 349 = bottom of feet)
                float py = (BodyTexH - 1) - ty;
                for (int px = 0; px < BodyTexW; px++)
                {
                    int idx = ty * BodyTexW + px;
                    EvaluateAnatomicalSilhouettePx(px, py, out sbyte zoneId, out float dist);
                    _bodyZoneMask[idx] = zoneId;
                    _bodyOuterEdgeMask[idx] = zoneId >= 0 && dist > -2.0f;
                }
            }

            // Precompute subtle inter-zone seams once
            for (int ty = 1; ty < BodyTexH - 1; ty++)
            {
                for (int px = 1; px < BodyTexW - 1; px++)
                {
                    int idx = ty * BodyTexW + px;
                    sbyte z = _bodyZoneMask[idx];
                    if (z < 0 || _bodyOuterEdgeMask[idx]) continue;
                    if (_bodyZoneMask[idx - 1] != z || _bodyZoneMask[idx + 1] != z ||
                        _bodyZoneMask[idx - BodyTexW] != z || _bodyZoneMask[idx + BodyTexW] != z)
                    {
                        _bodyZoneSeamMask[idx] = true;
                    }
                }
            }
        }

        private static void EvaluateAnatomicalSilhouettePx(float px, float py, out sbyte zoneId, out float dist)
        {
            float x = px - (BodyTexW * 0.5f);
            float ax = Mathf.Abs(x);
            float y = py;

            // 1. Head & Neck (uniform isotropic pixel space — no stretching!)
            float dHead = 999f;
            if (y >= 15f && y <= 76f)
            {
                float hw = SampleSmoothCurve(y, HeadOuterProfile);
                float dx = ax - hw;
                float dyTop = 16f - y;
                dHead = dyTop > 0f ? Mathf.Sqrt(Mathf.Max(0f, dx) * Mathf.Max(0f, dx) + dyTop * dyTop) : dx;
            }
            dHead = Mathf.Min(dHead, SdfTaperedCapsule(ax, y, 0f, 24f, 6.5f, 24f, 8.5f, 8.0f));

            // 2. Torso
            float dTorso = 999f;
            if (y >= 68f && y <= 194f)
            {
                float hw = SampleSmoothCurve(y, TorsoOuterProfile);
                dTorso = ax - hw;
                if (y > 190f)
                    dTorso = Mathf.Max(dTorso, y - 193f);
            }

            // 3. Legs
            float dLegs = 999f;
            if (y >= 186f && y <= 338f)
            {
                float outW = SampleSmoothCurve(y, LegOuterProfile);
                float inW = SampleSmoothCurve(y, LegInnerProfile);
                dLegs = Mathf.Max(ax - outW, inW - ax);
                if (y > 335f) dLegs = Mathf.Max(dLegs, y - 338f);
            }

            // 4. Arms + Open Palms + Thumbs (anatomical silhouette proportions)
            float dDeltoid = SdfEllipse(ax, y, 39.0f, 94f, 11.0f, 13.0f);
            float dUpperArm = SdfTaperedCapsule(ax, y, 42.0f, 95f, 46.5f, 136f, 10.5f, 8.8f);
            float dForearm = SdfTaperedCapsule(ax, y, 46.5f, 136f, 54.0f, 175f, 8.6f, 6.4f);
            float dHand = SdfTaperedCapsule(ax, y, 55.5f, 179f, 62.5f, 202f, 8.6f, 7.2f);
            float dThumb = SdfTaperedCapsule(ax, y, 59.0f, 182f, 72.5f, 190f, 3.8f, 2.7f);
            float dArm = SdfSmoothUnion(SdfSmoothUnion(dDeltoid, dUpperArm, 4.5f), dForearm, 3.5f);
            dArm = SdfSmoothUnion(dArm, SdfSmoothUnion(dHand, dThumb, 2.5f), 2.5f);

            float dBody = SdfSmoothUnion(dHead, dTorso, 3.5f);
            dBody = SdfSmoothUnion(dBody, dLegs, 3.0f);
            dist = SdfSmoothUnion(dBody, dArm, 4.5f);

            if (dist > 0f)
            {
                zoneId = -1;
                return;
            }

            // Check Arms BEFORE Legs so palms/fingers (y up to 209) never map to legs
            if (y < 69f)
                zoneId = (sbyte)BodyZone.Head;
            else if (dArm < dTorso && dArm < dLegs && ax > 33.5f && y >= 78f)
                zoneId = x < 0f ? (sbyte)BodyZone.LeftArm : (sbyte)BodyZone.RightArm;
            else if (y >= 191f)
                zoneId = x < 0f ? (sbyte)BodyZone.LeftLeg : (sbyte)BodyZone.RightLeg;
            else
                zoneId = (sbyte)BodyZone.Torso;
        }

        private static float SdfEllipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx;
            float dy = (y - cy) / ry;
            float k = Mathf.Sqrt(dx * dx + dy * dy);
            return (k - 1f) * Mathf.Min(rx, ry);
        }

        private static float SdfTaperedCapsule(float x, float y, float ax, float ay, float bx, float by, float rA, float rB)
        {
            float pax = x - ax, pay = y - ay;
            float bax = bx - ax, bay = by - ay;
            float h = Mathf.Clamp01((pax * bax + pay * bay) / Mathf.Max(0.0001f, bax * bax + bay * bay));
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

            var zoneFill = new Color32[6];
            float pulse = 0.84f + 0.16f * Mathf.Sin(Time.unscaledTime * 6.5f);
            for (int z = 0; z < 6; z++)
            {
                var status = h.GetZone((BodyZone)z);
                MoodleSeverity sev = status.GetZoneSeverity();
                bool isSel = (BodyZone)z == _selectedBodyZone;

                Color c = sev switch
                {
                    MoodleSeverity.Red => new Color(0.68f * pulse, 0.14f, 0.12f, 1f),
                    MoodleSeverity.Yellow => new Color(0.64f, 0.45f, 0.14f, 1f),
                    _ => new Color(0.085f, 0.100f, 0.114f, 1f) // Clean dark charcoal when healthy
                };
                if (isSel)
                    c = Color.Lerp(c, new Color(0.28f, 0.34f, 0.38f, 1f), sev == MoodleSeverity.Green ? 0.55f : 0.22f);

                zoneFill[z] = new Color32(
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.r * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.g * 255f), 0, 255),
                    (byte)Mathf.Clamp(Mathf.RoundToInt(c.b * 255f), 0, 255),
                    255);
            }

            sbyte selId = (sbyte)_selectedBodyZone;
            Color32 clear = new Color32(0, 0, 0, 0);
            Color32 outlineNormal = new Color32(212, 218, 222, 255);
            Color32 outlineSelected = new Color32(255, 255, 255, 255);
            Color32 seamNormal = new Color32(58, 66, 72, 220);
            Color32 seamSelected = new Color32(235, 242, 245, 255);

            int total = BodyTexW * BodyTexH;
            for (int idx = 0; idx < total; idx++)
            {
                sbyte zid = _bodyZoneMask[idx];
                if (zid < 0)
                {
                    _bodyPixels[idx] = clear;
                    continue;
                }

                if (_bodyOuterEdgeMask[idx])
                    _bodyPixels[idx] = zid == selId ? outlineSelected : outlineNormal;
                else if (_bodyZoneSeamMask[idx])
                    _bodyPixels[idx] = zid == selId ? seamSelected : seamNormal;
                else
                    _bodyPixels[idx] = zoneFill[zid];
            }

            _bodySilhouetteTex.SetPixels32(_bodyPixels);
            _bodySilhouetteTex.Apply();
        }

        // ====================================================================
        // 4. MODAL: SURVIVOR PROFILE, TELEMETRY, MEDICAL CHART & LORE JOURNAL
        // ====================================================================

        private void DrawProfileAndJournalModal(float refW, float refH, GameManager gm, PlayerController player)
        {
            DrawSolidRect(new Rect(0f, 0f, refW, refH), new Color(0.02f, 0.02f, 0.02f, 0.56f));
            Rect win = new Rect((refW - 980f) * 0.5f, (refH - 636f) * 0.5f, 980f, 636f);
            GUI.DrawTexture(win, _texParchmentBg);
            DrawRectOutline(win, new Color(0.46f, 0.38f, 0.26f, 0.95f), 2f);

            // Leather field-notebook spine along left edge with metal binder rings
            GUI.DrawTexture(new Rect(win.x, win.y, 20f, win.height), _texLeatherStrap);
            for (int r = 0; r < 6; r++)
            {
                float ry = win.y + 72f + r * 96f;
                DrawSolidRect(new Rect(win.x + 5f, ry, 18f, 7f), new Color(0.68f, 0.66f, 0.58f, 0.9f));
                DrawRectOutline(new Rect(win.x + 5f, ry, 18f, 7f), new Color(0.22f, 0.20f, 0.16f, 1f), 1f);
            }

            DrawHeaderBar(new Rect(win.x + 20f, win.y + 2f, win.width - 22f, 40f),
                "ПОЛЬОВИЙ БЛОКНОТ ВЦІЛІЛОГО, МЕДИЧНИЙ ЛИСТ ТА АРХІВ СЕКТОРА", () => CurrentModal = ActiveModalWindow.None);

            float tabY = win.y + 50f;
            if (GUI.Button(new Rect(win.x + 32, tabY, 222, 32), "1. Біометрика і Бойовий облік", _buttonStyle)) _journalSubTab = 0;
            if (GUI.Button(new Rect(win.x + 262, tabY, 222, 32), "2. Медичний лист травм", _buttonStyle)) _journalSubTab = 1;
            if (GUI.Button(new Rect(win.x + 492, tabY, 222, 32), "3. Записки мешканців", _buttonStyle)) _journalSubTab = 2;
            if (GUI.Button(new Rect(win.x + 722, tabY, 236, 32), "4. Меморіал (Рекорди)", _buttonStyle)) _journalSubTab = 3;

            Rect body = new Rect(win.x + 32, win.y + 92f, 926f, 524f);
            GUI.DrawTexture(body, _texPocketRecess);
            DrawRectOutline(body, new Color(0.42f, 0.36f, 0.26f, 0.85f), 1f);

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
                    _smallWrapStyle);
            }
        }

        // ====================================================================
        // 5. MODAL: SETTINGS, LEFT-HANDED UI, CUSTOM HOTKEYS & LAB 4 DEMO TOOLS
        // ====================================================================

        private void DrawSettingsAndKeybindsModal(float refW, float refH, GameManager gm, PlayerController player)
        {
            DrawSolidRect(new Rect(0f, 0f, refW, refH), new Color(0.02f, 0.025f, 0.02f, 0.56f));
            float winH = _showLabDemoTools ? 820f : 716f;
            Rect win = new Rect((refW - 880f) * 0.5f, Mathf.Max(10f, (refH - winH) * 0.5f), 880f, winH);
            GUI.DrawTexture(win, _texCanvasBg);
            DrawRectOutline(win, new Color(0.42f, 0.46f, 0.34f, 0.96f), 2f);
            DrawStitchedBorder(new Rect(win.x + 6f, win.y + 6f, win.width - 12f, win.height - 12f), new Color(0.68f, 0.62f, 0.42f, 0.35f));

            DrawHeaderBar(new Rect(win.x + 2f, win.y + 2f, win.width - 4f, 40f), "ПАУЗА // ЗВУК, РЮКЗАК-UI ТА КЕРУВАННЯ", () =>
            {
                CurrentModal = ActiveModalWindow.None;
                gm.SetPaused(false);
            });

            float x = win.x + 24f;
            float y = win.y + 54f;

            // Handedness & Acoustic toggles
            string handText = GameInput.Handedness == HudHandedness.LeftHanded
                ? "Компонування HUD: ДЛЯ ЛІВШІ (Дзеркальний)"
                : "Компонування HUD: СТАНДАРТНИЙ (Правша)";
            if (GUI.Button(new Rect(x, y, 420, 32), handText, _buttonStyle))
            {
                GameInput.SetHandedness(GameInput.Handedness == HudHandedness.RightHanded
                    ? HudHandedness.LeftHanded : HudHandedness.RightHanded);
                AudioManager.Instance?.PlayUi();
            }

            if (GUI.Button(new Rect(x + 432, y, 224, 32),
                $"Хвилі звуку: {(GameInput.ShowAcousticRings ? "УВІМК." : "ВИМК.")}", _buttonStyle))
            {
                GameInput.SetShowAcousticRings(!GameInput.ShowAcousticRings);
                AudioManager.Instance?.PlayUi();
            }

            if (GUI.Button(new Rect(x + 666, y, 166, 32), "Скинути клавіші", _buttonStyle))
            {
                GameInput.SetDefaults();
                GameInput.SaveSettings();
                AudioManager.Instance?.PlayUi();
            }

            // 3-Channel Volume Mixer (Master / SFX / Ambient)
            y += 42f;
            DrawVolumeMixerBlock(new Rect(x, y, 832f, 106f));
            y += 116f;

            // Custom Keybind List
            GUI.Label(new Rect(x, y, 600, 22), "ІНДИВІДУАЛЬНІ ГАРЯЧІ КЛАВІШІ (Натисніть кнопку, щоб перепризначити):", _headerLabelStyle);
            y += 26f;

            float scrollH = _showLabDemoTools ? 176f : 264f;
            Rect keyScrollRect = new Rect(x, y, 832f, scrollH);
            var actions = (GameActionKey[])Enum.GetValues(typeof(GameActionKey));
            Rect keyContent = new Rect(0, 0, 808f, actions.Length * 36f);
            _settingsScroll = GUI.BeginScrollView(keyScrollRect, _settingsScroll, keyContent);

            for (int i = 0; i < actions.Length; i++)
            {
                var act = actions[i];
                Rect row = new Rect(4, i * 35f, 800f, 31f);
                GUI.DrawTexture(row, _texPocketRecess);
                GUI.Label(new Rect(row.x + 12, row.y + 6, 470, 20), GameInput.GetActionLabelUkrainian(act), _bodyLabelStyle);

                bool waiting = _awaitingRebindAction.HasValue && _awaitingRebindAction.Value == act;
                string btnTxt = waiting ? "[Натисніть клавішу...]" : GameInput.GetBoundKey(act).ToString();
                if (GUI.Button(new Rect(row.x + 536, row.y + 3, 252, 25), btnTxt, _buttonStyle))
                {
                    _awaitingRebindAction = act;
                }
            }
            GUI.EndScrollView();

            // Prototype Verification / Lab 4 Defense Demonstration Controls
            float demoY = y + scrollH + 10f;
            if (GUI.Button(new Rect(x, demoY, 832, 28),
                _showLabDemoTools ? "▼ Сховати панель тестування систем (Демонстрація механік ГДД)" : "▶ Панель тестування систем (Швидка демонстрація механік ГДД)", _buttonStyle))
            {
                _showLabDemoTools = !_showLabDemoTools;
            }

            if (_showLabDemoTools && player != null)
            {
                demoY += 32f;
                // Row 1: Time, Trauma, AI Horde
                if (GUI.Button(new Rect(x, demoY, 270, 30), "+24 год (Колапс Води/Світла)", _buttonStyle))
                    gm.AdvanceClockByHours(24f);
                if (GUI.Button(new Rect(x + 281, demoY, 270, 30), "Тест: Рана + Перелом", _buttonStyle))
                    player.Health.ApplyAnatomicalDamage(BodyZone.LeftLeg, 24f, WoundType.DeepWound, true);
                if (GUI.Button(new Rect(x + 562, demoY, 270, 30), "Тест: Мігруюча орда ШІ", _buttonStyle))
                    gm.Director?.TriggerMigratingHorde(gm.CurrentDay);

                demoY += 34f;
                // Row 2: Medkit, Arsenal, Full Healing
                if (GUI.Button(new Rect(x, demoY, 270, 30), "Видати медпакет (Шов, Шина, Спирт)", _buttonStyle))
                {
                    player.Inventory.TryAddItem(ItemInstance.Create("suture_kit", 2));
                    player.Inventory.TryAddItem(ItemInstance.Create("splint", 2));
                    player.Inventory.TryAddItem(ItemInstance.Create("antiseptic", 2));
                    player.Inventory.TryAddItem(ItemInstance.Create("sterile_bandage", 4));
                    player.Inventory.TryAddItem(ItemInstance.Create("painkillers", 2));
                    player.Inventory.TryAddItem(ItemInstance.Create("antibiotics", 2));
                    GameEvents.RaiseToast("Медичний набір додано в інвентар", MoodleSeverity.Green);
                }
                if (GUI.Button(new Rect(x + 281, demoY, 270, 30), "Видати арсенал (Рушниця, Лом)", _buttonStyle))
                {
                    player.Inventory.TryAddItem(ItemInstance.Create("shotgun", 1));
                    player.Inventory.TryAddItem(ItemInstance.Create("ammo_shells", 18));
                    player.Inventory.TryAddItem(ItemInstance.Create("crowbar", 1));
                    GameEvents.RaiseToast("Арсенал додано в інвентар", MoodleSeverity.Green);
                }
                if (GUI.Button(new Rect(x + 562, demoY, 270, 30), "Повне одужання (Очистити травми)", _buttonStyle))
                {
                    player.Health.ResetFullHealth();
                    GameEvents.RaiseToast("Усі рани, переломи та сепсис усунуто", MoodleSeverity.Green);
                }

                demoY += 34f;
                // Row 3: Weather & Survival gear
                if (GUI.Button(new Rect(x, demoY, 270, 30), "Погода: Холодна злива", _buttonStyle))
                    gm.SetWeatherDebug(WeatherType.ColdStorm);
                if (GUI.Button(new Rect(x + 281, demoY, 270, 30), "Погода: Густий туман", _buttonStyle))
                    gm.SetWeatherDebug(WeatherType.DenseFog);
                if (GUI.Button(new Rect(x + 562, demoY, 270, 30), "Матеріали, Пальне & Рюкзак", _buttonStyle))
                {
                    player.Inventory.TryAddItem(ItemInstance.Create("wood_plank", 10));
                    player.Inventory.TryAddItem(ItemInstance.Create("nails", 20));
                    player.Inventory.TryAddItem(ItemInstance.Create("fuel_can", 2));
                    player.Inventory.EquipBackpack();
                    GameEvents.RaiseToast("Будматеріали та рюкзак споряджено", MoodleSeverity.Green);
                }
            }

            // Bottom Pause Actions (with Save & Return to Main Menu!)
            float botY = win.y + win.height - 54f;
            if (GUI.Button(new Rect(x, botY, 240, 38), "Продовжити виживання", _buttonStyle))
            {
                CurrentModal = ActiveModalWindow.None;
                gm.SetPaused(false);
                AudioManager.Instance?.PlayUi();
            }
            if (GUI.Button(new Rect(x + 256, botY, 332, 38), "Зберегти і вийти в меню", _buttonStyle))
            {
                gm.SaveAndReturnToMenu();
                RefreshSaveSummaryCache();
                CurrentModal = ActiveModalWindow.MainMenu;
                AudioManager.Instance?.PlayUi();
            }
            if (GUI.Button(new Rect(x + 604, botY, 228, 38), "Зберегти і вийти з гри", _buttonStyle))
            {
                gm.SaveAndReturnToMenu();
                Application.Quit();
            }
        }

        // ====================================================================
        // 6. MAIN MENU & PERMADEATH MEMORIAL SCREENS
        // ====================================================================

        private void DrawMainMenuModal(float refW, float refH)
        {
            if (!_hasCachedSaveSummary)
                RefreshSaveSummaryCache();

            // 1. Realistic twilight pine forest with campfire & lone survivor + subtle live firelight, embers & mist
            DrawMainMenuCampfireBackdrop(refW, refH);

            // 2. Smooth smoky dark gradient on the left half so menu typography reads cleanly without hiding the campfire
            if (_texMenuScrim != null)
                GUI.DrawTexture(new Rect(0f, 0f, refW * 0.52f, refH), _texMenuScrim, ScaleMode.StretchToFill);

            float leftX = 76f;
            float menuW = 396f;
            float topY = Mathf.Clamp(refH * 0.12f, 52f, 148f);

            // 3. Clean Atmospheric Title Block (no backpack / no heavy card frame)
            GUI.Label(new Rect(leftX, topY, 520f, 52f), "LAST BLOCK", _menuTitleStyle);
            // Warm ember-orange accent rule underneath title
            DrawSolidRect(new Rect(leftX, topY + 56f, 224f, 3f), new Color(0.92f, 0.48f, 0.18f, 0.95f));
            DrawSolidRect(new Rect(leftX + 224f, topY + 57f, 172f, 1f), new Color(0.70f, 0.74f, 0.78f, 0.35f));
            GUI.Label(new Rect(leftX, topY + 66f, 440f, 40f),
                "ОСТАННІЙ КВАРТАЛ  •  СЕКТОР-7Д\n2D Survival Sandbox",
                _menuSubtitleStyle);

            float y = topY + 132f;
            var gm = GameManager.Instance;
            bool hasLiveSession = gm != null && gm.Player != null && gm.Player.Health != null && !gm.Player.Health.IsDead && gm.TotalElapsedGameHours > 0.005f;
            bool canContinue = _cachedHasSave || hasLiveSession;

            // Primary Continue button if a saved run or active session exists
            if (_cachedHasSave)
            {
                int shh = Mathf.FloorToInt(_cachedSaveHour) % 24;
                int smm = Mathf.FloorToInt((_cachedSaveHour - Mathf.Floor(_cachedSaveHour)) * 60f);
                Rect contRect = new Rect(leftX, y, menuW, 56f);
                if (GUI.Button(contRect, GUIContent.none, _menuPrimaryButtonStyle))
                {
                    if (gm != null && gm.LoadSavedSurvivalRun())
                        CurrentModal = ActiveModalWindow.None;
                    AudioManager.Instance?.PlayUi();
                }
                GUI.Label(new Rect(leftX + 18f, y + 8f, menuW - 28f, 22f), "ПРОДОВЖИТИ ВИЖИВАННЯ", _headerLabelStyle);
                GUI.Label(new Rect(leftX + 18f, y + 31f, menuW - 28f, 18f),
                    $"Збереження: День {_cachedSaveDay}, {shh:D2}:{smm:D2}  •  {_cachedSaveSurvivor}", _smallLabelStyle);
                y += 66f;
            }
            else if (hasLiveSession)
            {
                if (GUI.Button(new Rect(leftX, y, menuW, 46f), "ПРОДОВЖИТИ ПОТОЧНУ СЕСІЮ", _menuPrimaryButtonStyle))
                {
                    gm.ResumeGameplay();
                    CurrentModal = ActiveModalWindow.None;
                    AudioManager.Instance?.PlayUi();
                }
                y += 58f;
            }

            // Start New Run button
            if (GUI.Button(new Rect(leftX, y, menuW, 46f), "ПОЧАТИ НОВЕ ВИЖИВАННЯ", canContinue ? _menuButtonStyle : _menuPrimaryButtonStyle))
            {
                if (gm != null)
                {
                    gm.ActiveBalanceIndex = _selectedBalanceIndex;
                    gm.ActiveBalanceProfile = SurvivalBalanceProfileSO.CreateRuntimePreset(_selectedBalanceIndex);
                    gm.StartNewSurvivalRun(startPausedOnMenu: false);
                }
                CurrentModal = ActiveModalWindow.None;
                AudioManager.Instance?.PlayUi();
            }
            y += 56f;

            // Clean 3-option difficulty selector
            GUI.Label(new Rect(leftX, y, menuW, 18f), "СКЛАДНІСТЬ НОВОЇ ГРИ", _smallLabelStyle);
            y += 22f;
            string[] diffLabels = { "Дослідник", "Хардкор", "Реалізм" };
            float pillW = (menuW - 12f) / 3f;
            for (int d = 0; d < 3; d++)
            {
                bool active = _selectedBalanceIndex == d;
                Rect pr = new Rect(leftX + d * (pillW + 6f), y, pillW, 30f);
                GUI.DrawTexture(pr, active ? _texMenuBtnPrimary : _texMenuBtnNormal);
                if (active)
                    DrawRectOutline(pr, new Color(0.95f, 0.62f, 0.28f, 1f), 1.5f);
                GUI.Label(pr, diffLabels[d], active ? _headerCenteredStyle : _smallCenteredStyle);
                if (GUI.Button(pr, GUIContent.none, GUIStyle.none))
                {
                    _selectedBalanceIndex = d;
                    if (gm != null)
                    {
                        gm.ActiveBalanceIndex = d;
                        gm.ActiveBalanceProfile = SurvivalBalanceProfileSO.CreateRuntimePreset(d);
                    }
                    AudioManager.Instance?.PlayUi();
                }
            }
            y += 46f;

            // Audio Settings Drawer toggle
            if (GUI.Button(new Rect(leftX, y, menuW, 40f),
                _showMainMenuAudio ? "НАЛАШТУВАННЯ ЗВУКУ   [−]" : "НАЛАШТУВАННЯ ЗВУКУ   [+]", _menuButtonStyle))
            {
                _showMainMenuAudio = !_showMainMenuAudio;
                if (_showMainMenuAudio) _showMainMenuControls = false;
                AudioManager.Instance?.PlayUi();
            }
            y += 48f;

            // Controls Reference Drawer toggle
            if (GUI.Button(new Rect(leftX, y, menuW, 40f),
                _showMainMenuControls ? "КЕРУВАННЯ ТА КЛАВІШІ   [−]" : "КЕРУВАННЯ ТА КЛАВІШІ   [+]", _menuButtonStyle))
            {
                _showMainMenuControls = !_showMainMenuControls;
                if (_showMainMenuControls) _showMainMenuAudio = false;
                AudioManager.Instance?.PlayUi();
            }
            y += 48f;

            // Quit Game button
            if (GUI.Button(new Rect(leftX, y, menuW, 40f), "ВИЙТИ З ГРИ", _menuButtonStyle))
            {
                AudioManager.Instance?.PlayUi();
                Application.Quit();
            }

            // Sleek dark-glass side drawer beside menu buttons (never covers the campfire or survivor!)
            float drawerX = leftX + menuW + 24f;
            float drawerY = topY + 132f;
            if (_showMainMenuAudio)
            {
                Rect audioCard = new Rect(drawerX, drawerY, 476f, 152f);
                DrawSolidRect(audioCard, new Color(0.045f, 0.055f, 0.068f, 0.88f));
                DrawRectOutline(audioCard, new Color(0.85f, 0.50f, 0.22f, 0.72f), 1f);
                GUI.Label(new Rect(audioCard.x + 16f, audioCard.y + 10f, audioCard.width - 32f, 22f), "МІКШЕР ГУЧНОСТІ", _headerLabelStyle);
                DrawVolumeMixerBlock(new Rect(audioCard.x + 12f, audioCard.y + 38f, audioCard.width - 24f, 102f));
            }
            else if (_showMainMenuControls)
            {
                Rect helpBox = new Rect(drawerX, drawerY, 484f, 212f);
                DrawSolidRect(helpBox, new Color(0.045f, 0.055f, 0.068f, 0.88f));
                DrawRectOutline(helpBox, new Color(0.45f, 0.52f, 0.58f, 0.65f), 1f);
                GUI.Label(new Rect(helpBox.x + 16f, helpBox.y + 12f, helpBox.width - 32f, 22f), "ОСНОВНЕ КЕРУВАННЯ", _headerLabelStyle);
                GUI.Label(new Rect(helpBox.x + 16f, helpBox.y + 42f, helpBox.width - 32f, 158f),
                    "[WASD] — Рух   |   [Shift] — Біг   |   [C / Ctrl] — Стелс-присід\n" +
                    "[Миша] — Огляд 90° і приціл   |   [ЛКМ] — Удар / постріл\n" +
                    "[R] — Перезарядка   |   [V] — Поштовх   |   [G] — Приманка\n" +
                    "[F] — Ліхтар   |   [E] — Взаємодія, двері, вимикачі світла, лут\n" +
                    "[B] — Барикадувати вікно / двері дошками\n" +
                    "[Tab / I] — Рюкзак і Крафт   |   [H] — Аптечка   |   [Q] — Швидкий бинт\n" +
                    "[J] — Польовий блокнот   |   [Esc] — Пауза і збереження",
                    _smallWrapStyle);
            }

            // Bottom-left clean footer credit
            GUI.Label(new Rect(leftX, refH - 36f, 640f, 22f),
                "КН-24-3  •  Ткачук Олексій, Тончук Артемій, Білоіваненко Костянтин  •  LAST BLOCK",
                _smallLabelStyle);
        }

        private void DrawMainMenuCampfireBackdrop(float refW, float refH)
        {
            DrawSolidRect(new Rect(0f, 0f, refW, refH), new Color(0.020f, 0.028f, 0.036f, 1f));

            // Aspect-preserving cover rect so the 16:9 key art fills any screen ratio cleanly without distortion
            Rect imgRect = new Rect(0f, 0f, refW, refH);
            if (_texMenuCampfireBg != null)
            {
                float imgAspect = (float)_texMenuCampfireBg.width / Mathf.Max(1, _texMenuCampfireBg.height);
                float scrAspect = refW / Mathf.Max(1f, refH);
                if (scrAspect > imgAspect)
                {
                    float drawH = refW / imgAspect;
                    imgRect = new Rect(0f, (refH - drawH) * 0.5f, refW, drawH);
                }
                else
                {
                    float drawW = refH * imgAspect;
                    imgRect = new Rect((refW - drawW) * 0.5f, 0f, drawW, refH);
                }
                GUI.DrawTexture(imgRect, _texMenuCampfireBg, ScaleMode.StretchToFill);
            }

            float t = Time.unscaledTime;

            // Aligned directly with the realistic campfire flames in survival_title_key_art (57.0%, 75.5%)
            float fireX = imgRect.x + imgRect.width * 0.570f;
            float fireY = imgRect.y + imgRect.height * 0.755f;

            // 1. Subtle realistic firelight breathing over flames & surrounding clearing
            if (_texMenuFireGlow != null)
            {
                float flicker = 0.86f + 0.09f * Mathf.Sin(t * 6.8f) + 0.05f * Mathf.Sin(t * 14.3f + 0.9f);
                float wideR = imgRect.width * 0.22f * (0.97f + 0.04f * Mathf.Sin(t * 4.7f));
                Color prev = GUI.color;
                GUI.color = new Color(1.0f, 0.50f, 0.14f, 0.15f * flicker);
                GUI.DrawTexture(new Rect(fireX - wideR, fireY - wideR * 0.85f, wideR * 2f, wideR * 1.7f), _texMenuFireGlow);

                float coreR = imgRect.width * 0.075f * flicker;
                GUI.color = new Color(1.0f, 0.76f, 0.30f, 0.18f * flicker);
                GUI.DrawTexture(new Rect(fireX - coreR, fireY - coreR, coreR * 2f, coreR * 2f), _texMenuFireGlow);
                GUI.color = prev;
            }

            // 2. Subtle cool forest mist drifting slowly across the misty pines
            if (_texMenuMist != null)
            {
                Color prev = GUI.color;
                for (int m = 0; m < 2; m++)
                {
                    float phase = Mathf.Repeat(t * (0.014f + m * 0.006f) + m * 0.45f, 1f);
                    float mx = Mathf.Lerp(-refW * 0.20f, refW * 0.95f, phase);
                    float my = imgRect.y + imgRect.height * (0.50f + m * 0.14f);
                    float mw = refW * 0.46f;
                    float mh = refH * 0.22f;
                    float fade = Mathf.Sin(phase * Mathf.PI);
                    GUI.color = new Color(0.56f, 0.66f, 0.76f, 0.06f * fade);
                    GUI.DrawTexture(new Rect(mx - mw * 0.5f, my - mh * 0.5f, mw, mh), _texMenuMist);
                }
                GUI.color = prev;
            }

            // 3. Delicate fine rising sparks/embers drifting gently into the night smoke
            for (int i = 0; i < 20; i++)
            {
                float seed = i * 1.61803f;
                float speed = 0.13f + (i % 5) * 0.028f;
                float life = Mathf.Repeat(t * speed + seed * 0.41f, 1f);
                float sway = Mathf.Sin(t * (1.6f + (i % 3) * 0.45f) + seed * 2.9f) * (10f + life * 28f);
                float startJitterX = Mathf.Sin(seed * 11.3f) * 20f;
                float ex = fireX + startJitterX + sway + life * 12f;
                float ey = fireY - 14f - life * (imgRect.height * (0.32f + (i % 4) * 0.05f));
                float alpha = Mathf.Sin(life * Mathf.PI) * (0.50f + 0.45f * Mathf.Sin(t * 10f + seed));
                float sz = Mathf.Lerp(3.2f, 1.4f, life);
                Color emberCol = Color.Lerp(
                    new Color(1.0f, 0.85f, 0.40f, alpha),
                    new Color(0.95f, 0.36f, 0.12f, alpha * 0.80f),
                    life);
                DrawSolidRect(new Rect(ex, ey, sz, sz), emberCol);
            }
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
                RefreshSaveSummaryCache();
                CurrentModal = ActiveModalWindow.MainMenu;
            }
        }

        private void RefreshSaveSummaryCache()
        {
            _hasCachedSaveSummary = true;
            _cachedHasSave = SaveGameManager.TryGetSaveSummary(out _cachedSaveDay, out _cachedSaveHour, out _cachedSaveSurvivor);
        }

        private void DrawVolumeMixerBlock(Rect area)
        {
            GUI.DrawTexture(area, _texPocketRecess);
            DrawRectOutline(area, new Color(0.38f, 0.42f, 0.30f, 0.9f), 1f);

            float lx = area.x + 14f;
            float sx = area.x + 240f;
            float sw = area.width - 364f;
            float bx = sx + sw + 14f;

            // Row 1: Master Volume
            float r1 = area.y + 10f;
            GUI.Label(new Rect(lx, r1, 220f, 22f), $"Загальна гучність: {(GameInput.MasterVolume * 100f):F0}%", _smallLabelStyle);
            float newMaster = GUI.HorizontalSlider(new Rect(sx, r1 + 5f, sw, 18f), GameInput.MasterVolume, 0f, 1f);
            if (Mathf.Abs(newMaster - GameInput.MasterVolume) > 0.005f)
                GameInput.SetMasterVolume(newMaster);

            // Row 2: SFX Volume
            float r2 = area.y + 40f;
            GUI.Label(new Rect(lx, r2, 220f, 22f), $"Звуки / Зомбі (SFX): {(GameInput.SfxVolume * 100f):F0}%", _smallLabelStyle);
            float newSfx = GUI.HorizontalSlider(new Rect(sx, r2 + 5f, sw, 18f), GameInput.SfxVolume, 0f, 1f);
            if (Mathf.Abs(newSfx - GameInput.SfxVolume) > 0.005f)
                GameInput.SetSfxVolume(newSfx);

            // Row 3: Ambient Volume
            float r3 = area.y + 70f;
            GUI.Label(new Rect(lx, r3, 220f, 22f), $"Атмосфера (вітер/дощ): {(GameInput.AmbientVolume * 100f):F0}%", _smallLabelStyle);
            float newAmb = GUI.HorizontalSlider(new Rect(sx, r3 + 5f, sw, 18f), GameInput.AmbientVolume, 0f, 1f);
            if (Mathf.Abs(newAmb - GameInput.AmbientVolume) > 0.005f)
                GameInput.SetAmbientVolume(newAmb);

            // Quick test sound button
            if (GUI.Button(new Rect(bx, area.y + 34f, 96f, 36f), "Тест SFX", _buttonStyle))
            {
                AudioManager.Instance?.Play2D("light_switch", 0.75f, 1f);
            }
        }

        private void DrawStitchedBorder(Rect r, Color stitchCol)
        {
            const float dash = 7f;
            const float step = 12f;
            for (float x = r.x; x < r.xMax - 4f; x += step)
            {
                float w = Mathf.Min(dash, r.xMax - x);
                DrawSolidRect(new Rect(x, r.y, w, 1f), stitchCol);
                DrawSolidRect(new Rect(x, r.yMax - 1f, w, 1f), stitchCol);
            }
            for (float y = r.y; y < r.yMax - 4f; y += step)
            {
                float h = Mathf.Min(dash, r.yMax - y);
                DrawSolidRect(new Rect(r.x, y, 1f, h), stitchCol);
                DrawSolidRect(new Rect(r.xMax - 1f, y, 1f, h), stitchCol);
            }
        }

        private void DrawZipperStrip(Rect r)
        {
            DrawSolidRect(r, new Color(0.08f, 0.09f, 0.07f, 0.96f));
            DrawSolidRect(new Rect(r.x, r.y + r.height * 0.5f - 1f, r.width, 2f), new Color(0.24f, 0.25f, 0.23f, 0.9f));
            Color toothLight = new Color(0.64f, 0.65f, 0.60f, 0.9f);
            Color toothDark = new Color(0.42f, 0.44f, 0.40f, 0.9f);
            int idx = 0;
            for (float x = r.x + 4f; x < r.xMax - 22f; x += 6f)
            {
                float ty = (idx++ % 2 == 0) ? r.y + 1f : r.y + r.height - 4f;
                DrawSolidRect(new Rect(x, ty, 3f, 3f), (idx % 2 == 0) ? toothLight : toothDark);
            }
            // Brass zipper slider pull on right end
            Rect pull = new Rect(r.xMax - 20f, r.y - 2f, 16f, r.height + 4f);
            DrawSolidRect(pull, new Color(0.76f, 0.58f, 0.24f, 1f));
            DrawRectOutline(pull, new Color(0.22f, 0.16f, 0.06f, 1f), 1f);
            DrawSolidRect(new Rect(pull.x + 4f, pull.y + 4f, 8f, 4f), new Color(0.18f, 0.14f, 0.08f, 1f));
        }

        private void DrawBuckleStrap(Rect r)
        {
            // Leather/webbing strap
            GUI.DrawTexture(r, _texLeatherStrap);
            DrawRectOutline(r, new Color(0.10f, 0.07f, 0.04f, 0.95f), 1f);
            // Brass buckle frame near lower half
            float by = r.y + r.height * 0.55f;
            float bh = Mathf.Min(16f, r.height * 0.34f);
            Rect buckle = new Rect(r.x - 2f, by, r.width + 4f, bh);
            DrawSolidRect(buckle, new Color(0.78f, 0.60f, 0.26f, 1f));
            DrawSolidRect(new Rect(buckle.x + 3f, buckle.y + 3f, buckle.width - 6f, Mathf.Max(2f, buckle.height - 6f)), new Color(0.20f, 0.14f, 0.08f, 1f));
            DrawSolidRect(new Rect(buckle.x + buckle.width * 0.5f - 1f, buckle.y + 2f, 2f, buckle.height - 4f), new Color(0.92f, 0.78f, 0.40f, 1f));
        }

        private void DrawRivets(Rect r, Color rivetCol)
        {
            const float pad = 5f;
            const float sz = 4f;
            DrawSolidRect(new Rect(r.x + pad, r.y + pad, sz, sz), rivetCol);
            DrawSolidRect(new Rect(r.xMax - pad - sz, r.y + pad, sz, sz), rivetCol);
            DrawSolidRect(new Rect(r.x + pad, r.yMax - pad - sz, sz, sz), rivetCol);
            DrawSolidRect(new Rect(r.xMax - pad - sz, r.yMax - pad - sz, sz, sz), rivetCol);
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
                Rect r = new Rect(refW - 462f, y, 442f, 34f);
                GUI.Box(r, GUIContent.none, _panelStyle);
                DrawSolidRect(new Rect(r.x, r.y, 5f, r.height), GetSeverityColor(t.Severity));
                GUI.Label(new Rect(r.x + 12, r.y, r.width - 18f, r.height), t.Text, _smallLabelStyle);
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
                return "[!] ТЕРМІНОВО: Зупиніть кровотечу бинтом [Q] або у вікні Аптечки [H]!";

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
            Rect badge = new Rect(gx - 16f, gy - half - 24f, 32f, 20f);
            DrawSolidRect(badge, new Color(0.08f, 0.09f, 0.10f, 0.92f));
            DrawRectOutline(badge, bracketCol, 1f);
            GUI.Label(badge, "[E]", _headerCenteredStyle);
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
            GUI.Label(new Rect(r.x + 14f, r.y, r.width - 104f, r.height), title, _headerLabelStyle);
            float btnH = Mathf.Min(28f, r.height - 8f);
            if (GUI.Button(new Rect(r.x + r.width - 84f, r.y + (r.height - btnH) * 0.5f, 76f, btnH), "Закрити", _buttonStyle))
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
            GUI.Label(new Rect(r.x + 7f, r.y, r.width - 12f, r.height), label, _barLabelStyle);
        }

        private void DrawStatusPill(Rect r, string text, Color indicatorCol)
        {
            DrawSolidRect(r, new Color(0.11f, 0.125f, 0.135f, 0.95f));
            DrawSolidRect(new Rect(r.x, r.y, 6f, r.height), indicatorCol);
            DrawRectOutline(r, new Color(0.28f, 0.31f, 0.32f, 0.75f), 1f);
            GUI.Label(new Rect(r.x + 11f, r.y, r.width - 14f, r.height), text, _barLabelStyle);
        }

        private void DrawSolidRect(Rect r, Color col)
        {
            Color prev = GUI.color;
            col.a *= prev.a;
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

        private static Texture2D MakeWeaveTex(int w, int h, Color baseCol, Color borderCol, float grain)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var cols = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    if (edge)
                    {
                        cols[y * w + x] = borderCol;
                        continue;
                    }
                    // Subtle military canvas twill crosshatch pattern
                    float weave = (((x + y) & 3) == 0 ? grain : (((x - y) & 3) == 0 ? -grain * 0.7f : 0f));
                    cols[y * w + x] = new Color(
                        Mathf.Clamp01(baseCol.r + weave),
                        Mathf.Clamp01(baseCol.g + weave),
                        Mathf.Clamp01(baseCol.b + weave * 0.8f),
                        baseCol.a);
                }
            }
            t.SetPixels(cols);
            t.Apply();
            return t;
        }

        private static Texture2D MakeHorizontalGradientTex(int w, int h, Color leftCol, Color rightCol)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var cols = new Color[w * h];
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)Mathf.Max(1, w - 1);
                float smooth = u * u * (3f - 2f * u);
                Color c = Color.Lerp(leftCol, rightCol, smooth);
                for (int y = 0; y < h; y++)
                    cols[y * w + x] = c;
            }
            t.SetPixels(cols);
            t.Apply();
            return t;
        }

        private static Texture2D MakeRadialGlowTex(int size, Color tint)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            var cols = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - r);
                    a = a * a * (3f - 2f * a);
                    cols[y * size + x] = new Color(tint.r, tint.g, tint.b, a);
                }
            }
            t.SetPixels(cols);
            t.Apply();
            return t;
        }

        private static Texture2D MakePocketTex(int w, int h, Color fill, Color border)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var cols = new Color[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1;
                    if (edge)
                    {
                        cols[y * w + x] = border;
                        continue;
                    }
                    // Recessed top/left inner shadow for stitched fabric pocket depth
                    bool innerShadow = y >= h - 3 || x <= 2;
                    Color c = innerShadow
                        ? new Color(fill.r * 0.72f, fill.g * 0.72f, fill.b * 0.72f, fill.a)
                        : fill;
                    cols[y * w + x] = c;
                }
            }
            t.SetPixels(cols);
            t.Apply();
            return t;
        }
    }
}
