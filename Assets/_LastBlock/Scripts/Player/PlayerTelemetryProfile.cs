using System;
using System.Collections.Generic;
using System.IO;
using LastBlock.Core;
using UnityEngine;

namespace LastBlock.Player
{
    [Serializable]
    public class MedicalChartRecord
    {
        public int Day;
        public string TimeFormatted;
        public string ZoneUk;
        public string EventTextUk;
    }

    [Serializable]
    public class FallenSurvivorMemorial
    {
        public string SurvivorName;
        public int DaysSurvived;
        public float HoursSurvived;
        public float DistanceKm;
        public int ZombiesNeutralized;
        public int TotalInjuriesSustained;
        public string CauseOfDeathUk;
        public string DateRecordedIso;
    }

    [Serializable]
    public class MemorialHistoryFile
    {
        public int BestDaysRecord;
        public float BestDistanceKmRecord;
        public int BestKillsRecord;
        public List<FallenSurvivorMemorial> Runs = new List<FallenSurvivorMemorial>();
    }

    /// <summary>
    /// Implements Lab 2 Task 3 Architecture: Biometrics, Combat Ledger, Medical Chart, and Permadeath Memorials.
    /// </summary>
    public class PlayerTelemetryProfile : MonoBehaviour
    {
        public string SurvivorCodeName = "Вцілілий #07";

        // 1. БІОМЕТРИКА (Biometrics)
        public int DaysSurvived { get; private set; } = 1;
        public float TotalHoursSurvived { get; private set; }
        public float DistanceWalkedMeters { get; private set; }
        public float DistanceWalkedKm => DistanceWalkedMeters / 1000f;

        // 2. БОЙОВИЙ ОБЛІК (Combat Ledger)
        public int ZombiesNeutralized { get; private set; }
        public int WalkersKilled { get; private set; }
        public int SprintersKilled { get; private set; }
        public int HazmatsKilled { get; private set; }
        public int ShotsFired { get; private set; }
        public int MeleeStrikes { get; private set; }
        public int BarricadesBuilt { get; private set; }

        // 3. МЕДИЧНИЙ ЛИСТ (Medical Chart)
        public int TotalInjuriesSustained { get; private set; }
        private readonly List<MedicalChartRecord> _medicalChart = new List<MedicalChartRecord>();
        private readonly HashSet<string> _discoveredLoreNoteIds = new HashSet<string>();

        public IReadOnlyList<MedicalChartRecord> MedicalChart => _medicalChart;
        public IReadOnlyCollection<string> DiscoveredLoreNotes => _discoveredLoreNoteIds;
        public bool HasDiscoveredLoreNote(string id) => !string.IsNullOrEmpty(id) && _discoveredLoreNoteIds.Contains(id);

        private MemorialHistoryFile _memorialHistory = new MemorialHistoryFile();

        public MemorialHistoryFile MemorialHistory => _memorialHistory;

        private string HistoryFilePath => Path.Combine(Application.persistentDataPath, "last_block_memorial.json");

        private void Awake()
        {
            LoadMemorialHistory();
        }

        private void OnEnable()
        {
            GameEvents.OnZombieNeutralized += HandleZombieNeutralized;
            GameEvents.OnLoreNoteRead += HandleLoreNoteRead;
        }

        private void OnDisable()
        {
            GameEvents.OnZombieNeutralized -= HandleZombieNeutralized;
            GameEvents.OnLoreNoteRead -= HandleLoreNoteRead;
        }

        public void ResetRun(int survivorNumber)
        {
            SurvivorCodeName = $"Вцілілий #{survivorNumber:D2}";
            DaysSurvived = 1;
            TotalHoursSurvived = 0f;
            DistanceWalkedMeters = 0f;
            ZombiesNeutralized = 0;
            WalkersKilled = 0;
            SprintersKilled = 0;
            HazmatsKilled = 0;
            ShotsFired = 0;
            MeleeStrikes = 0;
            BarricadesBuilt = 0;
            TotalInjuriesSustained = 0;
            _medicalChart.Clear();
            _discoveredLoreNoteIds.Clear();

            AddMedicalEntry(BodyZone.Torso, "Прибуття до Сектора-7Д. Показники в нормі.", 1, 8f, false);
        }

