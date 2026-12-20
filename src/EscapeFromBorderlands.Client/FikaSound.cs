using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class FikaSync
{
    // Only owner-only conditions need replication. Resolve the rest from the actual observed equipment.
    private static readonly Dictionary<string, FikaMessage> Quiet = new();
    private static bool ValidQuiet(Player actor, FikaMessage m) =>
        actor.InventoryController?.Inventory?.Equipment?.GetSlot(EquipmentSlot.ArmorVest)?.ContainedItem is { } item &&
        item.Id == m.Item && RarityResolver.TryGetDefinition(item, out var d) && d.RuntimeKey == "LA21-3" && m.Flags is 0 or 1;

    private static void SendQuiet()
    {
        if (Singleton<GameWorld>.Instance?.MainPlayer is not { IsYourPlayer: true } p ||
            BodyArmor.Get(p) is not { } s || s.Roll.Definition.RuntimeKey != "LA21-3")
            return;
        if (Quiet.TryGetValue(p.ProfileId, out var last) && last.Item == s.Item.Id && (last.Flags == 1) == s.Active &&
            (!s.Active || last.Expires > Time.time))
            return;
        if (!s.Active && last == null)
            return;
        var m = Message(FikaEventKind.Quiet, p);
        m.Item = s.Item.Id;
        m.Flags = s.Active ? 1 : 0;
        m.Expires = Time.time + 1;
        if (FikaTransport.Send(m))
            Quiet[p.ProfileId] = m;
    }
    private static void ReceiveQuiet(Player actor, FikaMessage m)
    {
        if (!ValidQuiet(actor, m))
            return;
        m.Expires = Time.time + 1.5f;
        Quiet[m.From] = m;
    }

    private static bool Remote(Player? actor) => FikaTransport.Ready && ActorCapabilities.IsHuman(actor) && FikaCompatibility.Observed(actor);
    internal static float Step(Player? actor)
    {
        if (actor == null || !Remote(actor) || actor.InventoryController?.Inventory?.Equipment is not { } gear)
            return 1;
        if (Quiet.TryGetValue(actor.ProfileId, out var m) && m.Flags == 1 && m.Expires > Time.time && ValidQuiet(actor, m))
            return 0;
        var factor = Worn(actor, EquipmentSlot.Headwear)?.RuntimeKey switch
        {
            "HW028-1" => .1f,
            "HW036-2" when gear.GetSlot(EquipmentSlot.FaceCover)?.ContainedItem == null &&
                gear.GetSlot(EquipmentSlot.Eyewear)?.ContainedItem == null => .5f,
            "HW047-3" when Headwear.NetworkMap => .4f,
            "HW079-1" => .5f,
            _ => 1f
        };
        if (Worn(actor, EquipmentSlot.Earpiece)?.RuntimeKey == "EP08-2" && actor.MovementContext != null &&
            AdvancedMeleeRuntime.Crouched(actor) && !actor.MovementContext.IsSprintEnabled)
            factor *= .6f;
        return factor;
    }
    internal static float Movement(Player p, string kind)
    {
        if (!Remote(p) || kind is not ("movement" or "foliage"))
            return 1;
        var factor = 1f;
        if (kind == "movement" && p.HandsController?.Item is { } knife &&
            RarityResolver.TryGetDefinition(knife, out var d) && d.SpecialId == "melee_spy_main")
            factor *= d.MeleeEffect?.NoiseMultiplier ?? 1;
        if (p.InventoryController?.Inventory?.Equipment?.GetSlot(EquipmentSlot.Backpack)?.ContainedItem is not { } bag ||
            !RarityResolver.TryGetDefinition(bag, out var def) || def.EffectKind != "backpack" || RarityResolver.Resolve(bag) is not { } roll)
            return factor;
        factor *= roll.Backpack.MovementNoise;
        if (def.RuntimeKey == "BP10-2" && kind == "foliage")
            factor *= .3f;
        if (def.RuntimeKey == "BP27-2" && p.HandsController?.Item is Weapon { WeapClass: "sniperRifle" })
            factor *= .25f;
        return factor;
    }
}
