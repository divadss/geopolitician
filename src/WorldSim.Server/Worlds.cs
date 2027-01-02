using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR;
using WorldSim.Application;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal sealed class Worlds(IEnumerable<WorldRunner> runners)
{
    private readonly Dictionary<string, WorldRunner> _runners = runners.ToDictionary(r => r.Scenario.Id, StringComparer.Ordinal);

    public IEnumerable<WorldRunner> All => _runners.Values;
    public WorldRunner? Find(string id) => _runners.GetValueOrDefault(id);
}

internal sealed class WorldHub(Worlds worlds, SharedOverviews overviews) : Hub
{
    public override Task OnConnectedAsync()
    {
        Interlocked.Increment(ref BackendMetrics.Connected);
        return base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.TryGetValue("overview", out var old) && old is string id) overviews.Leave(id);
        Interlocked.Decrement(ref BackendMetrics.Connected);
        return base.OnDisconnectedAsync(exception);
    }

    public Task Watch(string? id) => Join(id, false);
    // Older clients can still follow the live clock via invalidation and HTTP.
    public Task WatchOverview(string id) => Join(id, Context.GetHttpContext()?.Request.Query["fields"].ToString() == "2");

    private async Task Join(string? id, bool overview)
    {
        if (id != null && worlds.Find(id) == null) throw new HubException("Unknown scenario.");
        var group = overview && id != null ? SharedOverviews.Group(id) : id;
        Context.Items.TryGetValue("world", out var previous);
        var prior = previous as string;
        if (prior == group) return;
        if (prior != null) await Groups.RemoveFromGroupAsync(Context.ConnectionId, prior);
        if (Context.Items.TryGetValue("overview", out var old) && old is string name) overviews.Leave(name);
        Context.Items.Remove("overview");
        Context.Items.Remove("world");
        if (group == null) return;
        await Groups.AddToGroupAsync(Context.ConnectionId, group);
        Context.Items["world"] = group;
        if (overview && id != null)
        {
            overviews.Join(id);
            Context.Items["overview"] = id;
        }
    }
}

internal sealed class SimulationWorker(Worlds worlds, IHubContext<WorldHub> hub, SharedOverviews overviews, ILogger<SimulationWorker> logger)
    : BackgroundService
{
    private static readonly Action<ILogger, string, Exception?> TickFailed =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(1, "TickFailed"), "Could not advance scenario {ScenarioId}");

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(worlds.All.Select(runner => Run(runner, stoppingToken)));

    private async Task Run(WorldRunner runner, CancellationToken stoppingToken)
    {
        var id = runner.Scenario.Id;
        try
        {
            long lastTick = Stopwatch.GetTimestamp();
            var previous = runner.Current;
            while (!stoppingToken.IsCancellationRequested)
            {
                var delay = runner.NextPoll;
                if (runner.Current.Speed > 60) delay -= Stopwatch.GetElapsedTime(lastTick);
                if (delay > TimeSpan.Zero) await Task.Delay(delay, stoppingToken);
                lastTick = Stopwatch.GetTimestamp();
                try
                {
                    var advanced = runner.Tick();
                    // Use the existing clock wake-up for player and admin changes as well.
                    // A normal day signals subscribers immediately after the transaction.
                    var run = runner.Current;
                    if (!ReferenceEquals(previous.World, run.World) || previous.Paused != run.Paused || previous.Speed != run.Speed)
                        overviews.Changed(id);
                    previous = run;
                    if (advanced) await hub.Clients.Group(id).SendAsync("updated", id, stoppingToken);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    Interlocked.Increment(ref BackendMetrics.FailedTicks);
                    TickFailed(logger, id, exception);
                }
            }
        }
        finally { runner.Flush(); }
    }
}

internal sealed record RegionView(string Id, string Name, long Population, double AreaKm2, double Longitude,
    double Latitude, double Employment, double PurchasingPower, double Satisfaction, double GdpPerCapita,
    double EnergyCoverage, double EnergyStock, double EnergyImports, double EnergyExports, double RealOutput,
    double NominalOutput, double FoodStock, double Technology, double EducationCoverage, double HealthCoverage,
    double TourismOutput, string? CauseId, MonthlyAccounts? Accounts, TourismIndicators? Tourism,
    RegionalPublicServices? PublicServices, ServiceIndicators? Services, PoliticalPreferences? Preferences,
    RegionalBallotView? Ballot, double? StapleCoverage, long PresentPopulation, TechnologyView? TechnologyProgress,
    MigrationView? Migration,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool InFoodMarket = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HousingMarket? Housing = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? Community = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RegionalTransport? Transport = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? District = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double DamageShare = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] InfrastructureRecovery? Infrastructure = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RegionalOpeningEvidence? OpeningEvidence = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FoodAccounts? LocalFood = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Specialization = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] object? LocalCurrency = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RegionalRecreation? Recreation = null)
{
    // Only the explicit regional-metrics projection includes these fields.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? LearningGap { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? HazardRisk { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? HazardImpact { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? ReturnRisk { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? LivingCost { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public double? RealIncome { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public int? IndustryGroup { get; init; }
}

internal sealed record CountryView(string Id, string Name, string Currency, double UnitsPerDollar,
    double ReferenceUnitsPerDollar, double PolicyRate, string Flag, string Regime, string Form,
    double AreaKm2, long Population, double GovernmentSupport, double Employment, double PurchasingPower,
    double Satisfaction, double GdpPerCapita, double RealOutput, double NominalOutput, double FoodStock,
    double IncomeTaxRate, double SalesTaxRate, double IncomeTaxCollected,
    double SalesTaxCollected, double BudgetBalance, double Debt, int GovernmentTerm, EnergyView Energy,
    IReadOnlyList<RegionView> Regions, BudgetAccounts? Budget, TourismIndicators? Tourism, ServiceIndicators? Services,
    ElectionView? Election, ExecutiveView? Executive, ParliamentaryView? Parliamentary, OfficeView? Leader, AssemblyView? Assembly,
    AssemblyOpeningView? AssemblyOpening, SafetySummary? SafetySummary, SafetyDetail? Safety,
    double[] PoliticalAxes, InstitutionView? Institutions, bool IsState, bool UsesMoney, long PresentPopulation,
    AccountingTerritoryView? Accounting = null, TechnologyView? TechnologyProgress = null, MigrationView? Migration = null,
    BankingState? Banking = null, AuthorityFacilityView? AuthorityFacility = null,
    IReadOnlyList<BankingEvidence>? BankingEvidence = null, IReadOnlyList<PublicProjectView>? PublicProjects = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PublicMaintenanceView>? PublicMaintenance = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EconomicReport? EconomyReport = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CommodityExchange? Commodities = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PoliticalReport? Politics = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CountryProgress? Progress = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<double>? AgeBands = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SuccessionContest? Succession = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<BlocSummary>? Blocs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double DamageShare = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] long SeparatePopulation = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RuralConditions? Rural = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool HasAppropriation = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PublicAccountsView? PublicAccounts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool CanSetPolicyRate = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DisasterImpact[]? Disasters = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] TerritorialMandate? Mandate = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RecreationReport? Recreation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OwnershipView? Ownership = null);

internal sealed record OwnershipView(SectorOwnership Shares, double? Planning, double? LabourShare,
    double? HiddenUnemployment, double? StrategicControl, double? Fulfilment)
{
    internal static OwnershipView? Describe(CountryState country)
    {
        if (country.Institutions is not { HasState: true } s) return null;
        var o = country.PublicAffairs?.Production;
        return new(s.Practice.Ownership, o?.Planning, o?.LabourShare, o?.HiddenUnemployment, o?.StrategicControl, o?.Fulfilment);
    }
}

internal sealed record PublicProjectView(string Id, string Name, string RegionId, string RegionName, PublicCapacityKind Kind,
    DateOnly StartedOn, DateOnly? CompletedOn, double SpentMillionsUsd, double LastSpendMillionsUsd, double? AddedCapacity);

internal sealed record PublicMaintenanceView(string Name, PublicMaintenanceAccount Account);

internal sealed record AuthorityFacilityView(string Currency, double UnitsPerDollar, MonetaryFacilityAccounts Accounts);

internal sealed record MigrationView(DateOnly Month, long Arrivals, long Departures, double NetPerThousand, long? AdmissionLimit = null);
internal sealed record MigrationRouteView(string Id, string From, string To, int Requested, int Moved, string? CauseId,
    string FromId, string ToId);
internal sealed record DisplacementRouteView(string Id, string From, string To, int Away, long Displaced, long Returned,
    string FromId, string ToId);

internal sealed record AccountingTerritoryView(long Population, double NominalOutput, double FoodStock,
    double RealOutputUsd, double Employed, double Workforce, double SatisfactionTotal);
internal sealed record TechnologyView(SectorTechnology InUse, SectorTechnology Knowledge, SectorTechnology Frontier,
    double AnnualResearchShare, double? AdoptionRate, string? Limitation,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ResearchView? Research = null);

internal sealed record ElectionView(string Chamber, int TermYears, DateOnly? NextElection, bool RecordedPollingDate, bool EarlyElection,
    bool TermIsMaximum, bool TermIsEstimated, bool RenewsInParts, bool FormsGovernment, CandidateView? Winner,
    IReadOnlyList<CandidateView>? Candidates, bool Rerun);
internal sealed record AssemblyView(string Chamber, DateOnly Formed, int Seats, int Majority, int? GovernmentSeats,
    IReadOnlyList<AssemblyGroupView> Groups, DateOnly? Appointment, IReadOnlyList<string>? ProposedParties,
    ConfidenceAgreementView? Confidence, bool Caretaker, DateOnly? ConfidenceLostOn, bool Provisional,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Constituent = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? OutgoingSince = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int CorrectiveSeats = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NonresidentTally? Nonresident = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SupplementaryVoteView? Supplementary = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SupplementaryReturnView? LastSupplementary = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<PreviousGroup>? Previous = null);
internal sealed record PreviousGroup(string Id, string Name, int Seats);
internal sealed record SupplementaryVoteView(DateOnly Due, int DistrictSeats, int ListSeats);
internal sealed record SupplementaryAward(string Party, int Seats);
internal sealed record SupplementaryReturnView(DateOnly On, int Unfilled, IReadOnlyList<SupplementaryAward> Gains);
internal sealed record AssemblyGroupView(string Id, string Name, int Seats, bool Governing, bool SupportsGovernment,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ToleratesGovernment = false);
internal sealed record ConfidenceAgreementView(IReadOnlyList<string> Parties, bool Active, DateOnly? EffectiveOn,
    int SeatsWithSupport, int ToleratingSeats, bool AbstainOnly);
