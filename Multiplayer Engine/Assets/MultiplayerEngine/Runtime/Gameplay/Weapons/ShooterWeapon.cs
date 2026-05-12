#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Pool;

namespace Ignitives.MultiplayerEngine
{
    /// <summary>
    /// Represents a shooter weapon that can be picked up and fired by a player.
    /// </summary>
    public class ShooterWeapon : Pickable
    {
        [Header("References")]
        [SerializeField] private ShooterWeaponDefinition weaponDefinition;
        [SerializeField] private string weaponId;
        [SerializeField] private Transform gunModel;
        [SerializeField] private ParticleSystem muzzleFlash;
        [SerializeField] private GameObject muzzleShotEffectPrefab;
        [SerializeField] private float muzzleShotEffectLifetime = 0.15f;
        [SerializeField] private Transform shootPoint;
        [SerializeField] private Projectile projectilePrefab;
        [SerializeField] private GameObject shotLineEffectPrefab;
        [SerializeField] private float shotLineEffectLifetime = 2f;
        [SerializeField] private GameObject projectileFlightVisualEffectPrefab;
        [SerializeField] private float projectileFlightVisualEffectLifetime = 5f;
        [SerializeField] private float projectileFlightVisualEffectFadeDelay = 2f;
        [SerializeField] private bool hideBaseProjectileVisualWhenFlightEffectPresent;
        [SerializeField] private GameObject loadedProjectileVisual;
        [SerializeField] private HumanBodyBones weaponHolder = HumanBodyBones.Chest;

        [Header("Hand IK Targets")]
        [SerializeField] private Transform leftHand;
        [SerializeField] private Transform rightHand;
        [SerializeField] private Transform rightHandHint;
        [SerializeField] private Transform leftHandHint;

        [Header("Raycast/Aim Settings")]
        [SerializeField] private float defaultAimDistance = 100f;
        [SerializeField] private LayerMask aimLayerMask = ~0;

        [Header("Rotation")]
        [SerializeField] private bool smooth = true;
        [SerializeField] private float smoothSpeed = 15f;
        [SerializeField] private Vector3 aimOffsetEuler = Vector3.zero;
        [SerializeField] private bool clampPitch = true;
        [SerializeField] private float minPitch = -60f;
        [SerializeField] private float maxPitch = 80f;

        [Header("Fire Settings")]
        [SerializeField] private float fireRate = 0.1f;
        [SerializeField] private float projectileSpeed = 200f;
        [SerializeField] private float hipFireSpreadAngle = 0.03f;
        [SerializeField] private ShootMode firingMode = ShootMode.Auto;
        [SerializeField] private AudioClip gunfireAudioClip;
        [SerializeField] private int magazineSize = 30;
        [SerializeField] private int reserveAmmo = 90;
        [SerializeField] private float reloadDuration = 1.5f;
        [SerializeField] private AudioClip reloadAudioClip;

        /// <summary>Gets the gun model transform.</summary>
        public Transform GunModel => gunModel;
        /// <summary>Gets the bone where the weapon is held.</summary>
        public HumanBodyBones Holder => weaponHolder;
        /// <summary>Gets the weapon ID.</summary>
        public string WeaponId => EffectiveWeaponId;
        /// <summary>Gets the left hand IK target.</summary>
        public Transform LeftHand => leftHand;
        /// <summary>Gets the right hand IK target.</summary>
        public Transform RightHand => rightHand;
        /// <summary>Gets the right hand hint IK target.</summary>
        public Transform RightHandHint => rightHandHint;
        /// <summary>Gets the left hand hint IK target.</summary>
        public Transform LeftHandHint => leftHandHint;

        public float DefaultAimDistance => defaultAimDistance;
        public LayerMask AimLayerMask => aimLayerMask;
        public bool Smooth => smooth;
        public float SmoothSpeed => smoothSpeed;
        public Vector3 AimOffsetEuler => aimOffsetEuler;
        public bool ClampPitch => clampPitch;
        public float MinPitch => minPitch;
        public float MaxPitch => maxPitch;
        public int CurrentAmmo => currentAmmo;
        public int ReserveAmmo => reserveAmmo;
        public int MagazineSize => EffectiveMagazineSize;
        public bool IsReloading => isReloading;
        public int PelletCount => EffectivePelletCount;
        public float SpreadAngle => EffectiveSpreadAngle;
        public float DamageMultiplier => EffectiveDamageMultiplier;
        public float HeldMoveSpeedMultiplier => EffectiveHeldMoveSpeedMultiplier;
        public string DisplayName => weaponDefinition != null ? weaponDefinition.DisplayName : ItemName;
        public Sprite DisplayIcon => weaponDefinition != null && weaponDefinition.Icon != null ? weaponDefinition.Icon : ItemIcon;

