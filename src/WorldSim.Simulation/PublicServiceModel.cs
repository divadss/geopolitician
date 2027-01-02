using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed record PublicServiceSettlement(RegionalPublicServices?[] Reports, PublicServicesState State,
    ImmutableArray<WorldEvent> Events);

internal sealed class PublicServiceModel
{
    private readonly PublicServicesDefinition _definition;
    private readonly (int Index, RegionalServiceDefinition Settings)[] _profiles;
    private readonly CapacitatedLink[] _referralRoutes;
    private readonly string[] _countryIds;
    private readonly double[] _referenceFunding;
    private readonly double?[] _openingIntake;
    internal double? OpeningIntake(int index) => _openingIntake[index];
    private readonly RegionDefinition[] _regions;
    private readonly int _restrictedRoute;
    private readonly bool _modeled;

    public PublicServiceModel(Scenario scenario, PublicServicesDefinition definition, IReadOnlyDictionary<string, int> regionIndex)
    {
        _modeled = scenario.GlobalCalibration;
        _definition = definition with
        {
            HealthcareLinks = [.. definition.HealthcareLinks.Where(item => regionIndex.ContainsKey(item.ProviderRegionId) &&
                regionIndex.ContainsKey(item.ResidenceRegionId))]
        };
        _profiles = [.. definition.Regions.Where(item => regionIndex.ContainsKey(item.RegionId)).Select(item => (regionIndex[item.RegionId], item))];
        _regions = [.. scenario.Countries.SelectMany(country => country.Regions)];
        _countryIds = [.. scenario.Countries.SelectMany(country => country.Regions.Select(_ => country.Id))];
        _referenceFunding = [.. scenario.Countries.SelectMany(c => c.Regions.Select(_ => ReferenceFunding(c)))];
        _openingIntake = new double?[_regions.Length];
        foreach (var (index, settings) in _profiles)
        {
            if (settings.Education is not { Demand: > 0 } school) continue;
            var supply = Math.Min(Math.Min(school.FundedUnits, school.PhysicalUnits),
                Math.Floor(school.StaffFte * school.UnitsPerFte));
            _openingIntake[index] = Math.Clamp(supply / school.Demand, 0, 1);
        }
        // Healthcare moves capacity from a provider to its patients' region of residence.
        _referralRoutes = [.. _definition.HealthcareLinks.Select(link =>
            new CapacitatedLink(regionIndex[link.ProviderRegionId], regionIndex[link.ResidenceRegionId], link.MonthlyCapacity))];
        _restrictedRoute = -1;
        if (definition.HealthcareRestriction is { } restriction)
        {
            for (var index = 0; index < _definition.HealthcareLinks.Length; index++)
            {
                var link = _definition.HealthcareLinks[index];
                if (link.ResidenceRegionId == restriction.ResidenceRegionId && link.ProviderRegionId == restriction.ProviderRegionId)
                {
                    _restrictedRoute = index;
                    break;
                }
            }
        }
    }

