using EFT.Ballistics;
using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class BodyArmor
{
    internal static bool ChangesFirearm(Player? player) => Get(player)?.Effect is ArmorEffect.DistrictManager or ArmorEffect.WalkingSiege or
        ArmorEffect.AdrenalineJunkie or ArmorEffect.RedoubtPrime or ArmorEffect.Switchplate or ArmorEffect.MarchingFortress or
        ArmorEffect.RedlineReactor or ArmorEffect.CounterweightDrive or ArmorEffect.StormCell or ArmorEffect.LightningReflex or
        ArmorEffect.RagnorokCalls or ArmorEffect.CarbonCrucible;
    internal static float Factor(Player? player, HatStat stat)
    {
        if (stat is not (HatStat.Move or HatStat.Reload or HatStat.Draw or HatStat.Aim or HatStat.Bolt or HatStat.Recoil or HatStat.FireRate or HatStat.Medical or HatStat.Noise or HatStat.Camera))
            return 1;
        return Factor(Get(player), stat);
    }
    internal static float Factor(State? s, HatStat stat)
    {
        if (s is null)
            return 1;
        var active = s.Active;
        var p = s.Player;
        var effect = s.Effect;
        var sprint = p.MovementContext.IsSprintEnabled;
        var value = (effect, stat) switch
        {
            (_, HatStat.Camera) => 1 - s.Roll.BodyArmor.Camera,
            (ArmorEffect.MallCop, HatStat.Move) when active && sprint => 1.25f,
            (ArmorEffect.ClosingTime, HatStat.Move) when active => 1.2f,
            (ArmorEffect.DistrictManager, HatStat.FireRate) when s.Charges > 0 || DistrictShot(s) => 1.33f,
            (ArmorEffect.DistrictManager, HatStat.Recoil) when s.Charges > 0 || DistrictShot(s) => .67f,
            (ArmorEffect.OldHabits, HatStat.Reload) when active => 1.2f,
            (ArmorEffect.OldHabits, HatStat.Bolt) when active => 1.4f,
            (ArmorEffect.GravityWell, HatStat.Move) when active => 1.25f,
            (ArmorEffect.WalkingSiege, HatStat.Move) when active => .7f,
            (ArmorEffect.WalkingSiege, HatStat.Recoil) when active => .4f,
            (ArmorEffect.PorcelainPromise, HatStat.Reload) when Durability(s) < .35f => 1.6f,
            (ArmorEffect.KintsugiEngine, HatStat.Move) => 1 + .08f * s.Seams,
            (ArmorEffect.KintsugiEngine, HatStat.Medical) => 1 + .2f * s.Seams,
            (ArmorEffect.UnderNewManagement, HatStat.Reload) when Pistol(p) => 1.4f,
            (ArmorEffect.UnderNewManagement, HatStat.Draw) when Pistol(p) => 1.6f,
            (ArmorEffect.PaperTiger, HatStat.Move) => 1.15f,
            (ArmorEffect.WhiteScar, HatStat.Move) => 1.1f,
            (ArmorEffect.AdrenalineJunkie, HatStat.Move or HatStat.FireRate) when Health(s) < .4f => 1.3f,
            (ArmorEffect.GuardShift, HatStat.Reload) when active => 1.3f,
            (ArmorEffect.RedoubtPrime, HatStat.Recoil) when s.Guard => .5f,
            (ArmorEffect.RedoubtPrime, HatStat.Move) when Time.time < s.SlowUntil => .7f,
            (ArmorEffect.SiegeBattery, HatStat.Reload) when s.Shield > 0 => 1.25f,
            (ArmorEffect.VanishingPoint, HatStat.Move) when active => 1.35f,
            (ArmorEffect.VanishingPoint, HatStat.Noise) when active && s.Human => 0,
            (ArmorEffect.Switchplate, HatStat.Move) when !p.IsInPronePose && !AdvancedMeleeRuntime.Crouched(p) => 1.2f,
            (ArmorEffect.Switchplate, HatStat.Recoil) when p.IsInPronePose => .5f,
            (ArmorEffect.MarchingFortress, HatStat.Recoil) when Walking(p) => .6f,
            (ArmorEffect.KillSwitch, HatStat.Reload) when active => 1.5f,
            (ArmorEffect.RedlineReactor, HatStat.Recoil) when Time.time - s.LastShot <= 1 => 1 - .03f * s.Counter,
            (ArmorEffect.CounterweightDrive, HatStat.Move) when Heavy(s) => 1.2f,
            (ArmorEffect.CounterweightDrive, HatStat.Recoil) when Heavy(s) => .65f,
            (ArmorEffect.StormCell, HatStat.FireRate) when active => 1.3f,
            (ArmorEffect.LightningReflex, HatStat.Aim) when active => 1.75f,
            (ArmorEffect.LightningReflex, HatStat.Draw) when active => 1.5f,
            (ArmorEffect.WorldbreakerFrame, HatStat.Move) when sprint => .8f,
            (ArmorEffect.RagnorokCalls, HatStat.Recoil) => .67f,
            (ArmorEffect.RagnorokCalls, HatStat.FireRate or HatStat.Reload) => 1.33f,
            (ArmorEffect.BlackLedger, HatStat.Reload or HatStat.Medical) when active => 1 + .1f * s.Stacks,
            (ArmorEffect.CarbonCrucible, HatStat.Recoil) when Durability(s) < .5f => .7f,
            (ArmorEffect.CarbonCrucible, HatStat.FireRate) when Durability(s) < .25f => 1.3f,
            (ArmorEffect.BudgetMiracle, HatStat.Move) when active => 1.3f,
            (ArmorEffect.OvertimeArmor, HatStat.Move) when active => 1.4f,
            _ => 1f
        };
        return value;
    }
    internal static float Slow(Player p) => Slows.TryGetValue(p, out var until) && Time.time < until ? .8f : 1;
    internal static float Draw(Player? p, Weapon weapon) => Get(p) is { Effect: ArmorEffect.UnderNewManagement }
        ? weapon.WeapClass == "pistol" ? 1.6f : 1 : Factor(p, HatStat.Draw);
    private static bool Pistol(Player p) => p.HandsController?.Item is Weapon { WeapClass: "pistol" };
    internal static bool Walking(Player p) => !p.IsInPronePose && p.MovementContext.IsGrounded && !p.MovementContext.IsSprintEnabled && p.Velocity.sqrMagnitude > .01f && p.InputDirection.sqrMagnitude > .001f;
    private static bool Heavy(State s) => s.Player.Physical is { } physical && physical.BaseOverweightLimits.y > 0 &&
        physical.PreviousWeight > .5f * physical.BaseOverweightLimits.y * Carry(s.Player) * BackpackRuntime.CarryFactor(s.Player);
    internal static float Capacity(Player? p, string kind)
    {
        if (!ActorCapabilities.UsesStamina(p) || Get(p) is not { } s)
            return 1;
        if (kind is "legCapacity" or "armCapacity" && s.Effect == ArmorEffect.AtlasFrame)
            return 2;
        if (kind == "sprintCost")
        {
            if (s.Effect == ArmorEffect.CoyoteEngine && Health(s) > .95f || s.Effect == ArmorEffect.AdrenalineJunkie && Health(s) < .4f)
                return 0;
            if (s.Effect == ArmorEffect.BloodRunner)
                return 1.5f;
        }
        if (kind == "aimCost" && s.Effect == ArmorEffect.AdrenalineJunkie && Health(s) < .4f)
            return 0;
        return 1;
    }
    internal static float Carry(Player? p) => Get(p)?.Effect == ArmorEffect.WhiteScar && ActorCapabilities.IsHuman(p) ? 2 : 1;
    internal static bool CannotSprint(Player? p) => Get(p) is { Active: true, Effect: ArmorEffect.WalkingSiege or ArmorEffect.ZhonyasBodyarmor };
    internal static bool CannotAttack(Player? p) => Get(p) is { Active: true, Effect: ArmorEffect.CocoonProtocol or ArmorEffect.ZhonyasBodyarmor };
    internal static IEnumerable<EffectStatusModel.Status> Status(Player? p)
    {
        if (!ActorCapabilities.IsHuman(p) || Get(p) is not { } s)
            yield break;
        var detail = s.Shield > 0 ? $"Shield: {s.Shield:0} HP" : s.Charges > 0 ? $"Charges: {s.Charges}" : s.Stacks > 0 ? $"Stacks: {s.Stacks}" : "";
        if (s.Active || s.Cooldown > Time.time || detail.Length > 0)
            yield return new EffectStatusModel.Status("armor:" + s.Item.Id, s.Roll.Definition.ShortName, s.Active || s.Shield > 0 || s.Charges > 0,
                Math.Max(0, s.Until - Time.time), Math.Max(0, s.Cooldown - Time.time), detail);
    }
}
