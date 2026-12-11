using PhysicalBase = BasePhysicalClass;
using Physical = PlayerPhysicalClass;
using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT;
using HarmonyLib;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

// Getters discover equipment while EFT may still be building or disposing a
// player. Apply their native refreshes once the player is ready, outside getters.
internal static class PlayerRefresh
{
    [Flags]
    private enum Work
    {
        None = 0, Weight = 1, Equipment = 2, Firearm = 4
    }
    private sealed class Pending
    {
        internal Work Work;
        internal string Site = "";
        internal int Failures;
        internal float NextAttempt, NextReport;
    }

    private static readonly Dictionary<Player, Pending> Requests = new();
    private static readonly HashSet<Player> Disposed = new();
    private static readonly FieldInfo PhysicalOwner = AccessTools.Field(typeof(Physical), "Player_0");
    private static readonly FieldInfo PhysicalBridge = AccessTools.Field(typeof(PhysicalBase), "IobserverToPlayerBridge_0");
    private static readonly SessionLifetime<GameWorld> Lifetime = new();
    internal static bool Resetting;
    internal static int Generation => Lifetime.Generation;
    internal static int PendingCount => Requests.Count;

    internal static GameWorld? ActiveWorld(GameWorld? world) =>
        Lifetime.Current(world == null ? null : world);

    internal static bool CloseWorld(GameWorld world)
    {
        return Lifetime.Close(world);
    }

    internal static bool IsCurrentSession(GameWorld? world, int generation) => !Resetting &&
        world != null && ReferenceEquals(Singleton<GameWorld>.Instance, world) && Lifetime.IsCurrent(world, generation);

    internal static bool CanObserve([NotNullWhen(true)] Player? player) => !Resetting &&
        ActiveWorld(Singleton<GameWorld>.Instance) != null &&
        player != null && !player.Destroyed && !Disposed.Contains(player) &&
        player.HealthController?.IsAlive == true && player.ActiveHealthController is not null &&
        player.InventoryController?.Inventory?.Equipment is not null &&
        player.MovementContext is not null && player.Physical is not null &&
        (!ActorCapabilities.UsesStamina(player) || player.Physical.Stamina is not null &&
        player.Physical.HandsStamina is not null && player.Physical.Oxygen is not null);

    internal static void Forget(Player player)
    {
        Disposed.Add(player);
        EquipmentPresence.Forget(player);
        Headwear.Forget(player);
        Eyewear.Forget(player);
        Requests.Remove(player);
        BackpackRuntime.ForgetEndpoints(player);
    }

    internal static void Reset()
    {
        Lifetime.Reset();
        Requests.Clear();
        Disposed.Clear();
        NextCheck = 0f;
    }

    internal static void Weight(Player player, string site) => Request(player, Work.Weight, site);
    internal static void Equipment(Player player) => Request(player, Work.Equipment | Work.Weight, "chest-rig equipment");
    internal static void Firearm(Player player, string site) => Request(player, Work.Firearm, site);
    private static void Request(Player player, Work work, string site)
    {
        if (!ActorCapabilities.IsHuman(player))
            work &= ~Work.Weight;
        if (work == Work.None)
            return;
        if (!CanObserve(player))
            return;
        if (!Requests.TryGetValue(player, out var pending))
            Requests[player] = pending = new Pending();
        pending.Work |= work;
        pending.Site = site;
        NextCheck = Math.Min(NextCheck, pending.NextAttempt);
    }

    private static bool Ready(Player player)
    {
        var physical = player.Physical;
        var inventory = player.InventoryController.Inventory;
        // These are native OnWeightUpdated dependencies, not merely IsAlive.
        // Inspect only when work is pending, rather than for every stat getter.
        var bridge = PhysicalBridge.GetValue(physical);
        if (bridge is null || Native.Get(bridge, "Skills") is null ||
            inventory.TotalWeight is null || inventory.TotalWeightEliteSkill is null ||
            physical.Stamina?.TotalCapacity is null || physical.HandsStamina?.TotalCapacity is null ||
            physical.Oxygen?.TotalCapacity is null)
            return false;
        if (physical is Physical full &&
            (!ReferenceEquals(PhysicalOwner.GetValue(full), player) || full.Consumptions is null))
            return false;
        return player.HandsController is not Player.FirearmController || player.ProceduralWeaponAnimation is not null;
    }

