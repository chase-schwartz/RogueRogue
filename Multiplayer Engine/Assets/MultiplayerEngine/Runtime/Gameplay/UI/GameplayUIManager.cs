#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections.Generic;
using System.Text;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using UnityEngine.UI;

namespace Ignitives.MultiplayerEngine
{
    /// <summary>
    /// Centralized manager for all gameplay UI elements.
    /// Handles off-screen player indicators, item tooltips, and more.
    /// </summary>
    public class GameplayUIManager : MonoBehaviour
    {
        public static GameplayUIManager Instance { get; private set; }

        [Header("Canvas References")]
        [Tooltip("Canvas for screen-space UI (indicators, tooltips)")]
        [SerializeField] private Canvas screenCanvas;

        [Header("Off-Screen Indicators")]
        [SerializeField] private OffScreenIndicator indicatorPrefab;
        [SerializeField]
        private Color[] playerColors = new Color[]
        {
            new Color(0.2f, 0.8f, 0.2f), // Green
            new Color(0.2f, 0.6f, 1.0f), // Blue
            new Color(1.0f, 0.8f, 0.2f), // Yellow
            new Color(1.0f, 0.4f, 0.4f), // Red
        };

        [Header("Scene UI References")]
        [Tooltip("Item tooltip UI (placed in scene, not prefab)")]
        [SerializeField] private ItemTooltip itemTooltip;
        [Tooltip("Player info panel UI (placed in scene, not prefab)")]
        [SerializeField] private PlayerInfoPanel playerInfoPanel;
        [Tooltip("First-pass Synty/RogueRogue gameplay HUD. Existing UI is used as fallback when this is not assigned.")]
        [SerializeField] private RogueGameplayHUDView rogueHud;
        [Tooltip("Synty-style loser upgrade selection view. Runtime-created panel is used as fallback when this is not assigned.")]
        [SerializeField] private RogueUpgradeSelectionView rogueUpgradeSelectionView;
        [SerializeField] private bool logUpgradeSelectionDiagnostics = true;

        // Runtime state
        private Dictionary<ulong, OffScreenIndicator> playerIndicators = new Dictionary<ulong, OffScreenIndicator>();
        private Dictionary<ulong, PlayerController> trackedPlayers = new Dictionary<ulong, PlayerController>();
        private NetworkManager networkManager;
        private Interactable currentTooltipTarget;
        private HealthManager currentPlayerInfoTarget;
        private GameObject roundResultPanel;
        private TextMeshProUGUI roundResultText;
        private TextMeshProUGUI roundCountdownText;
        private GameObject upgradeSelectionPanel;
        private Button firstUpgradeButton;
        private RectTransform upgradeSelectionOptionsRoot;
        private SpawnManager activeUpgradeSpawnManager;
        private GameObject adminUpgradePanel;
        private Button firstAdminUpgradeButton;
        private SpawnManager activeAdminUpgradeSpawnManager;
        private GameObject upgradeStatsPanel;
        private TextMeshProUGUI upgradeStatsText;
        private GameObject headStartTimerPanel;
        private TextMeshProUGUI headStartTimerText;
        private PlayerUpgradeState localUpgradeState;
        private InputManager localInputManager;
        private bool previousCursorVisible;
        private CursorLockMode previousCursorLockState;
        private bool previousCursorInputForLook = true;
        private bool upgradeCursorStateCaptured;
        private bool settingsMenuOpen;
        private bool headStartRootedNoticeActive;
        private bool headStartRootedNoticeConsumed;
        private double headStartRootedNoticeEndTime;
        private float roundTimerStartTime;
        private bool roundTimerRunning;
        private GameObject aimReticleObject;
        private bool sniperScopeVisible;
        private Coroutine loserUpgradePresentationRoutine;
        private ThirdPersonController spectatingController;
        private readonly List<ulong> spectateAliveClientIds = new List<ulong>();
        private ulong currentSpectateTargetClientId = ulong.MaxValue;
        private bool deathScreenActive;
        private bool deathScreenSuppressedByUpgradeSelection;
        private const double HeadStartRootedNoticeDuration = 3d;
        private const float LoserUpgradePresentationDelay = 5f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
        }

        private void Start()
        {
            // Auto-find canvas if not assigned
            if (screenCanvas == null)
            {
                screenCanvas = FindFirstObjectByType<Canvas>();
            }

            // Hide tooltip at start (shows when near interactables)
            if (itemTooltip != null)
                itemTooltip.gameObject.SetActive(false);

            if (rogueHud != null)
            {
                rogueHud.SettingsResumeRequested += HideSettingsMenu;

                if (itemTooltip != null)
                    itemTooltip.gameObject.SetActive(false);
                if (playerInfoPanel != null)
                    playerInfoPanel.gameObject.SetActive(false);
            }

            // PlayerInfoPanel is initialized when local player spawns via InitializeLocalPlayerHUD

            // Subscribe to network events
            StartCoroutine(WaitForNetworkManager());
        }

        private System.Collections.IEnumerator WaitForNetworkManager()
        {
            while (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsConnectedClient)
            {
                yield return null;
            }

            networkManager = NetworkManager.Singleton;
            networkManager.OnClientConnectedCallback += OnClientConnected;
            networkManager.OnClientDisconnectCallback += OnClientDisconnected;

            // Initialize indicators for existing players
            InitializeExistingPlayers();
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;

            if (networkManager != null)
            {
                networkManager.OnClientConnectedCallback -= OnClientConnected;
                networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            }

            UnbindLocalUpgradeState();
            if (rogueHud != null)
            {
                rogueHud.SettingsResumeRequested -= HideSettingsMenu;
            }

            // Clean up indicators
            foreach (var indicator in playerIndicators.Values)
            {
                if (indicator != null)
                    Destroy(indicator.gameObject);
            }
            playerIndicators.Clear();
        }

        #region Item Tooltip

        /// <summary>
        /// Show tooltip for an interactable item.
        /// </summary>
        public void ShowItemTooltip(Interactable item)
        {
            if (item == null) return;

            currentTooltipTarget = item;
            if (rogueHud != null)
            {
                string itemName = item is ShooterWeapon shooterWeapon ? shooterWeapon.DisplayName : item.ItemName;
                Sprite itemIcon = item is ShooterWeapon shooter ? shooter.DisplayIcon : item.ItemIcon;
                rogueHud.ShowPickupPrompt(itemName, itemIcon, "E");
                return;
            }

            if (itemTooltip == null) return;

            itemTooltip.Show(item.ItemName, item.ItemDescription, item.ItemIcon, item.InteractPrompt);
        }

        /// <summary>
        /// Hide the current item tooltip.
        /// </summary>
        public void HideItemTooltip()
        {
            currentTooltipTarget = null;
            if (rogueHud != null)
            {
                rogueHud.HidePickupPrompt();
                return;
            }

            if (itemTooltip == null) return;
            itemTooltip.Hide();
        }

        /// <summary>
        /// Check if tooltip is currently showing for a specific item.
        /// </summary>
        public bool IsTooltipShowingFor(Interactable item)
        {
            return currentTooltipTarget == item && itemTooltip != null && itemTooltip.gameObject.activeSelf;
        }

        #endregion

        #region Local Player HUD

