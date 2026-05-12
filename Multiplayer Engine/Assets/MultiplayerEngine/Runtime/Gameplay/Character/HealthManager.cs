#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ignitives.MultiplayerEngine
{
    public class HealthManager : NetworkBehaviour
    {
        private static readonly int AnimIDSpeed = Animator.StringToHash("Speed");
        private static readonly int AnimIDJump = Animator.StringToHash("Jump");
        private static readonly int AnimIDFreeFall = Animator.StringToHash("FreeFall");
        private static readonly int AnimIDMotionSpeed = Animator.StringToHash("MotionSpeed");

        [SerializeField] private int maxHealth = 100;
        [SerializeField] private int minHealth = 0;
        [SerializeField] private int safeMinimumMaxHealth = 25;
        [SerializeField] private float unarmedHealTickInterval = 0.25f;
        [SerializeField] private float headStartLeadDuration = 30f;
        [SerializeField] private float zooooommSelfDamageServerCooldown = 0.5f;

        public NetworkVariable<int> Health = new NetworkVariable<int>(100, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        private PlayerStatsUI _playerStatsUI;
        private bool isDead;
        private bool controlsEnabled = true;
        private float unarmedHealTickTimer;
        private float unarmedHealAccumulator;
        private Coroutine headStartCoroutine;
        private double nextZooooommSelfDamageServerTime;

        public int MaxHealth => maxHealth;
        public int MinHealth => minHealth;
        public bool IsDead => isDead;
        public bool ControlsEnabled => controlsEnabled;

        private void Awake()
        {
            _playerStatsUI = GetComponentInChildren<PlayerStatsUI>();
            Health.OnValueChanged += OnHealthChanged;
        }

        private void OnDisable()
        {
            StopHeadStartTimer(clearRooted: true);
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            // Initialize health bar with min/max values
            if (_playerStatsUI != null)
            {
                _playerStatsUI.InitializeHealthBar(minHealth, maxHealth, Health.Value);
            }

            // Set initial health on server
            if (IsServer)
            {
                Health.Value = maxHealth;
            }
        }

        private void OnHealthChanged(int previousValue, int newValue)
        {
            if (_playerStatsUI != null)
            {
                _playerStatsUI.SetHealth(newValue);
            }
        }

        private void Update()
        {
            TickUnarmedHealing();
        }

        public void TakeDamage(DamageMessage damageMessage)
        {
            if (!IsServer) return;
            if (isDead) return;

            PlayerUpgradeState attackerUpgradeState = ResolveAttackerUpgradeState(damageMessage.sender);
            int newHealth = Health.Value - damageMessage.damage;
            if (newHealth <= minHealth && TryReviveFromToken())
            {
                return;
            }

            Health.Value = Mathf.Max(minHealth, newHealth);
            if (Health.Value <= minHealth)
            {
                SpawnManager spawnManager = FindObjectOfType<SpawnManager>();
                NetworkObject attackerObject = attackerUpgradeState != null && attackerUpgradeState.gameObject != gameObject
                    ? attackerUpgradeState.NetworkObject
                    : null;

                OnDeath();
                if (spawnManager != null && NetworkObject != null)
                {
                    spawnManager.ReportPlayerKill(attackerObject, NetworkObject, damageMessage.source, damageMessage.weaponDisplayName);
                }

                TriggerKillReload(attackerUpgradeState);
            }
        }

        /// <summary>
        /// Heals the character by the specified amount.
        /// </summary>
        public void Heal(int amount)
        {
            if (!IsServer) return;
            if (isDead) return;

            Health.Value = Mathf.Min(maxHealth, Health.Value + amount);
        }

        public void RequestZooooommSelfDamage(Vector3 hitPoint, int damage)
        {
            if (IsServer)
            {
                ApplyZooooommSelfDamage(hitPoint, damage);
                return;
            }

            RequestZooooommSelfDamageRpc(hitPoint, damage);
        }

        /// <summary>
        /// Sets health to max value.
        /// </summary>
        public void ResetHealth()
        {
            if (!IsServer) return;
            Health.Value = maxHealth;
        }

        public void AddMaxHealth(int amount)
        {
            if (!IsServer || amount == 0) return;

            maxHealth = Mathf.Max(safeMinimumMaxHealth, maxHealth + amount);
            Health.Value = Mathf.Min(Health.Value, maxHealth);
            SetMaxHealthClientRpc(maxHealth);
        }

        public void RespawnAt(Vector3 position, Quaternion rotation)
        {
            if (!IsServer) return;

            ForceRespawnTransform(position, rotation);
            ResetHealth();
            isDead = false;
            ResetActiveAbilityCooldown();

            RespawnAtClientRpc(position, rotation);
            TriggerRoundStartEffects();
        }

        public void SetIntermissionFrozen(bool frozen)
        {
            if (!IsServer) return;

            SetPlayerControlStateClientRpc(!frozen);
        }

        /// <summary>
        /// Called when health reaches minimum. Override for custom death behavior.
        /// </summary>
        protected virtual void OnDeath()
        {
            if (!IsServer || isDead) return;

            isDead = true;
            Health.Value = minHealth;
            StopHeadStartTimer(clearRooted: true);
            ResetActiveAbilityCooldown();
            SetPlayerControlStateClientRpc(false);

            SpawnManager spawnManager = FindObjectOfType<SpawnManager>();
            if (spawnManager != null && NetworkObject != null)
            {
                spawnManager.HandlePlayerDeath(NetworkObject);
            }
            else
            {
                Debug.LogWarning("Unable to resolve round because SpawnManager or NetworkObject was not found.", this);
            }
        }

        [Rpc(SendTo.Everyone)]
        private void SetPlayerControlStateClientRpc(bool enabled)
        {
            ApplyPlayerControlState(enabled);
        }

        [Rpc(SendTo.Everyone)]
        private void RespawnAtClientRpc(Vector3 position, Quaternion rotation)
        {
            ForceRespawnTransform(position, rotation);
            ApplyPlayerControlState(true);
            if (IsOwner)
            {
                GameplayUIManager.Instance?.HideDeathScreen();
            }
        }

        private void ForceRespawnTransform(Vector3 position, Quaternion rotation)
        {
            CharacterController characterController = GetComponent<CharacterController>();
            bool wasCharacterControllerEnabled = characterController != null && characterController.enabled;
            if (characterController != null)
            {
                characterController.enabled = false;
            }

            ClearMovementInput();
            ResetControllerMovement();
            ResetAnimatorMovement();
            transform.SetPositionAndRotation(position, rotation);

            if (characterController != null)
            {
                characterController.enabled = wasCharacterControllerEnabled;
            }
        }

        private void ApplyPlayerControlState(bool enabled)
        {
            controlsEnabled = enabled;
            if (!enabled && IsServer)
            {
                StopHeadStartTimer(clearRooted: true);
            }

            ShooterWeapon[] shooterWeapons = GetComponentsInChildren<ShooterWeapon>(true);
            foreach (ShooterWeapon shooterWeapon in shooterWeapons)
            {
                if (shooterWeapon != null)
                {
                    shooterWeapon.StopShoot();
                }
            }

            WeaponManager weaponManager = GetComponent<WeaponManager>();
            if (weaponManager != null)
            {
                weaponManager.ForceExitAim();
            }

            CharacterController characterController = GetComponent<CharacterController>();
            if (characterController != null)
            {
                characterController.enabled = enabled;
            }

            ThirdPersonController thirdPersonController = GetComponent<ThirdPersonController>();
            if (thirdPersonController != null)
            {
                thirdPersonController.SetCameraActiveForOwner(IsOwner);
                thirdPersonController.enabled = enabled && IsOwner;
            }

            if (weaponManager != null)
            {
                weaponManager.enabled = enabled;
            }

            if (!enabled)
            {
                ClearMovementInput();
                ResetControllerMovement();
                ResetAnimatorMovement();
            }

            InputManager inputManager = GetComponent<InputManager>();
            if (inputManager != null)
            {
                inputManager.enabled = enabled && IsOwner;
            }

            PlayerInput playerInput = GetComponent<PlayerInput>();
            if (playerInput != null)
            {
                playerInput.enabled = enabled && IsOwner;
            }

            if (IsOwner)
            {
                if (enabled && inputManager != null)
                {
                    inputManager.SetGameplayCursorState();
                }

                PlayerController playerController = GetComponent<PlayerController>();
                if (playerController != null)
                {
                    playerController.ResetInteractionState();
                }
            }
        }

        private void TickUnarmedHealing()
        {
            if (!IsServer || isDead || !controlsEnabled || Health.Value >= maxHealth)
            {
                ResetUnarmedHealTick();
                return;
            }

            PlayerUpgradeState upgradeState = GetComponent<PlayerUpgradeState>();
            float healPerSecond = upgradeState != null ? upgradeState.UnarmedHealPerSecondValue : 0f;
            if (healPerSecond <= 0f)
            {
                ResetUnarmedHealTick();
                return;
            }

            PlayerController playerController = GetComponent<PlayerController>();
            if (playerController != null && playerController.HasHeldObjectServerOrNetworked())
            {
                ResetUnarmedHealTick();
                return;
            }

            unarmedHealTickTimer += Time.deltaTime;
            if (unarmedHealTickTimer < unarmedHealTickInterval) return;

            unarmedHealAccumulator += healPerSecond * unarmedHealTickTimer;
            unarmedHealTickTimer = 0f;

            int healAmount = Mathf.FloorToInt(unarmedHealAccumulator);
            if (healAmount <= 0) return;

            unarmedHealAccumulator -= healAmount;
            Heal(healAmount);
        }

        private void ResetUnarmedHealTick()
        {
            unarmedHealTickTimer = 0f;
            unarmedHealAccumulator = 0f;
        }

        private void TriggerRoundStartInvisibility()
        {
            PlayerUpgradeState upgradeState = GetComponent<PlayerUpgradeState>();
            float duration = upgradeState != null ? upgradeState.GetStartInvisibleDuration() : 0f;
            if (duration <= 0f) return;

            StartInvisibilityClientRpc(duration);
        }

        private void TriggerRoundStartEffects()
        {
            StartHeadStartTimer();
            TriggerRoundStartInvisibility();
        }

        private void ResetActiveAbilityCooldown()
        {
            if (!IsServer) return;

            PlayerUpgradeState upgradeState = GetComponent<PlayerUpgradeState>();
            if (upgradeState != null)
            {
                upgradeState.ResetActiveAbilityCooldown();
            }
        }

        private void StartHeadStartTimer()
        {
            if (!IsServer) return;

            StopHeadStartTimer(clearRooted: true);

            PlayerUpgradeState upgradeState = GetComponent<PlayerUpgradeState>();
            if (upgradeState == null || upgradeState.HeadStartStackCount <= 0) return;

            double endNetworkTime = NetworkManager != null
                ? NetworkManager.ServerTime.Time + headStartLeadDuration
                : Time.timeAsDouble + headStartLeadDuration;
            upgradeState.SetHeadStartEndNetworkTime(endNetworkTime);
            headStartCoroutine = StartCoroutine(HeadStartRoutine(upgradeState));
        }

        private IEnumerator HeadStartRoutine(PlayerUpgradeState upgradeState)
        {
            yield return new WaitForSeconds(headStartLeadDuration);

            headStartCoroutine = null;
            if (!IsServer || isDead || !controlsEnabled || upgradeState == null || upgradeState.HeadStartStackCount <= 0) yield break;

            upgradeState.SetHeadStartRooted(true);
            ClearMovementInput();
            ResetControllerMovement();
            ResetAnimatorMovement();
        }

        private void StopHeadStartTimer(bool clearRooted)
        {
            if (headStartCoroutine != null)
            {
                StopCoroutine(headStartCoroutine);
                headStartCoroutine = null;
            }

            if (!clearRooted || !IsServer) return;

            PlayerUpgradeState upgradeState = GetComponent<PlayerUpgradeState>();
            if (upgradeState != null)
            {
                upgradeState.SetHeadStartRooted(false);
                upgradeState.SetHeadStartEndNetworkTime(0d);
            }
        }

        [Rpc(SendTo.Everyone)]
        private void StartInvisibilityClientRpc(float duration)
        {
            PlayerVisibilityController visibilityController = GetComponent<PlayerVisibilityController>();
            if (visibilityController != null)
            {
                visibilityController.StartTemporaryTransparency(duration);
            }
        }

        [Rpc(SendTo.Server)]
        private void RequestZooooommSelfDamageRpc(Vector3 hitPoint, int damage, RpcParams rpcParams = default)
        {
            if (NetworkObject == null || rpcParams.Receive.SenderClientId != NetworkObject.OwnerClientId) return;

            ApplyZooooommSelfDamage(hitPoint, damage);
        }

        private void ApplyZooooommSelfDamage(Vector3 hitPoint, int damage)
        {
            if (!IsServer || damage <= 0 || isDead) return;

            PlayerUpgradeState upgradeState = GetComponent<PlayerUpgradeState>();
            if (upgradeState == null || upgradeState.ZoomMoveSpeedMultiplierValue <= 1f) return;

            double now = NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
            if (now < nextZooooommSelfDamageServerTime) return;

            nextZooooommSelfDamageServerTime = now + zooooommSelfDamageServerCooldown;
            TakeDamage(new DamageMessage(transform, hitPoint, damage, "ZOOOOOMM", "ZOOOOOMM"));
        }

        private bool TryReviveFromToken()
        {
            PlayerUpgradeState upgradeState = GetComponent<PlayerUpgradeState>();
            if (upgradeState == null || !upgradeState.TryConsumeReviveToken()) return false;

            Health.Value = Mathf.Max(1, Mathf.CeilToInt(maxHealth * 0.5f));
            return true;
        }

        private void ClearMovementInput()
        {
            InputManager inputManager = GetComponent<InputManager>();
            if (inputManager == null) return;

            inputManager.move = Vector2.zero;
            inputManager.look = Vector2.zero;
            inputManager.jump = false;
            inputManager.sprint = false;
            inputManager.action = false;
            inputManager.aim = false;
            inputManager.reload = false;
        }

        private void ResetAnimatorMovement()
        {
            Animator animator = GetComponent<Animator>();
            if (animator == null) return;

            animator.SetFloat(AnimIDSpeed, 0f);
            animator.SetFloat(AnimIDMotionSpeed, 0f);
            animator.SetBool(AnimIDJump, false);
            animator.SetBool(AnimIDFreeFall, false);
        }

        private void ResetControllerMovement()
        {
            ThirdPersonController thirdPersonController = GetComponent<ThirdPersonController>();
            if (thirdPersonController == null) return;

            thirdPersonController.ResetMovementState();
        }

        private void TriggerKillReload(PlayerUpgradeState attackerUpgradeState)
        {
            if (attackerUpgradeState == null || attackerUpgradeState.gameObject == gameObject) return;

            attackerUpgradeState.TryReloadCurrentWeaponOnKill();
        }

        public static PlayerUpgradeState ResolveAttackerUpgradeState(Transform sender)
        {
            return sender != null ? sender.GetComponentInParent<PlayerUpgradeState>() : null;
        }

        [Rpc(SendTo.Everyone)]
        private void SetMaxHealthClientRpc(int newMaxHealth)
        {
            maxHealth = newMaxHealth;
            if (_playerStatsUI != null)
            {
                _playerStatsUI.SetHealthBarRange(minHealth, maxHealth);
            }
        }
    }

    public struct DamageMessage
    {
        public Transform sender;
        public Vector3 hitPoint;
        public int damage;
        public string source;
        public string weaponDisplayName;

        public DamageMessage(Transform sender, Vector3 hitPoint, int damage, string source = "", string weaponDisplayName = "")
        {
            this.sender = sender;
            this.hitPoint = hitPoint;
            this.damage = damage;
            this.source = source;
            this.weaponDisplayName = weaponDisplayName;
        }
    }
}
#endif