    public PublicServiceSettlement Close(WorldState world, DateOnly month, bool staffingShockEnabled, bool connectionShockEnabled,
        IReadOnlyDictionary<string, ConflictPressure>? conflict = null, IReadOnlyDictionary<string, long>? presence = null,
        PublicInvestmentModel.Month? investment = null, double[]? fiscalFunding = null, RandomEventMonth? randomEvents = null,
        int[]? accountingOwners = null, Dictionary<int, RegionalGrant>? grants = null)
    {
        var date = month.AddMonths(1);
        var staffing = staffingShockEnabled && _definition.SchoolStaffShortage?.Month == month ? _definition.SchoolStaffShortage : null;
        var restriction = connectionShockEnabled && _restrictedRoute >= 0 && _definition.HealthcareRestriction?.Month == month
            ? _definition.HealthcareRestriction : null;
        var capacity = new ServiceCapacity?[_regions.Length];
        var schools = new SchoolIntake?[_regions.Length];
        var enrolment = new Dictionary<int, double>();
        var local = new long[_regions.Length];
        var available = new double[_regions.Length];
        var demand = new double[_regions.Length];
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var relief = world.Security?.NuclearAffairs?.Reports?.Where(r => r.CarePressure(date) > 0)
            .SelectMany(r => new[] { r.CountryA, r.CountryB }.Select(id => (id, report: r)))
            .GroupBy(x => x.id).ToDictionary(g => g.Key, g => g.MaxBy(x => x.report.CarePressure(date)).report);
        var vital = (world.Security?.VitalBalances ?? []).ToDictionary(balance => balance.RegionId);

        // Budget powers follow the same effective boundaries as payroll,
        // grants and operating costs, including after a change of government.
        // Energy restrictions and relief remain tied to the physical network.
        var governments = accountingOwners == null ? world.Countries.ToDictionary(c => c.Id) : null;
        CountryState? Authority(int i) => accountingOwners != null
            ? world.Countries[accountingOwners[i]] : governments!.GetValueOrDefault(_countryIds[i]);
        foreach (var (index, settings) in _profiles)
        {
            var previous = world.Regions[index];
            var payer = Authority(index);
            var administration = payer?.Id ?? _countryIds[index];
            var player = world.Security?.PlayerEffects?.GetValueOrDefault(previous.Id);
            var present = 1 + (double)(presence?.GetValueOrDefault(settings.RegionId) ?? 0) / _regions[index].Population;
            // The census already includes newcomers. Only additional language and intake work is added.
            var agePressure = _modeled &&
                payer?.Development is { } demographic
                ? MatureEconomy.SeniorPressure(demographic) : 0;
            var onboarding = payer?.Society?.Civic?.IntegrationLoad ?? 0;
            var nominal = Economy.PublicServiceBudget(_regions[index].MonthlyOutputMillions, previous.PriceIndex);
            var appropriation = nominal * (fiscalFunding?[index] ?? _referenceFunding[index]);
            var contracted = ContractReforms.Share(payer, previous.Id);
            // Capacity responds to actual fee collections in the last closed month.
            if (contracted > 0) appropriation *= ServiceCoverage(contracted, previous.Accounts);
            var localPurchases = BudgetProcess.LocalServices(payer, _regions[index], previous);
            appropriation += localPurchases + (grants?.GetValueOrDefault(index).Services ?? 0);
            var operation = 1d;
            var ledger = payer?.PublicAccounts;
            var first = ledger?.Archive is { Length: > 0 } years ? years[0].Law : ledger?.Law;
            if (_modeled && fiscalFunding != null)
            {
                var baseFunding = first == null ? _referenceFunding[index] : (first.ServiceShare + first.LocalServiceShare + first.GrantServiceShare) / .20;
                var opening = Economy.PublicServiceBudget(_regions[index].MonthlyOutputMillions, 1) * baseFunding;
                var real = appropriation / Math.Max(1e-12, opening * previous.PriceIndex);
                operation = OperatingCapacity(real);
            }
            // Shift a small share between services within the paid appropriation.
            var transfer = 0d;
            var schoolShare = settings.Education?.PublicBudgetShare ?? 0;
            var careShare = settings.Healthcare?.PublicBudgetShare ?? 0;
            if (_modeled && payer is { } treasury)
                transfer = (1 - contracted) * .08 * Math.Min(schoolShare, careShare) * (treasury.Effect("Education") - treasury.Effect("Healthcare"));
            var school = schoolShare > 0 ? 1 + transfer / schoolShare : 1;
            var clinic = careShare > 0 ? 1 - transfer / careShare : 1;
            var teachers = 1d;
            var clinicians = 1d;
            if (ledger != null && first != null && contracted < 1)
            {
                var oldPlan = first.Original;
                var current = ledger.Law.Current;
                var previousCost = BudgetProcess.Civil(oldPlan);
                var cost = BudgetProcess.Civil(current);
                double Relative(BudgetChapter chapter)
                {
                    if (oldPlan.Amount(chapter) <= 0 || cost <= 0) return 1;
                    var share = current.Amount(chapter) * previousCost / (oldPlan.Amount(chapter) * cost);
                    return (1 + (1 - contracted) * Math.Clamp(share - 1, -.65, .6)) *
                        (1 - .45 * ledger.Delay(chapter) * (1 - contracted));
                }
                school *= Relative(BudgetChapter.Education);
                clinic *= Relative(BudgetChapter.Healthcare);
                var used = schoolShare * school + careShare * clinic;
                if (used > 1)
                {
                    school /= used;
                    clinic /= used;
                }
                // Health funds purchase care directly. They cannot finance
                // another chapter or be frozen by central payment arrears.
                if (ledger.Law.Insurance is { HealthShare: > 0 } fund && appropriation > 0 && careShare > 0)
                {
                    var protectedShare = Math.Clamp(localPurchases * fund.HealthShare / appropriation, 0, 1);
                    clinic = Math.Max(clinic, protectedShare / careShare);
                    if (schoolShare > 0)
                        school = Math.Min(school, Math.Max(0, 1 - clinic * careShare) / schoolShare);
                }
                teachers -= .24 * ledger.WageDelay(BudgetChapter.Education);
                clinicians -= .28 * ledger.WageDelay(BudgetChapter.Healthcare);
            }
            schools[index] = previous.PublicServices?.Education;
            if (settings.Education is { } education && month.Month == (settings.AdmissionMonth ?? _definition.AdmissionMonth))
            {
                var lostFte = staffing?.RegionId == settings.RegionId ? staffing.UnavailableFte : 0;
                if (_modeled && staffingShockEnabled && lostFte == 0)
                    lostFte = education.StaffFte * .35 * RegionalDisruption.Travel(previous);
                var effect = randomEvents?.Get("school", index) ?? default;
                var schoolPopulation = IntakeScale(vital.GetValueOrDefault(settings.RegionId), month.Year,
                    present, _regions[index].Population);
                var places = AdjustCapacity(Prepare(education, appropriation * school, lostFte, schoolPopulation * (1 + .4 * onboarding), settings.RegionId,
                    PublicCapacityKind.Education, investment, operation * school, player?.SchoolPlaces ?? 1, teachers), effect.Factor * (1 + (previous.District?.Assistance ?? 0))
                    * (1 - InfrastructureLedger.Services(previous)));
                if (agePressure > 0 && schoolPopulation < 1)
                    places = AdjustCapacity(places, 1 - Math.Min(.5 * agePressure, .4 * (1 - schoolPopulation)));
                places = WithEfficiency(places, player?.TeachingEfficiency ?? 0, schools[index]?.Capacity);
                var admitted = Math.Min(places.Demand, places.UsableUnits);
                var cause = effect.Cause;
                if (lostFte > 0)
                {
                    cause = EventId(date, "teacher_shortage", settings.RegionId);
                    events.Add(new(cause, "teacher_shortage", date, administration, settings.RegionId,
                        "Teacher shortage at school intake",
                        FormattableString.Invariant($"The intake could use {places.UsableUnits:N0} places with the staff available. The funded and physical ceilings at intake were {places.FundedUnits:N0} and {places.PhysicalUnits:N0}."), null));
                }
                schools[index] = new(month, places, admitted, cause);
            }

            if (settings.Healthcare is { } healthcare)
            {
                (double Share, double Capacity)? insurance = _modeled ? HealthPlan(
                    EconomicHistory.OpeningFinance(administration).Insured, previous.PublicServices?.Healthcare?.InsuredShare,
                    previous.HealthCoverage, _regions[index].OpeningUrban ?? .5,
                    operation * clinic * clinicians, payer?.Effect("Healthcare") ?? 0) : null;
                if (insurance != null) enrolment[index] = insurance.Value.Share;
                // Reassign part of the uncommitted service appropriation to
                // contracted care. Capacity, staff and funding remain binding.
                var room = Math.Max(0, 1 - school * schoolShare - clinic * careShare);
                var chronicCare = payer?.Progress?.Care;
                var critical = world.Power?.Countries.GetValueOrDefault(_countryIds[index])?.Restrictions?.Essential ?? 0;
                var chronic = chronicCare == null ? 0 : .36 * chronicCare.Burden + .04 * chronicCare.Treatment;
                var extension = Math.Min(room / Math.Max(.001, careShare), insurance?.Capacity ?? 0);
                var care = AdjustCapacity(Prepare(healthcare, appropriation * (clinic + extension) * (1 - .8 * critical), 0, present * (1 + chronic + .18 * onboarding + 1.15 * agePressure), settings.RegionId,
                    PublicCapacityKind.Healthcare, investment, operation * (clinic + extension),
                    staffingFactor: (player?.MedicalStaff ?? 1) * clinicians * (1 + extension)), randomEvents?.Get("care", index).Factor ?? 1);
                care = WithEfficiency(care, player?.CareEfficiency ?? 0, previous.PublicServices?.Healthcare?.Capacity);
                var pressure = conflict?.GetValueOrDefault(settings.RegionId) ?? default;
                if (payer?.EconomyReport?.Petroleum is { } petroleum)
                    care = AdjustCapacity(care, .4 + .6 * petroleum.Medicine);
                care = care with
                {
                    PhysicalUnits = (int)Math.Floor(care.PhysicalUnits * (1 - Math.Max(pressure.TreatmentLoss, InfrastructureLedger.Services(previous)))),
                    Demand = (int)Math.Min(int.MaxValue, (long)care.Demand + pressure.ExtraCareDemand + Math.Round(care.Demand *
                        ((previous.District?.HealthBurden ?? 0) + (relief?.GetValueOrDefault(_countryIds[index])?.CarePressure(date) ?? 0))))
                };
                capacity[index] = care;
                local[index] = Math.Min(care.Demand, care.UsableUnits);
                available[index] = care.UsableUnits - local[index];
                demand[index] = care.Demand - local[index];
            }
        }

        var routes = _referralRoutes;
        double[]? normal = null;
        var causes = new Dictionary<int, string>();
        if (connectionShockEnabled && (_modeled || restriction != null))
        {
            for (var i = 0; i < routes.Length; i++)
            {
                var route = routes[i];
                var loss = restriction == null
                    ? Math.Max(RegionalDisruption.Travel(world.Regions[route.From]), RegionalDisruption.Travel(world.Regions[route.To]))
                    : i == _restrictedRoute ? restriction.LostShare : 0;
                if (loss <= 0 || route.Capacity <= 0) continue;
                if (normal == null)
                {
                    normal = Allocate(_referralRoutes, (double[])available.Clone(), (double[])demand.Clone());
                    routes = (CapacitatedLink[])_referralRoutes.Clone();
                }
                routes[i] = route with { Capacity = Math.Floor(route.Capacity * (1 - loss)) };
                var residence = _regions[route.To].Id;
                if (causes.ContainsKey(route.To)) continue;
                var cause = EventId(date, "healthcare_connection_restricted", residence);
                causes.Add(route.To, cause);
                events.Add(new(cause, "healthcare_connection_restricted", date, Authority(route.To)?.Id ?? _countryIds[route.To], residence,
                    "Connection to healthcare restricted",
                    FormattableString.Invariant($"The connection's monthly care referral capacity fell from {route.Capacity:N0} to {routes[i].Capacity:N0}."),
                    null));
            }
        }

        var flows = Allocate(routes, available, demand);
        var incoming = new long[_regions.Length];
        var treatedAway = new long[_regions.Length];
        var normalAway = new long[_regions.Length];
        var referrals = ImmutableArray.CreateBuilder<HealthcareReferral>(routes.Length);
        for (var index = 0; index < routes.Length; index++)
        {
            var route = routes[index];
            var configured = _definition.HealthcareLinks[index];
            var treated = WholeUnits(flows[index]);
            incoming[route.From] += treated;
            treatedAway[route.To] += treated;
            if (normal is not null)
            {
                normalAway[route.To] += WholeUnits(normal[index]);
            }
            referrals.Add(new(configured.ResidenceRegionId, configured.ProviderRegionId, (int)route.Capacity,
                configured.TravelMinutes, treated));
        }

        var reports = new RegionalPublicServices?[_regions.Length];
        foreach (var (index, settings) in _profiles)
        {
            HealthcareMonth? care = null;
            if (capacity[index] is { } health)
            {
                var cause = randomEvents?.Get("care", index).Cause ?? conflict?.GetValueOrDefault(settings.RegionId).CauseId ??
                    relief?.GetValueOrDefault(_countryIds[index])?.EventId;
                if (causes.TryGetValue(index, out var routeCause) && normalAway[index] > treatedAway[index])
                {
                    cause = EventId(date, "healthcare_referrals_lost", settings.RegionId);
                    events.Add(new(cause, "healthcare_referrals_lost", date, Authority(index)?.Id ?? _countryIds[index], settings.RegionId,
                        "Fewer referrals completed",
                        FormattableString.Invariant($"Residents received {normalAway[index] - treatedAway[index]:N0} fewer treatments outside their region. Local staffing and funded capacity stayed the same."),
                        routeCause));
                }
                care = new(month, health, local[index], treatedAway[index], incoming[index], cause)
                {
                    InsuredShare = enrolment.TryGetValue(index, out var share) ? share : null,
                    CareQuality = _modeled ?
                        Math.Clamp(.36 + .28 * world.Regions[index].Technology +
                            .19 * Math.Min(1, health.StaffedUnits / Math.Max(1d, health.Demand)) +
                            .17 * Math.Min(1, health.FundedUnits / Math.Max(1d, health.Demand)), 0, 1) : null
                };
            }
            reports[index] = new(schools[index], care);
        }
        return new(reports, new(referrals.MoveToImmutable()), events.ToImmutable());
    }

