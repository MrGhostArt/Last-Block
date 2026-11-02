using System;
using System.Collections.Generic;
using LastBlock.Core;
using UnityEngine;

namespace LastBlock.Inventory
{
    [Serializable]
    public class LoreNoteEntry
    {
        public string id;
        public string title;
        public string locationType;
        public int dayWritten;
        public string author;
        public string body;
    }

    [Serializable]
    public class LoreNotesWrapper
    {
        public List<LoreNoteEntry> notes = new List<LoreNoteEntry>();
    }

    /// <summary>
    /// Complete registry of weapons, anatomical medical gear, perishable food, water, fortification materials, and lore notes.
    /// </summary>
    public static class ItemDatabase
    {
        private static readonly Dictionary<string, ItemDefinition> _items = new Dictionary<string, ItemDefinition>();
        private static readonly List<LoreNoteEntry> _loreNotes = new List<LoreNoteEntry>();
        private static bool _initialized;

        public static IReadOnlyDictionary<string, ItemDefinition> All => _items;
        public static IReadOnlyList<LoreNoteEntry> LoreNotes => _loreNotes;

        public static void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;
            _items.Clear();
            RegisterAllItems();
            LoadLoreNotes();
        }

        public static ItemDefinition Get(string id)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(id)) return null;
            return _items.TryGetValue(id, out var def) ? def : null;
        }

        public static LoreNoteEntry GetLoreNote(string noteId)
        {
            EnsureInitialized();
            for (int i = 0; i < _loreNotes.Count; i++)
            {
                if (_loreNotes[i].id == noteId)
                    return _loreNotes[i];
            }
            return _loreNotes.Count > 0 ? _loreNotes[0] : new LoreNoteEntry
            {
                id = "note_fallback",
                title = "Зім'ятий аркуш із блокпоста",
                locationType = "Residential",
                dayWritten = 2,
                author = "Невідомий мешканець",
                body = "Насосна станція тримається на резерві ще добу. Наберіть воду в усе, що знайдете, і не перев'язуйте глибокі рани брудним ганчір'ям — сепсис убиває швидше за голод."
            };
        }

        public static LoreNoteEntry GetRandomNoteForLocation(string locationType, System.Random rng)
        {
            EnsureInitialized();
            var matching = new List<LoreNoteEntry>();
            for (int i = 0; i < _loreNotes.Count; i++)
            {
                if (string.Equals(_loreNotes[i].locationType, locationType, StringComparison.OrdinalIgnoreCase))
                    matching.Add(_loreNotes[i]);
            }
            if (matching.Count > 0)
                return matching[rng.Next(matching.Count)];
            if (_loreNotes.Count > 0)
                return _loreNotes[rng.Next(_loreNotes.Count)];
            return GetLoreNote("note_fallback");
        }

        private static void Register(ItemDefinition def) => _items[def.Id] = def;

        private static void RegisterAllItems()
        {
            // --- MELEE WEAPONS ---
            Register(new ItemDefinition
            {
                Id = "knife", NameUk = "Мисливський ніж",
                DescriptionUk = "Легка тиха зброя ближнього бою. Дозволяє різати одяг на ганчірки.",
                Category = ItemCategory.MeleeWeapon, IconPath = "Icons/icon_knife",
                WeightKg = 0.4f, HasDurability = true, MaxDurability = 100f,
                Damage = 22f, RangeTiles = 1.35f, CooldownSec = 0.36f, StaminaCost = 7f, KnockbackForce = 2.2f, NoiseRadiusTiles = 2.2f
            });

            Register(new ItemDefinition
            {
                Id = "crowbar", NameUk = "Сталевий лом",
                DescriptionUk = "Надійний інструмент і зброя. Здатний зламувати замкнені двері та розбирати барикади.",
                Category = ItemCategory.MeleeWeapon, IconPath = "Icons/icon_crowbar",
                WeightKg = 2.1f, HasDurability = true, MaxDurability = 160f,
                Damage = 34f, RangeTiles = 1.65f, CooldownSec = 0.58f, StaminaCost = 13f, KnockbackForce = 4.6f, NoiseRadiusTiles = 4.0f
            });

            Register(new ItemDefinition
            {
                Id = "axe", NameUk = "Пожежна сокира",
                DescriptionUk = "Важка сокира з високою силою ураження та відкидання. Може рубати дерева на дошки.",
                Category = ItemCategory.MeleeWeapon, IconPath = "Icons/icon_axe",
                WeightKg = 2.8f, HasDurability = true, MaxDurability = 130f,
                Damage = 52f, RangeTiles = 1.75f, CooldownSec = 0.72f, StaminaCost = 18f, KnockbackForce = 5.8f, NoiseRadiusTiles = 5.2f
            });

            // --- RANGED WEAPONS ---
            Register(new ItemDefinition
            {
                Id = "pistol", NameUk = "Пістолет ПМ 9мм",
                DescriptionUk = "Табельний напівавтоматичний пістолет. Постріл чутно за десятки метрів.",
                Category = ItemCategory.RangedWeapon, IconPath = "Icons/icon_pistol",
                WeightKg = 0.9f, HasDurability = true, MaxDurability = 120f,
                Damage = 38f, RangeTiles = 14f, CooldownSec = 0.28f, KnockbackForce = 2.5f,
                NoiseRadiusTiles = 36f, RequiredAmmo = AmmoType.Pistol9mm, MagazineSize = 8, PelletsPerShot = 1, BaseSpreadDegrees = 3.2f, ReloadTimeSec = 1.4f
            });

            Register(new ItemDefinition
            {
                Id = "shotgun", NameUk = "Помпова рушниця 12К",
                DescriptionUk = "Нищівний дробовик для вузьких коридорів. Надзвичайно гучний постріл скликає орду.",
                Category = ItemCategory.RangedWeapon, IconPath = "Icons/icon_shotgun",
                WeightKg = 3.4f, HasDurability = true, MaxDurability = 140f,
                Damage = 21f, RangeTiles = 10.5f, CooldownSec = 0.85f, KnockbackForce = 6.8f,
                NoiseRadiusTiles = 52f, RequiredAmmo = AmmoType.Shotgun12G, MagazineSize = 6, PelletsPerShot = 6, BaseSpreadDegrees = 11.5f, ReloadTimeSec = 2.2f
            });

            Register(new ItemDefinition
            {
                Id = "rifle", NameUk = "Автомат АК-74",
                DescriptionUk = "Штурмова гвинтівка калібру 5.45мм. Висока точність і темп вогню.",
                Category = ItemCategory.RangedWeapon, IconPath = "Icons/icon_rifle",
                WeightKg = 3.6f, HasDurability = true, MaxDurability = 150f,
                Damage = 44f, RangeTiles = 18f, CooldownSec = 0.14f, KnockbackForce = 3.4f,
                NoiseRadiusTiles = 46f, RequiredAmmo = AmmoType.Rifle545, MagazineSize = 24, PelletsPerShot = 1, BaseSpreadDegrees = 2.4f, ReloadTimeSec = 1.9f
            });

            // --- AMMUNITION ---
            Register(new ItemDefinition
            {
                Id = "ammo_9mm", NameUk = "Набої 9x18мм",
                DescriptionUk = "Пістолетні набої калібру 9мм.",
                Category = ItemCategory.Ammo, IconPath = "Icons/icon_ammo_9mm",
                WeightKg = 0.02f, MaxStack = 48, RequiredAmmo = AmmoType.Pistol9mm
            });

            Register(new ItemDefinition
            {
                Id = "ammo_shells", NameUk = "Картеч 12 калібру",
                DescriptionUk = "Мисливські набої для помпової рушниці.",
                Category = ItemCategory.Ammo, IconPath = "Icons/icon_ammo_shells",
                WeightKg = 0.05f, MaxStack = 24, RequiredAmmo = AmmoType.Shotgun12G
            });

            Register(new ItemDefinition
            {
                Id = "ammo_rifle", NameUk = "Набої 5.45x39мм",
                DescriptionUk = "Армійські проміжні набої для автомата.",
                Category = ItemCategory.Ammo, IconPath = "Icons/icon_ammo_rifle",
                WeightKg = 0.03f, MaxStack = 60, RequiredAmmo = AmmoType.Rifle545
            });

            // --- ANATOMICAL MEDICINE ---
            Register(new ItemDefinition
            {
                Id = "dirty_rag", NameUk = "Брудна ганчірка",
                DescriptionUk = "Тимчасово зупиняє кровотечу, але заносить бактеріальну інфекцію у відкриту рану! Прокип'ятіть або обробіть спиртом.",
                Category = ItemCategory.Medical, IconPath = "Icons/icon_dirty_rag",
                WeightKg = 0.08f, MaxStack = 10, IsBandage = true, BandageType = BandageQuality.DirtyRag
            });

            Register(new ItemDefinition
            {
                Id = "sterile_bandage", NameUk = "Стерильний бинт",
                DescriptionUk = "Чистий медичний бинт. Безпечно зупиняє кровотечу без ризику зараження.",
                Category = ItemCategory.Medical, IconPath = "Icons/icon_sterile_bandage",
                WeightKg = 0.1f, MaxStack = 10, IsBandage = true, BandageType = BandageQuality.SterileBandage
            });

            Register(new ItemDefinition
            {
                Id = "antiseptic", NameUk = "Спиртовий антисептик",
                DescriptionUk = "Дезінфікує поранення, запобігаючи розвитку сепсису. Можна стерилізувати ганчірки.",
                Category = ItemCategory.Medical, IconPath = "Icons/icon_antiseptic",
                WeightKg = 0.25f, MaxStack = 5, IsDisinfectant = true
            });

            Register(new ItemDefinition
            {
                Id = "suture_kit", NameUk = "Хірургічний шовний набір",
                DescriptionUk = "Необхідний для зашивання глибоких та кульових ран перед бинтуванням.",
                Category = ItemCategory.Medical, IconPath = "Icons/icon_suture_kit",
                WeightKg = 0.15f, MaxStack = 5, IsSuture = true
            });

            Register(new ItemDefinition
            {
                Id = "splint", NameUk = "Фіксуюча шина",
                DescriptionUk = "Іммобілізує перелом кінцівки, повертаючи здатність рухатися та прицілюватися.",
                Category = ItemCategory.Medical, IconPath = "Icons/icon_splint",
                WeightKg = 0.6f, MaxStack = 4, IsSplint = true
            });

            Register(new ItemDefinition
            {
                Id = "painkillers", NameUk = "Знеболювальне",
                DescriptionUk = "Тамує гострий біль та больовий шок, усуваючи тремтіння рук під час стрільби.",
                Category = ItemCategory.Medical, IconPath = "Icons/icon_painkillers",
                WeightKg = 0.12f, MaxStack = 6, PainReduction = 55f
            });

            Register(new ItemDefinition
            {
                Id = "antibiotics", NameUk = "Антибіотики",
                DescriptionUk = "Сильнодіючий препарат проти гнійної інфекції ран та системного сепсису.",
                Category = ItemCategory.Medical, IconPath = "Icons/icon_antibiotics",
                WeightKg = 0.15f, MaxStack = 5, AntibioticPotency = 65f
            });

            Register(new ItemDefinition
            {
                Id = "medkit", NameUk = "Індивідуальна аптечка ІФАК",
                DescriptionUk = "Комплексна допомога: дезінфікує, накладає стерильний бандаж, тамує біль і відновлює тонус.",
                Category = ItemCategory.Medical, IconPath = "Icons/icon_medkit",
                WeightKg = 0.75f, MaxStack = 2, IsBandage = true, BandageType = BandageQuality.SterileBandage,
                IsDisinfectant = true, PainReduction = 45f, HealthDelta = 20f
            });

            // --- FOOD & WATER (WITH SPOILAGE) ---
            Register(new ItemDefinition
            {
                Id = "fresh_meat", NameUk = "Свіжа провізія",
                DescriptionUk = "Поживна їжа, що швидко псується без холодильника або термічної обробки.",
                Category = ItemCategory.Food, IconPath = "Icons/icon_fresh_meat",
                WeightKg = 0.45f, MaxStack = 4, IsPerishable = true, ShelfLifeHours = 30f, SpoiledItemId = "spoiled_food",
                HungerRestore = 38f, EnergyRestore = 8f, HealthDelta = 4f
            });

            Register(new ItemDefinition
            {
                Id = "cooked_meat", NameUk = "Гаряче смажене м'ясо",
                DescriptionUk = "Термічно оброблена страва. Довше зберігається, добре насичує та зігріває.",
                Category = ItemCategory.Food, IconPath = "Icons/icon_fresh_meat",
                WeightKg = 0.4f, MaxStack = 4, IsPerishable = true, ShelfLifeHours = 72f, SpoiledItemId = "spoiled_food",
                HungerRestore = 52f, EnergyRestore = 15f, HealthDelta = 8f
            });

            Register(new ItemDefinition
            {
                Id = "canned_food", NameUk = "М'ясна консерва",
                DescriptionUk = "Герметична бляшанка довготривалого зберігання. Не псується з часом.",
                Category = ItemCategory.Food, IconPath = "Icons/icon_canned_food",
                WeightKg = 0.5f, MaxStack = 6, HungerRestore = 36f, ThirstRestore = 5f, EnergyRestore = 5f
            });

            Register(new ItemDefinition
            {
                Id = "mre", NameUk = "Армійський сухпайок",
                DescriptionUk = "Висококалорійний раціон вцілілого. Знімає голод і втому.",
                Category = ItemCategory.Food, IconPath = "Icons/icon_mre",
                WeightKg = 0.65f, MaxStack = 4, HungerRestore = 65f, ThirstRestore = 12f, EnergyRestore = 25f, HealthDelta = 10f
            });

            Register(new ItemDefinition
            {
                Id = "spoiled_food", NameUk = "Зіпсована їжа",
                DescriptionUk = "Згнилі продукти. Вживання призведе до отруєння та втрати здоров'я.",
                Category = ItemCategory.Food, IconPath = "Icons/icon_spoiled_food",
                WeightKg = 0.35f, MaxStack = 6, HungerRestore = 10f, HealthDelta = -18f, CausesSicknessRisk = true
            });

            Register(new ItemDefinition
            {
                Id = "clean_water", NameUk = "Пляшка чистої води",
                DescriptionUk = "Придатна до пиття очищена або кип'ячена вода.",
                Category = ItemCategory.Water, IconPath = "Icons/icon_clean_water",
                WeightKg = 0.55f, MaxStack = 6, ThirstRestore = 50f, EnergyRestore = 6f
            });

            Register(new ItemDefinition
            {
                Id = "dirty_water", NameUk = "Фляга технічної води",
                DescriptionUk = "Каламутна дощова або застійна вода. Обов'язково прокип'ятіть біля багаття чи плити!",
                Category = ItemCategory.Water, IconPath = "Icons/icon_dirty_water",
                WeightKg = 0.55f, MaxStack = 6, ThirstRestore = 32f, HealthDelta = -12f, CausesSicknessRisk = true
            });

            // --- MATERIALS, TOOLS & BACKPACK ---
            Register(new ItemDefinition
            {
                Id = "wood_plank", NameUk = "Дерев'яна дошка",
                DescriptionUk = "Будівельний матеріал для забивання вікон/дверей, шин, пасток і вогнища.",
                Category = ItemCategory.Material, IconPath = "Icons/icon_wood_plank",
                WeightKg = 1.2f, MaxStack = 10
            });

            Register(new ItemDefinition
            {
                Id = "nails", NameUk = "Коробка цвяхів",
                DescriptionUk = "Необхідні для зведення барикад на вікнах та дверних прорізах.",
                Category = ItemCategory.Material, IconPath = "Icons/icon_nails",
                WeightKg = 0.25f, MaxStack = 20
            });

            Register(new ItemDefinition
            {
                Id = "scrap_metal", NameUk = "Металобрухт",
                DescriptionUk = "Листовий метал і деталі для ремонту зброї та зміцнення укриття.",
                Category = ItemCategory.Material, IconPath = "Icons/icon_scrap_metal",
                WeightKg = 0.8f, MaxStack = 12
            });

            Register(new ItemDefinition
            {
                Id = "duct_tape", NameUk = "Армований скотч",
                DescriptionUk = "Універсальна стрічка для ремонту спорядження та виготовлення шин.",
                Category = ItemCategory.Material, IconPath = "Icons/icon_duct_tape",
                WeightKg = 0.2f, MaxStack = 8
            });

            Register(new ItemDefinition
            {
                Id = "clothing", NameUk = "Старий одяг",
                DescriptionUk = "Зношена куртка. Можна порвати на ганчірки для перев'язки чи крафту.",
                Category = ItemCategory.Material, IconPath = "Icons/icon_clothing",
                WeightKg = 0.6f, MaxStack = 4
            });

            Register(new ItemDefinition
            {
                Id = "battery", NameUk = "Акумуляторна батарея",
                DescriptionUk = "Відновлює заряд тактичного ліхтаря (+65%).",
                Category = ItemCategory.Tool, IconPath = "Icons/icon_battery",
                WeightKg = 0.2f, MaxStack = 6
            });

            Register(new ItemDefinition
            {
                Id = "fuel_can", NameUk = "Каністра бензину",
                DescriptionUk = "Пальне для запуску аварійного електрогенератора після вимкнення міської мережі.",
                Category = ItemCategory.Tool, IconPath = "Icons/icon_fuel_can",
                WeightKg = 3.2f, MaxStack = 2
            });

            Register(new ItemDefinition
            {
                Id = "spike_trap_kit", NameUk = "Дерев'яна пастка з кілками",
                DescriptionUk = "Встановлюється під ноги у вузьких проходах для стримування й поранення заражених.",
                Category = ItemCategory.Tool, IconPath = "World/prop_spike_trap",
                WeightKg = 2.0f, MaxStack = 3
            });

            Register(new ItemDefinition
            {
                Id = "campfire_kit", NameUk = "Набір для багаття",
                DescriptionUk = "Розкладає вогнище для кип'ятіння води, стерилізації бинтів та обігріву.",
                Category = ItemCategory.Tool, IconPath = "World/prop_campfire_on",
                WeightKg = 2.4f, MaxStack = 2
            });

            Register(new ItemDefinition
            {
                Id = "backpack", NameUk = "Штурмовий рюкзак РД",
                DescriptionUk = "Збільшує місткість інвентарю (+8 слотів) та максимальну вагу перенесення (+12 кг).",
                Category = ItemCategory.Backpack, IconPath = "Icons/icon_backpack",
                WeightKg = 0.9f, MaxStack = 1
            });

            Register(new ItemDefinition
            {
                Id = "lore_note", NameUk = "Щоденник / Записка",
                DescriptionUk = "Залишений документ мешканців сектора. Відкриває деталі колапсу.",
                Category = ItemCategory.LoreNote, IconPath = "Icons/icon_note",
                WeightKg = 0.02f, MaxStack = 1
            });
        }

        private static void LoadLoreNotes()
        {
            _loreNotes.Clear();
            try
            {
                var asset = Resources.Load<TextAsset>("Data/world_lore_notes");
                if (asset != null && !string.IsNullOrWhiteSpace(asset.text))
                {
                    var parsed = JsonUtility.FromJson<LoreNotesWrapper>(asset.text);
                    if (parsed?.notes != null && parsed.notes.Count > 0)
                    {
                        _loreNotes.AddRange(parsed.notes);
                        return;
                    }
                }
            }
            catch (Exception)
            {
                // Fallback for mock/test environments
            }

            // Built-in fallback lore entries
            _loreNotes.Add(new LoreNoteEntry
            {
                id = "note_water_01",
                title = "Службова записка водоканалу №14",
                locationType = "Residential",
                dayWritten = 2,
                author = "Інженер Ковальчук",
                body = "Тиск у магістралі Сектора-7Д падає. На 3-й день крани висохнуть остаточно. Збирайте дощову воду в бочки біля будинків і кип'ятіть на вогні перед тим, як пити."
            });
            _loreNotes.Add(new LoreNoteEntry
            {
                id = "note_med_02",
                title = "Журнал чергового хірурга аптеки",
                locationType = "Pharmacy",
                dayWritten = 3,
                author = "Д-р Савченко",
                body = "Люди рвуть брудні куртки на ганчірки й мотають ними глибокі рвані рани. Через 12 годин починається сепсис! Глибокі рани треба спочатку ЗАШИТИ голкою, обробити спиртом і лише тоді накладати стерильний бинт."
            });
            _loreNotes.Add(new LoreNoteEntry
            {
                id = "note_glass_03",
                title = "Попередження мародера",
                locationType = "Store",
                dayWritten = 4,
                author = "Сірий",
                body = "Не бігайте по розбитому склу біля вітрин! Хрускіт чути на тридцять кроків далі, ніж по траві. Присядьте й дивіться під ноги, а вікна на ніч забивайте дошками."
            });
        }
    }
}
