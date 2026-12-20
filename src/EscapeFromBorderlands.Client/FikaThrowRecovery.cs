using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;
using Activity = EFT.InventoryLogic.ItemEventArgs;
using Draw = EFT.InventoryLogic.SetInHandsEventArgs;
using Remove = EFT.InventoryLogic.RemoveFromHandsEventArgs;
using Throw = EFT.Player.GrenadeHandsController.HighThrowOperation;
using Quick = EFT.Player.QuickGrenadeThrowHandsController.QuickGrenadeThrowOperation;
using Spawn = EFT.Player.GrenadeHandsController.SpawnOperation;

namespace EscapeFromBorderlands.Client;

// Only a successfully spawned, inventory-backed reusable throw in a Fika raid
// can enter this list. No inventory hooks, input patches or global hand resets.
internal sealed class FikaThrowRecovery
{
    private static readonly List<FikaThrowRecovery> Pending = new();
    private readonly Player player;
    private readonly Player.BaseGrenadeHandsController controller;
    private readonly Item item;
    private readonly object? operation;
    private readonly Activity[] activities;
    private readonly float released;
    private bool completed;

    private FikaThrowRecovery(Player p, Player.BaseGrenadeHandsController hands, Item source)
    {
        player = p;
        controller = hands;
        item = source;
        operation = hands.CurrentHandsOperation;
        released = Time.time;
        activities = p.InventoryController.SelectEvents(source)
            .Where(e => ReferenceEquals(e.Item, source) && (e is Draw || e is Remove)).ToArray();
    }

    internal static void Track(Player p, Player.BaseGrenadeHandsController hands, Item source)
    {
        if (!FikaCompatibility.NetworkRaid || (!p.IsYourPlayer && !FikaCompatibility.Observed(p)))
            return;
        try
        {
            if (ReferenceEquals(p.HandsController, hands) && ReferenceEquals(hands.Item, source))
                Pending.Add(new FikaThrowRecovery(p, hands, source));
        }
        catch (Exception e)
        {
            Plugin.LogSource.LogWarning("EFB could not track released grenade: " + e.Message);
        }
    }

    internal static void Reset() => Pending.Clear();

    internal static void Tick()
    {
        for (var i = Pending.Count - 1; i >= 0 && i < Pending.Count; i--)
        {
            var entry = Pending[i];
            try
            {
                if (entry.Wait())
                    continue;
            }
            catch (Exception e)
            {
                Plugin.LogSource.LogWarning("EFB stopped grenade recovery: " + e.Message);
            }
            // A native callback can end the session synchronously.
            if (i >= Pending.Count || !ReferenceEquals(Pending[i], entry))
                return;
            Pending.RemoveAt(i);
        }
    }

    private void ClearStaleActivity()
    {
        // Match by reference, never by item ID alone. A fresh equip of the
        // same copy may already own a different SetInHands event.
        if (activities.Length == 0 || player.InventoryController is not { } inventory)
            return;
        foreach (var active in inventory.SelectEvents(item).ToArray())
            foreach (var captured in activities)
                if (ReferenceEquals(active, captured))
                    inventory.RemoveActiveEvent(active);
    }

    private bool Wait()
    {
        if (player == null || player.HealthController?.IsAlive != true || item.CurrentAddress == null)
            return false;
        var age = Time.time - released;
        if (age > 6f)
            return false;
        if (!ReferenceEquals(player.HandsController, controller))
        {
            ClearStaleActivity();
            return false;
        }
        if (age < 1.5f)
            return true;
        if (!ReferenceEquals(controller.Item, item) ||
            !ReferenceEquals(controller.CurrentHandsOperation, operation))
            return false;

        if (!completed)
        {
            completed = true;
            // A replicated release can arrive before the remote draw completes.
            // Never replay the unguarded quick draw callback.
            if (operation is Spawn spawn && FikaCompatibility.Observed(player))
            {
                spawn.OnDrawCompleteAction();
                return true;
            }
            if (operation is not (Throw or Quick))
                return false;
            ClearStaleActivity();
            // Removing an event can synchronously run inventory listeners.
            if (!ReferenceEquals(player.HandsController, controller) ||
                !ReferenceEquals(controller.CurrentHandsOperation, operation))
                return false;
            if (operation is Throw normal && normal._throwState == Throw.EThrowState.Throwing)
                normal.OnDropFinishedAction();
            else if (operation is Quick quick && !quick._throwFinished)
                quick.FastForward();
            return true;
        }

        // Allow the completion callback to choose the next item. Never issue
        // a hands request for an observed actor or interrupt a scheduled swap.
        if (!player.IsYourPlayer || FikaCompatibility.Observed(player) || controller.Destroyed)
            return false;
        if (age < 3f || player.ProcessStatus != Player.EProcessStatus.None)
            return true;
        if (operation is Throw t && t._throwState == Throw.EThrowState.Threw ||
            operation is Quick q && q._throwFinished)
            player.SetEmptyHands(result =>
            {
                if (result.Failed)
                    Plugin.LogSource.LogWarning("EFB grenade recovery failed: " + result.Error);
            });
        return false;
    }
}
