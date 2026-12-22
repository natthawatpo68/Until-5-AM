using Until5AM.Enemy;
using Until5AM.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Until5AM.Editor.Ghost
{
    /// <summary>
    /// Ensures ThaiHouseNavMeshManager is present in gameplay scenes so Ghost_Run
    /// has full 3D pathfinding up the stairs, through the doors, and around obstacles.
    /// </summary>
    [InitializeOnLoad]
    public static class GhostNavigationSetupEditor
    {
        private const string SessionKey = "Until5AM_GhostNavigationSetup_v1";

        static GhostNavigationSetupEditor()
        {
            EditorApplication.delayCall += TryAutoSetupNavigation;
        }

        private static void TryAutoSetupNavigation()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            if (SessionState.GetBool(SessionKey, false))
                return;

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
                return;

            bool hasGhostOrHouse = Object.FindAnyObjectByType<GhostEnemyAI>() != null
                || GameObject.Find("ThaiHouseMap_Root") != null
                || GameObject.Find("ThaiHouse_Center") != null;
            if (!hasGhostOrHouse)
                return;

            SessionState.SetBool(SessionKey, true);

            if (Object.FindAnyObjectByType<ThaiHouseNavMeshManager>() == null)
            {
                GameObject go = new GameObject("Until5AM_NavMeshManager");
                go.AddComponent<ThaiHouseNavMeshManager>();
                EditorSceneManager.MarkSceneDirty(activeScene);
                Debug.Log("[Until 5 AM] Added Until5AM_NavMeshManager so Ghost_Run can climb onto the house and navigate around obstacles.");
            }
        }

        [MenuItem("Tools/Until 5 AM/Setup Ghost House Navigation (NavMesh)", false, 46)]
        public static void SetupGhostNavigationMenu()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
            {
                Debug.LogWarning("[Until 5 AM] No loaded scene found.");
                return;
            }

            ThaiHouseNavMeshManager manager = Object.FindAnyObjectByType<ThaiHouseNavMeshManager>();
            if (manager == null)
            {
                GameObject go = new GameObject("Until5AM_NavMeshManager");
                manager = go.AddComponent<ThaiHouseNavMeshManager>();
                Undo.RegisterCreatedObjectUndo(go, "Create Until5AM_NavMeshManager");
                EditorSceneManager.MarkSceneDirty(activeScene);
            }

            Selection.activeGameObject = manager.gameObject;
            Debug.Log("[Until 5 AM] Ghost 3D NavMesh Navigation is ready! Press Play to watch Ghost_Run climb the stairs, open doors, and avoid obstacles.");
        }
    }
}
