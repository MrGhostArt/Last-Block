using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace LastBlock.Editor
{
    [InitializeOnLoad]
    public static class LastBlockEditorAutoSetup
    {
        private const string MainScenePath = "Assets/Scenes/LastBlockPrototype.unity";
        private const string TriggerFile = "Temp/RunAutoPlayOnce.flag";

        static LastBlockEditorAutoSetup()
        {
            EditorApplication.delayCall += CheckSetup;
        }

        private static void CheckSetup()
        {
            if (Application.isBatchMode || EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                EditorApplication.delayCall += CheckSetup;
                return;
            }

            var activeScene = EditorSceneManager.GetActiveScene();
            if (activeScene.path != MainScenePath && File.Exists(MainScenePath))
            {
                EditorSceneManager.OpenScene(MainScenePath, OpenSceneMode.Single);
            }

            if (File.Exists(TriggerFile))
            {
                try { File.Delete(TriggerFile); } catch { }
                Debug.Log("[LAST BLOCK] Запуск Play Mode: перевірка сцени та ігрового циклу...");
                EditorApplication.isPlaying = true;
            }
        }
    }
}
