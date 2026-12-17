using System.Text.Json;
using System.Collections.Concurrent;
using HarmonyLib;
using SPTarkov.Server.Core.Extensions;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Services.InRaid;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace EscapeFromBorderlands.Server;

internal static class BackpackRaidRewards
{
    private static SaveServer _saves = null!;
    private static Dictionary<string, string> _bags = [];
    private static SPTarkov.Server.Core.Models.Spt.Tables.ExpTable[] _experienceTable = [];
    private static readonly RaidRewardClaims Awarded = new();
    private static bool _installed;
    private static readonly ConcurrentDictionary<MongoId, bool> PendingHealing = new();

    internal static void Install(SaveServer saves, GlobalTable globals, LegendaryCatalog catalog)
    {
        _saves = saves;
        _experienceTable = globals.Configuration.Exp.Level.ExperienceTable;
        _bags = catalog.Variants.Where(v => v.BackpackEffect is not null)
            .ToDictionary(v => v.TemplateId, v => v.BackpackEffect!.Key, StringComparer.Ordinal);
        if (_installed)
            return;
        _installed = true;
        // 4.1.6 uses async raid/save methods and no longer exposes the legacy
        // callback. Keep the raid scope alive through its awaited save.
        var harmony = new Harmony("com.tkw.escapefromborderlands.server.backpacks");
        harmony.Patch(
            AccessTools.Method(typeof(LocationLifecycleService), nameof(LocationLifecycleService.EndLocalRaidAsync)),
            prefix: RewardPrefix(),
            postfix: new HarmonyMethod(typeof(BackpackRaidRewards), nameof(AwaitRaid)),
            finalizer: new HarmonyMethod(typeof(BackpackRaidRewards), nameof(Finished)));
        harmony.Patch(
            AccessTools.Method(typeof(SaveServer), nameof(SaveServer.SaveProfileAsync)),
            prefix: new HarmonyMethod(typeof(BackpackRaidRewards), nameof(BeforeProfileSave)));
    }

    private static PmcData? Saved(MongoId sessionId, EndLocalRaidRequestData request)
    {
        var characters = _saves.GetProfile(sessionId)?.CharacterData;
        return IsPmc(request) ? characters?.PmcData : characters?.ScavData;
    }

    private static string? Bag(EndLocalRaidRequestData request) => request.Results?.Profile?.Inventory?.Items?
        .FirstOrDefault(i => i.SlotId == "Backpack")?.Template.ToString();

    // Fika skips the original for spectators and missing match members.
    // A state-changing prefix sorted after its gate is skipped with it.
    private static HarmonyMethod RewardPrefix()
    {
        var fika = AppDomain.CurrentDomain.GetAssemblies().Any(a =>
            a.GetType("FikaServer.Overrides.Services.EndLocalRaidOverride") != null);
        return fika ? new HarmonyMethod(typeof(BackpackRaidRewards), nameof(BeforeFika)) { priority = Priority.Last }
            : new HarmonyMethod(typeof(BackpackRaidRewards), nameof(Before));
    }

    private static bool BeforeFika(MongoId sessionId, EndLocalRaidRequestData request, bool __runOriginal)
    {
        if (__runOriginal)
            Before(sessionId, request);
        return true;
    }

    private static void Before(MongoId sessionId, EndLocalRaidRequestData request)
    {
        PendingHealing.TryRemove(sessionId, out _);
        // Normalize a successful run-through before SPT calculates survival,
        // found-in-raid retention and post-raid rewards. Deaths and transfers
        // keep their original result.
        if (request.Results?.Result is not (ExitStatus.SURVIVED or ExitStatus.RUNNER))
            return;
        using var timing = ServerPerformanceTrace.Measure("raid end gear rewards");
        if (Bag(request) is not { } bag || !_bags.TryGetValue(bag, out var key))
            return;
        if (request.Results.Result == ExitStatus.RUNNER && key == "BP25-2")
            request.Results.Result = ExitStatus.SURVIVED;
        if (key == "BP36-2")
            PendingHealing[sessionId] = IsPmc(request);
        if (request.Results.Result != ExitStatus.SURVIVED || key != "BP26-1" ||
            request.ExtensionData?.TryGetValue("efbBackpack", out var raw) != true || raw is null)
            return;
        var report = raw is JsonElement element ? element : JsonSerializer.SerializeToElement(raw);
        if (!report.TryGetProperty("templateId", out var template) || template.GetString() != bag ||
            !report.TryGetProperty("distinctLootCount", out var count) || !count.TryGetInt32(out var n) || n < 21 ||
            !report.TryGetProperty("raidToken", out var token) || token.GetString() is not { Length: > 0 } raidToken)
            return;
        var profile = request.Results.Profile;
        var oldExperience = Saved(sessionId, request)?.Info?.Experience;
        if (profile?.Info?.Experience is not { } experience || oldExperience is null)
            return;
        var earned = Math.Max(0, experience - oldExperience.Value);
        if (earned == 0 || !Awarded.TryClaim(sessionId.ToString(), raidToken))
            return;
        profile.Info.Experience = (int)Math.Min(int.MaxValue, experience + Math.Floor(earned * .5d));
        profile.Info.Level = profile.CalculateLevel(_experienceTable);
    }

    private static bool IsPmc(EndLocalRaidRequestData request) =>
        request.ServerId?.Split('.').ElementAtOrDefault(1)?.Contains("pmc", StringComparison.OrdinalIgnoreCase) == true;

    private static Exception? Finished(MongoId sessionId, Exception? __exception)
    {
        if (__exception is not null)
            PendingHealing.TryRemove(sessionId, out _);
        return __exception;
    }

    private static void AwaitRaid(MongoId sessionId, ref Task __result) =>
        __result = CompleteRaid(sessionId, __result);

    private static async Task CompleteRaid(MongoId sessionId, Task raid)
    {
        try
        {
            await raid.ConfigureAwait(false);
        }
        finally
        {
            PendingHealing.TryRemove(sessionId, out _);
        }
    }

    private static void BeforeProfileSave(SaveServer __instance, MongoId sessionID)
    {
        if (PendingHealing.ContainsKey(sessionID) && __instance.GetProfile(sessionID) is { } profile)
            BeforeSave(profile);
    }

    internal static SptProfile BeforeSave(SptProfile profile)
    {
        if (profile.ProfileInfo?.ProfileId is not { } id || !PendingHealing.TryGetValue(id, out var pmc))
            return profile;
        Heal(pmc ? profile.CharacterData?.PmcData : profile.CharacterData?.ScavData);
        return profile;
    }

    private static void Heal(PmcData? profile)
    {
        if (profile?.Health is not { } health)
            return;
        if (health.Energy is { } energy)
            energy.Current = energy.Maximum;
        if (health.Hydration is { } hydration)
            hydration.Current = hydration.Maximum;
        foreach (var part in health.BodyParts?.Values.AsEnumerable() ?? [])
        {
            if (part.Health is { } hp)
                hp.Current = hp.Maximum;
            if (part.Effects is not { } effects)
                continue;
            foreach (var effect in effects.Keys.Where(e => e is "LightBleeding" or "HeavyBleeding" or "Fracture" or "DestroyedPart").ToArray())
                effects.Remove(effect);
        }
    }
}
