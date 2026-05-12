#if UNITY_SERVICES || STEAM_SERVICES
using Unity.Netcode;
using UnityEngine;

namespace Ignitives.MultiplayerEngine
{
    public struct UpgradeStackEntry : INetworkSerializable, System.IEquatable<UpgradeStackEntry>
    {
        public RoundUpgradeChoice Choice;
        public int Count;

        public UpgradeStackEntry(RoundUpgradeChoice choice, int count)
        {
            Choice = choice;
            Count = count;
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            int choiceValue = (int)Choice;
            serializer.SerializeValue(ref choiceValue);
            if (serializer.IsReader)
            {
                Choice = (RoundUpgradeChoice)choiceValue;
            }

            serializer.SerializeValue(ref Count);
        }

        public bool Equals(UpgradeStackEntry other)
        {
            return Choice == other.Choice && Count == other.Count;
        }
    }

    public class PlayerUpgradeState : NetworkBehaviour
    {
        public NetworkVariable<int> BonusMaxHealth = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> BonusPellets = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> ReloadDurationMultiplier = new NetworkVariable<float>(
            1f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> MoveSpeedMultiplier = new NetworkVariable<float>(
            1f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> ZoomMoveSpeedMultiplier = new NetworkVariable<float>(
            1f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> SprintSpeedMultiplier = new NetworkVariable<float>(
            1f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> JumpHeightMultiplier = new NetworkVariable<float>(
            1f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> GravityMultiplier = new NetworkVariable<float>(
            1f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> ExtraJumps = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> DamageMultiplier = new NetworkVariable<float>(
            1f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> ShotgunSpreadMultiplier = new NetworkVariable<float>(
            1f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> JamChance = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> AmmoRegenPerSecond = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> UnarmedHealPerSecond = new NetworkVariable<float>(
            0f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<int> ReviveTokens = new NetworkVariable<int>(
            0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> KillReloadEnabled = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<float> BodyScaleMultiplier = new NetworkVariable<float>(
            1f,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<bool> HeadStartRooted = new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<double> HeadStartEndNetworkTime = new NetworkVariable<double>(
            0d,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<ActiveAbilityType> SelectedActiveAbility = new NetworkVariable<ActiveAbilityType>(
            ActiveAbilityType.None,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkVariable<double> ActiveAbilityReadyNetworkTime = new NetworkVariable<double>(
            0d,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public NetworkList<UpgradeStackEntry> UpgradeStacks { get; private set; }

        public int BonusMaxHealthValue => BonusMaxHealth.Value;
        public int BonusPelletsValue => BonusPellets.Value;
        public float ReloadDurationMultiplierValue => ReloadDurationMultiplier.Value;
        public float MoveSpeedMultiplierValue => MoveSpeedMultiplier.Value;
        public float ZoomMoveSpeedMultiplierValue => ZoomMoveSpeedMultiplier.Value;
        public float SprintSpeedMultiplierValue => SprintSpeedMultiplier.Value;
        public float JumpHeightMultiplierValue => JumpHeightMultiplier.Value;
        public float GravityMultiplierValue => GravityMultiplier.Value;
        public int ExtraJumpsValue => ExtraJumps.Value;
        public float DamageMultiplierValue => DamageMultiplier.Value;
        public float ShotgunSpreadMultiplierValue => ShotgunSpreadMultiplier.Value;
        public float JamChanceValue => JamChance.Value;
        public float AmmoRegenPerSecondValue => AmmoRegenPerSecond.Value;
        public float UnarmedHealPerSecondValue => UnarmedHealPerSecond.Value;
        public int ReviveTokensValue => ReviveTokens.Value;
        public bool KillReloadEnabledValue => KillReloadEnabled.Value;
        public float BodyScaleMultiplierValue => BodyScaleMultiplier.Value;
        public bool HeadStartRootedValue => HeadStartRooted.Value;
        public double HeadStartEndNetworkTimeValue => HeadStartEndNetworkTime.Value;
        public ActiveAbilityType SelectedActiveAbilityValue => SelectedActiveAbility.Value;
        public double ActiveAbilityReadyNetworkTimeValue => ActiveAbilityReadyNetworkTime.Value;
        public int HeadStartStackCount => GetUpgradeStackCount(RoundUpgradeChoice.HeadStart);
        public float HeadStartRootedDamageMultiplierValue => HeadStartRooted.Value && HeadStartStackCount > 0
            ? 1f + (2f * HeadStartStackCount)
            : 1f;

        private void Awake()
        {
            UpgradeStacks = new NetworkList<UpgradeStackEntry>();
        }

        private void OnDestroy()
        {
            UpgradeStacks?.Dispose();
        }

        public void AddMaxHealthBonus(int amount)
        {
            if (!IsServer || amount <= 0) return;

            AddUpgradeStack(RoundUpgradeChoice.MaxHealth);
            BonusMaxHealth.Value += amount;

            HealthManager healthManager = GetComponent<HealthManager>();
            if (healthManager != null)
            {
                healthManager.AddMaxHealth(amount);
            }
        }

        public void AddBonusPellets(int amount)
        {
            if (!IsServer || amount <= 0) return;

            AddUpgradeStack(RoundUpgradeChoice.Pellet);
            BonusPellets.Value += amount;
        }

        public void MultiplyReloadDuration(float multiplier)
        {
            if (!IsServer || multiplier <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.FasterReload);
            ReloadDurationMultiplier.Value = Mathf.Max(0.1f, ReloadDurationMultiplier.Value * multiplier);
        }

        public void MultiplyMoveSpeed(float multiplier)
        {
            if (!IsServer || multiplier <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.MoveSpeed);
            MoveSpeedMultiplier.Value = Mathf.Max(0.1f, MoveSpeedMultiplier.Value * multiplier);
        }

        public void ApplyZooooomm(float speedMultiplier)
        {
            if (!IsServer || speedMultiplier <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.Zooooomm);
            ZoomMoveSpeedMultiplier.Value = Mathf.Max(1f, ZoomMoveSpeedMultiplier.Value * speedMultiplier);
        }

        public void MultiplySprintSpeed(float multiplier)
        {
            if (!IsServer || multiplier <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.SprintSpeed);
            SprintSpeedMultiplier.Value = Mathf.Max(0.1f, SprintSpeedMultiplier.Value * multiplier);
        }

        public void MultiplyJumpHeight(float multiplier)
        {
            if (!IsServer || multiplier <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.JumpHeight);
            JumpHeightMultiplier.Value = Mathf.Max(0.1f, JumpHeightMultiplier.Value * multiplier);
        }

        public void ApplyMoonBoots(float jumpMultiplier, float gravityMultiplier)
        {
            if (!IsServer || jumpMultiplier <= 0f || gravityMultiplier <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.MoonBoots);
            JumpHeightMultiplier.Value = Mathf.Max(0.1f, JumpHeightMultiplier.Value * jumpMultiplier);
            GravityMultiplier.Value = Mathf.Clamp(GravityMultiplier.Value * gravityMultiplier, 0.15f, 2f);
        }

        public void AddExtraJump(int amount)
        {
            if (!IsServer || amount <= 0) return;

            AddUpgradeStack(RoundUpgradeChoice.ExtraJump);
            ExtraJumps.Value += amount;
        }

        public void MultiplyDamage(float multiplier)
        {
            if (!IsServer || multiplier <= 0f) return;

            DamageMultiplier.Value = Mathf.Max(0.1f, DamageMultiplier.Value * multiplier);
        }

        public void MultiplyShotgunSpread(float multiplier)
        {
            if (!IsServer || multiplier <= 0f) return;

            ShotgunSpreadMultiplier.Value = Mathf.Max(0.1f, ShotgunSpreadMultiplier.Value * multiplier);
        }

        public void AddJamChance(float amount)
        {
            if (!IsServer || amount <= 0f) return;

            JamChance.Value = Mathf.Clamp01(JamChance.Value + amount);
        }

        public void AddAmmoRegen(float ammoPerSecond)
        {
            if (!IsServer || ammoPerSecond <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.AmmoRegen);
            AmmoRegenPerSecond.Value += ammoPerSecond;
        }

        public void AddUnarmedHeal(float healPerSecond)
        {
            if (!IsServer || healPerSecond <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.UnarmedRegen);
            UnarmedHealPerSecond.Value += healPerSecond;
        }

        public void AddReviveToken(int amount = 1)
        {
            if (!IsServer || amount <= 0) return;

            AddUpgradeStack(RoundUpgradeChoice.ReviveToken, amount);
            ReviveTokens.Value += amount;
        }

        public void AddStartInvisible()
        {
            if (!IsServer) return;

            AddUpgradeStack(RoundUpgradeChoice.StartInvisible);
        }

        public void AddHeadStart()
        {
            if (!IsServer) return;

            AddUpgradeStack(RoundUpgradeChoice.HeadStart);
        }

        public void SetActiveAbility(ActiveAbilityType abilityType)
        {
            if (!IsServer) return;

            RemoveActiveAbilityStacks();
            SelectedActiveAbility.Value = abilityType;
            ActiveAbilityReadyNetworkTime.Value = 0d;

            if (RoundUpgradeCatalog.TryGetActiveAbilityChoice(abilityType, out RoundUpgradeChoice choice))
            {
                AddUpgradeStack(choice);
            }
        }

        public void SetActiveAbilityCooldownReadyTime(double readyNetworkTime)
        {
            if (!IsServer) return;

            ActiveAbilityReadyNetworkTime.Value = System.Math.Max(0d, readyNetworkTime);
        }

        public void ResetActiveAbilityCooldown()
        {
            if (!IsServer) return;

            ActiveAbilityReadyNetworkTime.Value = 0d;
        }

        public void SetHeadStartRooted(bool rooted)
        {
            if (!IsServer) return;

            HeadStartRooted.Value = rooted;
            if (rooted)
            {
                HeadStartEndNetworkTime.Value = 0d;
            }
        }

        public void SetHeadStartEndNetworkTime(double endNetworkTime)
        {
            if (!IsServer) return;

            HeadStartEndNetworkTime.Value = endNetworkTime;
        }

        public float GetStartInvisibleDuration()
        {
            int stackCount = GetUpgradeStackCount(RoundUpgradeChoice.StartInvisible);
            if (stackCount <= 0) return 0f;

            return 10f + ((stackCount - 1) * 2f);
        }

        public bool TryConsumeReviveToken()
        {
            if (!IsServer || ReviveTokens.Value <= 0) return false;

            ReviveTokens.Value--;
            return true;
        }

        public void AddKillReload()
        {
            if (!IsServer) return;

            AddUpgradeStack(RoundUpgradeChoice.KillReload);
            KillReloadEnabled.Value = true;
        }

        public void MultiplyBodyScale(float multiplier)
        {
            if (!IsServer || multiplier <= 0f) return;

            ApplyBodyScaleMultiplier(multiplier);
        }

        public void ApplyGlassCannon(float damageMultiplier, int maxHealthDelta)
        {
            if (!IsServer || damageMultiplier <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.GlassCannon);
            MultiplyDamage(damageMultiplier);
            ApplyMaxHealthDelta(maxHealthDelta);
        }

        public void ApplyRecklessShotgun(int bonusPellets, float spreadMultiplier)
        {
            if (!IsServer || bonusPellets <= 0 || spreadMultiplier <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.RecklessShotgun);
            BonusPellets.Value += bonusPellets;
            ShotgunSpreadMultiplier.Value = Mathf.Max(0.1f, ShotgunSpreadMultiplier.Value * spreadMultiplier);
        }

        public void ApplyUnluckyPower(float damageMultiplier, float jamChance)
        {
            if (!IsServer || damageMultiplier <= 0f || jamChance <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.UnluckyPower);
            MultiplyDamage(damageMultiplier);
            JamChance.Value = Mathf.Clamp01(JamChance.Value + jamChance);
        }

        public void ApplyTinyBean(float bodyScaleMultiplier, int maxHealthDelta)
        {
            if (!IsServer || bodyScaleMultiplier <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.TinyBean);
            ApplyBodyScaleMultiplier(bodyScaleMultiplier);
            ApplyMaxHealthDelta(maxHealthDelta);
        }

        public void ApplyBigBean(float bodyScaleMultiplier, int maxHealthDelta)
        {
            if (!IsServer || bodyScaleMultiplier <= 0f) return;

            AddUpgradeStack(RoundUpgradeChoice.BigBean);
            ApplyBodyScaleMultiplier(bodyScaleMultiplier);
            ApplyMaxHealthDelta(maxHealthDelta);
        }

        public int GetUpgradeStackCount(RoundUpgradeChoice choice)
        {
            if (UpgradeStacks == null) return 0;

            for (int i = 0; i < UpgradeStacks.Count; i++)
            {
                UpgradeStackEntry entry = UpgradeStacks[i];
                if (entry.Choice == choice)
                {
                    return entry.Count;
                }
            }

            return 0;
        }

        public void TryReloadCurrentWeaponOnKill()
        {
            if (!IsServer || !KillReloadEnabled.Value) return;

            WeaponManager weaponManager = GetComponent<WeaponManager>();
            ShooterWeapon shooterWeapon = weaponManager != null ? weaponManager.shooterWeapon : GetComponentInChildren<ShooterWeapon>();
            if (shooterWeapon == null) return;

            shooterWeapon.InstantRefillMagazine();
        }

        private void AddUpgradeStack(RoundUpgradeChoice choice, int amount = 1)
        {
            if (!IsServer || UpgradeStacks == null || amount <= 0) return;

            for (int i = 0; i < UpgradeStacks.Count; i++)
            {
                UpgradeStackEntry entry = UpgradeStacks[i];
                if (entry.Choice != choice) continue;

                entry.Count += amount;
                UpgradeStacks[i] = entry;
                return;
            }

            UpgradeStacks.Add(new UpgradeStackEntry(choice, amount));
        }

        private void RemoveActiveAbilityStacks()
        {
            if (!IsServer || UpgradeStacks == null) return;

            for (int i = UpgradeStacks.Count - 1; i >= 0; i--)
            {
                if (RoundUpgradeCatalog.IsActiveAbilityChoice(UpgradeStacks[i].Choice))
                {
                    UpgradeStacks.RemoveAt(i);
                }
            }
        }

        private void ApplyMaxHealthDelta(int amount)
        {
            HealthManager healthManager = GetComponent<HealthManager>();
            if (healthManager != null)
            {
                healthManager.AddMaxHealth(amount);
            }
        }

        private void ApplyBodyScaleMultiplier(float multiplier)
        {
            BodyScaleMultiplier.Value = Mathf.Clamp(BodyScaleMultiplier.Value * multiplier, 0.6f, 1.5f);

            PlayerBodyScaleController bodyScaleController = GetComponent<PlayerBodyScaleController>();
            if (bodyScaleController != null)
            {
                bodyScaleController.ForceApplyCurrentScale();
            }
        }
    }
}
#endif
