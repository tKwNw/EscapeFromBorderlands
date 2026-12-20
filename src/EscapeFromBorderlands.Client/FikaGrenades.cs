using IQuickGrenadeThrowController = GInterface206;
using ThrowWeap = ThrowWeapItemClass;
using ItemFactory = ItemFactoryClass;
using ObjectsFactory = PoolManagerClass;
using GlobalEventDispatcher = BotEventHandler;
using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using Comfort.Common;
using EFT;
using EFT.AssetsManager;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static class FikaThrowSender
{
    private static void Prefix(Player.BaseGrenadeHandsController __instance, out FikaMessage? __state) =>
        FikaSync.EnterThrow(__instance, false, out __state);
    private static void Finalizer(FikaMessage? __state) => FikaSync.CurrentThrow = __state;
}

internal static class FikaThrowReceiver
{
    private static void Prefix(Player.BaseGrenadeHandsController __instance, out FikaMessage? __state) =>
        FikaSync.EnterThrow(__instance, true, out __state);
    private static void Finalizer(FikaMessage? __state) => FikaSync.CurrentThrow = __state;
}

internal static partial class FikaSync
{
    [ThreadStatic] internal static FikaMessage? CurrentThrow;
    private static readonly Dictionary<string, FikaMessage> Throws = new();
    private static readonly Dictionary<string, (int Capacity, float Interval)> Tracked = new();
    private static bool prepared;
    private static int requests;
    private static float nextRequest;
    private static void ResetGrenades()
    {
        FikaVisitor.Reset();
        Quiet.Clear();
        ExpiredSummons.Clear();
        Summons.Clear();
        Requester = null;
        RecentBags.Clear();
        nextBagCheck = 0;
        Trails.Clear();
        ClearFlights();
        Published.Clear();
        ArmorStates.Clear();
        CurrentThrow = null;
        Throws.Clear();
        Tracked.Clear();
        prepared = false;
        requests = 0;
        nextRequest = 0;
    }
    internal static string? ThrowId(string item) => CurrentThrow?.Item == item ? CurrentThrow.Id : null;
    internal static int ThrowFlags(string item) => CurrentThrow?.Item == item ? CurrentThrow.Flags : 0;

    internal static void EnterThrow(Player.BaseGrenadeHandsController controller, bool replica, out FikaMessage? previous)
    {
        previous = CurrentThrow;
        CurrentThrow = null;
        if (!FikaTransport.Ready || controller.Item is not ThrowWeap item || GrenadeControllerAccess.Owner(controller) is not { } actor)
            return;
        if (replica)
        {
            if (Throws.TryGetValue(actor.ProfileId, out var launch) && launch.Item == item.Id && launch.Expires >= Time.time)
            {
                Throws.Remove(actor.ProfileId);
                CurrentThrow = launch;
            }
            return;
        }
        var flags = Eyewear.Get(actor) switch
        {
            { Key: "EW012", SmokePrimed: true } => 1,
            { Key: "EW038", Ready: true } s when s.CombatThrows % 2 == 1 => 2,
            _ => 0
        };
        if (Headwear.Get(actor) is { Key: "HW066-3", Ready: true, Charges: > 0 })
            flags |= 4;
        if (flags == 0 && !ReusableGrenadeRuntime.IsReusable(item))
            return;
        var m = Message(FikaEventKind.Throw, actor);
        m.Item = item.Id;
        m.Flags = flags;
        if (FikaTransport.Send(m))
            CurrentThrow = m;
    }

