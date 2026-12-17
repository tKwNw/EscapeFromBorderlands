using System;
using System.IO;
using System.Collections.Generic;
using System.Security.Cryptography;
using UnityEngine;

namespace EscapeFromBorderlands.Client;

// EFT keys GrenadeSyncPacket by a stable hash of WeaponSource.Id. Fika sends
// the exact pose and impulse, but not prewarm, frame time or a projectile ID.
internal static class FikaProjectileId
{
    // Reliable ordered throw events can repeat the same pose (especially AI).
    // Count only exact repeats, so missed unrelated throws never shift IDs.
    private static readonly Dictionary<string, int> Throws = new(StringComparer.Ordinal);
    internal static void Reset() => Throws.Clear();

    internal static string Throw(string item, Vector3 position, Quaternion rotation, Vector3 force)
    {
        using var stream = new MemoryStream(96);
        using var writer = new BinaryWriter(stream);
        writer.Write(item);
        writer.Write(position.x);
        writer.Write(position.y);
        writer.Write(position.z);
        writer.Write(rotation.x);
        writer.Write(rotation.y);
        writer.Write(rotation.z);
        writer.Write(rotation.w);
        writer.Write(force.x);
        writer.Write(force.y);
        writer.Write(force.z);
        var key = Digest(stream);
        Throws.TryGetValue(key, out var occurrence);
        Throws[key] = occurrence + 1;
        return occurrence == 0 ? key : Child(key, -occurrence);
    }

    internal static string Child(string parent, int index)
    {
        using var stream = new MemoryStream(40);
        using var writer = new BinaryWriter(stream);
        writer.Write(parent);
        writer.Write(index);
        return Digest(stream);
    }

    private static string Digest(MemoryStream stream)
    {
        using var sha = SHA256.Create();
        var bytes = sha.ComputeHash(stream.GetBuffer(), 0, (int)stream.Length);
        return BitConverter.ToString(bytes, 0, 12).Replace("-", "").ToLowerInvariant();
    }
}
