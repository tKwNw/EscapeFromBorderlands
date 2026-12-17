using System;
using BepInEx.Bootstrap;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

// Fika owns damage dispatch. Observe its results without repeating its damage or
// treating a replicated player as a second locally controlled character.
internal static class FikaCompatibility
{
    private sealed class DamageFrame
    {
        internal Player Victim = null!;
        internal string? Weapon;
        internal FikaMessage? Header;
        internal bool Applied;
        internal float Before;
    }
    [ThreadStatic] private static DamageFrame? Incoming;
    [ThreadStatic] private static RemoteShot? Outbound;
    private sealed class RemoteShot
    {
        internal Player Target = null!;
        internal EBodyPart Part;
        internal string Cartridge = "";
        internal bool Sent, Covered, Stopped;
        internal string Section = "";
        internal float Before;
    }
    private static System.Reflection.FieldInfo? PacketWeapon;
    private static Type? ObservedPlayer, HostWorld, ClientWorld;
    internal static bool Observed(Player? actor) => ObservedPlayer?.IsInstanceOfType(actor) == true;
    internal static bool NetworkRaid => HostWorld != null && Singleton<GameWorld>.Instance is { } world &&
        (HostWorld.IsInstanceOfType(world) || ClientWorld?.IsInstanceOfType(world) == true);
    internal static void Reset()
    {
        Incoming = null;
        Outbound = null;
        FikaSync.Reset();
        FikaProjectileId.Reset();
    }

    internal static void Install(Harmony harmony)
    {
        if (!Chainloader.PluginInfos.TryGetValue("com.fika.core", out var info) || info.Instance == null)
            return;
        var assembly = info.Instance.GetType().Assembly;
        ObservedPlayer = assembly.GetType("Fika.Core.Main.Players.ObservedPlayer");
        HostWorld = assembly.GetType("Fika.Core.Main.HostClasses.FikaHostGameWorld");
        ClientWorld = assembly.GetType("Fika.Core.Main.ClientClasses.FikaClientGameWorld");
        if (ObservedPlayer == null || HostWorld == null || ClientWorld == null)
        {
            Plugin.LogSource.LogError("Unrecognized Fika player or world types. Multiplayer support is incomplete.");
            return;
        }
        try
        {
            FikaTransport.Install(assembly);
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError("Fika event transport unavailable: " + ex);
        }
        var shots = new[] { typeof(DamageInfoStruct), typeof(EBodyPart), typeof(EBodyPartColliderType),
            typeof(EArmorPlateCollider), typeof(ShotIdStruct) };
        ShotHook(ObservedPlayer, "ApplyShot", shots, null);
        ShotHook(ObservedPlayer, "ApplyClientShot", shots, null);
        ShotHook(assembly.GetType("Fika.Core.Main.Players.FikaBot"), "ApplyShot", shots, nameof(BotHit));
        ShotHook(assembly.GetType("Fika.Core.Main.Players.FikaPlayer"), "SimulatedApplyShot",
            new[] { shots[0], shots[1], shots[2], shots[3] }, nameof(SimulatedHit));
        // The Fika overrides below never enter the corresponding EFT bodies.
        foreach (var type in new[] { "FikaBot", "FikaPlayer", "ObservedPlayer" })
            Reuse("Players." + type, "ApplyExplosionDamageToArmor", typeof(BodyArmorExplosionWearPatch));
        Reuse("ClientClasses.HandsControllers.FikaClientFirearmController", "ReloadBarrels", typeof(ElephantGunReloadPatch), true);
        foreach (var kind in new[] { "GrenadeController", "QuickGrenadeController" })
        {
            Reuse("ClientClasses.HandsControllers.FikaClient" + kind, "vmethod_2", typeof(FikaThrowSender), true);
            Reuse("ObservedClasses.HandsControllers.Observed" + kind, "SpawnGrenade", typeof(FikaThrowReceiver), true);
        }
        void Reuse(string path, string method, Type adapter, bool cleanup = false)
        {
            try
            {
                var target = AccessTools.DeclaredMethod(assembly.GetType("Fika.Core.Main." + path, true), method)
                    ?? throw new MissingMethodException(path, method);
                harmony.Patch(target, prefix: new HarmonyMethod(adapter, "Prefix"),
                    finalizer: cleanup ? new HarmonyMethod(adapter, "Finalizer") : null);
            }
            catch (Exception ex)
            {
                Plugin.LogSource.LogError($"Fika {path}.{method} hook failed: {ex.Message}");
            }
        }

        try
        {
            var player = assembly.GetType("Fika.Core.Main.Players.FikaPlayer", true)!;
            var packet = assembly.GetType("Fika.Core.Networking.Packets.Player.Common.SubPackets.DamagePacket", true)!;
            PacketWeapon = packet.GetField("WeaponId");
            var receive = player.GetMethod("HandleDamagePacket", new[] { packet });
            if (receive == null || PacketWeapon?.FieldType != typeof(MongoID?))
                throw new MissingMemberException("DamagePacket.WeaponId");
            harmony.Patch(receive, prefix: Handler(nameof(BeginPacket)), finalizer: Handler(nameof(EndPacket)));
            var restore = Handler(nameof(RestoreWeapon));
            restore.priority = Priority.First;
            harmony.Patch(AccessTools.Method(typeof(Player), nameof(Player.ApplyDamageInfo)), prefix: restore);
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Fika weapon lookup unavailable: {ex.Message}");
        }

        // These methods process armor themselves and never call Player.ApplyShot.
        void ShotHook(Type? type, string name, Type[] args, string? handler)
        {
            try
            {
                var method = type == null ? null : AccessTools.DeclaredMethod(type, name, args);
                if (method == null || method.ReturnType != typeof(ShotInfoClass))
                    throw new MissingMethodException(name);
                harmony.Patch(method, prefix: Handler(args.Length == 5 ? nameof(BeginShot) : nameof(BeginSimulated)),
                    postfix: handler == null ? null : Handler(handler), finalizer: Handler(nameof(EndShot)));
            }
            catch (Exception ex)
            {
                Plugin.LogSource.LogError($"Fika {name} compatibility hook failed: {ex.Message}");
            }
        }

    }

