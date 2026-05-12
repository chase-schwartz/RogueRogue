#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Ignitives.MultiplayerEngine
{
    public class PlayerActiveAbilityController : NetworkBehaviour
    {
        [Header("Shared")]
        [SerializeField] private float defaultCooldownSeconds = 20f;

        [Header("Dash")]
        [SerializeField] private float dashCooldownSeconds = 20f;
        [SerializeField] private float dashDistance = 7f;
        [SerializeField] private float dashDuration = 0.2f;

        [Header("Shockwave")]
        [SerializeField] private float shockwaveCooldownSeconds = 20f;
        [SerializeField] private float shockwaveRadius = 5.5f;
        [SerializeField] private float shockwavePushDistance = 7f;
        [SerializeField] private float shockwavePushDuration = 0.28f;
        [SerializeField] private float shockwaveUpwardLift = 0.35f;
        [SerializeField] private GameObject shockwaveEffectPrefab;
        [SerializeField] private float shockwaveEffectScale = 18f;
        [SerializeField] private float shockwaveEffectLifetime = 2f;

        [Header("Fireball")]
        [SerializeField] private float fireballCooldownSeconds = 20f;
        [SerializeField] private GameObject fireballFlightEffectPrefab;
        [SerializeField] private GameObject fireballImpactEffectPrefab;
        [SerializeField] private float fireballMaxDistance = 100f;
        [SerializeField] private float fireballSpeed = 15f;
        [SerializeField] private float fireballSphereRadius = 0.25f;
        [SerializeField] private bool fireballExplodesAtMaxRange;
        [SerializeField] private LayerMask fireballCollisionMask = ~0;
        [SerializeField] private float fireballExplosionRadius = 3.5f;
        [SerializeField] private float fireballInnerFullDamageRadius = 0.75f;
        [SerializeField] private int fireballMaxDamage = 50;
        [SerializeField] private int fireballMinDamage = 25;
        [SerializeField] private int fireballBurnDamage = 1;
        [SerializeField] private float fireballBurnTickInterval = 1f;
        [SerializeField] private float fireballBurnDuration = 10f;
        [SerializeField] private bool debugFireballBurnLogs;
        [SerializeField] private float fireballImpactEffectLifetime = 2.5f;
        [SerializeField] private float fireballFlightFadeDelay = 1.5f;
        [SerializeField] private float fireballVisualFallbackGraceSeconds = 2f;
        [SerializeField] private float fireballVisualFallbackSafetySeconds = 2f;

        private sealed class FireballVisualInstance
        {
            public GameObject Effect;
            public Coroutine Routine;
            public Vector3 StartPoint;
            public Vector3 Direction;
            public float Speed;
            public float MaxDistance;
        }

        private readonly Dictionary<HealthManager, Coroutine> playerBurnRoutines = new Dictionary<HealthManager, Coroutine>();
        private readonly Dictionary<ShootableTestDummy, Coroutine> dummyBurnRoutines = new Dictionary<ShootableTestDummy, Coroutine>();
        private readonly Dictionary<int, FireballVisualInstance> fireballVisuals = new Dictionary<int, FireballVisualInstance>();
        private InputManager inputManager;
        private PlayerUpgradeState upgradeState;
        private HealthManager healthManager;
        private CharacterController characterController;
        private Coroutine dashRoutine;
        private int nextFireballVisualId;

        private void Awake()
        {
            inputManager = GetComponent<InputManager>();
            upgradeState = GetComponent<PlayerUpgradeState>();
            healthManager = GetComponent<HealthManager>();
            characterController = GetComponent<CharacterController>();
        }

        private void Update()
        {
            if (!IsOwner || !CanReadLocalAbilityInput()) return;
            if (Keyboard.current == null || !Keyboard.current.fKey.wasPressedThisFrame) return;
            if (upgradeState == null || upgradeState.SelectedActiveAbilityValue == ActiveAbilityType.None) return;
            if (GetRemainingCooldownSeconds() > 0f) return;

            Camera camera = Camera.main;
            Vector3 aimOrigin = camera != null ? camera.transform.position : transform.position + Vector3.up;
            Vector3 aimDirection = camera != null ? camera.transform.forward : transform.forward;
            Vector3 dashDirection = ResolveDashDirection(camera);
            RequestUseActiveAbilityRpc(aimOrigin, aimDirection, dashDirection);
        }

        public float GetRemainingCooldownSeconds()
        {
            if (upgradeState == null) return 0f;

            double now = NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
            return Mathf.Max(0f, (float)(upgradeState.ActiveAbilityReadyNetworkTimeValue - now));
        }

        private bool CanReadLocalAbilityInput()
        {
            if (inputManager == null || !inputManager.enabled) return false;
            if (healthManager != null && (healthManager.IsDead || !healthManager.ControlsEnabled)) return false;
            if (GameplayUIManager.Instance != null && GameplayUIManager.Instance.IsGameplayInputSuppressed) return false;

            return true;
        }

        private Vector3 ResolveDashDirection(Camera camera)
        {
            Vector2 move = inputManager != null ? inputManager.move : Vector2.zero;
            Vector3 forward = camera != null ? camera.transform.forward : transform.forward;
            Vector3 right = camera != null ? camera.transform.right : transform.right;
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            Vector3 moveDirection = (forward * move.y) + (right * move.x);
            if (moveDirection.sqrMagnitude > 0.01f)
            {
                return moveDirection.normalized;
            }

            return forward.sqrMagnitude > 0.01f ? forward.normalized : transform.forward;
        }

        [Rpc(SendTo.Server)]
        private void RequestUseActiveAbilityRpc(Vector3 aimOrigin, Vector3 aimDirection, Vector3 requestedDashDirection, RpcParams rpcParams = default)
        {
            if (NetworkObject == null || rpcParams.Receive.SenderClientId != NetworkObject.OwnerClientId) return;
            if (!CanUseActiveAbilityServer()) return;

            ActiveAbilityType abilityType = upgradeState.SelectedActiveAbilityValue;
            double now = NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
            if (now < upgradeState.ActiveAbilityReadyNetworkTimeValue) return;

            float cooldownSeconds = GetCooldownSeconds(abilityType);
            upgradeState.SetActiveAbilityCooldownReadyTime(now + cooldownSeconds);

            switch (abilityType)
            {
                case ActiveAbilityType.Dash:
                    ExecuteDashServer(requestedDashDirection);
                    break;
                case ActiveAbilityType.Shockwave:
                    ExecuteShockwaveServer();
                    break;
                case ActiveAbilityType.Fireball:
                    ExecuteFireballServer(aimOrigin, aimDirection);
                    break;
            }
        }

        private bool CanUseActiveAbilityServer()
        {
            if (!IsServer || upgradeState == null) return false;
            if (upgradeState.SelectedActiveAbilityValue == ActiveAbilityType.None) return false;
            if (healthManager != null && (healthManager.IsDead || !healthManager.ControlsEnabled)) return false;

            return true;
        }

        private float GetCooldownSeconds(ActiveAbilityType abilityType)
        {
            return abilityType switch
            {
                ActiveAbilityType.Dash => dashCooldownSeconds,
                ActiveAbilityType.Shockwave => shockwaveCooldownSeconds,
                ActiveAbilityType.Fireball => fireballCooldownSeconds,
                _ => defaultCooldownSeconds
            };
        }

        private void ExecuteDashServer(Vector3 requestedDirection)
        {
            Vector3 direction = requestedDirection;
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f)
            {
                direction = transform.forward;
                direction.y = 0f;
            }

            if (direction.sqrMagnitude < 0.01f) return;

            ApplyApprovedDashRpc(NetworkObject.OwnerClientId, direction.normalized, dashDistance, dashDuration);
        }

        public void ApplyShockwavePushServer(Vector3 direction, float distance, float duration, float upwardLift)
        {
            if (!IsServer || NetworkObject == null) return;

            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f) return;

            ApplyApprovedPushRpc(NetworkObject.OwnerClientId, direction.normalized, distance, duration, upwardLift);
        }

        [Rpc(SendTo.Everyone)]
        private void ApplyApprovedDashRpc(ulong targetClientId, Vector3 direction, float distance, float duration)
        {
            if (!IsOwner || NetworkManager == null || NetworkManager.LocalClientId != targetClientId) return;
            StartMovementImpulse(direction, distance, duration, 0f);
        }

        [Rpc(SendTo.Everyone)]
        private void ApplyApprovedPushRpc(ulong targetClientId, Vector3 direction, float distance, float duration, float upwardLift)
        {
            if (!IsOwner || NetworkManager == null || NetworkManager.LocalClientId != targetClientId) return;
            StartMovementImpulse(direction, distance, duration, upwardLift);
        }

        private void StartMovementImpulse(Vector3 direction, float distance, float duration, float upwardLift)
        {
            if (dashRoutine != null)
            {
                StopCoroutine(dashRoutine);
            }

            dashRoutine = StartCoroutine(MovementImpulseRoutine(direction.normalized, distance, duration, upwardLift));
        }

        private IEnumerator MovementImpulseRoutine(Vector3 direction, float distance, float durationSeconds, float upwardLift)
        {
            float duration = Mathf.Max(0.05f, durationSeconds);
            float speed = Mathf.Max(0f, distance) / duration;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                float step = Mathf.Min(Time.deltaTime, duration - elapsed);
                Vector3 displacement = direction * (speed * step);
                if (upwardLift > 0f)
                {
                    displacement.y += upwardLift * step / duration;
                }

                MoveCharacter(displacement);
                elapsed += step;
                yield return null;
            }

            dashRoutine = null;
        }

        private void ExecuteShockwaveServer()
        {
            Vector3 origin = transform.position;
            SpawnShockwaveEffectRpc(origin);

            Collider[] colliders = Physics.OverlapSphere(origin, shockwaveRadius, ~0, QueryTriggerInteraction.Ignore);
            HashSet<NetworkObject> pushedObjects = new HashSet<NetworkObject>();
            foreach (Collider targetCollider in colliders)
            {
                if (targetCollider == null) continue;

                HealthManager targetHealth = targetCollider.GetComponentInParent<HealthManager>();
                if (targetHealth == null || targetHealth == healthManager || targetHealth.IsDead) continue;

                NetworkObject targetNetworkObject = targetHealth.NetworkObject;
                if (targetNetworkObject == null || !pushedObjects.Add(targetNetworkObject)) continue;

                Vector3 closestPoint = targetCollider.ClosestPoint(origin);
                Vector3 direction = targetHealth.transform.position - origin;
                if (closestPoint != origin)
                {
                    direction = closestPoint - origin;
                }

                direction.y = 0f;
                if (direction.sqrMagnitude < 0.01f)
                {
                    direction = targetHealth.transform.position - transform.position;
                    direction.y = 0f;
                }

                if (direction.sqrMagnitude < 0.01f) continue;

                PlayerActiveAbilityController targetAbility = targetHealth.GetComponent<PlayerActiveAbilityController>();
                if (targetAbility != null)
                {
                    targetAbility.ApplyShockwavePushServer(direction.normalized, shockwavePushDistance, shockwavePushDuration, shockwaveUpwardLift);
                }
                else
                {
                    StartCoroutine(ServerPushFallbackRoutine(targetHealth, direction.normalized));
                }
            }
        }

        private IEnumerator ServerPushFallbackRoutine(HealthManager target, Vector3 direction)
        {
            float duration = Mathf.Max(0.05f, shockwavePushDuration);
            float speed = Mathf.Max(0f, shockwavePushDistance) / duration;
            float elapsed = 0f;
            CharacterController targetController = target != null ? target.GetComponent<CharacterController>() : null;

            while (elapsed < duration && target != null && !target.IsDead)
            {
                float step = Mathf.Min(Time.deltaTime, duration - elapsed);
                Vector3 displacement = direction * (speed * step);
                if (targetController != null && targetController.enabled)
                    targetController.Move(displacement);
                else
                    target.transform.position += displacement;

                elapsed += step;
                yield return null;
            }
        }

        private void ExecuteFireballServer(Vector3 aimOrigin, Vector3 aimDirection)
        {
            if (aimDirection.sqrMagnitude < 0.0001f)
            {
                aimDirection = transform.forward;
            }

            aimDirection.Normalize();
            Vector3 startPoint = GetAbilityCastOrigin(aimDirection);
            int visualId = GetNextFireballVisualId();
            SpawnFireballVisualRpc(visualId, startPoint, aimDirection, fireballSpeed, fireballMaxDistance);
            StartCoroutine(FireballTravelRoutine(visualId, startPoint, aimDirection));
        }

        private IEnumerator FireballTravelRoutine(int visualId, Vector3 startPoint, Vector3 direction)
        {
            float traveledDistance = 0f;
            float maxDistance = Mathf.Max(0.1f, fireballMaxDistance);
            float speed = Mathf.Max(1f, fireballSpeed);
            Vector3 currentPoint = startPoint;

            while (traveledDistance < maxDistance)
            {
                float segmentDistance = Mathf.Min(speed * Time.deltaTime, maxDistance - traveledDistance);
                if (segmentDistance <= 0f)
                {
                    yield return null;
                    continue;
                }

                if (TryFindFireballSegmentHit(currentPoint, direction, segmentDistance, out RaycastHit hit))
                {
                    Vector3 impactPoint = hit.point;
                    GameObject hitObject = hit.collider != null ? hit.collider.gameObject : null;
                    FinishFireballVisualRpc(visualId, impactPoint, true);
                    ApplyFireballExplosionDamage(impactPoint, hitObject);
                    yield break;
                }

                currentPoint += direction * segmentDistance;
                traveledDistance += segmentDistance;
                yield return null;
            }

            FinishFireballVisualRpc(visualId, currentPoint, fireballExplodesAtMaxRange);
            if (fireballExplodesAtMaxRange)
            {
                ApplyFireballExplosionDamage(currentPoint, null);
            }
        }

        private bool TryFindFireballSegmentHit(Vector3 origin, Vector3 direction, float distance, out RaycastHit selectedHit)
        {
            selectedHit = default;
            RaycastHit[] hits = Physics.SphereCastAll(
                origin,
                Mathf.Max(0.01f, fireballSphereRadius),
                direction,
                distance,
                fireballCollisionMask,
                QueryTriggerInteraction.Ignore);
            if (hits == null || hits.Length == 0) return false;

            float bestDistance = float.MaxValue;
            bool found = false;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == null || IsOwnCollider(hit.collider)) continue;
                if (hit.distance >= bestDistance) continue;

                selectedHit = hit;
                bestDistance = hit.distance;
                found = true;
            }

            return found;
        }

        private int GetNextFireballVisualId()
        {
            nextFireballVisualId++;
            if (nextFireballVisualId == int.MaxValue)
            {
                nextFireballVisualId = 1;
            }

            return nextFireballVisualId;
        }

        private void ApplyFireballExplosionDamage(Vector3 explosionCenter, GameObject directHitObject)
        {
            HashSet<Component> damagedTargets = new HashSet<Component>();

            Component directTarget = ResolveFireballDamageTarget(directHitObject);
            if (directTarget != null)
            {
                ApplyFireballDamageToTarget(directTarget, explosionCenter, fireballMaxDamage, damagedTargets);
            }

            Collider[] colliders = Physics.OverlapSphere(explosionCenter, fireballExplosionRadius, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider targetCollider in colliders)
            {
                if (targetCollider == null || IsOwnCollider(targetCollider)) continue;

                Component damageTarget = ResolveFireballDamageTarget(targetCollider.gameObject);
                if (damageTarget == null || damagedTargets.Contains(damageTarget)) continue;

                Vector3 closestPoint = targetCollider.ClosestPoint(explosionCenter);
                float distance = Vector3.Distance(explosionCenter, closestPoint);
                if (distance > fireballExplosionRadius) continue;

                int damage = CalculateFalloffDamage(fireballMaxDamage, fireballMinDamage, distance, fireballInnerFullDamageRadius, fireballExplosionRadius);
                ApplyFireballDamageToTarget(damageTarget, explosionCenter, damage, damagedTargets);
            }
        }

        private Component ResolveFireballDamageTarget(GameObject targetObject)
        {
            if (targetObject == null) return null;

            HealthManager targetHealth = targetObject.GetComponentInParent<HealthManager>();
            if (targetHealth != null && targetHealth != healthManager) return targetHealth;

            ShootableTestDummy dummy = targetObject.GetComponentInParent<ShootableTestDummy>();
            return dummy;
        }

        private static int CalculateFalloffDamage(int maxDamage, int minDamage, float distance, float innerRadius, float outerRadius)
        {
            if (distance <= innerRadius || outerRadius <= innerRadius) return maxDamage;

            float t = Mathf.InverseLerp(innerRadius, outerRadius, distance);
            return Mathf.RoundToInt(Mathf.Lerp(maxDamage, Mathf.Min(minDamage, maxDamage), t));
        }

        private void ApplyFireballDamageToTarget(Component damageTarget, Vector3 hitPoint, int damage, HashSet<Component> damagedTargets)
        {
            if (damageTarget == null || damage <= 0 || !damagedTargets.Add(damageTarget)) return;

            DamageMessage damageMessage = new DamageMessage(transform, hitPoint, damage, "Fireball", "Fireball");
            if (damageTarget is HealthManager targetHealth)
            {
                targetHealth.TakeDamage(damageMessage);
                StartOrRefreshBurn(targetHealth);
                return;
            }

            if (damageTarget is ShootableTestDummy dummy)
            {
                dummy.TakeDamage(damageMessage);
                StartOrRefreshBurn(dummy);
            }
        }

        private void StartOrRefreshBurn(HealthManager targetHealth)
        {
            if (targetHealth == null || fireballBurnDamage <= 0 || fireballBurnDuration <= 0f) return;

            if (playerBurnRoutines.TryGetValue(targetHealth, out Coroutine existingRoutine) && existingRoutine != null)
            {
                StopCoroutine(existingRoutine);
            }

            LogFireballBurn($"Applied/refreshed burn on player {targetHealth.name}.");
            playerBurnRoutines[targetHealth] = StartCoroutine(BurnRoutine(targetHealth));
        }

        private void StartOrRefreshBurn(ShootableTestDummy dummy)
        {
            if (dummy == null || dummy.IsDead || fireballBurnDamage <= 0 || fireballBurnDuration <= 0f) return;

            if (dummyBurnRoutines.TryGetValue(dummy, out Coroutine existingRoutine) && existingRoutine != null)
            {
                StopCoroutine(existingRoutine);
            }

            LogFireballBurn($"Applied/refreshed burn on dummy {dummy.name}.");
            dummyBurnRoutines[dummy] = StartCoroutine(BurnRoutine(dummy));
        }

        private IEnumerator BurnRoutine(HealthManager targetHealth)
        {
            float elapsed = 0f;
            int tick = 0;
            WaitForSeconds wait = new WaitForSeconds(Mathf.Max(0.1f, fireballBurnTickInterval));
            while (targetHealth != null && !targetHealth.IsDead && elapsed < fireballBurnDuration)
            {
                yield return wait;
                elapsed += Mathf.Max(0.1f, fireballBurnTickInterval);
                if (targetHealth == null || targetHealth.IsDead) break;

                tick++;
                LogFireballBurn($"Player burn tick {tick} on {targetHealth.name}: {fireballBurnDamage} damage, {Mathf.Max(0f, fireballBurnDuration - elapsed):0.0}s remaining.");
                DamageMessage burnMessage = new DamageMessage(transform, targetHealth.transform.position, fireballBurnDamage, "Fireball Burn", "Fireball");
                targetHealth.TakeDamage(burnMessage);
            }

            if (targetHealth != null)
            {
                playerBurnRoutines.Remove(targetHealth);
                LogFireballBurn($"Burn ended on player {targetHealth.name}.");
            }
        }

        private IEnumerator BurnRoutine(ShootableTestDummy dummy)
        {
            float elapsed = 0f;
            int tick = 0;
            WaitForSeconds wait = new WaitForSeconds(Mathf.Max(0.1f, fireballBurnTickInterval));
            while (dummy != null && !dummy.IsDead && elapsed < fireballBurnDuration)
            {
                yield return wait;
                elapsed += Mathf.Max(0.1f, fireballBurnTickInterval);
                if (dummy == null || dummy.IsDead) break;

                tick++;
                LogFireballBurn($"Dummy burn tick {tick} on {dummy.name}: {fireballBurnDamage} damage, {Mathf.Max(0f, fireballBurnDuration - elapsed):0.0}s remaining.");
                DamageMessage burnMessage = new DamageMessage(transform, dummy.transform.position, fireballBurnDamage, "Fireball Burn", "Fireball");
                dummy.TakeDamage(burnMessage);
            }

            if (dummy != null)
            {
                dummyBurnRoutines.Remove(dummy);
                LogFireballBurn($"Burn ended on dummy {dummy.name}.");
            }
        }

        private void LogFireballBurn(string message)
        {
            if (!debugFireballBurnLogs) return;

            Debug.Log($"[FireballBurn] {message}", this);
        }

        private Vector3 GetAbilityCastOrigin(Vector3 direction)
        {
            return transform.position + Vector3.up * 1.25f + direction.normalized * 0.75f;
        }

        private bool IsOwnCollider(Collider targetCollider)
        {
            if (targetCollider == null) return false;

            NetworkObject targetNetworkObject = targetCollider.GetComponentInParent<NetworkObject>();
            if (targetNetworkObject == null || NetworkObject == null) return false;

            return targetNetworkObject == NetworkObject || targetNetworkObject.OwnerClientId == NetworkObject.OwnerClientId;
        }

        private void MoveCharacter(Vector3 displacement)
        {
            if (characterController != null && characterController.enabled)
            {
                characterController.Move(displacement);
                return;
            }

            transform.position += displacement;
        }

        [Rpc(SendTo.Everyone)]
        private void SpawnShockwaveEffectRpc(Vector3 position)
        {
            if (shockwaveEffectPrefab == null) return;

            GameObject effect = Instantiate(shockwaveEffectPrefab, position, Quaternion.identity);
            effect.transform.localScale *= Mathf.Max(0.1f, shockwaveEffectScale);
            PlayParticleSystems(effect);
            Destroy(effect, Mathf.Max(0.1f, shockwaveEffectLifetime));
        }

        [Rpc(SendTo.Everyone)]
        private void SpawnFireballVisualRpc(int visualId, Vector3 startPoint, Vector3 direction, float speed, float maxDistance)
        {
            if (fireballVisuals.TryGetValue(visualId, out FireballVisualInstance existing))
            {
                CleanupFireballVisual(visualId, existing, false, startPoint);
            }

            FireballVisualInstance visual = new FireballVisualInstance();
            visual.StartPoint = startPoint;
            visual.Direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            visual.Speed = speed;
            visual.MaxDistance = maxDistance;
            visual.Routine = StartCoroutine(FireballVisualOrphanGuardRoutine(visualId, visual, startPoint, direction, speed, maxDistance));
            fireballVisuals[visualId] = visual;
        }

        [Rpc(SendTo.Everyone)]
        private void FinishFireballVisualRpc(int visualId, Vector3 impactPoint, bool spawnImpactEffect)
        {
            if (fireballVisuals.TryGetValue(visualId, out FireballVisualInstance visual))
            {
                CleanupFireballVisual(visualId, visual, spawnImpactEffect, impactPoint);
                return;
            }

            if (spawnImpactEffect)
            {
                SpawnFireballImpactEffect(impactPoint);
            }
        }

        private IEnumerator FireballVisualOrphanGuardRoutine(int visualId, FireballVisualInstance visual, Vector3 startPoint, Vector3 direction, float speed, float maxDistance)
        {
            direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : transform.forward;
            Quaternion rotation = Quaternion.LookRotation(direction);
            GameObject flightEffect = fireballFlightEffectPrefab != null ? Instantiate(fireballFlightEffectPrefab, startPoint, rotation) : null;
            visual.Effect = flightEffect;
            if (flightEffect != null)
            {
                PlayActiveParticleSystems(flightEffect);
            }

            float travelSpeed = Mathf.Max(1f, speed);
            float travelLimit = Mathf.Max(0.1f, maxDistance);
            float orphanGuardSeconds = (travelLimit / travelSpeed) + Mathf.Max(0.1f, fireballVisualFallbackGraceSeconds) + Mathf.Max(0f, fireballVisualFallbackSafetySeconds);
            Vector3 endPoint = startPoint + direction * travelLimit;
            float elapsed = 0f;
            while (elapsed < orphanGuardSeconds)
            {
                elapsed += Time.deltaTime;
                yield return null;
            }

            CleanupFireballVisual(visualId, visual, false, endPoint);
        }

        private void CleanupFireballVisual(int visualId, FireballVisualInstance visual, bool spawnImpact, Vector3 impactPoint)
        {
            if (visual != null && visual.Routine != null)
            {
                StopCoroutine(visual.Routine);
                visual.Routine = null;
            }

            GameObject flightEffect = visual != null ? visual.Effect : null;
            if (flightEffect != null)
            {
                flightEffect.transform.position = impactPoint;
                StopFireballFlightParticles(flightEffect);
                Destroy(flightEffect, Mathf.Max(0.1f, fireballFlightFadeDelay));
            }

            fireballVisuals.Remove(visualId);

            if (spawnImpact)
            {
                SpawnFireballImpactEffect(impactPoint);
            }
        }

        private void SpawnFireballImpactEffect(Vector3 impactPoint)
        {
            if (fireballImpactEffectPrefab != null)
            {
                GameObject impactEffect = Instantiate(fireballImpactEffectPrefab, impactPoint, Quaternion.identity);
                PlayParticleSystems(impactEffect);
                Destroy(impactEffect, Mathf.Max(0.1f, fireballImpactEffectLifetime));
            }
        }

        private static void PlayParticleSystems(GameObject effect)
        {
            if (effect == null) return;

            foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                particleSystem.gameObject.SetActive(true);
                particleSystem.Clear(true);
                particleSystem.Play(true);
            }
        }

        private static void PlayActiveParticleSystems(GameObject effect)
        {
            if (effect == null) return;

            foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>(false))
            {
                particleSystem.Clear(true);
                particleSystem.Play(true);
            }
        }

        private static void StopParticleSystems(GameObject effect)
        {
            if (effect == null) return;

            foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

        private static void StopFireballFlightParticles(GameObject effect)
        {
            if (effect == null) return;

            foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                ParticleSystem.MainModule main = particleSystem.main;
                if (particleSystem.transform == effect.transform)
                {
                    particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    particleSystem.Clear(true);
                }
                else if (main.loop)
                {
                    particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
                else
                {
                    particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                    particleSystem.Clear(true);
                }
            }
        }

        private static void ClearParticleSystems(GameObject effect)
        {
            if (effect == null) return;

            foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>(true))
            {
                particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                particleSystem.Clear(true);
            }
        }
    }
}
#endif