        /// <summary>
        /// Initialize the local player's HUD with their data.
        /// Call this when local player spawns.
        /// </summary>
        public void InitializeLocalPlayerHUD(string playerName, HealthManager healthManager, Sprite playerIcon = null)
        {
            if (healthManager == null) return;

            currentPlayerInfoTarget = healthManager;

            if (rogueHud != null)
            {
                rogueHud.SetHealth(healthManager.Health.Value, healthManager.MaxHealth);
                rogueHud.SetWeaponName(null);
                rogueHud.SetWeaponIcon(null);
                rogueHud.SetAmmo(0, 0);
                rogueHud.ClearWeaponSlots();
                BindLocalUpgradeState(healthManager.GetComponent<PlayerUpgradeState>());
                ResetRoundTimer();
                return;
            }

            if (playerInfoPanel == null)
            {
                BindLocalUpgradeState(healthManager.GetComponent<PlayerUpgradeState>());
                return;
            }

            playerInfoPanel.Initialize(playerName, healthManager, playerIcon);
            BindLocalUpgradeState(healthManager.GetComponent<PlayerUpgradeState>());
        }

        /// <summary>
        /// Set the local player's equipped weapon display.
        /// </summary>
        public void SetLocalPlayerWeapon(string weaponName, Sprite weaponIcon = null)
        {
            if (rogueHud != null)
            {
                rogueHud.SetWeaponName(weaponName);
                rogueHud.SetWeaponIcon(weaponIcon);
            }

            if (playerInfoPanel == null) return;

            playerInfoPanel.SetWeapon(weaponName, weaponIcon);
        }

        public void SetLocalPlayerWeaponSlots(string slot1Name, Sprite slot1Icon, string slot2Name, Sprite slot2Icon, int activeSlotIndex)
        {
            rogueHud?.SetWeaponSlots(slot1Name, slot1Icon, slot2Name, slot2Icon, activeSlotIndex);
        }

        /// <summary>
        /// Clear the local player's weapon display.
        /// </summary>
        public void ClearLocalPlayerWeapon()
        {
            if (rogueHud != null)
            {
                rogueHud.SetWeaponName(null);
                rogueHud.SetWeaponIcon(null);
                rogueHud.SetAmmo(0, 0);
                rogueHud.ClearWeaponSlots();
            }

            if (playerInfoPanel == null) return;

            playerInfoPanel.ClearWeapon();
        }

        public void SetLocalPlayerAmmo(int currentAmmo, int reserveAmmo, bool isReloading)
        {
            if (rogueHud != null)
            {
                rogueHud.SetAmmo(currentAmmo, reserveAmmo);
            }

            if (playerInfoPanel == null) return;

            playerInfoPanel.SetAmmo(currentAmmo, reserveAmmo);
            playerInfoPanel.SetReloading(isReloading);
        }

        public void ClearLocalPlayerAmmo()
        {
            if (rogueHud != null)
            {
                rogueHud.SetAmmo(0, 0);
            }

            if (playerInfoPanel == null) return;

            playerInfoPanel.SetAmmo(0, 0);
            playerInfoPanel.SetReloading(false);
        }

        public void SetPlayersRemaining(int count)
        {
            rogueHud?.SetPlayersRemaining(count);
        }

        public void AddKillFeedEntry(string killerName, string victimName, string weaponId = "", string weaponDisplayName = "")
        {
            rogueHud?.AddKillFeedEntry(killerName, victimName, weaponId, weaponDisplayName);
        }

        public void ShowDeathScreen(string killerName, string weaponId, string weaponDisplayName, bool hasSpectateTarget, ulong spectateClientId, string spectateName)
        {
            SetSniperScopeVisible(false);
            HideItemTooltip();
            deathScreenActive = true;
            deathScreenSuppressedByUpgradeSelection = false;
            rogueHud?.ShowDeathScreen(killerName, weaponId, weaponDisplayName, hasSpectateTarget ? spectateName : string.Empty);

            if (hasSpectateTarget)
            {
                StartSpectating(spectateClientId);
            }
            else
            {
                StopSpectating();
            }
        }

        public void RefreshSpectateTarget(ulong[] aliveClientIds)
        {
            CacheSpectateTargets(aliveClientIds);
            if (rogueHud == null || !deathScreenActive) return;

            ulong localClientId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            if (IsCurrentSpectateTargetValid(localClientId))
            {
                return;
            }

            if (TrySelectSpectateTarget(spectateAliveClientIds, localClientId, out ulong targetClientId, out string targetName))
            {
                StartSpectating(targetClientId);
                rogueHud.SetDeathSpectatingTarget(targetName);
                return;
            }

            StopSpectating();
            rogueHud.SetDeathSpectatingTarget(string.Empty);
        }

        public void HideDeathScreen()
        {
            StopSpectating();
            spectateAliveClientIds.Clear();
            deathScreenActive = false;
            deathScreenSuppressedByUpgradeSelection = false;
            rogueHud?.HideDeathScreen();
        }

        public void BindLocalUpgradeState(PlayerUpgradeState upgradeState)
        {
            if (localUpgradeState == upgradeState)
            {
                RefreshUpgradeStatsHUD();
                return;
            }

            UnbindLocalUpgradeState();
            localUpgradeState = upgradeState;

            if (localUpgradeState != null)
            {
                localUpgradeState.UpgradeStacks.OnListChanged += OnUpgradeStacksChanged;
                localUpgradeState.BonusMaxHealth.OnValueChanged += OnUpgradeModifierChanged;
                localUpgradeState.BonusPellets.OnValueChanged += OnUpgradeModifierChanged;
                localUpgradeState.ReloadDurationMultiplier.OnValueChanged += OnReloadMultiplierChanged;
                localUpgradeState.MoveSpeedMultiplier.OnValueChanged += OnUpgradeMultiplierChanged;
                localUpgradeState.SprintSpeedMultiplier.OnValueChanged += OnUpgradeMultiplierChanged;
                localUpgradeState.JumpHeightMultiplier.OnValueChanged += OnUpgradeMultiplierChanged;
                localUpgradeState.HeadStartRooted.OnValueChanged += OnHeadStartStateChanged;
                localUpgradeState.HeadStartEndNetworkTime.OnValueChanged += OnHeadStartEndTimeChanged;
                localUpgradeState.SelectedActiveAbility.OnValueChanged += OnActiveAbilityChanged;
                localUpgradeState.ActiveAbilityReadyNetworkTime.OnValueChanged += OnActiveAbilityCooldownChanged;
            }

            RefreshUpgradeStatsHUD();
            UpdateHeadStartTimerHUD();
            UpdateActiveAbilityHUD();
        }

        public void ShowRoundResult(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            if (rogueHud != null)
            {
                if (text.Contains("Won"))
                {
                    rogueHud.ShowRoundWonAnnouncement();
                }
                else if (text.Contains("Lost"))
                {
                    rogueHud.ShowRoundLostAnnouncement();
                }
                else
                {
                    rogueHud.ShowMatchAnnouncement(text, string.Empty, 2.5f);
                }

                return;
            }

            EnsureRoundResultPanel();
            if (roundResultPanel == null || roundResultText == null) return;

            roundResultText.text = text;
            roundResultPanel.SetActive(true);
            roundResultPanel.transform.SetAsLastSibling();
        }

        public void HideRoundResult()
        {
            HideRoundCountdown();

            if (roundResultPanel != null)
            {
                roundResultPanel.SetActive(false);
            }

            rogueHud?.HideMatchAnnouncement();
        }

        public void ShowRoundCountdown(int seconds)
        {
            if (rogueHud != null)
            {
                rogueHud.ShowRoundCountdown(seconds);
                return;
            }

            EnsureRoundResultPanel();
            if (roundResultPanel == null || roundCountdownText == null) return;

            roundCountdownText.text = $"Next round starts in {seconds}";
            roundCountdownText.gameObject.SetActive(true);
            roundResultPanel.SetActive(true);
            roundResultPanel.transform.SetAsLastSibling();
        }

        public void HideRoundCountdown()
        {
            rogueHud?.HideRoundCountdown();

            if (roundCountdownText != null)
            {
                roundCountdownText.gameObject.SetActive(false);
            }
        }

