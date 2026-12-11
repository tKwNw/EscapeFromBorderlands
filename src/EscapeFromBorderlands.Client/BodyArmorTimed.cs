using EFT.Ballistics;
using System;
using EFT;
using EscapeFromBorderlands.Shared;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class BodyArmor
{
    private static bool NeedsSampling(State s) => s.SignatureEnabled && (s.Data.Timed || s.Effect is ArmorEffect.PressPass or ArmorEffect.RagnorokCalls);
    private static float InitialShield(ArmorEffect effect) => effect switch
    {
        ArmorEffect.HexBattery => 75,
        ArmorEffect.SecondSkin or ArmorEffect.SiegeBattery => 100,
        ArmorEffect.BlackCurrent or ArmorEffect.StormCell => 50,
        ArmorEffect.Sunshield => 30,
        ArmorEffect.BlackDiamond or ArmorEffect.GravityWell => 60,
        _ => 0
    };
    private static void Activate(State s)
    {
        if (!s.Human || !s.Ready || s.Player.HandsController is not { } hands || hands.IsInInteractionStrictCheck() || hands.InCanNotBeInterruptedOperation() ||
            s.Player.InventoryController.IsChangingWeapon || s.Player.IsInBufferZone && !s.Player.CanManipulateWithHandsInBufferZone)
            return;
        if (s.Effect == ArmorEffect.WalkingSiege && s.Player.IsInPronePose)
            return;
        s.Buff(s.Data.Duration, s.Data.Cooldown);
        s.LastTick = Time.time;
        s.ActivationItem = hands.Item;
        if (s.Effect is ArmorEffect.WalkingSiege or ArmorEffect.ZhonyasBodyarmor)
            s.Player.MovementContext.EnableSprint(false);
        if (s.Effect is ArmorEffect.CocoonProtocol or ArmorEffect.ZhonyasBodyarmor && hands is Player.FirearmController firearm)
            firearm.SetTriggerPressed(false);
        switch (s.Effect)
        {
            case ArmorEffect.CocoonProtocol:
                s.Shield = 80;
                s.ShieldUntil = s.Until;
                break;
            case ArmorEffect.BlueSanctuary:
                s.Shield = 100;
                s.ShieldUntil = s.Until;
                ClearWounds(s, false);
                break;
            case ArmorEffect.HardResetPlate:
                ClearWounds(s, true);
                break;
        }
        Notice(s, "Activated");
    }
    private static void Sample(State s, float now)
    {
        var previousTick = s.LastTick;
        var dt = Math.Min(.25f, Math.Max(0, now - previousTick));
        s.LastTick = now;
        var activeDt = Math.Max(0, Math.Min(now, s.Until) - previousTick);
        var p = s.Player;
        if (s.Effect == ArmorEffect.CocoonProtocol && s.Active && p.HandsController?.Item != s.ActivationItem && IsWeapon(p.HandsController?.Item))

        {
            s.Until = 0;
            s.Shield = 0;
            activeDt = 0;
        }
        if (s.Human && s.Data.Movement)
        {
            var wasSprint = s.Sprint;
            var wasGuard = s.Guard;
            s.Still = p.Velocity.sqrMagnitude < .01f && p.InputDirection.sqrMagnitude < .001f;
            s.Sprint = p.MovementContext.IsSprintEnabled && !s.Still;
            s.Walking = Walking(p);
            s.Prone = p.IsInPronePose;
            s.Crouched = !s.Prone && AdvancedMeleeRuntime.Crouched(p);
            s.Forward = s.Walking && p.IsForwardInputDirection && Math.Abs(p.InputDirection.x) < .1f;
            if (!s.Still)
                s.Rest = now;
            if (!s.Sprint)
            {
                if (wasSprint && now - s.Run >= 2 && s.Effect == ArmorEffect.CoyoteEngine && s.Ready)
                    s.Buff(3, 10);
                s.Run = now;
            }
            if (s.Effect == ArmorEffect.TerminalMomentum && s.Sprint && now - s.Run >= 4 && s.Ready)
            {
                s.Window = now + 3;
                s.Prepared = true;
            }
            if (s.Effect == ArmorEffect.GuardShift)
            {
                if (!s.Still || p.HandsController?.IsAiming != true)
                    s.Aim = now;
                s.Guard = s.Ready && s.Still && p.HandsController?.IsAiming == true && now - s.Aim >= 3;
                if (wasGuard && p.HandsController?.IsAiming != true)
                    s.Buff(4, 20);
            }
            if (s.Effect == ArmorEffect.RedoubtPrime)
            {
                s.Guard = s.Still && now - s.Rest >= 5;
                if (wasGuard && !s.Still)
                    s.SlowUntil = now + 5;
            }
            if (s.Effect == ArmorEffect.ReadyForAnything)
                s.Prepared = s.Ready && s.Still && now - s.Rest >= 5;
        }
        if (s.WasActive && !s.Active)
        {
            s.WasActive = false;
            if (s.Effect == ArmorEffect.Breachheart)
            {
                s.PenaltyUntil = now + 5;
                RememberPenalty(s);
            }
            if (s.Effect is ArmorEffect.LeadFurnace or ArmorEffect.BlackLedger)
                s.Stacks = 0;
            Changed(s);
        }
        if (s.ShieldUntil > 0 && now >= s.ShieldUntil)
        {
            s.ShieldUntil = 0;
            s.Shield = 0;
        }
        var quiet = now - s.Quiet;
        switch (s.Effect)
        {
            case ArmorEffect.HoneycombHeart when quiet >= 12 && s.Charges < 3:
                s.Charges++;
                s.Quiet = now;
                break;
            case ArmorEffect.HexBattery when quiet >= 15:
                s.Shield = Math.Min(75, s.Shield + 5 * dt);
                break;
            case ArmorEffect.Checksum when quiet >= 20 && s.Ready && !s.Prepared:
                s.Snapshot = TorsoHealth(p);
                s.Prepared = true;
                break;
            case ArmorEffect.WildGrowth when now - s.LastDamage >= 10 && !Bleeding(s):
                Heal(s, 3 * dt);
                break;
            case ArmorEffect.RootSystem when s.Still && s.Prone && now - Math.Max(s.Rest, Math.Max(s.Quiet, s.LastShot)) >= 4 && now >= s.NextPulse:
                Heal(s, 4);
                Stamina(s, .05f, 0);
                s.NextPulse = now + 4;
                break;
            case ArmorEffect.MuseumPiece or ArmorEffect.BudgetMiracle when quiet >= 10 && s.Ready:
                s.Prepared = true;
                break;
            case ArmorEffect.SpareHeartbeat when Health(s) < .4f:
                var hp = p.ActiveHealthController.GetBodyPartHealth(EBodyPart.Common, false);
                Heal(s, Math.Min(5 * dt, hp.Maximum * .4f - hp.Current));
                Painkiller(s, 1.2f);
                break;
            case ArmorEffect.SecondSkin when quiet >= 12:
                s.Shield = Math.Min(100, s.Shield + 10 * dt);
                break;
            case ArmorEffect.CocoonProtocol when activeDt > 0:
                Heal(s, 4 * activeDt);
                break;
            case ArmorEffect.PressPass:
                var safe = !IsWeapon(p.HandsController?.Item);
                if (s.Prepared && !safe)
                    s.Buff(2);
                s.Prepared = safe;
                break;
            case ArmorEffect.BlackCurrent when !s.Sprint && quiet >= 5:
                s.Shield = Math.Min(50, s.Shield + 10 * dt);
                break;
            case ArmorEffect.PatchworkSaint when now >= s.NextPulse:
                Repair(s, 3);
                Heal(s, 6);
                s.NextPulse = now + 10;
                break;
            case ArmorEffect.Sunshield when s.Still:
                s.Shield = Math.Min(30, s.Shield + 6 * dt);
                break;
            case ArmorEffect.BloodRunner when s.Sprint:
                Heal(s, 4 * dt);
                break;
            case ArmorEffect.BlackDiamond when quiet >= 8:
                s.Shield = Math.Min(60, s.Shield + 10 * dt);
                break;
            case ArmorEffect.SandcastleSovereign when s.Still && now - s.Rest >= 4:
                Repair(s, 2 * dt);
                break;
            case ArmorEffect.EvergreenOath when quiet >= 12:
                Heal(s, 2 * dt);
                Repair(s, 2 * dt);
                break;
            case ArmorEffect.StormCell when quiet >= 8:
                s.Shield = 50;
                break;
            case ArmorEffect.MidnightRepairman when activeDt > 0:
                Repair(s, 5 * activeDt, true);
                break;
            case ArmorEffect.MarchofIron when s.Forward:
                Stamina(s, .05f * dt, .05f * dt);
                break;
            case ArmorEffect.HardResetPlate when activeDt > 0:
                Heal(s, 6 * activeDt);
                break;
            case ArmorEffect.RagnorokCalls:
                Painkiller(s, 1.2f);
                break;
            case ArmorEffect.GravityWell when s.Shield < 60 && s.Ready:
                s.Shield = 60;
                break;
        }
        if (s.HealingUntil > previousTick && s.Healing > 0)
        {
            var amount = Math.Min(s.Healing, s.HealRate * (Math.Min(now, s.HealingUntil) - previousTick));
            s.Healing -= amount;
            if (s.Effect == ArmorEffect.Checksum)
                HealTorso(s, Math.Min(amount, Math.Max(0, s.Snapshot - TorsoHealth(p))));
            else
                Heal(s, amount);
        }
        if (s.Human)
        {
            var aim = Factor(s, HatStat.Aim);
            if (aim != s.RefreshAim)
            {
                s.RefreshAim = aim;
                Changed(s);
            }
        }
        if (!NeedsSampling(s) && !s.Active && s.HealingUntil <= now && s.ShieldUntil <= now)
            Sampled.Remove(p);
    }
    private static void Recovery(State s, float amount, float duration)

    {
        s.Healing = amount;
        s.HealRate = amount / duration;
        s.HealingUntil = Time.time + duration;
        s.LastTick = Time.time;
        Sampled[s.Player] = s;
    }
}
