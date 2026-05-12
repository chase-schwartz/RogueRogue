#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections.Generic;
using UnityEngine;

namespace Ignitives.MultiplayerEngine
{
    [CreateAssetMenu(fileName = "ShooterWeaponDefinition", menuName = "Ignitives/MultiplayerEngine/Shooter Weapon Definition")]
    public class ShooterWeaponDefinition : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private string weaponId;
        [SerializeField] private string displayName;
        [SerializeField] private Sprite icon;

        [Header("Fire Settings")]
        [SerializeField] private float fireRate = 0.1f;
        [SerializeField] private float projectileSpeed = 200f;
        [SerializeField] private ShootMode firingMode = ShootMode.Auto;

        [Header("Shot Pattern")]
        [SerializeField] private int pelletCount = 1;
        [SerializeField] private float spreadAngle = 0f;
        [SerializeField] private float adsSpreadMultiplier = 0.65f;
        [SerializeField] private float damageMultiplier = 1f;
        [SerializeField] private float headshotMultiplier = 1f;

        [Header("Explosion")]
        [SerializeField] private bool useExplosionDamage;
        [SerializeField] private float explosionRadius = 4.5f;
        [SerializeField] private float explosionInnerFullDamageRadius = 1f;
        [SerializeField] private int explosionMinDamage = 40;
        [SerializeField] private float explosionSelfDamageMultiplier = 1f;

        [Header("Ammo")]
        [SerializeField] private int magazineSize = 30;
        [SerializeField] private int reserveAmmo = 90;
        [SerializeField] private float reloadDuration = 1.5f;

        [Header("Held Modifiers")]
        [SerializeField] private float heldMoveSpeedMultiplier = 1f;

        [Header("Recoil")]
        [SerializeField] private Vector2[] recoilPattern = { new Vector2(0f, 0.15f), new Vector2(0.08f, 0.35f), new Vector2(-0.08f, 0.6f) };
        [SerializeField] private float recoilHipfireMultiplier = 1.25f;
        [SerializeField] private float recoilAdsMultiplier = 0.6f;
        [SerializeField] private float recoilTailClimb = 0.18f;
        [SerializeField] private float recoilTailWiggle = 0.25f;
        [SerializeField] private float bloomHipfirePerShot = 0.15f;
        [SerializeField] private float bloomAdsPerShot = 0.04f;
        [SerializeField] private float maxBloom = 2f;
        [SerializeField] private float maxAdsBloom = 0.35f;
        [SerializeField] private float cameraRecoilRecoveryScale = 0f;
        [SerializeField] private float cameraRecoilRecoveryRate = 1.25f;
        [SerializeField] private float recoilRecoveryRate = 8f;
        [SerializeField] private float recoilResetDelay = 0.25f;

        [Header("Audio")]
        [SerializeField] private AudioClip gunfireAudioClip;
        [SerializeField] private AudioClip reloadAudioClip;

        public string WeaponId => weaponId;
        public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? weaponId : displayName;
        public Sprite Icon => icon;
        public float FireRate => fireRate;
        public float ProjectileSpeed => projectileSpeed;
        public int MagazineSize => magazineSize;
        public int ReserveAmmo => reserveAmmo;
        public float ReloadDuration => reloadDuration;
        public ShootMode FiringMode => firingMode;
        public float HeadshotMultiplier => headshotMultiplier;
        public bool UseExplosionDamage => useExplosionDamage;
        public float ExplosionRadius => explosionRadius;
        public float ExplosionInnerFullDamageRadius => explosionInnerFullDamageRadius;
        public int ExplosionMinDamage => explosionMinDamage;
        public float ExplosionSelfDamageMultiplier => explosionSelfDamageMultiplier;
        public float AdsSpreadMultiplier => adsSpreadMultiplier;
        public float HeldMoveSpeedMultiplier => heldMoveSpeedMultiplier;
        public IReadOnlyList<Vector2> RecoilPattern => recoilPattern;
        public float RecoilHipfireMultiplier => recoilHipfireMultiplier;
        public float RecoilAdsMultiplier => recoilAdsMultiplier;
        public float RecoilTailClimb => recoilTailClimb;
        public float RecoilTailWiggle => recoilTailWiggle;
        public float BloomHipfirePerShot => bloomHipfirePerShot;
        public float BloomAdsPerShot => bloomAdsPerShot;
        public float MaxBloom => maxBloom;
        public float MaxAdsBloom => maxAdsBloom;
        public float CameraRecoilRecoveryScale => cameraRecoilRecoveryScale;
        public float CameraRecoilRecoveryRate => cameraRecoilRecoveryRate;
        public float RecoilRecoveryRate => recoilRecoveryRate;
        public float RecoilResetDelay => recoilResetDelay;
        public AudioClip GunfireAudioClip => gunfireAudioClip;
        public AudioClip ReloadAudioClip => reloadAudioClip;
    }
}
#endif
