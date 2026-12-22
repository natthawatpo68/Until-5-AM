using Until5AM.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Until5AM.Editor.Items
{
    /// <summary>
    /// Automatically configures the scene object named "40D (1)" as an interactive
    /// HealthDrinkItem (with fitted BoxCollider and AudioSource) once scripts compile,
    /// and exposes a menu item to re-run or configure any selected bottle.
    /// </summary>
    [InitializeOnLoad]
    public static class HealthDrinkSetupEditor
    {
        private const string TargetObjectName = "40D (1)";
        private const string SessionKey = "Until5AM_AutoSetupHealthDrink40D_v1";

        static HealthDrinkSetupEditor()
        {
            EditorApplication.delayCall += TryAutoConfigure40DInOpenScene;
        }

        private static void TryAutoConfigure40DInOpenScene()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            if (SessionState.GetBool(SessionKey, false))
                return;

            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
                return;

            GameObject target = FindObjectInSceneByName(activeScene, TargetObjectName);
            if (target == null)
                return;

            SessionState.SetBool(SessionKey, true);

            if (ConfigureHealthDrinkObject(target, registerUndo: false))
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
                Debug.Log($"[Until 5 AM] Configured '{TargetObjectName}' as a Health Drink (+40 HP) with first-person drinking animation.");
            }
        }

        [MenuItem("Tools/Until 5 AM/Setup 40D (1) as Health Drink", false, 45)]
        public static void Setup40DMenu()
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid() || !activeScene.isLoaded)
            {
                Debug.LogWarning("[Until 5 AM] No loaded scene found.");
                return;
            }

            GameObject target = FindObjectInSceneByName(activeScene, TargetObjectName);
            if (target == null && Selection.activeGameObject != null)
            {
                target = Selection.activeGameObject;
            }

            if (target == null)
            {
                Debug.LogWarning($"[Until 5 AM] Could not find GameObject named '{TargetObjectName}' in the active scene. Select the bottle and run this menu item again.");
                return;
            }

            ConfigureHealthDrinkObject(target, registerUndo: true);
            EditorSceneManager.MarkSceneDirty(activeScene);
            Selection.activeGameObject = target;
            Debug.Log($"[Until 5 AM] Configured '{target.name}' as a Health Drink (+40 HP) with drinking animation.");
        }

        private static bool ConfigureHealthDrinkObject(GameObject target, bool registerUndo)
        {
            if (target == null) return false;

            bool changed = false;

            HealthDrinkItem drink = target.GetComponent<HealthDrinkItem>();
            if (drink == null)
            {
                drink = registerUndo
                    ? Undo.AddComponent<HealthDrinkItem>(target)
                    : target.AddComponent<HealthDrinkItem>();
                changed = true;
            }

            AudioSource audioSource = target.GetComponent<AudioSource>();
            if (audioSource == null)
            {
                audioSource = registerUndo
                    ? Undo.AddComponent<AudioSource>(target)
                    : target.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f;
                changed = true;
            }

            if (target.GetComponentInChildren<Collider>(true) == null)
            {
                drink.EnsureColliderFitted();
                changed = true;
            }

            if (changed)
            {
                EditorUtility.SetDirty(target);
            }

            return changed;
        }

        private static GameObject FindObjectInSceneByName(Scene scene, string objectName)
        {
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                Transform found = FindRecursive(roots[i].transform, objectName);
                if (found != null) return found.gameObject;
            }
            return null;
        }

        private static Transform FindRecursive(Transform current, string objectName)
        {
            if (current == null) return null;
            if (current.name == objectName) return current;

            for (int i = 0; i < current.childCount; i++)
            {
                Transform found = FindRecursive(current.GetChild(i), objectName);
                if (found != null) return found;
            }
            return null;
        }
    }
}
