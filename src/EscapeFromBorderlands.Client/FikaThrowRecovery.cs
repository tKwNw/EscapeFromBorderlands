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
using Hide = EFT.Player.GrenadeHandsController.Remove;
using Spawn = EFT.Player.GrenadeHandsController.SpawnOperation;

namespace EscapeFromBorderlands.Client;

// Only a successfully spawned, inventory-backed reusable throw in a Fika raid
// can enter this list. No inventory hooks, input patches or global hand resets.
internal sealed class FikaThrowRecovery
{
    private static readonly List<FikaThrowRecovery> Pending = new();
    private static int raid;
    private readonly Player player;
    private readonly Player.BaseGrenadeHandsController controller;
    private readonly Item item;
    private object? operation;
    private readonly Delegate? originalUse;
    private readonly Action? originalDraw;
    private Action? originalHide;
    private readonly Activity[] activities;
    private const float AnimationGrace = 1.5f;
    private const int MaxRequests = 3;
    private const float RequestTimeout = 8f;
    private float checkAt, requestDeadline, idleSince = -1, nextBusyCheck;
    private bool finishing, requesting, released, cleaning, handoff;
    private int requests;
    private int requestId;

    // The native quick operation invokes this delegate without a completion
    // check. Remember native delivery before release. Only a successful EFB
    // release arms suppression of a duplicate animation notification.
    private sealed class QuickDraw
    {
        private readonly Action callback;
        internal readonly Quick Operation;
        private bool called;
        internal bool Released;
        internal QuickDraw(Quick quick, Action action) { Operation = quick; callback = action; }
        internal void Invoke()
        {
            if (called && Released) return;
            called = true;
            callback();
        }
    }

    internal static void BindQuick(Quick quick, Action callback)
    {
        if (callback == null || callback.Target is QuickDraw || callback.GetInvocationList().Length != 1 ||
            !ReferenceEquals(quick._onControllerAppeared, callback)) return;
        quick._onControllerAppeared = new QuickDraw(quick,callback).Invoke;
    }

    private bool OwnsHands() => Pending.Contains(this) && player != null && player.HealthController?.IsAlive == true &&
        item.CurrentAddress != null && ReferenceEquals(player.HandsController, controller) &&
        ReferenceEquals(controller.Item, item);

    private Delegate? UseCallback() => operation is Quick quick ? quick._onUseCallback :
        (controller as Player.GrenadeHandsController)?._onUsedCallback;

    // Native hide/destroy callbacks may be installed during a normal swap.
    // Only compare the callbacks that this particular intervention will invoke.
    private bool OwnsOperation() => FikaCompatibility.NetworkRaid && OwnsHands() &&
        ReferenceEquals(controller.CurrentHandsOperation, operation) && (operation switch
        {
            Hide hide => ReferenceEquals(originalHide, hide._callback),
            Spawn spawn => ReferenceEquals(originalDraw, spawn._callback),
            Quick quick => ReferenceEquals(originalDraw, quick._onControllerAppeared) &&
                (quick._onUseCallback == null || ReferenceEquals(originalUse, quick._onUseCallback)),
            // EFT can consume the use callback before the throw animation ends.
            // Never invoke a different non-null callback on a reused controller.
            Throw => UseCallback() is not { } current || ReferenceEquals(originalUse, current),
            _ => false
        });

    private FikaThrowRecovery(Player p, Player.BaseGrenadeHandsController hands, Item source)
    {
        player = p;
        controller = hands;
        item = source;
        operation = hands.CurrentHandsOperation;
        originalUse = UseCallback();
        originalDraw = operation is Quick quick ? quick._onControllerAppeared : (operation as Spawn)?._callback;
        originalHide = (operation as Hide)?._callback;
        checkAt = Time.time + AnimationGrace;
        activities = p.InventoryController.SelectEvents(source)
            .Where(e => ReferenceEquals(e.Item, source) && (e is Draw || e is Remove)).ToArray();
    }

    internal static FikaThrowRecovery? Track(Player p, Player.BaseGrenadeHandsController hands, Item source)
    {
        if (!FikaCompatibility.NetworkRaid || (!p.IsYourPlayer && !FikaCompatibility.Observed(p))) return null;
        try
        {
            if (ReferenceEquals(p.HandsController, hands) && ReferenceEquals(hands.Item, source))
            {
                // The entry's reference is the throw generation. Retire the
                // previous one before inventory enumeration can run listeners.
                for (int i = Pending.Count - 1; i >= 0; --i)
                    if (ReferenceEquals(Pending[i].player, p)) Pending.RemoveAt(i);
                var session = raid;
                var entry = new FikaThrowRecovery(p, hands, source);
                if (session != raid || !ReferenceEquals(p.HandsController, hands) || !ReferenceEquals(hands.Item, source) ||
                    Pending.Exists(active => ReferenceEquals(active.player,p))) return null;
                Pending.Add(entry);
                return entry;
            }
        }
        catch (Exception e) { Plugin.LogSource.LogWarning("EFB could not track released grenade: " + e.Message); }
        return null;
    }

