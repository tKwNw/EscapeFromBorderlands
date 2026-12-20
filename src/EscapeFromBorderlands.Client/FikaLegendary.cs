using EFT;
using EFT.Ballistics;
using EFT.InventoryLogic;

namespace EscapeFromBorderlands.Client;

internal static partial class FikaSync
{
    internal const int Forward = 512, Vizier = 1024, Retained = 2048;
    // Extend the matched native hit only. Never send a second damage request.
    private static void Capture(Player owner, Player victim, DamageInfoStruct hit, FikaMessage m)
    {
        var factor = EyewearDamageSources.OutgoingForDamage(in hit);
        if (factor == .15f)
            m.Flags |= Retained;
        else if (factor == .7f)
            m.Flags |= Vizier;
        if (hit.DamageType != EDamageType.Bullet || hit.Weapon is not Weapon gun)
            return;
        if (hit.IsForwardHit && (hit.BlockedBy.HasValue || hit.DeflectedBy.HasValue))
            m.Flags |= Forward;
        if (hit.HeavyBleedingDelta == 1f && LegendaryRuntime.TakeNetworkBleed(gun, hit.FireIndex, victim.ProfileId))
            m.Flags |= ForceBleed;
        if (ChestRigRuntime.Is(owner, "AR11-2") && ChestRigCombat.BlindedBy(victim, owner))
            m.Flags |= Discipline;
        if (Eyewear.Get(owner) is { Key: "EW028", Active: true } recorder && recorder.AttackerId == victim.ProfileId)
            m.Flags |= Recorder;
    }

    internal static void RestoreEffects(Player shooter, Player victim, FikaMessage m, ref DamageInfoStruct hit)
    {
        if (!FikaTransport.Ready || !FikaCompatibility.Observed(shooter) || FikaCompatibility.Observed(victim) ||
            m.From != shooter.ProfileId || m.To != victim.ProfileId || hit.Weapon is not { } item || item.Id != m.Item)
            return;
        bool flesh = !hit.BlockedBy.HasValue && !hit.DeflectedBy.HasValue && (m.Flags & 2) == 0 && hit.Damage > 0;
        if (hit.DamageType == EDamageType.Melee)
        {
            if (flesh && RarityResolver.TryGetDefinition(item, out var knife) &&
                knife.SpecialId is "melee_shark_bite" or "melee_borrowed_pulse" && AdvancedMeleeRuntime.Bleeding(victim))
            {
                m.Flags |= WasBleeding;
                if (knife.SpecialId == "melee_shark_bite" && knife.MeleeEffect is { } effect)
                    hit.Damage *= effect.BleedingTargetDamageMultiplier;
            }
            return;
        }
        if (hit.DamageType != EDamageType.Bullet || item is not Weapon)
            return;
        if (flesh && (m.Flags & ForceBleed) != 0 && !hit.BleedBlock && RarityResolver.TryGetDefinition(item, out var gun) &&
            gun.SpecialId is "budget_king" or "wave015_hard_stop" or "wave015_third_reading" or "wave015_nine_count")
            hit.HeavyBleedingDelta = 1f;
        if ((m.Flags & Discipline) != 0 && Worn(shooter, EquipmentSlot.TacticalVest)?.RuntimeKey == "AR11-2")
            hit.Damage *= 1.5f;
        if ((m.Flags & Recorder) != 0 && Worn(shooter, EquipmentSlot.Eyewear)?.RuntimeKey == "EW028")
            hit.Damage *= 1.25f;
        Stop(victim, m, ref hit);
        if (Headwear.Is(victim, "HW019-1"))
            Headwear.BulletImpact(victim, hit, ShotIdStruct.EMPTY_SHOT_ID);
    }

    private static void ConfirmBleeding(Player actor, Player victim, FikaMessage receipt)
    {
        if ((receipt.Flags & WasBleeding) != 0 && MeleeRuntime.Held(actor) is { } held &&
            held.Item.Id == receipt.Item && held.Roll.Definition.SpecialId is "melee_borrowed_pulse" or "melee_shark_bite")
            held.Advanced.BleedingBeforeHit[victim.ProfileId] = true;
    }
}
