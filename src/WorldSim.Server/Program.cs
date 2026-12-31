using System.Net;
using MessagePack.SignalR;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Server;

const string historicalScenarioId = "world-2000";
var builder = WebApplication.CreateBuilder(args);
builder.Configuration["AllowedHosts"] ??= "localhost;127.0.0.1;[::1]";
builder.Configuration["Logging:EventLog:LogLevel:Default"] ??= "None";
var root = Path.GetFullPath(builder.Configuration["ProjectRoot"] ?? Directory.GetCurrentDirectory());
var data = Path.Combine(root, "data");
var web = Path.Combine(root, "web", "dist");
var database = Path.GetFullPath(builder.Configuration["Database"] ?? Path.Combine(root, ".local", "worlds.db"));
var proxy = builder.Configuration["ReverseProxy:KnownProxy"];
if (!Directory.Exists(web))
{
    throw new DirectoryNotFoundException("Build the web client or start through scripts/dev.ps1.");
}

builder.Services.AddSignalR().AddMessagePackProtocol();
builder.Services.AddSingleton<LiveViews>();
builder.Services.AddSingleton(new FoundingPlaces(web));
builder.Services.AddResponseCompression(options =>
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/geo+json", "image/svg+xml", "application/vnd.mapbox-vector-tile"]));
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
var accounts = Accounts.Configure(builder, database);
builder.Services.AddSingleton(accounts);
builder.Services.AddSingleton(_ => new SqliteRunStore(database,
    builder.Configuration.GetValue<int?>("Archive:RetainedCheckpoints"),
    builder.Configuration.GetValue("Storage:PackLargeTables", true),
    builder.Configuration.GetValue("Storage:Format", SnapshotFormat.Zstandard),
    () => accounts.CreditDay(TimeProvider.System.GetUtcNow())));
builder.Services.AddSingleton<IRunStore>(services => services.GetRequiredService<SqliteRunStore>());
builder.Services.AddSingleton<SqliteAccountStore>();
builder.Services.AddSingleton<CabinetPush>();
builder.Services.AddHostedService(services => services.GetRequiredService<CabinetPush>());
if (proxy is not null)
{
    if (!IPAddress.TryParse(proxy, out var address))
        throw new InvalidOperationException("ReverseProxy:KnownProxy must contain a proxy IP address.");
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        options.KnownProxies.Add(address);
    });
}
builder.Services.AddSingleton(services =>
{
    var store = services.GetRequiredService<IRunStore>();
    var clock = services.GetRequiredService<TimeProvider>();
    var places = services.GetRequiredService<FoundingPlaces>();
    var prepareDays = builder.Configuration.GetValue("Simulation:PrepareDays", true);
    return new Worlds(Directory.EnumerateFiles(Path.Combine(data, "scenarios"), "*.json")
        .Order(StringComparer.Ordinal)
        .Select(path => new WorldRunner(PreparedScenarios.Load(path, Path.Combine(Path.GetDirectoryName(database)!, "scenario-cache")), store, clock, places, prepareDays)));
});
builder.Services.AddHostedService<SimulationWorker>();
builder.Services.AddSingleton<SharedOverviews>();
builder.Services.AddHostedService(services => services.GetRequiredService<SharedOverviews>());

