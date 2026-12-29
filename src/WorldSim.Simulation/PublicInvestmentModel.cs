using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class PublicInvestmentModel
{
    private const double MonthlyWear = 0.03;
    private const double MonthlyRepair = 0.04;
    private readonly PublicInvestmentDefinition _definition;
    private readonly bool _regionalTransport;
    private readonly int _seed;
    private readonly ImmutableArray<CountryDefinition> _countries;
    private readonly Project[][] _byCountry;
    private readonly IReadOnlyDictionary<string, CivilTerminal> _terminals;
    private readonly int[] _openingOwners;
    private readonly int[][] _openingRegions;
    private readonly int[] _regionCurrencies;
    private readonly int[] _countryCurrencies;
    private readonly (PublicMaintenanceDefinition Definition, int RegionIndex)[] _assets;
    private readonly Dictionary<string, RegionalServiceDefinition> _services;

    internal sealed record Project(PublicProjectDefinition Definition, int RegionIndex, int CurrencyIndex, string CountryId);

    public PublicInvestmentModel(Scenario scenario, PublicInvestmentDefinition definition, IReadOnlyDictionary<string, int> regions)
    {
        _definition = definition;
        _seed = scenario.EventSeed;
        _regionalTransport = scenario is { GlobalCalibration: true, Id: "world-2000" };
        _countries = scenario.Countries;
        _terminals = ScenarioIndex.For(scenario).Terminals;
        _services = (scenario.PublicServices?.Regions ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        _openingOwners = [.. scenario.Countries.SelectMany((country, index) => country.Regions.Select(_ => index))];
        var currencies = scenario.Currencies.Select((currency, index) => (currency.Id, index)).ToDictionary();
        _openingRegions = [.. scenario.Countries.Select(country => country.Regions.Select(region => regions[region.Id]).ToArray())];
        _countryCurrencies = [.. scenario.Countries.Select(country => currencies[country.CurrencyId])];
        _regionCurrencies = [.. _openingOwners.Select(owner => _countryCurrencies[owner])];
        _assets = [.. (definition.Maintenance ?? []).OrderBy(item => item.TargetId, StringComparer.Ordinal)
            .ThenBy(item => item.Kind).Select(item => (Definition: item, RegionId: TargetRegion(item.TargetId, item.Kind)))
            .Where(item => item.RegionId is not null && regions.ContainsKey(item.RegionId))
            .Select(item => (item.Definition, regions[item.RegionId!]))];
        var projects = definition.Projects.Select(item => (Definition: item, RegionId: TargetRegion(item.TargetId, item.Kind)))
            .Where(item => item.RegionId is not null && regions.ContainsKey(item.RegionId)).Select(item =>
        {
            var region = regions[item.RegionId!];
            return new Project(item.Definition, region, _regionCurrencies[region], scenario.Countries[_openingOwners[region]].Id);
        }).OrderBy(item => item.Definition.Id, StringComparer.Ordinal).ToLookup(item => _openingOwners[item.RegionIndex]);
        _byCountry = [.. scenario.Countries.Select((_, index) => projects[index].ToArray())];
    }

    public Month Plan(WorldState world, DateOnly month, int[][]? accountingRegions,
        IReadOnlyDictionary<string, DefenseReview?>? reviews = null)
    {
        var previous = (world.PublicProjects ?? []).ToDictionary(item => item.ProjectId, StringComparer.Ordinal);
        var terminalDemand = new Dictionary<(string Terminal, string Traffic), double>();
        foreach (var movement in world.CivilTransport?.Movements ?? [])
        {
            var requested = movement.Requested - movement.RecoveredEnergy;
            var origin = (movement.FromTerminalId, movement.Traffic);
            var destination = (movement.ToTerminalId, movement.Traffic);
            terminalDemand[origin] = terminalDemand.GetValueOrDefault(origin) + requested;
            terminalDemand[destination] = terminalDemand.GetValueOrDefault(destination) + requested;
        }
        var orders = new Dictionary<int, (Project Project, double Limit, int CurrencyIndex)>();
        var transport = new Dictionary<int, TransportConstruction>();
        var completed = new Dictionary<(string Target, PublicCapacityKind Kind), double>();
        var operating = new Dictionary<(string Target, PublicCapacityKind Kind), (double Capacity, double Funding)>();
        var operatingCosts = new Dictionary<int, double>();
        var maintenanceCosts = new Dictionary<int, double>();
        var previousMaintenance = (world.PublicMaintenance ?? []).ToDictionary(item => (item.TargetId, item.Kind));
        var maintenance = ImmutableArray.CreateBuilder<PublicMaintenanceAccount>(_assets.Length);
        var condition = new Dictionary<(string Target, PublicCapacityKind Kind), double>(_assets.Length);
        var owners = _openingOwners;
        if (accountingRegions is not null)
        {
            owners = new int[_openingOwners.Length];
            for (var country = 0; country < accountingRegions.Length; country++)
                foreach (var region in accountingRegions[country]) owners[region] = country;
        }

        for (var country = 0; country < _byCountry.Length; country++)
        {
            var government = world.Countries[country];
            var canSpend = government.Institutions?.HasState != false && government.Institutions?.UsesMoney != false;
            foreach (var project in _byCountry[country])
            {
                var definition = project.Definition;
                if (previous.GetValueOrDefault(definition.Id)?.CompletedOn is null) continue;
                var key = (definition.TargetId, definition.Kind);
                completed[key] = completed.GetValueOrDefault(key) + definition.AddedCapacity;
                if (!canSpend || owners[project.RegionIndex] != country) continue;
                var cost = definition.MonthlyOperatingCostMillionsUsd * world.Currencies[project.CurrencyIndex].UnitsPerDollar;
                var previousOperation = operating.GetValueOrDefault(key);
                operating[key] = (previousOperation.Capacity + definition.AddedCapacity, previousOperation.Funding + cost);
                operatingCosts[project.RegionIndex] = operatingCosts.GetValueOrDefault(project.RegionIndex) + cost;
            }
        }

        // Index only enacted priorities. A new cabinet inherits the budget
        // and can withdraw the promise, but cannot undo payments already made.
        Dictionary<string, (string Region, double Target)>? renewals = null;
        if (_regionalTransport && world.PlayerStates is { } players)
            foreach (var state in players.States)
            {
                if (state.Office?.NextCommitment == null) continue;
                foreach (var goal in state.Office.Goals)
                {
                    if (goal is not { Metric: "rail", Status: "open", Allocation.Region: { } area } ||
                        goal.Deadline < world.Date || world.Security?.ContestedControl?.Any(r => r.RegionId == area) == true ||
                        world.Security?.Occupations?.Any(r => r.RegionId == area) == true ||
                        world.Security?.Administration?.Any(r => r.RegionId == area && r.EffectiveOn <= world.Date &&
                            (r.Administrator != state.Id || r.Sovereign != state.Id)) == true) continue;
                    (renewals ??= new(StringComparer.Ordinal))[state.Id] = (area, goal.Target * 100);
                }
            }

        // Use persistent queues and throughput in the previous settled
        // ledger. An isolated closure does not justify a new terminal.
        var congestion = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var p in world.CivilTransport?.Maritime?.Ports ?? [])
        {
            if (p.CongestedMonths < 3 || p.Capacity <= 0 || !_terminals.TryGetValue(p.TerminalId, out var port) ||
                port.SmallLanding) continue;
            var strain = Math.Clamp((p.Handled + p.Waiting) / p.Capacity - .85, 0, 1);
            congestion[port.RegionId] = Math.Max(congestion.GetValueOrDefault(port.RegionId),
                strain * Math.Min(1, p.CongestedMonths / 6d));
        }
        var assetsByCountry = _assets.ToLookup(asset => owners[asset.RegionIndex]);
        for (var country = 0; country < _byCountry.Length; country++)
        {
            var government = world.Countries[country];
            if (_byCountry[country].Length == 0 && !assetsByCountry.Contains(country) && !_regionalTransport) continue;
            var rate = world.Currencies[_countryCurrencies[country]].UnitsPerDollar;
            var canSpend = government.Institutions?.HasState != false && government.Institutions?.UsesMoney != false;
            var budget = government.Budget;
            var axes = government.Institutions?.Practice.Axes ?? InstitutionProfiles.Opening(_countries[country]).Practice.Axes;
            var marketPreference = (PartyPlatform.ForGovernment(_countries[country], government, month)?.EconomicFreedom ?? axes.MarketCoordination) / 100;
            var servicePriority = 1.25 - 0.5 * marketPreference;
            var transportPriority = (0.75 + 0.5 * marketPreference) * (1 + .22 * government.Effect("Transport"));
            var governmentShare = _definition.RevenueShare * (1 - 0.5 * marketPreference);
            var remainingUsd = canSpend && budget is not null
                ? Math.Max(0, budget.Revenue - (budget.Pensions?.Payments ?? 0)) * governmentShare / rate : 0;
            // Grants expand the funding base, subject to the same legal
            // appropriation and execution limits as tax-financed purchases.
            if (canSpend && budget is { PaymentArrears: <= 0 })
                remainingUsd += (.18 * budget.CompactGrants + budget.CompactProjects) / rate;
            if (government.PublicAccounts is { } book)
            {
                var limit = book.Law.Current.Amount(BudgetChapter.Construction) + book.Law.Current.Amount(BudgetChapter.Maintenance);
                remainingUsd = Math.Min(remainingUsd, limit / (12 * rate)) * (1 - .8 * book.Delay(BudgetChapter.Construction));
            }
            if (government.PublicAccounts?.Law.Status == "Shutdown" ||
                government.Institutions?.Government?.Legislature?.Appropriations == "Shutdown") remainingUsd *= .55;
            else if (government.PublicAccounts?.Law.Status == "Provisional" ||
                government.Politics?.PartiesDetail?.Pact.Budget == "Provisional" ||
                government.Institutions?.Government?.Legislature?.Appropriations == "Continuing resolution") remainingUsd *= .8;
            remainingUsd *= 1 - (reviews?.GetValueOrDefault(government.Id)?.ProjectCut ?? 0);
            if (budget is { BorrowingLimit: not null, PaymentArrears: > 0 })
                remainingUsd = Math.Min(remainingUsd, Math.Max(0, budget.Balance + budget.Cash) / rate);
            foreach (var (asset, region) in assetsByCountry[country]
                .OrderByDescending(item => IsService(item.Definition.Kind) ? servicePriority : transportPriority))
            {
                var key = (asset.TargetId, asset.Kind);
                var previousCondition = previousMaintenance.GetValueOrDefault(key)?.Condition ?? 1;
                var required = asset.MonthlyCostMillionsUsd;
                var desired = required * (1 + Math.Min(1, (1 - previousCondition) / MonthlyRepair));
                var spending = canSpend && budget is null ? required : Math.Min(desired, remainingUsd);
                remainingUsd = Math.Max(0, remainingUsd - spending);
                var work = spending / required - 1;
                var availability = spending >= desired && previousCondition + MonthlyRepair >= 1 ? 1 :
                    Math.Clamp(previousCondition + work * (work < 0 ? MonthlyWear : MonthlyRepair), 0.5, 1);
                condition[key] = availability;
                maintenance.Add(new(asset.TargetId, asset.Kind, government.Id, month, availability, required, spending));
                if (spending > 0)
                    maintenanceCosts[region] = maintenanceCosts.GetValueOrDefault(region)
                        + spending * world.Currencies[_regionCurrencies[region]].UnitsPerDollar;
            }

            if (budget is null || remainingUsd <= 0) continue;
            var domesticRegions = (accountingRegions ?? _openingRegions)[country];
            var annualOutput = 12 * domesticRegions.Sum(index =>
                world.Regions[index].NominalOutput * rate / world.Currencies[_regionCurrencies[index]].UnitsPerDollar);
            var canStart = government.Assembly?.Caretaker != true && government.Debt <= annualOutput * _definition.DebtToAnnualOutputLimit;
            var works = !_regionalTransport ? null : TransportConstruction.Plan(world, domesticRegions, _regionCurrencies, month,
                remainingUsd * .25 * transportPriority, canStart, _seed,
                budget.CompactGrants > 0 ? government.PublicAccounts?.Compact?.Road : null,
                IslandEconomy.For(government.Id) != null, renewals?.GetValueOrDefault(government.Id), congestion,
                government.Development?.Stocks?.Pressure ?? 0);
            if (works != null)
            {
                transport.Add(works.Region, works);
                remainingUsd -= works.Limit / world.Currencies[works.Currency].UnitsPerDollar;
            }
            var candidates = _byCountry[country].Where(item => owners[item.RegionIndex] == country &&
                previous.GetValueOrDefault(item.Definition.Id)?.CompletedOn is null).ToArray();
            var project = candidates.FirstOrDefault(item => previous.ContainsKey(item.Definition.Id));
            if (project is null && canStart)
            {
                project = candidates.Select(item => (Project: item, Shortage: Shortage(world, item, completed, terminalDemand)))
                    .Where(item => item.Shortage >= 0.02)
                    .OrderByDescending(item => item.Shortage * (IsService(item.Project.Definition.Kind) ? servicePriority : transportPriority))
                    .Select(item => item.Project).FirstOrDefault();
            }
            if (project is null) continue;
            var definition = project.Definition;
            var unspent = definition.CostMillionsUsd - (previous.GetValueOrDefault(definition.Id)?.SpentMillionsUsd ?? 0);
            var limitUsd = Math.Min(remainingUsd,
                Math.Min(unspent, definition.CostMillionsUsd / definition.ConstructionMonths));
            if (limitUsd <= 0) continue;
            var supplier = domesticRegions.MaxBy(index => SuppliesAvailable(world, index));
            var currency = _regionCurrencies[supplier];
            orders.Add(supplier, (project, limitUsd * world.Currencies[currency].UnitsPerDollar, currency));
        }
        return new Month(previous, orders, transport, completed, operating, operatingCosts, maintenanceCosts, condition,
            _assets.Length > 0 ? maintenance.MoveToImmutable() : null);
    }

    private string? TargetRegion(string target, PublicCapacityKind kind) => kind switch
    {
        PublicCapacityKind.Education => _services.GetValueOrDefault(target)?.Education is not null ? target : null,
        PublicCapacityKind.Healthcare => _services.GetValueOrDefault(target)?.Healthcare is not null ? target : null,
        _ => _terminals.GetValueOrDefault(target)?.RegionId
    };

    private static bool IsService(PublicCapacityKind kind) => kind is PublicCapacityKind.Education or PublicCapacityKind.Healthcare;

    private double SuppliesAvailable(WorldState world, int index)
    {
        var accounts = world.Regions[index].Accounts;
        if (accounts is null) return 0;
        return (accounts.IndustryInventory * accounts.NextPrices.Industry + accounts.Production.Industry.GrossOutput * 0.1) /
            world.Currencies[_regionCurrencies[index]].UnitsPerDollar;
    }

    private double Shortage(WorldState world, Project project, Dictionary<(string, PublicCapacityKind), double> completed,
        Dictionary<(string Terminal, string Traffic), double> terminalDemand)
    {
        var definition = project.Definition;
        var services = world.Regions[project.RegionIndex].PublicServices;
        if (IsService(definition.Kind))
        {
            var settings = _services[definition.TargetId];
            var addition = completed.GetValueOrDefault((definition.TargetId, definition.Kind));
            if (definition.Kind == PublicCapacityKind.Education)
                return services?.Education is { Capacity.Demand: > 0 } school
                    ? StructuralShortage(school.Capacity, school.UnmetDemand, settings.Education!.PhysicalUnits + addition) : 0;
            return services?.Healthcare is { Capacity.Demand: > 0 } hospital
                ? StructuralShortage(hospital.Capacity, hospital.UnmetDemand, settings.Healthcare!.PhysicalUnits + addition) : 0;
        }
        var terminal = _terminals[definition.TargetId];
        var traffic = definition.Kind.ToString().ToLowerInvariant();
        var demand = terminalDemand.GetValueOrDefault((terminal.Id, traffic));
        var capacity = terminal.CapacityFor(definition.Kind) + completed.GetValueOrDefault((terminal.Id, definition.Kind));
        return demand > capacity ? (demand - capacity) / demand : 0;
    }

    private static double StructuralShortage(ServiceCapacity capacity, long unmet, double repairedPhysicalUnits)
    {
        var repairedUsable = Math.Min(repairedPhysicalUnits, Math.Min(capacity.FundedUnits, capacity.StaffedUnits));
        return Math.Max(0, unmet - Math.Max(0, repairedUsable - capacity.UsableUnits)) / capacity.Demand;
    }

    internal sealed class Month(
        Dictionary<string, PublicProjectAccount> previous,
        Dictionary<int, (Project Project, double Limit, int CurrencyIndex)> orders,
        Dictionary<int, TransportConstruction> transport,
        Dictionary<(string, PublicCapacityKind), double> completed,
        Dictionary<(string, PublicCapacityKind), (double Capacity, double Funding)> operating,
        Dictionary<int, double> operatingCosts, Dictionary<int, double> maintenanceCosts,
        Dictionary<(string Target, PublicCapacityKind Kind), double> condition,
        ImmutableArray<PublicMaintenanceAccount>? maintenance)
    {
        public ImmutableArray<PublicMaintenanceAccount>? Maintenance => maintenance;
        public double SpendingLimit(int region) => orders.GetValueOrDefault(region).Limit + (transport.GetValueOrDefault(region)?.Limit ?? 0);
        public double OperatingCost(int region) => operatingCosts.GetValueOrDefault(region);
        public double MaintenanceCost(int region) => maintenanceCosts.GetValueOrDefault(region);
        public double AddedCapacity(string target, PublicCapacityKind kind) => completed.GetValueOrDefault((target, kind));
        public double Condition(string target, PublicCapacityKind kind) => condition.GetValueOrDefault((target, kind), 1);
        public (double Capacity, double Funding) OperatingService(string region, PublicCapacityKind kind) =>
            operating.GetValueOrDefault((region, kind));

        public ImmutableArray<PublicProjectAccount> Close(WorldState world, RegionState[] settled, DateOnly date,
            ImmutableArray<WorldEvent>.Builder events)
        {
            var accounts = previous.Values.ToDictionary(item => item.ProjectId, item => item with { LastSpendMillionsUsd = 0 }, StringComparer.Ordinal);
            // The supplier can run out of construction inputs. Split its actual invoice pro rata.
            double Payment(int index, double limit, int currency) =>
                ((settled[index].Accounts?.Expenditure.PublicInvestment ?? 0) -
                    (settled[index].Accounts?.CapitalRenewal ?? 0)) * (limit / SpendingLimit(index)) /
                world.Currencies[currency].UnitsPerDollar;

            foreach (var (index, work) in transport)
            {
                var local = settled[index];
                var paid = Payment(index, work.Limit, work.Currency);
                var network = work.Settle(local.Transport!, paid, date);
                settled[index] = local with { Transport = network };
            }
            foreach (var (index, order) in orders)
            {
                var amount = Payment(index, order.Limit, order.CurrencyIndex);
                if (amount <= 0) continue;
                var project = order.Project.Definition;
                var prior = accounts.GetValueOrDefault(project.Id);
                var spent = (prior?.SpentMillionsUsd ?? 0) + amount;
                var complete = project.CostMillionsUsd - spent <= 1e-8 * project.CostMillionsUsd;
                if (prior is null) Publish("public_construction_started", "Public construction begins",
                    $"The government purchased the first construction inputs for {project.Name}.");
                if (complete) Publish("public_construction_completed", "Public capacity enters service",
                    FormattableString.Invariant($"{project.Name} added {project.AddedCapacity:G} units of capacity."));
                accounts[project.Id] = new(project.Id, prior?.StartedOn ?? date, spent, amount, complete ? date : null);

                void Publish(string type, string title, string description) => events.Add(new(
                    FormattableString.Invariant($"{date:yyyy-MM-dd}/{type}/{project.Id}"), type, date, order.Project.CountryId,
                    settled[order.Project.RegionIndex].Id, title, description, null));
            }
            return [.. accounts.Values];
        }
    }
}