        private string EffectiveWeaponId => weaponDefinition != null && !string.IsNullOrEmpty(weaponDefinition.WeaponId)
            ? weaponDefinition.WeaponId
            : weaponId;
        private float EffectiveFireRate => weaponDefinition != null ? weaponDefinition.FireRate : fireRate;
        private float EffectiveProjectileSpeed => weaponDefinition != null ? weaponDefinition.ProjectileSpeed : projectileSpeed;
        private ShootMode EffectiveFiringMode => weaponDefinition != null ? weaponDefinition.FiringMode : firingMode;
        private AudioClip EffectiveGunfireAudioClip => weaponDefinition != null ? weaponDefinition.GunfireAudioClip : gunfireAudioClip;
        private int EffectiveMagazineSize => weaponDefinition != null ? weaponDefinition.MagazineSize : magazineSize;
        private int EffectiveStartingReserveAmmo => weaponDefinition != null ? weaponDefinition.ReserveAmmo : reserveAmmo;
        private float EffectiveReloadDuration => Mathf.Max(0.1f, (weaponDefinition != null ? weaponDefinition.ReloadDuration : reloadDuration) * OwnerReloadDurationMultiplier);
        private AudioClip EffectiveReloadAudioClip => weaponDefinition != null ? weaponDefinition.ReloadAudioClip : reloadAudioClip;
        private int EffectivePelletCount => Mathf.Max(1, GetDefinitionInt(nameof(EffectivePelletCount), 1) + OwnerBonusPellets);
        private float EffectiveSpreadAngle => Mathf.Max(0f, GetDefinitionFloat(nameof(EffectiveSpreadAngle), 0f) * OwnerShotgunSpreadMultiplier);
        private float EffectiveDamageMultiplier => Mathf.Max(0f, GetDefinitionFloat(nameof(EffectiveDamageMultiplier), 1f) * OwnerDamageMultiplier * OwnerHeadStartRootedDamageMultiplier);
        private float EffectiveHeadshotMultiplier => Mathf.Max(1f, weaponDefinition != null ? weaponDefinition.HeadshotMultiplier : 1f);
        private bool EffectiveUseExplosionDamage => weaponDefinition != null && weaponDefinition.UseExplosionDamage;
        private float EffectiveExplosionRadius => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.ExplosionRadius : 0f);
        private float EffectiveExplosionInnerFullDamageRadius => Mathf.Clamp(weaponDefinition != null ? weaponDefinition.ExplosionInnerFullDamageRadius : 0f, 0f, EffectiveExplosionRadius);
        private int EffectiveExplosionMinDamage => Mathf.Max(0, weaponDefinition != null ? weaponDefinition.ExplosionMinDamage : 0);
        private float EffectiveExplosionSelfDamageMultiplier => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.ExplosionSelfDamageMultiplier : 1f);
        private float EffectiveAdsSpreadMultiplier => Mathf.Clamp(weaponDefinition != null ? weaponDefinition.AdsSpreadMultiplier : 0.65f, 0f, 1f);
        private float EffectiveHeldMoveSpeedMultiplier => Mathf.Max(0.1f, weaponDefinition != null ? weaponDefinition.HeldMoveSpeedMultiplier : 1f);
        private float EffectiveRecoilHipfireMultiplier => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.RecoilHipfireMultiplier : 1.25f);
        private float EffectiveRecoilAdsMultiplier => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.RecoilAdsMultiplier : 0.6f);
        private float EffectiveRecoilTailClimb => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.RecoilTailClimb : 0.18f);
        private float EffectiveRecoilTailWiggle => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.RecoilTailWiggle : 0.25f);
        private float EffectiveBloomHipfirePerShot => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.BloomHipfirePerShot : 0.15f);
        private float EffectiveBloomAdsPerShot => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.BloomAdsPerShot : 0.04f);
        private float EffectiveMaxBloom => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.MaxBloom : 2f);
        private float EffectiveMaxAdsBloom => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.MaxAdsBloom : 0.35f);
        private float EffectiveCameraRecoilRecoveryScale => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.CameraRecoilRecoveryScale : 0f);
        private float EffectiveCameraRecoilRecoveryRate => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.CameraRecoilRecoveryRate : 1.25f);
        private float EffectiveRecoilRecoveryRate => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.RecoilRecoveryRate : 8f);
        private float EffectiveRecoilResetDelay => Mathf.Max(0f, weaponDefinition != null ? weaponDefinition.RecoilResetDelay : 0.25f);
        private int OwnerBonusPellets => ownerUpgradeState != null ? ownerUpgradeState.BonusPelletsValue : 0;
        private float OwnerReloadDurationMultiplier => ownerUpgradeState != null ? ownerUpgradeState.ReloadDurationMultiplierValue : 1f;
        private float OwnerDamageMultiplier => ownerUpgradeState != null ? ownerUpgradeState.DamageMultiplierValue : 1f;
        private float OwnerHeadStartRootedDamageMultiplier => ownerUpgradeState != null ? ownerUpgradeState.HeadStartRootedDamageMultiplierValue : 1f;
        private float OwnerShotgunSpreadMultiplier => ownerUpgradeState != null ? ownerUpgradeState.ShotgunSpreadMultiplierValue : 1f;
        private float OwnerJamChance => ownerUpgradeState != null ? ownerUpgradeState.JamChanceValue : 0f;
        private float OwnerAmmoRegenPerSecond => ownerUpgradeState != null ? ownerUpgradeState.AmmoRegenPerSecondValue : 0f;

        private ObjectPool<Projectile> projectilePool;
        private Vector3 originalGunPosition;
        private Quaternion originalGunRotation;
        private Vector3 originalGunScale = Vector3.one;
        private WeaponManager weaponManager;
        private PlayerUpgradeState ownerUpgradeState;
        private ThirdPersonController ownerThirdPersonController;
        private Coroutine shootingCoroutine;
        private bool isShooting = false;
        private float nextSingleFireTime;
        private int shotSequence;
        private int recoilShotIndex;
        private Vector2 currentRecoilPatternOffset;
        private float currentBloom;
        private float lastRecoilShotTime = -999f;
        private int currentAmmo;
        private bool isReloading;
        private float ammoRegenAccumulator;
        private Coroutine reloadCoroutine;
        private static readonly FieldInfo PelletCountField = typeof(ShooterWeaponDefinition).GetField("pelletCount", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo SpreadAngleField = typeof(ShooterWeaponDefinition).GetField("spreadAngle", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo DamageMultiplierField = typeof(ShooterWeaponDefinition).GetField("damageMultiplier", BindingFlags.Instance | BindingFlags.NonPublic);
        private bool isEquipped = true;

        private void Awake()
        {
            reserveAmmo = EffectiveStartingReserveAmmo;
            currentAmmo = EffectiveMagazineSize;
            UpdateLoadedProjectileVisual();

            if (projectilePrefab == null)
            {
                Debug.LogError("Projectile prefab is not assigned.", this);
                return;
            }

            projectilePool = new ObjectPool<Projectile>(
                () => Instantiate(projectilePrefab),
                bullet => bullet.gameObject.SetActive(true),
                bullet => bullet.gameObject.SetActive(false),
                bullet => Destroy(bullet.gameObject),
                false, 10, 100
            );
        }

        private void Start()
        {
            if (gunModel != null)
            {
                originalGunPosition = gunModel.localPosition;
                originalGunRotation = gunModel.localRotation;
                originalGunScale = gunModel.localScale;
            }
        }

        /// <summary>
        /// Starts shooting based on the firing mode.
        /// </summary>

        public void StartShoot()
        {
            if (!isEquipped) return;
            if (projectilePrefab == null || projectilePool == null || isReloading || currentAmmo <= 0) return;

            if (EffectiveFiringMode == ShootMode.Auto)
            {
                if (!isShooting && shootingCoroutine == null)
                {
                    isShooting = true;
                    shootingCoroutine = StartCoroutine(AutoFire());
                }
            }
            else if (EffectiveFiringMode == ShootMode.Single)
            {
                if (!isShooting && Time.time >= nextSingleFireTime)
                {
                    if (TryShoot())
                    {
                        isShooting = true;
                        nextSingleFireTime = Time.time + EffectiveFireRate;
                    }
                }
            }
        }

        /// <summary>
        /// Stops automatic shooting.
        /// </summary>

        public void StopShoot()
        {
            isShooting = false;
            if (shootingCoroutine != null)
            {
                StopCoroutine(shootingCoroutine);
                shootingCoroutine = null;
            }
        }

        private IEnumerator AutoFire()
        {
            while (isShooting)
            {
                if (!TryShoot())
                    break;

                yield return new WaitForSeconds(EffectiveFireRate);
            }
            isShooting = false;
            shootingCoroutine = null;
        }

        public void Reload()
        {
            if (!isEquipped) return;
            if (isReloading || currentAmmo >= EffectiveMagazineSize || reserveAmmo <= 0) return;

            StopShoot();
            reloadCoroutine = StartCoroutine(ReloadRoutine());
        }

        public void AddBonusPellets(int amount)
        {
            if (amount <= 0 || ownerUpgradeState == null) return;

            ownerUpgradeState.AddBonusPellets(amount);
        }

        public void MultiplyReloadDuration(float multiplier)
        {
            if (multiplier <= 0f || ownerUpgradeState == null) return;

            ownerUpgradeState.MultiplyReloadDuration(multiplier);
        }

        protected override void OnResetToSpawnPlacement()
        {
            ResetRuntimeAmmoState();
        }

        private void ResetRuntimeAmmoState()
        {
            StopShoot();
            isReloading = false;
            currentAmmo = EffectiveMagazineSize;
            reserveAmmo = EffectiveStartingReserveAmmo;
            nextSingleFireTime = 0f;
            ResetRecoilState();
            SyncLoadedProjectileVisual();
        }

        private void ResetRecoilState()
        {
            recoilShotIndex = 0;
            currentRecoilPatternOffset = Vector2.zero;
            currentBloom = 0f;
            lastRecoilShotTime = -999f;
        }

        private IEnumerator ReloadRoutine()
        {
            isReloading = true;

            AudioClip reloadClip = EffectiveReloadAudioClip;
            if (reloadClip != null)
            {
                Vector3 audioPosition = shootPoint != null ? shootPoint.position : transform.position;
                AudioSource.PlayClipAtPoint(reloadClip, audioPosition);
            }

            yield return new WaitForSeconds(EffectiveReloadDuration);

            int ammoNeeded = EffectiveMagazineSize - currentAmmo;
            int ammoToLoad = Mathf.Min(ammoNeeded, reserveAmmo);
            currentAmmo += ammoToLoad;
            reserveAmmo -= ammoToLoad;
            SyncLoadedProjectileVisual();

            isReloading = false;
            reloadCoroutine = null;
        }

        public void InstantRefillMagazine()
        {
            if (IsSpawned && IsServer)
            {
                InstantRefillMagazineRpc();
                return;
            }

            ApplyInstantRefillMagazine();
        }

        [Rpc(SendTo.Everyone)]
        private void InstantRefillMagazineRpc()
        {
            ApplyInstantRefillMagazine();
        }

        private void ApplyInstantRefillMagazine()
        {
            StopShoot();
            if (reloadCoroutine != null)
            {
                StopCoroutine(reloadCoroutine);
                reloadCoroutine = null;
            }

            isReloading = false;
            currentAmmo = EffectiveMagazineSize;
            ammoRegenAccumulator = 0f;
            SyncLoadedProjectileVisual();
        }

        private bool TryShoot()
        {
            if (isReloading || currentAmmo <= 0) return false;
            if (TryTriggerJam())
                return false;

            RecoverRecoilState();
            bool isAimingShot = IsAimingShot;
            int shotSeed = shotSequence++;
            int shotRecoilIndex = recoilShotIndex;
            float shotBloom = currentBloom;
            Vector2 recoilDelta = GetScaledRecoilPatternOffset(shotRecoilIndex, isAimingShot);
            Vector2 cameraRecoilDelta = recoilDelta - currentRecoilPatternOffset;
            currentAmmo--;
            UpdateLoadedProjectileVisual();
            ApplyLocalRecoilAimKick(cameraRecoilDelta);
            ShootRpc(isAimingShot, shotSeed, recoilDelta, shotBloom);
            currentRecoilPatternOffset = recoilDelta;
            AdvanceRecoilState(isAimingShot);
            return true;
        }

        private void AdvanceRecoilState(bool isAimingShot)
        {
            recoilShotIndex++;
            float maxBloom = isAimingShot ? EffectiveMaxAdsBloom : EffectiveMaxBloom;
            currentBloom = Mathf.Min(maxBloom, currentBloom + (isAimingShot ? EffectiveBloomAdsPerShot : EffectiveBloomHipfirePerShot));
            lastRecoilShotTime = Time.time;
        }

        private void ApplyLocalRecoilAimKick(Vector2 recoilDelta)
        {
            if (weaponManager == null || !weaponManager.IsOwner || ownerThirdPersonController == null) return;
            if (GameplayUIManager.Instance != null && GameplayUIManager.Instance.IsSniperScopeSuppressed) return;

            ownerThirdPersonController.ApplyRecoilAimKick(recoilDelta, EffectiveCameraRecoilRecoveryScale, EffectiveCameraRecoilRecoveryRate);
        }

        private void Update()
        {
            if (!isEquipped) return;
            RegenerateAmmo();
            RecoverRecoilState();
        }

        public void SetEquipped(bool equipped)
        {
            isEquipped = equipped;
            if (!isEquipped)
            {
                StopShoot();
            }

            if (gunModel != null)
            {
                gunModel.gameObject.SetActive(equipped);
            }
        }

        private void RecoverRecoilState()
        {
            if (recoilShotIndex <= 0 && currentBloom <= 0f) return;
            if (Time.time - lastRecoilShotTime < EffectiveRecoilResetDelay) return;

            float recovery = EffectiveRecoilRecoveryRate * Time.deltaTime;
            currentBloom = Mathf.MoveTowards(currentBloom, 0f, recovery);
            recoilShotIndex = 0;
            currentRecoilPatternOffset = Vector2.zero;

            if (Mathf.Approximately(currentBloom, 0f))
            {
                currentBloom = 0f;
            }
        }

        private bool TryTriggerJam()
        {
            float jamChance = OwnerJamChance;
            if (jamChance <= 0f || currentAmmo >= EffectiveMagazineSize || reserveAmmo <= 0) return false;
            if (Random.value >= jamChance) return false;

            StopShoot();
            Reload();
            return true;
        }

        private void RegenerateAmmo()
        {
            float regenPerSecond = OwnerAmmoRegenPerSecond;
            if (regenPerSecond <= 0f || ownerUpgradeState == null || isReloading || currentAmmo >= EffectiveMagazineSize)
            {
                ammoRegenAccumulator = 0f;
                return;
            }

            ammoRegenAccumulator += regenPerSecond * Time.deltaTime;
            if (ammoRegenAccumulator < 1f) return;

            int ammoToAdd = Mathf.Min(Mathf.FloorToInt(ammoRegenAccumulator), EffectiveMagazineSize - currentAmmo);
            currentAmmo += ammoToAdd;
            ammoRegenAccumulator -= ammoToAdd;
            SyncLoadedProjectileVisual();
        }

        /// <summary>
        /// Fires a projectile and handles effects.
        /// </summary>
        [Rpc(SendTo.Everyone)]
        public void ShootRpc(bool isAimingShot, int shotSeed, Vector2 recoilDelta, float shotBloom)
        {
            if (muzzleFlash != null)
                muzzleFlash.Play();
            SpawnMuzzleShotEffect();
            SetLoadedProjectileVisual(false);
            AudioClip gunfireClip = EffectiveGunfireAudioClip;
            if (gunfireClip != null && shootPoint != null)
                AudioSource.PlayClipAtPoint(gunfireClip, shootPoint.position);

            Vector3 shootDirection = GetShootDirection();
            int pelletCount = EffectivePelletCount;
            float spreadAngle = EffectiveSpreadAngle;

            if (pelletCount <= 1 || spreadAngle <= 0f)
            {
                float bloomAngle = Mathf.Max(isAimingShot ? 0f : hipFireSpreadAngle, shotBloom);
                bool useExactCameraHit = isAimingShot && recoilDelta == Vector2.zero && bloomAngle <= 0f;
                if (recoilDelta != Vector2.zero && (weaponManager == null || !weaponManager.IsOwner))
                {
                    shootDirection = OffsetDirectionByAngles(shootDirection, recoilDelta);
                }
                if (bloomAngle > 0f)
                {
                    shootDirection = GetBloomDirection(shootDirection, shotSeed, bloomAngle);
                    useExactCameraHit = false;
                }

                FireProjectile(shootDirection, useExactCameraHit);
                return;
            }

            float pelletSpreadAngle = isAimingShot ? spreadAngle * EffectiveAdsSpreadMultiplier : spreadAngle;
            for (int i = 0; i < pelletCount; i++)
                FireProjectile(GetSpreadDirection(shootDirection, i, pelletCount, pelletSpreadAngle, shotSeed), false);
        }

        private void FireProjectile(Vector3 shootDirection, bool useExactCameraHit)
        {
            Vector3 targetPoint = shootPoint.position + shootDirection * defaultAimDistance;
            GameObject hitObject = null;
            Collider hitCollider = null;
            Vector3 hitNormal = -shootDirection;

            if (weaponManager != null)
            {
                if (useExactCameraHit)
                {
                    weaponManager.TryGetCameraAimHit(out targetPoint, out hitObject, out hitNormal);
                    hitCollider = hitObject != null ? hitObject.GetComponent<Collider>() : null;
                }
                else
                {
                    Ray muzzleRay = new Ray(shootPoint.position, shootDirection.normalized);
                    targetPoint = muzzleRay.origin + muzzleRay.direction * defaultAimDistance;
                    hitObject = null;
                    hitNormal = -muzzleRay.direction;

                    if (Physics.Raycast(muzzleRay, out RaycastHit hit, defaultAimDistance, aimLayerMask, QueryTriggerInteraction.Ignore))
                    {
                        targetPoint = hit.point;
                        hitObject = hit.collider.gameObject;
                        hitCollider = hit.collider;
                        hitNormal = hit.normal;
                    }
                }
            }

            if (projectilePrefab != null && projectilePool != null)
            {
                SpawnShotLineEffect(targetPoint);

                Projectile bullet = projectilePool.Get();
                bullet.transform.position = shootPoint.position;

                // Clear trail on reuse
                bullet.ClearTrail();

                bullet.transform.rotation = Quaternion.LookRotation(targetPoint - shootPoint.position);

                bool hideBaseProjectileVisual = hideBaseProjectileVisualWhenFlightEffectPresent && projectileFlightVisualEffectPrefab != null;
                SetBaseProjectileVisualVisible(bullet, !hideBaseProjectileVisual);
                GameObject projectileVisualEffect = SpawnProjectileFlightVisualEffect(bullet.transform, targetPoint);

                bullet.MoveTo(targetPoint, EffectiveProjectileSpeed, proj =>
                {
                    if (projectileVisualEffect != null)
                        StopAndDestroyProjectileFlightVisualEffect(projectileVisualEffect, targetPoint);
                    SetBaseProjectileVisualVisible(proj, true);

                    if (EffectiveUseExplosionDamage)
                    {
                        ApplyExplosionDamage(bullet.Damage, targetPoint, hitObject);
                    }
                    else if (hitObject != null)
                    {
                        int damage = CalculateDamage(bullet.Damage, hitObject, hitCollider, targetPoint);
                        DamageMessage damageMessage = new DamageMessage(transform, targetPoint, damage, EffectiveWeaponId, DisplayName);
                        hitObject.SendMessage("TakeDamage", damageMessage, SendMessageOptions.DontRequireReceiver);
                    }
                    projectilePool.Release(proj);
                }, hitObject, hitNormal);
            }
        }

        private void ApplyExplosionDamage(int baseDamage, Vector3 explosionCenter, GameObject directHitObject)
        {
            if (!IsServer || EffectiveExplosionRadius <= 0f) return;

            int maxDamage = Mathf.RoundToInt(baseDamage * EffectiveDamageMultiplier);
            int minDamage = Mathf.Min(EffectiveExplosionMinDamage, maxDamage);
            float innerRadius = Mathf.Min(EffectiveExplosionInnerFullDamageRadius, EffectiveExplosionRadius);
            HashSet<Component> damagedTargets = new HashSet<Component>();

            Component directTarget = ResolveExplosionDamageTarget(directHitObject);
            if (directTarget != null)
            {
                ApplyExplosionDamageToTarget(directTarget, explosionCenter, maxDamage, damagedTargets);
            }

            Collider[] colliders = Physics.OverlapSphere(explosionCenter, EffectiveExplosionRadius, ~0, QueryTriggerInteraction.Ignore);
            foreach (Collider targetCollider in colliders)
            {
                if (targetCollider == null) continue;

                Component damageTarget = ResolveExplosionDamageTarget(targetCollider.gameObject);
                if (damageTarget == null || damagedTargets.Contains(damageTarget)) continue;

                Vector3 closestPoint = targetCollider.ClosestPoint(explosionCenter);
                float distance = Vector3.Distance(explosionCenter, closestPoint);
                if (distance > EffectiveExplosionRadius) continue;

                int damage = CalculateExplosionDamage(maxDamage, minDamage, distance, innerRadius, EffectiveExplosionRadius);
                ApplyExplosionDamageToTarget(damageTarget, explosionCenter, damage, damagedTargets);
            }
        }

        private static Component ResolveExplosionDamageTarget(GameObject targetObject)
        {
            if (targetObject == null) return null;

            HealthManager healthManager = targetObject.GetComponentInParent<HealthManager>();
            if (healthManager != null) return healthManager;

            return targetObject.GetComponentInParent<ShootableTestDummy>();
        }

        private int CalculateExplosionDamage(int maxDamage, int minDamage, float distance, float innerRadius, float outerRadius)
        {
            if (distance <= innerRadius || outerRadius <= innerRadius) return maxDamage;

            float t = Mathf.InverseLerp(innerRadius, outerRadius, distance);
            return Mathf.RoundToInt(Mathf.Lerp(maxDamage, minDamage, t));
        }

        private void ApplyExplosionDamageToTarget(Component damageTarget, Vector3 hitPoint, int damage, HashSet<Component> damagedTargets)
        {
            if (damageTarget == null || damage <= 0 || !damagedTargets.Add(damageTarget)) return;

            float selfDamageMultiplier = IsOwnDamageTarget(damageTarget) ? EffectiveExplosionSelfDamageMultiplier : 1f;
            int finalDamage = Mathf.RoundToInt(damage * selfDamageMultiplier);
            if (finalDamage <= 0) return;

            DamageMessage damageMessage = new DamageMessage(transform, hitPoint, finalDamage, EffectiveWeaponId, DisplayName);
            if (damageTarget is HealthManager healthManager)
            {
                healthManager.TakeDamage(damageMessage);
                return;
            }

            if (damageTarget is ShootableTestDummy dummy)
            {
                dummy.TakeDamage(damageMessage);
            }
        }

        private bool IsOwnDamageTarget(Component damageTarget)
        {
            if (damageTarget == null || ownerUpgradeState == null) return false;

            return damageTarget.GetComponentInParent<PlayerUpgradeState>() == ownerUpgradeState;
        }

        private void SetBaseProjectileVisualVisible(Projectile projectile, bool visible)
        {
            if (projectile == null) return;

            foreach (TrailRenderer trail in projectile.GetComponents<TrailRenderer>())
            {
                trail.emitting = visible;
                trail.enabled = visible;
                if (!visible)
                    trail.Clear();
            }

            foreach (Renderer renderer in projectile.GetComponents<Renderer>())
            {
                if (renderer is TrailRenderer) continue;
                renderer.enabled = visible;
            }

            foreach (ParticleSystem particleSystem in projectile.GetComponents<ParticleSystem>())
            {
                if (visible)
                    particleSystem.Play(true);
                else
                    particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }

        private void SpawnMuzzleShotEffect()
        {
            if (muzzleShotEffectPrefab == null || shootPoint == null) return;

            GameObject effect = Instantiate(muzzleShotEffectPrefab, shootPoint.position, shootPoint.rotation);
            foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>())
            {
                particleSystem.Play(true);
            }
            Destroy(effect, Mathf.Max(0.05f, muzzleShotEffectLifetime));
        }

        private void SpawnShotLineEffect(Vector3 targetPoint)
        {
            if (shotLineEffectPrefab == null || shootPoint == null) return;

            Vector3 direction = targetPoint - shootPoint.position;
            if (direction.sqrMagnitude < 0.0001f) return;

            GameObject effect = Instantiate(shotLineEffectPrefab, shootPoint.position, Quaternion.LookRotation(direction.normalized));
            foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>())
            {
                particleSystem.Play(true);
            }
            Destroy(effect, Mathf.Max(0.1f, shotLineEffectLifetime));
        }

        private GameObject SpawnProjectileFlightVisualEffect(Transform projectileTransform, Vector3 targetPoint)
        {
            if (projectileFlightVisualEffectPrefab == null || shootPoint == null || projectileTransform == null) return null;

            Vector3 direction = targetPoint - shootPoint.position;
            if (direction.sqrMagnitude < 0.0001f) return null;

            GameObject effect = Instantiate(projectileFlightVisualEffectPrefab, projectileTransform);
            effect.transform.localPosition = Vector3.zero;
            effect.transform.localRotation = Quaternion.identity;
            effect.transform.localScale = Vector3.one;
            foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>())
            {
                particleSystem.Clear(true);
                particleSystem.Play(true);
            }

            Destroy(effect, Mathf.Max(0.1f, projectileFlightVisualEffectLifetime));
            return effect;
        }

        private void StopAndDestroyProjectileFlightVisualEffect(GameObject effect, Vector3 finalPosition)
        {
            if (effect == null) return;

            effect.transform.SetParent(null, true);
            effect.transform.position = finalPosition;

            foreach (ParticleSystem particleSystem in effect.GetComponentsInChildren<ParticleSystem>())
            {
                particleSystem.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }

            Destroy(effect, Mathf.Max(0.1f, projectileFlightVisualEffectFadeDelay));
        }

        private void SyncLoadedProjectileVisual()
        {
            if (loadedProjectileVisual == null) return;

            UpdateLoadedProjectileVisual();
            if (IsSpawned)
            {
                SetLoadedProjectileVisualRpc(currentAmmo > 0);
            }
        }

        private void UpdateLoadedProjectileVisual()
        {
            SetLoadedProjectileVisual(currentAmmo > 0);
        }

        private void SetLoadedProjectileVisual(bool visible)
        {
            if (loadedProjectileVisual == null) return;

            loadedProjectileVisual.SetActive(visible);
        }

        [Rpc(SendTo.Everyone)]
        private void SetLoadedProjectileVisualRpc(bool visible)
        {
            SetLoadedProjectileVisual(visible);
        }

        private int CalculateDamage(int baseDamage, GameObject hitObject, Collider hitCollider, Vector3 hitPoint)
        {
            float damageMultiplier = EffectiveDamageMultiplier;
            if (EffectiveHeadshotMultiplier > 1f && IsHeadshot(hitObject, hitCollider, hitPoint))
            {
                damageMultiplier *= EffectiveHeadshotMultiplier;
            }

            return Mathf.RoundToInt(baseDamage * damageMultiplier);
        }

        private bool IsHeadshot(GameObject hitObject, Collider hitCollider, Vector3 hitPoint)
        {
            if (hitObject == null) return false;

            Bounds targetBounds;
            if (!TryGetDamageTargetBounds(hitObject, hitCollider, out targetBounds))
                return false;

            float normalizedHitHeight = Mathf.InverseLerp(targetBounds.min.y, targetBounds.max.y, hitPoint.y);
            return normalizedHitHeight >= 0.75f;
        }

        private bool TryGetDamageTargetBounds(GameObject hitObject, Collider hitCollider, out Bounds targetBounds)
        {
            HealthManager healthManager = hitObject.GetComponentInParent<HealthManager>();
            if (healthManager != null)
            {
                CharacterController characterController = healthManager.GetComponent<CharacterController>();
                if (characterController != null)
                {
                    targetBounds = characterController.bounds;
                    return true;
                }

                Collider targetCollider = healthManager.GetComponent<Collider>();
                if (targetCollider != null)
                {
                    targetBounds = targetCollider.bounds;
                    return true;
                }
            }

            ShootableTestDummy dummy = hitObject.GetComponentInParent<ShootableTestDummy>();
            if (dummy != null)
            {
                Collider dummyCollider = dummy.GetComponentInChildren<Collider>();
                if (dummyCollider != null)
                {
                    targetBounds = dummyCollider.bounds;
                    return true;
                }
            }

            if (hitCollider != null)
            {
                targetBounds = hitCollider.bounds;
                return true;
            }

            targetBounds = default;
            return false;
        }

        private Vector3 GetSpreadDirection(Vector3 direction, int pelletIndex, int pelletCount, float spreadAngle, int shotSeed)
        {
            Vector3 normalizedDirection = direction.normalized;
            Vector3 referenceUp = Mathf.Abs(Vector3.Dot(normalizedDirection, Vector3.up)) > 0.99f
                ? Vector3.right
                : Vector3.up;
            Vector3 right = Vector3.Cross(referenceUp, normalizedDirection).normalized;
            Vector3 up = Vector3.Cross(normalizedDirection, right).normalized;

            float randomA = Hash01(shotSeed, pelletIndex, 17.13f);
            float randomB = Hash01(shotSeed, pelletIndex, 73.91f);
            float angle = randomA * Mathf.PI * 2f;
            float radius = Mathf.Sqrt(randomB);
            float coneAngle = spreadAngle * Mathf.Deg2Rad * radius;
            Vector3 offsetDirection = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);

            return (normalizedDirection * Mathf.Cos(coneAngle) + offsetDirection * Mathf.Sin(coneAngle)).normalized;
        }

        private static float Hash01(int shotSeed, int pelletIndex, float salt)
        {
            return Mathf.Abs(Mathf.Sin((shotSeed + 1) * 12.9898f + (pelletIndex + 1) * 78.233f + salt) * 43758.5453f) % 1f;
        }

        private Vector2 GetScaledRecoilPatternOffset(int shotRecoilIndex, bool isAimingShot)
        {
            Vector2 patternOffset = GetRecoilPatternOffset(shotRecoilIndex);
            float multiplier = isAimingShot ? EffectiveRecoilAdsMultiplier : EffectiveRecoilHipfireMultiplier;
            return patternOffset * multiplier;
        }

        private Vector2 GetRecoilPatternOffset(int shotRecoilIndex)
        {
            if (shotRecoilIndex < 0) return Vector2.zero;
            if (weaponDefinition == null || weaponDefinition.RecoilPattern == null || weaponDefinition.RecoilPattern.Count == 0)
                return Vector2.zero;

            int patternCount = weaponDefinition.RecoilPattern.Count;
            if (shotRecoilIndex < patternCount)
            {
                return weaponDefinition.RecoilPattern[shotRecoilIndex];
            }

            Vector2 lastPoint = weaponDefinition.RecoilPattern[patternCount - 1];
            int extraShotIndex = shotRecoilIndex - patternCount + 1;
            float tailX = Mathf.Sin(extraShotIndex * 1.55f) * EffectiveRecoilTailWiggle;
            float tailY = extraShotIndex * EffectiveRecoilTailClimb;
            return lastPoint + new Vector2(tailX, tailY);
        }

        private Vector3 GetBloomDirection(Vector3 direction, int shotSeed, float bloomAngle)
        {
            Vector3 normalizedDirection = direction.normalized;
            Vector3 referenceUp = Mathf.Abs(Vector3.Dot(normalizedDirection, Vector3.up)) > 0.99f
                ? Vector3.right
                : Vector3.up;
            Vector3 right = Vector3.Cross(referenceUp, normalizedDirection).normalized;
            Vector3 up = Vector3.Cross(normalizedDirection, right).normalized;

            float randomA = Mathf.Abs(Mathf.Sin((shotSeed + 1) * 12.9898f) * 43758.5453f) % 1f;
            float randomB = Mathf.Abs(Mathf.Sin((shotSeed + 1) * 78.233f) * 19341.123f) % 1f;
            float angle = randomA * Mathf.PI * 2f;
            float radius = Mathf.Sqrt(randomB);
            float coneAngle = bloomAngle * Mathf.Deg2Rad * radius;
            Vector3 offsetDirection = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);

            return (normalizedDirection * Mathf.Cos(coneAngle) + offsetDirection * Mathf.Sin(coneAngle)).normalized;
        }

        private Vector3 OffsetDirectionByAngles(Vector3 direction, Vector2 offsetDegrees)
        {
            if (offsetDegrees == Vector2.zero) return direction.normalized;

            Vector3 normalizedDirection = direction.normalized;
            Vector3 referenceUp = Mathf.Abs(Vector3.Dot(normalizedDirection, Vector3.up)) > 0.99f
                ? Vector3.right
                : Vector3.up;
            Vector3 right = Vector3.Cross(referenceUp, normalizedDirection).normalized;
            Vector3 up = Vector3.Cross(normalizedDirection, right).normalized;

            Quaternion horizontal = Quaternion.AngleAxis(offsetDegrees.x, up);
            Quaternion vertical = Quaternion.AngleAxis(-offsetDegrees.y, right);
            return (horizontal * vertical * normalizedDirection).normalized;
        }

        private Vector3 GetShootDirection()
        {
            if (weaponManager == null || shootPoint == null)
                return shootPoint != null ? shootPoint.forward : transform.forward;

            weaponManager.TryGetCameraAimHit(out Vector3 targetPoint, out _, out _);
            Vector3 toAimPoint = targetPoint - shootPoint.position;
            if (toAimPoint.sqrMagnitude < 0.0001f)
                return shootPoint.forward;

            return toAimPoint.normalized;
        }

        private bool IsAimingShot => weaponManager != null && weaponManager.IsAiming;

        private int GetDefinitionInt(string propertyName, int fallback)
        {
            if (weaponDefinition == null) return fallback;

            FieldInfo field = propertyName switch
            {
                nameof(EffectivePelletCount) => PelletCountField,
                _ => null
            };

            return field != null ? (int)field.GetValue(weaponDefinition) : fallback;
        }

        private float GetDefinitionFloat(string propertyName, float fallback)
        {
            if (weaponDefinition == null) return fallback;

            FieldInfo field = propertyName switch
            {
                nameof(EffectiveSpreadAngle) => SpreadAngleField,
                nameof(EffectiveDamageMultiplier) => DamageMultiplierField,
                _ => null
            };

            return field != null ? (float)field.GetValue(weaponDefinition) : fallback;
        }

        /// <summary>
        /// Handles changes in network object parenting.
        /// </summary>
        public override void OnNetworkObjectParentChanged(NetworkObject parentNetworkObject)
        {
            base.OnNetworkObjectParentChanged(parentNetworkObject);

            if (parentNetworkObject != null)
            {
                Animator animator = GetComponentInParent<Animator>();
                if (animator != null && gunModel != null)
                {
                    Transform spineTransform = animator.GetBoneTransform(HumanBodyBones.Spine);
                    if (spineTransform != null)
                    {
                        gunModel.SetParent(spineTransform);
                    }
                }

                weaponManager = GetComponentInParent<WeaponManager>();
                ownerUpgradeState = GetComponentInParent<PlayerUpgradeState>();
                ownerThirdPersonController = GetComponentInParent<ThirdPersonController>();
                RestoreGunModelScale();
                if (weaponManager != null)
                {
                    weaponManager.shooterWeapon = this;
                    weaponManager.SetCurrentWeapon(this);
                }
                SetEquipped(true);
            }
            else
            {
                StopShoot();
                SetEquipped(true);
                if (gunModel != null)
                {
                    gunModel.SetParent(transform);
                    gunModel.localPosition = originalGunPosition;
                    gunModel.localRotation = originalGunRotation;
                    RestoreGunModelScale();
                }
                if (weaponManager != null && weaponManager.shooterWeapon == this)
                {
                    weaponManager.shooterWeapon = null;
                    weaponManager.SetCurrentWeapon(null); // Clear HUD
                }
                ownerUpgradeState = null;
                ownerThirdPersonController = null;
            }
        }

        private void RestoreGunModelScale()
        {
            if (gunModel == null) return;

            gunModel.localScale = originalGunScale;
        }
    }

    /// <summary>
    /// Defines the firing mode for the shooter weapon.
    /// </summary>
    public enum ShootMode
    {
        Auto,
        Single
    }
}
#endif
