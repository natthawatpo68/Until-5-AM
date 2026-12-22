using Until5AM.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Until5AM.Editor.Weapons
{
    internal static class Shotgun2SetupEditor
    {
        private const string PrefabPath = "Assets/Prefabs/Weapons/Shotgun_2.prefab";
        private const string ScenePath = "Assets/Scenes/ThaiHouseMap.unity";

        [InitializeOnLoadMethod]
        private static void OnLoad()
        {
            if (Application.isBatchMode) return;
            EditorApplication.delayCall += () => PlaceOnTable(SceneManager.GetActiveScene());
            EditorSceneManager.sceneOpened += (scene, mode) => PlaceOnTable(scene);
        }

        internal static void PlaceOnTable(Scene scene)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                !scene.isLoaded || scene.path != ScenePath) return;

            Transform table = null;
            Transform showcase = null;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (root.name == "WeaponShowcase_Root") showcase = root.transform;
                foreach (ShotgunWeapon gun in root.GetComponentsInChildren<ShotgunWeapon>(true))
                {
                    if (PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(gun) == PrefabPath ||
                        gun.WeaponName == "Shotgun 2") return;
                }
                foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name == "InteriorTableTop") table = child;
                }
            }
            if (table == null || showcase == null) return;

            // Keep the pickup independent of the tabletop's non-uniform scale.
            Vector3 position = table.TransformPoint(new Vector3(0.30f, 0.5f, 0.26f)) + Vector3.up * 0.24f;
            Spawn(scene, showcase, position, table.rotation * Quaternion.Euler(0f, -35f, 0f));
        }

        [MenuItem("Tools/Until 5 AM/Spawn Pickupable Shotgun 2 in Scene", false, 33)]
        private static void SpawnAtView()
        {
            SceneView view = SceneView.lastActiveSceneView;
            Vector3 position = view != null ? view.pivot : Vector3.up;
            Selection.activeGameObject = Spawn(SceneManager.GetActiveScene(), null, position, Quaternion.identity);
        }

        private static GameObject Spawn(Scene scene, Transform parent, Vector3 position, Quaternion rotation)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null) return null;

            var pickup = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            pickup.name = "Shotgun_2_Pickup";
            pickup.transform.SetParent(parent, true);
            pickup.transform.SetPositionAndRotation(position, rotation);
            PrefabUtility.RecordPrefabInstancePropertyModifications(pickup.transform);
            PrefabUtility.RecordPrefabInstancePropertyModifications(pickup);
            Undo.RegisterCreatedObjectUndo(pickup, "Place Shotgun 2");
            EditorSceneManager.MarkSceneDirty(scene);
            return pickup;
        }
    }
}
