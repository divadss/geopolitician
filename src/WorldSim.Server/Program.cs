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
var root = Path.GetFullPath(builder.Configuration["ProjectRoot"] ?? Directory.GetCurrentDirectory());
var data = Path.Combine(root, "data");
var web = Path.Combine(root, "web", "dist");
if (!Directory.Exists(web))
{
    throw new DirectoryNotFoundException("Build the web client or start through scripts/dev.ps1.");
}

builder.Services.AddSignalR();
builder.Services.AddResponseCompression(options =>
    options.MimeTypes = ResponseCompressionDefaults.MimeTypes.Append("application/geo+json"));
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IRunStore>(_ => new SqliteRunStore(
    builder.Configuration["Database"] ?? Path.Combine(root, ".local", "worlds.db")));
builder.Services.AddSingleton(services =>
{
    var store = services.GetRequiredService<IRunStore>();
    var clock = services.GetRequiredService<TimeProvider>();
    EventCatalog.Load(Path.Combine(data, "catalogs", "events.cs.json"));
    return new Worlds(Directory.EnumerateFiles(Path.Combine(data, "scenarios"), "*.json")
        .Order(StringComparer.Ordinal)
        .Select(path => new WorldRunner(ScenarioLoader.Load(path), store, clock)));
});
builder.Services.AddHostedService<SimulationWorker>();

var infrastructure = HistoricalInfrastructure.Load(Path.Combine(data, "catalogs", "transport-2000.json"));
var app = builder.Build();
app.UseExceptionHandler();
app.UseResponseCompression();
using var webFiles = new PhysicalFileProvider(web);
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = webFiles });
var contentTypes = new FileExtensionContentTypeProvider();
contentTypes.Mappings[".geojson"] = "application/geo+json";
app.UseStaticFiles(new StaticFileOptions { FileProvider = webFiles, ContentTypeProvider = contentTypes });

var api = app.MapGroup("/api/v1");
api.MapGet("/worlds", (Worlds worlds) => worlds.All.Select(runner => new
{
    runner.Scenario.Id,
    runner.Scenario.Name,
    runner.Scenario.Map,
    HasFoodMarket = runner.Scenario.FoodMarket is not null,
    HasHarvestComparison = runner.Scenario.FoodMarket?.Shortfall is not null,
    HasTourism = runner.Scenario.Tourism is not null,
    HasTourismComparison = runner.Scenario.Tourism?.Restriction is not null,
    HasPublicServices = runner.Scenario.PublicServices is not null,
    HasHistoricalInfrastructure = runner.Scenario.Id == historicalScenarioId,
    HasCivilTransport = runner.Scenario.CivilTransport is not null,
    HasTerminalComparison = runner.Scenario.CivilTransport?.Disruption is not null
}));

var world = api.MapGroup("/worlds/{id}");
world.MapGet("", (string id, DateOnly? date, Worlds worlds) =>
{
    var runner = worlds.Find(id);
    if (runner is null)
    {
        return Results.NotFound();
    }

    var (live, achieved) = runner.Observe();
    var run = date.HasValue ? runner.Checkpoint(date.Value) : live;
    return run is null ? Results.NotFound() : Results.Ok(WorldViews.Create(runner, run, date.HasValue, achieved));
});
world.MapGet("/infrastructure", (string id) =>
    id == historicalScenarioId ? Results.Ok(infrastructure) : Results.NotFound());
world.MapGet("/history", (string id, Worlds worlds) =>
    worlds.Find(id) is { } runner ? Results.Ok(runner.Checkpoints()) : Results.NotFound());
world.MapGet("/event", (string id, string eventId, Worlds worlds) =>
    worlds.Find(id)?.Event(eventId) is { } item ? Results.Ok(item) : Results.NotFound());
world.MapGet("/energy-comparison", (string id, Worlds worlds) =>
    worlds.Find(id) is { } runner
        ? Results.Ok(runner.CompareEnergy().Select(row => new
        {
            row.Observed.Date,
            Regions = row.Observed.Regions.Zip(row.Baseline.Regions, (observed, baseline) => new
            {
                observed.Id,
                observed.EnergyCoverage,
                BaselineCoverage = baseline.EnergyCoverage,
                EmploymentDifference = observed.Employment - baseline.Employment,
                PurchasingPowerDifference = observed.PurchasingPower - baseline.PurchasingPower,
                IndustryOutputChange = RelativeChange(observed.Accounts!.Production.Industry.RealOutput,
                    baseline.Accounts!.Production.Industry.RealOutput),
                ServiceOutputChange = RelativeChange(observed.Accounts.Production.Services.RealOutput,
                    baseline.Accounts.Production.Services.RealOutput)
            })
        }))
        : Results.NotFound());

