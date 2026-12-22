using System;
using Until5AM.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Until5AM.Editor.ThaiHouseMap
{
    public enum MapLightingPreset
    {
        NightUntil5AM,
        DaytimeGoldenHour
    }

    [Serializable]
    public class ThaiHouseMapConfig
    {
        public int seed = 505;
        public float mapSize = 140f;
        public float clearingRadius = 15f;
        public int forestTreeCount = 170;
        public int bananaTreeCount = 14;
        public int bambooClumpCount = 10;
        public int bushAndRockCount = 75;
        public MapLightingPreset lightingPreset = MapLightingPreset.NightUntil5AM;
        public bool createNewScene = true;
        public string sceneSavePath = "Assets/Scenes/ThaiHouseMap.unity";
    }

    public class ThaiHouseMapBuilderWindow : EditorWindow
    {
        private ThaiHouseMapConfig _config = new ThaiHouseMapConfig();

        [MenuItem("Tools/Until 5 AM/Thai House Map Builder...", false, 10)]
        public static void OpenWindow()
        {
            var win = GetWindow<ThaiHouseMapBuilderWindow>("Thai House Map Builder");
            win.minSize = new Vector2(360, 340);
            win.Show();
        }

        [MenuItem("Tools/Until 5 AM/Build Thai House Map (Night - Until 5 AM)", false, 21)]
        public static void QuickBuildNight()
        {
            var cfg = new ThaiHouseMapConfig
            {
                lightingPreset = MapLightingPreset.NightUntil5AM,
                createNewScene = true,
                sceneSavePath = "Assets/Scenes/ThaiHouseMap.unity"
            };
            ThaiHouseMapBuilder.BuildMap(cfg);
        }

        [MenuItem("Tools/Until 5 AM/Build Thai House Map (Daytime)", false, 22)]
        public static void QuickBuildDay()
        {
            var cfg = new ThaiHouseMapConfig
            {
                lightingPreset = MapLightingPreset.DaytimeGoldenHour,
                createNewScene = true,
                sceneSavePath = "Assets/Scenes/ThaiHouseMap_Day.unity"
            };
            ThaiHouseMapBuilder.BuildMap(cfg);
        }

        private void OnGUI()
        {
            GUILayout.Space(8);
            EditorGUILayout.LabelField("Thai House Map Generator (บ้านเรือนไทยกลางป่า)", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Generates a traditional elevated Thai house (เรือนไทยใต้ถุนสูง) in the center of a clearing surrounded by tropical forest trees, banana trees, bamboo clumps, and a Spirit House (ศาลพระภูมิ).",
                MessageType.Info);

            GUILayout.Space(6);
            _config.lightingPreset = (MapLightingPreset)EditorGUILayout.EnumPopup("Atmosphere / Lighting", _config.lightingPreset);
            _config.seed = EditorGUILayout.IntField("Random Seed", _config.seed);
            _config.mapSize = EditorGUILayout.Slider("Map Size (m)", _config.mapSize, 80f, 220f);
            _config.clearingRadius = EditorGUILayout.Slider("House Clearing Radius (m)", _config.clearingRadius, 11f, 28f);

            GUILayout.Space(6);
            EditorGUILayout.LabelField("Surrounding Foliage Density", EditorStyles.boldLabel);
            _config.forestTreeCount = EditorGUILayout.IntSlider("Forest Trees", _config.forestTreeCount, 40, 320);
            _config.bananaTreeCount = EditorGUILayout.IntSlider("Banana Trees (ต้นกล้วย)", _config.bananaTreeCount, 0, 32);
            _config.bambooClumpCount = EditorGUILayout.IntSlider("Bamboo Clumps (กอไผ่)", _config.bambooClumpCount, 0, 24);
            _config.bushAndRockCount = EditorGUILayout.IntSlider("Bushes & Rocks", _config.bushAndRockCount, 10, 160);

            GUILayout.Space(6);
            _config.createNewScene = EditorGUILayout.Toggle("Create New Scene", _config.createNewScene);
            if (_config.createNewScene)
            {
                _config.sceneSavePath = EditorGUILayout.TextField("Scene Path", _config.sceneSavePath);
            }

            GUILayout.Space(14);
            GUI.backgroundColor = new Color(0.35f, 0.78f, 0.45f);
            if (GUILayout.Button("Generate Thai House Map", GUILayout.Height(36)))
            {
                ThaiHouseMapBuilder.BuildMap(_config);
            }
            GUI.backgroundColor = Color.white;
        }
    }

    [InitializeOnLoad]
    public static class ThaiHouseMapBuilder
    {
        private const string RootObjectName = "ThaiHouseMap_Root";
        private const string TreeGlowFixSessionKey = "Until5AM_NightTreeGlowFix_Ran";
        private const string PushDoorSetupSessionKey = "Until5AM_PushDoorSetup_v1";

        static ThaiHouseMapBuilder()
        {
            EditorApplication.delayCall += TryAutoFixNightTreeGlow;
            EditorApplication.delayCall += TryAutoSetupPushDoors;
        }

        private static void TryAutoSetupPushDoors()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            if (SessionState.GetBool(PushDoorSetupSessionKey, false))
                return;

            GameObject leftDoor = GameObject.Find("DoorLeaf_L");
            GameObject rightDoor = GameObject.Find("DoorLeaf_R");
            if (leftDoor == null && rightDoor == null)
                return;

            bool leftReady = leftDoor == null || leftDoor.GetComponentInParent<PushOpenDoor>() != null;
            bool rightReady = rightDoor == null || rightDoor.GetComponentInParent<PushOpenDoor>() != null;
            if (leftReady && rightReady)
                return;

            SessionState.SetBool(PushDoorSetupSessionKey, true);

            Scene activeScene = SceneManager.GetActiveScene();
            bool wasDirty = activeScene.isDirty;

            SetupInteractiveDoorsInCurrentScene();

            if (!wasDirty && activeScene.IsValid() && !string.IsNullOrEmpty(activeScene.path))
            {
                EditorSceneManager.SaveScene(activeScene);
            }
        }

        [MenuItem("Tools/Until 5 AM/Setup Interactive Push Doors (DoorLeaf_L & R)", false, 36)]
        public static void SetupInteractiveDoorsInCurrentScene()
        {
            GameObject leftDoor = GameObject.Find("DoorLeaf_L");
            GameObject rightDoor = GameObject.Find("DoorLeaf_R");
            if (leftDoor == null && rightDoor == null)
            {
                Debug.LogWarning("[Until 5 AM] DoorLeaf_L / DoorLeaf_R not found in current scene.");
                return;
            }

            Transform wallsParent = leftDoor != null ? leftDoor.transform.parent : rightDoor.transform.parent;
            if (wallsParent != null && (wallsParent.name == "DoorHinge_L" || wallsParent.name == "DoorHinge_R"))
            {
                wallsParent = wallsParent.parent;
            }

            // Determine doorway hinge anchor points from DoorFrame_L / DoorFrame_R if present
            GameObject frameL = GameObject.Find("DoorFrame_L");
            GameObject frameR = GameObject.Find("DoorFrame_R");

            float doorW = 1.55f;
            float doorH = 2.25f;
            float doorCenterY = 2.49f + doorH * 0.5f;
            float doorZ = -0.96f;
            float leftHingeX = -0.705f;
            float rightHingeX = 0.705f;

            if (frameL != null && frameR != null && wallsParent != null)
            {
                Vector3 lPos = wallsParent.InverseTransformPoint(frameL.transform.position);
                Vector3 rPos = wallsParent.InverseTransformPoint(frameR.transform.position);
                float frameHalfThick = frameL.transform.localScale.x * 0.5f;
                leftHingeX = lPos.x + frameHalfThick;
                rightHingeX = rPos.x - frameHalfThick;
                doorCenterY = lPos.y;
                doorZ = lPos.z + 0.04f;
                doorW = Mathf.Max(0.8f, rightHingeX - leftHingeX);
                doorH = frameL.transform.localScale.y;
            }

            float leafW = Mathf.Max(0.35f, doorW * 0.49f);
            float leafH = Mathf.Max(1.6f, doorH - 0.08f);

            PushOpenDoor leftComp = leftDoor != null
                ? WrapDoorLeafWithHinge(leftDoor, wallsParent, "DoorHinge_L", new Vector3(leftHingeX, doorCenterY, doorZ), leafW, leafH, PushOpenDoor.DoorSide.LeftLeaf)
                : null;
            PushOpenDoor rightComp = rightDoor != null
                ? WrapDoorLeafWithHinge(rightDoor, wallsParent, "DoorHinge_R", new Vector3(rightHingeX, doorCenterY, doorZ), leafW, leafH, PushOpenDoor.DoorSide.RightLeaf)
                : null;

            if (leftComp != null && rightComp != null)
            {
                SerializedObject lSo = new SerializedObject(leftComp);
                lSo.FindProperty("pairedDoor").objectReferenceValue = rightComp;
                lSo.ApplyModifiedPropertiesWithoutUndo();

                SerializedObject rSo = new SerializedObject(rightComp);
                rSo.FindProperty("pairedDoor").objectReferenceValue = leftComp;
                rSo.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Until 5 AM] Interactive push doors configured on DoorLeaf_L & DoorLeaf_R! Walk into the doors to push them open.");
        }

        private static PushOpenDoor WrapDoorLeafWithHinge(
            GameObject doorLeaf,
            Transform wallsParent,
            string hingeName,
            Vector3 hingeLocalPos,
            float leafWidth,
            float leafHeight,
            PushOpenDoor.DoorSide side)
        {
            GameObject hingeObj = null;
            if (doorLeaf.transform.parent != null && doorLeaf.transform.parent.name == hingeName)
            {
                hingeObj = doorLeaf.transform.parent.gameObject;
            }
            else if (wallsParent != null)
            {
                Transform existingHinge = wallsParent.Find(hingeName);
                if (existingHinge != null) hingeObj = existingHinge.gameObject;
            }

            if (hingeObj == null)
            {
                hingeObj = new GameObject(hingeName);
                if (wallsParent != null) hingeObj.transform.SetParent(wallsParent, false);
                Undo.RegisterCreatedObjectUndo(hingeObj, "Create " + hingeName);
            }

            hingeObj.isStatic = false;
            hingeObj.transform.localPosition = hingeLocalPos;
            hingeObj.transform.localRotation = Quaternion.identity;
            hingeObj.transform.localScale = Vector3.one;

            doorLeaf.isStatic = false;
            doorLeaf.transform.SetParent(hingeObj.transform, false);
            float dirSign = side == PushOpenDoor.DoorSide.LeftLeaf ? 1f : -1f;
            doorLeaf.transform.localPosition = new Vector3(dirSign * leafWidth * 0.5f, 0f, 0f);
            doorLeaf.transform.localRotation = Quaternion.identity;
            doorLeaf.transform.localScale = new Vector3(leafWidth, leafHeight, 0.07f);

            // Ensure a solid collider + slightly padded trigger sensor for effortless bump opening
            BoxCollider[] existingCols = doorLeaf.GetComponents<BoxCollider>();
            bool hasTrigger = false;
            foreach (BoxCollider c in existingCols)
            {
                if (c.isTrigger) hasTrigger = true;
            }
            if (!hasTrigger)
            {
                BoxCollider bumpTrigger = doorLeaf.AddComponent<BoxCollider>();
                bumpTrigger.isTrigger = true;
                bumpTrigger.center = Vector3.zero;
                bumpTrigger.size = new Vector3(1.06f, 1.0f, 5.5f);
            }

            if (hingeObj.GetComponent<AudioSource>() == null)
            {
                AudioSource src = hingeObj.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0.85f;
            }

            PushOpenDoor pushDoor = hingeObj.GetComponent<PushOpenDoor>();
            if (pushDoor == null)
            {
                pushDoor = hingeObj.AddComponent<PushOpenDoor>();
            }

            SerializedObject so = new SerializedObject(pushDoor);
            so.FindProperty("doorSide").enumValueIndex = (int)side;
            so.FindProperty("hingeTransform").objectReferenceValue = hingeObj.transform;
            so.FindProperty("openPairedDoorTogether").boolValue = true;
            so.FindProperty("openAngle").floatValue = 105f;
            so.FindProperty("openSpeed").floatValue = 6.5f;
            so.FindProperty("allowBothDirections").boolValue = true;
            AudioClip openDoorClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/opening door.mp3");
            AudioClip closeDoorClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/closedoor.mp3");
            if (openDoorClip != null) so.FindProperty("openClip").objectReferenceValue = openDoorClip;
            if (closeDoorClip != null) so.FindProperty("closeClip").objectReferenceValue = closeDoorClip;
            so.ApplyModifiedPropertiesWithoutUndo();

            return pushDoor;
        }

        private static void TryAutoFixNightTreeGlow()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            if (SessionState.GetBool(TreeGlowFixSessionKey, false))
                return;

            bool isNightThaiHouse = GameObject.Find(RootObjectName) != null && GameObject.Find("Moonlight_Directional") != null;
            if (!isNightThaiHouse)
                return;

            // Only run automatically if the bright default skybox reflection is still active
            if (RenderSettings.skybox == null && RenderSettings.reflectionIntensity <= 0.15f)
                return;

            SessionState.SetBool(TreeGlowFixSessionKey, true);

            Scene activeScene = SceneManager.GetActiveScene();
            bool wasDirty = activeScene.isDirty;

            FixTreeWhiteGlowAndNightLighting();

            if (!wasDirty && activeScene.IsValid() && !string.IsNullOrEmpty(activeScene.path))
            {
                EditorSceneManager.SaveScene(activeScene);
            }
        }

        [MenuItem("Tools/Until 5 AM/Setup Night-to-Dawn Time Manager (12 AM - 5 AM)", false, 34)]
        public static void SetupTimeManagerInCurrentScene()
        {
            Until5AMTimeManager existing = UnityEngine.Object.FindAnyObjectByType<Until5AMTimeManager>();
            if (existing == null)
            {
                GameObject go = new GameObject("Until5AM_TimeManager");
                existing = go.AddComponent<Until5AMTimeManager>();
                Undo.RegisterCreatedObjectUndo(go, "Create Until5AM_TimeManager");
            }

            Selection.activeGameObject = existing.gameObject;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Until 5 AM] Until5AM_TimeManager ready in scene (12:00 AM -> 05:00 AM over 5 minutes / 300 seconds).");
        }

        [MenuItem("Tools/Until 5 AM/Fix Tree White Glow & Night Lighting", false, 35)]
        public static void FixTreeWhiteGlowAndNightLighting()
        {
            // 1. Rebuild meshes in-place (preserving GUIDs) so banana leaves have separate top/bottom normals
            //    and tree trunks / water jars have proper outward-facing normals.
            ThaiHouseMeshFactory.CreateBananaLeafMesh("BananaLeafMesh");
            ThaiHouseMeshFactory.CreateTreeTrunkMesh("TreeTrunkMesh", 1f, 0.24f, 0.10f, 8);
            ThaiHouseMeshFactory.CreateWaterJarMesh("WaterJarMesh");

            // 2. Make foliage, bark, bamboo, ground, and stone matte without bright skybox reflection glare.
            ThaiHouseMaterialFactory.ApplyMatteOrganicSettingsToExistingMaterials();

            // 3. Remove default daytime Skybox reflections in night scenes so trees never catch white sky glare.
            if (GameObject.Find("Moonlight_Directional") != null)
            {
                RenderSettings.skybox = null;
                RenderSettings.reflectionIntensity = 0.08f;
                DynamicGI.UpdateEnvironment();
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Until 5 AM] Fixed white glow on trees (removed daytime Skybox reflections, fixed banana leaf & trunk normals, set foliage/bark to matte).");
        }

        public static void BuildMap(ThaiHouseMapConfig config)
        {
            Scene targetScene;
            if (config.createNewScene)
            {
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                    return;
                targetScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
            else
            {
                targetScene = SceneManager.GetActiveScene();
                GameObject existingRoot = GameObject.Find(RootObjectName);
                if (existingRoot != null)
                {
                    Undo.DestroyObjectImmediate(existingRoot);
                }
            }

            try
            {
                EditorUtility.DisplayProgressBar("Thai House Map Builder", "Generating URP materials & textures...", 0.15f);
                ThaiHouseMaterialSet mats = ThaiHouseMaterialFactory.CreateOrLoadAll(config.mapSize, config.clearingRadius, config.seed);

                EditorUtility.DisplayProgressBar("Thai House Map Builder", "Generating procedural meshes...", 0.30f);
                Mesh groundMesh = ThaiHouseMeshFactory.CreateGroundMesh("GroundMesh", config.mapSize, config.clearingRadius, 96, config.seed);
                Mesh mainRoofMesh = ThaiHouseMeshFactory.CreateThaiRoofMesh("ThaiMainRoof", 10.6f, 8.6f, 3.65f, 0.55f, 0.18f);
                Mesh gableMesh = ThaiHouseMeshFactory.CreateGableTriangleMesh("ThaiMainGable", 7.8f, 3.45f, 0.16f);
                Mesh porchRoofMesh = ThaiHouseMeshFactory.CreateThaiRoofMesh("ThaiPorchRoof", 9.4f, 4.0f, 1.35f, 0.25f, 0.14f);
                Mesh spiritRoofMesh = ThaiHouseMeshFactory.CreateThaiRoofMesh("SpiritHouseRoof", 1.15f, 1.15f, 0.55f, 0.08f, 0.05f);
                Mesh waterJarMesh = ThaiHouseMeshFactory.CreateWaterJarMesh("WaterJarMesh");
                Mesh bananaLeafMesh = ThaiHouseMeshFactory.CreateBananaLeafMesh("BananaLeafMesh");
                Mesh trunkMesh = ThaiHouseMeshFactory.CreateTreeTrunkMesh("TreeTrunkMesh", 1f, 0.28f, 0.12f, 9);
                Mesh[] foliageMeshes =
                {
                    ThaiHouseMeshFactory.CreateFoliageClusterMesh("FoliageCluster_A", 11),
                    ThaiHouseMeshFactory.CreateFoliageClusterMesh("FoliageCluster_B", 29),
                    ThaiHouseMeshFactory.CreateFoliageClusterMesh("FoliageCluster_C", 47)
                };

                GameObject root = new GameObject(RootObjectName);
                Undo.RegisterCreatedObjectUndo(root, "Generate Thai House Map");

                // 1. Ground
                EditorUtility.DisplayProgressBar("Thai House Map Builder", "Building ground terrain...", 0.45f);
                BuildGround(root.transform, groundMesh, mats.Ground);

                // 2. Traditional Thai House in Center (0,0,0)
                EditorUtility.DisplayProgressBar("Thai House Map Builder", "Constructing traditional Thai house (เรือนไทย)...", 0.60f);
                BuildThaiHouse(root.transform, mats, mainRoofMesh, gableMesh, porchRoofMesh, waterJarMesh, config.lightingPreset);

                // 3. Courtyard Props (Spirit House, Stepping Stones, Bamboo Fence)
                EditorUtility.DisplayProgressBar("Thai House Map Builder", "Placing courtyard details (ศาลพระภูมิ & รั้วไม้ไผ่)...", 0.72f);
                BuildCourtyardProps(root.transform, mats, spiritRoofMesh, config);

                // 4. Surrounding Forest (Trees, Banana Trees, Bamboo Clumps, Bushes & Rocks)
                EditorUtility.DisplayProgressBar("Thai House Map Builder", "Planting surrounding trees & tropical forest...", 0.85f);
                BuildSurroundingForest(root.transform, mats, trunkMesh, foliageMeshes, bananaLeafMesh, config);

                // 5. Lighting, Fog, Volume, Camera
                EditorUtility.DisplayProgressBar("Thai House Map Builder", "Configuring lighting & atmosphere...", 0.95f);
                BuildLightingAndCamera(root.transform, config);

                AssetDatabase.SaveAssets();
                EditorSceneManager.MarkSceneDirty(targetScene);

                if (config.createNewScene && !string.IsNullOrWhiteSpace(config.sceneSavePath))
                {
                    EnsureSceneFolder(config.sceneSavePath);
                    EditorSceneManager.SaveScene(targetScene, config.sceneSavePath);
                }

                // Focus Scene View on the Thai House
                if (SceneView.lastActiveSceneView != null)
                {
                    SceneView.lastActiveSceneView.LookAt(new Vector3(0f, 3.0f, 0f), Quaternion.Euler(20f, 25f, 0f), 22f);
                }

                Debug.Log($"[ThaiHouseMapBuilder] Successfully built Thai House Map! ({config.forestTreeCount} trees, preset: {config.lightingPreset})");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        private static void EnsureSceneFolder(string scenePath)
        {
            string dir = System.IO.Path.GetDirectoryName(scenePath)?.Replace("\\", "/");
            if (string.IsNullOrEmpty(dir) || AssetDatabase.IsValidFolder(dir)) return;

            string[] parts = dir.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(current, parts[i]);
                current = next;
            }
        }

        private static void BuildGround(Transform parent, Mesh groundMesh, Material groundMat)
        {
            GameObject ground = new GameObject("Ground");
            ground.transform.SetParent(parent, false);
            ground.isStatic = true;

            var mf = ground.AddComponent<MeshFilter>();
            mf.sharedMesh = groundMesh;
            var mr = ground.AddComponent<MeshRenderer>();
            mr.sharedMaterial = groundMat;
            var mc = ground.AddComponent<MeshCollider>();
            mc.sharedMesh = groundMesh;
        }

        private static void BuildThaiHouse(
            Transform parent,
            ThaiHouseMaterialSet mats,
            Mesh mainRoofMesh,
            Mesh gableMesh,
            Mesh porchRoofMesh,
            Mesh waterJarMesh,
            MapLightingPreset preset)
        {
            GameObject house = new GameObject("ThaiHouse_Center");
            house.transform.SetParent(parent, false);
            house.transform.position = Vector3.zero;

            // Core architectural dimensions (in meters)
            const float floorY = 2.40f;          // Elevated stilt height (ใต้ถุนสูง)
            const float houseW = 8.0f;           // X span
            const float roomLen = 6.2f;          // Z span of enclosed room (z: -1.0 to +5.2)
            const float roomCenterZ = 2.1f;
            const float verandaLen = 3.2f;       // Z span of front open veranda (z: -4.2 to -1.0)
            const float verandaCenterZ = -2.6f;
            const float wallH = 3.1f;            // Wall height of main room
            const float wallThick = 0.22f;

            // --- A. STILTS & UNDER-HOUSE STRUCTURE (เสาไม้สัก & คานใต้ถุน) ---
            GameObject stiltsGroup = new GameObject("Stilts_And_Beams");
            stiltsGroup.transform.SetParent(house.transform, false);

            float[] pillarXs = { -3.7f, -1.25f, 1.25f, 3.7f };
            float[] pillarZs = { -3.9f, -1.0f, 2.1f, 4.9f };

            foreach (float px in pillarXs)
            {
                foreach (float pz in pillarZs)
                {
                    // Stone footing (ตอม่อ)
                    CreateBox("StoneFooting", stiltsGroup.transform, new Vector3(px, 0.16f, pz), new Vector3(0.46f, 0.32f, 0.46f), mats.Stone);
                    // Main teak stilt pillar (เสาไม้สัก)
                    CreateCylinder("StiltPillar", stiltsGroup.transform, new Vector3(px, floorY * 0.5f, pz), new Vector3(0.28f, floorY * 0.5f, 0.28f), mats.TeakWoodDark);
                }
            }

            // Structural horizontal cross-beams (รอด / ตง)
            foreach (float pz in pillarZs)
            {
                CreateBox("Beam_X", stiltsGroup.transform, new Vector3(0f, floorY - 0.18f, pz), new Vector3(houseW + 0.2f, 0.22f, 0.20f), mats.TeakWoodDark);
            }
            foreach (float px in pillarXs)
            {
                CreateBox("Beam_Z", stiltsGroup.transform, new Vector3(px, floorY - 0.34f, 0.5f), new Vector3(0.18f, 0.18f, 9.4f), mats.TeakWoodDark);
            }

            // --- B. RAISED FLOOR & OPEN VERANDA (พื้นเรือน & ชานเรือน) ---
            GameObject floorGroup = new GameObject("Floor_And_Veranda");
            floorGroup.transform.SetParent(house.transform, false);

            // Main room floor
            CreateBox("MainRoomFloor", floorGroup.transform, new Vector3(0f, floorY, roomCenterZ), new Vector3(houseW + 0.2f, 0.18f, roomLen + 0.1f), mats.TeakWoodWarm);
            // Front veranda floor (slightly stepped down by 0.12m like authentic Thai ชานเรือน)
            float verandaY = floorY - 0.10f;
            CreateBox("VerandaFloor", floorGroup.transform, new Vector3(0f, verandaY, verandaCenterZ), new Vector3(houseW + 0.3f, 0.16f, verandaLen + 0.1f), mats.TeakWoodWarm);

            // Veranda Wooden Railings (ราวระเบียง & ลูกกรง) - leaving 1.9m opening in center front for stairs
            BuildRailingSegment(floorGroup.transform, new Vector3(-3.95f, verandaY, -4.15f), new Vector3(-1.05f, verandaY, -4.15f), mats.TeakWoodDark);
            BuildRailingSegment(floorGroup.transform, new Vector3(1.05f, verandaY, -4.15f), new Vector3(3.95f, verandaY, -4.15f), mats.TeakWoodDark);
            BuildRailingSegment(floorGroup.transform, new Vector3(-3.95f, verandaY, -4.15f), new Vector3(-3.95f, verandaY, -1.0f), mats.TeakWoodDark);
            BuildRailingSegment(floorGroup.transform, new Vector3(3.95f, verandaY, -4.15f), new Vector3(3.95f, verandaY, -1.0f), mats.TeakWoodDark);

            // Veranda front posts supporting the porch awning
            CreateCylinder("VerandaPost_L", floorGroup.transform, new Vector3(-3.85f, verandaY + 1.35f, -4.05f), new Vector3(0.18f, 1.35f, 0.18f), mats.TeakWoodDark);
            CreateCylinder("VerandaPost_R", floorGroup.transform, new Vector3(3.85f, verandaY + 1.35f, -4.05f), new Vector3(0.18f, 1.35f, 0.18f), mats.TeakWoodDark);
            CreateCylinder("VerandaPost_ML", floorGroup.transform, new Vector3(-1.15f, verandaY + 1.35f, -4.05f), new Vector3(0.16f, 1.35f, 0.16f), mats.TeakWoodDark);
            CreateCylinder("VerandaPost_MR", floorGroup.transform, new Vector3(1.15f, verandaY + 1.35f, -4.05f), new Vector3(0.16f, 1.35f, 0.16f), mats.TeakWoodDark);

            // --- C. FRONT WOODEN STAIRCASE (บันไดไม้หน้าบ้าน) ---
            BuildStaircase(house.transform, new Vector3(0f, 0f, -4.20f), verandaY, 2.0f, 2.75f, 9, mats);

            // --- D. MAIN HOUSE WALLS, DOOR & WINDOWS (ตัวเรือน ฝาปะกน หน้าต่างไม้) ---
            GameObject wallsGroup = new GameObject("MainHouse_Walls");
            wallsGroup.transform.SetParent(house.transform, false);

            float wallMidY = floorY + 0.09f + wallH * 0.5f;
            float wallBottomY = floorY + 0.09f;

            // Back wall (+Z = 5.2) with center window
            BuildWallWithWindow(wallsGroup.transform, new Vector3(0f, wallBottomY, 5.1f), houseW, wallH, wallThick, 1.5f, 1.3f, 0.95f, 0f, mats);

            // Left wall (-X = -4.0) with 2 Thai windows
            BuildSideWallWithTwoWindows(wallsGroup.transform, new Vector3(-3.9f, wallBottomY, roomCenterZ), roomLen, wallH, wallThick, -90f, mats);

            // Right wall (+X = +4.0) with 2 Thai windows
            BuildSideWallWithTwoWindows(wallsGroup.transform, new Vector3(3.9f, wallBottomY, roomCenterZ), roomLen, wallH, wallThick, 90f, mats);

            // Front wall (-Z = -1.0) with walkable doorway (1.5m wide x 2.25m tall) + 2 flanking windows
            float doorW = 1.55f;
            float doorH = 2.25f;
            float sideW = (houseW - doorW) * 0.5f; // 3.225m each side

            // Left & right front wall sections (with windows)
            BuildWallWithWindow(wallsGroup.transform, new Vector3(-(doorW * 0.5f + sideW * 0.5f), wallBottomY, -1.0f), sideW, wallH, wallThick, 1.15f, 1.25f, 0.95f, 180f, mats);
            BuildWallWithWindow(wallsGroup.transform, new Vector3(doorW * 0.5f + sideW * 0.5f, wallBottomY, -1.0f), sideW, wallH, wallThick, 1.15f, 1.25f, 0.95f, 180f, mats);

            // Lintel above front doorway
            float lintelH = wallH - doorH;
            CreateBox("FrontDoorLintel", wallsGroup.transform, new Vector3(0f, wallBottomY + doorH + lintelH * 0.5f, -1.0f), new Vector3(doorW + 0.2f, lintelH, wallThick), mats.TeakWallPanel);

            // Decorative dark teak door frame + half-open Thai wooden double doors
            CreateBox("DoorFrame_L", wallsGroup.transform, new Vector3(-doorW * 0.5f, wallBottomY + doorH * 0.5f, -1.0f), new Vector3(0.14f, doorH, wallThick + 0.08f), mats.TeakWoodDark);
            CreateBox("DoorFrame_R", wallsGroup.transform, new Vector3(doorW * 0.5f, wallBottomY + doorH * 0.5f, -1.0f), new Vector3(0.14f, doorH, wallThick + 0.08f), mats.TeakWoodDark);
            CreateBox("DoorFrame_Top", wallsGroup.transform, new Vector3(0f, wallBottomY + doorH, -1.0f), new Vector3(doorW + 0.28f, 0.14f, wallThick + 0.10f), mats.TeakWoodDark);

            // Interactive hinged Thai wooden double doors that swing open when the player walks into them
            float innerDoorW = doorW - 0.14f;
            float leafW = innerDoorW * 0.49f;
            float leafH = doorH - 0.08f;
            float doorCenterY = wallBottomY + doorH * 0.5f;

            GameObject leftDoor = CreateBox("DoorLeaf_L", wallsGroup.transform, Vector3.zero, new Vector3(leafW, leafH, 0.07f), mats.TeakWoodDark);
            GameObject rightDoor = CreateBox("DoorLeaf_R", wallsGroup.transform, Vector3.zero, new Vector3(leafW, leafH, 0.07f), mats.TeakWoodDark);

            PushOpenDoor leftPush = WrapDoorLeafWithHinge(leftDoor, wallsGroup.transform, "DoorHinge_L", new Vector3(-innerDoorW * 0.5f, doorCenterY, -0.96f), leafW, leafH, PushOpenDoor.DoorSide.LeftLeaf);
            PushOpenDoor rightPush = WrapDoorLeafWithHinge(rightDoor, wallsGroup.transform, "DoorHinge_R", new Vector3(innerDoorW * 0.5f, doorCenterY, -0.96f), leafW, leafH, PushOpenDoor.DoorSide.RightLeaf);

            SerializedObject lpSo = new SerializedObject(leftPush);
            lpSo.FindProperty("pairedDoor").objectReferenceValue = rightPush;
            lpSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject rpSo = new SerializedObject(rightPush);
            rpSo.FindProperty("pairedDoor").objectReferenceValue = leftPush;
            rpSo.ApplyModifiedPropertiesWithoutUndo();

            // Corner vertical structural posts (เสามุมเรือน)
            CreateBox("CornerPost_FL", wallsGroup.transform, new Vector3(-3.95f, wallMidY, -1.02f), new Vector3(0.24f, wallH + 0.1f, 0.24f), mats.TeakWoodDark);
            CreateBox("CornerPost_FR", wallsGroup.transform, new Vector3(3.95f, wallMidY, -1.02f), new Vector3(0.24f, wallH + 0.1f, 0.24f), mats.TeakWoodDark);
            CreateBox("CornerPost_BL", wallsGroup.transform, new Vector3(-3.95f, wallMidY, 5.12f), new Vector3(0.24f, wallH + 0.1f, 0.24f), mats.TeakWoodDark);
            CreateBox("CornerPost_BR", wallsGroup.transform, new Vector3(3.95f, wallMidY, 5.12f), new Vector3(0.24f, wallH + 0.1f, 0.24f), mats.TeakWoodDark);

            // --- E. STEEP THAI GABLE ROOF + PANLOM/KALAE FINIALS (หลังคาทรงจั่วสูง & ปั้นลม/กาแล) ---
            GameObject roofGroup = new GameObject("ThaiRoof_System");
            roofGroup.transform.SetParent(house.transform, false);

            float roofBaseY = wallBottomY + wallH - 0.10f;

            // Main steep gable roof
            GameObject mainRoof = CreateMeshObject("MainGableRoof", roofGroup.transform, mainRoofMesh, mats.RoofTerracotta, true);
            mainRoof.transform.localPosition = new Vector3(0f, roofBaseY, roomCenterZ);

            // Ridge beam (อกไก่)
            CreateBox("RoofRidgeCap", roofGroup.transform, new Vector3(0f, roofBaseY + 3.66f, roomCenterZ), new Vector3(0.26f, 0.24f, 8.85f), mats.TeakWoodDark);

            // Front & Back triangular gables (หน้าจั่ว) + decorative Panlom/Kalae finials
            BuildGableEndWithFinials(roofGroup.transform, gableMesh, new Vector3(0f, roofBaseY, -1.0f), mats);
            BuildGableEndWithFinials(roofGroup.transform, gableMesh, new Vector3(0f, roofBaseY, 5.1f), mats);

            // Veranda lower porch awning roof (กันสาดชานเรือน)
            GameObject porchRoof = CreateMeshObject("VerandaAwningRoof", roofGroup.transform, porchRoofMesh, mats.RoofTerracotta, true);
            porchRoof.transform.localPosition = new Vector3(0f, verandaY + 2.68f, verandaCenterZ - 0.1f);
            porchRoof.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
            // Flatten rear half slightly by using a sleek sloping overhang over the veranda
            porchRoof.transform.localScale = new Vector3(0.42f, 0.72f, 1.0f);

            // --- F. TRADITIONAL THAI HOUSE PROPS & WARM LIGHTING ---
            GameObject houseProps = new GameObject("HouseProps_And_Lights");
            houseProps.transform.SetParent(house.transform, false);

            // 1. Bamboo/Wooden Daybed (แคร่ไม้ใต้ถุนบ้าน)
            BuildThaiDaybed(houseProps.transform, new Vector3(-2.3f, 0f, 1.2f), mats);

            // 2. Earthen Water Jar (โอ่งน้ำดินเผา) near foot of stairs
            GameObject jar = CreateMeshObject("WaterJar_Ong", houseProps.transform, waterJarMesh, mats.EarthenJar, true);
            jar.transform.localPosition = new Vector3(1.85f, 0f, -5.1f);
            jar.transform.localScale = Vector3.one * 1.1f;

            // Second smaller jar under the stilts
            GameObject jar2 = CreateMeshObject("WaterJar_UnderHouse", houseProps.transform, waterJarMesh, mats.EarthenJar, true);
            jar2.transform.localPosition = new Vector3(2.9f, 0f, 3.6f);
            jar2.transform.localScale = Vector3.one * 0.9f;

            // 3. Low wooden table inside main room (โต๊ะเตี้ยในเรือน)
            CreateBox("InteriorTableTop", houseProps.transform, new Vector3(0f, wallBottomY + 0.45f, 2.2f), new Vector3(1.5f, 0.08f, 1.0f), mats.TeakWoodDark);
            CreateBox("TableLeg1", houseProps.transform, new Vector3(-0.62f, wallBottomY + 0.22f, 1.82f), new Vector3(0.08f, 0.44f, 0.08f), mats.TeakWoodDark);
            CreateBox("TableLeg2", houseProps.transform, new Vector3(0.62f, wallBottomY + 0.22f, 1.82f), new Vector3(0.08f, 0.44f, 0.08f), mats.TeakWoodDark);
            CreateBox("TableLeg3", houseProps.transform, new Vector3(-0.62f, wallBottomY + 0.22f, 2.58f), new Vector3(0.08f, 0.44f, 0.08f), mats.TeakWoodDark);
            CreateBox("TableLeg4", houseProps.transform, new Vector3(0.62f, wallBottomY + 0.22f, 2.58f), new Vector3(0.08f, 0.44f, 0.08f), mats.TeakWoodDark);

            // 4. Warm Lanterns (โคมไฟ / ตะเกียง)
            bool isNight = preset == MapLightingPreset.NightUntil5AM;
            float lightMult = isNight ? 1.0f : 0.35f;

            // Interior lantern on table
            BuildHangingLantern(houseProps.transform, new Vector3(0f, wallBottomY + 0.62f, 2.2f), mats, new Color(1.0f, 0.68f, 0.30f), 8.5f * lightMult, 12f, false);
            // Front veranda lantern (hanging above stairs/doorway)
            BuildHangingLantern(houseProps.transform, new Vector3(0f, verandaY + 2.35f, -2.9f), mats, new Color(1.0f, 0.66f, 0.28f), 9.5f * lightMult, 15f, true);
            // Under-house (ใต้ถุน) warm dim bulb
            BuildHangingLantern(houseProps.transform, new Vector3(-0.6f, floorY - 0.55f, 1.2f), mats, new Color(1.0f, 0.60f, 0.24f), 6.0f * lightMult, 11f, true);
        }

        private static void BuildGableEndWithFinials(Transform parent, Mesh gableMesh, Vector3 position, ThaiHouseMaterialSet mats)
        {
            GameObject gableRoot = new GameObject("GableEnd");
            gableRoot.transform.SetParent(parent, false);
            gableRoot.transform.localPosition = position;

            // Triangular wooden gable panel (หน้าจั่ว)
            CreateMeshObject("GablePanel", gableRoot.transform, gableMesh, mats.TeakWallPanel, true);

            // Decorative vertical wooden ribs on the gable face
            for (int i = -3; i <= 3; i++)
            {
                float x = i * 0.85f;
                float maxH = 3.45f * (1f - Mathf.Abs(x) / 3.9f);
                if (maxH > 0.35f)
                {
                    CreateBox($"GableRib_{i}", gableRoot.transform, new Vector3(x, maxH * 0.5f, 0f), new Vector3(0.08f, maxH, 0.22f), mats.TeakWoodDark, false);
                }
            }

            // Iconic Thai Panlom / Kalae (ปั้นลม & กาแล) crossed bargeboards extending past the roof peak
            float zOffset = position.z < 2f ? -1.15f : 1.15f;
            GameObject leftBarge = CreateBox("Panlom_Left", gableRoot.transform, new Vector3(-2.15f, 1.95f, zOffset), new Vector3(0.22f, 6.25f, 0.14f), mats.TeakWoodDark, false);
            leftBarge.transform.localRotation = Quaternion.Euler(0f, 0f, -49f);

            GameObject rightBarge = CreateBox("Panlom_Right", gableRoot.transform, new Vector3(2.15f, 1.95f, zOffset), new Vector3(0.22f, 6.25f, 0.14f), mats.TeakWoodDark, false);
            rightBarge.transform.localRotation = Quaternion.Euler(0f, 0f, 49f);

            // Gold-tipped crossed Kalae finials above the ridge peak
            GameObject kalaeL = CreateBox("Kalae_Finial_L", gableRoot.transform, new Vector3(0.38f, 4.10f, zOffset), new Vector3(0.14f, 1.35f, 0.16f), mats.GoldAccent, false);
            kalaeL.transform.localRotation = Quaternion.Euler(0f, 0f, -34f);

            GameObject kalaeR = CreateBox("Kalae_Finial_R", gableRoot.transform, new Vector3(-0.38f, 4.10f, zOffset), new Vector3(0.14f, 1.35f, 0.16f), mats.GoldAccent, false);
            kalaeR.transform.localRotation = Quaternion.Euler(0f, 0f, 34f);
        }

        private static void BuildStaircase(Transform parent, Vector3 topEdgeCenter, float height, float width, float run, int steps, ThaiHouseMaterialSet mats)
        {
            GameObject stairs = new GameObject("FrontStaircase");
            stairs.transform.SetParent(parent, false);

            float stepH = height / steps;
            float stepRun = run / steps;

            for (int i = 0; i < steps; i++)
            {
                float y = (i + 0.5f) * stepH;
                float z = topEdgeCenter.z - run + (i + 0.5f) * stepRun;
                CreateBox($"Step_{i + 1}", stairs.transform, new Vector3(topEdgeCenter.x, y, z), new Vector3(width, 0.10f, stepRun + 0.08f), mats.TeakWoodWarm);
            }

            // Sloped side stringers & handrails
            float diagLen = Mathf.Sqrt(height * height + run * run);
            float slopeAngle = Mathf.Atan2(height, run) * Mathf.Rad2Deg;
            float midY = height * 0.5f;
            float midZ = topEdgeCenter.z - run * 0.5f;

            for (int side = -1; side <= 1; side += 2)
            {
                float x = topEdgeCenter.x + side * (width * 0.5f + 0.06f);
                GameObject stringer = CreateBox($"StairStringer_{side}", stairs.transform, new Vector3(x, midY, midZ), new Vector3(0.12f, 0.24f, diagLen + 0.2f), mats.TeakWoodDark);
                stringer.transform.localRotation = Quaternion.Euler(-slopeAngle, 0f, 0f);

                GameObject handrail = CreateBox($"StairHandrail_{side}", stairs.transform, new Vector3(x, midY + 0.88f, midZ), new Vector3(0.10f, 0.10f, diagLen + 0.35f), mats.TeakWoodDark);
                handrail.transform.localRotation = Quaternion.Euler(-slopeAngle, 0f, 0f);

                // Bottom & mid newel posts
                CreateBox($"StairPost_Bot_{side}", stairs.transform, new Vector3(x, 0.52f, topEdgeCenter.z - run), new Vector3(0.14f, 1.04f, 0.14f), mats.TeakWoodDark);
                CreateBox($"StairPost_Mid_{side}", stairs.transform, new Vector3(x, midY + 0.44f, midZ), new Vector3(0.10f, 0.92f, 0.10f), mats.TeakWoodDark);
            }
        }

        private static void BuildRailingSegment(Transform parent, Vector3 start, Vector3 end, Material mat)
        {
            Vector3 diff = end - start;
            float len = diff.magnitude;
            Vector3 mid = (start + end) * 0.5f;
            Quaternion rot = Quaternion.LookRotation(diff.normalized, Vector3.up);

            GameObject railGroup = new GameObject("Railing");
            railGroup.transform.SetParent(parent, false);
            railGroup.transform.position = mid;
            railGroup.transform.rotation = rot;

            // Top & bottom rail
            CreateBox("TopRail", railGroup.transform, new Vector3(0f, 0.92f, 0f), new Vector3(0.11f, 0.09f, len), mat);
            CreateBox("BottomRail", railGroup.transform, new Vector3(0f, 0.18f, 0f), new Vector3(0.09f, 0.08f, len), mat);

            // Vertical balusters (ลูกกรง)
            int count = Mathf.Max(2, Mathf.RoundToInt(len / 0.28f));
            for (int i = 0; i <= count; i++)
            {
                float z = Mathf.Lerp(-len * 0.5f, len * 0.5f, i / (float)count);
                CreateBox($"Baluster_{i}", railGroup.transform, new Vector3(0f, 0.55f, z), new Vector3(0.06f, 0.76f, 0.06f), mat, false);
            }
        }

        private static void BuildWallWithWindow(
            Transform parent, Vector3 baseCenter, float width, float height, float thick,
            float winW, float winH, float sillH, float yRot, ThaiHouseMaterialSet mats)
        {
            GameObject wall = new GameObject("WallWithWindow");
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = baseCenter;
            wall.transform.localRotation = Quaternion.Euler(0f, yRot, 0f);

            float sideW = Mathf.Max(0.2f, (width - winW) * 0.5f);
            float topH = Mathf.Max(0.2f, height - sillH - winH);

            // Below window
            CreateBox("WallBottom", wall.transform, new Vector3(0f, sillH * 0.5f, 0f), new Vector3(width, sillH, thick), mats.TeakWallPanel);
            // Above window
            CreateBox("WallTop", wall.transform, new Vector3(0f, sillH + winH + topH * 0.5f, 0f), new Vector3(width, topH, thick), mats.TeakWallPanel);
            // Left & right of window
            CreateBox("WallLeft", wall.transform, new Vector3(-(winW * 0.5f + sideW * 0.5f), sillH + winH * 0.5f, 0f), new Vector3(sideW, winH, thick), mats.TeakWallPanel);
            CreateBox("WallRight", wall.transform, new Vector3(winW * 0.5f + sideW * 0.5f, sillH + winH * 0.5f, 0f), new Vector3(sideW, winH, thick), mats.TeakWallPanel);

            // Window frame & open Thai shutters (บานหน้าต่างไม้เปิดออก)
            float winMidY = sillH + winH * 0.5f;
            CreateBox("WinFrame_Top", wall.transform, new Vector3(0f, sillH + winH, 0f), new Vector3(winW + 0.18f, 0.10f, thick + 0.08f), mats.TeakWoodDark, false);
            CreateBox("WinFrame_Bot", wall.transform, new Vector3(0f, sillH, 0f), new Vector3(winW + 0.22f, 0.10f, thick + 0.12f), mats.TeakWoodDark, false);

            GameObject shutterL = CreateBox("Shutter_L", wall.transform, new Vector3(-winW * 0.5f - 0.18f, winMidY, thick * 0.5f + 0.18f), new Vector3(winW * 0.48f, winH - 0.06f, 0.06f), mats.TeakWoodDark, false);
            shutterL.transform.localRotation = Quaternion.Euler(0f, 38f, 0f);
            GameObject shutterR = CreateBox("Shutter_R", wall.transform, new Vector3(winW * 0.5f + 0.18f, winMidY, thick * 0.5f + 0.18f), new Vector3(winW * 0.48f, winH - 0.06f, 0.06f), mats.TeakWoodDark, false);
            shutterR.transform.localRotation = Quaternion.Euler(0f, -38f, 0f);
        }

        private static void BuildSideWallWithTwoWindows(Transform parent, Vector3 baseCenter, float length, float height, float thick, float yRot, ThaiHouseMaterialSet mats)
        {
            float halfLen = length * 0.5f;
            GameObject wallPair = new GameObject("SideWallPair");
            wallPair.transform.SetParent(parent, false);
            wallPair.transform.localPosition = baseCenter;
            wallPair.transform.localRotation = Quaternion.Euler(0f, yRot, 0f);

            BuildWallWithWindow(wallPair.transform, new Vector3(-halfLen * 0.5f, 0f, 0f), halfLen, height, thick, 1.15f, 1.25f, 0.95f, 0f, mats);
            BuildWallWithWindow(wallPair.transform, new Vector3(halfLen * 0.5f, 0f, 0f), halfLen, height, thick, 1.15f, 1.25f, 0.95f, 0f, mats);
        }

        private static void BuildThaiDaybed(Transform parent, Vector3 pos, ThaiHouseMaterialSet mats)
        {
            GameObject bed = new GameObject("ThaiDaybed_Krae");
            bed.transform.SetParent(parent, false);
            bed.transform.localPosition = pos;

            CreateBox("BedPlatform", bed.transform, new Vector3(0f, 0.52f, 0f), new Vector3(2.2f, 0.10f, 1.35f), mats.Bamboo);
            CreateBox("BedFrame", bed.transform, new Vector3(0f, 0.44f, 0f), new Vector3(2.26f, 0.12f, 1.40f), mats.TeakWoodDark);
            CreateBox("Leg1", bed.transform, new Vector3(-0.98f, 0.22f, -0.56f), new Vector3(0.10f, 0.44f, 0.10f), mats.TeakWoodDark);
            CreateBox("Leg2", bed.transform, new Vector3(0.98f, 0.22f, -0.56f), new Vector3(0.10f, 0.44f, 0.10f), mats.TeakWoodDark);
            CreateBox("Leg3", bed.transform, new Vector3(-0.98f, 0.22f, 0.56f), new Vector3(0.10f, 0.44f, 0.10f), mats.TeakWoodDark);
            CreateBox("Leg4", bed.transform, new Vector3(0.98f, 0.22f, 0.56f), new Vector3(0.10f, 0.44f, 0.10f), mats.TeakWoodDark);
        }

        private static void BuildHangingLantern(Transform parent, Vector3 pos, ThaiHouseMaterialSet mats, Color lightColor, float intensity, float range, bool withChain)
        {
            GameObject lantern = new GameObject("Lantern");
            lantern.transform.SetParent(parent, false);
            lantern.transform.localPosition = pos;

            if (withChain)
            {
                CreateCylinder("Cord", lantern.transform, new Vector3(0f, 0.28f, 0f), new Vector3(0.025f, 0.22f, 0.025f), mats.TeakWoodDark, false);
            }
            CreateCylinder("Cap", lantern.transform, new Vector3(0f, 0.12f, 0f), new Vector3(0.18f, 0.03f, 0.18f), mats.TeakWoodDark, false);
            CreateCylinder("GlowCore", lantern.transform, Vector3.zero, new Vector3(0.12f, 0.11f, 0.12f), mats.LanternGlow, false);

            GameObject lightObj = new GameObject("PointLight");
            lightObj.transform.SetParent(lantern.transform, false);
            lightObj.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            Light light = lightObj.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = lightColor;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.Soft;
        }

        private static void BuildCourtyardProps(Transform parent, ThaiHouseMaterialSet mats, Mesh spiritRoofMesh, ThaiHouseMapConfig config)
        {
            GameObject props = new GameObject("CourtyardProps");
            props.transform.SetParent(parent, false);

            // 1. Traditional Thai Spirit House (ศาลพระภูมิ) in front-right yard
            BuildSpiritHouse(props.transform, new Vector3(7.2f, 0f, -6.5f), spiritRoofMesh, mats, config.lightingPreset);

            // 2. Stepping Stones leading from front stairs outward along the dirt path (-Z)
            GameObject stonesGroup = new GameObject("SteppingStones");
            stonesGroup.transform.SetParent(props.transform, false);
            for (int i = 0; i < 11; i++)
            {
                float z = -7.6f - i * 1.45f;
                float x = Mathf.Sin(z * 0.16f) * 1.4f + ((i % 2 == 0) ? -0.22f : 0.22f);
                float y = ThaiHouseMeshFactory.SampleGroundHeight(x, z, config.clearingRadius, config.seed);
                GameObject stone = CreateCylinder($"SteppingStone_{i}", stonesGroup.transform, new Vector3(x, y + 0.02f, z), new Vector3(0.68f, 0.04f, 0.52f), mats.Stone, false);
                stone.transform.localRotation = Quaternion.Euler(0f, i * 37f, 0f);
            }

            // 3. Partial Bamboo Fence (รั้วไม้ไผ่) framing the yard perimeter with front opening
            GameObject fenceGroup = new GameObject("BambooFence");
            fenceGroup.transform.SetParent(props.transform, false);

            float fenceRadius = Mathf.Min(config.clearingRadius - 1.5f, 12.8f);
            int fenceSegments = 22;
            for (int i = 0; i < fenceSegments; i++)
            {
                float a0 = (i / (float)fenceSegments) * Mathf.PI * 2f;
                float a1 = ((i + 1) / (float)fenceSegments) * Mathf.PI * 2f;
                float midA = (a0 + a1) * 0.5f;

                // Leave wide opening at the front (-Z, angle ~ 270 deg / -PI/2)
                Vector2 dir = new Vector2(Mathf.Cos(midA), Mathf.Sin(midA));
                if (dir.y < -0.78f && Mathf.Abs(dir.x) < 0.62f)
                    continue;

                Vector3 p0 = new Vector3(Mathf.Cos(a0) * fenceRadius, 0f, Mathf.Sin(a0) * fenceRadius);
                Vector3 p1 = new Vector3(Mathf.Cos(a1) * fenceRadius, 0f, Mathf.Sin(a1) * fenceRadius);
                p0.y = ThaiHouseMeshFactory.SampleGroundHeight(p0.x, p0.z, config.clearingRadius, config.seed);
                p1.y = ThaiHouseMeshFactory.SampleGroundHeight(p1.x, p1.z, config.clearingRadius, config.seed);

                BuildBambooFencePanel(fenceGroup.transform, p0, p1, mats.Bamboo, mats.TeakWoodDark);
            }
        }

        private static void BuildSpiritHouse(Transform parent, Vector3 pos, Mesh spiritRoofMesh, ThaiHouseMaterialSet mats, MapLightingPreset preset)
        {
            GameObject shrine = new GameObject("ThaiSpiritHouse_SanPhraPhum");
            shrine.transform.SetParent(parent, false);
            shrine.transform.localPosition = pos;
            shrine.transform.localRotation = Quaternion.Euler(0f, -35f, 0f);

            // Base pedestal & pillar
            CreateBox("ShrineBase", shrine.transform, new Vector3(0f, 0.14f, 0f), new Vector3(0.95f, 0.28f, 0.95f), mats.Stone);
            CreateCylinder("ShrinePillar", shrine.transform, new Vector3(0f, 0.90f, 0f), new Vector3(0.22f, 0.68f, 0.22f), mats.Stone);

            // Shrine platform
            CreateBox("ShrinePlatform", shrine.transform, new Vector3(0f, 1.58f, 0f), new Vector3(1.05f, 0.10f, 1.15f), mats.SpiritHouseWood);

            // Tiny shrine walls & pillars
            CreateBox("ShrineBack", shrine.transform, new Vector3(0f, 1.92f, 0.28f), new Vector3(0.68f, 0.60f, 0.08f), mats.SpiritHouseWood);
            CreateBox("ShrineSideL", shrine.transform, new Vector3(-0.32f, 1.92f, 0.02f), new Vector3(0.08f, 0.60f, 0.56f), mats.SpiritHouseWood);
            CreateBox("ShrineSideR", shrine.transform, new Vector3(0.32f, 1.92f, 0.02f), new Vector3(0.08f, 0.60f, 0.56f), mats.SpiritHouseWood);

            // Miniature Thai roof + gold spire
            GameObject roof = CreateMeshObject("ShrineRoof", shrine.transform, spiritRoofMesh, mats.RoofTerracotta, true);
            roof.transform.localPosition = new Vector3(0f, 2.22f, 0.02f);
            CreateCylinder("GoldSpire", shrine.transform, new Vector3(0f, 2.92f, 0.02f), new Vector3(0.06f, 0.24f, 0.06f), mats.GoldAccent, false);

            // Warm candle glow inside shrine
            float intensity = preset == MapLightingPreset.NightUntil5AM ? 3.5f : 1.0f;
            BuildHangingLantern(shrine.transform, new Vector3(0f, 1.72f, -0.18f), mats, new Color(1.0f, 0.55f, 0.18f), intensity, 6.5f, false);
        }

        private static void BuildBambooFencePanel(Transform parent, Vector3 p0, Vector3 p1, Material bambooMat, Material postMat)
        {
            Vector3 diff = p1 - p0;
            float len = diff.magnitude;
            Vector3 mid = (p0 + p1) * 0.5f;
            Quaternion rot = Quaternion.LookRotation(diff.normalized, Vector3.up);

            GameObject seg = new GameObject("FenceSegment");
            seg.transform.SetParent(parent, false);
            seg.transform.position = mid;
            seg.transform.rotation = rot;

            // Horizontal bamboo rails
            CreateBox("RailTop", seg.transform, new Vector3(0f, 0.95f, 0f), new Vector3(0.07f, 0.07f, len), bambooMat, true);
            CreateBox("RailMid", seg.transform, new Vector3(0f, 0.52f, 0f), new Vector3(0.07f, 0.07f, len), bambooMat, false);

            // Corner post
            CreateCylinder("Post", seg.transform, new Vector3(0f, 0.62f, -len * 0.5f), new Vector3(0.10f, 0.62f, 0.10f), postMat, false);

            // Vertical bamboo pickets
            int pickets = Mathf.Max(3, Mathf.RoundToInt(len / 0.38f));
            for (int i = 1; i < pickets; i++)
            {
                float z = Mathf.Lerp(-len * 0.5f, len * 0.5f, i / (float)pickets);
                CreateCylinder($"Picket_{i}", seg.transform, new Vector3(0f, 0.56f, z), new Vector3(0.055f, 0.56f, 0.055f), bambooMat, false);
            }
        }

        private static void BuildSurroundingForest(
            Transform parent,
            ThaiHouseMaterialSet mats,
            Mesh trunkMesh,
            Mesh[] foliageMeshes,
            Mesh bananaLeafMesh,
            ThaiHouseMapConfig config)
        {
            GameObject forest = new GameObject("SurroundingForest");
            forest.transform.SetParent(parent, false);

            var rng = new System.Random(config.seed);
            float maxRadius = config.mapSize * 0.47f;
            Material[] foliageMats = { mats.FoliageDark, mats.FoliageMid, mats.FoliageLight };

            // 1. Main Surrounding Forest Trees (ring from clearingRadius to map edge)
            GameObject treesGroup = new GameObject("ForestTrees");
            treesGroup.transform.SetParent(forest.transform, false);

            int placed = 0;
            int attempts = 0;
            while (placed < config.forestTreeCount && attempts < config.forestTreeCount * 10)
            {
                attempts++;
                float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
                // Bias distribution slightly denser near the clearing ring so it frames the house richly
                float u = (float)rng.NextDouble();
                float radius = Mathf.Lerp(config.clearingRadius + 1.2f, maxRadius, Mathf.Pow(u, 0.72f));

                float x = Mathf.Cos(angle) * radius;
                float z = Mathf.Sin(angle) * radius;

                // Keep front dirt path clear
                float pathWiggle = Mathf.Sin(z * 0.16f) * 1.4f;
                if (z < -4f && Mathf.Abs(x - pathWiggle) < 3.4f)
                    continue;

                float y = ThaiHouseMeshFactory.SampleGroundHeight(x, z, config.clearingRadius, config.seed);
                BuildForestTree(treesGroup.transform, new Vector3(x, y - 0.15f, z), trunkMesh, foliageMeshes, mats.TreeBark, foliageMats, rng, placed);
                placed++;
            }

            // 2. Iconic Tropical Banana Trees (ต้นกล้วย) near the courtyard perimeter
            GameObject bananaGroup = new GameObject("BananaTrees");
            bananaGroup.transform.SetParent(forest.transform, false);

            for (int i = 0; i < config.bananaTreeCount; i++)
            {
                float angle = (i / (float)Mathf.Max(1, config.bananaTreeCount)) * Mathf.PI * 2f + (float)(rng.NextDouble() * 0.35 - 0.175);
                float radius = config.clearingRadius + (float)(rng.NextDouble() * 5.5 - 1.5);
                float x = Mathf.Cos(angle) * radius;
                float z = Mathf.Sin(angle) * radius;

                // Keep front walkway clear
                if (z < -6f && Mathf.Abs(x) < 4.5f) continue;

                float y = ThaiHouseMeshFactory.SampleGroundHeight(x, z, config.clearingRadius, config.seed);
                BuildBananaTree(bananaGroup.transform, new Vector3(x, y - 0.05f, z), bananaLeafMesh, mats.Bamboo, mats.BananaLeaf, rng, i);
            }

            // 3. Bamboo Clumps (กอไผ่) framing the sides and back of the house
            GameObject bambooGroup = new GameObject("BambooClumps");
            bambooGroup.transform.SetParent(forest.transform, false);

            for (int i = 0; i < config.bambooClumpCount; i++)
            {
                // Favor back & side arcs (angles from -20° to 200°)
                float angle = Mathf.Lerp(-0.35f, Mathf.PI + 0.35f, (i + 0.5f) / Mathf.Max(1, config.bambooClumpCount))
                            + (float)(rng.NextDouble() * 0.25 - 0.125);
                float radius = config.clearingRadius + (float)(rng.NextDouble() * 8.0 + 0.5);
                float x = Mathf.Cos(angle) * radius;
                float z = Mathf.Sin(angle) * radius;
                float y = ThaiHouseMeshFactory.SampleGroundHeight(x, z, config.clearingRadius, config.seed);

                BuildBambooClump(bambooGroup.transform, new Vector3(x, y - 0.05f, z), foliageMeshes[0], mats.Bamboo, mats.FoliageLight, rng, i);
            }

            // 4. Bushes & Rocks scattered around the tree line
            GameObject detailsGroup = new GameObject("Bushes_And_Rocks");
            detailsGroup.transform.SetParent(forest.transform, false);

            for (int i = 0; i < config.bushAndRockCount; i++)
            {
                float angle = (float)(rng.NextDouble() * Math.PI * 2.0);
                float radius = Mathf.Lerp(config.clearingRadius - 1.0f, maxRadius * 0.85f, (float)rng.NextDouble());
                float x = Mathf.Cos(angle) * radius;
                float z = Mathf.Sin(angle) * radius;

                float pathWiggle = Mathf.Sin(z * 0.16f) * 1.4f;
                if (z < -4f && Mathf.Abs(x - pathWiggle) < 2.6f) continue;

                float y = ThaiHouseMeshFactory.SampleGroundHeight(x, z, config.clearingRadius, config.seed);
                bool isRock = rng.NextDouble() < 0.28;

                Mesh m = foliageMeshes[rng.Next(foliageMeshes.Length)];
                Material mat = isRock ? mats.Stone : foliageMats[rng.Next(foliageMats.Length)];
                GameObject obj = CreateMeshObject(isRock ? $"Rock_{i}" : $"Bush_{i}", detailsGroup.transform, m, mat, isRock);

                float s = isRock ? (float)(0.55 + rng.NextDouble() * 1.1) : (float)(0.85 + rng.NextDouble() * 1.45);
                obj.transform.localPosition = new Vector3(x, y + (isRock ? s * 0.18f : s * 0.35f), z);
                obj.transform.localScale = new Vector3(s * 1.15f, s * (isRock ? 0.58f : 0.78f), s);
                obj.transform.localRotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
            }
        }

        private static void BuildForestTree(
            Transform parent, Vector3 pos, Mesh trunkMesh, Mesh[] foliageMeshes,
            Material barkMat, Material[] foliageMats, System.Random rng, int index)
        {
            GameObject tree = new GameObject($"Tree_{index}");
            tree.transform.SetParent(parent, false);
            tree.transform.localPosition = pos;
            tree.transform.localRotation = Quaternion.Euler(
                (float)(rng.NextDouble() * 5.0 - 2.5),
                (float)(rng.NextDouble() * 360.0),
                (float)(rng.NextDouble() * 5.0 - 2.5));
            tree.isStatic = true;

            float trunkHeight = (float)(4.6 + rng.NextDouble() * 5.4);
            float trunkThickness = (float)(0.85 + rng.NextDouble() * 0.95);

            // Trunk
            GameObject trunk = CreateMeshObject("Trunk", tree.transform, trunkMesh, barkMat, false);
            trunk.transform.localScale = new Vector3(trunkThickness, trunkHeight, trunkThickness);

            // Clean capsule collider on trunk for smooth player collision
            var col = tree.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, trunkHeight * 0.45f, 0f);
            col.radius = 0.28f * trunkThickness;
            col.height = trunkHeight * 0.9f;

            // Layered organic tropical canopy (3 to 5 overlapping foliage clusters)
            int clusterCount = 3 + rng.Next(3);
            Material canopyMat = foliageMats[rng.Next(foliageMats.Length)];
            float baseCanopyR = (float)(2.4 + rng.NextDouble() * 2.0) * (trunkHeight / 6.5f);

            for (int c = 0; c < clusterCount; c++)
            {
                Mesh clusterMesh = foliageMeshes[rng.Next(foliageMeshes.Length)];
                GameObject crown = CreateMeshObject($"Canopy_{c}", tree.transform, clusterMesh, canopyMat, false);

                float offX = c == 0 ? 0f : (float)(rng.NextDouble() * 2.4 - 1.2) * (baseCanopyR * 0.45f);
                float offZ = c == 0 ? 0f : (float)(rng.NextDouble() * 2.4 - 1.2) * (baseCanopyR * 0.45f);
                float offY = trunkHeight + (c == 0 ? baseCanopyR * 0.35f : (float)(rng.NextDouble() * 1.4 - 0.5));
                float scale = baseCanopyR * (c == 0 ? 1.05f : (float)(0.68 + rng.NextDouble() * 0.35));

                crown.transform.localPosition = new Vector3(offX, offY, offZ);
                crown.transform.localScale = new Vector3(scale * 1.15f, scale * 0.85f, scale * 1.15f);
                crown.transform.localRotation = Quaternion.Euler(0f, (float)(rng.NextDouble() * 360.0), 0f);
            }
        }

        private static void BuildBananaTree(Transform parent, Vector3 pos, Mesh leafMesh, Material stemMat, Material leafMat, System.Random rng, int index)
        {
            GameObject banana = new GameObject($"BananaTree_{index}");
            banana.transform.SetParent(parent, false);
            banana.transform.localPosition = pos;
            banana.isStatic = true;

            float height = (float)(2.3 + rng.NextDouble() * 1.3);
            CreateCylinder("Stem", banana.transform, new Vector3(0f, height * 0.5f, 0f), new Vector3(0.24f, height * 0.5f, 0.24f), stemMat, true);

            int leafCount = 6 + rng.Next(3);
            for (int i = 0; i < leafCount; i++)
            {
                float yaw = (i / (float)leafCount) * 360f + (float)(rng.NextDouble() * 22.0 - 11.0);
                float pitch = (float)(-12.0 + rng.NextDouble() * 26.0);
                GameObject leaf = CreateMeshObject($"Leaf_{i}", banana.transform, leafMesh, leafMat, false);
                leaf.transform.localPosition = new Vector3(0f, height - 0.12f, 0f);
                leaf.transform.localRotation = Quaternion.Euler(pitch, yaw, 0f);
                float s = (float)(0.85 + rng.NextDouble() * 0.35);
                leaf.transform.localScale = new Vector3(s, s, s);
            }
        }

        private static void BuildBambooClump(Transform parent, Vector3 pos, Mesh leafClusterMesh, Material bambooMat, Material leafMat, System.Random rng, int index)
        {
            GameObject clump = new GameObject($"BambooClump_{index}");
            clump.transform.SetParent(parent, false);
            clump.transform.localPosition = pos;
            clump.isStatic = true;

            int stalks = 6 + rng.Next(5);
            for (int i = 0; i < stalks; i++)
            {
                float r = (float)(rng.NextDouble() * 0.95);
                float a = (float)(rng.NextDouble() * Math.PI * 2.0);
                float h = (float)(5.5 + rng.NextDouble() * 4.5);
                float leanX = (float)(rng.NextDouble() * 14.0 - 7.0);
                float leanZ = (float)(rng.NextDouble() * 14.0 - 7.0);

                GameObject stalkRoot = new GameObject($"Stalk_{i}");
                stalkRoot.transform.SetParent(clump.transform, false);
                stalkRoot.transform.localPosition = new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
                stalkRoot.transform.localRotation = Quaternion.Euler(leanX, 0f, leanZ);

                CreateCylinder("Culm", stalkRoot.transform, new Vector3(0f, h * 0.5f, 0f), new Vector3(0.09f, h * 0.5f, 0.09f), bambooMat, false);

                // Feathery bamboo leaf tuft near top
                GameObject tuft = CreateMeshObject("LeafTuft", stalkRoot.transform, leafClusterMesh, leafMat, false);
                tuft.transform.localPosition = new Vector3(0f, h * 0.92f, 0f);
                tuft.transform.localScale = new Vector3(1.1f, 0.65f, 1.1f);
            }

            var col = clump.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 2.5f, 0f);
            col.radius = 0.85f;
            col.height = 5.0f;
        }

        private static void BuildLightingAndCamera(Transform parent, ThaiHouseMapConfig config)
        {
            bool isNight = config.lightingPreset == MapLightingPreset.NightUntil5AM;

            // Directional Light (Moonlight or Golden Sun)
            GameObject dirLightObj = new GameObject(isNight ? "Moonlight_Directional" : "Sunlight_Directional");
            dirLightObj.transform.SetParent(parent, false);
            Light dirLight = dirLightObj.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.shadows = LightShadows.Soft;

            if (isNight)
            {
                dirLightObj.transform.rotation = Quaternion.Euler(34f, -142f, 0f);
                dirLight.color = new Color(0.55f, 0.68f, 0.95f);
                dirLight.intensity = 0.42f;

                RenderSettings.skybox = null;
                RenderSettings.reflectionIntensity = 0.08f;

                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.07f, 0.10f, 0.18f);
                RenderSettings.ambientEquatorColor = new Color(0.05f, 0.07f, 0.11f);
                RenderSettings.ambientGroundColor = new Color(0.02f, 0.03f, 0.03f);

                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = new Color(0.03f, 0.05f, 0.09f);
                RenderSettings.fogDensity = 0.024f;
                DynamicGI.UpdateEnvironment();
            }
            else
            {
                dirLightObj.transform.rotation = Quaternion.Euler(28f, -38f, 0f);
                dirLight.color = new Color(1.0f, 0.88f, 0.72f);
                dirLight.intensity = 1.65f;

                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(0.48f, 0.62f, 0.78f);
                RenderSettings.ambientEquatorColor = new Color(0.38f, 0.42f, 0.34f);
                RenderSettings.ambientGroundColor = new Color(0.16f, 0.14f, 0.10f);

                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogColor = new Color(0.58f, 0.66f, 0.62f);
                RenderSettings.fogDensity = 0.0085f;
            }

            RenderSettings.sun = dirLight;

            // Global Post-Processing Volume (reuses project URP profile if available)
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");
            if (profile != null)
            {
                GameObject volObj = new GameObject("GlobalVolume");
                volObj.transform.SetParent(parent, false);
                var vol = volObj.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }

            // Establishing Main Camera (only add if none exists in the scene)
            if (Camera.main == null)
            {
                GameObject camObj = new GameObject("Main Camera");
                camObj.tag = "MainCamera";
                camObj.transform.position = new Vector3(-11.5f, 5.2f, -15.5f);
                camObj.transform.LookAt(new Vector3(0f, 3.2f, 0.5f));

                Camera cam = camObj.AddComponent<Camera>();
                cam.fieldOfView = 55f;
                cam.farClipPlane = 260f;
                if (isNight)
                {
                    cam.clearFlags = CameraClearFlags.SolidColor;
                    cam.backgroundColor = new Color(0.02f, 0.04f, 0.08f);
                }

                var urpCam = camObj.AddComponent<UniversalAdditionalCameraData>();
                urpCam.renderPostProcessing = true;

                camObj.AddComponent<AudioListener>();
            }
        }

        // --- Geometry Helpers ---

        private static GameObject CreateBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, bool withCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.isStatic = true;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!withCollider)
            {
                UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            }
            return go;
        }

        private static GameObject CreateCylinder(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, bool withCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            go.isStatic = true;
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            if (!withCollider)
            {
                UnityEngine.Object.DestroyImmediate(go.GetComponent<Collider>());
            }
            return go;
        }

        private static GameObject CreateMeshObject(string name, Transform parent, Mesh mesh, Material mat, bool withMeshCollider)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.isStatic = true;
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            if (withMeshCollider)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
            }
            return go;
        }
    }
}
