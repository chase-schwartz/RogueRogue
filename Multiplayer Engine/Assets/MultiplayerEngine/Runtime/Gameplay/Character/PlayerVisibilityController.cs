#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

namespace Ignitives.MultiplayerEngine
{
    public class PlayerVisibilityController : NetworkBehaviour
    {
        [SerializeField, Range(0.05f, 1f)] private float transparentAlpha = 0.16f;

        private Renderer[] renderers;
        private Material[][] originalSharedMaterials;
        private Material[][] activeTransparentMaterials;
        private bool[] originalRendererEnabled;
        private ShadowCastingMode[] originalShadowCastingModes;
        private Coroutine transparencyRoutine;
        private bool cachedRendererState;
        private bool transparencyActive;

        private void Awake()
        {
            CacheRendererState();
        }

        public override void OnNetworkSpawn()
        {
            base.OnNetworkSpawn();
            CacheRendererState();
        }

        public override void OnNetworkDespawn()
        {
            RestoreVisibility();
            base.OnNetworkDespawn();
        }

        private void OnDisable()
        {
            RestoreVisibility();
        }

        private void OnDestroy()
        {
            RestoreVisibility();
        }

        public void StartTemporaryTransparency(float duration)
        {
            if (duration <= 0f) return;

            CacheRendererState();

            if (transparencyRoutine != null)
            {
                StopCoroutine(transparencyRoutine);
                RestoreVisibility();
            }

            transparencyRoutine = StartCoroutine(TemporaryTransparencyRoutine(duration));
        }

        private IEnumerator TemporaryTransparencyRoutine(float duration)
        {
            ApplyTransparency();
            yield return new WaitForSeconds(duration);
            RestoreVisibility();
        }

        private void CacheRendererState()
        {
            if (cachedRendererState) return;

            renderers = GetComponentsInChildren<Renderer>(true);
            originalSharedMaterials = new Material[renderers.Length][];
            activeTransparentMaterials = new Material[renderers.Length][];
            originalRendererEnabled = new bool[renderers.Length];
            originalShadowCastingModes = new ShadowCastingMode[renderers.Length];

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer targetRenderer = renderers[i];
                if (targetRenderer == null) continue;

                originalSharedMaterials[i] = targetRenderer.sharedMaterials;
                originalRendererEnabled[i] = targetRenderer.enabled;
                originalShadowCastingModes[i] = targetRenderer.shadowCastingMode;
            }

            cachedRendererState = true;
        }

        private void ApplyTransparency()
        {
            if (renderers == null) return;

            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer targetRenderer = renderers[i];
                if (targetRenderer == null) continue;

                targetRenderer.enabled = originalRendererEnabled[i];
                targetRenderer.shadowCastingMode = ShadowCastingMode.Off;

                Material[] sourceMaterials = originalSharedMaterials[i];
                if (sourceMaterials == null || sourceMaterials.Length == 0) continue;

                Material[] transparentMaterials = new Material[sourceMaterials.Length];
                for (int materialIndex = 0; materialIndex < sourceMaterials.Length; materialIndex++)
                {
                    Material sourceMaterial = sourceMaterials[materialIndex];
                    transparentMaterials[materialIndex] = sourceMaterial != null
                        ? CreateTransparentMaterial(sourceMaterial)
                        : null;
                }

                activeTransparentMaterials[i] = transparentMaterials;
                targetRenderer.sharedMaterials = transparentMaterials;
            }

            transparencyActive = true;
        }

        private Material CreateTransparentMaterial(Material sourceMaterial)
        {
            Material material = new Material(sourceMaterial);

            if (material.HasProperty("_BaseColor"))
            {
                Color baseColor = sourceMaterial.GetColor("_BaseColor");
                baseColor.a = transparentAlpha;
                material.SetColor("_BaseColor", baseColor);
            }

            if (material.HasProperty("_Color"))
            {
                Color color = sourceMaterial.HasProperty("_Color") ? sourceMaterial.GetColor("_Color") : Color.white;
                color.a = transparentAlpha;
                material.SetColor("_Color", color);
            }

            ConfigureTransparentMaterial(material);
            return material;
        }

        private void ConfigureTransparentMaterial(Material material)
        {
            if (material == null) return;

            if (material.HasProperty("_Surface")) material.SetFloat("_Surface", 1f);
            if (material.HasProperty("_Blend")) material.SetFloat("_Blend", 0f);
            if (material.HasProperty("_AlphaClip")) material.SetFloat("_AlphaClip", 0f);
            if (material.HasProperty("_SrcBlend")) material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (material.HasProperty("_DstBlend")) material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (material.HasProperty("_ZWrite")) material.SetFloat("_ZWrite", 0f);

            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.DisableKeyword("_ALPHATEST_ON");
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        private void RestoreVisibility()
        {
            if (!transparencyActive && transparencyRoutine == null) return;

            if (transparencyRoutine != null)
            {
                StopCoroutine(transparencyRoutine);
                transparencyRoutine = null;
            }

            if (renderers != null && originalSharedMaterials != null)
            {
                for (int i = 0; i < renderers.Length; i++)
                {
                    Renderer targetRenderer = renderers[i];
                    if (targetRenderer == null) continue;

                    targetRenderer.sharedMaterials = originalSharedMaterials[i];
                    targetRenderer.enabled = originalRendererEnabled[i];
                    targetRenderer.shadowCastingMode = originalShadowCastingModes[i];
                }
            }

            DestroyTransparentMaterials();

            transparencyActive = false;
        }

        private void DestroyTransparentMaterials()
        {
            if (activeTransparentMaterials == null) return;

            for (int i = 0; i < activeTransparentMaterials.Length; i++)
            {
                Material[] materials = activeTransparentMaterials[i];
                if (materials == null) continue;

                for (int materialIndex = 0; materialIndex < materials.Length; materialIndex++)
                {
                    Material material = materials[materialIndex];
                    if (material == null) continue;

                    Destroy(material);
                }

                activeTransparentMaterials[i] = null;
            }
        }
    }
}
#endif