var infrastructure = HistoricalInfrastructure.Load(Path.Combine(data, "catalogs", "transport-2000.json"));
var app = builder.Build();
using var timingListener = BackendMetrics.Start();
if (proxy is not null) app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseResponseCompression();
using var webFiles = new PhysicalFileProvider(web);
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = webFiles });
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".geojson"] = "application/geo+json";
contentTypes.Mappings[".pbf"] = "application/vnd.mapbox-vector-tile";
var compression = app.Services.GetRequiredService<IResponseCompressionProvider>();
static bool UseBrotli(HttpContext context, IResponseCompressionProvider provider)
{
    var preferred = provider.GetCompressionProvider(context)?.EncodingName;
    if (preferred == null || preferred == "br") return preferred == "br";
    // Prefer a prebuilt asset on a tie with dynamic gzip or Zstandard.
    double? dynamicQuality = null, br = null;
    foreach (var encoding in context.Request.GetTypedHeaders().AcceptEncoding)
    {
        if (encoding.Value.Equals(preferred, StringComparison.OrdinalIgnoreCase)) dynamicQuality = encoding.Quality ?? 1;
        if (encoding.Value.Equals("br", StringComparison.OrdinalIgnoreCase)) br = encoding.Quality ?? 1;
    }
    return br is > 0 && br == dynamicQuality;
}
app.Use(async (context, next) =>
{
    var request = context.Request;
    if ((HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method)) &&
        request.Path.StartsWithSegments("/assets") && request.Path.Value is { } path &&
        Path.GetExtension(path) is ".js" or ".css" && contentTypes.TryGetContentType(path, out var type))
    {
        context.Response.Headers.Vary = "Accept-Encoding";
        if (UseBrotli(context, compression) &&
            webFiles.GetFileInfo(path + ".br") is { Exists: true, PhysicalPath: { } file })
        {
            context.Response.Headers.ContentEncoding = "br";
            context.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
            await Results.File(file, type).ExecuteAsync(context);
            return;
        }
    }
    await next(context);
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = webFiles,
    ContentTypeProvider = contentTypes,
    OnPrepareResponse = context =>
    {
        if (context.File.Name == "index.html")
        {
            context.Context.Response.Headers.CacheControl = "no-cache";
        }
        else if (context.Context.Request.Path.StartsWithSegments("/assets") ||
            (context.Context.Request.Query.ContainsKey("v") &&
            (context.Context.Request.Path.StartsWithSegments("/maps") || context.Context.Request.Path.StartsWithSegments("/flags"))))
        {
            context.Context.Response.Headers.CacheControl = "public,max-age=31536000,immutable";
        }
    }
});

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

var api = app.MapGroup("/api/v1");
api.MapGet("/admin/performance", BackendMetrics.Read).RequireAuthorization(Accounts.AdminPolicy);
accounts.Map(api);
api.MapGet("/worlds", (Worlds worlds) => worlds.All.Select(runner => new
{
    runner.Scenario.Id,
    runner.Scenario.Name,
    runner.Scenario.Map,
    HasFoodMarket = runner.Scenario.FoodMarket is not null,
    HasTourism = runner.Scenario.Tourism is not null,
    HasPublicServices = runner.Scenario.PublicServices is not null,
    HasHistoricalInfrastructure = runner.Scenario.Id == historicalScenarioId,
    HasHistoricalProfile = runner.Scenario.History is not null,
    HasPhysicalAtlas = runner.Scenario.History?.PhysicalAtlas is not null,
    HasCivilTransport = runner.Scenario.CivilTransport is not null,
    HasSecurity = runner.Scenario.Security is not null,
    HasSeaRegions = runner.Scenario.Security?.FormationNetwork?.SeaRegions is { IsEmpty: false },
    HasMigration = runner.Scenario.Migration is not null,
    HasPublicSafety = runner.Scenario.Map == "earth" || runner.Scenario.Countries.Any(country => country.Safety is not null) ||
        runner.Scenario.CivicInputs is { Count: > 0 }
}));

