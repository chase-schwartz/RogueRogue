#if UNITY_SERVICES || STEAM_SERVICES
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Ignitives.MultiplayerEngine
{
    public class RogueUpgradeCardView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerMoveHandler
    {
        [SerializeField] private float hoverScale = 1.15f;
        [SerializeField] private float hoverLift = 34f;
        [SerializeField] private float animationSpeed = 12f;
        [SerializeField] private Image glowImage;
        [SerializeField] private Image iconBadgeImage;
        [SerializeField] private Outline outline;
        [SerializeField] private Image cardBodyImage;
        [SerializeField] private Material shineMaterialTemplate;
        [SerializeField] private float hoverGlowAlpha;
        [SerializeField] private Vector2 hoverOutlineDistance = Vector2.zero;

        private static readonly int ShineColorA = Shader.PropertyToID("_Color_A");
        private static readonly int ShineColorB = Shader.PropertyToID("_Color_B");
        private static readonly int ShineCycleTime = Shader.PropertyToID("_CycleTime");
        private static readonly int ShineWaveSpeed = Shader.PropertyToID("_WaveSpeed");
        private static readonly int ShineThickness = Shader.PropertyToID("_Thickness");
        private static readonly int ShineSoftness = Shader.PropertyToID("_Softness");
        private static readonly int ShineRotation = Shader.PropertyToID("_Rotation");
        private static readonly int ShineOverwriteColor = Shader.PropertyToID("_OVERWRITE_COLOR");

        private RectTransform rectTransform;
        private Vector2 baseAnchoredPosition;
        private int baseSiblingIndex;
        private bool hoverActive;
        private bool initialized;
        private Material originalCardBodyMaterial;
        private Material shineMaterialInstance;
        private RogueUpgradeSelectionView owner;

        public bool IsHovered => hoverActive;
        public float HoverScale => hoverScale;
        public float HoverLift => hoverLift;
        public float AnimationSpeed => animationSpeed;

        public void Initialize(RogueUpgradeSelectionView selectionView)
        {
            owner = selectionView;
            EnsureInitialized();
        }

        public void ResetVisualState()
        {
            EnsureInitialized();
            SetHoverImmediate(false);
            transform.SetSiblingIndex(baseSiblingIndex);
        }

        public void SetHoverState(bool value)
        {
            EnsureInitialized();
            hoverActive = value;
            if (hoverActive)
            {
                transform.SetAsLastSibling();
            }
            else
            {
                transform.SetSiblingIndex(baseSiblingIndex);
            }

            ApplyShineMaterial(hoverActive);
        }

        public void SetAccentColor(Color accentColor)
        {
            if (glowImage != null)
            {
                Color legacyGlowColor = accentColor;
                legacyGlowColor.a = 0f;
                glowImage.color = legacyGlowColor;
            }

            if (iconBadgeImage != null)
            {
                Color badgeColor = Color.Lerp(new Color(0.02f, 0.045f, 0.055f, 1f), accentColor, 0.22f);
                badgeColor.a = 0.94f;
                iconBadgeImage.color = badgeColor;
            }

            if (outline != null)
            {
                Color outlineColor = accentColor;
                outlineColor.a = 0f;
                outline.effectColor = outlineColor;
                outline.effectDistance = Vector2.zero;
            }

            ConfigureShine(accentColor);
        }

        public void SetBasePose(Vector2 anchoredPosition)
        {
            EnsureInitialized();
            baseAnchoredPosition = anchoredPosition;
            rectTransform.anchoredPosition = anchoredPosition;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            owner?.RequestCardHover(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            owner?.ClearCardHover(this);
        }

        public void OnPointerMove(PointerEventData eventData)
        {
            owner?.RequestCardHover(this);
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            ResetVisualState();
        }

        private void Update()
        {
            EnsureInitialized();

            Vector3 targetScale = hoverActive ? Vector3.one * hoverScale : Vector3.one;
            Vector2 targetPosition = baseAnchoredPosition + (hoverActive ? Vector2.up * hoverLift : Vector2.zero);
            float t = 1f - Mathf.Exp(-animationSpeed * Time.unscaledDeltaTime);

            rectTransform.localScale = Vector3.Lerp(rectTransform.localScale, targetScale, t);
            rectTransform.anchoredPosition = Vector2.Lerp(rectTransform.anchoredPosition, targetPosition, t);
            if (glowImage != null)
            {
                Color color = glowImage.color;
                color.a = 0f;
                glowImage.color = color;
            }

            if (outline != null)
            {
                outline.effectDistance = Vector2.zero;
            }
        }

        private void EnsureInitialized()
        {
            if (initialized) return;

            rectTransform = transform as RectTransform;
            if (rectTransform == null) return;

            if (outline == null)
            {
                outline = GetComponent<Outline>();
            }

            if (cardBodyImage == null)
            {
                cardBodyImage = GetComponent<Image>();
            }

            if (cardBodyImage != null)
            {
                originalCardBodyMaterial = cardBodyImage.material;
            }

            baseAnchoredPosition = rectTransform.anchoredPosition;
            baseSiblingIndex = transform.GetSiblingIndex();
            initialized = true;
        }

        private void SetHoverImmediate(bool value)
        {
            hoverActive = value;
            rectTransform.localScale = value ? Vector3.one * hoverScale : Vector3.one;
            rectTransform.anchoredPosition = baseAnchoredPosition + (value ? Vector2.up * hoverLift : Vector2.zero);

            if (glowImage != null)
            {
                Color color = glowImage.color;
                color.a = 0f;
                glowImage.color = color;
            }

            if (outline != null)
            {
                outline.effectDistance = Vector2.zero;
            }

            ApplyShineMaterial(value);
        }

        private void ConfigureShine(Color accentColor)
        {
            if (shineMaterialTemplate == null) return;

            if (shineMaterialInstance == null)
            {
                shineMaterialInstance = new Material(shineMaterialTemplate)
                {
                    name = $"{name}_CardBody_Shine_Instance"
                };
            }

            Color shineColor = BoostShineColor(Color.Lerp(Color.white, accentColor, 0.7f), 6f);
            Color secondaryColor = BoostShineColor(accentColor, 7.5f);
            shineColor.a = 1f;
            secondaryColor.a = 1f;

            if (shineMaterialInstance.HasProperty(ShineColorA))
            {
                shineMaterialInstance.SetColor(ShineColorA, shineColor);
            }

            if (shineMaterialInstance.HasProperty(ShineColorB))
            {
                shineMaterialInstance.SetColor(ShineColorB, secondaryColor);
            }

            if (shineMaterialInstance.HasProperty(ShineCycleTime))
            {
                shineMaterialInstance.SetFloat(ShineCycleTime, 0.72f);
            }

            if (shineMaterialInstance.HasProperty(ShineWaveSpeed))
            {
                shineMaterialInstance.SetFloat(ShineWaveSpeed, 1.25f);
            }

            if (shineMaterialInstance.HasProperty(ShineThickness))
            {
                shineMaterialInstance.SetFloat(ShineThickness, 0.48f);
            }

            if (shineMaterialInstance.HasProperty(ShineSoftness))
            {
                shineMaterialInstance.SetFloat(ShineSoftness, 0.03f);
            }

            if (shineMaterialInstance.HasProperty(ShineRotation))
            {
                shineMaterialInstance.SetFloat(ShineRotation, 2.35f);
            }

            if (shineMaterialInstance.HasProperty(ShineOverwriteColor))
            {
                shineMaterialInstance.SetFloat(ShineOverwriteColor, 0f);
            }

            shineMaterialInstance.DisableKeyword("_OVERWRITE_COLOR");
            ApplyShineMaterial(hoverActive);
        }

        private static Color BoostShineColor(Color color, float brightness)
        {
            color.r = Mathf.Min(color.r * brightness, 12f);
            color.g = Mathf.Min(color.g * brightness, 12f);
            color.b = Mathf.Min(color.b * brightness, 12f);
            color.a = 1f;
            return color;
        }

        private void ApplyShineMaterial(bool enabled)
        {
            if (cardBodyImage == null) return;

            cardBodyImage.material = enabled && shineMaterialInstance != null ? shineMaterialInstance : originalCardBodyMaterial;
        }
    }
}
#endif
