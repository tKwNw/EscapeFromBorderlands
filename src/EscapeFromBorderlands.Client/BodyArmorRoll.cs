using System;
using EscapeFromBorderlands.Shared;

namespace EscapeFromBorderlands.Client;

internal struct BodyArmorRoll
{
    internal float Wear, Blunt, LegImpact, ArmImpact, Camera, Bleed, Fall;
    internal bool Movement, Ergonomics, Turning;
}

internal static partial class RarityResolver
{
    private static ShotRoll RollBodyArmor(StableRandom rng, VariantDefinition definition)
    {
        var roll = new ShotRoll(definition, "#FF9D28");
        var data = definition.BodyArmorEffect ?? throw new InvalidOperationException("Missing body armor definition.");
        var effect = (ArmorEffect)data.Code;
        Span<int> choices = stackalloc int[10];
        var remaining = 0;
        for (var kind = 0; kind < 10; kind++)
        {
            if (kind is >= 2 and <= 4 && effect is ArmorEffect.JuggernautArmor or ArmorEffect.UberCharge or ArmorEffect.RagnorokCalls)
                continue;
            if (kind == 2 && data.MovementPenalty == 0 || kind == 3 && data.ErgonomicPenalty == 0 || kind == 4 && data.TurningPenalty == 0)
                continue;
            // Blood Clot would reduce Change of Heart's healing, so it is not an applicable bonus.
            if (kind == 8 && effect == ArmorEffect.ChangeOfHeart)
                continue;
            choices[remaining++] = kind;
        }
        var bonus = new BodyArmorRoll();
        float Pick(int min, int max) => (min + 5 * rng.Next((max - min) / 5 + 1)) / 100f;
        for (var i = 0; i < 4; i++)
        {
            var selected = rng.Next(remaining);
            var kind = choices[selected];
            choices[selected] = choices[--remaining];
            switch (kind)
            {
                case 0:
                    bonus.Wear = Pick(10, 30);
                    roll.Text.Add("Hard Wearing −{0:P0} impact durability loss", bonus.Wear);
                    break;
                case 1:
                    bonus.Blunt = Pick(15, 25);
                    roll.Text.Add("Trauma Padding −{0:P0} blunt damage from stopped bullets", bonus.Blunt);
                    break;
                case 2:
                    bonus.Movement = true;
                    roll.Text.Add("Flexible Fit removes this armor's movement penalty");
                    break;
                case 3:
                    bonus.Ergonomics = true;
                    roll.Text.Add("Articulated Harness removes this armor's ergonomics penalty");
                    break;
                case 4:
                    bonus.Turning = true;
                    roll.Text.Add("Free Rotation removes this armor's turning penalty");
                    break;
                case 5:
                    bonus.LegImpact = Pick(20, 40);
                    roll.Text.Add("Shock Absorbers −{0:P0} leg stamina lost to hits", bonus.LegImpact);
                    break;
                case 6:
                    bonus.ArmImpact = Pick(20, 40);
                    roll.Text.Add("Firm Grip −{0:P0} arm stamina lost to hits", bonus.ArmImpact);
                    break;
                case 7:
                    bonus.Camera = Pick(10, 20);
                    roll.Text.Add("Steady Under Fire −{0:P0} incoming-hit camera kick", bonus.Camera);
                    break;
                case 8:
                    bonus.Bleed = .30f;
                    roll.Text.Add("Blood Clot −30% ongoing light and heavy bleed damage");
                    break;
                case 9:
                    bonus.Fall = Pick(15, 30);
                    roll.Text.Add("Soft Landing −{0:P0} ordinary fall damage", bonus.Fall);
                    break;
            }
        }
        roll.BodyArmor = bonus;
        return roll;
    }
}
