using System;
using System.Collections.Generic;
using LastBlock.Core;
using UnityEngine;

namespace LastBlock.Player
{
    [Serializable]
    public class WoundInstance
    {
        public WoundType Type;
        public BandageQuality Bandage = BandageQuality.None;
        public bool IsSutured;
        public bool IsDisinfected;
        public float LocalInfection; // 0..100%
        public float HealProgress;   // 0..100%

        public bool RequiresSuture => Type == WoundType.DeepWound || Type == WoundType.BulletWound;

        public float EffectiveBleedMlPerSec
        {
            get
            {
                float baseBleed = Type switch
                {
                    WoundType.Scratch => 2.8f,
                    WoundType.Laceration => 7.5f,
                    WoundType.DeepWound => 15.5f,
                    WoundType.BulletWound => 18.5f,
                    WoundType.Bite => 12.5f,
                    _ => 4.0f
                };

                if (IsSutured && Bandage != BandageQuality.None)
                    return 0f;

                if (IsSutured && Bandage == BandageQuality.None)
                    return baseBleed * 0.15f;

                if (Bandage != BandageQuality.None)
                {
                    // Deep/bullet wounds keep oozing if bandaged without suturing first!
                    return RequiresSuture ? baseBleed * 0.30f : 0f;
                }

                return baseBleed;
            }
        }

        public float BasePainContribution
        {
            get
            {
                float p = Type switch
                {
                    WoundType.Scratch => 6f,
                    WoundType.Laceration => 15f,
                    WoundType.DeepWound => 28f,
                    WoundType.BulletWound => 34f,
                    WoundType.Bite => 26f,
                    _ => 8f
                };
                if (Bandage != BandageQuality.None) p *= 0.7f;
                if (LocalInfection > 25f) p += (LocalInfection - 25f) * 0.25f;
                return p;
            }
        }
    }

    [Serializable]
    public class BodyZoneStatus
    {
        public BodyZone Zone;
        public float ZoneHealth = 100f;
        public bool IsFractured;
        public bool IsSplinted;
        public List<WoundInstance> Wounds = new List<WoundInstance>();

        public bool HasOpenBleeding
        {
            get
            {
                for (int i = 0; i < Wounds.Count; i++)
                {
                    if (Wounds[i].EffectiveBleedMlPerSec > 0.05f) return true;
                }
                return false;
            }
        }

        public bool HasUnsuturedDeepWound
        {
            get
            {
                for (int i = 0; i < Wounds.Count; i++)
                {
                    if (Wounds[i].RequiresSuture && !Wounds[i].IsSutured) return true;
                }
                return false;
            }
        }

        public bool HasUnbandagedWound
        {
            get
            {
                for (int i = 0; i < Wounds.Count; i++)
                {
                    if (Wounds[i].Bandage == BandageQuality.None) return true;
                }
                return false;
            }
        }

        public float MaxLocalInfection
        {
            get
            {
                float m = 0f;
                for (int i = 0; i < Wounds.Count; i++)
                    if (Wounds[i].LocalInfection > m) m = Wounds[i].LocalInfection;
                return m;
            }
        }

        public MoodleSeverity GetZoneSeverity()
        {
            if (HasOpenBleeding || (IsFractured && !IsSplinted) || MaxLocalInfection >= 50f || ZoneHealth < 45f)
                return MoodleSeverity.Red;
            if (Wounds.Count > 0 || IsFractured || ZoneHealth < 85f)
                return MoodleSeverity.Yellow;
            return MoodleSeverity.Green;
        }
    }

    /// <summary>
    /// Full 6-Zone Anatomical Medicine, Sepsis/Hygiene, Thermoregulation, and Survival Vitals simulator.
    /// </summary>
    public class AnatomicalHealthSystem : MonoBehaviour
    {
        public const float MaxBloodMl = 5000f;

        private readonly Dictionary<BodyZone, BodyZoneStatus> _zones = new Dictionary<BodyZone, BodyZoneStatus>();

        // Core Vitals
        public float CoreHealth { get; private set; } = 100f;
        public float BloodMl { get; private set; } = MaxBloodMl;
        public float Pain { get; private set; }
        public float PainkillerSuppression { get; private set; }
        public float SystemicSepsis { get; private set; }
        public float AntibioticShield { get; private set; }

        // Survival Needs
        public float Stamina { get; private set; } = 100f;
        public float Hunger { get; private set; } = 100f; // 100 = satiated, 0 = starving
        public float Thirst { get; private set; } = 100f; // 100 = hydrated, 0 = dehydrated
        public float Energy { get; private set; } = 100f; // 100 = rested, 0 = exhausted

        // Thermoregulation (DayZ reference in Lab 1)
        public float BodyTempC { get; private set; } = 36.8f;
        public float ClothingWetness { get; private set; } // 0..100%

        public bool IsDead { get; private set; }
        public string CauseOfDeathUk { get; private set; } = string.Empty;

        private PlayerTelemetryProfile _telemetry;
        private Func<(int day, float hour)> _clockProvider;