    private static bool OwnsGrenade(Player actor, FikaMessage m)
    {
        if (m.Kind == FikaEventKind.Launch)
            return ImpactWeapon(actor, m) != null;
        if (m.Kind == FikaEventKind.Impact)
            return MatchImpact(actor, m) != null;
        if (m.Kind == FikaEventKind.Smoke && m.Flags == 3)
        {
            CaptureBag(actor, m);
            return false; // host-only proof, never relay or consume a smoke cooldown
        }
        if (m.Kind == FikaEventKind.Smoke)
            return CanSmoke(actor, m) && Allow("smoke/" + m.From + "/" + m.Amount + "/" + m.Flags, m.Amount == 60 && m.Flags == 0 ? 299 : 1);
        if (m.Kind == FikaEventKind.Summon)
            return CanSummon(actor, m) && Allow("summon/" + m.From, 1);
        if (m.Kind == FikaEventKind.Quiet)
            return ValidQuiet(actor, m);
        if (m.Kind == FikaEventKind.ArmorState)
            return ValidArmor(actor, m);
        if (m.Kind == FikaEventKind.Throw)
        {
            if (actor.HandsController?.Item is not ThrowWeap item || item.Id != m.Item)
                return false;
            var eye = Worn(actor, EquipmentSlot.Eyewear)?.RuntimeKey;
            if (m.Flags < 0 || m.Flags > 6 || (m.Flags & 4) != 0 && Worn(actor, EquipmentSlot.Headwear)?.RuntimeKey != "HW066-3")
                return false;
            var flags = m.Flags & 3;
            return flags == 0 || flags == 1 && eye == "EW012" || flags == 2 && eye == "EW038";
        }
        if (actor.InventoryController?.Inventory?.Equipment is not { } equipment)
            return false;
        foreach (var item in equipment.GetAllItems())
        {
            if (item.Id != m.Item || !ReusableGrenadeRuntime.IsReusable(item) || !RarityResolver.TryGetDefinition(item, out var d))
                continue;
            m.Flags = d.GrenadeChargesPerRaid;
            m.Amount = LegendaryGrenadeSettings.Interval(d);
            m.To = "";
            return m.Index >= 0 && m.Index <= m.Flags && m.Delay <= m.Amount;
        }
        return false;
    }

    internal static void Charge(Player actor, Item item)
    {
        if (!FikaTransport.Ready || FikaCompatibility.Observed(actor) || !RarityResolver.TryGetDefinition(item, out var d))
            return;
        var interval = LegendaryGrenadeSettings.Interval(d);
        if (FikaTransport.Host)
            Tracked[item.Id] = (d.GrenadeChargesPerRaid, interval);
        SendCharge(actor, item.Id, d.GrenadeChargesPerRaid, interval, "");
    }
    private static void SendCharge(Player actor, string id, int capacity, float interval, string to)
    {
        var display = ReusableGrenadeRuntime.Charges.Display(id, capacity, interval);
        var m = Message(FikaEventKind.Charge, actor);
        m.Item = id;
        m.To = to;
        m.Flags = capacity;
        m.Amount = interval;
        m.Index = display.Remaining;
        m.Delay = (float)display.Seconds;
        FikaTransport.Send(m);
    }
    private static void ImportCharge(FikaMessage m)
    {
        var local = Singleton<GameWorld>.Instance?.MainPlayer;
        if (m.To != "" ? local?.ProfileId != m.To : local?.ProfileId == m.From)
            return;
        if (m.Flags < 1 || m.Amount < 1 || m.Item.Length == 0)
            return;
        if (ReusableGrenadeRuntime.Charges.Import(m.Item, m.Flags, m.Amount, m.Index, m.Delay) && FikaTransport.Host)
            Tracked[m.Item] = (m.Flags, m.Amount);
    }
    private static void TickGrenades()
    {
        PollSummons();
        ExpireFlights();
        PublishArmor();
        FlushTrails();
        SendQuiet();
        RememberBags();
        if (!prepared && Singleton<GameWorld>.Instance is { GrenadeFactory: not null } world)
        {
            BackpackGrenadeAction.Preload(world);
            prepared = true;
        }
        if (FikaTransport.Host || requests >= 3 || Time.time < nextRequest || Singleton<GameWorld>.Instance?.MainPlayer is not { } actor)
            return;
        requests++;
        nextRequest = Time.time + 5;
        FikaTransport.Send(Message(FikaEventKind.Sync, actor));
    }
    private static void ReceiveGrenade(FikaMessage m, Player from)
    {
        switch (m.Kind)
        {
            case FikaEventKind.Launch:
                RememberLaunch(from, m);
                break;
            case FikaEventKind.Impact:
                ReplayImpact(from, m);
                break;
            case FikaEventKind.Smoke:
                ReceiveSmoke(from, m);
                break;
            case FikaEventKind.Summon:
                ReceiveSummon(from, m);
                break;
            case FikaEventKind.Quiet:
                ReceiveQuiet(from, m);
                break;
            case FikaEventKind.ArmorState:
                if (ValidArmor(from, m))
                {
                    m.Expires = Time.time + 3;
                    ArmorStates[m.Item] = m;
                }
                break;
            case FikaEventKind.Throw:
                m.Expires = Time.time + 5;
                Throws[m.From] = m;
                break;
            case FikaEventKind.Charge:
                ImportCharge(m);
                break;
            case FikaEventKind.Sync:
                if (!FikaTransport.Host || !Allow("sync/" + m.From, 3))
                    return;
                foreach (var pair in Tracked)
                    SendCharge(from, pair.Key, pair.Value.Capacity, pair.Value.Interval, m.From);
                break;
            case FikaEventKind.CrazyIvan:
                Headwear.ReceiveIvan(m, from);
                break;
            case FikaEventKind.Fireball:
                SpawnFireball(m);
                break;
        }
    }

