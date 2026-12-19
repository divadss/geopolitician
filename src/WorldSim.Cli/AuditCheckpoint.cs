using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// Resume only at January boundaries. The annual queues are rebuilt in full
// before the next observation. Only real output has a 24-month lookback.
internal sealed record AuditCheckpoint(string Prefix, WorldState World, List<object> Samples,
    HashSet<string> Ids, HashSet<string> Types, Queue<double> OutputWindow, int Months, int RandomEvents,
    Dictionary<string, int> TariffRounds, int ActiveFrontDays, int StalemateDays, int Mandates,
    int MobilizationPeak, int Episodes, int CurrencyCrises, int CreditSqueezes, int MilitaryTakeovers,
    long CountryMonths, int DefaultEpisodes, Dictionary<string, int> LastDefault, HashSet<string> Distress,
    int Renewals, int Domestic, int Crises, int Expansions);

internal sealed record AuditOptions(string? Resume, string? Save, string ScenarioFile, string Mode,
    int Seed, CalibrationParameters Parameters, int FromYear)
{
    internal string Prefix(int year)
    {
        using var file = File.OpenRead(ScenarioFile);
        var custom = FromYear < year && Parameters != CalibrationParameters.Default;
        return JsonSerializer.Serialize(new
        {
            scenario = Convert.ToHexString(SHA256.HashData(file)),
            modules = new[] { typeof(AuditOptions), typeof(WorldEngine), typeof(WorldState), typeof(ScenarioLoader) }
                .Select(t => t.Module.ModuleVersionId),
            Mode,
            Seed,
            year,
            active = custom ? FromYear : 0,
            parameters = custom ? Parameters : CalibrationParameters.Default
        });
    }

    internal AuditCheckpoint Load(DateOnly cutoff)
    {
        using var file = File.OpenRead(Resume!);
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        var saved = JsonSerializer.Deserialize<AuditCheckpoint>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("Missing audit checkpoint.");
        var date = saved.World.Date;
        if (date.Month != 1 || date.Day != 1 || date > cutoff || saved.Months != (date.Year - 2000) * 12 ||
            saved.Prefix != Prefix(date.Year))
            throw new InvalidDataException("Checkpoint mismatch. Verify scenario, build, seed, mode, years and parameters.");
        return saved;
    }

    internal void Write(AuditCheckpoint state)
    {
        using var file = File.Open(Save!, FileMode.CreateNew, FileAccess.Write);
        using var stream = new GZipStream(file, CompressionLevel.Fastest);
        JsonSerializer.Serialize(stream, state, ScenarioLoader.JsonOptions);
    }
}
