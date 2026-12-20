using System;
using System.Collections.Generic;

namespace EscapeFromBorderlands.Client;

internal static class FikaCoopRules
{
    internal static float Remaining(float durability, float wear, float incoming, float absorbed)
    {
        if (!(durability > 0 && wear > 0))
            return durability;
        var fraction = incoming > 0 ? Math.Clamp(absorbed / incoming, 0f, 1f) : 0f;
        return Math.Max(0, durability - wear * (1 - fraction));
    }

    internal static bool WaitForEarlierDrop(int next, int index, bool expired) => index > next && !expired;

    internal static bool SameLaunch(FikaMessage launch, FikaMessage impact, float now) =>
        launch.Kind == FikaEventKind.Launch && impact.Kind == FikaEventKind.Impact && launch.Expires > now &&
        launch.Id == impact.Id && launch.From == impact.From && launch.Item == impact.Item &&
        launch.Index == impact.Index && launch.Round == impact.Round && launch.Delay == impact.Delay;

    internal static bool ValidLoss(Dictionary<string, float>? losses)
    {
        if (losses == null)
            return true;
        if (losses.Count is < 1 or > 4)
            return false;
        foreach (var pair in losses)
            if (pair.Key.Length != 24 || !(pair.Value > 0 && pair.Value <= 1000))
                return false;
        return true;
    }
}
