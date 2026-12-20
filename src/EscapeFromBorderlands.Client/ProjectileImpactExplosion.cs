using System;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.RocketLauncher;
using EFT.RocketLauncher.Explosion;
using EFT.InventoryLogic;
using Systems.Effects;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static class ProjectileImpactExplosion
{
    internal static void Trigger(Shot shot, float damageFactor, float radius, int source = 0)
    {
        var world = Singleton<GameWorld>.Instance;
        if (world?.SharedBallisticsCalculator is null || shot.Ammo is not Ammo ammo)
        {
            return;
        }

        // Start just outside the impacted surface so a wall or armor collider
        // does not occlude an explosion created inside its own hit surface.
        var position = shot.HitPoint + shot.HitNormal.normalized * .02f;
        var profileId = shot.Player?.iPlayer.ProfileId ?? shot.PlayerProfileID;
        var strength = shot.Damage * damageFactor;
        if (FikaTransport.Ready && (shot.Player?.iPlayer as Player ?? FikaSync.ProjectileOwner(profileId)) is { } actor && shot.Weapon is Weapon gun)
        {
            if (FikaCompatibility.Observed(actor))
                return;
            FikaSync.Impact(shot, actor, gun, ammo, position, shot.HitNormal, shot.IsForwardHit, strength, radius, source);
        }
        Emit(ammo, shot.Weapon, profileId, position, shot.HitNormal, shot.IsForwardHit, strength, radius);
    }

    internal static void Emit(Ammo ammo, Item weapon, string profileId, Vector3 position, Vector3 normal,
        bool forward, float strength, float radius)
    {
        var world = Singleton<GameWorld>.Instance;
        if (world?.SharedBallisticsCalculator is null)
            return;
        var payload = new LegendaryExplosivePayload(ammo, strength, radius);
        try
        {
            if (Singleton<Effects>.Instantiated)
            {
                try
                {
                    LegendaryExplosionFx.Impact(Singleton<Effects>.Instance, position, normal, payload.MaxExplosionDistance, forward ? 1 : 0);
                }
                catch (Exception visualError)
                {
                    Plugin.LogSource.LogWarning("Impact explosion visual failed: " + visualError.Message);
                }
            }
            if (Singleton<GlobalEventDispatcher>.Instantiated)
            {
                Grenade.Explosion(
                    null,
                    payload,
                    position,
                    profileId,
                    world.SharedBallisticsCalculator,
                    weapon,
                    Vector3.zero);
            }
            else
            {
                ExplosionSharedMethods.Explosion(
                    payload,
                    position,
                    profileId,
                    world.SharedBallisticsCalculator,
                    weapon,
                    () => Grenade.GetDamageInfo(weapon, profileId, position, false),
                    0f,
                    0f,
                    null,
                    false);
            }
        }
        catch (Exception exception)
        {
            Plugin.LogSource.LogWarning($"Legendary impact explosion failed safely: {exception.Message}");
        }
    }
}

internal sealed class LegendaryExplosivePayload : IExplosiveItem
{
    private readonly Ammo _ammo;
    public LegendaryExplosivePayload(Ammo ammo, float strength, float radius)
    {
        _ammo = ammo;
        GetStrength = Math.Max(1f, strength);
        MaxExplosionDistance = Math.Max(0.5f, radius);
        MinExplosionDistance = Math.Min(0.5f, MaxExplosionDistance * 0.25f);
        ArmorDistanceDistanceDamage = new Vector3(MinExplosionDistance, MaxExplosionDistance, GetStrength * 0.5f);
    }

    public Vector3 Blindness => Vector3.zero;
    public Vector3 Contusion => Vector3.zero;
    public Vector3 ArmorDistanceDistanceDamage
    {
        get;
    }
    public float MinExplosionDistance
    {
        get;
    }
    public float MaxExplosionDistance
    {
        get;
    }
    public int FragmentsCount => 0;
    public float GetStrength
    {
        get;
    }
    public bool IsDummy => false;
    public Ammo CreateFragment() => _ammo;
}