        public float EffectivePain => Mathf.Clamp(Pain - PainkillerSuppression, 0f, 100f);

        public float TotalBleedRateMlPerSec
        {
            get
            {
                float sum = 0f;
                foreach (var z in _zones.Values)
                {
                    for (int i = 0; i < z.Wounds.Count; i++)
                        sum += z.Wounds[i].EffectiveBleedMlPerSec;
                }
                return sum;
            }
        }

        public int TotalActiveWoundCount
        {
            get
            {
                int count = 0;
                foreach (var z in _zones.Values) count += z.Wounds.Count;
                return count;
            }
        }

        public bool HasAnyFracture
        {
            get
            {
                foreach (var z in _zones.Values)
                    if (z.IsFractured) return true;
                return false;
            }
        }

        /// <summary>
        /// Biomechanical movement multiplier from leg injuries, fractures, pain, exhaustion, and hypothermia.
        /// </summary>
        public float MovementSpeedMultiplier
        {
            get
            {
                EnsureZones();
                float mult = 1.0f;
                var lLeg = _zones[BodyZone.LeftLeg];
                var rLeg = _zones[BodyZone.RightLeg];

                if (lLeg.IsFractured) mult *= lLeg.IsSplinted ? 0.76f : 0.45f;
                if (rLeg.IsFractured) mult *= rLeg.IsSplinted ? 0.76f : 0.45f;

                float legDamagePenalty = (200f - (lLeg.ZoneHealth + rLeg.ZoneHealth)) / 200f;
                mult *= Mathf.Lerp(1.0f, 0.62f, legDamagePenalty);

                if (EffectivePain > 45f)
                    mult *= Mathf.Lerp(1.0f, 0.78f, (EffectivePain - 45f) / 55f);

                if (Energy < 20f)
                    mult *= 0.82f;

                if (BodyTempC < 35.2f)
                    mult *= 0.80f;

                return Mathf.Clamp(mult, 0.32f, 1.0f);
            }
        }

        public bool CanSprint
        {
            get
            {
                EnsureZones();
                if (Stamina < 8f || Thirst < 10f || Energy < 12f) return false;
                var lLeg = _zones[BodyZone.LeftLeg];
                var rLeg = _zones[BodyZone.RightLeg];
                if (lLeg.IsFractured || rLeg.IsFractured) return false;
                if (lLeg.HasUnsuturedDeepWound || rLeg.HasUnsuturedDeepWound) return false;
                return lLeg.ZoneHealth > 40f && rLeg.ZoneHealth > 40f;
            }
        }

        /// <summary>
        /// Extra ballistic aim spread in degrees caused by arm wounds, fractures, pain/shock, and low blood.
        /// </summary>
        public float AimSpreadPenaltyDegrees
        {
            get
            {
                EnsureZones();
                float penalty = 0f;
                var lArm = _zones[BodyZone.LeftArm];
                var rArm = _zones[BodyZone.RightArm];

                penalty += (100f - rArm.ZoneHealth) * 0.10f;
                penalty += (100f - lArm.ZoneHealth) * 0.06f;
                if (rArm.IsFractured) penalty += rArm.IsSplinted ? 4.5f : 12f;
                if (lArm.IsFractured) penalty += lArm.IsSplinted ? 3.5f : 9f;

                penalty += EffectivePain * 0.14f;
                if (BloodMl < 3500f)
                    penalty += ((3500f - BloodMl) / 2500f) * 8f;

                return penalty;
            }
        }

        public float MeleeDamageMultiplier
        {
            get
            {
                EnsureZones();
                var rArm = _zones[BodyZone.RightArm];
                float m = Mathf.Lerp(0.45f, 1.0f, rArm.ZoneHealth / 100f);
                if (rArm.IsFractured && !rArm.IsSplinted) m *= 0.5f;
                if (EffectivePain > 60f) m *= 0.8f;
                return m;
            }
        }

        public float ReloadSpeedMultiplier
        {
            get
            {
                EnsureZones();
                var lArm = _zones[BodyZone.LeftArm];
                var rArm = _zones[BodyZone.RightArm];
                float avg = (lArm.ZoneHealth + rArm.ZoneHealth) * 0.5f;
                float m = Mathf.Lerp(0.5f, 1.0f, avg / 100f);
                if (lArm.IsFractured || rArm.IsFractured) m *= 0.68f;
                return m;
            }
        }

        private void Awake()
        {
            EnsureZones();
            _telemetry = GetComponent<PlayerTelemetryProfile>();
        }

        public void BindClock(Func<(int day, float hour)> clockProvider)
        {
            _clockProvider = clockProvider;
        }

        public void EnsureZones()
        {
            if (_zones.Count == 6) return;
            foreach (BodyZone z in Enum.GetValues(typeof(BodyZone)))
            {
                if (!_zones.ContainsKey(z))
                    _zones[z] = new BodyZoneStatus { Zone = z, ZoneHealth = 100f };
            }
        }

        public BodyZoneStatus GetZone(BodyZone zone)
        {
            EnsureZones();
            return _zones[zone];
        }

