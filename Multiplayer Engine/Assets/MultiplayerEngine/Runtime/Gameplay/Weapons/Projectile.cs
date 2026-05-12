#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections;
using Unity.Netcode;
using UnityEngine;
namespace Ignitives.MultiplayerEngine
{
    public class Projectile : MonoBehaviour
    {
        [SerializeField] private int damage = 10;
        [SerializeField] private GameObject characterHitEffectPrefab;
        [SerializeField] private GameObject worldHitEffectPrefab;
        [SerializeField, HideInInspector] private GameObject hitEffectPrefab;
        [SerializeField] private AudioClip characterImpactAudioClip;
        [SerializeField] private AudioClip worldImpactAudioClip;
        [SerializeField] private float maxLifetime = 5f;

        public int Damage => damage;

        private TrailRenderer trailRenderer;
        private Coroutine moveCoroutine;

        private void Awake()
        {
            trailRenderer = GetComponent<TrailRenderer>();
        }

        /// <summary>
        /// Clears the trail renderer. Call before reusing from pool.
        /// </summary>
        public void ClearTrail()
        {
            if (trailRenderer != null)
                trailRenderer.Clear();
        }

        public void MoveTo(Vector3 target, float speed, System.Action<Projectile> onArrive, GameObject hitObject = null, Vector3 hitNormal = default)
        {
            if (moveCoroutine != null)
                StopCoroutine(moveCoroutine);
            moveCoroutine = StartCoroutine(MoveRoutine(target, speed, onArrive, hitObject, hitNormal));
        }

        private IEnumerator MoveRoutine(Vector3 target, float speed, System.Action<Projectile> onArrive, GameObject hitObject, Vector3 hitNormal)
        {
            float elapsedTime = 0f;

            while (Vector3.Distance(transform.position, target) > 0.1f)
            {
                transform.position = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
                elapsedTime += Time.deltaTime;

                // Safety timeout to prevent stuck projectiles
                if (elapsedTime > maxLifetime)
                {
                    break;
                }

                yield return null;
            }

            // Spawn hit effect if assigned
            bool isCharacterHit = IsCharacterHit(hitObject);
            GameObject impactEffectPrefab = GetImpactEffectPrefab(hitObject);
            if (impactEffectPrefab != null)
            {
                Quaternion impactRotation = hitNormal.sqrMagnitude > 0.0001f
                    ? Quaternion.LookRotation(hitNormal)
                    : Quaternion.identity;
                GameObject effect = Instantiate(impactEffectPrefab, transform.position, impactRotation);
                foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>())
                {
                    particleSystem.Play(true);
                }
                Destroy(effect, 2f);
            }
            AudioClip impactAudioClip = GetImpactAudioClip(isCharacterHit);
            if (impactAudioClip != null)
                AudioSource.PlayClipAtPoint(impactAudioClip, transform.position);

            onArrive?.Invoke(this);
        }

        private GameObject GetImpactEffectPrefab(GameObject hitObject)
        {
            if (IsCharacterHit(hitObject))
                return characterHitEffectPrefab != null ? characterHitEffectPrefab : hitEffectPrefab;

            return worldHitEffectPrefab;
        }

        private AudioClip GetImpactAudioClip(bool isCharacterHit)
        {
            return isCharacterHit ? characterImpactAudioClip : worldImpactAudioClip;
        }

        private static bool IsCharacterHit(GameObject hitObject)
        {
            if (hitObject == null) return false;

            if (HasCharacterMarker(hitObject))
                return true;

            Transform hitTransform = hitObject.transform;
            if (hitTransform.root != null && HasCharacterMarker(hitTransform.root.gameObject))
                return true;

            NetworkObject[] parentNetworkObjects = hitObject.GetComponentsInParent<NetworkObject>(true);
            if (parentNetworkObjects == null || parentNetworkObjects.Length == 0)
                return false;

            foreach (NetworkObject parentNetworkObject in parentNetworkObjects)
            {
                if (parentNetworkObject == null)
                    continue;

                if (parentNetworkObject.IsPlayerObject)
                    return true;

                GameObject networkRoot = parentNetworkObject.gameObject;
                if (HasCharacterMarker(networkRoot) ||
                    networkRoot.GetComponentInChildren<HealthManager>() != null ||
                    networkRoot.GetComponentInChildren<DamageEffect>() != null ||
                    networkRoot.GetComponentInChildren<ShootableTestDummy>() != null)
                    return true;
            }

            return false;
        }

        private static bool HasCharacterMarker(GameObject target)
        {
            if (target == null) return false;

            return target.GetComponent<HealthManager>() != null ||
                   target.GetComponent<DamageEffect>() != null ||
                   target.GetComponent<ShootableTestDummy>() != null ||
                   target.GetComponentInParent<HealthManager>() != null ||
                   target.GetComponentInParent<DamageEffect>() != null ||
                   target.GetComponentInParent<ShootableTestDummy>() != null;
        }
    }
}
#endif
