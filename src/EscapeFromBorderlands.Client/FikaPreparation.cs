using System.Collections.Generic;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class FikaSync
{
    private sealed class Preparation
    {
        internal Weapon Gun = null!;
        internal Task? Load;
        internal readonly HashSet<string> Waiting = new();
        internal float Until;
        internal bool Sent, Approved;
    }
    private static readonly Dictionary<string, Preparation> Summons = new();
    private static readonly List<string> ExpiredSummons = new();

    private static Preparation Register(Player owner, Weapon gun, Task? load)
    {
        var entry = new Preparation { Gun = gun, Load = load, Until = Time.time + 45 };
        if (FikaTransport.Host && Singleton<GameWorld>.Instance is { } world)
            foreach (var candidate in world.RegisteredPlayers)
                if (candidate is Player p && p != owner && FikaCompatibility.Observed(p) &&
                    ActorCapabilities.IsHuman(p) && p.HealthController?.IsAlive == true)
                    entry.Waiting.Add(p.ProfileId);
        Summons[owner.ProfileId] = entry;
        return entry;
    }

    internal static void Announce(Headwear.State s, Weapon gun)
    {
        if (!FikaTransport.Ready || FikaCompatibility.Observed(s.Player))
            return;
        Register(s.Player, gun, null);
        var m = Message(FikaEventKind.Summon, s.Player);
        m.Id = m.Item = gun.Id;
        m.Section = s.Hat.Id;
        m.Round = s.Key;
        if (!FikaTransport.Send(m) && !FikaTransport.Host)
            Summons.Remove(s.Player.ProfileId);
    }

    internal static bool Prepared(Player owner, Weapon gun) =>
        Summons.TryGetValue(owner.ProfileId, out var entry) && entry.Gun == gun && entry.Approved && entry.Until >= Time.time;

    // The headless host has no local PMC. It coordinates the ready set by owner
    // and temporary gun ID, and sends the final approval only after its own load.
    private static bool WaitingFor(Player actor, FikaMessage m) =>
        m.Flags == 0 && Summons.TryGetValue(m.To, out var entry) && entry.Gun.Id == m.Item &&
        entry.Until >= Time.time && entry.Waiting.Contains(actor.ProfileId);

    private static void ReceivePrepared(FikaMessage m)
    {
        if (!Summons.TryGetValue(m.To, out var entry) || entry.Gun.Id != m.Item || entry.Until < Time.time)
            return;
        if (FikaTransport.Host)
        {
            if (m.Flags == 0)
                entry.Waiting.Remove(m.From);
        }
        else if (m.Flags == 1 && m.From == m.To && entry.Load == null)
            entry.Approved = true;
    }

    private static void PollSummons()
    {
        if (Summons.Count == 0)
            return;
        foreach (var pair in Summons)
        {
            var entry = pair.Value;
            if (entry.Until < Time.time || entry.Load is { IsFaulted: true } or { IsCanceled: true })
            {
                if (entry.Load?.IsFaulted == true)
                    Plugin.LogSource.LogWarning("EFB replica load failed: " + entry.Load.Exception?.GetBaseException().Message);
                ExpiredSummons.Add(pair.Key);
                continue;
            }
            if (entry.Sent || entry.Load is { IsCompleted: false })
                continue;
            if (FikaTransport.Host)
            {
                if (entry.Waiting.Count != 0 || Find(pair.Key) is not { } owner)
                    continue;
                if (entry.Load == null)
                    entry.Approved = entry.Sent = true;
                else
                {
                    var approved = Message(FikaEventKind.Prepared, owner);
                    approved.To = pair.Key;
                    approved.Item = entry.Gun.Id;
                    approved.Flags = 1;
                    entry.Sent = FikaTransport.Send(approved);
                }
            }
            else if (entry.Load != null && Singleton<GameWorld>.Instance?.MainPlayer is { } local)
            {
                var ready = Message(FikaEventKind.Prepared, local);
                ready.To = pair.Key;
                ready.Item = entry.Gun.Id;
                entry.Sent = FikaTransport.Send(ready);
            }
        }
        foreach (var key in ExpiredSummons)
            Summons.Remove(key);
        ExpiredSummons.Clear();
    }
}
