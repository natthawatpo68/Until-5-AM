using System.Collections.Generic;
using Until5AM.Enemy;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Until5AM.Editor.Ghost
{
    /// <summary>
    /// Editor utility that bakes seamless 2-legged horror running AnimationClips (.anim) from GhostRunAnimator
    /// onto the Scratch_Slendrina (Ghost) FBX, builds URP materials, AnimatorController, and a ready-to-use Prefab.
    /// </summary>
    public static class GhostRunSetupEditor
    {
        private const string GhostFbxPath = "Assets/Meshes/Ghost/source/Scratch_Slendrina (merge).fbx";
        private const string BodyTexPath = "Assets/Meshes/Ghost/textures/Body_D.png";
        private const string HeadTexPath = "Assets/Meshes/Ghost/textures/Head_D.png";

        private const string AnimFolder = "Assets/Animations/Ghost";
        private const string MatFolder = "Assets/Materials/Ghost";
        private const string PrefabFolder = "Assets/Prefabs/Ghost";

        private const string SprintClipPath = AnimFolder + "/Ghost_Run_HorrorSprint.anim";
        private const string ChaseClipPath = AnimFolder + "/Ghost_Run_ChaseReach.anim";
        private const string ControllerPath = AnimFolder + "/Ghost_Run.controller";
        private const string PrefabPath = PrefabFolder + "/Ghost_Run.prefab";

        [MenuItem("Tools/Until 5 AM/Ghost/Bake Run Animation (2-Legged) & Create Prefab", false, 38)]
        public static GameObject BakeAndCreateGhostRunPrefab()
        {
            GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GhostFbxPath);
            if (fbxPrefab == null)
            {
                Debug.LogError($"[Until 5 AM] Ghost FBX not found at: {GhostFbxPath}");
                return null;
            }

            EnsureFolder("Assets/Animations");
            EnsureFolder(AnimFolder);
            EnsureFolder("Assets/Materials");
            EnsureFolder(MatFolder);
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(PrefabFolder);

            GameObject tempInstance = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab);
            tempInstance.name = "Ghost_Run";
            tempInstance.transform.position = Vector3.zero;
            tempInstance.transform.rotation = Quaternion.identity;
            tempInstance.transform.localScale = Vector3.one;

            try
            {
                NormalizeModelRoot(tempInstance);
                ApplyUrpGhostMaterials(tempInstance);

                GhostRunAnimator runAnim = tempInstance.GetComponent<GhostRunAnimator>();
                if (runAnim == null)
                {
                    runAnim = tempInstance.AddComponent<GhostRunAnimator>();
                }

                if (!runAnim.InitializeRigIfNeeded())
                {
                    Debug.LogError("[Until 5 AM] Failed to bind Bip01 rig on Ghost FBX.");
                    return null;
                }

                // Bake both HorrorSprint and ChaseReach 2-legged run clips (60 FPS, seamless loop, natural run speed)
                AnimationClip sprintClip = BakeClip(tempInstance, runAnim, GhostRunAnimator.RunStyle.HorrorSprint, 0.74f, 60, SprintClipPath);
                AnimationClip chaseClip = BakeClip(tempInstance, runAnim, GhostRunAnimator.RunStyle.ChaseReach, 0.76f, 60, ChaseClipPath);

                runAnim.RestoreRestPose();

                // Default to baked Animator playback (enable animateInLateUpdate in Inspector to live-tweak sliders)
                SerializedObject so = new SerializedObject(runAnim);
                so.FindProperty("animateInLateUpdate").boolValue = false;
                so.ApplyModifiedPropertiesWithoutUndo();

                AnimatorController controller = CreateOrUpdateController(sprintClip, chaseClip);

                Animator animator = tempInstance.GetComponent<Animator>();
                if (animator == null)
                {
                    animator = tempInstance.AddComponent<Animator>();
                }
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                ConfigureCombatComponents(tempInstance);

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempInstance, PrefabPath, out bool prefabSuccess);
                if (!prefabSuccess || savedPrefab == null)
                {
                    Debug.LogError($"[Until 5 AM] Failed to save prefab at: {PrefabPath}");
                    return null;
                }
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Selection.activeObject = savedPrefab;
                EditorGUIUtility.PingObject(savedPrefab);

                Debug.Log($"[Until 5 AM] Baked 2-legged Ghost run animations & created Prefab:\n- {SprintClipPath}\n- {ChaseClipPath}\n- {ControllerPath}\n- {PrefabPath}");
                return savedPrefab;
            }
            finally
            {
                Object.DestroyImmediate(tempInstance);
            }
        }

        [MenuItem("Tools/Until 5 AM/Ghost/Spawn Ghost (2-Legged Run) in Scene", false, 39)]
        public static void SpawnGhostRunInCurrentScene()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                prefab = BakeAndCreateGhostRunPrefab();
                if (prefab == null) return;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = "Scratch_Slendrina (merge)";

            Vector3 spawnPos = FindInitialTreeSpawnInScene();
            instance.transform.position = spawnPos;
            instance.transform.rotation = Quaternion.LookRotation((Vector3.zero - spawnPos).normalized, Vector3.up);

            Undo.RegisterCreatedObjectUndo(instance, "Spawn Ghost");
            Selection.activeGameObject = instance;
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.FrameSelected();
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Until 5 AM] Spawned combat-ready Ghost near trees! Player can shoot it with Shotgun/Revolver and it will respawn near trees after dying.");
        }

        [MenuItem("Tools/Until 5 AM/Ghost/Setup Combat & Tree Respawn on Scene Ghost", false, 37)]
        public static void SetupCombatOnSceneGhost()
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                BakeAndCreateGhostRunPrefab();
                controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            }

            GameObject target = Selection.activeGameObject;
            if (target == null || (!target.name.Contains("Scratch_Slendrina") && !target.name.Contains("Ghost")))
            {
                target = GameObject.Find("Scratch_Slendrina (merge)")
                      ?? GameObject.Find("Ghost_Run")
                      ?? GameObject.Find("Ghost_Quadruped");
            }

            if (target == null)
            {
                SpawnGhostRunInCurrentScene();
                return;
            }

            // If user selected child "Scratch_Slendrina" inside the root, walk up to its parent
            if (target.name == "Scratch_Slendrina" && target.transform.parent != null)
            {
                target = target.transform.parent.gameObject;
            }

            Undo.RecordObject(target, "Setup Ghost Combat AI");

            Transform modelChild = target.transform.Find("Scratch_Slendrina");
            if (modelChild != null)
            {
                NormalizeModelRoot(target);
            }

            ApplyUrpGhostMaterials(target);

            Animator animator = target.GetComponent<Animator>();
            if (animator == null) animator = Undo.AddComponent<Animator>(target);
            if (controller != null) animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            ConfigureCombatComponents(target);

            Selection.activeGameObject = target;
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"[Until 5 AM] Configured GhostEnemyAI, CharacterController hitbox, blood splatter & tree-only respawn on '{target.name}'!");
        }

        private static void ConfigureCombatComponents(GameObject ghostRoot)
        {
            CharacterController cc = ghostRoot.GetComponent<CharacterController>();
            if (cc == null) cc = ghostRoot.AddComponent<CharacterController>();
            cc.radius = 0.42f;
            cc.height = 1.78f;
            cc.center = new Vector3(0f, 0.90f, 0f);
            cc.stepOffset = 0.48f;
            cc.slopeLimit = 52f;

            AudioSource src = ghostRoot.GetComponent<AudioSource>();
            if (src == null) src = ghostRoot.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.spatialBlend = 0.90f;
            src.minDistance = 2.5f;
            src.maxDistance = 32f;

            if (ghostRoot.GetComponent<GhostEnemyAI>() == null)
            {
                ghostRoot.AddComponent<GhostEnemyAI>();
            }
        }

        private static Vector3 FindInitialTreeSpawnInScene()
        {
            GameObject forest = GameObject.Find("ForestTrees") ?? GameObject.Find("BananaTrees");
            if (forest != null && forest.transform.childCount > 0)
            {
                Transform tree = forest.transform.GetChild(Random.Range(0, forest.transform.childCount));
                Vector3 candidate = tree.position + new Vector3(2.0f, 0f, 0f);
                if (Physics.Raycast(candidate + Vector3.up * 20f, Vector3.down, out RaycastHit hit, 50f))
                {
                    return hit.point + Vector3.up * 0.05f;
                }
                return new Vector3(candidate.x, tree.position.y, candidate.z);
            }

            return new Vector3(0f, 0f, -18f);
        }

        private static AnimationClip BakeClip(
            GameObject root,
            GhostRunAnimator runAnim,
            GhostRunAnimator.RunStyle style,
            float durationSeconds,
            int sampleRate,
            string assetPath)
        {
            SerializedObject so = new SerializedObject(runAnim);
            so.FindProperty("runStyle").enumValueIndex = (int)style;
            so.ApplyModifiedPropertiesWithoutUndo();

            List<Transform> bones = runAnim.GetControlledBones();
            int boneCount = bones.Count;
            int totalFrames = Mathf.Max(8, Mathf.RoundToInt(durationSeconds * sampleRate));

            string[] paths = new string[boneCount];
            AnimationCurve[] posX = new AnimationCurve[boneCount];
            AnimationCurve[] posY = new AnimationCurve[boneCount];
            AnimationCurve[] posZ = new AnimationCurve[boneCount];
            AnimationCurve[] rotX = new AnimationCurve[boneCount];
            AnimationCurve[] rotY = new AnimationCurve[boneCount];
            AnimationCurve[] rotZ = new AnimationCurve[boneCount];
            AnimationCurve[] rotW = new AnimationCurve[boneCount];
            Quaternion[] prevQuat = new Quaternion[boneCount];

            for (int b = 0; b < boneCount; b++)
            {
                paths[b] = AnimationUtility.CalculateTransformPath(bones[b], root.transform);
                posX[b] = new AnimationCurve();
                posY[b] = new AnimationCurve();
                posZ[b] = new AnimationCurve();
                rotX[b] = new AnimationCurve();
                rotY[b] = new AnimationCurve();
                rotZ[b] = new AnimationCurve();
                rotW[b] = new AnimationCurve();
            }

            for (int frame = 0; frame <= totalFrames; frame++)
            {
                float t = frame / (float)totalFrames;
                float time = t * durationSeconds;
                float phase = frame == totalFrames ? 0f : t;

                runAnim.EvaluatePose(phase);

                for (int b = 0; b < boneCount; b++)
                {
                    Transform bone = bones[b];
                    Vector3 lp = bone.localPosition;
                    Quaternion lr = bone.localRotation;

                    if (frame > 0 && Quaternion.Dot(prevQuat[b], lr) < 0f)
                    {
                        lr = new Quaternion(-lr.x, -lr.y, -lr.z, -lr.w);
                    }
                    prevQuat[b] = lr;

                    if (b == 0)
                    {
                        posX[b].AddKey(time, lp.x);
                        posY[b].AddKey(time, lp.y);
                        posZ[b].AddKey(time, lp.z);
                    }

                    rotX[b].AddKey(time, lr.x);
                    rotY[b].AddKey(time, lr.y);
                    rotZ[b].AddKey(time, lr.z);
                    rotW[b].AddKey(time, lr.w);
                }
            }

            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(assetPath);
            bool isNew = clip == null;
            if (isNew)
            {
                clip = new AnimationClip();
            }
            else
            {
                clip.ClearCurves();
            }

            clip.frameRate = sampleRate;
            clip.wrapMode = WrapMode.Loop;

            for (int b = 0; b < boneCount; b++)
            {
                if (b == 0)
                {
                    clip.SetCurve(paths[b], typeof(Transform), "localPosition.x", posX[b]);
                    clip.SetCurve(paths[b], typeof(Transform), "localPosition.y", posY[b]);
                    clip.SetCurve(paths[b], typeof(Transform), "localPosition.z", posZ[b]);
                }

                clip.SetCurve(paths[b], typeof(Transform), "localRotation.x", rotX[b]);
                clip.SetCurve(paths[b], typeof(Transform), "localRotation.y", rotY[b]);
                clip.SetCurve(paths[b], typeof(Transform), "localRotation.z", rotZ[b]);
                clip.SetCurve(paths[b], typeof(Transform), "localRotation.w", rotW[b]);
            }

            clip.EnsureQuaternionContinuity();

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            settings.loopBlend = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            if (isNew)
            {
                AssetDatabase.CreateAsset(clip, assetPath);
            }
            else
            {
                EditorUtility.SetDirty(clip);
            }

            return clip;
        }

        private static AnimatorController CreateOrUpdateController(AnimationClip sprintClip, AnimationClip chaseClip)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller != null)
            {
                AssetDatabase.DeleteAsset(ControllerPath);
            }

            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            AnimatorState sprintState = sm.AddState("Run_HorrorSprint");
            sprintState.motion = sprintClip;
            sm.defaultState = sprintState;

            AnimatorState chaseState = sm.AddState("Run_ChaseReach");
            chaseState.motion = chaseClip;

            EditorUtility.SetDirty(controller);
            return controller;
        }

        /// <summary>
        /// Scales Scratch_Slendrina to a realistic horror height (~1.85m, fitting cleanly through the 2.25m doorway),
        /// centers her feet onto the prefab origin (0, 0, 0), and aligns her facing direction straight along +Z.
        /// </summary>
        private static void NormalizeModelRoot(GameObject root, float targetHeightMeters = 1.85f)
        {
            Transform modelChild = root.transform.Find("Scratch_Slendrina");
            if (modelChild == null) return;

            // Keep root at scale (1,1,1) so CharacterController & hitboxes stay in true 1:1 world meters
            if ((root.transform.localScale - Vector3.one).sqrMagnitude > 0.0001f)
            {
                Vector3 rs = root.transform.localScale;
                root.transform.localScale = Vector3.one;
                modelChild.localScale = Vector3.Scale(modelChild.localScale, rs);
                modelChild.localPosition = Vector3.Scale(modelChild.localPosition, rs);
            }

            Transform lThigh = FindDeepChild(root.transform, "Bip01 L Thigh");
            Transform rThigh = FindDeepChild(root.transform, "Bip01 R Thigh");
            Transform lFoot = FindDeepChild(root.transform, "Bip01 L Foot");
            Transform rFoot = FindDeepChild(root.transform, "Bip01 R Foot");
            Transform lToe = FindDeepChild(root.transform, "Bip01 L Toe0");
            Transform head = FindDeepChild(root.transform, "Bip01 Head");

            // 1. Scale to target height (works even for raw cm-scale ~0.035m FBX!)
            if (lFoot != null && rFoot != null && head != null)
            {
                float currentHeight = (head.position.y - Mathf.Min(lFoot.position.y, rFoot.position.y)) * 1.14f;
                if (currentHeight > 0.001f && Mathf.Abs(currentHeight - targetHeightMeters) > 0.05f)
                {
                    float scaleFactor = targetHeightMeters / currentHeight;
                    modelChild.localScale *= scaleFactor;
                }
            }

            // 2. Align facing direction straight along +Z
            if (lThigh != null && rThigh != null)
            {
                Vector3 hipRight = rThigh.position - lThigh.position;
                hipRight.y = 0f;
                if (hipRight.sqrMagnitude > 0.0001f)
                {
                    Vector3 curForward = Vector3.Cross(hipRight.normalized, Vector3.up).normalized;
                    if (lFoot != null && lToe != null)
                    {
                        Vector3 footToToe = lToe.position - lFoot.position;
                        footToToe.y = 0f;
                        if (footToToe.sqrMagnitude > 0.0001f && Vector3.Dot(curForward, footToToe) < 0f)
                        {
                            curForward = -curForward;
                        }
                    }

                    Quaternion alignYaw = Quaternion.FromToRotation(curForward, root.transform.forward);
                    modelChild.rotation = alignYaw * modelChild.rotation;
                }
            }

            // 3. Snap feet cleanly centered on root origin (y = 0)
            if (lFoot != null && rFoot != null)
            {
                Vector3 footMid = (lFoot.position + rFoot.position) * 0.5f;
                float lowestY = lToe != null ? Mathf.Min(footMid.y, lToe.position.y) : footMid.y;
                modelChild.position -= new Vector3(footMid.x - root.transform.position.x, lowestY - root.transform.position.y - 0.02f, footMid.z - root.transform.position.z);
            }
        }

        private static Transform FindDeepChild(Transform parent, string targetName)
        {
            Transform[] all = parent.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == targetName) return all[i];
            }
            return null;
        }

        private static void ApplyUrpGhostMaterials(GameObject ghostRoot)
        {
            Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (urpLit == null) return;

            Texture2D bodyTex = AssetDatabase.LoadAssetAtPath<Texture2D>(BodyTexPath);
            Texture2D headTex = AssetDatabase.LoadAssetAtPath<Texture2D>(HeadTexPath);

            Material bodyMat = CreateOrUpdateMaterial(MatFolder + "/M_Ghost_Body.mat", urpLit, bodyTex);
            Material headMat = CreateOrUpdateMaterial(MatFolder + "/M_Ghost_Head.mat", urpLit, headTex);

            SkinnedMeshRenderer[] renderers = ghostRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                SkinnedMeshRenderer smr = renderers[i];
                string n = smr.gameObject.name.ToLowerInvariant();
                if (n.Contains("head") && headMat != null)
                {
                    smr.sharedMaterial = headMat;
                }
                else if (bodyMat != null)
                {
                    smr.sharedMaterial = bodyMat;
                }
            }
        }

        private static Material CreateOrUpdateMaterial(string path, Shader shader, Texture2D mainTex)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool isNew = mat == null;
            if (isNew)
            {
                mat = new Material(shader);
            }
            else
            {
                mat.shader = shader;
            }

            if (mainTex != null)
            {
                mat.SetTexture("_BaseMap", mainTex);
                mat.SetTexture("_MainTex", mainTex);
            }
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Smoothness", 0.12f);
            mat.SetFloat("_Metallic", 0f);

            if (isNew)
            {
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            int idx = folderPath.LastIndexOf('/');
            if (idx <= 0) return;
            string parent = folderPath.Substring(0, idx);
            string name = folderPath.Substring(idx + 1);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
        }
    }
}
