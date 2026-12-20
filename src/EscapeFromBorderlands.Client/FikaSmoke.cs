using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class FikaSync
{
    private static readonly List<FikaMessage> Trails = new();
    internal static void Trail(string owner, string parent, Vector3 point, int index)
    {
        if (Find(owner) is not { } actor)
            return;
        var m = Message(FikaEventKind.Smoke, actor);
        m.Item = parent;
        m.Index = index;
        m.Flags = 1;
        m.X = point.x;
        m.Y = point.y;
        m.Z = point.z;
        FikaTransport.Send(m);
    }
    private static void FlushTrails()
    {
        for (int i = 0; i < Trails.Count;)
        {
            var drop = Trails[i];
            var expired = drop.Expires < Time.time;
            if (LegendaryGrenadeEffects.ReceiveTrail(drop, expired) || expired)
                Trails.RemoveAt(i);
            else
                i++;
        }
    }

    // Sent during the native ThrowItem prefix, ahead of the inventory change.
    // The host verifies the equipped instance here. Only Dropped may spawn smoke.
    internal static void BeginBagDrop(Player actor, Item bag)
    {
        if (FikaTransport.Host || FikaCompatibility.Observed(actor))
            return;
        var m = Message(FikaEventKind.Smoke, actor);
        m.Flags = 3;
        m.Item = bag.Id;
        FikaTransport.Send(m);
    }
    private static bool CaptureBag(Player actor, FikaMessage m)
    {
        if (actor.InventoryController?.Inventory?.Equipment?.GetSlot(EquipmentSlot.Backpack)?.ContainedItem is not { } item ||
            item.Id != m.Item || !RarityResolver.TryGetDefinition(item, out var d) || d.RuntimeKey != "BP20-3")
            return false;
        RecentBags[(actor.ProfileId, item.Id)] = Time.time + 12;
        return true;
    }

    internal static string? SmokeId(Player actor, Vector3 point, float duration, bool instant, Item? dropped)
    {
        if (!FikaTransport.Ready || FikaCompatibility.Observed(actor))
            return null;
        var m = Message(FikaEventKind.Smoke, actor);
        m.Amount = duration;
        m.Flags = instant ? 2 : 0;
        m.X = point.x;
        m.Y = point.y;
        m.Z = point.z;
        // Roach Out runs after unequip. Use the item captured by QueueDrop, never the replacement bag.
        if (dropped != null)
        {
            if (instant || duration != 60 || !RarityResolver.TryGetDefinition(dropped, out var d) || d.RuntimeKey != "BP20-3")
                return null;
            m.Item = dropped.Id;
        }
        else if (!CanSmoke(actor, m))
            return null;
        return FikaTransport.Send(m) ? m.Id : null;
    }

    private static readonly Dictionary<(string Owner, string Item), float> RecentBags = new();
    private static float nextBagCheck;
    private static void RememberBags()
    {
        if (!FikaTransport.Host || Time.time < nextBagCheck || Comfort.Common.Singleton<GameWorld>.Instance is not { } world)
            return;
        nextBagCheck = Time.time + .5f;
        foreach (var entry in world.RegisteredPlayers)
        {
            if (entry is Player actor && FikaCompatibility.Observed(actor) && ActorCapabilities.IsHuman(actor) &&
                actor.InventoryController?.Inventory?.Equipment?.GetSlot(EquipmentSlot.Backpack)?.ContainedItem is { } item &&
                RarityResolver.TryGetDefinition(item, out var d) && d.RuntimeKey == "BP20-3")
                RecentBags[(actor.ProfileId, item.Id)] = Time.time + 12;
        }
    }
    private static bool CanSmoke(Player actor, FikaMessage m)
    {
        if (m.Flags is not (0 or 2) || (actor.Position - m.Position).sqrMagnitude > 100)
            return false;
        return (m.Flags, m.Amount) switch
        {
            (2, 10) => Worn(actor, EquipmentSlot.Headwear)?.RuntimeKey == "HW023-1",
            (2, 60) => Worn(actor, EquipmentSlot.Headwear)?.RuntimeKey == "HW007-2",
            (2, 30) => Worn(actor, EquipmentSlot.Eyewear)?.RuntimeKey == "EW015",
            (0, 60) => m.Item.Length > 0 && (RecentBags.TryGetValue((actor.ProfileId, m.Item), out var until) &&
                until >= Time.time ||
                actor.InventoryController?.Inventory?.Equipment?.GetSlot(EquipmentSlot.Backpack)?.ContainedItem is { } item &&
                item.Id == m.Item && RarityResolver.TryGetDefinition(item, out var d) && d.RuntimeKey == "BP20-3"),
            (0, 20) => actor.HandsController?.Item is Weapon gun && RarityResolver.TryGetDefinition(gun, out var d) &&
                d.SpecialId == "wave015_like_a_ghost",
            _ => false
        };
    }
    private static void ReceiveSmoke(Player actor, FikaMessage m)
    {
        if (m.Flags == 1)
        {
            if (FikaTransport.Host || m.Index is < 0 or > 1024)
                return;
            if (Trails.Count >= 512)
                FlushTrails();
            if (Trails.Count >= 512)
                return;
            m.Expires = Time.time + 12;
            var at = Trails.FindIndex(existing => existing.Item == m.Item && existing.From == m.From && existing.Index >= m.Index);
            if (at < 0)
                Trails.Add(m);
            else if (Trails[at].Index != m.Index)
                Trails.Insert(at, m);
            FlushTrails();
            return;
        }
        // The host already verified the source before relaying. Slot changes during transit are normal.
        AdvancedLegendaryActions.DeploySmokeAt(m.From, m.Position, m.Amount, instant: m.Flags == 2, networkId: m.Id);
    }
}
