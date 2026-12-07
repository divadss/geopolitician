using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

public static class ScenarioLoader
{
    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web);

    public static Scenario Load(string path)
    {
        using var stream = File.OpenRead(path);
        var scenario = JsonSerializer.Deserialize<Scenario>(stream, JsonOptions)
            ?? throw new InvalidDataException("A scenario is required.");
        Validate(scenario);
        return scenario;
    }

    private static void Validate(Scenario scenario)
    {
        if (scenario.Version != 1 || scenario.Countries.IsDefaultOrEmpty || scenario.Currencies.IsDefaultOrEmpty
            || scenario.EnergyLinks.IsDefault || scenario.Start.Day != 1 || scenario.Start.Year >= 9999)
        {
            throw new InvalidDataException("The scenario version, dates or required collections are invalid.");
        }

        var countries = scenario.Countries.ToDictionary(country => country.Id, StringComparer.Ordinal);
        var currencyIds = scenario.Currencies.Select(currency => currency.Id).ToHashSet(StringComparer.Ordinal);
        if (currencyIds.Count != scenario.Currencies.Length
            || scenario.Currencies.Any(currency => currency.ReferenceRate < 0 || currency.UnitsPerDollar <= 0))
        {
            throw new InvalidDataException("Currency definitions must be unique and have positive exchange rates.");
        }

        if (scenario.Countries.Any(country => country.Regions.IsDefaultOrEmpty || !currencyIds.Contains(country.CurrencyId)
            || country.IncomeTaxRate is < 0 or >= 1 || country.SalesTaxRate is < 0 or >= 1
            || country.OpeningDebtMillions < 0)
            || currencyIds.Any(id => !scenario.Countries.Any(country => country.CurrencyId == id)))
        {
            throw new InvalidDataException("Country taxes, territorial data or currency assignments are invalid.");
        }

        foreach (var country in scenario.Countries)
        {
            if (country.ElectionLaw is { } law)
            {
                ValidateElectionLaw(law, scenario.Start);
            }
        }

        var regions = scenario.Countries.SelectMany(country => country.Regions)
            .ToDictionary(region => region.Id, StringComparer.Ordinal);
        if (regions.Values.Any(region => region.Population <= 0 || region.AreaKm2 <= 0
            || region.MonthlyOutputMillions <= 0 || region.IndustrialShare is < 0 or > 0.97
            || region.OpeningEnergyStock < 0 || region.EnergyProduction < 0 || region.EssentialEnergy < 0
            || region.IndustrialEnergy < 0))
        {
            throw new InvalidDataException("Regional calibration values are out of range.");
        }

        if (scenario.EnergyLinks.Any(link => link.FromRegionId == link.ToRegionId || link.MonthlyUnits <= 0
            || !regions.ContainsKey(link.FromRegionId) || !regions.ContainsKey(link.ToRegionId))
            || scenario.EnergyLinks.GroupBy(link => link.FromRegionId)
                .Any(group => group.Sum(link => link.MonthlyUnits) > regions[group.Key].EnergyProduction))
        {
            throw new InvalidDataException("Energy shipment exceeds supply or has an invalid endpoint.");
        }

        if (scenario.Shock is { } shock && (!countries.ContainsKey(shock.SourceCountryId)
            || shock.Start < scenario.Start || shock.End <= shock.Start || shock.LostShare is < 0 or > 1
            || shock.Start.Day != 1 || shock.End.Day != 1 || shock.End.Year >= 9999))
        {
            throw new InvalidDataException("The energy shock has an invalid time window or source.");
        }

        if (scenario.FoodMarket is { } foodMarket)
        {
            ValidateFoodMarket(foodMarket, scenario.Start, regions);
        }
        if (scenario.Tourism is { } tourism)
        {
            ValidateTourism(tourism, scenario.Start, regions);
        }
        if (scenario.PublicServices is { } publicServices)
        {
            var owners = scenario.Countries.SelectMany(country =>
                    country.Regions.Select(region => (RegionId: region.Id, CountryId: country.Id)))
                .ToDictionary(item => item.RegionId, item => item.CountryId, StringComparer.Ordinal);
            ValidatePublicServices(publicServices, scenario.Start, owners);
        }
        if (scenario.CivilTransport is { } civilTransport)
        {
            ValidateCivilTransport(civilTransport, scenario, regions);
        }
    }

    private static void ValidateElectionLaw(ElectionLaw law, DateOnly start)
    {
        if (string.IsNullOrWhiteSpace(law.Chamber) || law.TermYears is < 1 or > 12 ||
            law.PreviousElection >= start || law.FirstElection <= start || law.FirstElection.Year >= 9999 ||
            !Enum.IsDefined(law.PollingWeekday) || law.PollingWeek is < 1 or > 4 ||
            !IsHistoricalSource(law.LawSource) || !IsHistoricalSource(law.ElectionSource))
        {
            throw new InvalidDataException("A historical election law requires a sourced date, term and polling schedule.");
        }

        var previous = start;
        foreach (var amendment in law.Amendments ?? [])
        {
            if (amendment.EffectiveDate <= previous || amendment.EffectiveDate == DateOnly.MaxValue || amendment.TermYears is < 1 or > 12)
            {
                throw new InvalidDataException("Election law amendments must be in effective-date order and have a valid term.");
            }
            previous = amendment.EffectiveDate;
        }
    }

    private static bool IsHistoricalSource(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps;

    private static void ValidateCivilTransport(CivilTransportDefinition transport, Scenario scenario,
        Dictionary<string, RegionDefinition> regions)
    {
        if (transport.Terminals.IsDefaultOrEmpty || transport.Connections.IsDefaultOrEmpty ||
            transport.Terminals.Any(terminal => string.IsNullOrEmpty(terminal.Id) || string.IsNullOrWhiteSpace(terminal.Name)
                || terminal.Mode is not ("port" or "airport") || string.IsNullOrEmpty(terminal.RegionId)
                || !regions.ContainsKey(terminal.RegionId)
                || !double.IsFinite(terminal.Longitude) || terminal.Longitude is < -180 or > 180
                || !double.IsFinite(terminal.Latitude) || terminal.Latitude is < -85 or > 85
                || terminal.MonthlyCapacity is not { } capacity || !Nonnegative(capacity.Passengers)
                || capacity.Passengers != Math.Floor(capacity.Passengers) || capacity.Passengers > int.MaxValue
                || !Nonnegative(capacity.Energy) || !Nonnegative(capacity.Food))
            || transport.Terminals.Select(terminal => terminal.Id).Distinct(StringComparer.Ordinal).Count() != transport.Terminals.Length)
        {
            throw new InvalidDataException("Civil terminals require unique IDs, known regions and valid mode capacities.");
        }

        var terminals = transport.Terminals.ToDictionary(terminal => terminal.Id, StringComparer.Ordinal);
        var boundRoutes = new HashSet<(string Traffic, string From, string To)>();
        foreach (var connection in transport.Connections)
        {
            if (string.IsNullOrEmpty(connection.FromTerminalId) || string.IsNullOrEmpty(connection.ToTerminalId) ||
                !terminals.TryGetValue(connection.FromTerminalId, out var from)
                || !terminals.TryGetValue(connection.ToTerminalId, out var to)
                || from.Mode != to.Mode || from.Id == to.Id || !boundRoutes.Add((connection.Traffic, from.RegionId, to.RegionId))
                || !MatchesRoute(scenario, connection.Traffic, from, to))
            {
                throw new InvalidDataException("A terminal connection must bind one distinct, compatible transport route.");
            }
        }

        if (transport.Disruption is { } disruption && (!ValidServiceMonth(disruption.Month, scenario.Start)
            || string.IsNullOrEmpty(disruption.TerminalId) || !terminals.ContainsKey(disruption.TerminalId)
            || !transport.Connections.Any(connection => disruption.TerminalId == connection.FromTerminalId
                || disruption.TerminalId == connection.ToTerminalId)
            || !double.IsFinite(disruption.LostShare) || disruption.LostShare is <= 0 or > 1))
        {
            throw new InvalidDataException("A terminal disruption requires a connected terminal and a valid month.");
        }
    }

    private static bool Nonnegative(double value) => double.IsFinite(value) && value >= 0;

    private static bool MatchesRoute(Scenario scenario, string traffic, CivilTerminal from, CivilTerminal to) =>
        traffic switch
        {
            "energy" => from.Mode == "port" && from.MonthlyCapacity.Energy > 0 && to.MonthlyCapacity.Energy > 0
                && scenario.EnergyLinks.Count(link => link.FromRegionId == from.RegionId && link.ToRegionId == to.RegionId) == 1,
            "food" => from.MonthlyCapacity.Food > 0 && to.MonthlyCapacity.Food > 0
                && scenario.FoodMarket?.Links.Count(link => link.FromRegionId == from.RegionId && link.ToRegionId == to.RegionId) == 1,
            "passengers" => from.MonthlyCapacity.Passengers > 0 && to.MonthlyCapacity.Passengers > 0
                && scenario.Tourism?.Links.Count(link => link.FromRegionId == from.RegionId && link.ToRegionId == to.RegionId
                    && link.Mode == (from.Mode == "airport" ? "air" : "sea")) == 1,
            _ => false
        };

    private static void ValidatePublicServices(PublicServicesDefinition services, DateOnly start,
        Dictionary<string, string> owners)
    {
        if (services.AdmissionMonth is < 1 or > 12 || services.Regions.IsDefaultOrEmpty || services.HealthcareLinks.IsDefault ||
            services.Regions.Any(region => string.IsNullOrEmpty(region.RegionId) || !owners.ContainsKey(region.RegionId)
                || (region.Education is null && region.Healthcare is null)
                || !ValidCapacity(region.Education) || !ValidCapacity(region.Healthcare)
                || (region.Education?.PublicBudgetShare ?? 0) + (region.Healthcare?.PublicBudgetShare ?? 0) > 1)
            || services.Regions.Select(region => region.RegionId).Distinct(StringComparer.Ordinal).Count() != services.Regions.Length)
        {
            throw new InvalidDataException("Public services require valid regional profiles and budget shares.");
        }

        var profiles = services.Regions.ToDictionary(region => region.RegionId, StringComparer.Ordinal);
        if (services.HealthcareLinks.Any(link => string.IsNullOrEmpty(link.ResidenceRegionId) || string.IsNullOrEmpty(link.ProviderRegionId)
            || link.ResidenceRegionId == link.ProviderRegionId
            || !profiles.TryGetValue(link.ResidenceRegionId, out var residence) || residence.Healthcare is null
            || !profiles.TryGetValue(link.ProviderRegionId, out var provider) || provider.Healthcare is null
            || owners[link.ResidenceRegionId] != owners[link.ProviderRegionId] || link.MonthlyCapacity <= 0 || link.TravelMinutes <= 0)
            || services.HealthcareLinks.Select(link => (link.ResidenceRegionId, link.ProviderRegionId)).Distinct().Count()
                != services.HealthcareLinks.Length)
        {
            throw new InvalidDataException("Healthcare referral links require distinct domestic regions and positive capacities and travel times.");
        }

        if (services.SchoolStaffShortage is { } staff && (!ValidServiceMonth(staff.Month, start) ||
            staff.Month.Month != services.AdmissionMonth || string.IsNullOrEmpty(staff.RegionId)
            || !profiles.TryGetValue(staff.RegionId, out var profile) || profile.Education is null
            || !double.IsFinite(staff.UnavailableFte) || staff.UnavailableFte <= 0 || staff.UnavailableFte > profile.Education.StaffFte))
        {
            throw new InvalidDataException("A school staff shortage must reference an intake month and available teaching staff.");
        }

        if (services.HealthcareRestriction is { } restriction && (!ValidServiceMonth(restriction.Month, start)
            || !double.IsFinite(restriction.LostShare) || restriction.LostShare is <= 0 or > 1
            || !services.HealthcareLinks.Any(link => link.ResidenceRegionId == restriction.ResidenceRegionId
                && link.ProviderRegionId == restriction.ProviderRegionId)))
        {
            throw new InvalidDataException("A healthcare restriction requires a known connection and a valid month.");
        }
    }

    private static bool ValidServiceMonth(DateOnly month, DateOnly start) =>
        month.Day == 1 && month >= start && month.Year < 9999;

    private static bool ValidCapacity(ServiceCapacityDefinition? capacity) =>
        capacity is null || (capacity.Demand >= 0 && capacity.FundedUnits >= 0 && capacity.PhysicalUnits >= 0
            && double.IsFinite(capacity.StaffFte) && capacity.StaffFte is >= 0 and <= int.MaxValue
            && capacity.UnitsPerFte > 0 && double.IsFinite(capacity.PublicBudgetShare)
            && capacity.PublicBudgetShare is >= 0 and <= 1 && (capacity.PublicBudgetShare > 0 || capacity.FundedUnits == 0));

    private static void ValidateTourism(TourismDefinition tourism, DateOnly start,
        Dictionary<string, RegionDefinition> regions)
    {
        if (tourism.Destinations.IsDefaultOrEmpty || tourism.Links.IsDefaultOrEmpty ||
            tourism.Destinations.Any(item => string.IsNullOrEmpty(item.RegionId) || !regions.ContainsKey(item.RegionId)
                || item.Beds < 0 || !double.IsFinite(item.OvernightSpendUsd) || item.OvernightSpendUsd <= 0
                || !double.IsFinite(item.DaySpendUsd) || item.DaySpendUsd <= 0
                || !double.IsFinite(item.VisitorServiceShare) || item.VisitorServiceShare is <= 0 or > 1
                || item.SeasonWeights.IsDefault || item.SeasonWeights.Length != 12
                || item.SeasonWeights.Any(weight => !double.IsFinite(weight) || weight < 0)
                || Math.Abs(item.SeasonWeights.Sum() - 1) > 1e-10)
            || tourism.Destinations.Select(item => item.RegionId).Distinct(StringComparer.Ordinal).Count() != tourism.Destinations.Length)
        {
            throw new InvalidDataException("Tourism destinations require valid capacities, prices and seasonal weights.");
        }

        var destinations = tourism.Destinations.Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
        if (tourism.Links.Any(link => string.IsNullOrEmpty(link.FromRegionId) || string.IsNullOrEmpty(link.ToRegionId)
                || link.FromRegionId == link.ToRegionId || !regions.ContainsKey(link.FromRegionId)
                || !destinations.Contains(link.ToRegionId) || link.Mode is not ("air" or "road" or "sea")
                || link.MonthlyCapacity <= 0 || !double.IsFinite(link.AnnualOvernightDemand) || link.AnnualOvernightDemand < 0
                || !double.IsFinite(link.AnnualDayDemand) || link.AnnualDayDemand < 0 || link.NightsPerStay is < 1 or > 365)
            || tourism.Links.Select(link => (link.FromRegionId, link.ToRegionId)).Distinct().Count() != tourism.Links.Length)
        {
            throw new InvalidDataException("Passenger routes require unique endpoints, a supported mode and valid demand.");
        }

        if (tourism.Restriction is { } restriction && (restriction.Month.Day != 1 || restriction.Month < start
            || restriction.Month.Year >= 9999 || !double.IsFinite(restriction.LostShare) || restriction.LostShare is <= 0 or > 1
            || !tourism.Links.Any(link => link.FromRegionId == restriction.FromRegionId && link.ToRegionId == restriction.ToRegionId)))
        {
            throw new InvalidDataException("A passenger restriction requires a known route and a valid month.");
        }
    }

    private static void ValidateFoodMarket(FoodMarketDefinition market, DateOnly start,
        Dictionary<string, RegionDefinition> regions)
    {
        if (!double.IsFinite(market.ReferencePriceUsd) || market.ReferencePriceUsd <= 0 ||
            market.Regions.IsDefaultOrEmpty || market.Links.IsDefault ||
            market.Regions.Any(profile => string.IsNullOrEmpty(profile.RegionId) || !regions.ContainsKey(profile.RegionId)
                || !double.IsFinite(profile.MonthlyDemand) || profile.MonthlyDemand <= 0
                || !double.IsFinite(profile.AnnualHarvest) || profile.AnnualHarvest < 0
                || profile.HarvestMonth is < 1 or > 12
                || !double.IsFinite(profile.OpeningStock) || profile.OpeningStock < 0) ||
            market.Regions.Select(profile => profile.RegionId).Distinct(StringComparer.Ordinal).Count() != market.Regions.Length)
        {
            throw new InvalidDataException("The staple-food market has invalid prices or regional profiles.");
        }

        var profiles = market.Regions.ToDictionary(profile => profile.RegionId, StringComparer.Ordinal);
        if (market.Links.Any(link => string.IsNullOrEmpty(link.FromRegionId) || string.IsNullOrEmpty(link.ToRegionId)
            || link.FromRegionId == link.ToRegionId || !profiles.ContainsKey(link.FromRegionId)
            || !profiles.ContainsKey(link.ToRegionId) || !double.IsFinite(link.MonthlyCapacity) || link.MonthlyCapacity <= 0)
            || market.Links.Select(link => (link.FromRegionId, link.ToRegionId)).Distinct().Count() != market.Links.Length)
        {
            throw new InvalidDataException("Food routes must have valid, unique endpoints and positive capacities.");
        }

        if (market.Shortfall is { } shortfall &&
            (string.IsNullOrEmpty(shortfall.RegionId) || !profiles.TryGetValue(shortfall.RegionId, out var producer)
            || producer.AnnualHarvest == 0 || producer.HarvestMonth != shortfall.Month.Month
            || shortfall.Month.Day != 1 || shortfall.Month < start || shortfall.Month.Year >= 9999
            || !double.IsFinite(shortfall.LostShare) || shortfall.LostShare is <= 0 or > 1))
        {
            throw new InvalidDataException("The harvest shortfall must reference a producer's harvest month.");
        }
    }
}
