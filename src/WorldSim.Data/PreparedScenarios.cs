using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Data;

// Disposable build cache, separate from the durable SQLite world. Only the
// expensive historical scenario is cached. Development and CLI loads stay fresh.
public static class PreparedScenarios
{
    // These are derived by the loader and intentionally omitted from the
    // scenario JSON. Store only link indices, not a second copy of the routes.
    private sealed record FoodInputs(int[] Flexible, ImmutableArray<MaritimeFoodGrant> Grants,
        ImmutableArray<FoodReliefProgramme> Programmes)
    {
        public static FoodInputs? Capture(FoodMarketDefinition? market) => market is null ? null :
            new([.. Enumerable.Range(0, market.Links.Length).Where(i => market.Links[i].FlexibleImport)],
                market.MaritimeGrants, market.ReliefProgrammes);

        public FoodMarketDefinition Restore(FoodMarketDefinition market)
        {
            var links = market.Links;
            if (Flexible.Length > 0)
            {
                var restored = links.ToBuilder();
                foreach (var i in Flexible)
                {
                    if ((uint)i >= (uint)links.Length) throw new JsonException("Unknown cached food route.");
                    restored[i] = links[i] with { FlexibleImport = true };
                }
                links = restored.MoveToImmutable();
            }
            return market with { Links = links, MaritimeGrants = Grants, ReliefProgrammes = Programmes };
        }
    }

    private sealed record Catalog(Scenario Model, CivilCalibration? Civil, FoodInputs? Food, IReadOnlyList<EventDefinition>? Events,
        IReadOnlyDictionary<string, RegionalOpeningEvidence>? Evidence, IReadOnlyDictionary<string, double>? Original,
        int? RouteCount, IReadOnlyDictionary<string, OpeningTariffs> Tariffs,
        IReadOnlyDictionary<string, EnergyOrigin> Energy, IReadOnlyList<IndustrialTradeLink> Trade,
        HashSet<string>? Seismic, HashSet<string>? Volcanic,
        IReadOnlyDictionary<string, EquipmentEstimate>? Estimates,
        IReadOnlyDictionary<string, ImmutableArray<BilateralRelationship>>? Relationships,
        IReadOnlyDictionary<string, string> PopulationAreas)
    {
        public Scenario Restore() => Model with
        {
            Countries = [.. Model.Countries.Select(c => c with
            {
                Regions = [.. c.Regions.Select(r => PopulationAreas.TryGetValue(r.Id, out var area)
                    ? r with { PopulationArea = area } : r)]
            })],
            Civil = Civil,
            FoodMarket = Model.FoodMarket is { } market && Food is not null ? Food.Restore(market) : Model.FoodMarket,
            RandomEvents = Events,
            OpeningEvidence = Evidence,
            OriginalRegionalOutput = Original,
            OriginalEnergyRouteCount = RouteCount,
            Tariffs = Tariffs,
            EnergyOrigins = Energy,
            IndustrialTrade = Trade,
            SeismicRegions = Seismic,
            VolcanicRegions = Volcanic,
            Security = Model.Security! with { EquipmentEstimates = Estimates, OpeningRelationships = Relationships }
        };
    }

    private static byte[] Fingerprint(string path)
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, ".."));
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var type in new[] { typeof(Scenario), typeof(WorldEngine), typeof(ScenarioLoader) })
            hash.AppendData(type.Module.ModuleVersionId.ToByteArray());
        var local = Path.GetFullPath(Path.Combine(root, "..", ".local", "land-cover-2000.json"));
        var files = Directory.EnumerateFiles(Path.Combine(root, "catalogs"), "*", SearchOption.AllDirectories)
            .Append(path).Append(local).Where(File.Exists).Order(StringComparer.Ordinal);
        foreach (var file in files)
        {
            using var stream = File.OpenRead(file);
            hash.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(root, file)));
            hash.AppendData(SHA256.HashData(stream));
        }
        return hash.GetHashAndReset();
    }

    public static Scenario Load(string path, string directory)
    {
        if (Path.GetFileName(path) != "00-world.json") return ScenarioLoader.Load(path);
        string file = Path.Combine(directory, "world-2000.bin");
        byte[] key;
        try { key = Fingerprint(path); }
        catch (IOException) { return ScenarioLoader.Load(path); }
        try
        {
            if (File.Exists(file))
            {
                var bytes = File.ReadAllBytes(file);
                if (bytes.Length > 64 && bytes.AsSpan(0, 32).SequenceEqual(key) &&
                    bytes.AsSpan(32, 32).SequenceEqual(SHA256.HashData(bytes.AsSpan(64))) &&
                    JsonSerializer.Deserialize<Catalog>(bytes.AsSpan(64), ScenarioLoader.JsonOptions) is { Model.Security: not null } cached)
                    return cached.Restore();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // Cache damage or a read-only deployment must not prevent a clean load.
        }
        var s = ScenarioLoader.Load(path);
        if (s.Security == null) return s;
        var temp = file + "." + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(directory);
            var data = JsonSerializer.SerializeToUtf8Bytes(new Catalog(s, s.Civil, FoodInputs.Capture(s.FoodMarket),
                s.RandomEvents, s.OpeningEvidence, s.OriginalRegionalOutput, s.OriginalEnergyRouteCount, s.Tariffs, s.EnergyOrigins, s.IndustrialTrade,
                s.SeismicRegions?.ToHashSet(), s.VolcanicRegions?.ToHashSet(), s.Security.EquipmentEstimates,
                s.Security.OpeningRelationships, s.Countries.SelectMany(c => c.Regions)
                    .Where(r => r.PopulationArea != null).ToDictionary(r => r.Id, r => r.PopulationArea!)), ScenarioLoader.JsonOptions);
            using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write))
            {
                stream.Write(key);
                stream.Write(SHA256.HashData(data));
                stream.Write(data);
            }
            File.Move(temp, file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException)
        {
            try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        return s;
    }
}
