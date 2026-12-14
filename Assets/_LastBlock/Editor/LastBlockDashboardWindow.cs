using System.IO;
using LastBlock.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LastBlock.Editor
{
    /// <summary>
    /// Custom Unity Editor Control Dashboard for the LAST BLOCK prototype (Group КН-24-3).
    /// Includes 1-click Level Designer Tile Palette + Prefab workspace controls.
    /// </summary>
    public class LastBlockDashboardWindow : EditorWindow
    {
        private Vector2 _scroll;

        [MenuItem("LAST BLOCK/Open Control Dashboard (Панель керування)", priority = 0)]
        public static void ShowWindow()
        {
            var win = GetWindow<LastBlockDashboardWindow>("LAST BLOCK GDD");
            win.minSize = new Vector2(480f, 620f);
            win.Show();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            GUILayout.Space(8f);
            EditorGUILayout.LabelField("LAST BLOCK // ПРОТОТИП UNITY 2D", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("КН-24-3: Ткачук Олексій • Тончук Артемій • Білоіваненко Костянтин", EditorStyles.miniLabel);
            EditorGUILayout.Space(6f);

            GUI.backgroundColor = new Color(0.38f, 0.62f, 0.34f, 1f);
            if (GUILayout.Button("▶ ВІДКРИТИ СЦЕНУ ТА ЗАПУСТИТИ ГРУ (PLAY)", GUILayout.Height(38f)))
            {
                EditorApplication.delayCall += () =>
                {
                    const string scenePath = "Assets/Scenes/LastBlockPrototype.unity";
                    if (!File.Exists(scenePath))
                        LastBlockProjectBuilder.BuildPrototypeSceneAndAssets();

                    if (!EditorApplication.isPlaying)
                    {
                        EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                        EditorApplication.isPlaying = true;
                    }
                };
            }
            GUI.backgroundColor = Color.white;

            // --- LEVEL DESIGNER WORKSPACE SECTION ---
            GUILayout.Space(12f);
            EditorGUILayout.LabelField("🗺️ Майстерня Левел-Дизайнера (Tile Palette + Префаби)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "ВАЖЛИВО: малюйте пензлем та перетягуйте префаби у вкладку «# Scene» (зліва від вкладки Game)!\n" +
                "1. Натисніть «Підготувати редактор карти» — створиться палітра, префаби і розгорнеться карта.\n" +
                "2. Обирайте шар нижче й малюйте у вкладці «# Scene», беручи тайли з вікна Tile Palette.\n" +
                "3. Префаби дверей, вікон, меблів і луту перетягуйте з папки LevelDesign прямо у вкладку «# Scene»!",
                MessageType.None);

            GUI.backgroundColor = new Color(0.28f, 0.56f, 0.78f, 1f);
            if (GUILayout.Button("🚀 Підготувати редактор карти (Палітра + Префаби + Сцена)", GUILayout.Height(34f)))
            {
                EditorApplication.delayCall += LastBlockLevelDesignKit.SetupFullLevelDesignWorkspace;
            }
            GUI.backgroundColor = Color.white;

            GUILayout.Space(4f);
            EditorGUILayout.LabelField("Швидкий вибір активного шару (автоматично відкриває вкладку # Scene):", EditorStyles.miniLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("1. Земля / Дороги", GUILayout.Height(26f)))
                EditorApplication.delayCall += () => LastBlockLevelDesignKit.OpenTilePaletteAndSelectLayer("GroundTilemap");
            if (GUILayout.Button("2. Підлога кімнат", GUILayout.Height(26f)))
                EditorApplication.delayCall += () => LastBlockLevelDesignKit.OpenTilePaletteAndSelectLayer("FloorTilemap");
            if (GUILayout.Button("3. Стіни будівель", GUILayout.Height(26f)))
                EditorApplication.delayCall += () => LastBlockLevelDesignKit.OpenTilePaletteAndSelectLayer("WallsTilemap");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            GUI.backgroundColor = new Color(0.76f, 0.62f, 0.24f, 1f);
            if (GUILayout.Button("📐 Вирівняти по сітці, перевірити шари та ЗБЕРЕГТИ", GUILayout.Height(30f)))
            {
                LastBlockLevelDesignKit.SnapAllAuthoredObjectsAndRepairLayers();
            }
            GUI.backgroundColor = Color.white;

            if (GUILayout.Button("📂 Префаби ЛД", GUILayout.Width(115f), GUILayout.Height(30f)))
            {
                LastBlockLevelDesignKit.GenerateLevelDesignPrefabs();
                var folder = AssetDatabase.LoadAssetAtPath<Object>(LastBlockLevelDesignKit.LevelPrefabsDir);
                if (folder != null)
                {
                    Selection.activeObject = folder;
                    EditorGUIUtility.PingObject(folder);
                }
            }
            EditorGUILayout.EndHorizontal();

            GUI.backgroundColor = new Color(0.26f, 0.62f, 0.52f, 1f);
            if (GUILayout.Button("⛽🌲 Додати / Оновити заготовку АЗС, Річки, Озера та Збиральництва", GUILayout.Height(30f)))
            {
                EditorApplication.delayCall += LastBlockLevelDesignKit.InstallGasStationWaterAndForagingTemplate;
            }
            GUI.backgroundColor = Color.white;

            var city = FindAnyObjectByType<CityGenerator>();
            if (city != null)
            {
                EditorGUI.BeginChangeCheck();
                bool showGizmos = EditorGUILayout.ToggleLeft(
                    "Показувати сітку 10x10, назви будівель та лінії генераторів у Scene View",
                    city.ShowLevelDesignGizmos);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(city, "Toggle Level Design Settings");
                    city.ShowLevelDesignGizmos = showGizmos;
                    EditorUtility.SetDirty(city);
                    SceneView.RepaintAll();
                }
            }

            // --- BUILD SECTION ---
            GUILayout.Space(12f);
            EditorGUILayout.LabelField("Інструменти побудови проєкту", EditorStyles.boldLabel);

            if (GUILayout.Button("1. Перезібрати сцену LastBlockPrototype, Префаби та Тайли", GUILayout.Height(28f)))
            {
                LastBlockProjectBuilder.BuildPrototypeSceneAndAssets();
                EditorSceneManager.OpenScene("Assets/Scenes/LastBlockPrototype.unity", OpenSceneMode.Single);
            }

            if (GUILayout.Button("2. Зібрати виконуваний файл Windows (Builds/Windows/LastBlock.exe)", GUILayout.Height(28f)))
            {
                LastBlockProjectBuilder.BuildWindowsStandalone();
            }

            EditorGUILayout.EndScrollView();
        }
    }
}