    // Called after successful projectile creation and charge bookkeeping.
    internal void Released()
    {
        try
        {
            if (released || !FikaCompatibility.NetworkRaid || !Pending.Contains(this) ||
                player == null || player.HealthController?.IsAlive != true || item.CurrentAddress == null) return;
            released = true;
            try
            {
                if (!OwnsOperation() || controller.Destroyed) return;
                if (operation is Quick quick && quick._onControllerAppeared?.Target is QuickDraw draw &&
                    ReferenceEquals(draw.Operation, quick) && quick._onControllerAppeared == draw.Invoke)
                {
                    draw.Released = true;
                    draw.Invoke();
                }
                else if (operation is Spawn spawn)
                {
                    // Native FastForward checks the draw state before invoking its callback.
                    finishing = true;
                    spawn.FastForward();
                }
            }
            finally { if (Pending.Contains(this)) ClearStaleActivity(); }
        }
        catch (Exception e) { Plugin.LogSource.LogWarning("EFB grenade activity cleanup: " + e.Message); }
    }

    internal static void Reset()
    {
        raid++;
        Pending.Clear();
    }

    internal static void BeforeEquip(Player actor)
    {
        if (Pending.Count == 0 || !FikaCompatibility.NetworkRaid) return;
        for (var i = Pending.Count - 1; i >= 0; --i)
        {
            var entry = Pending[i];
            if (!ReferenceEquals(entry.player, actor) || !entry.released || entry.handoff) continue;
            // This is the last point before Fika starts the next draw. Never
            // leave an empty-hands request armed across that boundary.
            entry.handoff = true;
            try
            {
                if (actor == null || actor.HealthController?.IsAlive != true || entry.item.CurrentAddress == null) return;
                if (entry.OwnsHands() && !entry.controller.Destroyed && entry.OwnsOperation() &&
                    !entry.finishing && !entry.cleaning)
                {
                    entry.finishing = true;
                    if (entry.operation is Throw normal && normal._throwState == Throw.EThrowState.Throwing)
                        normal.OnDropFinishedAction();
                    else if (entry.operation is Quick quick && !quick._throwFinished)
                        quick.FastForward();
                    else if (entry.operation is Hide hide)
                        hide.FastForward();
                }
            }
            catch (Exception e) { Plugin.LogSource.LogWarning("EFB grenade handoff: " + e.Message); }
            finally
            {
                try
                {
                    if (FikaCompatibility.NetworkRaid && Pending.Contains(entry) && actor != null &&
                        actor.HealthController?.IsAlive == true && entry.item.CurrentAddress != null)
                        entry.ClearStaleActivity();
                }
                catch (Exception e) { Plugin.LogSource.LogWarning("EFB grenade cleanup: " + e.Message); }
                Pending.Remove(entry);
            }
            return;
        }
    }

    internal static void Tick()
    {
        for (var i = Pending.Count - 1; i >= 0 && i < Pending.Count; i--)
        {
            var entry = Pending[i];
            try { if (entry.Wait()) continue; }
            catch (Exception e) { Plugin.LogSource.LogWarning("EFB stopped grenade recovery: " + e.Message); }
            // Completion or a newer release may already have retired this entry.
            Pending.Remove(entry);
        }
    }

    // A scheduled weapon swap or a request we sent can own a new removal.
    private bool CanClaimRemoval() => !requesting && !controller.Destroyed &&
        operation is Throw or Quick && OwnsOperation() &&
        player.ProcessStatus == Player.EProcessStatus.None;

    // True means a hand event survived the scan or the scan was interrupted.
    private bool ClearStaleActivity(bool checkFresh = false)
    {
        // Match by reference, never by item ID alone. A fresh equip of the
        // same copy may already own a different SetInHands event.
        if (cleaning || player.InventoryController is not { } inventory) return true;
        cleaning = true;
        try
        {
            // Avoid allocating a snapshot during polls where no old event has
            // returned. End enumeration before invoking inventory listeners.
            List<Activity>? stale = null;
            var fresh = false;
            List<Activity>? late = null;
            foreach (var active in inventory.SelectEvents(item))
            {
                if (active is not (Draw or Remove) || !ReferenceEquals(active.Item, item)) continue;
                if (Captured(active)) (stale ??= new()).Add(active);
                else if (active is Remove) (late ??= new()).Add(active);
                else fresh = true;
            }
            // A removal can arrive after the release snapshot. Only claim it
            // while the released operation still owns this copy, before a draw.
            if (late != null && !fresh && CanClaimRemoval())
            {
                if (stale == null) stale = late;
                else stale.AddRange(late);
            }
            else if (late != null) fresh = true;
            if (stale == null) return fresh;
            foreach (var active in stale)
            {
                if (!Pending.Contains(this) || !ReferenceEquals(inventory,player.InventoryController)) return true;
                if (!Captured(active) && (inventory.SelectEvents(item).Any(e =>
                    e is Draw && ReferenceEquals(e.Item, item) && !Captured(e)) ||
                    !CanClaimRemoval() || !ReferenceEquals(inventory, player.InventoryController)))
                    return true;
                inventory.RemoveActiveEvent(active);
            }
            // Only a removal can raise synchronous listeners during cleanup.
            if (checkFresh && !fresh && Pending.Contains(this))
                foreach (var active in inventory.SelectEvents(item))
                    if ((active is Draw || active is Remove) && ReferenceEquals(active.Item, item)) return true;
            return fresh;
        }
        finally { cleaning = false; }
    }

