using System.Collections;
using System.Collections.Generic;
using Until5AM.Combat;
using Until5AM.Player;
using Until5AM.Weapons;
using Until5AM.World;
using UnityEngine;
using UnityEngine.AI;

namespace Until5AM.Enemy
{
    /// <summary>
    /// Full horror enemy AI &amp; combat controller for Scratch_Slendrina (Ghost):
    /// - Chases the player with obstacle avoidance and melee attacks (damaging PlayerHealth).
    /// - Implements IDamageable so ShotgunWeapon and RevolverWeapon can shoot &amp; kill her.
    /// - Sprays 3D blood splatter on every hit (with headshot bonus &amp; heavy death blood burst).
    /// - After dying, respawns randomly around ForestTrees / BananaTrees across the map,
    ///   strictly NEVER inside or under the Thai house.
    /// </summary>
    [DisallowMultipleComponent]
    public class GhostEnemyAI : MonoBehaviour, IDamageable
    {
        [Header("Body Scale")]
        [SerializeField] private bool autoScaleToTargetHeight = true;
        [SerializeField, Range(1.2f, 2.6f)] private float targetHeightMeters = 1.85f;

        [Header("Health & Combat")]
        [SerializeField] private float maxHealth = 150f;
        [SerializeField] private float headshotHeightThreshold = 1.32f;
        [SerializeField] private float headshotMultiplier = 1.5f;
        [SerializeField] private float hitStaggerDuration = 0.16f;
        [SerializeField] private Color hitFlashColor = new Color(1.0f, 0.22f, 0.22f, 1f);
        [SerializeField] private float hitFlashDuration = 0.10f;

        [Header("Movement & Chasing")]
        [SerializeField] private float chaseSpeed = 4.4f;
        [SerializeField] private float turnSpeed = 7.5f;
        [SerializeField] private float detectionRange = 95f;
        [SerializeField] private float stopDistance = 1.45f;
        [SerializeField] private float gravity = -18f;
        [SerializeField] private bool canPushOpenDoors = true;

        [Header("3D Pathfinding & Obstacle Avoidance")]
        [SerializeField] private bool useNavMeshPathfinding = true;
        [SerializeField, Range(0.08f, 0.6f)] private float repathInterval = 0.20f;
        [SerializeField, Range(0.25f, 1.2f)] private float waypointReachRadius = 0.55f;
        [SerializeField, Range(0.9f, 3.0f)] private float obstacleProbeDistance = 1.65f;
        [SerializeField, Range(0.8f, 2.4f)] private float doorOpenProbeDistance = 1.55f;
        [SerializeField, Range(0.3f, 1.2f)] private float stuckCheckInterval = 0.60f;
        [SerializeField, Range(0.08f, 0.5f)] private float stuckMinMoveDistance = 0.20f;

        [Header("Attacking Player (Melee)")]
        [SerializeField] private float attackRange = 2.05f;
        [SerializeField] private float attackDamage = 24f;
        [SerializeField] private float attackCooldown = 1.25f;
        [SerializeField] private float attackLungeSpeed = 5.5f;

        [Header("Blood Spit Attack (Ranged)")]
        [SerializeField] private bool enableBloodSpit = true;
        [SerializeField] private float bloodSpitMinRange = 4.2f;
        [SerializeField] private float bloodSpitMaxRange = 16.5f;
        [SerializeField] private float bloodSpitDamage = 14f;
        [SerializeField] private float bloodSpitSpeed = 16.5f;
        [SerializeField] private float bloodSpitGravity = 4.2f;
        [SerializeField] private float bloodSpitCooldown = 4.2f;
        [SerializeField] private float bloodSpitWindupDuration = 0.35f;

        [Header("Death & Tree-Only Respawn")]
        [SerializeField] private float deathCollapseDuration = 0.65f;
        [SerializeField] private float respawnDelay = 4.5f;
        [SerializeField] private float minRespawnDistFromPlayer = 16f;
        [SerializeField] private float maxRespawnDistFromPlayer = 58f;
        [SerializeField] private float treeSpawnOffsetMin = 1.6f;
        [SerializeField] private float treeSpawnOffsetMax = 3.0f;
        [SerializeField] private float houseExclusionPadding = 4.5f;

        [Header("Ammo Drop Reward (On Death)")]
        [SerializeField, Range(0f, 1f)] private float ammoDropChance = 0.65f;
        [SerializeField] private int minAmmoReward = 2;
        [SerializeField] private int maxAmmoReward = 6;

        [Header("Health Drink (40D) Drop Reward (On Death)")]
        [SerializeField, Range(0f, 1f)] private float healthDrinkDropChance = 0.55f;
        [SerializeField] private int maxDroppedDrinksInWorld = 6;
        [Tooltip("Optional custom prefab. If empty, automatically clones 40D (1) from the scene.")]
        [SerializeField] private GameObject healthDrinkDropPrefab = null;

        [Header("Audio (Optional Custom Clips)")]
        [SerializeField] private AudioClip walkClip = null;
        [SerializeField] private bool loopWalkClip = false;
        [SerializeField, Range(0.15f, 1.2f)] private float walkStepInterval = 0.37f;
        [SerializeField, Range(0f, 1f)] private float walkVolume = 0.75f;
        [SerializeField] private float walkMinDistance = 2.0f;
        [SerializeField] private float walkMaxDistance = 22.0f;
        [SerializeField] private AudioClip attackClip = null;
        [SerializeField] private AudioClip bloodSpitClip = null;
        [SerializeField] private AudioClip hitClip = null;
        [SerializeField] private AudioClip deathClip = null;
        [SerializeField, Range(0f, 1f)] private float audioVolume = 0.85f;

        private CharacterController _controller;
        private CapsuleCollider _bodyHitbox;
        private SphereCollider _headHitbox;
        private Transform _torsoTrackBone;
        private Transform _headTrackBone;
        private Transform _jawTrackBone;
        private Animator _animator;
        private GhostRunAnimator _runAnimator;
        private AudioSource _audioSource;
        private AudioSource _walkAudioSource;
        private Renderer[] _renderers;
        private MaterialPropertyBlock _propBlock;

        private Transform _playerTransform;
        private PlayerHealth _playerHealth;

        private readonly List<Transform> _treeAnchors = new List<Transform>(200);
        private Bounds _houseExclusionBounds;
        private bool _hasHouseBounds;

        // 3D NavMesh & house-climbing navigation state
        private NavMeshPath _navPath;
        private readonly List<Vector3> _pathCorners = new List<Vector3>(32);
        private int _pathCornerIndex;
        private float _nextRepathTime;
        private Vector3 _smoothedMoveDir = Vector3.forward;
        private float _avoidanceSideBias = 1f;
        private float _stuckCheckTimer;
        private Vector3 _lastStuckCheckPos;
        private float _unstickTimer;
        private Vector3 _unstickDir;

        // Cached Thai House stair & doorway anchors (fallback when player stands off-NavMesh)
        private Transform _stairsRoot;
        private bool _hasHouseStairAnchors;
        private Vector3 _stairsBottomAnchor;
        private Vector3 _stairsTopAnchor;
        private Vector3 _doorwayOutsideAnchor;
        private Vector3 _doorwayInsideAnchor;
        private float _houseFloorElevation = 2.30f;

        private static readonly RaycastHit[] NavProbeHits = new RaycastHit[12];

        private float _currentHealth;
        private bool _isDead;
        private float _verticalVelocity;
        private float _nextAttackTime;
        private float _nextBloodSpitTime;
        private float _staggerUntilTime;
        private float _attackLungeTimer;
        private float _lastBloodBurstTime = -10f;
        private int _bloodBurstsThisShot;
        private float _lastHitAudioTime = -10f;
        private float _walkStepTimer;
        private bool _isWindingUpSpit;

        private Coroutine _flashRoutine;
        private Coroutine _deathRespawnRoutine;
        private Coroutine _bloodSpitRoutine;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private static AudioClip _proceduralAttackClip;
        private static AudioClip _proceduralSpitClip;
        private static AudioClip _proceduralHitClip;
        private static AudioClip _proceduralDeathClip;