    // A temporary Fireball is never in the inventory Fika replicates. Run
    // only its draw via EFT's own quick controller and mirror the release.
    private delegate void Draw(Player actor, ThrowWeap item, Callback<IQuickGrenadeThrowController> callback, bool scheduled);
    private static Draw? draw;
    internal static void QuickUse(Player actor, ThrowWeap item, Callback<IQuickGrenadeThrowController> callback)
    {
        if (!FikaTransport.Ready)
        {
            actor.SetInHandsForQuickUse(item, callback);
            return;
        }
        if (draw == null)
        {
            var args = new[] { typeof(ThrowWeap), typeof(Callback<IQuickGrenadeThrowController>), typeof(bool) };
            var method = new DynamicMethod("EfbDrawFireball", typeof(void),
                new[] { typeof(Player), args[0], args[1], args[2] }, typeof(FikaSync), true);
            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Ldarg_2);
            il.Emit(OpCodes.Ldarg_3);
            il.Emit(OpCodes.Call, AccessTools.DeclaredMethod(typeof(Player), "Proceed", args));
            il.Emit(OpCodes.Ret);
            draw = (Draw)method.CreateDelegate(typeof(Draw));
        }
        draw(actor, item, callback, true);
    }

    internal static void Fireball(Player actor, Item item, Vector3 position, Quaternion rotation, Vector3 force, float prewarm)
    {
        if (!FikaTransport.Ready)
            return;
        var m = Message(FikaEventKind.Fireball, actor);
        m.Id = item.Id;
        m.X = position.x;
        m.Y = position.y;
        m.Z = position.z;
        m.U = force.x;
        m.V = force.y;
        m.W = force.z;
        m.A = rotation.x;
        m.B = rotation.y;
        m.C = rotation.z;
        m.D = rotation.w;
        m.Delay = prewarm;
        FikaTransport.Send(m);
    }
    private static bool CanIvan(Player actor, FikaMessage m) =>
        m.Flags is > 0 and <= 63 && Worn(actor, EquipmentSlot.Headwear)?.RuntimeKey == "HW054-3" &&
        (actor.Position - m.Position).sqrMagnitude < 25 && Allow("ivan/" + actor.ProfileId, 599);

    private static bool CanFireball(Player actor, FikaMessage m) =>
        Worn(actor, EquipmentSlot.Backpack)?.RuntimeKey == "BP07-1" && m.Delay <= 30 &&
        (actor.Position - m.Position).sqrMagnitude < 25 && m.A * m.A + m.B * m.B + m.C * m.C + m.D * m.D > .95f &&
        Allow("fireball/" + actor.ProfileId, 299);

    private static void SpawnFireball(FikaMessage m)
    {
        if (Singleton<GameWorld>.Instance is not { GrenadeFactory: { } factory } world)
            return;
        var item = (ThrowWeap)Singleton<ItemFactory>.Instance.CreateItem(m.Id, "617fd91e5539a84ec44ce155", null);
        var pooled = Singleton<ObjectsFactory>.Instance.CreateItem(item, true);
        GrenadeSettings settings;
        try
        {
            settings = UnityEngine.Object.Instantiate(pooled.GetComponent<GrenadePrefab>().GrenadeItself);
        }
        finally
        {
            AssetPoolObject.ReturnToPool(pooled);
        }
        var force = new Vector3(m.U, m.V, m.W);
        var grenade = factory.Create(settings, m.Position, new Quaternion(m.A, m.B, m.C, m.D), force, item, m.From, m.Delay);
        world.RegisterGrenade(grenade);
        if (Singleton<GlobalEventDispatcher>.Instantiated)
            Singleton<GlobalEventDispatcher>.Instance.ThrowGrenade(grenade, m.Position + Vector3.up, force, .6f);
    }
}
