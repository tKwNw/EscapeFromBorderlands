using SPTarkov.Server.Core.Models.Common;

namespace EscapeFromBorderlands.Server;

internal sealed partial class GrenadeSpawnPolicy
{
    internal Dictionary<MongoId, double> NativePool(Dictionary<MongoId, double> original,
        RarityConfiguration config, string pmcMethod, string role, bool isPmc)
    {
        var result = new Dictionary<MongoId, double>(original.Count);
        foreach (var pair in original)
            if (!AllIds.Contains(pair.Key.ToString()))
                result.Add(pair.Key, pair.Value);

        var fraction = CustomBotSpawning.UsesPostGeneration(role) ? 0d : config.BotFraction(pmcMethod, role, "grenades");
        // Post-generation owns most rolls. Keep native keys and one owned
        // dictionary on that route, including when all EFB entries are removed.
        if (fraction <= 0d)
            return result;

        // Preserve the shared policy's exact floating point arithmetic/order.
        var weights = result.ToDictionary(p => p.Key.ToString(), p => p.Value, StringComparer.Ordinal);
        foreach (var pair in CategorySpawnPolicy.Weights(weights, BySource, fraction, VariantWeights))
            result[new MongoId(pair.Key)] = pair.Value;
        return result;
    }
}
