using System.Security.Cryptography;
using System.Text;
using EscapeFromBorderlands.Shared;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Utils.Cloners;

namespace EscapeFromBorderlands.Server;

// Upgrade only a legendary carrier and private copies of its supplied sections.
// Existing plate filters remain valid, including ordinary replacement plates.
internal static class BodyArmorTemplates
{
    private readonly record struct Section(MongoId Source, MongoId Target, double Scale);
    private static readonly Dictionary<MongoId, Dictionary<string, Section>> Sections = [];
    private static readonly Dictionary<MongoId, double> Durability = [];
    private static readonly HashSet<string> Internal = new(StringComparer.Ordinal);
    internal static bool IsSection(string id) => Internal.Contains(id);

    internal static void Apply(TemplateItem armor, VariantDefinition definition, Dictionary<MongoId, TemplateItem> items,
        ICloner cloner, Action<MongoId, MongoId> copyLocale)
    {
        if (definition.BodyArmorEffect is not { } design || armor.Properties is not { } props)
            return;
        var effect = (ArmorEffect)design.Code;
        var scale = effect == ArmorEffect.JuggernautArmor ? 3d : effect == ArmorEffect.UberCharge ? 2d : 1d;
        Durability[armor.Id] = scale;
        if (effect is ArmorEffect.UberCharge or ArmorEffect.RagnorokCalls)
            Penalties(props, 0);
        if (effect == ArmorEffect.JuggernautArmor)
            Penalties(props, 2);
        if (scale == 1)
            return;
        ScaleTemplate(props, scale);
        if (props.ArmorClass is > 0)
            props.ArmorClass = 6;
        var family = definition.IsMysteryFleaOffer ? definition.FleaRevealTemplateId : definition.TemplateId;
        var map = Sections[armor.Id] = new(StringComparer.Ordinal);
        foreach (var slot in props.Slots ?? [])
            foreach (var filter in slot.Properties?.Filters ?? [])
            {
                if (filter.Plate is not { } source || string.IsNullOrEmpty(slot.Name) ||
                    !items.TryGetValue(source, out var original) || original.Properties?.ArmorClass is not > 0)
                    continue;
                var id = new MongoId(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                    $"efb:body-armor-section:{family}:{slot.Name}:{source}")))[..24].ToLowerInvariant());
                if (!items.ContainsKey(id))
                {
                    var copy = cloner.Clone(original)!;
                    copy.Id = id;
                    ScaleTemplate(copy.Properties!, scale);
                    if (effect == ArmorEffect.UberCharge || !slot.Name.EndsWith("_plate", StringComparison.OrdinalIgnoreCase))
                        copy.Properties!.ArmorClass = 6;
                    copy.Properties!.CanSellOnRagfair = copy.Properties.CanRequireOnRagfair = false;
                    items.Add(id, copy);
                    Internal.Add(id.ToString());
                    copyLocale(source, id);
                }
                filter.Plate = id;
                filter.Filter ??= [];
                filter.Filter.Add(id);
                map[slot.Name] = new(source, id, scale);
            }
    }

    private static void Penalties(TemplateItemProperties props, double factor)
    {
        props.SpeedPenaltyPercent *= factor;
        props.WeaponErgonomicPenalty *= factor;
        props.MousePenalty *= factor;
    }
    private static void ScaleTemplate(TemplateItemProperties props, double factor)
    {
        props.MaxDurability *= factor;
        props.Durability *= factor;
    }
    internal static void ConvertItem(Item root, MongoId target, IEnumerable<Item> contents)
    {
        var previous = root.Template;
        if (previous == target)
            return;
        var oldScale = Durability.GetValueOrDefault(previous, 1);
        var newScale = Durability.GetValueOrDefault(target, 1);
        root.Template = target;
        ScaleInstance(root, newScale / oldScale);
        if (!Sections.TryGetValue(target, out var sections))
            return;
        var parent = root.Id.ToString();
        foreach (var child in contents)
            if (child.ParentId == parent && child.SlotId is { } slot && sections.TryGetValue(slot, out var section) &&
                child.Template == section.Source)
            {
                child.Template = section.Target;
                ScaleInstance(child, section.Scale);
            }
    }
    private static void ScaleInstance(Item item, double factor)
    {
        if (factor != 1 && item.Upd is { Repairable: { } repair } upd)
            item.Upd = upd with
            {
                Repairable = repair with
                {
                    Durability = repair.Durability * factor,
                    MaxDurability = repair.MaxDurability * factor
                }
            };
    }
}