    private static double[] Allocate(CapacitatedLink[] routes, double[] available, double[] demand) =>
        CapacityAllocator.Allocate(routes, available, demand, new double[demand.Length], new double[available.Length]);

    private static long WholeUnits(double value) => (long)Math.Floor(Math.BitIncrement(value));

    internal static (double Share, double Capacity) HealthPlan(double? initial, double? enrolled,
        double coverage, double urban, double funding, double policy)
    {
        // Insurance is an entitlement stock. Interrupted service reduces renewals
        // gradually, even though the capacity to treat patients can fall at once.
        var start = initial ?? Math.Clamp(.12 + .58 * coverage + .20 * urban, .05, .95);
        var previous = enrolled ?? Math.Clamp(start + .24 * (urban - .315) *
            Math.Clamp((.95 - start) / .28, 0, 1), .02, .995);
        var resources = Math.Clamp(funding, 0, 1.2);
        var target = Math.Clamp(.25 + .45 * resources + .24 * coverage + .16 * policy, .05, .995);
        var speed = target > previous ? .035 * resources : .012;
        var share = Math.Clamp(previous + speed * (target - previous), 0, 1);
        var capacity = .06 * Math.Clamp((share - .7) / .28, 0, 1) + .54 * Math.Max(0, share - start);
        return (share, Math.Min(.18, capacity) * Math.Min(1, resources));
    }

