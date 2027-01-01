using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.Caching.Memory;
using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Server;

[Flags]
internal enum Layers { Food = 1, Passengers = 2, Healthcare = 4, Transport = 8, Forces = 16, Standard = 31, Freight = 32, All = 63 }

internal sealed class LiveViews(IResponseCompressionProvider compression, IConfiguration configuration) : IDisposable
{
    // Only public simulation state goes into this cache. Account, receipt, and
    // session endpoints never use it. A missed baseline always yields a full view.
    private static long Budget(IConfiguration configuration) =>
        Math.Clamp(configuration.GetValue("LiveViews:CacheMiB", 192), 16, 1024) * 1024L * 1024;
    private readonly long _budget = Budget(configuration);
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = Budget(configuration), TrackStatistics = true });
    private readonly Lock _admission = new();
    private readonly ConcurrentDictionary<Guid, Key> _baselines = new();
    private readonly ConcurrentDictionary<Key, Lazy<Task<Frame>>> _building = new();
    private sealed record Scope(Guid Branch, DateOnly? Archive, string? Territory, Layers Layers, string? Metric, bool Overview, bool LocalFood = false, bool LocalTransport = false, string? Site = null, string? Panel = null);
    private sealed record Key(Scope Scope, long Revision, bool Paused, int Speed);
    private readonly ConcurrentDictionary<(Guid, Guid, bool, bool, bool, bool), Lazy<Task<byte[]>>> _patches = new();
    private sealed record Frame(Guid Token, WorldView View)
    {
        private readonly Lock _encoding = new();

        public byte[] Body(LiveViews owner)
        {
            var cache = owner._cache;
            if (cache.TryGetValue(Token, out byte[]? body)) return body!;
            lock (_encoding)
            {
                if (cache.TryGetValue(Token, out body)) return body!;
                using var timing = BackendMetrics.Time("view.full.serialize");
                var bytes = JsonSerializer.SerializeToUtf8Bytes(View, JsonSerializerOptions.Web);
                return owner.Payload(Token, bytes);
            }
        }

        // Charge only the projection here. All selections in a revision share
        // the journeys and their path entries refer to common atlas endpoints.
        public long Weight => 1_100_000L + View.Countries.Count * 3200L +
            View.MilitaryMarkers.Count * 900L + View.Journeys.Sum(j => 320L + j.Path.Count * 16L) +
            View.Countries.Sum(c => (c.EconomyReport?.Links?.Series.Count ?? 0) * 280L +
                (c.PublicAccounts?.Archive.Length ?? 0) * 4400L + (c.PublicAccounts?.Months.Length ?? 0) * 1600L +
                (c.Progress?.History?.Years.Length ?? 0) * 640L +
                (c.Politics?.Parties.Length ?? 0) * 3600L) +
            (View.CivilTransport is { } transport ? transport.Terminals.Count * 1600L +
                transport.Movements.Count * 600L + (transport.Maritime?.Shipments.Length ?? 0) * 500L : 0) +
            (View.Freight is { } freight ? freight.Lanes.Length * 480L + freight.Ports.Length * 300L +
                freight.Reserves.Length * 160L + freight.Direct.Deliveries.Length * 96L + freight.Through.Count * 912L : 0) +
            (View.FoodMarket?.Routes.Count ?? 0) * 512L +
            (View.PassengerRoutes.Count + View.HealthcareRoutes.Count) * 1200L +
            (View.RegionValues?.Count ?? 0) * 120L + View.Countries.Sum(c => c.Regions.Count * 18_000L);
    }

    // Admission is serialised only for writes. Cache reads, projection and
    // encoding proceed independently. A regenerable payload must never force
    // out the baseline whose token was just returned to the client.
    private bool Fits(long weight) => _cache.GetCurrentStatistics()!.CurrentEstimatedSize <= _budget - weight;

    private byte[] Payload(object key, byte[] bytes)
    {
        var weight = bytes.LongLength + bytes.LongLength / 3 + 256;
        lock (_admission)
        {
            if (Fits(weight))
                _cache.Set(key, bytes, new MemoryCacheEntryOptions().SetSize(weight)
                    .SetPriority(CacheItemPriority.Low)
                    .SetSlidingExpiration(TimeSpan.FromSeconds(30)));
        }
        return bytes;
    }

    // Share compressed responses only for the lifetime of the public JSON.
    // Let ASP.NET negotiate the encoding and enforce its HTTPS policy.
    private readonly ConditionalWeakTable<byte[], ConcurrentDictionary<string, Lazy<byte[]>>> _encoded = new();

    private IResult Json(HttpResponse response, byte[] body, bool monthly = false)
    {
        const string mime = "application/json";
        response.ContentType = mime;
        var context = response.HttpContext;
        if (body.Length >= 1024 && compression.CheckRequestAcceptsCompression(context) &&
            compression.ShouldCompressResponse(context) && compression.GetCompressionProvider(context) is { } provider)
        {
            var variants = _encoded.GetOrCreateValue(body);
            var compressed = variants.GetOrAdd(provider.EncodingName, _ => new Lazy<byte[]>(() =>
            {
                using var timing = BackendMetrics.Time(monthly ? "view.month.compress" : "view.compress");
                using var buffer = new MemoryStream();
                using (var stream = provider.CreateStream(buffer)) stream.Write(body);
                return buffer.ToArray();
            }));
            response.Headers.Append("Vary", "Accept-Encoding");
            response.Headers.ContentEncoding = provider.EncodingName;
            return Results.Bytes(compressed.Value, mime);
        }
        return Results.Bytes(body, mime);
    }

    // Single-flight per key first, then bound simultaneous builds for distinct
    // selections. Never hold a slot during a cache hit, eviction or network I/O.
    // Admit the target audience in a single wave, even on a small host.
    // Throttle excess requests asynchronously, independently of network I/O.
    private readonly SemaphoreSlim _slots = new(Math.Clamp(configuration.GetValue("LiveViews:MaxConcurrentBuilds", 20), 1, 64));

    private async Task<T> Compute<T>(string operation, Func<T> work)
    {
        using (BackendMetrics.Time("view.queue")) await _slots.WaitAsync();
        try
        {
            using var sample = BackendMetrics.Time(operation);
            var start = GC.GetAllocatedBytesForCurrentThread();
            var value = work();
            BackendMetrics.Allocated(operation, GC.GetAllocatedBytesForCurrentThread() - start);
            return value;
        }
        finally { _slots.Release(); }
    }

    private async ValueTask<Frame> Get(Key key, Func<WorldView> build)
    {
        if (_cache.TryGetValue(key, out Frame? known)) return known!;
        var pending = _building.GetOrAdd(key, k => new Lazy<Task<Frame>>(async () =>
        {
            if (_cache.TryGetValue(k, out Frame? recent)) return recent!;
            var frame = new Frame(Guid.NewGuid(), await Compute("projection", build));
            var weight = frame.Weight + 512;
            if (weight <= _budget) Store(k, frame, weight);
            return frame;
        }));
        try { return await pending.Value; }
        finally { _building.TryRemove(new KeyValuePair<Key, Lazy<Task<Frame>>>(key, pending)); }
    }

    private void Store(Key key, Frame frame, long weight)
    {
        // A live step can outlast the idle timeout. Retain its public baseline
        // under the size limit and evict its token together with the projection.
        var options = new MemoryCacheEntryOptions().SetSize(weight);
        if (key.Scope.Archive != null) options.SetSlidingExpiration(TimeSpan.FromMinutes(2));
        options.RegisterPostEvictionCallback(static (_, value, _, state) =>
        {
            if (value is Frame evicted)
                ((ConcurrentDictionary<Guid, Key>)state!).TryRemove(evicted.Token, out _);
        }, _baselines);
        lock (_admission)
        {
            // Compact works in entry counts, not bytes. A batch of tiny
            // patches can free less than a single country projection needs.
            // Make room before Set, which rejects an over-budget entry.
            while (!Fits(weight))
            {
                var count = _cache.Count;
                if (count == 0) break;
                _cache.Compact(Math.Max(.15, 1d / count));
            }
            _baselines[frame.Token] = key;
            _cache.Set(key, frame, options);
        }
    }

    private ValueTask<Frame> Project(WorldRunner runner, RunState run, double achieved, Key key) => Get(key, () =>
    {
        var s = key.Scope;
        var view = WorldViews.Create(runner, run, s.Archive != null, achieved, s.Territory, false, s.Layers, s.Metric,
            s.LocalFood, s.LocalTransport, s.Site, regionalForcesOnly: s.Overview && s.Territory == null, panel: s.Panel);
        return s.Overview && s.Layers.HasFlag(Layers.Forces) ? Overview(view, s.Territory) : view;
    });

    // Strictly the public, live, unfiltered opening view. Reuse the same cache
    // tokens and patch representation as HTTP, including after a reconnect.
    public async ValueTask<(Guid Token, byte[]? Patch)> OverviewUpdateAsync(WorldRunner runner, RunState run, double achieved, Guid previous)
    {
        var scope = new Scope(run.BranchId, null, null, Layers.Forces, null, true);
        Frame? basis = null;
        if (_baselines.TryGetValue(previous, out var old) && old.Scope == scope)
            _cache.TryGetValue(old, out basis);
        var current = await Project(runner, run, achieved, new(scope, run.World.Revision, run.Paused, run.Speed));
        if (current.Token == previous || basis == null || basis.Token != previous)
            return (current.Token, null);
        return (current.Token, await Patch(basis, current, countryFields: true, journeys: true));
    }

    public async ValueTask<IResult> ReadAsync(HttpResponse response, WorldRunner runner, RunState run, DateOnly? archive, double achieved,
        string? territory, int flags, string? metric, Guid? since, Guid? fromView, bool overview, bool localFood, bool localTransport, string? site)
    {
        if (flags is < 0 or > (int)Layers.All || (metric != null && !RegionalIndicators.Supported(metric))) return Results.BadRequest();
        if (since.HasValue && fromView.HasValue) return Results.BadRequest();
        var layers = (Layers)flags;
        if (site?.Length > 160) return Results.BadRequest();
        localFood &= territory != null && layers.HasFlag(Layers.Food);
        localTransport &= layers.HasFlag(Layers.Transport) && (territory != null || !string.IsNullOrEmpty(site));
        var panel = response.HttpContext.Request.Query["panel"].ToString();
        if (panel is not ("" or "basic" or "economy" or "tax" or "politics")) return Results.BadRequest();
        var scope = new Scope(run.BranchId, archive, territory, layers, metric, overview,
            localFood, localTransport, localTransport ? site : null, territory == null || panel == "" ? null : panel);
        var key = new Key(scope, run.World.Revision, run.Paused, run.Speed);
        // Retain a valid baseline for this request even if inserting the new
        // projection displaces it from the shared cache.
        Frame? basis = null;
        var reason = "initial";
        if ((since ?? fromView) is Guid token)
        {
            reason = "missing";
            if (_baselines.TryGetValue(token, out var previousKey))
            {
                if (previousKey.Scope.Branch != scope.Branch || previousKey.Scope.Archive != scope.Archive ||
                    !fromView.HasValue && previousKey.Scope != scope) reason = "scope";
                else if (_cache.TryGetValue(previousKey, out Frame? previous) && previous!.Token == token)
                    basis = previous;
            }
        }
        var monthly = basis != null && DifferentMonth(basis.View.Date, run.World.Date);
        using var elapsed = BackendMetrics.Time(monthly ? "view.month.total" : "view.total");
        var current = await Project(runner, run, achieved, key);
        response.Headers.CacheControl = "no-store";
        response.Headers["X-View"] = current.Token.ToString();
        response.Headers["X-Clock"] = FormattableString.Invariant($"{(double)run.ClockRemainder / SimulationClock.Day},{achieved}");
        if ((since ?? fromView) == current.Token)
        {
            Interlocked.Increment(ref BackendMetrics.Unchanged);
            return Results.StatusCode(StatusCodes.Status304NotModified);
        }
        if (basis is { } old)
        {
            var headers = response.HttpContext.Request.Headers;
            var diff = await Patch(old, current, headers["X-Country-Fields"] == "1",
                !overview && layers.HasFlag(Layers.Forces) && headers["X-Marker-Spans"] == "1", headers["X-Journey-Fields"] == "1",
                headers["X-Nested-Fields"] == "1");
            reason = "size";
            if (!_cache.TryGetValue(current.Token, out byte[]? body) || diff.Length < body!.Length)
            {
                Interlocked.Increment(ref BackendMetrics.Patches);
                return Json(response, diff, monthly);
            }
        }
        response.Headers["X-View-Full"] = reason;
        BackendMetrics.RecordFull(reason);
        return Json(response, current.Body(this), monthly);
    }

    private async ValueTask<byte[]> Patch(Frame old, Frame current, bool countryFields, bool spans = false, bool journeys = false, bool nested = false)
    {
        var pair = (old.Token, current.Token, countryFields, spans, journeys, nested);
        if (_cache.TryGetValue(pair, out byte[]? diff)) return diff!;
        var pending = _patches.GetOrAdd(pair, _ => new Lazy<Task<byte[]>>(async () =>
        {
            // Another request may have finished and removed its pending
            // entry between the first cache check and GetOrAdd.
            if (_cache.TryGetValue(pair, out byte[]? ready)) return ready!;
            var bytes = await Compute("patch", () => Diff(old, current, countryFields, spans, journeys, nested));
            return Payload(pair, bytes);
        }));
        try { return await pending.Value; }
        finally { _patches.TryRemove(new KeyValuePair<(Guid, Guid, bool, bool, bool, bool), Lazy<Task<byte[]>>>(pair, pending)); }
    }

    private static readonly ConditionalWeakTable<IReadOnlyList<MilitaryMarkerView>, Lazy<MarkerIndex>> Markers = new();
    private sealed class MarkerIndex(IReadOnlyList<MilitaryMarkerView> markers)
    {
        public readonly ILookup<string, MilitaryMarkerView> Detail =
            markers.Where(m => !m.ApproximateSite).ToLookup(m => m.CountryId);
        public readonly HashSet<string> Anchors = markers.Select(m => m.Territory.Id).ToHashSet();
        public readonly MilitaryMarkerView[] Totals = Summarize(markers, null);

        public static MilitaryMarkerView[] Summarize(IReadOnlyList<MilitaryMarkerView> rows, string? territory) =>
            [.. rows.Where(m => !m.ApproximateSite && !m.National && m.Personnel > 0)
                .OrderByDescending(m => m.Territory.Id == territory).ThenByDescending(m => m.Personnel)
                .GroupBy(m => m.CountryId)
                .Select(g => g.First() with { Service = "Summary", Personnel = g.Sum(m => m.Personnel) })];
    }

    private static WorldView Overview(WorldView view, string? territory)
    {
        var index = Markers.GetValue(view.MilitaryMarkers, static rows => new(() => new(rows))).Value;
        if (territory == null) return view with { MilitaryMarkers = index.Totals };
        var selected = view.Countries is WorldViews.SelectedCountries { Selected: >= 0 } detail
            ? detail[detail.Selected].Id
            : view.Countries.FirstOrDefault(c => c.Id == territory || c.Regions.Any(r => r.Id == territory))?.Id;
        // A selected region can change both the badge anchor and its stable sorting order.
        var totals = index.Anchors.Contains(territory) ? MarkerIndex.Summarize(view.MilitaryMarkers, territory) : index.Totals;
        if (selected == null) return view with { MilitaryMarkers = totals };
        return view with { MilitaryMarkers = [.. totals.Where(m => m.CountryId != selected), .. index.Detail[selected]] };
    }

    private static bool DifferentMonth(DateOnly a, DateOnly b) => a.Year != b.Year || a.Month != b.Month;

    // Only public, immutable JSON generated by the server can become a fragment.
    // The pair caches release these bytes when either revision is collected.
    [JsonConverter(typeof(FragmentWriter))]
    private sealed class Fragment
    {
        internal byte[] Bytes { get; }
        // PairCache already serializes the first build. Materialize its
        // fragments together instead of synchronizing once per country.
        internal Fragment(object value)
        {
            using var timing = BackendMetrics.Time("view.shared.serialize");
            Bytes = JsonSerializer.SerializeToUtf8Bytes(value, Web);
        }
    }

    private sealed class FragmentWriter : JsonConverter<Fragment>
    {
        public override Fragment Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();
        public override void Write(Utf8JsonWriter writer, Fragment value, JsonSerializerOptions options) =>
            writer.WriteRawValue(value.Bytes, skipInputValidation: true);
    }

    private static readonly PairCache<object, Fragment> CommonChanges =
        new((before, after) => Same(before, after) ? null : new Fragment(after));

    private sealed record RowDelta(Dictionary<string, object?> Set,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<string>? Remove,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Rows? Regions = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SeriesTail? Series = null);
    private sealed record SeriesTail(int Offset, EconomicSample[] Samples);
    private sealed record Rows(int Length, int Tail, Dictionary<int, object> Items,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<int, object>? Fields = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<int[]>? Spans = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? Order = null);
    private static readonly JsonSerializerOptions Web = JsonSerializerOptions.Web;
    private static readonly System.Text.Json.Serialization.Metadata.JsonPropertyInfo[] Fields =
        [.. Web.GetTypeInfo<WorldView>().Properties.Where(p => p.Get != null && p.Name is not ("countries" or "militaryMarkers" or "journeys"))];
    private static readonly System.Text.Json.Serialization.Metadata.JsonPropertyInfo[] CountryFields =
        [.. Web.GetTypeInfo<CountryView>().Properties.Where(p => p.Get != null)];

    private static readonly System.Text.Json.Serialization.Metadata.JsonPropertyInfo[] JourneyFields =
        [.. Web.GetTypeInfo<JourneyView>().Properties.Where(p => p.Get != null)];

    private static readonly ConcurrentDictionary<Type, Func<object, object?>[]> Readers = new();

    // Compare the public projection directly. Records with the same nested
    // references take the fast path. Rebuilt collections compare by value.
    private static bool Same(object? x, object? y, int depth = 0)
    {
        if (Equals(x, y)) return true;
        if (x == null || y == null || x.GetType() != y.GetType() || x is string || depth >= 16) return false;
        if (x is System.Collections.ICollection xc && y is System.Collections.ICollection yc && xc.Count != yc.Count)
            return false;
        if (x is System.Collections.IEnumerable left && y is System.Collections.IEnumerable right)
        {
            var a = left.GetEnumerator();
            var b = right.GetEnumerator();
            try
            {
                while (a.MoveNext())
                    if (!b.MoveNext() || !Same(a.Current, b.Current, depth + 1)) return false;
                return !b.MoveNext();
            }
            finally
            {
                (a as IDisposable)?.Dispose();
                (b as IDisposable)?.Dispose();
            }
        }
        var getters = Readers.GetOrAdd(x.GetType(), static key =>
        {
            var type = Web.GetTypeInfo(key);
            return type.Kind != System.Text.Json.Serialization.Metadata.JsonTypeInfoKind.Object
                ? [] : [.. type.Properties.Where(p => p.Get != null).Select(p => p.Get!)];
        });
        if (getters.Length == 0) return false;
        foreach (var get in getters)
            if (!Same(get(x), get(y), depth + 1)) return false;
        return true;
    }

    private static Rows? ChangedRows<T>(IReadOnlyList<T> old, IReadOnlyList<T> rows) where T : class
    {
        if (ReferenceEquals(old, rows)) return null;
        var tail = 0;
        if (old.Count != rows.Count)
            while (tail < Math.Min(old.Count, rows.Count) && Same(old[^(tail + 1)], rows[^(tail + 1)])) tail++;
        var changes = new Dictionary<int, object>();
        for (var i = 0; i < rows.Count - tail; i++)
            if (i >= old.Count - tail || !Same(old[i], rows[i])) changes[i] = rows[i];
        return changes.Count == 0 && rows.Count == old.Count ? null : new(rows.Count, tail, changes);
    }

    // Only the two exact immutable projections can share a diff. Weak keys do
    // not retain expired revisions or mix archive, detail and summary rows.
    private sealed class PairCache<T, TResult>(Func<T, T, TResult?> compare)
        where T : class where TResult : class
    {
        private readonly ConditionalWeakTable<T, ConditionalWeakTable<T, Lazy<TResult?>>> entries = new();
        public TResult? Get(T before, T after)
        {
            if (ReferenceEquals(before, after)) return null;
            var next = entries.GetOrCreateValue(before);
            return next.TryGetValue(after, out var saved) ? saved.Value : Build(next, before, after);
        }
        private TResult? Build(ConditionalWeakTable<T, Lazy<TResult?>> next, T before, T after) =>
            next.GetValue(after, row => new(() => compare(before, row))).Value;
    }

    private static readonly PairCache<CountryView, RowDelta> SharedCountries = new((a, b) =>
        ChangedFields(a, b, CountryFields));
    private static readonly PairCache<IReadOnlyList<JourneyView>, Fragment> SharedJourneys = new((before, after) =>
        ChangedJourneys(before, after) is { } rows ? new Fragment(rows) : null);
    private static readonly PairCache<IReadOnlyList<MilitaryMarkerView>, Rows> SharedMarkers = new(ChangedRows);
    private static readonly System.Text.Json.Serialization.Metadata.JsonPropertyInfo[] RegionFields =
        [.. Web.GetTypeInfo<RegionView>().Properties.Where(p => p.Get != null)];

    private static RowDelta? CountryDelta(CountryView before, CountryView after, bool nested)
    {
        var delta = SharedCountries.Get(before, after);
        if (!nested || delta == null) return delta;
        var set = delta.Set;
        Rows? regions = null;
        SeriesTail? tail = null;
        if (set.ContainsKey("regions") && before.Regions.Count == after.Regions.Count &&
            before.Regions.Select(r => r.Id).SequenceEqual(after.Regions.Select(r => r.Id)))
        {
            var fields = new Dictionary<int, object>();
            for (int i = 0; i < after.Regions.Count; i++)
                if (ChangedFields(before.Regions[i], after.Regions[i], RegionFields) is { } edit) fields.Add(i, edit);
            set = new(set);
            set.Remove("regions");
            if (fields.Count > 0) regions = new(after.Regions.Count, 0, new(), fields);
        }
        if (set.ContainsKey("economyReport") && before.EconomyReport?.Links?.Series is { Count: > 0 } previous &&
            after.EconomyReport is { Links: { } links } report && links.Series.Count >= previous.Count &&
            links.Series.Take(previous.Count).SequenceEqual(previous))
        {
            tail = new(previous.Count, [.. links.Series.Skip(previous.Count)]);
            set = new(set) { ["economyReport"] = report with { Links = links with { Series = [] } } };
        }
        return delta with { Set = set, Regions = regions, Series = tail };
    }

    private static readonly PairCache<IReadOnlyList<CountryView>, Rows> SharedSummary = new((a, b) => CountryRows(a, b, false, shared: true));
    private static readonly PairCache<IReadOnlyList<CountryView>, Rows> SharedNested = new((a, b) => CountryRows(a, b, true, shared: true));

    private static Rows? ChangedCountries(IReadOnlyList<CountryView> old, IReadOnlyList<CountryView> rows, bool nested)
    {
        if (ReferenceEquals(old, rows)) return null;
        if (old is not WorldViews.SelectedCountries a || rows is not WorldViews.SelectedCountries b || old.Count != rows.Count)
            return CountryRows(old, rows, nested);
        var shared = (nested ? SharedNested : SharedSummary).Get(a.Summary, b.Summary);
        if (shared != null && shared.Fields == null) return ChangedRows(old, rows);
        // Both the previous and current selections can override common fields.
        var fields = shared?.Fields == null ? new Dictionary<int, object>() : new(shared.Fields);
        Replace(a.Selected);
        if (b.Selected != a.Selected) Replace(b.Selected);
        return fields.Count == 0 ? null : new(rows.Count, 0, new(), fields);

        void Replace(int i)
        {
            if (i < 0) return;
            if (CountryDelta(old[i], rows[i], nested) is { } delta) fields[i] = delta;
            else fields.Remove(i);
        }
    }

    private static Rows? CountryRows(IReadOnlyList<CountryView> old, IReadOnlyList<CountryView> rows, bool nested, bool shared = false)
    {
        if (ReferenceEquals(old, rows)) return null;
        if (old.Count != rows.Count) return ChangedRows(old, rows);
        Dictionary<int, object>? fields = null;
        for (var i = 0; i < rows.Count; i++)
        {
            var before = old[i];
            var after = rows[i];
            if (before.Id != after.Id) return ChangedRows(old, rows);
            if (ReferenceEquals(before, after)) continue;
            if (CountryDelta(before, after, nested) is { } delta)
                (fields ??= new())[i] = shared ? new Fragment(delta) : delta;
        }
        return fields == null ? null : new(rows.Count, 0, new(), fields);
    }

    private static RowDelta? ChangedFields(object before, object after,
        System.Text.Json.Serialization.Metadata.JsonPropertyInfo[] properties)
    {
        Dictionary<string, object?>? set = null;
        List<string>? remove = null;
        foreach (var field in properties)
        {
            var value = field.Get!(after);
            if (Same(field.Get(before), value)) continue;
            // An omitted property must disappear when leaving a detailed view.
            // Explicit nulls, on the other hand, are part of the JSON contract.
            if (field.ShouldSerialize?.Invoke(after, value) == false) (remove ??= []).Add(field.Name);
            else (set ??= new())[field.Name] = value;
        }
        return set == null && remove == null ? null : new(set ?? new(), remove);
    }

    // Most days only progress, fatigue, costs and elapsed days change. Keep
    // paths and endpoints on the client across arrivals and new departures.
    private static Rows? ChangedJourneys(IReadOnlyList<JourneyView> old, IReadOnlyList<JourneyView> rows)
    {
        if (ReferenceEquals(old, rows)) return null;
        var positions = new Dictionary<(string, string, string), int>(old.Count);
        for (var i = 0; i < old.Count; i++)
            positions[(old[i].CountryId, old[i].FormationId, old[i].Id)] = i;
        var items = new Dictionary<int, object>();
        Dictionary<int, object>? fields = null;
        int[]? order = null;
        for (var i = 0; i < rows.Count; i++)
        {
            var next = rows[i];
            if (!positions.TryGetValue((next.CountryId, next.FormationId, next.Id), out var prior))
            {
                items.Add(i, next);
                prior = -1;
            }
            else if (old[prior] != next && ChangedFields(old[prior], next, JourneyFields) is { } delta)
                (fields ??= new())[i] = delta;
            if (prior != i) (order ??= Enumerable.Range(0, rows.Count).ToArray())[i] = prior;
        }
        return fields == null && order == null && old.Count == rows.Count
            ? null : new(rows.Count, 0, items, fields, Order: order);
    }

    // Each span is [destination, source, count]. Record equality includes the endpoint
    // and every public field. Repeated markers can safely copy the same source row.
    private static Rows MarkerSpans(IReadOnlyList<MilitaryMarkerView> before, IReadOnlyList<MilitaryMarkerView> after, Rows edits)
    {
        if (edits.Items.Count < 8 || before.Count == 0) return edits;
        var index = new Dictionary<MilitaryMarkerView, int>(before.Count);
        for (int i = 0; i < before.Count; i++) index.TryAdd(before[i], i);
        var items = new Dictionary<int, object>();
        var spans = new List<int[]>();
        for (int i = 0; i < after.Count; i++)
        {
            if (!index.TryGetValue(after[i], out var source))
            {
                items.Add(i, after[i]);
                continue;
            }
            if (spans.Count > 0 && spans[^1] is var last && last[0] + last[2] == i && last[1] + last[2] == source)
                last[2]++;
            else spans.Add([i, source, 1]);
        }
        // Estimate wire cost without serializing and compressing both alternatives.
        return spans.Count > 0 && (edits.Items.Count - items.Count) * 6 > spans.Count + 2
            ? new(after.Count, 0, items, Spans: spans) : edits;
    }

    private static byte[] Diff(Frame previous, Frame current, bool countryFields, bool spans, bool journeys, bool nested)
    {
        var before = previous.View;
        var after = current.View;
        var changes = new Dictionary<string, object?>();
        var rows = new Dictionary<string, object>();
        var monthly = DifferentMonth(before.Date, after.Date);
        using (BackendMetrics.Time(monthly ? "view.month.compare" : "view.compare"))
        {
            var countries = countryFields ? ChangedCountries(before.Countries, after.Countries, nested) : ChangedRows(before.Countries, after.Countries);
            if (countries != null) rows.Add("countries", countries);
            if (SharedMarkers.Get(before.MilitaryMarkers, after.MilitaryMarkers) is { } markers)
                rows.Add("militaryMarkers", spans ? MarkerSpans(before.MilitaryMarkers, after.MilitaryMarkers, markers) : markers);
            if (journeys)
            {
                if (SharedJourneys.Get(before.Journeys, after.Journeys) is { } movements) rows.Add("journeys", movements);
            }
            else if (CommonChanges.Get(before.Journeys, after.Journeys) is { } full) changes.Add("journeys", full);
            foreach (var field in Fields)
            {
                var value = field.Get!(after);
                var prior = field.Get(before);
                if (prior != null && value != null && field.Name is
                    "events" or "energyRoutes" or "civicMarkers" or "impacts" or "battleMarkers" or "currencyUnits" or
                    "administration" or "occupations" or "contestedControl" or "oppositionRegions" or "nuclearReserves" or "strategic" or "constitution")
                {
                    if (CommonChanges.Get(prior, value) is { } fragment) changes.Add(field.Name, fragment);
                }
                else if (!Same(prior, value)) changes.Add(field.Name, value);
            }
        }
        using var timing = BackendMetrics.Time(monthly ? "view.month.serialize" : "view.serialize");
        return JsonSerializer.SerializeToUtf8Bytes(new { patch = previous.Token, changes, rows }, Web);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _baselines.Clear();
        _slots.Dispose();
    }
}

