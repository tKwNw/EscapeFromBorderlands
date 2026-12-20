using System;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

[HarmonyPatch(typeof(AbstractSkillClass), nameof(AbstractSkillClass.OnTrigger))]
internal static class BackpackMovementExperiencePatch
{
    private static void Prefix(AbstractSkillClass __instance, SkillManager.SkillActionClass skillAction, ref float val)
    {
        if (val <= 0f)
            return;
        var p = ActorLookup.Find(__instance, ActorMember.MovementSkill);
        if (p is not null && BackpackRuntime.Is(p, "BP08-1") && ReferenceEquals(skillAction, p.Skills.MovementAction) && p.InputDirection.sqrMagnitude > .0001f && val > 0f)
            val *= 1.75f;
    }
}
[HarmonyPatch(typeof(BreachDoorStateClass), nameof(BreachDoorStateClass.ExecuteDoorInteraction))]
internal static class BackpackBreachRewardPatch
{
    [ThreadStatic] private static (Door? Door, Player? User) Pending;

    private static void Prefix(WorldInteractiveObject interactive, InteractionResult interactionResult, Player user,
        out (Door? Door, Player? User) __state)
    {
        __state = Pending;
        Pending = interactionResult.InteractionType == EInteractionType.Breach && interactive is Door { IsBroken: false } door
            ? (door, user) : default;
    }

    private static void Finalizer((Door? Door, Player? User) __state) => Pending = __state;

    internal static void BeforeSwing(WorldInteractiveObject interactive)
    {
        if (Pending.Door is not { } door || door != interactive || Pending.User is not { } user)
            return;
        Pending.User = null; // Only once per kick, even on reentrant callbacks.
        try
        {
            Eyewear.Breach(user, door);
        }
        catch (Exception e)
        {
            Plugin.LogSource.LogWarning("Breach flash failed: " + e.Message);
        }
    }

    private static void Postfix(WorldInteractiveObject interactive, Player user)
    {
        if (Pending.Door != interactive || interactive is not Door { IsBroken: true })
            return;
        var s = BackpackRuntime.Get(user);
        if (s?.Key == "BP35-3")
            s.Record.Arm("meleeReach", 20f);
    }
}

// KickOpen creates this iterator after its rejection checks and starts it immediately.
// Its factory returns before the first frame of door movement.
[HarmonyPatch(typeof(WorldInteractiveObject), nameof(WorldInteractiveObject.SmoothDoorOpenCoroutine))]
internal static class EyewearBreachSwingPatch
{
    private static void Postfix(WorldInteractiveObject __instance, EDoorState __0, bool __1)
    {
        if (__1 && __0 == EDoorState.Open)
            BackpackBreachRewardPatch.BeforeSwing(__instance);
    }
}
[HarmonyPatch]
internal static class BackpackSearchCompletionPatch
{
    private static MethodBase TargetMethod() => AccessTools.Method(typeof(PlayerSearchControllerClass).BaseType, "method_2");
    private static void Postfix(object __instance, SearchableItemItemClass item)
    {
        var p = BackpackRuntime.Actor(Native.Get(__instance, "PlayerInventoryController_0"));
        if (p is not null)
            BackpackRuntime.Searched(p, item);
    }
}
[HarmonyPatch(typeof(Player.BaseGrenadeHandsController), "method_9")]
internal static class BackpackGrenadeDistancePatch
{
    private static void Prefix(Player.BaseGrenadeHandsController __instance, ref float lowHighThrow)
    {
        if (RarityResolver.Resolve(__instance.Item) is { } roll && roll.Definition.GrenadeChargesPerRaid > 0)
            lowHighThrow *= (float)Math.Sqrt(roll.GrenadeThrowDistanceMultiplier);
        if (ChestRigCombat.GrenadeBonus(__instance, "TR07-2"))
            lowHighThrow *= (float)Math.Sqrt(1.35f);
        var p = BackpackRuntime.Actor(__instance);
        if (p != null && BackpackRuntime.Records.TryGetValue(p.ProfileId, out var r) && r.Active("throwDistance"))
            lowHighThrow *= (float)Math.Sqrt(1.5f);
    }
}
