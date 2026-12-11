using Magazine = MagazineItemClass;
using System.Collections.Generic;
using System;
using System.Linq;
using System.Threading.Tasks;
using EFT;
using Comfort.Common;
using EFT.InventoryLogic;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static class ChestRigReload
{
    internal static async void SwapHolstered(ChestRigRuntime.State s, Weapon pistol)
    {
        var world = PlayerRefresh.ActiveWorld(Singleton<GameWorld>.Instance);
        var generation = PlayerRefresh.Generation;
        if (!PlayerRefresh.IsCurrentSession(world, generation))
            return;
        if (!ChestRigInventory.BeginSwap(pistol.Id))
            return;
        List<Item>? carried = null;
        List<Magazine>? candidates = null;
        try
        {
            var current = pistol.GetCurrentMagazine();
            if (current?.CurrentAddress is null)
                return;
            carried = WorkList<Item>.Rent();
            carried.AddRange(s.Player.InventoryController.Inventory.Equipment.GetAllItems());
            candidates = WorkList<Magazine>.Rent();
            foreach (var item in carried)
                if (item is Magazine magazine && magazine.Count > current.Count && magazine.CurrentAddress is not null)
                    candidates.Add(magazine);
            if (candidates.Count == 0)
                return;
            var installed = new HashSet<Magazine>();
            var installedIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var weapon in carried.OfType<Weapon>())
            {
                if (weapon.GetCurrentMagazine() is { } active)
                    installedIds.Add(active.Id);
                foreach (var magazine in weapon.GetAllItems().OfType<Magazine>())
                    installed.Add(magazine);
            }

            foreach (var next in candidates.Where(m => !installed.Contains(m) && !installedIds.Contains(m.Id)).OrderByDescending(m => m.Count))
            {
                if (!PlayerRefresh.IsCurrentSession(world, generation) || ChestRigRuntime.Get(s.Player) != s || s.Player.HandsController?.Item?.Id == pistol.Id)
                    return;
                var operation = InteractionsHandlerClass.Swap(current, next.CurrentAddress!, next, current.CurrentAddress!, s.Player.InventoryController, simulate: true);
                if (operation.Failed)
                    continue;
                var result = await s.Player.InventoryController.TryRunNetworkTransaction(operation);
                if (!PlayerRefresh.IsCurrentSession(world, generation) || ChestRigRuntime.Get(s.Player) != s)
                    return;
                if (!result.Failed)
                {
                    s.Cooldown(30f);
                    return;
                }
            }
        }
        catch (Exception e)
        {
            Plugin.LogSource.LogWarning("Clean Hands magazine exchange was rejected: " + e.Message);
        }
        finally
        {
            if (generation == PlayerRefresh.Generation)
                ChestRigInventory.EndSwap(pistol.Id);
            if (candidates is not null)
                WorkList<Magazine>.Return(candidates);
            if (carried is not null)
                WorkList<Item>.Return(carried);
        }
    }
}
