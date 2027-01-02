using System.Collections.Immutable;
using System.Globalization;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class MigrationMarket(Scenario scenario, MigrationDefinition definition, IReadOnlyDictionary<string, int> indexes)
{
    private readonly Dictionary<string, double> latitudes = scenario.Countries.SelectMany(c => c.Regions)
        .ToDictionary(r => r.Id, r => r.Latitude);

    private readonly Dictionary<string, double> isolation = scenario.Countries.SelectMany(c => c.Regions)
        .ToDictionary(r => r.Id, RegionalBalance.Isolation);

    private readonly Dictionary<string, long> openingPopulation = scenario.Countries.ToDictionary(c => c.Id,
        c => c.Regions.Sum(r => r.Population));

    private readonly record struct MigrationPressure(double Net, double Sharing, bool Observed, int? Forecast);

    // In labour-importing oil economies, recruitment beyond the observed
    // series responds to actual job openings. A permit is still subject to
    // the same entry rules, available housing and willing workers abroad.
    internal static int ContractDemand(int forecast, ExporterProfile profile, long population,
        double employment, double vacancies, double energy, double stress, double hiringRounds = 1)
    {
        if (forecast < 0 || profile.ContractShare <= .30 || population <= 0) return forecast;
        var hiring = Math.Clamp((employment - .89) / .07, 0, 1);
        var capacity = Math.Clamp((energy - .55) / .4, 0, 1) * Math.Clamp(1 - stress, 0, 1);
        var recruitment = population * profile.ContractShare * hiring * Math.Min(.10, hiringRounds * Math.Clamp(vacancies, 0, .05));
        return (int)Math.Round(Math.Min(int.MaxValue, Math.Max(forecast, recruitment) * capacity));
    }

    internal static long AdmissionLimit(long residents, double annualNetShare, double employment, double openness, double damage,
        double entry = 0, bool observed = false)
    {
        // Published net flows already include visa restrictions. Apply the full
        // barrier to discretionary turnover and estimates, not to that balance again.
        var discretionary = Math.Pow(1 - entry, 2);
        var normal = (.00045 + .000009 * openness) * discretionary +
            Math.Max(0, annualNetShare) / 10 * (observed ? ObservedAccess(entry) : discretionary);
        var capacity = Math.Clamp(1 - 2 * Math.Max(0, .9 - employment) - damage, .25, 1);
        return (long)Math.Ceiling(residents * normal * capacity);
    }

    // Phase out pooled arrivals and departures as the border closes. At .90
    // only explicit bilateral corridors are eligible, as for estimated flows.
    private static double ObservedAccess(double restriction) => Math.Clamp((.9 - restriction) / .2, 0, 1);

    private static bool HasObservation(CountryDefinition country, int year) =>
        country.Historical?.Any(row => row.Year == year && row.NetMigration.HasValue) == true;

    private readonly Dictionary<string, long> _opening = scenario.Countries.SelectMany(item => item.Regions)
        .ToDictionary(item => item.Id, item => item.Population, StringComparer.Ordinal);
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly Dictionary<string, (double X, double Y, double Z)> _countryLocations = scenario.Countries
        .ToDictionary(country => country.Id, country => Location(country.Regions.MaxBy(region => region.Population)!), StringComparer.Ordinal);
    private readonly MigrationRegion[] _regions = definition.Regions.Where(item => indexes.ContainsKey(item.RegionId)).ToArray();
    private readonly MigrationRoute[] _routes = definition.Routes
        .Where(item => indexes.ContainsKey(item.FromRegionId) && indexes.ContainsKey(item.ToRegionId))
        .OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();

    internal static bool ReturnPriority(string host) => host is "ISR" or "DEU" or "GRC" or "ARM" or "IRL";

    public MigrationState Close(WorldState world, SecurityState? security, DateOnly month, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, double migrationScale = 1)
    {
        var change = DisplacementLedger.PresenceChanges(security, world.Migration);
        var guests = (security?.Displacement ?? []).ToLookup(item => item.HostRegionId);
        var residents = _regions.ToDictionary(item => item.RegionId,
            item => Math.Max(0, _opening[item.RegionId] + change.GetValueOrDefault(item.RegionId)), StringComparer.Ordinal);
        var ownership = (world.Security?.Administration ?? []).ToDictionary(item => item.RegionId,
            item => item.Sovereign ?? item.RecognizedTerritory, StringComparer.Ordinal);
        // Only inferred limits adapt to this year's migration pressure. Explicit
        // housing, transport and admission limits remain binding.
        var states = world.Countries.ToDictionary(c => c.Id);
        var pressure = scenario.Countries.ToDictionary(c => c.Id, c =>
        {
            var population = Math.Max(1d, openingPopulation[c.Id]);
            var state = states.GetValueOrDefault(c.Id);
            var observed = HasObservation(c, month.Year);
            var forecast = NetTarget(c, month.Year);
            if (scenario.GlobalCalibration && !observed && forecast is { } projected &&
                ExporterProfile.For(c.Id) is { ContractShare: > .30 } exporter &&
                state?.EconomyReport is { Labour.Workforce: > 0 } report &&
                state.Development?.Observation is { } economy)
                forecast = ContractDemand(projected, exporter, economy.Population, economy.Employment,
                    report.Labour.Vacancies / report.Labour.Workforce, economy.EnergyCoverage, report.Funding?.Stress ?? 0,
                    // A vacancy count is a snapshot. Repeated contract intakes
                    // taper as the host population grows relative to opening.
                    1 + 3 * exporter.ContractShare * Math.Clamp(2 - economy.Population / population, 0, 1) *
                        Math.Clamp(1.3 - report.Housing.RentBurden, 0, 1));
            var net = (forecast ?? 0) * migrationScale / population -
                .003 * (state?.EconomyReport?.Links?.LivingPressure ?? 0) -
                .0216 * (state?.EconomyReport?.Petroleum?.DeparturePressure ?? 0);
            // Hosts do not evict prior arrivals when inflows subside. Phase
            // out temporary sharing over three years as housing catches up.
            var sharing = Math.Max(0, net - .01);
            foreach (var row in c.Historical ?? [])
            {
                var age = month.Year - row.Year;
                if (age is >= 1 and <= 3 && row.NetMigration is > 0)
                    sharing = Math.Max(sharing, (row.NetMigration.Value / population - .01) * (1 - age / 4d));
            }
            return new MigrationPressure(net, Math.Min(.05, sharing), observed, forecast);
        });
        var available = _regions.ToDictionary(item => item.RegionId, item =>
        {
            var eligible = Math.Max(0, residents[item.RegionId] - guests[item.RegionId].Sum(guest => (long)guest.Away));
            var share = item.EstimatedCapacity
                ? Math.Clamp(.00025 - pressure.GetValueOrDefault(Owner(item.RegionId)).Net / 12, .00055, .004)
                : item.MonthlyDepartureShare;
            if (item.EstimatedCapacity && scenario.GlobalCalibration && RegionalProfile.LargeMarket(Owner(item.RegionId)))
                share = Math.Max(share, .00165);
            if (item.EstimatedCapacity)
                share += .022 * Nutrition.Risk(world.Regions[indexes[item.RegionId]]);
            share += .09 * (world.Regions[indexes[item.RegionId]].Hazard?.Homeless ?? 0) / Math.Max(1, eligible);
            return Math.Min(Math.Max(0, eligible - 1), (long)Math.Floor(eligible * share));
        }, StringComparer.Ordinal);
        var elapsed = Math.Clamp((month.Year - scenario.Start.Year) * 12 + month.Month - scenario.Start.Month, 0, 360) / 12d;
        var housing = _regions.ToDictionary(item => item.RegionId, item =>
        {
            var region = world.Regions[indexes[item.RegionId]];
            var capacity = region.Housing?.Homes * (region.District?.HouseholdSize ?? 2.55) *
                (1 - (region.District?.Damage ?? 0)) ?? item.HousingCapacity * Math.Pow(1 + item.AnnualHousingGrowth, elapsed);
            // A large return wave can temporarily share existing dwellings.
            // No homes are created here. Actual occupancy still drives rents.
            var sharing = item.EstimatedCapacity
                ? pressure.GetValueOrDefault(Owner(item.RegionId)).Sharing : 0;
            return Math.Max(0, (long)Math.Min(long.MaxValue / 2d, capacity * (1 + sharing)) - residents[item.RegionId]);
        }, StringComparer.Ordinal);
        var controls = world.Countries.Where(c => c.CivicAccess != null).ToDictionary(c => c.Id, c => c.CivicAccess!);
        var admission = (definition.EntryRules ?? []).Where(item => item.From <= month && (item.Until is null || item.Until > month))
            .ToDictionary(item => item.CountryId, item => (long)item.MonthlyAdmissions, StringComparer.Ordinal);
        if (scenario.GlobalCalibration)
        {
            foreach (var country in world.Countries)
            {
                if (admission.ContainsKey(country.Id)) continue;
                var observation = country.Development?.Observation;
                var people = observation?.Population ?? openingPopulation[country.Id];
                var limit = AdmissionLimit(people, pressure[country.Id].Net, observation?.Employment ?? .93,
                    Math.Clamp((country.Institutions?.Practice.Axes.InternationalOpenness ?? 50) + 22 * country.Effect("Migration"), 0, 100),
                    country.Progress?.Damage ?? 0, country.CivicAccess?.Entry ?? 0, pressure[country.Id].Observed);
                if (country.Institutions?.HasState != false) admission.Add(country.Id, limit);
            }
        }
        foreach (var country in world.Countries)
            if (country.PlayerEffect is { Admissions: not 1 } effect && admission.TryGetValue(country.Id, out var ceiling))
                admission[country.Id] = (long)Math.Round(ceiling * effect.Admissions);
        var exposure = (security?.CivilianImpacts ?? world.Security?.CivilianImpacts ?? [])
            .ToDictionary(item => item.RegionId, item => item.LastExposure, StringComparer.Ordinal);
        double Readiness(string origin)
        {
            var baseReadiness = CivilianReturns.Readiness(world.Regions[indexes[origin]], exposure.GetValueOrDefault(origin));
            var zone = world.Constitution?.Order?.Zones.FirstOrDefault(z => z.Region == origin);
            if (zone != null) return zone.Demilitarized ? .75 * baseReadiness : baseReadiness * (1 - zone.Share);
            var restored = world.Security?.Administration?.Any(a => a.RegionId == origin &&
                a.Administrator == (a.Sovereign ?? a.RecognizedTerritory)) == true ||
                world.Constitution?.States.Any(s => s.Regions.Contains(origin)) == true;
            return restored ? Math.Min(1, baseReadiness * 1.15) : baseReadiness;
        }
        var networks = world.Countries.ToDictionary(c => c.Id, c => (c.Progress?.Diaspora ?? []).ToDictionary(x => x.Host));
        // Use the negative national migration estimate once across the available
        // corridors. At closed borders it describes actual departures, not permits.
        var corridors = _routes.Where(r => controls.GetValueOrDefault(Owner(r.FromRegionId)) is { Exit: >= .9 } &&
                Owner(r.FromRegionId) != Owner(r.ToRegionId) &&
                AccessModel.Affinity(scenario, world, Owner(r.FromRegionId), Owner(r.ToRegionId)) > -35)
            .GroupBy(r => Owner(r.FromRegionId)).ToDictionary(g => g.Key, g => g.Sum(r => (long)r.MonthlyCapacity));
        var seniorShares = world.Countries.ToDictionary(c => c.Id, c =>
            (c.Development?.Ages.Seniors ?? 0) / (double)Math.Max(1L, c.Development?.Observation.Population ?? 1));
        var borders = new Dictionary<(string, string), BorderDeal>();
        foreach (var deal in world.International?.Borders ?? [])
            borders.TryAdd((deal.Origin, deal.Destination), deal);
        var political = new List<Offer>();
        var plans = _routes.Select(route =>
        {
            var origin = world.Regions[indexes[route.FromRegionId]];
            var target = world.Regions[indexes[route.ToRegionId]];
            var pay = (target.PurchasingPower - origin.PurchasingPower) / Math.Max(100, Math.Max(target.PurchasingPower, origin.PurchasingPower));
            var safety = exposure.GetValueOrDefault(origin.Id) - exposure.GetValueOrDefault(target.Id)
                + (origin.Hazard?.Water ?? 0) - (target.Hazard?.Water ?? 0);
            var pull = (target.Community?.Attractiveness ?? .5) - (origin.Community?.Attractiveness ?? .5);
            var attractiveness = Math.Clamp(target.Employment - origin.Employment + pay * 0.25 + safety + .35 * pull, 0, 1);
            var from = Owner(origin.Id);
            var to = Owner(target.Id);
            if (scenario.GlobalCalibration)
            {
                var housing = (origin.Housing?.RentBurden ?? .23) - (target.Housing?.RentBurden ?? .23)
                    - .25 * Math.Clamp((target.Housing?.MortgageBurden ?? 0) - .4, 0, 1);
                var jobs = from == to ? .65 * (target.Employment - origin.Employment) + .22 * pay :
                    RegionalBalance.Recruitment(states.GetValueOrDefault(from)?.EconomyReport, states.GetValueOrDefault(to)?.EconomyReport);
                if (from == to)
                {
                    double Pull(RegionState r) => 4 * (RegionalProfile.For(r.Id)?.AnnualPopulationTrend ?? 0) +
                        .12 * (r.Community?.EmploymentShift ?? 0) + .08 * (r.Community?.Delivery ?? .5);
                    jobs += Pull(target) - Pull(origin) + .25 * housing;
                }
                if (from == to && RegionalProfile.LargeMarket(from))
                {
                    // Retirement moves favour mild winters, affordable housing and available care.
                    double Climate(string id) => Math.Clamp(1 - Math.Abs(Math.Abs(latitudes[id]) - 29) / 22, 0, 1);
                    var older = seniorShares.GetValueOrDefault(from);
                    var retirement = older * (.54 * (Climate(target.Id) - Climate(origin.Id)) +
                        .35 * (target.HealthCoverage - origin.HealthCoverage) + housing);
                    double Taxes(RegionState r) => r.Accounts is { HouseholdIncome: > 0 } a ?
                        (a.IncomeTax + a.PayrollContributions) / a.HouseholdIncome : 0;
                    var tax = Math.Clamp(Taxes(origin) - Taxes(target), -.1, .1);
                    // No broad wage income tax in these states in the opening period.
                    double Local(string id) => id is "US-FL" or "US-WA" or "US-TX" or "US-AK" or "US-NV"
                        or "US-TN" or "US-NH" or "US-SD" or "US-WY" ? .035 : 0;
                    var metro = .12 * ((target.Community?.Urban ?? .5) - (origin.Community?.Urban ?? .5));
                    var distanceCost = isolation[origin.Id] - isolation[target.Id];
                    var decline = Math.Clamp(1 - residents[origin.Id] / Math.Max(1d, _opening[origin.Id]), 0, .3);
                    var remoteness = .10 * distanceCost + .20 * isolation[origin.Id] * decline;
                    jobs += retirement + .55 * tax + Local(target.Id) - Local(origin.Id) + metro + remoteness;
                }
                if (from == to && EconomicHistory.Advanced(to) != null)
                    jobs += 2 * ((target.Community?.EmploymentShift ?? 0) - (origin.Community?.EmploymentShift ?? 0));
                if (from == to && EconomicHistory.Emerging(to) != null)
                {
                    var opportunity = target.Employment - origin.Employment;
                    var pressure = (target.Community?.InformalHousing ?? 0) - (origin.Community?.InformalHousing ?? 0);
                    jobs += Math.Clamp(.8 * opportunity - .45 * pressure, -.12, .12);
                }
                if (from == to && DevelopmentPlanning.Registration(states[to], target.Id))
                {
                    var urban = (target.Community?.Urban ?? .5) - (origin.Community?.Urban ?? .5);
                    var market = target.District?.Market;
                    var ties = (market?.Nonlocal ?? EconomicHistory.Province(target.Id)?.Nonlocal ?? 0) /
                        Math.Max(1d, residents[target.Id]);
                    var recruiting = (market?.InvestmentUsd ?? 0) * 1e6 / Math.Max(1, residents[target.Id]);
                    jobs += .20 * urban + Math.Min(.1, .6 * ties) + Math.Min(.08, .01 * recruiting);
                }
                attractiveness = Math.Clamp(attractiveness + jobs + .35 * housing, 0, 1);
            }
            var freeMovement = from != to && !HomeRule.Applies(from, origin.Id) &&
                !HomeRule.Applies(to, target.Id) && OrganizationPolicy.LabourAccess(world, from, to);
            if (from != to)
            {
                var diaspora = networks.GetValueOrDefault(from)?.GetValueOrDefault(to)?.Residents ?? 0;
                var returningGroup = networks.GetValueOrDefault(to)?.GetValueOrDefault(from);
                var ties = Math.Min(.15, diaspora / Math.Max(1d, residents[origin.Id]) * .8);
                var returning = Math.Min(.12, (returningGroup?.Residents ?? 0) * .0015 / Math.Max(1, route.MonthlyCapacity))
                    + Math.Min(.5, (returningGroup?.PendingReturns ?? 0) / (double)Math.Max(1, route.MonthlyCapacity));
                var preference = ReturnPriority(to) ? 1.65 : 1;
                attractiveness = Math.Min(1, attractiveness + preference * (ties + returning));
                if (freeMovement) attractiveness += .10 * (1 - attractiveness);
            }
            if (from != to)
            {
                var oil = states.GetValueOrDefault(from)?.EconomyReport?.Petroleum;
                var recovery = states.GetValueOrDefault(to)?.EconomyReport?.Petroleum;
                var push = oil?.DeparturePressure ?? 0;
                push += .26 * Math.Max(0, (states.GetValueOrDefault(from)?.Progress?.FarmDisruption ?? 0) -
                    (states.GetValueOrDefault(to)?.Progress?.FarmDisruption ?? 0));
                var returnees = recovery is { Stress: < .10, Scarring: > .05 } ?
                    networks.GetValueOrDefault(to)?.GetValueOrDefault(from)?.Residents ?? 0 : 0;
                if (push > 0 || returnees > 0)
                {
                    var extra = Math.Min(8 * route.MonthlyCapacity, (int)Math.Floor(
                        7 * route.MonthlyCapacity * push + .001 * returnees));
                    route = route with { MonthlyCapacity = route.MonthlyCapacity + extra };
                    attractiveness = Math.Min(1, attractiveness + push + (returnees > 0 ? .06 : 0));
                }
            }
            var flight = Nutrition.Risk(origin) - Nutrition.Risk(target);
            attractiveness = Math.Clamp(attractiveness + 1.4 * flight, 0, 1);
            var remainingCapacity = route.MonthlyCapacity - route.BaseMonthlyDemand;
            var requested = route.BaseMonthlyDemand + (int)Math.Floor(remainingCapacity * attractiveness);
            if (from != to)
            {
                var agreement = borders.GetValueOrDefault((from, to));
                var factor = agreement == null ? 1 : agreement.Pressure ? 1.25 : .72;
                factor *= 1 - .65 * Math.Max(states[from].Exposure?.Restrictions ?? 0, states[to].Exposure?.Restrictions ?? 0);
                requested = (int)Math.Min(route.MonthlyCapacity, Math.Floor(requested * factor));
            }
            var home = controls.GetValueOrDefault(from);
            var host = controls.GetValueOrDefault(to);
            var persecution = from != to && states[from].Faith is { Freedom: < 55 } source &&
                states[to].Faith is { } refuge && origin.Faith is { Exclusion: > 12 } district
                ? Math.Clamp((refuge.Freedom - source.Freedom) / 80, 0, 1) * (district.Exclusion - 12) / 88 *
                    (.6 + .004 * refuge.Law.Protection) : 0;
            if (persecution == 0 && home == null && host == null && !(states[from].Politics?.Direction?.Capture > .1)) return new Offer(route, from, to, requested, requested);
            var affinity = from == to ? 0 : AccessModel.Affinity(scenario, world, from, to);
            var permits = AccessModel.Permission(home, host, from == to, affinity, freeMovement);
            if (from == to && DevelopmentPlanning.Registration(states[to], target.Id))
            {
                var temporary = Math.Clamp(target.Employment - (target.Housing?.RentBurden ?? .23), 0, 1);
                permits += .35 * (1 - permits) * temporary;
            }
            var allowed = (int)Math.Floor(requested * permits);
            // Political departures and ordinary moves compete for the same route,
            // housing and admission slots and enter the population ledger only once.
            var repression = states[from].Politics?.Direction?.Capture ?? 0;
            var slots = route.MonthlyCapacity - allowed;
            if (persecution > 0 && slots > 0)
            {
                var wanted = (int)Math.Floor(route.MonthlyCapacity * persecution * .16);
                var moved = Math.Min(slots, (int)Math.Floor(wanted * (1 - .75 * (home?.Exit ?? 0)) * (1 - (host?.Entry ?? 0))));
                if (moved > 0)
                {
                    political.Add(new(route with { Id = "faith-" + route.Id }, from, to, wanted, moved));
                    slots -= moved;
                }
            }
            if (from != to && (home?.Fear > .45 || repression > .1) && affinity > -35)
            {
                var wanted = (int)Math.Floor(route.MonthlyCapacity * ((home?.Fear ?? 0) *
                    (.012 + .17 * (home?.Grievance ?? 0) + .07 * (home?.Malnutrition ?? 0)) +
                    .08 * repression * Math.Max(0, 1 - (host?.Fear ?? 0))));
                var moved = Math.Min(slots, (int)Math.Floor(wanted *
                    (1 - .75 * (home?.Exit ?? 0)) * (1 - (host?.Entry ?? 0))));
                if (home?.Exit >= .9 && corridors.TryGetValue(from, out var capacity) && capacity > 0)
                {
                    var estimate = Math.Max(0, -pressure[from].Net * openingPopulation[from] / 12d);
                    var share = route.MonthlyCapacity / (double)capacity;
                    var departures = (int)Math.Round(estimate * share * (1 + home.Malnutrition + .3 * home.Grievance));
                    var permitted = Math.Min(slots, departures);
                    var forced = (int)Math.Round(permitted * home.Fear);
                    allowed += permitted - forced;
                    requested = Math.Max(requested, allowed);
                    moved = Math.Min(slots - permitted + forced, Math.Max(moved, forced));
                    wanted = Math.Max(wanted, moved);
                }
                if (moved > 0) political.Add(new(route with { Id = "political-" + route.Id }, from, to, wanted, moved));
            }
            return new Offer(route, from, to, requested, allowed);
        }).ToList();
        plans.AddRange(political);

        // A large homeward wave need not be staffed by unrelated origins
        // in the residual pool. Reserve real bilateral offers first. They still
        // compete for departure, admission and housing slots below.
        if (scenario.GlobalCalibration)
        {
            var wars = WarCoalition.HostilePairs(security);
            foreach (var target in scenario.Countries.OrderBy(x => x.Id, StringComparer.Ordinal))
            {
                var home = target.Id;
                var potential = pressure[home].Net;
                if (potential <= .01 || controls.GetValueOrDefault(home)?.Entry >= .9 ||
                    networks[home].Count == 0) continue;
                var population = Math.Max(1L, openingPopulation[home]);
                var abroad = networks[home].Values.MaxBy(x => x.Residents)!;
                var host = abroad.Host;
                if (abroad.Residents < .05 * population || host == home || !states.ContainsKey(host) ||
                    controls.GetValueOrDefault(host)?.Exit >= .9 ||
                    wars.Contains(BilateralDiplomacy.Key(home, host))) continue;
                var origin = RegionsOf(host).MaxBy(id => available[id]);
                var destination = RegionsOf(home).MaxBy(id => housing[id]);
                if (origin == null || destination == null || exposure.GetValueOrDefault(destination) >= .1) continue;
                var affinity = AccessModel.Affinity(scenario, world, host, home);
                var permits = AccessModel.Permission(controls.GetValueOrDefault(host), controls.GetValueOrDefault(home),
                    false, affinity, OrganizationPolicy.LabourAccess(world, host, home));
                var demand = HomewardDemand(population, abroad.Residents, potential, permits);
                if (demand <= 0) continue;
                var route = new MigrationRoute($"homeward-{origin}-to-{destination}", origin, destination, demand);
                plans.Add(new(route, host, home, demand, demand));
            }
            IEnumerable<string> RegionsOf(string id) => scenario.Countries.First(c => c.Id == id).Regions
                .Select(r => r.Id).Where(key => available.ContainsKey(key) && Owner(key) == id);
        }

        // Share the same scarce slots with ordinary travellers before the
        // residual pool can consume the whole month's capacity.
        var camps = new Dictionary<(string Origin, string Shelter), RefugeeGroup>();
        if (scenario.Id == "world-2000")
            foreach (var prior in world.Migration?.Refugees ?? [])
            {
                if (prior.Away == 0) continue;
                var (group, requested) = CivilianReturns.Plan(prior, Readiness(prior.Origin));
                camps.Add((group.Origin, group.Shelter), group);
                if (requested == 0) continue;
                var route = new MigrationRoute($"{date:yyyyMMdd}/refugee_return/{group.Shelter}/{group.Origin}",
                    group.Shelter, group.Origin, requested);
                plans.Add(new(route, Owner(group.Shelter), Owner(group.Origin), requested, requested, Repatriation: true));
            }
        var sheltered = camps.Values.ToLookup(c => c.Shelter);
        long AvailableForOrdinaryMoves(string id) => Math.Max(0, residents[id] - 1 -
            guests[id].Sum(g => (long)g.Away) - sheltered[id].Sum(c => (long)c.Away));

        foreach (var group in plans.GroupBy(item => item.Route.FromRegionId))
        {
            if (sheltered.Contains(group.Key)) Limit(group.Where(p => !p.Repatriation), AvailableForOrdinaryMoves(group.Key));
            Limit(group, available[group.Key]);
        }
        foreach (var group in plans.Where(item => item.FromCountry != item.ToCountry).GroupBy(item => item.ToCountry))
            if (admission.TryGetValue(group.Key, out var ceiling)) Limit(group, ceiling);
        foreach (var group in plans.GroupBy(item => item.Route.ToRegionId))
            Limit(group, housing[group.Key]);

        // Keep the published order and count each move once. Pooling needs the
        // regional balances after local moves, before any residual allocations.
        var recorded = ImmutableArray.CreateBuilder<MigrationFlow>(plans.Count);
        var regional = new (long Arrivals, long Departures)[world.Regions.Length];
        void Record(MigrationFlow flow)
        {
            recorded.Add(flow);
            regional[indexes[flow.FromRegionId]].Departures += flow.Moved;
            regional[indexes[flow.ToRegionId]].Arrivals += flow.Moved;
        }
        var immigration = new Dictionary<string, long>(StringComparer.Ordinal);
        var emigration = new Dictionary<string, long>(StringComparer.Ordinal);
        var eventDate = date.ToString("yyyy-MM-dd-", CultureInfo.InvariantCulture);
        foreach (var item in plans)
        {
            string? cause = null;
            if (item.Moved > 0 && item.Repatriation)
            {
                var key = (item.Route.ToRegionId, item.Route.FromRegionId);
                var camp = camps[key];
                camps[key] = camp with { Away = camp.Away - item.Moved, Returned = item.Moved };
                cause = item.Route.Id;
                events.Add(new(cause, "refugee_return", date, item.ToCountry, camp.Origin, "Refugees return",
                    string.Create(CultureInfo.InvariantCulture, $"{item.Moved:N0} people · {camp.Shelter} → {camp.Origin}"), null));
            }
            else if (item.Moved > 0)
            {
                var asylum = item.Route.Id.StartsWith("political-", StringComparison.Ordinal);
                var faith = item.Route.Id.StartsWith("faith-", StringComparison.Ordinal);
                var type = faith ? "faith_asylum" : asylum ? "political_migration" : "residential_migration";
                cause = eventDate + type + "-" + item.Route.Id;
                events.Add(new(cause, type, date, item.ToCountry, item.Route.ToRegionId, faith ? "Religious asylum" : asylum ? "Political emigration" : "Residents relocate",
                    string.Create(CultureInfo.InvariantCulture, $"{item.Moved:N0} residents moved from {item.Route.FromRegionId} to {item.Route.ToRegionId}."), null));
            }
            Record(new(item.Route.Id, item.Route.FromRegionId, item.Route.ToRegionId,
                item.FromCountry, item.ToCountry, item.Requested, item.Moved, cause));
            if (item.FromCountry == item.ToCountry) continue;
            immigration[item.ToCountry] = immigration.GetValueOrDefault(item.ToCountry) + item.Moved;
            emigration[item.FromCountry] = emigration.GetValueOrDefault(item.FromCountry) + item.Moved;
        }
        foreach (var group in sheltered)
            available[group.Key] = Math.Min(available[group.Key], AvailableForOrdinaryMoves(group.Key) +
                group.Sum(c => (long)camps[(c.Origin, c.Shelter)].Returned));
        var estimates = SettlePooledMigration(month, date, events, regional, immigration, emigration,
            available, housing, admission, Owner, networks, controls, world, pressure);
        foreach (var flow in estimates) Record(flow);
        ImmutableArray<RefugeeGroup>? refugees = null;
        ImmutableDictionary<string, int>? returnLimits = null;
        if (scenario.Id == "world-2000")
        {
            var permits = admission.ToDictionary();
            foreach (var flow in recorded)
            {
                available[flow.FromRegionId] -= flow.Moved;
                housing[flow.ToRegionId] -= flow.Moved;
                if (flow.FromCountryId != flow.ToCountryId && permits.ContainsKey(flow.ToCountryId)) permits[flow.ToCountryId] -= flow.Moved;
            }
            int Move(string from, string to, int request, string kind)
            {
                var country = Owner(to);
                var international = Owner(from) != country;
                var allowance = international ? permits.GetValueOrDefault(country, long.MaxValue) : long.MaxValue;
                var actual = (int)Math.Max(0, Math.Min(request, Math.Min(available[from], Math.Min(housing[to], allowance))));
                if (actual == 0) return 0;
                var id = $"{date:yyyyMMdd}/{kind}/{from}/{to}";
                Record(new(id, from, to, Owner(from), country, request, actual, id));
                events.Add(new(id, kind, date, country, to, kind == "refugee_return" ? "Refugees return" : "Refugees arrive",
                    string.Create(CultureInfo.InvariantCulture, $"{actual:N0} people · {from} → {to}"), null));
                available[from] -= actual;
                housing[to] -= actual;
                if (international && permits.ContainsKey(country)) permits[country] -= actual;
                return actual;
            }
            foreach (var (from, impact) in exposure.Where(x => x.Value >= .10 && available.GetValueOrDefault(x.Key) > 0))
            {
                var origin = Owner(from);
                var safe = scenario.Countries.Where(c => c.Id != origin && permits.GetValueOrDefault(c.Id, long.MaxValue) > 0)
                    .OrderBy(c => DistanceSquared(_countryLocations[origin], _countryLocations[c.Id]))
                    .ThenBy(c => c.Id, StringComparer.Ordinal)
                    .Select(c => c.Regions.Where(r => Owner(r.Id) != origin && housing.GetValueOrDefault(r.Id) > 0 && exposure.GetValueOrDefault(r.Id) < .01)
                        .MaxBy(r => housing[r.Id])?.Id).Where(id => id != null).Take(12).ToArray();
                var need = (int)Math.Min(int.MaxValue, residents[from] * .00065 * impact);
                foreach (var to in safe.Take(2).Concat(safe.Skip(5).Take(1)))
                {
                    var arrived = Move(from, to!, to == safe[0] ? need / 2 : need / 4, "refugee_arrival");
                    if (arrived == 0) continue;
                    var group = camps.GetValueOrDefault((from, to!)) ?? new RefugeeGroup(from, to!, 0, 0, 0);
                    camps[(from, to!)] = group with { Away = group.Away + arrived, Arrived = arrived };
                }
            }
            refugees = [.. camps.Values];
            if (security?.Displacement is { IsEmpty: false } displaced)
                returnLimits = displaced.Where(d => d.Away > 0).ToImmutableDictionary(d => d.OriginRegionId,
                    d => CivilianReturns.MonthlyLimit(d, date, Readiness(d.OriginRegionId), housing[d.OriginRegionId]));
        }
        var previous = world.Migration?.Regions.ToDictionary(item => item.RegionId, StringComparer.Ordinal) ?? [];
        var totals = _regions.Select(item =>
        {
            var (inbound, outbound) = regional[indexes[item.RegionId]];
            var old = previous.GetValueOrDefault(item.RegionId);
            return new RegionalMigration(item.RegionId, (old?.TotalArrivals ?? 0) + inbound,
                (old?.TotalDepartures ?? 0) + outbound, inbound, outbound);
        }).ToImmutableArray();
        return new(month, totals, recorded.DrainToImmutable(), refugees, admission.Count > 0 ? admission.ToImmutableDictionary() : null, returnLimits);

        string Owner(string region) => ownership.GetValueOrDefault(region, _owners[region]);
    }

    internal static int HomewardDemand(long population, long abroad, double net, double permits)
    {
        if (population <= 0 || abroad <= 0 || net <= .01) return 0;
        var concentration = Math.Clamp((abroad / (double)population - .05) / .12, 0, 1);
        var demand = Math.Min(.022 * abroad, (net - .01) * population / 12 * concentration);
        return (int)Math.Min(int.MaxValue, Math.Floor(demand * Math.Clamp(permits, 0, 1)));
    }

    private IEnumerable<MigrationFlow> SettlePooledMigration(DateOnly month, DateOnly date, ImmutableArray<WorldEvent>.Builder events,
        (long Arrivals, long Departures)[] regional, Dictionary<string, long> immigration, Dictionary<string, long> emigration,
        Dictionary<string, long> available, Dictionary<string, long> housing,
        IReadOnlyDictionary<string, long> admissions, Func<string, string> owner,
        Dictionary<string, Dictionary<string, MigrationCommunity>> networks, Dictionary<string, AccessState> controls,
        WorldState world, Dictionary<string, MigrationPressure> balances)
    {
        var targets = scenario.Countries.Select(country =>
                (country.Id, Net: balances[country.Id].Forecast, balances[country.Id].Observed))
            .Where(item => item.Net.HasValue).OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
        if (targets.Length == 0) yield break;
        var estimated = !targets.Any(target => target.Observed);
        var eventType = estimated ? "estimated_migration" : "historical_migration";
        var routePrefix = estimated ? "estimated-net" : "historical-net";

        var corridors = new Dictionary<(string Country, string Region), long>();
        foreach (var flow in world.Migration?.Flows ?? [])
        {
            if (flow.FromCountryId == flow.ToCountryId || flow.Moved <= 0) continue;
            var key = (flow.FromCountryId, flow.ToRegionId);
            corridors[key] = corridors.GetValueOrDefault(key) + flow.Moved;
        }
        var regionOwners = _regions.Select(region => region.RegionId).ToLookup(owner, StringComparer.Ordinal);
        var entries = new Dictionary<string, Queue<MigrationSlot>>(StringComparer.Ordinal);
        var exits = new List<MigrationSlot>();
        var economic = world.Countries.Where(c => c.EconomyReport?.Petroleum != null)
            .ToDictionary(c => c.Id, c => c.EconomyReport!.Petroleum!);
        foreach (var target in targets)
        {
            var observed = (long)target.Net!.Value;
            var monthly = observed * month.Month / 12 - observed * (month.Month - 1) / 12;
            var alreadyArrived = immigration.GetValueOrDefault(target.Id);
            var alreadyLeft = emigration.GetValueOrDefault(target.Id);
            // Do not cancel crisis departures with the historical residual pool.
            if (economic.TryGetValue(target.Id, out var oil))
            {
                var pressure = oil.DeparturePressure;
                monthly -= (long)Math.Round(openingPopulation[target.Id] * .0018 * pressure);
                if (oil is { Stress: < .10, Scarring: > .05 })
                    monthly += (long)Math.Round(.001 * (networks.GetValueOrDefault(target.Id)?.Values.Sum(c => (double)c.Residents) ?? 0));
            }
            var residual = monthly - alreadyArrived + alreadyLeft;
            if (residual == 0) continue;

            var source = residual < 0;
            var requested = source ? -residual : Math.Min(residual, Math.Max(0, admissions.GetValueOrDefault(target.Id, long.MaxValue) - alreadyArrived));
            // The global residual pool must not reopen borders or create implausible
            // destinations for closed countries. Use their actual bilateral routes.
            if (controls.TryGetValue(target.Id, out var access))
            {
                var restriction = source ? access.Exit : access.Entry;
                if (restriction >= .9) continue;
                // Inbound flows already face the admission ceiling above.
                if (!target.Observed || source)
                    requested = (long)Math.Round(requested * (target.Observed ? ObservedAccess(restriction) : 1 - restriction * restriction));
            }
            var places = regionOwners[target.Id].Select(id => (Id: id, Limit: source
                    ? Math.Max(0, available[id] - regional[indexes[id]].Departures)
                    : Math.Max(0, housing[id] - regional[indexes[id]].Arrivals)))
                .Where(item => item.Limit > 0).OrderBy(item => item.Id, StringComparer.Ordinal).ToArray();
            var capacity = places.Sum(item => item.Limit);
            var assigned = Math.Min(capacity, requested);
            if (assigned == 0) continue;

            if (!source && scenario.GlobalCalibration && RegionalProfile.LargeMarket(target.Id))
            {
                // Use a share of free places weighted by jobs and rents. Retain all free places
                // when the admission target would otherwise be impossible to meet.
                var weighted = places.Select(p =>
                {
                    var r = world.Regions[indexes[p.Id]];
                    var weight = Math.Clamp(.66 + 2.5 * (r.Employment - .92) +
                        .28 * ((r.Community?.Attractiveness ?? .5) - .5) -
                        .8 * ((r.Housing?.RentBurden ?? .23) - .23), .22, 1);
                    return (p.Id, Limit: (long)Math.Ceiling(p.Limit * weight));
                }).ToArray();
                var adjusted = weighted.Sum(p => p.Limit);
                if (adjusted >= assigned)
                {
                    places = weighted;
                    capacity = adjusted;
                }
            }

            long weights = 0, previous = 0;
            foreach (var place in places)
            {
                weights += place.Limit;
                var next = (long)((decimal)weights * assigned / capacity);
                if (next > previous)
                {
                    if (source) exits.Add(new(place.Id, target.Id, next - previous));
                    else
                    {
                        if (!entries.TryGetValue(target.Id, out var queue)) entries.Add(target.Id, queue = new());
                        queue.Enqueue(new(place.Id, target.Id, next - previous));
                    }
                }
                previous = next;
            }
        }

        // Match the two sides before routing. Otherwise the first origins take all
        // places and the last origins can be shut out for years by scenario order.
        var incoming = entries.Values.SelectMany(queue => queue).ToArray();
        var total = Math.Min(exits.Sum(x => x.Remaining), incoming.Sum(x => x.Remaining));
        Scale(exits, total);
        Scale(incoming, total);
        // Country totals are constrained above. Infer bilateral routes in rounds:
        // origins propose simultaneously, and each host shares capacity in proportion
        // to requests. An established community lowers the effective distance.
        var hosts = entries.ToDictionary(p => p.Key, p => p.Value.Sum(s => s.Remaining));
        // Stable cost ordering keeps the ordinal tie-break for every origin.
        var destinations = hosts.Keys.Order(StringComparer.Ordinal).Select(id =>
            (Id: id, Location: _countryLocations[id], Network: networks.GetValueOrDefault(id),
             Priority: ReturnPriority(id) ? 1.65 : 1)).ToArray();
        Queue<string> Preferences(string origin)
        {
            var population = Math.Max(1L, openingPopulation[origin]);
            var location = _countryLocations[origin];
            var network = networks.GetValueOrDefault(origin);
            return new(destinations.OrderBy(host =>
            {
                var abroad = network?.GetValueOrDefault(host.Id)?.Residents ?? 0;
                var ties = Math.Min(1, abroad * 100d / population);
                var pending = host.Network?.GetValueOrDefault(origin)?.PendingReturns ?? 0;
                var returns = Math.Min(2, pending * 1_000d / population);
                var movement = OrganizationPolicy.LabourAccess(world, origin, host.Id) ? .25 : 0;
                return DistanceSquared(location, host.Location) / (1 + host.Priority * (ties + returns) + movement);
            }).Select(host => host.Id));
        }
        var sources = exits.Where(s => s.Remaining > 0).GroupBy(s => s.Country)
            .Select(g => new MigrationSource(g.Sum(s => s.Remaining), new(g), Preferences(g.Key)))
            .ToArray();
        var reports = new Dictionary<string, long>(StringComparer.Ordinal);
        while (sources.Any(s => s.Remaining > 0))
        {
            var rounds = sources.Where(s => s.Remaining > 0).GroupBy(s =>
            {
                while (hosts[s.Preference.Peek()] == 0) s.Preference.Dequeue();
                return s.Preference.Peek();
            });
            foreach (var group in rounds)
            {
                var country = group.Key;
                var receiving = entries[country];
                var requested = group.Sum(x => x.Remaining);
                var accepted = Math.Min(requested, hosts[country]);
                hosts[country] -= accepted;
                long cumulative = 0, awarded = 0;
                foreach (var origin in group)
                {
                    cumulative += origin.Remaining;
                    var next = (long)((decimal)cumulative * accepted / requested);
                    var allocation = next - awarded;
                    awarded = next;
                    origin.Remaining -= allocation;
                    if (allocation > 0 && RegionalProfile.LargeMarket(country) && receiving.Count > 1)
                    {
                        // Follow recent settlement corridors without bypassing regional housing limits.
                        var ordered = receiving.Where(t => t.Remaining > 0)
                            .OrderByDescending(t => corridors.GetValueOrDefault((origin.Regions.Peek().Country, t.Region))).ToArray();
                        receiving.Clear();
                        foreach (var t in ordered) receiving.Enqueue(t);
                    }
                    while (allocation > 0)
                    {
                        var from = origin.Regions.Peek();
                        while (receiving.Peek().Remaining == 0) receiving.Dequeue();
                        var to = receiving.Peek();
                        var moved = (int)Math.Min(int.MaxValue, Math.Min(allocation, Math.Min(from.Remaining, to.Remaining)));
                        allocation -= moved;
                        from.Remaining -= moved;
                        to.Remaining -= moved;
                        if (from.Remaining == 0) origin.Regions.Dequeue();
                        var cause = $"{date:yyyy-MM-dd}-{eventType}-{to.Country}";
                        reports[to.Country] = reports.GetValueOrDefault(to.Country) + moved;
                        yield return new($"{routePrefix}-{from.Region}-to-{to.Region}", from.Region, to.Region, from.Country, to.Country, moved, moved, cause);
                    }
                }
            }
        }
        foreach (var (country, moved) in reports)
            events.Add(new($"{date:yyyy-MM-dd}-{eventType}-{country}", eventType, date, country, null,
                "Cross-border arrivals settle",
                string.Create(CultureInfo.InvariantCulture, $"{moved:N0} additional residents arrived along pooled migration routes."), null));
    }

    private static void Scale(IEnumerable<MigrationSlot> slots, long limit)
    {
        var total = slots.Sum(x => x.Remaining);
        if (total <= limit) return;
        long cumulative = 0, allocated = 0;
        foreach (var slot in slots)
        {
            cumulative += slot.Remaining;
            var next = (long)((decimal)cumulative * limit / total);
            slot.Remaining = next - allocated;
            allocated = next;
        }
    }

    internal int? NetTarget(CountryDefinition country, int year)
    {
        var series = country.Historical;
        return AnnualBalance(series, year, openingPopulation[country.Id], scenario.GlobalCalibration);
    }

    internal static int? AnnualBalance(IReadOnlyList<HistoricalYearCalibration>? series, int year, long residents, bool modeled)
    {
        if (series is not { Count: > 0 }) return null;
        var observed = series.FirstOrDefault(row => row.Year == year)?.NetMigration;
        if (observed.HasValue) return observed;

        // Use the last observed value of this indicator, even if other indicators continue.
        var recent = series.Where(row => row.Year < year && row.NetMigration.HasValue)
            .OrderByDescending(row => row.Year).Take(3).ToArray();
        if (recent.Length == 0) return null;
        var elapsed = year - recent[0].Year;
        if (recent.Length == 3)
        {
            // A short observed migration wave is not a permanent quota.
            // Keep the first three projections, then gradually release the anchor.
            var decay = modeled ? Math.Pow(.96, Math.Max(0, elapsed - 3)) : 1;
            return (int)Math.Round(recent.Average(row => row.NetMigration!.Value) * decay);
        }
        if (!modeled) return null;
        // Existing migration networks persist for several years. Avoid extending
        // extraordinary departures indefinitely. Hosts also face separate admission
        // and housing constraints. This is a demand estimate, not a guaranteed flow.
        var net = Math.Clamp(recent.Average(row => row.NetMigration!.Value), -residents * .02, residents * .04);
        return (int)Math.Round(net * Math.Pow(.94, Math.Min(5, elapsed)) * Math.Pow(.8, Math.Max(0, elapsed - 5)));
    }

    private static (double X, double Y, double Z) Location(RegionDefinition region)
    {
        var latitude = region.Latitude * Math.PI / 180;
        var longitude = region.Longitude * Math.PI / 180;
        return (Math.Cos(latitude) * Math.Cos(longitude), Math.Cos(latitude) * Math.Sin(longitude), Math.Sin(latitude));
    }

    private static double DistanceSquared((double X, double Y, double Z) first, (double X, double Y, double Z) second) =>
        (first.X - second.X) * (first.X - second.X) + (first.Y - second.Y) * (first.Y - second.Y) + (first.Z - second.Z) * (first.Z - second.Z);

    private sealed class MigrationSource(long remaining, Queue<MigrationSlot> regions, Queue<string> preference)
    {
        public long Remaining { get; set; } = remaining;
        public Queue<MigrationSlot> Regions { get; } = regions;
        public Queue<string> Preference { get; } = preference;
    }

    private sealed class MigrationSlot(string region, string country, long remaining)
    {
        public string Region { get; } = region;
        public string Country { get; } = country;
        public long Remaining { get; set; } = remaining;
    }

    private static void Limit(IEnumerable<Offer> items, long capacity)
    {
        long total = 0;
        Offer? only = null;
        foreach (var item in items)
        {
            if (item.Moved == 0) continue;
            only = total == 0 ? item : null;
            total += item.Moved;
        }
        if (total <= capacity) return;
        if (only != null)
        {
            only.Moved = (int)capacity;
            return;
        }
        if (capacity == 0)
        {
            foreach (var item in items) item.Moved = 0;
            return;
        }
        long allocated = 0;
        var shares = items.Select(item =>
        {
            var share = (decimal)item.Moved * capacity / total;
            item.Moved = (int)share;
            allocated += item.Moved;
            return (Item: item, Remainder: share - item.Moved);
        }).ToArray();
        foreach (var row in shares.OrderByDescending(row => row.Remainder).Take((int)(capacity - allocated)))
            row.Item.Moved++;
    }

    private sealed record Offer(MigrationRoute Route, string FromCountry, string ToCountry, int Requested, int Initial,
        bool Repatriation = false)
    {
        public int Moved { get; set; } = Initial;
    }
}
