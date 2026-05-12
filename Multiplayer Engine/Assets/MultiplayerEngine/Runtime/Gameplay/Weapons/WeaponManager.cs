#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections.Generic;
using Unity.Cinemachine;
using Unity.Netcode;
using UnityEngine;

namespace Ignitives.MultiplayerEngine
{
    /// <summary>
    /// Manages weapon handling, aiming, and IK for a networked player.
    /// </summary>
    public class WeaponManager : NetworkBehaviour
    {
        // Dependencies
        private Animator animator;
        private Camera playerCamera;
        private InputManager inputManager;
        private ThirdPersonController thirdPersonController;

        // Inspector references
        [SerializeField] private CinemachineCamera aimVirtualCamera;
        [SerializeField] private bool editorMode = false;
        [SerializeField] private float sniperAimFieldOfView = 8f;

        // Weapon references
        [HideInInspector] public MeleeWeapon meleeWeapon;
        [HideInInspector] public ShooterWeapon shooterWeapon;
        public WeaponIk weaponIk;

        // Networked state
        private NetworkVariable<bool> isAim = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        private NetworkVariable<Vector3> aimPoint = new NetworkVariable<Vector3>(
            Vector3.zero, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private NetworkVariable<ulong> aimHitNetworkObjectId = new NetworkVariable<ulong>(
            0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private NetworkVariable<bool> hasAimHitNetworkObject = new NetworkVariable<bool>(
            false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        private NetworkVariable<Vector3> aimHitNormal = new NetworkVariable<Vector3>(
            Vector3.back, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

        [SerializeField] private float aimUpdateRate = 10f; // times per second
        private float nextSendTime;

        // Sensitivity settings
        public float normalSensitivity = 1f;
        public float aimSensitivity = 0.5f;

        // Weapon state
        public WeaponItem currentWeaponItem { get; private set; }
        private bool aimingMode = false;
        private PlayerUpgradeState currentUpgradeState;
        private bool? lastIkSuppressed;
        private bool sniperZoomApplied;
        private float defaultAimFieldOfView;
        private readonly Dictionary<Renderer, bool> scopedHiddenRenderers = new Dictionary<Renderer, bool>();
        internal bool IsAiming => isAim.Value || aimingMode;

        private void Awake()
        {
            animator = GetComponentInChildren<Animator>();
            inputManager = GetComponent<InputManager>();
            playerCamera = Camera.main;
            thirdPersonController = GetComponent<ThirdPersonController>();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            if (IsOwner && aimVirtualCamera != null)
            {
                aimVirtualCamera.transform.SetParent(null);
            }
        }

        /// <summary>
        /// Assigns the current weapon based on the picked weapon.
        /// </summary>
        /// <param name="weapon">The picked weapon.</param>
        public void SetCurrentWeapon(Pickable weapon)
        {
            SetSniperZoom(false);
            SetLocalScopedBodyHidden(false);
            if (IsOwner && GameplayUIManager.Instance != null)
            {
                GameplayUIManager.Instance.SetSniperScopeVisible(false);
            }

            currentPickedWeapon = weapon;

            if (weaponIk == null)
            {
                Debug.LogWarning("[WeaponManager] WeaponIk ScriptableObject is not assigned!", this);
                currentWeaponItem = null;
                UpdateWeaponHUD();
                return;
            }

            if (shooterWeapon != null)
            {
                if (weaponIk.TryGetWeapon(shooterWeapon.WeaponId, out WeaponItem item))
                {
                    currentWeaponItem = item;
                }
                else
                {
                    currentWeaponItem = null;
                }

                currentUpgradeState = shooterWeapon.GetComponentInParent<PlayerUpgradeState>();
                lastIkSuppressed = null;
            }
            else if (meleeWeapon != null)
            {
                // TODO: Implement melee weapon assignment logic
                currentWeaponItem = null;
                currentUpgradeState = null;
                lastIkSuppressed = null;
            }
            else
            {
                currentWeaponItem = null;
                currentUpgradeState = null;
                lastIkSuppressed = null;
            }

            // Update HUD with weapon info from the Pickable
            UpdateWeaponHUD();
        }

        // Reference to current picked weapon for display info
        private Pickable currentPickedWeapon;

        /// <summary>
        /// Updates the local player's weapon display on the HUD.
        /// Uses ShooterWeaponDefinition identity when available so HUD text/icons stay tied to gameplay data.
        /// </summary>
        private void UpdateWeaponHUD()
        {
            if (!IsOwner || GameplayUIManager.Instance == null) return;

            if (currentPickedWeapon != null)
            {
                string weaponName = shooterWeapon != null ? shooterWeapon.DisplayName : currentPickedWeapon.ItemName;
                Sprite weaponIcon = shooterWeapon != null ? shooterWeapon.DisplayIcon : currentPickedWeapon.ItemIcon;
                GameplayUIManager.Instance.SetLocalPlayerWeapon(weaponName, weaponIcon);
                UpdateAmmoHUD();
            }
            else
            {
                GameplayUIManager.Instance.ClearLocalPlayerWeapon();
                GameplayUIManager.Instance.ClearLocalPlayerAmmo();
            }
        }

        private void Update()
        {
            UpdateWeapon();
            if (!IsOwner) return;
            HandleInput();
            UpdateAmmoHUD();
            UpdateScopeHUD();
        }

        private void UpdateAmmoHUD()
        {
            if (!IsOwner || GameplayUIManager.Instance == null) return;

            if (shooterWeapon != null)
            {
                GameplayUIManager.Instance.SetLocalPlayerAmmo(
                    shooterWeapon.CurrentAmmo,
                    shooterWeapon.ReserveAmmo,
                    shooterWeapon.IsReloading);
            }
            else
            {
                GameplayUIManager.Instance.ClearLocalPlayerAmmo();
            }
        }

        /// <summary>
        /// Handles player input for aiming and shooting.
        /// </summary>
        private void HandleInput()
        {
            if (isAim.Value != inputManager.aim)
                isAim.Value = inputManager.aim;

            if (inputManager.reload && shooterWeapon != null)
            {
                shooterWeapon.Reload();
                inputManager.reload = false;
            }

            if (inputManager.action)
            {
                shooterWeapon?.StartShoot();
            }
            else
            {
                shooterWeapon?.StopShoot();
            }
        }

        private void UpdateScopeHUD()
        {
            if (GameplayUIManager.Instance == null) return;

            bool showScope = shooterWeapon != null
                && shooterWeapon.WeaponId == "Sniper"
                && IsAiming;

            if (showScope && GameplayUIManager.Instance.IsSniperScopeSuppressed)
            {
                ForceExitAim();
                return;
            }

            SetSniperZoom(showScope);
            SetLocalScopedBodyHidden(showScope);
            GameplayUIManager.Instance.SetSniperScopeVisible(showScope);
        }

        public void ForceExitAim()
        {
            if (inputManager != null)
            {
                inputManager.aim = false;
                inputManager.action = false;
            }

            aimingMode = false;

            if (IsOwner && isAim.Value)
            {
                isAim.Value = false;
            }

            if (aimVirtualCamera != null)
            {
                aimVirtualCamera.enabled = false;
            }

            SetSniperZoom(false);
            SetLocalScopedBodyHidden(false);

            if (IsOwner && GameplayUIManager.Instance != null)
            {
                GameplayUIManager.Instance.SetSniperScopeVisible(false);
            }

            if (shooterWeapon != null)
            {
                shooterWeapon.StopShoot();
            }

            if (thirdPersonController != null)
            {
                thirdPersonController.SetCameraRotateSensitivity(normalSensitivity);
                thirdPersonController.SetRotateOnMove(true);
            }
        }

        /// <summary>
        /// Updates weapon state and aiming logic.
        /// </summary>
        private void UpdateWeapon()
        {
            if (shooterWeapon == null) return;

            if (isAim.Value || aimingMode)
            {
                UpdateAimingState();
                if (thirdPersonController != null)
                {
                    thirdPersonController.SetCameraRotateSensitivity(aimSensitivity);
                    thirdPersonController.SetRotateOnMove(false);
                }

                RotateTowards(GetAimTargetPoint());
            }
            else
            {
                SetSniperZoom(false);
                SetLocalScopedBodyHidden(false);
                UpdateIdleState();
                if (thirdPersonController != null)
                {
                    thirdPersonController.SetCameraRotateSensitivity(normalSensitivity);
                    thirdPersonController.SetRotateOnMove(true);
                }
            }
        }

        [SerializeField] private float characterRotationSpeed = 20f;

        /// <summary>
        /// Rotates the character towards the aim target.
        /// </summary>
        private void RotateTowards(Vector3 targetPosition)
        {
            if (thirdPersonController == null) return;

            Vector3 worldAimTarget = targetPosition;
            worldAimTarget.y = thirdPersonController.transform.position.y;
            Vector3 aimDirection = (worldAimTarget - thirdPersonController.transform.position).normalized;
            thirdPersonController.transform.forward = Vector3.Lerp(
                thirdPersonController.transform.forward, aimDirection, Time.deltaTime * characterRotationSpeed);
        }

        /// <summary>
        /// Updates weapon and hand transforms for aiming.
        /// </summary>
        private void UpdateAimingState()
        {
            if (currentWeaponItem == null || editorMode) return;

            bool isSniperScope = IsOwner && shooterWeapon != null && shooterWeapon.WeaponId == "Sniper";
            SetSniperZoom(isSniperScope);

            if (IsOwner && aimVirtualCamera != null)
                aimVirtualCamera.enabled = true;

            float smoothT = GetSmoothT();

            // Gun model position/rotation
            SmoothTransformLocal(shooterWeapon.GunModel,
                currentWeaponItem.aimTransform.position,
                currentWeaponItem.aimTransform.rotation,
                smoothT);

            // Apply IK transforms for aiming
            ApplyIKTransform(shooterWeapon.RightHand, shooterWeapon.RightHandHint,
                currentWeaponItem.rightHandAimIK, smoothT);
            ApplyIKTransform(shooterWeapon.LeftHand, shooterWeapon.LeftHandHint,
                currentWeaponItem.leftHandAimIK, smoothT);

            // World rotation towards aim target
            Vector3 targetPoint = GetAimTargetPoint();
            Quaternion desiredWorldRot = GetDesiredWeaponRotation(targetPoint);

            if (shooterWeapon.Smooth)
            {
                shooterWeapon.GunModel.rotation = Quaternion.Slerp(
                    shooterWeapon.GunModel.rotation, desiredWorldRot, smoothT);
            }
            else
            {
                shooterWeapon.GunModel.rotation = desiredWorldRot;
            }
        }

        /// <summary>
        /// Updates weapon and hand transforms for idle/holding.
        /// </summary>
        private void UpdateIdleState()
        {
            if (IsOwner && aimVirtualCamera != null)
                aimVirtualCamera.enabled = false;

            SetSniperZoom(false);
            SetLocalScopedBodyHidden(false);

            if (currentWeaponItem == null || editorMode) return;

            float smoothT = GetSmoothT();

            // Gun model position/rotation
            SmoothTransformLocal(shooterWeapon.GunModel,
                currentWeaponItem.holdTransform.position,
                currentWeaponItem.holdTransform.rotation,
                smoothT);

            // Apply IK transforms for holding
            ApplyIKTransform(shooterWeapon.RightHand, shooterWeapon.RightHandHint,
                currentWeaponItem.rightHandIK, smoothT);
            ApplyIKTransform(shooterWeapon.LeftHand, shooterWeapon.LeftHandHint,
                currentWeaponItem.leftHandIK, smoothT);
        }

        #region Helper Methods

        /// <summary>
        /// Calculates the smooth interpolation factor based on weapon speed and delta time.
        /// </summary>
        private float GetSmoothT()
        {
            return 1f - Mathf.Exp(-shooterWeapon.SmoothSpeed * Time.deltaTime);
        }

        /// <summary>
        /// Smoothly interpolates a transform's local position and rotation.
        /// </summary>
        private void SmoothTransformLocal(Transform target, Vector3 targetPos, Quaternion targetRot, float t)
        {
            target.localPosition = Vector3.Lerp(target.localPosition, targetPos, t);
            target.localRotation = Quaternion.Slerp(target.localRotation, targetRot, t);
        }

        /// <summary>
        /// Applies smooth IK transform interpolation for hand and hint positions.
        /// </summary>
        private void ApplyIKTransform(Transform hand, Transform hint, IKTransform ikData, float t)
        {
            hand.localPosition = Vector3.Lerp(hand.localPosition, ikData.targetPos, t);
            hand.localRotation = Quaternion.Slerp(hand.localRotation, ikData.targetRot, t);
            hint.localPosition = Vector3.Lerp(hint.localPosition, ikData.hintPos, t);
        }

        private float GetCurrentBodyScale()
        {
            return currentUpgradeState != null
                ? Mathf.Clamp(currentUpgradeState.BodyScaleMultiplierValue, 0.6f, 1.5f)
                : 1f;
        }

        private void SetSniperZoom(bool enabled)
        {
            if (!IsOwner || aimVirtualCamera == null) return;

            LensSettings lens = aimVirtualCamera.Lens;
            if (enabled)
            {
                if (!sniperZoomApplied)
                {
                    defaultAimFieldOfView = lens.FieldOfView;
                }

                lens.FieldOfView = sniperAimFieldOfView;
                aimVirtualCamera.Lens = lens;
                sniperZoomApplied = true;
                return;
            }

            if (!sniperZoomApplied) return;

            lens.FieldOfView = defaultAimFieldOfView;
            aimVirtualCamera.Lens = lens;
            sniperZoomApplied = false;
        }

        private void SetLocalScopedBodyHidden(bool hidden)
        {
            if (!IsOwner) return;

            if (hidden)
            {
                if (scopedHiddenRenderers.Count == 0)
                {
                    foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
                    {
                        if (renderer == null) continue;
                        if (renderer.GetComponentInParent<Pickable>() != null) continue;
                        if (renderer.GetComponentInParent<Canvas>() != null) continue;

                        scopedHiddenRenderers[renderer] = renderer.enabled;
                        renderer.enabled = false;
                    }
                }

                return;
            }

            foreach (KeyValuePair<Renderer, bool> pair in scopedHiddenRenderers)
            {
                if (pair.Key != null)
                {
                    pair.Key.enabled = pair.Value;
                }
            }

            scopedHiddenRenderers.Clear();
        }

        private void OnDisable()
        {
            SetSniperZoom(false);
            SetLocalScopedBodyHidden(false);
            if (IsOwner && GameplayUIManager.Instance != null)
            {
                GameplayUIManager.Instance.SetSniperScopeVisible(false);
            }
        }

        #endregion

        /// <summary>
        /// Gets the world-space aim target point.
        /// </summary>
        /// 
        internal Vector3 GetAimTargetPoint()
        {
            if (IsOwner)
            {
                Ray centerRay = GetOwnerCameraCenterRay();
                Vector3 targetPoint = centerRay.origin + centerRay.direction * shooterWeapon.DefaultAimDistance;
                GameObject hitObject = null;
                Vector3 hitNormal = -centerRay.direction;

                if (Physics.Raycast(centerRay, out RaycastHit hit, shooterWeapon.DefaultAimDistance,
                shooterWeapon.AimLayerMask, QueryTriggerInteraction.Ignore))
                {
                    targetPoint = hit.point;
                    hitObject = hit.collider.gameObject;
                    hitNormal = hit.normal;
                }

                if (Time.time >= nextSendTime)
                {
                    nextSendTime = Time.time + (1f / aimUpdateRate);

                    // Only send if it actually changed
                    if ((aimPoint.Value - targetPoint).sqrMagnitude > 0.0025f)
                        aimPoint.Value = targetPoint;

                    NetworkObject hitNetworkObject = hitObject != null ? hitObject.GetComponentInParent<NetworkObject>() : null;
                    bool hasNetworkHit = hitNetworkObject != null;
                    ulong hitNetworkObjectId = hasNetworkHit ? hitNetworkObject.NetworkObjectId : 0;

                    if (hasAimHitNetworkObject.Value != hasNetworkHit)
                        hasAimHitNetworkObject.Value = hasNetworkHit;
                    if (aimHitNetworkObjectId.Value != hitNetworkObjectId)
                        aimHitNetworkObjectId.Value = hitNetworkObjectId;
                    if ((aimHitNormal.Value - hitNormal).sqrMagnitude > 0.0025f)
                        aimHitNormal.Value = hitNormal;
                }
                return targetPoint;
            }
            else
            {
                return aimPoint.Value;
            }
        }

        internal bool TryGetCameraAimHit(out Vector3 targetPoint, out GameObject hitObject, out Vector3 hitNormal)
        {
            targetPoint = GetAimTargetPoint();
            hitObject = null;
            hitNormal = Vector3.up;

            if (IsOwner)
            {
                Ray centerRay = GetOwnerCameraCenterRay();
                hitNormal = -centerRay.direction;

                if (Physics.Raycast(centerRay, out RaycastHit hit, shooterWeapon.DefaultAimDistance,
                    shooterWeapon.AimLayerMask, QueryTriggerInteraction.Ignore))
                {
                    targetPoint = hit.point;
                    hitObject = hit.collider.gameObject;
                    hitNormal = hit.normal;
                    return true;
                }

                return false;
            }

            hitNormal = aimHitNormal.Value;
            if (hasAimHitNetworkObject.Value &&
                NetworkManager.Singleton != null &&
                NetworkManager.Singleton.SpawnManager.SpawnedObjects.TryGetValue(aimHitNetworkObjectId.Value, out NetworkObject hitNetworkObject))
            {
                hitObject = hitNetworkObject.gameObject;
                return true;
            }

            return false;
        }

        internal bool TryGetCameraAimHit(Vector3 shotDirection, float distance, LayerMask layerMask, out Vector3 targetPoint, out GameObject hitObject, out Vector3 hitNormal)
        {
            Ray cameraRay = new Ray(GetCameraAimOrigin(), shotDirection.normalized);
            targetPoint = cameraRay.origin + cameraRay.direction * distance;
            hitObject = null;
            hitNormal = -cameraRay.direction;

            if (Physics.Raycast(cameraRay, out RaycastHit hit, distance, layerMask, QueryTriggerInteraction.Ignore))
            {
                targetPoint = hit.point;
                hitObject = hit.collider.gameObject;
                hitNormal = hit.normal;
                return true;
            }

            return false;
        }

        private Ray GetOwnerCameraCenterRay()
        {
            if (playerCamera == null)
            {
                playerCamera = Camera.main;
            }

            return playerCamera != null
                ? playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : new Ray(GetCameraAimOrigin(), transform.forward);
        }

        private Vector3 GetCameraAimOrigin()
        {
            if (IsOwner && playerCamera != null)
                return playerCamera.transform.position;

            if (thirdPersonController != null && thirdPersonController.CinemachineCameraTarget != null)
                return thirdPersonController.CinemachineCameraTarget.transform.position;

            return transform.position + Vector3.up;
        }

        /// <summary>
        /// Calculates the desired weapon rotation for aiming.
        /// </summary>
        private Quaternion GetDesiredWeaponRotation(Vector3 targetPoint)
        {
            Vector3 toTarget = targetPoint - shooterWeapon.GunModel.position;
            if (toTarget.sqrMagnitude < 0.0001f) return shooterWeapon.GunModel.rotation;

            Quaternion desiredWorldRot = Quaternion.LookRotation(toTarget.normalized, shooterWeapon.GunModel.up);
            desiredWorldRot *= Quaternion.Euler(shooterWeapon.AimOffsetEuler);

            if (shooterWeapon.ClampPitch)
            {
                Vector3 angles = NormalizeAngles(desiredWorldRot.eulerAngles);
                angles.x = Mathf.Clamp(angles.x, shooterWeapon.MinPitch, shooterWeapon.MaxPitch);
                desiredWorldRot = Quaternion.Euler(angles);
            }

            return desiredWorldRot;
        }

        /// <summary>
        /// Normalizes Euler angles to [-180, 180] range.
        /// </summary>
        private Vector3 NormalizeAngles(Vector3 e)
        {
            e.x = Mathf.Repeat(e.x + 180f, 360f) - 180f;
            e.y = Mathf.Repeat(e.y + 180f, 360f) - 180f;
            e.z = Mathf.Repeat(e.z + 180f, 360f) - 180f;
            return e;
        }

        /// <summary>
        /// Handles IK for weapon holding.
        /// </summary>
        private void OnAnimatorIK(int layerIndex)
        {
            if (shooterWeapon == null) return;

            bool suppressIk = ShouldSuppressWeaponIK();
            if (lastIkSuppressed != suppressIk)
            {
                lastIkSuppressed = suppressIk;
            }

            if (suppressIk)
            {
                ClearIK(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow);
                ClearIK(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow);
                return;
            }

            SetIK(AvatarIKGoal.RightHand, shooterWeapon.RightHand, shooterWeapon.RightHandHint, AvatarIKHint.RightElbow);
            SetIK(AvatarIKGoal.LeftHand, shooterWeapon.LeftHand, shooterWeapon.LeftHandHint, AvatarIKHint.LeftElbow);
        }

        /// <summary>
        /// Sets IK positions and rotations for a hand.
        /// </summary>
        private void SetIK(AvatarIKGoal handGoal, Transform hand, Transform handHint, AvatarIKHint elbowHint)
        {
            animator.SetIKPositionWeight(handGoal, 1);
            animator.SetIKRotationWeight(handGoal, 1);
            animator.SetIKPosition(handGoal, hand.position);
            animator.SetIKRotation(handGoal, hand.rotation);
            animator.SetIKHintPositionWeight(elbowHint, 1);
            animator.SetIKHintPosition(elbowHint, handHint.position);
        }

        private bool ShouldSuppressWeaponIK()
        {
            return Mathf.Abs(GetCurrentBodyScale() - 1f) > 0.05f;
        }

        private void ClearIK(AvatarIKGoal handGoal, AvatarIKHint elbowHint)
        {
            animator.SetIKPositionWeight(handGoal, 0f);
            animator.SetIKRotationWeight(handGoal, 0f);
            animator.SetIKHintPositionWeight(elbowHint, 0f);
        }
    }
}
#endif
