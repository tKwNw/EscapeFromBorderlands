using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static class WeaponCombatState
{
    private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly FieldInfo PlayerField = typeof(Player.ItemHandsController).GetField("_player", InstanceFields)!;
    private static readonly FieldInfo AccuracyField = typeof(Player.FirearmController).GetField("float_3", InstanceFields)!;
    private static readonly FieldInfo DispersionField = typeof(Player.FirearmController).GetField("float_4", InstanceFields)!;
    private sealed class PreviousInputs
    {
        internal (float recoil, float ergo, float accuracy) Value;
    }

    private sealed class PreviousInterval
    {
        internal float Value;
    }

    private static ConditionalWeakTable<Player.FirearmController, PreviousInputs> Inputs = new();
    private static readonly HashSet<Player.FirearmController> Refreshing = new();
    private static ConditionalWeakTable<Player.FirearmController.FireOperation, PreviousInterval> SingleIntervals = new();
    public static void ResetSession()
    {
        Inputs = new();
        Refreshing.Clear();
        SingleIntervals = new();
        WeaponAttachmentReadBatch.ResetCompatibility();
    }

    public static void RecordSingleStart(Player.FirearmController.FireOperation operation)
    {
        if (TracksInterval(operation.Weapon))
            SingleIntervals.GetValue(operation, static _ => new PreviousInterval()).Value = operation._singleFireCooldownTime;
    }

    public static void RefreshPreparedSingleInterval(Player.FirearmController controller, Weapon weapon)
    {
        if (controller.CurrentOperation is not Player.FirearmController.FireOperation operation || !SingleIntervals.TryGetValue(operation, out var original))
            return;
        var interval = 60f / Math.Max(1, weapon.SingleFireRate);
        var elapsed = Math.Max(0f, original.Value - operation._singleFireCooldownTime);
        operation._singleFireCooldownTime = Math.Max(0f, interval - elapsed);
        original.Value = interval;
    }

    internal static Player? Owner(Player.FirearmController controller) => PlayerField.GetValue(controller) as Player;
    public static void Refresh(Player.FirearmController controller) => Refresh(controller, controller.Item, Owner(controller));
    internal static void Refresh(Player.FirearmController controller, Weapon? weapon, Player? player, bool forShot = false)
    {
        RarityResolver.TryGetDefinition(weapon, out var definition);
        Refresh(controller, weapon, player, definition, forShot);
    }

    internal static WeaponPerformanceTrace.Route Refresh(Player.FirearmController controller, Weapon? weapon, Player? player, VariantDefinition? definition, bool forShot = false)
    {
        var trace = default(WeaponPerformanceTrace);
        return Refresh(controller, weapon, player, definition, ref trace, forShot);
    }

    internal static WeaponPerformanceTrace.Route Refresh(Player.FirearmController controller, Weapon? weapon, Player? player, VariantDefinition? definition, ref WeaponPerformanceTrace trace, bool forShot = false, bool livePoll = false)
    {
        if (livePoll && !ActorCapabilities.IsHuman(player))
            return WeaponPerformanceTrace.Route.Neutral;
        if (weapon is null)
            return WeaponPerformanceTrace.Route.Neutral;
        var active = definition is not null || HasGearEffects(player ?? BackpackRuntime.Actor(controller), livePoll);
        var route = definition is not null ? WeaponPerformanceTrace.Route.Legendary : active ? WeaponPerformanceTrace.Route.Gear : WeaponPerformanceTrace.Route.Neutral;
        Inputs.TryGetValue(controller, out var previous);
        if ((!active && previous is null) || !Refreshing.Add(controller))
            return route;
        if (!active)
            route = WeaponPerformanceTrace.Route.Restore;
        try
        {
            (float recoil, float ergo, float accuracy) inputs;
            bool changed;
            var intervalRefreshed = false;
            using (new WeaponStatReadBatch.Scope(weapon, player, definition))
            {
                var statStart = trace.Stamp();
                using (var attachments = new WeaponAttachmentReadBatch.Scope(weapon, active && livePoll && !forShot))
                {
                    // Only the already verified compatible poll shares these
                    // live equipment entries; real shots/foreign getters retain
                    // their usual boundaries. Never retain factors across polls.
                    using var gear = WeaponAttachmentReadBatch.IsPolling(weapon) && player is not null ? new EquipmentPresence.ReadScope(player) : default;
                    var readStart = trace.Stamp();
                    var recoil = weapon.RecoilDelta;
                    trace.StatPart(0, readStart);
                    readStart = trace.Stamp();
                    var ergonomics = weapon.ErgonomicsDelta;
                    trace.StatPart(1, readStart);
                    readStart = trace.Stamp();
                    var accuracy = weapon.CenterOfImpactDelta;
                    trace.StatPart(2, readStart);
                    inputs = (recoil, ergonomics, accuracy);
                    trace.ReadStats(statStart, attachments.Used);
                }

                // These controller fields are read by the native cartridge
                // method. Sample at that boundary, or once to restore vanilla.
                if (forShot || !active)
                {
                    AccuracyField.SetValue(controller, weapon.GetTotalCenterOfImpact(false));
                    DispersionField.SetValue(controller, weapon.TotalShotgunDispersion * Headwear.Factor(player, HatStat.Dispersion));
                }

                changed = previous is null || previous.Value != inputs;
                if (active && !changed && controller.CurrentOperation is Player.FirearmController.AutomaticFireOperation current)
                {
                    // No native animator callback intervened in this scope.
                    var intervalStart = trace.Stamp();
                    RefreshInterval(current, weapon);
                    trace.Interval(intervalStart);
                    intervalRefreshed = true;
                }
            }

            if (changed)
            {
                var applyStart = trace.Stamp();
                (previous ?? Inputs.GetValue(controller, static _ => new PreviousInputs())).Value = inputs;
                controller.RecalculateErgonomic();
                player?.ProceduralWeaponAnimation?.UpdateWeaponVariables();
                controller.UpdateHipInaccuracy();
                trace.Apply(applyStart);
            }

            if (!active)
                Inputs.Remove(controller);
            if (!intervalRefreshed && controller.CurrentOperation is Player.FirearmController.AutomaticFireOperation automatic)
            {
                var intervalStart = trace.Stamp();
                RefreshInterval(automatic, weapon);
                trace.Interval(intervalStart);
            }
        }
        finally
        {
            Refreshing.Remove(controller);
        }

        return route;
    }

    private static bool HasGearEffects(Player? player, bool livePoll)
    {
        if (player is null)
            return false;
        var eyewear = livePoll ? Eyewear.ChangesFirearm(player) : Eyewear.Get(player) is not null;
        if (!EquipmentPresence.Has(player, GearKind.Headwear | GearKind.Rig | GearKind.Earpiece | GearKind.BodyArmor) && !eyewear && !GrenadeBuffs.ChangesFirearm(player))
            return false;
        var observed = PlayerRefresh.CanObserve(player);
        // Explicit refreshes and cartridge boundaries retain their full path.
        return eyewear || BodyArmor.ChangesFirearm(player) || (livePoll ? Headwear.ChangesFirearm(player) : Headwear.Get(player) is not null) || ChestRigRuntime.Get(player, observed) is not null || GrenadeBuffs.ChangesFirearm(player, observed) || EarpieceRuntime.ChangesFirearm(player, observed);
    }

    internal static bool TracksInterval(Weapon weapon)
    {
        if (RarityResolver.TryGetDefinition(weapon, out _))
            return true;
        var owner = Headwear.Owner(weapon);
        return BodyArmor.ChangesFirearm(owner) || Headwear.Get(owner) is not null || Eyewear.Get(owner) is not null || ChestRigRuntime.Get(owner) is not null || EarpieceRuntime.Get(owner) is not null;
    }

    internal static int? PreparedRemaining(Player.FirearmController controller, Weapon weapon, Ammo ammo) => PreparedRemaining(controller, weapon, ammo, Owner(controller));
    internal static int? PreparedRemaining(Player.FirearmController controller, Weapon weapon, Ammo ammo, Player? player)
    {
        if (Eyewear.Get(player) is { Key: "EW022" } && EyewearAmmo.IsRetained(weapon, ammo))
            return LegendaryRuntime.RemainingAmmo(weapon);
        // Double-tap can remove both cartridges before firing. Retain the
        // native ammo identity and per-barrel count without a LINQ closure.
        if (controller.CurrentOperation is not Player.FirearmController.FireOnlyBarrelFireOperation barrels)
            return null;
        foreach (var shot in barrels._singleShotsData)
        {
            if (shot.AmmoToFire != ammo)
                continue;
            return shot.AmmoCountInChamberBeforeShot > 0 ? shot.AmmoCountInChamberBeforeShot + weapon.GetCurrentMagazineCount() : null;
        }

        return null;
    }

    public static void RefreshInterval(Player.FirearmController.AutomaticFireOperation operation, Weapon weapon)
    {
        var heat = weapon.MalfState.OverheatFirerateMult;
        var interval = 60f / (Math.Max(1, weapon.FireRate) * (heat > 0f ? heat : 1f));
        if (Math.Abs(interval - operation._shotsTime) <= 0.000001f)
            return;
        var progress = operation._shotsTime > 0f ? operation.float_7 / operation._shotsTime : 0f;
        operation._shotsTime = interval;
        operation.float_7 = progress * interval;
    }
}

