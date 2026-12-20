using System;
using System.Collections.Generic;
using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class FikaSync
{
    private static readonly Dictionary<string, float> Limits = new();
    private static bool Allow(string key, float seconds)
    {
        if (Limits.TryGetValue(key, out var until) && Time.time < until)
            return false;
        Limits[key] = Time.time + seconds;
        return true;
    }

    private static VariantDefinition? Worn(Player actor, EquipmentSlot slot) =>
        actor.InventoryController?.Inventory?.Equipment?.GetSlot(slot)?.ContainedItem is { } item &&
        RarityResolver.TryGetDefinition(item, out var d) ? d : null;

    internal static void Reflect(Player source, Player target, float amount)
    {
        if (!FikaTransport.Ready)
            return;
        var m = Message(FikaEventKind.Reflect, source);
        m.To = target.ProfileId;
        m.Amount = amount;
        FikaTransport.Send(m);
    }

    internal static void Flash(Player source, Player target, Vector3 point, float strength, bool head)
    {
        if (!FikaTransport.Ready || !FikaCompatibility.Observed(target))
            return;
        var m = Message(FikaEventKind.Flash, source);
        m.To = target.ProfileId;
        m.Amount = strength;
        m.Flags = head ? 1 : 0;
        m.X = point.x;
        m.Y = point.y;
        m.Z = point.z;
        FikaTransport.Send(m);
    }

    private static bool AllowedEffect(Player actor, FikaMessage m)
    {
        if (Find(m.To) is not { } target || target == actor || m.Amount <= 0)
            return false;
        if (m.Kind == FikaEventKind.Flash)
        {
            if (m.Amount > 1)
                return false;
            var key = Worn(actor, m.Flags == 1 ? EquipmentSlot.Headwear : EquipmentSlot.Eyewear)?.RuntimeKey;
            var range = key switch
            {
                "HW049-1" => 15,
                "EW037" => 8,
                "EW023" => 4,
                _ => 0
            };
            return range > 0 && (target.Position - m.Position).sqrMagnitude <= (range + 3) * (range + 3) &&
                (key == "EW023" || (actor.Position - m.Position).sqrMagnitude < 25) &&
                Allow("flash/" + m.From + "/" + m.To, 1);
        }
        if (!AdvancedMeleeRuntime.Enemy(actor, target) || Worn(actor, EquipmentSlot.ArmorVest)?.BodyArmorEffect is not { } armor)
            return false;
        var distance = (actor.Position - target.Position).magnitude;
        return m.Amount <= ((ArmorEffect)armor.Code switch
        {
            ArmorEffect.Coalheart => 25,
            ArmorEffect.Nightglass when distance > 45 => 30,
            ArmorEffect.MirrorMirror => 30,
            ArmorEffect.NoU => 60,
            ArmorEffect.TagillasBane when distance < 8 => 60,
            ArmorEffect.BrambleCoat when distance < 18 => 12,
            ArmorEffect.CeramicVengeance when distance < 9 => 35,
            ArmorEffect.ThunderclapVest when distance < 7 => 20,
            _ => 0
        });
    }

    private static void ApplyEffect(Player source, Player target, FikaMessage m)
    {
        if (target.ActiveHealthController is not { IsAlive: true } health || (!FikaTransport.Host && !AllowedEffect(source, m)))
            return;
        if (m.Kind == FikaEventKind.Reflect)
        {
            BodyArmor.NetworkRetaliate(source, target, m.Amount);
            if ((ArmorEffect?)Worn(source, EquipmentSlot.ArmorVest)?.BodyArmorEffect?.Code == ArmorEffect.BrambleCoat)
                BodyArmor.NetworkSlow(target);
            return;
        }
        if (m.Kind != FikaEventKind.Flash || source.ProfileId == target.ProfileId || Headwear.FlashImmune(target))
            return;
        // One local human recipient, never once per bot on a host.
        if (target.IsYourPlayer)
            LegendaryExplosionFx.FlashCue(m.Position);
        health.DoStun(5, m.Amount);
        health.DoBurnEyes(m.Position, m.Amount, m.Amount, 5);
        if (target.AIData?.BotOwner is { BotState: EBotState.Active } bot)
            bot.FlashGrenade.AddBlindEffect(GrenadeFlashWork.BotBlindSeconds(5f, m.Amount), m.Position);
    }

    // The active victim alone may apply secondary damage and status effects.
    internal static void MeleeImpact(Player target, EBodyPart part, DamageInfoStruct hit, float actual, bool alive)
    {
        if (!alive || actual <= 0 || hit.DamageType != EDamageType.Melee || hit.Weapon == null ||
            hit.BlockedBy.HasValue || hit.DeflectedBy.HasValue || FikaCompatibility.Header(target) is not { } m ||
            m.Item != hit.Weapon.Id || target.ActiveHealthController is not { IsAlive: true } health ||
            RarityResolver.Resolve(hit.Weapon)?.Definition.MeleeEffect is not { } effect)
            return;
        if ((m.Flags & 8) != 0 && effect.HeavyBleedOnStab)
            health.DoBleed(true, part);
        if (effect.FractureOnLegHit && part is EBodyPart.LeftLeg or EBodyPart.RightLeg)
            health.DoFracture(part);
        if ((m.Flags & 16) == 0 || part != EBodyPart.Chest || effect.ChestSlashStomachDamage <= 0)
            return;
        hit.Weapon = null;
        hit.Damage = effect.ChestSlashStomachDamage;
        hit.BleedBlock = true;
        health.ApplyDamage(EBodyPart.Stomach, hit.Damage, hit);
    }
}
