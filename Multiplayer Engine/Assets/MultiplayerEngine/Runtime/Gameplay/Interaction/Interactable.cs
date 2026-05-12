#if UNITY_SERVICES || STEAM_SERVICES
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Events;

namespace Ignitives.MultiplayerEngine
{
    public class Interactable : NetworkBehaviour
    {
        [Header("Item Info")]
        [Tooltip("Icon shown in tooltip")]
        [SerializeField] private Sprite itemIcon;
        [Tooltip("Display name shown in tooltip")]
        [SerializeField] private string itemName = "Item";
        [Tooltip("Description shown in tooltip")]
        [SerializeField, TextArea(2, 4)] private string itemDescription = "";
        [Tooltip("Custom interaction prompt (leave empty for default)")]
        [SerializeField] private string interactPrompt = "";

        [Header("Events")]
        public UnityEvent OnInteract;

        /// <summary>
        /// Icon sprite for this item.
        /// </summary>
        public Sprite ItemIcon => itemIcon;

        /// <summary>
        /// Display name for this item.
        /// </summary>
        public string ItemName => itemName;

        /// <summary>
        /// Description text for this item.
        /// </summary>
        public string ItemDescription => itemDescription;

        /// <summary>
        /// Custom interaction prompt (null uses default).
        /// </summary>
        public string InteractPrompt => string.IsNullOrEmpty(interactPrompt) ? null : interactPrompt;

        public virtual void Interact()
        {
            OnInteract?.Invoke();
        }

        public virtual void ShowUI()
        {
            // Show tooltip via GameplayUIManager
            if (GameplayUIManager.Instance != null)
            {
                GameplayUIManager.Instance.ShowItemTooltip(this);
            }
        }

        public virtual void HideUI()
        {
            // Hide tooltip via GameplayUIManager
            if (GameplayUIManager.Instance != null)
            {
                GameplayUIManager.Instance.HideItemTooltip();
            }
        }
    }
}
#endif