[HarmonyPatch(typeof(Player.FirearmController), nameof(Player.FirearmController.Shot))]
internal static class WeaponCartridgePreparationPatch
{
    private static void Prefix(Player.FirearmController __instance, Weapon weapon, Ammo ammo, out LegendaryRuntime.ShotScope? __state)
    {
        var player = WeaponCombatState.Owner(__instance);
        var remaining = WeaponCombatState.PreparedRemaining(__instance, weapon, ammo, player);
        __state = LegendaryRuntime.BeginShot(weapon, ammo, player?.ProfileId ?? string.Empty, remaining);
        // Gear can change dispersion on an otherwise vanilla firearm as well.
        WeaponCombatState.Refresh(__instance, __instance.Item, player, forShot: true);
        WeaponCombatState.RefreshPreparedSingleInterval(__instance, weapon);
    }

    private static Exception? Finalizer(LegendaryRuntime.ShotScope? __state, Exception? __exception)
    {
        LegendaryRuntime.EndShot(__state);
        return __exception;
    }
}

[HarmonyPatch(typeof(Player.FirearmController), nameof(Player.FirearmController.InitiateShot))]
internal static class WeaponShellCenterPatch
{
    private static void Prefix(IWeapon weapon, Vector3 shotDirection)
    {
        if (weapon.Item is Weapon receiver)
        {
            LegendaryRuntime.SetShotCenter(receiver, shotDirection);
            Eyewear.SetShotCenter(receiver, shotDirection);
        }
    }
}

