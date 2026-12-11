using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using EFT.HealthSystem;
using HarmonyLib;

namespace EscapeFromBorderlands.Client;

[HarmonyPatch]
internal static class BackpackClotBleedPatch
{
    private static readonly Action<ActiveHealthController, EBodyPart> NativeLight = BleedCall("LightBleeding");
    private static readonly Action<ActiveHealthController, EBodyPart> NativeHeavy = BleedCall("HeavyBleeding");
    // Harmony stores mscorlib Label values; use the established installation-
    // time bridge because netstandard cannot directly bind that generic field.
    private static readonly FieldInfo Labels = typeof(CodeInstruction).GetField("labels")!;
    private static void LabelOn(CodeInstruction code, Label label) => ((System.Collections.IList)Labels.GetValue(code)!).Add(label);

    private static Action<ActiveHealthController, EBodyPart> BleedCall(string name)
    {
        var health = typeof(ActiveHealthController);
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic;
        var method = health.GetMethods(flags | BindingFlags.Instance)
            .Single(m => m.Name == "DoBleed" && m.IsGenericMethodDefinition &&
                m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(EBodyPart))
            .MakeGenericMethod(health.GetNestedType(name, flags)!);
        // Cache the exact native generic method without patching it or routing
        // through the separately patched bool overload.
        return (Action<ActiveHealthController, EBodyPart>)method.CreateDelegate(typeof(Action<ActiveHealthController, EBodyPart>));
    }

    private static IEnumerable<MethodBase> TargetMethods()
    {
        var health = typeof(ActiveHealthController);
        const BindingFlags nested = BindingFlags.Public | BindingFlags.NonPublic;
        yield return AccessTools.Method(health, nameof(ActiveHealthController.ApplyDamage));
        yield return AccessTools.Method(health.GetNestedType("Wound", nested), "BuildUp");
        yield return AccessTools.Method(health.GetNestedType("Stimulator", nested), "ActivateBuff");
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator, MethodBase __originalMethod)
    {
        var changed = 0;
        foreach (var code in instructions)
        {
            if (code.operand is MethodInfo called && called.DeclaringType == typeof(ActiveHealthController) && called.IsGenericMethod)
            {
                var types = called.GetGenericArguments();
                string? replacement = null;
                if (types.Length == 1)
                {
                    var nativeBleed = types[0].DeclaringType == typeof(ActiveHealthController);
                    if (called.Name == "DoBleed" && nativeBleed)
                    {
                        if (types[0].Name == "LightBleeding")
                            replacement = nameof(Light);
                        else if (types[0].Name == "HeavyBleeding")
                            replacement = nameof(Heavy);
                    }
                    else if (called.Name == "AddEffect" && nativeBleed && types[0].Name == "LightBleeding")
                    {
                        // This stimulator path stores the new bleed in an object
                        // field and already accepts null when it later expires.
                        // Keep the original generic call when immunity is absent.
                        var originalCall = generator.DefineLabel();
                        var completed = generator.DefineLabel();
                        var first = new CodeInstruction(OpCodes.Ldarg_0);
                        code.MoveLabelsTo(first);
                        first.blocks.AddRange(code.blocks);
                        code.blocks.Clear();
                        yield return first;
                        yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BackpackClotBleedPatch), nameof(StimulatorImmune)));
                        yield return new CodeInstruction(OpCodes.Brfalse, originalCall);
                        // Discard only the original instance and its arguments.
                        for (var i = 0; i <= called.GetParameters().Length; i++)
                            yield return new CodeInstruction(OpCodes.Pop);
                        yield return new CodeInstruction(OpCodes.Ldnull);
                        yield return new CodeInstruction(OpCodes.Br, completed);
                        LabelOn(code, originalCall);
                        yield return code;
                        var end = new CodeInstruction(OpCodes.Nop);
                        LabelOn(end, completed);
                        yield return end;
                        changed++;
                        continue;
                    }
                }
                if (replacement is not null)
                {
                    // Replace the call in place, preserving its labels and stack.
                    // Do not patch closed generic methods: Mono can share them.
                    code.opcode = OpCodes.Call;
                    code.operand = AccessTools.Method(typeof(BackpackClotBleedPatch), replacement);
                    changed++;
                }
            }
            yield return code;
        }
        var expected = __originalMethod.DeclaringType == typeof(ActiveHealthController) ? 2 :
            __originalMethod.DeclaringType?.Name == "Wound" ? 1 : 3;
        if (changed != expected)
            throw new InvalidOperationException("Native Clot Delivery bleed boundaries not found.");
    }

    private static void Light(ActiveHealthController health, EBodyPart part)
    {
        if (!BackpackNative.ClotImmune(health.Player))
            NativeLight(health, part);
    }

    private static void Heavy(ActiveHealthController health, EBodyPart part)
    {
        if (!BackpackNative.ClotImmune(health.Player))
            NativeHeavy(health, part);
    }

    private static bool StimulatorImmune(object effect) => Native.Get(effect, "HealthController") is ActiveHealthController health &&
        BackpackNative.ClotImmune(health.Player);
}
