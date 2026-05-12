#if UNITY_SERVICES || STEAM_SERVICES
using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Ignitives.MultiplayerEngine
{
    public class RogueUpgradeSelectionView : MonoBehaviour
    {
        [Serializable]
        private sealed class UpgradeCard
        {
            public GameObject root;
            public Button button;
            public TMP_Text nameText;
            public TMP_Text shortLabelText;
            public TMP_Text descriptionText;
            public TMP_Text iconText;
            public TMP_Text categoryText;
            public Image accentImage;
            public Image glowImage;
            public Image iconBadgeImage;
            public RogueUpgradeCardView cardView;
        }

        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private UpgradeCard[] cards = Array.Empty<UpgradeCard>();
        [SerializeField] private float initialHoverSuppressMoveThreshold = 0.5f;
        [SerializeField] private bool logUpgradeSelectionDiagnostics;

        private bool submitted;
        private bool initialized;
        private bool suppressHoverUntilPointerMoves;
        private Vector2 pointerPositionOnShow;
        private RogueUpgradeCardView hoveredCard;
        private Selectable firstSelectable;
        public Selectable FirstSelectable => firstSelectable;
        public bool IsVisible => gameObject.activeSelf && gameObject.activeInHierarchy && canvasGroup != null && canvasGroup.alpha > 0.99f;

        private void Awake()
        {
            if (initialized) return;

            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }

            SetVisible(false);
            initialized = true;
        }

        public void Show(SpawnManager spawnManager, IReadOnlyList<RoundUpgradeChoice> choices, Action<RoundUpgradeChoice> onSelected)
        {
            EnsureInitializedForShow();
            DebugLog($"Show entry activeSelf={gameObject.activeSelf} activeInHierarchy={gameObject.activeInHierarchy} choices={choices?.Count ?? 0} cards={cards?.Length ?? 0}");
            ForceVisible();
            submitted = false;
            firstSelectable = null;
            hoveredCard = null;
            suppressHoverUntilPointerMoves = true;
            pointerPositionOnShow = Input.mousePosition;

            if (cards == null || cards.Length == 0)
            {
                DebugLog("Show rejected: no cards are assigned.");
                return;
            }

            int choiceIndex = 0;
            for (int i = 0; i < cards.Length; i++)
            {
                UpgradeCard card = cards[i];
                if (!IsCardUsable(card, i))
                {
                    continue;
                }

                bool hasChoice = choices != null && choiceIndex < choices.Count;
                if (card.root != null)
                {
                    card.root.SetActive(hasChoice);
                }

                if (!hasChoice)
                {
                    card.cardView?.ResetVisualState();
                    continue;
                }

                RoundUpgradeChoice choice = choices[choiceIndex++];
                if (!RoundUpgradeCatalog.TryGetDefinition(choice, out RoundUpgradeDefinition definition))
                {
                    if (card.root != null)
                    {
                        card.root.SetActive(false);
                    }
                    card.cardView?.ResetVisualState();
                    continue;
                }

                BindCard(card, definition, onSelected);
                if (firstSelectable == null && card.button != null)
                {
                    firstSelectable = card.button;
                }
            }

            SetCardsInteractable(true);
            ResetCardHoverStates();
            ForceVisible();
            transform.SetAsLastSibling();
            if (!gameObject.activeInHierarchy)
            {
                DebugLog($"Show failed active hierarchy check. Parent chain: {BuildParentChainDiagnostics()}");
            }

            DebugLog($"Show exit activeSelf={gameObject.activeSelf} activeInHierarchy={gameObject.activeInHierarchy} alpha={(canvasGroup != null ? canvasGroup.alpha : -1f)} firstSelectable={(firstSelectable != null ? firstSelectable.name : "<null>")}");
        }

        public void Hide()
        {
            DebugLog($"Hide called activeSelf={gameObject.activeSelf} alpha={(canvasGroup != null ? canvasGroup.alpha : -1f)}");
            submitted = false;
            suppressHoverUntilPointerMoves = false;
            hoveredCard = null;
            ResetCardHoverStates();
            SetVisible(false);
        }

        public void RequestCardHover(RogueUpgradeCardView cardView)
        {
            if (submitted || cardView == null) return;
            if (suppressHoverUntilPointerMoves) return;
            if (hoveredCard == cardView) return;

            SetHoveredCard(cardView);
        }

        public void ClearCardHover(RogueUpgradeCardView cardView)
        {
            if (hoveredCard != cardView) return;

            hoveredCard = null;
            cardView.SetHoverState(false);
        }

        private void Update()
        {
            if (!suppressHoverUntilPointerMoves) return;

            Vector2 currentPointerPosition = Input.mousePosition;
            if ((currentPointerPosition - pointerPositionOnShow).sqrMagnitude >= initialHoverSuppressMoveThreshold * initialHoverSuppressMoveThreshold)
            {
                suppressHoverUntilPointerMoves = false;
            }
        }

        private void BindCard(UpgradeCard card, RoundUpgradeDefinition definition, Action<RoundUpgradeChoice> onSelected)
        {
            if (card.nameText != null)
            {
                card.nameText.text = definition.DisplayName;
            }

            if (card.shortLabelText != null)
            {
                card.shortLabelText.text = GetCategory(definition.Choice);
                card.shortLabelText.color = GetAccentColor(definition.Choice);
            }

            if (card.descriptionText != null)
            {
                card.descriptionText.text = definition.Description;
            }

            if (card.iconText != null)
            {
                card.iconText.text = GetIcon(definition.Choice);
                card.iconText.color = GetAccentColor(definition.Choice);
            }

            if (card.categoryText != null)
            {
                card.categoryText.text = definition.ShortLabel;
                card.categoryText.color = GetAccentColor(definition.Choice);
            }

            if (card.accentImage != null)
            {
                card.accentImage.color = GetAccentColor(definition.Choice);
            }

            if (card.glowImage != null)
            {
                Color glowColor = GetAccentColor(definition.Choice);
                glowColor.a = 0f;
                card.glowImage.color = glowColor;
            }

            if (card.iconBadgeImage != null)
            {
                Color badgeColor = Color.Lerp(new Color(0.02f, 0.045f, 0.055f, 1f), GetAccentColor(definition.Choice), 0.22f);
                badgeColor.a = 0.94f;
                card.iconBadgeImage.color = badgeColor;
            }

            card.cardView?.Initialize(this);
            card.cardView?.SetAccentColor(GetAccentColor(definition.Choice));
            card.cardView?.ResetVisualState();

            if (card.button == null) return;

            card.button.onClick.RemoveAllListeners();
            card.button.interactable = true;
            card.button.onClick.AddListener(() =>
            {
                if (submitted) return;

                submitted = true;
                SetCardsInteractable(false);
                onSelected?.Invoke(definition.Choice);
            });
        }

        private void SetCardsInteractable(bool interactable)
        {
            if (cards == null) return;

            foreach (UpgradeCard card in cards)
            {
                if (card.button != null)
                {
                    card.button.interactable = interactable;
                }
            }
        }

        private void SetHoveredCard(RogueUpgradeCardView cardView)
        {
            hoveredCard = cardView;
            if (cards == null) return;

            foreach (UpgradeCard card in cards)
            {
                if (card.cardView == null) continue;

                card.cardView.SetHoverState(card.cardView == hoveredCard);
            }
        }

        private void ResetCardHoverStates()
        {
            if (cards == null) return;

            foreach (UpgradeCard card in cards)
            {
                card.cardView?.Initialize(this);
                card.cardView?.ResetVisualState();
            }
        }

        private void SetVisible(bool visible)
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = visible ? 1f : 0f;
                canvasGroup.interactable = visible;
                canvasGroup.blocksRaycasts = visible;
            }
        }

        private void ForceVisible()
        {
            gameObject.SetActive(true);

            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
                canvasGroup.interactable = true;
                canvasGroup.blocksRaycasts = true;
            }
        }

        private string BuildParentChainDiagnostics()
        {
            Transform current = transform;
            List<string> entries = new List<string>();
            while (current != null)
            {
                entries.Add($"{current.name}(self={current.gameObject.activeSelf}, hierarchy={current.gameObject.activeInHierarchy})");
                current = current.parent;
            }

            return string.Join(" <- ", entries);
        }

        private void EnsureInitializedForShow()
        {
            if (initialized) return;

            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }

            initialized = true;
        }

        private bool IsCardUsable(UpgradeCard card, int index)
        {
            bool usable = card != null && card.root != null && card.button != null && card.nameText != null && card.descriptionText != null;
            if (!usable)
            {
                DebugLog($"Card {index} invalid root={card?.root != null} button={card?.button != null} name={card?.nameText != null} desc={card?.descriptionText != null}");
            }

            return usable;
        }

        private void DebugLog(string message)
        {
            if (!logUpgradeSelectionDiagnostics) return;
            Debug.Log($"[UpgradeSelection] {message}", this);
        }

        private static Color GetAccentColor(RoundUpgradeChoice choice)
        {
            return choice switch
            {
                RoundUpgradeChoice.MoveSpeed or RoundUpgradeChoice.SprintSpeed or RoundUpgradeChoice.JumpHeight or RoundUpgradeChoice.ExtraJump or RoundUpgradeChoice.MoonBoots => new Color(0.42f, 0.68f, 1f, 1f),
                RoundUpgradeChoice.Pellet or RoundUpgradeChoice.FasterReload or RoundUpgradeChoice.AmmoRegen or RoundUpgradeChoice.KillReload => new Color(0.92f, 0.22f, 0.22f, 1f),
                RoundUpgradeChoice.MaxHealth or RoundUpgradeChoice.ReviveToken or RoundUpgradeChoice.UnarmedRegen => new Color(0.28f, 0.82f, 0.44f, 1f),
                RoundUpgradeChoice.GlassCannon or RoundUpgradeChoice.UnluckyPower or RoundUpgradeChoice.Zooooomm or RoundUpgradeChoice.RecklessShotgun => new Color(0.72f, 0.38f, 1f, 1f),
                RoundUpgradeChoice.TinyBean or RoundUpgradeChoice.BigBean or RoundUpgradeChoice.HeadStart or RoundUpgradeChoice.StartInvisible => new Color(1f, 0.8313726f, 0.3529412f, 1f),
                RoundUpgradeChoice.Dash or RoundUpgradeChoice.Shockwave or RoundUpgradeChoice.Fireball => new Color(0.36f, 0.56f, 0.72f, 1f),
                _ => new Color(0.82f, 0.9f, 0.96f, 1f)
            };
        }

        private static string GetCategory(RoundUpgradeChoice choice)
        {
            return choice switch
            {
                RoundUpgradeChoice.MoveSpeed or RoundUpgradeChoice.SprintSpeed or RoundUpgradeChoice.JumpHeight or RoundUpgradeChoice.ExtraJump or RoundUpgradeChoice.MoonBoots => "MOVEMENT",
                RoundUpgradeChoice.GlassCannon or RoundUpgradeChoice.UnluckyPower or RoundUpgradeChoice.Zooooomm or RoundUpgradeChoice.RecklessShotgun => "CURSED",
                RoundUpgradeChoice.MaxHealth or RoundUpgradeChoice.ReviveToken or RoundUpgradeChoice.UnarmedRegen => "SURVIVAL",
                RoundUpgradeChoice.Pellet or RoundUpgradeChoice.FasterReload or RoundUpgradeChoice.AmmoRegen or RoundUpgradeChoice.KillReload => "OFFENSE",
                RoundUpgradeChoice.TinyBean or RoundUpgradeChoice.BigBean or RoundUpgradeChoice.HeadStart or RoundUpgradeChoice.StartInvisible => "SPECIAL",
                RoundUpgradeChoice.Dash or RoundUpgradeChoice.Shockwave or RoundUpgradeChoice.Fireball => "ACTIVE",
                _ => "AUGMENT"
            };
        }

        private static string GetIcon(RoundUpgradeChoice choice)
        {
            return choice switch
            {
                RoundUpgradeChoice.MoveSpeed or RoundUpgradeChoice.SprintSpeed => ">>",
                RoundUpgradeChoice.JumpHeight or RoundUpgradeChoice.ExtraJump or RoundUpgradeChoice.MoonBoots => "^",
                RoundUpgradeChoice.GlassCannon or RoundUpgradeChoice.UnluckyPower or RoundUpgradeChoice.Zooooomm => "!",
                RoundUpgradeChoice.MaxHealth or RoundUpgradeChoice.ReviveToken or RoundUpgradeChoice.UnarmedRegen => "+",
                RoundUpgradeChoice.Pellet or RoundUpgradeChoice.RecklessShotgun => "*",
                RoundUpgradeChoice.FasterReload or RoundUpgradeChoice.AmmoRegen or RoundUpgradeChoice.KillReload => "##",
                RoundUpgradeChoice.StartInvisible or RoundUpgradeChoice.HeadStart => "[]",
                RoundUpgradeChoice.Dash or RoundUpgradeChoice.Shockwave or RoundUpgradeChoice.Fireball => "F",
                RoundUpgradeChoice.TinyBean or RoundUpgradeChoice.BigBean => "<>",
                _ => "+"
            };
        }
    }
}
#endif
