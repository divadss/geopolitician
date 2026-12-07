using Microsoft.AspNetCore.SignalR;
using WorldSim.Application;
using WorldSim.Core;

namespace WorldSim.Server;

internal sealed class Worlds(IEnumerable<WorldRunner> runners)
{
    private readonly Dictionary<string, WorldRunner> _runners = runners.ToDictionary(r => r.Scenario.Id, StringComparer.Ordinal);

    public IEnumerable<WorldRunner> All => _runners.Values;
    public WorldRunner? Find(string id) => _runners.GetValueOrDefault(id);
}

internal sealed class WorldHub : Hub;

internal sealed class SimulationWorker(Worlds worlds, IHubContext<WorldHub> hub, ILogger<SimulationWorker> logger)
    : BackgroundService
{
    private static readonly Action<ILogger, string, Exception?> TickFailed =
        LoggerMessage.Define<string>(LogLevel.Error, new EventId(1, "TickFailed"), "Could not advance scenario {ScenarioId}");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(100));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                foreach (var runner in worlds.All)
                {
                    bool advanced;
                    try
                    {
                        advanced = runner.Tick();
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        TickFailed(logger, runner.Scenario.Id, exception);
                        continue;
                    }
                    if (advanced)
                    {
                        await hub.Clients.All.SendAsync("updated", runner.Scenario.Id, stoppingToken);
                    }
                }
            }
        }
        finally
        {
            foreach (var runner in worlds.All)
            {
                runner.Flush();
            }
        }
    }
}

internal sealed record RegionView(string Id, string Name, long Population, double AreaKm2, double Longitude,
    double Latitude, double Employment, double PurchasingPower, double Satisfaction, double GdpPerCapita,
    double EnergyCoverage, double EnergyStock, double EnergyImports, double EnergyExports, double RealOutput,
    double NominalOutput, double FoodStock, double Technology, double EducationCoverage, double HealthCoverage,
    double TourismOutput, string? CauseId, MonthlyAccounts? Accounts, TourismIndicators? Tourism,
    RegionalPublicServices? PublicServices, ServiceIndicators? Services);

internal sealed record CountryView(string Id, string Name, string Currency, double PolicyRate, string Flag, string Regime,
    double AreaKm2, long Population, double GovernmentSupport, double Employment, double PurchasingPower,
    double Satisfaction, double GdpPerCapita, double IncomeTaxRate, double SalesTaxRate, double IncomeTaxCollected,
    double SalesTaxCollected, double BudgetBalance, double Debt, int GovernmentTerm, EnergyView Energy,
    IReadOnlyList<RegionView> Regions, BudgetAccounts? Budget, TourismIndicators? Tourism, ServiceIndicators? Services,
    ElectionView? Election, ExecutiveView? Executive, ParliamentaryView? Parliamentary, OfficeView? Leader);

internal sealed record ElectionView(string Chamber, int TermYears, DateOnly? NextElection, bool RecordedPollingDate,
    bool TermIsMaximum, bool TermIsEstimated, bool RenewsInParts, bool FormsGovernment, CandidateView? Winner,
    IReadOnlyList<CandidateView>? Candidates);
internal sealed record CandidateView(string? Name, string Party)
{
    public static CandidateView From(ElectionCandidate candidate) => new(candidate.Name, candidate.Party);
}
internal sealed record ParliamentaryView(OfficeView HeadOfGovernment, OfficeView HeadOfState, IReadOnlyList<string> GoverningParties);
internal sealed record OfficeView(string Title, string? Holder, DateOnly InOfficeSince, int? TermYears = null);
internal sealed record ExecutiveView(string Office, string? Incumbent, DateOnly TermStarted, int TermYears,
    DateOnly? NextElection, bool RecordedPollingDate, DateOnly? Inauguration, string? Party, CandidateView? PresidentElect,
    IReadOnlyList<CandidateView>? Candidates, int? NextTermYears, int? MaximumTerms, bool LifetimeLimit);
internal sealed record EnergyView(double Coverage, double Stock, double Imports, double Exports);

internal sealed record TourismIndicators(long BedNights, long AvailableBedNights, double ForeignReceiptsUsd,
    double VisitorValueAdded, double GrossValueAdded);
internal sealed record ServiceIndicators(double? EducationCoverage, double? HealthcareCoverage);

