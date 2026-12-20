using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Comfort.Common;
using CommonAssets.Scripts.Game;
using EFT;
using EFT.Interactive;
using HarmonyLib;

namespace EscapeFromBorderlands.Client;

internal static class FikaVisitor
{
    private static Player? extracted;
    internal static void Reset() => extracted = null;
    internal static void Install(Harmony h, Assembly assembly)
    {
        try
        {
            var manager = assembly.GetType("Fika.Core.Main.Components.FikaExfilManager", true)!;
            h.Patch(AccessTools.DeclaredMethod(manager, "Update"), transpiler: new HarmonyMethod(typeof(FikaVisitor), nameof(Individual)),
                postfix: new HarmonyMethod(typeof(FikaVisitor), nameof(Shared)));
            foreach (var type in new[] { "ClientGameController", "HostGameController" })
                h.Patch(AccessTools.DeclaredMethod(assembly.GetType("Fika.Core.Main.GameMode." + type, true), "Extract"),
                    transpiler: new HarmonyMethod(typeof(FikaVisitor), nameof(Outcome)));
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning("Fika extraction adapter unavailable: " + ex.Message);
        }
    }
    private static float LocalDuration(float duration) => FikaCompatibility.NetworkRaid &&
        Singleton<GameWorld>.Instance?.MainPlayer is { IsYourPlayer: true } p ? BackpackVisitorExtraction.Duration(duration, p) : duration;

    // Fika creates individual entries exclusively for IsYourPlayer. The second read controls the whole point.
    private static IEnumerable<CodeInstruction> Individual(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var time = AccessTools.Field(typeof(ExitTriggerSettings), nameof(ExitTriggerSettings.ExfiltrationTime));
        if (code.Count(i => i.LoadsField(time)) == 2)
            code.Insert(code.FindIndex(i => i.LoadsField(time)) + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(FikaVisitor), nameof(LocalDuration))));
        return code;
    }

    private static ExitStatus Apply(ExitStatus status, Player player) => FikaCompatibility.NetworkRaid && player.IsYourPlayer
        ? BackpackVisitorExtraction.Outcome(status, player) : status;
    private static IEnumerable<CodeInstruction> Outcome(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var c in instructions)
        {
            if (c.operand is MethodInfo { Name: "set_ExitStatus" } method && method.DeclaringType?.Name == "CoopGame" &&
                method.GetParameters()[0].ParameterType == typeof(ExitStatus))
            {
                var player = new CodeInstruction(OpCodes.Ldarg_1);
                c.MoveLabelsTo(player);
                yield return player;
                yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(FikaVisitor), nameof(Apply)));
            }
            yield return c;
        }
    }

    // Leave the shared countdown and point status to Fika. Only extract the eligible local wearer.
    private static void Shared(object __instance)
    {
        if (!FikaCompatibility.NetworkRaid || Singleton<GameWorld>.Instance?.MainPlayer is not { IsYourPlayer: true } p ||
            extracted == p || p.HealthController?.IsAlive != true || p.ExfiltrationPoint is not { Status: EExfiltrationStatus.Countdown } point ||
            !BackpackRuntime.Is(p, BackpackVisitorExtraction.Key) || !point.Entered.Contains(p) ||
            Native.Get(__instance, "_countdownPoints") is not List<ExfiltrationPoint> points || !points.Contains(point) ||
            Native.Get(__instance, "_game") is not AbstractGame game)
            return;
        var elapsed = game.PastTime - point.ExfiltrationStartTime;
        var normal = point.Settings.ExfiltrationTime;
        if (elapsed < BackpackVisitorExtraction.Duration(normal, p) || elapsed >= normal || point.UnmetRequirements(p).Any())
            return;
        var method = AccessTools.DeclaredMethod(game.GetType(), "Extract");
        if (method?.GetParameters().Length != 3)
            return;
        extracted = p;
        Native.Set(game, "ExitLocation", point.Settings.Name);
        method.Invoke(game, new object?[] { p, point, null });
    }
}