        public void ResetFullHealth()
        {
            EnsureZones();
            foreach (var z in _zones.Values)
            {
                z.ZoneHealth = 100f;
                z.IsFractured = false;
                z.IsSplinted = false;
                z.Wounds.Clear();
            }

            CoreHealth = 100f;
            BloodMl = MaxBloodMl;
            Pain = 0f;
            PainkillerSuppression = 0f;
            SystemicSepsis = 0f;
            AntibioticShield = 0f;
            Stamina = 100f;
            Hunger = 100f;
            Thirst = 100f;
            Energy = 100f;
            BodyTempC = 36.8f;
            ClothingWetness = 0f;
            IsDead = false;
            CauseOfDeathUk = string.Empty;
            GameEvents.RaiseHealthChanged();
        }

        public void RestoreSavedState(
            float coreHealth,
            float bloodMl,
            float pain,
            float painkillerSuppression,
            float systemicSepsis,
            float antibioticShield,
            float stamina,
            float hunger,
            float thirst,
            float energy,
            float bodyTempC,
            float clothingWetness,
            IList<BodyZoneStatus> savedZones)
        {
            EnsureZones();
            CoreHealth = Mathf.Clamp(coreHealth, 1f, 100f);
            BloodMl = Mathf.Clamp(bloodMl, 500f, MaxBloodMl);
            Pain = Mathf.Clamp(pain, 0f, 100f);
            PainkillerSuppression = Mathf.Clamp(painkillerSuppression, 0f, 100f);
            SystemicSepsis = Mathf.Clamp(systemicSepsis, 0f, 100f);
            AntibioticShield = Mathf.Clamp(antibioticShield, 0f, 100f);
            Stamina = Mathf.Clamp(stamina, 0f, 100f);
            Hunger = Mathf.Clamp(hunger, 0f, 100f);
            Thirst = Mathf.Clamp(thirst, 0f, 100f);
            Energy = Mathf.Clamp(energy, 0f, 100f);
            BodyTempC = Mathf.Clamp(bodyTempC, 31f, 41f);
            ClothingWetness = Mathf.Clamp(clothingWetness, 0f, 100f);
            IsDead = false;
            CauseOfDeathUk = string.Empty;

            if (savedZones != null)
            {
                for (int i = 0; i < savedZones.Count; i++)
                {
                    var sz = savedZones[i];
                    if (sz == null) continue;
                    var dest = _zones[sz.Zone];
                    dest.ZoneHealth = Mathf.Clamp(sz.ZoneHealth, 0f, 100f);
                    dest.IsFractured = sz.IsFractured;
                    dest.IsSplinted = sz.IsSplinted;
                    dest.Wounds.Clear();
                    if (sz.Wounds != null)
                    {
                        for (int w = 0; w < sz.Wounds.Count; w++)
                        {
                            var sw = sz.Wounds[w];
                            if (sw == null) continue;
                            dest.Wounds.Add(new WoundInstance
                            {
                                Type = sw.Type,
                                Bandage = sw.Bandage,
                                IsSutured = sw.IsSutured,
                                IsDisinfected = sw.IsDisinfected,
                                LocalInfection = sw.LocalInfection,
                                HealProgress = sw.HealProgress
                            });
                        }
                    }
                }
            }
            GameEvents.RaiseHealthChanged();
        }

        public bool ConsumeStamina(float amount)
        {
            if (Stamina < amount * 0.3f) return false;
            Stamina = Mathf.Max(0f, Stamina - amount);
            return true;
        }

        /// <summary>
        /// Inflicts anatomical trauma onto a specific or weighted-random body zone.
        /// </summary>
        public void ApplyAnatomicalDamage(BodyZone zone, float rawDamage, WoundType woundType, bool canFracture = false)
        {
            if (IsDead) return;
            EnsureZones();

            var status = _zones[zone];
            float zoneMult = zone switch
            {
                BodyZone.Head => 1.65f,
                BodyZone.Torso => 1.15f,
                _ => 0.90f
            };

            status.ZoneHealth = Mathf.Max(0f, status.ZoneHealth - rawDamage * zoneMult);
            CoreHealth = Mathf.Max(0f, CoreHealth - rawDamage * (zone == BodyZone.Head ? 0.95f : zone == BodyZone.Torso ? 0.65f : 0.30f));

            var wound = new WoundInstance
            {
                Type = woundType,
                Bandage = BandageQuality.None,
                IsSutured = false,
                IsDisinfected = false,
                LocalInfection = woundType == WoundType.Bite ? 28f : 0f,
                HealProgress = 0f
            };
            status.Wounds.Add(wound);

            var (day, hour) = GetCurrentClock();
            LogMedical(zone, $"Отримано поранення: {woundType.ToUkrainian()} (-{rawDamage:F0} од.)", day, hour, true);

            if (canFracture && (zone == BodyZone.LeftLeg || zone == BodyZone.RightLeg || zone == BodyZone.LeftArm || zone == BodyZone.RightArm))
            {
                if (!status.IsFractured && rawDamage >= 18f)
                {
                    status.IsFractured = true;
                    status.IsSplinted = false;
                    LogMedical(zone, "Діагностовано закритий ПЕРЕЛОМ кінцівки!", day, hour, true);
                    GameEvents.RaiseToast($"ПЕРЕЛОМ: {zone.ToUkrainian()}! Потрібна шина.", MoodleSeverity.Red);
                }
            }

            Pain = Mathf.Min(100f, Pain + wound.BasePainContribution);
            GameEvents.RaisePlayerWounded(zone, woundType);
            string woundToast = woundType == WoundType.Bite
                ? $"УКУС ({zone.ToUkrainian()})! Терміново продезінфікуйте й прийміть антибіотики!"
                : $"Поранення ({zone.ToUkrainian()}): {woundType.ToUkrainian()}!";
            GameEvents.RaiseToast(woundToast, MoodleSeverity.Red);

            CheckDeathConditions();
            GameEvents.RaiseHealthChanged();
        }

