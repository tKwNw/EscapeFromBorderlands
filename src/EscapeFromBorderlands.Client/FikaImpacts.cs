using System;
using System.Collections.Generic;
using EFT.Ballistics;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class FikaSync
{
    // A projectile may carry both a gun and a rig blast. Each has its own
    // identity and can detonate once, even after the owner drops the weapon.
    private static readonly Dictionary<(EftBulletClass, int), FikaMessage> Flights = new();
    private static readonly Dictionary<string, (Weapon Gun, FikaMessage Launch)> RemoteFlights = new();
    private static readonly Queue<(EftBulletClass? Shot, FikaMessage Launch)> FlightExpiry = new();

    internal static Player? ProjectileOwner(string id) => string.IsNullOrEmpty(id) ? null : Find(id);

    internal static void Launch(EftBulletClass shot, float radius, int source = 0)
    {
        if (!FikaTransport.Ready || shot.Parent != null || shot.Weapon is not Weapon gun || shot.Ammo is not AmmoItemClass ammo ||
            (shot.Player?.iPlayer as Player ?? ProjectileOwner(shot.PlayerProfileID)) is not { } actor || FikaCompatibility.Observed(actor))
            return;
        radius = Math.Max(.5f, radius);
        if (Flights.ContainsKey((shot, source)))
            return;
        var m = Message(FikaEventKind.Launch, actor);
        m.Index = source;
        m.Item = gun.Id;
        m.Round = ammo.StringTemplateId;
        m.Delay = radius;
        m.X = actor.Position.x;
        m.Y = actor.Position.y;
        m.Z = actor.Position.z;
        if (ImpactWeapon(actor, m) != gun || !FikaTransport.Send(m))
            return;
        Flights[(shot, source)] = m;
        TrackFlight(shot, m);
    }

    internal static void EndFlight(EftBulletClass shot)
    {
        if (Flights.Count == 0)
            return;
        // Returning a pooled shot must release all of its armed effects.
        Flights.Remove((shot, 0));
        Flights.Remove((shot, 1));
        Flights.Remove((shot, 2));
    }

    private static void RememberLaunch(Player actor, FikaMessage m)
    {
        if (ImpactWeapon(actor, m) is not { } gun)
            return;
        RemoteFlights[m.Id] = (gun, m);
        TrackFlight(null, m);
    }

    private static void TrackFlight(EftBulletClass? shot, FikaMessage m)
    {
        m.Expires = Time.time + 30;
        FlightExpiry.Enqueue((shot, m));
        ExpireFlights();
    }

    private static void ExpireFlights()
    {
        while (FlightExpiry.Count > 4096 || FlightExpiry.Count > 0 && FlightExpiry.Peek().Launch.Expires <= Time.time)
        {
            var (shot, m) = FlightExpiry.Dequeue();
            if (shot == null)
                RemoteFlights.Remove(m.Id);
            else if (Flights.TryGetValue((shot, m.Index), out var current) && current == m)
                Flights.Remove((shot, m.Index));
        }
    }
    private static void ClearFlights()
    {
        Flights.Clear();
        RemoteFlights.Clear();
        FlightExpiry.Clear();
    }

    private static Weapon? MatchImpact(Player actor, FikaMessage m)
    {
        if (m.Amount <= 0 || !RemoteFlights.TryGetValue(m.Id, out var flight) ||
            !FikaCoopRules.SameLaunch(flight.Launch, m, Time.time) || !ValidImpact(actor, m))
            return null;
        return flight.Gun;
    }

    internal static void Impact(EftBulletClass shot, Player actor, Weapon gun, AmmoItemClass ammo, Vector3 point, Vector3 normal,
        bool forward, float strength, float radius, int source)
    {
        radius = Math.Max(.5f, radius);
        if (!Flights.Remove((shot, source), out var flight) || flight.Expires <= Time.time)
            return;
        var m = Message(FikaEventKind.Impact, actor);
        m.Id = flight.Id;
        m.Index = source;
        m.Item = gun.Id;
        m.Round = ammo.StringTemplateId;
        m.X = point.x;
        m.Y = point.y;
        m.Z = point.z;
        m.U = normal.x;
        m.V = normal.y;
        m.W = normal.z;
        m.Amount = strength;
        m.Delay = radius;
        m.Flags = (forward ? 1 : 0) | (EyewearDamageSources.GrenadeFactor(gun) == .15f ? 2 :
            EyewearDamageSources.GrenadeFactor(gun) == .7f ? 4 : 0);
        FikaTransport.Send(m);
    }

    private static bool ValidImpact(Player actor, FikaMessage m)
    {
        if (m.From != actor.ProfileId || m.Round.Length != 24 ||
            m.Flags is < 0 or > 5 || m.Amount is < 0 or > 500 || m.Delay is < .5f or > 5 ||
            (actor.Position - m.Position).sqrMagnitude > 4000000 ||
            new Vector3(m.U, m.V, m.W).sqrMagnitude > 1.1f ||
            Singleton<ItemFactoryClass>.Instance?.ItemTemplates.TryGetValue(m.Round, out var template) != true ||
            template is not AmmoTemplate round || m.Amount > Math.Max(1, round.Damage * 2))
            return false;
        return true;
    }
    private static Weapon? ImpactWeapon(Player actor, FikaMessage m)
    {
        if (!ValidImpact(actor, m) || actor.InventoryController?.Inventory?.Equipment is not { } gear)
            return null;
        foreach (var slot in gear.Slots)
        {
            if (slot.ContainedItem is not Weapon gun || gun.Id != m.Item)
                continue;
            if (m.Index == 1)
                return m.Delay == .5f && Worn(actor, EquipmentSlot.TacticalVest)?.RuntimeKey == "TR21-2" ? gun : null;
            if (m.Index == 2)
                return m.Delay == 1.5f && Worn(actor, EquipmentSlot.Eyewear)?.RuntimeKey == "EW027" ? gun : null;
            if (m.Index != 0)
                return null;
            if (!RarityResolver.TryGetDefinition(gun, out var d))
                return null;
            if (d.CustomEffect is { ExplosionDamageFactor: > 0 } custom && m.Delay == Math.Max(.5f, custom.ExplosionRadius))
                return gun;
            if (d.EffectKind == "ordinary" && (d.PayoffIndex == 14 || d.SecondaryPayoffIndex == 14) &&
                m.Delay is >= 1.5f and <= 2.3f)
                return gun;
            return m.Delay == (d.SpecialId switch
            {
                "kabans_kabab" or "wave015_five_chamber_forecast" => 1.5f,
                "fifth_amendment" or "ak102_tenth_explosion" => 2f,
                "wave015_out_with_a_bang" or "wave015_fast_three" => 1.25f,
                _ => 0f
            }) ? gun : null;
        }
        return null;
    }

    private static void ReplayImpact(Player actor, FikaMessage m)
    {
        if (MatchImpact(actor, m) is not { } gun || !RemoteFlights.Remove(m.Id) ||
            Singleton<ItemFactoryClass>.Instance.CreateItem(m.Id, m.Round, null) is not AmmoItemClass ammo)
            return;
        var scope = EyewearDamageSources.BeginNative((m.Flags & 2) != 0 ? .15f : (m.Flags & 4) != 0 ? .7f : 1);
        try
        {
            ProjectileImpactExplosion.Emit(ammo, gun, actor.ProfileId, m.Position,
                new Vector3(m.U, m.V, m.W), (m.Flags & 1) != 0, m.Amount, m.Delay);
        }
        finally
        {
            EyewearDamageSources.EndNative(scope);
        }
    }
}
