using System;

namespace EscapeFromBorderlands.Client;

internal static class RecoilLimit
{
    internal static float Apply(float delta, bool explicitZero = false) => explicitZero ? delta : Math.Max(-.99f, delta);
    internal static bool ExplicitZero(VariantDefinition? definition) => definition?.AllowsZeroRecoil == true;
}