        public BodyZone PickRandomCombatZone(System.Random rng = null)
        {
            int roll = rng != null ? rng.Next(100) : UnityEngine.Random.Range(0, 100);
            if (roll < 10) return BodyZone.Head;
            if (roll < 38) return BodyZone.Torso;
            if (roll < 56) return BodyZone.LeftArm;
            if (roll < 74) return BodyZone.RightArm;
            if (roll < 87) return BodyZone.LeftLeg;
            return BodyZone.RightLeg;
        }

        /// <summary>
        /// Classifies incoming strike direction relative to player's facing/aim cone (Front, LeftFlank, RightFlank, Rear).
        /// </summary>
        public static HitSector ClassifyIncomingHitSector(Vector2 playerAimDir, Vector2 incomingFromAttackerDir)
        {
            if (playerAimDir.sqrMagnitude < 0.0001f) playerAimDir = Vector2.right;
            if (incomingFromAttackerDir.sqrMagnitude < 0.0001f) return HitSector.Front;

            Vector2 aim = playerAimDir.normalized;
            Vector2 inc = incomingFromAttackerDir.normalized;
            float angle = Vector2.Angle(aim, inc);

            if (angle <= 62f)
                return HitSector.Front;
            if (angle > 122f)
                return HitSector.Rear;

            float cross = aim.x * inc.y - aim.y * inc.x;
            return cross >= 0f ? HitSector.LeftFlank : HitSector.RightFlank;
        }

        /// <summary>
        /// Selects anatomical target zone based on attack angle: frontal hits strike guarding forearms/chest,
        /// flank hits favour the exposed side limb, and rear blind-spot attacks target neck/head and upper back.
        /// </summary>
        public BodyZone PickDirectionalCombatZone(HitSector sector, System.Random rng = null)
        {
            int roll = rng != null ? rng.Next(100) : UnityEngine.Random.Range(0, 100);
            switch (sector)
            {
                case HitSector.Front:
                    if (roll < 36) return BodyZone.LeftArm;
                    if (roll < 70) return BodyZone.RightArm;
                    if (roll < 93) return BodyZone.Torso;
                    if (roll < 96) return BodyZone.LeftLeg;
                    if (roll < 98) return BodyZone.RightLeg;
                    return BodyZone.Head;

                case HitSector.LeftFlank:
                    if (roll < 36) return BodyZone.LeftArm;
                    if (roll < 67) return BodyZone.Torso;
                    if (roll < 91) return BodyZone.LeftLeg;
                    return BodyZone.Head;

                case HitSector.RightFlank:
                    if (roll < 36) return BodyZone.RightArm;
                    if (roll < 67) return BodyZone.Torso;
                    if (roll < 91) return BodyZone.RightLeg;
                    return BodyZone.Head;

                case HitSector.Rear:
                    if (roll < 35) return BodyZone.Head;
                    if (roll < 78) return BodyZone.Torso;
                    if (roll < 84) return BodyZone.LeftArm;
                    if (roll < 90) return BodyZone.RightArm;
                    if (roll < 95) return BodyZone.LeftLeg;
                    return BodyZone.RightLeg;

                default:
                    return PickRandomCombatZone(rng);
            }
        }

        /// <summary>
        /// Registers a deflected frontal glancing blow onto the guarding forearm: blunt bruising & slight shock,
        /// without opening a bleeding WoundInstance.
        /// </summary>
        public void ApplyGlancingBlockDamage(BodyZone guardZone, float rawDamage)
        {
            if (IsDead) return;
            EnsureZones();

            var status = _zones[guardZone];
            float bruiseDmg = Mathf.Max(1f, rawDamage * 0.30f);
            status.ZoneHealth = Mathf.Max(0f, status.ZoneHealth - bruiseDmg);
            CoreHealth = Mathf.Max(0f, CoreHealth - rawDamage * 0.10f);
            Pain = Mathf.Min(100f, Pain + 3.5f);

            var (day, hour) = GetCurrentClock();
            LogMedical(guardZone, $"Ковзний удар у блок (-{bruiseDmg:F0} од., без кровотечі).", day, hour, false);

            CheckDeathConditions();
            GameEvents.RaiseHealthChanged();
        }

