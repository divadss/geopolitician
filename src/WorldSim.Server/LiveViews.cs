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
internal enum Layers { Food = 1, Passengers = 2, Healthcare = 4, Transport = 8, Forces = 16, All = 31 }

internal sealed class LiveViews(IResponseCompressionProvider compression, IConfiguration configuration) : IDisposable
{
    // Only public simulation state goes into this cache. Account, receipt, and
    // session endpoints never use it. A missed baseline always yields a full view.
    private static long Budget(IConfiguration configuration) =>
        Math.Clamp(configuration.GetValue("LiveViews:CacheMiB", 192), 16, 1024) * 1024L * 1024;
    private readonly long _budget = Budget(configuration);
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = Budget(configuration) });
    private readonly ConcurrentDictionary<Key, Lazy<Frame>> _building = new();
    private sealed record Scope(Guid Branch, DateOnly? Archive, string? Territory, Layers Layers, string? Metric, bool Overview, bool LocalFood = false, bool LocalTransport = false, string? Site = null);
    private sealed record Key(Scope Scope, long Revision, bool Paused, int Speed);
    private readonly ConcurrentDictionary<(Guid, Guid, bool, bool, bool), Lazy<byte[]>> _patches = new();
    private sealed record Frame(Guid Token, WorldView View)
    {
        public Lazy<byte[]> Body { get; } = new(() => JsonSerializer.SerializeToUtf8Bytes(View, JsonSerializerOptions.Web));
        // Reserve headroom for the projection and a possible full response.
        public long Weight => 2_000_000L + View.MilitaryMarkers.Count * 900L +
            (View.CivilTransport is { } transport ? transport.Terminals.Count * 1600L +
                transport.Movements.Count * 600L + (transport.Maritime?.Shipments.Length ?? 0) * 500L : 0) +
            (View.FoodMarket?.Routes.Count ?? 0) * 512L +
            (View.PassengerRoutes.Count + View.HealthcareRoutes.Count) * 1200L +
            (View.RegionValues?.Count ?? 0) * 120L + View.Countries.Sum(c => c.Regions.Count * 18_000L);
    }

    // Share compressed responses only for the lifetime of the public JSON.
    // Let ASP.NET negotiate the encoding and enforce its HTTPS policy.
    private readonly ConditionalWeakTable<byte[], ConcurrentDictionary<string, Lazy<byte[]>>> _encoded = new();

    private IResult Json(HttpResponse response, byte[] body)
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

    private Frame Get(Key key, Func<WorldView> build)
    {
        if (_cache.TryGetValue(key, out Frame? known)) return known!;
        var pending = _building.GetOrAdd(key, k => new Lazy<Frame>(() =>
        {
            if (_cache.TryGetValue(k, out Frame? recent)) return recent!;
            using var sample = BackendMetrics.Time("projection");
            var frame = new Frame(Guid.NewGuid(), build());
            var life = TimeSpan.FromMinutes(2);
            var weight = frame.Weight;
            if (weight + 512 > _budget) return frame;
            var options = new MemoryCacheEntryOptions().SetSize(weight).SetSlidingExpiration(life);
            _cache.Set(k, frame, options);
            // MemoryCache rejects the triggering entry before evicting old ones.
            // Give the newest view one more chance, without growing the budget.
            if (!_cache.TryGetValue(k, out _))
            {
                _cache.Compact(0.15);
                _cache.Set(k, frame, options);
                if (!_cache.TryGetValue(k, out _)) return frame;
            }
            _cache.Set(frame.Token, k, new MemoryCacheEntryOptions().SetSize(512).SetSlidingExpiration(life));
            return frame;
        }));
        try { return pending.Value; }
        finally { _building.TryRemove(new KeyValuePair<Key, Lazy<Frame>>(key, pending)); }
    }

    private Frame Project(WorldRunner runner, RunState run, double achieved, Key key) => Get(key, () =>
    {
        var s = key.Scope;
        var view = WorldViews.Create(runner, run, s.Archive != null, achieved, s.Territory, false, s.Layers, s.Metric,
            s.LocalFood, s.LocalTransport, s.Site, regionalForcesOnly: s.Overview && s.Territory == null);
        return s.Overview && s.Layers.HasFlag(Layers.Forces) ? Overview(view, s.Territory) : view;
    });

    // Strictly the public, live, unfiltered opening view. Reuse the same cache
    // tokens and patch representation as HTTP, including after a reconnect.
    public (Guid Token, byte[]? Patch) OverviewUpdate(WorldRunner runner, RunState run, double achieved, Guid previous)
    {
        var scope = new Scope(run.BranchId, null, null, Layers.Forces, null, true);
        var current = Project(runner, run, achieved, new(scope, run.World.Revision, run.Paused, run.Speed));
        if (current.Token == previous || !_cache.TryGetValue(previous, out Key? old) || old!.Scope != scope ||
            !_cache.TryGetValue(old, out Frame? basis) || basis!.Token != previous)
            return (current.Token, null);
        return (current.Token, Patch(basis, current, countryFields: true, journeys: true));
    }

    public IResult Read(HttpResponse response, WorldRunner runner, RunState run, DateOnly? archive, double achieved,
        string? territory, int flags, string? metric, Guid? since, Guid? fromView, bool overview, bool localFood, bool localTransport, string? site)
    {
        if (flags is < 0 or > (int)Layers.All || (metric != null && !RegionalIndicators.Supported(metric))) return Results.BadRequest();
        if (since.HasValue && fromView.HasValue) return Results.BadRequest();
        var layers = (Layers)flags;
        if (site?.Length > 160) return Results.BadRequest();
        localFood &= territory != null && layers.HasFlag(Layers.Food);
        localTransport &= layers.HasFlag(Layers.Transport) && (territory != null || !string.IsNullOrEmpty(site));
        var scope = new Scope(run.BranchId, archive, territory, layers, metric, overview,
            localFood, localTransport, localTransport ? site : null);
        var key = new Key(scope, run.World.Revision, run.Paused, run.Speed);
        // Retain a valid baseline for this request even if inserting the new
        // projection displaces it from the shared cache.
        Frame? basis = null;
        var reason = "initial";
        if ((since ?? fromView) is Guid token)
        {
            reason = "missing";
            if (_cache.TryGetValue(token, out Key? previousKey) && previousKey != null)
            {
                if (previousKey.Scope.Branch != scope.Branch || previousKey.Scope.Archive != scope.Archive ||
                    !fromView.HasValue && previousKey.Scope != scope) reason = "scope";
                else if (_cache.TryGetValue(previousKey, out Frame? previous) && previous!.Token == token)
                    basis = previous;
            }
        }
        var current = Project(runner, run, achieved, key);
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
            var diff = Patch(old, current, headers["X-Country-Fields"] == "1",
                !overview && layers.HasFlag(Layers.Forces) && headers["X-Marker-Spans"] == "1", headers["X-Journey-Fields"] == "1");
            reason = "size";
            if (!current.Body.IsValueCreated || diff.Length < current.Body.Value.Length)
            {
                Interlocked.Increment(ref BackendMetrics.Patches);
                return Json(response, diff);
            }
        }
        response.Headers["X-View-Full"] = reason;
        Interlocked.Increment(ref BackendMetrics.Full);
        return Json(response, current.Body.Value);
    }

    private byte[] Patch(Frame old, Frame current, bool countryFields, bool spans = false, bool journeys = false)
    {
        var pair = (old.Token, current.Token, countryFields, spans, journeys);
        if (_cache.TryGetValue(pair, out byte[]? diff)) return diff!;
        var pending = _patches.GetOrAdd(pair, _ => new Lazy<byte[]>(() =>
        {
            // Another request may have finished and removed its pending
            // entry between the first cache check and GetOrAdd.
            if (_cache.TryGetValue(pair, out byte[]? ready)) return ready!;
            var bytes = Diff(old, current, countryFields, spans, journeys);
            return _cache.Set(pair, bytes, new MemoryCacheEntryOptions().SetSize(bytes.Length + 256)
                .SetSlidingExpiration(TimeSpan.FromSeconds(30)));
        }));
        try { return pending.Value; }
        finally { _patches.TryRemove(new KeyValuePair<(Guid, Guid, bool, bool, bool), Lazy<byte[]>>(pair, pending)); }
    }

    private static WorldView Overview(WorldView view, string? territory)
    {
        var selected = territory == null ? null : view.Countries.FirstOrDefault(c =>
            c.Id == territory || c.Regions.Any(r => r.Id == territory))?.Id;
        // Match the map's stable ordering and fallback anchor for each badge.
        var totals = view.MilitaryMarkers.Where(m => m.CountryId != selected && !m.ApproximateSite && !m.National && m.Personnel > 0)
            .OrderByDescending(m => m.Territory.Id == territory).ThenByDescending(m => m.Personnel)
            .GroupBy(m => m.CountryId)
            .Select(g => g.First() with { Service = "Summary", Personnel = g.Sum(m => m.Personnel) });
        var detail = view.MilitaryMarkers.Where(m => m.CountryId == selected && !m.ApproximateSite);
        return view with { MilitaryMarkers = [.. totals, .. detail] };
    }

    private sealed record RowDelta(Dictionary<string, object?> Set,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<string>? Remove);
    private sealed record Rows(int Length, int Tail, Dictionary<int, object> Items,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<int, RowDelta>? Fields = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] List<int[]>? Spans = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int[]? Order = null);
    private static readonly JsonSerializerOptions Web = JsonSerializerOptions.Web;
    private static readonly System.Text.Json.Serialization.Metadata.JsonPropertyInfo[] Fields =
        [.. Web.GetTypeInfo<WorldView>().Properties.Where(p => p.Get != null && p.Name is not ("countries" or "militaryMarkers" or "journeys"))];
    private static readonly System.Text.Json.Serialization.Metadata.JsonPropertyInfo[] CountryFields =
        [.. Web.GetTypeInfo<CountryView>().Properties.Where(p => p.Get != null)];

    private static readonly System.Text.Json.Serialization.Metadata.JsonPropertyInfo[] JourneyFields =
        [.. Web.GetTypeInfo<JourneyView>().Properties.Where(p => p.Get != null)];

    // Compare the public projection directly. Records with the same nested
    // references take the fast path. Rebuilt collections compare by value.
    private static bool Same(object? x, object? y, int depth = 0)
    {
        if (Equals(x, y)) return true;
        if (x == null || y == null || x.GetType() != y.GetType() || x is string || depth >= 16) return false;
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
        var type = Web.GetTypeInfo(x.GetType());
        if (type.Kind != System.Text.Json.Serialization.Metadata.JsonTypeInfoKind.Object || type.Properties.Count == 0) return false;
        foreach (var prop in type.Properties)
            if (prop.Get is { } get && !Same(get(x), get(y), depth + 1)) return false;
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

    private static Rows? ChangedCountries(IReadOnlyList<CountryView> old, IReadOnlyList<CountryView> rows)
    {
        if (ReferenceEquals(old, rows)) return null;
        if (old.Count != rows.Count) return ChangedRows(old, rows);
        Dictionary<int, RowDelta>? fields = null;
        for (var i = 0; i < rows.Count; i++)
        {
            var before = old[i];
            var after = rows[i];
            if (before.Id != after.Id) return ChangedRows(old, rows);
            if (before == after) continue;
            if (ChangedFields(before, after, CountryFields) is { } delta) (fields ??= new())[i] = delta;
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
        Dictionary<int, RowDelta>? fields = null;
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

    private static byte[] Diff(Frame previous, Frame current, bool countryFields, bool spans, bool journeys)
    {
        using var sample = BackendMetrics.Time("patch");
        var before = previous.View;
        var after = current.View;
        var changes = new Dictionary<string, object?>();
        var rows = new Dictionary<string, Rows>();
        var countries = countryFields ? ChangedCountries(before.Countries, after.Countries) : ChangedRows(before.Countries, after.Countries);
        if (countries != null) rows.Add("countries", countries);
        if (ChangedRows(before.MilitaryMarkers, after.MilitaryMarkers) is { } markers)
            rows.Add("militaryMarkers", spans ? MarkerSpans(before.MilitaryMarkers, after.MilitaryMarkers, markers) : markers);
        if (journeys)
        {
            if (ChangedJourneys(before.Journeys, after.Journeys) is { } movements) rows.Add("journeys", movements);
        }
        else if (!Same(before.Journeys, after.Journeys)) changes.Add("journeys", after.Journeys);
        foreach (var field in Fields)
        {
            var value = field.Get!(after);
            if (!Same(field.Get(before), value)) changes.Add(field.Name, value);
        }
        return JsonSerializer.SerializeToUtf8Bytes(new { patch = previous.Token, changes, rows }, Web);
    }

    public void Dispose() => _cache.Dispose();
}

internal static class RegionalIndicators
{
    public static bool Supported(string metric) => metric is "density" or "migration" or "gdp" or "unemployment"
        or "damage" or "industryTechnology" or "servicesTechnology" or "educationCoverage" or "healthcareCoverage"
        or "tourismNights" or "tourismOccupancy" or "tourismReceipts" or "tourismShare";

    public static double? Value(RegionView r, string metric) => metric switch
    {
        "density" when r.AreaKm2 > 0 => r.PresentPopulation / r.AreaKm2,
        "migration" => r.Migration?.NetPerThousand,
        "gdp" => r.GdpPerCapita,
        "unemployment" => 1 - r.Employment,
        "damage" => r.DamageShare,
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
