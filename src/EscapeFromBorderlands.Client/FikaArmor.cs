using System;
using System.Collections.Generic;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class Headwear
{
    internal static bool NetworkMap => MapCondition;
    internal static Dictionary<Player, State>.ValueCollection NetworkHats => Worn.Values;
}
internal static partial class BodyArmor
{
    internal static Dictionary<Player, State>.ValueCollection NetworkVests => Worn.Values;
    internal static float ShieldLimit(ArmorEffect effect) => effect switch
    {
        ArmorEffect.CocoonProtocol => 80,
        ArmorEffect.BlueSanctuary => 100,
        ArmorEffect.RedRibbon => 40,
        ArmorEffect.SkinofYourTeeth => 45,
        ArmorEffect.ClosingTime => 60,
        ArmorEffect.GravityWell => 0,
        _ => InitialShield(effect)
    };

}

internal static partial class FikaSync
{
    // Send only conditional armor inputs. Roll coefficients always come from the actual item.
    private static readonly Dictionary<string, FikaMessage> ArmorStates = new();
    private static readonly Dictionary<string, (int Flags, float Amount, float Next)> Published = new();
    private const int Visor = 1, Still = 2, Healthy = 4, Charged = 8, Vest = 16;
    private static void PublishArmor()
    {
        foreach (var s in Headwear.NetworkHats)
        {
            if (s.Key is not ("HW071-1" or "HW092-2" or "HW095-3" or "HW090-2"))
                continue;
            Publish(s.Player, s.Hat, (s.Visor ? Visor : 0) | (s.Still && s.Player.HandsController?.IsAiming != true ? Still : 0) |
                (s.Green ? Healthy : 0) | (s.Charges > 0 ? Charged : 0), 0);
        }
        foreach (var s in BodyArmor.NetworkVests)
        {
            if (s.SignatureEnabled && BodyArmor.ShieldLimit(s.Effect) > 0)
                Publish(s.Player, s.Item, Vest, 0);
        }
        static void Publish(Player actor, Item item, int flags, float amount)
        {
            if (actor == null || FikaCompatibility.Observed(actor) || actor.HealthController?.IsAlive != true)
                return;
            if (Published.TryGetValue(item.Id, out var old) && old.Flags == flags &&
                Math.Abs(old.Amount - amount) < .01f && old.Next > Time.time)
                return;
            var m = Message(FikaEventKind.ArmorState, actor);
            m.Item = item.Id;
            m.Flags = flags;
            m.Amount = amount;
            if (flags == Vest)
                m.Index = 1; // wearer accepts measured wear with matched shots
            if (FikaTransport.Send(m))
                Published[item.Id] = (flags, amount, Time.time + 2);
        }
    }

    private static bool ValidArmor(Player actor, FikaMessage m)
    {
        var vest = m.Flags == Vest;
        var slot = vest ? EquipmentSlot.ArmorVest : EquipmentSlot.Headwear;
        return m.Flags >= 0 && m.Flags <= Vest && m.Amount <= 150 &&
            actor.InventoryController?.Inventory?.Equipment?.GetSlot(slot)?.ContainedItem is { } item && item.Id == m.Item &&
            RarityResolver.TryGetDefinition(item, out var d) && (vest ?
                d.BodyArmorEffect is { } effect && BodyArmor.ShieldLimit((ArmorEffect)effect.Code) > 0 && m.Index == 1 && m.Amount == 0 :
                d.RuntimeKey is "HW071-1" or "HW092-2" or "HW095-3" or "HW090-2");
    }

    private static FikaMessage? Snapshot(Item item) =>
        ArmorStates.TryGetValue(item.Id, out var m) && m.Expires > Time.time && Find(m.From) is { } actor &&
        FikaCompatibility.Observed(actor) && ValidArmor(actor, m) ? m : null;

    private static RarityResolver.ShotRoll? ReplicaHat(ArmorComponent armor, out Item? hat, out bool regular)
    {
        var item = armor.Item;
        hat = RarityResolver.TryGetDefinition(item, out var own) && own.IsHeadwear ? item : item.CurrentAddress?.Container.ParentItem;
        regular = false;
        if (hat == null || !RarityResolver.TryGetDefinition(hat, out var d) || !d.IsHeadwear || d.IsMysteryFleaOffer)
            return null;
        regular = item == hat || item.CurrentAddress is GClass3391 address &&
            address.Slot.ID.StartsWith("Helmet_", StringComparison.OrdinalIgnoreCase);
        if (!regular && Native.Component<FaceShieldComponent>(item) == null)
            return null;
        return RarityResolver.Resolve(hat);
    }