    private static HarmonyMethod Handler(string name) => new(typeof(FikaCompatibility), name);

    // Both supported Fika packet handlers reconstruct Weapon for melee only.
    // Match only the reported gun, after Fika has accepted the hit and
    // resolved the sender. Do not infer a weapon from the current slot alone.
    private static void BeginPacket(Player __instance, object[] __args, out DamageFrame? __state)
    {
        __state = Incoming;
        Incoming = new DamageFrame { Victim = __instance, Weapon = PacketWeapon?.GetValue(__args[0])?.ToString() };
    }

    private static Exception? EndPacket(DamageFrame? __state, Exception? __exception)
    {
        var frame = Incoming;
        Incoming = __state;
        if (__exception == null && frame?.Header is { } header && frame.Victim.HealthController is { } health)
        {
            var loss = frame.Before - health.GetBodyPartHealth(EBodyPart.Common, false).Current;
            FikaSync.Complete(header, loss, !health.IsAlive);
        }
        return __exception;
    }

    private static void RestoreWeapon(Player __instance, ref DamageInfoStruct __0, EBodyPart __1)
    {
        var frame = Incoming;
        if (frame == null || frame.Applied || !ReferenceEquals(frame.Victim, __instance) ||
            frame.Weapon is not { } id || __0.DamageType is not (EDamageType.Bullet or EDamageType.Melee) ||
            __0.Player?.iPlayer is not Player shooter || !Observed(shooter))
            return;
        frame.Applied = true;
        frame.Before = __instance.HealthController.GetBodyPartHealth(EBodyPart.Common, false).Current;
        frame.Header = FikaSync.Match(__instance, id, __1, ref __0);
        if (__0.DamageType == EDamageType.Melee || __0.Weapon != null)
            return;
        if (shooter.HandsController?.Item is Weapon held && held.Id == id)
            __0.Weapon = held;
        else if (shooter.InventoryController?.Inventory?.Equipment is { } equipment)
            foreach (var slot in equipment.Slots)
                if (slot.ContainedItem is Weapon gun && gun.Id == id)
                {
                    __0.Weapon = gun;
                    break;
                }
    }

