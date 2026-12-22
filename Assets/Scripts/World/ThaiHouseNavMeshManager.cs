using System.Collections.Generic;
using Until5AM.Enemy;
using Until5AM.Player;
using Until5AM.Weapons;
using UnityEngine;
using UnityEngine.AI;

namespace Until5AM.World
{
    /// <summary>
    /// Builds and manages a runtime 3D NavMesh covering the outdoor terrain, forest obstacles,
    /// bamboo fence, under-house stilts, FrontStaircase, VerandaFloor, doorway, and MainRoomFloor.
    /// Automatically excludes dynamic characters, pickup items, and PushOpenDoor leaves so
    /// Ghost_Run can climb the stairs, burst through doors, and navigate smoothly around obstacles.
    /// </summary>
    [DisallowMultipleComponent]
    public class ThaiHouseNavMeshManager : MonoBehaviour
    {
        [Header("NavMesh Agent Settings (Tuned for Thai House Stairs & Doorway)")]
        [SerializeField, Range(0.20f, 0.55f)] private float agentRadius = 0.34f;
        [SerializeField, Range(1.30f, 2.20f)] private float agentHeight = 1.72f;
        [SerializeField, Range(35f, 60f)] private float agentSlope = 52f;
        [Tooltip("Must exceed stair step height (~0.26m) while staying below table height (~0.49m).")]
        [SerializeField, Range(0.28f, 0.45f)] private float agentClimb = 0.38f;
        [SerializeField, Range(0.06f, 0.16f)] private float voxelSize = 0.10f;
        [SerializeField] private int tileSize = 128;
        [SerializeField] private float minRegionArea = 1.2f;

        [Header("Coverage Bounds")]
        [SerializeField] private LayerMask includedLayers = ~0;
        [SerializeField] private Vector3 fallbackBoundsCenter = new Vector3(0f, 4f, 0f);
        [SerializeField] private Vector3 fallbackBoundsSize = new Vector3(150f, 28f, 150f);

        private NavMeshData _navMeshData;
        private NavMeshDataInstance _navMeshInstance;
        private bool _isReady;

        public static ThaiHouseNavMeshManager Instance { get; private set; }
        public static bool IsReady => Instance != null && Instance._isReady;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void AutoBootstrap()
        {
            if (Instance != null || FindAnyObjectByType<ThaiHouseNavMeshManager>() != null)
                return;

            // Only bootstrap in gameplay scenes containing a Ghost or ThaiHouseMap
            bool needsNav = FindAnyObjectByType<GhostEnemyAI>() != null
                || GameObject.Find("ThaiHouseMap_Root") != null
                || GameObject.Find("ThaiHouse_Center") != null;
            if (!needsNav) return;

            GameObject go = new GameObject("Until5AM_NavMeshManager");
            go.AddComponent<ThaiHouseNavMeshManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            if (!_isReady)
            {
                RebuildNavMesh();
            }
        }

        private void OnDestroy()
        {
            RemoveNavMeshData();
            if (Instance == this)
            {
                Instance = null;
            }
        }