internal sealed record AssemblyOpeningView(string Chamber, DateOnly Date);
internal sealed record CandidateView(string Affiliation);
internal sealed record EventView(string Id, string Type, DateOnly Date, string CountryId, string? RegionId,
    string Title, string Explanation, string? CauseId, string? PartnerCountryId, int Priority,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EventView[]? Reports = null);
internal sealed record ParliamentaryView(OfficeView HeadOfGovernment, OfficeView HeadOfState, IReadOnlyList<string> GoverningParties);
internal sealed record OfficeView(string Title, string Affiliation, DateOnly InOfficeSince, int? TermYears = null);
internal sealed record ExecutiveView(string Office, string Affiliation, DateOnly TermStarted, int TermYears,
    DateOnly? NextElection, bool RecordedPollingDate, DateOnly? Inauguration, CandidateView? PresidentElect,
    IReadOnlyList<CandidateView>? Candidates, int? NextTermYears, int? MaximumTerms, bool LifetimeLimit, bool Runoff,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PresidentialBallotView? Ballot = null);
internal sealed record PresidentialBallotView(string Method, int? Threshold, bool Inclusive, int? Alternative, bool AlternativeInclusive,
    int Margin, int Districts, int Of, int Interval, DateOnly? FirstRound = null, double? FirstShare = null, double? SecondShare = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool RegistrationClosed = false);
internal sealed record EnergyView(double Coverage, double Stock, double Imports, double Exports,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HouseholdEnergyView? Household = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EnergyOrigin? Origin = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PowerAccount? Physical = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double[]? Prices = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PowerSale[]? Sales = null);
internal sealed record PowerSale(string Buyer, PowerFlow Flow);
internal sealed record HouseholdEnergyView(double Demand, double Use);

internal sealed record TourismIndicators(long BedNights, long AvailableBedNights, double ForeignReceiptsUsd,
    double VisitorValueAdded, double GrossValueAdded);
internal sealed record ServiceIndicators(double? EducationCoverage, double? HealthcareCoverage);

internal sealed record RouteEndpoint(string Id, string Name, double Longitude, double Latitude,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    string? PortId = null);
internal sealed record CivicMarkerView(string Id, RouteEndpoint Territory, string Kind, string Status);
internal sealed record NuclearReserveView(RouteEndpoint Territory, int Available);
internal sealed record ImpactMarker(string TerritoryId, DateOnly On, string Kind);
internal sealed record BattleMarkerEntry(string Id, string War, string Status, ContactView? Line);
internal sealed record PastContact(double WidthKm, double[] Lanes);
internal sealed record ContactView(string Phase, double Bearing, double WidthKm, double[] Lanes,
    int Intensity, int SupplyA, int SupplyB, double? Week, double? Month, PastContact? WeekLine, PastContact? MonthLine,
    string[]? RouteA, string[]? RouteB, int Exposure, DateOnly On, int[] Hours, bool HasPositions,
    FrontControl Control, double[] Gaps, string CountryA, string? CountryB,
    double? Quarter = null, PastContact? QuarterLine = null, int LoadA = 0, int LoadB = 0,
    string? Scale = null, int DividedDays = 0, int InfrastructureA = 0, int InfrastructureB = 0)
{
    internal static ContactView? From(BattleState battle, DisputeState dispute, WorldState world, string? openingOwner)
    {
        if (battle.Line is not { } f) return null;
        double? Gain(int days) => battle.Track?.FirstOrDefault(s => s.On == f.On.AddDays(-days)) is { } past
            ? Math.Round(100 * (f.ControlA - past.A), 1) : null;
        PastContact? Position(int days)
        {
            var sample = battle.Track?.FirstOrDefault(s => s.On == f.On.AddDays(-days));
            if (sample?.Positions == null || sample.Width <= 0) return null;
            var lanes = sample.Positions.Split(',').Select(s => int.TryParse(s, out var value) ? value / 1000d : -1).ToArray();
            return lanes.Length > 0 && f.Sectors.Length % lanes.Length == 0 &&
                lanes.All(v => v >= 0 && v <= 1) ? new(sample.Width, lanes) : null;
        }
        static bool Located(FieldForce side) => side.Report is { } r &&
            (r.Unassigned != null || r.Units.Any(u => u.Position != null));
        // Round the two edges before deriving the centre and the gap. A
        // sector with zero ground on one side must still have zero after
        // reconstruction, even for an odd number of millionths.
        var lanes = new double[f.Sectors.Length];
        var gaps = new double[f.Sectors.Length];
        var hours = new int[f.Sectors.Length];
        for (int i = 0; i < f.Sectors.Length; i++)
        {
            var sector = f.Sectors[i];
            var a = Math.Round(1_000_000 * sector.A);
            var b = Math.Round(1_000_000 * sector.B);
            lanes[i] = (1_000_000 + a - b) / 2_000_000;
            gaps[i] = Math.Max(0, 1_000_000 - a - b) / 1_000_000;
            hours[i] = sector.Hours;
        }
        return new(f.Phase, Math.Round(f.Bearing, 2), Math.Round(f.WidthKm, 2), lanes,
            (int)Math.Round(f.Intensity * 100), (int)Math.Round(f.Left.Delivery * 100),
            (int)Math.Round(f.Right.Delivery * 100), Gain(7), Gain(30), Position(7), Position(30),
            f.Left.SupplyRoute, f.Right.SupplyRoute, (int)Math.Round(f.CiviliansAtRisk * 100),
            f.On, hours, Located(f.Left) || Located(f.Right),
            FrontControl.From(world, openingOwner, dispute, battle, f), gaps,
            battle.LocalParties?.SideA ?? dispute.SideA,
            battle.LocalParties?.SideB ?? (dispute.DomesticOpposition == null ? dispute.SideB : null),
            Gain(90), Position(90), (int)Math.Round(f.Left.Congestion * 100), (int)Math.Round(f.Right.Congestion * 100),
            f.Scale, f.DividedDays, (int)Math.Round(f.InfrastructureA * 100), (int)Math.Round(f.InfrastructureB * 100));
    }
}
internal sealed record BattleMarkerView(string Id, RouteEndpoint Territory, string Status, int Count, IReadOnlyList<BattleMarkerEntry> Battles);
internal sealed record MilitaryMarkerView(string CountryId, string Country, string Flag, RouteEndpoint Territory,
    string Service, int Personnel, bool National, bool ApproximateSite, string? Administrator,
    string? SharedTerminalId = null, string? SiteName = null, int? Submarines = null, int? AircraftCarriers = null, bool OffshoreEstimate = false);
internal sealed record JourneyView(string Id, string CountryId, string Country, string FormationId, MilitaryBranch Branch,
    int Personnel, MarchPurpose Purpose, IReadOnlyList<RouteEndpoint> Path, RouteEndpoint Destination, int LegIndex,
    double LegProgress, double DistanceKm, string? Mode, string? Waiting, int WaitingDays, int ElapsedDays, int Reroutes,
    double Fatigue, MovementCosts Costs, string CurrencyId, double UnitsPerDollar, IReadOnlyList<TransitPermit> Transit,
    string? BattleId);
internal sealed record EnergyRouteView(RouteEndpoint From, RouteEndpoint To, double Contracted, double Delivered);
internal sealed record FoodRouteView(RouteEndpoint From, RouteEndpoint To, double Capacity, double Delivered,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    FoodCrossing? Shipping = null);
internal sealed record FoodMarketView(double UnitPriceUsd, IReadOnlyList<FoodRouteView> Routes);
internal sealed record PassengerRouteView(RouteEndpoint From, RouteEndpoint To, VisitorFlow Flow, RouteEndpoint? Operator,
    RouteEndpoint? Gateway, RouteEndpoint? Departure, string? RouteId);
internal sealed record HealthcareRouteView(RouteEndpoint Residence, RouteEndpoint Provider, int Capacity, int TravelMinutes, long Treated);
internal sealed record CivilTerminalView(CivilTerminal Terminal, TerminalActivity? Activity, string? ActiveRestriction = null);
internal sealed record CivilTransportView(IReadOnlyList<CivilTerminalView> Terminals, IReadOnlyList<TerminalMovement> Movements, MaritimeMonth? Maritime);

internal sealed record WorldView(
    Guid RunId, Guid BranchId, DateOnly Date, long Revision, bool Historical, bool Paused, int Speed,
    double DayProgress, double AchievedSpeed, IReadOnlyList<CountryView> Countries, IReadOnlyList<EventView> Events,
    IReadOnlyList<EnergyRouteView> EnergyRoutes, FoodMarketView? FoodMarket, IReadOnlyList<PassengerRouteView> PassengerRoutes,
    IReadOnlyList<HealthcareRouteView> HealthcareRoutes, CivilTransportView? CivilTransport, IReadOnlyList<CivicMarkerView> CivicMarkers,
    IReadOnlyList<ImpactMarker> Impacts, IReadOnlyList<BattleMarkerView> BattleMarkers, IReadOnlyList<MilitaryMarkerView> MilitaryMarkers, IReadOnlyList<JourneyView> Journeys,
    IReadOnlyList<RegionalAdministration> Administration, IReadOnlyList<RegionalOccupation> Occupations,
    IReadOnlyList<RegionalControlDispute> ContestedControl, IReadOnlyList<string> OppositionRegions,
    IReadOnlyList<NuclearReserveView> NuclearReserves, IReadOnlyList<MigrationRouteView> MigrationRoutes,
    object? PopulationBalance, IReadOnlyList<DisplacementRouteView> DisplacementRoutes, ConstitutionalState? Constitution, IReadOnlyList<WorldRecord>? Records,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, double?>? RegionValues = null,
    IReadOnlyDictionary<string, CurrencyScale>? CurrencyUnits = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<SovereigntyPeriod>? FormerSovereignty = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StrategicSituation? Strategic = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? SettledMonth = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FreightView? Freight = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, DateOnly>? RecognitionReviews = null);

