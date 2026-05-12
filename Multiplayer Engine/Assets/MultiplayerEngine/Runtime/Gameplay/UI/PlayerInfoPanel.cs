#if UNITY_SERVICES || STEAM_SERVICES
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ignitives.MultiplayerEngine
{
    /// <summary>
    /// Local player HUD showing own health, name, and equipped weapon.
    /// Always visible for the local player.
    /// </summary>
    public class PlayerInfoPanel : MonoBehaviour
    {
        [Header("Player Info")]
        [SerializeField] private TMP_Text playerNameText;
        [SerializeField] private Image playerIcon;

        [Header("Health Bar (Image Fill)")]
        [SerializeField] private Image healthBarFill;
        [SerializeField] private TMP_Text healthText;

        [Header("Weapon Display")]
        [SerializeField] private Image weaponIcon;
        [SerializeField] private TMP_Text weaponNameText;
        [SerializeField] private TMP_Text ammoText;
        [SerializeField] private RectTransform reloadSpinner;
        [SerializeField] private float reloadSpinnerSpeed = 360f;

        [Header("Settings")]
        [SerializeField] private CanvasGroup canvasGroup;

        private HealthManager localHealthManager;
        private bool isInitialized = false;

        private void Awake()
        {
            if (canvasGroup == null)
                canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null)
                canvasGroup = gameObject.AddComponent<CanvasGroup>();

            SetReloading(false);
        }

        /// <summary>
        /// Initialize with local player's data.
        /// </summary>
        public void Initialize(string playerName, HealthManager healthManager, Sprite playerIconSprite = null)
        {
            localHealthManager = healthManager;

            if (playerNameText != null)
                playerNameText.text = playerName;

            if (playerIcon != null)
            {
                if (playerIconSprite != null)
                {
                    playerIcon.sprite = playerIconSprite;
                    playerIcon.gameObject.SetActive(true);
                }
                else
                {
                    playerIcon.gameObject.SetActive(false);
                }
            }

            // Initialize health
            if (healthManager != null)
            {
                UpdateHealthDisplay(healthManager.Health.Value, healthManager.MaxHealth);
            }

            // Clear weapon display initially (no weapon equipped at start)
            ClearWeapon();

            isInitialized = true;
            gameObject.SetActive(true);
            canvasGroup.alpha = 1f;
        }

        /// <summary>
        /// Set the equipped weapon display.
        /// </summary>
        public void SetWeapon(string weaponName, Sprite weaponIconSprite = null)
        {
            if (weaponNameText != null)
                weaponNameText.text = weaponName;

            if (weaponIcon != null)
            {
                if (weaponIconSprite != null)
                {
                    weaponIcon.sprite = weaponIconSprite;
                    weaponIcon.gameObject.SetActive(true);
                }
                else
                {
                    weaponIcon.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// Clear weapon display - shows N/A.
        /// </summary>
        public void ClearWeapon()
        {
            if (weaponNameText != null)
                weaponNameText.text = "N/A";

            if (weaponIcon != null)
                weaponIcon.gameObject.SetActive(false);

            SetAmmo(0, 0);
            SetReloading(false);
        }

        public void SetAmmo(int currentAmmo, int reserveAmmo)
        {
            if (ammoText != null)
                ammoText.SetText("{0} / {1}", currentAmmo, reserveAmmo);
        }

        public void SetReloading(bool isReloading)
        {
            if (reloadSpinner != null)
                reloadSpinner.gameObject.SetActive(isReloading);
        }

        private void LateUpdate()
        {
            // Update health continuously
            if (isInitialized && localHealthManager != null)
            {
                UpdateHealthDisplay(localHealthManager.Health.Value, localHealthManager.MaxHealth);
            }

            if (reloadSpinner != null && reloadSpinner.gameObject.activeSelf)
                reloadSpinner.Rotate(0f, 0f, -reloadSpinnerSpeed * Time.deltaTime);
        }

        private void UpdateHealthDisplay(int currentHealth, int maxHealth)
        {
            // Image fill (0-1 range)
            if (healthBarFill != null)
            {
                healthBarFill.fillAmount = maxHealth > 0 ? (float)currentHealth / maxHealth : 0f;
            }

            if (healthText != null)
                healthText.text = $"{currentHealth} / {maxHealth}";
        }
    }
}
#endif
