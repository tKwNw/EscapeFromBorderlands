using EFT.Ballistics;
using System;
using System.Collections.Generic;
using EFT;
using HarmonyLib;

namespace EscapeFromBorderlands.Client;

// Native blasts damage the individual body parts first, then apply plate wear.
// Retain the proportion which actually crossed the shield for that later stage.
internal static class BodyArmorExplosion
{
    internal sealed class Batch
    {
        internal Batch? Previous;
        internal readonly Dictionary<Player, (float Before, float After)> Damage = new();
    }
    [ThreadStatic] internal static Batch? Current;
    internal static void Absorbed(Player player, float before, float after)
    {
        if (Current is not { } batch)
            return;
        var old = batch.Damage.GetValueOrDefault(player);
        batch.Damage[player] = (old.Before + before, old.After + after);
    }
}
[HarmonyPatch(typeof(ExplosionSharedMethods), "AffectPlayersShared")]
internal static class BodyArmorExplosionBatchPatch
{
    private static void Prefix(out BodyArmorExplosion.Batch __state)

    {
        __state = new BodyArmorExplosion.Batch { Previous = BodyArmorExplosion.Current };
        BodyArmorExplosion.Current = __state;
    }
    private static Exception? Finalizer(BodyArmorExplosion.Batch __state, Exception? __exception)

    {
        BodyArmorExplosion.Current = __state.Previous;
        return __exception;
    }
}
[HarmonyPatch(typeof(Player), nameof(Player.ApplyExplosionDamageToArmor))]
internal static class BodyArmorExplosionWearPatch
{
    private static void Prefix(Player __instance, ref Dictionary<ExplosionDamageInfo, float> armorDamage)
    {
        if (BodyArmorExplosion.Current is not { } batch || !batch.Damage.TryGetValue(__instance, out var damage) || damage.Before <= 0 || damage.After >= damage.Before)
            return;
        var ratio = damage.After / damage.Before;
        var copy = new Dictionary<ExplosionDamageInfo, float>(armorDamage.Count);
        foreach (var pair in armorDamage)
            copy.Add(pair.Key, pair.Value * ratio);
        armorDamage = copy;
    }
}
