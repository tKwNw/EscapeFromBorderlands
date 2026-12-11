using EFT.Ballistics;
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class BodyArmor
{
    private sealed class Entry
    {
        internal bool Observed;
        internal Item? Item;
        internal string? Template;
        internal State? Current;
    }
    internal sealed class Mark
    {
        internal float Until, Last; internal int Count;
    }
    internal sealed class State
    {
        internal Player Player = null!;
        internal Item Item = null!;
        internal RarityResolver.ShotRoll Roll = null!;
        internal ArmorEffect Effect;
        internal BodyArmorDefinition Data => Roll.Definition.BodyArmorEffect!;
        internal bool Human => ActorCapabilities.IsHuman(Player);
        internal bool Ready => Time.time >= Cooldown;
        internal bool Active => Time.time < Until;
        internal bool WindowOpen => Time.time < Window;
        internal float Until, Cooldown, Window, Shield, ShieldUntil, Quiet, LastDamage, Rest, Run, Aim, LastShot, NextPulse;
        internal float LastTick, Healing, HealingUntil, HealRate, Reserve, DamageCredit, MedicalCredit, SlowUntil;
        internal float RefreshAim = 1, RefreshHip = 1, LastPain, Snapshot, MaxChest, ErrorAt, PenaltyUntil;
        internal int Charges, Counter, Stacks, Saves, Shots, Seams;
        internal bool Sprint, Still, Walking, Prone, Crouched, Forward, Guard, Prepared, Used, Reloading, Medical, WasActive, Initialized;
        internal bool ClearBleedsAfterDamage;
        internal bool SignatureEnabled => Effect != ArmorEffect.None;
        internal string Attacker = "", LastCartridge = "", LastOutgoing = "";
        internal Item? ActivationItem;
        internal readonly List<ArmorComponent> Sections = new();
        internal readonly HashSet<string> Broken = new(StringComparer.Ordinal);
        internal HashSet<string>? OriginalSections;
        internal Dictionary<string, Mark>? Marks;
        internal IncomingRounds? Incoming;
        internal readonly Queue<(float Time, float Amount)> Losses = new();
        internal void Buff(float duration, float cooldown = 0)

        {
            Until = Time.time + duration;
            WasActive = true;
            if (cooldown > 0)
                Cool(cooldown);
            Sampled[Player] = this;
            Changed(this);
        }
        internal void Cool(float seconds) => Cooldown = Math.Max(Cooldown, Time.time + seconds);
    }
    private static ConditionalWeakTable<Player, Entry> Players = new();
    // A dropped/re-equipped item retains its shield, raid counters and cooldown.
    private static readonly Dictionary<string, State> Records = new(StringComparer.Ordinal);
    private static readonly Dictionary<Player, State> Worn = new(), Sampled = new();
    private static readonly Dictionary<Item, State> ArmorOwners = new();
    internal static readonly Dictionary<object, State> HitStamina = new();
    private static readonly List<State> Work = new();
    private static float NextSample;
    internal static int Generation
    {
        get; private set;
    }
    [ThreadStatic] internal static bool SecondaryDamage;
    [ThreadStatic] internal static int InternalHealing;

    internal static State? Get(Player? player)
    {
        if (ReferenceEquals(player, null) || PlayerRefresh.Resetting)
            return null;
        if (Players.TryGetValue(player, out var entry) && entry.Observed)
            return entry.Current;
        return PlayerRefresh.CanObserve(player) ? Observe(player) : null;
    }
    internal static State? Observe(Player player)
    {
        if (!PlayerRefresh.CanObserve(player))
            return null;
        var entry = Players.GetOrCreateValue(player);
        var item = player.InventoryController.Inventory.Equipment.GetSlot(EquipmentSlot.ArmorVest)?.ContainedItem;
        var template = item?.StringTemplateId;
        if (entry.Observed && ReferenceEquals(entry.Item, item) && entry.Template == template)
            return entry.Current;
        if (entry.Current is { } previous)
            Detach(previous);
        entry.Observed = true;
        entry.Item = item;
        entry.Template = template;
        entry.Current = null;
        if (item is null || !RarityResolver.TryGetDefinition(item, out var definition) || !definition.IsBodyArmor || definition.IsMysteryFleaOffer)
            return null;
        var data = definition.BodyArmorEffect!;
        if (!Records.TryGetValue(item.Id, out var s))
        {
            s = new State { Item = item, Quiet = Time.time, LastDamage = Time.time, Rest = Time.time, Run = Time.time, NextPulse = Time.time + 10 };
            Records.Add(item.Id, s);
        }
        if (s.Player is { } owner && owner != player && Worn.GetValueOrDefault(owner) == s)
            Forget(owner);
        s.Player = player;
        s.Item = item;
        s.Roll = RarityResolver.Resolve(item)!;
        // Unsupported signatures get no timers, manual actions or capability state.
        // Their ordinary applicable armor bonuses still work.
        s.Effect = !ActorCapabilities.IsHuman(player) && data.HumanOnly ? ArmorEffect.None : (ArmorEffect)data.Code;
        if (s.SignatureEnabled && !s.Initialized)
        {
            s.Initialized = true;
            s.Shield = InitialShield(s.Effect);
        }
        entry.Current = Worn[player] = s;
        s.LastTick = Time.time;
        s.Rest = s.Run = s.Quiet = s.LastDamage = Time.time;
        s.NextPulse = Time.time + (s.Effect == ArmorEffect.RootSystem ? 4 : 10);
        RefreshSections(s);
        s.OriginalSections ??= new(StringComparer.Ordinal);
        if (s.OriginalSections.Count == 0)
            foreach (var section in s.Sections)
                s.OriginalSections.Add(section.Item.Id);
        EyewearLegDrain.ArmorEquipped(s);
        if (s.Human)
        {
            if (s.Roll.BodyArmor.LegImpact > 0)
                HitStamina[player.Physical.Stamina] = s;
            if (s.Roll.BodyArmor.ArmImpact > 0)
                HitStamina[player.Physical.HandsStamina] = s;
        }
        if (NeedsSampling(s))
            Sampled[player] = s;
        ApplyMaximums(s, true);
        PlayerRefresh.Firearm(player, "body armor equipped");
        PlayerRefresh.Equipment(player);
        return s;
    }
    internal static void EquipmentChanged(Player player)
    {
        var current = Observe(player);
        if (current is not null)
        {
            RefreshSections(current);
            PlayerRefresh.Equipment(player);
        }
    }
    internal static void RefreshSections(State s)
    {
        foreach (var section in s.Sections)
            ArmorOwners.Remove(section.Item);
        s.Sections.Clear();
        foreach (var item in s.Item.GetAllItems())
            if (Native.Component<ArmorComponent>(item) is { } armor)
            {
                s.Sections.Add(armor);
                ArmorOwners[item] = s;
            }
    }
    internal static State? ForArmor(ArmorComponent armor) => ArmorOwners.GetValueOrDefault(armor.Item);
    private static void Detach(State s)
    {
        ApplyMaximums(s, false);
        EyewearLegDrain.ArmorRemoved(s);
        HitStamina.Remove(s.Player.Physical.Stamina);
        HitStamina.Remove(s.Player.Physical.HandsStamina);
        ForgetMedical(s);
        if (s.Effect == ArmorEffect.Breachheart && s.Active)
            s.PenaltyUntil = Math.Max(s.PenaltyUntil, Time.time + 5);
        RememberPenalty(s);
        s.Until = s.Window = s.HealingUntil = 0;
        s.Prepared = s.Guard = false;
        if (s.Effect is ArmorEffect.CocoonProtocol or ArmorEffect.BlueSanctuary or ArmorEffect.RedRibbon or ArmorEffect.SkinofYourTeeth)
            s.Shield = 0;
        foreach (var armor in s.Sections)
            ArmorOwners.Remove(armor.Item);
        Sampled.Remove(s.Player);
        Worn.Remove(s.Player);
        RemovePain(s.Player);
        PlayerRefresh.Firearm(s.Player, "body armor removed");
        PlayerRefresh.Equipment(s.Player);
    }
    internal static void Forget(Player player)
    {
        if (Players.TryGetValue(player, out var entry) && entry.Current is { } s)
            Detach(s);
        Players.Remove(player);
        Worn.Remove(player);
        Sampled.Remove(player);
    }
    internal static void Reset()
    {
        Generation++;
        foreach (var s in Worn.Values)
        {
            ApplyMaximums(s, false);
            RemovePain(s.Player);
        }
        Players = new();
        Records.Clear();
        Worn.Clear();
        Sampled.Clear();
        ArmorOwners.Clear();
        HitStamina.Clear();
        Work.Clear();
        NextSample = 0;
        ResetCombat();
        ResetEvents();
        SecondaryDamage = false;
        InternalHealing = 0;
        ClaimedAbility = false;
        ReleaseFrame = -1;
        BodyArmorExplosion.Current = null;
    }
    internal static void Maintain(GameWorld? world)
    {
        if (world is null)
            return;
        var now = Time.time;
        if (Sampled.Count == 0 || now < NextSample)
            return;
        NextSample = now + .1f;
        Work.Clear();
        Work.AddRange(Sampled.Values);
        foreach (var s in Work)
        {
            if (!PlayerRefresh.CanObserve(s.Player))
            {
                Forget(s.Player);
                continue;
            }
            try
            {
                Sample(s, now);
            }
            catch (Exception ex)
            {
                if (now >= s.ErrorAt)
                {
                    s.ErrorAt = now + 30;
                    Plugin.LogSource.LogWarning($"EFB body armor {s.Effect}: {ex.Message}");
                }
            }
        }
        Work.Clear();
    }
    internal static void Changed(State s)
    {
        if (Get(s.Player) == s)
            PlayerRefresh.Firearm(s.Player, "body armor effect");
    }
    internal static void Notice(State s, string detail)

    {
        if (s.Human)
            EffectStatusModel.Notify(s.Player.ProfileId, "armor:" + s.Item.Id, s.Roll.Definition.ShortName, Time.time, detail);
    }
    internal static float Health(State s, EBodyPart part = EBodyPart.Common)

    {
        var hp = s.Player.ActiveHealthController.GetBodyPartHealth(part, false);
        return hp.Maximum > 0 ? hp.Current / hp.Maximum : 0;
    }
    internal static float Durability(State s)
    {
        float current = 0, maximum = 0;
        foreach (var armor in s.Sections)
        {
            var r = armor.Repairable;
            current += r.Durability;
            maximum += r.MaxDurability;
        }
        return maximum > 0 ? current / maximum : 0;
    }
}
