using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using UnityEngine;
using Newtonsoft.Json;

namespace EscapeFromBorderlands.Client;

internal enum FikaEventKind
{
    Shot, Receipt, Throw, Charge, Fireball, Reflect, Flash, Sync, CrazyIvan, ArmorState, Impact, Smoke, Summon, Quiet, Launch, Prepared
}
internal sealed class FikaMessage
{
    public FikaEventKind Kind;
    public string From = "", To = "", Item = "", Section = "", Id = "", Round = "";
    public int Index, Flags, Part;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string? VestId;
    [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public Dictionary<string, float>? Losses;
    public float Amount, Delay, X, Y, Z, A, B, C, D, U, V, W;
    [JsonIgnore] internal Vector3 Position => new(X, Y, Z);
    [JsonIgnore] internal float Expires;
    internal bool Valid() => (uint)Kind <= (uint)FikaEventKind.Prepared &&
        From is { Length: > 0 and <= 64 } && To is { Length: <= 64 } && Item is { Length: <= 64 } &&
        Section is { Length: <= 64 } && Id is { Length: 24 } && HexId(Id) && Round is { Length: <= 128 } &&
        (Losses == null || Kind == FikaEventKind.Shot && VestId?.Length == 24 && FikaCoopRules.ValidLoss(Losses)) &&
        Amount is >= 0 and <= 100000 && Delay is >= 0 and <= 86400 &&
        Position.sqrMagnitude < 1e10f && new Vector3(U, V, W).sqrMagnitude < 1e6f &&
        A * A + B * B + C * C + D * D < 2;

    private static bool HexId(string id)
    {
        foreach (var c in id)
            if (!Uri.IsHexDigit(c))
                return false;
        return true;
    }
}

internal static partial class FikaSync
{
    internal static FikaMessage Message(FikaEventKind kind, Player actor) =>
        new()
        {
            Kind = kind,
            From = actor.ProfileId,
            Id = Guid.NewGuid().ToString("N").Substring(0, 24)
        };

    private sealed class Pending
    {
        internal Player Target = null!;
        internal DamageInfoStruct Hit;
        internal EBodyPart Part;
        internal ChestRigRuntime.ShotScope? Rig;
        internal BodyArmor.Impact? Armor;
        internal float Expires;
    }

    private static readonly Dictionary<string, Pending> Waiting = new();
    private static readonly Queue<(string Id, float Until)> Deadlines = new();
    private static readonly Dictionary<(string From, string To, string Item, int Part), LinkedList<FikaMessage>> Incoming = new();
    private static readonly Queue<FikaMessage> Headers = new();
    private static readonly HashSet<string> Seen = new();
    private static readonly Queue<string> Order = new();
    private static int fallback;
    private static float nextTick;
    private static Player? Find(string id) => Singleton<GameWorld>.Instance is { } world ? CombatActorLookup.Find(world, id) : null;
    internal static void Reset()
    {
        Waiting.Clear();
        Deadlines.Clear();
        Incoming.Clear();
        Headers.Clear();
        Seen.Clear();
        Order.Clear();
        fallback = 0;
        nextTick = 0;
        ResetGrenades();
        Limits.Clear();
    }

    internal static void Tick()
    {
        if (!FikaTransport.Ready || Time.time < nextTick)
            return;
        nextTick = Time.time + .1f;
        while (Deadlines.Count > 0 && (Deadlines.Peek().Until <= Time.time || Deadlines.Count > 2048))
        {
            var id = Deadlines.Dequeue().Id;
            if (Waiting.TryGetValue(id, out var pending))
                Release(id, pending);
        }
        while (Headers.Count > 0 && (Headers.Peek().Expires <= Time.time || Headers.Count > 2048))
        {
            var m = Headers.Dequeue();
            var key = (m.From, m.To, m.Item, m.Part);
            if (!Incoming.TryGetValue(key, out var queue) || queue.First?.Value != m)
                continue;
            queue.RemoveFirst();
            if (queue.Count == 0)
                Incoming.Remove(key);
        }
        TickGrenades();
    }

    private static void Release(string id, Pending pending)
    {
        Waiting.Remove(id);
        if (pending.Rig != null)
            pending.Rig.NetworkPending--;
    }