internal sealed record RouteEndpoint(string Id, string Name, double Longitude, double Latitude);
internal sealed record EnergyRouteView(RouteEndpoint From, RouteEndpoint To, double Contracted, double Delivered);
internal sealed record FoodRouteView(RouteEndpoint From, RouteEndpoint To, double Capacity, double Delivered);
internal sealed record FoodMarketView(double UnitPriceUsd, IReadOnlyList<FoodRouteView> Routes);
internal sealed record PassengerRouteView(RouteEndpoint From, RouteEndpoint To, VisitorFlow Flow);
internal sealed record HealthcareRouteView(RouteEndpoint Residence, RouteEndpoint Provider, int Capacity, int TravelMinutes, long Treated);
internal sealed record CivilTerminalView(CivilTerminal Terminal, TerminalActivity? Activity);
internal sealed record CivilTransportView(IReadOnlyList<CivilTerminalView> Terminals, IReadOnlyList<TerminalMovement> Movements);

internal sealed record WorldView(
    Guid RunId, Guid BranchId, DateOnly Date, long Revision, bool Historical, bool Paused, int Speed,
    double DayProgress, double AchievedSpeed, IReadOnlyList<CountryView> Countries, IReadOnlyList<WorldEvent> Events,
    IReadOnlyList<EnergyRouteView> EnergyRoutes, FoodMarketView? FoodMarket, IReadOnlyList<PassengerRouteView> PassengerRoutes,
    IReadOnlyList<HealthcareRouteView> HealthcareRoutes, CivilTransportView? CivilTransport);

internal static class WorldViews
{
    private static OfficeView? DescribeLeader(CountryDefinition definition, CountryState state)
    {
        if (definition.Leadership is not { } leadership ||
            (!leadership.SeparateOffice && (state.ExecutiveCycle is not null || state.ParliamentaryOffices is not null)))
        {
            return null;
        }

        var opening = leadership.Opening;
        return new(opening.Title, state.NationalOffice?.Name ?? opening.Holder, state.NationalOffice?.InOfficeSince ?? opening.InOfficeSince);
    }

    private static ExecutiveView? DescribeExecutive(CountryDefinition definition, CountryState state, DateOnly date, bool selected)
    {
        if (definition.ExecutiveElectionLaw is not { } law || state.ExecutiveCycle is not { } cycle) return null;

        var termYears = cycle.CurrentTermYears ?? law.TermYears;
        var pending = cycle.PendingTransition;
        var rules = law.RulesFor(date, cycle.NextElection);
        var nextTermYears = pending?.TermYears ?? rules.TermYears;
        return new(law.Office, cycle.Officeholder.Name, cycle.Officeholder.TermStarted, termYears,
            cycle.NextElection == DateOnly.MaxValue ? null : cycle.NextElection, cycle.NextElection == law.FirstElection,
            pending?.Inauguration, cycle.Officeholder.Party,
            pending?.Winner is { } winner ? CandidateView.From(winner) : null,
            selected && pending is null
                ? DisplayCandidates(definition.CompetitiveElections?.Presidency, cycle.NextElection,
                    candidate => rules.CanStand(cycle, candidate.Name)) : null,
            nextTermYears == termYears ? null : nextTermYears,
            rules.MaximumTerms == int.MaxValue ? null : rules.MaximumTerms, rules.LifetimeLimit);
    }

    private static CandidateView[]? DisplayCandidates(ElectionRoster? roster, DateOnly date, Predicate<ElectionCandidate>? eligible = null)
    {
        if (date == DateOnly.MaxValue || roster is null || roster.Candidates(date.Year) is not { Length: > 0 } candidates) return null;
        return eligible is null ? Array.ConvertAll(candidates, CandidateView.From) :
            [.. candidates.Where(candidate => eligible(candidate)).Select(CandidateView.From)];
    }

