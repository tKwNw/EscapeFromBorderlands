using EFT.Ballistics;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using HarmonyLib;

namespace EscapeFromBorderlands.Client;

// Only the serialized copy is normalized; saving never changes the live raid HP.
[HarmonyPatch]
internal static class BodyArmorHealthStorePatch
{
    private static IEnumerable<MethodBase> TargetMethods() => typeof(ActiveHealthController)
        .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
        .Where(m => m.Name == "Store" && m.ReturnType == typeof(Profile.HealthInfo));
    private static void Postfix(ActiveHealthController __instance, Profile.HealthInfo __result)
    {
        if (BodyArmor.Get(__instance.Player) is not { MaxChest: > 0 } s ||
            !__result.BodyParts.TryGetValue(EBodyPart.Chest, out var chest))
            return;
        chest.Health.Maximum = Math.Max(1, __instance.GetBodyPartHealth(EBodyPart.Chest, false).Maximum - s.MaxChest);
        chest.Health.Current = Math.Min(chest.Health.Current, chest.Health.Maximum);
    }
}

// Compound total weight includes the carrier and installed plates; templates
// and replacements retain their own unmodified weight outside this carrier.
[HarmonyPatch]
internal static class BodyArmorWeightPatch
{
    private static MethodBase TargetMethod() => AccessTools.PropertyGetter(typeof(CompoundItem), nameof(Item.TotalWeight));
    private static void Postfix(Item __instance, ref float __result)
    {
        if (RarityResolver.TryGetDefinition(__instance, out var definition) && !definition.IsMysteryFleaOffer &&
            definition.BodyArmorEffect?.Code == (int)ArmorEffect.AtlasFrame)
            __result *= .5f;
    }
}

[HarmonyPatch]
internal static class BodyArmorFoodRestorationPatch
{
    private static IEnumerable<MethodBase> TargetMethods() => new[] {
        AccessTools.Method(typeof(ActiveHealthController), nameof(ActiveHealthController.ChangeEnergy)),
        AccessTools.Method(typeof(ActiveHealthController), nameof(ActiveHealthController.ChangeHydration)) };
    private static void Prefix(ActiveHealthController __instance, MethodBase __originalMethod, out float __state) =>
        __state = __originalMethod.Name == nameof(ActiveHealthController.ChangeEnergy) ? __instance.Energy.Current : __instance.Hydration.Current;
    private static void Postfix(ActiveHealthController __instance, MethodBase __originalMethod, float __state) =>
        BodyArmor.ResourceRestored(__instance.Player, (__originalMethod.Name == nameof(ActiveHealthController.ChangeEnergy) ?
            __instance.Energy.Current : __instance.Hydration.Current) - __state);
}