        public bool IsAlive => !_isDead && _currentHealth > 0f;
        public float CurrentHealth => _currentHealth;
        public float MaxHealth => maxHealth;

        private void Awake()
        {
            bool normalized = NormalizeRawFbxIfNeeded();
            EnsureCharacterController();
            EnsureHitboxColliders();
            EnsureAudioSource();

            _animator = GetComponent<Animator>();
            _runAnimator = GetComponent<GhostRunAnimator>();
            if (normalized && _runAnimator != null)
            {
                _runAnimator.ReinitializeRig();
            }
            _renderers = GetComponentsInChildren<Renderer>(true);
            _propBlock = new MaterialPropertyBlock();

            _currentHealth = Mathf.Max(1f, maxHealth);
            _isDead = false;
        }

        private void LateUpdate()
        {
            if (!_isDead)
            {
                SyncHitboxesToSkeleton();
            }
        }

        private void OnEnable()
        {
            Until5AMTimeManager.OnDawnReached += HandleDawnReached;
            Until5AMTimeManager.OnNightReset += HandleNightReset;
        }

        private void OnDisable()
        {
            Until5AMTimeManager.OnDawnReached -= HandleDawnReached;
            Until5AMTimeManager.OnNightReset -= HandleNightReset;
        }

        private void Start()
        {
            _navPath = new NavMeshPath();
            _smoothedMoveDir = transform.forward;
            _lastStuckCheckPos = transform.position;

            FindPlayerReference();
            CacheHouseExclusionBounds();
            CacheHouseNavigationAnchors();
            CacheMapTrees();

            if (useNavMeshPathfinding)
            {
                ThaiHouseNavMeshManager.EnsureBuilt();
            }

            if (!Until5AMTimeManager.CanGhostsSpawn)
            {
                BanishAtDawn();
            }
        }

        private void Update()
        {
            if (_isDead || !Until5AMTimeManager.CanGhostsSpawn) return;

            if (_playerTransform == null || _playerHealth == null)
            {
                FindPlayerReference();
                if (_playerTransform == null) return;
            }

            if (_playerHealth.IsDead)
            {
                UpdateAnimationSpeed(0f);
                UpdateWalkAudio(0f);
                ApplyGravityOnly();
                return;
            }

            Vector3 toPlayer = _playerTransform.position - transform.position;
            Vector3 flatToPlayer = new Vector3(toPlayer.x, 0f, toPlayer.z);
            float flatDist = flatToPlayer.magnitude;
            float verticalDiff = Mathf.Abs(toPlayer.y);

            if (flatDist > detectionRange)
            {
                UpdateAnimationSpeed(0f);
                UpdateWalkAudio(0f);
                ApplyGravityOnly();
                return;
            }

            // Attack if within melee reach on the same elevation (never hits through the house floor)
            if (flatDist <= attackRange && verticalDiff <= 1.85f && Time.time >= _nextAttackTime)
            {
                PerformAttack();
            }
            else if (enableBloodSpit &&
                     !_isWindingUpSpit &&
                     Time.time >= _nextBloodSpitTime &&
                     flatDist >= bloodSpitMinRange &&
                     flatDist <= bloodSpitMaxRange &&
                     verticalDiff <= 5.5f &&
                     HasLineOfSightToPlayer())
            {
                _bloodSpitRoutine = StartCoroutine(BloodSpitRoutine());
            }

            // Determine 3D navigation waypoint (uses NavMesh to climb stairs, enter house, and route around obstacles)
            Vector3 navTarget = GetNextNavigationTarget(toPlayer, flatDist, verticalDiff);
            Vector3 toNavTarget = navTarget - transform.position;
            Vector3 flatToNav = new Vector3(toNavTarget.x, 0f, toNavTarget.z);
            Vector3 desiredDir = flatToNav.sqrMagnitude > 0.0025f
                ? flatToNav.normalized
                : (flatDist > 0.01f ? flatToPlayer / flatDist : transform.forward);

            // Proactively push closed Thai house double doors open right before touching them
            if (canPushOpenDoors)
            {
                TryPushDoorsAhead(desiredDir);
            }

            // Combine NavMesh direction with multi-height local obstacle avoidance & unstick recovery
            float targetSlopeY = toNavTarget.sqrMagnitude > 0.01f ? Mathf.Clamp(toNavTarget.normalized.y, 0f, 0.75f) : 0f;
            Vector3 steeredDir = ComputeSteeredDirection(desiredDir, targetSlopeY);
            if (_unstickTimer > 0f)
            {
                _unstickTimer -= Time.deltaTime;
                steeredDir = _unstickDir;
            }

            if (steeredDir.sqrMagnitude > 0.001f)
            {
                _smoothedMoveDir = Vector3.Slerp(
                    _smoothedMoveDir.sqrMagnitude > 0.001f ? _smoothedMoveDir.normalized : steeredDir,
                    steeredDir.normalized,
                    1f - Mathf.Exp(-12f * Time.deltaTime));
                _smoothedMoveDir.y = 0f;
                if (_smoothedMoveDir.sqrMagnitude > 0.0001f) _smoothedMoveDir.Normalize();
            }

            Vector3 moveDir = _smoothedMoveDir.sqrMagnitude > 0.001f ? _smoothedMoveDir : steeredDir;

            // Face player only when close on same floor or spitting; otherwise face path/stairs smoothly
            bool closeOnSameFloor = flatDist <= attackRange + 0.9f && verticalDiff <= 1.6f;
            Vector3 directPlayerDir = flatDist > 0.01f ? flatToPlayer / flatDist : transform.forward;
            Vector3 lookDir = (_isWindingUpSpit || closeOnSameFloor) ? directPlayerDir : moveDir;
            if (lookDir.sqrMagnitude > 0.001f)
            {
                Quaternion targetRot = Quaternion.LookRotation(lookDir, Vector3.up);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, Time.deltaTime * turnSpeed);
            }

            // IMPORTANT: Check verticalDiff so Ghost never stops underneath the house below an upstairs player!
            bool withinStopReach = flatDist <= stopDistance && verticalDiff <= 1.35f;

            float speed = 0f;
            if (_isWindingUpSpit)
            {
                speed = chaseSpeed * 0.22f;
            }
            else if (_attackLungeTimer > 0f)
            {
                _attackLungeTimer -= Time.deltaTime;
                speed = (!withinStopReach || flatDist > 0.9f) ? attackLungeSpeed : 0.4f;
            }
            else if (!withinStopReach)
            {
                speed = chaseSpeed;
            }

            if (Time.time < _staggerUntilTime)
            {
                speed *= 0.30f;
            }

            MoveCharacter(moveDir * speed);
            UpdateStuckRecovery(desiredDir, speed);
            UpdateAnimationSpeed(speed);
            UpdateWalkAudio(speed);
        }

