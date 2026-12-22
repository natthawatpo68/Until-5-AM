using System.IO;
using Until5AM.Combat;
using Until5AM.Player;
using Until5AM.UI;
using Until5AM.Weapons;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Until5AM.Editor.Weapons
{
    /// <summary>
    /// Generates the procedural 3D 9mm Pistol model (meshes, URP materials, FPS hands, prefab),
    /// FPS Player prefab (with pistol equipped in WeaponHolder), and sets up a playable scene
    /// with pickupable guns and shooting targets.
    /// </summary>
    [InitializeOnLoad]
    public static class PistolAndPlayerSetupEditor
    {
        private const string MeshFolder = "Assets/Meshes/Weapons";
        private const string MaterialFolder = "Assets/Materials/Weapons";
        private const string WeaponPrefabFolder = "Assets/Prefabs/Weapons";
        private const string PlayerPrefabFolder = "Assets/Prefabs/Player";

        private const string PistolPrefabPath = WeaponPrefabFolder + "/Pistol_9mm.prefab";
        private const string RevolverPrefabPath = WeaponPrefabFolder + "/Revolver_44.prefab";
        private const string ShotgunPrefabPath = WeaponPrefabFolder + "/Shotgun_12G.prefab";
        private const string PlayerPrefabPath = PlayerPrefabFolder + "/Player_FPS.prefab";
        private const string RevolverFbxPath = "Assets/Meshes/Weapons/revolver/source/revolver.fbx";
        private const string RevolverTexFolder = "Assets/Meshes/Weapons/revolver/textures";
        private const string ShotgunFbxPath = "Assets/Meshes/Weapons/shotgun-test/source/shotgun.fbx";
        private const string ShotgunTexFolder = "Assets/Meshes/Weapons/shotgun-test/textures";
        private const string FpsArmsFbxPath = "Assets/Meshes/Weapons/free-gameready-fps-female-arms/source/[FPS Female Arms].fbx";
        private const string FpsArmsTexPath = "Assets/Meshes/Weapons/free-gameready-fps-female-arms/textures/[FPS_Female_Arms]_[FPS_Female_Arms]_Materi.png";
        private const string AutoSetupSessionKey = "Until5AM_AutoSetupHealthAndCrouch_v9";

        static PistolAndPlayerSetupEditor()
        {
            EditorApplication.delayCall += TryRunOneTimeAutoSetup;
        }

        private static void TryRunOneTimeAutoSetup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;

            if (SessionState.GetBool(AutoSetupSessionKey, false))
                return;

            GameObject existingRevolver = AssetDatabase.LoadAssetAtPath<GameObject>(RevolverPrefabPath);
            GameObject existingShotgun = AssetDatabase.LoadAssetAtPath<GameObject>(ShotgunPrefabPath);
            GameObject existingPlayer = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefabPath);
            bool hasRevolverPrefab = existingRevolver != null;
            bool hasShotgunPrefab = existingShotgun != null && existingShotgun.GetComponentInChildren<ShotgunFpsArmsAnimator>(true) != null;
            bool hasPlayerPrefab = existingPlayer != null;
            bool playerIsUnarmed = hasPlayerPrefab && existingPlayer.GetComponent<UnarmedArmsController>() != null;
            bool revolverHasSkinnedFpsArms = hasRevolverPrefab && existingRevolver.GetComponentInChildren<RevolverFpsArmsAnimator>(true) != null;
            bool playerHasSkinnedUnarmedArms = hasPlayerPrefab && FindChildRecursive(existingPlayer.transform, "FPS_Female_Arms_Model") != null;
            bool sceneHasShotgunPickup = GameObject.Find("Shotgun_12G_Pickup") != null;
            bool shotgunHasCustomShellAudio = false;
            if (hasShotgunPrefab)
            {
                ShotgunWeapon sgComp = existingShotgun.GetComponent<ShotgunWeapon>();
                if (sgComp != null)
                {
                    SerializedObject sgCheck = new SerializedObject(sgComp);
                    shotgunHasCustomShellAudio = sgCheck.FindProperty("shellInsertClip").objectReferenceValue != null;
                }
            }
            bool revolverHasCustomShellAudio = false;
            if (hasRevolverPrefab)
            {
                RevolverWeapon revComp = existingRevolver.GetComponent<RevolverWeapon>();
                if (revComp != null)
                {
                    SerializedObject revCheck = new SerializedObject(revComp);
                    revolverHasCustomShellAudio = revCheck.FindProperty("shellInsertClip").objectReferenceValue != null;
                }
            }

            bool revolverHasGlowDisc = hasRevolverPrefab && FindChildRecursive(existingRevolver.transform, "GlowDisc") != null;
            bool shotgunHasGlowDisc = hasShotgunPrefab && FindChildRecursive(existingShotgun.transform, "GlowDisc") != null;
            bool playerHasHealth = hasPlayerPrefab && existingPlayer.GetComponent<PlayerHealth>() != null;

            if (hasRevolverPrefab && hasShotgunPrefab && playerIsUnarmed && revolverHasSkinnedFpsArms && playerHasSkinnedUnarmedArms && sceneHasShotgunPickup && shotgunHasCustomShellAudio && revolverHasCustomShellAudio && !revolverHasGlowDisc && !shotgunHasGlowDisc && playerHasHealth)
                return;

            SessionState.SetBool(AutoSetupSessionKey, true);

            // If scene & player are already set up, upgrade missing prefabs & patch in-place
            // without overwriting any custom grip poses the user saved on Revolver_44.prefab / Shotgun_12G.prefab.
            if (hasRevolverPrefab && playerIsUnarmed)
            {
                if (!revolverHasSkinnedFpsArms)
                {
                    CreateOrUpdateRevolverPrefab();
                }
                else
                {
                    if (!revolverHasCustomShellAudio)
                    {
                        WireRevolverShellInsertClipInPrefab(RevolverPrefabPath);
                    }
                    if (revolverHasGlowDisc)
                    {
                        RemoveGlowDiscFromPrefab(RevolverPrefabPath);
                    }
                }
                if (!playerHasSkinnedUnarmedArms)
                {
                    CreateOrUpdatePlayerPrefab();
                }
                else if (!playerHasHealth)
                {
                    EnsurePlayerHealthInPrefab(PlayerPrefabPath);
                }

                EnsurePlayerHealthInActiveScene();

                GameObject shotgunPrefab = hasShotgunPrefab ? existingShotgun : CreateOrUpdateShotgunPrefab();
                if (shotgunPrefab != null)
                {
                    if (!shotgunHasCustomShellAudio)
                    {
                        WireShotgunAudioClipsInPrefab(ShotgunPrefabPath);
                    }
                    if (shotgunHasGlowDisc)
                    {
                        RemoveGlowDiscFromPrefab(ShotgunPrefabPath);
                    }
                    // Reload prefab asset after in-place saves so references are never stale
                    shotgunPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShotgunPrefabPath);
                }
                if (shotgunPrefab != null && !sceneHasShotgunPickup)
                {
                    PlaceShotgunPickupBesideRevolverInActiveScene(shotgunPrefab);
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                Debug.Log("[Until 5 AM] Updated PlayerHealth, Crouch HUD, and weapon prefabs.");
                return;
            }

            Scene activeScene = SceneManager.GetActiveScene();
            bool wasSceneDirty = activeScene.isDirty;

            SetupPlayerAndPistolInCurrentScene();

            if (!wasSceneDirty && activeScene.IsValid() && !string.IsNullOrEmpty(activeScene.path))
            {
                EditorSceneManager.SaveScene(activeScene);
            }
        }

        [MenuItem("Tools/Until 5 AM/Setup Unarmed FPS Player & Revolver in Current Scene", false, 30)]
        public static void SetupPlayerAndPistolInCurrentScene()
        {
            GameObject pistolPrefab = CreateOrUpdatePistolPrefab();
            GameObject revolverPrefab = CreateOrUpdateRevolverPrefab();
            GameObject shotgunPrefab = CreateOrUpdateShotgunPrefab();
            GameObject playerPrefab = CreateOrUpdatePlayerPrefab();

            Scene activeScene = SceneManager.GetActiveScene();
            bool isThaiHouseScene = GameObject.Find("ThaiHouseMap_Root") != null;

            // Ensure there is a ground collider if this is an empty/SampleScene
            if (!isThaiHouseScene && !SceneHasGroundCollider())
            {
                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.name = "TestGround";
                floor.transform.position = Vector3.zero;
                floor.transform.localScale = new Vector3(5f, 1f, 5f);
                Material groundMat = CreateUrpLitMaterial("M_TestGround", new Color(0.28f, 0.30f, 0.27f), 0.12f, 0f);
                floor.GetComponent<MeshRenderer>().sharedMaterial = groundMat;
                Undo.RegisterCreatedObjectUndo(floor, "Create Test Ground");
            }

            // Capture sky/clear settings from standalone camera (e.g. night sky in ThaiHouseMap) before disabling it
            bool preservedClearFlags = TryCaptureStandaloneCameraClearSettings(out CameraClearFlags sceneClearFlags, out Color sceneBgColor);
            if (!preservedClearFlags && GameObject.Find("Moonlight_Directional") != null)
            {
                preservedClearFlags = true;
                sceneClearFlags = CameraClearFlags.SolidColor;
                sceneBgColor = new Color(0.02f, 0.04f, 0.08f);
            }

            // Disable any existing standalone Main Camera so Player_FPS camera takes over cleanly
            DisableStandaloneMainCameras();

            // Replace or create Player_FPS
            GameObject existingPlayer = GameObject.Find("Player_FPS");
            if (existingPlayer != null)
            {
                Undo.DestroyObjectImmediate(existingPlayer);
            }

            Vector3 playerPos = isThaiHouseScene ? new Vector3(0f, 0f, -11.0f) : new Vector3(0f, 0f, -4.5f);
            playerPos.y = SampleSurfaceY(playerPos.x, playerPos.z, 0f) + 0.05f;

            GameObject playerInstance = (GameObject)PrefabUtility.InstantiatePrefab(playerPrefab);
            playerInstance.name = "Player_FPS";
            playerInstance.transform.position = playerPos;
            playerInstance.transform.rotation = Quaternion.identity; // Faces +Z
            if (preservedClearFlags)
            {
                Camera playerCam = playerInstance.GetComponentInChildren<Camera>(true);
                if (playerCam != null)
                {
                    playerCam.clearFlags = sceneClearFlags;
                    playerCam.backgroundColor = sceneBgColor;
                }
            }
            Undo.RegisterCreatedObjectUndo(playerInstance, "Spawn Player_FPS");

            // Create / refresh weapon & targets group
            GameObject existingGroup = GameObject.Find("WeaponShowcase_Root");
            if (existingGroup != null)
            {
                Undo.DestroyObjectImmediate(existingGroup);
            }

            GameObject showcaseRoot = new GameObject("WeaponShowcase_Root");
            Undo.RegisterCreatedObjectUndo(showcaseRoot, "Create Weapon Showcase");

            Material crateMat = CreateUrpLitMaterial("M_WeaponCrateWood", new Color(0.42f, 0.27f, 0.15f), 0.2f, 0f);

            // Spawn pickupable Revolver right in front of the player on a wooden crate
            Vector3 frontCratePos = isThaiHouseScene ? new Vector3(1.15f, 0f, -8.2f) : new Vector3(0f, 0f, -1.6f);
            frontCratePos.y = SampleSurfaceY(frontCratePos.x, frontCratePos.z, 0f);
            CreateWoodenPedestal(showcaseRoot.transform, "WeaponCrate_Front", frontCratePos, crateMat);

            GameObject mainWeaponPrefab = revolverPrefab != null ? revolverPrefab : pistolPrefab;
            string mainWeaponName = revolverPrefab != null ? "Revolver_44_Pickup" : "Pistol_9mm_Pickup";

            SpawnPistolInstance(
                mainWeaponPrefab,
                showcaseRoot.transform,
                mainWeaponName,
                frontCratePos + new Vector3(0f, 0.96f, 0f),
                Quaternion.Euler(0f, -35f, 0f));

            // Spawn pickupable 12-Gauge Shotgun on a wooden crate right beside the Revolver
            if (shotgunPrefab != null)
            {
                Vector3 sgCratePos = isThaiHouseScene ? new Vector3(-1.15f, 0f, -8.2f) : new Vector3(1.35f, 0f, -1.6f);
                sgCratePos.y = SampleSurfaceY(sgCratePos.x, sgCratePos.z, 0f);
                CreateWoodenPedestal(showcaseRoot.transform, "WeaponCrate_Shotgun", sgCratePos, crateMat);
                SpawnPistolInstance(
                    shotgunPrefab,
                    showcaseRoot.transform,
                    "Shotgun_12G_Pickup",
                    sgCratePos + new Vector3(0f, 1.00f, 0f),
                    Quaternion.Euler(0f, 35f, 0f));
            }

            // If Thai House Map is loaded, place spare Pistol on the interior wooden table
            if (isThaiHouseScene)
            {
                SpawnPistolInstance(
                    pistolPrefab,
                    showcaseRoot.transform,
                    "Pistol_9mm_HouseTable",
                    new Vector3(0.32f, 3.16f, 2.2f),
                    Quaternion.Euler(0f, 25f, 0f));

                // Place 3 shootable practice targets in the front courtyard
                CreateShootingTarget(showcaseRoot.transform, "ShootTarget_1", new Vector3(-3.3f, 0f, -6.2f));
                CreateShootingTarget(showcaseRoot.transform, "ShootTarget_2", new Vector3(3.6f, 0f, -6.6f));
                CreateShootingTarget(showcaseRoot.transform, "ShootTarget_3", new Vector3(-4.8f, 0f, -9.2f));
            }
            else
            {
                CreateShootingTarget(showcaseRoot.transform, "ShootTarget_1", new Vector3(-2.6f, 0f, 4.5f));
                CreateShootingTarget(showcaseRoot.transform, "ShootTarget_2", new Vector3(0f, 0f, 5.5f));
                CreateShootingTarget(showcaseRoot.transform, "ShootTarget_3", new Vector3(2.6f, 0f, 4.5f));
            }

            Selection.activeGameObject = playerInstance;
            EditorSceneManager.MarkSceneDirty(activeScene);

            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.LookAt(frontCratePos + Vector3.up * 1.0f, Quaternion.Euler(22f, 20f, 0f), 7f);
            }

            Debug.Log("[Until 5 AM] Setup complete! Player_FPS starts unarmed with FPS arms — walk to Revolver_44_Pickup and press [E] to pick up ([LMB] Shoot, [RMB] Aim, [R] Shell-by-shell Reload, [G] Drop).");
        }

        [MenuItem("Tools/Until 5 AM/Spawn Pickupable Shotgun in Scene", false, 31)]
        public static void SpawnShotgunInCurrentScene()
        {
            GameObject shotgunPrefab = CreateOrUpdateShotgunPrefab();
            if (shotgunPrefab == null)
            {
                Debug.LogWarning("[Until 5 AM] Could not find shotgun.fbx at " + ShotgunFbxPath);
                return;
            }

            Vector3 spawnPos = Vector3.up * 1.0f;
            if (SceneView.lastActiveSceneView != null)
            {
                spawnPos = SceneView.lastActiveSceneView.pivot;
                spawnPos.y = SampleSurfaceY(spawnPos.x, spawnPos.z, spawnPos.y) + 0.95f;
            }

            GameObject instance = SpawnPistolInstance(shotgunPrefab, null, "Shotgun_12G_Pickup", spawnPos, Quaternion.identity);
            Undo.RegisterCreatedObjectUndo(instance, "Spawn Shotgun_12G_Pickup");
            Selection.activeGameObject = instance;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Until 5 AM] Spawned Shotgun_12G_Pickup in current scene.");
        }

        [MenuItem("Tools/Until 5 AM/Spawn Pickupable Revolver in Scene", false, 32)]
        public static void SpawnRevolverInCurrentScene()
        {
            GameObject revolverPrefab = CreateOrUpdateRevolverPrefab();
            if (revolverPrefab == null)
            {
                Debug.LogWarning("[Until 5 AM] Could not find revolver.fbx at " + RevolverFbxPath);
                return;
            }

            Vector3 spawnPos = Vector3.up * 1.0f;
            if (SceneView.lastActiveSceneView != null)
            {
                spawnPos = SceneView.lastActiveSceneView.pivot;
                spawnPos.y = SampleSurfaceY(spawnPos.x, spawnPos.z, spawnPos.y) + 0.95f;
            }

            GameObject instance = SpawnPistolInstance(revolverPrefab, null, "Revolver_44_Pickup", spawnPos, Quaternion.identity);
            Undo.RegisterCreatedObjectUndo(instance, "Spawn Revolver_44_Pickup");
            Selection.activeGameObject = instance;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Until 5 AM] Spawned Revolver_44_Pickup in current scene.");
        }

        [MenuItem("Tools/Until 5 AM/Spawn Pickupable Pistol in Scene", false, 32)]
        public static void SpawnPistolInCurrentScene()
        {
            GameObject pistolPrefab = CreateOrUpdatePistolPrefab();

            Vector3 spawnPos = Vector3.up * 1.0f;
            if (SceneView.lastActiveSceneView != null)
            {
                spawnPos = SceneView.lastActiveSceneView.pivot;
                spawnPos.y = SampleSurfaceY(spawnPos.x, spawnPos.z, spawnPos.y) + 0.95f;
            }

            GameObject instance = SpawnPistolInstance(pistolPrefab, null, "Pistol_9mm_Pickup", spawnPos, Quaternion.identity);
            Undo.RegisterCreatedObjectUndo(instance, "Spawn Pistol_9mm_Pickup");
            Selection.activeGameObject = instance;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Until 5 AM] Spawned Pistol_9mm_Pickup in current scene.");
        }

        [MenuItem("Tools/Until 5 AM/Rebuild Weapons & Unarmed Player Prefabs", false, 34)]
        public static void RebuildPrefabsOnly()
        {
            CreateOrUpdatePistolPrefab();
            CreateOrUpdateRevolverPrefab();
            CreateOrUpdateShotgunPrefab();
            CreateOrUpdatePlayerPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Until 5 AM] Rebuilt prefabs:\n- {RevolverPrefabPath}\n- {ShotgunPrefabPath}\n- {PistolPrefabPath}\n- {PlayerPrefabPath}");
        }

        [MenuItem("Tools/Until 5 AM/Rebuild Revolver Prefab (FPS Arms Reload)", false, 35)]
        public static void RebuildRevolverOnly()
        {
            CreateOrUpdateRevolverPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Until 5 AM] Rebuilt {RevolverPrefabPath} with [FPS Female Arms].fbx hand-driven bullet reload.");
        }

        [MenuItem("Tools/Until 5 AM/Rebuild Shotgun Prefab (FPS Arms Reload)", false, 36)]
        public static void RebuildShotgunOnly()
        {
            CreateOrUpdateShotgunPrefab();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Until 5 AM] Rebuilt {ShotgunPrefabPath} with [FPS Female Arms].fbx hand-driven pump & shell reload.");
        }

        /// <summary>
        /// Builds the complete procedural 3D 9mm Pistol model with URP materials, muzzle flash,
        /// pickup highlight, physics colliders, and GunWeapon component, saved as a prefab.
        /// </summary>
        public static GameObject CreateOrUpdatePistolPrefab()
        {
            EnsureFolders();

            // 1. Create & persist procedural meshes
            Mesh slideMesh = SaveMeshAsset("Pistol_Slide",
                PistolModelMeshGenerator.CreateChamferedBarMesh("Pistol_Slide", 0.032f, 0.036f, 0.228f, 0.007f, 0.002f));
            Mesh frameMesh = SaveMeshAsset("Pistol_Frame",
                PistolModelMeshGenerator.CreateChamferedBarMesh("Pistol_Frame", 0.029f, 0.022f, 0.206f, 0.002f, 0.004f));
            Mesh underRailMesh = SaveMeshAsset("Pistol_UnderRail",
                PistolModelMeshGenerator.CreateChamferedBarMesh("Pistol_UnderRail", 0.022f, 0.011f, 0.088f, 0.002f, 0.003f));
            Mesh gripCoreMesh = SaveMeshAsset("Pistol_GripCore",
                PistolModelMeshGenerator.CreateChamferedBarMesh("Pistol_GripCore", 0.027f, 0.112f, 0.048f, 0.004f, 0.004f));
            Mesh gripPanelMesh = SaveMeshAsset("Pistol_GripPanel",
                PistolModelMeshGenerator.CreateChamferedBarMesh("Pistol_GripPanel", 0.005f, 0.094f, 0.041f, 0.0015f, 0.0015f));
            Mesh magBaseMesh = SaveMeshAsset("Pistol_MagBase",
                PistolModelMeshGenerator.CreateChamferedBarMesh("Pistol_MagBase", 0.030f, 0.012f, 0.054f, 0.002f, 0.003f));
            Mesh barrelMesh = SaveMeshAsset("Pistol_Barrel",
                PistolModelMeshGenerator.CreateBarrelCylinderMesh("Pistol_Barrel", 0.0085f, 0.236f, 18));
            Mesh boreMesh = SaveMeshAsset("Pistol_Bore",
                PistolModelMeshGenerator.CreateBarrelCylinderMesh("Pistol_Bore", 0.0054f, 0.008f, 14));
            Mesh muzzleFlashMesh = SaveMeshAsset("Pistol_MuzzleFlash",
                PistolModelMeshGenerator.CreateMuzzleFlashMesh("Pistol_MuzzleFlash"));
            Mesh fpsForearmMesh = SaveMeshAsset("FPS_Forearm",
                PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Forearm", 0.088f, 0.082f, 0.062f, 0.056f, 0.28f, 0.30f));
            Mesh fpsWristMesh = SaveMeshAsset("FPS_Wrist",
                PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Wrist", 0.062f, 0.054f, 0.052f, 0.044f, 0.075f, 0.30f));
            Mesh fpsPalmMesh = SaveMeshAsset("FPS_Palm",
                PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Palm", 0.028f, 0.066f, 0.024f, 0.060f, 0.068f, 0.28f));
            Mesh fpsFingersMesh = SaveMeshAsset("FPS_FingersBlock",
                PistolModelMeshGenerator.CreateChamferedBarMesh("FPS_FingersBlock", 0.046f, 0.058f, 0.024f, 0.006f, 0.006f));
            Mesh fpsThumbMesh = SaveMeshAsset("FPS_Thumb",
                PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Thumb", 0.017f, 0.018f, 0.013f, 0.014f, 0.052f, 0.32f));
            Mesh fpsFingerMesh = SaveMeshAsset("FPS_Finger",
                PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Finger", 0.013f, 0.014f, 0.010f, 0.011f, 0.036f, 0.32f));

            // 2. Create & persist URP materials
            Material slideMat = CreateUrpLitMaterial("M_PistolSlideSteel", new Color(0.16f, 0.18f, 0.21f), 0.64f, 0.86f);
            Material frameMat = CreateUrpLitMaterial("M_PistolFrameMatte", new Color(0.11f, 0.12f, 0.13f), 0.30f, 0.35f);
            Material barrelMat = CreateUrpLitMaterial("M_PistolBarrelChrome", new Color(0.70f, 0.72f, 0.75f), 0.78f, 0.92f);
            Material gripWoodMat = CreateUrpLitMaterial("M_PistolGripWood", new Color(0.32f, 0.17f, 0.09f), 0.34f, 0.02f);
            Material boreDarkMat = CreateUrpLitMaterial("M_PistolBoreDark", new Color(0.02f, 0.02f, 0.02f), 0.05f, 0.1f);
            Material sightDotMat = CreateUrpEmissiveMaterial("M_PistolTritiumSight", new Color(0.25f, 1.0f, 0.45f), new Color(0.25f, 1.0f, 0.45f) * 2.8f);
            Material flashMat = CreateUrpUnlitMaterial("M_PistolMuzzleFlash", new Color(1.0f, 0.80f, 0.28f));
            Material pickupGlowMat = CreateUrpEmissiveMaterial("M_PistolPickupGlow", new Color(1.0f, 0.82f, 0.35f), new Color(1.0f, 0.72f, 0.22f) * 2.2f);
            Material sleeveMat = CreateUrpLitMaterial("M_FPSSleeveJacket", new Color(0.12f, 0.14f, 0.18f), 0.16f, 0.02f);
            Material gloveMat = CreateUrpLitMaterial("M_FPSGloveDark", new Color(0.14f, 0.14f, 0.15f), 0.28f, 0.06f);
            Material gloveAccentMat = CreateUrpLitMaterial("M_FPSGloveAccent", new Color(0.22f, 0.23f, 0.25f), 0.36f, 0.10f);

            // 3. Assemble pistol hierarchy in temporary scene object
            GameObject root = new GameObject("Pistol_9mm");

            // Slightly scaled visual root (1.18x) for crisp visibility in world & FPS view
            GameObject modelRoot = new GameObject("ModelRoot");
            modelRoot.transform.SetParent(root.transform, false);
            modelRoot.transform.localScale = Vector3.one * 1.18f;

            // --- SLIDE (animated blowback on fire) ---
            GameObject slideRoot = new GameObject("Slide");
            slideRoot.transform.SetParent(modelRoot.transform, false);
            slideRoot.transform.localPosition = new Vector3(0f, 0.056f, 0.020f);

            AddMeshPart("SlideBody", slideRoot.transform, slideMesh, slideMat, Vector3.zero, Vector3.zero, Vector3.one);

            // Ejection port accent on top-right of slide
            AddPrimitiveBox("EjectionPort", slideRoot.transform, new Vector3(0.005f, 0.011f, -0.008f), new Vector3(0.024f, 0.016f, 0.044f), barrelMat);

            // Rear slide serration ridges on left & right sides
            for (int i = 0; i < 5; i++)
            {
                float z = -0.095f + i * 0.0085f;
                AddPrimitiveBox($"Serration_L_{i}", slideRoot.transform, new Vector3(-0.0162f, -0.001f, z), new Vector3(0.0022f, 0.022f, 0.0035f), frameMat);
                AddPrimitiveBox($"Serration_R_{i}", slideRoot.transform, new Vector3(0.0162f, -0.001f, z), new Vector3(0.0022f, 0.022f, 0.0035f), frameMat);
            }

            // Iron Sights (Rear notch + Front tritium blade)
            AddPrimitiveBox("RearSight_L", slideRoot.transform, new Vector3(-0.0068f, 0.0215f, -0.100f), new Vector3(0.0055f, 0.008f, 0.011f), frameMat);
            AddPrimitiveBox("RearSight_R", slideRoot.transform, new Vector3(0.0068f, 0.0215f, -0.100f), new Vector3(0.0055f, 0.008f, 0.011f), frameMat);
            AddPrimitiveBox("RearSightDot_L", slideRoot.transform, new Vector3(-0.0068f, 0.0222f, -0.1058f), new Vector3(0.0022f, 0.0022f, 0.0012f), sightDotMat);
            AddPrimitiveBox("RearSightDot_R", slideRoot.transform, new Vector3(0.0068f, 0.0222f, -0.1058f), new Vector3(0.0022f, 0.0022f, 0.0012f), sightDotMat);

            AddPrimitiveBox("FrontSightBlade", slideRoot.transform, new Vector3(0f, 0.022f, 0.102f), new Vector3(0.0036f, 0.0085f, 0.011f), frameMat);
            AddPrimitiveBox("FrontSightDot", slideRoot.transform, new Vector3(0f, 0.023f, 0.096f), new Vector3(0.0026f, 0.0026f, 0.0018f), sightDotMat);

            // --- BARREL & BORE ---
            AddMeshPart("Barrel", modelRoot.transform, barrelMesh, barrelMat, new Vector3(0f, 0.056f, 0.028f), Vector3.zero, Vector3.one);
            AddMeshPart("BarrelBore", modelRoot.transform, boreMesh, boreDarkMat, new Vector3(0f, 0.056f, 0.145f), Vector3.zero, Vector3.one);

            // --- LOWER FRAME & DETAILS ---
            GameObject frameRoot = new GameObject("Frame");
            frameRoot.transform.SetParent(modelRoot.transform, false);

            AddMeshPart("FrameBody", frameRoot.transform, frameMesh, frameMat, new Vector3(0f, 0.032f, 0.016f), Vector3.zero, Vector3.one);
            AddMeshPart("UnderRail", frameRoot.transform, underRailMesh, frameMat, new Vector3(0f, 0.020f, 0.072f), Vector3.zero, Vector3.one);

            // Beavertail tang & hammer spur
            AddPrimitiveBox("Beavertail", frameRoot.transform, new Vector3(0f, 0.036f, -0.092f), new Vector3(0.019f, 0.010f, 0.026f), frameMat);
            GameObject hammer = AddPrimitiveBox("Hammer", frameRoot.transform, new Vector3(0f, 0.050f, -0.098f), new Vector3(0.007f, 0.016f, 0.014f), barrelMat);
            hammer.transform.localRotation = Quaternion.Euler(-28f, 0f, 0f);

            // Slide release & safety controls (left side)
            AddPrimitiveBox("SlideStop", frameRoot.transform, new Vector3(-0.0165f, 0.036f, -0.012f), new Vector3(0.004f, 0.006f, 0.024f), slideMat);
            AddPrimitiveBox("ThumbSafety", frameRoot.transform, new Vector3(-0.017f, 0.038f, -0.068f), new Vector3(0.005f, 0.007f, 0.018f), slideMat);

            // --- ERGONOMIC ANGLED GRIP & WALNUT PANELS ---
            GameObject gripRoot = new GameObject("GripGroup");
            gripRoot.transform.SetParent(modelRoot.transform, false);
            gripRoot.transform.localPosition = new Vector3(0f, -0.016f, -0.068f);
            gripRoot.transform.localRotation = Quaternion.Euler(16f, 0f, 0f);

            AddMeshPart("GripCore", gripRoot.transform, gripCoreMesh, frameMat, Vector3.zero, Vector3.zero, Vector3.one);
            AddMeshPart("GripPanel_L", gripRoot.transform, gripPanelMesh, gripWoodMat, new Vector3(-0.014f, -0.002f, 0f), Vector3.zero, Vector3.one);
            AddMeshPart("GripPanel_R", gripRoot.transform, gripPanelMesh, gripWoodMat, new Vector3(0.014f, -0.002f, 0f), Vector3.zero, Vector3.one);
            AddMeshPart("MagBaseplate", gripRoot.transform, magBaseMesh, slideMat, new Vector3(0f, -0.060f, 0.001f), Vector3.zero, Vector3.one);

            // Decorative grip screws
            AddPrimitiveBox("GripScrew_TL", gripRoot.transform, new Vector3(-0.017f, 0.028f, 0.004f), new Vector3(0.002f, 0.006f, 0.006f), barrelMat);
            AddPrimitiveBox("GripScrew_BL", gripRoot.transform, new Vector3(-0.017f, -0.032f, -0.004f), new Vector3(0.002f, 0.006f, 0.006f), barrelMat);
            AddPrimitiveBox("GripScrew_TR", gripRoot.transform, new Vector3(0.017f, 0.028f, 0.004f), new Vector3(0.002f, 0.006f, 0.006f), barrelMat);
            AddPrimitiveBox("GripScrew_BR", gripRoot.transform, new Vector3(0.017f, -0.032f, -0.004f), new Vector3(0.002f, 0.006f, 0.006f), barrelMat);

            // --- TRIGGER GUARD & TRIGGER ---
            GameObject triggerGroup = new GameObject("TriggerAssembly");
            triggerGroup.transform.SetParent(modelRoot.transform, false);

            AddPrimitiveBox("TriggerGuard_Bottom", triggerGroup.transform, new Vector3(0f, -0.010f, 0.002f), new Vector3(0.013f, 0.006f, 0.056f), frameMat);
            GameObject guardFront = AddPrimitiveBox("TriggerGuard_Front", triggerGroup.transform, new Vector3(0f, 0.007f, 0.030f), new Vector3(0.013f, 0.036f, 0.006f), frameMat);
            guardFront.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);

            GameObject triggerBlade = AddPrimitiveBox("Trigger", triggerGroup.transform, new Vector3(0f, 0.010f, -0.004f), new Vector3(0.006f, 0.026f, 0.007f), barrelMat);
            triggerBlade.transform.localRotation = Quaternion.Euler(-18f, 0f, 0f);

            // --- FPS VIEWMODEL HANDS & ARMS (auto-shown only when equipped) ---
            GameObject fpsHands = BuildFpsHandsHierarchy(
                modelRoot.transform,
                fpsForearmMesh,
                fpsWristMesh,
                fpsPalmMesh,
                fpsFingersMesh,
                fpsThumbMesh,
                fpsFingerMesh,
                sleeveMat,
                gloveMat,
                gloveAccentMat);
            fpsHands.SetActive(false);

            // --- MUZZLE POINT, FLASH & DYNAMIC LIGHT ---
            GameObject muzzlePoint = new GameObject("MuzzlePoint");
            muzzlePoint.transform.SetParent(modelRoot.transform, false);
            muzzlePoint.transform.localPosition = new Vector3(0f, 0.056f, 0.152f);

            GameObject muzzleFlash = AddMeshPart("MuzzleFlash", muzzlePoint.transform, muzzleFlashMesh, flashMat, Vector3.zero, Vector3.zero, Vector3.one);
            muzzleFlash.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            muzzleFlash.SetActive(false);

            GameObject muzzleLightObj = new GameObject("MuzzleLight");
            muzzleLightObj.transform.SetParent(muzzlePoint.transform, false);
            muzzleLightObj.transform.localPosition = new Vector3(0f, 0f, 0.08f);
            Light muzzleLight = muzzleLightObj.AddComponent<Light>();
            muzzleLight.type = LightType.Point;
            muzzleLight.color = new Color(1.0f, 0.72f, 0.30f);
            muzzleLight.intensity = 12f;
            muzzleLight.range = 9f;
            muzzleLight.enabled = false;

            // --- WORLD PICKUP HIGHLIGHT (auto-hidden once picked up) ---
            GameObject pickupGlow = new GameObject("PickupGlow");
            pickupGlow.transform.SetParent(root.transform, false);
            pickupGlow.transform.localPosition = new Vector3(0f, -0.09f, 0.01f);

            GameObject glowDisc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            glowDisc.name = "GlowDisc";
            glowDisc.transform.SetParent(pickupGlow.transform, false);
            glowDisc.transform.localScale = new Vector3(0.24f, 0.004f, 0.24f);
            Object.DestroyImmediate(glowDisc.GetComponent<Collider>());
            MeshRenderer glowMr = glowDisc.GetComponent<MeshRenderer>();
            glowMr.sharedMaterial = pickupGlowMat;
            glowMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            GameObject glowLightObj = new GameObject("PickupLight");
            glowLightObj.transform.SetParent(pickupGlow.transform, false);
            glowLightObj.transform.localPosition = new Vector3(0f, 0.12f, 0f);
            Light glowLight = glowLightObj.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(1.0f, 0.80f, 0.36f);
            glowLight.intensity = 1.6f;
            glowLight.range = 2.6f;

            // --- COLLIDERS, RIGIDBODY, AUDIO & GUN COMPONENT ---
            BoxCollider solidCol = root.AddComponent<BoxCollider>();
            solidCol.center = new Vector3(0f, 0.015f, 0.02f);
            solidCol.size = new Vector3(0.08f, 0.20f, 0.32f);

            SphereCollider pickupTrigger = root.AddComponent<SphereCollider>();
            pickupTrigger.isTrigger = true;
            pickupTrigger.center = new Vector3(0f, 0.02f, 0.02f);
            pickupTrigger.radius = 0.36f;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 1.1f;
            rb.isKinematic = true;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            AudioSource audioSrc = root.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 0.7f;

            GunWeapon gun = root.AddComponent<GunWeapon>();
            SerializedObject gunSo = new SerializedObject(gun);
            gunSo.FindProperty("muzzlePoint").objectReferenceValue = muzzlePoint.transform;
            gunSo.FindProperty("slideTransform").objectReferenceValue = slideRoot.transform;
            gunSo.FindProperty("muzzleFlashObject").objectReferenceValue = muzzleFlash;
            gunSo.FindProperty("muzzleFlashLight").objectReferenceValue = muzzleLight;
            gunSo.FindProperty("pickupHighlightObject").objectReferenceValue = pickupGlow;
            gunSo.FindProperty("equippedVisualsObject").objectReferenceValue = fpsHands;
            AudioClip pistolDryFireClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/DryFire Revolver.mp3");
            if (pistolDryFireClip != null) gunSo.FindProperty("dryFireClip").objectReferenceValue = pistolDryFireClip;
            gunSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PistolPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            return savedPrefab;
        }

        /// <summary>
        /// Builds the playable 6-shot Revolver prefab from Assets/Meshes/Weapons/revolver/source/revolver.fbx
        /// with full URP Lit PBR textures, muzzle flash, FPS hands, pickup glow, and RevolverWeapon component.
        /// </summary>
        public static GameObject CreateOrUpdateRevolverPrefab()
        {
            EnsureFolders();

            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(RevolverFbxPath);
            if (fbxAsset == null)
            {
                Debug.LogWarning($"[Until 5 AM] Revolver FBX not found at {RevolverFbxPath}");
                return null;
            }

            // Ensure shared FPS hand & muzzle flash meshes/materials exist
            Mesh muzzleFlashMesh = LoadOrCreateMesh("Pistol_MuzzleFlash",
                () => PistolModelMeshGenerator.CreateMuzzleFlashMesh("Pistol_MuzzleFlash"));
            Mesh fpsForearmMesh = LoadOrCreateMesh("FPS_Forearm",
                () => PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Forearm", 0.088f, 0.082f, 0.062f, 0.056f, 0.28f, 0.30f));
            Mesh fpsWristMesh = LoadOrCreateMesh("FPS_Wrist",
                () => PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Wrist", 0.062f, 0.054f, 0.052f, 0.044f, 0.075f, 0.30f));
            Mesh fpsPalmMesh = LoadOrCreateMesh("FPS_Palm",
                () => PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Palm", 0.028f, 0.066f, 0.024f, 0.060f, 0.068f, 0.28f));
            Mesh fpsFingersMesh = LoadOrCreateMesh("FPS_FingersBlock",
                () => PistolModelMeshGenerator.CreateChamferedBarMesh("FPS_FingersBlock", 0.046f, 0.058f, 0.024f, 0.006f, 0.006f));
            Mesh fpsThumbMesh = LoadOrCreateMesh("FPS_Thumb",
                () => PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Thumb", 0.017f, 0.018f, 0.013f, 0.014f, 0.052f, 0.32f));
            Mesh fpsFingerMesh = LoadOrCreateMesh("FPS_Finger",
                () => PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Finger", 0.013f, 0.014f, 0.010f, 0.011f, 0.036f, 0.32f));

            Material revolverMat = CreateOrUpdateRevolverPbrMaterial();
            Material flashMat = CreateUrpUnlitMaterial("M_PistolMuzzleFlash", new Color(1.0f, 0.80f, 0.28f));
            Material pickupGlowMat = CreateUrpEmissiveMaterial("M_PistolPickupGlow", new Color(1.0f, 0.82f, 0.35f), new Color(1.0f, 0.72f, 0.22f) * 2.2f);
            Material sleeveMat = CreateUrpLitMaterial("M_FPSSleeveJacket", new Color(0.12f, 0.14f, 0.18f), 0.16f, 0.02f);
            Material gloveMat = CreateUrpLitMaterial("M_FPSGloveDark", new Color(0.14f, 0.14f, 0.15f), 0.28f, 0.06f);
            Material gloveAccentMat = CreateUrpLitMaterial("M_FPSGloveAccent", new Color(0.22f, 0.23f, 0.25f), 0.36f, 0.10f);

            GameObject root = new GameObject("Revolver_44");
            GameObject modelRoot = new GameObject("ModelRoot");
            modelRoot.transform.SetParent(root.transform, false);

            GameObject fbxInstance = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
            fbxInstance.name = "RevolverModel";
            fbxInstance.transform.SetParent(modelRoot.transform, false);
            fbxInstance.transform.localPosition = Vector3.zero;
            fbxInstance.transform.localRotation = Quaternion.identity;
            fbxInstance.transform.localScale = Vector3.one;

            // Apply URP PBR revolver material to every mesh part in the FBX hierarchy
            foreach (MeshRenderer mr in fbxInstance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr != null)
                {
                    mr.sharedMaterial = revolverMat;
                }
            }

            // Measure actual imported bounds to normalize scale to ~0.34m length and center grip
            Bounds rawBounds = CalculateHierarchyBounds(fbxInstance);
            float rawLength = Mathf.Max(0.001f, rawBounds.size.z);
            float scaleFactor = 0.34f / rawLength;
            fbxInstance.transform.localScale = Vector3.one * scaleFactor;

            // Recalculate normalized bounds in root local space and align grip near Z = -0.04, Y = 0
            Bounds scaledBounds = CalculateHierarchyBounds(fbxInstance);
            Vector3 shiftOffset = new Vector3(
                -scaledBounds.center.x,
                -scaledBounds.min.y - 0.055f,
                -scaledBounds.min.z - 0.10f);
            fbxInstance.transform.localPosition = shiftOffset;

            Bounds finalBounds = CalculateHierarchyBounds(fbxInstance);

            // Locate rigged revolver parts inside fbxInstance
            Transform frontHinge = FindChildRecursive(fbxInstance.transform, "front");
            Transform chamber = FindChildRecursive(fbxInstance.transform, "chamber");
            Transform hammer = FindChildRecursive(fbxInstance.transform, "hammer");
            Transform trigger = FindChildRecursive(fbxInstance.transform, "trigger");
            Transform release = FindChildRecursive(fbxInstance.transform, "release");
            Transform unloader = FindChildRecursive(fbxInstance.transform, "unloader");
            Transform topBullet = FindChildRecursive(fbxInstance.transform, "bullet");

            // Compute accurate barrel bore height and iron sight height from measured geometry
            float boreY = topBullet != null ? root.transform.InverseTransformPoint(topBullet.position).y : (finalBounds.max.y - 0.025f);
            float sightY = finalBounds.max.y - 0.004f;
            float muzzleZ = finalBounds.max.z + 0.008f;

            // --- MUZZLE POINT, FLASH & DYNAMIC LIGHT (child of frontHinge if present so it follows barrel!) ---
            GameObject muzzlePoint = new GameObject("MuzzlePoint");
            Transform muzzleParent = frontHinge != null ? frontHinge : modelRoot.transform;
            muzzlePoint.transform.SetParent(muzzleParent, false);
            muzzlePoint.transform.position = root.transform.TransformPoint(new Vector3(0f, boreY, muzzleZ));
            muzzlePoint.transform.rotation = root.transform.rotation;

            // Keep muzzle flash at world-meter scale regardless of FBX scaleFactor
            GameObject muzzleFlash = AddMeshPart("MuzzleFlash", muzzlePoint.transform, muzzleFlashMesh, flashMat, Vector3.zero, Vector3.zero, Vector3.one / Mathf.Max(0.001f, muzzlePoint.transform.lossyScale.x) * 1.15f);
            muzzleFlash.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            muzzleFlash.SetActive(false);

            GameObject muzzleLightObj = new GameObject("MuzzleLight");
            muzzleLightObj.transform.SetParent(muzzlePoint.transform, false);
            muzzleLightObj.transform.position = muzzlePoint.transform.position + Vector3.forward * 0.08f;
            Light muzzleLight = muzzleLightObj.AddComponent<Light>();
            muzzleLight.type = LightType.Point;
            muzzleLight.color = new Color(1.0f, 0.72f, 0.28f);
            muzzleLight.intensity = 14f;
            muzzleLight.range = 10f;
            muzzleLight.enabled = false;

            // --- FPS VIEWMODEL HANDS FITTED TO REVOLVER GRIP (uses rigged [FPS Female Arms].fbx) ---
            RevolverFpsArmsAnimator fpsArmsAnimator = null;
            GameObject fpsHands = BuildRevolverSkinnedFpsArmsHierarchy(
                modelRoot.transform,
                frontHinge,
                chamber,
                release,
                unloader,
                trigger,
                out fpsArmsAnimator);

            if (fpsHands == null)
            {
                fpsHands = BuildRevolverFpsHandsHierarchy(
                    modelRoot.transform,
                    finalBounds,
                    trigger != null ? root.transform.InverseTransformPoint(trigger.position) : new Vector3(0f, 0.015f, -0.01f),
                    fpsForearmMesh,
                    fpsWristMesh,
                    fpsPalmMesh,
                    fpsFingersMesh,
                    fpsThumbMesh,
                    fpsFingerMesh,
                    sleeveMat,
                    gloveMat,
                    gloveAccentMat);
            }
            fpsHands.SetActive(false);

            // --- WORLD PICKUP HIGHLIGHT (subtle light only, no yellow disc) ---
            GameObject pickupGlow = new GameObject("PickupGlow");
            pickupGlow.transform.SetParent(root.transform, false);
            pickupGlow.transform.localPosition = new Vector3(0f, finalBounds.min.y - 0.03f, finalBounds.center.z);

            GameObject glowLightObj = new GameObject("PickupLight");
            glowLightObj.transform.SetParent(pickupGlow.transform, false);
            glowLightObj.transform.localPosition = new Vector3(0f, 0.14f, 0f);
            Light glowLight = glowLightObj.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(1.0f, 0.80f, 0.36f);
            glowLight.intensity = 1.8f;
            glowLight.range = 2.8f;

            // --- COLLIDERS, RIGIDBODY, AUDIO & REVOLVER COMPONENT ---
            BoxCollider solidCol = root.AddComponent<BoxCollider>();
            solidCol.center = finalBounds.center;
            solidCol.size = new Vector3(
                Mathf.Max(0.06f, finalBounds.size.x + 0.02f),
                Mathf.Max(0.14f, finalBounds.size.y + 0.02f),
                Mathf.Max(0.28f, finalBounds.size.z + 0.02f));

            SphereCollider pickupTrigger = root.AddComponent<SphereCollider>();
            pickupTrigger.isTrigger = true;
            pickupTrigger.center = finalBounds.center;
            pickupTrigger.radius = 0.40f;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 1.45f;
            rb.isKinematic = true;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            AudioSource audioSrc = root.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 0.7f;

            RevolverWeapon revolver = root.AddComponent<RevolverWeapon>();
            SerializedObject revSo = new SerializedObject(revolver);
            revSo.FindProperty("weaponName").stringValue = "Revolver .44";
            revSo.FindProperty("damage").floatValue = 55f;
            revSo.FindProperty("fireRate").floatValue = 0.36f;
            revSo.FindProperty("hitImpulse").floatValue = 13f;
            revSo.FindProperty("magazineSize").intValue = 6;
            revSo.FindProperty("reserveAmmo").intValue = 30;
            revSo.FindProperty("hipLocalPosition").vector3Value = new Vector3(0.18f, -0.145f, 0.44f);
            revSo.FindProperty("adsLocalPosition").vector3Value = new Vector3(0f, -sightY, 0.30f);
            revSo.FindProperty("recoilKickBack").floatValue = 0.062f;
            revSo.FindProperty("recoilKickUpAngle").floatValue = 14.5f;
            revSo.FindProperty("cameraRecoilPitch").floatValue = 2.6f;

            revSo.FindProperty("muzzlePoint").objectReferenceValue = muzzlePoint.transform;
            revSo.FindProperty("muzzleFlashObject").objectReferenceValue = muzzleFlash;
            revSo.FindProperty("muzzleFlashLight").objectReferenceValue = muzzleLight;
            revSo.FindProperty("pickupHighlightObject").objectReferenceValue = pickupGlow;
            revSo.FindProperty("equippedVisualsObject").objectReferenceValue = fpsHands;

            AudioClip revShootClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/Fire.mp3");
            AudioClip revDryFireClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/DryFire Revolver.mp3");
            AudioClip revReloadClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/reload.mp3");
            AudioClip revShellInsertClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/Revolver ShellInsert.mp3");
            AudioClip revPickupClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/pickup.mp3");
            if (revShootClip != null) revSo.FindProperty("shootClip").objectReferenceValue = revShootClip;
            if (revDryFireClip != null) revSo.FindProperty("dryFireClip").objectReferenceValue = revDryFireClip;
            if (revReloadClip != null) revSo.FindProperty("reloadClip").objectReferenceValue = revReloadClip;
            if (revShellInsertClip != null) revSo.FindProperty("shellInsertClip").objectReferenceValue = revShellInsertClip;
            if (revPickupClip != null) revSo.FindProperty("pickupClip").objectReferenceValue = revPickupClip;

            revSo.FindProperty("frontHinge").objectReferenceValue = frontHinge;
            revSo.FindProperty("chamberTransform").objectReferenceValue = chamber;
            revSo.FindProperty("hammerTransform").objectReferenceValue = hammer;
            revSo.FindProperty("triggerTransform").objectReferenceValue = trigger;
            revSo.FindProperty("releaseTransform").objectReferenceValue = release;
            revSo.FindProperty("unloaderTransform").objectReferenceValue = unloader;
            revSo.FindProperty("fpsArmsAnimator").objectReferenceValue = fpsArmsAnimator;
            revSo.FindProperty("breakOpenAngle").floatValue = 55f;
            revSo.FindProperty("openDuration").floatValue = 0.40f;
            revSo.FindProperty("ejectDuration").floatValue = 0.42f;
            revSo.FindProperty("shellInsertDuration").floatValue = 0.50f;
            revSo.FindProperty("closeDuration").floatValue = 0.38f;

            string[] bulletNames = { "bullet", "bullet2", "bullet3", "bullet4", "bullet5", "bullet6" };
            string[] projNames = { "projectile", "projectile_2", "projectile_3", "projectile_4", "projectile_5", "projectile_6" };
            SerializedProperty bulletsProp = revSo.FindProperty("chamberBullets");
            SerializedProperty projsProp = revSo.FindProperty("chamberProjectiles");
            bulletsProp.arraySize = 6;
            projsProp.arraySize = 6;
            for (int i = 0; i < 6; i++)
            {
                Transform bt = FindChildRecursive(fbxInstance.transform, bulletNames[i]);
                Transform pt = FindChildRecursive(fbxInstance.transform, projNames[i]);
                bulletsProp.GetArrayElementAtIndex(i).objectReferenceValue = bt != null ? bt.gameObject : null;
                projsProp.GetArrayElementAtIndex(i).objectReferenceValue = pt != null ? pt.gameObject : null;
            }

            revSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, RevolverPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Until 5 AM] Built Revolver_44 prefab (length={finalBounds.size.z:F3}m, sightY={sightY:F3}m, boreY={boreY:F3}m).");
            return savedPrefab;
        }

        /// <summary>
        /// Builds the playable Pump-Action 12-Gauge Shotgun prefab from Assets/Meshes/Weapons/shotgun-test/source/shotgun.fbx
        /// with full URP Lit PBR textures, muzzle flash, rigged [FPS Female Arms].fbx, pickup glow, and ShotgunWeapon component.
        /// </summary>
        public static GameObject CreateOrUpdateShotgunPrefab()
        {
            EnsureFolders();

            GameObject fbxAsset = AssetDatabase.LoadAssetAtPath<GameObject>(ShotgunFbxPath);
            if (fbxAsset == null)
            {
                Debug.LogWarning($"[Until 5 AM] Shotgun FBX not found at {ShotgunFbxPath}");
                return null;
            }

            Mesh muzzleFlashMesh = LoadOrCreateMesh("Pistol_MuzzleFlash",
                () => PistolModelMeshGenerator.CreateMuzzleFlashMesh("Pistol_MuzzleFlash"));
            Material shotgunMat = CreateOrUpdateShotgunPbrMaterial();
            Material flashMat = CreateUrpUnlitMaterial("M_PistolMuzzleFlash", new Color(1.0f, 0.80f, 0.28f));
            Material pickupGlowMat = CreateUrpEmissiveMaterial("M_PistolPickupGlow", new Color(1.0f, 0.82f, 0.35f), new Color(1.0f, 0.72f, 0.22f) * 2.2f);

            GameObject root = new GameObject("Shotgun_12G");
            GameObject modelRoot = new GameObject("ModelRoot");
            modelRoot.transform.SetParent(root.transform, false);

            GameObject fbxInstance = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
            fbxInstance.name = "ShotgunModel";
            fbxInstance.transform.SetParent(modelRoot.transform, false);
            fbxInstance.transform.localPosition = Vector3.zero;
            fbxInstance.transform.localRotation = Quaternion.identity;
            fbxInstance.transform.localScale = Vector3.one;

            foreach (MeshRenderer mr in fbxInstance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr != null) mr.sharedMaterial = shotgunMat;
            }

            // Normalize shotgun to compact 0.80m tactical pump-action length matching verified FPS arm IK coordinates
            Bounds rawBounds = CalculateHierarchyBounds(fbxInstance);
            float rawLength = Mathf.Max(0.001f, rawBounds.size.z);
            float scaleFactor = 0.80f / rawLength;
            fbxInstance.transform.localScale = Vector3.one * scaleFactor;

            Bounds scaledBounds = CalculateHierarchyBounds(fbxInstance);
            Vector3 shiftOffset = new Vector3(
                -scaledBounds.center.x,
                -scaledBounds.min.y - 0.060f,
                -scaledBounds.min.z - 0.150f);
            fbxInstance.transform.localPosition = shiftOffset;

            Bounds finalBounds = CalculateHierarchyBounds(fbxInstance);

            // Locate articulated shotgun parts inside shotgun.fbx
            Transform pump = FindChildRecursive(fbxInstance.transform, "pump");
            Transform trigger = FindChildRecursive(fbxInstance.transform, "trigger");
            Transform inserter = FindChildRecursive(fbxInstance.transform, "inserter");
            Transform shellTemplate = FindChildRecursive(fbxInstance.transform, "shell");

            // Hide the static template shell (ShotgunWeapon clones its mesh/material for hand reloads & ejected shells)
            if (shellTemplate != null)
            {
                shellTemplate.gameObject.SetActive(false);
            }

            // Barrel bore & top sight line from measured shotgun geometry
            float boreY = finalBounds.max.y - 0.014f;
            float sightY = finalBounds.max.y - 0.002f;
            float muzzleZ = finalBounds.max.z + 0.012f;

            // --- MUZZLE POINT, FLASH & DYNAMIC LIGHT ---
            GameObject muzzlePoint = new GameObject("MuzzlePoint");
            muzzlePoint.transform.SetParent(modelRoot.transform, false);
            muzzlePoint.transform.localPosition = new Vector3(0f, boreY, muzzleZ);
            muzzlePoint.transform.localRotation = Quaternion.identity;

            GameObject muzzleFlash = AddMeshPart("MuzzleFlash", muzzlePoint.transform, muzzleFlashMesh, flashMat, Vector3.zero, Vector3.zero, Vector3.one * 1.65f);
            muzzleFlash.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            muzzleFlash.SetActive(false);

            GameObject muzzleLightObj = new GameObject("MuzzleLight");
            muzzleLightObj.transform.SetParent(muzzlePoint.transform, false);
            muzzleLightObj.transform.localPosition = new Vector3(0f, 0f, 0.10f);
            Light muzzleLight = muzzleLightObj.AddComponent<Light>();
            muzzleLight.type = LightType.Point;
            muzzleLight.color = new Color(1.0f, 0.70f, 0.25f);
            muzzleLight.intensity = 18f;
            muzzleLight.range = 12f;
            muzzleLight.enabled = false;

            // --- RIGHT-SIDE SHELL EJECTION PORT ---
            GameObject ejectPoint = new GameObject("ShellEjectPoint");
            ejectPoint.transform.SetParent(modelRoot.transform, false);
            ejectPoint.transform.localPosition = new Vector3(0.024f, 0.034f, 0.092f);
            ejectPoint.transform.localRotation = Quaternion.identity;

            // --- RIGGED [FPS Female Arms].fbx WITH SHOTGUN IK & HAND RELOAD ANIMATOR ---
            GameObject fpsHands = BuildShotgunSkinnedFpsArmsHierarchy(
                modelRoot.transform,
                pump,
                inserter,
                trigger,
                out ShotgunFpsArmsAnimator shotgunArmsAnim);
            if (fpsHands != null)
            {
                fpsHands.SetActive(false);
            }

            // --- WORLD PICKUP HIGHLIGHT (subtle light only, no yellow disc) ---
            GameObject pickupGlow = new GameObject("PickupGlow");
            pickupGlow.transform.SetParent(root.transform, false);
            pickupGlow.transform.localPosition = new Vector3(0f, finalBounds.min.y - 0.03f, finalBounds.center.z);

            GameObject glowLightObj = new GameObject("PickupLight");
            glowLightObj.transform.SetParent(pickupGlow.transform, false);
            glowLightObj.transform.localPosition = new Vector3(0f, 0.16f, 0f);
            Light glowLight = glowLightObj.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(1.0f, 0.80f, 0.36f);
            glowLight.intensity = 1.9f;
            glowLight.range = 3.0f;

            // --- COLLIDERS, RIGIDBODY, AUDIO & SHOTGUN COMPONENT ---
            BoxCollider solidCol = root.AddComponent<BoxCollider>();
            solidCol.center = finalBounds.center;
            solidCol.size = new Vector3(
                Mathf.Max(0.08f, finalBounds.size.x + 0.02f),
                Mathf.Max(0.14f, finalBounds.size.y + 0.02f),
                Mathf.Max(0.76f, finalBounds.size.z + 0.02f));

            SphereCollider pickupTrigger = root.AddComponent<SphereCollider>();
            pickupTrigger.isTrigger = true;
            pickupTrigger.center = finalBounds.center;
            pickupTrigger.radius = 0.55f;

            Rigidbody rb = root.AddComponent<Rigidbody>();
            rb.mass = 2.8f;
            rb.isKinematic = true;
            rb.collisionDetectionMode = CollisionDetectionMode.Continuous;

            AudioSource audioSrc = root.AddComponent<AudioSource>();
            audioSrc.playOnAwake = false;
            audioSrc.spatialBlend = 0.7f;

            ShotgunWeapon shotgun = root.AddComponent<ShotgunWeapon>();
            SerializedObject sgSo = new SerializedObject(shotgun);
            sgSo.FindProperty("weaponName").stringValue = "Shotgun 12G";
            sgSo.FindProperty("damage").floatValue = 112f; // 8 pellets x 14 dmg
            sgSo.FindProperty("fireRate").floatValue = 0.72f;
            sgSo.FindProperty("maxRange").floatValue = 65f;
            sgSo.FindProperty("hitImpulse").floatValue = 22f;
            sgSo.FindProperty("magazineSize").intValue = 6;
            sgSo.FindProperty("reserveAmmo").intValue = 24;
            sgSo.FindProperty("hipLocalPosition").vector3Value = new Vector3(0.19f, -0.145f, 0.32f);
            sgSo.FindProperty("adsLocalPosition").vector3Value = new Vector3(0f, -sightY - 0.008f, 0.24f);
            sgSo.FindProperty("recoilKickBack").floatValue = 0.088f;
            sgSo.FindProperty("recoilKickUpAngle").floatValue = 18.5f;
            sgSo.FindProperty("cameraRecoilPitch").floatValue = 4.2f;

            sgSo.FindProperty("muzzlePoint").objectReferenceValue = muzzlePoint.transform;
            sgSo.FindProperty("muzzleFlashObject").objectReferenceValue = muzzleFlash;
            sgSo.FindProperty("muzzleFlashLight").objectReferenceValue = muzzleLight;
            sgSo.FindProperty("pickupHighlightObject").objectReferenceValue = pickupGlow;
            sgSo.FindProperty("equippedVisualsObject").objectReferenceValue = fpsHands;

            sgSo.FindProperty("pumpTransform").objectReferenceValue = pump;
            sgSo.FindProperty("triggerTransform").objectReferenceValue = trigger;
            sgSo.FindProperty("inserterTransform").objectReferenceValue = inserter;
            sgSo.FindProperty("shellTemplateObject").objectReferenceValue = shellTemplate != null ? shellTemplate.gameObject : null;
            sgSo.FindProperty("shellEjectPoint").objectReferenceValue = ejectPoint.transform;
            sgSo.FindProperty("fpsArmsAnimator").objectReferenceValue = shotgunArmsAnim;
            ApplyShotgunAudioClipProperties(sgSo);
            sgSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, ShotgunPrefabPath);
            Object.DestroyImmediate(root);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Until 5 AM] Built Shotgun_12G prefab (length={finalBounds.size.z:F3}m, sightY={sightY:F3}m, boreY={boreY:F3}m).");
            return savedPrefab;
        }

        private static void ApplyShotgunAudioClipProperties(SerializedObject sgSo)
        {
            AudioClip sgShootClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/Shotgun fire.mp3");
            AudioClip sgDryFireClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/DryFire Shotgun.mp3");
            AudioClip sgShellClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/Shotgun ShellInsert.mp3");
            AudioClip sgPumpClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/Shotgun PumpRack.mp3");
            AudioClip sgPickupClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/pickup.mp3");

            if (sgShootClip != null) sgSo.FindProperty("shootClip").objectReferenceValue = sgShootClip;
            if (sgDryFireClip != null) sgSo.FindProperty("dryFireClip").objectReferenceValue = sgDryFireClip;
            if (sgShellClip != null) sgSo.FindProperty("shellInsertClip").objectReferenceValue = sgShellClip;
            if (sgPumpClip != null) sgSo.FindProperty("pumpRackClip").objectReferenceValue = sgPumpClip;
            if (sgPickupClip != null) sgSo.FindProperty("pickupClip").objectReferenceValue = sgPickupClip;
        }

        private static void WireRevolverShellInsertClipInPrefab(string prefabPath)
        {
            AudioClip shellClip = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Sound/Revolver ShellInsert.mp3");
            if (shellClip == null) return;

            GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
            if (contents == null) return;
            try
            {
                RevolverWeapon rev = contents.GetComponent<RevolverWeapon>();
                if (rev != null)
                {
                    SerializedObject revSo = new SerializedObject(rev);
                    revSo.FindProperty("shellInsertClip").objectReferenceValue = shellClip;
                    revSo.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void RemoveGlowDiscFromPrefab(string prefabPath)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
            if (contents == null) return;
            try
            {
                bool modified = false;
                Transform glowDisc = FindChildRecursive(contents.transform, "GlowDisc");
                while (glowDisc != null)
                {
                    Object.DestroyImmediate(glowDisc.gameObject);
                    modified = true;
                    glowDisc = FindChildRecursive(contents.transform, "GlowDisc");
                }
                if (modified)
                {
                    PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void EnsurePlayerHealthInPrefab(string prefabPath)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
            if (contents == null) return;
            try
            {
                PlayerHealth health = contents.GetComponent<PlayerHealth>();
                if (health == null)
                {
                    health = contents.AddComponent<PlayerHealth>();
                }

                FirstPersonController fps = contents.GetComponent<FirstPersonController>();
                WeaponHUD hud = contents.GetComponent<WeaponHUD>();
                if (hud != null)
                {
                    SerializedObject hudSo = new SerializedObject(hud);
                    hudSo.FindProperty("playerController").objectReferenceValue = fps;
                    hudSo.FindProperty("playerHealth").objectReferenceValue = health;
                    hudSo.ApplyModifiedPropertiesWithoutUndo();
                }

                PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static void EnsurePlayerHealthInActiveScene()
        {
            FirstPersonController[] players = Object.FindObjectsByType<FirstPersonController>();
            bool modifiedScene = false;
            foreach (FirstPersonController fps in players)
            {
                if (fps == null || fps.gameObject == null) continue;
                PlayerHealth health = fps.GetComponent<PlayerHealth>();
                if (health == null)
                {
                    health = fps.gameObject.AddComponent<PlayerHealth>();
                    modifiedScene = true;
                }

                WeaponHUD hud = fps.GetComponent<WeaponHUD>();
                if (hud != null)
                {
                    SerializedObject hudSo = new SerializedObject(hud);
                    if (hudSo.FindProperty("playerController").objectReferenceValue == null)
                    {
                        hudSo.FindProperty("playerController").objectReferenceValue = fps;
                        modifiedScene = true;
                    }
                    if (hudSo.FindProperty("playerHealth").objectReferenceValue == null)
                    {
                        hudSo.FindProperty("playerHealth").objectReferenceValue = health;
                        modifiedScene = true;
                    }
                    hudSo.ApplyModifiedPropertiesWithoutUndo();
                }
            }

            if (modifiedScene)
            {
                Scene activeScene = SceneManager.GetActiveScene();
                if (activeScene.IsValid())
                {
                    EditorSceneManager.MarkSceneDirty(activeScene);
                }
            }
        }

        private static void WireShotgunAudioClipsInPrefab(string prefabPath)
        {
            GameObject contents = PrefabUtility.LoadPrefabContents(prefabPath);
            if (contents == null) return;
            try
            {
                ShotgunWeapon sg = contents.GetComponent<ShotgunWeapon>();
                if (sg != null)
                {
                    SerializedObject sgSo = new SerializedObject(sg);
                    ApplyShotgunAudioClipProperties(sgSo);
                    sgSo.ApplyModifiedPropertiesWithoutUndo();
                    PrefabUtility.SaveAsPrefabAsset(contents, prefabPath);
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }

        private static Material CreateOrUpdateShotgunPbrMaterial()
        {
            string colorPath = ShotgunTexFolder + "/shotgunColor.png";
            string normalPath = ShotgunTexFolder + "/shotgunNormal.png";
            string metallicPath = ShotgunTexFolder + "/shotgunMetallic.png";
            string roughnessPath = ShotgunTexFolder + "/shotgunRoughness.png";
            string aoPath = ShotgunTexFolder + "/shotgunAO.png";

            if (AssetImporter.GetAtPath(normalPath) is TextureImporter normalImp && normalImp.textureType != TextureImporterType.NormalMap)
            {
                normalImp.textureType = TextureImporterType.NormalMap;
                normalImp.SaveAndReimport();
            }

            string packedAssetPath = $"{MaterialFolder}/shotgunMetallicSmoothness.png";
            Texture2D packedTex = BuildPackedMetallicSmoothnessTexture(metallicPath, roughnessPath, packedAssetPath);

            Texture2D colorTex = AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath);
            Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            Texture2D aoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath);

            Material mat = CreateUrpLitMaterial("M_ShotgunPBR", Color.white, 0.82f, 1.0f);
            if (colorTex != null) mat.SetTexture("_BaseMap", colorTex);
            if (normalTex != null)
            {
                mat.SetTexture("_BumpMap", normalTex);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (packedTex != null)
            {
                mat.SetTexture("_MetallicGlossMap", packedTex);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Metallic", 1.0f);
                mat.SetFloat("_Smoothness", 0.82f);
            }
            if (aoTex != null)
            {
                mat.SetTexture("_OcclusionMap", aoTex);
                mat.SetFloat("_OcclusionStrength", 1.0f);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildShotgunSkinnedFpsArmsHierarchy(
            Transform modelRoot,
            Transform pump,
            Transform inserter,
            Transform trigger,
            out ShotgunFpsArmsAnimator armsAnimator)
        {
            armsAnimator = null;
            GameObject armsFbx = AssetDatabase.LoadAssetAtPath<GameObject>(FpsArmsFbxPath);
            if (armsFbx == null)
            {
                Debug.LogWarning($"[Until 5 AM] FPS Arms FBX not found at {FpsArmsFbxPath} for Shotgun.");
                return null;
            }

            Material armsMat = CreateOrUpdateFpsArmsMaterial();

            GameObject handsRoot = new GameObject("FPSHands");
            handsRoot.transform.SetParent(modelRoot, false);
            handsRoot.transform.localPosition = Vector3.zero;
            handsRoot.transform.localRotation = Quaternion.identity;
            handsRoot.transform.localScale = Vector3.one;

            GameObject armsInstance = (GameObject)PrefabUtility.InstantiatePrefab(armsFbx);
            armsInstance.name = "FPS_Female_Arms_Model";
            armsInstance.transform.SetParent(handsRoot.transform, false);
            armsInstance.transform.localPosition = new Vector3(-0.05f, -1.58f, -0.42f);
            armsInstance.transform.localRotation = Quaternion.Euler(0f, 222f, 0f);
            armsInstance.transform.localScale = Vector3.one * 0.94f;

            foreach (Animator anim in armsInstance.GetComponentsInChildren<Animator>(true))
            {
                if (anim != null) anim.enabled = false;
            }
            foreach (SkinnedMeshRenderer smr in armsInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null) continue;
                smr.sharedMaterial = armsMat;
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            foreach (MeshRenderer mr in armsInstance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                mr.sharedMaterial = armsMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            armsAnimator = handsRoot.AddComponent<ShotgunFpsArmsAnimator>();
            SerializedObject animSo = new SerializedObject(armsAnimator);
            animSo.FindProperty("armsRigRoot").objectReferenceValue = armsInstance.transform;
            animSo.FindProperty("weaponModelRoot").objectReferenceValue = modelRoot;
            animSo.FindProperty("pumpTransform").objectReferenceValue = pump;
            animSo.FindProperty("inserterTransform").objectReferenceValue = inserter;
            animSo.FindProperty("triggerTransform").objectReferenceValue = trigger;
            animSo.ApplyModifiedPropertiesWithoutUndo();

            return handsRoot;
        }

        private static void PlaceShotgunPickupBesideRevolverInActiveScene(GameObject shotgunPrefab)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (!activeScene.IsValid()) return;

            GameObject showcaseRoot = GameObject.Find("WeaponShowcase_Root");
            Transform parent = showcaseRoot != null ? showcaseRoot.transform : null;

            Vector3 cratePos;
            GameObject revCrate = GameObject.Find("WeaponCrate_Front");
            if (revCrate != null)
            {
                cratePos = revCrate.transform.position + new Vector3(-2.1f, 0f, 0f);
                cratePos.y = SampleSurfaceY(cratePos.x, cratePos.z, revCrate.transform.position.y - 0.42f);
            }
            else
            {
                bool isThaiHouse = GameObject.Find("ThaiHouseMap_Root") != null;
                cratePos = isThaiHouse ? new Vector3(-1.15f, 0f, -8.2f) : new Vector3(1.35f, 0f, -1.6f);
                cratePos.y = SampleSurfaceY(cratePos.x, cratePos.z, 0f);
            }

            Material crateMat = CreateUrpLitMaterial("M_WeaponCrateWood", new Color(0.42f, 0.27f, 0.15f), 0.2f, 0f);
            if (GameObject.Find("WeaponCrate_Shotgun") == null)
            {
                CreateWoodenPedestal(parent, "WeaponCrate_Shotgun", cratePos, crateMat);
            }

            SpawnPistolInstance(
                shotgunPrefab,
                parent,
                "Shotgun_12G_Pickup",
                cratePos + new Vector3(0f, 1.00f, 0f),
                Quaternion.Euler(0f, 35f, 0f));

            EditorSceneManager.MarkSceneDirty(activeScene);
        }

        private static Material CreateOrUpdateRevolverPbrMaterial()
        {
            string colorPath = RevolverTexFolder + "/revolverColor.png";
            string normalPath = RevolverTexFolder + "/revolverNormal.png";
            string metallicPath = RevolverTexFolder + "/revolverMetallic.png";
            string roughnessPath = RevolverTexFolder + "/revolverRoughness.png";
            string aoPath = RevolverTexFolder + "/revolverAO.png";

            // Ensure normal map is properly imported as NormalMap
            if (AssetImporter.GetAtPath(normalPath) is TextureImporter normalImp && normalImp.textureType != TextureImporterType.NormalMap)
            {
                normalImp.textureType = TextureImporterType.NormalMap;
                normalImp.SaveAndReimport();
            }

            // Pack Metallic (R) + Smoothness = 1 - Roughness (A) into URP _MetallicGlossMap
            string packedAssetPath = $"{MaterialFolder}/revolverMetallicSmoothness.png";
            Texture2D packedTex = BuildPackedMetallicSmoothnessTexture(metallicPath, roughnessPath, packedAssetPath);

            Texture2D colorTex = AssetDatabase.LoadAssetAtPath<Texture2D>(colorPath);
            Texture2D normalTex = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
            Texture2D aoTex = AssetDatabase.LoadAssetAtPath<Texture2D>(aoPath);

            Material mat = CreateUrpLitMaterial("M_RevolverPBR", Color.white, 0.85f, 1.0f);
            if (colorTex != null) mat.SetTexture("_BaseMap", colorTex);
            if (normalTex != null)
            {
                mat.SetTexture("_BumpMap", normalTex);
                mat.SetFloat("_BumpScale", 1.0f);
                mat.EnableKeyword("_NORMALMAP");
            }
            if (packedTex != null)
            {
                mat.SetTexture("_MetallicGlossMap", packedTex);
                mat.EnableKeyword("_METALLICSPECGLOSSMAP");
                mat.SetFloat("_Metallic", 1.0f);
                mat.SetFloat("_Smoothness", 0.85f);
            }
            if (aoTex != null)
            {
                mat.SetTexture("_OcclusionMap", aoTex);
                mat.SetFloat("_OcclusionStrength", 1.0f);
            }

            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateOrUpdateFpsArmsMaterial()
        {
            Texture2D colorTex = AssetDatabase.LoadAssetAtPath<Texture2D>(FpsArmsTexPath);
            Material mat = CreateUrpLitMaterial("M_FPSFemaleArms", Color.white, 0.30f, 0.0f);
            if (colorTex != null)
            {
                mat.SetTexture("_BaseMap", colorTex);
                mat.SetTexture("_MainTex", colorTex);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static GameObject BuildRevolverSkinnedFpsArmsHierarchy(
            Transform modelRoot,
            Transform frontHinge,
            Transform chamber,
            Transform release,
            Transform unloader,
            Transform trigger,
            out RevolverFpsArmsAnimator armsAnimator)
        {
            armsAnimator = null;
            GameObject armsFbx = AssetDatabase.LoadAssetAtPath<GameObject>(FpsArmsFbxPath);
            if (armsFbx == null)
            {
                Debug.LogWarning($"[Until 5 AM] FPS Arms FBX not found at {FpsArmsFbxPath}; falling back to procedural hands.");
                return null;
            }

            Material armsMat = CreateOrUpdateFpsArmsMaterial();

            GameObject handsRoot = new GameObject("FPSHands");
            handsRoot.transform.SetParent(modelRoot, false);
            handsRoot.transform.localPosition = Vector3.zero;
            handsRoot.transform.localRotation = Quaternion.identity;
            handsRoot.transform.localScale = Vector3.one;

            GameObject armsInstance = (GameObject)PrefabUtility.InstantiatePrefab(armsFbx);
            armsInstance.name = "FPS_Female_Arms_Model";
            armsInstance.transform.SetParent(handsRoot.transform, false);
            armsInstance.transform.localPosition = new Vector3(-0.06f, -1.61f, -0.58f);
            armsInstance.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            armsInstance.transform.localScale = Vector3.one * 0.94f;

            // Disable Animator so procedural 2-bone IK & finger reload choreography drives the rig directly
            foreach (Animator anim in armsInstance.GetComponentsInChildren<Animator>(true))
            {
                if (anim != null) anim.enabled = false;
            }

            // Apply URP material & configure FPS viewmodel SkinnedMeshRenderers
            foreach (SkinnedMeshRenderer smr in armsInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (smr == null) continue;
                smr.sharedMaterial = armsMat;
                smr.updateWhenOffscreen = true;
                smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            foreach (MeshRenderer mr in armsInstance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (mr == null) continue;
                mr.sharedMaterial = armsMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            armsAnimator = handsRoot.AddComponent<RevolverFpsArmsAnimator>();
            SerializedObject animSo = new SerializedObject(armsAnimator);
            animSo.FindProperty("armsRigRoot").objectReferenceValue = armsInstance.transform;
            animSo.FindProperty("weaponModelRoot").objectReferenceValue = modelRoot;
            animSo.FindProperty("frontHinge").objectReferenceValue = frontHinge;
            animSo.FindProperty("chamberTransform").objectReferenceValue = chamber;
            animSo.FindProperty("releaseTransform").objectReferenceValue = release;
            animSo.FindProperty("unloaderTransform").objectReferenceValue = unloader;
            animSo.FindProperty("triggerTransform").objectReferenceValue = trigger;
            animSo.ApplyModifiedPropertiesWithoutUndo();

            return handsRoot;
        }

        private static Texture2D BuildPackedMetallicSmoothnessTexture(string metallicAssetPath, string roughnessAssetPath, string outputAssetPath)
        {
            string cwd = Directory.GetCurrentDirectory();
            string metFull = Path.Combine(cwd, metallicAssetPath);
            string roughFull = Path.Combine(cwd, roughnessAssetPath);
            if (!File.Exists(metFull) || !File.Exists(roughFull)) return null;

            Texture2D metTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            Texture2D roughTex = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            metTex.LoadImage(File.ReadAllBytes(metFull));
            roughTex.LoadImage(File.ReadAllBytes(roughFull));

            int w = metTex.width;
            int h = metTex.height;
            Color32[] metPixels = metTex.GetPixels32();
            Color32[] roughPixels = (roughTex.width == w && roughTex.height == h) ? roughTex.GetPixels32() : null;
            Color32[] packed = new Color32[w * h];

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int idx = y * w + x;
                    byte m = metPixels[idx].r;
                    byte rByte = roughPixels != null
                        ? roughPixels[idx].r
                        : (byte)Mathf.RoundToInt(roughTex.GetPixelBilinear(x / (float)w, y / (float)h).r * 255f);
                    byte smooth = (byte)(255 - rByte);
                    packed[idx] = new Color32(m, m, m, smooth);
                }
            }

            Texture2D outTex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
            outTex.SetPixels32(packed);
            outTex.Apply();

            string outFull = Path.Combine(cwd, outputAssetPath);
            File.WriteAllBytes(outFull, outTex.EncodeToPNG());

            Object.DestroyImmediate(metTex);
            Object.DestroyImmediate(roughTex);
            Object.DestroyImmediate(outTex);

            AssetDatabase.ImportAsset(outputAssetPath, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(outputAssetPath) is TextureImporter imp)
            {
                imp.sRGBTexture = false;
                imp.alphaSource = TextureImporterAlphaSource.FromInput;
                imp.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(outputAssetPath);
        }

        private static GameObject BuildRevolverFpsHandsHierarchy(
            Transform parent,
            Bounds revolverBounds,
            Vector3 triggerPos,
            Mesh forearmMesh,
            Mesh wristMesh,
            Mesh palmMesh,
            Mesh fingersMesh,
            Mesh thumbMesh,
            Mesh fingerMesh,
            Material sleeveMat,
            Material gloveMat,
            Material gloveAccentMat)
        {
            GameObject handsRoot = new GameObject("FPSHands");
            handsRoot.transform.SetParent(parent, false);

            // Anchor hands cleanly to the revolver's grip (just behind the trigger guard)
            Vector3 gripCenter = new Vector3(0f, revolverBounds.min.y + 0.048f, triggerPos.z - 0.052f);

            // --- RIGHT HAND & FOREARM (Firing Hand) ---
            GameObject rightGroup = new GameObject("RightArm");
            rightGroup.transform.SetParent(handsRoot.transform, false);

            AddViewmodelPart("RightPalm", rightGroup.transform, palmMesh, gloveMat,
                gripCenter + new Vector3(0.019f, 0.002f, -0.008f), new Vector3(18f, -10f, 0f), Vector3.one);
            AddViewmodelPart("RightBackstrap", rightGroup.transform, fingersMesh, gloveAccentMat,
                gripCenter + new Vector3(0.003f, 0.002f, -0.026f), new Vector3(18f, 0f, 0f), new Vector3(0.82f, 0.96f, 0.72f));
            AddViewmodelPart("RightGripFingers", rightGroup.transform, fingersMesh, gloveMat,
                gripCenter + new Vector3(0.001f, -0.012f, 0.022f), new Vector3(18f, 0f, 0f), new Vector3(0.95f, 0.90f, 0.92f));
            AddViewmodelPart("RightTriggerFinger_Base", rightGroup.transform, fingerMesh, gloveMat,
                new Vector3(0.022f, triggerPos.y - 0.012f, triggerPos.z - 0.022f), new Vector3(4f, -14f, 0f), new Vector3(1.0f, 1.0f, 1.15f));
            AddViewmodelPart("RightTriggerFinger_Tip", rightGroup.transform, fingerMesh, gloveMat,
                new Vector3(0.012f, triggerPos.y - 0.014f, triggerPos.z + 0.002f), new Vector3(0f, -50f, 0f), new Vector3(0.88f, 0.88f, 0.78f));
            AddViewmodelPart("RightThumb", rightGroup.transform, thumbMesh, gloveMat,
                gripCenter + new Vector3(-0.021f, 0.024f, 0.010f), new Vector3(-8f, 12f, 10f), Vector3.one);
            AddViewmodelPart("RightWrist", rightGroup.transform, wristMesh, gloveAccentMat,
                gripCenter + new Vector3(0.025f, -0.032f, -0.062f), new Vector3(-18f, -14f, 0f), Vector3.one);
            AddViewmodelPart("RightForearm", rightGroup.transform, forearmMesh, sleeveMat,
                gripCenter + new Vector3(0.085f, -0.108f, -0.205f), new Vector3(-23f, -18f, -8f), Vector3.one);

            // --- LEFT HAND & FOREARM (Support Hand, lowered cleanly so open top-break cylinder stays unobstructed) ---
            GameObject leftGroup = new GameObject("LeftArm");
            leftGroup.transform.SetParent(handsRoot.transform, false);

            AddViewmodelPart("LeftPalm", leftGroup.transform, palmMesh, gloveMat,
                gripCenter + new Vector3(-0.026f, -0.006f, 0.006f), new Vector3(16f, 14f, 6f), new Vector3(1.05f, 1.0f, 1.04f));
            AddViewmodelPart("LeftSupportFingers", leftGroup.transform, fingersMesh, gloveAccentMat,
                gripCenter + new Vector3(0.000f, -0.019f, 0.038f), new Vector3(16f, -8f, 0f), new Vector3(1.04f, 0.92f, 0.85f));
            AddViewmodelPart("LeftThumb", leftGroup.transform, thumbMesh, gloveMat,
                gripCenter + new Vector3(-0.024f, 0.026f, 0.044f), new Vector3(-2f, 6f, 4f), new Vector3(1.0f, 1.0f, 1.12f));
            AddViewmodelPart("LeftWrist", leftGroup.transform, wristMesh, gloveAccentMat,
                gripCenter + new Vector3(-0.056f, -0.040f, -0.054f), new Vector3(-16f, 26f, 12f), Vector3.one);
            AddViewmodelPart("LeftForearm", leftGroup.transform, forearmMesh, sleeveMat,
                gripCenter + new Vector3(-0.165f, -0.115f, -0.188f), new Vector3(-20f, 32f, 14f), Vector3.one);

            return handsRoot;
        }

        private static GameObject BuildUnarmedFpsArmsHierarchy(Transform parent)
        {
            GameObject armsRoot = new GameObject("UnarmedFPSArms");
            armsRoot.transform.SetParent(parent, false);
            armsRoot.transform.localPosition = Vector3.zero;
            armsRoot.transform.localRotation = Quaternion.identity;

            // Prefer rigged [FPS Female Arms].fbx so unarmed arms match the weapon FPS arms
            GameObject armsFbx = AssetDatabase.LoadAssetAtPath<GameObject>(FpsArmsFbxPath);
            if (armsFbx != null)
            {
                Material armsMat = CreateOrUpdateFpsArmsMaterial();
                GameObject armsInstance = (GameObject)PrefabUtility.InstantiatePrefab(armsFbx);
                armsInstance.name = "FPS_Female_Arms_Model";
                armsInstance.transform.SetParent(armsRoot.transform, false);
                armsInstance.transform.localPosition = new Vector3(0f, -1.78f, -0.06f);
                armsInstance.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
                armsInstance.transform.localScale = Vector3.one * 0.94f;

                foreach (Animator anim in armsInstance.GetComponentsInChildren<Animator>(true))
                {
                    if (anim != null) anim.enabled = false;
                }
                foreach (SkinnedMeshRenderer smr in armsInstance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if (smr == null) continue;
                    smr.sharedMaterial = armsMat;
                    smr.updateWhenOffscreen = true;
                    smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                foreach (MeshRenderer mr in armsInstance.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (mr == null) continue;
                    mr.sharedMaterial = armsMat;
                    mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }

                return armsRoot;
            }

            // Fallback procedural arms if FBX is missing
            Mesh fpsForearmMesh = LoadOrCreateMesh("FPS_Forearm",
                () => PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Forearm", 0.088f, 0.082f, 0.062f, 0.056f, 0.28f, 0.30f));
            Mesh fpsWristMesh = LoadOrCreateMesh("FPS_Wrist",
                () => PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Wrist", 0.062f, 0.054f, 0.052f, 0.044f, 0.075f, 0.30f));
            Mesh fpsPalmMesh = LoadOrCreateMesh("FPS_Palm",
                () => PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Palm", 0.028f, 0.066f, 0.024f, 0.060f, 0.068f, 0.28f));
            Mesh fpsFingersMesh = LoadOrCreateMesh("FPS_FingersBlock",
                () => PistolModelMeshGenerator.CreateChamferedBarMesh("FPS_FingersBlock", 0.046f, 0.058f, 0.024f, 0.006f, 0.006f));
            Mesh fpsThumbMesh = LoadOrCreateMesh("FPS_Thumb",
                () => PistolModelMeshGenerator.CreateTaperedLimbMesh("FPS_Thumb", 0.017f, 0.018f, 0.013f, 0.014f, 0.052f, 0.32f));

            Material sleeveMat = CreateUrpLitMaterial("M_FPSSleeveJacket", new Color(0.12f, 0.14f, 0.18f), 0.16f, 0.02f);
            Material gloveMat = CreateUrpLitMaterial("M_FPSGloveDark", new Color(0.14f, 0.14f, 0.15f), 0.28f, 0.06f);
            Material gloveAccentMat = CreateUrpLitMaterial("M_FPSGloveAccent", new Color(0.22f, 0.23f, 0.25f), 0.36f, 0.10f);

            // --- RIGHT UNARMED ARM ---
            GameObject rightArm = new GameObject("RightArm");
            rightArm.transform.SetParent(armsRoot.transform, false);

            AddViewmodelPart("RightForearm", rightArm.transform, fpsForearmMesh, sleeveMat,
                new Vector3(0.27f, -0.28f, 0.19f), new Vector3(-20f, -20f, -12f), Vector3.one);
            AddViewmodelPart("RightWrist", rightArm.transform, fpsWristMesh, gloveAccentMat,
                new Vector3(0.215f, -0.218f, 0.335f), new Vector3(-14f, -18f, -14f), Vector3.one);
            AddViewmodelPart("RightPalm", rightArm.transform, fpsPalmMesh, gloveMat,
                new Vector3(0.192f, -0.200f, 0.392f), new Vector3(-8f, -16f, -26f), Vector3.one);
            AddViewmodelPart("RightFingers", rightArm.transform, fpsFingersMesh, gloveAccentMat,
                new Vector3(0.180f, -0.208f, 0.432f), new Vector3(18f, -16f, -26f), new Vector3(0.75f, 0.92f, 1.0f));
            AddViewmodelPart("RightThumb", rightArm.transform, fpsThumbMesh, gloveMat,
                new Vector3(0.162f, -0.180f, 0.402f), new Vector3(-12f, -34f, 16f), Vector3.one);

            // --- LEFT UNARMED ARM ---
            GameObject leftArm = new GameObject("LeftArm");
            leftArm.transform.SetParent(armsRoot.transform, false);

            AddViewmodelPart("LeftForearm", leftArm.transform, fpsForearmMesh, sleeveMat,
                new Vector3(-0.27f, -0.28f, 0.19f), new Vector3(-20f, 20f, 12f), Vector3.one);
            AddViewmodelPart("LeftWrist", leftArm.transform, fpsWristMesh, gloveAccentMat,
                new Vector3(-0.215f, -0.218f, 0.335f), new Vector3(-14f, 18f, 14f), Vector3.one);
            AddViewmodelPart("LeftPalm", leftArm.transform, fpsPalmMesh, gloveMat,
                new Vector3(-0.192f, -0.200f, 0.392f), new Vector3(-8f, 16f, 26f), Vector3.one);
            AddViewmodelPart("LeftFingers", leftArm.transform, fpsFingersMesh, gloveAccentMat,
                new Vector3(-0.180f, -0.208f, 0.432f), new Vector3(18f, 16f, 26f), new Vector3(0.75f, 0.92f, 1.0f));
            AddViewmodelPart("LeftThumb", leftArm.transform, fpsThumbMesh, gloveMat,
                new Vector3(-0.162f, -0.180f, 0.402f), new Vector3(-12f, 34f, -16f), Vector3.one);

            return armsRoot;
        }

        private static Bounds CalculateHierarchyBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool initialized = false;
            Bounds bounds = new Bounds(root.transform.position, Vector3.zero);
            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                if (!initialized)
                {
                    bounds = r.bounds;
                    initialized = true;
                }
                else
                {
                    bounds.Encapsulate(r.bounds);
                }
            }
            return bounds;
        }

        private static Transform FindChildRecursive(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform c = parent.GetChild(i);
                if (c.name == name) return c;
                Transform found = FindChildRecursive(c, name);
                if (found != null) return found;
            }
            return null;
        }

        private static Mesh LoadOrCreateMesh(string assetName, System.Func<Mesh> creator)
        {
            string path = $"{MeshFolder}/{assetName}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            return SaveMeshAsset(assetName, creator());
        }

        /// <summary>
        /// Builds the First-Person Player prefab starting UNARMED with visible FPS arms/hands.
        /// Walking up to a weapon and pressing [E] hides the empty arms and equips that weapon.
        /// </summary>
        public static GameObject CreateOrUpdatePlayerPrefab()
        {
            EnsureFolders();

            GameObject player = new GameObject("Player_FPS");
            player.tag = "Player";

            CharacterController cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.36f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.42f;
            cc.slopeLimit = 52f;
            cc.skinWidth = 0.04f;

            GameObject camPivot = new GameObject("CameraPivot");
            camPivot.transform.SetParent(player.transform, false);
            camPivot.transform.localPosition = new Vector3(0f, 1.62f, 0f);

            GameObject camObj = new GameObject("PlayerCamera");
            camObj.tag = "MainCamera";
            camObj.transform.SetParent(camPivot.transform, false);
            camObj.transform.localPosition = Vector3.zero;

            Camera cam = camObj.AddComponent<Camera>();
            cam.fieldOfView = 62f;
            cam.nearClipPlane = 0.04f; // Prevents FPS arms/weapons from clipping near plane
            cam.farClipPlane = 260f;

            UniversalAdditionalCameraData urpCam = camObj.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;

            camObj.AddComponent<AudioListener>();

            // Empty FPS arms visible while unarmed (auto-hidden when holding any weapon)
            GameObject unarmedArms = BuildUnarmedFpsArmsHierarchy(camObj.transform);

            GameObject weaponHolder = new GameObject("WeaponHolder");
            weaponHolder.transform.SetParent(camObj.transform, false);
            weaponHolder.transform.localPosition = Vector3.zero;

            FirstPersonController fps = player.AddComponent<FirstPersonController>();
            SerializedObject fpsSo = new SerializedObject(fps);
            fpsSo.FindProperty("cameraPivot").objectReferenceValue = camPivot.transform;
            fpsSo.FindProperty("playerCamera").objectReferenceValue = cam;
            fpsSo.ApplyModifiedPropertiesWithoutUndo();

            PlayerWeaponInteractor interactor = player.AddComponent<PlayerWeaponInteractor>();
            SerializedObject interSo = new SerializedObject(interactor);
            interSo.FindProperty("playerController").objectReferenceValue = fps;
            interSo.FindProperty("playerCamera").objectReferenceValue = cam;
            interSo.FindProperty("weaponHolder").objectReferenceValue = weaponHolder.transform;
            interSo.FindProperty("startingGun").objectReferenceValue = null;
            interSo.FindProperty("autoEquipChildGunOnStart").boolValue = false;
            interSo.ApplyModifiedPropertiesWithoutUndo();

            UnarmedArmsController armsCtrl = player.AddComponent<UnarmedArmsController>();
            SerializedObject armsSo = new SerializedObject(armsCtrl);
            armsSo.FindProperty("playerController").objectReferenceValue = fps;
            armsSo.FindProperty("weaponInteractor").objectReferenceValue = interactor;
            armsSo.FindProperty("unarmedArmsRoot").objectReferenceValue = unarmedArms.transform;
            armsSo.ApplyModifiedPropertiesWithoutUndo();

            PlayerHealth health = player.AddComponent<PlayerHealth>();

            WeaponHUD hud = player.AddComponent<WeaponHUD>();
            SerializedObject hudSo = new SerializedObject(hud);
            hudSo.FindProperty("interactor").objectReferenceValue = interactor;
            hudSo.FindProperty("playerController").objectReferenceValue = fps;
            hudSo.FindProperty("playerHealth").objectReferenceValue = health;
            hudSo.ApplyModifiedPropertiesWithoutUndo();

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(player, PlayerPrefabPath);
            Object.DestroyImmediate(player);
            AssetDatabase.SaveAssets();
            return savedPrefab;
        }

        private static GameObject BuildFpsHandsHierarchy(
            Transform parent,
            Mesh forearmMesh,
            Mesh wristMesh,
            Mesh palmMesh,
            Mesh fingersMesh,
            Mesh thumbMesh,
            Mesh fingerMesh,
            Material sleeveMat,
            Material gloveMat,
            Material gloveAccentMat)
        {
            GameObject handsRoot = new GameObject("FPSHands");
            handsRoot.transform.SetParent(parent, false);

            // --- RIGHT HAND & FOREARM (Firing Hand) ---
            GameObject rightGroup = new GameObject("RightArm");
            rightGroup.transform.SetParent(handsRoot.transform, false);

            AddViewmodelPart("RightPalm", rightGroup.transform, palmMesh, gloveMat,
                new Vector3(0.017f, -0.014f, -0.076f), new Vector3(16f, -10f, 0f), Vector3.one);
            AddViewmodelPart("RightBackstrap", rightGroup.transform, fingersMesh, gloveAccentMat,
                new Vector3(0.004f, -0.013f, -0.095f), new Vector3(16f, 0f, 0f), new Vector3(0.78f, 0.96f, 0.72f));
            AddViewmodelPart("RightGripFingers", rightGroup.transform, fingersMesh, gloveMat,
                new Vector3(0.002f, -0.028f, -0.043f), new Vector3(16f, 0f, 0f), new Vector3(0.92f, 0.90f, 0.92f));
            AddViewmodelPart("RightTriggerFinger_Base", rightGroup.transform, fingerMesh, gloveMat,
                new Vector3(0.020f, 0.011f, -0.032f), new Vector3(2f, -12f, 0f), new Vector3(1.0f, 1.0f, 1.15f));
            AddViewmodelPart("RightTriggerFinger_Tip", rightGroup.transform, fingerMesh, gloveMat,
                new Vector3(0.011f, 0.009f, -0.007f), new Vector3(0f, -50f, 0f), new Vector3(0.88f, 0.88f, 0.78f));
            AddViewmodelPart("RightThumb", rightGroup.transform, thumbMesh, gloveMat,
                new Vector3(-0.019f, 0.008f, -0.056f), new Vector3(-8f, 12f, 10f), Vector3.one);
            AddViewmodelPart("RightWrist", rightGroup.transform, wristMesh, gloveAccentMat,
                new Vector3(0.022f, -0.044f, -0.130f), new Vector3(-18f, -14f, 0f), Vector3.one);
            AddViewmodelPart("RightForearm", rightGroup.transform, forearmMesh, sleeveMat,
                new Vector3(0.078f, -0.118f, -0.275f), new Vector3(-23f, -18f, -8f), Vector3.one);

            // --- LEFT HAND & FOREARM (Two-Handed Support Grip) ---
            GameObject leftGroup = new GameObject("LeftArm");
            leftGroup.transform.SetParent(handsRoot.transform, false);

            AddViewmodelPart("LeftPalm", leftGroup.transform, palmMesh, gloveMat,
                new Vector3(-0.024f, -0.020f, -0.062f), new Vector3(14f, 14f, 6f), new Vector3(1.05f, 1.0f, 1.04f));
            AddViewmodelPart("LeftSupportFingers", leftGroup.transform, fingersMesh, gloveAccentMat,
                new Vector3(0.001f, -0.033f, -0.027f), new Vector3(14f, -8f, 0f), new Vector3(1.02f, 0.94f, 0.85f));
            AddViewmodelPart("LeftThumb", leftGroup.transform, thumbMesh, gloveMat,
                new Vector3(-0.022f, 0.020f, -0.012f), new Vector3(-2f, 6f, 4f), new Vector3(1.0f, 1.0f, 1.15f));
            AddViewmodelPart("LeftWrist", leftGroup.transform, wristMesh, gloveAccentMat,
                new Vector3(-0.052f, -0.052f, -0.122f), new Vector3(-16f, 26f, 12f), Vector3.one);
            AddViewmodelPart("LeftForearm", leftGroup.transform, forearmMesh, sleeveMat,
                new Vector3(-0.155f, -0.125f, -0.255f), new Vector3(-20f, 32f, 14f), Vector3.one);

            return handsRoot;
        }

        private static GameObject AddViewmodelPart(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Vector3 localEuler, Vector3 localScale)
        {
            GameObject go = AddMeshPart(name, parent, mesh, mat, localPos, localEuler, localScale);
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        // --- Scene Placement Helpers ---

        private static GameObject SpawnPistolInstance(GameObject prefab, Transform parent, string name, Vector3 pos, Quaternion rot)
        {
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = name;
            if (parent != null) instance.transform.SetParent(parent, true);
            instance.transform.position = pos;
            instance.transform.rotation = rot;
            return instance;
        }

        private static void CreateWoodenPedestal(Transform parent, string name, Vector3 groundPos, Material woodMat)
        {
            GameObject crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.name = name;
            crate.transform.SetParent(parent, false);
            crate.transform.position = groundPos + new Vector3(0f, 0.42f, 0f);
            crate.transform.localScale = new Vector3(0.76f, 0.84f, 0.76f);
            crate.GetComponent<MeshRenderer>().sharedMaterial = woodMat;
        }

        private static void CreateShootingTarget(Transform parent, string name, Vector3 groundXZ)
        {
            float y = SampleSurfaceY(groundXZ.x, groundXZ.z, 0f);
            GameObject targetRoot = new GameObject(name);
            targetRoot.transform.SetParent(parent, false);
            targetRoot.transform.position = new Vector3(groundXZ.x, y, groundXZ.z);

            Material postMat = CreateUrpLitMaterial("M_TargetWoodPost", new Color(0.36f, 0.23f, 0.12f), 0.18f, 0f);
            Material boardMat = CreateUrpLitMaterial("M_TargetRed", new Color(0.82f, 0.18f, 0.16f), 0.25f, 0f);
            Material centerMat = CreateUrpLitMaterial("M_TargetWhite", new Color(0.95f, 0.94f, 0.90f), 0.25f, 0f);

            // Wooden stand post
            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cube);
            post.name = "StandPost";
            post.transform.SetParent(targetRoot.transform, false);
            post.transform.localPosition = new Vector3(0f, 0.65f, 0f);
            post.transform.localScale = new Vector3(0.12f, 1.30f, 0.12f);
            post.GetComponent<MeshRenderer>().sharedMaterial = postMat;

            // Shootable target board
            GameObject board = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            board.name = "TargetBoard";
            board.transform.SetParent(targetRoot.transform, false);
            board.transform.localPosition = new Vector3(0f, 1.48f, 0f);
            board.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            board.transform.localScale = new Vector3(0.75f, 0.04f, 0.75f);
            Object.DestroyImmediate(board.GetComponent<Collider>());
            MeshCollider boardCol = board.AddComponent<MeshCollider>();
            boardCol.sharedMesh = board.GetComponent<MeshFilter>().sharedMesh;
            board.GetComponent<MeshRenderer>().sharedMaterial = boardMat;

            GameObject innerRing = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            innerRing.name = "InnerRing";
            innerRing.transform.SetParent(board.transform, false);
            innerRing.transform.localPosition = Vector3.zero;
            innerRing.transform.localScale = new Vector3(0.56f, 1.12f, 0.56f);
            Object.DestroyImmediate(innerRing.GetComponent<Collider>());
            innerRing.GetComponent<MeshRenderer>().sharedMaterial = centerMat;

            GameObject bullseye = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            bullseye.name = "Bullseye";
            bullseye.transform.SetParent(board.transform, false);
            bullseye.transform.localPosition = Vector3.zero;
            bullseye.transform.localScale = new Vector3(0.25f, 1.24f, 0.25f);
            Object.DestroyImmediate(bullseye.GetComponent<Collider>());
            bullseye.GetComponent<MeshRenderer>().sharedMaterial = boardMat;

            DamageableTarget dmg = targetRoot.AddComponent<DamageableTarget>();
            SerializedObject dmgSo = new SerializedObject(dmg);
            dmgSo.FindProperty("maxHealth").floatValue = 75f;
            dmgSo.FindProperty("destroyOnDeath").boolValue = false;
            dmgSo.FindProperty("respawnDelay").floatValue = 3.5f;
            dmgSo.ApplyModifiedPropertiesWithoutUndo();
        }

        private static bool TryCaptureStandaloneCameraClearSettings(out CameraClearFlags clearFlags, out Color backgroundColor)
        {
            clearFlags = CameraClearFlags.Skybox;
            backgroundColor = Color.black;

#if UNITY_6000_4_OR_NEWER
            Camera[] cams = Object.FindObjectsByType<Camera>();
#else
            Camera[] cams = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
#endif
            foreach (Camera cam in cams)
            {
                if (cam == null) continue;
                if (cam.GetComponentInParent<FirstPersonController>() != null) continue;
                clearFlags = cam.clearFlags;
                backgroundColor = cam.backgroundColor;
                return true;
            }
            return false;
        }

        private static void DisableStandaloneMainCameras()
        {
#if UNITY_6000_4_OR_NEWER
            Camera[] cams = Object.FindObjectsByType<Camera>();
#else
            Camera[] cams = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
#endif
            foreach (Camera cam in cams)
            {
                if (cam == null) continue;
                if (cam.GetComponentInParent<FirstPersonController>() != null) continue;

                Undo.RecordObject(cam.gameObject, "Disable Standalone Main Camera");
                cam.gameObject.SetActive(false);
            }
        }

        private static bool SceneHasGroundCollider()
        {
            return Physics.Raycast(new Vector3(0f, 25f, 0f), Vector3.down, 60f);
        }

        private static float SampleSurfaceY(float x, float z, float fallbackY)
        {
            if (Physics.Raycast(new Vector3(x, 30f, z), Vector3.down, out RaycastHit hit, 80f))
            {
                return hit.point.y;
            }
            return fallbackY;
        }

        // --- Asset & Primitive Helpers ---

        private static GameObject AddMeshPart(string name, Transform parent, Mesh mesh, Material mat, Vector3 localPos, Vector3 localEuler, Vector3 localScale)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = localScale;

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            return go;
        }

        private static GameObject AddPrimitiveBox(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.GetComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        private static Mesh SaveMeshAsset(string assetName, Mesh mesh)
        {
            string path = $"{MeshFolder}/{assetName}.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                AssetDatabase.DeleteAsset(path);
            }

            mesh.name = assetName;
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static Material CreateUrpLitMaterial(string matName, Color baseColor, float smoothness, float metallic)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");

            string path = $"{MaterialFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_Color", baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            mat.SetFloat("_Metallic", metallic);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateUrpEmissiveMaterial(string matName, Color baseColor, Color emissionColor)
        {
            Material mat = CreateUrpLitMaterial(matName, baseColor, 0.3f, 0f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionColor);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateUrpUnlitMaterial(string matName, Color baseColor)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");

            string path = $"{MaterialFolder}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetColor("_Color", baseColor);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void EnsureFolders()
        {
            EnsureFolderPath(MeshFolder);
            EnsureFolderPath(MaterialFolder);
            EnsureFolderPath(WeaponPrefabFolder);
            EnsureFolderPath(PlayerPrefabFolder);
        }

        private static void EnsureFolderPath(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string[] parts = folderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = $"{current}/{parts[i]}";
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }
    }
}
