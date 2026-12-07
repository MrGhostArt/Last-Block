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
        private int _previewSeed = 7042;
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

            var city = FindAnyObjectByType<CityGenerator>();
            if (city != null)
            {
                EditorGUI.BeginChangeCheck();
                bool useAuthored = EditorGUILayout.ToggleLeft(
                    "Використовувати авторську карту зі сцени (Sector7D_AuthoredTemplate)",
                    city.UseAuthoredSceneMap);
                bool showGizmos = EditorGUILayout.ToggleLeft(
                    "Показувати сітку 10x10, назви будівель та лінії генераторів у Scene View",
                    city.ShowLevelDesignGizmos);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(city, "Toggle Level Design Settings");
                    city.UseAuthoredSceneMap = useAuthored;
                    city.ShowLevelDesignGizmos = showGizmos;
                    EditorUtility.SetDirty(city);
                    SceneView.RepaintAll();
                }
            }

            // --- BUILD & PROCEDURAL PREVIEW SECTION ---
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

            GUILayout.Space(10f);
            EditorGUILayout.LabelField("Тест процедурного режиму (якщо авторську карту вимкнено)", EditorStyles.boldLabel);
            _previewSeed = EditorGUILayout.IntField("Seed генерації:", _previewSeed);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Згенерувати процедурне прев'ю", GUILayout.Height(26f)))
            {
                if (!EditorApplication.isPlaying && city != null)
                {
                    city.GenerateProceduralSector(_previewSeed);
                    SceneView.RepaintAll();
                }
            }
            if (GUILayout.Button("Очистити процедурне прев'ю", GUILayout.Height(26f)))
            {
                if (!EditorApplication.isPlaying && city != null)
                {
                    city.ClearExistingSector();
                    SceneView.RepaintAll();
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndScrollView();
        }
    }
}
