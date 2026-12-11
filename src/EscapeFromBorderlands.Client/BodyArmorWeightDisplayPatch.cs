using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.UI.Health;
using HarmonyLib;

namespace EscapeFromBorderlands.Client;

// The native UI calculates its own thresholds, independently of Physical.
// Scale its completed limits (including skill/health modifiers), not the
// carried kilograms or shared configuration. Both the maximum and warning
// colors then use the same thresholds as the physical weight calculation.
[HarmonyPatch(typeof(HealthParametersPanel), "method_1")]
internal static class BodyArmorWeightDisplayPatch
{
    private static readonly FieldInfo? InventoryField = typeof(HealthParametersPanel).GetField("inventory_0", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    private static readonly MethodInfo MultiplierMethod = typeof(BodyArmorWeightDisplayPatch).GetMethod(nameof(CarryMultiplier), BindingFlags.Static | BindingFlags.NonPublic)!;

    internal static float CarryMultiplier(Inventory? inventory)
    {
        if (inventory is null)
            return 1f;
        var player = PlayerRefresh.ActiveWorld(Singleton<GameWorld>.Instance)?.MainPlayer;
        if (!ActorCapabilities.IsHuman(player) || !PlayerRefresh.CanObserve(player) ||
            !ReferenceEquals(inventory, player.InventoryController.Inventory))
            return 1f;

        var factor = BodyArmor.Carry(player) * BackpackRuntime.CarryFactor(player);
        return factor > 0f && !float.IsInfinity(factor) ? factor : 1f;
    }

    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var body = instructions.Select(code => new CodeInstruction(code)).ToList();
        var lower = LimitStore(body, "get_LowerOverweightLimit");
        var upper = LimitStore(body, "get_UpperOverweightLimit");
        if (InventoryField is null || lower < 0 || upper < 0 || lower >= upper)
            throw new InvalidOperationException("Native weight display thresholds were not found.");

        for (var i = 0; i < body.Count; i++)
        {
            var code = body[i];
            if (i == lower || i == upper)
            {
                var load = new CodeInstruction(OpCodes.Ldarg_0);
                code.MoveLabelsTo(load);
                load.blocks.AddRange(code.blocks);
                code.blocks.Clear();
                yield return load;
                yield return new CodeInstruction(OpCodes.Ldfld, InventoryField);
                yield return new CodeInstruction(OpCodes.Call, MultiplierMethod);
                yield return new CodeInstruction(OpCodes.Mul);
            }
            if (code.opcode.OperandType == OperandType.ShortInlineBrTarget)
                code.opcode = LongBranch(code.opcode);
            yield return code;
        }
    }

    private static int LimitStore(List<CodeInstruction> body, string getter)
    {
        var found = -1;
        for (var i = 0; i < body.Count; i++)
        {
            if (body[i].operand is not MethodInfo method || method.Name != getter ||
                method.ReturnType != typeof(float) || method.GetParameters().Length != 0 ||
                method.DeclaringType?.Assembly != typeof(HealthParametersPanel).Assembly)
                continue;
            // Native expression: base limit * relative modifier + absolute modifier.
            if (found >= 0 || i + 5 >= body.Count || !LoadsLocal(body[i + 1].opcode) ||
                body[i + 2].opcode != OpCodes.Mul || !LoadsLocal(body[i + 3].opcode) ||
                body[i + 4].opcode != OpCodes.Add || !StoresLocal(body[i + 5].opcode))
                return -1;
            found = i + 5;
        }
        return found;
    }

    private static bool LoadsLocal(OpCode code) => code == OpCodes.Ldloc || code == OpCodes.Ldloc_S ||
        code == OpCodes.Ldloc_0 || code == OpCodes.Ldloc_1 || code == OpCodes.Ldloc_2 || code == OpCodes.Ldloc_3;
    private static bool StoresLocal(OpCode code) => code == OpCodes.Stloc || code == OpCodes.Stloc_S ||
        code == OpCodes.Stloc_0 || code == OpCodes.Stloc_1 || code == OpCodes.Stloc_2 || code == OpCodes.Stloc_3;

    private static OpCode LongBranch(OpCode code)
    {
        if (code == OpCodes.Br_S)
            return OpCodes.Br;
        if (code == OpCodes.Brfalse_S)
            return OpCodes.Brfalse;
        if (code == OpCodes.Brtrue_S)
            return OpCodes.Brtrue;
        if (code == OpCodes.Beq_S)
            return OpCodes.Beq;
        if (code == OpCodes.Bne_Un_S)
            return OpCodes.Bne_Un;
        if (code == OpCodes.Bge_S)
            return OpCodes.Bge;
        if (code == OpCodes.Bge_Un_S)
            return OpCodes.Bge_Un;
        if (code == OpCodes.Bgt_S)
            return OpCodes.Bgt;
        if (code == OpCodes.Bgt_Un_S)
            return OpCodes.Bgt_Un;
        if (code == OpCodes.Ble_S)
            return OpCodes.Ble;
        if (code == OpCodes.Ble_Un_S)
            return OpCodes.Ble_Un;
        if (code == OpCodes.Blt_S)
            return OpCodes.Blt;
        if (code == OpCodes.Blt_Un_S)
            return OpCodes.Blt_Un;
        if (code == OpCodes.Leave_S)
            return OpCodes.Leave;
        throw new InvalidOperationException("Unsupported short branch in native weight display.");
    }
}