        // --- MEDICAL TREATMENTS ---

        public bool DisinfectZone(BodyZone zone)
        {
            EnsureZones();
            var z = _zones[zone];
            bool any = false;
            for (int i = 0; i < z.Wounds.Count; i++)
            {
                if (!z.Wounds[i].IsDisinfected || z.Wounds[i].LocalInfection > 0f)
                {
                    z.Wounds[i].IsDisinfected = true;
                    z.Wounds[i].LocalInfection = Mathf.Max(0f, z.Wounds[i].LocalInfection - 35f);
                    any = true;
                }
            }
            if (!any) return false;

            Pain = Mathf.Min(100f, Pain + 6f); // Alcohol sting!
            var (day, hour) = GetCurrentClock();
            LogMedical(zone, "Проведено антисептичну обробку рани спиртом.", day, hour, false);
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D("drink_water", 0.45f, 1.3f);
            GameEvents.RaiseHealthChanged();
            return true;
        }

        public bool SutureZone(BodyZone zone)
        {
            EnsureZones();
            var z = _zones[zone];
            for (int i = 0; i < z.Wounds.Count; i++)
            {
                if (z.Wounds[i].RequiresSuture && !z.Wounds[i].IsSutured)
                {
                    z.Wounds[i].IsSutured = true;
                    // Suturing without painkillers causes acute pain spike
                    if (PainkillerSuppression < 15f)
                        Pain = Mathf.Min(100f, Pain + 22f);

                    var (day, hour) = GetCurrentClock();
                    LogMedical(zone, $"Накладено хірургічні шви ({z.Wounds[i].Type.ToUkrainian()}).", day, hour, false);
                    if (AudioManager.Instance != null) AudioManager.Instance.Play2D("suture_stitch", 0.65f);
                    GameEvents.RaiseToast($"Зашито глибоку рану: {zone.ToUkrainian()}", MoodleSeverity.Green);
                    GameEvents.RaiseHealthChanged();
                    return true;
                }
            }
            return false;
        }

        public bool SutureZoneWithThread(BodyZone zone)
        {
            EnsureZones();
            var z = _zones[zone];
            for (int i = 0; i < z.Wounds.Count; i++)
            {
                var w = z.Wounds[i];
                if (w.RequiresSuture && !w.IsSutured)
                {
                    w.IsSutured = true;
                    if (PainkillerSuppression < 15f)
                        Pain = Mathf.Min(100f, Pain + 28f);

                    var (day, hour) = GetCurrentClock();
                    if (!w.IsDisinfected)
                    {
                        w.LocalInfection = Mathf.Min(100f, w.LocalInfection + 20f);
                        LogMedical(zone, $"Імпровізовані шви нитками ({w.Type.ToUkrainian()}, нестерильно).", day, hour, false);
                        GameEvents.RaiseToast("Рану зашито нитками! Обробіть антисептиком — є ризик інфекції.", MoodleSeverity.Yellow);
                    }
                    else
                    {
                        LogMedical(zone, $"Імпровізовані шви нитками по дезінфікованій рані ({w.Type.ToUkrainian()}).", day, hour, false);
                        GameEvents.RaiseToast($"Зашито глибоку рану нитками: {zone.ToUkrainian()}", MoodleSeverity.Green);
                    }

                    if (AudioManager.Instance != null) AudioManager.Instance.Play2D("suture_stitch", 0.65f);
                    GameEvents.RaiseHealthChanged();
                    return true;
                }
            }
            return false;
        }

        public bool BandageZone(BodyZone zone, BandageQuality quality)
        {
            if (quality == BandageQuality.None) return false;
            EnsureZones();
            var z = _zones[zone];

            for (int i = 0; i < z.Wounds.Count; i++)
            {
                var w = z.Wounds[i];
                if (w.Bandage == BandageQuality.None || (w.Bandage == BandageQuality.DirtyRag && quality == BandageQuality.SterileBandage))
                {
                    w.Bandage = quality;
                    if (quality == BandageQuality.DirtyRag && !w.IsDisinfected)
                    {
                        // Immediate bacterial contamination from dirty cloth per GDD!
                        w.LocalInfection = Mathf.Min(100f, w.LocalInfection + 18f);
                        GameEvents.RaiseToast("Увага: Брудна ганчірка може викликати інфекцію рани!", MoodleSeverity.Yellow);
                    }

                    var (day, hour) = GetCurrentClock();
                    string mat = quality == BandageQuality.SterileBandage ? "стерильний бинт" : "брудну ганчірку (ризик інфекції)";
                    LogMedical(zone, $"Перев'язка рани: використано {mat}.", day, hour, false);
                    if (AudioManager.Instance != null) AudioManager.Instance.Play2D("bandage_wrap", 0.65f);
                    GameEvents.RaiseHealthChanged();
                    return true;
                }
            }
            return false;
        }

