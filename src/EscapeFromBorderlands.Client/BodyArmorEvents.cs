using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class BodyArmor
{
    private static readonly EBodyPart[] Parts = { EBodyPart.Head, EBodyPart.Chest, EBodyPart.Stomach, EBodyPart.LeftArm, EBodyPart.RightArm, EBodyPart.LeftLeg, EBodyPart.RightLeg };
    private static readonly Dictionary<Player, ActiveHealthController.GClass3008> Pain = new();
    private static readonly MethodInfo CreatePain = typeof(ActiveHealthController.GClass3008).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
        .Single(m => m.Name == "Create" && m.IsGenericMethodDefinition && m.GetParameters().Length == 8)
        .MakeGenericMethod(typeof(ActiveHealthController).GetNestedType("PainKiller", BindingFlags.NonPublic)!);
    internal sealed class MedicalUse
    {
        internal State State = null!;
        internal Item Item = null!;
        internal EBodyPart Part;
        internal float Resource, Healed, Energy, Water;
        internal bool Enhanced;
        internal readonly List<IEffect> Bleeds = new();
    }
    private static readonly Dictionary<object, MedicalUse> Uses = new();
    private static readonly Dictionary<Player, MedicalUse> ActiveUses = new();
    private static void ResetEvents()
    {
        Pain.Clear();
        Uses.Clear();
        ActiveUses.Clear();
        ResetShots();
    }
    private static void ForgetMedical(State s)
    {
        if (!ActiveUses.Remove(s.Player, out var use))
            return;
        foreach (var key in Uses.Where(pair => ReferenceEquals(pair.Value, use)).Select(pair => pair.Key).ToArray())
            Uses.Remove(key);
        s.Medical = false;
    }
    private static void Painkiller(State s, float seconds)
    {
        if (Time.time < s.LastPain)
            return;
        s.LastPain = Time.time + Math.Min(1, seconds * .5f);
        var p = s.Player;
        if (Pain.TryGetValue(p, out var effect) && effect.Existing)
        {
            effect.AddWorkTime(seconds, true);
            return;
        }
        Action<ActiveHealthController.GClass3008> init = e => Native.Call(e, "StoreValues", "575146b724597720a27126d5", seconds);
        var h = p.ActiveHealthController;
        if (CreatePain.Invoke(null, new object?[] { h, EBodyPart.Head, 0f, seconds, 0f, 1f, Native.Get(h, "UpdateTime"), init }) is ActiveHealthController.GClass3008 created)
            Pain[p] = created;
    }
    private static void RemovePain(Player p)

    {
        if (Pain.Remove(p, out var effect) && effect.Existing && p.HealthController?.IsAlive == true)
            effect.ForceRemove();
    }
    internal static void Heal(State s, float amount, bool limbsOnly = false)
    {
        if (amount <= 0 || s.Player.ActiveHealthController?.IsAlive != true)
            return;
        var health = s.Player.ActiveHealthController;
        // At most seven selections, ordered by fraction missing. No arrays or LINQ in regeneration ticks.
        for (var pass = 0; pass < Parts.Length && amount > .00001f; pass++)
        {
            var selected = EBodyPart.Common;
            var fraction = 1f;
            foreach (var part in Parts)
            {
                if (limbsOnly && !Limb(part) || health.IsBodyPartDestroyed(part))
                    continue;
                var hp = health.GetBodyPartHealth(part, false);
                if (hp.Current > 0 && hp.Maximum > 0 && hp.Current / hp.Maximum < fraction)
                {
                    fraction = hp.Current / hp.Maximum;
                    selected = part;
                }
            }
            if (selected == EBodyPart.Common)
                break;
            var current = health.GetBodyPartHealth(selected, false);
            var added = Math.Min(amount, current.Maximum - current.Current);
            HealPart(s, selected, added);
            amount -= added;
        }
    }
    private static void HealPart(State s, EBodyPart part, float amount)
    {
        var h = s.Player.ActiveHealthController;
        if (amount <= 0 || h?.IsAlive != true || h.IsBodyPartDestroyed(part))
            return;
        var hp = h.GetBodyPartHealth(part, false);
        if (hp.Current <= 0)
            return;
        InternalHealing++;
        try
        {
            h.ChangeHealth(part, Math.Min(amount, hp.Maximum - hp.Current), GClass3051.MedKitUse);
        }
        finally
        {
            InternalHealing--;
        }
    }
    private static void HealMostInjuredPart(State s, float amount)
    {
        if (amount <= 0 || s.Player.ActiveHealthController?.IsAlive != true)
            return;
        var health = s.Player.ActiveHealthController;
        var selected = EBodyPart.Common;
        var fraction = 1f;
        foreach (var part in Parts)
        {
            if (health.IsBodyPartDestroyed(part))
                continue;
            var hp = health.GetBodyPartHealth(part, false);
            if (hp.Current <= 0 || hp.Maximum <= 0 || hp.Current / hp.Maximum >= fraction)
                continue;
            selected = part;
            fraction = hp.Current / hp.Maximum;
        }
        if (selected != EBodyPart.Common)
            HealPart(s, selected, amount);
    }
    private static void HealTorso(State s, float amount)
    {
        var first = Health(s, EBodyPart.Chest) <= Health(s, EBodyPart.Stomach) ? EBodyPart.Chest : EBodyPart.Stomach;
        var before = TorsoHealth(s.Player);
        HealPart(s, first, amount);
        HealPart(s, first == EBodyPart.Chest ? EBodyPart.Stomach : EBodyPart.Chest, Math.Max(0, amount - (TorsoHealth(s.Player) - before)));
    }
    private static void Repair(State s, float amount, bool destroyed = false)
    {
        RepairableComponent? selected = null;
        float fraction = 1;
        foreach (var armor in s.Sections)
        {
            var r = armor.Repairable;
            if (r.MaxDurability <= 0 || !destroyed && r.Durability <= 0)
                continue;
            var ratio = r.Durability / r.MaxDurability;
            if (ratio < fraction)
            {
                selected = r;
                fraction = ratio;
            }
        }
        if (selected is null || amount <= 0)
            return;
        selected.Durability = Math.Min(selected.MaxDurability, selected.Durability + amount);
        selected.Item.RaiseRefreshEvent();
    }
    private static bool Bleeding(State s)
    {
        foreach (var effect in s.Player.ActiveHealthController.GetAllEffects())
            if (effect.Existing && effect.GetType().Name is "HeavyBleeding" or "LightBleeding")
                return true;
        return false;
    }
    private static void ClearWounds(State s, bool fractures)
    {
        var remove = new List<ActiveHealthController.GClass3008>();
        foreach (var effect in s.Player.ActiveHealthController.GetAllEffects())
            if (effect is ActiveHealthController.GClass3008 native && native.Existing &&
                (native.GetType().Name is "LightBleeding" or "HeavyBleeding" || fractures && native.GetType().Name == "Fracture"))
                remove.Add(native);
        foreach (var effect in remove)
            effect.ForceRemove();
    }
    private static void Stamina(State s, float leg, float arm)
    {
        if (!s.Human || !ActorCapabilities.UsesStamina(s.Player))
            return;
        var physical = s.Player.Physical;
        if (leg > 0)
            physical.Stamina.Current = Math.Min(physical.Stamina.TotalCapacity.Value, physical.Stamina.Current + physical.Stamina.TotalCapacity.Value * leg);
        if (arm > 0)
            physical.HandsStamina.Current = Math.Min(physical.HandsStamina.TotalCapacity.Value, physical.HandsStamina.Current + physical.HandsStamina.TotalCapacity.Value * arm);
    }
    private static void ApplyMaximums(State s, bool equipped)
    {
        if (s.Player is null || s.Player.ActiveHealthController is not { } health)
            return;
        var desired = equipped && s.Effect == ArmorEffect.Timberheart ? s.Stacks * 5f : 0;
        if (desired == s.MaxChest)
            return;
        var chest = health.Dictionary_0[EBodyPart.Chest].Health;
        chest.Value.Maximum += desired - s.MaxChest;
        chest.Current = Math.Min(chest.Maximum, chest.Current);
        s.MaxChest = desired;
    }
    private static bool Visible(Player from, Player to) => !Physics.Linecast(from.PlayerBones.Head.position, to.PlayerBones.Head.position, (int)LayerMaskClass.GrenadeObstaclesColliderMask);
    private static void Retaliate(State s, Player target, float amount)
    {
        if (SecondaryDamage || amount <= 0)
            return;
        if (FikaCompatibility.Observed(target))
        {
            FikaSync.Reflect(s.Player, target, amount);
            return;
        }
        NetworkRetaliate(s.Player, target, amount);
    }
    internal static void NetworkRetaliate(Player source, Player target, float amount)
    {
        if (target.ActiveHealthController?.IsAlive != true)
            return;
        var old = SecondaryDamage;
        SecondaryDamage = true;
        try
        {
            var hit = new DamageInfoStruct
            {
                DamageType = EDamageType.Impact,
                Damage = amount,
                BleedBlock = true,
                Player = Singleton<GameWorld>.Instance.GetEverExistedBridgeByProfileID(source.ProfileId),
                HitPoint = target.PlayerBones.BodyTransform.position,
                Direction = target.Position - source.Position,
                MasterOrigin = source.Position
            };
            target.ApplyDamageInfo(hit, EBodyPart.Chest, EBodyPartColliderType.RibcageUp, 0);
        }
        finally
        {
            SecondaryDamage = old;
        }
    }
    internal static void NetworkSlow(Player target) => Slows[target] = Time.time + 3;
    private static void Pulse(State s, float radius, float damage)
    {
        if (Singleton<GameWorld>.Instance is not { } world)
            return;
        // Only event-triggered pulses inspect the raid roster; there is no radius polling.
        var targets = new List<Player>();
        foreach (var actor in world.RegisteredPlayers)
            if (actor is Player target && (target.ActiveHealthController?.IsAlive == true || FikaCompatibility.Observed(target)) && AdvancedMeleeRuntime.Enemy(s.Player, target) &&
                (target.Position - s.Player.Position).sqrMagnitude <= radius * radius && Visible(s.Player, target))
                targets.Add(target);
        foreach (var target in targets)
            Retaliate(s, target, damage);
    }
    internal static bool IsWeapon(Item? item) => item is Weapon or KnifeItemClass or ThrowWeapItemClass;
    internal static bool IsMedical(Item? item) => item is MedsItemClass;
    internal static void MedicalBegin(object effect)
    {
        var player = BackpackRuntime.Actor(Native.Get(effect, "HealthController"));
        if (!ActorCapabilities.IsHuman(player) || Get(player) is not { SignatureEnabled: true } s || Native.Get(effect, "MedItem") is not Item item)
            return;
        if (s.Effect is not (ArmorEffect.RedRibbon or ArmorEffect.SutureStandard or ArmorEffect.PocketParamedic or ArmorEffect.Greenhouse or ArmorEffect.DesertBloom or ArmorEffect.IronCommunion or ArmorEffect.ObsidianPact or ArmorEffect.MercyProtocol or ArmorEffect.HardBargain))
            return;
        var use = new MedicalUse
        {
            State = s,
            Item = item,
            Part = Native.Get(effect, "BodyPart") is EBodyPart part ? part : EBodyPart.Chest,
            Resource = Native.Component<MedKitComponent>(item)?.HpResource ?? 0,
            Energy = player!.ActiveHealthController.Energy.Current,
            Water = player.ActiveHealthController.Hydration.Current,
            Enhanced = s.Effect == ArmorEffect.PocketParamedic && s.Charges > 0 && IsMedical(item)
        };
        if (s.Effect == ArmorEffect.SutureStandard)
            foreach (var bleed in player.ActiveHealthController.GetAllEffects())
                if (bleed.Existing && bleed.BodyPart == use.Part && bleed.GetType().Name is "LightBleeding" or "HeavyBleeding")
                    use.Bleeds.Add(bleed);
        Uses[effect] = use;
        ActiveUses[player] = use;
        s.Medical = true;
    }
    internal static void MedicalEnd(object effect)
    {
        if (!Uses.Remove(effect, out var use))
            return;
        var s = use.State;
        ActiveUses.Remove(s.Player);
        s.Medical = false;
        // A canceled use that already provided enhanced healing has spent its one use.
        if (use.Enhanced && use.Healed > 0)
            s.Charges = 0;
        if (Get(s.Player) != s)
            return;
        var consumed = Native.Component<MedKitComponent>(use.Item) is { } med && med.HpResource < use.Resource;
        if (consumed && s.Effect == ArmorEffect.IronCommunion)
            MedicalRepair(s, use.Healed);
        if (Native.Get(effect, "Bool_2") is true)
            return;
        switch (s.Effect)
        {
            case ArmorEffect.RedRibbon when use.Healed > 0 && consumed && s.Ready:
                s.Shield = 40;
                s.ShieldUntil = Time.time + 15;
                s.Buff(15, 20);
                break;
            case ArmorEffect.SutureStandard when consumed && s.Ready && use.Bleeds.Any(b => !b.Existing):
                HealPart(s, use.Part, 12);
                Repair(s, 10);
                s.Cool(30);
                break;
            case ArmorEffect.Greenhouse when use.Healed > 0:
                Stamina(s, .25f, .25f);
                break;
            case ArmorEffect.MercyProtocol when consumed && s.Ready:
                HealMostInjuredPart(s, 15);
                s.Cool(10);
                break;
        }
    }
    internal static void ResourceRestored(Player p, float amount)
    {
        if (amount > 0 && ActiveUses.TryGetValue(p, out var use) && use.State.Effect == ArmorEffect.DesertBloom &&
            Get(p) == use.State && Native.Component<FoodDrinkComponent>(use.Item) is not null)
            Heal(use.State, amount);
    }
    internal static float MedicalResource(float proposed, object effect) => Uses.TryGetValue(effect, out var use) && use.Enhanced && Get(use.State.Player) == use.State &&
        Native.Component<MedKitComponent>(use.Item) is { } med ? med.HpResource : proposed;
    internal static void MedicalHealing(ActiveHealthController health, EBodyPart part, ref float value, in DamageInfoStruct hit)
    {
        if (InternalHealing != 0 || value <= 0 || Get(health.Player) is not { } s)
            return;
        var medical = hit.DamageType is EDamageType.Medicine or EDamageType.Stimulator || ActiveUses.ContainsKey(health.Player);
        if (!medical)
            return;
        if (s.Effect == ArmorEffect.Greenhouse)
            value *= 1.5f;
        if (s.Effect == ArmorEffect.ObsidianPact)
            value *= .1f;
        if (ActiveUses.TryGetValue(health.Player, out var use) && use.Enhanced)
            value *= 2;
        if (s.Effect == ArmorEffect.HardBargain && part == EBodyPart.Chest)

        {
            var hp = health.GetBodyPartHealth(part, false);
            value = Math.Min(value, Math.Max(0, hp.Maximum * .5f - hp.Current));
        }
    }
    internal static void Healed(State s, float actual, bool stimulant = false)
    {
        if (actual <= 0)
            return;
        if (s.Effect == ArmorEffect.RestorePoint)
        {
            // Reduce refundable enemy loss by healing received, oldest first.
            TrimLosses(s);
            var left = actual;
            var count = s.Losses.Count;
            for (var i = 0; i < count; i++)
            {
                var loss = s.Losses.Dequeue();
                var paid = Math.Min(left, loss.Amount);
                left -= paid;
                if (loss.Amount > paid)
                    s.Losses.Enqueue((loss.Time, loss.Amount - paid));
            }
        }
        if (InternalHealing != 0)
            return;
        if (ActiveUses.TryGetValue(s.Player, out var use))
            use.Healed += actual;
        else if (stimulant && s.Effect == ArmorEffect.IronCommunion)
            MedicalRepair(s, actual);
    }
    private static void MedicalRepair(State s, float actual)
    {
        s.MedicalCredit += actual;
        while (s.MedicalCredit >= 20)
        {
            s.MedicalCredit -= 20;
            Repair(s, 5, true);
        }
    }
    internal static void ReloadStart(Player? p)
    {
        if (Get(p) is { } s)
            s.Reloading = true;
    }
    internal static void ReloadEnd(Player? p, bool success)
    {
        if (Get(p) is not { } s)
            return;
        s.Reloading = false;
        if (success && s.Player.HandsController?.Item is Weapon weapon)
            FiredSinceReload.Remove(weapon);
        if (success)
        {
            s.Shots = 0;
            if (s.Effect == ArmorEffect.DistrictManager)
            {
                s.Charges = 5;
                Changed(s);
            }
        }
    }
}
