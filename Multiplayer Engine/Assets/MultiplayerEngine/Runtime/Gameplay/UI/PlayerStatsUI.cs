#if UNITY_SERVICES || STEAM_SERVICES
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ignitives.MultiplayerEngine
{
    /// <summary>
    /// Displays player stats UI (name, health) and faces the camera.
    /// Fades out based on distance for other players (Grounded-style).
    /// </summary>
    public class PlayerStatsUI : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private TMP_Text playerName;
        [SerializeField] private Slider healthBar;
        [SerializeField] private CanvasGroup canvasGroup;

        [Header("Distance Fade Settings")]
        [Tooltip("Distance at which fade begins (full visibility before this)")]
        [SerializeField] private float fadeStartDistance = 30f;
        [Tooltip("Distance at which fully faded out (invisible after this)")]
        [SerializeField] private float fadeEndDistance = 50f;

        private Transform cameraTransform;
        private bool isLocalPlayer = false;

        private void Start()
        {
            if (Camera.main != null)
                cameraTransform = Camera.main.transform;

            // Auto-get CanvasGroup if not assigned
            if (canvasGroup == null)
                canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null)
                canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }

        private void LateUpdate()
        {
            if (cameraTransform == null) return;

            // Billboard: face the camera
            transform.rotation = Quaternion.LookRotation(transform.position - cameraTransform.position);

            // Apply distance-based fade (skip for local player)
            if (!isLocalPlayer && canvasGroup != null)
            {
                float distance = Vector3.Distance(transform.position, cameraTransform.position);
                float alpha = Mathf.InverseLerp(fadeEndDistance, fadeStartDistance, distance);
                canvasGroup.alpha = alpha;
            }
        }

        /// <summary>
        /// Sets whether this is the local player (local player's UI doesn't fade).
        /// </summary>
        public void SetIsLocalPlayer(bool isLocal)
        {
            isLocalPlayer = isLocal;
            if (canvasGroup != null)
            {
                // Hide UI for local player, show for others (LateUpdate will handle distance fading for others)
                canvasGroup.alpha = isLocal ? 0f : 1f;
            }
        }

        public void SetPlayerName(string name)
        {
            playerName.text = name;
        }

        /// <summary>
        /// Get the current player name.
        /// </summary>
        public string GetPlayerName()
        {
            return playerName != null ? playerName.text : "";
        }

        /// <summary>
        /// Sets the health value (0-100 range by default).
        /// </summary>
        public void SetHealth(float healthValue)
        {
            if (healthBar != null)
            {
                healthBar.value = Mathf.Clamp(healthValue, healthBar.minValue, healthBar.maxValue);
                SetHealthFillVisible(healthBar.value > healthBar.minValue);
            }
        }

        /// <summary>
        /// Initialize the health bar with min, max, and current values.
        /// </summary>
        public void InitializeHealthBar(float minValue, float maxValue, float currentValue)
        {
            if (healthBar != null)
            {
                healthBar.minValue = minValue;
                healthBar.maxValue = maxValue;
                healthBar.value = currentValue;
                SetHealthFillVisible(healthBar.value > healthBar.minValue);
            }
        }

        /// <summary>
        /// Sets the health bar min and max values.
        /// </summary>
        public void SetHealthBarRange(float minValue, float maxValue)
        {
            if (healthBar != null)
            {
                healthBar.minValue = minValue;
                healthBar.maxValue = maxValue;
                SetHealthFillVisible(healthBar.value > healthBar.minValue);
            }
        }

        private void SetHealthFillVisible(bool visible)
        {
            if (healthBar == null || healthBar.fillRect == null) return;

            healthBar.fillRect.gameObject.SetActive(visible);
        }
    }
}
#endif

