using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor.SceneManagement;
#endif

namespace Until5AM.World
{
    /// <summary>
    /// Handles full game restarts cleanly across scene reloads with a smooth fade-to-black
    /// and fade-from-black transition. Works in both Unity Editor Play Mode (even if the active
    /// scene is not yet in Build Settings) and standalone builds.
    /// </summary>
    public class GameRestartManager : MonoBehaviour
    {
        private static GameRestartManager _instance;

        private bool _isTransitioning;
        private float _fadeAlpha;
        private Texture2D _blackTex;

        public static bool IsRestarting => _instance != null && _instance._isTransitioning;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            _instance = null;
        }

        public static void RestartCurrentGame(float fadeOutDuration = 0.45f, float fadeInDuration = 0.55f)
        {
            GameRestartManager mgr = EnsureInstance();
            if (mgr._isTransitioning) return;
            mgr.StartCoroutine(mgr.RestartRoutine(fadeOutDuration, fadeInDuration));
        }

        private static GameRestartManager EnsureInstance()
        {
            if (_instance != null) return _instance;

            GameObject go = new GameObject("Until5AM_GameRestartManager");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<GameRestartManager>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
        }

        private void OnDestroy()
        {
            if (_blackTex != null)
            {
                Destroy(_blackTex);
                _blackTex = null;
            }
            if (_instance == this)
            {
                _instance = null;
            }
        }

        private IEnumerator RestartRoutine(float fadeOutDuration, float fadeInDuration)
        {
            _isTransitioning = true;

            // 1. Smoothly fade screen to black
            float outDur = Mathf.Max(0.05f, fadeOutDuration);
            float t = 0f;
            while (t < outDur)
            {
                t += Time.unscaledDeltaTime;
                _fadeAlpha = Mathf.Clamp01(t / outDur);
                yield return null;
            }
            _fadeAlpha = 1f;

            // 2. Normalize global runtime state before loading the fresh scene
            Time.timeScale = 1f;
            AudioListener.pause = false;
            HealthDrinkItem.ResetForSceneReload();

            Scene activeScene = SceneManager.GetActiveScene();
            AsyncOperation loadOp = BeginReloadActiveScene(activeScene);

            if (loadOp != null)
            {
                while (!loadOp.isDone)
                {
                    yield return null;
                }
            }
            else
            {
                // Fallback synchronous reload already queued; wait one frame for new scene Awake/Start
                yield return null;
            }

            // Wait one extra frame so all Awake/Start hooks in the newly loaded scene run cleanly
            yield return null;

            // Ensure auto-bootstrapped runtime systems exist on the freshly loaded scene
            Until5AMTimeManager.EnsureExistsInActiveScene();
            HealthDrinkItem.EnsureDefault40DInActiveScene();
            ThaiHouseNavMeshManager.EnsureBuilt();

            // 3. Smoothly fade back in from black into the new game
            float inDur = Mathf.Max(0.05f, fadeInDuration);
            t = 0f;
            while (t < inDur)
            {
                t += Time.unscaledDeltaTime;
                _fadeAlpha = 1f - Mathf.Clamp01(t / inDur);
                yield return null;
            }

            _fadeAlpha = 0f;
            _isTransitioning = false;
        }

        private static AsyncOperation BeginReloadActiveScene(Scene activeScene)
        {
            // Prefer Build Settings index when valid (works identically in Editor & Standalone Builds)
            if (activeScene.buildIndex >= 0)
            {
                return SceneManager.LoadSceneAsync(activeScene.buildIndex, LoadSceneMode.Single);
            }

#if UNITY_EDITOR
            // In Editor Play Mode, allow reloading any saved scene even if not yet listed in Build Settings
            if (!string.IsNullOrEmpty(activeScene.path))
            {
                return EditorSceneManager.LoadSceneAsyncInPlayMode(
                    activeScene.path,
                    new LoadSceneParameters(LoadSceneMode.Single));
            }
#endif

            if (!string.IsNullOrEmpty(activeScene.name))
            {
                return SceneManager.LoadSceneAsync(activeScene.name, LoadSceneMode.Single);
            }

            return SceneManager.LoadSceneAsync(0, LoadSceneMode.Single);
        }

        private void OnGUI()
        {
            if (_fadeAlpha <= 0.004f) return;

            if (_blackTex == null)
            {
                _blackTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                _blackTex.SetPixel(0, 0, Color.black);
                _blackTex.Apply();
            }

            // Draw above all other HUD elements
            GUI.depth = -1000;
            Color prev = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, _fadeAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _blackTex);
            GUI.color = prev;
        }
    }
}
