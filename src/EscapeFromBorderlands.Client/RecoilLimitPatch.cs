using EFT.InventoryLogic;
using HarmonyLib;

namespace EscapeFromBorderlands.Client;

// Runs after the existing grenade Priority.Last hook and the merged weapon hooks.
// The opt-out is explicit catalog metadata, never inferred from a numerical -100% roll.
[HarmonyPatch(typeof(Weapon), nameof(Weapon.RecoilDelta), MethodType.Getter)]
internal static class RecoilLimitPatch
{
    [HarmonyPriority(Priority.Last - 100)]
    private static void Postfix(Weapon __instance, ref float __result)
    {
        if (__result >= -.99f)
            return;
        var roll = WeaponStatReadBatch.ResolveRoll(__instance);
        if (RecoilLimit.ExplicitZero(roll?.Definition))
            return;
        var owner = Headwear.Owner(__instance);
        if (roll is not null || owner is not null && (EquipmentPresence.Has(owner, GearKind.Gear) || GrenadeBuffs.Recoil(owner) != 1))
            __result = RecoilLimit.Apply(__result);
    }
}
