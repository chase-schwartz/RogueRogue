#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ignitives.MultiplayerEngine
{
    public class PlayerController : NetworkBehaviour
    {
        [Header("Interaction Settings")]
        [SerializeField] private float interactRadius = 2.5f;
        [SerializeField] private float interactAngle = 60f;
        [SerializeField] private float interactCheckInterval = 0.1f;
        [SerializeField] private float droppedObjectRepickDelay = 0.1f;

        [Header("Player Detection")]
        [SerializeField] private float playerDetectDistance = 20f;
        [SerializeField] private LayerMask playerLayer;

        [Header("Voice Settings")]
        [SerializeField] private float voicePositionUpdateInterval = 0.1f;

        private const int MaxOverlapResults = 16;

        private NetworkVariable<bool> isObjectPickedUp = new NetworkVariable<bool>();
        private NetworkVariable<ulong> pickedUpObjectId = new NetworkVariable<ulong>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        private NetworkVariable<ulong> weaponSlot1ObjectId = new NetworkVariable<ulong>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        private NetworkVariable<ulong> weaponSlot2ObjectId = new NetworkVariable<ulong>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        private NetworkVariable<int> activeWeaponSlotIndex = new NetworkVariable<int>(
            -1,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);
        private NetworkObject pickedUpObject;
        private NetworkObject[] weaponSlotObjects = new NetworkObject[2];
        private InputManager inputManager;
        private PlayerInput playerInput;
        private ThirdPersonController thirdPersonController;
        private PlayerStatsUI playerStatsUI;

        private Interactable lastHighlightedInteractable = null;
        private Interactable currentClosestInteractable = null;
        private Collider[] overlapBuffer = new Collider[MaxOverlapResults];
        private float nextInteractCheckTime;
        private ulong locallyHeldObjectId;
        private ulong recentlyDroppedObjectId;
        private float recentlyDroppedIgnoreUntil;
        private bool lastLoggedInteractHeldState;
        private bool interactionInProgress;
        private float nextServerInteractionTime;
        private const float ServerInteractionCooldown = 0.12f;
        private const float MaxRecentDropIgnoreDuration = 0.1f;

        // Player detection state
        private HealthManager lastViewedPlayer = null;
        private Camera mainCamera;

        // Voice position update timing
        private float nextVoicePositionUpdate;

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            thirdPersonController = GetComponent<ThirdPersonController>();
            playerInput = GetComponent<PlayerInput>();
            inputManager = GetComponent<InputManager>();
            playerStatsUI = GetComponentInChildren<PlayerStatsUI>();
            mainCamera = Camera.main;
            pickedUpObjectId.OnValueChanged += OnPickedUpObjectIdChanged;
            weaponSlot1ObjectId.OnValueChanged += OnWeaponSlotObjectIdChanged;
            weaponSlot2ObjectId.OnValueChanged += OnWeaponSlotObjectIdChanged;
            activeWeaponSlotIndex.OnValueChanged += OnActiveWeaponSlotChanged;
            ApplyWeaponSlotVisualState();

            // Mark local player's UI so it doesn't distance-fade
            if (playerStatsUI != null)
            {
                playerStatsUI.SetIsLocalPlayer(IsOwner);
            }

            if (thirdPersonController != null)
            {
                thirdPersonController.SetCameraActiveForOwner(IsOwner);
            }

            if (thirdPersonController != null && inputManager != null)
            {
                if (playerInput != null)
                {
                    playerInput.enabled = IsOwner;
                }

                inputManager.enabled = IsOwner;
                thirdPersonController.enabled = IsOwner;
            }

            if (!IsOwner) return;

            inputManager?.SetGameplayCursorState();

            string playerName = "Player";
            var profileService = ServiceLocator.Get<IProfileService>();
            if (profileService != null)
            {
                playerName = profileService.LocalPlayerStats.DisplayName;
                SetPlayerDataRpc(playerName);
            }

            // Initialize local player HUD
            HealthManager healthManager = GetComponent<HealthManager>();
            if (GameplayUIManager.Instance != null && healthManager != null)
            {
                // Get character icon from selected character
                Sprite characterIcon = null;
                string charId = RuntimeSessionData.Instance.SelectedCharacterId;
                if (!string.IsNullOrEmpty(charId) && profileService?.CharacterData != null)
                {
                    var charData = profileService.CharacterData.Find(c => c.CharacterId == charId);
                    if (charData != null) characterIcon = charData.CharacterIcon;
                }

                GameplayUIManager.Instance.InitializeLocalPlayerHUD(playerName, healthManager, characterIcon);
            }
        }

        public override void OnNetworkDespawn()
        {
            pickedUpObjectId.OnValueChanged -= OnPickedUpObjectIdChanged;
            weaponSlot1ObjectId.OnValueChanged -= OnWeaponSlotObjectIdChanged;
            weaponSlot2ObjectId.OnValueChanged -= OnWeaponSlotObjectIdChanged;
            activeWeaponSlotIndex.OnValueChanged -= OnActiveWeaponSlotChanged;
            base.OnNetworkDespawn();
        }

        [Rpc(SendTo.Everyone)]
        public void SetPlayerDataRpc(string playerName)
        {
            if (playerStatsUI != null)
                playerStatsUI.SetPlayerName(playerName);
        }

        private void Update()
        {
            if (!IsOwner) return;

            // Update voice 3D position for proximity voice chat
            if (Time.time >= nextVoicePositionUpdate)
            {
                nextVoicePositionUpdate = Time.time + voicePositionUpdateInterval;
                ServiceLocator.Get<IVoiceChat>()?.Set3DPosition(gameObject);
            }

            // Throttle interaction checks for performance
            if (Time.time >= nextInteractCheckTime)
            {
                nextInteractCheckTime = Time.time + interactCheckInterval;
                CheckForInteractables();
            }

            HandleInteraction();
            HandleWeaponSlotInput();
        }

        /// <summary>
        /// Checks for nearby interactable objects using optimized physics queries.
        /// </summary>
        private void CheckForInteractables()
        {
            Pickable closestPickable = FindNearestPickable(true);
            currentClosestInteractable = closestPickable;
            UpdateInteractableUI(closestPickable);
        }

        private Pickable FindNearestPickable(bool ignoreRecentlyDropped)
        {
            int numColliders = Physics.OverlapSphereNonAlloc(transform.position, interactRadius, overlapBuffer);

            Pickable closestPickable = null;
            float closestDistance = float.MaxValue;

            for (int i = 0; i < numColliders; i++)
            {
                Collider overlapCollider = overlapBuffer[i];
                if (overlapCollider == null) continue;

                Pickable pickable = overlapCollider.GetComponentInParent<Pickable>();
                if (pickable == null)
                {
                    continue;
                }

                if (!pickable.IsSpawned)
                {
                    continue;
                }

                if (pickable.isPickedUp)
                {
                    continue;
                }

                if (ignoreRecentlyDropped && IsRecentlyDroppedObject(pickable))
                {
                    continue;
                }

                Vector3 closestPoint = overlapCollider.ClosestPoint(transform.position);
                float distance = Vector3.Distance(transform.position, closestPoint);
                if (distance > interactRadius)
                {
                    continue;
                }

                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    closestPickable = pickable;
                }
            }

            return closestPickable;
        }

        /// <summary>
        /// Updates the UI for the currently highlighted interactable.
        /// </summary>
        private void UpdateInteractableUI(Interactable closestInteractable)
        {
            if (closestInteractable != lastHighlightedInteractable)
            {
                if (lastHighlightedInteractable != null)
                    lastHighlightedInteractable.HideUI();

                if (closestInteractable != null)
                    closestInteractable.ShowUI();

                lastHighlightedInteractable = closestInteractable;
            }
            else if (closestInteractable == null && lastHighlightedInteractable != null)
            {
                lastHighlightedInteractable.HideUI();
                lastHighlightedInteractable = null;
            }
        }

        /// <summary>
        /// Handles player interaction input for picking up and dropping objects.
        /// </summary>
        private void HandleInteraction()
        {
            bool interactPressedThisFrame = inputManager.ConsumeInteractPressedThisFrame();

            if (inputManager.interact != lastLoggedInteractHeldState)
            {
                lastLoggedInteractHeldState = inputManager.interact;
            }

            if (interactPressedThisFrame)
            {
                ProcessInteractionPress();
            }
        }

        private void ProcessInteractionPress()
        {
            currentClosestInteractable = FindNearestPickable(true);
            UpdateInteractableUI(currentClosestInteractable);

            bool hasTarget = currentClosestInteractable != null;
            ulong targetId = hasTarget ? currentClosestInteractable.NetworkObjectId : 0;

            ServerHandleInteractionRpc(targetId, hasTarget);
            ClearCurrentInteractable();
            lastLoggedInteractHeldState = inputManager.interact;
        }

        private void HandleWeaponSlotInput()
        {
            if (inputManager == null || !inputManager.enabled) return;
            if (GameplayUIManager.Instance != null && GameplayUIManager.Instance.IsGameplayInputSuppressed) return;

            if (Keyboard.current != null && Keyboard.current.digit1Key.wasPressedThisFrame)
            {
                RequestEquipWeaponSlotRpc(0);
                return;
            }

            if (Keyboard.current != null && Keyboard.current.digit2Key.wasPressedThisFrame)
            {
                RequestEquipWeaponSlotRpc(1);
                return;
            }

            if (Mouse.current == null) return;

            float scrollY = Mouse.current.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) < 0.01f) return;

            int scrollSlotIndex = GetScrollWeaponSlotIndex(scrollY);
            if (IsValidSlotIndex(scrollSlotIndex))
            {
                RequestEquipWeaponSlotRpc(scrollSlotIndex);
            }
        }

        private void OnPickedUpObjectIdChanged(ulong previousObjectId, ulong newObjectId)
        {
            if (!IsOwner) return;

            locallyHeldObjectId = newObjectId;

            if (previousObjectId != 0 && newObjectId == 0)
            {
                recentlyDroppedObjectId = previousObjectId;
                recentlyDroppedIgnoreUntil = Time.time + GetRecentDropIgnoreDuration();
            }
        }

        private void OnWeaponSlotObjectIdChanged(ulong previousObjectId, ulong newObjectId)
        {
            ApplyWeaponSlotVisualState();
        }

        private void OnActiveWeaponSlotChanged(int previousSlotIndex, int newSlotIndex)
        {
            ApplyWeaponSlotVisualState();
        }

        private void ClearCurrentInteractable()
        {
            if (currentClosestInteractable != null)
            {
                currentClosestInteractable.HideUI();
            }

            currentClosestInteractable = null;
            lastHighlightedInteractable = null;
        }

        public void ResetInteractionState()
        {
            if (!IsOwner) return;

            ClearCurrentInteractable();
            recentlyDroppedObjectId = 0;
            recentlyDroppedIgnoreUntil = 0f;
            nextInteractCheckTime = 0f;
            locallyHeldObjectId = pickedUpObjectId.Value;

            if (inputManager != null)
            {
                inputManager.ClearInteractInput();
            }

            lastLoggedInteractHeldState = inputManager != null && inputManager.interact;
        }

        private bool IsRecentlyDroppedObject(Interactable interactable)
        {
            return interactable != null
                && recentlyDroppedObjectId != 0
                && Time.time < recentlyDroppedIgnoreUntil
                && interactable.NetworkObjectId == recentlyDroppedObjectId;
        }

        private bool HasHeldObjectLocallyOrNetworked()
        {
            return pickedUpObject != null
                || pickedUpObjectId.Value != 0
                || weaponSlot1ObjectId.Value != 0
                || weaponSlot2ObjectId.Value != 0
                || isObjectPickedUp.Value;
        }

        private bool IsCurrentHeldObject(Interactable interactable)
        {
            if (interactable == null) return false;

            return (pickedUpObject != null && interactable.NetworkObjectId == pickedUpObject.NetworkObjectId)
                || (pickedUpObjectId.Value != 0 && interactable.NetworkObjectId == pickedUpObjectId.Value)
                || IsCarriedWeapon(interactable.NetworkObjectId);
        }

        [Rpc(SendTo.Server)]
        private void ServerHandleInteractionRpc(ulong requestedTargetId, bool hasRequestedTarget, RpcParams rpcParams = default)
        {
            if (!IsAuthorizedSender(rpcParams))
            {
                return;
            }

            if (interactionInProgress)
            {
                return;
            }

            if (Time.time < nextServerInteractionTime)
            {
                return;
            }

            interactionInProgress = true;
            try
            {
                ReconcileWeaponSlots();
                bool hasValidTarget = TryResolveInteractionTarget(requestedTargetId, hasRequestedTarget, out NetworkObject targetObject, out Pickable targetPickable);
                if (!hasValidTarget)
                {
                    targetPickable = FindNearestPickable(false);
                    if (targetPickable != null)
                    {
                        targetObject = targetPickable.NetworkObject;
                        hasValidTarget = targetObject != null && targetObject.IsSpawned;
                    }
                }

                NetworkObject activeObject = GetActiveWeaponObject();
                if (activeObject != null && activeObject.IsSpawned)
                {
                    if (hasValidTarget && !IsCarriedWeapon(targetObject.NetworkObjectId))
                    {
                        int emptySlotIndex = GetFirstEmptySlotIndex();
                        if (IsValidSlotIndex(emptySlotIndex))
                        {
                            TryPickupTarget(targetObject, targetPickable, emptySlotIndex);
                        }
                        else
                        {
                            TryReplaceActiveWeapon(targetObject, targetPickable);
                        }
                    }
                    else
                    {
                        TryDropActiveWeapon(true);
                    }

                    return;
                }

                if (hasValidTarget)
                {
                    TryPickupTarget(targetObject, targetPickable, GetFirstEmptySlotIndex());
                    return;
                }

            }
            finally
            {
                interactionInProgress = false;
                nextServerInteractionTime = Time.time + ServerInteractionCooldown;
            }
        }

        private bool TryResolveInteractionTarget(ulong requestedTargetId, bool hasRequestedTarget, out NetworkObject targetObject, out Pickable targetPickable)
        {
            targetObject = null;
            targetPickable = null;

            if (!hasRequestedTarget || requestedTargetId == 0)
            {
                return false;
            }

            if (!TryResolvePickable(requestedTargetId, out targetObject, out targetPickable))
            {
                return false;
            }

            if (targetPickable.isPickedUp)
            {
                return false;
            }

            if (!IsPickableInRange(targetPickable))
            {
                return false;
            }

            return true;
        }

        private void ReconcileWeaponSlots()
        {
            weaponSlotObjects[0] = ResolveNetworkObject(weaponSlot1ObjectId.Value);
            weaponSlotObjects[1] = ResolveNetworkObject(weaponSlot2ObjectId.Value);

            if (weaponSlot1ObjectId.Value != 0 && weaponSlotObjects[0] == null)
            {
                ClearWeaponSlot(0);
            }

            if (weaponSlot2ObjectId.Value != 0 && weaponSlotObjects[1] == null)
            {
                ClearWeaponSlot(1);
            }

            if (!IsValidSlotIndex(activeWeaponSlotIndex.Value) || weaponSlotObjects[activeWeaponSlotIndex.Value] == null)
            {
                activeWeaponSlotIndex.Value = GetFirstOccupiedSlotIndex();
            }

            pickedUpObject = GetActiveWeaponObject();
            pickedUpObjectId.Value = pickedUpObject != null ? pickedUpObject.NetworkObjectId : 0;
            isObjectPickedUp.Value = HasAnyWeaponInSlots();
            ApplyWeaponSlotVisualState();
        }

        private bool TryPickupTarget(NetworkObject targetObject, Pickable targetPickable, int slotIndex)
        {
            if (targetObject == null || targetPickable == null || !targetObject.IsSpawned)
            {
                return false;
            }

            if (!IsValidSlotIndex(slotIndex))
            {
                return false;
            }

            bool pickedUp = targetObject.TrySetParent(transform);

            if (!pickedUp)
            {
                return false;
            }

            SetWeaponSlot(slotIndex, targetObject, targetPickable);
            SetActiveWeaponSlot(slotIndex);
            return true;
        }

        private bool TryDropActiveWeapon(bool markRecentlyDropped)
        {
            int slotIndex = activeWeaponSlotIndex.Value;
            NetworkObject heldObject = GetActiveWeaponObject();
            if (heldObject == null || !heldObject.IsSpawned)
            {
                ClearActiveWeaponSlot();
                return true;
            }

            Pickable heldPickable = heldObject.GetComponent<Pickable>();
            if (heldPickable != null)
            {
                heldPickable.OnObjectDespawn -= ObjectDespawned;
            }

            bool dropped = heldObject.TrySetParent(parent: (Transform)null);

            if (!dropped)
            {
                if (heldPickable != null)
                {
                    heldPickable.OnObjectDespawn += ObjectDespawned;
                }

                return false;
            }

            ulong droppedObjectId = heldObject.NetworkObjectId;
            ClearWeaponSlot(slotIndex);
            int nextSlotIndex = GetFirstOccupiedSlotIndex();
            SetActiveWeaponSlot(nextSlotIndex);
            if (markRecentlyDropped)
            {
                MarkRecentlyDroppedClientRpc(droppedObjectId);
            }

            return true;
        }

        private bool TryReplaceActiveWeapon(NetworkObject targetObject, Pickable targetPickable)
        {
            int slotIndex = activeWeaponSlotIndex.Value;
            NetworkObject oldHeldObject = GetActiveWeaponObject();
            if (oldHeldObject == null || !oldHeldObject.IsSpawned)
            {
                ClearActiveWeaponSlot();
                return false;
            }

            Pickable oldPickable = oldHeldObject.GetComponent<Pickable>();
            if (oldPickable != null)
            {
                oldPickable.OnObjectDespawn -= ObjectDespawned;
            }

            bool oldDropped = oldHeldObject.TrySetParent(parent: (Transform)null);

            if (!oldDropped)
            {
                if (oldPickable != null)
                {
                    oldPickable.OnObjectDespawn += ObjectDespawned;
                }

                return false;
            }

            bool targetPickedUp = targetObject.TrySetParent(transform);

            if (!targetPickedUp)
            {
                if (RestoreHeldObject(slotIndex, oldHeldObject, oldPickable))
                {
                    return false;
                }

                ClearWeaponSlot(slotIndex);
                SetActiveWeaponSlot(GetFirstOccupiedSlotIndex());
                MarkRecentlyDroppedClientRpc(oldHeldObject.NetworkObjectId);
                return false;
            }

            SetWeaponSlot(slotIndex, targetObject, targetPickable);
            SetActiveWeaponSlot(slotIndex);
            MarkRecentlyDroppedClientRpc(oldHeldObject.NetworkObjectId);
            return true;
        }

        private bool RestoreHeldObject(int slotIndex, NetworkObject heldObject, Pickable heldPickable)
        {
            if (heldObject == null || !heldObject.IsSpawned)
            {
                return false;
            }

            bool restored = heldObject.TrySetParent(transform);
            if (!restored)
            {
                return false;
            }

            SetWeaponSlot(slotIndex, heldObject, heldPickable);
            SetActiveWeaponSlot(slotIndex);
            return true;
        }

        private void SetWeaponSlot(int slotIndex, NetworkObject heldObject, Pickable heldPickable)
        {
            if (!IsValidSlotIndex(slotIndex) || heldObject == null) return;

            weaponSlotObjects[slotIndex] = heldObject;
            SetSlotNetworkValue(slotIndex, heldObject.NetworkObjectId);
            heldObject.transform.localPosition = heldPickable != null ? heldPickable.holdPosition : Vector3.zero;
            heldObject.transform.localRotation = heldPickable != null ? heldPickable.holdRotation : Quaternion.identity;

            if (heldPickable != null)
            {
                heldPickable.OnObjectDespawn -= ObjectDespawned;
                heldPickable.OnObjectDespawn += ObjectDespawned;
            }

            isObjectPickedUp.Value = true;
            ApplyWeaponSlotVisualState();
        }

        private void ClearHeldState()
        {
            ClearWeaponSlot(0);
            ClearWeaponSlot(1);
            SetActiveWeaponSlot(-1);
        }

        private void ObjectDespawned()
        {
            if (IsServer)
            {
                ReconcileWeaponSlots();
                return;
            }

            ApplyWeaponSlotVisualState();
        }

        [Rpc(SendTo.Owner)]
        private void MarkRecentlyDroppedClientRpc(ulong droppedObjectId)
        {
            if (!IsOwner || droppedObjectId == 0) return;

            recentlyDroppedObjectId = droppedObjectId;
            recentlyDroppedIgnoreUntil = Time.time + GetRecentDropIgnoreDuration();
        }

        private float GetRecentDropIgnoreDuration()
        {
            return Mathf.Min(droppedObjectRepickDelay, MaxRecentDropIgnoreDuration);
        }

        [Rpc(SendTo.Server)]
        private void RequestEquipWeaponSlotRpc(int slotIndex, RpcParams rpcParams = default)
        {
            if (!IsAuthorizedSender(rpcParams)) return;
            if (!IsValidSlotIndex(slotIndex)) return;

            ReconcileWeaponSlots();
            NetworkObject slotObject = GetWeaponSlotObject(slotIndex);
            if (slotObject == null || !slotObject.IsSpawned) return;

            SetActiveWeaponSlot(slotIndex);
        }

        public void GetHeldPickablesForReset(HashSet<Pickable> results)
        {
            if (!IsServer || results == null)
            {
                return;
            }

            ReconcileWeaponSlots();
            AddHeldPickableForReset(results, weaponSlotObjects[0]);
            AddHeldPickableForReset(results, weaponSlotObjects[1]);
        }

        private void AddHeldPickableForReset(HashSet<Pickable> results, NetworkObject heldObject)
        {
            if (heldObject == null || !heldObject.IsSpawned) return;

            Pickable heldPickable = heldObject.GetComponent<Pickable>();
            if (heldPickable != null)
            {
                results.Add(heldPickable);
            }
        }

        public void ForceClearHeldWeapon()
        {
            if (!IsServer)
            {
                return;
            }

            ReconcileWeaponSlots();
            for (int i = 0; i < weaponSlotObjects.Length; i++)
            {
                NetworkObject heldObject = weaponSlotObjects[i];
                if (heldObject == null || !heldObject.IsSpawned) continue;

                Pickable heldPickable = heldObject.GetComponent<Pickable>();
                if (heldPickable != null)
                {
                    heldPickable.OnObjectDespawn -= ObjectDespawned;
                }

                heldObject.TrySetParent(parent: (Transform)null);
            }

            ClearHeldState();
        }

        public bool HasHeldObjectServerOrNetworked()
        {
            if (IsServer)
            {
                ReconcileWeaponSlots();
            }

            return HasAnyWeaponInSlots() || isObjectPickedUp.Value || pickedUpObjectId.Value != 0;
        }

        private string DescribeHeldObjectForReset(NetworkObject networkObject)
        {
            if (networkObject == null) return "<null>";

            return $"{networkObject.name} id={networkObject.NetworkObjectId} spawned={networkObject.IsSpawned} parent={(networkObject.transform.parent != null ? networkObject.transform.parent.name : "<root>")} pos={networkObject.transform.position}";
        }

        private string DescribePickableState(Pickable pickable)
        {
            if (pickable == null) return "<null>";

            NetworkObject networkObject = pickable.GetComponent<NetworkObject>();
            NetworkObject parentNetworkObject = pickable.transform.parent != null
                ? pickable.transform.parent.GetComponentInParent<NetworkObject>()
                : null;

            string networkInfo = networkObject != null
                ? $"id={networkObject.NetworkObjectId} spawned={networkObject.IsSpawned}"
                : "no NetworkObject";

            return $"{pickable.name} {networkInfo} isPickedUp={pickable.isPickedUp} parentNet={(parentNetworkObject != null ? parentNetworkObject.name : "<none>")} transformParent={(pickable.transform.parent != null ? pickable.transform.parent.name : "<root>")} pos={pickable.transform.position}";
        }

        private NetworkObject ResolveNetworkObject(ulong objectId)
        {
            if (objectId == 0 || NetworkManager == null || NetworkManager.SpawnManager == null)
            {
                return null;
            }

            return NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(objectId, out NetworkObject networkObject)
                ? networkObject
                : null;
        }

        private NetworkObject GetActiveWeaponObject()
        {
            return IsValidSlotIndex(activeWeaponSlotIndex.Value)
                ? GetWeaponSlotObject(activeWeaponSlotIndex.Value)
                : null;
        }

        private NetworkObject GetWeaponSlotObject(int slotIndex)
        {
            if (!IsValidSlotIndex(slotIndex)) return null;

            NetworkObject cachedObject = weaponSlotObjects[slotIndex];
            if (cachedObject != null && cachedObject.IsSpawned) return cachedObject;

            ulong objectId = GetSlotNetworkValue(slotIndex);
            NetworkObject resolvedObject = ResolveNetworkObject(objectId);
            weaponSlotObjects[slotIndex] = resolvedObject;
            return resolvedObject;
        }

        private bool HasAnyWeaponInSlots()
        {
            return GetWeaponSlotObject(0) != null || GetWeaponSlotObject(1) != null;
        }

        private int GetFirstEmptySlotIndex()
        {
            if (GetWeaponSlotObject(0) == null) return 0;
            if (GetWeaponSlotObject(1) == null) return 1;
            return -1;
        }

        private int GetFirstOccupiedSlotIndex()
        {
            if (GetWeaponSlotObject(0) != null) return 0;
            if (GetWeaponSlotObject(1) != null) return 1;
            return -1;
        }

        private int GetOccupiedSlotCount()
        {
            int count = 0;
            if (GetWeaponSlotObject(0) != null) count++;
            if (GetWeaponSlotObject(1) != null) count++;
            return count;
        }

        private int GetScrollWeaponSlotIndex(float scrollY)
        {
            if (GetOccupiedSlotCount() < 2) return -1;

            int activeSlot = activeWeaponSlotIndex.Value;
            if (!IsValidSlotIndex(activeSlot) || GetWeaponSlotObject(activeSlot) == null)
            {
                return GetFirstOccupiedSlotIndex();
            }

            int nextSlot = scrollY > 0f ? activeSlot + 1 : activeSlot - 1;
            if (nextSlot > 1) nextSlot = 0;
            if (nextSlot < 0) nextSlot = 1;

            return GetWeaponSlotObject(nextSlot) != null ? nextSlot : activeSlot;
        }

        private bool IsCarriedWeapon(ulong objectId)
        {
            return objectId != 0 && (weaponSlot1ObjectId.Value == objectId || weaponSlot2ObjectId.Value == objectId);
        }

        private void SetActiveWeaponSlot(int slotIndex)
        {
            activeWeaponSlotIndex.Value = slotIndex;
            pickedUpObject = GetActiveWeaponObject();
            pickedUpObjectId.Value = pickedUpObject != null ? pickedUpObject.NetworkObjectId : 0;
            isObjectPickedUp.Value = HasAnyWeaponInSlots();
            ApplyWeaponSlotVisualState();
        }

        private void ClearActiveWeaponSlot()
        {
            if (!IsValidSlotIndex(activeWeaponSlotIndex.Value))
            {
                ClearHeldState();
                return;
            }

            ClearWeaponSlot(activeWeaponSlotIndex.Value);
        }

        private void ClearWeaponSlot(int slotIndex)
        {
            if (!IsValidSlotIndex(slotIndex)) return;

            NetworkObject slotObject = GetWeaponSlotObject(slotIndex);
            Pickable pickable = slotObject != null ? slotObject.GetComponent<Pickable>() : null;
            if (pickable != null)
            {
                pickable.OnObjectDespawn -= ObjectDespawned;
            }

            weaponSlotObjects[slotIndex] = null;
            SetSlotNetworkValue(slotIndex, 0);
        }

        private ulong GetSlotNetworkValue(int slotIndex)
        {
            return slotIndex == 0 ? weaponSlot1ObjectId.Value : weaponSlot2ObjectId.Value;
        }

        private void SetSlotNetworkValue(int slotIndex, ulong objectId)
        {
            if (slotIndex == 0)
            {
                weaponSlot1ObjectId.Value = objectId;
            }
            else if (slotIndex == 1)
            {
                weaponSlot2ObjectId.Value = objectId;
            }
        }

        private static bool IsValidSlotIndex(int slotIndex)
        {
            return slotIndex >= 0 && slotIndex < 2;
        }

        private void ApplyWeaponSlotVisualState()
        {
            NetworkObject slot1Object = GetWeaponSlotObject(0);
            NetworkObject slot2Object = GetWeaponSlotObject(1);
            NetworkObject activeObject = GetActiveWeaponObject();

            ApplyWeaponEquippedState(slot1Object, slot1Object != null && slot1Object == activeObject);
            ApplyWeaponEquippedState(slot2Object, slot2Object != null && slot2Object == activeObject);

            pickedUpObject = activeObject;

            WeaponManager weaponManager = GetComponent<WeaponManager>();
            if (weaponManager == null) return;

            Pickable activePickable = activeObject != null ? activeObject.GetComponent<Pickable>() : null;
            ShooterWeapon activeShooter = activeObject != null ? activeObject.GetComponent<ShooterWeapon>() : null;
            weaponManager.shooterWeapon = activeShooter;
            weaponManager.SetCurrentWeapon(activePickable);

            UpdateWeaponSlotHUD(slot1Object, slot2Object);
        }

        private void UpdateWeaponSlotHUD(NetworkObject slot1Object, NetworkObject slot2Object)
        {
            if (!IsOwner || GameplayUIManager.Instance == null) return;

            GetWeaponSlotDisplay(slot1Object, out string slot1Name, out Sprite slot1Icon);
            GetWeaponSlotDisplay(slot2Object, out string slot2Name, out Sprite slot2Icon);
            GameplayUIManager.Instance.SetLocalPlayerWeaponSlots(slot1Name, slot1Icon, slot2Name, slot2Icon, activeWeaponSlotIndex.Value);
        }

        private static void GetWeaponSlotDisplay(NetworkObject weaponObject, out string weaponName, out Sprite weaponIcon)
        {
            weaponName = null;
            weaponIcon = null;

            if (weaponObject == null) return;

            ShooterWeapon shooterWeapon = weaponObject.GetComponent<ShooterWeapon>();
            if (shooterWeapon != null)
            {
                weaponName = shooterWeapon.DisplayName;
                weaponIcon = shooterWeapon.DisplayIcon;
                return;
            }

            Pickable pickable = weaponObject.GetComponent<Pickable>();
            if (pickable == null) return;

            weaponName = pickable.ItemName;
            weaponIcon = pickable.ItemIcon;
        }

        private static void ApplyWeaponEquippedState(NetworkObject weaponObject, bool equipped)
        {
            if (weaponObject == null) return;

            ShooterWeapon shooterWeapon = weaponObject.GetComponent<ShooterWeapon>();
            if (shooterWeapon != null)
            {
                shooterWeapon.SetEquipped(equipped);
            }
        }

        private bool TryResolvePickable(ulong objectId, out NetworkObject networkObject, out Pickable pickable)
        {
            networkObject = null;
            pickable = null;

            if (NetworkManager == null || NetworkManager.SpawnManager == null)
            {
                return false;
            }

            if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(objectId, out networkObject))
            {
                return false;
            }

            if (networkObject == null || !networkObject.IsSpawned)
            {
                return false;
            }

            pickable = networkObject.GetComponent<Pickable>();
            return pickable != null;
        }

        private bool IsPickableInRange(Pickable pickable)
        {
            if (pickable == null) return false;

            Collider[] pickableColliders = pickable.GetComponentsInChildren<Collider>();
            if (pickableColliders == null || pickableColliders.Length == 0)
            {
                return Vector3.Distance(transform.position, pickable.transform.position) <= interactRadius;
            }

            float closestDistance = float.MaxValue;
            foreach (Collider pickableCollider in pickableColliders)
            {
                if (pickableCollider == null || !pickableCollider.enabled) continue;

                Vector3 closestPoint = pickableCollider.ClosestPoint(transform.position);
                closestDistance = Mathf.Min(closestDistance, Vector3.Distance(transform.position, closestPoint));
            }

            return closestDistance <= interactRadius;
        }

        private bool IsAuthorizedSender(RpcParams rpcParams)
        {
            return rpcParams.Receive.SenderClientId == OwnerClientId;
        }
    }
}
#endif