        /// <summary>
        /// Builds (or rebuilds) the runtime 3D NavMesh from all static physics colliders in the scene.
        /// Automatically ignores dynamic actors, pickups, and push-open door leaves.
        /// </summary>
        [ContextMenu("Rebuild Runtime NavMesh Now")]
        public void RebuildNavMesh()
        {
            RemoveNavMeshData();

            Bounds collectBounds = ComputeWorldNavBounds();

            var markups = new List<NavMeshBuildMarkup>();
            var sources = new List<NavMeshBuildSource>(512);

            NavMeshBuilder.CollectSources(
                collectBounds,
                includedLayers,
                NavMeshCollectGeometry.PhysicsColliders,
                defaultArea: 0,
                markups,
                sources);

            FilterDynamicAndDoorSources(sources);

            if (sources.Count == 0)
            {
                Debug.LogWarning("[ThaiHouseNavMeshManager] No collider sources found to build NavMesh.");
                return;
            }

            NavMeshBuildSettings buildSettings = NavMesh.GetSettingsByID(0);
            buildSettings.agentRadius = agentRadius;
            buildSettings.agentHeight = agentHeight;
            buildSettings.agentSlope = agentSlope;
            buildSettings.agentClimb = agentClimb;
            buildSettings.minRegionArea = minRegionArea;
            buildSettings.overrideVoxelSize = true;
            buildSettings.voxelSize = voxelSize;
            buildSettings.overrideTileSize = true;
            buildSettings.tileSize = tileSize;

            _navMeshData = NavMeshBuilder.BuildNavMeshData(
                buildSettings,
                sources,
                collectBounds,
                Vector3.zero,
                Quaternion.identity);

            if (_navMeshData != null)
            {
                _navMeshInstance = NavMesh.AddNavMeshData(_navMeshData);
                _isReady = _navMeshInstance.valid;
            }
        }

        /// <summary>
        /// Ensures the NavMesh is built and available for path queries.
        /// </summary>
        public static bool EnsureBuilt()
        {
            if (IsReady) return true;

            if (Instance == null)
            {
                ThaiHouseNavMeshManager existing = FindAnyObjectByType<ThaiHouseNavMeshManager>();
                if (existing != null)
                {
                    Instance = existing;
                }
                else
                {
                    GameObject go = new GameObject("Until5AM_NavMeshManager");
                    Instance = go.AddComponent<ThaiHouseNavMeshManager>();
                }
            }

            if (Instance != null && !Instance._isReady)
            {
                Instance.RebuildNavMesh();
            }

            return IsReady;
        }

        private void RemoveNavMeshData()
        {
            if (_navMeshInstance.valid)
            {
                NavMesh.RemoveNavMeshData(_navMeshInstance);
            }
            if (_navMeshData != null)
            {
                Destroy(_navMeshData);
                _navMeshData = null;
            }
            _isReady = false;
        }

        private Bounds ComputeWorldNavBounds()
        {
            GameObject ground = GameObject.Find("Ground");
            if (ground != null)
            {
                Collider col = ground.GetComponent<Collider>();
                if (col != null)
                {
                    Bounds b = col.bounds;
                    b.Expand(new Vector3(6f, 22f, 6f));
                    b.center = new Vector3(b.center.x, 4f, b.center.z);
                    return b;
                }
            }

            return new Bounds(fallbackBoundsCenter, fallbackBoundsSize);
        }

        private static void FilterDynamicAndDoorSources(List<NavMeshBuildSource> sources)
        {
            for (int i = sources.Count - 1; i >= 0; i--)
            {
                Component comp = sources[i].component;
                if (comp == null) continue;

                if (comp is Collider col && col.isTrigger)
                {
                    sources.RemoveAt(i);
                    continue;
                }

                Transform t = comp.transform;
                if (ShouldIgnoreTransform(t))
                {
                    sources.RemoveAt(i);
                }
            }
        }

        private static bool ShouldIgnoreTransform(Transform t)
        {
            if (t == null) return true;

            // Keep doorways open on the NavMesh so Ghost paths right through and pushes doors open
            if (t.GetComponentInParent<PushOpenDoor>() != null) return true;

            // Ignore dynamic characters and interactive pickup objects
            if (t.GetComponentInParent<GhostEnemyAI>() != null) return true;
            if (t.GetComponentInParent<FirstPersonController>() != null) return true;
            if (t.GetComponentInParent<PlayerHealth>() != null) return true;
            if (t.GetComponentInParent<GunWeapon>() != null) return true;
            if (t.GetComponentInParent<HealthDrinkItem>() != null) return true;

            // Ignore ghost hitbox children by name as extra safeguard
            string n = t.name;
            if (n.Contains("Ghost_Hitbox") || n.Contains("DoorLeaf")) return true;

            return false;
        }
    }
}
