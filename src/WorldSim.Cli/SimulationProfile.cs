using System.Collections.Immutable;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class SimulationProfile
{
    public static void Run(WorldEngine engine, int days, WorldState? initial = null,
        Scenario? scenario = null, string? coalition = null)
    {
        var state = initial ?? engine.Create();
        var phases = new Dictionary<string, double>();
        var lookups = new Dictionary<string, long>();
        using var process = Process.GetCurrentProcess();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, source) =>
        {
            if (instrument.Meter.Name == "WorldSim.Simulation" &&
                (instrument.Name == "worldsim.month.phase" || initial != null &&
                    instrument.Name is "worldsim.military.phase" or "worldsim.military.detail" or "worldsim.route.lookups"))
                source.EnableMeasurementEvents(instrument);
        };
        listener.SetMeasurementEventCallback<double>((instrument, ms, tags, _) =>
        {
            foreach (var tag in tags)
                if (tag is { Key: "phase", Value: string name })
                {
                    var key = instrument.Name switch
                    {
                        "worldsim.month.phase" => "month." + name,
                        "worldsim.military.phase" => "military." + name,
                        _ => "detail." + name
                    };
                    lock (phases) phases[key] = phases.GetValueOrDefault(key) + ms;
                }
        });
        listener.SetMeasurementEventCallback<long>((_, count, tags, _) =>
        {
            if (tags[0].Value is string name) lock (lookups) lookups[name] = lookups.GetValueOrDefault(name) + count;
        });
        listener.Start();
        var checkpoints = Environment.GetEnvironmentVariable("WORLDSIM_PROFILE_CHECKPOINTS") == "1";
        var interval = int.TryParse(Environment.GetEnvironmentVariable("WORLDSIM_PROFILE_INTERVAL"), out var value)
            ? value : 0;
        var counts = initial != null && Environment.GetEnvironmentVariable("WORLDSIM_PROFILE_COUNTS") == "1";
        var paired = initial != null && Environment.GetEnvironmentVariable("WORLDSIM_PROFILE_PAIRED") == "1";
        var fronts = counts && coalition != null && scenario != null ? new FrontCensus(scenario, coalition, state) : null;
        var reload = 0;
        if (scenario != null && Environment.GetEnvironmentVariable("WORLDSIM_PROFILE_RELOAD_DAY") is { } requested &&
            (!int.TryParse(requested, out reload) || reload < 1 || reload >= days))
            throw new ArgumentOutOfRangeException(nameof(days), "Reload must leave at least one step to replay.");
        if (counts) ReportStrength(state, fronts);
        Console.WriteLine("date,operation,ms,allocated_bytes");
        for (var i = 0; i < days; i++)
        {
            // The benchmark alternates two warm processes on the same cores.
            // Keep the handshake outside the time, GC and allocation counters.
            if (paired)
            {
                Console.WriteLine(FormattableString.Invariant($"ready,{i}"));
                if (Console.ReadLine() == null) throw new EndOfStreamException();
            }
            phases.Clear();
            lookups.Clear();
            var pauses = GC.GetTotalPauseDuration();
            var before = GC.GetTotalAllocatedBytes(precise: true);
            var start = Stopwatch.GetTimestamp();
            state = engine.Advance(state, shockEnabled: true);
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var allocated = GC.GetTotalAllocatedBytes(precise: true) - before;
            var operation = phases.Keys.Any(k => k.StartsWith("month.", StringComparison.Ordinal)) ? "month" : "day";
            Console.WriteLine(FormattableString.Invariant($"{state.Date:yyyy-MM-dd},{operation},{elapsed:F3},{allocated}"));
            if (initial != null)
            {
                foreach (var (name, count) in lookups)
                    Console.Error.WriteLine(FormattableString.Invariant($"route,{state.Date:yyyy-MM-dd},{name},{count}"));
                process.Refresh();
                var gc = GC.GetTotalPauseDuration() - pauses;
                Console.WriteLine(FormattableString.Invariant($"{state.Date:yyyy-MM-dd},gc,{gc.TotalMilliseconds:F3},"));
                Console.WriteLine(FormattableString.Invariant($"{state.Date:yyyy-MM-dd},peak-rss,,{process.PeakWorkingSet64}"));
            }
            foreach (var (phase, ms) in phases)
                Console.WriteLine(FormattableString.Invariant($"{state.Date:yyyy-MM-dd},{phase},{ms:F3},"));
            // Serialize outside the measured step. A later convergence should
            // not hide a different decision in an earlier campaign.
            if (counts) ReportStrength(state, fronts);
            if (i + 1 < days && (checkpoints && (i + 1) is 125 or 180 or 270 || interval > 0 && (i + 1) % interval == 0))
                Console.Error.WriteLine($"checkpoint,{i + 1},{Fingerprint(state)}");
            if (i + 1 == reload && scenario != null)
            {
                var fingerprint = Fingerprint(state);
                state = Reload(scenario, state);
                if (Fingerprint(state) != fingerprint)
                    throw new InvalidDataException($"Save changed the world at step {reload}.");
                engine = new WorldEngine(scenario);
                Console.Error.WriteLine($"reloaded,{reload},{fingerprint}");
            }
        }

        Console.Error.WriteLine($"World SHA-256 {Fingerprint(state)}");
    }

    // Exercise the same large-world snapshot codec as the server. Reopening
    // the store and replacing the engine also discards both in-memory caches.
    private static WorldState Reload(Scenario scenario, WorldState state)
    {
        var directory = Directory.CreateTempSubdirectory("worldsim-replay-");
        try
        {
            var path = Path.Combine(directory.FullName, "replay.db");
            var run = new RunState(Guid.NewGuid(), Guid.NewGuid(), scenario.Id, true, state, 1, true, 0, scenario.SaveGeneration);
            using (var writer = new SqliteRunStore(path)) writer.Commit(run, [run], []);
            using var reader = new SqliteRunStore(path);
            var restored = reader.Load(scenario.Id, scenario.SaveGeneration);
            if (restored.State == null || restored.DiscardedBranch != null)
                throw new InvalidDataException("Unable to reopen the measured snapshot.");
            return restored.State.World;
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            directory.Delete(recursive: true);
        }
    }

    // Measure participation in each active interstate war separately. A
    // country fighting several wars counts only once in the world total.
    private static void ReportStrength(WorldState state, FrontCensus? census)
    {
        var countries = new HashSet<string>(StringComparer.Ordinal);
        int wars = 0, largest = 0, fronts = 0, fighting = 0, formations = 0, assigned = 0, moving = 0;
        long mobilized = 0;
        if (state.Security is { } security)
        {
            foreach (var war in security.Disputes)
            {
                if (war.WarSince == null || war.PeaceOn != null || war.DomesticOpposition != null || war.SideA == war.SideB) continue;
                wars++;
                var participants = WarProduction.Participants(war).ToArray();
                countries.UnionWith(participants);
                largest = Math.Max(largest, participants.Length);
                foreach (var battle in war.Battles)
                {
                    if (battle.ClosedOn == null) fronts++;
                    if (Fighting(battle, state.Date)) fighting++;
                }
            }
            foreach (var force in security.Defense)
            {
                mobilized += force.MobilizedPersonnel;
                foreach (var g in force.Composition?.Formations ?? [])
                {
                    formations++;
                    if (g.Mission != null) assigned++;
                    if (g.Movement != null) moving++;
                }
            }
        }
        Console.Error.WriteLine(FormattableString.Invariant($"strength,{state.Date:yyyy-MM-dd},{wars},{countries.Count},{largest},{fronts},{fighting},{formations},{assigned},{moving},{mobilized}"));
        census?.Report(state);
    }

    private static bool Fighting(BattleState battle, DateOnly date) =>
        battle.Line is { Unopposed: false, Left.Engaged: > 0, Right.Engaged: > 0 } line &&
        line.On == date && line.Sectors.Any(x => x.Hours > 0);

    // Follow this declaration even if another war becomes larger. Count a
    // shared border once, however many regional crossings the map contains.
    private sealed class FrontCensus
    {
        private readonly string id;
        private readonly DateOnly? since;
        private readonly Scenario original;
        private ImmutableArray<Independence> indexed;
        private (string, string)[] borders = [];

        private static (string, string) Pair(string a, string b) =>
            string.CompareOrdinal(a, b) < 0 ? (a, b) : (b, a);

        internal FrontCensus(Scenario scenario, string war, WorldState opening)
        {
            id = war;
            since = opening.Security!.Disputes.Single(d => d.Id == id).WarSince;
            original = scenario;
        }

        private void UpdateBorders(WorldState state)
        {
            // A new state can turn a domestic road into a border crossing.
            // Occupation alone does not change sovereign ownership.
            var states = state.Constitution?.States ?? [];
            if (states == indexed) return;
            indexed = states;
            var scenario = states.IsEmpty ? original : original.At(state);
            var owners = ArmyFormations.RegionOwners(scenario);
            var pairs = new HashSet<(string, string)>();
            foreach (var link in scenario.Security!.FormationNetwork!.Links)
                if (!link.SeaCrossing && !link.FleetOnly && owners.TryGetValue(link.From, out var a) &&
                    owners.TryGetValue(link.To, out var b) && a != b) pairs.Add(Pair(a, b));
            borders = [.. pairs];
        }

        internal void Report(WorldState state)
        {
            var security = state.Security!;
            var war = security.Disputes.FirstOrDefault(d => d.Id == id && d.WarSince == since && d.PeaceOn == null);
            int countries = 0, neighbours = 0, covered = 0, opposed = 0, open = 0, fighting = 0, idle = 0;
            if (war != null)
            {
                UpdateBorders(state);
                var sides = war.Members().Where(p => p.On <= state.Date).DistinctBy(p => p.CountryId)
                    .ToDictionary(p => p.CountryId, p => p.Ally);
                sides[war.SideA] = war.SideA;
                sides[war.SideB] = war.SideB;
                countries = sides.Count;
                var armed = security.Defense.Where(f => f.ActivePersonnel > 0).Select(f => f.CountryId).ToHashSet();
                var lines = new HashSet<(string, string)>();
                var contact = new HashSet<(string, string)>();
                foreach (var battle in war.Battles)
                {
                    if (battle.ClosedOn != null) continue;
                    open++;
                    var pair = Pair(battle.LocalParties?.SideA ?? war.SideA, battle.LocalParties?.SideB ?? war.SideB);
                    lines.Add(pair);
                    if (Fighting(battle, state.Date))
                    {
                        fighting++;
                        contact.Add(pair);
                    }
                    else if (battle.ActiveDays == 0 && battle.CeasefireUntil == null &&
                        state.Date.DayNumber - battle.OpenedOn.DayNumber >= 14) idle++;
                }
                foreach (var (a, b) in borders)
                {
                    if (!sides.TryGetValue(a, out var left) || !sides.TryGetValue(b, out var right) || left == right ||
                        !armed.Contains(a) || !armed.Contains(b)) continue;
                    neighbours++;
                    if (lines.Contains((a, b))) covered++;
                    if (contact.Contains((a, b))) opposed++;
                }
            }
            Console.Error.WriteLine(FormattableString.Invariant($"fronts,{state.Date:yyyy-MM-dd},{countries},{neighbours},{covered},{opposed},{open},{fighting},{idle}"));
            ReportOperations(security, war, state.Date);
        }

        private static void ReportOperations(SecurityState security, DisputeState? war, DateOnly date)
        {
            var open = new HashSet<string>(StringComparer.Ordinal);
            var parties = new Dictionary<string, (HashSet<string> Enemies, HashSet<string> Regions)>(StringComparer.Ordinal);
            void Register(string id, string opponent, string region)
            {
                if (!parties.TryGetValue(id, out var area)) parties[id] = area = ([], []);
                area.Enemies.Add(opponent);
                area.Regions.Add(region);
            }
            if (war != null)
                foreach (var b in war.Battles)
                {
                    if (b.ClosedOn != null) continue;
                    open.Add(b.Id);
                    if (b.CeasefireUntil != null) continue;
                    var a = b.LocalParties?.SideA ?? war.SideA;
                    var h = b.LocalParties?.SideB ?? war.SideB;
                    Register(a, h, b.RegionId);
                    Register(h, a, b.RegionId);
                }

            var groups = new Dictionary<string, int>(StringComparer.Ordinal);
            int sectors = 0, assigned = 0, small = 0, marching = 0, overdue = 0, enemies = 0, regions = 0;
            foreach (var force in security.Defense)
            {
                if (open.Count == 0) break;
                foreach (var theatre in force.Deployment?.Theatres ?? [])
                    foreach (var sector in theatre.Sectors)
                        if (open.Contains(sector.Battle)) sectors++;
                groups.Clear();
                foreach (var unit in force.Composition?.Formations ?? [])
                {
                    if (unit.Branch != MilitaryBranch.Land || unit.Mission is not { } m ||
                        unit.Personnel <= 0 || m.Lift?.Returning == true) continue;
                    var battle = m.Lift?.LandingBattle ?? m.BattleId;
                    if (!open.Contains(battle)) continue;
                    groups[battle] = groups.GetValueOrDefault(battle) + unit.Personnel;
                    if (unit.Movement is not { } move) continue;
                    marching++;
                    if (move.ArrivesOn < date) overdue++;
                }
                assigned += groups.Count;
                foreach (var size in groups.Values)
                    if (size < 50) small++;
                if (!parties.TryGetValue(force.CountryId, out var area)) continue;
                var opponent = false;
                var nearby = false;
                foreach (var contact in force.AirCampaign?.Contacts ?? [])
                {
                    if (contact.War != war!.Id || AirCapabilities.Freshness(contact, date) < .16) continue;
                    opponent |= area.Enemies.Contains(contact.Enemy);
                    nearby |= contact.Position is not { Progress: < 1 } && area.Regions.Contains(contact.Region);
                    if (nearby && opponent) break;
                }
                if (opponent) enemies++;
                if (nearby) regions++;
            }
            Console.Error.WriteLine(FormattableString.Invariant($"operations,{date:yyyy-MM-dd},{sectors},{assigned},{small},{marching},{overdue},{parties.Count},{enemies},{regions}"));
        }
    }

    internal static string Fingerprint(WorldState state)
    {
        using var hash = SHA256.Create();
        using var sink = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        JsonSerializer.Serialize(sink, state, FingerprintOptions);
        sink.FlushFinalBlock();
        return Convert.ToHexString(hash.Hash!);
    }

    // ImmutableDictionary enumeration follows the per-process string hash.
    // Sort those keys only for this cross-process verification fingerprint.
    private static readonly JsonSerializerOptions FingerprintOptions = new(ScenarioLoader.JsonOptions)
    {
        Converters =
        {
            new OrderedKeys<double>(), new OrderedKeys<long>(), new OrderedKeys<int>(), new OrderedKeys<BilateralScore>(),
            new OrderedKeys<RegionalEffect>(), new OrderedKeys<CoastalCell>(), new OrderedKeys<NuclearPosition>()
        }
    };

    private sealed class OrderedKeys<T> : JsonConverter<ImmutableDictionary<string, T>>
    {
        public override ImmutableDictionary<string, T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
            => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, ImmutableDictionary<string, T> value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            foreach (var (key, item) in value.OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                writer.WritePropertyName(key);
                JsonSerializer.Serialize(writer, item, options);
            }
            writer.WriteEndObject();
        }
    }
}
