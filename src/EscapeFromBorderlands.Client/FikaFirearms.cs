using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;

namespace EscapeFromBorderlands.Client;

internal static partial class FikaSync
{
    internal static void InstallFirearms(Harmony harmony, Assembly assembly, Type client)
    {
        try
        {
            var method = AccessTools.DeclaredMethod(client, "ShotDelegate");
            harmony.Patch(method, prefix: new HarmonyMethod(typeof(EyewearNativeImpactSourcePatch), "Prefix"),
                transpiler: new HarmonyMethod(typeof(EyewearNativeShotIdentity), "Transpiler"),
                finalizer: new HarmonyMethod(typeof(EyewearNativeImpactSourcePatch), "Finalizer"));
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning("Fika projectile identity unavailable: " + ex.Message);
        }
        foreach (var name in new[] { "HandleObservedShot", "HandleRevolverShot" })
        {
            try
            {
                var type = assembly.GetType("Fika.Core.Main.ObservedClasses.HandsControllers.ObservedFirearmController", true)!;
                harmony.Patch(AccessTools.DeclaredMethod(type, name), transpiler: new HarmonyMethod(typeof(FikaSync), nameof(Retain)));
            }
            catch (Exception ex)
            {
                Plugin.LogSource.LogWarning("Fika retained shot unavailable: " + ex.Message);
            }
        }
    }

    private static bool Printer(Player actor) => FikaTransport.Ready && FikaCompatibility.Observed(actor) &&
        Worn(actor, EquipmentSlot.Eyewear)?.RuntimeKey == "EW022";

    // Leave native firing, sounds, durability, malfunction and cylinder rotation intact.
    // Only branch around the replica inventory transaction on recognized Fika layouts.
    private static IEnumerable<CodeInstruction> Retain(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator generator)
    {
        var code = instructions.ToList();
        var owner = AccessTools.Field(original.DeclaringType, "_observedPlayer");
        if (owner == null || !typeof(Player).IsAssignableFrom(owner.FieldType))
            return code;
        var guard = new List<CodeInstruction> { new(OpCodes.Ldarg_0), new(OpCodes.Ldfld,owner),
            new(OpCodes.Call,AccessTools.Method(typeof(FikaSync),nameof(Printer))) };
        if (original.Name == "HandleRevolverShot")
        {
            var first = code.FindIndex(i => i.operand is MethodInfo { Name: "GetFirstAmmo" });
            if (first < 0 || first + 3 >= code.Count || code[first + 3].opcode.FlowControl != FlowControl.Cond_Branch ||
                code[first + 3].operand is not Label after || code[first + 1].opcode != OpCodes.Stloc_S)
                return code;
            guard.Add(new(OpCodes.Brtrue, after));
            code.InsertRange(first + 2, guard);
        }
        else
        {
            var start = code.FindIndex(i => i.operand is FieldInfo { Name: "UnderbarrelShot" }) - 1;
            var end = code.FindIndex(i => i.operand is MethodInfo { Name: "get_IsBoltCatch" }) - 1;
            if (start < 0 || end <= start || !code[start].IsLdarg(1) || code[end].opcode != OpCodes.Ldloc_1 ||
                !code.Skip(start).Take(end - start).Any(i => i.operand is MethodInfo { Name: "PopToNowhere" }))
                return code;
            var done = generator.DefineLabel();
            ((System.Collections.IList)AccessTools.Field(typeof(CodeInstruction), "labels").GetValue(code[end])).Add(done);
            code[start].MoveLabelsTo(guard[0]);
            guard.Add(new(OpCodes.Brtrue, done));
            code.InsertRange(start, guard);
        }
        return code;
    }
}
