using EFT.Ballistics;
using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.InputSystem;
using EscapeFromBorderlands.Shared;
using HarmonyLib;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class BodyArmor
{
    private static bool ClaimedAbility;
    private static KeyCode ClaimedKey;
    private static int ReleaseFrame = -1;
    internal static void ProcessAbilityInput(List<ECommand> commands, InputCombination[]? bindings)
    {
        if (PlayerRefresh.ActiveWorld(Singleton<GameWorld>.Instance)?.MainPlayer is not { } p)
            return;
        if (ClaimedAbility && !BodyArmorSettings.IsHeld(ClaimedKey))
        {
            ClaimedAbility = false;
            ReleaseFrame = Time.frameCount;
        }
        if (!ClaimedAbility && ReleaseFrame != Time.frameCount && BodyArmorSettings.Pressed && !Cursor.visible && !p.IsInventoryOpened && Get(p) is { Human: true } s && s.Data.Manual)
        {
            ClaimedAbility = true;
            ClaimedKey = BodyArmorSettings.Shortcut.MainKey;
            if (s.Ready)
                Activate(s);
        }
        for (var i = commands.Count - 1; i >= 0; i--)
        {
            var command = commands[i];
            if (command == ECommand.QuickKnifeKick && CannotAttack(p))
            {
                if (Get(p) is { Effect: ArmorEffect.CocoonProtocol } cocoon)
                {
                    cocoon.Until = 0;
                    cocoon.Shield = 0;
                    Changed(cocoon);
                }
                else
                {
                    commands.RemoveAt(i);
                    continue;
                }
            }
            if (command is not (ECommand.PressThrowGrenade or ECommand.ThrowGrenade or ECommand.NextGrenadeStage))
                continue;
            if (CannotAttack(p))
            {
                commands.RemoveAt(i);
                continue;
            }
            if ((!ClaimedAbility && ReleaseFrame != Time.frameCount) || bindings is null)
                continue;
            foreach (var binding in bindings)
            {
                if (binding is not InputKeyCombination { InputKeys: { } keys } keyBinding || keyBinding.ecommand_0 != command ||
                    !Array.Exists(keys, key => key is InputKey input && input.Key == ClaimedKey))
                    continue;
                commands.RemoveAt(i);
                break;
            }
        }
    }
}
[HarmonyPatch(typeof(InputPreset), nameof(InputPreset.UpdateInput))]
internal static class BodyArmorAbilityInputPatch
{
    private static void Postfix(List<ECommand> commands, InputCombination[]? ____workingKeyCombinations) => BodyArmor.ProcessAbilityInput(commands, ____workingKeyCombinations);
}