    internal static bool IsRegistered(GameWorld world, Player player)
    {
        var id = player.ProfileId;
        if (!string.IsNullOrEmpty(id) && ReferenceEquals(world.GetAlivePlayerByProfileID(id), player))
            return true;
        foreach (var candidate in world.RegisteredPlayers)
            if (ReferenceEquals(candidate, player))
                return true;
        return false;
    }

    private static readonly List<KeyValuePair<Player, Pending>> WorkSnapshot = new();
    private static float NextCheck;
    internal static void Maintain(GameWorld? world)
    {
        if (Resetting || ActiveWorld(world) == null || Requests.Count == 0 || Time.unscaledTime < NextCheck)
            return;
        WorkSnapshot.AddRange(Requests);
        try
        {
            ApplyRequests(world!);
        }
        finally
        {
            WorkSnapshot.Clear();
            NextCheck = float.PositiveInfinity;
            foreach (var pending in Requests.Values)
                NextCheck = Math.Min(NextCheck, pending.NextAttempt);
        }
    }

    private static void ApplyRequests(GameWorld world)
    {
        foreach (var pair in WorkSnapshot)
        {
            var player = pair.Key;
            var pending = pair.Value;
            if (!CanObserve(player) || !IsRegistered(world, player))

            {
                Requests.Remove(player);
                continue;
            }
            if (Time.unscaledTime < pending.NextAttempt)
                continue;
            var work = pending.Work;
            try
            {
                if (!Ready(player))
                {
                    pending.NextAttempt = Time.unscaledTime + .25f;
                    continue;
                }
                pending.Work = Work.None;
                if ((work & Work.Equipment) != 0)
                {
                    player.UpdateSpeedLimitByHealth();
                    player.UpdateArmsCondition();
                    player.ProceduralWeaponAnimation?.PhysicalConditionUpdated(EPhysicalCondition.LeftArmDamaged, player.MovementContext.PhysicalCondition);
                    if (player.HandsController is Player.FirearmController firearm)
                    {
                        firearm.RecalculateErgonomic();
                        player.ProceduralWeaponAnimation!.UpdateWeaponVariables();
                        firearm.UpdateHipInaccuracy();
                    }
                }
                if ((work & Work.Weight) != 0)
                    player.Physical.OnWeightUpdated();
                if ((work & Work.Firearm) != 0 && player.HandsController is Player.FirearmController current)
                {
                    EarpieceAimWalkingPatch.Refresh(player);
                    current.SetAnimatorAndProceduralValues();
                    player.ProceduralWeaponAnimation!.UpdateWeaponVariables();
                    current.UpdateHipInaccuracy();
                    WeaponCombatState.Refresh(current);
                }
                if (pending.Failures > 0)
                    Plugin.LogSource?.LogInfo("EFB deferred player refresh recovered after " + pending.Failures + " failure(s).");
                pending.Failures = 0;
                pending.NextAttempt = 0f;
                if (pending.Work == Work.None)
                    Requests.Remove(player);
            }
            catch (Exception error)
            {
                // A third-party patch can still fail with otherwise valid native
                // state. Preserve the request and back off; never throw/log at 20 Hz.
                pending.Work |= work;
                pending.Failures++;
                pending.NextAttempt = Time.unscaledTime + Math.Min(30f, 5f * pending.Failures);
                if (pending.Failures == 1 || Time.unscaledTime >= pending.NextReport)
                {
                    pending.NextReport = Time.unscaledTime + 30f;
                    Plugin.LogSource?.LogWarning($"EFB deferred {pending.Site} refresh failed; {Describe(player)}. Retrying with backoff. {error}");
                }
            }
        }
    }

    private static string Describe(Player player)
    {
        try
        {
            var rig = ChestRigRuntime.Worn(player)?.StringTemplateId ?? "none";
            return $"player={(player.IsYourPlayer ? "local" : player.IsAI ? "AI" : "other")}, rig={rig}";
        }
        catch
        {
            return "player state became unavailable while reporting the failure";
        }
    }
}

[HarmonyPatch(typeof(Player), nameof(Player.Dispose))]
internal static class LegendaryPlayerDisposalPatch
{
    private static void Prefix(Player __instance) => PlayerRefresh.Forget(__instance);
}