    // Coverage changes affect how many people can use the existing time,
    // premises and appropriation. A closed site or unpaid service stays closed.
    // Measured staff and money remain separate from throughput.
    // A coverage point is a share of demand, not a percent of existing seats.
    // Turn the change into whole visits or admissions once at the bottleneck.
    // Carry only the rounding difference into the next month (or school intake).
    internal static ServiceCapacity WithEfficiency(ServiceCapacity capacity, double change, ServiceCapacity? previous)
    {
        if (Math.Abs(change) < 1e-12) return capacity;
        var carry = previous?.EfficiencyRemainder ?? 0;
        var usable = capacity.UsableUnits;
        if (capacity.Demand <= 0 || usable <= 0)
            return carry == 0 ? capacity : capacity with { EfficiencyRemainder = carry };

        // Efficiency alone cannot more than double available throughput. Lost
        // funding, missing staff and closed facilities never earn a backlog.
        var work = Math.Clamp(change * capacity.Demand, -usable, usable) + carry;
        var extra = Math.Clamp(Math.Round(work), -usable, usable);
        var factor = extra / usable;
        int Places(int units) => (int)Math.Clamp(units + Math.Round(units * factor), 0, int.MaxValue);
        return capacity with
        {
            PhysicalUnits = Places(capacity.PhysicalUnits),
            FundedUnits = Places(capacity.FundedUnits),
            EfficiencyChange = factor,
            EfficiencyRemainder = work - extra
        };
    }

