using System;

namespace EscapeFromBorderlands.Client;

// Presentation-only: callers filter completed status snapshots, never game state.
internal static class StatusVisibility
{
    internal static bool Allows(string key, bool guns, bool melee, bool backpacks, bool rigs, bool grenades = true, bool earpieces = true, bool headwear = true, bool eyewear = true, bool bodyArmor = true)
    {
        if (key.StartsWith("armor:", StringComparison.Ordinal))
            return bodyArmor;
        if (key.StartsWith("EW", StringComparison.Ordinal) || key.StartsWith("eyewear:", StringComparison.Ordinal) || key.StartsWith("eyewear-smoke:", StringComparison.Ordinal))
            return eyewear;
        if (key.StartsWith("HW", StringComparison.Ordinal))
            return headwear;
        if (key.StartsWith("earpiece:", StringComparison.Ordinal))
            return earpieces;
        if (key.StartsWith("grenade:", StringComparison.Ordinal) || key.StartsWith("grenade-buff:", StringComparison.Ordinal))
            return grenades;
        if (key.StartsWith("melee:", StringComparison.Ordinal))
            return melee;
        if (key.StartsWith("BP", StringComparison.Ordinal))
            return backpacks;
        if (key.StartsWith("rig:", StringComparison.Ordinal))
            return rigs;
        return guns;
    }
}
