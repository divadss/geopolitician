using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using MessagePack;
using Microsoft.Data.Sqlite;
using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Data;

public sealed partial class SqliteRunStore
{
    // The manifest is committed with the ledger. Only publish its immutable
    // basis to the writer after COMMIT. V7 daily snapshots remain readable.
    private readonly ConcurrentDictionary<string, Basis> _bases = new(StringComparer.Ordinal);
    private sealed record Basis(RunState Run, Manifest Index);
    private sealed record Block(string Kind, string Hash, int[]? Slots, string? Codec = null);
    private sealed record Manifest(Guid BranchId, int SaveGeneration, DateOnly Date, long Revision,
        int Speed, bool Paused, long ClockRemainder, int Countries, int Regions, Block[] Blocks);
    // The contractless MessagePack resolver requires public row types.
    public sealed record ReportRow(string CountryId, EconomicReport? Report);
    private sealed record SecurityPage(SecurityState Value, int Defense, int Disputes, int? Balances, int? Sites, int? Postings);
    private sealed record Prepared(byte[] Bytes, byte[] Hash, Basis? Next, Dictionary<string, byte[]> Writes);
    private sealed record Daily(byte[] BaseHash, Guid BranchId, int SaveGeneration, DateOnly Date, long Revision,
        int Speed, bool Paused, long ClockRemainder, SecurityState? Security, ImmutableArray<WorldEvent> Events,
        Dictionary<int, CountryState> Countries);

    // Keep unspecified (including newly introduced) fields in the core.
    private static RunState CoreOf(RunState run) => run with
    {
        Speed = 1,
        Paused = true,
        ClockRemainder = 0,
        World = run.World with
        {
            Date = default,
            Revision = 0,
            Countries = [],
            Regions = [],
            Security = null,
            Events = [],
            Constitution = null,
            PlayerStates = null,
            Power = null,
            FoodMarket = null,
            CivilTransport = null,
            Migration = null,
            EnergyFlows = []
        }
    };

    // Codecs belong to individual blocks. Reused pages and recovery manifests
    // can span a change of writer without a rewrite of the database.
    private const string PackedRows = "msgpack-v1";
    private const string PackedPage = "msgpack-gzip-v2";
    private const string ZstdPage = "msgpack-zstd-v1";
    private static readonly MessagePackSerializerOptions PageOptions =
        new(MessagePackFormatterFactory.Default.WithContractless());

    private string? Codec(string kind) => _format switch
    {
        null => null,
        SnapshotFormat.LargeTables => kind is "countries" or "regions" ? PackedRows : null,
        // Keep the private section envelope and the migration ledger's
        // immutable admission-limit dictionary on the original JSON reader.
        _ when kind is "security" or "migration" => null,
        SnapshotFormat.Packed => PackedPage,
        _ => ZstdPage
    };

    private static byte[] Pack<T>(T value, string? codec)
    {
        if (codec == null) return Compress(value);
        using var buffer = new MemoryStream();
        using (Stream encoder = codec == ZstdPage
            ? new ZstandardStream(buffer, CompressionLevel.Fastest, leaveOpen: true)
            : new GZipStream(buffer, CompressionLevel.Fastest, leaveOpen: true))
            MessagePackSerializer.Serialize(encoder, value, PageOptions);
        return buffer.ToArray();
    }

    private static T Unpack<T>(Block block, byte[] payload)
    {
        if (block.Codec == null) return Deserialize<T>(payload);
        if (block.Codec is not (ZstdPage or PackedPage) &&
            (block.Codec != PackedRows || block.Kind is not ("countries" or "regions")))
            throw new SnapshotIntegrityException("Unknown page format.");
        try
        {
            return MessagePackSerializer.Deserialize<T>(payload, PageOptions)
                ?? throw new SnapshotIntegrityException("Empty page.");
        }
        catch (MessagePackSerializationException error)
        {
            throw new SnapshotIntegrityException("Unreadable page.", error);
        }
    }

    IStagedDay? IDayStaging.Stage(RunState stateToCommit) =>
        stateToCommit.World.Regions.Length < 500 ? null : new StagedDay(this, Prepare(stateToCommit));

