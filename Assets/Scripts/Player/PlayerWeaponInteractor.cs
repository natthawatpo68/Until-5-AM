using Until5AM.Weapons;
using Until5AM.World;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Until5AM.Player
{
    /// <summary>
    /// Allows the player to detect, pick up (E), shoot (LMB), aim (RMB), reload (R),
    /// and drop (G) GunWeapon items in the world.
    /// </summary>
    public class PlayerWeaponInteractor : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private FirstPersonController playerController;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private Transform weaponHolder;

        [Header("Starting Weapon")]
        [SerializeField] private GunWeapon startingGun = null;
        [SerializeField] private bool autoEquipChildGunOnStart = false;

        [Header("Pickup & Door Interact Settings")]
        [SerializeField] private float pickupRange = 3.6f;
        [SerializeField] private float doorInteractRange = 3.2f;
        [SerializeField] private float proximityFallbackRadius = 2.4f;
        [SerializeField] private float dropForwardForce = 3.2f;
        [SerializeField] private LayerMask pickupMask = ~0;

        private GunWeapon _equippedGun;
        private GunWeapon _hoveredPickupGun;
        private HealthDrinkItem _hoveredHealthDrink;
        private PushOpenDoor _hoveredDoor;
        private PlayerHealth _playerHealth;
        private UnarmedArmsController _unarmedArms;
        private bool _isDrinking;
        private bool _holsteredGunForDrink;
        private float _crosshairBloom;
        private float _hitmarkerTimer;
        private string _ammoToastText;
        private float _ammoToastTimer;
        private string _dropToastText;
        private float _dropToastTimer;
        private bool _wasCursorLockedLastFrame;

        private static readonly Collider[] OverlapBuffer = new Collider[24];

        public GunWeapon EquippedGun => _equippedGun;
        public GunWeapon HoveredPickupGun => _hoveredPickupGun;
        public HealthDrinkItem HoveredHealthDrink => _hoveredHealthDrink;
        public PushOpenDoor HoveredDoor => _hoveredDoor;
        public bool IsDrinking => _isDrinking;
        public float DrinkProgress01 => _unarmedArms != null ? _unarmedArms.DrinkProgress01 : 0f;
        public HealthDrinkItem ActiveDrinkItem => _unarmedArms != null ? _unarmedArms.ActiveDrinkItem : null;
        public float CrosshairBloom => _crosshairBloom;
        public float HitmarkerAlpha => Mathf.Clamp01(_hitmarkerTimer / 0.16f);
        public string AmmoToastText => _ammoToastText;
        public float AmmoToastAlpha => Mathf.Clamp01(_ammoToastTimer / 0.45f);
        public string DropToastText => _dropToastText;
        public float DropToastAlpha => Mathf.Clamp01(_dropToastTimer / 0.45f);

        private void Awake()
        {
            if (playerController == null)
            {
                playerController = GetComponent<FirstPersonController>();
            }
            _playerHealth = GetComponent<PlayerHealth>();
            _unarmedArms = GetComponent<UnarmedArmsController>();
            if (playerCamera == null)
            {
                playerCamera = playerController != null ? playerController.PlayerCamera : GetComponentInChildren<Camera>();
            }
            if (weaponHolder == null && playerCamera != null)
            {
                Transform existing = playerCamera.transform.Find("WeaponHolder");
                if (existing != null)
                {
                    weaponHolder = existing;
                }
                else
                {
                    GameObject holderObj = new GameObject("WeaponHolder");
                    holderObj.transform.SetParent(playerCamera.transform, false);
                    weaponHolder = holderObj.transform;
                }
            }
        }

        private void Start()
        {
            if (_equippedGun != null) return;

            GunWeapon initialGun = startingGun;
            if (initialGun == null && autoEquipChildGunOnStart && weaponHolder != null)
            {
                initialGun = weaponHolder.GetComponentInChildren<GunWeapon>(true);
            }

            if (initialGun != null)
            {
                if (!initialGun.gameObject.activeSelf)
                {
                    initialGun.gameObject.SetActive(true);
                }
                EquipGun(initialGun, silent: true);
            }
        }

        private void Update()
        {
            _crosshairBloom = Mathf.Lerp(_crosshairBloom, 0f, Time.deltaTime * 11f);
            if (_hitmarkerTimer > 0f)
            {
                _hitmarkerTimer = Mathf.Max(0f, _hitmarkerTimer - Time.deltaTime);
            }
            if (_ammoToastTimer > 0f)
            {
                _ammoToastTimer = Mathf.Max(0f, _ammoToastTimer - Time.deltaTime);
            }
            if (_dropToastTimer > 0f)
            {
                _dropToastTimer = Mathf.Max(0f, _dropToastTimer - Time.deltaTime);
            }

            if (_playerHealth != null && _playerHealth.IsDead)
            {
                if (_isDrinking && _unarmedArms != null)
                {
                    _unarmedArms.CancelDrinkAnimation();
                }
                _hoveredPickupGun = null;
                _hoveredHealthDrink = null;
                _hoveredDoor = null;
                if (_equippedGun != null) _equippedGun.SetAiming(false);
                if (playerController != null) playerController.SetAimingFov(false);
                _wasCursorLockedLastFrame = false;
                return;
            }

            if (_isDrinking)
            {
                _hoveredPickupGun = null;
                _hoveredHealthDrink = null;
                _hoveredDoor = null;
                if (playerController != null) playerController.SetAimingFov(false);
                _wasCursorLockedLastFrame = Cursor.lockState == CursorLockMode.Locked;
                return;
            }

            DetectPickupableGun();
            DetectHealthDrink();
            DetectInteractableDoor();
            HandlePickupAndDropInput();
            HandleEquippedWeaponInput();

            _wasCursorLockedLastFrame = Cursor.lockState == CursorLockMode.Locked;
        }

        private void DetectPickupableGun()
        {
            _hoveredPickupGun = null;
            if (playerCamera == null) return;

            // 1. Primary: Direct raycast from crosshair
            Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, pickupRange, pickupMask, QueryTriggerInteraction.Collide))
            {
                GunWeapon gun = hit.collider.GetComponentInParent<GunWeapon>();
                if (gun != null && !gun.IsEquipped)
                {
                    _hoveredPickupGun = gun;
                    return;
                }
            }

            // 2. Fallback: Proximity check in front of player (makes picking up a small pistol effortless)
            int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 0.9f, proximityFallbackRadius, OverlapBuffer, pickupMask, QueryTriggerInteraction.Collide);
            float bestScore = float.MaxValue;
            GunWeapon bestGun = null;

            for (int i = 0; i < count; i++)
            {
                Collider col = OverlapBuffer[i];
                if (col == null) continue;
                GunWeapon gun = col.GetComponentInParent<GunWeapon>();
                if (gun == null || gun.IsEquipped) continue;

                Vector3 toGun = gun.transform.position - playerCamera.transform.position;
                float dist = toGun.magnitude;
                if (dist > pickupRange) continue;

                float dot = Vector3.Dot(playerCamera.transform.forward, toGun.normalized);
                if (dot < 0.35f) continue; // Roughly in front of the player

                float score = dist - dot * 1.2f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestGun = gun;
                }
            }

            _hoveredPickupGun = bestGun;
        }

        private void DetectHealthDrink()
        {
            _hoveredHealthDrink = null;
            if (playerCamera == null) return;

            // 1. Primary: Direct crosshair raycast (takes priority over proximity gun fallback)
            Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, pickupRange, pickupMask, QueryTriggerInteraction.Collide))
            {
                HealthDrinkItem drink = hit.collider.GetComponentInParent<HealthDrinkItem>();
                if (drink != null && drink.CanBeInteracted)
                {
                    _hoveredHealthDrink = drink;
                    _hoveredPickupGun = null;
                    return;
                }
            }

            if (_hoveredPickupGun != null) return;

            // 2. Fallback: Proximity check in front of player (makes interacting with small bottles effortless)
            int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 0.95f, proximityFallbackRadius, OverlapBuffer, pickupMask, QueryTriggerInteraction.Collide);
            float bestScore = float.MaxValue;
            HealthDrinkItem bestDrink = null;

            for (int i = 0; i < count; i++)
            {
                Collider col = OverlapBuffer[i];
                if (col == null) continue;
                HealthDrinkItem drink = col.GetComponentInParent<HealthDrinkItem>();
                if (drink == null || !drink.CanBeInteracted) continue;

                Vector3 targetPoint = col.bounds.ClosestPoint(playerCamera.transform.position);
                Vector3 toDrink = targetPoint - playerCamera.transform.position;
                float dist = toDrink.magnitude;
                if (dist > pickupRange) continue;

                float dot = dist > 0.01f ? Vector3.Dot(playerCamera.transform.forward, toDrink / dist) : 1f;
                if (dot < 0.35f) continue;

                float score = dist - dot * 1.2f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestDrink = drink;
                }
            }

            _hoveredHealthDrink = bestDrink;
        }

        private void DetectInteractableDoor()
        {
            _hoveredDoor = null;
            if (playerCamera == null || _hoveredPickupGun != null || _hoveredHealthDrink != null) return;

            // 1. Primary: Direct raycast from crosshair
            Ray ray = new Ray(playerCamera.transform.position, playerCamera.transform.forward);
            if (Physics.Raycast(ray, out RaycastHit hit, doorInteractRange, pickupMask, QueryTriggerInteraction.Collide))
            {
                PushOpenDoor door = hit.collider.GetComponentInParent<PushOpenDoor>();
                if (door != null && door.AllowInteractToggle)
                {
                    _hoveredDoor = door;
                    return;
                }
            }

            // 2. Fallback: Short proximity check in front of player (helpful when closing an already-open door)
            int count = Physics.OverlapSphereNonAlloc(transform.position + Vector3.up * 1.1f, 1.9f, OverlapBuffer, pickupMask, QueryTriggerInteraction.Collide);
            float bestScore = float.MaxValue;
            PushOpenDoor bestDoor = null;

            for (int i = 0; i < count; i++)
            {
                Collider col = OverlapBuffer[i];
                if (col == null) continue;
                PushOpenDoor door = col.GetComponentInParent<PushOpenDoor>();
                if (door == null || !door.AllowInteractToggle) continue;

                Vector3 targetPoint = col.bounds.ClosestPoint(playerCamera.transform.position);
                Vector3 toDoor = targetPoint - playerCamera.transform.position;
                float dist = toDoor.magnitude;
                if (dist > doorInteractRange) continue;

                float dot = dist > 0.01f ? Vector3.Dot(playerCamera.transform.forward, toDoor / dist) : 1f;
                if (dot < 0.45f) continue;

                float score = dist - dot * 1.1f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestDoor = door;
                }
            }

            _hoveredDoor = bestDoor;
        }

        private void HandlePickupAndDropInput()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            // Press E to drink health potion, pick up gun, or open/close door
            if (kb.eKey.wasPressedThisFrame)
            {
                if (_hoveredHealthDrink != null)
                {
                    TryDrinkHealthItem(_hoveredHealthDrink);
                }
                else if (_hoveredPickupGun != null)
                {
                    EquipGun(_hoveredPickupGun);
                }
                else if (_hoveredDoor != null)
                {
                    _hoveredDoor.ToggleDoor(transform.position);
                }
            }

            // Press G to drop current gun
            if (kb.gKey.wasPressedThisFrame && _equippedGun != null)
            {
                DropEquippedGun();
            }
        }

        private void HandleEquippedWeaponInput()
        {
            if (_equippedGun == null)
            {
                if (playerController != null) playerController.SetAimingFov(false);
                return;
            }

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            bool cursorLocked = Cursor.lockState == CursorLockMode.Locked;

            // Update weapon sway & walk bob
            if (playerController != null)
            {
                _equippedGun.UpdateWeaponSwayAndBob(
                    playerController.LastLookDelta,
                    playerController.NormalizedMoveSpeed,
                    playerController.IsGrounded);
            }

            // Aim down sights (Right Mouse Button)
            bool aiming = cursorLocked && mouse != null && mouse.rightButton.isPressed && !_equippedGun.IsReloading;
            _equippedGun.SetAiming(aiming);
            if (playerController != null)
            {
                playerController.SetAimingFov(aiming);
            }

            // Reload (R)
            if (kb != null && kb.rKey.wasPressedThisFrame)
            {
                _equippedGun.StartReload();
            }

            // Shoot (Left Mouse Button) — skip the click that re-locked an unlocked cursor
            if (cursorLocked && _wasCursorLockedLastFrame && mouse != null)
            {
                bool fireInput = _equippedGun.IsAutomatic
                    ? mouse.leftButton.isPressed
                    : mouse.leftButton.wasPressedThisFrame;

                if (fireInput)
                {
                    if (_equippedGun.IsReloading)
                    {
                        _equippedGun.RequestInterruptReload();
                    }
                    else
                    {
                        _equippedGun.TryShoot();
                    }
                }
            }
        }

        public void EquipGun(GunWeapon gun, bool silent = false)
        {
            if (gun == null || weaponHolder == null) return;

            if (_equippedGun != null && _equippedGun != gun)
            {
                DropEquippedGun();
            }

            _equippedGun = gun;
            _equippedGun.OnFired -= HandleWeaponFired;
            _equippedGun.OnHitSomething -= HandleWeaponHit;
            _equippedGun.OnFired += HandleWeaponFired;
            _equippedGun.OnHitSomething += HandleWeaponHit;
            _equippedGun.OnPickedUp(weaponHolder, playerCamera, transform, silent);
            _hoveredPickupGun = null;
        }

        public void DropEquippedGun()
        {
            if (_equippedGun == null) return;

            GunWeapon gun = _equippedGun;
            gun.OnFired -= HandleWeaponFired;
            gun.OnHitSomething -= HandleWeaponHit;
            _equippedGun = null;

            if (playerController != null)
            {
                playerController.SetAimingFov(false);
            }

            Vector3 origin = playerCamera != null ? playerCamera.transform.position : transform.position + Vector3.up * 1.4f;
            Vector3 forward = playerCamera != null ? playerCamera.transform.forward : transform.forward;
            Vector3 dropPos = origin + forward * 0.75f - Vector3.up * 0.15f;
            Vector3 throwVel = forward * dropForwardForce + Vector3.up * 1.2f;

            gun.OnDropped(dropPos, throwVel);
        }

        private void HandleWeaponFired(float cameraRecoilPitch)
        {
            _crosshairBloom = Mathf.Min(_crosshairBloom + 14f, 28f);
            if (playerController != null)
            {
                playerController.AddCameraRecoil(cameraRecoilPitch);
            }
        }

        public bool TryDrinkHealthItem(HealthDrinkItem drink)
        {
            if (drink == null || !drink.CanBeInteracted || _isDrinking) return false;
            if (_playerHealth != null && _playerHealth.IsDead) return false;

            // Avoid interrupting an active reload or shotgun pump coroutine mid-animation
            if (_equippedGun != null)
            {
                if (_equippedGun.IsReloading) return false;
                if (_equippedGun is ShotgunWeapon sg && sg.IsPumping) return false;
            }

            bool isFullHp = _playerHealth != null && _playerHealth.CurrentHealth >= _playerHealth.MaxHealth - 0.01f;
            if (isFullHp && !drink.AllowDrinkAtFullHealth)
            {
                ShowToast("Health is already full!", 1.8f);
                return false;
            }

            if (_unarmedArms == null)
            {
                _unarmedArms = GetComponent<UnarmedArmsController>();
            }
            if (_unarmedArms == null)
            {
                // Fallback if player prefab has no UnarmedArmsController
                ApplyDrinkHealEffect(drink);
                drink.CompleteDrink();
                return true;
            }

            // Temporarily holster equipped gun (preserving ammo & state) while drinking
            _holsteredGunForDrink = false;
            if (_equippedGun != null)
            {
                _equippedGun.SetAiming(false);
                if (playerController != null) playerController.SetAimingFov(false);
                _equippedGun.gameObject.SetActive(false);
                _holsteredGunForDrink = true;
            }

            _isDrinking = true;
            _hoveredHealthDrink = null;

            bool started = _unarmedArms.StartDrinkAnimation(
                drink,
                onHealPoint: () => ApplyDrinkHealEffect(drink),
                onFinished: HandleDrinkFinished);

            if (!started)
            {
                HandleDrinkFinished();
                return false;
            }

            return true;
        }

        private void ApplyDrinkHealEffect(HealthDrinkItem drink)
        {
            if (drink == null) return;

            drink.PlayHealFinishSound();

            if (_playerHealth == null || _playerHealth.IsDead) return;

            float before = _playerHealth.CurrentHealth;
            _playerHealth.Heal(drink.HealAmount);
            float actualHealed = _playerHealth.CurrentHealth - before;

            if (actualHealed > 0.5f)
            {
                ShowToast($"+{Mathf.RoundToInt(actualHealed)} HP ({drink.ItemName})", 2.4f);
            }
            else
            {
                ShowToast($"Drank {drink.ItemName} (HP Full)", 1.9f);
            }
        }

        private void HandleDrinkFinished()
        {
            _isDrinking = false;

            if (_holsteredGunForDrink && _equippedGun != null)
            {
                _equippedGun.gameObject.SetActive(true);
                // Smooth subtle raise-back-in after drinking
                _equippedGun.transform.localPosition += new Vector3(0f, -0.14f, -0.06f);
            }
            _holsteredGunForDrink = false;
        }

        public void ShowToast(string message, float duration = 2.4f)
        {
            if (string.IsNullOrEmpty(message)) return;
            _ammoToastText = message;
            _ammoToastTimer = Mathf.Max(0.5f, duration);
        }

        public void NotifyAmmoReceived(int amount, string weaponName)
        {
            if (amount <= 0) return;
            ShowToast($"+{amount} Ammo ({weaponName})", 2.4f);
        }

        public void NotifyHealthDrinkDropped(string itemName)
        {
            string label = string.IsNullOrWhiteSpace(itemName) ? "40D" : itemName;
            _dropToastText = $"Dropped {label} (Health Drink)";
            _dropToastTimer = 2.6f;
        }

        private void HandleWeaponHit(bool hitDamageable)
        {
            if (hitDamageable)
            {
                _hitmarkerTimer = 0.16f;
            }
        }

        private void OnDestroy()
        {
            if (_equippedGun != null)
            {
                _equippedGun.OnFired -= HandleWeaponFired;
                _equippedGun.OnHitSomething -= HandleWeaponHit;
            }
        }
    }
}