var world = api.MapGroup("/worlds/{id}");
app.Services.GetRequiredService<SqliteAccountStore>();
world.MapInterventions(accounts);
world.MapFounding(accounts);
world.MapGet("/clock", (string id, Worlds worlds, HttpResponse response) =>
{
    if (worlds.Find(id) is not { } runner) return Results.NotFound();
    response.Headers.CacheControl = "no-store";
    var (run, achievedSpeed) = runner.Observe();
    return Results.Ok(new
    {
        run.BranchId,
        run.World.Revision,
        run.Speed,
        run.Paused,
        achievedSpeed,
        DayProgress = (double)run.ClockRemainder / SimulationClock.Day
    });
});
world.MapGet("", async (string id, DateOnly? date, string? territory, bool? regionalMetrics, Worlds worlds,
    int? layers, string? metric, Guid? since, Guid? fromView, bool? overview, bool? localFood, bool? localTransport,
    string? site, LiveViews views, HttpResponse response) =>
{
    var runner = worlds.Find(id);
    if (runner is null)
    {
        return Results.NotFound();
    }

    var (live, achieved) = runner.Observe();
    var run = date.HasValue ? runner.Checkpoint(date.Value) : live;
    if (territory is not null && runner.Scenario.History?.Territories.ContainsKey(territory) != true &&
        run?.World.Countries.Any(c => c.Id == territory) != true && run?.World.Regions.Any(r => r.Id == territory) != true)
        return Results.NotFound();
    if (run != null && layers.HasValue)
        return await views.ReadAsync(response, runner, run, date, achieved, territory, layers.Value, metric, since, fromView, overview == true,
            localFood == true, localTransport == true, site);
    return run is null ? Results.NotFound() : Results.Ok(WorldViews.Create(runner, run, date.HasValue, achieved, territory, regionalMetrics ?? false));
});
world.MapGet("/infrastructure", (string id, Worlds worlds) =>
{
    if (id != historicalScenarioId || worlds.Find(id) is not { } runner) return Results.NotFound();
    var network = AirportNetwork.For(runner.Scenario);
    var countries = runner.Scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, c.Name))).ToDictionary();
    var additionalPorts = (runner.Scenario.CivilTransport?.Terminals ?? [])
        .Where(t => t.Mode == "port" && !infrastructure.Sites.Any(s => s.Id == t.Id))
        .Select(t => new HistoricalTransportSite(t.Id, "port", t.Name, countries[t.RegionId],
            t.Longitude, t.Latitude, null, null));
    return Results.Ok(new
    {
        infrastructure.ReferenceYear,
        Sites = infrastructure.Sites.Concat(additionalPorts).Select(site => new
        {
            site.Id,
            site.Kind,
            site.Name,
            site.Location,
            site.Longitude,
            site.Latitude,
            Airport = network.GetValueOrDefault(site.Id),
            site.ContainerVesselCalls,
            Traffic = site.Traffic is { } traffic ? new
            {
                traffic.Year,
                traffic.Passengers,
                traffic.InternationalPassengers,
                traffic.Movements,
                traffic.PassengerBoardings,
                traffic.CommercialMovements
            } : null,
            ContainerThroughput = site.ContainerThroughput is { } containers ? new { containers.Year, containers.ContainerTeu } : null,
            CargoThroughput = site.CargoThroughput is { } cargo ? new { cargo.Year, cargo.CargoTonnes } : null
        })
    });
});
world.MapGet("/journal", JournalViews.Read);
world.MapGet("/rankings", RankingViews.Read);
world.MapGet("/rural", RankingViews.Rural);
world.MapGet("/minerals", RankingViews.Minerals);
world.MapGet("/commerce", RankingViews.Commerce);
world.MapGet("/institutions", ConstitutionalReport.Compare);
world.MapGet("/atlas", RankingViews.Map);
world.MapGet("/chronicle", JournalViews.Chronicle);
world.MapGet("/causes", JournalViews.Causes);
world.MapGet("/history", (string id, Worlds worlds) =>
    worlds.Find(id) is { } runner ? Results.Ok(runner.Checkpoints()) : Results.NotFound());