        public void RestoreSavedState(
            string codeName,
            int daysSurvived,
            float totalHours,
            float distanceMeters,
            int zombiesNeutralized,
            int walkersKilled,
            int sprintersKilled,
            int hazmatsKilled,
            int shotsFired,
            int meleeStrikes,
            int barricadesBuilt,
            int totalInjuries,
            IList<MedicalChartRecord> medicalChart,
            IList<string> discoveredLoreIds)
        {
            SurvivorCodeName = string.IsNullOrWhiteSpace(codeName) ? "Вцілілий #01" : codeName;
            DaysSurvived = Mathf.Max(1, daysSurvived);
            TotalHoursSurvived = Mathf.Max(0f, totalHours);
            DistanceWalkedMeters = Mathf.Max(0f, distanceMeters);
            ZombiesNeutralized = Mathf.Max(0, zombiesNeutralized);
            WalkersKilled = Mathf.Max(0, walkersKilled);
            SprintersKilled = Mathf.Max(0, sprintersKilled);
            HazmatsKilled = Mathf.Max(0, hazmatsKilled);
            ShotsFired = Mathf.Max(0, shotsFired);
            MeleeStrikes = Mathf.Max(0, meleeStrikes);
            BarricadesBuilt = Mathf.Max(0, barricadesBuilt);
            TotalInjuriesSustained = Mathf.Max(0, totalInjuries);

            _medicalChart.Clear();
            if (medicalChart != null)
            {
                for (int i = 0; i < medicalChart.Count; i++)
                    if (medicalChart[i] != null) _medicalChart.Add(medicalChart[i]);
            }

            _discoveredLoreNoteIds.Clear();
            if (discoveredLoreIds != null)
            {
                for (int i = 0; i < discoveredLoreIds.Count; i++)
                    if (!string.IsNullOrEmpty(discoveredLoreIds[i])) _discoveredLoreNoteIds.Add(discoveredLoreIds[i]);
            }
        }

        public void UpdateTimeSurvived(int currentDay, float totalHours)
        {
            DaysSurvived = Mathf.Max(1, currentDay);
            TotalHoursSurvived = Mathf.Max(0f, totalHours);
        }

        public void RecordMovementDelta(float worldUnitsMoved)
        {
            if (worldUnitsMoved > 0f)
                DistanceWalkedMeters += worldUnitsMoved * GameConstants.MetersPerTile;
        }

        public void RecordShotFired() => ShotsFired++;
        public void RecordMeleeStrike() => MeleeStrikes++;
        public void RecordBarricadeBuilt() => BarricadesBuilt++;

        private void HandleZombieNeutralized(ZombieArchetype archetype, Vector2 pos) => RecordZombieNeutralized(archetype);

        public void RecordZombieNeutralized(ZombieArchetype archetype)
        {
            ZombiesNeutralized++;
            switch (archetype)
            {
                case ZombieArchetype.Walker: WalkersKilled++; break;
                case ZombieArchetype.Sprinter: SprintersKilled++; break;
                case ZombieArchetype.ArmoredHazmat: HazmatsKilled++; break;
            }
        }

        private void HandleLoreNoteRead(string noteId)
        {
            if (!string.IsNullOrEmpty(noteId))
                _discoveredLoreNoteIds.Add(noteId);
        }

        public void AddMedicalEntry(BodyZone zone, string descriptionUk, int currentDay, float currentHour, bool isInjury)
        {
            if (isInjury) TotalInjuriesSustained++;
            int hh = Mathf.FloorToInt(currentHour) % 24;
            int mm = Mathf.FloorToInt((currentHour - Mathf.Floor(currentHour)) * 60f);

            _medicalChart.Insert(0, new MedicalChartRecord
            {
                Day = currentDay,
                TimeFormatted = $"{hh:D2}:{mm:D2}",
                ZoneUk = zone.ToUkrainian(),
                EventTextUk = descriptionUk
            });

            if (_medicalChart.Count > 60)
                _medicalChart.RemoveAt(_medicalChart.Count - 1);
        }

        public FallenSurvivorMemorial ArchivePermadeathRun(string causeOfDeathUk)
        {
            var entry = new FallenSurvivorMemorial
            {
                SurvivorName = SurvivorCodeName,
                DaysSurvived = DaysSurvived,
                HoursSurvived = TotalHoursSurvived,
                DistanceKm = DistanceWalkedKm,
                ZombiesNeutralized = ZombiesNeutralized,
                TotalInjuriesSustained = TotalInjuriesSustained,
                CauseOfDeathUk = causeOfDeathUk,
                DateRecordedIso = DateTime.Now.ToString("yyyy-MM-dd HH:mm")
            };

            _memorialHistory.Runs.Insert(0, entry);
            if (_memorialHistory.Runs.Count > 25)
                _memorialHistory.Runs.RemoveAt(_memorialHistory.Runs.Count - 1);

            if (DaysSurvived > _memorialHistory.BestDaysRecord)
                _memorialHistory.BestDaysRecord = DaysSurvived;
            if (DistanceWalkedKm > _memorialHistory.BestDistanceKmRecord)
                _memorialHistory.BestDistanceKmRecord = DistanceWalkedKm;
            if (ZombiesNeutralized > _memorialHistory.BestKillsRecord)
                _memorialHistory.BestKillsRecord = ZombiesNeutralized;

            SaveMemorialHistory();
            return entry;
        }

        public void LoadMemorialHistory()
        {
            try
            {
                if (File.Exists(HistoryFilePath))
                {
                    string json = File.ReadAllText(HistoryFilePath);
                    var loaded = JsonUtility.FromJson<MemorialHistoryFile>(json);
                    if (loaded != null)
                        _memorialHistory = loaded;
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not load memorial history: {e.Message}");
            }
        }

        public void SaveMemorialHistory()
        {
            try
            {
                string json = JsonUtility.ToJson(_memorialHistory, true);
                File.WriteAllText(HistoryFilePath, json);
            }
            catch (Exception e)
            {
                Debug.LogWarning($"Could not save memorial history: {e.Message}");
            }
        }
    }
}