internal static class WorldViews
{
    internal static ImpactMarker[] RecentImpacts(WorldState world)
    {
        if (world.Security is not { } security) return [];
        bool Recent(DateOnly day) => world.Date.DayNumber - day.DayNumber is >= 0 and < 3;
        var results = new HashSet<ImpactMarker>();
        var history = security.StrategicHistory ?? [];
        for (var i = history.Length - 1; i >= 0; i--)
        {
            var record = history[i];
            var incident = record.Incident;
            if (world.Date.DayNumber - incident.On.DayNumber >= 3) break;
            if (Recent(incident.On) && IncidentTimeline.ImpactKind(record) is { } kind)
                results.Add(new(incident.RegionId, incident.On, kind));
        }
        if (security.NuclearAffairs?.Reports is { } notes)
            for (var i = notes.Length - 1; i >= 0 && world.Date.DayNumber - notes[i].On.DayNumber < 3; i--)
                if (Recent(notes[i].On) && notes[i].Action is { Reached: > 0, RegionId: { } region })
                    results.Add(new(region, notes[i].On, "nuclear"));
        // Bulletins retain the reporting scope and survive monthly settlement.
        // National reports would otherwise appear once per regional ledger.
        foreach (var item in security.CivilBulletins ?? [])
        {
            var report = item.Report;
            if (Recent(report.On) && report.Source is "air" or "sea")
                results.Add(new(item.RegionId ?? item.CountryId, report.On, report.Source));
        }
        return [.. results.OrderByDescending(i => i.On).ThenBy(i => i.TerritoryId, StringComparer.Ordinal)
            .ThenBy(i => i.Kind, StringComparer.Ordinal)];
    }

    // Scenario.At may create a new scenario after a territorial change. Never
    // reuse indexes across those instances or keep retired scenarios alive.
    private static readonly ConditionalWeakTable<Scenario, AtlasIndex> Indexes = new();
    private sealed class AtlasIndex(Scenario scenario)
    {
        public readonly Lazy<Dictionary<string, double>> Risks = new(() =>
        {
            var definitions = scenario.Countries.SelectMany(c => c.Regions).ToArray();
            var cells = new DisasterAtlas(scenario, definitions).Cells;
            return definitions.Index().ToDictionary(x => x.Item.Id, x => Math.Round(cells[x.Index].Risk, 1));
        });
        public readonly HashSet<string>? FoodRegions = scenario.FoodMarket?.Regions
            .Select(profile => profile.RegionId).ToHashSet(StringComparer.Ordinal);
        public readonly Dictionary<string, CivilTerminal>? Terminals = scenario.CivilTransport?.Terminals
            .ToDictionary(terminal => terminal.Id, StringComparer.Ordinal);
        public readonly Dictionary<string, PublicProjectDefinition> Projects = (scenario.PublicInvestment?.Projects ?? [])
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        public readonly Dictionary<string, double> Rates = scenario.Currencies
            .ToDictionary(currency => currency.Id, currency => currency.UnitsPerDollar, StringComparer.Ordinal);
        public readonly Dictionary<string, RouteEndpoint> Territories = scenario.Countries.SelectMany(country => country.Regions)
            .ToDictionary(region => region.Id, region => new RouteEndpoint(region.Id, region.Name, region.Longitude, region.Latitude),
                StringComparer.Ordinal);

        public Dictionary<(string, string, string), (CivilTerminal From, CivilTerminal To)>? Routes { get; private set; }

        public static AtlasIndex Build(Scenario source)
        {
            var atlas = new AtlasIndex(source);
            var terminals = atlas.Terminals;
            atlas.Routes = source.CivilTransport?.Connections.ToDictionary(connection =>
                    (connection.Traffic == "passengers" ? terminals![connection.FromTerminalId].Mode == "airport" ? "air" : "sea"
                        : connection.Traffic, terminals![connection.FromTerminalId].RegionId, terminals[connection.ToTerminalId].RegionId),
                connection => (terminals![connection.FromTerminalId], terminals[connection.ToTerminalId]));
            return atlas;
        }

        public (RouteEndpoint From, RouteEndpoint To) Endpoints(string traffic, string source, string destination)
        {
            var origin = Territories[source];
            var arrival = Territories[destination];
            if (Routes?.TryGetValue((traffic, source, destination), out var terminalsForRoute) == true)
            {
                origin = origin with
                {
                    Longitude = terminalsForRoute.From.Longitude,
                    Latitude = terminalsForRoute.From.Latitude,
                    PortId = traffic == "sea" ? terminalsForRoute.From.Id : null
                };
                arrival = arrival with
                {
                    Longitude = terminalsForRoute.To.Longitude,
                    Latitude = terminalsForRoute.To.Latitude,
                    PortId = traffic == "sea" ? terminalsForRoute.To.Id : null
                };
            }
            return (origin, arrival);
        }
    }

    private static AuthorityFacilityView? DescribeAuthorityFacility(CountryDefinition country, Scenario scenario, WorldState world,
        CurrencyState currency, Dictionary<string, CurrencyState> currencies)
    {
        var source = world.Constitution?.States.FirstOrDefault(s => s.Id == country.Id)?.Parent ?? country.Id;
        var conversion = EuropeanUnion.Conversion(scenario.History, world, source);
        var authority = conversion is null ? currency : currencies[conversion.Anchor];
        return authority.LiquidityFacility is { } facility ? new(authority.Id, authority.UnitsPerDollar, facility) : null;
    }

    private static MigrationView MigrationTotals(DateOnly month, long arrivals, long departures, long residents) =>
        new(month, arrivals, departures, (arrivals - departures) * 1_000.0 / Math.Max(1, residents));

