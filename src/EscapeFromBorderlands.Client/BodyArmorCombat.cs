using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class BodyArmor
{
    internal sealed class Impact
    {
        internal Player Victim = null!;
        internal State? Defender, Attacker;
        internal ShotRecord? Fired;
        internal IncomingRound? Round;
        internal string Cartridge = "";
        internal bool Covered, Stopped, Shielded, Negated, Honeycomb, Prepared, Mirage, RedRoom, Diamond, Replied, MeleeReserve, Mutual, Blast;
        internal float ExtraDamage;
        internal Impact? Previous;
        internal int Generation;
    }
    [ThreadStatic] internal static Impact? CurrentImpact;
    [ThreadStatic] internal static int DamageDepth;
    private static readonly Dictionary<Player, float> Penalties = new(), Slows = new();
    private static readonly HashSet<string> Deaths = new(StringComparer.Ordinal);
    private static void ResetCombat()
    {
        CurrentImpact = null;
        DamageDepth = 0;
        Penalties.Clear();
        Slows.Clear();
        Deaths.Clear();
    }
    private static void RememberPenalty(State s)

    {
        if (s.PenaltyUntil > Time.time)
            Penalties[s.Player] = Math.Max(Penalties.GetValueOrDefault(s.Player), s.PenaltyUntil);
    }
    internal static bool Direct(in DamageInfoStruct hit) => hit.Weapon is not null && hit.DamageType is EDamageType.Bullet or EDamageType.Melee;
    internal static bool Blast(EDamageType type) => type is EDamageType.Explosion or EDamageType.GrenadeFragment or EDamageType.ThermobaricExplosion;
    internal static bool Enemy(Player victim, in DamageInfoStruct hit) => hit.Player?.iPlayer is Player p && AdvancedMeleeRuntime.Enemy(p, victim);
    private static bool Combat(in DamageInfoStruct hit) => Direct(in hit) || Blast(hit.DamageType);
    internal static Impact? BeginImpact(Player victim, ref DamageInfoStruct hit, string cartridge, bool shield)
    {
        if (SecondaryDamage)
            return null;
        var defender = Get(victim);
        if (defender is { SignatureEnabled: false } && defender.Roll.BodyArmor.Blunt <= 0)
            defender = null;
        var attackerState = hit.Player?.iPlayer is Player source ? Get(source) : null;
        if (attackerState is { SignatureEnabled: false })
            attackerState = null;
        if (Penalties.TryGetValue(victim, out var expired) && expired <= Time.time)
            Penalties.Remove(victim);
        var fired = ShotFor(in hit);
        if (defender is null && attackerState is null && fired is null && !Penalties.ContainsKey(victim))
            return null;
        var context = new Impact { Previous = CurrentImpact, Victim = victim, Generation = Generation, Cartridge = cartridge, Blast = Blast(hit.DamageType), Fired = fired };
        CurrentImpact = context;
        context.Defender = defender;
        if (Enemy(victim, in hit))
        {
            context.Attacker = attackerState;
            if (fired is not null)
            {
                hit.Damage *= fired.Factor;
                hit.ArmorDamage *= fired.Factor;
            }
            if (Direct(in hit) && context.Attacker is { } attacker)
            {
                var original = hit.Damage;
                hit.Damage = Outgoing(attacker, victim, in hit, context);
                if (original > 0)
                    hit.ArmorDamage *= hit.Damage / original;
            }
            if (context.Defender is { } s)
            {
                context.Round = Round(s, in hit, cartridge);
                if (s.Effect == ArmorEffect.SixIsTooMuch && hit.DamageType == EDamageType.Bullet)
                {
                    var round = context.Round!;
                    if (!round.Counted)
                    {
                        round.Counted = true;
                        round.Ordinal = ++s.Counter;
                    }
                    context.Negated = round.Ordinal % 6 == 0;
                }
                if (shield && Combat(in hit))
                {
                    var beforeShield = hit.Damage;
                    Absorb(s, ref hit);
                    context.Shielded = beforeShield > 0 && hit.Damage <= 0;
                    if (context.Blast)
                        BodyArmorExplosion.Absorbed(victim, beforeShield, hit.Damage);
                }
                s.Quiet = Time.time;
                if (context.Negated)
                {
                    hit.Damage = 0;
                    hit.BleedBlock = true;
                }
            }
        }
        return context;
    }
    internal static void EndImpact(Impact? scope)

    {
        if (scope is not null && scope.Generation == Generation)
            CurrentImpact = scope.Previous;
    }
    private static void Absorb(State s, ref DamageInfoStruct hit)
    {
        if (!s.SignatureEnabled || s.Shield <= 0 || hit.Damage <= 0 || s.Effect == ArmorEffect.GravityWell ||
            s.Effect == ArmorEffect.SecondSkin && (Health(s) <= .9f || !Direct(in hit)) || s.Effect == ArmorEffect.BlackCurrent && !s.Player.MovementContext.IsSprintEnabled)
            return;
        if (s.ShieldUntil > 0 && Time.time >= s.ShieldUntil)
        {
            s.Shield = 0;
            return;
        }
        var old = hit.Damage;
        var used = Math.Min(s.Shield, old);
        s.Shield -= used;
        hit.Damage -= used;
        // Shielded damage never reaches native plate wear. Overflow uses native armor normally.
        hit.ArmorDamage *= hit.Damage / old;
        if (hit.Damage <= 0)
        {
            hit.BleedBlock = true;
            hit.LightBleedingDelta = hit.HeavyBleedingDelta = -1;
        }
        if (s.Shield <= 0 && s.Effect == ArmorEffect.StormCell)
            s.Buff(6);
    }
    private static float Distance(Player victim, Player attacker, in DamageInfoStruct hit) =>
        Vector3.Distance(hit.MasterOrigin == Vector3.zero ? attacker.Position : hit.MasterOrigin, hit.HitPoint == Vector3.zero ? victim.Position : hit.HitPoint);
    private static float Facing(Player victim, in DamageInfoStruct hit)
    {
        var direction = -hit.Direction;
        if (direction.sqrMagnitude < .001f && hit.Player?.iPlayer is Player p)
            direction = p.Position - victim.Position;
        direction.y = 0;
        var forward = victim.LookDirection;
        forward.y = 0;
        return Vector3.Dot(forward.normalized, direction.normalized);
    }
    private static float Outgoing(State s, Player target, in DamageInfoStruct hit, Impact context)
    {
        var damage = hit.Damage;
        var melee = hit.DamageType == EDamageType.Melee;
        var distance = Distance(target, s.Player, in hit);
        var factor = s.Effect switch
        {
            ArmorEffect.FrontlineStandard when distance <= 10 => 1.25f,
            ArmorEffect.UnderNewManagement when hit.Weapon is Weapon { WeapClass: "pistol" } => 1.4f,
            ArmorEffect.PaperTiger => 1.35f,
            ArmorEffect.NaughtyList when Marked(s, target.ProfileId) is not null => 1.25f,
            ArmorEffect.LeadFurnace when s.Active => 1 + .05f * s.Stacks,
            ArmorEffect.Breachheart when s.Active => 1.4f,
            ArmorEffect.ObsidianPact => 1.4f,
            ArmorEffect.ScorchedEarth when s.Active => 1.3f,
            ArmorEffect.WorldbreakerFrame when melee => 3,
            ArmorEffect.HardBargain when Health(s, EBodyPart.Chest) < .5f => 1.6f,
            ArmorEffect.HyperCarry => 1 + .05f * s.Stacks,
            _ => 1
        };
        if (s.Effect == ArmorEffect.BlackDiamond && s.Shield >= 60)
        {
            factor *= 1.75f;
            context.Diamond = true;
        }
        if (s.Effect == ArmorEffect.RightofReply && s.WindowOpen && s.Attacker == target.ProfileId)
        {
            factor *= 2;
            context.Replied = true;
        }
        if (s.Effect == ArmorEffect.RedRoomReversal && s.WindowOpen && s.Charges > 0)
        {
            factor *= 2;
            context.RedRoom = true;
        }
        if (s.Effect == ArmorEffect.TerminalMomentum && melee && s.Charges > 0 && s.WindowOpen)
        {
            factor *= 4;
            s.Charges = 0;
        }
        if (s.Effect == ArmorEffect.DebtCollectorPlate && melee)
        {
            context.MeleeReserve = true;
            context.ExtraDamage = s.Reserve;
        }
        context.Mutual = s.Effect == ArmorEffect.MutualDisagreement && s.WindowOpen && s.Attacker == target.ProfileId;
        return damage * factor + context.ExtraDamage;
    }
    private static Mark? Marked(State s, string id) => s.Marks is not null && s.Marks.TryGetValue(id, out var mark) && mark.Until > Time.time ? mark : null;
    private static Mark MarkFor(State s, string id)
    {
        s.Marks ??= new(StringComparer.Ordinal);
        if (!s.Marks.TryGetValue(id, out var mark))
            s.Marks[id] = mark = new Mark();
        return mark;
    }
    internal static void Covered(State s, ArmorComponent section, in DamageInfoStruct hit, float before)
    {
        if (SecondaryDamage || !Enemy(s.Player, in hit))
            return;
        var impact = CurrentImpact;
        if (impact is not null && impact.Victim == s.Player)
        {
            impact.Covered = true;
            impact.Stopped |= hit.BlockedBy == section.Item.Id || hit.DeflectedBy == section.Item.Id;
        }
        if (before > 0 && section.Repairable.Durability <= 0 && s.OriginalSections?.Contains(section.Item.Id) == true && s.Broken.Add(section.Item.Id))
        {
            if (s.Effect == ArmorEffect.KintsugiEngine)
            {
                s.Seams++;
                Changed(s);
            }
            if (s.Effect == ArmorEffect.CeramicVengeance && s.Ready)
            {
                s.Buff(3, 20);
                Pulse(s, 6, 35);
            }
        }
    }
    internal static void AfterArmor(Impact impact, in DamageInfoStruct hit)
    {
        if (SecondaryDamage || impact.Defender is not { } s || !impact.Covered || !Enemy(s.Player, in hit))
            return;
        var attacker = hit.Player?.iPlayer as Player;
        if (s.Effect == ArmorEffect.HoneycombHeart && s.Charges > 0 && hit.DamageType == EDamageType.Bullet)

        {
            s.Charges--;
            impact.Honeycomb = true;
        }
        if (s.Effect is ArmorEffect.MuseumPiece or ArmorEffect.BudgetMiracle && s.Prepared && !impact.Stopped && hit.DamageType == EDamageType.Bullet)

        {
            impact.Prepared = true;
            s.Prepared = false;
            s.Buff(s.Effect == ArmorEffect.MuseumPiece ? 10 : 4, s.Effect == ArmorEffect.MuseumPiece ? 45 : 50);
            if (s.Effect == ArmorEffect.MuseumPiece)
                Painkiller(s, 10);
        }
        if (s.Effect == ArmorEffect.OldHabits)
            s.Window = Time.time + 6;
        if (s.Effect == ArmorEffect.LeadFurnace && impact.Stopped && impact.Round is { Counted: false } stopped)

        {
            stopped.Counted = true;
            s.Stacks = Math.Min(10, s.Active ? s.Stacks + 1 : 1);
            s.Buff(10);
        }
        if (s.Effect == ArmorEffect.BrambleCoat && s.Ready && attacker is not null && Distance(s.Player, attacker, in hit) <= 15 && Visible(s.Player, attacker))

        {
            s.Cool(5);
            Retaliate(s, attacker, 12);
            Slows[attacker] = Time.time + 3;
        }
        if (s.Effect == ArmorEffect.MutualDisagreement && attacker is not null && s.Ready)
        {
            var mark = MarkFor(s, attacker.ProfileId);
            mark.Count = Time.time - mark.Last <= 4 ? mark.Count + 1 : 1;
            mark.Last = Time.time;
            if (mark.Count >= 2)
            {
                s.Attacker = attacker.ProfileId;
                s.Window = Time.time + 8;
                s.Cool(35);
                mark.Count = 0;
            }
        }
    }
    internal static float Incoming(State? s, in DamageInfoStruct hit, EBodyPart part, Impact? impact)
    {
        var p = s?.Player ?? impact?.Victim;
        var factor = p is not null && Penalties.TryGetValue(p, out var penalty) && penalty > Time.time ? 1.2f : 1;
        if (s is null)
            return factor;
        var enemy = Enemy(s.Player, in hit);
        var direct = enemy && Direct(in hit);
        var blast = Blast(hit.DamageType);
        var distance = enemy && hit.Player?.iPlayer is Player attacker ? Distance(s.Player, attacker, in hit) : float.MaxValue;
        var front = direct ? Facing(s.Player, in hit) : 0;
        factor *= s.Effect switch
        {
            ArmorEffect.DeadSector when direct && front >= .5f => .55f,
            ArmorEffect.DeadSector when direct && front <= -.5f => 1.2f,
            ArmorEffect.MallCop when s.Active => .85f,
            ArmorEffect.FrontlineStandard when direct && distance <= 10 => .75f,
            ArmorEffect.StoneStep when Walking(s.Player) && s.Player.MovementContext.CharacterMovementSpeed <= .01f => .7f,
            ArmorEffect.WalkingSiege when s.Active => .5f,
            ArmorEffect.JuggernautArmor when blast => .25f,
            ArmorEffect.PorcelainPromise when Durability(s) > .75f => .65f,
            ArmorEffect.CeramicVengeance when s.Active => .5f,
            ArmorEffect.ReadyForAnything when s.Active || s.Prepared => .2f,
            ArmorEffect.BadWeather when enemy && blast => .5f,
            ArmorEffect.BadWeather when direct && s.Active => .6f,
            ArmorEffect.PaperTiger or ArmorEffect.RagnorokCalls => 1.25f,
            ArmorEffect.PressPass when !IsWeapon(s.Player.HandsController?.Item) => .5f,
            ArmorEffect.PressPass when s.Active => .75f,
            ArmorEffect.GuardShift when s.Guard && direct && front >= .5f && Torso(part) && impact?.Covered == true => .6f,
            ArmorEffect.RedoubtPrime when s.Guard && direct => .6f,
            ArmorEffect.GrudgeMatch when direct && hit.Player?.iPlayer is Player source && Marked(s, source.ProfileId) is { } mark => 1 - .1f * mark.Count,
            ArmorEffect.BombShelter when blast => .3f,
            ArmorEffect.ZhonyasBodyarmor when s.Active && enemy && Combat(in hit) => 0,
            ArmorEffect.MirrorMirror when s.Active => .7f,
            ArmorEffect.Switchplate when AdvancedMeleeRuntime.Crouched(s.Player) && !s.Player.IsInPronePose => .75f,
            ArmorEffect.CoyoteEngine when s.Active => .7f,
            ArmorEffect.MarchingFortress when Walking(s.Player) => .75f,
            ArmorEffect.Breachheart when s.Active => .7f,
            ArmorEffect.ReloadReprisal when s.Player.HandsController is Player.FirearmController firearm && firearm.IsInReloadOperation() => .6f,
            ArmorEffect.AtlasFrame when Limb(part) => .6f,
            ArmorEffect.LastBastion when Health(s) < .35f => .5f,
            ArmorEffect.BloodRunner when s.Player.MovementContext.IsSprintEnabled => .8f,
            ArmorEffect.SandcastleSovereign when s.Still && Time.time - s.Rest >= 4 && enemy && hit.DamageType == EDamageType.Bullet => .5f,
            ArmorEffect.HeatMirage when direct && s.WindowOpen && s.Charges > 0 => .25f,
            ArmorEffect.MercyProtocol when s.Medical => .4f,
            ArmorEffect.ThunderclapVest when s.Active => .6f,
            ArmorEffect.WorldbreakerFrame when direct && distance <= 6 && s.Player.HandsController?.Item is KnifeItemClass => .5f,
            ArmorEffect.MarchofIron when s.Forward && direct && front >= .5f => .65f,
            ArmorEffect.TagillasBane when direct && hit.DamageType == EDamageType.Melee => .25f,
            ArmorEffect.CarbonCrucible when Durability(s) < .1f => .6f,
            ArmorEffect.HyperCarry => 1 - .02f * s.Stacks,
            ArmorEffect.OvertimeArmor when s.Active => .4f,
            _ => 1
        };
        if (impact?.Negated == true)
            return 0;
        if (impact?.Honeycomb == true)
            factor *= .5f;
        if (impact?.Prepared == true && Torso(part))
            factor *= s.Effect == ArmorEffect.MuseumPiece ? .5f : .35f;
        if (impact?.Stopped == true && hit.DamageType == EDamageType.Bullet)
            factor *= 1 - s.Roll.BodyArmor.Blunt;
        return factor;
    }
    internal static bool Limb(EBodyPart part) => part is EBodyPart.LeftArm or EBodyPart.RightArm or EBodyPart.LeftLeg or EBodyPart.RightLeg;
    internal static bool Torso(EBodyPart part) => part is EBodyPart.Chest or EBodyPart.Stomach;
    internal static float TorsoHealth(Player player) => player.ActiveHealthController.GetBodyPartHealth(EBodyPart.Chest, false).Current +
        player.ActiveHealthController.GetBodyPartHealth(EBodyPart.Stomach, false).Current;
    internal static void BeforeHealth(State? s, ref float damage, in DamageInfoStruct hit, EBodyPart part, Impact? impact)
    {
        if (s is not null)
            damage = PeriodicAndFall(s, part, damage, in hit);
        damage *= Incoming(s, in hit, part, impact);
        if (s is null || damage <= 0)
            return;
        if (s.Effect == ArmorEffect.ReadyForAnything && s.Prepared)
        {
            s.Prepared = false;
            s.Buff(2, 120);
        }
        if (s.Effect == ArmorEffect.HeatMirage && s.Charges > 0 && s.WindowOpen && Enemy(s.Player, in hit) && Direct(in hit))

        {
            s.Charges = 0;
            s.Window = 0;
            if (impact is not null)
                impact.Mirage = true;
        }
    }
    internal static float PeriodicAndFall(State s, EBodyPart part, float damage, in DamageInfoStruct hit)
    {
        if (damage <= 0)
            return damage;
        if (s.Effect == ArmorEffect.ChangeOfHeart && s.Human && Periodic(hit.DamageType))

        {
            HealPart(s, part, damage);
            return 0;
        }
        if (hit.DamageType is EDamageType.LightBleeding or EDamageType.HeavyBleeding)
            damage *= 1 - s.Roll.BodyArmor.Bleed;
        if (hit.DamageType == EDamageType.Fall)
        {
            damage *= 1 - s.Roll.BodyArmor.Fall;
            if (s.Effect == ArmorEffect.GravityWell)
            {
                var used = Math.Min(damage, s.Shield);
                s.Shield -= used;
                damage -= used;
                if (used > 0)
                    s.Buff(6, 30);
                else
                    s.Cool(30);
            }
        }
        return damage;
    }
    internal static bool Periodic(EDamageType type) => type is EDamageType.LightBleeding or EDamageType.HeavyBleeding or
        EDamageType.Dehydration or EDamageType.Exhaustion or EDamageType.RadExposure or EDamageType.Stimulator or
        EDamageType.Poison or EDamageType.Existence;
    internal static float FinalDamage(ActiveHealthController health, EBodyPart part, float damage, DamageInfoStruct hit)
    {
        if (SecondaryDamage || DamageDepth != 1 || Get(health.Player) is not { } s)
            return damage;
        var hp = s.Player.ActiveHealthController.GetBodyPartHealth(part, false).Current;
        if (hp <= 0 || damage < hp || !Enemy(s.Player, in hit))
            return damage;
        if (part != EBodyPart.Chest || !Direct(in hit) || hit.DelayedDamage)
            return damage;
        if (s.Effect == ArmorEffect.TwoTimeSurvivor && s.Saves < 2 && s.Ready)
        {
            damage = Math.Max(0, hp - 1);
            s.Saves++;
            s.Cool(120);
            s.ClearBleedsAfterDamage = true;
            ClearWounds(s, false);
            Painkiller(s, 5);
        }
        if (s.Effect == ArmorEffect.SkinofYourTeeth && s.Saves == 0)

        {
            damage = Math.Max(0, hp - 1);
            s.Saves++;
            s.Shield = 45;
            s.ShieldUntil = Time.time + 4;
            s.Buff(4);
        }
        return damage;
    }
    internal static void CompleteRescue(State? state)
    {
        if (state is not { ClearBleedsAfterDamage: true })
            return;
        state.ClearBleedsAfterDamage = false;
        // Native damage can add bleeds after the lethal-damage cap has run.
        ClearWounds(state, false);
    }
    internal static void Damaged(State s, in DamageInfoStruct hit, EBodyPart part, float lost, float chestLost, Impact? impact)
    {
        if (lost <= 0 || SecondaryDamage)
            return;
        s.LastDamage = Time.time;
        if (s.Effect == ArmorEffect.MallCop)
            s.Buff(5);
        if (!Enemy(s.Player, in hit))
            return;
        s.Quiet = Time.time;
        var source = hit.Player?.iPlayer as Player;
        var direct = Direct(in hit);
        var cartridge = impact?.Cartridge ?? "";
        var distinct = impact?.Round?.Counted != true;
        if (s.Effect is ArmorEffect.RestorePoint or ArmorEffect.TriageTrigger)

        {
            s.Losses.Enqueue((Time.time, lost));
            TrimLosses(s);
        }
        if (direct && source is not null)
        {
            switch (s.Effect)
            {
                case ArmorEffect.Coalheart:
                    Retaliate(s, source, Math.Min(25, lost * .3f));
                    break;
                case ArmorEffect.Nightglass when hit.DamageType == EDamageType.Bullet && Distance(s.Player, source, in hit) > 50:
                    Retaliate(s, source, Math.Min(30, lost * .5f));
                    break;
                case ArmorEffect.MirrorMirror when s.Active:
                    Retaliate(s, source, Math.Min(30, lost * .5f));
                    break;
                case ArmorEffect.TagillasBane when hit.DamageType == EDamageType.Melee:
                    Retaliate(s, source, Math.Min(60, lost * 2));
                    break;
                case ArmorEffect.NoU when hit.DamageType == EDamageType.Bullet:
                    var round = impact?.Round;
                    if (round is not null)
                    {
                        if (!round.Counted)
                        {
                            round.Counted = true;
                            round.Ordinal = ++s.Counter;
                        }
                        if (round.Ordinal % 4 == 0)
                        {
                            var reflected = Math.Min(60 - round.Reflected, lost);
                            round.Reflected += reflected;
                            Retaliate(s, source, reflected);
                        }
                    }
                    break;
                case ArmorEffect.NaughtyList:
                    MarkFor(s, source.ProfileId).Until = Time.time + 15;
                    break;
                case ArmorEffect.GrudgeMatch:
                    var mark = MarkFor(s, source.ProfileId);
                    mark.Count = Math.Min(5, mark.Until > Time.time ? mark.Count + 1 : 1);
                    mark.Until = Time.time + 5;
                    break;
                case ArmorEffect.DebtCollectorPlate:
                    s.Reserve = Math.Min(300, s.Reserve + lost * .5f);
                    break;
            }
        }
        if (!s.Player.ActiveHealthController.IsAlive)
            return;
        switch (s.Effect)
        {
            case ArmorEffect.Checksum when impact?.Covered == true && s.Prepared && s.Ready:
                s.Prepared = false;
                s.Cool(60);
                Recovery(s, Math.Min(25, Math.Min(chestLost, Math.Max(0, s.Snapshot - TorsoHealth(s.Player))) * .4f), 6);
                break;
            case ArmorEffect.PocketParamedic when Health(s, EBodyPart.Chest) < .5f:
                s.Charges = 1;
                break;
            case ArmorEffect.BadWeather when Blast(hit.DamageType) && s.Ready:
                s.Buff(6, 15);
                break;
            case ArmorEffect.RightofReply when direct && s.Ready:
                s.Attacker = source!.ProfileId;
                s.Window = Time.time + 8;
                s.Cool(15);
                break;
            case ArmorEffect.LiveFeed when s.Ready:
                s.Buff(6, 25);
                break;
            case ArmorEffect.RedRoomReversal when Health(s) < .3f && s.Ready:
                s.Charges = 1;
                s.Window = Time.time + 6;
                s.Cool(75);
                break;
            case ArmorEffect.VanishingPoint when s.Ready:
                s.Buff(5, 20);
                break;
            case ArmorEffect.TriageTrigger when s.Ready && RecentLoss(s) >= 40:
                ClearWounds(s, false);
                Recovery(s, 25, 5);
                s.Cool(45);
                s.Losses.Clear();
                break;
            case ArmorEffect.HeatMirage when direct && s.Ready && impact?.Mirage != true:
                s.Charges = 1;
                s.Window = Time.time + 4;
                s.Cool(20);
                break;
            case ArmorEffect.LightningReflex when direct && s.Ready:
                Stamina(s, 1, 1);
                s.Buff(5, 20);
                break;
            case ArmorEffect.BlackLedger when direct && distinct:
                s.Stacks = Math.Min(5, s.Active ? s.Stacks + 1 : 1);
                s.Buff(10);
                break;
            case ArmorEffect.GraveyardShift when Health(s) < .3f && s.Ready:
                Recovery(s, 40, 8);
                s.Buff(8, 60);
                Painkiller(s, 8);
                break;
            case ArmorEffect.OvertimeArmor when Health(s) < .25f && s.Ready:
                s.Used = false;
                s.Buff(8, 90);
                break;
        }
        if (s.Effect == ArmorEffect.BlackLedger && impact?.Round is { } counted)
            counted.Counted = true;
    }
    internal static void ConsumeContact(State s, Impact? impact)
    {
        if (impact?.Diamond == true)
        {
            s.Shield = 0;
            s.Quiet = Time.time;
        }
        if (impact?.Replied == true)
            s.Window = 0;
        if (impact?.RedRoom == true)
        {
            s.Charges = 0;
            s.Window = 0;
        }
        if (impact?.MeleeReserve == true)
            s.Reserve = 0;
    }
    internal static void Dealt(State s, Player victim, EBodyPart part, in DamageInfoStruct hit, float lost, Impact? impact, bool? confirmedKill = null)
    {
        if (SecondaryDamage || lost <= 0 || !Direct(in hit) || !AdvancedMeleeRuntime.Enemy(s.Player, victim))
            return;
        ConsumeContact(s, impact);
        if (impact?.RedRoom == true && (confirmedKill ?? !victim.ActiveHealthController.IsAlive))
            Heal(s, 20);
        if (impact?.Mutual == true)
        {
            HealTorso(s, Math.Min(25, .5f * lost));
            s.Window = 0;
        }
        switch (s.Effect)
        {
            case ArmorEffect.RustEater:
                s.DamageCredit += lost;
                while (s.DamageCredit >= 100)
                {
                    s.DamageCredit -= 100;
                    Repair(s, 8);
                }
                break;
            case ArmorEffect.LiveFeed when s.Active:
                Heal(s, lost * .3f);
                break;
            case ArmorEffect.ObsidianPact:
                Heal(s, lost * .1f);
                break;
            case ArmorEffect.SapPressure when part == EBodyPart.Head && hit.DamageType == EDamageType.Bullet && s.Ready && s.LastOutgoing != impact?.Cartridge:
                Heal(s, 10);
                Stamina(s, 0, .2f);
                s.Cool(5);
                s.LastOutgoing = impact?.Cartridge ?? "";
                break;
            case ArmorEffect.ThunderclapVest when hit.DamageType == EDamageType.Melee && s.Ready:
                s.Buff(3, 12);
                Pulse(s, 4, 20);
                break;
            case ArmorEffect.FinalRound when impact?.Fired is { Final: true, Healed: false } record && ReferenceEquals(record.State, s) && s.Ready:
                record.Healed = true;
                Heal(s, 20);
                s.Cool(10);
                break;
        }
    }
    private static void TrimLosses(State s)
    {
        while (s.Losses.Count > 0 && Time.time - s.Losses.Peek().Time > 5)
            s.Losses.Dequeue();
    }
    private static float RecentLoss(State s)
    {
        TrimLosses(s);
        float total = 0;
        foreach (var item in s.Losses)
            total += item.Amount;
        return total;
    }
    internal static void Dead(Player victim, IPlayer? aggressor, in DamageInfoStruct hit)
    {
        if (!Deaths.Add(victim.ProfileId))
            return;
        foreach (var marked in Worn.Values)
            if (marked.Effect == ArmorEffect.NaughtyList && Marked(marked, victim.ProfileId) is not null)
            {
                marked.Marks!.Remove(victim.ProfileId);
                Heal(marked, 20, true);
            }
        if (SecondaryDamage || aggressor is not Player p || !Direct(in hit) || !AdvancedMeleeRuntime.Enemy(p, victim))
            return;
        if (Get(p) is not { } s)
            return;
        switch (s.Effect)
        {
            case ArmorEffect.RestorePoint when s.Ready:
                Heal(s, .5f * RecentLoss(s));
                s.Losses.Clear();
                s.Cool(15);
                break;
            case ArmorEffect.ClosingTime when s.Ready:
                s.Shield = 60;
                s.Buff(5, 15);
                break;
            case ArmorEffect.Timberheart when s.Stacks < 6:
                s.Stacks++;
                ApplyMaximums(s, true);
                HealPart(s, EBodyPart.Chest, 5);
                break;
            case ArmorEffect.KillSwitch:
                Stamina(s, 1, 1);
                s.Buff(8);
                Painkiller(s, 8);
                break;
            case ArmorEffect.ScorchedEarth when s.Ready:
                Repair(s, 20);
                s.Buff(6, 15);
                break;
            case ArmorEffect.HyperCarry:
                s.Stacks = Math.Min(5, s.Stacks + 1);
                Changed(s);
                break;
            case ArmorEffect.OvertimeArmor when s.Active && !s.Used:
                s.Used = true;
                Heal(s, 50);
                break;
        }
    }
}
