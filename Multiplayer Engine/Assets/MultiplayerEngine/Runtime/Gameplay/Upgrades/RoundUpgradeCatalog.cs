#if UNITY_SERVICES || STEAM_SERVICES
using System.Collections.Generic;

namespace Ignitives.MultiplayerEngine
{
    public enum RoundUpgradeChoice
    {
        MaxHealth,
        Pellet,
        FasterReload,
        MoveSpeed,
        SprintSpeed,
        JumpHeight,
        ExtraJump,
        GlassCannon,
        RecklessShotgun,
        UnluckyPower,
        AmmoRegen,
        KillReload,
        TinyBean,
        BigBean,
        MoonBoots,
        UnarmedRegen,
        ReviveToken,
        Zooooomm,
        StartInvisible,
        HeadStart,
        Dash,
        Shockwave,
        Fireball
    }

    public enum ActiveAbilityType : int
    {
        None = 0,
        Dash = 1,
        Shockwave = 2,
        Fireball = 3
    }

    public readonly struct RoundUpgradeDefinition
    {
        public RoundUpgradeDefinition(RoundUpgradeChoice choice, string displayName, string shortLabel, string description)
        {
            Choice = choice;
            DisplayName = displayName;
            ShortLabel = shortLabel;
            Description = description;
        }

        public RoundUpgradeChoice Choice { get; }
        public string DisplayName { get; }
        public string ShortLabel { get; }
        public string Description { get; }
    }

    public static class RoundUpgradeCatalog
    {
        private static readonly RoundUpgradeDefinition[] definitions =
        {
            new RoundUpgradeDefinition(RoundUpgradeChoice.MaxHealth, "+50 Max Health", "Health", "Increase this player's maximum health by 50."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.Pellet, "+1 Shotgun Pellet", "Shotgun Pellet", "Add one extra pellet to this player's spread weapons."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.FasterReload, "Faster Reload", "Reload", "Reduce this player's reload duration by 15%."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.MoveSpeed, "Move Speed +30%", "Move Speed", "Increase this player's walk speed by 30%."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.JumpHeight, "Jump Height +100%", "Jump Height", "Double this player's jump height."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.ExtraJump, "Extra Jump", "Extra Jump", "Gain one additional jump before touching the ground."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.GlassCannon, "Glass Cannon", "Glass Cannon", "Deal 30% more damage, but lose 50 maximum health."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.RecklessShotgun, "Reckless Shotgun", "Reckless", "Shotguns gain +4 pellets, but shotgun spread increases by 30%."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.UnluckyPower, "Unlucky Power", "Unlucky", "Deal 20% more damage, but shots have a 5% chance to jam and force a reload."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.AmmoRegen, "Ammo Regen", "Ammo Regen", "Slowly regenerate ammo in the held weapon."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.KillReload, "Kill Reload", "Kill Reload", "Killing an enemy instantly reloads your current weapon."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.TinyBean, "Tiny Bean", "Tiny Bean", "Become smaller and harder to hit, but lose maximum health."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.BigBean, "Big Bean", "Big Bean", "Become larger and gain maximum health."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.MoonBoots, "Moon Boots", "Moon Boots", "Jump much higher and fall much slower."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.UnarmedRegen, "Unarmed Regen", "Unarmed Regen", "Slowly heal while holding no weapon."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.ReviveToken, "Revive Token", "Revive", "Survive lethal damage once, consuming a token and restoring 50% max health."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.Zooooomm, "ZOOOOOMM", "ZOOOOOMM", "Move absurdly fast, but colliding with surfaces hurts you."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.StartInvisible, "Start Invisible", "Invisible", "Start each round transparent for 10 seconds. Additional stacks extend the duration."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.HeadStart, "Head Start", "Head Start", "Move freely for 30 seconds, then become rooted but deal massive damage."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.Dash, "Dash", "Dash", "Active: press F to burst quickly in your movement direction."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.Shockwave, "Shockwave", "Shockwave", "Active: press F to blast nearby enemies away from you."),
            new RoundUpgradeDefinition(RoundUpgradeChoice.Fireball, "Fireball", "Fireball", "Active: press F to launch a burning fireball that explodes on impact.")
        };

        public static IReadOnlyList<RoundUpgradeDefinition> All => definitions;

        public static bool Contains(RoundUpgradeChoice choice)
        {
            foreach (RoundUpgradeDefinition definition in definitions)
            {
                if (definition.Choice == choice)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool TryGetDefinition(RoundUpgradeChoice choice, out RoundUpgradeDefinition definition)
        {
            foreach (RoundUpgradeDefinition candidate in definitions)
            {
                if (candidate.Choice != choice) continue;

                definition = candidate;
                return true;
            }

            definition = default;
            return false;
        }

        public static bool IsActiveAbilityChoice(RoundUpgradeChoice choice)
        {
            return TryGetActiveAbilityType(choice, out _);
        }

        public static bool TryGetActiveAbilityType(RoundUpgradeChoice choice, out ActiveAbilityType abilityType)
        {
            abilityType = choice switch
            {
                RoundUpgradeChoice.Dash => ActiveAbilityType.Dash,
                RoundUpgradeChoice.Shockwave => ActiveAbilityType.Shockwave,
                RoundUpgradeChoice.Fireball => ActiveAbilityType.Fireball,
                _ => ActiveAbilityType.None
            };

            return abilityType != ActiveAbilityType.None;
        }

        public static bool TryGetActiveAbilityChoice(ActiveAbilityType abilityType, out RoundUpgradeChoice choice)
        {
            choice = abilityType switch
            {
                ActiveAbilityType.Dash => RoundUpgradeChoice.Dash,
                ActiveAbilityType.Shockwave => RoundUpgradeChoice.Shockwave,
                ActiveAbilityType.Fireball => RoundUpgradeChoice.Fireball,
                _ => default
            };

            return abilityType != ActiveAbilityType.None;
        }

        public static string GetActiveAbilityDisplayName(ActiveAbilityType abilityType)
        {
            return TryGetActiveAbilityChoice(abilityType, out RoundUpgradeChoice choice) &&
                   TryGetDefinition(choice, out RoundUpgradeDefinition definition)
                ? definition.ShortLabel
                : "EMPTY";
        }
    }
}
#endif