        public void ResetRoundTimer()
        {
            roundTimerStartTime = Time.time;
            roundTimerRunning = true;
            rogueHud?.SetGameTimer(0f);
            rogueHud?.ShowRoundStartAnnouncement();
        }

        public void SetSniperScopeVisible(bool visible)
        {
            bool shouldShow = visible && !IsSniperScopeSuppressed;
            if (sniperScopeVisible == shouldShow) return;

            sniperScopeVisible = shouldShow;
            rogueHud?.SetSniperScopeVisible(shouldShow);
            SetAimReticleVisible(!shouldShow);
        }

        public bool IsSniperScopeSuppressed => settingsMenuOpen
            || (adminUpgradePanel != null && adminUpgradePanel.activeSelf)
            || (upgradeSelectionPanel != null && upgradeSelectionPanel.activeSelf)
            || (rogueUpgradeSelectionView != null && rogueUpgradeSelectionView.IsVisible)
            || (rogueHud != null && rogueHud.IsDeathScreenVisible);

        public bool IsGameplayInputSuppressed => settingsMenuOpen
            || (adminUpgradePanel != null && adminUpgradePanel.activeSelf)
            || (upgradeSelectionPanel != null && upgradeSelectionPanel.activeSelf)
            || (rogueUpgradeSelectionView != null && rogueUpgradeSelectionView.IsVisible)
            || deathScreenActive;

