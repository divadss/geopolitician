using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal sealed record CabinetSubscription(string Endpoint, bool Enabled, Guid Branch, string Country, long Mandate);

// The service worker gets an empty push (RFC 8030). Never send the state,
// account, message, decision, or even the number of items to a push provider.
internal sealed class CabinetPush(SqliteRunStore store, Worlds worlds, TimeProvider clock, IConfiguration config,
    ILogger<CabinetPush> logger) : BackgroundService
{
    private static readonly Action<ILogger, string, Exception?> ScanFailure = LoggerMessage.Define<string>(
        LogLevel.Warning, new EventId(71, "CabinetPushScan"), "Cabinet notification scan failed ({ErrorType}).");

    private readonly Lazy<byte[]> _seed = new(() => store.PushKey(() =>
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return key.ExportPkcs8PrivateKey();
    }));

    private ECDsa SigningKey()
    {
        var key = ECDsa.Create();
        key.ImportPkcs8PrivateKey(_seed.Value, out _);
        return key;
    }

    internal string PublicKey
    {
        get
        {
            using var key = SigningKey();
            var point = key.ExportParameters(false).Q;
            return WebEncoders.Base64UrlEncode([4, .. point.X!, .. point.Y!]);
        }
    }

    private CabinetDevice? Current(string scenario, Guid account, string endpoint, List<string>? targets = null)
    {
        if (worlds.Find(scenario) is not { } runner) return null;
        var (run, claim, today) = runner.Government(account, out var career);
        var id = career?.Role == GovernmentMarket.Executive ? career.Country : claim?.StateId;
        if (today == null || id == null || run.World.PlayerStates?.Find(id) is not
            { InOffice: true, HasExecutive: true, Office: { } office }) return null;
        var settings = store.CabinetVisits(account, run.BranchId, id, office.Leader.Mandate);
        var items = new List<string>();
        var rate = run.Speed == SimulationClock.Quarter ? 365d / 5760 : run.Speed;
        var phase = Math.Min(1d, (double)run.ClockRemainder / SimulationClock.Day);
        void Add(string token, int level, DateOnly? deadline = null)
        {
            if (deadline is { } due && !run.Paused && due.DayNumber - run.World.Date.DayNumber - phase <= rate * 1440)
                level = 3;
            var key = token.Split('~')[0];
            if (settings.Handled.Contains(key) || level < 3 && settings.Handled.Contains("later/" + key)) return;
            if (level < settings.Severity) return;
            items.Add(token + "/" + level);
            targets?.Add(key);
        }
        foreach (var m in office.Agenda)
            if (m.Stage is "request" or "clearance" or "assent") Add($"motion-{m.Action}-{m.Id:D}~{m.Stage}", 2, m.Review);
        foreach (var p in run.World.PlayerStates.Proposals ?? [])
            if (p.Recipient.Country == id && !office.Agenda.Any(m => m.Talks?.Offer == p.Id)) Add($"offer-{p.Id:D}~{p.Round}", 2, p.Expires);
        if (office.Agreement?.ConfidenceOn is { } vote) Add("confidence~" + vote.DayNumber, 3);
        if (office.Continuity is { } plan)
        {
            foreach (var problem in plan.Civic.Matters)
                if (problem.Kind == "demand" && problem.Result == null) Add(problem.Id.ToString("D"), 2, problem.Due);
            foreach (var r in plan.Scheme.Rules)
                if (r.Asked != null) Add($"{r.Id:D}~{r.Asked.Value.DayNumber}", 2, r.ReplyBy);
            foreach (var d in plan.Dilemmas)
                if (d.Choice == null && d.Result == null) Add(d.Id.ToString("D"), d.Urgency >= 75 || d.Issue is "coupRisk" or "warCouncil" ? 3 : 2, d.Due);
            foreach (var a in plan.Accords)
                if (a.Proposer != id && a.Status == "pending") Add($"{a.Id:D}~{a.Round}", 2, a.Due);
            foreach (var n in plan.Letters)
                if (n.Recipient == id && n.Reply == null) Add(n.Id.ToString("D"), 1, n.Expires);
        }
        var incumbent = run.World.PlayerStates.Find(id)!;
        if (!incumbent.Conferences.IsDefault)
            foreach (var item in incumbent.Conferences)
                if (item.Status == "pending" && !item.Votes.Contains(id)) Add(item.Id.ToString("D"), 2, item.Due);
        foreach (var conflict in run.World.Security?.Disputes ?? [])
            if (conflict.WarSince is { } start && conflict.PeaceOn == null && (conflict.SideA == id || conflict.SideB == id))
                Add($"war-{conflict.Id}~{start.DayNumber}", 3);
        // One private, aggregated reminder per UTC day while decisions remain.
        var marker = settings.Digest && items.Count > 0 ? $"digest/{clock.GetUtcNow():yyyyMMdd}" : string.Join('|', items);
        return new(endpoint, account, scenario, run.BranchId, id, office.Leader.Mandate, marker);
    }

    internal bool Change(string scenario, Guid account, CabinetSubscription input)
    {
        if (Endpoint(input.Endpoint) == null) return false;
        if (!input.Enabled)
        {
            store.UpdateDevice(account, input.Endpoint, null);
            return true;
        }
        var current = Current(scenario, account, input.Endpoint);
        if (current == null || current.Country != input.Country || current.Branch != input.Branch ||
            current.Mandate != input.Mandate) return false;
        store.Subscribe(current, clock.GetUtcNow().ToUnixTimeSeconds());
        return true;
    }

    internal static Uri? Endpoint(string? input)
    {
        if (input is not { Length: > 32 and <= 2048 } || !Uri.TryCreate(input, UriKind.Absolute, out var uri) ||
            uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 ||
            uri.Query.Length != 0) return null;
        var path = uri.AbsolutePath;
        return uri.IdnHost switch
        {
            "fcm.googleapis.com" when path.StartsWith("/fcm/send/", StringComparison.Ordinal) ||
                path.StartsWith("/wp/", StringComparison.Ordinal) => uri,
            "updates.push.services.mozilla.com" when path.StartsWith("/wpush/", StringComparison.Ordinal) => uri,
            "web.push.apple.com" when path.StartsWith("/Q", StringComparison.Ordinal) => uri,
            _ => null
        };
    }

    private HttpRequestMessage Notification(Uri endpoint)
    {
        var body = JsonSerializer.SerializeToUtf8Bytes(new
        {
            aud = endpoint.GetLeftPart(UriPartial.Authority),
            exp = clock.GetUtcNow().AddHours(1).ToUnixTimeSeconds(),
            sub = config["WebPush:Subject"] ?? "https://github.com/divadss/geopolitician"
        });
        var header = WebEncoders.Base64UrlEncode("{\"typ\":\"JWT\",\"alg\":\"ES256\"}"u8.ToArray());
        var token = header + "." + WebEncoders.Base64UrlEncode(body);
        using var key = SigningKey();
        var signature = key.SignData(Encoding.ASCII.GetBytes(token), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        var message = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = new ByteArrayContent([]) };
        message.Headers.TryAddWithoutValidation("Authorization", $"vapid t={token}.{WebEncoders.Base64UrlEncode(signature)}, k={PublicKey}");
        message.Headers.Add("TTL", "21600");
        message.Headers.Add("Topic", "cabinet");
        return message;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(8) };
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(2), clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                foreach (var saved in store.Devices())
                {
                    var targets = new List<string>();
                    var current = Current(saved.Scenario, saved.Account, saved.Endpoint, targets);
                    if (current == saved) continue;
                    void Save(string? marker) => store.UpdateDevice(saved.Account, saved.Endpoint, marker, saved.Branch, saved.Mandate);
                    if (current == null || saved with { Marker = current.Marker } != current || Endpoint(saved.Endpoint) is not { } uri)
                    {
                        Save(null);
                        continue;
                    }
                    if (current.Marker.Split('|', StringSplitOptions.RemoveEmptyEntries).Except(saved.Marker.Split('|')).Any())
                    {
                        try
                        {
                            var tokens = current.Marker.Split('|');
                            var index = Array.FindIndex(tokens, t => !saved.Marker.Split('|').Contains(t));
                            var target = targets.ElementAtOrDefault(index);
                            if (target != null) store.CabinetVisits(saved.Account, saved.Branch, saved.Country, saved.Mandate, notice: target);
                            using var request = Notification(uri);
                            using var result = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, stoppingToken);
                            if (result.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound) { Save(null); continue; }
                            if (!result.IsSuccessStatusCode) continue;
                        }
                        catch (HttpRequestException) { continue; }
                        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { continue; }
                    }
                    Save(current.Marker);
                }
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                // Transport exceptions can contain a private device endpoint.
                ScanFailure(logger, e.GetType().Name, null);
            }
        }
    }
}
