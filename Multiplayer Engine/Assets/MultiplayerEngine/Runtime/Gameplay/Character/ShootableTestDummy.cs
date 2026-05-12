#if UNITY_SERVICES || STEAM_SERVICES
using UnityEngine;

namespace Ignitives.MultiplayerEngine
{
    public class ShootableTestDummy : MonoBehaviour
    {
        [SerializeField] private int maxHealth = 100;
        [SerializeField] private int currentHealth;

        public event System.Action<ShootableTestDummy> OnDeath;

        private Vector3 originalPosition;
        private Quaternion originalRotation;
        private bool isDead;

        public bool IsDead => isDead;

        private void Awake()
        {
            originalPosition = transform.position;
            originalRotation = transform.rotation;
            ResetHealth();
        }

        public void TakeDamage(DamageMessage damageMessage)
        {
            if (isDead) return;

            currentHealth = Mathf.Max(0, currentHealth - damageMessage.damage);
            Debug.Log($"[ShootableTestDummy] Took {damageMessage.damage} damage from {damageMessage.source}. Remaining health: {currentHealth}", this);

            if (currentHealth <= 0)
            {
                isDead = true;
                Debug.Log("[ShootableTestDummy] Health reached 0.", this);
                PlayerUpgradeState attackerUpgradeState = HealthManager.ResolveAttackerUpgradeState(damageMessage.sender);
                FindFirstObjectByType<SpawnManager>()?.ReportDummyKill(attackerUpgradeState != null ? attackerUpgradeState.NetworkObject : null, "Test Dummy", damageMessage.source, damageMessage.weaponDisplayName);
                attackerUpgradeState?.TryReloadCurrentWeaponOnKill();
                OnDeath?.Invoke(this);
            }
        }

        public void ResetForRound()
        {
            transform.SetPositionAndRotation(originalPosition, originalRotation);
            ResetHealth();
        }

        public void ResetHealth()
        {
            currentHealth = maxHealth;
            isDead = false;
        }
    }
}
#endif
