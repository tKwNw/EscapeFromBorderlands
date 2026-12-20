using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class FikaSync
{
    [ThreadStatic] private static Player? Requester;

    private static bool CanSummon(Player actor, FikaMessage m) =>
        m.Item == m.Id &&
        m.Round is "HW009-2" or "HW027-1" && actor.HealthController?.IsAlive == true &&
        actor.InventoryController?.Inventory?.Equipment?.GetSlot(EquipmentSlot.Headwear)?.ContainedItem is { } hat &&
        hat.Id == m.Section && RarityResolver.TryGetDefinition(hat, out var d) && d.RuntimeKey == m.Round;

    private static void ReceiveSummon(Player actor, FikaMessage m)
    {
        if (!CanSummon(actor, m))
            return;
        var replica = Headwear.Replica(m.Round == "HW009-2", m.Item, out var load);
        Register(actor, replica, load);
    }

    private static Weapon? Lookup(Player? actor, MongoID id)
    {
        if (!FikaTransport.Ready || actor == null || !FikaCompatibility.Observed(actor) ||
            !Summons.TryGetValue(actor.ProfileId, out var entry) || entry.Until < Time.time ||
            entry.Load?.Status != TaskStatus.RanToCompletion || entry.Gun.Id != id.ToString() || actor.HealthController?.IsAlive != true)
            return null;
        var expected = Headwear.Launcher(entry.Gun) ? "HW009-2" : "HW027-1";
        return Worn(actor, EquipmentSlot.Headwear)?.RuntimeKey == expected ? entry.Gun : null;
    }

    // Fika still performs its action checks and constructs its normal controller.
    // Only its observed firearm lookup can see an out-of-inventory replica.
    private static Diz.LanguageExtensions.Option<Item> FindReplica(Player actor, MongoID id, bool a, bool b)
    {
        var result = actor.FindItemById(id, a, b);
        if (!result.Succeeded && Lookup(actor, id) is { } gun)
            return gun;
        return result;
    }
    private static IEnumerable<CodeInstruction> ReplicaLookup(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var c in instructions)
        {
            if (c.operand is MethodInfo method && method.DeclaringType == typeof(Player) && method.Name == "FindItemById" &&
                method.ReturnType == typeof(Diz.LanguageExtensions.Option<Item>) && method.GetParameters().Length == 3)
            {
                c.opcode = OpCodes.Call;
                c.operand = AccessTools.Method(typeof(FikaSync), nameof(FindReplica));
            }
            yield return c;
        }
    }

    private static void Request(object[] __args, out Player? __state)
    {
        __state = Requester;
        Requester = null;
        if (!FikaTransport.Ready || !FikaTransport.Host || Summons.Count == 0 || __args.Length != 2 ||
            Native.Get(__args[1], "Player") is not Player actor ||
            Native.Get(__args[0], "ProceedType")?.ToString() != "Weapon" ||
            Native.Get(actor, "NetId") is not int net || Native.Get(__args[0], "NetId") is not int sent || sent != net)
            return;
        Requester = actor;
    }
    private static void EndRequest(Player? __state) => Requester = __state;
    private static void MissingItem(MongoID __0, ref Item __1, ref bool __result)
    {
        if (!__result && Requester != null && Lookup(Requester, __0) is { } gun)
        {
            __1 = gun;
            __result = true;
        }
    }
    internal static void InstallSummons(Harmony h, Assembly assembly, Type observed)
    {
        try
        {
            HarmonyMethod Handler(string name) => new(typeof(FikaSync), name);
            h.Patch(AccessTools.DeclaredMethod(observed, "CreateFirearmController"), transpiler: Handler(nameof(ReplicaLookup)));
            var server = assembly.GetType("Fika.Core.Networking.FikaServer");
            var find = server?.GetMethod("TryFindItemForProceedPacket", BindingFlags.Instance | BindingFlags.NonPublic);
            if (find == null)
                return;
            h.Patch(AccessTools.DeclaredMethod(server, "OnProceedRequestPacketReceived"),
                prefix: Handler(nameof(Request)), finalizer: Handler(nameof(EndRequest)));
            h.Patch(find, postfix: Handler(nameof(MissingItem)));
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogWarning("Fika temporary weapon lookup unavailable: " + ex.Message);
        }
    }
}
