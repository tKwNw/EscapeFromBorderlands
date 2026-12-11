using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class BodyArmor
{
    internal sealed class ShotRecord
    {
        internal State State = null!;
        internal Weapon Weapon = null!;
        internal float Factor = 1;
        internal bool Final, Healed, District;
    }
    private sealed class Volley
    {
        internal ShotRecord Shot = null!;
        internal (Item Weapon, int FireIndex) Key;
        internal int References;
    }
    internal struct ShotScope
    {
        internal ShotRecord? Previous; internal int Generation;
    }
    [ThreadStatic] private static ShotRecord? CurrentCartridge;
    private static readonly Dictionary<EftBulletClass, Volley> Projectiles = new();
    private static readonly Dictionary<(Item Weapon, int FireIndex), Volley> Volleys = new();
    private static readonly Dictionary<Weapon, int> FiredSinceReload = new();
    private static void ResetShots()
    {
        CurrentCartridge = null;
        Projectiles.Clear();
        Volleys.Clear();
        FiredSinceReload.Clear();
    }
    internal static ShotScope Fired(Player? p, Weapon weapon, AmmoItemClass ammo, int? remaining)
    {
        var previous = new ShotScope { Previous = CurrentCartridge, Generation = Generation };
        CurrentCartridge = null;
        if (Get(p) is not { SignatureEnabled: true } s)
            return previous;
        var last = s.LastShot;
        s.LastShot = Time.time;
        if (s.Effect is not (ArmorEffect.DistrictManager or ArmorEffect.RedlineReactor or ArmorEffect.FinalRound))
            return previous;
        var record = new ShotRecord { State = s, Weapon = weapon };
        CurrentCartridge = record;
        if (s.Effect == ArmorEffect.DistrictManager && s.Charges > 0)

        {
            record.District = true;
            record.Factor = 1.33f;
            s.Charges--;
            Changed(s);
        }
        if (s.Effect == ArmorEffect.RedlineReactor)
        {
            s.Counter = weapon.SelectedFireMode == Weapon.EFireMode.fullauto ? Math.Min(10, Time.time - last <= 1 ? s.Counter + 1 : 1) : 0;
            record.Factor = 1 + .03f * s.Counter;
            Changed(s);
        }
        if (s.Effect == ArmorEffect.FinalRound)
        {
            remaining ??= LegendaryRuntime.RemainingAmmo(weapon) + 1;
            var count = FiredSinceReload.GetValueOrDefault(weapon) + 1;
            FiredSinceReload[weapon] = count;
            if (remaining == 1 && count >= 3 && s.Ready)
            {
                record.Factor = 2;
                record.Final = true;
            }
        }
        return previous;
    }
    internal static void EndShot(ShotScope scope)
    {
        if (scope.Generation == Generation)
            CurrentCartridge = scope.Previous;
    }
    internal static bool DistrictShot(State s) => CurrentCartridge is { District: true } record && ReferenceEquals(record.State, s);
    internal static ShotRecord? ShotFor(in DamageInfoStruct hit) => hit.Weapon is { } weapon && hit.DamageType == EDamageType.Bullet
        ? Volleys.GetValueOrDefault((weapon, hit.FireIndex))?.Shot : null;
    internal static void ProjectileCreated(EftBulletClass shot)
    {
        ProjectileReleased(shot);
        var record = shot.Parent is { } parent && Projectiles.TryGetValue(parent, out var inherited) ? inherited.Shot : CurrentCartridge;
        if (record is null || record.Factor == 1 || !ReferenceEquals(shot.Weapon, record.Weapon))
            return;
        var key = (Weapon: (Item)record.Weapon, shot.FireIndex);
        if (!Volleys.TryGetValue(key, out var volley))

        {
            volley = new Volley { Shot = record, Key = key };
            Volleys[key] = volley;
        }
        Projectiles[shot] = volley;
        volley.References++;
    }
    internal static void ProjectileReleased(EftBulletClass shot)
    {
        if (Projectiles.Count == 0 || !Projectiles.Remove(shot, out var volley))
            return;
        if (--volley.References == 0)
            Volleys.Remove(volley.Key);
    }
}
