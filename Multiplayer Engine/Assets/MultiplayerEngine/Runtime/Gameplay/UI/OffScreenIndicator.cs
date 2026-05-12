#if UNITY_SERVICES || STEAM_SERVICES
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ignitives.MultiplayerEngine
{
    /// <summary>
    /// Individual off-screen indicator UI element.
    /// Shows at screen edge pointing toward an off-screen player.
    /// </summary>
    public class OffScreenIndicator : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private Image arrowIcon;
        [SerializeField] private Image playerIcon;
        [SerializeField] private TMP_Text distanceText;

        [Header("Settings")]
        [SerializeField] private float edgePadding = 50f;

        private RectTransform rectTransform;
        private Canvas parentCanvas;
        private RectTransform canvasRectTransform;
        private Transform targetPlayer;
        private Camera mainCamera;
        private bool isInitialized = false;

        private void Awake()
        {
            rectTransform = GetComponent<RectTransform>();
        }

        /// <summary>
        /// Initialize the indicator with target player and canvas reference.
        /// </summary>
        public void Initialize(Transform target, Canvas canvas)
        {
            targetPlayer = target;
            parentCanvas = canvas;
            canvasRectTransform = canvas.GetComponent<RectTransform>();
            mainCamera = Camera.main;
            isInitialized = mainCamera != null && targetPlayer != null;
        }

        /// <summary>
        /// Set the player icon sprite (optional, for colored indicators).
        /// </summary>
        public void SetPlayerIcon(Sprite icon)
        {
            if (playerIcon != null && icon != null)
            {
                playerIcon.sprite = icon;
                playerIcon.enabled = true;
            }
        }

        /// <summary>
        /// Set the indicator color.
        /// </summary>
        public void SetColor(Color color)
        {
            if (arrowIcon != null)
                arrowIcon.color = color;
            if (playerIcon != null)
                playerIcon.color = color;
        }

        private void LateUpdate()
        {
            if (!isInitialized || targetPlayer == null)
            {
                gameObject.SetActive(false);
                return;
            }

            UpdateIndicator();
        }

        /// <summary>
        /// Update indicator position and visibility.
        /// </summary>
        private void UpdateIndicator()
        {
            Vector3 screenPos = mainCamera.WorldToScreenPoint(targetPlayer.position);
            
            // Check if player is behind the camera
            bool isBehind = screenPos.z < 0;
            if (isBehind)
            {
                // Flip coordinates when behind camera
                screenPos.x = Screen.width - screenPos.x;
                screenPos.y = Screen.height - screenPos.y;
            }

            // Check if on screen
            bool isOnScreen = !isBehind && 
                              screenPos.x > edgePadding && screenPos.x < Screen.width - edgePadding &&
                              screenPos.y > edgePadding && screenPos.y < Screen.height - edgePadding;

            if (isOnScreen)
            {
                gameObject.SetActive(false);
                return;
            }

            gameObject.SetActive(true);

            // Get screen center
            Vector2 screenCenter = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector2 direction = ((Vector2)screenPos - screenCenter).normalized;

            // Calculate position at screen edge
            Vector2 edgePos = GetEdgePosition(screenCenter, direction);
            
            // Convert to canvas space
            RectTransformUtility.ScreenPointToLocalPointInRectangle(
                canvasRectTransform, edgePos, null, out Vector2 localPoint);
            rectTransform.anchoredPosition = localPoint;

            // Rotate arrow to point toward player
            float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            rectTransform.rotation = Quaternion.Euler(0, 0, angle - 90f);

            // Update distance text
            if (distanceText != null)
            {
                float distance = Vector3.Distance(mainCamera.transform.position, targetPlayer.position);
                distanceText.text = $"{Mathf.RoundToInt(distance)}m";
                // Keep text upright
                distanceText.rectTransform.rotation = Quaternion.identity;
            }
        }

        /// <summary>
        /// Calculate position at screen edge along direction from center.
        /// </summary>
        private Vector2 GetEdgePosition(Vector2 center, Vector2 direction)
        {
            float halfWidth = (Screen.width * 0.5f) - edgePadding;
            float halfHeight = (Screen.height * 0.5f) - edgePadding;

            // Calculate intersection with screen edge
            float tHorizontal = direction.x != 0 ? halfWidth / Mathf.Abs(direction.x) : float.MaxValue;
            float tVertical = direction.y != 0 ? halfHeight / Mathf.Abs(direction.y) : float.MaxValue;
            float t = Mathf.Min(tHorizontal, tVertical);

            return center + direction * t;
        }

        /// <summary>
        /// Check if the target player is still valid.
        /// </summary>
        public bool HasValidTarget()
        {
            return targetPlayer != null;
        }

        /// <summary>
        /// Get the target player transform.
        /// </summary>
        public Transform GetTarget()
        {
            return targetPlayer;
        }
    }
}
#endif
