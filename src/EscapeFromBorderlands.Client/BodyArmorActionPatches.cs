using EFT.Ballistics;
using System;
using System.Collections.Generic;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using HarmonyLib;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

[HarmonyPatch(typeof(InventoryController), nameof(InventoryController.RechamberWeapon))]
internal static class BodyArmorManualChamberPatch
{
    private static void Prefix(InventoryController __instance, Weapon weapon, ref Callback callback)
    {
        if (BodyArmor.Get(BackpackRuntime.Actor(__instance)) is not { Human: true, Effect: ArmorEffect.OldHabits, WindowOpen: true, Ready: true } s)
            return;
        var before = weapon.FirstLoadedChamberSlot?.ContainedItem?.Id;
        var previous = callback;
        var generation = BodyArmor.Generation;
        callback = result =>
        {
            if (result.Succeed && generation == BodyArmor.Generation && BodyArmor.Get(s.Player) == s && s.Ready && s.WindowOpen &&
                weapon.FirstLoadedChamberSlot?.ContainedItem is Ammo round && round.Id != before)

            {
                s.Window = 0;
                s.Buff(10, 30);
            }
            previous?.Invoke(result);
        };
    }
}
[HarmonyPatch(typeof(Player.QuickKnifeKickController), nameof(Player.QuickKnifeKickController.Spawn))]
internal static class BodyArmorQuickMeleePatch
{
    private static void Postfix(Player.QuickKnifeKickController __instance)
    {
        if (BodyArmor.Get(BackpackRuntime.Actor(__instance)) is not { Effect: ArmorEffect.TerminalMomentum, Prepared: true, WindowOpen: true } s)
            return;
        s.Prepared = false;
        s.Charges = 1;
        s.Window = Time.time + 3;
        s.Cool(30);
    }
}

[HarmonyPatch(typeof(Player.FirearmController), nameof(Player.FirearmController.SetTriggerPressed))]
internal static class BodyArmorTriggerPatch
{
    private static void Prefix(Player.FirearmController __instance, ref bool pressed)
    {
        var p = WeaponCombatState.Owner(__instance);
        if (pressed && BodyArmor.CannotAttack(p))
        {
            if (BodyArmor.Get(p) is { Effect: ArmorEffect.CocoonProtocol } s)
            {
                s.Until = 0;
                s.Shield = 0;
                BodyArmor.Changed(s);
            }
            pressed = false;
        }
    }
}
[HarmonyPatch]
internal static class BodyArmorMeleeActionPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[] { AccessTools.Method(typeof(Player.KnifeController), nameof(Player.KnifeController.MakeKnifeKick)), AccessTools.Method(typeof(Player.KnifeController), nameof(Player.KnifeController.MakeAlternativeKick)) };
    private static bool Prefix(Player.KnifeController __instance) => !BodyArmor.CannotAttack(BackpackRuntime.Actor(__instance));
    private static void Postfix(Player.KnifeController __instance, bool __result)
    {
        if (!__result || BodyArmor.Get(BackpackRuntime.Actor(__instance)) is not { Effect: ArmorEffect.TerminalMomentum, Prepared: true, WindowOpen: true } s)
            return;
        s.Prepared = false;
        s.Charges = 1;
        s.Window = Time.time + 3;
        s.Cool(30);
    }
}
[HarmonyPatch(typeof(Player.BaseKnifeController), nameof(Player.BaseKnifeController.OnFireEnd))]
internal static class BodyArmorMeleeEndPatch
{
    private static void Postfix(Player.BaseKnifeController __instance)

    {
        if (BodyArmor.Get(BackpackRuntime.Actor(__instance)) is { Effect: ArmorEffect.TerminalMomentum } s)
        {
            s.Charges = 0;
            s.Window = 0;
        }
    }
}
[HarmonyPatch(typeof(Player.FirearmController), nameof(Player.FirearmController.IsInReloadOperation))]
internal static class BodyArmorReloadStatePatch
{
    private static void Postfix(Player.FirearmController __instance, bool __result)

    {
        if (BodyArmor.Get(WeaponCombatState.Owner(__instance)) is { } s)
            s.Reloading = __result;
    }
}
[HarmonyPatch(typeof(Stamina), nameof(Stamina.Consume))]
internal static class BodyArmorHitStaminaPatch
{
    internal struct Snapshot
    {
        internal BodyArmor.State? State; internal float Before;
    }
    private static bool Prefix(Stamina __instance, bool fromDamage, out Snapshot __state)
    {
        __state = default;
        if (fromDamage && BodyArmor.HitStamina.TryGetValue(__instance, out var s))
            __state = new Snapshot { State = s, Before = __instance.Current };
        return true;
    }
    private static void Postfix(Stamina __instance, Snapshot __state)
    {
        if (__state.State is not { } s || __instance.Current >= __state.Before)
            return;
        var factor = ReferenceEquals(__instance, s.Player.Physical.HandsStamina) ? s.Roll.BodyArmor.ArmImpact : s.Roll.BodyArmor.LegImpact;
        __instance.Current += (__state.Before - __instance.Current) * factor;
    }
}