    public static WorldView Create(WorldRunner runner, RunState run, bool historical, double achieved,
        string? territoryId, bool regionalMetrics)
    {
        var world = run.World;
        var scenario = runner.Scenario;
        var foreignReceipts = world.Tourism?.Flows.Where(flow => flow.CrossBorder)
            .GroupBy(flow => flow.ToRegionId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Sum(flow => flow.SpendingUsd), StringComparer.Ordinal);
        var currencies = world.Currencies.ToDictionary(currency => currency.Id, StringComparer.Ordinal);
        var referenceRates = scenario.Currencies.ToDictionary(currency => currency.Id, currency => currency.UnitsPerDollar, StringComparer.Ordinal);
        var stateIndex = 0;
        var countries = new List<CountryView>(scenario.Countries.Length);
        for (var index = 0; index < scenario.Countries.Length; index++)
        {
            var definition = scenario.Countries[index];
            var state = world.Countries[index];
            var currency = currencies[definition.CurrencyId];
            var referenceExchangeRate = referenceRates[definition.CurrencyId];
            var selected = territoryId is not null && (definition.Id == territoryId || definition.Regions.Any(region => region.Id == territoryId));
            var industrialDemand = definition.Regions.Sum(region => region.IndustrialEnergy);
            double suppliedIndustry = 0, employment = 0, laborForce = 0;
            var opening = definition.Opening ?? OpeningStatistics.Default;
            var regions = new List<RegionView>(definition.Regions.Length);
            foreach (var region in definition.Regions)
            {
                var value = world.Regions[stateIndex++];
                var regionalLaborForce = region.Population * (region.Opening ?? opening).LaborForceShare;
                laborForce += regionalLaborForce;
                employment += regionalLaborForce * value.Employment;
                suppliedIndustry += value.EnergyCoverage * region.IndustrialEnergy;
                var tourism = value.Accounts?.Tourism is { } visitors
                    ? new TourismIndicators(visitors.BedNights, visitors.AvailableBedNights,
                        foreignReceipts?.GetValueOrDefault(value.Id) ?? 0, visitors.VisitorValueAdded,
                        value.NominalOutput - value.Accounts.Production.ProductTaxes)
                    : null;
                regions.Add(new(region.Id, region.Name, region.Population, region.AreaKm2, region.Longitude, region.Latitude,
                    value.Employment, value.PurchasingPower, value.Satisfaction,
                    value.RealOutput * 12_000_000 / referenceExchangeRate / region.Population,
                    value.EnergyCoverage, value.EnergyStock, value.EnergyImports, value.EnergyExports,
                    value.RealOutput, value.NominalOutput, value.FoodStock, value.Technology,
                    value.EducationCoverage, value.HealthCoverage, value.TourismOutput, value.CauseId, region.Id == territoryId || world.Tourism is not null ? value.Accounts : null, tourism,
                    value.PublicServices, value.PublicServices is { } services
                        ? new ServiceIndicators(services.Education?.Coverage, services.Healthcare?.Coverage) : null));
            }

            var people = regions.Sum(region => region.Population);
            var report = regions.Where(region => region.Tourism is not null).Select(region => region.Tourism!).ToArray();
            var nationalTourism = report.Length == 0 ? null : new TourismIndicators(report.Sum(item => item.BedNights),
                report.Sum(item => item.AvailableBedNights), report.Sum(item => item.ForeignReceiptsUsd),
                report.Sum(item => item.VisitorValueAdded), regions.Sum(region => region.NominalOutput -
                    (region.Accounts?.Production.ProductTaxes ?? 0)));
            var schoolDemand = regions.Sum(region => (long)(region.PublicServices?.Education?.Capacity.Demand ?? 0));
            var careDemand = regions.Sum(region => (long)(region.PublicServices?.Healthcare?.Capacity.Demand ?? 0));
            var nationalServices = schoolDemand == 0 && careDemand == 0 ? null : new ServiceIndicators(
                schoolDemand > 0 ? (double)regions.Sum(region => region.PublicServices?.Education?.Admitted ?? 0) / schoolDemand : null,
                careDemand > 0 ? (double)regions.Sum(region => region.PublicServices?.Healthcare?.ResidentTreatments ?? 0) / careDemand : null);
            countries.Add(new(state.Id, definition.Name, currency.Id, currency.PolicyRate, definition.Flag, definition.Regime,
                regions.Sum(r => r.AreaKm2), people, state.GovernmentSupport,
                employment / laborForce,
                regions.Sum(r => r.PurchasingPower * r.Population) / people,
                regions.Sum(r => r.Satisfaction * r.Population) / people,
                regions.Sum(r => r.GdpPerCapita * r.Population) / people,
                state.IncomeTaxRate, definition.SalesTaxRate, state.IncomeTaxCollected, state.SalesTaxCollected,
                state.BudgetBalance, state.Debt, state.GovernmentTerm,
                new EnergyView(industrialDemand > 0 ? suppliedIndustry / industrialDemand : 1,
                    regions.Sum(region => region.EnergyStock), regions.Sum(region => region.EnergyImports),
                    regions.Sum(region => region.EnergyExports)),
                regionalMetrics || selected ? regions : [], selected ? state.Budget : null, nationalTourism,
                nationalServices,
                definition.ElectionLaw is { } law && state.ElectionCycle is { } cycle
                    ? new ElectionView(law.Chamber, cycle.TermYears,
                        state.NextElection == DateOnly.MaxValue ? null : state.NextElection,
                        law.HasObservedFirstPoll && state.NextElection == law.FirstElection, law.TermIsMaximum,
                        law.SharedSchedule?.TermIsEstimated == true, law.SharedSchedule?.RenewsInParts == true, law.FormsGovernment,
                        state.LegislativeWinner is { } winner ? CandidateView.From(winner) : null,
                        selected ? DisplayCandidates(definition.CompetitiveElections?.Legislature, state.NextElection) : null)
                    : null,
                DescribeExecutive(definition, state, world.Date, selected),
                definition.ParliamentaryProfile is { } profile && state.ParliamentaryOffices is { } offices
                    ? new ParliamentaryView(new(profile.HeadOfGovernment.Title,
                        offices.HeadOfGovernment.Name, offices.HeadOfGovernment.InOfficeSince),
                        new(profile.HeadOfState.Title, offices.HeadOfState.Name, offices.HeadOfState.InOfficeSince, profile.HeadOfStateTermYears),
                        offices.HeadOfGovernment.Name == profile.HeadOfGovernment.Holder ? profile.OpeningGoverningParties :
                            state.LegislativeWinner is { } cabinet ? [cabinet.Party] : [])
                    : null, DescribeLeader(definition, state)));
        }

        var territories = scenario.Countries.SelectMany(country => country.Regions).ToDictionary(region => region.Id,
            region => new RouteEndpoint(region.Id, region.Name, region.Longitude, region.Latitude), StringComparer.Ordinal);
        var terminals = scenario.CivilTransport?.Terminals.ToDictionary(terminal => terminal.Id, StringComparer.Ordinal);
        var terminalRoutes = scenario.CivilTransport?.Connections.ToDictionary(connection =>
                (connection.Traffic, terminals![connection.FromTerminalId].RegionId, terminals[connection.ToTerminalId].RegionId),
            connection => (From: terminals![connection.FromTerminalId], To: terminals[connection.ToTerminalId]));
        var routes = scenario.EnergyLinks.Select((link, index) =>
        {
            var (from, to) = Endpoints("energy", link.FromRegionId, link.ToRegionId);
            return new EnergyRouteView(from, to, link.MonthlyUnits, world.EnergyFlows[index]);
        }).ToArray();
        var foodMarket = world.FoodMarket is { } market
            ? new FoodMarketView(market.UnitPriceUsd, market.Flows.Select(flow => new FoodRouteView(
                territories[flow.FromRegionId], territories[flow.ToRegionId], flow.Capacity, flow.Delivered)).ToArray())
            : null;
        var passengerRoutes = world.Tourism?.Flows.Select(flow =>
        {
            var (from, to) = Endpoints("passengers", flow.FromRegionId, flow.ToRegionId);
            return new PassengerRouteView(from, to, flow);
        }).ToArray() ?? [];
        var healthcareRoutes = world.PublicServices?.Referrals.Select(referral => new HealthcareRouteView(
            territories[referral.ResidenceRegionId], territories[referral.ProviderRegionId], referral.Capacity,
            referral.TravelMinutes, referral.Treated)).ToArray() ?? [];
        var activity = world.CivilTransport?.Terminals.ToDictionary(terminal => terminal.TerminalId, StringComparer.Ordinal);
        var civilTransport = scenario.CivilTransport is { } definitions
            ? new CivilTransportView([.. definitions.Terminals.Select(terminal => new CivilTerminalView(terminal,
                activity?.GetValueOrDefault(terminal.Id)))], world.CivilTransport?.Movements ?? [])
            : null;
        return new(run.RunId, run.BranchId, world.Date, world.Revision, historical, run.Paused, run.Speed,
            (double)run.ClockRemainder / SimulationClock.Day, achieved, countries, runner.Events(world.Date), routes, foodMarket,
            passengerRoutes, healthcareRoutes, civilTransport);

        (RouteEndpoint From, RouteEndpoint To) Endpoints(string traffic, string source, string destination)
        {
            var origin = territories[source];
            var arrival = territories[destination];
            if (terminalRoutes?.TryGetValue((traffic, source, destination), out var terminalsForRoute) == true)
            {
                origin = origin with { Longitude = terminalsForRoute.From.Longitude, Latitude = terminalsForRoute.From.Latitude };
                arrival = arrival with { Longitude = terminalsForRoute.To.Longitude, Latitude = terminalsForRoute.To.Latitude };
            }
            return (origin, arrival);
        }
    }
}
