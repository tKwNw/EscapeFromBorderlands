using EFT.Ballistics;
using System;
using System.Collections.Generic;
using EFT;
using EFT.InventoryLogic;
using EscapeFromBorderlands.Shared;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

internal static partial class BodyArmor
{
    internal sealed class IncomingRound
    {
        internal int Ordinal; internal bool Counted; internal float Reflected;
    }
    internal sealed class IncomingRounds
    {
        internal readonly Dictionary<(Item? Weapon, int FireIndex, string Cartridge), IncomingRound> Records = new();
        internal readonly Queue<((Item? Weapon, int FireIndex, string Cartridge) Key, float At)> Order = new();
        internal IncomingRound Read(in DamageInfo hit, string cartridge)
        {
            var now = Time.time;
            while (Order.Count > 0 && (now - Order.Peek().At > 120 || Records.Count > 4096))
                Records.Remove(Order.Dequeue().Key);
            var key = (hit.Weapon, hit.FireIndex, cartridge);
            if (!Records.TryGetValue(key, out var round))

            {
                round = new IncomingRound();
                Records[key] = round;
                Order.Enqueue((key, now));
            }
            return round;
        }
    }
    private static IncomingRound? Round(State s, in DamageInfo hit, string cartridge) => hit.DamageType == EDamageType.Bullet &&
        s.Effect is ArmorEffect.SixIsTooMuch or ArmorEffect.NoU or ArmorEffect.LeadFurnace or ArmorEffect.BlackLedger
        ? (s.Incoming ??= new IncomingRounds()).Read(in hit, cartridge) : null;
}