[HarmonyPatch(typeof(Ammo), nameof(Ammo.ProjectileCount), MethodType.Getter)]
internal static class WeaponTotalProjectileCountPatch
{
    private static void Postfix(Ammo __instance, ref int __result)
    {
        // Instance-scoped only: do not change the shared ammunition template.
        if (LegendaryRuntime.ReplaceNaturalPellets(__instance))
            __result = 1;
    }
}

[HarmonyPatch(typeof(Player.FirearmController), nameof(Player.FirearmController.ManualUpdate))]
internal static class WeaponLiveCombatStatePatch
{
    private static void Prefix(Player.FirearmController __instance, Player? ____player, out LegendaryFireModePatch.ModeScope? __state)
    {
        var weapon = __instance.Item;
        RarityResolver.TryGetDefinition(weapon, out var definition);
        if (!ActorCapabilities.IsHuman(____player))
        {
            // Bot live polling is excluded; retain only its carrier fire-mode
            // scope. Actual cartridge/shot refreshes still use their full route.
            __state = weapon is not null && definition is not null ? LegendaryFireModePatch.BeginCarrier(weapon, definition) : null;
            return;
        }

        var trace = WeaponPerformanceTrace.Begin();
        LegendaryRuntime.UpdateLiveState(____player, weapon, definition);
        trace.Observe();
        __state = weapon is not null && definition is not null ? LegendaryFireModePatch.BeginCarrier(weapon, definition) : null;
        trace.Carrier();
        var route = WeaponCombatState.Refresh(__instance, weapon, ____player, definition, ref trace, livePoll: true);
        trace.Complete(route, definition);
    }

    private static Exception? Finalizer(LegendaryFireModePatch.ModeScope? __state, Exception? __exception)
    {
        LegendaryFireModePatch.EndCarrier(__state);
        return __exception;
    }
}

[HarmonyPatch(typeof(Player.FirearmController.AutomaticFireOperation), nameof(Player.FirearmController.AutomaticFireOperation.Update))]
internal static class WeaponAutomaticIntervalPatch
{
    private static void Prefix(Player.FirearmController.AutomaticFireOperation __instance)
    {
        var weapon = __instance.Weapon;
        if (WeaponCombatState.TracksInterval(weapon))
            WeaponCombatState.RefreshInterval(__instance, weapon);
    }
}

[HarmonyPatch]
internal static class LegendaryCarrierAnimationPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => AccessTools.GetTypesFromAssembly(typeof(Player.FirearmController).Assembly).Where(type => typeof(Player.FirearmController.FireOperation).IsAssignableFrom(type)).SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly)).Where(method => method.Name is "Start" or "PrepareShot" or "OnFireEvent" or "OnAddAmmoInChamber" or "OnFireEndEvent" or "OnIdleStartEvent" or "Update" or "FastForward");
    private static void Prefix(Player.FirearmController.FireOperation __instance, out LegendaryFireModePatch.ModeScope? __state) => __state = LegendaryFireModePatch.BeginCarrier(__instance.Weapon);
    private static void Postfix(Player.FirearmController.FireOperation __instance, MethodBase __originalMethod)
    {
        if (__originalMethod.Name == "Start")
            WeaponCombatState.RecordSingleStart(__instance);
    }

    private static Exception? Finalizer(LegendaryFireModePatch.ModeScope? __state, Exception? __exception)
    {
        LegendaryFireModePatch.EndCarrier(__state);
        return __exception;
    }
}
