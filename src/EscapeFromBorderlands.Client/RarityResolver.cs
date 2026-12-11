using Magazine = MagazineItemClass;
using System;
using System.Collections.Generic;
using System.Linq;
using EFT.InventoryLogic;

namespace EscapeFromBorderlands.Client;

internal static partial class RarityResolver
{
    private static readonly object Sync = new();
    private static readonly LegendaryCatalog Catalog = LegendaryCatalog.Load();
    private static readonly Dictionary<string, VariantDefinition> Definitions = Catalog.Variants.ToDictionary(definition => definition.TemplateId, StringComparer.Ordinal);
    private static readonly Dictionary<string, string> MasterySources = Catalog.Variants.Where(definition => !definition.IsMysteryFleaOffer).Concat(Catalog.LegacyAliases).ToDictionary(definition => definition.TemplateId, definition => definition.SourceTemplateId, StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ShotRoll> RollsByInstance = new(StringComparer.Ordinal);
    private static readonly List<(string Id, ShotRoll Roll)> PendingRollLogs = new(32);
    private static readonly HashSet<string> LoggedInstances = new(StringComparer.Ordinal);
    public static int DefinitionCount => Definitions.Values.Select(d => !string.IsNullOrEmpty(d.FleaRevealTemplateId) ? d.FleaRevealTemplateId : string.IsNullOrEmpty(d.StorageFamilyId) ? d.TemplateId : d.StorageFamilyId).Distinct(StringComparer.Ordinal).Count();
    public static int CatalogRevision => Catalog.CatalogRevision;

    internal static string SourceTemplateForMastery(string templateId) => MasterySources.TryGetValue(templateId, out var sourceId) ? sourceId : templateId;
    public static void ResetSession()
    {
        lock (Sync)
        {
            try
            {
                foreach (var log in PendingRollLogs)
                    Plugin.LogSource.LogInfo($"{log.Roll.Tier} roll for {log.Id}: {string.Join(", ", log.Roll.AffixDescriptions)}");
            }
            finally
            {
                RollsByInstance.Clear();
                LoggedInstances.Clear();
                PendingRollLogs.Clear();
            }
        }
    }

    public static ShotRoll? Resolve(Item? weapon)
    {
        if (weapon is null || !Definitions.TryGetValue(weapon.StringTemplateId, out var definition))
        {
            return null;
        }

        return Resolve(weapon, definition);
    }

    internal static ShotRoll Resolve(Item weapon, VariantDefinition definition)
    {
        if (RollsByInstance.TryGetValue(weapon.Id, out var existing) && existing.Definition.TemplateId == definition.TemplateId)
            return existing;
        lock (Sync)
        {
            if (RollsByInstance.TryGetValue(weapon.Id, out var cached) && cached.Definition.TemplateId == definition.TemplateId)
            {
                return cached;
            }

            var roll = RollProcedural(weapon.Id, definition);
            if (definition.EffectKind != "procedural")
            {
                roll.Text.Insert(0, definition.EffectText);
            }

            RollsByInstance[weapon.Id] = roll;
            return roll;
        }
    }

    public static bool TryGetDefinition(Item? weapon, out VariantDefinition definition)
    {
        if (weapon is not null && Definitions.TryGetValue(weapon.StringTemplateId, out definition!))
        {
            return true;
        }

        definition = null!;
        return false;
    }

    public static void LogRollOnce(Item weapon, ShotRoll roll)
    {
        lock (Sync)
        {
            if (PendingRollLogs.Count < 32 && LoggedInstances.Add(weapon.Id))
                PendingRollLogs.Add((weapon.Id, roll));
        }
    }

    private static ShotRoll RollProcedural(string instanceId, VariantDefinition definition)
    {
        if (definition.IsMysteryFleaOffer)
        {
            var preview = new ShotRoll(definition, "#FF9D28");
            for (var i = 0; i < 4; i++)
                preview.Text.Add("????");
            if (definition.GrenadeChargesPerRaid > 0)
                ApplyGrenadeSignature(preview);
            return preview;
        }

        var rng = new StableRandom(Fnv1a(instanceId + ":" + definition.TemplateId));
        if (definition.IsBodyArmor)
            return RollBodyArmor(rng, definition);
        if (definition.GrenadeChargesPerRaid > 0)
            return RollGrenade(rng, definition);
        if (definition.IsEarpiece)
            return RollEarpiece(rng, definition);
        if (definition.IsHeadwear)
            return RollHeadwear(rng, definition);
        if (definition.IsEyewear)
            return RollEyewear(rng, definition);
        if (definition.ChestRigEffect is not null)
            return RollChestRig(rng, definition);
        if (definition.BackpackEffect is not null)
            return RollBackpack(rng, definition);
        if (definition.MeleeEffect is not null)
            return RollMelee(rng, definition);
        Span<int> available = stackalloc int[]
        {
            0,
            1,
            2,
            3,
            4,
            5,
            6,
            7,
            8
        };
        var availableCount = available.Length;
        var roll = new ShotRoll(definition, "#FF9D28");
        float NextFivePercent(int minimum, int maximum)
        {
            var first = (int)Math.Ceiling(minimum / 5d) * 5;
            var last = (int)Math.Floor(maximum / 5d) * 5;
            var steps = Math.Max(1, (last - first) / 5 + 1);
            return (first + rng.Next(steps) * 5) / 100f;
        }

        for (var index = 0; index < definition.AffixCount && availableCount > 0; index++)
        {
            var selection = rng.Next(availableCount);
            var affix = available[selection];
            available.Slice(selection + 1, availableCount - selection - 1).CopyTo(available.Slice(selection));
            availableCount--;
            switch (affix)
            {
                case 0:
                    {
                        var bonus = NextFivePercent(15, 30);
                        roll.DamageMultiplier *= 1f + bonus;
                        roll.Text.Add("Heavy-Hitting +{0:P0} damage", bonus);
                        break;
                    }

                case 1:
                    {
                        var bonus = NextFivePercent(15, 25);
                        roll.VelocityMultiplier *= 1f + bonus;
                        roll.Text.Add("Accelerated +{0:P0} projectile velocity", bonus);
                        break;
                    }

                case 2:
                    {
                        var bonus = NextFivePercent(10, 20);
                        roll.PenetrationMultiplier *= 1f + bonus;
                        roll.Text.Add("Piercing +{0:P0} penetration", bonus);
                        break;
                    }

                case 3:
                    {
                        var bonus = NextFivePercent(20, 35);
                        roll.RicochetChanceBonus += bonus;
                        roll.Text.Add("Trickshot +{0:P0} natural ricochet chance", bonus);
                        break;
                    }

                case 4:
                    {
                        var bonus = NextFivePercent(15, 30);
                        roll.FragmentationChanceBonus += bonus;
                        roll.Text.Add("Splintering +{0:P0} fragmentation chance", bonus);
                        break;
                    }

                case 5:
                    {
                        var reduction = NextFivePercent(15, 25);
                        roll.RecoilDeltaModifier -= reduction;
                        roll.Text.Add("Stabilized −{0:P0} vertical and horizontal recoil", reduction);
                        break;
                    }

                case 6:
                    {
                        var bonus = NextFivePercent(15, 25);
                        roll.ErgonomicsDeltaModifier += bonus;
                        roll.Text.Add("Responsive +{0:P0} ergonomics", bonus);
                        break;
                    }

                case 7:
                    {
                        var bonus = NextFivePercent(15, 25);
                        roll.CenterOfImpactDeltaModifier -= bonus;
                        roll.Text.Add("Precise −{0:P0} shot dispersion", bonus);
                        break;
                    }

                case 8:
                    {
                        var bonus = NextFivePercent(10, 20);
                        roll.FireRateMultiplier *= 1f + bonus;
                        roll.Text.Add("Rapid +{0:P0} fire rate", bonus);
                        break;
                    }
            }
        }

        return roll;
    }

    private static ShotRoll RollGrenade(StableRandom rng, VariantDefinition definition)
    {
        var roll = new ShotRoll(definition, "#FF9D28");
        float Pick(int lo, int hi) => (lo + rng.Next((hi - lo) / 5 + 1) * 5) / 100f;
        // Preserve Encore's existing seed sequence and 4 bonus types for saved copies.
        if (definition.RuntimeKey == "GR26")
        {
            var damage = Pick(15, 30);
            roll.GrenadeDamageMultiplier = 1f + damage;
            roll.Text.Add("Heavy Payload +{0:P0} blast damage", damage);
            var radius = Pick(10, 20);
            roll.GrenadeRadiusMultiplier = 1f + radius;
            roll.Text.Add("Wide Blast +{0:P0} explosion radius", radius);
            var fragments = Pick(20, 40);
            roll.GrenadeFragmentMultiplier = 1f + fragments;
            roll.Text.Add("Packed Shrapnel +{0:P0} fragments", fragments);
            var distance = Pick(15, 30);
            roll.GrenadeThrowDistanceMultiplier = 1f + distance;
            roll.Text.Add("Long Toss +{0:P0} throwing distance", distance);
        }
        else
        {
            Span<int> pool = definition.GrenadeCategory == "smoke" ? stackalloc int[]
            {
                3,
                5,
                6,
                9,
                10,
                11
            }

            : definition.GrenadeCategory == "flash" ? stackalloc int[]
            {
                3,
                5,
                6,
                7,
                8
            }

            : stackalloc int[]
            {
                0,
                1,
                2,
                3,
                4,
                5,
                6,
                12
            };
            var poolCount = pool.Length;
            var replacement = -1;
            for (var i = 0; i < 4; i++)
            {
                var selected = rng.Next(poolCount);
                var bonus = pool[selected];
                pool.Slice(selected + 1, poolCount - selected - 1).CopyTo(pool.Slice(selected));
                poolCount--;
                switch (bonus)
                {
                    case 0:
                        var damage = Pick(15, 30);
                        roll.GrenadeDamageMultiplier *= 1f + damage;
                        roll.Text.Add("Heavy Payload +{0:P0} blast damage", damage);
                        break;
                    case 1:
                        var radius = Pick(10, 20);
                        roll.GrenadeRadiusMultiplier *= 1f + radius;
                        roll.Text.Add("Wide Blast +{0:P0} explosion radius", radius);
                        break;
                    case 2:
                        var fragments = Pick(20, 40);
                        roll.GrenadeFragmentMultiplier *= 1f + fragments;
                        roll.Text.Add("Packed Shrapnel +{0:P0} fragments", fragments);
                        break;
                    case 3:
                        var distance = Pick(15, 30);
                        roll.GrenadeThrowDistanceMultiplier *= 1f + distance;
                        roll.Text.Add("Long Toss +{0:P0} throwing distance", distance);
                        break;
                    case 4:
                        var flesh = Pick(10, 25);
                        roll.GrenadeFragmentDamageMultiplier *= 1f + flesh;
                        roll.Text.Add("Sharp Fragments +{0:P0} fragment damage", flesh);
                        break;
                    case 5:
                        var draw = Pick(20, 40);
                        roll.GrenadeDrawSpeedMultiplier *= 1f + draw;
                        roll.Text.Add("Quick Draw +{0:P0} grenade draw speed", draw);
                        break;
                    case 6:
                        var speed = Pick(15, 30);
                        roll.GrenadeThrowSpeedMultiplier *= 1f + speed;
                        roll.Text.Add("Fast Release +{0:P0} throw animation speed", speed);
                        break;
                    case 7:
                        var duration = Pick(15, 30);
                        roll.GrenadeFlashDurationMultiplier *= 1f + duration;
                        roll.Text.Add("Lingering Flash +{0:P0} flash duration", duration);
                        break;
                    case 8:
                        var flash = Pick(10, 25);
                        roll.GrenadeFlashRadiusMultiplier *= 1f + flash;
                        roll.Text.Add("Wide Flash +{0:P0} effective flash radius", flash);
                        break;
                    case 9:
                        var smokeTime = Pick(20, 40);
                        roll.GrenadeSmokeDurationMultiplier *= 1f + smokeTime;
                        roll.Text.Add("Lasting Screen +{0:P0} smoke duration", smokeTime);
                        break;
                    case 10:
                        var size = Pick(15, 30);
                        roll.GrenadeSmokeSizeMultiplier *= 1f + size;
                        roll.Text.Add("Broad Screen +{0:P0} smoke cloud size", size);
                        break;
                    case 11:
                        var deploy = Pick(20, 40);
                        if (definition.RuntimeKey == "GR59")
                        {
                            replacement = roll.Text.Count;
                            roll.Text.Add("");
                        }
                        else
                        {
                            roll.GrenadeSmokeBuildTimeMultiplier *= 1f / (1f + deploy);
                            roll.Text.Add("Rapid Screen +{0:P0} smoke deployment speed", deploy);
                        }

                        break;
                    case 12:
                        roll.GrenadeDoorBreach = true;
                        roll.Text.Add("Door Breaching opens closed, unlocked swing doors within 3 metres");
                        break;
                }
            }

            if (replacement >= 0)
            {
                // Consume the original 4 selections and values first. Upgrade
                // only Pop Smoke's obsolete growth affix; keep its other rolls.
                Span<int> compatible = stackalloc int[8];
                var compatibleCount = 0;
                for (var k = 0; k < poolCount; k++)
                    if (pool[k] != 11)
                        compatible[compatibleCount++] = pool[k];
                var selected = compatible[rng.Next(compatibleCount)];
                DeferredRollText.Line text;
                switch (selected)
                {
                    case 3:
                        var distance = Pick(15, 30);
                        roll.GrenadeThrowDistanceMultiplier *= 1f + distance;
                        text = new DeferredRollText.Line("Long Toss +{0:P0} throwing distance", distance);
                        break;
                    case 5:
                        var draw = Pick(20, 40);
                        roll.GrenadeDrawSpeedMultiplier *= 1f + draw;
                        text = new DeferredRollText.Line("Quick Draw +{0:P0} grenade draw speed", draw);
                        break;
                    case 6:
                        var speed = Pick(15, 30);
                        roll.GrenadeThrowSpeedMultiplier *= 1f + speed;
                        text = new DeferredRollText.Line("Fast Release +{0:P0} throw animation speed", speed);
                        break;
                    case 9:
                        var duration = Pick(20, 40);
                        roll.GrenadeSmokeDurationMultiplier *= 1f + duration;
                        text = new DeferredRollText.Line("Lasting Screen +{0:P0} smoke duration", duration);
                        break;
                    case 10:
                        var size = Pick(15, 30);
                        roll.GrenadeSmokeSizeMultiplier *= 1f + size;
                        text = new DeferredRollText.Line("Broad Screen +{0:P0} smoke cloud size", size);
                        break;
                    default:
                        throw new InvalidOperationException("Missing compatible Pop Smoke replacement.");
                }

                roll.Text[replacement] = text;
            }
        }

        ApplyGrenadeSignature(roll);
        return roll;
    }

    private static void ApplyGrenadeSignature(ShotRoll roll)
    {
        switch (roll.Definition.RuntimeKey)
        {
            case "GR02":
                roll.GrenadeFragmentMultiplier *= 1.75f;
                break;
            case "GR06":
                roll.GrenadeFragmentMultiplier *= 2f;
                break;
            case "GR14":
                roll.GrenadeThrowDistanceMultiplier *= 2f;
                roll.GrenadeRadiusMultiplier *= 1.5f;
                break;
            case "GR15":
                roll.GrenadeRadiusMultiplier *= 4f;
                break;
            case "GR35":
                roll.GrenadeRadiusMultiplier *= 1.3f;
                break;
            case "GR40":
                roll.GrenadeThrowDistanceMultiplier *= 1.5f;
                break;
            case "GR51":
                roll.GrenadeFlashRadiusMultiplier *= 2f;
                break;
        }
    }

    private static ShotRoll RollEarpiece(StableRandom rng, VariantDefinition definition)
    {
        var roll = new ShotRoll(definition, "#FF9D28");
        Span<int> pool = stackalloc int[8];
        var poolCount = 0;
        for (var i = 0; i < 8; i++)
            if (i != 3 || definition.RuntimeKey != "EP09-2")
                pool[poolCount++] = i;
        float Pick(int lo, int hi) => (lo + rng.Next((hi - lo) / 5 + 1) * 5) / 100f;
        for (var i = 0; i < 4; i++)
        {
            var selected = rng.Next(poolCount);
            var type = pool[selected];
            pool.Slice(selected + 1, poolCount - selected - 1).CopyTo(pool.Slice(selected));
            poolCount--;
            var b = roll.Earpiece;
            switch (type)
            {
                case 0:
                    var range = Pick(5, 15);
                    b.Hearing *= 1f + range;
                    roll.Text.Add("Far Signal +{0:P0} hearing distance", range);
                    break;
                case 1:
                    var ambient = Pick(10, 25);
                    b.Ambient *= 1f - ambient;
                    roll.Text.Add("Noise Gate −{0:P0} environmental ambient volume to you", ambient);
                    break;
                case 2:
                    var self = Pick(10, 25);
                    b.SelfNoise *= 1f - self;
                    roll.Text.Add("Self Muffle −{0:P0} your own footstep and equipment volume to you", self);
                    break;
                case 3:
                    var contusion = Pick(15, 30);
                    b.Contusion *= 1f - contusion;
                    roll.Text.Add("Clear Head −{0:P0} grenade-induced contusion duration", contusion);
                    break;
                case 4:
                    var cost = Pick(10, 20);
                    b.AimCost *= 1f - cost;
                    roll.Text.Add("Steady Aim −{0:P0} aiming Arm Stamina cost", cost);
                    break;
                case 5:
                    var draw = Pick(10, 20);
                    b.Draw *= 1f + draw;
                    roll.Text.Add("Fast Hands +{0:P0} firearm draw speed", draw);
                    break;
                case 6:
                    var legs = Pick(10, 25);
                    b.LegRecovery *= 1f + legs;
                    roll.Text.Add("2nd Wind +{0:P0} Leg Stamina regeneration", legs);
                    break;
                case 7:
                    var aim = Pick(10, 20);
                    b.Aim *= 1f + aim;
                    roll.Text.Add("Quick Focus +{0:P0} aiming speed", aim);
                    break;
            }
        }

        return roll;
    }

    private static ShotRoll RollEyewear(StableRandom rng, VariantDefinition definition)
    {
        var roll = new ShotRoll(definition, "#FF9D28");
        // 20/20 already prevents concussion: never spend one of its four bonuses on Clear Head.
        Span<int> choices = definition.RuntimeKey == "EW004" ? stackalloc int[]
        {
            1,
            2,
            3,
            4,
            5,
            6,
            7,
            8
        }

        : stackalloc int[]
        {
            0,
            1,
            2,
            3,
            4,
            5,
            6,
            7,
            8
        };
        var remaining = choices.Length;
        var bonus = new EyewearRoll();
        float Pick(int min, int max) => (min + rng.Next((max - min) / 5 + 1) * 5) / 100f;
        for (var i = 0; i < 4; i++)
        {
            var index = rng.Next(remaining);
            var kind = choices[index];
            choices[index] = choices[--remaining];
            switch (kind)
            {
                case 0:
                    bonus.Concussion = Pick(20, 30);
                    roll.Text.Add("Clear Head −{0:P0} concussion duration", bonus.Concussion);
                    break;
                case 1:
                    bonus.Flash = Pick(20, 30);
                    roll.Text.Add("Afterimage −{0:P0} flashbang blindness duration", bonus.Flash);
                    break;
                case 2:
                    bonus.Sway = Pick(10, 30);
                    roll.Text.Add("Steady Gaze −{0:P0} aiming sway", bonus.Sway);
                    break;
                case 3:
                    bonus.Aim = Pick(15, 25);
                    roll.Text.Add("Quick Focus +{0:P0} aiming speed", bonus.Aim);
                    break;
                case 4:
                    bonus.Arm = Pick(10, 30);
                    roll.Text.Add("Light on the Eyes −{0:P0} arm-stamina drain while aiming", bonus.Arm);
                    break;
                case 5:
                    bonus.Recoil = Pick(10, 15);
                    roll.Text.Add("Follow Through −{0:P0} recoil while aiming", bonus.Recoil);
                    break;
                case 6:
                    bonus.Hip = Pick(15, 25);
                    roll.Text.Add("Close Focus −{0:P0} hip-fire spread while stationary", bonus.Hip);
                    break;
                case 7:
                    bonus.MovingSway = Pick(20, 30);
                    roll.Text.Add("Moving Picture −{0:P0} aiming sway while walking", bonus.MovingSway);
                    break;
                case 8:
                    bonus.Search = Pick(25, 50);
                    roll.Text.Add("Keen Appraiser +{0:P0} search speed", bonus.Search);
                    break;
            }
        }

        roll.Eyewear = bonus;
        return roll;
    }

    private static ShotRoll RollHeadwear(StableRandom rng, VariantDefinition definition)
    {
        var roll = new ShotRoll(definition, "#FF9D28");
        Span<int> choices = stackalloc int[9];
        var choicesCount = definition.WeaponClass == "armoredHeadwear" ? 9 : 6;
        for (var i = 0; i < choicesCount; i++)
            choices[i] = i;
        var bonus = new HeadwearRoll();
        float Pick(int min, int max) => (min + rng.Next((max - min) / 5 + 1) * 5) / 100f;
        for (var i = 0; i < 4; ++i)
        {
            var index = rng.Next(choicesCount);
            var kind = choices[index];
            choices.Slice(index + 1, choicesCount - index - 1).CopyTo(choices.Slice(index));
            choicesCount--;
            switch (kind)
            {
                case 0:
                    bonus.Camera = Pick(20, 35);
                    roll.Text.Add("Braced Neck −{0:P0} damage camera kick", bonus.Camera);
                    break;
                case 1:
                    bonus.Freelook = .20f;
                    roll.Text.Add("Peripheral Vision +20% freelook angle");
                    break;
                case 2:
                    bonus.Search = Pick(20, 40);
                    roll.Text.Add("Quick Study +{0:P0} search speed", bonus.Search);
                    break;
                case 3:
                    bonus.Lean = Pick(15, 25);
                    roll.Text.Add("Quick Lean +{0:P0} lean speed", bonus.Lean);
                    break;
                case 4:
                    bonus.Stance = Pick(15, 25);
                    roll.Text.Add("Quick Duck +{0:P0} stance transition speed", bonus.Stance);
                    break;
                case 5:
                    bonus.Sprint = Pick(15, 25);
                    roll.Text.Add("Snap Ready +{0:P0} sprint-to-ready speed", bonus.Sprint);
                    break;
                case 6:
                    bonus.Blunt = Pick(10, 20);
                    roll.Text.Add("Impact Liner −{0:P0} blunt HP damage from bullets stopped by this helmet", bonus.Blunt);
                    break;
                case 7:
                    bonus.Durability = Pick(15, 30);
                    roll.Text.Add("Reinforced Shell −{0:P0} helmet durability loss from impacts", bonus.Durability);
                    break;
                case 8:
                    bonus.Ricochet = Pick(5, 15);
                    roll.Text.Add("Glancing Blow +{0:P0} to this helmet’s existing ricochet chance", bonus.Ricochet);
                    break;
            }
        }

        roll.Headwear = bonus;
        return roll;
    }

    private static ShotRoll RollMelee(StableRandom rng, VariantDefinition definition)
    {
        var roll = new ShotRoll(definition, "#FF9D28");
        Span<int> available = stackalloc int[]
        {
            0,
            1,
            2,
            3,
            4,
            5
        };
        var availableCount = available.Length;
        for (var i = 0; i < definition.AffixCount && availableCount > 0; i++)
        {
            var selected = rng.Next(availableCount);
            var affix = available[selected];
            available.Slice(selected + 1, availableCount - selected - 1).CopyTo(available.Slice(selected));
            availableCount--;
            var bonus = (affix < 2 ? 15 + rng.Next(4) * 5 : 10 + rng.Next(3) * 5) / 100f;
            switch (affix)
            {
                case 0:
                    roll.MeleeSlashMultiplier *= 1f + bonus;
                    roll.Text.Add("+{0:P0} slash damage", bonus);
                    break;
                case 1:
                    roll.MeleeStabMultiplier *= 1f + bonus;
                    roll.Text.Add("+{0:P0} stab damage", bonus);
                    break;
                case 2:
                    roll.MeleeAttackSpeedMultiplier *= 1f + bonus;
                    roll.Text.Add("+{0:P0} melee attack speed", bonus);
                    break;
                case 3:
                    roll.MeleeReachMultiplier *= 1f + bonus;
                    roll.Text.Add("+{0:P0} melee reach", bonus);
                    break;
                case 4:
                    roll.PenetrationMultiplier *= 1f + bonus;
                    roll.Text.Add("+{0:P0} melee penetration", bonus);
                    break;
                case 5:
                    roll.MeleeSwapMultiplier *= 1f + bonus;
                    roll.Text.Add("+{0:P0} draw and holster speed for this melee weapon", bonus);
                    break;
            }
        }

        return roll;
    }

    private static uint Fnv1a(string value)
    {
        const uint offset = 2166136261;
        const uint prime = 16777619;
        var hash = offset;
        foreach (var character in value)
        {
            hash ^= character;
            hash *= prime;
        }

        return hash == 0 ? offset : hash;
    }

    private static ShotRoll RollChestRig(StableRandom rng, VariantDefinition definition)
    {
        var roll = new ShotRoll(definition, "#FF9D28");
        Span<int> pool = stackalloc int[11];
        var poolCount = 0;
        for (var i = 0; i < 11; i++)
            if (i != 10 || definition.ChestRigEffect!.HasTurningPenalty)
                pool[poolCount++] = i;
        var count = 4;
        if (definition.StorageRows > 0)
        {
            roll.Text.Add("Expanded Pouch +1 row in the largest original compartment");
            count--;
        }

        if (definition.StorageColumns > 0)
        {
            roll.Text.Add("Widened Pouch +1 column in the largest original compartment");
            count--;
        }

        float Pick(int lo, int hi) => (lo + rng.Next((hi - lo) / 5 + 1) * 5) / 100f;
        for (var i = 0; i < count; i++)
        {
            var selected = rng.Next(poolCount);
            var boon = pool[selected];
            pool.Slice(selected + 1, poolCount - selected - 1).CopyTo(pool.Slice(selected));
            poolCount--;
            var b = roll.ChestRig;
            switch (boon)
            {
                case 0:
                    var reload = Pick(10, 20);
                    b.Reload += reload;
                    roll.Text.Add("Quick Reload +{0:P0} reload speed", reload);
                    break;
                case 1:
                    var swap = Pick(10, 20);
                    b.Swap += swap;
                    roll.Text.Add("Fast Hands +{0:P0} firearm switching speed", swap);
                    break;
                case 2:
                    var aim = Pick(5, 10);
                    b.Aim += aim;
                    roll.Text.Add("Ready Position +{0:P0} aiming speed", aim);
                    break;
                case 3:
                    var ergo = Pick(10, 20);
                    b.Ergonomics += ergo;
                    roll.Text.Add("Comfortable Fit +{0:P0} ergonomics", ergo);
                    break;
                case 4:
                    var recoil = Pick(5, 10);
                    b.Recoil -= recoil;
                    roll.Text.Add("Braced Shooting −{0:P0} recoil", recoil);
                    break;
                case 5:
                    var mag = Pick(20, 35);
                    b.MagazineCheck += mag;
                    roll.Text.Add("Magazine Drill +{0:P0} magazine-check speed", mag);
                    break;
                case 6:
                    var chamber = Pick(20, 35);
                    b.ChamberCheck += chamber;
                    roll.Text.Add("Chamber Drill +{0:P0} chamber-check speed", chamber);
                    break;
                case 7:
                    var pack = Pick(20, 35);
                    b.Packing += pack;
                    roll.Text.Add("Efficient Packing +{0:P0} manual ammunition packing speed", pack);
                    break;
                case 8:
                    var arms = Pick(10, 20);
                    b.AimCost -= arms;
                    roll.Text.Add("Supported Arms −{0:P0} aiming Arm Stamina drain", arms);
                    break;
                // Retain the old random draw so existing items keep their other boon selections and values.
                case 9:
                    _ = Pick(15, 30);
                    b.Movement = 1.1f;
                    roll.Text.Add("Lightweight Construction +10% movement speed");
                    break;
                case 10:
                    b.RemoveTurningPenalty = true;
                    roll.Text.Add("Flexible Harness removes this chest piece's turning penalty");
                    break;
            }
        }

        return roll;
    }

    private static ShotRoll RollBackpack(StableRandom rng, VariantDefinition definition)
    {
        var roll = new ShotRoll(definition, "#FF9D28");
        Span<int> pool = stackalloc int[]
        {
            0,
            1,
            2,
            3,
            4,
            5,
            6,
            7
        };
        var poolCount = pool.Length;
        var count = 4;
        // Layout choices are weighted like a four-of-ten draw. Conditional on
        // that layout, choose the remaining distinct boons from the original
        // eight; the server template already owns the permanent dimensions.
        const string compartment = "largest compartment";
        if (definition.StorageRollVersion > 0)
        {
            if (definition.StorageRows > 0)
            {
                roll.Backpack.ExtraRows = definition.StorageRows;
                roll.Text.Add(definition.StorageRows == 1 ? "Expanded Storage +{0} row in the {1}" : "Expanded Storage +{0} rows in the {1}", definition.StorageRows, compartment);
                count--;
            }

            if (definition.StorageColumns > 0)
            {
                roll.Backpack.ExtraColumns = definition.StorageColumns;
                roll.Text.Add(definition.StorageColumns == 1 ? "Widened Storage +{0} column in the {1}" : "Widened Storage +{0} columns in the {1}", definition.StorageColumns, compartment);
                count--;
            }
        }

        float Pick(int lo, int hi) => (lo + rng.Next((hi - lo) / 5 + 1) * 5) / 100f;
        for (var n = 0; n < count; n++)
        {
            var ix = rng.Next(poolCount);
            var boon = pool[ix];
            pool.Slice(ix + 1, poolCount - ix - 1).CopyTo(pool.Slice(ix));
            poolCount--;
            var b = roll.Backpack;
            switch (boon)
            {
                // Keep one RNG draw per replaced boon: unrelated rolls remain stable on existing items.
                case 0:
                    _ = Pick(15, 30);
                    b.Movement = 1.1f;
                    roll.Text.Add("Light Frame +10% movement speed");
                    break;
                case 1:
                    var cargo = Pick(10, 15);
                    b.Ergonomics = 1f + cargo;
                    roll.Text.Add("Balanced Cargo +{0:P0} ergonomics", cargo);
                    break;
                case 2:
                    var load = Pick(10, 20);
                    b.StaminaCapacity = 1f + load;
                    roll.Text.Add("Load Harness +{0:P0} maximum Arm and Leg Stamina", load);
                    break;
                case 3:
                    var search = Pick(15, 30);
                    b.SearchTime = 1f - search;
                    roll.Text.Add("Quick Search −{0:P0} item reveal time while searching", search);
                    break;
                case 4:
                    var sprint = Pick(10, 20);
                    b.SprintCost = 1f - sprint;
                    roll.Text.Add("Long Haul −{0:P0} sprint Leg Stamina cost", sprint);
                    break;
                case 5:
                    var recover = Pick(15, 30);
                    b.LegRecovery = 1f + recover;
                    roll.Text.Add("Second Breath +{0:P0} Leg Stamina recovery", recover);
                    break;
                case 6:
                    var aim = Pick(10, 20);
                    b.AimCost = 1f - aim;
                    roll.Text.Add("Steady Shoulders −{0:P0} aiming Arm Stamina cost", aim);
                    break;
                case 7:
                    var noise = Pick(10, 20);
                    b.MovementNoise = 1f - noise;
                    roll.Text.Add("Soft Step −{0:P0} movement noise", noise);
                    break;
            }
        }

        return roll;
    }

    internal sealed class ShotRoll
    {
        public ShotRoll(VariantDefinition definition, string tier, string colorHex)
        {
            Definition = definition;
            Text = new DeferredRollText(tier, legendary: false);
            ColorHex = colorHex;
        }

        internal ShotRoll(VariantDefinition definition, string colorHex)
        {
            Definition = definition;
            Text = new DeferredRollText(definition.DisplayName, legendary: true);
            ColorHex = colorHex;
        }

        public VariantDefinition Definition
        {
            get;
        }
        public string Tier => Text.Tier;
        public string ColorHex
        {
            get;
        }
        public BackpackBoons Backpack { get; } = new();
        public ChestRigBoons ChestRig { get; } = new();
        public EarpieceBoons Earpiece { get; } = new();
        internal HeadwearRoll Headwear
        {
            get; set;
        }
        internal EyewearRoll Eyewear
        {
            get; set;
        }
        internal BodyArmorRoll BodyArmor
        {
            get; set;
        }
        public float GrenadeDamageMultiplier { get; set; } = 1f;
        public float GrenadeRadiusMultiplier { get; set; } = 1f;
        public float GrenadeFragmentMultiplier { get; set; } = 1f;
        public float GrenadeThrowDistanceMultiplier { get; set; } = 1f;
        public float GrenadeFragmentDamageMultiplier { get; set; } = 1f;
        public float GrenadeDrawSpeedMultiplier { get; set; } = 1f;
        public float GrenadeThrowSpeedMultiplier { get; set; } = 1f;
        public float GrenadeFlashDurationMultiplier { get; set; } = 1f;
        public float GrenadeFlashRadiusMultiplier { get; set; } = 1f;
        public float GrenadeSmokeDurationMultiplier { get; set; } = 1f;
        public float GrenadeSmokeSizeMultiplier { get; set; } = 1f;
        public float GrenadeSmokeBuildTimeMultiplier { get; set; } = 1f;
        public bool GrenadeDoorBreach
        {
            get; set;
        }
        public float DamageMultiplier { get; set; } = 1f;
        public float VelocityMultiplier { get; set; } = 1f;
        public float PenetrationMultiplier { get; set; } = 1f;
        public float RicochetChanceBonus
        {
            get; set;
        }
        public float FragmentationChanceBonus
        {
            get; set;
        }
        public float RecoilDeltaModifier
        {
            get; set;
        }
        public float ErgonomicsDeltaModifier
        {
            get; set;
        }
        public float CenterOfImpactDeltaModifier
        {
            get; set;
        }
        public float FireRateMultiplier { get; set; } = 1f;
        public float MeleeSlashMultiplier { get; set; } = 1f;
        public float MeleeStabMultiplier { get; set; } = 1f;
        public float MeleeAttackSpeedMultiplier { get; set; } = 1f;
        public float MeleeReachMultiplier { get; set; } = 1f;
        public float MeleeSwapMultiplier { get; set; } = 1f;
        internal DeferredRollText Text
        {
            get;
        }
        public List<string> AffixDescriptions => Text.Lines;

        internal ShotRoll GrenadeSnapshot() => (ShotRoll)MemberwiseClone();
        private string? _descriptionBlock;
        private string? _headwearBinding;
        private string? _bodyArmorBinding;
        public string BuildDescriptionBlock()
        {
            if (Definition.IsBodyArmor && _bodyArmorBinding != BodyArmorSettings.Label)
            {
                _bodyArmorBinding = BodyArmorSettings.Label;
                _descriptionBlock = null;
            }
            if (Definition.IsHeadwear && _headwearBinding != HeadwearSettings.Label)
            {
                _headwearBinding = HeadwearSettings.Label;
                _descriptionBlock = null;
            }

            return _descriptionBlock ??= $"<b><color={ColorHex}>{Tier.ToUpperInvariant()}</color></b>\n" + "• " + string.Join("\n• ", AffixDescriptions.Select(line => line == Definition.EffectText ? "<color=#66D9EF>" + (Definition.IsHeadwear ? HeadwearSettings.Describe(line) : Definition.IsBodyArmor ? BodyArmorSettings.Describe(line) : line) + "</color>" : "<color=#E6E6E6>" + line + "</color>")) + (Definition.IsMysteryFleaOffer ? "\n4 random bonuses are revealed when purchased." : string.Empty);
        }
    }

    private sealed class StableRandom
    {
        private uint _state;
        public StableRandom(uint seed) => _state = seed;
        public int Next(int exclusiveMaximum) => exclusiveMaximum <= 1 ? 0 : (int)(NextUInt() % (uint)exclusiveMaximum);
        public float NextFloat(float minimum, float maximum)
        {
            var unit = (NextUInt() & 0x00FFFFFFu) / 16777216f;
            return minimum + (maximum - minimum) * unit;
        }

        private uint NextUInt()
        {
            var value = _state;
            value ^= value << 13;
            value ^= value >> 17;
            value ^= value << 5;
            _state = value;
            return value;
        }
    }
}
