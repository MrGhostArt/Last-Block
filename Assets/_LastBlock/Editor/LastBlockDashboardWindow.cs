using System.IO;
using LastBlock.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LastBlock.Editor
{
    /// <summary>
    /// Custom Unity Editor Control Dashboard for the LAST BLOCK prototype (Group КН-24-3).
    /// </summary>
    public class LastBlockDashboardWindow : EditorWindow
    {
        private int _previewSeed = 7042;
        private Vector2 _scroll;

        [MenuItem("LAST BLOCK/Open Control Dashboard (Панель керування)", priority = 0)]
        public static void ShowWindow()
        {
            var win = GetWindow<LastBlockDashboardWindow>("LAST BLOCK GDD");
            win.minSize = new Vector2(460f, 520f);
            win.Show();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);

            GUILayout.Space(8f);
            EditorGUILayout.LabelField("LAST BLOCK // ПРОТОТИП UNITY 2D", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("КН-24-3: Ткачук Олексій • Тончук Артемій • Білоіваненко Костянтин", EditorStyles.miniLabel);
            EditorGUILayout.Space(6f);

            EditorGUILayout.HelpBox(
                "Усі ключові системи з ГДД (ЛР №1–3) інтегровано:\n" +
                "• Ортогональна тайлова сітка 32x32 px, Y-Sorting, прозорі дахи (Roof Cutaways) та вузькі проходи\n" +
                "• Поле зору Raycast FoV 90° + Туман війни + Динамічні 2D Shadow Casters та ліхтар [F]\n" +
                "• Анатомічна медицина (6 зон тіла): кровотеча, зашивання глибоких ран, дезінфекція, сепсис від брудних ганчірок, шинування переломів [H]\n" +
                "• Акустика (радіуси шуму, розбите скло +30 тайлів, шумова приманка [G]) + Адаптивний ШІ-режисер\n" +
                "• Сітковий інвентар з вагою, крафт, кип'ятіння води, барикадування вікон/дверей [B], пастки [Tab]\n" +
                "• Деградація світу (вода до 3-го дня, світло до 4-го, псування їжі), Пермасмерть і Телеметрія [J]",
                MessageType.Info);

            GUILayout.Space(10f);

            GUI.backgroundColor = new Color(0.38f, 0.62f, 0.34f, 1f);
            if (GUILayout.Button("▶ ВІДКРИТИ СЦЕНУ ТА ЗАПУСТИТИ ГРУ (PLAY)", GUILayout.Height(40f)))
            {
                const string scenePath = "Assets/Scenes/LastBlockPrototype.unity";
                if (!File.Exists(scenePath))
                    LastBlockProjectBuilder.BuildPrototypeSceneAndAssets();

                if (!EditorApplication.isPlaying)
                {
                    EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                    EditorApplication.isPlaying = true;
                }
            }
            GUI.backgroundColor = Color.white;

            GUILayout.Space(12f);
            EditorGUILayout.LabelField("Інструменти побудови проєкту", EditorStyles.boldLabel);

            if (GUILayout.Button("1. Перезібрати сцену LastBlockPrototype, Префаби та Тайли", GUILayout.Height(30f)))
            {
                LastBlockProjectBuilder.BuildPrototypeSceneAndAssets();
                EditorSceneManager.OpenScene("Assets/Scenes/LastBlockPrototype.unity", OpenSceneMode.Single);
            }

            if (GUILayout.Button("2. Зібрати виконуваний файл Windows (Builds/Windows/LastBlock.exe)", GUILayout.Height(30f)))
            {
                LastBlockProjectBuilder.BuildWindowsStandalone();
            }

            GUILayout.Space(12f);
            EditorGUILayout.LabelField("Попередній перегляд карти Сектора-7Д в Edit Mode (Scene View)", EditorStyles.boldLabel);
            _previewSeed = EditorGUILayout.IntField("Seed генерації:", _previewSeed);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Згенерувати прев'ю міста у сцені", GUILayout.Height(28f)))
            {
                if (!EditorApplication.isPlaying)
                {
                    var city = FindAnyObjectByType<CityGenerator>();
                    if (city != null)
                    {
                        city.GenerateSector(_previewSeed);
                        SceneView.RepaintAll();
                    }
                }
            }
            if (GUILayout.Button("Очистити прев'ю", GUILayout.Height(28f)))
            {
                if (!EditorApplication.isPlaying)
                {
                    var city = FindAnyObjectByType<CityGenerator>();
                    if (city != null)
                    {
                        city.ClearExistingSector();
                        SceneView.RepaintAll();
                    }
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.EndScrollView();
        }
    }
}