    private bool Captured(Activity active)
    {
        foreach (var captured in activities)
            if (ReferenceEquals(active, captured)) return true;
        return false;
    }

    private bool Wait()
    {
        if (!FikaCompatibility.NetworkRaid || player == null || player.HealthController?.IsAlive != true ||
            item.CurrentAddress == null) return false;
        if (!ReferenceEquals(player.HandsController, controller) || !ReferenceEquals(controller.Item, item))
        {
            ClearStaleActivity();
            return false;
        }

        if (!released || handoff) return false;
        if (cleaning) return true;
        var now = Time.time;
        var current = controller.CurrentHandsOperation;
        if (!ReferenceEquals(current, operation))
        {
            // The old controller can enter its own hide operation while the
            // next draw is queued. Never adopt a replacement throw or draw.
            if (current is not Hide)
            {
                ClearStaleActivity();
                return false;
            }
            operation = current;
            finishing = false;
            originalHide = ((Hide)current)._callback;
            checkAt = now + AnimationGrace;
        }
        // Sample throughout the cooldown, including after explicit failures.
        // An idle sample at the deadline alone cannot establish a quiet window.
        if (requests > 0)
        {
            if (player.ProcessStatus != Player.EProcessStatus.None) idleSince = -1;
            else if (idleSince < 0) idleSince = now;
        }
        if (now < checkAt) return true;
        if (!OwnsOperation()) return false;
        if (now >= nextBusyCheck && (!finishing || operation is Hide || player.ProcessStatus != Player.EProcessStatus.None))
        {
            nextBusyCheck = now + AnimationGrace;
            ClearStaleActivity();
            if (!OwnsOperation()) return false;
        }

        // Only finish the original controller's native hide operation.
        if (operation is Hide hide)
        {
            finishing = true;
            hide.FastForward();
            return false;
        }
        if (operation is not (Throw or Quick)) return false;

        if (!finishing)
        {
            if (operation is Throw normal)
            {
                // A headless release packet can precede the throw animation.
                if (normal._throwState != Throw.EThrowState.Throwing &&
                    normal._throwState != Throw.EThrowState.Threw) return true;
                finishing = true;
                if (normal._throwState == Throw.EThrowState.Throwing) normal.OnDropFinishedAction();
            }
            else if (operation is Quick quick)
            {
                finishing = true;
                if (!quick._throwFinished) quick.FastForward();
            }
            checkAt = now + AnimationGrace;
            return true;
        }

        if (!player.IsYourPlayer || FikaCompatibility.Observed(player))
        {
            // Headless replication can deliver the removal after animation
            // completion. Give it one last scan before retiring the replica.
            if (now >= nextBusyCheck) ClearStaleActivity();
            return false;
        }
        if (controller.Destroyed) return false;
        // Never force a busy or scheduled process. Poll its captured events
        // above, and require a stable idle period after a missing callback.
        if (player.ProcessStatus != Player.EProcessStatus.None)
        {
            idleSince = -1;
            return true;
        }
        if (requests > 0)
        {
            if (idleSince < 0) idleSince = now;
            if (now - idleSince < AnimationGrace || requesting && now < requestDeadline) return true;
        }
        if (operation is Throw t && t._throwState != Throw.EThrowState.Threw ||
            operation is Quick q && !q._throwFinished) return false;
        if (requests >= MaxRequests) return false;
        // Clean reappearing captured events before interpreting any remaining
        // activity as a fresh draw. Listeners may change the controller or
        // complete an outstanding request synchronously.
        var inventory = player.InventoryController;
        if (inventory == null) return false;
        if (ClearStaleActivity(checkFresh: true)) return false;
        if (!OwnsOperation() || controller.Destroyed || !player.IsYourPlayer || FikaCompatibility.Observed(player) ||
            !ReferenceEquals(inventory,player.InventoryController)) return false;
        if (player.ProcessStatus != Player.EProcessStatus.None) { idleSince = -1; return true; }
        if (now < checkAt || requests > 0 && (idleSince < 0 || now - idleSince < AnimationGrace))
            return true;

        requests++;
        requesting = true;
        idleSince = -1;
        requestDeadline = now + RequestTimeout;
        var ticket = ++requestId;
        player.SetEmptyHands(result =>
        {
            if (ticket != requestId || !requesting || !Pending.Contains(this)) return;
            requesting = false;
            if (!result.Failed || !OwnsOperation())
            {
                Pending.Remove(this);
                return;
            }
            checkAt = Time.time + AnimationGrace;
            idleSince = player.ProcessStatus == Player.EProcessStatus.None ? Time.time : -1;
            if (requests == MaxRequests)
            {
                Pending.Remove(this);
                Plugin.LogSource.LogWarning("EFB grenade recovery failed: " + result.Error);
            }
        });
        return Pending.Contains(this);
    }
}