    private struct Scope
    {
        internal RemoteShot? PreviousShot;
        internal BodyArmor.Impact? Impact;
        internal Player? Previous;
        internal int Generation;
    }

    private static void BeginShot(Player __instance, ref DamageInfoStruct __0, EBodyPart __1, ShotIdStruct __4, out Scope __state)
    {
        Begin(__instance, ref __0, __4.String_0 ?? "", out __state);
        if (Observed(__instance) && FikaTransport.Ready)
            Outbound = new RemoteShot { Target = __instance, Part = __1, Cartridge = __4.String_0 ?? "" };
    }

    internal static void Plate(ArmorComponent armor, DamageInfoStruct hit, float before)
    {
        if (Outbound is not { Sent: false } shot ||
            shot.Target.InventoryController?.Inventory?.Equipment?.GetSlot(EquipmentSlot.ArmorVest)?.ContainedItem is not { } vest)
            return;
        foreach (var item in vest.GetAllItems())
        {
            if (item.Id != armor.Item.Id)
                continue;
            shot.Covered = true;
            shot.Stopped |= hit.BlockedBy == item.Id || hit.DeflectedBy == item.Id;
            shot.Section = item.Id;
            shot.Before = before;
            break;
        }
    }

    internal static void ArmorResolved(Player victim, DamageInfoStruct hit)
    {
        if (Outbound is not { Sent: false } shot || victim != shot.Target)
            return;
        shot.Sent = true;
        FikaSync.Outgoing(victim, hit, shot.Part, shot.Cartridge, shot.Covered, shot.Stopped, shot.Section, shot.Before, BodyArmor.CurrentImpact);
    }

    internal static FikaMessage? Header(Player victim) =>
        Incoming is { Applied: true } frame && frame.Victim == victim ? frame.Header : null;

    private static void BeginSimulated(Player __instance, ref DamageInfoStruct __0, out Scope __state) =>
        Begin(__instance, ref __0, "", out __state);

    private static void Begin(Player target, ref DamageInfoStruct hit, string cartridge, out Scope scope)
    {
        scope = new Scope { PreviousShot = Outbound, Previous = EyewearDamageSources.Owner, Generation = EyewearDamageSources.Generation };
        Outbound = null;
        EyewearDamageSources.Owner = hit.Player?.iPlayer as Player;
        if (target.HealthController?.IsAlive != true)
            return;
        scope.Impact = BodyArmor.BeginImpact(target, ref hit, cartridge, true);
    }

    private static Exception? EndShot(Scope __state, Exception? __exception)
    {
        Outbound = __state.PreviousShot;
        BodyArmor.EndImpact(__state.Impact);
        if (__state.Generation == EyewearDamageSources.Generation)
            EyewearDamageSources.Owner = __state.Previous;
        return __exception;
    }

    private static void BotHit(Player __instance, DamageInfoStruct __0, EBodyPart __1, ShotIdStruct __4, ShotInfoClass? __result)
    {
        if (__result != null)
            LocalHit(__instance, __0, __1, __4);
    }

    private static void SimulatedHit(Player __instance, DamageInfoStruct __0, EBodyPart __1, ShotInfoClass? __result)
    {
        if (__result != null)
            LocalHit(__instance, __0, __1, ShotIdStruct.EMPTY_SHOT_ID);
    }

    private static void LocalHit(Player victim, DamageInfoStruct hit, EBodyPart part, ShotIdStruct id)
    {
        Headwear.Hit(victim, hit, part);
        Headwear.BulletImpact(victim, hit, id);
        Eyewear.EnemyHit(victim, in hit);
        if (Eyewear.Get(victim) is { Key: "EW028" } state)
            Eyewear.Damaged(state, in hit);
    }
}
