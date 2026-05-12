#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections;
using System.Collections.Generic;
using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ignitives.MultiplayerEngine
{
    public class RogueGameplayHUDView : MonoBehaviour
    {
        [Serializable]
        private struct WeaponIconBinding
        {
            public string weaponId;
            public Sprite icon;
        }

        private sealed class HotbarWeaponSlot
        {
            public Image icon;
            public TMP_Text label;
            public GameObject selectedRoot;
            public GameObject highlightedRoot;
            public CanvasGroup itemGroup;
            public CanvasGroup hotkeyGroup;
        }

        private sealed class HotbarActiveAbilitySlot
        {
            public Image icon;
            public TMP_Text label;
            public TMP_Text hotkeyLabel;
            public Image hotkeyIcon;
            public GameObject selectedRoot;
            public GameObject highlightedRoot;
            public CanvasGroup itemGroup;
            public CanvasGroup hotkeyGroup;
        }

        private const float ActiveWeaponSlotAlpha = 1f;
        private const float InactiveWeaponSlotAlpha = 0.75f;
        private const float EmptyWeaponSlotAlpha = 0.45f;
        private const float CooldownActiveAbilitySlotAlpha = 0.65f;

        [Header("Hotbar")]
        [SerializeField] private TMP_Text healthText;
        [SerializeField] private TMP_Text weaponNameText;
        [SerializeField] private Image primaryWeaponIcon;
        [SerializeField] private TMP_Text currentAmmoText;
        [SerializeField] private TMP_Text reserveAmmoText;
        [SerializeField] private TMP_Text primarySlotAmmoText;

        [Header("Pickup Prompt")]
        [SerializeField] private CanvasGroup pickupPromptGroup;
        [SerializeField] private TMP_Text pickupActionText;
        [SerializeField] private TMP_Text pickupKeyText;
        [SerializeField] private Image pickupIcon;

        [Header("Players Remaining")]
        [SerializeField] private TMP_Text playersRemainingText;

        [Header("Kill Feed")]
        [SerializeField] private Transform killFeedRoot;
        [SerializeField] private GameObject killFeedItemTemplate;
        [SerializeField] private int maxKillFeedEntries = 5;
        [SerializeField] private float killFeedEntryLifetime = 10f;
        [SerializeField] private float killFeedFadeDuration = 0.65f;
        [SerializeField] private WeaponIconBinding[] killFeedWeaponIcons = Array.Empty<WeaponIconBinding>();
        [SerializeField] private Sprite fallbackKillFeedWeaponIcon;
        [SerializeField] private Vector2 killFeedWeaponIconSize = new Vector2(44f, 24f);

        [Header("Death Screen")]
        [SerializeField] private CanvasGroup deathScreenGroup;
        [SerializeField] private CanvasGroup combatHudGroup;
        [SerializeField] private TMP_Text deathKillerNameText;
        [SerializeField] private TMP_Text deathWeaponNameText;
        [SerializeField] private TMP_Text deathStatusText;
        [SerializeField] private TMP_Text deathSpectatingText;
        [SerializeField] private Image deathWeaponIcon;

        [Header("Head Start")]
        [SerializeField] private CanvasGroup headStartTimerGroup;
        [SerializeField] private TMP_Text headStartTimerText;

        [Header("Compass")]
        [SerializeField] private CanvasGroup compassGroup;
        [SerializeField] private RectTransform compassTape;
        [SerializeField] private TMP_Text compassHeadingText;
        [SerializeField] private TMP_Text[] compassDirectionTexts = Array.Empty<TMP_Text>();
        [SerializeField] private float compassPixelsPerDegree = 18.05f;

        [Header("Round Timer")]
        [SerializeField] private CanvasGroup gameTimerGroup;
        [SerializeField] private TMP_Text gameTimerText;

        [Header("Round Countdown")]
        [SerializeField] private CanvasGroup roundCountdownGroup;
        [SerializeField] private TMP_Text roundCountdownText;

        [Header("Announcements")]
        [SerializeField] private CanvasGroup announcementGroup;
        [SerializeField] private TMP_Text announcementTitleText;
        [SerializeField] private TMP_Text announcementSubtitleText;

        [Header("Scope")]
        [SerializeField] private CanvasGroup sniperScopeGroup;

        [Header("Settings")]
        [SerializeField] private CanvasGroup settingsMenuGroup;
        [SerializeField] private Button settingsResumeButton;

        private readonly Queue<GameObject> killFeedEntries = new Queue<GameObject>();
        private readonly HotbarWeaponSlot[] weaponSlots = { new HotbarWeaponSlot(), new HotbarWeaponSlot() };
        private readonly HotbarActiveAbilitySlot activeAbilitySlot = new HotbarActiveAbilitySlot();
        private Coroutine announcementRoutine;
        private static readonly string[] CompassDirections = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
        private static readonly float[] CompassAngles = { 0f, 45f, 90f, 135f, 180f, 225f, 270f, 315f };
        public bool IsSettingsMenuVisible => settingsMenuGroup != null && settingsMenuGroup.alpha > 0.5f;
        public bool IsDeathScreenVisible => deathScreenGroup != null && deathScreenGroup.alpha > 0.5f;
        public event Action SettingsResumeRequested;

        private void Awake()
        {
            BindWeaponSlots();
            BindActiveAbilitySlot();
            ClearWeaponSlots();
            ClearActiveAbilitySlot();
            HidePickupPrompt();
            HideHeadStartTimer();
            HideSettingsMenu();
            SetCanvasGroupVisible(announcementGroup, false);
            SetCanvasGroupVisible(sniperScopeGroup, false);
            SetCanvasGroupVisible(compassGroup, true);
            SetCanvasGroupVisible(gameTimerGroup, true);
            HideDeathScreen();
            HideRoundCountdown();

            if (killFeedItemTemplate != null)
            {
                killFeedItemTemplate.SetActive(false);
            }

            if (settingsResumeButton != null)
            {
                settingsResumeButton.onClick.AddListener(RequestSettingsResume);
            }
        }

        private void OnDestroy()
        {
            if (settingsResumeButton != null)
            {
                settingsResumeButton.onClick.RemoveListener(RequestSettingsResume);
            }
        }

        public void SetHealth(int current, int max)
        {
            if (healthText != null)
            {
                healthText.SetText("{0} / {1}", current, max);
            }
        }

        public void SetWeaponName(string weaponName)
        {
            if (weaponNameText != null)
            {
                weaponNameText.text = string.IsNullOrWhiteSpace(weaponName) ? "UNARMED" : weaponName;
            }
        }

        public void SetWeaponIcon(Sprite icon)
        {
            if (primaryWeaponIcon == null) return;

            primaryWeaponIcon.sprite = icon;
            primaryWeaponIcon.enabled = icon != null;
        }

        public void SetWeaponSlots(string slot1Name, Sprite slot1Icon, string slot2Name, Sprite slot2Icon, int activeSlotIndex)
        {
            SetWeaponSlot(0, slot1Name, slot1Icon, activeSlotIndex == 0);
            SetWeaponSlot(1, slot2Name, slot2Icon, activeSlotIndex == 1);
        }

        public void ClearWeaponSlots()
        {
            SetWeaponSlots(null, null, null, null, -1);
        }

        public void SetActiveAbilitySlot(string abilityName, float remainingCooldownSeconds)
        {
            bool hasAbility = !string.IsNullOrWhiteSpace(abilityName);
            bool isCoolingDown = hasAbility && remainingCooldownSeconds > 0.05f;

            if (activeAbilitySlot.label != null)
            {
                if (!hasAbility)
                {
                    activeAbilitySlot.label.text = "EMPTY";
                }
                else if (isCoolingDown)
                {
                    activeAbilitySlot.label.text = $"{abilityName.ToUpperInvariant()} {Mathf.CeilToInt(remainingCooldownSeconds)}s";
                }
                else
                {
                    activeAbilitySlot.label.text = abilityName.ToUpperInvariant();
                }
            }

            if (activeAbilitySlot.hotkeyLabel != null)
            {
                activeAbilitySlot.hotkeyLabel.gameObject.SetActive(true);
                activeAbilitySlot.hotkeyLabel.enabled = true;
                Color hotkeyColor = activeAbilitySlot.hotkeyLabel.color;
                hotkeyColor.a = 1f;
                activeAbilitySlot.hotkeyLabel.color = hotkeyColor;
                activeAbilitySlot.hotkeyLabel.text = "F";
            }

            if (activeAbilitySlot.hotkeyIcon != null)
            {
                activeAbilitySlot.hotkeyIcon.enabled = false;
                activeAbilitySlot.hotkeyIcon.gameObject.SetActive(false);
            }

            if (activeAbilitySlot.icon != null)
            {
                activeAbilitySlot.icon.enabled = false;
            }

            if (activeAbilitySlot.selectedRoot != null)
            {
                activeAbilitySlot.selectedRoot.SetActive(hasAbility && !isCoolingDown);
            }

            if (activeAbilitySlot.highlightedRoot != null)
            {
                activeAbilitySlot.highlightedRoot.SetActive(false);
            }

            float alpha = !hasAbility
                ? EmptyWeaponSlotAlpha
                : isCoolingDown ? CooldownActiveAbilitySlotAlpha : ActiveWeaponSlotAlpha;
            SetSlotCanvasGroupAlpha(activeAbilitySlot.itemGroup, alpha);
            SetSlotCanvasGroupAlpha(activeAbilitySlot.hotkeyGroup, alpha);
        }

        public void ClearActiveAbilitySlot()
        {
            SetActiveAbilitySlot(null, 0f);
        }

        private void BindWeaponSlots()
        {
            BindWeaponSlot(0, "HotBar_08/Bar/Item_00");
            BindWeaponSlot(1, "HotBar_08/Bar/Item_01");
        }

        private void BindWeaponSlot(int slotIndex, string rootPath)
        {
            if (slotIndex < 0 || slotIndex >= weaponSlots.Length) return;

            Transform root = transform.Find(rootPath);
            if (root == null) return;

            weaponSlots[slotIndex].icon = root.Find("Item/ICON")?.GetComponent<Image>();
            weaponSlots[slotIndex].label = root.Find("Item/Ammo_Count/Label_Ammo_Count")?.GetComponent<TMP_Text>();
            weaponSlots[slotIndex].selectedRoot = root.Find("Item/Selected")?.gameObject;
            weaponSlots[slotIndex].highlightedRoot = root.Find("Item/Highlighted")?.gameObject;
            weaponSlots[slotIndex].itemGroup = root.Find("Item")?.GetComponent<CanvasGroup>();
            weaponSlots[slotIndex].hotkeyGroup = root.Find("Input_Hotkey")?.GetComponent<CanvasGroup>();

            Button button = root.GetComponent<Button>();
            if (button != null)
            {
                button.interactable = false;
                button.transition = Selectable.Transition.None;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
            }

            Animator animator = root.GetComponent<Animator>();
            if (animator != null)
            {
                animator.enabled = false;
            }
        }

        private void BindActiveAbilitySlot()
        {
            Transform root = transform.Find("HotBar_08/Bar/Item_02");
            if (root == null) return;

            activeAbilitySlot.icon = root.Find("Item/ICON")?.GetComponent<Image>();
            activeAbilitySlot.label = root.Find("Item/Ammo_Count/Label_Ammo_Count")?.GetComponent<TMP_Text>();
            activeAbilitySlot.hotkeyLabel = root.Find("Input_Hotkey/Input")?.GetComponent<TMP_Text>();
            activeAbilitySlot.hotkeyIcon = root.Find("Input_Hotkey/Icon")?.GetComponent<Image>();
            activeAbilitySlot.selectedRoot = root.Find("Item/Selected")?.gameObject;
            activeAbilitySlot.highlightedRoot = root.Find("Item/Highlighted")?.gameObject;
            activeAbilitySlot.itemGroup = root.Find("Item")?.GetComponent<CanvasGroup>();
            activeAbilitySlot.hotkeyGroup = root.Find("Input_Hotkey")?.GetComponent<CanvasGroup>();

            Button button = root.GetComponent<Button>();
            if (button != null)
            {
                button.interactable = false;
                button.transition = Selectable.Transition.None;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
            }

            Animator animator = root.GetComponent<Animator>();
            if (animator != null)
            {
                animator.enabled = false;
            }
        }

        private void SetWeaponSlot(int slotIndex, string weaponName, Sprite icon, bool isActive)
        {
            if (slotIndex < 0 || slotIndex >= weaponSlots.Length) return;

            HotbarWeaponSlot slot = weaponSlots[slotIndex];
            bool hasWeapon = !string.IsNullOrWhiteSpace(weaponName) || icon != null;

            if (slot.label != null)
            {
                slot.label.text = hasWeapon ? GetHotbarWeaponLabel(weaponName) : "EMPTY";
            }

            if (slot.icon != null)
            {
                slot.icon.sprite = icon;
                slot.icon.enabled = icon != null;
            }

            if (slot.selectedRoot != null)
            {
                slot.selectedRoot.SetActive(hasWeapon && isActive);
            }

            if (slot.highlightedRoot != null)
            {
                slot.highlightedRoot.SetActive(false);
            }

            float alpha = !hasWeapon
                ? EmptyWeaponSlotAlpha
                : isActive ? ActiveWeaponSlotAlpha : InactiveWeaponSlotAlpha;
            SetSlotCanvasGroupAlpha(slot.itemGroup, alpha);
            SetSlotCanvasGroupAlpha(slot.hotkeyGroup, alpha);
        }

        private static void SetSlotCanvasGroupAlpha(CanvasGroup canvasGroup, float alpha)
        {
            if (canvasGroup == null) return;

            canvasGroup.alpha = alpha;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        private static string GetHotbarWeaponLabel(string weaponName)
        {
            if (string.IsNullOrWhiteSpace(weaponName)) return "ITEM";

            return weaponName.ToUpperInvariant();
        }

        public void SetAmmo(int current, int reserve)
        {
            if (currentAmmoText != null)
            {
                currentAmmoText.SetText("{0}", current);
            }

            if (reserveAmmoText != null)
            {
                reserveAmmoText.SetText("{0}", reserve);
            }
        }

        public void ShowPickupPrompt(string weaponName, Sprite icon = null, string keyText = "E")
        {
            SetCanvasGroupVisible(pickupPromptGroup, true);

            if (pickupActionText != null)
            {
                pickupActionText.text = string.IsNullOrWhiteSpace(weaponName) ? "Pick Up" : $"Pick Up {weaponName}";
            }

            if (pickupKeyText != null)
            {
                pickupKeyText.text = string.IsNullOrWhiteSpace(keyText) ? "E" : keyText.ToUpperInvariant();
            }

            if (pickupIcon != null)
            {
                pickupIcon.sprite = icon;
                pickupIcon.enabled = icon != null;
            }
        }

        public void HidePickupPrompt()
        {
            SetCanvasGroupVisible(pickupPromptGroup, false);
        }

        public void SetPlayersRemaining(int count)
        {
            if (playersRemainingText != null)
            {
                playersRemainingText.SetText("{0}", Mathf.Max(0, count));
            }
        }

        public void AddKillFeedEntry(string killerName, string victimName, string weaponId = "", string weaponDisplayName = "")
        {
            if (killFeedRoot == null || killFeedItemTemplate == null) return;

            GameObject entry = Instantiate(killFeedItemTemplate, killFeedRoot);
            entry.SetActive(true);

            TMP_Text[] labels = entry.GetComponentsInChildren<TMP_Text>(true);
            if (labels.Length >= 2)
            {
                labels[0].text = string.IsNullOrWhiteSpace(killerName) ? "Player" : killerName;
                labels[1].text = string.IsNullOrWhiteSpace(victimName) ? "Player" : victimName;
            }
            else if (labels.Length == 1)
            {
                labels[0].text = $"{killerName} eliminated {victimName}";
            }

            BindKillFeedWeapon(entry, weaponId, weaponDisplayName);

            CanvasGroup entryCanvasGroup = entry.GetComponent<CanvasGroup>();
            if (entryCanvasGroup == null)
            {
                entryCanvasGroup = entry.AddComponent<CanvasGroup>();
            }

            entryCanvasGroup.alpha = 1f;

            PruneNullKillFeedEntries();
            killFeedEntries.Enqueue(entry);
            while (killFeedEntries.Count > maxKillFeedEntries)
            {
                GameObject oldEntry = killFeedEntries.Dequeue();
                if (oldEntry != null)
                {
                    Destroy(oldEntry);
                }
            }

            StartCoroutine(FadeAndDestroyKillFeedEntry(entry, entryCanvasGroup));
        }

        public void SetHeadStartTimer(int secondsRemaining)
        {
            if (headStartTimerText != null)
            {
                headStartTimerText.SetText("HEAD START {0}s", Mathf.Max(0, secondsRemaining));
            }

            SetCanvasGroupVisible(headStartTimerGroup, true);
        }

        public void ShowHeadStartRooted()
        {
            if (headStartTimerText != null)
            {
                headStartTimerText.text = "ROOTED";
            }

            SetCanvasGroupVisible(headStartTimerGroup, true);
        }

        public void HideHeadStartTimer()
        {
            SetCanvasGroupVisible(headStartTimerGroup, false);
        }

        public void SetCompassHeading(float yawDegrees)
        {
            float normalizedYaw = Mathf.Repeat(yawDegrees, 360f);
            if (compassTape != null)
            {
                compassTape.anchoredPosition = new Vector2(-normalizedYaw * compassPixelsPerDegree, compassTape.anchoredPosition.y);
            }

            if (compassHeadingText != null)
            {
                compassHeadingText.SetText("{0:000}", Mathf.RoundToInt(normalizedYaw));
            }

            if (compassDirectionTexts != null && compassDirectionTexts.Length > 0)
            {
                for (int i = 0; i < compassDirectionTexts.Length; i++)
                {
                    TMP_Text label = compassDirectionTexts[i];
                    if (label == null) continue;

                    int directionIndex = i % CompassDirections.Length;
                    string directionText = CompassDirections[directionIndex];
                    if (label.text != directionText)
                    {
                        label.text = directionText;
                    }
                    float delta = Mathf.DeltaAngle(normalizedYaw, CompassAngles[directionIndex]);
                    RectTransform labelRect = label.rectTransform;
                    labelRect.anchoredPosition = new Vector2(delta * compassPixelsPerDegree, labelRect.anchoredPosition.y);
                    float absoluteDelta = Mathf.Abs(delta);
                    label.alpha = Mathf.InverseLerp(135f, 15f, absoluteDelta);
                    label.fontStyle = absoluteDelta <= 18f ? FontStyles.Bold : FontStyles.Normal;
                }
            }
        }

        public void SetGameTimer(float seconds)
        {
            if (gameTimerText == null) return;

            int totalSeconds = Mathf.Max(0, Mathf.FloorToInt(seconds));
            int minutes = totalSeconds / 60;
            int remainingSeconds = totalSeconds % 60;
            gameTimerText.SetText("{0:00}:{1:00}", minutes, remainingSeconds);
        }

        public void ShowMatchAnnouncement(string title, string subtitle, float duration)
        {
            if (announcementGroup == null) return;

            if (announcementRoutine != null)
            {
                StopCoroutine(announcementRoutine);
                announcementRoutine = null;
            }

            if (announcementTitleText != null)
            {
                announcementTitleText.text = string.IsNullOrWhiteSpace(title) ? string.Empty : title.ToUpperInvariant();
            }

            if (announcementSubtitleText != null)
            {
                announcementSubtitleText.text = string.IsNullOrWhiteSpace(subtitle) ? string.Empty : subtitle;
                announcementSubtitleText.gameObject.SetActive(!string.IsNullOrWhiteSpace(subtitle));
            }

            SetCanvasGroupVisible(announcementGroup, true);
            announcementGroup.transform.SetAsLastSibling();

            if (duration > 0f)
            {
                announcementRoutine = StartCoroutine(HideAnnouncementAfter(duration));
            }
        }

        public void ShowRoundStartAnnouncement()
        {
            ShowMatchAnnouncement("Round Start", "Fight to be the last one standing", 2f);
        }

        public void ShowRoundWonAnnouncement()
        {
            ShowMatchAnnouncement("Round Won", string.Empty, 2.5f);
        }

        public void ShowRoundLostAnnouncement()
        {
            ShowMatchAnnouncement("Round Lost", "Choose an upgrade", 5f);
        }

        public void ShowTimeUpAnnouncement()
        {
            ShowMatchAnnouncement("Time Up", string.Empty, 2.5f);
        }

        public void ShowRoundCountdown(int seconds)
        {
            if (roundCountdownText != null)
            {
                roundCountdownText.SetText("Next round starts in {0}", Mathf.Max(0, seconds));
            }

            SetCanvasGroupVisible(roundCountdownGroup, true);
            if (roundCountdownGroup != null)
            {
                roundCountdownGroup.transform.SetAsLastSibling();
            }
        }

        public void HideRoundCountdown()
        {
            SetCanvasGroupVisible(roundCountdownGroup, false);
        }

        public void ShowDeathScreen(string killerName, string weaponId, string weaponDisplayName, string spectatingName)
        {
            SetCanvasGroupVisible(deathScreenGroup, true);
            SetCanvasGroupVisible(combatHudGroup, false);
            HidePickupPrompt();
            SetSniperScopeVisible(false);

            if (deathScreenGroup != null)
            {
                deathScreenGroup.transform.SetAsLastSibling();
            }

            if (deathKillerNameText != null)
            {
                deathKillerNameText.text = string.IsNullOrWhiteSpace(killerName) ? "Environment" : killerName;
            }

            if (deathWeaponNameText != null)
            {
                deathWeaponNameText.text = GetDeathCauseLabel(weaponId, weaponDisplayName);
            }

            if (deathStatusText != null)
            {
                deathStatusText.text = string.Empty;
            }

            SetDeathSpectatingTarget(spectatingName);

            if (deathWeaponIcon != null)
            {
                Sprite icon = ResolveKillFeedWeaponIcon(weaponId);
                deathWeaponIcon.sprite = icon;
                deathWeaponIcon.enabled = icon != null;
                deathWeaponIcon.color = Color.white;
                deathWeaponIcon.preserveAspect = true;
            }
        }

        public void SetDeathWaitingForRoundState()
        {
            if (deathStatusText != null)
            {
                deathStatusText.text = string.Empty;
            }

            if (deathSpectatingText != null
                && (string.IsNullOrWhiteSpace(deathSpectatingText.text)
                    || string.Equals(deathSpectatingText.text, "No spectate target", StringComparison.OrdinalIgnoreCase)))
            {
                deathSpectatingText.text = "Waiting for round to end";
            }
        }

        public void SetDeathSpectatingTarget(string spectatingName)
        {
            if (deathSpectatingText == null) return;

            deathSpectatingText.text = string.IsNullOrWhiteSpace(spectatingName)
                ? "No spectate target"
                : $"Spectating: {spectatingName}";
        }

        public void HideDeathScreen()
        {
            SetCanvasGroupVisible(deathScreenGroup, false);
            SetCanvasGroupVisible(combatHudGroup, true);
        }

        public void SetDeathScreenSuppressed(bool suppressed)
        {
            SetCanvasGroupVisible(deathScreenGroup, !suppressed);
            SetCanvasGroupVisible(combatHudGroup, false);

            if (!suppressed && deathScreenGroup != null)
            {
                deathScreenGroup.transform.SetAsLastSibling();
            }
        }

        public void HideMatchAnnouncement()
        {
            if (announcementRoutine != null)
            {
                StopCoroutine(announcementRoutine);
                announcementRoutine = null;
            }

            SetCanvasGroupVisible(announcementGroup, false);
        }

        public void SetSniperScopeVisible(bool visible)
        {
            SetCanvasGroupVisible(sniperScopeGroup, visible);
            if (visible && sniperScopeGroup != null)
            {
                sniperScopeGroup.transform.SetAsLastSibling();
            }
        }

        public void ShowSettingsMenu()
        {
            SetCanvasGroupVisible(settingsMenuGroup, true);
            if (settingsMenuGroup != null)
            {
                settingsMenuGroup.transform.SetAsLastSibling();
            }
        }

        public void HideSettingsMenu()
        {
            SetCanvasGroupVisible(settingsMenuGroup, false);
        }

        public void ToggleSettingsMenu()
        {
            if (IsSettingsMenuVisible)
            {
                HideSettingsMenu();
            }
            else
            {
                ShowSettingsMenu();
            }
        }

        private void RequestSettingsResume()
        {
            SettingsResumeRequested?.Invoke();
        }

        private IEnumerator HideAnnouncementAfter(float duration)
        {
            yield return new WaitForSeconds(duration);
            SetCanvasGroupVisible(announcementGroup, false);
            announcementRoutine = null;
        }

        private void BindKillFeedWeapon(GameObject entry, string weaponId, string weaponDisplayName)
        {
            Transform iconTransform = entry.transform.Find("Content/ICON");
            Image iconImage = iconTransform != null ? iconTransform.GetComponent<Image>() : null;
            TMP_Text weaponLabel = iconTransform != null ? iconTransform.GetComponentInChildren<TMP_Text>(true) : null;
            if (weaponLabel != null)
            {
                weaponLabel.gameObject.SetActive(false);
            }

            Sprite weaponIcon = ResolveKillFeedWeaponIcon(weaponId);
            if (iconImage != null)
            {
                iconImage.sprite = weaponIcon;
                iconImage.enabled = weaponIcon != null;
                iconImage.color = Color.white;
                iconImage.preserveAspect = true;
                RectTransform iconRect = iconImage.rectTransform;
                iconRect.sizeDelta = killFeedWeaponIconSize;
            }

            if (iconTransform == null || weaponIcon != null) return;

            if (weaponLabel == null)
            {
                GameObject labelObject = new GameObject("WeaponLabel", typeof(RectTransform), typeof(TextMeshProUGUI));
                labelObject.transform.SetParent(iconTransform, false);
                RectTransform labelRect = labelObject.GetComponent<RectTransform>();
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = Vector2.zero;
                labelRect.offsetMax = Vector2.zero;

                weaponLabel = labelObject.GetComponent<TMP_Text>();
                weaponLabel.alignment = TextAlignmentOptions.Center;
                weaponLabel.fontSize = 18f;
                weaponLabel.enableAutoSizing = true;
                weaponLabel.fontSizeMin = 12f;
                weaponLabel.fontSizeMax = 20f;
                weaponLabel.color = Color.white;
                weaponLabel.raycastTarget = false;
            }

            weaponLabel.text = string.IsNullOrWhiteSpace(weaponDisplayName) ? "-" : "-";
            weaponLabel.gameObject.SetActive(true);
        }

        private Sprite ResolveKillFeedWeaponIcon(string weaponId)
        {
            if (!string.IsNullOrWhiteSpace(weaponId) && killFeedWeaponIcons != null)
            {
                for (int i = 0; i < killFeedWeaponIcons.Length; i++)
                {
                    if (string.Equals(killFeedWeaponIcons[i].weaponId, weaponId, StringComparison.OrdinalIgnoreCase)
                        && killFeedWeaponIcons[i].icon != null)
                    {
                        return killFeedWeaponIcons[i].icon;
                    }
                }
            }

            return fallbackKillFeedWeaponIcon;
        }

        private static string GetDeathCauseLabel(string weaponId, string weaponDisplayName)
        {
            if (!string.IsNullOrWhiteSpace(weaponDisplayName)) return weaponDisplayName;
            if (!string.IsNullOrWhiteSpace(weaponId)) return weaponId;

            return "Unknown";
        }

        private IEnumerator FadeAndDestroyKillFeedEntry(GameObject entry, CanvasGroup canvasGroup)
        {
            yield return new WaitForSeconds(Mathf.Max(0f, killFeedEntryLifetime));

            if (entry == null)
            {
                yield break;
            }

            float fadeDuration = Mathf.Max(0.01f, killFeedFadeDuration);
            float elapsed = 0f;
            while (elapsed < fadeDuration)
            {
                if (entry == null || canvasGroup == null)
                {
                    yield break;
                }

                elapsed += Time.deltaTime;
                canvasGroup.alpha = Mathf.Lerp(1f, 0f, elapsed / fadeDuration);
                yield return null;
            }

            RemoveKillFeedEntry(entry);
            if (entry != null)
            {
                Destroy(entry);
            }
        }

        private void PruneNullKillFeedEntries()
        {
            int count = killFeedEntries.Count;
            for (int i = 0; i < count; i++)
            {
                GameObject entry = killFeedEntries.Dequeue();
                if (entry != null)
                {
                    killFeedEntries.Enqueue(entry);
                }
            }
        }

        private void RemoveKillFeedEntry(GameObject entryToRemove)
        {
            int count = killFeedEntries.Count;
            for (int i = 0; i < count; i++)
            {
                GameObject entry = killFeedEntries.Dequeue();
                if (entry != null && entry != entryToRemove)
                {
                    killFeedEntries.Enqueue(entry);
                }
            }
        }

        private static void SetCanvasGroupVisible(CanvasGroup canvasGroup, bool visible)
        {
            if (canvasGroup == null) return;

            canvasGroup.alpha = visible ? 1f : 0f;
            canvasGroup.interactable = visible;
            canvasGroup.blocksRaycasts = visible;
        }
    }
}
#endif
