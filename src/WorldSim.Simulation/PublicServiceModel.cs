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
    private readonly RegionDefinition[] _regions;
    private readonly int _restrictedRoute;

    public PublicServiceModel(Scenario scenario, PublicServicesDefinition definition, IReadOnlyDictionary<string, int> regionIndex)
    {
        _definition = definition with
        {
            HealthcareLinks = [.. definition.HealthcareLinks.Where(item => regionIndex.ContainsKey(item.ProviderRegionId) &&
                regionIndex.ContainsKey(item.ResidenceRegionId))]
        };
        _profiles = [.. definition.Regions.Where(item => regionIndex.ContainsKey(item.RegionId)).Select(item => (regionIndex[item.RegionId], item))];
        _regions = [.. scenario.Countries.SelectMany(country => country.Regions)];
        _countryIds = [.. scenario.Countries.SelectMany(country => country.Regions.Select(_ => country.Id))];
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
        PublicInvestmentModel.Month? investment = null, double[]? fiscalFunding = null, RandomEventMonth? randomEvents = null)
    {
        var date = month.AddMonths(1);
        var staffing = staffingShockEnabled && _definition.SchoolStaffShortage?.Month == month ? _definition.SchoolStaffShortage : null;
        var restriction = connectionShockEnabled && _restrictedRoute >= 0 && _definition.HealthcareRestriction?.Month == month
            ? _definition.HealthcareRestriction : null;
        var capacity = new ServiceCapacity?[_regions.Length];
        var schools = new SchoolIntake?[_regions.Length];
        var local = new long[_regions.Length];
        var available = new double[_regions.Length];
        var demand = new double[_regions.Length];
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var preschool = (world.Security?.VitalBalances ?? []).ToDictionary(balance => balance.RegionId, balance => balance.ChildrenBelow(6));

        foreach (var (index, settings) in _profiles)
        {
            var previous = world.Regions[index];
            var present = 1 + (double)(presence?.GetValueOrDefault(settings.RegionId) ?? 0) / _regions[index].Population;
            var appropriation = Economy.PublicServiceBudget(_regions[index].MonthlyOutputMillions, previous.PriceIndex) *
                (fiscalFunding?[index] ?? 1);
            schools[index] = previous.PublicServices?.Education;
            if (settings.Education is { } education && month.Month == (settings.AdmissionMonth ?? _definition.AdmissionMonth))
            {
                var lostFte = staffing?.RegionId == settings.RegionId ? staffing.UnavailableFte : 0;
                var effect = randomEvents?.Get("school", index) ?? default;
                var schoolPopulation = present - (double)preschool.GetValueOrDefault(settings.RegionId) / _regions[index].Population;
                var places = AdjustCapacity(Prepare(education, appropriation, lostFte, schoolPopulation, settings.RegionId,
                    PublicCapacityKind.Education, investment), effect.Factor * (1 + (previous.District?.Assistance ?? 0)));
                var admitted = Math.Min(places.Demand, places.UsableUnits);
                var cause = effect.Cause;
                if (lostFte > 0)
                {
                    cause = EventId(date, "teacher_shortage", settings.RegionId);
                    events.Add(new(cause, "teacher_shortage", date, _countryIds[index], settings.RegionId,
                        "Teacher shortage at school intake",
                        FormattableString.Invariant($"The intake could use {places.UsableUnits:N0} places with the staff available. The funded and physical ceilings at intake were {places.FundedUnits:N0} and {places.PhysicalUnits:N0}."), null));
                }
                schools[index] = new(month, places, admitted, cause);
            }

            if (settings.Healthcare is { } healthcare)
            {
                var care = AdjustCapacity(Prepare(healthcare, appropriation, 0, present, settings.RegionId,
                    PublicCapacityKind.Healthcare, investment), randomEvents?.Get("care", index).Factor ?? 1);
                var pressure = conflict?.GetValueOrDefault(settings.RegionId) ?? default;
                care = care with
                {
                    PhysicalUnits = (int)Math.Floor(care.PhysicalUnits * (1 - pressure.TreatmentLoss)),
                    Demand = (int)Math.Min(int.MaxValue, (long)care.Demand + pressure.ExtraCareDemand + Math.Round(care.Demand * (previous.District?.HealthBurden ?? 0)))
                };
                capacity[index] = care;
                local[index] = Math.Min(care.Demand, care.UsableUnits);
                available[index] = care.UsableUnits - local[index];
                demand[index] = care.Demand - local[index];
            }
        }

        var routes = _referralRoutes;
        double[]? normal = null;
        string? routeCause = null;
        if (restriction is not null)
        {
            normal = Allocate(_referralRoutes, (double[])available.Clone(), (double[])demand.Clone());
            routes = (CapacitatedLink[])_referralRoutes.Clone();
            var link = routes[_restrictedRoute];
            routes[_restrictedRoute] = link with { Capacity = Math.Floor(link.Capacity * (1 - restriction.LostShare)) };
            routeCause = EventId(date, "healthcare_connection_restricted", restriction.ResidenceRegionId);
            events.Add(new(routeCause, "healthcare_connection_restricted", date, _countryIds[link.To], restriction.ResidenceRegionId,
                "Connection to healthcare restricted",
                FormattableString.Invariant($"The connection's monthly care referral capacity fell from {link.Capacity:N0} to {routes[_restrictedRoute].Capacity:N0}."),
                null));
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
                var cause = randomEvents?.Get("care", index).Cause ?? conflict?.GetValueOrDefault(settings.RegionId).CauseId;
                if (routeCause is not null && normalAway[index] > treatedAway[index])
                {
                    cause = EventId(date, "healthcare_referrals_lost", settings.RegionId);
                    events.Add(new(cause, "healthcare_referrals_lost", date, _countryIds[index], settings.RegionId,
                        "Fewer referrals completed",
                        FormattableString.Invariant($"Residents received {normalAway[index] - treatedAway[index]:N0} fewer treatments outside their region. Local staffing and funded capacity stayed the same."),
                        routeCause));
                }
                care = new(month, health, local[index], treatedAway[index], incoming[index], cause);
            }
            reports[index] = new(schools[index], care);
        }
        return new(reports, new(referrals.MoveToImmutable()), events.ToImmutable());
    }

    private static double[] Allocate(CapacitatedLink[] routes, double[] available, double[] demand) =>
        CapacityAllocator.Allocate(routes, available, demand, new double[demand.Length], new double[available.Length]);

    private static long WholeUnits(double value) => (long)Math.Floor(Math.BitIncrement(value));

    private static ServiceCapacity AdjustCapacity(ServiceCapacity capacity, double factor) =>
        factor == 1 ? capacity : capacity with
        {
            PhysicalUnits = (int)Math.Min(int.MaxValue, Math.Floor(capacity.PhysicalUnits * factor)),
            FundedUnits = (int)Math.Min(int.MaxValue, Math.Floor(capacity.FundedUnits * factor)),
            StaffFte = capacity.StaffFte * factor,
        };

    private static ServiceCapacity Prepare(ServiceCapacityDefinition settings, double appropriation, double lostFte, double presence,
        string region, PublicCapacityKind kind, PublicInvestmentModel.Month? investment)
    {
        var physical = investment?.AddedCapacity(region, kind) ?? 0;
        var operation = investment?.OperatingService(region, kind) ?? default;
        var condition = investment?.Condition(region, kind) ?? 1;
        var staff = (settings.StaffFte - lostFte) + Math.Ceiling(operation.Capacity * 1000 / settings.UnitsPerFte) / 1000;
        return new((int)Math.Min(int.MaxValue, Math.Round(settings.Demand * presence)), (int)(settings.FundedUnits + operation.Capacity),
            (int)((settings.PhysicalUnits + physical) * condition), staff, settings.UnitsPerFte,
            appropriation * settings.PublicBudgetShare + operation.Funding);
    }

    private static string EventId(DateOnly date, string type, string region) =>
        FormattableString.Invariant($"{date:yyyy-MM-dd}/{type}/{region}");
}