        /// <summary>
        /// IDamageable entry point called by ShotgunWeapon pellets and RevolverWeapon BulletProjectiles.
        /// </summary>
        public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitNormal, Vector3 hitDirection)
        {
            if (!IsAlive || amount <= 0f) return;

            bool isHeadshot = (hitPoint.y - transform.position.y) >= headshotHeightThreshold;
            float finalDamage = isHeadshot ? amount * headshotMultiplier : amount;
            _currentHealth = Mathf.Max(0f, _currentHealth - finalDamage);

            // Spawn juicy 3D blood splatter (throttled cleanly for 8-pellet shotgun blasts)
            if (Time.time - _lastBloodBurstTime > 0.05f)
            {
                _bloodBurstsThisShot = 0;
                _lastBloodBurstTime = Time.time;
            }

            if (_bloodBurstsThisShot < 3)
            {
                float bloodScale = isHeadshot ? 1.30f : (_bloodBurstsThisShot == 0 ? 1.05f : 0.72f);
                bool dropGround = _bloodBurstsThisShot == 0;
                BloodSplatterVFX.SpawnHitBlood(hitPoint, hitNormal, hitDirection, bloodScale, dropGround);
                _bloodBurstsThisShot++;
            }

            // Brief stagger & red hit flash
            _staggerUntilTime = Mathf.Max(_staggerUntilTime, Time.time + hitStaggerDuration);
            if (_flashRoutine != null) StopCoroutine(_flashRoutine);
            _flashRoutine = StartCoroutine(HitFlashRoutine());

            // Flesh hit audio (throttled so shotgun pellets don't stack)
            if (Time.time - _lastHitAudioTime > 0.08f)
            {
                _lastHitAudioTime = Time.time;
                PlaySound(hitClip != null ? hitClip : GetProceduralHitClip(), 0.78f, Random.Range(0.90f, 1.12f));
            }

            if (_currentHealth <= 0f)
            {
                Die();
            }
        }

        private void PerformAttack()
        {
            _nextAttackTime = Time.time + attackCooldown;
            _attackLungeTimer = 0.22f;

            if (_playerHealth != null && _playerHealth.IsAlive)
            {
                _playerHealth.TakeGhostMeleeDamage(attackDamage);
            }

            PlaySound(attackClip != null ? attackClip : GetProceduralAttackClip(), 0.95f, Random.Range(0.92f, 1.08f));
        }

        private IEnumerator BloodSpitRoutine()
        {
            _isWindingUpSpit = true;
            _nextBloodSpitTime = Time.time + bloodSpitCooldown;

            // Brief telegraph pause while facing the player so they can see & dodge the incoming blood spit
            float elapsed = 0f;
            while (elapsed < bloodSpitWindupDuration)
            {
                if (_isDead || !Until5AMTimeManager.CanGhostsSpawn || _playerHealth == null || _playerHealth.IsDead)
                {
                    _isWindingUpSpit = false;
                    _bloodSpitRoutine = null;
                    yield break;
                }
                elapsed += Time.deltaTime;
                yield return null;
            }

            _isWindingUpSpit = false;

            if (_playerTransform != null && !_isDead && Until5AMTimeManager.CanGhostsSpawn)
            {
                Vector3 mouthPos = GetMouthWorldPosition();
                Vector3 targetPos = _playerTransform.position + Vector3.up * 1.25f;
                Vector3 aimDir = (targetPos - mouthPos).normalized;

                // Small crimson spray mist right at the Ghost's mouth when spitting
                BloodSplatterVFX.SpawnHitBlood(mouthPos, aimDir, aimDir, scale: 0.65f, spawnGroundDrop: false);

                // Launch the 3D arcing blood projectile toward the player
                GhostBloodProjectile.Spawn(mouthPos, targetPos, bloodSpitSpeed, bloodSpitGravity, bloodSpitDamage, transform);

                PlaySound(bloodSpitClip != null ? bloodSpitClip : GetProceduralSpitClip(), 0.92f, Random.Range(0.92f, 1.08f));
            }

            _bloodSpitRoutine = null;
        }

        private Vector3 GetMouthWorldPosition()
        {
            if (_jawTrackBone != null)
            {
                return _jawTrackBone.position + transform.forward * 0.14f;
            }
            if (_headTrackBone != null)
            {
                return _headTrackBone.position + transform.forward * 0.18f;
            }
            return transform.position + Vector3.up * 1.48f + transform.forward * 0.25f;
        }

        private bool HasLineOfSightToPlayer()
        {
            if (_playerTransform == null) return false;
            Vector3 origin = GetMouthWorldPosition();
            Vector3 target = _playerTransform.position + Vector3.up * 1.2f;
            Vector3 dir = target - origin;
            float dist = dir.magnitude;
            if (dist < 0.5f) return true;

            RaycastHit[] hits = Physics.RaycastAll(origin, dir / dist, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hits.Length; i++)
            {
                Collider col = hits[i].collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(transform)) continue;
                if (col.transform.IsChildOf(_playerTransform)) continue;
                return false; // Blocked by a wall, door, or tree
            }
            return true;
        }

        private void Die()
        {
            if (_isDead) return;
            _isDead = true;
            _isWindingUpSpit = false;

            if (_bloodSpitRoutine != null)
            {
                StopCoroutine(_bloodSpitRoutine);
                _bloodSpitRoutine = null;
            }

            if (_flashRoutine != null)
            {
                StopCoroutine(_flashRoutine);
                _flashRoutine = null;
            }
            ClearColorOverride();

            // Heavy death blood explosion
            BloodSplatterVFX.SpawnDeathBloodBurst(transform.position + Vector3.up * 1.0f);
            PlaySound(deathClip != null ? deathClip : GetProceduralDeathClip(), 1.0f, Random.Range(0.92f, 1.04f));

            // Chance to reward bonus reserve ammo and drop a 40D (1) health drink silently
            TryGrantAmmoRewardToPlayer();
            TryDropHealthDrink();

            if (_deathRespawnRoutine != null) StopCoroutine(_deathRespawnRoutine);
            _deathRespawnRoutine = StartCoroutine(DeathAndTreeRespawnRoutine());
        }

        private void TryGrantAmmoRewardToPlayer()
        {
            if (ammoDropChance <= 0f) return;
            if (Random.value > ammoDropChance) return;

            PlayerWeaponInteractor interactor = _playerTransform != null
                ? _playerTransform.GetComponent<PlayerWeaponInteractor>()
                : null;
            if (interactor == null)
            {
                interactor = FindAnyObjectByType<PlayerWeaponInteractor>();
            }
            if (interactor == null) return;

            GunWeapon equipped = interactor.EquippedGun;
            if (equipped == null || equipped.InfiniteReserveAmmo) return;

            int minAmt = Mathf.Max(1, minAmmoReward);
            int maxAmt = Mathf.Max(minAmt, maxAmmoReward);
            int reward = Random.Range(minAmt, maxAmt + 1);

            equipped.AddReserveAmmo(reward);
            interactor.NotifyAmmoReceived(reward, equipped.WeaponName);
        }

        private void TryDropHealthDrink()
        {
            if (healthDrinkDropChance <= 0f) return;
            if (Random.value > healthDrinkDropChance) return;

            HealthDrinkItem dropped = HealthDrinkItem.SpawnSilentDrop(
                transform.position,
                ignoreRoot: transform,
                customPrefab: healthDrinkDropPrefab,
                maxWorldDrops: maxDroppedDrinksInWorld);

            if (dropped == null) return;

            PlayerWeaponInteractor interactor = _playerTransform != null
                ? _playerTransform.GetComponent<PlayerWeaponInteractor>()
                : null;
            if (interactor == null)
            {
                interactor = FindAnyObjectByType<PlayerWeaponInteractor>();
            }
            if (interactor != null)
            {
                interactor.NotifyHealthDrinkDropped(dropped.ItemName);
            }
        }

        private IEnumerator DeathAndTreeRespawnRoutine()
        {
            // Disable collider/movement immediately so dead ghost cannot block shots or hurt player
            SetCollidersEnabled(false);
            UpdateAnimationSpeed(0f);
            StopWalkAudio();

            // Dramatic collapse backward
            Quaternion startRot = transform.rotation;
            Quaternion fallRot = startRot * Quaternion.Euler(-82f, 0f, Random.Range(-15f, 15f));
            Vector3 startPos = transform.position;

            float t = 0f;
            while (t < deathCollapseDuration)
            {
                t += Time.deltaTime;
                float p = Mathf.Clamp01(t / Mathf.Max(0.05f, deathCollapseDuration));
                float ease = p * p;
                transform.rotation = Quaternion.Slerp(startRot, fallRot, ease);
                transform.position = startPos + Vector3.down * (0.28f * ease);
                yield return null;
            }

            // Hide ghost while waiting to respawn among the trees
            SetVisualsVisible(false);

            // If 5:00 AM dawn has already arrived, do NOT respawn!
            if (!Until5AMTimeManager.CanGhostsSpawn)
            {
                _deathRespawnRoutine = null;
                yield break;
            }

            float waitElapsed = 0f;
            float waitTarget = Mathf.Max(0.5f, respawnDelay);
            while (waitElapsed < waitTarget)
            {
                if (!Until5AMTimeManager.CanGhostsSpawn)
                {
                    _deathRespawnRoutine = null;
                    yield break;
                }
                waitElapsed += Time.deltaTime;
                yield return null;
            }

            // Respawn randomly near a tree (NEVER inside the house)
            RespawnNearRandomTree();
            _deathRespawnRoutine = null;
        }

        private void HandleDawnReached()
        {
            BanishAtDawn();
        }

        private void HandleNightReset()
        {
            if (_isDead)
            {
                if (_deathRespawnRoutine != null)
                {
                    StopCoroutine(_deathRespawnRoutine);
                    _deathRespawnRoutine = null;
                }
                RespawnNearRandomTree();
            }
        }

        private void BanishAtDawn()
        {
            if (_bloodSpitRoutine != null)
            {
                StopCoroutine(_bloodSpitRoutine);
                _bloodSpitRoutine = null;
            }
            _isWindingUpSpit = false;
            if (_deathRespawnRoutine != null)
            {
                StopCoroutine(_deathRespawnRoutine);
                _deathRespawnRoutine = null;
            }
            if (_flashRoutine != null)
            {
                StopCoroutine(_flashRoutine);
                _flashRoutine = null;
            }
            ClearColorOverride();

            _isDead = true;
            SetCollidersEnabled(false);
            UpdateAnimationSpeed(0f);
            StopWalkAudio();
            SetVisualsVisible(false);
        }

        private void RespawnNearRandomTree()
        {
            if (_treeAnchors.Count == 0)
            {
                CacheMapTrees();
            }

            Vector3 spawnPos = FindRandomTreeRespawnPosition();
            transform.position = spawnPos;

            if (_playerTransform != null)
            {
                Vector3 toPlayer = _playerTransform.position - spawnPos;
                toPlayer.y = 0f;
                transform.rotation = toPlayer.sqrMagnitude > 0.01f
                    ? Quaternion.LookRotation(toPlayer.normalized, Vector3.up)
                    : Quaternion.identity;
            }
            else
            {
                transform.rotation = Quaternion.identity;
            }

            _currentHealth = Mathf.Max(1f, maxHealth);
            _verticalVelocity = 0f;
            _staggerUntilTime = 0f;
            _attackLungeTimer = 0f;
            _nextAttackTime = Time.time + 0.8f;
            _nextBloodSpitTime = Time.time + 2.2f;
            _isWindingUpSpit = false;
            _isDead = false;

            // Reset 3D pathfinding & stuck state for fresh chase
            _pathCorners.Clear();
            _pathCornerIndex = 0;
            _nextRepathTime = 0f;
            _unstickTimer = 0f;
            _stuckCheckTimer = 0f;
            _lastStuckCheckPos = spawnPos;
            _smoothedMoveDir = transform.forward;

            SetVisualsVisible(true);
            SetCollidersEnabled(true);
        }

        private Vector3 FindRandomTreeRespawnPosition()
        {
            Vector3 playerPos = _playerTransform != null ? _playerTransform.position : Vector3.zero;

            // Pass 1: Prefer a tree outside the house and within [minRespawnDistFromPlayer .. maxRespawnDistFromPlayer]
            if (TrySampleTreeSpawn(playerPos, minRespawnDistFromPlayer, maxRespawnDistFromPlayer, 50, out Vector3 pos))
            {
                return pos;
            }

            // Pass 2: Any tree outside the house at least 10m away from player
            if (TrySampleTreeSpawn(playerPos, 10f, 999f, 50, out pos))
            {
                return pos;
            }

            // Pass 3: Any tree strictly outside the house
            if (TrySampleTreeSpawn(playerPos, 0f, 999f, 50, out pos))
            {
                return pos;
            }

            // Last-resort ring outside house clearing (never inside the house)
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float radius = 22f;
            Vector3 fallback = new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
            fallback.y = SampleGroundHeight(fallback, 0f);
            return fallback;
        }

        private bool TrySampleTreeSpawn(Vector3 playerPos, float minPlayerDist, float maxPlayerDist, int maxAttempts, out Vector3 result)
        {
            result = Vector3.zero;
            int treeCount = _treeAnchors.Count;
            if (treeCount == 0) return false;

            float minSq = minPlayerDist * minPlayerDist;
            float maxSq = maxPlayerDist * maxPlayerDist;

            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                Transform tree = _treeAnchors[Random.Range(0, treeCount)];
                if (tree == null) continue;

                Vector3 treePos = tree.position;
                if (IsInsideHouseExclusion(treePos)) continue;

                // Pick a point around the tree trunk (outside trunk collider)
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float offsetDist = Random.Range(treeSpawnOffsetMin, treeSpawnOffsetMax);
                Vector3 candidate = treePos + new Vector3(Mathf.Cos(angle) * offsetDist, 0f, Mathf.Sin(angle) * offsetDist);

                // Strictly forbid spawning inside or near the Thai house
                if (IsInsideHouseExclusion(candidate)) continue;

                Vector3 toPlayer = candidate - playerPos;
                toPlayer.y = 0f;
                float distSq = toPlayer.sqrMagnitude;
                if (distSq < minSq || distSq > maxSq) continue;

                float groundY = SampleGroundHeight(candidate, treePos.y);
                candidate.y = groundY + 0.05f;

                // Make sure we aren't spawning embedded inside a tree trunk or solid wall
                if (Physics.CheckCapsule(candidate + Vector3.up * 0.55f, candidate + Vector3.up * 1.45f, 0.38f, ~0, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                result = candidate;
                return true;
            }

            return false;
        }

        private bool IsInsideHouseExclusion(Vector3 worldPos)
        {
            if (_hasHouseBounds)
            {
                Vector3 testPos = new Vector3(worldPos.x, _houseExclusionBounds.center.y, worldPos.z);
                if (_houseExclusionBounds.Contains(testPos)) return true;
            }

            // Hard safety zone covering the Thai House footprint + stairs around origin
            if (worldPos.x >= -9.5f && worldPos.x <= 9.5f && worldPos.z >= -11.5f && worldPos.z <= 10.5f)
            {
                return true;
            }

            return false;
        }

        private float SampleGroundHeight(Vector3 xzPos, float fallbackY)
        {
            Vector3 rayStart = new Vector3(xzPos.x, fallbackY + 25f, xzPos.z);
            RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, 60f, ~0, QueryTriggerInteraction.Ignore);
            float bestY = fallbackY;
            float bestDist = float.MaxValue;

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit h = hits[i];
                if (h.collider == null) continue;
                if (h.collider.transform.IsChildOf(transform)) continue;
                if (_playerTransform != null && h.collider.transform.IsChildOf(_playerTransform)) continue;
                if (h.normal.y < 0.65f) continue;

                // Ignore tree canopy/trunks & house roofs when finding terrain ground
                string pathName = h.collider.name;
                Transform p = h.collider.transform.parent;
                if (pathName.Contains("Tree") || pathName.Contains("Trunk") || pathName.Contains("Foliage") || pathName.Contains("Leaf"))
                    continue;
                if (p != null && (p.name.Contains("Tree") || p.name.Contains("Banana") || p.name.Contains("Bamboo")))
                    continue;

                if (h.distance < bestDist)
                {
                    bestDist = h.distance;
                    bestY = h.point.y;
                }
            }

            return bestY;
        }

        private void CacheMapTrees()
        {
            _treeAnchors.Clear();

            AddDirectChildrenOf("ForestTrees");
            AddDirectChildrenOf("BananaTrees");

            // Fallback: scan for any GameObjects named Tree_* or BananaTree_* if groups were renamed
            if (_treeAnchors.Count == 0)
            {
                Transform[] all = FindObjectsByType<Transform>(FindObjectsSortMode.None);
                for (int i = 0; i < all.Length; i++)
                {
                    string n = all[i].name;
                    if (n.StartsWith("Tree_") || n.StartsWith("BananaTree_"))
                    {
                        if (!IsInsideHouseExclusion(all[i].position))
                        {
                            _treeAnchors.Add(all[i]);
                        }
                    }
                }
            }
        }

        private void AddDirectChildrenOf(string groupName)
        {
            GameObject group = GameObject.Find(groupName);
            if (group == null) return;

            Transform t = group.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                Transform child = t.GetChild(i);
                if (child != null && !IsInsideHouseExclusion(child.position))
                {
                    _treeAnchors.Add(child);
                }
            }
        }

        private void CacheHouseExclusionBounds()
        {
            _hasHouseBounds = false;
            string[] housePartNames =
            {
                "ThaiHouse_Main",
                "ThaiHouse",
                "MainHouse_Walls",
                "Floor_And_Veranda",
                "Stilts_And_Beams",
                "ThaiRoof_System"
            };

            Bounds combined = new Bounds();
            bool initialized = false;

            for (int i = 0; i < housePartNames.Length; i++)
            {
                GameObject obj = GameObject.Find(housePartNames[i]);
                if (obj == null) continue;

                Renderer[] rends = obj.GetComponentsInChildren<Renderer>(true);
                for (int r = 0; r < rends.Length; r++)
                {
                    if (!initialized)
                    {
                        combined = rends[r].bounds;
                        initialized = true;
                    }
                    else
                    {
                        combined.Encapsulate(rends[r].bounds);
                    }
                }
            }

            if (initialized)
            {
                combined.Expand(new Vector3(houseExclusionPadding * 2f, 20f, houseExclusionPadding * 2f));
                _houseExclusionBounds = combined;
                _hasHouseBounds = true;
            }
        }

        private void CacheHouseNavigationAnchors()
        {
            _hasHouseStairAnchors = false;

            GameObject stairsObj = GameObject.Find("FrontStaircase");
            if (stairsObj != null)
            {
                _stairsRoot = stairsObj.transform;

                Transform firstStep = _stairsRoot.Find("Step_1");
                Transform lastStep = _stairsRoot.Find("Step_9");
                if (firstStep != null && lastStep != null)
                {
                    Vector3 climbDir = lastStep.position - firstStep.position;
                    climbDir.y = 0f;
                    if (climbDir.sqrMagnitude < 0.01f) climbDir = Vector3.forward;
                    climbDir.Normalize();

                    _stairsBottomAnchor = firstStep.position - climbDir * 0.75f;
                    _stairsBottomAnchor.y = Mathf.Max(0f, firstStep.position.y - 0.15f);

                    _stairsTopAnchor = lastStep.position + climbDir * 0.75f;
                    _stairsTopAnchor.y = lastStep.position.y + 0.20f;
                    _houseFloorElevation = _stairsTopAnchor.y;
                    _hasHouseStairAnchors = true;
                }
            }

            // Locate front doorway center for indoor/outdoor transition fallback
            GameObject doorL = GameObject.Find("DoorHinge_L");
            GameObject doorR = GameObject.Find("DoorHinge_R");
            if (doorL != null && doorR != null)
            {
                Vector3 mid = (doorL.transform.position + doorR.transform.position) * 0.5f;
                float floorY = _hasHouseStairAnchors ? _houseFloorElevation : 2.45f;
                _doorwayOutsideAnchor = new Vector3(mid.x, floorY, mid.z - 0.75f);
                _doorwayInsideAnchor = new Vector3(mid.x, floorY + 0.10f, mid.z + 0.75f);
            }
            else if (_hasHouseStairAnchors)
            {
                _doorwayOutsideAnchor = new Vector3(_stairsTopAnchor.x, _houseFloorElevation, -1.75f);
                _doorwayInsideAnchor = new Vector3(_stairsTopAnchor.x, _houseFloorElevation + 0.10f, -0.25f);
            }
        }

        private Vector3 GetNextNavigationTarget(Vector3 toPlayer, float flatDist, float verticalDiff)
        {
            if (_playerTransform == null) return transform.position + transform.forward;

            // If we are very close on the same floor with clear line of sight, chase directly
            if (flatDist <= stopDistance + 1.2f && verticalDiff <= 1.2f && !HasObstacleAhead(transform.position, toPlayer.normalized, flatDist))
            {
                return _playerTransform.position;
            }

            // Refresh 3D NavMesh path periodically
            if (useNavMeshPathfinding && Time.time >= _nextRepathTime)
            {
                _nextRepathTime = Time.time + repathInterval;
                RefreshNavMeshPath();
            }

            // Advance through NavMesh corners with BOTH horizontal AND vertical reach checks
            // (prevents skipping upstairs waypoints while still underneath the house!)
            if (_pathCorners.Count > 0)
            {
                while (_pathCornerIndex < _pathCorners.Count)
                {
                    Vector3 corner = _pathCorners[_pathCornerIndex];
                    Vector3 d = corner - transform.position;
                    float cornerFlat = new Vector2(d.x, d.z).magnitude;
                    float cornerVert = Mathf.Abs(d.y);

                    if (cornerFlat <= waypointReachRadius && cornerVert <= 1.15f)
                    {
                        _pathCornerIndex++;
                    }
                    else
                    {
                        break;
                    }
                }

                if (_pathCornerIndex < _pathCorners.Count)
                {
                    return _pathCorners[_pathCornerIndex];
                }
            }

            // Staircase fallback if NavMesh path couldn't bridge floor elevations (e.g. player standing on a table)
            if (_hasHouseStairAnchors && verticalDiff > 1.35f)
            {
                float midFloorY = _houseFloorElevation * 0.55f;
                bool ghostUpstairs = transform.position.y >= midFloorY;
                bool playerUpstairs = _playerTransform.position.y >= midFloorY;

                if (!ghostUpstairs && playerUpstairs)
                {
                    float distToBottom = Vector2.Distance(
                        new Vector2(transform.position.x, transform.position.z),
                        new Vector2(_stairsBottomAnchor.x, _stairsBottomAnchor.z));
                    return distToBottom > 1.1f ? _stairsBottomAnchor : _stairsTopAnchor;
                }

                if (ghostUpstairs && !playerUpstairs)
                {
                    // If inside the main room, exit through front doorway first before heading down stairs
                    if (transform.position.z > _doorwayOutsideAnchor.z + 0.6f)
                    {
                        return _doorwayOutsideAnchor;
                    }
                    float distToTop = Vector2.Distance(
                        new Vector2(transform.position.x, transform.position.z),
                        new Vector2(_stairsTopAnchor.x, _stairsTopAnchor.z));
                    return distToTop > 1.1f ? _stairsTopAnchor : _stairsBottomAnchor;
                }
            }

            return _playerTransform.position;
        }

        private void RefreshNavMeshPath()
        {
            if (_playerTransform == null) return;
            if (!ThaiHouseNavMeshManager.IsReady && !ThaiHouseNavMeshManager.EnsureBuilt()) return;
            if (_navPath == null) _navPath = new NavMeshPath();

            // Sample start tightly first so an under-house ghost stays snapped to ground (not 2nd floor!)
            bool hasStart = NavMesh.SamplePosition(transform.position, out NavMeshHit startHit, 1.45f, NavMesh.AllAreas)
                         || NavMesh.SamplePosition(transform.position, out startHit, 3.2f, NavMesh.AllAreas);

            // Sample player tightly first, widening only if player is jumping or standing on a table/prop
            bool hasEnd = NavMesh.SamplePosition(_playerTransform.position, out NavMeshHit endHit, 1.65f, NavMesh.AllAreas)
                       || NavMesh.SamplePosition(_playerTransform.position, out endHit, 4.5f, NavMesh.AllAreas);

            if (!hasStart || !hasEnd)
            {
                _pathCorners.Clear();
                _pathCornerIndex = 0;
                return;
            }

            if (NavMesh.CalculatePath(startHit.position, endHit.position, NavMesh.AllAreas, _navPath)
                && _navPath.status != NavMeshPathStatus.PathInvalid
                && _navPath.corners != null
                && _navPath.corners.Length > 1)
            {
                // If partial path fails to reach the player's elevation, let stair fallback take over
                Vector3 finalCorner = _navPath.corners[_navPath.corners.Length - 1];
                if (_navPath.status == NavMeshPathStatus.PathPartial
                    && Mathf.Abs(finalCorner.y - _playerTransform.position.y) > 1.4f
                    && _hasHouseStairAnchors)
                {
                    _pathCorners.Clear();
                    _pathCornerIndex = 0;
                    return;
                }

                _pathCorners.Clear();
                for (int i = 0; i < _navPath.corners.Length; i++)
                {
                    _pathCorners.Add(_navPath.corners[i]);
                }
                _pathCornerIndex = 1;
            }
            else
            {
                _pathCorners.Clear();
                _pathCornerIndex = 0;
            }
        }

        private void TryPushDoorsAhead(Vector3 moveDir)
        {
            if (moveDir.sqrMagnitude < 0.001f) return;

            Vector3 origin = transform.position + Vector3.up * 0.95f;
            int hitCount = Physics.SphereCastNonAlloc(
                origin,
                0.36f,
                moveDir.normalized,
                NavProbeHits,
                doorOpenProbeDistance,
                ~0,
                QueryTriggerInteraction.Collide);

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = NavProbeHits[i].collider;
                if (col == null) continue;
                PushOpenDoor door = col.GetComponentInParent<PushOpenDoor>();
                if (door != null && !door.IsOpen)
                {
                    door.PushOpenFrom(transform.position, moveDir.normalized, _controller);
                }
            }
        }

        private void UpdateStuckRecovery(Vector3 desiredDir, float currentSpeed)
        {
            if (currentSpeed < 1.1f || _isWindingUpSpit)
            {
                _stuckCheckTimer = 0f;
                _lastStuckCheckPos = transform.position;
                return;
            }

            _stuckCheckTimer += Time.deltaTime;
            if (_stuckCheckTimer < stuckCheckInterval) return;

            Vector3 delta = transform.position - _lastStuckCheckPos;
            float movedFlat = new Vector2(delta.x, delta.z).magnitude;
            float movedVert = Mathf.Abs(delta.y);

            _stuckCheckTimer = 0f;
            _lastStuckCheckPos = transform.position;

            if (movedFlat < stuckMinMoveDistance && movedVert < 0.15f)
            {
                // Stuck on an obstacle corner: repath immediately and sidestep smoothly
                _nextRepathTime = 0f;
                _avoidanceSideBias = -_avoidanceSideBias;

                Vector3 side = Vector3.Cross(Vector3.up, desiredDir).normalized * _avoidanceSideBias;
                Vector3 candidate = (side * 0.85f + desiredDir * 0.35f).normalized;
                if (HasObstacleAhead(transform.position, candidate, 1.1f))
                {
                    candidate = (-side * 0.85f + desiredDir * 0.25f).normalized;
                }

                _unstickDir = candidate.sqrMagnitude > 0.01f ? candidate : side;
                _unstickTimer = 0.42f;
            }
        }

        private Vector3 ComputeSteeredDirection(Vector3 desiredDir, float climbSlopeY = 0f)
        {
            if (desiredDir.sqrMagnitude < 0.0001f) return transform.forward;
            desiredDir.y = 0f;
            desiredDir.Normalize();

            if (!HasObstacleAhead(transform.position, desiredDir, obstacleProbeDistance, climbSlopeY))
            {
                return desiredDir;
            }

            // Probe fan angles on both sides, preferring current _avoidanceSideBias to prevent left/right jitter
            float[] magnitudes = { 24f, 48f, 74f, 104f, 134f };
            float primary = _avoidanceSideBias >= 0f ? 1f : -1f;

            for (int i = 0; i < magnitudes.Length; i++)
            {
                float mag = magnitudes[i];

                Vector3 candA = Quaternion.Euler(0f, primary * mag, 0f) * desiredDir;
                if (!HasObstacleAhead(transform.position, candA, obstacleProbeDistance, climbSlopeY))
                {
                    return candA.normalized;
                }

                Vector3 candB = Quaternion.Euler(0f, -primary * mag, 0f) * desiredDir;
                if (!HasObstacleAhead(transform.position, candB, obstacleProbeDistance, climbSlopeY))
                {
                    _avoidanceSideBias = -primary;
                    return candB.normalized;
                }
            }

            // Narrow passage fallback with shorter probe distance
            float shortDist = obstacleProbeDistance * 0.55f;
            for (int i = 0; i < magnitudes.Length; i++)
            {
                float mag = magnitudes[i];
                Vector3 candA = Quaternion.Euler(0f, primary * mag, 0f) * desiredDir;
                if (!HasObstacleAhead(transform.position, candA, shortDist, climbSlopeY))
                {
                    return candA.normalized;
                }
                Vector3 candB = Quaternion.Euler(0f, -primary * mag, 0f) * desiredDir;
                if (!HasObstacleAhead(transform.position, candB, shortDist, climbSlopeY))
                {
                    _avoidanceSideBias = -primary;
                    return candB.normalized;
                }
            }

            return desiredDir;
        }

        private bool HasObstacleAhead(Vector3 feetPos, Vector3 dir, float dist, float climbSlopeY = 0f)
        {
            if (dir.sqrMagnitude < 0.0001f || dist <= 0.05f) return false;
            dir.y = 0f;
            dir.Normalize();

            // Tilt probe direction upward when climbing stairs so upper floor slabs (VerandaFloor) are not mistaken for walls
            Vector3 probeDir = climbSlopeY > 0.12f
                ? new Vector3(dir.x, climbSlopeY, dir.z).normalized
                : dir;
            bool isClimbing = climbSlopeY > 0.18f;

            // Probe at two body heights (waist + chest) with SphereCast so shoulders/hips clear trees, tables, & doorframes
            return IsBlockedAtHeight(feetPos + Vector3.up * 0.62f, feetPos.y, probeDir, dist, 0.27f, isClimbing)
                || IsBlockedAtHeight(feetPos + Vector3.up * 1.28f, feetPos.y, probeDir, dist, 0.27f, isClimbing);
        }

        private bool IsBlockedAtHeight(Vector3 origin, float feetY, Vector3 dir, float dist, float radius, bool isClimbing)
        {
            int hitCount = Physics.SphereCastNonAlloc(origin, radius, dir, NavProbeHits, dist, ~0, QueryTriggerInteraction.Ignore);
            float maxStepRise = (_controller != null ? _controller.stepOffset : 0.40f) + 0.08f;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit hit = NavProbeHits[i];
                Collider col = hit.collider;
                if (col == null) continue;
                if (col.transform.IsChildOf(transform)) continue;
                if (_playerTransform != null && col.transform.IsChildOf(_playerTransform)) continue;

                // Doors can be pushed open, so don't steer away from them
                if (canPushOpenDoors && col.GetComponentInParent<PushOpenDoor>() != null) continue;

                // Ignore walkable ground/slopes and staircase steps so Ghost runs straight up the stairs
                if (hit.normal.y > 0.52f) continue;
                if (hit.point.y - feetY <= maxStepRise) continue;
                if (_stairsRoot != null && col.transform.IsChildOf(_stairsRoot) && col.name.StartsWith("Step_")) continue;
                if (isClimbing && (col.name == "VerandaFloor" || col.name == "MainRoomFloor")) continue;

                return true;
            }

            return false;
        }

        private void MoveCharacter(Vector3 horizontalVelocity)
        {
            if (_controller == null || !_controller.enabled) return;

            if (_controller.isGrounded && _verticalVelocity < 0f)
            {
                _verticalVelocity = -2.5f;
            }
            _verticalVelocity += gravity * Time.deltaTime;

            Vector3 motion = (horizontalVelocity + Vector3.up * _verticalVelocity) * Time.deltaTime;
            _controller.Move(motion);
        }

        private void ApplyGravityOnly()
        {
            MoveCharacter(Vector3.zero);
        }

        private void UpdateAnimationSpeed(float moveSpeed)
        {
            if (_runAnimator != null)
            {
                _runAnimator.SetMoveSpeed(moveSpeed, chaseSpeed);
            }

            if (_animator != null && _animator.runtimeAnimatorController != null)
            {
                float targetAnimSpeed = moveSpeed > 0.1f
                    ? Mathf.Clamp(moveSpeed / Mathf.Max(0.5f, chaseSpeed), 0.35f, 1.45f)
                    : 0.0f;
                _animator.speed = Mathf.Lerp(_animator.speed, targetAnimSpeed, Time.deltaTime * 10f);
            }
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            if (!canPushOpenDoors || hit.collider == null) return;
            PushOpenDoor door = hit.collider.GetComponentInParent<PushOpenDoor>();
            if (door != null)
            {
                door.PushOpenFrom(transform.position, hit.moveDirection, _controller);
            }
        }

        private void FindPlayerReference()
        {
            _playerHealth = FindAnyObjectByType<PlayerHealth>();
            if (_playerHealth != null)
            {
                _playerTransform = _playerHealth.transform;
                return;
            }

            FirstPersonController fpc = FindAnyObjectByType<FirstPersonController>();
            if (fpc != null)
            {
                _playerTransform = fpc.transform;
                _playerHealth = fpc.GetComponent<PlayerHealth>();
            }
        }

        /// <summary>
        /// If attached directly onto a raw Scratch_Slendrina (merge) FBX instance (which has a built-in
        /// ~3.9m offset and -47° Y tilt on child Scratch_Slendrina), aligns the visual mesh cleanly to
        /// this root so the CharacterController hitbox and forward chase direction match 100%.
        /// </summary>
        private bool NormalizeRawFbxIfNeeded()
        {
            Transform modelChild = transform.Find("Scratch_Slendrina");
            if (modelChild == null) return false;

            bool changed = false;

            // 0. Always keep root at scale (1,1,1) so CharacterController & hitboxes are in true 1:1 world meters!
            //    (If the user scaled the root up 40x-50x for the tiny cm FBX, transfer that scale to modelChild.)
            if ((transform.localScale - Vector3.one).sqrMagnitude > 0.0001f)
            {
                Vector3 rootScale = transform.localScale;
                transform.localScale = Vector3.one;
                modelChild.localScale = Vector3.Scale(modelChild.localScale, rootScale);
                modelChild.localPosition = Vector3.Scale(modelChild.localPosition, rootScale);
                changed = true;
            }

            Transform lThigh = FindDeepChild(modelChild, "Bip01 L Thigh");
            Transform rThigh = FindDeepChild(modelChild, "Bip01 R Thigh");
            Transform lFoot = FindDeepChild(modelChild, "Bip01 L Foot");
            Transform rFoot = FindDeepChild(modelChild, "Bip01 R Foot");
            Transform lToe = FindDeepChild(modelChild, "Bip01 L Toe0");
            Transform head = FindDeepChild(modelChild, "Bip01 Head");

            // 1. Auto-scale to target human/horror height (works even for raw cm-scale ~0.035m FBX!)
            if (autoScaleToTargetHeight && targetHeightMeters > 0.5f)
            {
                float currentHeight = MeasureCurrentHeight(modelChild, lFoot, rFoot, head);
                if (currentHeight > 0.001f && Mathf.Abs(currentHeight - targetHeightMeters) > 0.06f)
                {
                    float scaleFactor = targetHeightMeters / currentHeight;
                    modelChild.localScale *= scaleFactor;
                    changed = true;
                }
            }

            // 2. Fix raw FBX offset & -47° Y tilt if not yet normalized
            if (modelChild.localPosition.sqrMagnitude >= 0.08f)
            {
                Vector3 visualWorldFootPos = (lFoot != null && rFoot != null)
                    ? (lFoot.position + rFoot.position) * 0.5f
                    : modelChild.position;

                transform.position = new Vector3(visualWorldFootPos.x, visualWorldFootPos.y, visualWorldFootPos.z);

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
                        Quaternion alignYaw = Quaternion.FromToRotation(curForward, transform.forward);
                        modelChild.rotation = alignYaw * modelChild.rotation;
                    }
                }
                changed = true;
            }

            // 3. Snap feet cleanly to root floor (y = 0) after any scale or alignment change
            if (changed && lFoot != null && rFoot != null)
            {
                Vector3 footMid = (lFoot.position + rFoot.position) * 0.5f;
                float lowestY = lToe != null ? Mathf.Min(footMid.y, lToe.position.y) : footMid.y;
                modelChild.position -= new Vector3(footMid.x - transform.position.x, lowestY - transform.position.y - 0.02f, footMid.z - transform.position.z);
            }

            return changed;
        }

        private void EnsureHitboxColliders()
        {
            _torsoTrackBone = FindDeepChild(transform, "Bip01 Spine1") ?? FindDeepChild(transform, "Bip01 Pelvis");
            _headTrackBone = FindDeepChild(transform, "Bip01 Head");
            _jawTrackBone = FindDeepChild(transform, "Bone_jaw");

            float h = autoScaleToTargetHeight ? Mathf.Clamp(targetHeightMeters, 1.2f, 2.5f) : 1.85f;

            Transform bodyT = transform.Find("Ghost_Hitbox_Body");
            if (bodyT == null)
            {
                GameObject bodyObj = new GameObject("Ghost_Hitbox_Body");
                bodyObj.layer = gameObject.layer;
                bodyObj.transform.SetParent(transform, false);
                bodyT = bodyObj.transform;
            }
            bodyT.localScale = Vector3.one;
            _bodyHitbox = bodyT.GetComponent<CapsuleCollider>();
            if (_bodyHitbox == null) _bodyHitbox = bodyT.gameObject.AddComponent<CapsuleCollider>();
            _bodyHitbox.isTrigger = false;
            _bodyHitbox.radius = Mathf.Clamp(h * 0.24f, 0.34f, 0.55f);
            _bodyHitbox.height = h * 0.88f;
            _bodyHitbox.center = Vector3.zero;
            bodyT.localPosition = new Vector3(0f, h * 0.45f, 0f);

            Transform headT = transform.Find("Ghost_Hitbox_Head");
            if (headT == null)
            {
                GameObject headObj = new GameObject("Ghost_Hitbox_Head");
                headObj.layer = gameObject.layer;
                headObj.transform.SetParent(transform, false);
                headT = headObj.transform;
            }
            headT.localScale = Vector3.one;
            _headHitbox = headT.GetComponent<SphereCollider>();
            if (_headHitbox == null) _headHitbox = headT.gameObject.AddComponent<SphereCollider>();
            _headHitbox.isTrigger = false;
            _headHitbox.radius = Mathf.Clamp(h * 0.14f, 0.20f, 0.34f);
            _headHitbox.center = Vector3.zero;
            headT.localPosition = new Vector3(0f, h * 0.88f, 0f);

            if (_controller != null)
            {
                Physics.IgnoreCollision(_controller, _bodyHitbox, true);
                Physics.IgnoreCollision(_controller, _headHitbox, true);
            }
            Physics.IgnoreCollision(_bodyHitbox, _headHitbox, true);
        }

        private void SyncHitboxesToSkeleton()
        {
            if (_bodyHitbox != null && _torsoTrackBone != null)
            {
                _bodyHitbox.transform.position = _torsoTrackBone.position;
            }
            if (_headHitbox != null && _headTrackBone != null)
            {
                _headHitbox.transform.position = _headTrackBone.position + Vector3.up * 0.08f;
            }
        }

        private void SetCollidersEnabled(bool enabled)
        {
            if (_controller != null) _controller.enabled = enabled;
            if (_bodyHitbox != null) _bodyHitbox.enabled = enabled;
            if (_headHitbox != null) _headHitbox.enabled = enabled;
        }

        private float MeasureCurrentHeight(Transform modelChild, Transform lFoot, Transform rFoot, Transform head)
        {
            if (lFoot != null && rFoot != null && head != null)
            {
                float footY = Mathf.Min(lFoot.position.y, rFoot.position.y);
                return (head.position.y - footY) * 1.14f;
            }

            Renderer[] rends = modelChild.GetComponentsInChildren<Renderer>(true);
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                return b.size.y;
            }
            return 0f;
        }

        private void EnsureCharacterController()
        {
            _controller = GetComponent<CharacterController>();
            if (_controller == null)
            {
                _controller = gameObject.AddComponent<CharacterController>();
            }
            float ccHeight = autoScaleToTargetHeight ? Mathf.Clamp(targetHeightMeters * 0.96f, 1.1f, 2.4f) : 1.78f;
            _controller.radius = Mathf.Clamp(ccHeight * 0.21f, 0.30f, 0.45f);
            _controller.height = ccHeight;
            _controller.center = new Vector3(0f, ccHeight * 0.5f, 0f);
            _controller.stepOffset = 0.40f;
            _controller.slopeLimit = 52f;
            headshotHeightThreshold = ccHeight * 0.74f;
        }

        private void EnsureAudioSource()
        {
            _audioSource = GetComponent<AudioSource>();
            if (_audioSource == null)
            {
                _audioSource = gameObject.AddComponent<AudioSource>();
            }
            _audioSource.playOnAwake = false;
            _audioSource.spatialBlend = 0.90f;
            _audioSource.minDistance = 2.5f;
            _audioSource.maxDistance = 32f;

            // Dedicated 3D AudioSource for continuous/step walk audio
            _walkAudioSource = gameObject.AddComponent<AudioSource>();
            _walkAudioSource.playOnAwake = false;
            _walkAudioSource.spatialBlend = 1.0f;
            _walkAudioSource.rolloffMode = AudioRolloffMode.Linear;
            _walkAudioSource.minDistance = Mathf.Max(0.1f, walkMinDistance);
            _walkAudioSource.maxDistance = Mathf.Max(_walkAudioSource.minDistance + 0.5f, walkMaxDistance);
        }

        private void UpdateWalkAudio(float moveSpeed)
        {
            if (walkClip == null || _walkAudioSource == null) return;

            _walkAudioSource.minDistance = Mathf.Max(0.1f, walkMinDistance);
            _walkAudioSource.maxDistance = Mathf.Max(_walkAudioSource.minDistance + 0.5f, walkMaxDistance);

            bool isMoving = moveSpeed > 0.35f && !_isDead;
            if (!isMoving)
            {
                if (_walkAudioSource.isPlaying && _walkAudioSource.loop)
                {
                    _walkAudioSource.Stop();
                }
                _walkStepTimer = 0f;
                return;
            }

            if (loopWalkClip)
            {
                if (_walkAudioSource.clip != walkClip)
                {
                    _walkAudioSource.clip = walkClip;
                }
                _walkAudioSource.loop = true;
                _walkAudioSource.volume = walkVolume;
                _walkAudioSource.pitch = Mathf.Clamp(moveSpeed / Mathf.Max(0.5f, chaseSpeed), 0.7f, 1.35f);
                if (!_walkAudioSource.isPlaying)
                {
                    _walkAudioSource.Play();
                }
            }
            else
            {
                if (_walkAudioSource.loop)
                {
                    _walkAudioSource.Stop();
                    _walkAudioSource.loop = false;
                }

                float speedScale = Mathf.Clamp(moveSpeed / Mathf.Max(0.5f, chaseSpeed), 0.45f, 1.6f);
                _walkStepTimer -= Time.deltaTime * speedScale;
                if (_walkStepTimer <= 0f)
                {
                    _walkStepTimer = Mathf.Max(0.12f, walkStepInterval);
                    _walkAudioSource.pitch = Random.Range(0.92f, 1.08f);
                    _walkAudioSource.PlayOneShot(walkClip, walkVolume);
                }
            }
        }

        private void StopWalkAudio()
        {
            if (_walkAudioSource != null && _walkAudioSource.isPlaying)
            {
                _walkAudioSource.Stop();
            }
            _walkStepTimer = 0f;
        }

        private void SetVisualsVisible(bool visible)
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null) _renderers[i].enabled = visible;
            }
        }

        private IEnumerator HitFlashRoutine()
        {
            ApplyColorOverride(hitFlashColor);
            yield return new WaitForSeconds(hitFlashDuration);
            ClearColorOverride();
            _flashRoutine = null;
        }

        private void ApplyColorOverride(Color color)
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                Renderer r = _renderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(_propBlock);
                _propBlock.SetColor(BaseColorId, color);
                _propBlock.SetColor(ColorId, color);
                r.SetPropertyBlock(_propBlock);
            }
        }

        private void ClearColorOverride()
        {
            if (_renderers == null) return;
            for (int i = 0; i < _renderers.Length; i++)
            {
                if (_renderers[i] != null) _renderers[i].SetPropertyBlock(null);
            }
        }

        private void PlaySound(AudioClip clip, float volumeScale, float pitch)
        {
            if (_audioSource == null || clip == null) return;
            _audioSource.pitch = pitch;
            _audioSource.PlayOneShot(clip, audioVolume * volumeScale);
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

        private static AudioClip GetProceduralAttackClip()
        {
            if (_proceduralAttackClip != null) return _proceduralAttackClip;
            const int sr = 44100;
            const float dur = 0.42f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(6601);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, 0.25f);
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.06f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 5.2f);
                float shriekFreq = Mathf.Lerp(780f, 360f, t / dur) + Mathf.Sin(t * 90f) * 35f;
                float shriek = Mathf.Sin(2f * Mathf.PI * shriekFreq * t) * 0.45f;
                float rasp = lp * 0.55f;
                data[i] = Mathf.Clamp((shriek + rasp) * env, -1f, 1f);
            }
            _proceduralAttackClip = AudioClip.Create("ProceduralGhostAttack", n, 1, sr, false);
            _proceduralAttackClip.SetData(data, 0);
            return _proceduralAttackClip;
        }

        private static AudioClip GetProceduralSpitClip()
        {
            if (_proceduralSpitClip != null) return _proceduralSpitClip;
            const int sr = 44100;
            const float dur = 0.34f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(6604);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, 0.32f);
                float burst = Mathf.Sin(Mathf.Clamp01(t / 0.04f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 8.5f);
                float wetSquish = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(520f, 190f, t / dur) * t) * 0.32f;
                float hiss = (noise * 0.45f + lp * 0.55f) * 0.72f;
                data[i] = Mathf.Clamp((hiss + wetSquish) * burst, -1f, 1f);
            }
            _proceduralSpitClip = AudioClip.Create("ProceduralGhostBloodSpit", n, 1, sr, false);
            _proceduralSpitClip.SetData(data, 0);
            return _proceduralSpitClip;
        }

        private static AudioClip GetProceduralHitClip()
        {
            if (_proceduralHitClip != null) return _proceduralHitClip;
            const int sr = 44100;
            const float dur = 0.16f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(6602);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, 0.22f);
                float thump = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(180f, 55f, t / dur) * t) * Mathf.Exp(-t * 28f);
                float splat = lp * Mathf.Exp(-t * 22f) * 0.55f;
                data[i] = Mathf.Clamp(thump * 0.65f + splat, -1f, 1f);
            }
            _proceduralHitClip = AudioClip.Create("ProceduralGhostHit", n, 1, sr, false);
            _proceduralHitClip.SetData(data, 0);
            return _proceduralHitClip;
        }

        private static AudioClip GetProceduralDeathClip()
        {
            if (_proceduralDeathClip != null) return _proceduralDeathClip;
            const int sr = 44100;
            const float dur = 0.85f;
            int n = Mathf.CeilToInt(sr * dur);
            float[] data = new float[n];
            var rng = new System.Random(6603);
            float lp = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)sr;
                float noise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, noise, 0.18f);
                float env = Mathf.Sin(Mathf.Clamp01(t / 0.08f) * Mathf.PI * 0.5f) * Mathf.Exp(-t * 2.6f);
                float wailFreq = Mathf.Lerp(640f, 140f, Mathf.Pow(t / dur, 0.7f)) + Mathf.Sin(t * 55f) * 28f;
                float wail = (Mathf.Sin(2f * Mathf.PI * wailFreq * t) * 0.5f +
                              Mathf.Sin(2f * Mathf.PI * wailFreq * 1.49f * t) * 0.22f);
                data[i] = Mathf.Clamp((wail + lp * 0.45f) * env, -1f, 1f);
            }
            _proceduralDeathClip = AudioClip.Create("ProceduralGhostDeath", n, 1, sr, false);
            _proceduralDeathClip.SetData(data, 0);
            return _proceduralDeathClip;
        }
    }
}