    private static ServiceCapacity AdjustCapacity(ServiceCapacity capacity, double factor) =>
        factor == 1 ? capacity : capacity with
        {
            PhysicalUnits = (int)Math.Min(int.MaxValue, Math.Floor(capacity.PhysicalUnits * factor)),
            FundedUnits = (int)Math.Min(int.MaxValue, Math.Floor(capacity.FundedUnits * factor)),
            StaffFte = capacity.StaffFte * factor,
        };

    // Overhead stays fixed until funding falls below a quarter of normal.
    // In an emergency, part of the site can close to keep one fifth of the
    // paid budget available for care or teaching. Staff and site limits apply.
    internal static double ServiceCoverage(double contracted, MonthlyAccounts? settled) =>
        settled is { ContractOrders: > 0 }
            ? 1 - contracted * (1 - Math.Clamp(settled.ContractServices / settled.ContractOrders, 0, 1))
            : 1;

    internal static double OperatingCapacity(double realFunding)
    {
        var overhead = Math.Min(.20, .80 * realFunding);
        return Math.Clamp((realFunding - overhead) / .80, 0, 1.25);
    }

    private static double ReferenceFunding(CountryDefinition country) =>
        country.Fiscal is { CivilPurchasesShare: > 0 } fiscal ? fiscal.CivilPurchasesShare / .20 : 1;

