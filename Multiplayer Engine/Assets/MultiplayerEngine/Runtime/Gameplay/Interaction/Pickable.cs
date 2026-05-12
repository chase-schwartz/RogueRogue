#if UNITY_SERVICES || STEAM_SERVICES
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;

namespace Ignitives.MultiplayerEngine
{
    public class Pickable : Interactable
    {
        public Vector3 holdPosition;
        public Quaternion holdRotation;

        public event System.Action OnObjectDespawn;
        public Rigidbody rigidBody;
        public UnityEvent OnPickedup;

        public PickupUI pickupUI;

        public bool isPickedUp { get; private set; } = false;

        private Transform originalParent;
        private Vector3 originalPosition;
        private Quaternion originalRotation;
        private bool hasOriginalPlacement;

        private void Awake()
        {
            // Hide pickup UI at start - it will show when player is near
            HideUI();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();

            if (IsServer)
            {
                RecordOriginalPlacement();
            }
        }

        public override void ShowUI()
        {
            if (isPickedUp) return;
            // Use centralized tooltip from Interactable base class
            base.ShowUI();
        }

        public override void HideUI()
        {
            base.HideUI();
        }

        public override void OnNetworkObjectParentChanged(NetworkObject parentNetworkObject)
        {
            base.OnNetworkObjectParentChanged(parentNetworkObject);
            SetKinematic(parentNetworkObject != null);
        }

        private void SetKinematic(bool isEnabled)
        {
            if (rigidBody == null) rigidBody = GetComponent<Rigidbody>();
            rigidBody.isKinematic = isEnabled;
            rigidBody.interpolation = isEnabled ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
            isPickedUp = isEnabled;
            if (isEnabled) HideUI();
            if (isEnabled) OnPickedup?.Invoke();
        }

        public void ResetToSpawnPlacement()
        {
            if (!IsServer)
            {
                return;
            }

            if (!hasOriginalPlacement)
            {
                RecordOriginalPlacement();
            }

            HideUI();

            RestoreOriginalParent();
            ResetRigidbodyToOriginalPlacement();

            isPickedUp = false;
            OnResetToSpawnPlacement();
        }

        private void ResetRigidbodyToOriginalPlacement()
        {
            if (rigidBody == null) rigidBody = GetComponent<Rigidbody>();
            if (rigidBody == null)
            {
                transform.SetPositionAndRotation(originalPosition, originalRotation);
                return;
            }

            RigidbodyInterpolation finalInterpolation = RigidbodyInterpolation.Interpolate;

            if (!rigidBody.isKinematic)
            {
                ClearRigidbodyVelocity();
            }

            rigidBody.interpolation = RigidbodyInterpolation.None;
            rigidBody.isKinematic = true;

            transform.SetPositionAndRotation(originalPosition, originalRotation);
            rigidBody.position = originalPosition;
            rigidBody.rotation = originalRotation;
            rigidBody.transform.SetPositionAndRotation(originalPosition, originalRotation);

            rigidBody.isKinematic = false;

            if (!rigidBody.isKinematic)
            {
                ClearRigidbodyVelocity();
            }

            rigidBody.interpolation = finalInterpolation;
        }

        private void ClearRigidbodyVelocity()
        {
            rigidBody.linearVelocity = Vector3.zero;
            rigidBody.angularVelocity = Vector3.zero;
        }

        protected virtual void OnResetToSpawnPlacement()
        {
        }

        private void RecordOriginalPlacement()
        {
            originalParent = transform.parent;
            originalPosition = transform.position;
            originalRotation = transform.rotation;
            hasOriginalPlacement = true;
        }

        private void RestoreOriginalParent()
        {
            if (NetworkObject == null)
            {
                transform.SetParent(originalParent, true);
                return;
            }

            if (!NetworkObject.IsSpawned)
            {
                transform.SetParent(originalParent, true);
                return;
            }

            if (originalParent == null)
            {
                NetworkObject.TrySetParent(parent: (Transform)null);
                return;
            }

            if (originalParent.GetComponentInParent<NetworkObject>() != null)
            {
                NetworkObject.TrySetParent(originalParent);
                return;
            }

            NetworkObject.TrySetParent(parent: (Transform)null);
        }


        public override void OnNetworkDespawn()
        {
            base.OnNetworkDespawn();
            OnObjectDespawn?.Invoke();
        }
    }
}
#endif