        private void EnsureUpgradeStatsPanel()
        {
            if (upgradeStatsPanel != null) return;

            if (screenCanvas == null)
            {
                screenCanvas = FindFirstObjectByType<Canvas>();
            }

            if (screenCanvas == null) return;

            upgradeStatsPanel = new GameObject("UpgradeStatsPanel", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            upgradeStatsPanel.transform.SetParent(screenCanvas.transform, false);

            RectTransform panelRect = upgradeStatsPanel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0f, 1f);
            panelRect.anchorMax = new Vector2(0f, 1f);
            panelRect.pivot = new Vector2(0f, 1f);
            panelRect.sizeDelta = new Vector2(230f, 96f);
            panelRect.anchoredPosition = new Vector2(14f, -118f);

            Image panelImage = upgradeStatsPanel.GetComponent<Image>();
            panelImage.color = new Color(0.04f, 0.05f, 0.07f, 0.58f);
            panelImage.raycastTarget = false;

            CanvasGroup canvasGroup = upgradeStatsPanel.GetComponent<CanvasGroup>();
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
            canvasGroup.alpha = 1f;

            GameObject textObject = new GameObject("UpgradeStatsText", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(upgradeStatsPanel.transform, false);

            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(10f, 7f);
            textRect.offsetMax = new Vector2(-10f, -7f);

            upgradeStatsText = textObject.GetComponent<TextMeshProUGUI>();
            upgradeStatsText.fontSize = 11f;
            upgradeStatsText.fontStyle = FontStyles.Normal;
            upgradeStatsText.alignment = TextAlignmentOptions.TopLeft;
            upgradeStatsText.color = Color.white;
            upgradeStatsText.raycastTarget = false;

            upgradeStatsPanel.SetActive(false);
        }

        private void EnsureHeadStartTimerPanel()
        {
            if (headStartTimerPanel != null) return;

            if (screenCanvas == null)
            {
                screenCanvas = FindFirstObjectByType<Canvas>();
            }

            if (screenCanvas == null) return;

            headStartTimerPanel = new GameObject("HeadStartTimerPanel", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            headStartTimerPanel.transform.SetParent(screenCanvas.transform, false);

            RectTransform panelRect = headStartTimerPanel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 1f);
            panelRect.anchorMax = new Vector2(0.5f, 1f);
            panelRect.pivot = new Vector2(0.5f, 1f);
            panelRect.sizeDelta = new Vector2(260f, 42f);
            panelRect.anchoredPosition = new Vector2(0f, -96f);

            Image panelImage = headStartTimerPanel.GetComponent<Image>();
            panelImage.color = new Color(0.04f, 0.05f, 0.07f, 0.62f);
            panelImage.raycastTarget = false;

            CanvasGroup canvasGroup = headStartTimerPanel.GetComponent<CanvasGroup>();
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
            canvasGroup.alpha = 1f;

            GameObject textObject = new GameObject("HeadStartTimerText", typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(headStartTimerPanel.transform, false);

            RectTransform textRect = textObject.GetComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(10f, 4f);
            textRect.offsetMax = new Vector2(-10f, -4f);

            headStartTimerText = textObject.GetComponent<TextMeshProUGUI>();
            headStartTimerText.fontSize = 20f;
            headStartTimerText.fontStyle = FontStyles.Bold;
            headStartTimerText.alignment = TextAlignmentOptions.Center;
            headStartTimerText.color = Color.white;
            headStartTimerText.raycastTarget = false;

            headStartTimerPanel.SetActive(false);
        }

        private void RefreshUpgradeStatsHUD()
        {
            EnsureUpgradeStatsPanel();
            if (upgradeStatsPanel == null || upgradeStatsText == null) return;

            StringBuilder builder = new StringBuilder();
            builder.AppendLine("<b>Current Upgrades</b>");

            bool hasStacks = false;
            if (localUpgradeState != null && localUpgradeState.UpgradeStacks != null)
            {
                foreach (RoundUpgradeDefinition definition in RoundUpgradeCatalog.All)
                {
                    int count = localUpgradeState.GetUpgradeStackCount(definition.Choice);
                    if (count <= 0) continue;

                    hasStacks = true;
                    builder.Append(definition.DisplayName);
                    builder.Append(" x");
                    builder.Append(count);

                    if (definition.Choice == RoundUpgradeChoice.FasterReload)
                    {
                        builder.Append(" - Reload time: ");
                        builder.Append(localUpgradeState.ReloadDurationMultiplierValue.ToString("0.00"));
                        builder.Append("x");
                    }
                    else if (definition.Choice == RoundUpgradeChoice.MoveSpeed)
                    {
                        AppendMultiplier(builder, "Move speed", localUpgradeState.MoveSpeedMultiplierValue);
                    }
                    else if (definition.Choice == RoundUpgradeChoice.SprintSpeed)
                    {
                        AppendMultiplier(builder, "Sprint speed", localUpgradeState.SprintSpeedMultiplierValue);
                    }
                    else if (definition.Choice == RoundUpgradeChoice.JumpHeight)
                    {
                        AppendMultiplier(builder, "Jump height", localUpgradeState.JumpHeightMultiplierValue);
                    }

                    builder.AppendLine();
                }
            }

            if (!hasStacks)
            {
                builder.Append("None");
            }

            upgradeStatsText.text = builder.ToString();
            upgradeStatsPanel.SetActive(localUpgradeState != null);
        }

        private void OnUpgradeStacksChanged(NetworkListEvent<UpgradeStackEntry> changeEvent)
        {
            RefreshUpgradeStatsHUD();
        }

        private void OnUpgradeModifierChanged(int previousValue, int newValue)
        {
            RefreshUpgradeStatsHUD();
        }

        private void OnReloadMultiplierChanged(float previousValue, float newValue)
        {
            RefreshUpgradeStatsHUD();
        }

        private void OnUpgradeMultiplierChanged(float previousValue, float newValue)
        {
            RefreshUpgradeStatsHUD();
        }

        private void OnHeadStartStateChanged(bool previousValue, bool newValue)
        {
            if (newValue)
            {
                headStartRootedNoticeActive = true;
                headStartRootedNoticeConsumed = false;
                headStartRootedNoticeEndTime = Time.timeAsDouble + HeadStartRootedNoticeDuration;
            }
            else
            {
                ResetHeadStartRootedNotice();
            }

            UpdateHeadStartTimerHUD();
        }

        private void OnHeadStartEndTimeChanged(double previousValue, double newValue)
        {
            UpdateHeadStartTimerHUD();
        }

        private void OnActiveAbilityChanged(ActiveAbilityType previousValue, ActiveAbilityType newValue)
        {
            UpdateActiveAbilityHUD();
        }

        private void OnActiveAbilityCooldownChanged(double previousValue, double newValue)
        {
            UpdateActiveAbilityHUD();
        }

        private void UpdateHeadStartTimerHUD()
        {
            if (rogueHud != null)
            {
                UpdateRogueHeadStartTimerHUD();
                return;
            }

            EnsureHeadStartTimerPanel();
            if (headStartTimerPanel == null || headStartTimerText == null) return;

            if (localUpgradeState == null || localUpgradeState.HeadStartStackCount <= 0)
            {
                ResetHeadStartRootedNotice();
                rogueHud?.HideHeadStartTimer();
                headStartTimerPanel.SetActive(false);
                return;
            }

            if (localUpgradeState.HeadStartRootedValue)
            {
                if (ShouldShowHeadStartRootedNotice())
                {
                    rogueHud?.ShowHeadStartRooted();
                    headStartTimerText.text = "ROOTED";
                    headStartTimerPanel.SetActive(true);
                }
                else
                {
                    rogueHud?.HideHeadStartTimer();
                    headStartTimerPanel.SetActive(false);
                }
                return;
            }

            double endTime = localUpgradeState.HeadStartEndNetworkTimeValue;
            if (endTime <= 0d)
            {
                rogueHud?.HideHeadStartTimer();
                headStartTimerPanel.SetActive(false);
                return;
            }

            double now = NetworkManager.Singleton != null ? NetworkManager.Singleton.ServerTime.Time : Time.timeAsDouble;
            int secondsRemaining = Mathf.Max(0, Mathf.CeilToInt((float)(endTime - now)));
            if (secondsRemaining <= 0)
            {
                rogueHud?.HideHeadStartTimer();
                headStartTimerPanel.SetActive(false);
                return;
            }

            rogueHud?.SetHeadStartTimer(secondsRemaining);
            headStartTimerText.text = $"HEAD START {secondsRemaining}s";
            headStartTimerPanel.SetActive(true);
        }

        private void UpdateRogueHeadStartTimerHUD()
        {
            if (rogueHud == null) return;

            if (localUpgradeState == null || localUpgradeState.HeadStartStackCount <= 0)
            {
                ResetHeadStartRootedNotice();
                rogueHud.HideHeadStartTimer();
                return;
            }

            if (localUpgradeState.HeadStartRootedValue)
            {
                if (ShouldShowHeadStartRootedNotice())
                {
                    rogueHud.ShowHeadStartRooted();
                }
                else
                {
                    rogueHud.HideHeadStartTimer();
                }
                return;
            }

            double endTime = localUpgradeState.HeadStartEndNetworkTimeValue;
            if (endTime <= 0d)
            {
                rogueHud.HideHeadStartTimer();
                return;
            }

            double now = NetworkManager.Singleton != null ? NetworkManager.Singleton.ServerTime.Time : Time.timeAsDouble;
            int secondsRemaining = Mathf.Max(0, Mathf.CeilToInt((float)(endTime - now)));
            if (secondsRemaining <= 0)
            {
                rogueHud.HideHeadStartTimer();
                return;
            }

            rogueHud.SetHeadStartTimer(secondsRemaining);
        }

        private void UpdateActiveAbilityHUD()
        {
            if (rogueHud == null) return;

            if (localUpgradeState == null || localUpgradeState.SelectedActiveAbilityValue == ActiveAbilityType.None)
            {
                rogueHud.ClearActiveAbilitySlot();
                return;
            }

            double now = NetworkManager.Singleton != null ? NetworkManager.Singleton.ServerTime.Time : Time.timeAsDouble;
            float remainingCooldown = Mathf.Max(0f, (float)(localUpgradeState.ActiveAbilityReadyNetworkTimeValue - now));
            string displayName = RoundUpgradeCatalog.GetActiveAbilityDisplayName(localUpgradeState.SelectedActiveAbilityValue);
            rogueHud.SetActiveAbilitySlot(displayName, remainingCooldown);
        }

        private bool ShouldShowHeadStartRootedNotice()
        {
            if (!headStartRootedNoticeActive)
            {
                if (headStartRootedNoticeConsumed)
                {
                    return false;
                }

                headStartRootedNoticeActive = true;
                headStartRootedNoticeEndTime = Time.timeAsDouble + HeadStartRootedNoticeDuration;
            }

            if (Time.timeAsDouble <= headStartRootedNoticeEndTime) return true;

            headStartRootedNoticeActive = false;
            headStartRootedNoticeConsumed = true;
            return false;
        }

        private void ResetHeadStartRootedNotice()
        {
            headStartRootedNoticeActive = false;
            headStartRootedNoticeConsumed = false;
            headStartRootedNoticeEndTime = 0d;
        }

        private static void AppendMultiplier(StringBuilder builder, string label, float multiplier)
        {
            builder.Append(" - ");
            builder.Append(label);
            builder.Append(": ");
            builder.Append(multiplier.ToString("0.00"));
            builder.Append("x");
        }

        private void UnbindLocalUpgradeState()
        {
            if (localUpgradeState == null) return;

            localUpgradeState.UpgradeStacks.OnListChanged -= OnUpgradeStacksChanged;
            localUpgradeState.BonusMaxHealth.OnValueChanged -= OnUpgradeModifierChanged;
            localUpgradeState.BonusPellets.OnValueChanged -= OnUpgradeModifierChanged;
            localUpgradeState.ReloadDurationMultiplier.OnValueChanged -= OnReloadMultiplierChanged;
            localUpgradeState.MoveSpeedMultiplier.OnValueChanged -= OnUpgradeMultiplierChanged;
            localUpgradeState.SprintSpeedMultiplier.OnValueChanged -= OnUpgradeMultiplierChanged;
            localUpgradeState.JumpHeightMultiplier.OnValueChanged -= OnUpgradeMultiplierChanged;
            localUpgradeState.HeadStartRooted.OnValueChanged -= OnHeadStartStateChanged;
            localUpgradeState.HeadStartEndNetworkTime.OnValueChanged -= OnHeadStartEndTimeChanged;
            localUpgradeState.SelectedActiveAbility.OnValueChanged -= OnActiveAbilityChanged;
            localUpgradeState.ActiveAbilityReadyNetworkTime.OnValueChanged -= OnActiveAbilityCooldownChanged;
            localUpgradeState = null;
            UpdateHeadStartTimerHUD();
            UpdateActiveAbilityHUD();
        }

        public void ShowLoserUpgradeSelection(SpawnManager spawnManager, IReadOnlyList<RoundUpgradeChoice> offeredChoices)
        {
            if (spawnManager == null) return;

            if (loserUpgradePresentationRoutine != null)
            {
                StopCoroutine(loserUpgradePresentationRoutine);
                loserUpgradePresentationRoutine = null;
            }

            if (settingsMenuOpen)
            {
                HideSettingsMenu();
            }

            if (adminUpgradePanel != null && adminUpgradePanel.activeSelf)
            {
                HideAdminUpgradePanel();
            }

            activeUpgradeSpawnManager = spawnManager;
            if (rogueHud != null)
            {
                loserUpgradePresentationRoutine = StartCoroutine(ShowLoserUpgradeSelectionAfterDelay(spawnManager, offeredChoices));
                return;
            }

            ShowLoserUpgradeSelectionNow(spawnManager, offeredChoices);
        }

        private System.Collections.IEnumerator ShowLoserUpgradeSelectionAfterDelay(SpawnManager spawnManager, IReadOnlyList<RoundUpgradeChoice> offeredChoices)
        {
            yield return new WaitForSeconds(LoserUpgradePresentationDelay);
            loserUpgradePresentationRoutine = null;
            ShowLoserUpgradeSelectionNow(spawnManager, offeredChoices);
        }

        private void ShowLoserUpgradeSelectionNow(SpawnManager spawnManager, IReadOnlyList<RoundUpgradeChoice> offeredChoices)
        {
            activeUpgradeSpawnManager = spawnManager;
            DebugUpgradeSelection($"ShowLoserUpgradeSelection called viewAssigned={rogueUpgradeSelectionView != null} choices={offeredChoices?.Count ?? 0}");
            SuppressDeathScreenForUpgradeSelection();

            if (rogueUpgradeSelectionView != null)
            {
                CaptureAndUnlockCursor();
                rogueUpgradeSelectionView.Show(spawnManager, offeredChoices, SubmitUpgradeChoice);

                if (rogueUpgradeSelectionView.IsVisible && rogueUpgradeSelectionView.FirstSelectable != null)
                {
                    DebugUpgradeSelection($"Using RogueUpgradeSelectionView firstSelectable={rogueUpgradeSelectionView.FirstSelectable.name}");
                    if (EventSystem.current != null)
                    {
                        EventSystem.current.SetSelectedGameObject(rogueUpgradeSelectionView.FirstSelectable.gameObject);
                    }

                    return;
                }

                DebugUpgradeSelection("RogueUpgradeSelectionView failed visibility/selectable validation; falling back to runtime panel.");
                rogueUpgradeSelectionView.Hide();
            }

            DebugUpgradeSelection("Using fallback runtime loser upgrade panel.");
            EnsureUpgradeSelectionPanel();
            if (upgradeSelectionPanel == null) return;

            PopulateLoserUpgradeOptions(offeredChoices);

            CaptureAndUnlockCursor();
            upgradeSelectionPanel.SetActive(true);
            upgradeSelectionPanel.transform.SetAsLastSibling();

            CanvasGroup canvasGroup = upgradeSelectionPanel.GetComponent<CanvasGroup>();
            if (canvasGroup != null)
            {
                canvasGroup.interactable = true;
                canvasGroup.blocksRaycasts = true;
                canvasGroup.alpha = 1f;
            }

            if (EventSystem.current != null && firstUpgradeButton != null)
            {
                EventSystem.current.SetSelectedGameObject(firstUpgradeButton.gameObject);
            }
        }

        public void HideLoserUpgradeSelection()
        {
            if (loserUpgradePresentationRoutine != null)
            {
                StopCoroutine(loserUpgradePresentationRoutine);
                loserUpgradePresentationRoutine = null;
            }

            if (rogueUpgradeSelectionView != null)
            {
                rogueUpgradeSelectionView.Hide();
            }

            if (upgradeSelectionPanel != null)
            {
                upgradeSelectionPanel.SetActive(false);
            }

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            RestoreCursor();
            activeUpgradeSpawnManager = null;
            RestoreDeathScreenAfterUpgradeSelection();
        }

        public void ShowAdminUpgradePanel(SpawnManager spawnManager)
        {
            if (spawnManager == null) return;
            if (upgradeSelectionPanel != null && upgradeSelectionPanel.activeSelf) return;

            if (settingsMenuOpen)
            {
                HideSettingsMenu();
            }

            activeAdminUpgradeSpawnManager = spawnManager;
            EnsureAdminUpgradePanel();
            if (adminUpgradePanel == null) return;

            CaptureAndUnlockCursor();
            adminUpgradePanel.SetActive(true);
            adminUpgradePanel.transform.SetAsLastSibling();

            CanvasGroup canvasGroup = adminUpgradePanel.GetComponent<CanvasGroup>();
            if (canvasGroup != null)
            {
                canvasGroup.interactable = true;
                canvasGroup.blocksRaycasts = true;
                canvasGroup.alpha = 1f;
            }

            if (EventSystem.current != null && firstAdminUpgradeButton != null)
            {
                EventSystem.current.SetSelectedGameObject(firstAdminUpgradeButton.gameObject);
            }
        }

        public void HideAdminUpgradePanel()
        {
            if (adminUpgradePanel != null)
            {
                adminUpgradePanel.SetActive(false);
            }

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            RestoreCursor();
            activeAdminUpgradeSpawnManager = null;
        }

        public void ToggleAdminUpgradePanel(SpawnManager spawnManager)
        {
            if (adminUpgradePanel != null && adminUpgradePanel.activeSelf)
            {
                HideAdminUpgradePanel();
                return;
            }

            ShowAdminUpgradePanel(spawnManager);
        }

        private void EnsureUpgradeSelectionPanel()
        {
            if (upgradeSelectionPanel != null) return;

            if (screenCanvas == null)
            {
                screenCanvas = FindFirstObjectByType<Canvas>();
            }

            if (screenCanvas == null) return;

            upgradeSelectionPanel = new GameObject("LoserUpgradeSelection", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            upgradeSelectionPanel.transform.SetParent(screenCanvas.transform, false);

            RectTransform panelRect = upgradeSelectionPanel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 0.5f);
            panelRect.anchorMax = new Vector2(0.5f, 0.5f);
            panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(620f, 620f);
            panelRect.anchoredPosition = Vector2.zero;

            Image panelImage = upgradeSelectionPanel.GetComponent<Image>();
            panelImage.color = new Color(0.05f, 0.06f, 0.08f, 0.92f);
            panelImage.raycastTarget = true;

            CanvasGroup canvasGroup = upgradeSelectionPanel.GetComponent<CanvasGroup>();
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.alpha = 1f;

            VerticalLayoutGroup layout = upgradeSelectionPanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(34, 34, 30, 36);
            layout.spacing = 9f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = false;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            CreateUpgradeText(upgradeSelectionPanel.transform, "Choose Upgrade", 28, FontStyles.Bold);
            CreateUpgradeText(upgradeSelectionPanel.transform, "Round lost. Pick one bonus before the next round.", 17, FontStyles.Normal);

            GameObject optionsObject = new GameObject("Options", typeof(RectTransform), typeof(VerticalLayoutGroup));
            optionsObject.transform.SetParent(upgradeSelectionPanel.transform, false);
            upgradeSelectionOptionsRoot = optionsObject.GetComponent<RectTransform>();

            LayoutElement optionsLayout = optionsObject.AddComponent<LayoutElement>();
            optionsLayout.preferredHeight = 430f;
            optionsLayout.flexibleHeight = 1f;

            VerticalLayoutGroup optionsGroup = optionsObject.GetComponent<VerticalLayoutGroup>();
            optionsGroup.spacing = 10f;
            optionsGroup.childAlignment = TextAnchor.UpperCenter;
            optionsGroup.childControlWidth = true;
            optionsGroup.childControlHeight = true;
            optionsGroup.childForceExpandWidth = true;
            optionsGroup.childForceExpandHeight = false;

            upgradeSelectionPanel.SetActive(false);
        }

        private void PopulateLoserUpgradeOptions(IReadOnlyList<RoundUpgradeChoice> offeredChoices)
        {
            if (upgradeSelectionOptionsRoot == null) return;

            for (int i = upgradeSelectionOptionsRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(upgradeSelectionOptionsRoot.GetChild(i).gameObject);
            }

            firstUpgradeButton = null;
            if (offeredChoices == null) return;

            for (int i = 0; i < offeredChoices.Count; i++)
            {
                if (!RoundUpgradeCatalog.TryGetDefinition(offeredChoices[i], out RoundUpgradeDefinition definition)) continue;

                Button button = CreateUpgradeButton(upgradeSelectionOptionsRoot, definition, SubmitUpgradeChoice);
                if (firstUpgradeButton == null)
                {
                    firstUpgradeButton = button;
                }
            }
        }

        private void EnsureAdminUpgradePanel()
        {
            if (adminUpgradePanel != null) return;

            if (screenCanvas == null)
            {
                screenCanvas = FindFirstObjectByType<Canvas>();
            }

            if (screenCanvas == null) return;

            adminUpgradePanel = new GameObject("AdminUpgradePanel", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            adminUpgradePanel.transform.SetParent(screenCanvas.transform, false);

            RectTransform panelRect = adminUpgradePanel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(1f, 0.5f);
            panelRect.anchorMax = new Vector2(1f, 0.5f);
            panelRect.pivot = new Vector2(1f, 0.5f);
            panelRect.sizeDelta = new Vector2(420f, 560f);
            panelRect.anchoredPosition = new Vector2(-36f, 0f);

            Image panelImage = adminUpgradePanel.GetComponent<Image>();
            panelImage.color = new Color(0.04f, 0.05f, 0.07f, 0.94f);
            panelImage.raycastTarget = true;

            CanvasGroup canvasGroup = adminUpgradePanel.GetComponent<CanvasGroup>();
            canvasGroup.interactable = true;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.alpha = 1f;

            VerticalLayoutGroup layout = adminUpgradePanel.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(24, 24, 24, 24);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            CreateUpgradeText(adminUpgradePanel.transform, "DEV UPGRADE PANEL", 24, FontStyles.Bold);
            CreateUpgradeText(adminUpgradePanel.transform, "Click upgrades to apply them to your local player. F10 closes this panel.", 15, FontStyles.Normal);

            RectTransform adminContent = CreateUpgradeScrollContent(adminUpgradePanel.transform, 390f);
            foreach (RoundUpgradeDefinition definition in RoundUpgradeCatalog.All)
            {
                Button button = CreateUpgradeButton(adminContent, definition, SubmitAdminUpgradeChoice);
                if (firstAdminUpgradeButton == null)
                {
                    firstAdminUpgradeButton = button;
                }
            }

            adminUpgradePanel.SetActive(false);
        }

        private RectTransform CreateUpgradeScrollContent(Transform parent, float preferredHeight)
        {
            GameObject scrollObject = new GameObject("UpgradeScrollView", typeof(RectTransform), typeof(Image), typeof(Mask), typeof(ScrollRect), typeof(LayoutElement));
            scrollObject.transform.SetParent(parent, false);

            Image viewportImage = scrollObject.GetComponent<Image>();
            viewportImage.color = new Color(0f, 0f, 0f, 0.18f);
            viewportImage.raycastTarget = true;

            Mask mask = scrollObject.GetComponent<Mask>();
            mask.showMaskGraphic = true;

            LayoutElement scrollLayout = scrollObject.GetComponent<LayoutElement>();
            scrollLayout.minHeight = 260f;
            scrollLayout.preferredHeight = preferredHeight;
            scrollLayout.flexibleHeight = 1f;

            GameObject contentObject = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            contentObject.transform.SetParent(scrollObject.transform, false);

            RectTransform contentRect = contentObject.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.offsetMin = new Vector2(10f, 0f);
            contentRect.offsetMax = new Vector2(-10f, 0f);
            contentRect.anchoredPosition = Vector2.zero;

            VerticalLayoutGroup contentLayout = contentObject.GetComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(0, 0, 10, 10);
            contentLayout.spacing = 8f;
            contentLayout.childAlignment = TextAnchor.UpperCenter;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;

            ContentSizeFitter fitter = contentObject.GetComponent<ContentSizeFitter>();
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;

            ScrollRect scrollRect = scrollObject.GetComponent<ScrollRect>();
            scrollRect.content = contentRect;
            scrollRect.viewport = scrollObject.GetComponent<RectTransform>();
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 22f;

            return contentRect;
        }

        private void EnsureRoundResultPanel()
        {
            if (roundResultPanel != null) return;

            if (screenCanvas == null)
            {
                screenCanvas = FindFirstObjectByType<Canvas>();
            }

            if (screenCanvas == null) return;

            roundResultPanel = new GameObject("RoundResultPanel", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            roundResultPanel.transform.SetParent(screenCanvas.transform, false);

            RectTransform panelRect = roundResultPanel.GetComponent<RectTransform>();
            panelRect.anchorMin = new Vector2(0.5f, 1f);
            panelRect.anchorMax = new Vector2(0.5f, 1f);
            panelRect.pivot = new Vector2(0.5f, 1f);
            panelRect.sizeDelta = new Vector2(460f, 118f);
            panelRect.anchoredPosition = new Vector2(0f, -70f);

            Image panelImage = roundResultPanel.GetComponent<Image>();
            panelImage.color = new Color(0.05f, 0.06f, 0.08f, 0.78f);
            panelImage.raycastTarget = false;

            CanvasGroup canvasGroup = roundResultPanel.GetComponent<CanvasGroup>();
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
            canvasGroup.alpha = 1f;

            GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObject.transform.SetParent(roundResultPanel.transform, false);

            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = new Vector2(0f, 0.42f);
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(18f, 0f);
            labelRect.offsetMax = new Vector2(-18f, -10f);

            roundResultText = labelObject.GetComponent<TextMeshProUGUI>();
            roundResultText.fontSize = 34f;
            roundResultText.fontStyle = FontStyles.Bold;
            roundResultText.alignment = TextAlignmentOptions.Center;
            roundResultText.color = Color.white;
            roundResultText.raycastTarget = false;

            GameObject countdownObject = new GameObject("Countdown", typeof(RectTransform), typeof(TextMeshProUGUI));
            countdownObject.transform.SetParent(roundResultPanel.transform, false);

            RectTransform countdownRect = countdownObject.GetComponent<RectTransform>();
            countdownRect.anchorMin = new Vector2(0f, 0f);
            countdownRect.anchorMax = new Vector2(1f, 0.45f);
            countdownRect.offsetMin = new Vector2(18f, 12f);
            countdownRect.offsetMax = new Vector2(-18f, 0f);

            roundCountdownText = countdownObject.GetComponent<TextMeshProUGUI>();
            roundCountdownText.fontSize = 20f;
            roundCountdownText.fontStyle = FontStyles.Normal;
            roundCountdownText.alignment = TextAlignmentOptions.Center;
            roundCountdownText.color = Color.white;
            roundCountdownText.raycastTarget = false;
            roundCountdownText.gameObject.SetActive(false);

            roundResultPanel.SetActive(false);
        }

        private void CreateUpgradeText(Transform parent, string text, float fontSize, FontStyles fontStyle)
        {
            GameObject textObject = new GameObject(text, typeof(RectTransform), typeof(TextMeshProUGUI));
            textObject.transform.SetParent(parent, false);

            TextMeshProUGUI label = textObject.GetComponent<TextMeshProUGUI>();
            label.text = text;
            label.fontSize = fontSize;
            label.fontStyle = fontStyle;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;

            LayoutElement layoutElement = textObject.AddComponent<LayoutElement>();
            layoutElement.preferredHeight = fontSize <= 18f ? 48f : fontSize + 12f;
        }

        private Button CreateUpgradeButton(Transform parent, RoundUpgradeDefinition definition, System.Action<RoundUpgradeChoice> onClick)
        {
            GameObject buttonObject = new GameObject(definition.DisplayName, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);

            Image buttonImage = buttonObject.GetComponent<Image>();
            buttonImage.color = definition.Choice == RoundUpgradeChoice.MaxHealth
                ? new Color(0.22f, 0.46f, 0.28f, 0.95f)
                : new Color(0.18f, 0.2f, 0.24f, 0.95f);
            buttonImage.raycastTarget = true;

            Button button = buttonObject.GetComponent<Button>();
            button.onClick.AddListener(() => onClick?.Invoke(definition.Choice));

            LayoutElement buttonLayout = buttonObject.AddComponent<LayoutElement>();
            buttonLayout.minHeight = 64f;
            buttonLayout.preferredHeight = string.IsNullOrWhiteSpace(definition.Description) ? 64f : 78f;

            GameObject labelObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            labelObject.transform.SetParent(buttonObject.transform, false);

            RectTransform labelRect = labelObject.GetComponent<RectTransform>();
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
            label.text = string.IsNullOrWhiteSpace(definition.Description)
                ? definition.DisplayName
                : $"<b>{definition.DisplayName}</b>\n<size=14>{definition.Description}</size>";
            label.fontSize = 18f;
            label.fontStyle = definition.Choice == RoundUpgradeChoice.MaxHealth ? FontStyles.Bold : FontStyles.Normal;
            label.alignment = TextAlignmentOptions.Center;
            label.color = Color.white;
            label.raycastTarget = false;

            return button;
        }

        private void SubmitUpgradeChoice(RoundUpgradeChoice choice)
        {
            if (activeUpgradeSpawnManager == null) return;

            activeUpgradeSpawnManager.SubmitLoserUpgradeChoiceRpc(choice);
            HideLoserUpgradeSelection();
            rogueHud?.SetDeathWaitingForRoundState();
        }

        private void SuppressDeathScreenForUpgradeSelection()
        {
            if (rogueHud == null || !deathScreenActive) return;

            deathScreenSuppressedByUpgradeSelection = true;
            rogueHud.SetDeathScreenSuppressed(true);
        }

        private void RestoreDeathScreenAfterUpgradeSelection()
        {
            if (!deathScreenSuppressedByUpgradeSelection) return;

            deathScreenSuppressedByUpgradeSelection = false;
            if (rogueHud == null || !deathScreenActive) return;

            rogueHud.SetDeathScreenSuppressed(false);
            if (currentSpectateTargetClientId != ulong.MaxValue)
            {
                rogueHud.SetDeathSpectatingTarget(FindPlayerDisplayName(currentSpectateTargetClientId));
            }
        }

        private void SubmitAdminUpgradeChoice(RoundUpgradeChoice choice)
        {
            if (activeAdminUpgradeSpawnManager == null) return;

            activeAdminUpgradeSpawnManager.SubmitAdminUpgradeChoiceRpc(choice);
        }

        private void DebugUpgradeSelection(string message)
        {
            if (!logUpgradeSelectionDiagnostics) return;
            Debug.Log($"[TEMP UpgradeSelection] {message}", this);
        }

        private void CaptureAndUnlockCursor()
        {
            if (!upgradeCursorStateCaptured)
            {
                previousCursorVisible = Cursor.visible;
                previousCursorLockState = Cursor.lockState;
                localInputManager = FindLocalInputManager();
                if (localInputManager != null)
                {
                    previousCursorInputForLook = localInputManager.cursorInputForLook;
                }

                upgradeCursorStateCaptured = true;
            }

            if (localInputManager != null)
            {
                localInputManager.cursorInputForLook = false;
                localInputManager.cursorLocked = false;
            }

            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        private void RestoreCursor()
        {
            if (!upgradeCursorStateCaptured) return;

            if (localInputManager != null)
            {
                localInputManager.cursorInputForLook = previousCursorInputForLook;
                localInputManager.cursorLocked = previousCursorLockState == CursorLockMode.Locked;
            }

            Cursor.visible = previousCursorVisible;
            Cursor.lockState = previousCursorLockState;
            localInputManager = null;
            upgradeCursorStateCaptured = false;
        }

        private void ToggleSettingsMenu()
        {
            if (rogueHud == null) return;

            if (settingsMenuOpen)
            {
                HideSettingsMenu();
            }
            else
            {
                ShowSettingsMenu();
            }
        }

        private void ShowSettingsMenu()
        {
            if (rogueHud == null) return;
            if (upgradeSelectionPanel != null && upgradeSelectionPanel.activeSelf) return;
            if (adminUpgradePanel != null && adminUpgradePanel.activeSelf) return;

            CaptureAndUnlockCursor();
            rogueHud.ShowSettingsMenu();
            settingsMenuOpen = true;
        }

        private void HideSettingsMenu()
        {
            if (rogueHud != null)
            {
                rogueHud.HideSettingsMenu();
            }

            if (settingsMenuOpen)
            {
                RestoreCursor();
            }

            settingsMenuOpen = false;
        }

        private void HandleSettingsMenuInput()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
            ToggleSettingsMenu();
#endif
        }

        private void HandleSpectateCycleInput()
        {
#if ENABLE_INPUT_SYSTEM
            if (!CanCycleSpectateTargets() || Keyboard.current == null) return;

            if (Keyboard.current.leftBracketKey.wasPressedThisFrame || Keyboard.current.qKey.wasPressedThisFrame)
            {
                CycleSpectateTarget(-1);
            }
            else if (Keyboard.current.rightBracketKey.wasPressedThisFrame || Keyboard.current.eKey.wasPressedThisFrame)
            {
                CycleSpectateTarget(1);
            }
#endif
        }

        private InputManager FindLocalInputManager()
        {
            if (NetworkManager.Singleton == null || NetworkManager.Singleton.LocalClient == null) return null;

            NetworkObject playerObject = NetworkManager.Singleton.LocalClient.PlayerObject;
            return playerObject != null ? playerObject.GetComponent<InputManager>() : null;
        }

        #endregion

        #region Off-Screen Indicators

        private void InitializeExistingPlayers()
        {
            if (networkManager == null) return;

            foreach (var playerObject in networkManager.SpawnManager.SpawnedObjectsList)
            {
                if (playerObject.IsPlayerObject && playerObject.OwnerClientId != networkManager.LocalClientId)
                {
                    CreateIndicatorForPlayer(playerObject.OwnerClientId, playerObject.transform);
                }
            }
        }

        private void OnClientConnected(ulong clientId)
        {
            if (clientId == networkManager.LocalClientId) return;
            StartCoroutine(DelayedCreateIndicator(clientId));
        }

        private System.Collections.IEnumerator DelayedCreateIndicator(ulong clientId)
        {
            yield return new WaitForSeconds(0.5f);

            if (networkManager.SpawnManager.GetPlayerNetworkObject(clientId) is NetworkObject playerObject)
            {
                CreateIndicatorForPlayer(clientId, playerObject.transform);
            }
        }

        private void OnClientDisconnected(ulong clientId)
        {
            RemoveIndicatorForPlayer(clientId);
        }

        private void CreateIndicatorForPlayer(ulong clientId, Transform playerTransform)
        {
            if (playerIndicators.ContainsKey(clientId)) return;
            if (indicatorPrefab == null || screenCanvas == null) return;

            OffScreenIndicator indicator = Instantiate(indicatorPrefab, screenCanvas.transform);
            indicator.Initialize(playerTransform, screenCanvas);

            int colorIndex = (int)(clientId % (ulong)playerColors.Length);
            indicator.SetColor(playerColors[colorIndex]);

            playerIndicators[clientId] = indicator;
        }

        private void RemoveIndicatorForPlayer(ulong clientId)
        {
            if (playerIndicators.TryGetValue(clientId, out var indicator))
            {
                if (indicator != null)
                    Destroy(indicator.gameObject);
                playerIndicators.Remove(clientId);
            }
        }

        private void Update()
        {
            HandleSettingsMenuInput();
            HandleSpectateCycleInput();
            UpdateRogueHudFrame();
            UpdateLocalPlayerHealthHUD();
            UpdateHeadStartTimerHUD();
            UpdateActiveAbilityHUD();

            // Clean up invalid indicators
            List<ulong> toRemove = null;
            foreach (var kvp in playerIndicators)
            {
                if (kvp.Value == null || !kvp.Value.HasValidTarget())
                {
                    toRemove ??= new List<ulong>();
                    toRemove.Add(kvp.Key);
                }
            }

            if (toRemove != null)
            {
                foreach (var id in toRemove)
                    RemoveIndicatorForPlayer(id);
            }
        }

        private void UpdateLocalPlayerHealthHUD()
        {
            if (rogueHud == null || currentPlayerInfoTarget == null) return;

            rogueHud.SetHealth(currentPlayerInfoTarget.Health.Value, currentPlayerInfoTarget.MaxHealth);
        }

        private void UpdateRogueHudFrame()
        {
            if (rogueHud == null) return;

            Camera mainCamera = Camera.main;
            if (mainCamera != null)
            {
                rogueHud.SetCompassHeading(mainCamera.transform.eulerAngles.y);
            }

            if (roundTimerRunning)
            {
                rogueHud.SetGameTimer(Time.time - roundTimerStartTime);
            }
        }

        private void SetAimReticleVisible(bool visible)
        {
            if (aimReticleObject == null && screenCanvas != null)
            {
                Transform aimTransform = screenCanvas.transform.Find("Aim");
                if (aimTransform != null)
                {
                    aimReticleObject = aimTransform.gameObject;
                }
            }

            if (aimReticleObject != null)
            {
                aimReticleObject.SetActive(visible);
            }
        }

        private bool StartSpectating(ulong targetClientId)
        {
            ThirdPersonController localController = GetLocalThirdPersonController();
            Transform target = FindPlayerCameraTarget(targetClientId);
            if (localController == null || target == null) return false;

            spectatingController = localController;
            spectatingController.SetSpectateFollowTarget(target);
            currentSpectateTargetClientId = targetClientId;
            return true;
        }

        private void StopSpectating()
        {
            if (spectatingController == null)
            {
                spectatingController = GetLocalThirdPersonController();
            }

            if (spectatingController != null)
            {
                spectatingController.RestoreCameraFollowTarget();
            }

            spectatingController = null;
            currentSpectateTargetClientId = ulong.MaxValue;
        }

        private void CacheSpectateTargets(ulong[] aliveClientIds)
        {
            spectateAliveClientIds.Clear();
            if (aliveClientIds == null) return;

            for (int i = 0; i < aliveClientIds.Length; i++)
            {
                if (!spectateAliveClientIds.Contains(aliveClientIds[i]))
                {
                    spectateAliveClientIds.Add(aliveClientIds[i]);
                }
            }
        }

        private bool CanCycleSpectateTargets()
        {
            if (rogueHud == null || !rogueHud.IsDeathScreenVisible) return false;
            if (settingsMenuOpen) return false;
            if (adminUpgradePanel != null && adminUpgradePanel.activeSelf) return false;
            if (upgradeSelectionPanel != null && upgradeSelectionPanel.activeSelf) return false;
            if (rogueUpgradeSelectionView != null && rogueUpgradeSelectionView.IsVisible) return false;

            return true;
        }

        private void CycleSpectateTarget(int direction)
        {
            ulong localClientId = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            List<ulong> validTargets = GetValidSpectateTargets(localClientId);
            if (validTargets.Count == 0)
            {
                StopSpectating();
                rogueHud?.SetDeathSpectatingTarget(string.Empty);
                return;
            }

            int currentIndex = validTargets.IndexOf(currentSpectateTargetClientId);
            int nextIndex = currentIndex < 0
                ? 0
                : (currentIndex + direction + validTargets.Count) % validTargets.Count;

            ulong targetClientId = validTargets[nextIndex];
            if (StartSpectating(targetClientId))
            {
                rogueHud?.SetDeathSpectatingTarget(FindPlayerDisplayName(targetClientId));
            }
        }

        private List<ulong> GetValidSpectateTargets(ulong localClientId)
        {
            List<ulong> validTargets = new List<ulong>();
            for (int i = 0; i < spectateAliveClientIds.Count; i++)
            {
                ulong candidateClientId = spectateAliveClientIds[i];
                if (candidateClientId == localClientId) continue;
                if (FindPlayerCameraTarget(candidateClientId) == null) continue;
                validTargets.Add(candidateClientId);
            }

            return validTargets;
        }

        private bool IsCurrentSpectateTargetValid(ulong localClientId)
        {
            if (currentSpectateTargetClientId == ulong.MaxValue || currentSpectateTargetClientId == localClientId) return false;
            if (!spectateAliveClientIds.Contains(currentSpectateTargetClientId)) return false;

            return FindPlayerCameraTarget(currentSpectateTargetClientId) != null;
        }

        private bool TrySelectSpectateTarget(IReadOnlyList<ulong> aliveClientIds, ulong localClientId, out ulong targetClientId, out string targetName)
        {
            targetClientId = ulong.MaxValue;
            targetName = string.Empty;
            if (aliveClientIds == null) return false;

            for (int i = 0; i < aliveClientIds.Count; i++)
            {
                ulong candidateClientId = aliveClientIds[i];
                if (candidateClientId == localClientId) continue;
                if (FindPlayerCameraTarget(candidateClientId) == null) continue;

                targetClientId = candidateClientId;
                targetName = FindPlayerDisplayName(candidateClientId);
                return true;
            }

            return false;
        }

        private ThirdPersonController GetLocalThirdPersonController()
        {
            NetworkObject localPlayerObject = NetworkManager.Singleton != null && NetworkManager.Singleton.LocalClient != null
                ? NetworkManager.Singleton.LocalClient.PlayerObject
                : null;

            return localPlayerObject != null ? localPlayerObject.GetComponent<ThirdPersonController>() : null;
        }

        private Transform FindPlayerCameraTarget(ulong clientId)
        {
            ThirdPersonController[] controllers = FindObjectsByType<ThirdPersonController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < controllers.Length; i++)
            {
                ThirdPersonController controller = controllers[i];
                if (controller == null || controller.CinemachineCameraTarget == null) continue;

                NetworkObject networkObject = controller.GetComponent<NetworkObject>();
                if (networkObject != null && networkObject.OwnerClientId == clientId)
                {
                    return controller.CinemachineCameraTarget.transform;
                }
            }

            return null;
        }

        private string FindPlayerDisplayName(ulong clientId)
        {
            ThirdPersonController[] controllers = FindObjectsByType<ThirdPersonController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < controllers.Length; i++)
            {
                ThirdPersonController controller = controllers[i];
                if (controller == null) continue;

                NetworkObject networkObject = controller.GetComponent<NetworkObject>();
                if (networkObject == null || networkObject.OwnerClientId != clientId) continue;

                PlayerStatsUI statsUI = controller.GetComponentInChildren<PlayerStatsUI>(true);
                string playerName = statsUI != null ? statsUI.GetPlayerName() : null;
                return string.IsNullOrWhiteSpace(playerName) ? $"Player {clientId}" : playerName;
            }

            return $"Player {clientId}";
        }

        private static string ExtractInteractKey(string interactPrompt)
        {
            if (string.IsNullOrWhiteSpace(interactPrompt)) return "E";

            int start = interactPrompt.IndexOf('(');
            int end = interactPrompt.IndexOf(')');
            if (start >= 0 && end > start)
            {
                return interactPrompt.Substring(start + 1, end - start - 1);
            }

            return interactPrompt;
        }

        #endregion
    }
}
#endif