    internal static float RemoteRicochet(ArmorComponent armor)
    {
        if (!FikaTransport.Ready || ReplicaHat(armor, out var hat, out var regular) is not { } roll || !regular)
            return 1;
        var still = roll.Definition.RuntimeKey == "HW092-2" && ((Snapshot(hat!)?.Flags ?? 0) & Still) != 0;
        return (1 + roll.Headwear.Ricochet) * (still ? 1.5f : 1);
    }

    internal static float RemoteWear(ArmorComponent armor, Player actor)
    {
        if (!FikaTransport.Ready || !FikaCompatibility.Observed(actor) ||
            actor.InventoryController?.Inventory?.Equipment is not { } gear)
            return 1;
        if (gear.GetSlot(EquipmentSlot.ArmorVest)?.ContainedItem is { } vest &&
            (armor.Item == vest || armor.Item.CurrentAddress?.Container.ParentItem == vest) &&
            RarityResolver.TryGetDefinition(vest, out var def) && def.BodyArmorEffect != null &&
            RarityResolver.Resolve(vest) is { } roll)
            return 1 - roll.BodyArmor.Wear;
        if (ReplicaHat(armor, out var hat, out var regular) is not { } hatRoll ||
            gear.GetSlot(EquipmentSlot.Headwear)?.ContainedItem != hat)
            return 1;
        var flags = Snapshot(hat!)?.Flags ?? 0;
        var factor = regular ? 1 - hatRoll.Headwear.Durability : 1;
        if (hatRoll.Definition.RuntimeKey == "HW071-1" && (flags & Visor) != 0)
            factor *= .25f;
        if (regular && hatRoll.Definition.RuntimeKey == "HW095-3" && (flags & Healthy) != 0)
            factor *= .55f;
        return factor;
    }

    internal static float ChargedWear(ArmorComponent armor, in DamageInfoStruct hit)
    {
        if (!FikaTransport.Ready || hit.BlockedBy != armor.Item.Id && hit.DeflectedBy != armor.Item.Id ||
            ReplicaHat(armor, out var hat, out var regular)?.Definition.RuntimeKey != "HW090-2" || !regular ||
            Snapshot(hat!) is not { } state || (state.Flags & Charged) == 0)
            return 1;
        state.Flags &= ~Charged;
        return .5f;
    }

    internal static bool OwnerResolves(Item vest, Player actor) =>
        Snapshot(vest) is { Flags: Vest, Index: 1 } m && m.From == actor.ProfileId;

    // Only the active wearer knows how much of this matched impact the shield actually absorbed.
    // Apply a loss against current durability so simultaneous shooters cannot overwrite each other.
    internal static void SettleWear(Player victim, FikaMessage header, float incoming, float shieldBefore)
    {
        if (!FikaTransport.Ready || header.Losses is not { } losses || header.To != victim.ProfileId ||
            FikaCompatibility.Observed(victim) || BodyArmor.Get(victim) is not { SignatureEnabled: true } s ||
            BodyArmor.ShieldLimit(s.Effect) <= 0 || header.VestId != s.Item.Id)
            return;
        header.Losses = null;
        var absorbed = Math.Max(0, shieldBefore - s.Shield);
        foreach (var plate in s.Sections)
        {
            if (!losses.TryGetValue(plate.Item.Id, out var loss))
                continue;
            var before = plate.Repairable.Durability;
            var after = FikaCoopRules.Remaining(before, loss, incoming, absorbed);
            if (after < before)
            {
                plate.Repairable.Durability = after;
                plate.Buff?.TryDisableComponent(after);
                plate.Item.RaiseRefreshEvent(false, false);
            }
            victim.OnArmorPointsChanged(plate, false);
        }
    }

    private static void Stop(Player victim, FikaMessage m, ref DamageInfoStruct hit)
    {
        if (!hit.BlockedBy.HasValue && !hit.DeflectedBy.HasValue)
            return;
        var hat = Headwear.Get(victim);
        var rig = ChestRigRuntime.Get(victim);
        if (hat != null)
            foreach (var item in hat.Hat.GetAllItems())
            {
                if (hit.BlockedBy != item.Id && hit.DeflectedBy != item.Id || !Headwear.Section(hat, item, true) ||
                    Native.Component<ArmorComponent>(item) is not { } section)
                    continue;
                var forward = hit.IsForwardHit;
                hit.IsForwardHit = (m.Flags & Forward) != 0;
                if (hat.Key == "HW090-2")
                    Headwear.Wear(hat, section, hit);
                Headwear.Stopped(hat, section, ref hit);
                hit.IsForwardHit = forward;
                return;
            }
        if (rig != null)
            foreach (var item in rig.Rig.GetAllItems())
                if ((hit.BlockedBy == item.Id || hit.DeflectedBy == item.Id) && Native.Component<ArmorComponent>(item) is { } section)
                {
                    ChestRigArmorStopPatch.Replay(section, ref hit);
                    return;
                }
    }
}
