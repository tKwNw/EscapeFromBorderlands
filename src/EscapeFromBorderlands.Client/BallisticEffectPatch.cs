using EFT.Ballistics;
using EFT.InventoryLogic;
using HarmonyLib;

namespace EscapeFromBorderlands.Client;

[HarmonyPatch(typeof(BallisticsCalculator), nameof(BallisticsCalculator.CreateShot))]
internal static class BallisticEffectPatch
{
    private static void Postfix(
        BallisticsCalculator __instance,
        Ammo ammo,
        int fireIndex,
        string player,
        Item weapon,
        int fragmentIndex,
        Shot __result)
    {
        if (__result is null)
        {
            return;
        }

        var roll = LegendaryRuntime.ResolveShotRoll(weapon);
        // Ordinary bullets have no EFB work when no cartridge or fragment
        // context can affect them. Launcher and grenade payload paths survive.
        if (roll is null && ChestRigRuntime.CurrentShot is null && HatCartridge.Current is null && Eyewear.CurrentShot is null &&
            EarpieceRuntime.CurrentShot is null && !ChestRigCombat.HasFragmentFactors &&
            !(LegendaryGrenadeEffects.HasPayloads && LegendaryGrenadeEffects.Try(weapon, out _)) &&
            __result.Weapon is not Launcher)
            return;
        var directionScope = Eyewear.BeginProjectileDirection(__instance, __result);
        try
        {
            var application = roll is not null && weapon is Weapon firearm
                ? LegendaryRuntime.RegisterShot(firearm, ammo, player, fireIndex, roll.Definition)
                : EffectApplication.Empty;
            if (roll is not null)
            {
                __result.Damage *= roll.DamageMultiplier;
                __result.PenetrationPower *= roll.PenetrationMultiplier;
                __result.RicochetChance = Clamp01(__result.RicochetChance + roll.RicochetChanceBonus);
                __result.FragmentationChance = Clamp01(__result.FragmentationChance + roll.FragmentationChanceBonus);
            }
            if (application.Active)
            {
                __result.Damage *= application.DamageMultiplier;
                __result.PenetrationPower *= application.PenetrationMultiplier;
                __result.ArmorDamage *= application.ArmorDamageMultiplier;
                __result.RicochetChance = Clamp01(__result.RicochetChance + application.RicochetChanceBonus);
                __result.FragmentationChance = Clamp01(__result.FragmentationChance + application.FragmentationChanceBonus);
            }
            ChestRigBallistics.Apply(__result, ammo, player, ref application);
            if (HatCartridge.Current is { } hat && weapon == hat.Gun)
                __result.PenetrationPower *= hat.Penetration;
            if (EarpieceRuntime.CurrentShot is { } earpiece && weapon == earpiece.Weapon)
                __result.Damage *= earpiece.Damage;
            LegendaryGrenadeEffects.Fragment(__result, weapon);
            if (application.Active && application.ProjectileCount > 1)
            {
                __result.Damage *= application.ProjectileDamageMultiplier;
                if (fragmentIndex == 0)
                {
                    using var timing = GrenadeSpikeTrace.MeasureWeapon(application.Definition, "extra projectiles");
                    ProjectileEffectSpawner.Spawn(__instance, __result, application);
                }
            }
            LegendaryRuntime.Associate(__result, application);
            if (application.ExplosionDamageFactor > 0 && !application.BonusProjectile && FikaTransport.Ready)
                FikaSync.Launch(__result, application.ExplosionRadius);
            Eyewear.ApplyProjectile(__instance, __result, fragmentIndex, application);
            if (roll is not null)
                RarityResolver.LogRollOnce(weapon, roll);
        }
        finally
        {
            Eyewear.EndProjectileDirection(directionScope);
        }
    }

    private static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
}