internal static class RegionalIndicators
{
    internal static double Cost(WorldSim.Core.RegionState region) =>
        Math.Max(.001, region.PriceIndex * (.75 + .25 * (region.Housing?.Rent ?? 1)));

    internal static int? Specialization(WorldSim.Core.ProductionAccounts p)
    {
        ReadOnlySpan<double> sectors = [p.Agriculture, p.Energy, p.Industry.ValueAdded, p.Services.ValueAdded,
            p.PublicServices + p.Defense];
        var leader = -1;
        for (int i = 0; i < sectors.Length; i++)
            if (sectors[i] > 0 && (leader < 0 || sectors[i] > sectors[leader])) leader = i;
        return leader < 0 ? null : leader;
    }

    public static bool Supported(string metric) => metric is "livingCost" or "realIncome" or "industryGroup" or "density" or "migration" or "gdp" or "unemployment"
        or "hazardRisk" or "hazardImpact" or "learningGap" or "returnRisk" or "damage" or "industryTechnology" or "servicesTechnology" or "educationCoverage" or "healthcareCoverage"
        or "tourismNights" or "tourismOccupancy" or "tourismReceipts" or "tourismShare";

    public static double? Value(RegionView r, string metric) => metric switch
    {
        "livingCost" => r.LivingCost,
        "realIncome" => r.RealIncome,
        "industryGroup" => r.IndustryGroup,
        "density" when r.AreaKm2 > 0 => r.PresentPopulation / r.AreaKm2,
        "migration" => r.Migration?.NetPerThousand,
        "gdp" => r.GdpPerCapita,
        "unemployment" => 1 - r.Employment,
        "damage" => r.DamageShare,
        "hazardRisk" => r.HazardRisk,
        "hazardImpact" => r.HazardImpact,
        "learningGap" => r.LearningGap,
        "returnRisk" => r.ReturnRisk,
        "industryTechnology" when r.TechnologyProgress is { Frontier.Industry: > 0 } t => t.InUse.Industry / t.Frontier.Industry,
        "servicesTechnology" when r.TechnologyProgress is { Frontier.Services: > 0 } t => t.InUse.Services / t.Frontier.Services,
        "educationCoverage" => r.Services?.EducationCoverage,
        "healthcareCoverage" => r.Services?.HealthcareCoverage,
        "tourismNights" when r.PresentPopulation > 0 => r.Tourism?.BedNights * 1000d / r.PresentPopulation,
        "tourismOccupancy" when r.Tourism is { AvailableBedNights: > 0 } t => (double)t.BedNights / t.AvailableBedNights,
        "tourismReceipts" when r.PresentPopulation > 0 => r.Tourism?.ForeignReceiptsUsd * 1_000_000 / r.PresentPopulation,
        "tourismShare" when r.Tourism is { GrossValueAdded: > 0 } t => t.VisitorValueAdded / t.GrossValueAdded,
        _ => null
    };
}
