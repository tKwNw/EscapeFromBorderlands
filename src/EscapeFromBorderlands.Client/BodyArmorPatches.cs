using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using HarmonyLib;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

[HarmonyPatch(typeof(Player), nameof(Player.ApplyShot))]
internal static class BodyArmorShotPatch
{
    private static void Prefix(Player __instance, ref DamageInfoStruct damageInfo, ShotIdStruct shotId, out BodyArmor.Impact? __state) =>
        __state = BodyArmor.BeginImpact(__instance, ref damageInfo, shotId.String_0 ?? "", true);
    private static Exception? Finalizer(BodyArmor.Impact? __state, Exception? __exception)
    {
        BodyArmor.EndImpact(__state);
        return __exception;
    }
}
[HarmonyPatch(typeof(Player), nameof(Player.ProceedDamageThroughArmor))]
internal static class BodyArmorCoveredPatch
{
    private static void Postfix(Player __instance, DamageInfoStruct damageInfo)
    {
        if (BodyArmor.CurrentImpact is { } impact && impact.Victim == __instance)
            BodyArmor.AfterArmor(impact, in damageInfo);
        FikaCompatibility.ArmorResolved(__instance, damageInfo);
    }
}
[HarmonyPatch(typeof(Player), nameof(Player.ApplyDamageInfo))]
internal static class BodyArmorDirectPatch
{
    private static void Prefix(Player __instance, ref DamageInfoStruct damageInfo, out BodyArmor.Impact? __state)
    {
        var header = FikaCompatibility.Header(__instance);
        var incoming = damageInfo.Damage;
        var shield = header?.Losses != null && BodyArmor.Get(__instance) is { } wearer &&
            (wearer.ShieldUntil <= 0 || UnityEngine.Time.time < wearer.ShieldUntil) ? wearer.Shield : 0;
        var round = header == null ? "" : header.From + "/" + header.Item + "/" + header.Round;
        __state = BodyArmor.CurrentImpact?.Victim == __instance ? null : BodyArmor.BeginImpact(__instance, ref damageInfo, round, true);
        if (header?.Losses != null && damageInfo.DamageType == EDamageType.Bullet &&
            (damageInfo.Weapon == null || header.Item == damageInfo.Weapon.Id))
            FikaSync.SettleWear(__instance, header, incoming, shield);
        if (__state != null && header != null && (header.Flags & 1) != 0)
        {
            __state.Covered = true;
            __state.Stopped = (header.Flags & 32) != 0;
            if (__state.Defender is { } defender && header.To == __instance.ProfileId && header.Section.Length > 0)
                foreach (var plate in defender.Sections)
                    if (plate.Item.Id == header.Section)
                    {
                        BodyArmor.Covered(defender, plate, in damageInfo, header.Amount);
                        break;
                    }
            BodyArmor.AfterArmor(__state, in damageInfo);
        }
    }
    private static Exception? Finalizer(BodyArmor.Impact? __state, Exception? __exception)
    {
        BodyArmor.EndImpact(__state);
        return __exception;
    }
}
[HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.ApplyDamage))]
internal static class BodyArmorHealthPatch
{
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        // The getter is declared on the constructed generic base. Looking it up
        // through ActiveHealthController gives a different ReflectedType, which
        // Harmony does not consider equal to the MethodInfo in the native IL.
        var body = AccessTools.PropertyGetter(typeof(ActiveHealthController).BaseType, "Dictionary_0");
        var changed = false;
        foreach (var code in instructions)
        {
            if (!changed && code.Calls(body))
            {
                // Native damage coefficients are already applied at this point.
                // Change the damage argument itself so native overflow uses the capped value.
                var first = new CodeInstruction(OpCodes.Ldarg_0);
                code.MoveLabelsTo(first);
                yield return first;
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Ldarg_2);
                yield return new CodeInstruction(OpCodes.Ldarg_3);
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BodyArmor), nameof(BodyArmor.FinalDamage)));
                yield return new CodeInstruction(OpCodes.Starg_S, (byte)2);
                changed = true;
            }
            yield return code;
        }
        if (!changed)
            throw new InvalidOperationException("Native health damage boundary not found.");
    }
    internal struct Scope
    {
        internal int Depth, Generation;
        internal bool Work;
        internal float Health, Chest;
        internal BodyArmor.State? Defender, Attacker;
        internal BodyArmor.Impact? Impact;
    }
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(ActiveHealthController __instance, EBodyPart bodyPart, ref float damage, ref DamageInfoStruct damageInfo, out Scope __state)
    {
        __state = new Scope { Depth = BodyArmor.DamageDepth++, Generation = BodyArmor.Generation };
        if (__state.Depth != 0 || BodyArmor.SecondaryDamage)
            return;
        var impact = BodyArmor.CurrentImpact?.Victim == __instance.Player ? BodyArmor.CurrentImpact : null;
        var state = BodyArmor.Get(__instance.Player);
        if (state is null && impact is null)
            return;
        if (state is { SignatureEnabled: false } && impact?.Attacker is null)
        {
            BodyArmor.BeforeHealth(state, ref damage, in damageInfo, bodyPart, impact);
            return;
        }
        __state.Work = true;
        __state.Impact = impact;
        __state.Defender = state;
        __state.Attacker = impact?.Attacker;
        __state.Health = __instance.GetBodyPartHealth(EBodyPart.Common, false).Current;
        __state.Chest = BodyArmor.TorsoHealth(__instance.Player);
        BodyArmor.BeforeHealth(state, ref damage, in damageInfo, bodyPart, impact);
        if (state?.Effect == ArmorEffect.ExoSkeleton && BodyArmor.Health(state) > .8f || damage <= 0)
        {
            damageInfo.BleedBlock = true;
            damageInfo.LightBleedingDelta = damageInfo.HeavyBleedingDelta = -1;
        }
    }
    private static void Postfix(ActiveHealthController __instance, EBodyPart bodyPart, DamageInfoStruct damageInfo, Scope __state)
    {
        if (!__state.Work || __state.Depth != 0 || __state.Generation != BodyArmor.Generation || BodyArmor.SecondaryDamage)
            return;
        var lost = Math.Max(0, __state.Health - __instance.GetBodyPartHealth(EBodyPart.Common, false).Current);
        if (__state.Defender is { } defender)
            BodyArmor.Damaged(defender, in damageInfo, bodyPart, lost,
            Math.Max(0, __state.Chest - BodyArmor.TorsoHealth(__instance.Player)), __state.Impact);
        if (__state.Attacker is { } attacker)
            BodyArmor.Dealt(attacker, __instance.Player, bodyPart, in damageInfo, lost, __state.Impact);
    }
    private static Exception? Finalizer(Scope __state, Exception? __exception)
    {
        if (__state.Generation == BodyArmor.Generation)
        {
            try
            {
                if (__state.Depth == 0)
                    BodyArmor.CompleteRescue(__state.Defender);
            }
            finally
            {
                BodyArmor.DamageDepth = __state.Depth;
            }
        }
        return __exception;
    }
}
[HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.ChangeHealth))]
internal static class BodyArmorHealthChangePatch
{
    internal struct Scope
    {
        internal BodyArmor.State? State; internal float Before;
    }
    [HarmonyPriority(Priority.Last)]
    private static void Prefix(ActiveHealthController __instance, EBodyPart bodyPart, ref float value, DamageInfoStruct damageInfo, out Scope __state)
    {
        var s = BodyArmor.Get(__instance.Player);
        __state = s is null ? default : new Scope { State = s, Before = __instance.GetBodyPartHealth(bodyPart, false).Current };
        if (value > 0)
        {
            BodyArmor.MedicalHealing(__instance, bodyPart, ref value, in damageInfo);
            return;
        }
        if (value >= 0 || s is null || BodyArmor.SecondaryDamage)
            return;
        if (BodyArmor.DamageDepth > 0)
        {
            // Leave the original ApplyDamage argument intact: native overflow
            // still spreads normally even though this living limb remains at 1 HP.
            if (s.Effect == ArmorEffect.Heartwood && BodyArmor.Limb(bodyPart) && __state.Before > 0 &&
                BodyArmor.Health(s, EBodyPart.Chest) > .5f && BodyArmor.Enemy(s.Player, in damageInfo))
                value = Math.Max(value, 1 - __state.Before);
            return;
        }
        if (BodyArmor.Periodic(damageInfo.DamageType) && s.Effect == ArmorEffect.ChangeOfHeart && s.Human)
        {
            var hp = __instance.GetBodyPartHealth(bodyPart, false);
            value = hp.Current > 0 && !__instance.IsBodyPartDestroyed(bodyPart) ? Math.Min(-value, hp.Maximum - hp.Current) : 0;
            return;
        }
        var damage = -value;
        BodyArmor.BeforeHealth(s, ref damage, in damageInfo, bodyPart, null);
        value = -damage;
    }
    private static void Postfix(ActiveHealthController __instance, EBodyPart bodyPart, DamageInfoStruct damageInfo, Scope __state)
    {
        if (__state.State is not { } s)
            return;
        var change = __instance.GetBodyPartHealth(bodyPart, false).Current - __state.Before;
        if (change > 0)
            BodyArmor.Healed(s, change, damageInfo.DamageType == EDamageType.Stimulator);
        if (change < 0)
        {
            if (BodyArmor.DamageDepth == 0)
                BodyArmor.Damaged(s, in damageInfo, bodyPart, -change, BodyArmor.Torso(bodyPart) ? -change : 0, null);
            else
                s.LastDamage = Time.time;
        }
    }
}
[HarmonyPatch(typeof(ArmorComponent), nameof(ArmorComponent.ApplyDamage))]
internal static class BodyArmorPlateHitPatch
{
    private static void Prefix(ArmorComponent __instance, EBodyPartColliderType colliderType, EArmorPlateCollider armorPlateCollider, out (float Before, bool Matched) __state) =>
        __state = (__instance.Repairable.Durability, __instance.Repairable.Durability > 0 && __instance.ShotMatches(colliderType, armorPlateCollider));
    private static void Postfix(ArmorComponent __instance, DamageInfoStruct damageInfo, (float Before, bool Matched) __state)
    {
        if (!__state.Matched)
            return;
        if (BodyArmor.ForArmor(__instance) is { } s)
            BodyArmor.Covered(s, __instance, in damageInfo, __state.Before);
        else
            FikaCompatibility.Plate(__instance, damageInfo, __state.Before);
    }
}
[HarmonyPatch]
internal static class BodyArmorWearPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[] { AccessTools.Method(typeof(ArmorComponent), nameof(ArmorComponent.ApplyDurabilityDamage)), AccessTools.Method(typeof(ArmorComponent), nameof(ArmorComponent.ApplyExplosionDurabilityDamage)) };
    private static void Prefix(ArmorComponent __instance, ref float armorDamage)
    {
        if (BodyArmor.ForArmor(__instance) is not { } s)
        {
            if (FikaTransport.Ready)
                armorDamage *= FikaCompatibility.Wear(__instance);
            return;
        }
        if (BodyArmor.CurrentImpact is { Shielded: true } impact && impact.Victim == s.Player)
            armorDamage = 0;
        else
            armorDamage *= 1 - s.Roll.BodyArmor.Wear;
    }
}
[HarmonyPatch]
internal static class BodyArmorPenaltyPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[] { AccessTools.PropertyGetter(typeof(ArmorComponent), "SpeedPenalty"), AccessTools.PropertyGetter(typeof(ArmorComponent), "MousePenalty"), AccessTools.PropertyGetter(typeof(ArmorComponent), "WeaponErgonomicPenalty") };
    private static void Postfix(ArmorComponent __instance, MethodBase __originalMethod, ref float __result)
    {
        if (__result == 0 || BodyArmor.ForArmor(__instance) is not { } s)
            return;
        if (s.Effect == ArmorEffect.JuggernautArmor && !ReferenceEquals(s.Item, __instance.Item))
            __result *= 2;
        if (s.Effect is ArmorEffect.UberCharge or ArmorEffect.RagnorokCalls || __originalMethod.Name switch
        {
            "get_SpeedPenalty" => s.Roll.BodyArmor.Movement,
            "get_MousePenalty" => s.Roll.BodyArmor.Turning,
            _ => s.Roll.BodyArmor.Ergonomics
        })
            __result = 0;
    }
}
[HarmonyPatch(typeof(Player), nameof(Player.OnItemAddedOrRemoved))]
internal static class BodyArmorEquipmentPatch
{
    private static void Postfix(Player __instance, Item __0, ItemAddress __1)
    {
        if (__1 is not GClass3391 { Slot: { } slot })
            return;
        // Inventory chamber loading is a separate manual route from the
        // rechamber animation. Confirm the live round really reached a chamber.
        if (__instance.IsInventoryOpened && __0 is AmmoItemClass { IsUsed: false } && ReferenceEquals(slot.ContainedItem, __0) &&
            slot.ParentItem is Weapon weapon && Array.IndexOf(weapon.Chambers, slot) >= 0 &&
            BodyArmor.Get(__instance) is { Human: true, Effect: ArmorEffect.OldHabits, WindowOpen: true, Ready: true } manual)
        {
            manual.Window = 0;
            manual.Buff(10, 30);
        }
        if (slot.ParentItem is InventoryEquipment ? slot.ID == nameof(EquipmentSlot.ArmorVest) :
            BodyArmor.Get(__instance) is { } s && s.Item.GetAllItems().Contains(slot.ParentItem))
            BodyArmor.EquipmentChanged(__instance);
    }
}
[HarmonyPatch(typeof(Player), nameof(Player.OnDead))]
internal static class BodyArmorDeathPatch
{
    private static void Prefix(Player __instance, IPlayer? ___LastAggressor, DamageInfoStruct ___LastDamageInfo) => BodyArmor.Dead(__instance, ___LastAggressor, in ___LastDamageInfo);
}
[HarmonyPatch(typeof(Player.FirearmController), "method_58")]
internal static class BodyArmorCartridgePatch
{
    [HarmonyPriority(Priority.First)]
    private static void Prefix(Player.FirearmController __instance, Player? ____player, Weapon weapon, AmmoItemClass ammo, out BodyArmor.ShotScope __state) =>
        __state = BodyArmor.Fired(____player, weapon, ammo, WeaponCombatState.PreparedRemaining(__instance, weapon, ammo));
    private static Exception? Finalizer(BodyArmor.ShotScope __state, Exception? __exception)
    {
        BodyArmor.EndShot(__state);
        return __exception;
    }
}
[HarmonyPatch(typeof(EftBulletClass), nameof(EftBulletClass.Create))]
internal static class BodyArmorProjectilePatch
{
    private static void Postfix(EftBulletClass __result)
    {
        if (__result is not null)
            BodyArmor.ProjectileCreated(__result);
    }
}
[HarmonyPatch(typeof(EftBulletClass), nameof(EftBulletClass.Release))]
internal static class BodyArmorProjectileReleasePatch
{
    private static void Prefix(EftBulletClass __0) => BodyArmor.ProjectileReleased(__0);
}
[HarmonyPatch(typeof(MovementContext), "get_CanSprint")]
internal static class BodyArmorSprintPatch
{
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(MovementContext __instance, ref bool __result)
    {
        if (__result && BodyArmor.CannotSprint(BackpackRuntime.Actor(__instance)))
            __result = false;
    }
}
[HarmonyPatch(typeof(ActiveHealthController), "DoFracture")]
internal static class BodyArmorFracturePatch
{
    private static bool Prefix(ActiveHealthController __instance) => BodyArmor.Get(__instance.Player) is not { Effect: ArmorEffect.LastBastion } s || BodyArmor.Health(s) >= .35f;
}
[HarmonyPatch]
internal static class BodyArmorBleedPatch
{
    private static MethodBase TargetMethod() => AccessTools.Method(typeof(ActiveHealthController), "DoBleed", new[] { typeof(bool), typeof(EBodyPart) });
    private static bool Prefix(ActiveHealthController __instance) => BodyArmor.Get(__instance.Player) is not { Effect: ArmorEffect.ExoSkeleton } s || BodyArmor.Health(s) <= .8f;
}
[HarmonyPatch(typeof(ActiveHealthController), nameof(ActiveHealthController.DoContusion))]
internal static class BodyArmorContusionPatch
{
    private static bool Prefix(ActiveHealthController __instance) => BodyArmor.Get(__instance.Player)?.Effect != ArmorEffect.BombShelter ||
        BodyArmorExplosion.Current is null && (BodyArmor.CurrentImpact?.Victim != __instance.Player || BodyArmor.CurrentImpact?.Blast != true);
}
