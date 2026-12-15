using System;
using System.Collections.Generic;
using UnityEngine;

namespace LastBlock.Core
{
    [Serializable]
    public class KeybindEntry
    {
        public GameActionKey Action;
        public KeyCode Key;
    }

    [Serializable]
    public class UserSettingsData
    {
        public HudHandedness Handedness = HudHandedness.RightHanded;
        public float MasterVolume = 0.85f;
        public float SfxVolume = 0.90f;
        public float AmbientVolume = 0.78f;
        public bool ShowAcousticRings = true;
        public List<KeybindEntry> Keybinds = new List<KeybindEntry>();
    }

    /// <summary>
    /// Modular input wrapper supporting custom hotkey rebinding and left-handed UI layout (GDD Lab 2 & Lab 3).
    /// </summary>
    public static class GameInput
    {
        private const string PrefsKey = "LAST_BLOCK_USER_SETTINGS_V1";

        private static readonly Dictionary<GameActionKey, KeyCode> _bindings = new Dictionary<GameActionKey, KeyCode>();
        private static bool _initialized;

        public static HudHandedness Handedness { get; private set; } = HudHandedness.RightHanded;
        public static float MasterVolume { get; private set; } = 0.85f;
        public static float SfxVolume { get; private set; } = 0.90f;
        public static float AmbientVolume { get; private set; } = 0.78f;
        public static bool ShowAcousticRings { get; private set; } = true;

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            SetDefaults();
            LoadSettings();
        }

        public static void SetDefaults()
        {
            _bindings[GameActionKey.Interact] = KeyCode.E;
            _bindings[GameActionKey.Flashlight] = KeyCode.F;
            _bindings[GameActionKey.Reload] = KeyCode.R;
            _bindings[GameActionKey.Barricade] = KeyCode.B;
            _bindings[GameActionKey.QuickShove] = KeyCode.V;
            _bindings[GameActionKey.QuickBandage] = KeyCode.Q;
            _bindings[GameActionKey.ThrowDecoy] = KeyCode.G;
            _bindings[GameActionKey.ToggleInventory] = KeyCode.Tab;
            _bindings[GameActionKey.ToggleMedical] = KeyCode.H;
            _bindings[GameActionKey.ToggleJournal] = KeyCode.J;
            _bindings[GameActionKey.Crouch] = KeyCode.C;
            _bindings[GameActionKey.Sprint] = KeyCode.LeftShift;
        }

        public static KeyCode GetBoundKey(GameActionKey action)
        {
            EnsureInitialized();
            return _bindings.TryGetValue(action, out var key) ? key : KeyCode.None;
        }

        public static void Rebind(GameActionKey action, KeyCode newKey)
        {
            EnsureInitialized();
            _bindings[action] = newKey;
            SaveSettings();
        }

        public static void SetHandedness(HudHandedness handedness)
        {
            EnsureInitialized();
            Handedness = handedness;
            SaveSettings();
        }

        public static void SetMasterVolume(float volume)
        {
            EnsureInitialized();
            MasterVolume = Mathf.Clamp01(volume);
            AudioListener.volume = MasterVolume;
            SaveSettings();
        }

        public static void SetSfxVolume(float volume)
        {
            EnsureInitialized();
            SfxVolume = Mathf.Clamp01(volume);
            SaveSettings();
        }

        public static void SetAmbientVolume(float volume)
        {
            EnsureInitialized();
            AmbientVolume = Mathf.Clamp01(volume);
            SaveSettings();
        }

        public static void SetShowAcousticRings(bool show)
        {
            EnsureInitialized();
            ShowAcousticRings = show;
            SaveSettings();
        }

        public static bool GetActionDown(GameActionKey action)
        {
            EnsureInitialized();
            if (action == GameActionKey.ToggleInventory && Input.GetKeyDown(KeyCode.I))
                return true;
            if (action == GameActionKey.Crouch && Input.GetKeyDown(KeyCode.LeftControl))
                return true;

            return _bindings.TryGetValue(action, out var key) && Input.GetKeyDown(key);
        }

        public static bool GetActionHeld(GameActionKey action)
        {
            EnsureInitialized();
            if (action == GameActionKey.Crouch && Input.GetKey(KeyCode.LeftControl))
                return true;
            if (action == GameActionKey.Sprint && Input.GetKey(KeyCode.RightShift))
                return true;

            return _bindings.TryGetValue(action, out var key) && Input.GetKey(key);
        }

        public static Vector2 GetMoveAxes()
        {
            float x = 0f;
            float y = 0f;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) x -= 1f;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) x += 1f;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) y -= 1f;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) y += 1f;

            Vector2 v = new Vector2(x, y);
            return v.sqrMagnitude > 1f ? v.normalized : v;
        }

        public static Vector2 GetMouseWorldPosition(Camera cam)
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return Vector2.zero;
            Vector3 mp = Input.mousePosition;
            mp.z = -cam.transform.position.z;
            return cam.ScreenToWorldPoint(mp);
        }

        public static void SaveSettings()
        {
            var data = new UserSettingsData
            {
                Handedness = Handedness,
                MasterVolume = MasterVolume,
                SfxVolume = SfxVolume,
                AmbientVolume = AmbientVolume,
                ShowAcousticRings = ShowAcousticRings
            };
            foreach (var kvp in _bindings)
            {
                data.Keybinds.Add(new KeybindEntry { Action = kvp.Key, Key = kvp.Value });
            }
            PlayerPrefs.SetString(PrefsKey, JsonUtility.ToJson(data));
            PlayerPrefs.Save();
        }

        public static void LoadSettings()
        {
            if (!PlayerPrefs.HasKey(PrefsKey)) return;
            try
            {
                var json = PlayerPrefs.GetString(PrefsKey);
                var data = JsonUtility.FromJson<UserSettingsData>(json);
                if (data == null) return;
                Handedness = data.Handedness;
                MasterVolume = Mathf.Clamp01(data.MasterVolume);
                SfxVolume = data.SfxVolume <= 0.0001f && !json.Contains("SfxVolume") ? 0.90f : Mathf.Clamp01(data.SfxVolume);
                AmbientVolume = data.AmbientVolume <= 0.0001f && !json.Contains("AmbientVolume") ? 0.78f : Mathf.Clamp01(data.AmbientVolume);
                ShowAcousticRings = data.ShowAcousticRings;
                AudioListener.volume = MasterVolume;
                if (data.Keybinds != null)
                {
                    foreach (var entry in data.Keybinds)
                    {
                        if (entry.Key != KeyCode.None)
                            _bindings[entry.Action] = entry.Key;
                    }
                }
            }
            catch (Exception)
            {
                SetDefaults();
            }
        }

        public static string GetActionLabelUkrainian(GameActionKey action)
        {
            return action switch
            {
                GameActionKey.Interact => "Взаємодія / Обшук",
                GameActionKey.Flashlight => "Ліхтар",
                GameActionKey.Reload => "Перезарядка",
                GameActionKey.Barricade => "Барикадувати вікно/двері",
                GameActionKey.QuickShove => "Поштовх (ближній бій)",
                GameActionKey.QuickBandage => "Швидка перев'язка",
                GameActionKey.ThrowDecoy => "Кинути шумову приманку",
                GameActionKey.ToggleInventory => "Інвентар та Крафт",
                GameActionKey.ToggleMedical => "Анатомічна медицина",
                GameActionKey.ToggleJournal => "Профіль та Журнал",
                GameActionKey.Crouch => "Присідання (Стелс)",
                GameActionKey.Sprint => "Спринт",
                _ => action.ToString()
            };
        }
    }
}