        public bool ApplySplint(BodyZone zone)
        {
            EnsureZones();
            var z = _zones[zone];
            if (!z.IsFractured || z.IsSplinted) return false;

            z.IsSplinted = true;
            var (day, hour) = GetCurrentClock();
            LogMedical(zone, "Накладено фіксуючу шину на перелом.", day, hour, false);
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D("bandage_wrap", 0.7f, 0.85f);
            GameEvents.RaiseToast($"Перелом зафіксовано шиною ({zone.ToUkrainian()})", MoodleSeverity.Green);
            GameEvents.RaiseHealthChanged();
            return true;
        }

        public void TakePainkillers(float amount = 55f)
        {
            PainkillerSuppression = Mathf.Min(90f, PainkillerSuppression + amount);
            var (day, hour) = GetCurrentClock();
            LogMedical(BodyZone.Torso, "Прийнято анальгетик (тамування болю та тремору).", day, hour, false);
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D("pill_use", 0.6f);
            GameEvents.RaiseHealthChanged();
        }

        public void TakeAntibiotics(float potency = 65f)
        {
            AntibioticShield = Mathf.Min(100f, AntibioticShield + potency);
            SystemicSepsis = Mathf.Max(0f, SystemicSepsis - potency * 0.45f);
            var (day, hour) = GetCurrentClock();
            LogMedical(BodyZone.Torso, "Прийнято курс антибіотиків проти сепсису.", day, hour, false);
            if (AudioManager.Instance != null) AudioManager.Instance.Play2D("pill_use", 0.6f, 0.9f);
            GameEvents.RaiseHealthChanged();
        }

        public void ConsumeNutrition(float hungerAdd, float thirstAdd, float energyAdd, float healthDelta, bool sicknessRisk)
        {
            if (IsDead) return;
            Hunger = Mathf.Clamp(Hunger + hungerAdd, 0f, 100f);
            Thirst = Mathf.Clamp(Thirst + thirstAdd, 0f, 100f);
            Energy = Mathf.Clamp(Energy + energyAdd, 0f, 100f);
            CoreHealth = Mathf.Clamp(CoreHealth + healthDelta, 0f, 100f);

            if (sicknessRisk)
            {
                SystemicSepsis = Mathf.Min(100f, SystemicSepsis + 22f);
                Pain = Mathf.Min(100f, Pain + 15f);
                var (day, hour) = GetCurrentClock();
                LogMedical(BodyZone.Torso, "Харчове / водне отруєння нестерильним продуктом!", day, hour, true);
                GameEvents.RaiseToast("Отруєння! Вжито заражену воду або зіпсовану їжу.", MoodleSeverity.Red);
            }

            CheckDeathConditions();
            GameEvents.RaiseHealthChanged();
        }

        /// <summary>
        /// Quick-bandage helper (Q key): prioritizes heaviest bleeding zone.
        /// </summary>
        public BodyZone? FindMostUrgentBleedingZone()
        {
            EnsureZones();
            BodyZone? best = null;
            float worstBleed = 0.05f;
            foreach (var kvp in _zones)
            {
                float b = 0f;
                for (int i = 0; i < kvp.Value.Wounds.Count; i++)
                    b += kvp.Value.Wounds[i].EffectiveBleedMlPerSec;
                if (b > worstBleed)
                {
                    worstBleed = b;
                    best = kvp.Key;
                }
            }
            return best;
        }

        /// <summary>
        /// Finds the highest-priority body zone needing antiseptic/herbal disinfection (even if already bandaged).
        /// </summary>
        public BodyZone? FindMostUrgentUndisinfectedZone()
        {
            EnsureZones();
            BodyZone? best = null;
            float bestScore = 0f;
            foreach (var kvp in _zones)
            {
                var z = kvp.Value;
                float score = 0f;
                for (int i = 0; i < z.Wounds.Count; i++)
                {
                    var w = z.Wounds[i];
                    if (!w.IsDisinfected || w.LocalInfection > 0.5f)
                    {
                        float wScore = 10f + w.LocalInfection * 2f + w.EffectiveBleedMlPerSec * 3f;
                        if (w.Type == WoundType.Bite) wScore += 40f;
                        score += wScore;
                    }
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = kvp.Key;
                }
            }
            return best;
        }