    // Called after the shooter's plate calculation, before Fika emits its
    // reliable ordered damage packet. Never send a second damage amount.
    internal const int ForceBleed = 64, Discipline = 128, Recorder = 256, WasBleeding = 4096;
    internal static bool Outgoing(Player victim, DamageInfoStruct hit, EBodyPart part, string cartridge,
        bool covered, bool stopped, string section, float durability, BodyArmor.Impact? armor, string? vestId = null, Dictionary<string, float>? losses = null)
    {
        if (!FikaTransport.Ready || !FikaCompatibility.Observed(victim) ||
            hit.Player?.iPlayer is not Player owner || FikaCompatibility.Observed(owner) ||
            hit.DamageType is not (EDamageType.Bullet or EDamageType.Melee) || hit.Weapon is not { } gun)
            return false;
        var rig = gun is Weapon weapon ? ChestRigRuntime.FindScope(weapon, hit.FireIndex) : null;
        var m = Message(FikaEventKind.Shot, owner);
        m.To = victim.ProfileId;
        m.Item = gun.Id;
        m.Part = (int)part;
        m.Index = rig?.ImpactKey?.Item2 ?? hit.FireIndex;
        if (losses != null)
        {
            m.VestId = vestId;
            m.Losses = losses;
        }
        m.Round = cartridge;
        m.Section = section;
        m.Amount = durability;
        m.Flags = (stopped ? 32 : 0) | (covered ? 1 : 0) | (hit.BlockedBy.HasValue || hit.DeflectedBy.HasValue ? 2 : 0);
        if (hit.DamageType == EDamageType.Melee && MeleeRuntime.Held(owner) is { } held && held.Item.Id == gun.Id)
            m.Flags |= held.Advanced.Stab ? 8 : 16;
        Capture(owner, victim, hit, m);
        m.X = hit.HitPoint.x;
        m.Y = hit.HitPoint.y;
        m.Z = hit.HitPoint.z;
        if (losses != null && !m.Valid())
            return false;
        var pending = new Pending { Target = victim, Hit = hit, Part = part, Rig = rig, Armor = armor, Expires = Time.time + 4 };
        if (rig != null)
            rig.NetworkPending++;
        Waiting[m.Id] = pending;
        Deadlines.Enqueue((m.Id, pending.Expires));
        if (FikaTransport.Send(m))
            return true;
        Release(m.Id, pending);
        return false;
    }

    internal static bool AcceptPeer(Player actor, FikaMessage m)
    {
        if (m.Kind == FikaEventKind.Shot && (m.Item.Length == 0 || m.Flags < 0 || m.Flags > 4095))
            return false;
        if (m.Kind == FikaEventKind.Prepared)
            return WaitingFor(actor, m);
        if (m.Kind == FikaEventKind.Fireball)
            return CanFireball(actor, m);
        if (m.Kind == FikaEventKind.CrazyIvan)
            return CanIvan(actor, m);
        if (m.Kind is FikaEventKind.Charge or FikaEventKind.Throw or FikaEventKind.ArmorState or FikaEventKind.Impact or FikaEventKind.Smoke or FikaEventKind.Summon or FikaEventKind.Quiet or FikaEventKind.Launch)
            return OwnsGrenade(actor, m);
        if (m.Kind == FikaEventKind.Reflect || m.Kind == FikaEventKind.Flash)
            return AllowedEffect(actor, m);
        return true;
    }

    internal static void Receive(FikaMessage m)
    {
        if (!Seen.Add(m.Id + ":" + (int)m.Kind))
            return;
        Order.Enqueue(m.Id + ":" + (int)m.Kind);
        if (Order.Count > 8192)
            Seen.Remove(Order.Dequeue());
        if (m.Kind == FikaEventKind.Prepared)
        {
            ReceivePrepared(m);
            return;
        }
        if (m.Kind == FikaEventKind.Charge && !FikaTransport.Host)
        {
            ImportCharge(m);
            return;
        }
        if (m.Kind == FikaEventKind.Receipt && Waiting.TryGetValue(m.Id, out var pending) &&
            pending.Hit.Player?.iPlayer is Player owner && owner.ProfileId == m.To)
        {
            Confirm(m, owner);
            return;
        }
        var from = Find(m.From);
        if (from != null && !FikaTransport.Host && m.Kind == FikaEventKind.Smoke && m.Flags == 1)
        {
            ReceiveGrenade(m, from);
            return;
        }
        if (from == null || !FikaCompatibility.Observed(from))
            return;
        if (m.Kind is FikaEventKind.Throw or FikaEventKind.Charge or FikaEventKind.Fireball or FikaEventKind.Sync or FikaEventKind.CrazyIvan or FikaEventKind.ArmorState or FikaEventKind.Impact or FikaEventKind.Smoke or FikaEventKind.Summon or FikaEventKind.Quiet or FikaEventKind.Launch)
        {
            if (FikaTransport.Host && m.Kind != FikaEventKind.Sync)
                FikaTransport.Send(m);
            ReceiveGrenade(m, from);
            return;
        }
        var target = Find(m.To);
        if (target == null || target == from)
            return;
        if (FikaCompatibility.Observed(target))
        {
            if (FikaTransport.Host)
                FikaTransport.Send(m);
            return;
        }
        if (m.Kind == FikaEventKind.Shot)
        {
            m.Expires = Time.time + 3;
            var key = (m.From, m.To, m.Item, m.Part);
            if (!Incoming.TryGetValue(key, out var queue))
                Incoming[key] = queue = new();
            queue.AddLast(m);
            Headers.Enqueue(m);
        }
        else if (m.Kind == FikaEventKind.Receipt)
            Confirm(m, target);
        else
            ApplyEffect(from, target, m);
    }