world.MapGet("/food-comparison", (string id, Worlds worlds) =>
    worlds.Find(id) is { } runner && runner.Scenario.FoodMarket?.Shortfall is not null
        ? Results.Ok(runner.CompareHarvest().Select(row => new
        {
            row.Observed.Date,
            Regions = row.Observed.Regions.Zip(row.Baseline.Regions)
                .Where(pair => pair.First.Accounts?.Food is not null)
                .Select(pair => new
                {
                    pair.First.Id,
                    Observed = pair.First.Accounts!.Food,
                    Baseline = pair.Second.Accounts!.Food,
                    PurchasingPowerDifference = pair.First.PurchasingPower - pair.Second.PurchasingPower
                })
        }))
        : Results.NotFound());

world.MapGet("/tourism-comparison", (string id, Worlds worlds) =>
    worlds.Find(id) is { } runner && runner.Scenario.Tourism?.Restriction is not null
        ? Results.Ok(runner.CompareTourism().Select(row => new
        {
            row.Observed.Date,
            Routes = row.Observed.Tourism!.Flows.Zip(row.Baseline.Tourism!.Flows, (observed, baseline) => new
            {
                observed.FromRegionId,
                observed.ToRegionId,
                Observed = observed.OvernightTrips + observed.DayTrips,
                Baseline = baseline.OvernightTrips + baseline.DayTrips,
                observed.PassengerCapacity,
                BaselineCapacity = baseline.PassengerCapacity
            })
        }))
        : Results.NotFound());

world.MapGet("/service-comparison", (string id, Worlds worlds) =>
{
    if (worlds.Find(id) is not { } runner || runner.Scenario.PublicServices is not { } services)
    {
        return Results.NotFound();
    }

    var staffing = runner.CompareSchoolStaffing().Select(row =>
    {
        var target = services.SchoolStaffShortage!.RegionId;
        var observed = row.Observed.Regions.Single(region => region.Id == target).PublicServices!.Education!;
        var baseline = row.Baseline.Regions.Single(region => region.Id == target).PublicServices!.Education!;
        return new { RegionId = target, Month = observed.IntakeMonth, Observed = observed.Admitted, Baseline = baseline.Admitted };
    });
    var access = runner.CompareHealthcareAccess().Select(row =>
    {
        var target = services.HealthcareRestriction!.ResidenceRegionId;
        var observed = row.Observed.Regions.Single(region => region.Id == target).PublicServices!.Healthcare!;
        var baseline = row.Baseline.Regions.Single(region => region.Id == target).PublicServices!.Healthcare!;
        return new { RegionId = target, Month = observed.Month, Observed = observed.ResidentTreatments, Baseline = baseline.ResidentTreatments };
    });
    return Results.Ok(new { Staffing = staffing, Access = access });
});

world.MapGet("/terminal-comparison", (string id, Worlds worlds) =>
    worlds.Find(id) is { } runner && runner.Scenario.CivilTransport?.Disruption is not null
        ? Results.Ok(runner.CompareTerminals().Select(row => new
        {
            row.Observed.Date,
            Routes = row.Observed.CivilTransport!.Movements.Zip(row.Baseline.CivilTransport!.Movements,
                (observed, baseline) => new
                {
                    observed.FromTerminalId,
                    observed.ToTerminalId,
                    observed.Traffic,
                    Observed = observed.Delivered,
                    Baseline = baseline.Delivered
                })
        }))
        : Results.NotFound());

world.MapGet("/tax-projection", (string id, double rate, double referenceRate) =>
    double.IsFinite(rate) && double.IsFinite(referenceRate) && rate is >= 0 and < 1 && referenceRate is >= 0 and < 1
        ? Results.Ok(TaxProjection.Calculate(rate, referenceRate))
        : Results.ValidationProblem(new Dictionary<string, string[]> { ["rate"] = ["Rates must be at least zero and below one."] }));

world.MapPost("/commands", async (string id, WorldCommand command, Worlds worlds,
    IHubContext<WorldHub> hub, CancellationToken cancellationToken) =>
{
    var runner = worlds.Find(id);
    if (runner is null)
    {
        return Results.NotFound();
    }
    if (!WorldRunner.IsValid(command))
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["command"] = ["Unknown or invalid command."] });
    }

    try
    {
        var result = runner.Execute(command);
        await hub.Clients.All.SendAsync("updated", id, cancellationToken);
        return Results.Ok(result);
    }
    catch (InvalidOperationException exception)
    {
        return Results.Problem(exception.Message, statusCode: StatusCodes.Status409Conflict);
    }
});
app.MapHub<WorldHub>("/live");
app.Run();

static double? RelativeChange(double observed, double baseline) =>
    baseline > 0 ? (observed - baseline) / baseline : null;