    private sealed class StagedDay(SqliteRunStore owner, Prepared data) : IStagedDay
    {
        public void Commit(RunState stateToCommit, IReadOnlyList<RunState> checkpoints, IReadOnlyList<WorldEvent> events,
            IReadOnlyList<BattleDay>? battles, IReadOnlyList<CountryObservation> observations, IReadOnlyList<long> revisions)
        {
            // Only the envelope depends on the exact publication instant. Clock controls
            // can still change while the individual world pages are being compressed.
            var basis = data.Next!;
            if (!ReferenceEquals(stateToCommit.World, basis.Run.World) || stateToCommit.BranchId != basis.Run.BranchId)
                throw new InvalidOperationException("Stale day.");
            var header = basis.Index with { ClockRemainder = stateToCommit.ClockRemainder, Paused = stateToCommit.Paused, Speed = stateToCommit.Speed };
            var bytes = Serialize(header);
            owner.CommitPrepared(new Prepared(bytes, SHA256.HashData(bytes), new(stateToCommit, header), data.Writes),
                stateToCommit, checkpoints, events, null, null, battles, observations, revisions);
        }
    }

    private Prepared Prepare(RunState run)
    {
        using var sample = new RuntimeTiming("encode");
        var world = run.World;
        if (world.Regions.Length < 500)
        {
            var full = SerializeState(run);
            return new(full, SHA256.HashData(full), null, []);
        }
        _bases.TryGetValue(run.ScenarioId, out var basis);
        if (basis?.Run.BranchId != run.BranchId || basis.Run.SaveGeneration != run.SaveGeneration) basis = null;
        var old = basis?.Run.World;
        var blocks = new List<Block>();
        var pending = new List<(string Kind, int[]? Slots, string? Codec, Func<byte[]> Encode)>();
        void Add<T>(string kind, T value, bool same)
        {
            if (value is null) return;
            if (same && basis?.Index.Blocks.FirstOrDefault(b => b.Kind == kind) is { } saved) blocks.Add(saved);
            else
            {
                var codec = Codec(kind);
                pending.Add((kind, null, codec, () => Pack(value, codec)));
            }
        }

        // A page packs only changed rows. A later update can replace just one
        // row while the other slots continue to reference the original page.
        void Rows<T>(string kind, ImmutableArray<T> rows, ImmutableArray<T> previous, int pageSize) where T : class
        {
            if (basis != null && rows == previous)
            {
                foreach (var b in basis.Index.Blocks) if (b.Kind == kind) blocks.Add(b);
                return;
            }
            var changed = new List<int>();
            var keep = new bool[rows.Length];
            var codec = Codec(kind);
            // Independent reads do not share the backing arrays of household
            // expenses or forest cohorts. During a codec upgrade compare the
            // actual page contents before throwing away otherwise reusable rows.
            var upgrading = kind == "regions" && codec != null &&
                basis?.Index.Blocks.Any(b => b.Kind == kind && b.Codec != codec) == true;
            for (int i = 0; i < rows.Length; i++)
            {
                keep[i] = i < previous.Length && EqualityComparer<T>.Default.Equals(rows[i], previous[i]);
                if (!keep[i] && upgrading && i < previous.Length &&
                    rows[i] is RegionState current && previous[i] is RegionState saved &&
                    current.Id == saved.Id && current.Accounts?.Month == saved.Accounts?.Month)
                    keep[i] = MessagePackSerializer.Serialize(current, PageOptions).AsSpan()
                        .SequenceEqual(MessagePackSerializer.Serialize(saved, PageOptions));
                if (!keep[i]) changed.Add(i);
            }
            if (basis != null)
            {
                foreach (var b in basis.Index.Blocks)
                {
                    if (b.Kind != kind) continue;
                    var slots = b.Slots!.Select(i => (uint)i < keep.Length && keep[i] ? i : -1).ToArray();
                    if (slots.Any(i => i >= 0)) blocks.Add(b with { Slots = slots });
                }
            }
            byte[] Encode(int[] slots)
            {
                var values = slots.Select(i => rows[i]).ToArray();
                return Pack(values, codec);
            }
            foreach (var slots in changed.Chunk(pageSize))
                pending.Add((kind, slots, codec, () => Encode(slots)));
        }

        if (basis != null && ReferenceEquals(old, world) &&
            (basis.Run with { Speed = run.Speed, Paused = run.Paused, ClockRemainder = run.ClockRemainder }) == run)
            blocks.AddRange(basis.Index.Blocks);
        else
        {
            var core = CoreOf(run);
            Add("core", core, basis != null && core == CoreOf(basis.Run));
            Add("news", world.Events, old?.Events == world.Events);
            Add("constitution", world.Constitution, old?.Constitution == world.Constitution);
            Add("playerStates", world.PlayerStates, old?.PlayerStates == world.PlayerStates);
            if (world.Security is { } security)
            {
                var before = old?.Security;
                var register = security.Stations;
                // Keep the large arrays out of daily metadata. A small change to
                // one country must not rewrite demographics for all regions.
                var page = new SecurityPage(security with
                {
                    Defense = [],
                    Disputes = [],
                    VitalBalances = null,
                    Stations = register == null ? null : register with { Sites = [], Postings = [] }
                }, security.Defense.Length, security.Disputes.Length, security.VitalBalances?.Length,
                    register?.Sites.Length, register?.Postings.Length);
                Add("security", page, security == before);
                Rows("defense", security.Defense, before?.Defense ?? [], 8);
                Rows("disputes", security.Disputes, before?.Disputes ?? [], 32);
                if (security.VitalBalances is { } balances)
                    Rows("balances", balances, before?.VitalBalances ?? [], 128);
                if (register != null)
                {
                    Rows("sites", register.Sites, before?.Stations?.Sites ?? [], 64);
                    Rows("postings", register.Postings, before?.Stations?.Postings ?? [], 128);
                }
            }
            Add("food", world.FoodMarket, old?.FoodMarket == world.FoodMarket);
            Add("power", world.Power, old?.Power == world.Power);
            Add("transport", world.CivilTransport, old?.CivilTransport == world.CivilTransport);
            Add("migration", world.Migration, old?.Migration == world.Migration);
            Add("flows", world.EnergyFlows, old?.EnergyFlows == world.EnergyFlows);
            // Daily changes to politics, mobilisation or credits must not rewrite
            // the monthly ledger. The first save of a legacy manifest migrates all rows.
            var split = basis?.Index.Blocks.Any(b => b.Kind == "reports") == true;
            static ImmutableArray<CountryState> DailyRows(ImmutableArray<CountryState> countries) =>
                [.. countries.Select(c => c.EconomyReport == null ? c : c with { EconomyReport = null })];
            static ImmutableArray<ReportRow> Reports(ImmutableArray<CountryState> countries) =>
                [.. countries.Select(c => new ReportRow(c.Id, c.EconomyReport))];
            if (split && old!.Countries == world.Countries)
            {
                foreach (var b in basis!.Index.Blocks)
                    if (b.Kind is "countries" or "reports") blocks.Add(b);
            }
            else
            {
                Rows("countries", DailyRows(world.Countries), split ? DailyRows(old!.Countries) : [], 4);
                Rows("reports", Reports(world.Countries), split ? Reports(old!.Countries) : [], 12);
            }
            Rows("regions", world.Regions, old?.Regions ?? [], 64);
        }

        var encoded = new (Block Block, byte[] Value)[pending.Count];
        void EncodeBlock(int i)
        {
            var item = pending[i];
            var bytes = item.Encode();
            encoded[i] = (new(item.Kind, Convert.ToHexString(SHA256.HashData(bytes)), item.Slots, item.Codec), bytes);
        }
        if (pending.Count > 8)
            Parallel.For(0, pending.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Min(4, Environment.ProcessorCount) }, EncodeBlock);
        else for (int i = 0; i < pending.Count; i++) EncodeBlock(i);
        var known = basis?.Index.Blocks.Select(b => b.Hash).ToHashSet();
        var writes = new Dictionary<string, byte[]>();
        foreach (var (block, bytes) in encoded)
        {
            blocks.Add(block);
            if (known?.Contains(block.Hash) != true) writes[block.Hash] = bytes;
        }
        var index = new Manifest(run.BranchId, run.SaveGeneration, world.Date, world.Revision,
            run.Speed, run.Paused, run.ClockRemainder, world.Countries.Length, world.Regions.Length, [.. blocks]);
        var payload = Serialize(index);
        return new(payload, SHA256.HashData(payload), new(run, index), writes);
    }

    private void Published(string id, Prepared data)
    {
        if (data.Next == null) _bases.TryRemove(id, out _);
        else _bases[id] = data.Next;
    }

    private static void WriteBlocks(SqliteConnection db, SqliteTransaction tx, string id, Prepared data)
    {
        if (data.Next == null) return;
        using var insert = Create(db, """
            INSERT OR REPLACE INTO run_blocks(scenario, hash, payload, backup)
            VALUES ($id, $hash, $payload, $payload);
            """, tx);
        insert.Parameters.AddWithValue("$id", id);
        var digest = insert.Parameters.Add("$hash", SqliteType.Text);
        var bytes = insert.Parameters.Add("$payload", SqliteType.Blob);
        foreach (var (hash, payload) in data.Writes)
        {
            digest.Value = hash;
            bytes.Value = payload;
            insert.ExecuteNonQuery();
        }
        // Keep exactly the current and recovery manifests, including across restart.
        // Old compressed snapshots and standalone archives have no dependencies.
        using var prune = Create(db, """
            DELETE FROM run_bases WHERE scenario=$id AND EXISTS (
              SELECT 1 FROM run_recovery r WHERE r.scenario=$id AND
                json_type(CASE WHEN substr(r.payload,1,1)=X'7B' THEN CAST(r.payload AS TEXT) ELSE '{}' END, '$.blocks')='array'
            );
            DELETE FROM run_blocks WHERE scenario=$id AND hash NOT IN (
              SELECT b.value ->> '$.hash' FROM json_each($index, '$.blocks') b
              UNION ALL
              SELECT b.value ->> '$.hash' FROM run_recovery r,
              json_each(CASE WHEN substr(r.payload,1,1)=X'7B' THEN CAST(r.payload AS TEXT) ELSE '{}' END, '$.blocks') b
              WHERE r.scenario=$id
            );
            """, tx);
        prune.Parameters.AddWithValue("$id", id);
        prune.Parameters.AddWithValue("$index", System.Text.Encoding.UTF8.GetString(data.Bytes));
        prune.ExecuteNonQuery();
    }

    private static RunState Assemble(SqliteCommand query, Manifest index, bool recovery)
    {
        using var read = Create(query.Connection!, recovery
            ? "SELECT backup, unhex(hash) FROM run_blocks WHERE scenario=$scenario AND hash=$hash;"
            : "SELECT payload, unhex(hash) FROM run_blocks WHERE scenario=$scenario AND hash=$hash;", query.Transaction);
        read.Parameters.AddWithValue("$scenario", query.Parameters["$scenario"].Value!);
        var hash = read.Parameters.Add("$hash", SqliteType.Text);
        byte[] Read(Block block)
        {
            hash.Value = block.Hash;
            return ReadPayload(read, block.Codec == ZstdPage) ?? throw new SnapshotIntegrityException("Missing world block.");
        }
        var sections = index.Blocks.Where(b => b.Slots == null).ToDictionary(b => b.Kind);
        T? Section<T>(string kind) where T : class => sections.TryGetValue(kind, out var b) ? Unpack<T>(b, Read(b)) : null;
        ImmutableArray<T> Rows<T>(string kind, int count) where T : class
        {
            var rows = new T[count];
            foreach (var block in index.Blocks.Where(b => b.Kind == kind))
            {
                var slots = block.Slots!;
                var data = Unpack<T[]>(block, Read(block));
                if (data.Length != slots.Length) throw new SnapshotIntegrityException("Invalid page length.");
                for (int i = 0; i < data.Length; i++)
                {
                    var slot = slots[i];
                    if (slot == -1) continue;
                    if ((uint)slot >= count || rows[slot] != null) throw new SnapshotIntegrityException("Invalid row index.");
                    rows[slot] = data[i];
                }
            }
            if (rows.Any(r => r == null)) throw new SnapshotIntegrityException("Incomplete page.");
            return [.. rows];
        }
        ImmutableArray<CountryState> Countries()
        {
            var countries = Rows<CountryState>("countries", index.Countries);
            if (!index.Blocks.Any(b => b.Kind == "reports")) return countries;
            var reports = Rows<ReportRow>("reports", index.Countries);
            for (int i = 0; i < countries.Length; i++)
                if (countries[i].Id != reports[i].CountryId) throw new SnapshotIntegrityException("Mismatched economic report.");
            return [.. countries.Select((c, i) => c with { EconomyReport = reports[i].Report })];
        }
        SecurityState? Security()
        {
            if (Section<SecurityPage>("security") is not { } page) return null;
            return page.Value with
            {
                Defense = Rows<DefenseState>("defense", page.Defense),
                Disputes = Rows<DisputeState>("disputes", page.Disputes),
                VitalBalances = page.Balances is { } count ? Rows<RegionalVitalBalance>("balances", count) : null,
                Stations = page.Value.Stations is { } register ? register with
                {
                    Sites = Rows<Station>("sites", page.Sites!.Value),
                    Postings = Rows<Posting>("postings", page.Postings!.Value)
                } : null
            };
        }
        var core = Section<RunState>("core");
        if (core == null || core.BranchId != index.BranchId || core.SaveGeneration != index.SaveGeneration ||
            core.ScenarioId != (string)query.Parameters["$scenario"].Value! ||
            !sections.TryGetValue("flows", out var flows) || !sections.TryGetValue("news", out var news))
            throw new SnapshotIntegrityException("Incompatible world blocks.");
        return core with
        {
            Speed = index.Speed,
            Paused = index.Paused,
            ClockRemainder = index.ClockRemainder,
            World = core.World with
            {
                Date = index.Date,
                Revision = index.Revision,
                Events = Unpack<ImmutableArray<WorldEvent>>(news, Read(news)),
                EnergyFlows = Unpack<ImmutableArray<double>>(flows, Read(flows)),
                Constitution = Section<ConstitutionalState>("constitution"),
                PlayerStates = Section<FoundingLedger>("playerStates"),
                Security = Security(),
                Power = Section<PowerSystem>("power"),
                FoodMarket = Section<FoodMarketState>("food"),
                CivilTransport = Section<CivilTransportState>("transport"),
                Migration = Section<MigrationState>("migration"),
                Countries = Countries(),
                Regions = Rows<RegionState>("regions", index.Regions)
            }
        };
    }

    private static RunState Expand(SqliteCommand query, Daily delta, bool recovery)
    {
        using var basis = Create(query.Connection!, recovery
            ? "SELECT backup, digest FROM run_bases WHERE scenario=$id AND digest=$digest;"
            : "SELECT payload, digest FROM run_bases WHERE scenario=$id AND digest=$digest;", query.Transaction);
        basis.Parameters.AddWithValue("$id", query.Parameters["$scenario"].Value!);
        basis.Parameters.AddWithValue("$digest", delta.BaseHash);
        var payload = ReadPayload(basis) ?? throw new SnapshotIntegrityException("Missing snapshot basis.");
        var run = Deserialize<RunState>(payload);
        if (run.BranchId != delta.BranchId || run.SaveGeneration != delta.SaveGeneration ||
            run.World.Revision > delta.Revision || run.World.Date > delta.Date)
            throw new SnapshotIntegrityException("Incompatible snapshot basis.");
        var countries = run.World.Countries.ToBuilder();
        foreach (var (index, country) in delta.Countries)
        {
            if ((uint)index >= (uint)countries.Count || countries[index].Id != country.Id)
                throw new SnapshotIntegrityException("Invalid country in snapshot.");
            countries[index] = country;
        }
        return run with
        {
            Speed = delta.Speed,
            Paused = delta.Paused,
            ClockRemainder = delta.ClockRemainder,
            World = run.World with
            {
                Date = delta.Date,
                Revision = delta.Revision,
                Security = delta.Security,
                Countries = countries.ToImmutable(),
                Events = delta.Events
            }
        };
    }
}
