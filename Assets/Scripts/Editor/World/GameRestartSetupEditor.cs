using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Until5AM.Editor.World
{
    /// <summary>
    /// Ensures ThaiHouseMap.unity (and the active saved scene) is registered in Build Settings
    /// so dying and restarting reloads the scene cleanly in both Editor Play Mode and Builds.
    /// </summary>
    [InitializeOnLoad]
    public static class GameRestartSetupEditor
    {
        private const string ThaiHouseScenePath = "Assets/Scenes/ThaiHouseMap.unity";
        private const string SessionKey = "Until5AM_BuildSettingsSync_v1";

        static GameRestartSetupEditor()
        {
            EditorApplication.delayCall += TryAutoSyncBuildSettings;
        }

        private static void TryAutoSyncBuildSettings()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            if (SessionState.GetBool(SessionKey, false))
                return;

            SessionState.SetBool(SessionKey, true);
            EnsureSceneInBuildSettings(ThaiHouseScenePath, verbose: false);

            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && !string.IsNullOrEmpty(active.path))
            {
                EnsureSceneInBuildSettings(active.path, verbose: false);
            }
        }

        [MenuItem("Tools/Until 5 AM/Sync Active Scene to Build Settings (For Game Restart)", false, 47)]
        public static void SyncActiveSceneMenu()
        {
            bool changed = EnsureSceneInBuildSettings(ThaiHouseScenePath, verbose: true);
            Scene active = SceneManager.GetActiveScene();
            if (active.IsValid() && !string.IsNullOrEmpty(active.path))
            {
                changed |= EnsureSceneInBuildSettings(active.path, verbose: true);
            }

            if (!changed)
            {
                Debug.Log("[Until 5 AM] Build Settings already includes the active gameplay scene.");
            }
        }

        private static bool EnsureSceneInBuildSettings(string scenePath, bool verbose)
        {
            if (string.IsNullOrEmpty(scenePath)) return false;
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath) == null) return false;

            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path == scenePath)
                {
                    if (!scenes[i].enabled)
                    {
                        scenes[i].enabled = true;
                        EditorBuildSettings.scenes = scenes.ToArray();
                        if (verbose) Debug.Log($"[Until 5 AM] Enabled '{scenePath}' in Build Settings.");
                        return true;
                    }
                    return false;
                }
            }

            // Place ThaiHouseMap at index 0 if adding it so standalone builds also boot straight into the game
            EditorBuildSettingsScene entry = new EditorBuildSettingsScene(scenePath, true);
            if (scenePath == ThaiHouseScenePath)
            {
                scenes.Insert(0, entry);
            }
            else
            {
                scenes.Add(entry);
            }

            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log($"[Until 5 AM] Added '{scenePath}' to Build Settings for seamless die-and-restart support.");
            return true;
        }
    }
}