        /// <summary>
        /// Continuous physiological simulation tick.
        /// </summary>
        public void SimulateTick(float dt, bool isMoving, MoveStance stance, bool isIndoors, bool isNearHeat, WeatherType weather, bool isInWater = false, bool isInDeepWater = false)
        {
            if (IsDead || dt <= 0f) return;
            EnsureZones();

            // 1. Stamina regeneration & drain
            if (isMoving && stance == MoveStance.Sprint)
            {
                Stamina = Mathf.Max(0f, Stamina - dt * 16.5f);
            }
            else
            {
                float regen = isMoving ? 8.5f : 16.0f;
                if (Thirst < 25f) regen *= 0.55f;
                if (SystemicSepsis > 30f) regen *= 0.6f;
                Stamina = Mathf.Min(100f, Stamina + dt * regen);
            }

            // 2. Metabolic drain (Hunger, Thirst, Energy) tuned for 25-minute survival day/night cycle
            float exertion = (isMoving && stance == MoveStance.Sprint) ? 2.1f : isMoving ? 1.15f : 0.75f;
            Hunger = Mathf.Max(0f, Hunger - dt * 0.085f * exertion);
            Thirst = Mathf.Max(0f, Thirst - dt * 0.125f * exertion);
            Energy = Mathf.Max(0f, Energy - dt * 0.065f * exertion);

            if (!isMoving && isIndoors)
                Energy = Mathf.Min(100f, Energy + dt * 0.65f);

            // 3. Thermoregulation & Wetness
            bool rainingOutdoors = !isIndoors && (weather == WeatherType.LightRain || weather == WeatherType.ColdStorm);
            if (isInWater)
            {
                float wadeWetRate = isInDeepWater ? 20.0f : 12.0f;
                ClothingWetness = Mathf.Min(100f, ClothingWetness + dt * wadeWetRate);
            }
            else if (rainingOutdoors)
            {
                float wetRate = weather == WeatherType.ColdStorm ? 4.2f : 2.0f;
                ClothingWetness = Mathf.Min(100f, ClothingWetness + dt * wetRate);
            }
            else
            {
                float dryRate = isNearHeat ? 9.5f : isIndoors ? 2.2f : 0.8f;
                ClothingWetness = Mathf.Max(0f, ClothingWetness - dt * dryRate);
            }

            float targetBodyTemp = 36.8f;
            if (isNearHeat) targetBodyTemp = 37.1f;
            else if (!isIndoors)
            {
                if (weather == WeatherType.ColdStorm) targetBodyTemp -= 2.4f;
                else if (weather == WeatherType.LightRain) targetBodyTemp -= 1.2f;
                else targetBodyTemp -= 0.3f;
            }
            if (isInWater) targetBodyTemp -= isInDeepWater ? 1.4f : 0.8f;
            targetBodyTemp -= (ClothingWetness / 100f) * 1.8f;
            if (SystemicSepsis > 35f) targetBodyTemp += 1.9f; // Sepsis fever!

            BodyTempC = Mathf.MoveTowards(BodyTempC, targetBodyTemp, dt * 0.08f);

            // 4. Anatomical Wounds, Bleeding, Bacterial Infection & Healing
            float totalBleed = 0f;
            float targetPain = 0f;
            float highestInfection = 0f;

            foreach (var z in _zones.Values)
            {
                if (z.IsFractured)
                {
                    targetPain += z.IsSplinted ? 12f : 38f;
                    if (z.IsSplinted && Hunger > 35f)
                    {
                        // Gradual fracture recovery over time when splinted
                        if (UnityEngine.Random.value < dt * 0.004f)
                        {
                            z.IsFractured = false;
                            z.IsSplinted = false;
                            GameEvents.RaiseToast($"Кістка зрослася ({z.Zone.ToUkrainian()})", MoodleSeverity.Green);
                        }
                    }
                }

                for (int i = z.Wounds.Count - 1; i >= 0; i--)
                {
                    var w = z.Wounds[i];
                    totalBleed += w.EffectiveBleedMlPerSec;
                    targetPain += w.BasePainContribution;

                    // Infection growth vs disinfection/antibiotics
                    bool isBite = w.Type == WoundType.Bite;
                    if (w.Bandage == BandageQuality.DirtyRag && !w.IsDisinfected)
                    {
                        w.LocalInfection = Mathf.Min(100f, w.LocalInfection + dt * (isBite ? 2.25f : 1.35f));
                    }
                    else if (w.Bandage == BandageQuality.None && !w.IsDisinfected)
                    {
                        w.LocalInfection = Mathf.Min(100f, w.LocalInfection + dt * (isBite ? 1.65f : 0.45f));
                    }
                    else if (isBite && !w.IsDisinfected && AntibioticShield <= 5f)
                    {
                        // Zombie bite keeps festering slowly even under a bandage until disinfected or treated with antibiotics!
                        w.LocalInfection = Mathf.Min(100f, w.LocalInfection + dt * 0.65f);
                    }
                    else if (w.IsDisinfected || AntibioticShield > 5f)
                    {
                        float clearRate = (w.IsDisinfected ? 0.9f : 0.2f) + (AntibioticShield > 5f ? 1.8f : 0f);
                        w.LocalInfection = Mathf.Max(0f, w.LocalInfection - dt * clearRate);
                    }

                    if (w.LocalInfection > highestInfection)
                        highestInfection = w.LocalInfection;

                    // Tissue healing when properly closed, clean, and nourished
                    bool properlyClosed = w.Bandage != BandageQuality.None && (!w.RequiresSuture || w.IsSutured);
                    if (properlyClosed && w.LocalInfection < 25f && Hunger > 20f && Thirst > 20f)
                    {
                        float healSpeed = w.Bandage == BandageQuality.SterileBandage ? 1.25f : 0.65f;
                        w.HealProgress += dt * healSpeed;
                        if (w.HealProgress >= 100f)
                        {
                            z.Wounds.RemoveAt(i);
                            z.ZoneHealth = Mathf.Min(100f, z.ZoneHealth + 18f);
                            GameEvents.RaiseToast($"Рана загоїлася ({z.Zone.ToUkrainian()})", MoodleSeverity.Green);
                        }
                    }
                }

                if (z.Wounds.Count == 0 && !z.IsFractured && Hunger > 45f && Thirst > 45f)
                {
                    z.ZoneHealth = Mathf.Min(100f, z.ZoneHealth + dt * 0.45f);
                }
            }

            // 5. Blood Loss & Regeneration
            if (totalBleed > 0f)
            {
                BloodMl = Mathf.Max(0f, BloodMl - totalBleed * dt);
                CoreHealth = Mathf.Max(0f, CoreHealth - (totalBleed * 0.035f) * dt);
            }
            else if (Hunger > 50f && Thirst > 50f && SystemicSepsis < 20f)
            {
                BloodMl = Mathf.Min(MaxBloodMl, BloodMl + dt * 5.5f);
                if (BloodMl > 4000f)
                    CoreHealth = Mathf.Min(100f, CoreHealth + dt * 0.28f);
            }

            // 6. Sepsis progression
            if (highestInfection >= 50f && AntibioticShield <= 1f)
            {
                SystemicSepsis = Mathf.Min(100f, SystemicSepsis + dt * 0.75f);
            }
            else if (AntibioticShield > 1f)
            {
                SystemicSepsis = Mathf.Max(0f, SystemicSepsis - dt * 1.6f);
            }
            else if (highestInfection < 20f)
            {
                SystemicSepsis = Mathf.Max(0f, SystemicSepsis - dt * 0.25f);
            }

            if (SystemicSepsis > 40f)
            {
                CoreHealth = Mathf.Max(0f, CoreHealth - dt * ((SystemicSepsis - 35f) * 0.025f));
            }

            // 7. Dehydration / Starvation / Hypothermia damage
            if (Thirst <= 0.1f) CoreHealth = Mathf.Max(0f, CoreHealth - dt * 1.15f);
            if (Hunger <= 0.1f) CoreHealth = Mathf.Max(0f, CoreHealth - dt * 0.65f);
            if (BodyTempC < 34.5f) CoreHealth = Mathf.Max(0f, CoreHealth - dt * 0.85f);

            // 8. Smooth Pain & Medication decay
            Pain = Mathf.MoveTowards(Pain, Mathf.Clamp(targetPain, 0f, 100f), dt * 8f);
            PainkillerSuppression = Mathf.Max(0f, PainkillerSuppression - dt * 0.85f);
            AntibioticShield = Mathf.Max(0f, AntibioticShield - dt * 0.65f);

            // Update diegetic heartbeat intensity
            if (AudioManager.Instance != null)
            {
                float bloodUrgency = 1f - Mathf.Clamp01((BloodMl - 1500f) / 2800f);
                float hpUrgency = 1f - Mathf.Clamp01(CoreHealth / 65f);
                float painUrgency = EffectivePain / 100f * 0.65f;
                AudioManager.Instance.SetHeartbeatUrgency(Mathf.Max(bloodUrgency, Mathf.Max(hpUrgency, painUrgency)));
            }

            CheckDeathConditions();
        }