    private static AssemblyView? DescribeAssembly(CountryDefinition definition, CountryState country, DateOnly date)
    {
        if (country.Assembly is not { } state) return null;
        var profile = definition.Assembly;
        string Party(string id) => PoliticalViews.Party(country, definition, id);

        var seats = state.Seats.Values.Sum();
        var agreement = state.Confidence ?? state.Pending?.Confidence;
        var active = state.Confidence?.Active(date) == true;
        ConfidenceAgreementView? confidence = null;
        if (agreement is not null)
        {
            var cabinet = state.Confidence is not null ? state.Cabinet ?? [] : state.Pending!.Parties;
            var internalSeats = 0;
            var externalSeats = 0;
            foreach (var (id, count) in state.Seats)
            {
                if (cabinet.Contains(id)) internalSeats += count;
                else if (agreement.Parties.Contains(id)) externalSeats += count;
            }
            confidence = new(agreement.Parties.Select(Party).ToArray(), active, agreement.EffectiveOn,
                internalSeats + (agreement.AbstainOnly ? 0 : externalSeats),
                agreement.AbstainOnly ? externalSeats : 0, agreement.AbstainOnly);
        }
        var groups = state.Seats.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new AssemblyGroupView(pair.Key, Party(pair.Key), pair.Value,
                state.Cabinet?.Contains(pair.Key, StringComparer.Ordinal) == true,
                active && agreement!.Backs(pair.Key, date),
                active && agreement!.AbstainOnly && agreement.Parties.Contains(pair.Key, StringComparer.Ordinal))).ToArray();
        SupplementaryVoteView? poll = state.Supplementary is { } next && next.Due > date &&
            next.Due < country.NextElection && !state.Provisional && !state.Constituent &&
            country.Institutions?.Government is not ({ Suspended: true } or { NewConstitution: true }) &&
            country.ElectionCycle is { SuspendedOn: null, ReviewOn: null, RerunOrderedOn: null }
                ? new(next.Due, next.Districts.Values.Sum(), next.ListSeats) : null;
        SupplementaryReturnView? last = state.LastSupplementary is { } result && result.On <= date
            ? new(result.On, result.Unfilled, result.Gains.OrderByDescending(g => g.Value)
                .ThenBy(g => g.Key, StringComparer.Ordinal).Select(g => new SupplementaryAward(Party(g.Key), g.Value)).ToArray()) : null;
        var formed = state.Election == profile?.Opening.Date ? profile.ConvenesOn ?? state.Election : state.Election;
        return new(state.Chamber ?? profile?.Chamber ?? definition.ElectionLaw?.Chamber ?? "National Assembly", formed, seats, state.Majority(),
            state.Cabinet is null ? null : groups.Where(group => group.Governing).Sum(group => group.Seats),
            groups, state.Pending?.Date, state.Pending?.Caretaker == true ? ["Independent (technocratic)"] :
                state.Pending?.Parties.Select(Party).ToArray(),
            confidence, state.Caretaker, state.ConfidenceLostOn, state.Provisional, state.Constituent, state.OutgoingSince, state.CorrectiveSeats, state.Nonresident, poll, last,
            state.PreviousSeats?.Select(g => new PreviousGroup(g.Key, Party(g.Key), g.Value)).ToArray());
    }

    private static string[] GoverningParties(CountryDefinition definition, CountryState state,
        ParliamentaryProfile profile, ParliamentaryOffices offices)
    {
        if (state.Assembly is { } chamber)
        {
            if (chamber.IndependentCaretaker) return [];
            if (chamber.Cabinet is { } parties)
                return parties.Select(id => PoliticalViews.Party(state, definition, id)).ToArray();
        }

        return offices.HeadOfGovernment.Name == profile.HeadOfGovernment.Holder
            ? profile.OpeningGoverningParties.Select(PoliticalViews.PartyLabel).ToArray() :
            state.LegislativeWinner is { } winner ? [PoliticalViews.Candidate(definition, winner).Affiliation] : [];
    }

    private static OfficeView? DescribeLeader(CountryDefinition definition, CountryState state)
    {
        if (state.Institutions?.Government is { Suspended: true }) return null;
        if (state.Institutions?.Government is { NewConstitution: true } order)
            return order.GoverningParty == null ? null :
                new(order.Charter?.Executive switch
                {
                    ExecutiveModel.Presidential or ExecutiveModel.AssemblyPresident => "President",
                    ExecutiveModel.Party => "Party leadership",
                    ExecutiveModel.Directory or ExecutiveModel.Council => "Governing council",
                    ExecutiveModel.Royal => "Monarch",
                    _ => "Prime Minister"
                }, PoliticalViews.OfficeParty(state, definition), state.NationalOffice?.InOfficeSince ?? order.Since);
        if (definition.Leadership is not { } leadership ||
            (!leadership.SeparateOffice && (state.ExecutiveCycle is not null || state.ParliamentaryOffices is not null)))
        {
            return null;
        }

        var opening = leadership.Opening;
        var office = state.NationalOffice;
        var affiliation = office is null || office.InOfficeSince == opening.InOfficeSince
            ? OpeningLeader(definition)
            : office.Affiliation ?? GovernmentAffiliation(definition, state);
        return new(opening.Title, affiliation, office?.InOfficeSince ?? opening.InOfficeSince);
    }

    private static string OpeningLeader(CountryDefinition definition)
    {
        var party = definition.CompetitiveElections?.Legislature?.OpeningParty;
        if (party is null && definition.Assembly is { Opening.Cabinet.Count: > 0 } chamber)
        {
            party = chamber.Parties[chamber.Opening.Cabinet[0]].Name;
        }
        return definition.Affiliations?.Leader ?? PoliticalViews.Affiliation(definition, party);
    }

    private static string GovernmentAffiliation(CountryDefinition definition, CountryState state)
    {
        if (state.Assembly?.IndependentCaretaker == true) return "Independent (technocratic)";
        if (state.Assembly?.Cabinet is { Count: > 0 } cabinet)
            return PoliticalViews.Party(state, definition, cabinet[0]);
        return PoliticalViews.Affiliation(definition, state.LegislativeWinner?.Party, state.LegislativeWinner?.PartyId);
    }

    private static ParliamentaryView DescribeParliamentary(CountryDefinition definition, CountryState state,
        ParliamentaryProfile profile, ParliamentaryOffices offices)
    {
        var government = offices.HeadOfGovernment;
        var headOfState = offices.HeadOfState;
        var g = state.Institutions?.Government;
        var rules = PoliticalViews.Rules(state, definition);
        var head = g?.Indirect is { Acting: false, Party: { } affiliation }
            ? PoliticalViews.Party(state, definition, affiliation)
            : headOfState.InOfficeSince == profile.HeadOfState.InOfficeSince && g?.Indirect == null
                ? PoliticalViews.PartyLabel(definition.Affiliations?.HeadOfState ?? PoliticalViews.Nonpartisan)
                : PoliticalViews.Nonpartisan;
        return new(new(profile.HeadOfGovernment.Title,
                government.InOfficeSince == profile.HeadOfGovernment.InOfficeSince && state.Assembly?.IndependentCaretaker != true
                    ? PoliticalViews.PartyLabel(definition.Affiliations?.Leader ?? (profile.OpeningGoverningParties.Count > 0 ? profile.OpeningGoverningParties[0] : PoliticalViews.Nonpartisan))
                    : GovernmentAffiliation(definition, state), government.InOfficeSince),
            new(profile.HeadOfState.Title, head, g?.Indirect?.Since ?? headOfState.InOfficeSince,
                rules?.Head == HeadSelection.Parliament ? rules.HeadTermYears(g, profile) : profile.HeadOfStateTermYears),
            GoverningParties(definition, state, profile, offices));
    }

    private static ExecutiveView? DescribeExecutive(CountryDefinition definition, CountryState state, DateOnly date, bool selected)
    {
        if (state.Institutions?.Government is { Suspended: true } or { NewConstitution: true } ||
            definition.ExecutiveElectionLaw is not { } law || state.ExecutiveCycle is not { } cycle) return null;

        var termYears = cycle.CurrentTermYears ?? law.TermYears;
        var pending = cycle.PendingTransition;
        var rules = law.RulesFor(date, cycle.NextElection);
        if (state.Institutions?.Government?.UnlimitedTerms == true)
            rules = rules with { MaximumTerms = int.MaxValue, LifetimeLimit = false };
        var nextTermYears = pending?.TermYears ?? rules.TermYears;
        var holder = cycle.Officeholder;
        var openingAffiliation = law.Nonpartisan ? PoliticalViews.Nonpartisan :
            holder.Name == law.OpeningOfficeholder.Name ? definition.Affiliations?.Executive ??
            (definition.Leadership?.SeparateOffice != true ? definition.Affiliations?.Leader : null) : null;
        return new(holder.Acting ? $"Acting {law.Office.ToLowerInvariant()}" : law.Office,
            PoliticalViews.Affiliation(definition, holder.Party, holder.PartyId, openingAffiliation), holder.TermStarted, termYears,
            cycle.NextElection == DateOnly.MaxValue ? null : cycle.NextElection, !law.Estimated && cycle.NextElection == law.FirstElection,
            pending?.Inauguration,
            pending?.Winner is { } winner ? PoliticalViews.Candidate(definition, winner) : null,
            selected && cycle.Runoff is { } runoff
                ? [PoliticalViews.Candidate(definition, runoff.First), PoliticalViews.Candidate(definition, runoff.Second)] :
            selected && pending is null
                ? DisplayCandidates(definition, state, date, true) : null,
            nextTermYears == termYears ? null : nextTermYears,
            rules.MaximumTerms == int.MaxValue ? null : rules.MaximumTerms, rules.LifetimeLimit, cycle.Runoff is not null,
            selected ? DescribeBallot(definition, law, cycle, state, date) : null);
    }

    private static PresidentialBallotView DescribeBallot(CountryDefinition definition, ExecutiveElectionLaw law,
        ExecutiveCycle cycle, CountryState state, DateOnly date)
    {
        var order = state.Institutions?.Government;
        var voting = law.Voting;
        var method = (order?.Charter ?? definition.Charter)?.Head == HeadSelection.Electors ? "Electors" :
            voting?.Method.ToString() ?? (law.RunoffDelayDays != null ? "Majority" : "Plurality");
        var of = 0;
        var districts = 0;
        if (voting is { Method: PresidentialVote.Territorial, Of: > 0 })
        {
            of = state.Politics?.Regions.Count(r => r.Eligible > 0) ?? definition.Regions.Length;
            districts = (of * voting.Districts + voting.Of - 1) / voting.Of;
        }
        return new(method, method is "Majority" or "Territorial" ? voting?.Share ?? 50 : null,
            voting?.Inclusive == true, voting?.Alternative, voting?.AlternativeInclusive == true,
            voting?.Lead ?? 0, districts, of,
            order?.UnlimitedTerms == true ? 0 : law.Interval, cycle.Runoff?.FirstRound,
            cycle.Runoff?.FirstShare, cycle.Runoff?.SecondShare,
            cycle.Runoff != null || ElectionField.Presidency(definition, state, date)?.RegisteredOnly == true);
    }

    private static CandidateView[]? DisplayCandidates(CountryDefinition definition, CountryState state, DateOnly on,
        bool presidential)
    {
        var independent = presidential && state.ExecutiveCycle?.Officeholder.Name is { } name &&
            name == definition.ExecutiveElectionLaw?.OpeningOfficeholder.Name &&
            ElectionField.Presidency(definition, state, on)?.IncumbentTicket == "independent"
                ? definition.Affiliations?.Executive : null;
        var field = ElectionField.Groups(definition, state, on, presidential)
            .Select(g => new CandidateView(PoliticalViews.Affiliation(definition, g.Label, g.Id, independent)))
            .Distinct().ToArray();
        return field.Length == 0 ? null : field;
    }

    // The global projections have the same lifetime as the immutable revision.
    // Never share an inspected country's private detail or a filtered shipment.
    private static readonly ConditionalWeakTable<WorldState, Lazy<Projection>> Projections = new();
    private sealed record RevisionData(Scenario Scenario, AtlasIndex Atlas,
        ILookup<string, (PublicProjectAccount account, PublicProjectDefinition definition, string region)> Projects,
        ILookup<string, PublicMaintenanceAccount>? Maintenance, Dictionary<string, double>? ForeignReceipts,
        Dictionary<string, CurrencyState> Currencies, Dictionary<string, long> Presence,
        Dictionary<string, RegionalMigration>? MigrationByRegion, ILookup<string, MigrationFlow> MigrationIn,
        ILookup<string, MigrationFlow> MigrationOut);

    private sealed record Projection(RevisionData Data, WorldView Summary, Lazy<WorldView> Regional,
        Lazy<FoodMarketView?> Food, Lazy<PassengerRouteView[]> Passengers, Lazy<HealthcareRouteView[]> Healthcare,
        Lazy<CivilTransportView?> Transport, Lazy<IReadOnlyList<MilitaryMarkerView>> Forces)
    {
        // Keep only offsets in the shared revision. A route may be domestic or a loop.
        private readonly Lazy<Dictionary<string, List<int>>> _routes = new(() =>
        {
            var index = new Dictionary<string, List<int>>(StringComparer.Ordinal);
            var rows = Food.Value!.Routes;
            void Add(string id, int position)
            {
                if (!index.TryGetValue(id, out var list)) index[id] = list = [];
                list.Add(position);
            }
            for (var i = 0; i < rows.Count; i++)
            {
                Add(rows[i].From.Id, i);
                if (rows[i].To.Id != rows[i].From.Id) Add(rows[i].To.Id, i);
            }
            return index;
        });

        public FoodMarketView? LocalFood(WorldView view, string territory)
        {
            if (Food.Value is not { } food) return null;
            var country = view.Countries.FirstOrDefault(c => c.Id == territory);
            var index = _routes.Value;
            IEnumerable<int> positions = country == null ? index.GetValueOrDefault(territory) ?? [] :
                country.Regions.SelectMany(r => index.GetValueOrDefault(r.Id) ?? []).Distinct().Order();
            return food with { Routes = [.. positions.Select(i => food.Routes[i])] };
        }

        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<Dictionary<string, double?>>> _metrics = new();
        public Dictionary<string, double?> Values(string metric) => _metrics.GetOrAdd(metric, key => new(() =>
            Regional.Value.Countries.SelectMany(c => c.Regions).ToDictionary(r => r.Id,
                r => RegionalIndicators.Value(r, key), StringComparer.Ordinal))).Value;
    }

    private static Projection Prepare(WorldRunner runner, RunState run)
    {
        var world = run.World;
        var scenario = runner.Scenario.At(world);
        var atlas = Indexes.GetValue(scenario, AtlasIndex.Build);
        var terminals = atlas.Terminals;
        var projectDefinitions = atlas.Projects;
        var projects = (world.PublicProjects ?? []).Where(item => projectDefinitions.ContainsKey(item.ProjectId)).Select(account =>
        {
            var definition = projectDefinitions[account.ProjectId];
            var region = definition.Kind is PublicCapacityKind.Education or PublicCapacityKind.Healthcare ? definition.TargetId
                : terminals?.GetValueOrDefault(definition.TargetId)?.RegionId ?? definition.TargetId;
            return (account, definition, region);
        }).ToLookup(item => item.region, StringComparer.Ordinal);
        var maintenance = world.PublicMaintenance?.ToLookup(
            account => account.Kind is PublicCapacityKind.Education or PublicCapacityKind.Healthcare ? account.TargetId
                : terminals?.GetValueOrDefault(account.TargetId)?.RegionId ?? account.TargetId, StringComparer.Ordinal);
        var foreignReceipts = world.Tourism?.Flows.Where(flow => flow.CrossBorder)
            .GroupBy(flow => flow.ToRegionId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Sum(flow => flow.SpendingUsd), StringComparer.Ordinal);
        var currencies = world.Currencies.ToDictionary(currency => currency.Id, StringComparer.Ordinal);
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var migration = world.Migration;
        var migrationByRegion = migration?.Regions.ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var crossBorder = (migration?.Flows ?? []).Where(item => item.FromCountryId != item.ToCountryId).ToArray();
        var migrationIn = crossBorder.ToLookup(item => item.ToCountryId, StringComparer.Ordinal);
        var migrationOut = crossBorder.ToLookup(item => item.FromCountryId, StringComparer.Ordinal);
        var data = new RevisionData(scenario, atlas, projects, maintenance, foreignReceipts, currencies,
            presence, migrationByRegion, migrationIn, migrationOut);
        var summary = Build(runner, run, data, null, null);
        var territories = atlas.Territories;
        return new(data, summary, new(() => Build(runner, run, data, null, summary, regionalMetrics: true)),
            new(() => world.FoodMarket is { } market
                ? new FoodMarketView(market.UnitPriceUsd, market.Flows
                    .Where(flow => flow.Capacity > 0 || flow.Shipping?.EmergencyImport != true)
                    .Select(flow => new FoodRouteView(
                    territories[flow.FromRegionId], territories[flow.ToRegionId], flow.Capacity, flow.Delivered,
                    flow.Shipping is { FromPort: { } a, ToPort: { } b } passage &&
                        terminals?.TryGetValue(a, out var from) == true && terminals.TryGetValue(b, out var to)
                        ? passage with { FromPort = from.Name, ToPort = to.Name } : null)).ToArray())
                : null),
            new(() => world.Tourism?.Flows.Select((flow, index) =>
            {
                var (origin, destination) = atlas.Endpoints(flow.Mode, flow.DepartureRegionId ?? flow.FromRegionId, flow.GatewayRegionId ?? flow.ToRegionId);
                if (flow.Mode is "air" or "sea" && atlas.Routes?.TryGetValue((flow.Mode, origin.Id, destination.Id), out var connection) == true)
                {
                    if (flow.DepartureRegionId != null) origin = origin with { Name = connection.From.Name };
                    if (flow.GatewayRegionId != null) destination = destination with { Name = connection.To.Name };
                }
                var link = scenario.Tourism?.Links.ElementAtOrDefault(index);
                var routeId = link != null && link.FromRegionId == flow.FromRegionId && link.ToRegionId == flow.ToRegionId &&
                    link.Mode == flow.Mode && InterventionMarket.OffersSeats(link)
                    ? InterventionMarket.RouteKey(index, link) : null;
                return new PassengerRouteView(flow.DepartureRegionId == null ? origin : territories[flow.FromRegionId],
                    flow.GatewayRegionId == null ? destination : territories[flow.ToRegionId], flow,
                    flow.OperatorRegionId is { } region ? territories[region] : null,
                    flow.GatewayRegionId == null ? null : destination, flow.DepartureRegionId == null ? null : origin, routeId);
            }).ToArray() ?? []),
            new(() => world.PublicServices?.Referrals.Select(referral => new HealthcareRouteView(
                territories[referral.ResidenceRegionId], territories[referral.ProviderRegionId], referral.Capacity,
                referral.TravelMinutes, referral.Treated)).ToArray() ?? []),
            new(() => Transport(data, world)),
            new(() => SecurityViews.Markers(scenario, world.Security, territories, world.Date)));
    }

    private static CivilTransportView? Transport(RevisionData data, WorldState world)
    {
        var scenario = data.Scenario;
        if (scenario.CivilTransport is not { } definitions) return null;
        var projects = data.Projects;
        var activity = world.CivilTransport?.Terminals.ToDictionary(terminal => terminal.TerminalId, StringComparer.Ordinal);
        var activeTransport = (world.Security?.Transport?.Actions ?? []).Where(item => item.Active)
            .Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        var restrictedTerminals = (scenario.Security?.TransportRestrictions ?? []).Where(rule => activeTransport.Contains(rule.Id))
            .GroupBy(rule => rule.TerminalId, StringComparer.Ordinal).ToDictionary(group => group.Key,
                group => group.Any(rule => rule.IssuerCountryId is not null) ? "blockade" : "conflict", StringComparer.Ordinal);
        var openTerminals = definitions.Terminals.Select(terminal =>
        {
            var additions = projects[terminal.RegionId].Where(item => item.definition.TargetId == terminal.Id && item.account.CompletedOn is not null);
            var capacity = terminal.MonthlyCapacity;
            foreach (var item in additions)
            {
                var added = item.definition.AddedCapacity;
                capacity = item.definition.Kind switch
                {
                    PublicCapacityKind.Passengers => capacity with { Passengers = capacity.Passengers + added },
                    PublicCapacityKind.Energy => capacity with { Energy = capacity.Energy + added },
                    PublicCapacityKind.Food => capacity with { Food = capacity.Food + added },
                    _ => capacity,
                };
            }
            return terminal with { MonthlyCapacity = capacity };
        }).Where(terminal => terminal.MonthlyCapacity is { Passengers: > 0 } or { Energy: > 0 } or { Food: > 0 }).ToArray();
        var openIds = openTerminals.Select(terminal => terminal.Id).ToHashSet(StringComparer.Ordinal);
        var maritime = world.CivilTransport?.Maritime;
        return new([.. openTerminals.Select(terminal => new CivilTerminalView(terminal,
            activity?.GetValueOrDefault(terminal.Id), restrictedTerminals.GetValueOrDefault(terminal.Id)))],
            [.. (world.CivilTransport?.Movements ?? []).Where(item => openIds.Contains(item.FromTerminalId) && openIds.Contains(item.ToTerminalId))],
            maritime is null ? null : maritime with { Shipments = [], Afloat = null });
    }

    private static CivilTransportView? LocalTransport(Projection projection, WorldState world, string? territory,
        WorldView view, string? site)
    {
        if (projection.Transport.Value is not { } network) return null;
        if (!string.IsNullOrEmpty(site))
        {
            // Site panels use the directory for nearby ports, nearest airports and
            // scheduled connections with zero traffic. Only one site needs activity.
            var mode = network.Terminals.FirstOrDefault(t => t.Terminal.Id == site)?.Terminal.Mode;
            return new([.. network.Terminals.Where(t => mode == null || t.Terminal.Mode == mode)
                .Select(t => t.Terminal.Id == site ? t : new CivilTerminalView(t.Terminal, null))],
                [.. network.Movements.Where(m => m.Traffic == "passengers" &&
                    (m.FromTerminalId == site || m.ToTerminalId == site))], null);
        }
        var owner = view.Countries.FirstOrDefault(c => c.Id == territory || c.Regions.Any(r => r.Id == territory));
        var domestic = owner?.Regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal) ?? [];
        var ids = network.Terminals.Where(t => owner?.Id == territory
            ? domestic.Contains(t.Terminal.RegionId) : t.Terminal.RegionId == territory)
            .Select(t => t.Terminal.Id).ToHashSet(StringComparer.Ordinal);
        var movements = network.Movements.Where(m => ids.Contains(m.FromTerminalId) || ids.Contains(m.ToTerminalId)).ToArray();
        var directory = new HashSet<string>(ids, StringComparer.Ordinal);
        foreach (var m in movements)
        {
            directory.Add(m.FromTerminalId);
            directory.Add(m.ToTerminalId);
        }
        var maritime = world.CivilTransport?.Maritime;
        if (maritime != null)
        {
            var shipments = maritime.Shipments.Where(s => ids.Contains(s.From) || ids.Contains(s.To)).ToImmutableArray();
            foreach (var shipment in shipments)
            {
                directory.Add(shipment.From);
                directory.Add(shipment.To);
            }
            maritime = maritime with
            {
                Afloat = null,
                Shipments = shipments,
                Ports = [.. maritime.Ports.Where(p => directory.Contains(p.TerminalId))]
            };
        }
        return new([.. network.Terminals.Where(t => domestic.Contains(t.Terminal.RegionId) ||
            directory.Contains(t.Terminal.Id))], movements, maritime);
    }

    private static CivilTransportView? TransportFor(Projection projection, WorldState world, string? territoryId, WorldView view)
    {
        var transport = projection.Transport.Value;
        if (territoryId is null || transport?.Maritime is null || world.CivilTransport?.Maritime is not { } maritime) return transport;
        // Never put a selection's shipment list into the shared projection.
        var country = view.Countries.FirstOrDefault(c => c.Id == territoryId);
        var regions = country?.Regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        var inspected = transport.Terminals.Select(t => t.Terminal)
            .Where(t => t.Mode == "port" && (t.RegionId == territoryId || regions?.Contains(t.RegionId) == true))
            .Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
        return transport with
        {
            Maritime = maritime with
            {
                Afloat = null,
                Shipments = [.. maritime.Shipments.Where(s => inspected.Contains(s.From) || inspected.Contains(s.To))]
            }
        };
    }

    public static WorldView Create(WorldRunner runner, RunState run, bool historical, double achieved,
        string? territoryId, bool regionalMetrics, Layers layers = Layers.Standard, string? metric = null,
        bool localFood = false, bool localTransport = false, string? site = null, bool regionalForcesOnly = false, string? panel = null)
    {
        var projection = Projections.GetValue(run.World, _ => new(() => Prepare(runner, run))).Value;
        var common = regionalMetrics ? projection.Regional.Value : projection.Summary;
        var view = territoryId == null ? common : Build(runner, run, projection.Data, territoryId, common, panel, regionalMetrics);
        return view with
        {
            Historical = historical,
            Paused = run.Paused,
            Speed = run.Speed,
            DayProgress = (double)run.ClockRemainder / SimulationClock.Day,
            AchievedSpeed = achieved,
            FoodMarket = !layers.HasFlag(Layers.Food) ? null :
                localFood && territoryId != null ? projection.LocalFood(view, territoryId) : projection.Food.Value,
            PassengerRoutes = layers.HasFlag(Layers.Passengers) ? projection.Passengers.Value : [],
            HealthcareRoutes = layers.HasFlag(Layers.Healthcare) ? projection.Healthcare.Value : [],
            CivilTransport = !layers.HasFlag(Layers.Transport) ? null :
                localTransport ? LocalTransport(projection, run.World, territoryId, view, site) :
                TransportFor(projection, run.World, territoryId, view),
            MilitaryMarkers = !layers.HasFlag(Layers.Forces) ? [] :
                regionalForcesOnly && !projection.Forces.IsValueCreated
                    ? SecurityViews.RegionalMarkers(projection.Data.Scenario, run.World.Security, projection.Data.Atlas.Territories)
                    : projection.Forces.Value,
            Freight = layers.HasFlag(Layers.Freight) ? FreightAtlas.View(projection.Data.Scenario, run.World, territoryId) : null,
            RegionValues = metric == null ? null : projection.Values(metric)
        };
    }

    private static readonly ConditionalWeakTable<WorldState,
        System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<PoliticalReport?>>> PoliticalReports = new();

    private static PoliticalReport? PoliticsFor(WorldState world, CountryState state, CountryDefinition definition) =>
        PoliticalReports.GetOrCreateValue(world).GetOrAdd(state.Id,
            _ => new(() => PoliticalReport.Describe(state, definition))).Value;

    // A detail projection replaces at most one row in the common revision.
    // The metadata is internal and never changes the JSON array contract.
    internal sealed class SelectedCountries(IReadOnlyList<CountryView> summary) : List<CountryView>(summary.Count)
    {
        internal IReadOnlyList<CountryView> Summary => summary;
        internal int Selected { get; set; } = -1;
    }

    private static WorldView Build(WorldRunner runner, RunState run, RevisionData data, string? territoryId, WorldView? common, string? panel = null, bool regionalMetrics = false)
    {
        var world = run.World;
        var (scenario, atlas, projects, maintenance, foreignReceipts, currencies, presence,
            migrationByRegion, migrationIn, migrationOut) = data;
        var terminals = atlas.Terminals;
        var foodRegions = atlas.FoodRegions;
        var referenceRates = atlas.Rates;
        var migration = world.Migration;
        var workforceByCountry = common == null ? new double[scenario.Countries.Length] : null;
        // WorldEngine settles the preceding month on day one, including
        // scenarios without economic reports and map views with no selection.
        var currentMonth = new DateOnly(world.Date.Year, world.Date.Month, 1);
        var stateIndex = 0;
        var selection = territoryId == null ? null : ScenarioIndex.For(scenario).Owners.GetValueOrDefault(territoryId, territoryId);
        CountryDefinition? inspectedCountry = null;
        var detail = common != null && territoryId != null ? new SelectedCountries(common.Countries) : null;
        List<CountryView> countries = detail ?? new List<CountryView>(scenario.Countries.Length);
        for (var index = 0; index < scenario.Countries.Length; index++)
        {
            var definition = scenario.Countries[index];
            if (common != null && territoryId != null && definition.Id != selection)
            {
                countries.Add(common.Countries[index]);
                stateIndex += definition.Regions.Length;
                continue;
            }
            var state = world.Countries[index];
            if (state.Politics is { } life) definition = life.WithParties(definition);
            var knowledge = world.Technology?.Countries[index];
            var frontier = world.Technology?.Frontier;
            var currency = currencies[definition.CurrencyId];
            var referenceExchangeRate = referenceRates[definition.CurrencyId];
            var selected = definition.Id == selection;
            if (selected)
            {
                inspectedCountry = definition;
                if (detail != null) detail.Selected = index;
            }
            var opens = definition.Assembly?.ConvenesOn;
            var institutions = InstitutionProfiles.Opening(definition);
            var government = state.Institutions;
            var isState = government?.HasState != false;
            var usesMoney = government?.UsesMoney != false;
            var chamberReopening = definition.Assembly?.ChamberTransitions?.FirstOrDefault(change => change.SuspendedOn <= world.Date && world.Date < change.ConvenesOn);
            var industrialDemand = definition.Regions.Sum(region => region.IndustrialEnergy);
            double suppliedIndustry = 0, employment = 0, laborForce = 0;
            var valueAdded = 0d;
            double? householdDemand = null;
            var householdUse = 0d;
            var opening = definition.Opening ?? OpeningStatistics.Default;
            double damage = 0, capital = 0, area = 0, purchasingPower = 0, satisfaction = 0;
            double realOutput = 0, nominalOutput = 0, foodStock = 0, energyStock = 0, imports = 0, exports = 0;
            double industry = 0, servicesInUse = 0, receipts = 0, visitorValue = 0;
            long people = 0, residents = 0, separate = 0, nights = 0, available = 0;
            long schoolDemand = 0, careDemand = 0, admitted = 0, treated = 0;
            bool hasTourism = false, missingSchool = false, missingCare = false, hasMigration = false;
            var regions = new List<RegionView>(common is null ? 0 : definition.Regions.Length);
            foreach (var region in definition.Regions)
            {
                var value = world.Regions[stateIndex++];
                var present = region.Population + presence.GetValueOrDefault(region.Id);
                var regionalLaborForce = value.Accounts?.LaborForce ?? present * (region.Opening ?? opening).LaborForceShare;
                laborForce += regionalLaborForce;
                employment += regionalLaborForce * value.Employment;
                suppliedIndustry += value.EnergyCoverage * region.IndustrialEnergy;
                var domestic = value.Accounts?.DomesticEnergyNet ?? 0;
                valueAdded += value.NominalOutput - (value.Accounts?.Production.ProductTaxes ?? 0);
                if (selected && value.Accounts is { EnergyHouseholdDemand: { } energyDemand } energyAccounts)
                {
                    householdDemand = (householdDemand ?? 0) + energyDemand;
                    householdUse += energyAccounts.EnergyHouseholdUse;
                }
                damage += value.Accounts?.CapitalRecovery?.Unrestored ?? 0;
                capital += value.Accounts?.ProductiveCapital ?? 0;
                var imported = value.EnergyImports - Math.Max(0, domestic);
                var exported = value.EnergyExports - Math.Max(0, -domestic);
                var published = value.Accounts;
                if (published?.Food is { Nutrition: { } report } localFoodAccount && report.Stage > report.ReportedStage)
                    published = published with { Food = localFoodAccount with { Nutrition = null, RestrictedReport = report.ReportedStage } };
                var visitors = value.Accounts?.Tourism;
                var foreign = visitors is null ? 0 : foreignReceipts?.GetValueOrDefault(value.Id) ?? 0;
                var education = value.PublicServices?.Education;
                var care = value.PublicServices?.Healthcare;
                var settled = migrationByRegion?.GetValueOrDefault(region.Id);
                checked
                {
                    people += region.Population;
                    residents += present;
                    if (PopulationScope.Separate(definition.Id, region.Id)) separate += present;
                    schoolDemand += education?.Capacity.Demand ?? 0;
                    careDemand += care?.Capacity.Demand ?? 0;
                    admitted += education?.Admitted ?? 0;
                    treated += care?.ResidentTreatments ?? 0;
                    if (visitors is not null)
                    {
                        hasTourism = true;
                        nights += visitors.BedNights;
                        available += visitors.AvailableBedNights;
                        receipts += foreign;
                        visitorValue += visitors.VisitorValueAdded;
                    }
                }
                missingSchool |= education is null;
                missingCare |= care is null;
                hasMigration |= settled is not null;
                area += region.AreaKm2;
                realOutput += value.RealOutput;
                nominalOutput += value.NominalOutput;
                foodStock += value.FoodStock;
                purchasingPower += value.PurchasingPower * present;
                satisfaction += value.Satisfaction * present;
                energyStock += value.EnergyStock;
                imports += imported;
                exports += exported;
                industry += (value.TechnologyAdoption?.InUse.Industry ?? value.Technology) * present;
                servicesInUse += (value.TechnologyAdoption?.InUse.Services ?? value.Technology) * present;

                // Only an inspected country or a regional map needs the regional objects.
                if (common is null) continue;
                var tourism = visitors is null ? null : new TourismIndicators(visitors.BedNights, visitors.AvailableBedNights,
                    foreign, visitors.VisitorValueAdded, value.NominalOutput - value.Accounts!.Production.ProductTaxes);
                var livingCost = regionalMetrics && published != null ? RegionalIndicators.Cost(value) : (double?)null;
                regions.Add(new(region.Id, region.Name, region.Population, region.AreaKm2, region.Longitude, region.Latitude,
                    value.Employment, value.PurchasingPower, value.Satisfaction,
                    value.RealOutput * 12_000_000 / referenceExchangeRate / present,
                    value.EnergyCoverage, value.EnergyStock,
                    imported, exported,
                    value.RealOutput, value.NominalOutput, value.FoodStock, value.Technology,
                    value.EducationCoverage, value.HealthCoverage, value.TourismOutput, value.CauseId,
                    region.Id == territoryId || tourism is not null || (scenario.Map == "fiction" && world.Tourism is not null)
                        ? published : null, tourism,
                    value.PublicServices, value.PublicServices is { } services
                        ? new ServiceIndicators(services.Education?.Coverage, services.Healthcare?.Coverage) : null,
                    region.Id == territoryId ? InstitutionProfiles.Region(institutions.Preferences, definition, region) : null,
                    region.Id == territoryId ? InstitutionViews.Ballot(state, definition, state.Assembly?.Ballots?.FirstOrDefault(ballot => ballot.RegionId == region.Id)) : null,
                    value.Accounts?.Food is { Demand: > 0 } food ? food.Consumed / food.Demand : value.Accounts?.StapleCoverage, present,
                    frontier is not null && knowledge is not null ? new(value.TechnologyAdoption?.InUse ?? new(value.Technology, value.Technology),
                        knowledge.Knowledge, frontier, knowledge.LastResearchShare, value.TechnologyAdoption?.AdoptionRate,
                        value.TechnologyAdoption?.Limitation) : null,
                    settled is not null
                        ? MigrationTotals(migration!.Month, settled.Arrivals, settled.Departures, present) : null,
                    InFoodMarket: foodRegions?.Contains(region.Id) == true, Housing: territoryId == region.Id ? value.Housing : null,
                    DamageShare: value.Infrastructure?.CapitalShare ?? 0,
                    Infrastructure: territoryId == region.Id ? value.Infrastructure : null,
                    LocalFood: territoryId == definition.Id ? published?.Food : null,
                    Specialization: RegionalProfile.Specialization(region.Id),
                    Recreation: territoryId == region.Id ? value.Recreation : null,
                    LocalCurrency: selected && definition.Id == "CHN" && EconomicHistory.Local(region.Id) is { } unit ? new
                    {
                        unit.Code,
                        unit.UnitsPerDollar,
                        Output = unit.Convert(value.NominalOutput, currency.UnitsPerDollar),
                        HouseholdIncome = unit.Convert(value.Accounts?.HouseholdIncome ?? 0, currency.UnitsPerDollar),
                        Spending = unit.Convert(value.Community?.LocalBudget ?? 0, currency.UnitsPerDollar)
                    } : null,
                    OpeningEvidence: territoryId == region.Id ? runner.Scenario.OpeningEvidence?.GetValueOrDefault(region.Id) : null,
                    Transport: selected ? value.Transport : null, District: selected && value.District is { } district ? new
                    {
                        district.Market,
                        district.Insurance,
                        district.HouseholdSize,
                        district.LifeExpectancy,
                        district.HealthBurden,
                        district.Damage,
                        district.Rebuilt,
                        district.Identity,
                        district.Divergence,
                        district.Skills,
                        district.Assistance,
                        Recovery = district.Recovery is { } recovery ? new
                        {
                            recovery.PupilGap,
                            recovery.WorkerGap,
                            recovery.Missed,
                            recovery.CaughtUp,
                            recovery.Insecurity,
                            recovery.QuietMonths
                        } : null
                    } : null,
                    Community: territoryId == region.Id && value.Community is { } local ? new
                    {
                        local.Urban,
                        local.Specialization,
                        local.Cluster,
                        local.Warming,
                        local.Rainfall,
                        local.DryMonths,
                        local.DroughtStress,
                        local.Resilience,
                        local.Water,
                        local.Stress,
                        local.Resources,
                        local.Pollution,
                        local.LocalBudget,
                        local.Autonomy,
                        local.FederalTransfer,
                        local.LocalReceipts,
                        local.StateBudget,
                        local.EmploymentShift,
                        local.InformalHousing,
                        local.Priority,
                        local.Delivery
                    } : null)
                {
                    HazardRisk = scenario.GlobalCalibration && (regionalMetrics || selected) ? atlas.Risks.Value.GetValueOrDefault(value.Id) : null,
                    HazardImpact = scenario.GlobalCalibration && (regionalMetrics || selected) ?
                        value.Hazard is { } h && h.Until >= world.Date
                            ? Math.Round(100 * Math.Max(.01, Math.Max(Math.Max(h.Production, h.Care),
                                Math.Max(h.Water, Math.Max(h.Road, h.Harvest)))), 1) : 0 : null,
                    LearningGap = regionalMetrics && value.District?.Treasury != null ? value.District.Recovery?.PupilGap ?? 0 : null,
                    ReturnRisk = regionalMetrics && value.District?.Treasury != null ? (value.District.Recovery?.Insecurity ?? 0) * 100 : null,
                    LivingCost = livingCost,
                    RealIncome = livingCost == null || present <= 0 ? null : published!.HouseholdIncome * 12_000_000 /
                        (referenceExchangeRate * present * livingCost.Value),
                    IndustryGroup = !regionalMetrics || published == null ? null : RegionalIndicators.Specialization(published.Production)
                });
            }

            if (common != null && !selected)
            {
                countries.Add(common.Countries[index] with { Regions = regions });
                continue;
            }
            if (workforceByCountry != null) workforceByCountry[index] = laborForce;
            var nationalTourism = hasTourism ? new TourismIndicators(nights, available, receipts, visitorValue, valueAdded) : null;
            if (scenario.Map == "earth")
            {
                if (missingSchool) schoolDemand = 0;
                if (missingCare) careDemand = 0;
            }
            var nationalServices = schoolDemand == 0 && careDemand == 0 ? null : new ServiceIndicators(
                schoolDemand > 0 ? (double)admitted / schoolDemand : null, careDemand > 0 ? (double)treated / careDemand : null);
            var safety = SafetyViews.Summary(state.Safety, residents);
            countries.Add(new(state.Id, definition.Name, IslandEconomy.Issuer(currency.Id) ?? currency.Id, currency.UnitsPerDollar, referenceExchangeRate,
                currency.PolicyRate, definition.Flag, InstitutionViews.Regime(definition, government),
                isState ? government?.Government?.Form ?? institutions.Form : "Stateless administration",
                area, people, state.GovernmentSupport,
                laborForce > 0 ? employment / laborForce : 0,
                purchasingPower / residents, satisfaction / residents,
                realOutput * 12_000_000 / referenceExchangeRate / residents, realOutput, nominalOutput, foodStock,
                government?.HasState == false ? 0 : state.IncomeTaxRate,
                government?.HasState == false ? 0 : state.SalesRate(definition.SalesTaxRate) * (1 - (government?.ContractReform?.Progress ?? 0)),
                state.IncomeTaxCollected, state.SalesTaxCollected,
                state.BudgetBalance, state.Debt, state.GovernmentTerm,
                new EnergyView(industrialDemand > 0 ? suppliedIndustry / industrialDemand : 1,
                    energyStock, imports, exports,
                    householdDemand is { } demand ? new(demand, householdUse) : null,
                    selected ? scenario.EnergyOrigins.GetValueOrDefault(definition.Id) : null,
                    selected ? world.Power?.Countries.GetValueOrDefault(definition.Id) : null,
                    selected ? world.Power?.Prices : null,
                    selected ? world.Power?.Countries.SelectMany(pair => pair.Value.Purchases
                        .Where(f => f.Supplier == definition.Id).Select(f => new PowerSale(pair.Key, f))).ToArray() : null),
                regions, selected && isState ? state.Budget : null, nationalTourism,
                nationalServices,
                isState && government?.Government is { NewConstitution: true } replacement
                    ? replacement.Suspended || state.NextElection == DateOnly.MaxValue ? null :
                        new ElectionView("National Assembly", state.ElectionCycle?.TermYears ?? 4, state.NextElection, false,
                            state.ElectionCycle?.EarlyElectionCalledOn != null, false, false,
                            false, replacement.Charter?.Confidence ?? replacement.System == RegimeState.Parliamentary, null, null, false)
                    : isState && chamberReopening is null && definition.ElectionLaw is { } law && state.ElectionCycle is { } cycle && !(opens > world.Date)
                    ? new ElectionView(definition.Assembly?.Chamber ?? law.Chamber, cycle.TermYears,
                        state.NextElection == DateOnly.MaxValue ? null : state.NextElection,
                        law.IsObservedPoll(cycle.LastElection, state.NextElection), cycle.EarlyElectionCalledOn.HasValue, law.TermIsMaximum,
                        law.SharedSchedule?.TermIsEstimated == true, law.SharedSchedule?.RenewsInParts == true, law.FormsGovernment,
                        state.LegislativeWinner is { } winner ? PoliticalViews.Candidate(definition, winner) : null,
                        selected ? DisplayCandidates(definition, state, world.Date, false) : null,
                        cycle.RerunOrderedOn.HasValue)
                    : null,
                isState ? DescribeExecutive(definition, state, world.Date, selected) : null,
                isState && government?.Government is not ({ Suspended: true } or { NewConstitution: true }) &&
                    definition.ParliamentaryProfile is { } profile && state.ParliamentaryOffices is { } offices
                    ? DescribeParliamentary(definition, state, profile, offices)
                    : null, isState ? DescribeLeader(definition, state) : null, selected && isState &&
                    (government?.Government is not ({ Suspended: true } or { NewConstitution: true, PartyTerms: 0 }) ||
                     state.Assembly?.Constituent == true && government?.Government?.Authority is RegimeState.Collapse or RegimeState.Interim)
                    ? DescribeAssembly(definition, state, world.Date) : null,
                !selected || !isState ? null :
                government?.Government?.NewConstitution == true && definition.Assembly?.CanConstitute(state) != true ? null :
                chamberReopening is not null ? new(chamberReopening.ReplacementChamber, chamberReopening.ConvenesOn) :
                state.Assembly == null && opens is { } scheduled && scheduled > world.Date
                    ? new(definition.Assembly!.Chamber ?? definition.ElectionLaw?.Chamber ?? "Assembly", scheduled) : null,
                safety, selected ? SafetyViews.Detail(state.Safety, residents, definition.Name, world.Date, safety,
                    territoryId == definition.Id ? null : territoryId) : null,
                InstitutionViews.Scores(government?.Practice.Axes ?? institutions.Practice.Axes),
                selected ? InstitutionViews.Describe(definition, state, institutions, government, world.Date,
                    panel is null or "politics" ? world : null) : null, isState, usesMoney, residents,
                TechnologyProgress: frontier is not null && knowledge is not null ? new(
                    new(industry / residents, servicesInUse / residents),
                    knowledge.Knowledge, frontier, knowledge.LastResearchShare, null, null,
                    territoryId == definition.Id && panel is null or "economy" ? ResearchView.Describe(knowledge, world.Date) : null) : null,
                Migration: migration is not null && (hasMigration ||
                    migrationIn.Contains(state.Id) || migrationOut.Contains(state.Id))
                    ? MigrationTotals(migration.Month, migrationIn[state.Id].Sum(item => (long)item.Moved),
                        migrationOut[state.Id].Sum(item => (long)item.Moved), residents) with
                    { AdmissionLimit = migration.AdmissionLimits?.TryGetValue(state.Id, out var cap) == true ? cap : null } : null,
                Mandate: state.Mandate,
                Recreation: territoryId == definition.Id ? state.PublicAffairs?.Recreation : null,
                Ownership: territoryId == definition.Id ? OwnershipView.Describe(state) : null,
                Disasters: selected && world.Disasters != null
                    ? [.. world.Disasters.History.Where(h => h.Country == state.Id && (territoryId == state.Id || h.Region == territoryId))
                        .Reverse()] : null,
                CanSetPolicyRate: selected && usesMoney && isState && InterventionMarket.CanSetPolicyRate(scenario, world, definition.Id),
                HasAppropriation: territoryId == definition.Id && isState && usesMoney && state.PublicAccounts != null,
                PublicAccounts: territoryId == definition.Id && isState && usesMoney && panel is null or "economy" or "tax"
                    ? PublicAccountsView.Describe(state, definition, panel == "tax") : null,
                Banking: selected && usesMoney ? state.Banking : null,
                EconomyReport: selected && usesMoney && state.EconomyReport is { } settledReport
                    ? settledReport with { Merchandise = null, Links = panel is null or "economy" ? settledReport.Links : null } : null,
                Commodities: selected && usesMoney && panel is null or "economy" ? world.Commodities : null,
                DamageShare: damage > 0 ? damage / (capital + damage) : 0,
                SeparatePopulation: separate, Rural: selected ? state.Development?.Rural : null,
                Politics: selected && isState && panel is null or "politics" ? PoliticsFor(world, state, definition) : null,
                Progress: selected ? state.Progress : null, AgeBands: selected ? state.Development?.Ages.Bands : null,
                Succession: selected ? state.Politics?.Power.Contest : null,
                Blocs: selected ? RegionalAgreementViews.Summaries(world, state.Id) : null,
                AuthorityFacility: selected && usesMoney ? DescribeAuthorityFacility(definition, scenario, world, currency, currencies) : null,
                BankingEvidence: selected ? (scenario.Banking ?? []).FirstOrDefault(bank => bank.CountryId == definition.Id)?.Evidence
                    ?.Where(entry => entry.On <= world.Date && entry.Title is not
                        ("Scenario estimate" or "Bank capital and reserves" or "Nonperforming loans"))
                    .OrderBy(entry => entry.On).Select(entry => entry with
                    {
                        Detail = entry.Detail.Replace("the estimated SKK", "the SKK", StringComparison.Ordinal)
                    }).ToArray() : null,
                PublicProjects: selected ? regions.Where(region => territoryId == definition.Id || territoryId == region.Id)
                    .SelectMany(region => projects[region.Id].Select(item => new PublicProjectView(item.definition.Id, item.definition.Name,
                        region.Id, region.Name, item.definition.Kind, item.account.StartedOn, item.account.CompletedOn,
                        item.account.SpentMillionsUsd, item.account.LastSpendMillionsUsd,
                        item.account.CompletedOn is null ? null : item.definition.AddedCapacity))).ToArray() : null,
                PublicMaintenance: selected && maintenance is not null
                    ? regions.Where(region => territoryId == definition.Id || territoryId == region.Id)
                        .SelectMany(region => maintenance[region.Id].Select(account => new PublicMaintenanceView(
                            account.Kind switch
                            {
                                PublicCapacityKind.Education => $"{region.Name} schools",
                                PublicCapacityKind.Healthcare => $"{region.Name} healthcare",
                                _ => terminals?.GetValueOrDefault(account.TargetId)?.Name ?? account.TargetId,
                            }, account))).ToArray() : null));
        }

        if (territoryId is null && common != null) return common with { Countries = countries };
        var territories = atlas.Territories;
        var routes = common?.EnergyRoutes ?? scenario.EnergyLinks.Select((link, index) =>
        {
            var (from, to) = atlas.Endpoints("energy", link.FromRegionId, link.ToRegionId);
            return new EnergyRouteView(from, to, link.MonthlyUnits, world.EnergyFlows[index]);
        }).ToArray();
        var civicMarkers = common?.CivicMarkers ?? world.Countries.SelectMany(country => country.Safety?.Issues ?? [])
            .Where(issue => issue.Status != "Resolved" && !issue.Timeline.IsEmpty && territories.ContainsKey(issue.RegionId))
            .GroupBy(issue => issue.RegionId, StringComparer.Ordinal)
            .Select(group => group.OrderByDescending(issue => issue.Timeline[^1].Date).ThenBy(issue => issue.Id, StringComparer.Ordinal).First())
            .Select(issue => new CivicMarkerView(issue.Id, territories[issue.RegionId], issue.Timeline[^1].Kind, issue.Status)).ToArray();
        var battleMarkers = common?.BattleMarkers ?? world.Security?.Disputes.SelectMany(dispute => dispute.Battles.Select(battle => (Dispute: dispute, Battle: battle)))
            .Where(item => item.Battle is { ClosedOn: null, CeasefireUntil: null, Suspended: false })
            .GroupBy(item => item.Battle.RegionId, StringComparer.Ordinal)
            .Select(group =>
            {
                var openingOwner = ScenarioIndex.For(runner.Scenario).Owners.GetValueOrDefault(group.Key);
                var battles = group.OrderBy(item => item.Battle.IsStalemate).ThenBy(item => item.Battle.Id, StringComparer.Ordinal)
                    .Select(item => new BattleMarkerEntry(item.Battle.Id, item.Dispute.Name, item.Battle.Status,
                        ContactView.From(item.Battle, item.Dispute, world, openingOwner))).ToArray();
                return new BattleMarkerView(battles[0].Id, territories[group.Key], battles[0].Status, battles.Length, battles);
            }).ToArray() ?? [];
        var administration = common?.Administration ?? world.Security?.Administration ?? [];
        if (common != null)
        {
            if (detail is { Selected: >= 0 })
            {
                var i = detail.Selected;
                countries[i] = countries[i] with { Accounting = common.Countries[i].Accounting };
            }
        }
        else if (administration.Any(item => item.AccountingAuthority != item.RecognizedTerritory))
        {
            var labourShares = scenario.Countries.SelectMany(c => c.Regions.Select(r =>
                (r.Id, (r.Opening ?? c.Opening ?? OpeningStatistics.Default).LaborForceShare))).ToDictionary();
            var balances = countries.Index().ToDictionary(pair => pair.Item.Id, pair =>
            {
                var item = pair.Item;
                var workforce = workforceByCountry![pair.Index];
                return new AccountingTerritoryView(item.PresentPopulation, item.NominalOutput, item.FoodStock,
                    item.RealOutput / referenceRates[item.Currency], item.Employment * workforce, workforce,
                    item.Satisfaction * item.PresentPopulation);
            },
                StringComparer.Ordinal);
            var population = scenario.Countries.SelectMany(item => item.Regions).ToDictionary(item => item.Id, item => item.Population, StringComparer.Ordinal);
            var entries = world.Regions.ToDictionary(item => item.Id, StringComparer.Ordinal);
            var quotes = countries.ToDictionary(item => item.Id, item => item.UnitsPerDollar, StringComparer.Ordinal);
            var baseRates = countries.ToDictionary(c => c.Id, c => referenceRates[c.Currency]);
            var changed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in administration)
            {
                if (item.AccountingAuthority == item.RecognizedTerritory) continue;
                var region = entries[item.RegionId];
                var people = Math.Max(0, population[item.RegionId] + presence.GetValueOrDefault(item.RegionId));
                Adjust(item.RecognizedTerritory, -1);
                Adjust(item.AccountingAuthority, 1);
                void Adjust(string id, int sign)
                {
                    var balance = balances[id];
                    var rate = quotes[id] / quotes[item.RecognizedTerritory];
                    balances[id] = new(balance.Population + sign * people,
                        balance.NominalOutput + sign * region.NominalOutput * rate, balance.FoodStock + sign * region.FoodStock,
                        balance.RealOutputUsd + sign * region.RealOutput / baseRates[item.RecognizedTerritory],
                        balance.Employed + sign * region.Employment * (region.Accounts?.LaborForce ?? people * labourShares[region.Id]),
                        balance.Workforce + sign * (region.Accounts?.LaborForce ?? people * labourShares[region.Id]),
                        balance.SatisfactionTotal + sign * region.Satisfaction * people);
                    changed.Add(id);
                }
            }
            for (var index = 0; index < countries.Count; index++)
                if (changed.Contains(countries[index].Id)) countries[index] = countries[index] with { Accounting = balances[countries[index].Id] };
        }
        return new(run.RunId, run.BranchId, world.Date, world.Revision, false, run.Paused, run.Speed,
            (double)run.ClockRemainder / SimulationClock.Day, 0, countries,
            common?.Events ?? JournalViews.Recent(runner, scenario, world), routes, null,
            [], [], null, civicMarkers, common?.Impacts ?? RecentImpacts(world), battleMarkers, [], common?.Journeys ?? SecurityViews.Journeys(scenario, world, territories), administration,
            common?.Occupations ?? world.Security?.Occupations ?? [], common?.ContestedControl ?? world.Security?.ContestedControl ?? [],
            common?.OppositionRegions ?? (world.Security?.CivilConflicts ?? []).Where(c => c.AsOf <= world.Date && c.ResolvedOn == null)
                .SelectMany(c => c.Regions).Where(r => r.Opposition > 50).Select(r => r.RegionId).ToArray(),
            common?.NuclearReserves ?? (scenario.Security?.NuclearReserves ?? []).Select(item =>
                new NuclearReserveView(territories[item.RegionId], SecurityViews.AvailableReserve(item, world.Security))).ToArray(),
            (migration?.Flows ?? []).Where(item => item.FromRegionId == territoryId || item.ToRegionId == territoryId ||
                item.FromCountryId == territoryId || item.ToCountryId == territoryId)
                .Select(item => new MigrationRouteView(item.Id, territories[item.FromRegionId].Name, territories[item.ToRegionId].Name,
                    item.Requested, item.Moved, item.CauseId, item.FromRegionId, item.ToRegionId)).ToArray(),
            inspectedCountry is null ? null : SecurityViews.PopulationBalance(scenario, world, territoryId!, inspectedCountry),
            territoryId is null || inspectedCountry is null ? [] : SecurityViews.DisplacementFor(world.Security, territoryId,
                    territoryId == inspectedCountry.Id ? inspectedCountry.Regions.Select(item => item.Id).ToHashSet(StringComparer.Ordinal) : null)
                .Select(item => new DisplacementRouteView(item.OriginRegionId + "/" + item.HostRegionId,
                    territories[item.OriginRegionId].Name, territories[item.HostRegionId].Name, item.Away,
                    item.LastMonthDisplaced, item.LastMonthReturned, item.OriginRegionId, item.HostRegionId)).ToArray(),
            common?.Constitution ?? TerritorialViews.PublicOrder(world), world.Records,
            Strategic: common == null ? StrategicSituation.Read(world.Security, world.Date, scenario.Security) : common.Strategic,
            SettledMonth: currentMonth > scenario.Start ? currentMonth.AddMonths(-1) : null,
            FormerSovereignty: common?.FormerSovereignty ?? world.Security?.FormerSovereignty,
            RecognitionReviews: common == null ? TerritorialViews.RecognitionReviews(world) : common.RecognitionReviews,
            CurrencyUnits: common?.CurrencyUnits ?? world.Currencies.Select(c => (c.Id, Unit: CurrencyScale.On(c.Id, world.Date)))
                .Where(x => x.Unit != null).ToDictionary(x => x.Id, x => x.Unit!));
    }

    public static EventView DescribeEvent(Scenario scenario, WorldEvent item)
    {
        // Older saves retain the original migration and employment captions.
        if (item.Type == "estimated_migration" && item.Title == "Estimated cross-border arrivals settle")
            item = item with { Title = "Cross-border arrivals settle" };
        const string oldCapacity = "Modeled production capacity";
        var explanation = item.Type switch
        {
            "IndustryChange" => item.Explanation.Replace("Estimated jobs ", "Jobs ", StringComparison.Ordinal),
            "coalition_joined" => SecurityViews.CoalitionMandateText(item.Explanation),
            "defense_budget_approved" or "defense_budget_effective" => HistoricalViews.BudgetReason(item.Explanation),
            // National harvest events include a catalog citation after the loss
            // percentage, including in archived saves. Keep the event itself intact.
            "harvest_shortfall" when item.RegionId is null &&
                item.Explanation.StartsWith("The model applies a ", StringComparison.Ordinal) &&
                item.Explanation.IndexOf(". ", StringComparison.Ordinal) is var end && end >= 0 =>
                item.Explanation[..(end + 1)],
            "conflict_civilian_impacts" when item.Explanation.StartsWith(oldCapacity, StringComparison.Ordinal) =>
                "Production capacity" + item.Explanation[oldCapacity.Length..],
            _ => item.Explanation
        };
        return PoliticalViews.Event(item with { Explanation = explanation },
            item.ElectionWinner is null ? null : scenario.Countries.FirstOrDefault(country => country.Id == item.CountryId));
    }
}
