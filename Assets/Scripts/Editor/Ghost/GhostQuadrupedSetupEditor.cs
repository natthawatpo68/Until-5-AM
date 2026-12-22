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
    /// Editor utility that bakes seamless 4-legged running AnimationClips (.anim) from GhostQuadrupedAnimator
    /// onto the Scratch_Slendrina (Ghost) FBX, builds URP materials, AnimatorController, and a ready-to-use Prefab.
    /// </summary>
    public static class GhostQuadrupedSetupEditor
    {
        private const string GhostFbxPath = "Assets/Meshes/Ghost/source/Scratch_Slendrina (merge).fbx";
        private const string BodyTexPath = "Assets/Meshes/Ghost/textures/Body_D.png";
        private const string HeadTexPath = "Assets/Meshes/Ghost/textures/Head_D.png";

        private const string AnimFolder = "Assets/Animations/Ghost";
        private const string MatFolder = "Assets/Materials/Ghost";
        private const string PrefabFolder = "Assets/Prefabs/Ghost";

        private const string GallopClipPath = AnimFolder + "/Ghost_Run4Legs_Gallop.anim";
        private const string SpiderClipPath = AnimFolder + "/Ghost_Run4Legs_SpiderCrawl.anim";
        private const string ControllerPath = AnimFolder + "/Ghost_Quadruped.controller";
        private const string PrefabPath = PrefabFolder + "/Ghost_Quadruped.prefab";

        [MenuItem("Tools/Until 5 AM/Ghost/Bake 4-Legged Run Animation & Create Prefab", false, 40)]
        public static GameObject BakeAndCreateGhostPrefab()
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

            // Instantiate temporary rig at origin for clean sampling
            GameObject tempInstance = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab);
            tempInstance.name = "Ghost_Quadruped";
            tempInstance.transform.position = Vector3.zero;
            tempInstance.transform.rotation = Quaternion.identity;
            tempInstance.transform.localScale = Vector3.one;

            try
            {
                ApplyUrpGhostMaterials(tempInstance);

                GhostQuadrupedAnimator quadAnim = tempInstance.GetComponent<GhostQuadrupedAnimator>();
                if (quadAnim == null)
                {
                    quadAnim = tempInstance.AddComponent<GhostQuadrupedAnimator>();
                }

                if (!quadAnim.InitializeRigIfNeeded())
                {
                    Debug.LogError("[Until 5 AM] Failed to bind Bip01 rig on Ghost FBX.");
                    return null;
                }

                // Bake both Gallop and SpiderCrawl 4-legged running clips
                AnimationClip gallopClip = BakeClip(tempInstance, quadAnim, GhostQuadrupedAnimator.GaitStyle.Gallop, 0.44f, 60, GallopClipPath);
                AnimationClip spiderClip = BakeClip(tempInstance, quadAnim, GhostQuadrupedAnimator.GaitStyle.SpiderCrawl, 0.50f, 60, SpiderClipPath);

                // Restore clean rest pose before saving prefab
                quadAnim.RestoreRestPose();

                // Default to baked Animator playback (user can enable animateInLateUpdate to live-tweak sliders)
                SerializedObject qaSo = new SerializedObject(quadAnim);
                qaSo.FindProperty("animateInLateUpdate").boolValue = false;
                qaSo.ApplyModifiedPropertiesWithoutUndo();

                AnimatorController controller = CreateOrUpdateController(gallopClip, spiderClip);

                Animator animator = tempInstance.GetComponent<Animator>();
                if (animator == null)
                {
                    animator = tempInstance.AddComponent<Animator>();
                }
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempInstance, PrefabPath);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                Selection.activeObject = savedPrefab;
                EditorGUIUtility.PingObject(savedPrefab);

                Debug.Log($"[Until 5 AM] Baked 4-legged Ghost animations & created Prefab:\n- {GallopClipPath}\n- {SpiderClipPath}\n- {ControllerPath}\n- {PrefabPath}");
                return savedPrefab;
            }
            finally
            {
                Object.DestroyImmediate(tempInstance);
            }
        }

        [MenuItem("Tools/Until 5 AM/Ghost/Spawn Ghost (4-Legged Run) in Scene", false, 41)]
        public static void SpawnGhostInCurrentScene()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
            {
                prefab = BakeAndCreateGhostPrefab();
                if (prefab == null) return;
            }

            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = "Ghost_Quadruped";

            // Place in front of the active SceneView camera or at default front yard spot
            Vector3 spawnPos = new Vector3(0f, 0f, -6.5f);
            if (SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
            {
                Transform cam = SceneView.lastActiveSceneView.camera.transform;
                Vector3 candidate = cam.position + cam.forward * 4.5f;
                if (Physics.Raycast(candidate + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 25f))
                {
                    spawnPos = hit.point;
                }
                else
                {
                    spawnPos = new Vector3(candidate.x, 0f, candidate.z);
                }
            }

            instance.transform.position = spawnPos;
            instance.transform.rotation = Quaternion.identity;

            Undo.RegisterCreatedObjectUndo(instance, "Spawn Ghost_Quadruped");
            Selection.activeGameObject = instance;
            if (SceneView.lastActiveSceneView != null)
            {
                SceneView.lastActiveSceneView.FrameSelected();
            }

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[Until 5 AM] Spawned Ghost_Quadruped in current scene. Press Play to watch the 4-legged run animation!");
        }

        private static AnimationClip BakeClip(
            GameObject root,
            GhostQuadrupedAnimator quadAnim,
            GhostQuadrupedAnimator.GaitStyle style,
            float durationSeconds,
            int sampleRate,
            string assetPath)
        {
            SerializedObject so = new SerializedObject(quadAnim);
            so.FindProperty("gaitStyle").enumValueIndex = (int)style;
            so.ApplyModifiedPropertiesWithoutUndo();

            List<Transform> bones = quadAnim.GetControlledBones();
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

                quadAnim.EvaluatePose(phase);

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

                    // Only need position curves on Bip01 root (b == 0)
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

            // Enable Loop Time on the AnimationClipSettings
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

        private static AnimatorController CreateOrUpdateController(AnimationClip gallopClip, AnimationClip spiderClip)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller != null)
            {
                AssetDatabase.DeleteAsset(ControllerPath);
            }

            controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            AnimatorState gallopState = sm.AddState("Run4Legs_Gallop");
            gallopState.motion = gallopClip;
            sm.defaultState = gallopState;

            AnimatorState spiderState = sm.AddState("Run4Legs_SpiderCrawl");
            spiderState.motion = spiderClip;

            EditorUtility.SetDirty(controller);
            return controller;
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
