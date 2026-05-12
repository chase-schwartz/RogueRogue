#if UNITY_SERVICES || STEAM_SERVICES
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ignitives.MultiplayerEngine
{
    /// <summary>
    /// ScriptableObject that stores IK data for weapons.
    /// Each character can have their own WeaponIk asset with character-specific hand positions.
    /// </summary>
    [CreateAssetMenu(fileName = "WeaponIK", menuName = "Ignitives/MultiplayerEngine/WeaponIK")]
    public class WeaponIk : ScriptableObject
    {
        [Tooltip("Array of weapon IK configurations. Each entry defines hand positions for a specific weapon.")]
        public WeaponItem[] weapons;

        // Cached dictionary for O(1) lookups
        private Dictionary<string, WeaponItem> weaponLookup;
        private bool isInitialized = false;

        /// <summary>
        /// Initializes the weapon lookup dictionary. Called automatically on first lookup.
        /// </summary>
        private void InitializeLookup()
        {
            if (isInitialized) return;

            weaponLookup = new Dictionary<string, WeaponItem>();

            if (weapons != null)
            {
                foreach (var weapon in weapons)
                {
                    if (string.IsNullOrEmpty(weapon.weaponId))
                    {
                        Debug.LogWarning($"[WeaponIK] Weapon entry in '{name}' has empty weaponId, skipping.", this);
                        continue;
                    }

                    if (weaponLookup.ContainsKey(weapon.weaponId))
                    {
                        Debug.LogWarning($"[WeaponIK] Duplicate weaponId '{weapon.weaponId}' in '{name}', skipping.", this);
                        continue;
                    }

                    weaponLookup.Add(weapon.weaponId, weapon);
                }
            }

            isInitialized = true;
        }

        /// <summary>
        /// Tries to get the WeaponItem for the specified weaponId.
        /// Uses O(1) dictionary lookup after first access.
        /// </summary>
        /// <param name="weaponId">The weapon identifier to look up.</param>
        /// <param name="weaponItem">The found weapon item, or null if not found.</param>
        /// <returns>True if the weapon was found, false otherwise.</returns>
        public bool TryGetWeapon(string weaponId, out WeaponItem weaponItem)
        {
            InitializeLookup();

            if (string.IsNullOrEmpty(weaponId))
            {
                Debug.LogWarning($"[WeaponIK] Attempted lookup with null or empty weaponId.", this);
                weaponItem = null;
                return false;
            }

            if (weaponLookup.TryGetValue(weaponId, out weaponItem))
            {
                return true;
            }

            Debug.LogWarning($"[WeaponIK] WeaponId '{weaponId}' not found in '{name}'. Available: [{string.Join(", ", weaponLookup.Keys)}]", this);
            return false;
        }

        /// <summary>
        /// Gets the WeaponItem for the specified weaponId.
        /// Returns null if not found (with warning log).
        /// </summary>
        /// <param name="weaponId">The weapon identifier.</param>
        /// <returns>The WeaponItem or null.</returns>
        public WeaponItem GetWeapon(string weaponId)
        {
            TryGetWeapon(weaponId, out WeaponItem item);
            return item;
        }

        /// <summary>
        /// Clears the cached lookup. Call this if you modify the weapons array at runtime.
        /// </summary>
        public void InvalidateCache()
        {
            isInitialized = false;
            weaponLookup?.Clear();
        }

        private void OnEnable()
        {
            // Reset cache when asset is loaded/enabled
            isInitialized = false;
        }

        private void OnValidate()
        {
            // Reset cache when modified in editor
            isInitialized = false;
        }
    }

    /// <summary>
    /// Represents IK configuration for a single weapon type.
    /// </summary>
    [Serializable]
    public class WeaponItem
    {
        [Tooltip("Unique identifier matching the weapon's WeaponId (e.g., 'Rifle', 'Pistol').")]
        public string weaponId;

        [Header("Hold Stance (idle)")]
        [Tooltip("Weapon model position/rotation when holding at rest.")]
        public WeaponTransform holdTransform;
        [Tooltip("Right hand position/rotation when holding the weapon at rest.")]
        public IKTransform rightHandIK;
        [Tooltip("Left hand position/rotation when holding the weapon at rest.")]
        public IKTransform leftHandIK;

        [Header("Aim Stance")]
        [Tooltip("Weapon model position/rotation when aiming.")]
        public WeaponTransform aimTransform;
        [Tooltip("Right hand position/rotation when aiming.")]
        public IKTransform rightHandAimIK;
        [Tooltip("Left hand position/rotation when aiming.")]
        public IKTransform leftHandAimIK;
    }

    /// <summary>
    /// Stores IK target and hint transform data for a hand.
    /// </summary>
    [Serializable]
    public class IKTransform
    {
        [Tooltip("Target position for the hand (local space).")]
        public Vector3 targetPos;
        [Tooltip("Target rotation for the hand.")]
        public Quaternion targetRot;
        [Tooltip("Hint position for the elbow (local space).")]
        public Vector3 hintPos;
    }

    /// <summary>
    /// Stores position and rotation for weapon placement.
    /// </summary>
    [Serializable]
    public class WeaponTransform
    {
        [Tooltip("Local position offset.")]
        public Vector3 position;
        [Tooltip("Local rotation.")]
        public Quaternion rotation;
    }
}
#endif