    // The opening demand already represents an admission cohort, including normal survival.
    // Before the first simulated birth year reaches school, use the same opening cohort
    // for each year. Moves, displacement and population interventions affect it immediately.
    internal static double IntakeScale(RegionalVitalBalance? balance, int year, double present, long opening)
    {
        if (balance == null || opening <= 0) return present;
        var entrants = balance.BirthCohorts?.FirstOrDefault(c => c.Year == year - 6);
        var natural = balance.TotalBirths - balance.TotalOrdinaryDeaths;
        var residents = present - (natural - (entrants?.NaturalBalanceAtBirth ?? 0)) / (double)opening;
        return Math.Max(0, residents * (entrants?.RelativeBirthRate ?? 1));
    }

    private static ServiceCapacity Prepare(ServiceCapacityDefinition settings, double appropriation, double lostFte, double presence,
        string region, PublicCapacityKind kind, PublicInvestmentModel.Month? investment, double operationShare,
        double buildingFactor = 1, double staffingFactor = 1)
    {
        var physical = investment?.AddedCapacity(region, kind) ?? 0;
        var operation = investment?.OperatingService(region, kind) ?? default;
        var condition = investment?.Condition(region, kind) ?? 1;
        var staff = (settings.StaffFte - lostFte) + Math.Ceiling(operation.Capacity * 1000 / settings.UnitsPerFte) / 1000;
        var funded = (int)Math.Min(int.MaxValue, Math.Round(settings.FundedUnits * operationShare) + operation.Capacity);
        return new((int)Math.Min(int.MaxValue, Math.Round(settings.Demand * presence)), funded,
            (int)Math.Min(int.MaxValue, (settings.PhysicalUnits + physical) * condition * buildingFactor), staff * staffingFactor, settings.UnitsPerFte,
            appropriation * settings.PublicBudgetShare + operation.Funding);
    }

    private static string EventId(DateOnly date, string type, string region) =>
        FormattableString.Invariant($"{date:yyyy-MM-dd}/{type}/{region}");
}