world.MapGet("/security", SecurityViews.Profile);
world.MapGet("/armies/{countryId}/{regionId}", SecurityViews.Army);
world.MapGet("/sea-regions", SecurityViews.SeaRegions);
world.MapGet("/front-deployments", SecurityViews.Deployments);
world.MapGet("/battles", SecurityViews.List);
world.MapGet("/battles/{battleId}", SecurityViews.Detail);
world.MapGet("/battles/{battleId}/history", SecurityViews.History);
world.MapGet("/pulse", RankingViews.Pulse);
world.MapGet("/community-map", (string id, DateOnly? date, string kind, string? group, Worlds worlds) =>
{
    if (kind is not ("language" or "nationality") || group?.Length > 100) return Results.BadRequest();
    if (worlds.Find(id) is not { } runner) return Results.NotFound();
    var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Observe().State;
    if (run == null || run.World.Countries[0].Communities == null) return Results.NotFound();
    var layer = CommunityViews.Layer(run.World, kind == "language", group);
    return layer == null ? Results.BadRequest() : Results.Ok(layer);
});
world.MapGet("/faith-map", (string id, DateOnly? date, string? group, Worlds worlds) =>
{
    if (worlds.Find(id) is not { } runner) return Results.NotFound();
    var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Observe().State;
    if (run == null || run.World.Countries[0].Faith == null) return Results.NotFound();
    if (group != null && !Beliefs.Names.Contains(group) && !Beliefs.Eligible(group)) return Results.BadRequest();
    return Results.Ok(FaithViews.Layer(run.World, group));
});
world.MapGet("/profile", (string id, string territory, DateOnly? date, Worlds worlds, HttpContext context) =>
{
    if (worlds.Find(id) is not { } runner) return Results.NotFound();
    var run = date.HasValue ? runner.Checkpoint(date.Value) : runner.Observe().State;
    if (run == null || HistoricalViews.Find(runner.Scenario.At(run.World), run.World, territory) is not { } profile)
        return Results.NotFound();
    // Memberships and administration can change within a month.
    var bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(profile, System.Text.Json.JsonSerializerOptions.Web);
    var digest = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
    var tag = new Microsoft.Net.Http.Headers.EntityTagHeaderValue($"\"{run.BranchId:N}-{digest}\"", isWeak: true);
    context.Response.GetTypedHeaders().ETag = tag;
    context.Response.Headers.CacheControl = "private,no-cache";
    if (context.Request.GetTypedHeaders().IfNoneMatch?.Any(t => t.Equals(Microsoft.Net.Http.Headers.EntityTagHeaderValue.Any) ||
        t.Compare(tag, useStrongComparison: false)) == true) return Results.StatusCode(StatusCodes.Status304NotModified);
    return Results.Bytes(bytes, "application/json");
});
world.MapGet("/event", (string id, string eventId, DateOnly? date, Worlds worlds) =>
    worlds.Find(id) is { } runner && (date.HasValue ? runner.Checkpoint(date.Value) : runner.Current) is { } snapshot &&
    runner.Event(eventId, snapshot.World.Revision) is { } item && item.Date <= snapshot.World.Date
        ? Results.Ok(WorldViews.DescribeEvent(runner.Scenario, item)) : Results.NotFound());
world.MapGet("/public-safety", (string id, string territory, DateOnly? date, Worlds worlds) =>
    worlds.Find(id) is { } runner && SafetyViews.Find(runner, territory, date) is { } detail
        ? Results.Ok(detail) : Results.NotFound());
world.MapGet("/civic-issues/{**issueId}", (string id, string issueId, string territory, DateOnly? date, Worlds worlds) =>
    worlds.Find(id) is { } runner && SafetyViews.Find(runner, territory, date) is { } detail &&
    detail.Issues.FirstOrDefault(issue => issue.Id == Uri.UnescapeDataString(issueId)) is { } issue
        ? Results.Ok(issue) : Results.NotFound());
world.MapPost("/commands", async (string id, WorldCommand command, Worlds worlds, HttpContext http,
    IHubContext<WorldHub> hub, CancellationToken cancellationToken) =>
{
    var runner = worlds.Find(id);
    if (runner is null)
    {
        return Results.NotFound();
    }
    if (accounts.Administrator(http.User) is not { } administrator) return Results.Forbid();
    if (command.Equipment is not null || !WorldRunner.IsValid(command))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["command"] = ["Unknown or invalid command."] });
    }

    try
    {
        var result = runner.ExecuteAsAdministrator(administrator, command);
        await hub.Clients.Group(id).SendAsync("updated", id, cancellationToken);
        return Results.Ok(result);
    }
    catch (UnauthorizedAccessException exception)
    {
        return Results.Problem(exception.Message, statusCode: StatusCodes.Status403Forbidden);
    }
    catch (InvalidOperationException exception)
    {
        return Results.Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
    }
}).RequireAuthorization(Accounts.AdminPolicy).AddEndpointFilter(Accounts.ValidateCsrf);
app.MapHub<WorldHub>("/live");
app.Run();
