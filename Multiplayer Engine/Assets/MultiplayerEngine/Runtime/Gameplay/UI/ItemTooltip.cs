#if UNITY_SERVICES || STEAM_SERVICES
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ignitives.MultiplayerEngine
{
    /// <summary>
    /// Simple screen-space tooltip showing item info.
    /// Shows: Item Image, (E) Interact, Name, Description
    /// </summary>
    public class ItemTooltip : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private Image itemImage;
        [SerializeField] private TMP_Text interactKeyText;
        [SerializeField] private TMP_Text itemNameText;
        [SerializeField] private TMP_Text descriptionText;
        [SerializeField] private CanvasGroup canvasGroup;

        [Header("Settings")]
        [SerializeField] private string defaultInteractKey = "(E) Interact";
        [SerializeField] private float fadeSpeed = 10f;

        private bool isShowing = false;
        private float targetAlpha = 0f;

        private void Awake()
        {
            if (canvasGroup == null)
                canvasGroup = GetComponent<CanvasGroup>();
            if (canvasGroup == null)
                canvasGroup = gameObject.AddComponent<CanvasGroup>();

            canvasGroup.alpha = 0f;
        }

        /// <summary>
        /// Show the tooltip with item data.
        /// </summary>
        public void Show(string itemName, string description, Sprite itemIcon = null, string interactKey = null)
        {
            if (itemNameText != null)
                itemNameText.text = itemName;

            if (descriptionText != null)
            {
                descriptionText.text = description;
                descriptionText.gameObject.SetActive(!string.IsNullOrEmpty(description));
            }

            if (interactKeyText != null)
                interactKeyText.text = interactKey ?? defaultInteractKey;

            if (itemImage != null)
            {
                if (itemIcon != null)
                {
                    itemImage.sprite = itemIcon;
                    itemImage.gameObject.SetActive(true);
                }
                else
                {
                    itemImage.gameObject.SetActive(false);
                }
            }

            isShowing = true;
            targetAlpha = 1f;
            gameObject.SetActive(true);
        }

        /// <summary>
        /// Hide the tooltip.
        /// </summary>
        public void Hide()
        {
            isShowing = false;
            targetAlpha = 0f;
        }

        private void LateUpdate()
        {
            // Smooth fade
            if (canvasGroup.alpha != targetAlpha)
            {
                canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, fadeSpeed * Time.deltaTime);

                if (canvasGroup.alpha <= 0.01f && !isShowing)
                {
                    gameObject.SetActive(false);
                }
            }
        }
    }
}
#endif