    internal static FikaMessage? Match(Player victim, string weapon, EBodyPart part, ref DamageInfoStruct hit)
    {
        if (hit.Player?.iPlayer is not Player actor || !FikaCompatibility.Observed(actor))
            return null;
        var key = (actor.ProfileId, victim.ProfileId, weapon, (int)part);
        if (Incoming.TryGetValue(key, out var queue))
        {
            // A pellet or delayed sibling can land out of order. Keep every
            // unmatched header for its own damage packet or normal expiry.
            LinkedListNode<FikaMessage>? closest = null;
            var best = .0001f;
            for (var node = queue.First; node != null; node = node.Next)
            {
                if (node.Value.Expires <= Time.time)
                    continue;
                var distance = (node.Value.Position - hit.HitPoint).sqrMagnitude;
                if (!(distance <= best) || closest != null && distance == best)
                    continue;
                closest = node;
                best = distance;
                if (distance == 0)
                    break;
            }
            if (closest != null)
            {
                queue.Remove(closest);
                if (queue.Count == 0)
                    Incoming.Remove(key);
                hit.FireIndex = closest.Value.Index;
                return closest.Value;
            }
        }
        // Missing metadata must never turn every hit for the next two
        // minutes into the same sixth round. This is a degraded peer fallback.
        hit.FireIndex = unchecked(--fallback);
        return null;
    }

    internal static void Complete(FikaMessage m, float lost, bool killed)
    {
        var receipt = new FikaMessage
        {
            Kind = FikaEventKind.Receipt,
            From = m.To,
            To = m.From,
            Item = m.Item,
            Id = m.Id,
            Part = m.Part,
            Amount = Mathf.Max(0, lost),
            Flags = (m.Flags & (2 | WasBleeding)) | (killed ? 4 : 0)
        };
        FikaTransport.Send(receipt);
    }

    private static void Confirm(FikaMessage m, Player actor)
    {
        if (!Waiting.TryGetValue(m.Id, out var p) || p.Target == null || p.Target.ProfileId != m.From ||
            p.Hit.Weapon?.Id != m.Item || (int)p.Part != m.Part || !ReferenceEquals(p.Hit.Player?.iPlayer, actor))
            return;
        Release(m.Id, p);
        if (p.Expires < Time.time || actor.HealthController?.IsAlive != true)
            return;

        if (m.Amount <= 0)
            return;
        var killed = (m.Flags & 4) != 0;
        if (p.Hit.DamageType == EDamageType.Melee)
        {
            ConfirmBleeding(actor, p.Target, m);
            MeleeRuntime.OnDamage(p.Target, p.Part, p.Hit, m.Amount, true, killed);
        }
        else
        {
            Headwear.Hit(p.Target, p.Hit, p.Part);
            Eyewear.EnemyHit(p.Target, in p.Hit);
        }
        if (p.Armor?.Attacker is { } armor && BodyArmor.Get(actor) == armor)
            BodyArmor.Dealt(armor, p.Target, p.Part, in p.Hit, m.Amount, p.Armor, killed);
        if ((m.Flags & 2) == 0 && p.Rig is { Finalized: false } rig && rig.State.Player == actor)
            ChestRigRuntime.FleshHit(rig, p.Target, p.Part, killed);
    }
}
