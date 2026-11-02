using System;
using UnityEngine;

namespace LastBlock.Core
{
    public struct SoundEventData
    {
        public Vector2 Position;
        public float RadiusTiles;
        public float Intensity;
        public string Label;
        public bool IsPlayerSource;
    }

    /// <summary>
    /// Decoupled event bus connecting survival subsystems, AI, acoustics, telemetry, and UI.
    /// </summary>
    public static class GameEvents
    {
        public static event Action<int, float, WeatherType> OnTimeUpdated;
        public static event Action<SoundEventData> OnSoundEmitted;
        public static event Action<string, MoodleSeverity> OnToastMessage;
        public static event Action<BodyZone, WoundType> OnPlayerWounded;
        public static event Action OnHealthStateChanged;
        public static event Action OnInventoryChanged;
        public static event Action<ZombieArchetype, Vector2> OnZombieNeutralized;
        public static event Action<string> OnPlayerDied;
        public static event Action<bool, bool> OnInfrastructureChanged; // (waterActive, powerActive)
        public static event Action<string> OnLoreNoteRead;

        public static void RaiseTimeUpdated(int day, float hour, WeatherType weather) =>
            OnTimeUpdated?.Invoke(day, hour, weather);

        public static void RaiseSoundEmitted(SoundEventData data) =>
            OnSoundEmitted?.Invoke(data);

        public static void RaiseToast(string message, MoodleSeverity severity = MoodleSeverity.None) =>
            OnToastMessage?.Invoke(message, severity);

        public static void RaisePlayerWounded(BodyZone zone, WoundType type) =>
            OnPlayerWounded?.Invoke(zone, type);

        public static void RaiseHealthChanged() =>
            OnHealthStateChanged?.Invoke();

        public static void RaiseInventoryChanged() =>
            OnInventoryChanged?.Invoke();

        public static void RaiseZombieNeutralized(ZombieArchetype archetype, Vector2 pos) =>
            OnZombieNeutralized?.Invoke(archetype, pos);

        public static void RaisePlayerDied(string causeOfDeath) =>
            OnPlayerDied?.Invoke(causeOfDeath);

        public static void RaiseInfrastructureChanged(bool waterActive, bool powerActive) =>
            OnInfrastructureChanged?.Invoke(waterActive, powerActive);

        public static void RaiseLoreNoteRead(string noteId) =>
            OnLoreNoteRead?.Invoke(noteId);

        public static void ClearAll()
        {
            OnTimeUpdated = null;
            OnSoundEmitted = null;
            OnToastMessage = null;
            OnPlayerWounded = null;
            OnHealthStateChanged = null;
            OnInventoryChanged = null;
            OnZombieNeutralized = null;
            OnPlayerDied = null;
            OnInfrastructureChanged = null;
            OnLoreNoteRead = null;
        }
    }
}