        private void CheckDeathConditions()
        {
            if (IsDead) return;

            if (BloodMl <= 900f)
            {
                TriggerPermadeath("Критична крововтрата (геморагічний шок)");
                return;
            }
            if (_zones[BodyZone.Head].ZoneHealth <= 0f && CoreHealth <= 25f)
            {
                TriggerPermadeath("Смертельна черепно-мозкова травма");
                return;
            }
            if (CoreHealth <= 0f)
            {
                if (SystemicSepsis >= 60f)
                    TriggerPermadeath("Важкий сепсис (нестерильна обробка ран)");
                else if (Thirst <= 0.5f)
                    TriggerPermadeath("Критичне зневоднення організму");
                else if (Hunger <= 0.5f)
                    TriggerPermadeath("Смертельне виснаження від голоду");
                else if (BodyTempC < 34.6f)
                    TriggerPermadeath("Важка гіпотермія (переохолодження)");
                else
                    TriggerPermadeath("Поліорганна травма у сутичці із зараженими");
            }
        }

        private void TriggerPermadeath(string causeUk)
        {
            if (IsDead) return;
            IsDead = true;
            CauseOfDeathUk = causeUk;
            var (day, hour) = GetCurrentClock();
            LogMedical(BodyZone.Torso, $"ЛЕТАЛЬНИЙ КІНЕЦЬ: {causeUk}", day, hour, false);
            GameEvents.RaisePlayerDied(causeUk);
        }

        private (int day, float hour) GetCurrentClock()
        {
            return _clockProvider != null ? _clockProvider() : (1, 8f);
        }

        private void LogMedical(BodyZone zone, string msg, int day, float hour, bool isInjury)
        {
            if (_telemetry == null) _telemetry = GetComponent<PlayerTelemetryProfile>();
            if (_telemetry != null)
                _telemetry.AddMedicalEntry(zone, msg, day, hour, isInjury);
        }
    }
}
