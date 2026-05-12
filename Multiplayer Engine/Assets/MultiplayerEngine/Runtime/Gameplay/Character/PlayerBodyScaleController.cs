#if UNITY_SERVICES || STEAM_SERVICES
using System;
using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Ignitives.MultiplayerEngine
{
    public class PlayerBodyScaleController : NetworkBehaviour
    {
        [SerializeField] private Transform[] visualScaleRoots;
        [SerializeField] private CharacterController characterController;
        [SerializeField] private ThirdPersonController thirdPersonController;
        [SerializeField] private PlayerUpgradeState playerUpgradeState;
        [SerializeField] private Transform playerCameraRoot;
        [SerializeField] private Transform overheadCanvas;
        [SerializeField, Range(0f, 1f)] private float cameraScaleInfluence = 0.5f;
        [SerializeField] private float maxCameraScale = 1.25f;

        private Vector3[] baseVisualScales = Array.Empty<Vector3>();
        private float baseControllerHeight;
        private float baseControllerRadius;
        private Vector3 baseControllerCenter;
        private float baseGroundedRadius;
        private float baseGroundedOffset;
        private Vector3 baseCameraRootLocalPosition;
        private Vector3 baseOverheadCanvasLocalPosition;
        private bool cachedBaseValues;
        private float lastAppliedScale = -1f;

        private void Awake()
        {
            ResolveReferences();
            CacheBaseValues();
        }

        private void Start()
        {
            ApplyCurrentScale();
            StartCoroutine(ApplyDeferredScale());
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            ResolveReferences();
            CacheBaseValues();

            if (playerUpgradeState != null)
            {
                playerUpgradeState.BodyScaleMultiplier.OnValueChanged += HandleBodyScaleChanged;
            }

            ApplyCurrentScale();
            StartCoroutine(ApplyDeferredScale());
        }

        public override void OnNetworkDespawn()
        {
            if (playerUpgradeState != null)
            {
                playerUpgradeState.BodyScaleMultiplier.OnValueChanged -= HandleBodyScaleChanged;
            }

            base.OnNetworkDespawn();
        }

        private void HandleBodyScaleChanged(float previousValue, float newValue)
        {
            ApplyBodyScale(newValue);
        }

        private void ResolveReferences()
        {
            if (characterController == null) characterController = GetComponent<CharacterController>();
            if (thirdPersonController == null) thirdPersonController = GetComponent<ThirdPersonController>();
            if (playerUpgradeState == null) playerUpgradeState = GetComponent<PlayerUpgradeState>();

            if (playerCameraRoot == null && thirdPersonController != null && thirdPersonController.CinemachineCameraTarget != null)
            {
                playerCameraRoot = thirdPersonController.CinemachineCameraTarget.transform;
            }

            if (overheadCanvas == null)
            {
                Transform canvasTransform = transform.Find("Canvas");
                if (canvasTransform != null)
                {
                    overheadCanvas = canvasTransform;
                }
            }

            if ((visualScaleRoots == null || visualScaleRoots.Length == 0))
            {
                visualScaleRoots = FindVisualScaleRoots();
            }
        }

        private void CacheBaseValues()
        {
            if (cachedBaseValues) return;

            baseVisualScales = new Vector3[visualScaleRoots != null ? visualScaleRoots.Length : 0];
            for (int i = 0; i < baseVisualScales.Length; i++)
            {
                baseVisualScales[i] = visualScaleRoots[i] != null ? visualScaleRoots[i].localScale : Vector3.one;
            }

            if (characterController != null)
            {
                baseControllerHeight = characterController.height;
                baseControllerRadius = characterController.radius;
                baseControllerCenter = characterController.center;
            }

            if (thirdPersonController != null)
            {
                baseGroundedRadius = thirdPersonController.GroundedRadius;
                baseGroundedOffset = thirdPersonController.GroundedOffset;
            }

            if (playerCameraRoot != null)
            {
                baseCameraRootLocalPosition = playerCameraRoot.localPosition;
            }

            if (overheadCanvas != null)
            {
                baseOverheadCanvasLocalPosition = overheadCanvas.localPosition;
            }

            cachedBaseValues = true;
        }

        private void ApplyCurrentScale()
        {
            ApplyBodyScale(GetCurrentBodyScale());
        }

        public void ForceApplyCurrentScale()
        {
            ResolveReferences();
            ApplyCurrentScale();
        }

        private IEnumerator ApplyDeferredScale()
        {
            yield return null;
            ResolveReferences();
            ApplyCurrentScale();
        }

        private float GetCurrentBodyScale()
        {
            return playerUpgradeState != null ? playerUpgradeState.BodyScaleMultiplierValue : 1f;
        }

        private void ApplyBodyScale(float bodyScale)
        {
            CacheBaseValues();

            float scale = Mathf.Clamp(bodyScale, 0.6f, 1.5f);
            lastAppliedScale = scale;

            for (int i = 0; i < baseVisualScales.Length; i++)
            {
                if (visualScaleRoots[i] == null) continue;

                visualScaleRoots[i].localScale = baseVisualScales[i] * scale;
            }

            ApplyCharacterControllerScale(scale);

            if (thirdPersonController != null)
            {
                thirdPersonController.GroundedRadius = baseGroundedRadius * scale;
                thirdPersonController.GroundedOffset = baseGroundedOffset * scale;
            }

            if (playerCameraRoot != null)
            {
                float cameraScale = GetCameraScale(scale);
                playerCameraRoot.localPosition = baseCameraRootLocalPosition * cameraScale;
            }

            if (overheadCanvas != null)
            {
                overheadCanvas.localPosition = baseOverheadCanvasLocalPosition * scale;
            }

        }

        private float GetCameraScale(float bodyScale)
        {
            if (bodyScale < 1f)
            {
                return 1f;
            }

            float softenedScale = Mathf.Lerp(1f, bodyScale, cameraScaleInfluence);
            return Mathf.Clamp(softenedScale, 1f, maxCameraScale);
        }

        private void ApplyCharacterControllerScale(float scale)
        {
            if (characterController == null) return;

            bool wasEnabled = characterController.enabled;
            if (wasEnabled)
            {
                characterController.enabled = false;
            }

            characterController.height = baseControllerHeight * scale;
            characterController.radius = baseControllerRadius * scale;
            characterController.center = baseControllerCenter * scale;

            if (wasEnabled)
            {
                characterController.enabled = true;
            }
        }

        private Transform[] FindVisualScaleRoots()
        {
            var roots = new System.Collections.Generic.List<Transform>();
            foreach (Transform child in transform)
            {
                if (child == playerCameraRoot || child == overheadCanvas) continue;
                if (child.GetComponentInChildren<Renderer>(true) == null) continue;

                roots.Add(child);
            }

            return roots.ToArray();
        }

        private string GetVisualRootSummary()
        {
            if (visualScaleRoots == null || visualScaleRoots.Length == 0) return "<none>";

            string summary = string.Empty;
            for (int i = 0; i < visualScaleRoots.Length; i++)
            {
                if (i > 0) summary += ", ";
                summary += visualScaleRoots[i] != null ? visualScaleRoots[i].name : "<null>";
            }

            return summary;
        }
    }
}
#endif
