using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static partial class HistoricalCoverage
{
    private static readonly JsonSerializerOptions Options = new(ScenarioLoader.JsonOptions) { WriteIndented = true };
    private static readonly string[] PhysicalLayers = ["climate", "land-cover"];
    private static readonly string[] CrimeanRegions = ["UA-43", "UA-40"];
    private static readonly string[] OpeningRegionalGdpCountries =
        ["AUT", "BGR", "BRA", "CAN", "CZE", "DEU", "ESP", "FIN", "HRV", "JPN", "LTU", "POL", "ROU", "RUS", "SVK", "SWE", "TUR", "USA"];
    private static readonly string[] AdditionalMonetaryChanges = ["GRC", "AND", "MCO", "KOS", "SMR", "VAT", "TLS"];
    private static readonly string[] OpeningAdministrationAreas = ["KOS", "TLS", "PSX", "PS-WBK", "PS-GZZ", "SAH", "SDS"];
    private const string CensusAllocation = "Census regional share reconciled to national population";
    private const string EstimateAllocation = "Published regional population share reconciled to national population";

    public static JsonObject RefreshStatistics(Scenario scenario, JsonElement benchmark, string fingerprint)
    {
        var catalog = JsonNode.Parse(benchmark.GetRawText())!.AsObject();
        if (catalog["opening"]?.GetValue<string>() != scenario.Start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            throw new InvalidDataException("The statistical benchmarks must cover the opening date.");
        var rows = catalog["countries"]!.AsObject();
        var rates = scenario.Currencies.ToDictionary(currency => currency.Id, currency => currency.UnitsPerDollar);
        foreach (var country in scenario.Countries)
        {
            var row = rows[country.Id]?.AsObject() ?? throw new InvalidDataException($"Missing statistical benchmarks for {country.Id}.");
            var population = country.Regions.Sum(region => region.Population);
            var regional = country.Regions.Select(region => (region.Population, Stats: region.Opening ?? country.Opening ?? OpeningStatistics.Default)).ToArray();
            var labor = regional.Sum(item => item.Population * item.Stats.LaborForceShare);
            var rate = rates[country.CurrencyId];
            var output = country.Regions.Sum(region => region.MonthlyOutputMillions) * 12_000_000;
            Update("population", population);
            Update("areaKm2", country.Regions.Sum(region => region.AreaKm2));
            Update("annualOutputUsd", output / rate);
            Update("employment", regional.Sum(item => item.Population * item.Stats.LaborForceShare * item.Stats.Employment) / labor);
            Update("laborForceShare", labor / population);
            Update("purchasingPower", Weighted(stats => stats.PurchasingPower));
            Update("satisfaction", Weighted(stats => stats.Satisfaction));
            Update("educationCoverage", Weighted(stats => stats.EducationCoverage));
            Update("healthCoverage", Weighted(stats => stats.HealthCoverage));
            Update("industrialShare", country.Regions.Sum(region => region.IndustrialShare * region.Population) / population);
            Update("exchangeRate", rate);
            Update("debtShare", country.OpeningDebtMillions * 1_000_000 / output);

            double Weighted(Func<OpeningStatistics, double> selector) =>
                regional.Sum(item => item.Population * selector(item.Stats)) / population;

            void Update(string key, double actual)
            {
                var comparison = row[key]!.AsObject();
                comparison["opening"] = double.Parse(actual.ToString("G10", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
                comparison["quality"] = comparison["reference"] is { } reference
                    ? Math.Abs(actual - reference.GetValue<double>()) <= Math.Max(1e-8, Math.Abs(reference.GetValue<double>()) * 0.00005)
                        ? "Matches period reference" : "Differs from period reference"
                    : "No matching period observation in this extract";
            }
        }
        catalog["scenarioSha256"] = fingerprint;
        return catalog;
    }

    public static bool Write(Scenario scenario, HistoricalInfrastructure infrastructure, JsonElement statistics, JsonElement artwork,
        JsonElement population, string publicDirectory, TextWriter output, string? sheetPath)
    {
        var history = scenario.History ?? throw new InvalidDataException("A historical scenario is required.");
        var countries = scenario.Countries.ToDictionary(country => country.Id, StringComparer.Ordinal);
        var statisticsRows = statistics.GetProperty("countries").EnumerateObject()
            .ToDictionary(row => row.Name, row => row.Value, StringComparer.Ordinal);
        var artworkRows = artwork.GetProperty("compared").EnumerateObject()
            .ToDictionary(row => row.Name, row => row.Value, StringComparer.Ordinal);
        var populationRows = population.GetProperty("regions").EnumerateObject()
            .ToDictionary(row => row.Name, row => row.Value, StringComparer.Ordinal);
        var referenceGroups = populationRows.Values.Where(row => row.GetProperty("basis").GetString() is CensusAllocation or EstimateAllocation)
            .ToLookup(row => row.GetProperty("government").GetString() ?? string.Empty, StringComparer.Ordinal);
        var references = population.TryGetProperty("regionalReferences", out var referenceCatalog) ||
            population.TryGetProperty("censuses", out referenceCatalog)
            ? referenceCatalog.EnumerateObject().ToArray() : [];
        var censuses = references.Where(entry => PopulationReferenceKind(entry.Value) == "census");
        var regionNames = scenario.Countries.SelectMany(country => country.Regions)
            .ToDictionary(region => region.Id, region => region.Name, StringComparer.Ordinal);
        var regionOwners = scenario.Countries.SelectMany(country => country.Regions.Select(region => (region.Id, Country: country.Id)))
            .ToDictionary(item => item.Id, item => item.Country, StringComparer.Ordinal);
        var symbols = ReadFlagSymbols(publicDirectory, "catalog").Concat(ReadFlagSymbols(publicDirectory, "territorial"))
            .ToDictionary(pair => pair.Key, pair => pair.Value);
        var hashes = symbols.ToDictionary(symbol => symbol.Key,
            symbol => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(symbol.Value))));
        var issues = new List<string>();
        if (!countries.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(statisticsRows.Keys))
            issues.Add("The national statistics comparison differs from the opening roster.");
        if (!regionOwners.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(populationRows.Keys) ||
            countries.Values.Any(country => country.Regions.Any(region =>
                !populationRows.TryGetValue(region.Id, out var row) || !ValidPopulationRow(row, country.Id, region.Population))))
            issues.Add("Regional population evidence differs from the opening scenario.");
        if (referenceGroups.Count != references.Length ||
            references.Any(entry => !ValidPopulationReference(entry.Value, referenceGroups[entry.Name])))
            issues.Add("The opening population must reconcile each published regional population group to its reference counts.");
        if (history.Currencies.Values.Count(currency => currency.HistoricalRegimeSource == "exchangeArrangements") != 180)
            issues.Add("The opening profile must include all 180 applicable IMF exchange arrangements.");
        if (artworkRows.Any(row => !countries.ContainsKey(row.Key) ||
            history.Territories[row.Key].FlagHash != row.Value.GetProperty("catalogFlagSha256").GetString()))
            issues.Add("The national flag comparison must be regenerated for the opening artwork.");
        var flags = history.Territories.ToDictionary(pair => pair.Key,
            pair => pair.Value.Flag is { } id && hashes.TryGetValue((pair.Value.FlagSprite ?? "catalog", id), out var hash) &&
                hash == pair.Value.FlagHash, StringComparer.Ordinal);
        foreach (var (id, territory) in history.Territories)
        {
            if (territory.Flag is not null && !flags[id]) issues.Add($"Missing or changed flag asset for {id}.");
        }
        foreach (var country in countries.Values)
        {
            if (country.Flag.Length == 0 || !flags[country.Id]) issues.Add($"No verified local opening flag asset for {country.Id}.");
            if (country.Flag != history.Territories[country.Id].Flag) issues.Add($"Opening flag assignment mismatch for {country.Id}.");
        }
        var verifiedRegions = history.Territories.Where(pair => pair.Value.FlagSprite == "territorial").ToArray();
        VerifyAtlasDirectory(publicDirectory, scenario, verifiedRegions, issues);

        var reconstructed = history.Territories.Where(pair => pair.Value.BoundarySources is not null)
            .ToDictionary(pair => pair.Key, pair => pair.Value.BoundaryHash!, StringComparer.Ordinal);
        var countryShapes = Geometry(publicDirectory, "countries.geojson");
        var regionShapes = Geometry(publicDirectory, "regions.geojson", reconstructed);
        var checkedBoundaries = regionShapes.Where(shape => shape.Hash is not null && reconstructed.GetValueOrDefault(shape.Id) == shape.Hash)
            .Select(shape => shape.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in reconstructed.Keys.Where(id => !checkedBoundaries.Contains(id)))
            issues.Add($"Missing or changed reconstructed boundary geometry for {id}.");
        var neutralShapes = Geometry(publicDirectory, "neutral.geojson");
        if (countryShapes.Length != countries.Count || !countries.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(countryShapes.Select(row => row.Id)))
            issues.Add("Selectable national polygons differ from the live roster.");
        if (regionShapes.Length != regionOwners.Count || !regionOwners.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(regionShapes.Select(row => row.Id)) ||
            regionShapes.Any(row => regionOwners.GetValueOrDefault(row.Id) != row.Owner))
            issues.Add("Selectable subdivisions differ from their live region owners.");
        if (CrimeanRegions.Any(id => regionOwners.GetValueOrDefault(id) != "UKR" ||
            history.Territories.GetValueOrDefault(id)?.Sovereign != "UKR"))
            issues.Add("Crimea and Sevastopol must open under Ukrainian administration.");
        if (regionShapes.Any(row => string.IsNullOrWhiteSpace(row.Name) || regionNames.GetValueOrDefault(row.Id) != row.Name))
            issues.Add("Every subdivision requires the same name in the opening scenario and atlas.");
        var civilAuthorityAreas = (history.OpeningAdministration?.Cases ?? [])
            .SelectMany(item => item.DisplayFor).ToHashSet(StringComparer.Ordinal);
        if (!civilAuthorityAreas.IsSupersetOf(OpeningAdministrationAreas))
            issues.Add("The World 2000 opening requires civil authority evidence for the disputed and transitional territories.");
        if (neutralShapes.Any(row => !history.Territories.ContainsKey(row.Id)))
            issues.Add("A geographic area is missing from the historical register.");
        if (history.Organizations.SingleOrDefault(item => item.Id == "EU")?.Members.Length != 15 ||
            history.Organizations.SingleOrDefault(item => item.Id == "NATO")?.Members.Length != 19 ||
            countries.Values.Count(country => country.CurrencyId == "EUR") != 11)
            issues.Add("Opening EU, NATO or euro-area membership failed the historical cross-check.");
        if (history.Organizations.SingleOrDefault(item => item.Id == "IMF")?.MemberSince?.Count != 182 ||
            history.Organizations.SingleOrDefault(item => item.Id == "IBRD")?.MemberSince?.Count != 181)
            issues.Add("The IMF and IBRD opening memberships require dates for all 182 and 181 members, respectively.");
        var organizationsById = history.Organizations.ToDictionary(organization => organization.Id, StringComparer.Ordinal);
        var openingOrganizationCounts = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["UN"] = 188,
            ["WTO"] = 135,
            ["OAS"] = 35,
            ["OECD"] = 29,
            ["OSCE"] = 54,
            ["OPEC"] = 11
        };
        if (openingOrganizationCounts.Any(pair => organizationsById.GetValueOrDefault(pair.Key)?.MemberCount != pair.Value) ||
            organizationsById["UN"].Members.Contains("SRB") || organizationsById["OSCE"].Members.Contains("SRB") ||
            organizationsById["UN"].Restrictions?.ContainsKey("SRB") != true ||
            organizationsById["OSCE"].Restrictions?.ContainsKey("SRB") != true ||
            organizationsById["OAS"].Restrictions?.ContainsKey("CUB") != true ||
            organizationsById["OECD"].Members.Contains("SVK"))
            issues.Add("The opening organization rosters differ from the documented memberships and participation restrictions.");
        var ctbtParties = history.Ctbt?.Parties.Count ?? 0;
        var ctbtRatifications = history.Ctbt?.Parties.Values.Count(party => party.RatificationDate is not null) ?? 0;
        if (ctbtParties != 155 || ctbtRatifications != 51)
            issues.Add("Opening CTBT status differs from the 1999 UN Yearbook totals.");
        var nptRecordedParties = history.NuclearPolicies.Values.Count(policy => policy.NptEvidence is not null);
        if (nptRecordedParties != 187 ||
            history.NuclearPolicies.Count(entry => entry.Value.NptEvidence?.Source == "nptIaea1999") != 182 ||
            history.NuclearPolicies.GetValueOrDefault("SRB")?.NptStatus != "Disputed succession position" ||
            history.NuclearPolicies.GetValueOrDefault("PRK")?.NptStatus != "Party · withdrawal notice suspended")
            issues.Add("Opening NPT evidence differs from the documented roster or its qualified positions.");
        var openingZones = history.NuclearFreeZones?.Zones ?? [];
        if (openingZones.Count != 3 ||
            openingZones.Sum(zone => zone.Parties.Values.Count(party => party.EffectiveDate is not null)) != 53)
            issues.Add("The three regional nuclear-free treaties require 53 opening states parties.");
        var tiles = VerifyPhysicalTiles(history.PhysicalAtlas, publicDirectory, issues);

        var monetaryCalendar = history.MonetaryCalendar;
        if (monetaryCalendar is null || scenario.Countries.Any(country => country.CurrencyId == "EUR" &&
                !monetaryCalendar.Countries.ContainsKey(country.Id)) ||
            AdditionalMonetaryChanges.Any(id => !monetaryCalendar.Countries.ContainsKey(id)))
            issues.Add("The World 2000 monetary calendar requires the euro cash changeover and the East Timor adoption.");

        var engine = new WorldEngine(scenario);
        var state = engine.Create();
        var land = history.LandTransport ?? [];
        var landRegions = land.SelectMany(group => group.Regions).ToHashSet(StringComparer.Ordinal);
        var motorisation = land.Where(group => group.CarsPerThousand != null || group.Cars != null).ToArray();
        var openingTransport = state.Regions.ToDictionary(region => region.Id, region => region.Transport, StringComparer.Ordinal);
        var residents = scenario.Countries.SelectMany(c => c.Regions).ToDictionary(r => r.Id, r => r.Population, StringComparer.Ordinal);
        foreach (var group in motorisation)
        {
            var actual = group.Regions.Sum(id => residents[id] * (openingTransport[id]?.CarsPerThousand ?? double.NaN) / 1000);
            var expected = group.Cars ?? group.Regions.Sum(id => residents[id]) * group.CarsPerThousand!.Value / 1000;
            if (!double.IsFinite(actual) || Math.Abs(actual - expected) > 1e-5)
                issues.Add($"Opening car stock differs from the land transport reference for {group.Geo}.");
        }
        var originalRegionalOutput = scenario.OriginalRegionalOutput;
        var openingOutput = state.Regions.ToDictionary(region => region.Id, region => region.NominalOutput, StringComparer.Ordinal);
        var calibratedOutputCountries = countries.Values.Where(country =>
            country.Regions.Any(region => originalRegionalOutput?.ContainsKey(region.Id) == true)).ToArray();
        static bool Covered(string country, string region) => country switch
        {
            "USA" => region is not ("ASM" or "GUM" or "MNP" or "PRI" or "UMI" or "VIR"),
            "RUS" => region is not ("RU-CE" or "RU-DA" or "RUS+99?"),
            _ => true
        };
        if (!OpeningRegionalGdpCountries.All(id => calibratedOutputCountries.Any(country => country.Id == id)) ||
            calibratedOutputCountries.Any(country =>
                country.Regions.Any(region => originalRegionalOutput!.ContainsKey(region.Id) != Covered(country.Id, region.Id) ||
                    openingOutput[region.Id] != region.MonthlyOutputMillions) ||
                Math.Abs(country.Regions.Sum(region => originalRegionalOutput!.GetValueOrDefault(region.Id, region.MonthlyOutputMillions)) -
                    country.Regions.Sum(region => openingOutput[region.Id])) > 0.000001))
            issues.Add("Regional GDP must cover the reported statistical territory and preserve national totals.");
        while (state.Date < scenario.Start.AddMonths(1)) state = engine.Advance(state, shockEnabled: false);
        var settledRegions = state.Regions.Count(region => region.Accounts is { } accounts &&
            double.IsFinite(region.RealOutput) && accounts.Month == scenario.Start);
        var settledGovernments = state.Countries.Count(country => country.Budget is not null && double.IsFinite(country.Debt));
        var vitalRates = (scenario.Security?.VitalRates ?? []).Where(item => item.Evidence is not null).ToArray();
        var settledVitalRegions = (state.Security?.VitalBalances ?? []).Count(item => item.Month == scenario.Start);
        // Scenario estimates can be regional too. Only rates imported from a
        // regional publication count as historical local coverage.
        var localVitalRegions = vitalRates.Where(item => item.Evidence is { Regional: true, Publication.Length: > 0 })
            .Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
        if (scenario.Security?.VitalRatesCatalog is not null &&
            (vitalRates.Length != regionOwners.Count || settledVitalRegions != regionOwners.Count))
            issues.Add("Historical birth and death rates must cover all regions and settle in the opening month.");
        if (scenario.Security?.VitalRatesCatalog is not null && regionOwners.Any(item =>
            (item.Value is "ARG" or "AUT" or "BGR" or "CAN" or "CHE" or "CZE" or "DEU" or "ESP" or "FIN" or
                "JPN" or "LTU" or "ROU" or "SVK" or "SWE")
            && !localVitalRegions.Contains(item.Key)))
            issues.Add("Regional demographic publications must cover every region in the selected countries.");
        if (scenario.Security?.VitalRatesCatalog is not null)
        {
            foreach (var (country, expected) in new[] { ("AUS", 6), ("COL", 32), ("FRA", 95), ("ISL", 7),
                ("ITA", 93), ("KOR", 14), ("NLD", 12), ("USA", 56) })
                if (regionOwners.Count(item => item.Value == country && localVitalRegions.Contains(item.Key)) < expected)
                    issues.Add($"Regional demographic publications must cover at least {expected} matched areas in {country}.");
        }
        if (settledRegions != regionOwners.Count || settledGovernments != countries.Count)
            issues.Add("The first global accounting month must settle every economy.");
        var settledTransport = state.Regions.Count(r => r.Transport?.Activity is { } a &&
            a.Month == scenario.Start && double.IsFinite(a.FuelLitres) && a.FuelLitres >= 0 &&
            double.IsFinite(a.CarKm) && a.CarKm >= 0 && (r.Transport.RailAccess > 0 || a.RailTonneKm == 0));
        if (scenario.GlobalCalibration && (landRegions.Count == 0 || settledTransport != regionOwners.Count))
            issues.Add("The land transport reference must load and every region must settle traffic and fuel.");
        var funding = history.Europe?.Budget?.Countries;
        var contributions = funding?.Values.Count(f => f.ContributionRate > 0) ?? 0;
        var eu = state.Europe?.Settlement;
        if (scenario.GlobalCalibration && (contributions != 15 || eu == null || eu.Month != scenario.Start ||
            !double.IsFinite(eu.Paid) || eu.Paid <= 0 || eu.Paid > eu.Ceiling ||
            Math.Abs(eu.Paid - eu.Accounts.Values.Sum(a => a.Contribution)) > 1e-6 ||
            Math.Abs(eu.Paid - eu.Accounts.Values.Sum(a => a.Received)) > 1e-6))
            issues.Add("The opening EU settlement must reconcile national contributions and programme payments.");

        string[] historicalGaps =
        [
            "Official opening-date boundary evidence for the global national and regional atlas",
            "Period-specific legal and artwork evidence for all separate official flags",
            "Comparable transport capacity and corridors for all countries",
            "Full period-specific monetary and institutional coverage"
        ];
        var report = new
        {
            Scenario = scenario.Id,
            Opening = scenario.Start,
            Scope = "Packaged opening data and first monthly accounting",
            Passed = issues.Count == 0,
            Issues = issues,
            HistoricalVerification = new
            {
                Complete = historicalGaps.Length == 0,
                Open = historicalGaps
            },
            Coverage = new
            {
                Governments = countries.Count,
                Regions = regionOwners.Count,
                RegionalPopulationGridProfiles = populationRows.Values.Count(row => row.GetProperty("samples").GetInt32() > 0),
                GridCalibratedRegions = populationRows.Values.Count(row =>
                    row.GetProperty("basis").GetString() == "GHS-POP regional share reconciled to national population"),
                CensusCalibratedRegions = censuses.Sum(entry => referenceGroups[entry.Name].Count()),
                ReferenceCalibratedRegions = referenceGroups.Sum(group => group.Count()),
                RegionalGdpCalibratedRegions = originalRegionalOutput?.Count ?? 0,
                GeographicAreas = neutralShapes.Length,
                LandCoverProfiles = history.PhysicalAtlas?.Regions.Values.Count(region => region.LandCover is not null) ?? 0,
                LocalLandCoverProfiles = history.Terrain.Values.Count(terrain => terrain.LandCover is not null),
                ClimateProfiles = history.PhysicalAtlas?.Regions.Values.Count(region => region.Climate is not null) ?? 0,
                EstimatedIslandClimateProfiles = history.PhysicalAtlas?.Regions.Values.Count(region =>
                    region.Climate?.Quality.StartsWith("NASA POWER ", StringComparison.Ordinal) == true) ?? 0,
                SeismicExposureRegions = scenario.SeismicRegions?.Count ?? 0,
                PhysicalTiles = tiles,
                TransportSites = infrastructure.Sites.Count,
                ObservedAirportTraffic = infrastructure.Sites.Count(site => site.Traffic is not null),
                ObservedPassengerBoardings = infrastructure.Sites.Count(site => site.Traffic?.PassengerBoardings is not null),
                ObservedCommercialAircraftMovements = infrastructure.Sites.Count(site => site.Traffic?.CommercialMovements is not null),
                ObservedPortVesselCalls = infrastructure.Sites.Count(site => site.ContainerVesselCalls is not null),
                ObservedPortThroughput = infrastructure.Sites.Count(site => site.ContainerThroughput is not null),
                ObservedPortCargoTonnes = infrastructure.Sites.Count(site => site.CargoThroughput is not null),
                LandTransportReferenceRegions = landRegions.Count,
                LandTransportReferenceGovernments = landRegions.Select(id => regionOwners[id]).Distinct().Count(),
                RegionalCarRates = motorisation.Count(group => group.Regions.Length == 1 && group.CarsPerThousand != null),
                RegionalCarCounts = motorisation.Count(group => group.Regions.Length == 1 && group.Cars != null),
                CarRegionsCalibratedFromWiderAreas = motorisation.Where(group => group.Regions.Length > 1).Sum(group => group.Regions.Length),
                CarRegionsWithoutReference = regionOwners.Count - motorisation.Sum(group => group.Regions.Length),
                MotorwayLengthReferenceRegions = land.Where(group => group.MotorwayKm != null).Sum(group => group.Regions.Length),
                RailwayLengthReferenceRegions = land.Where(group => group.RailwayKm != null).Sum(group => group.Regions.Length),
                EstimatedPassengerMileageRegions = land.Count(group => group.AnnualCarKm != null),
                SettledTransportRegions = settledTransport,
                EuropeanContributionReferences = contributions,
                EuropeanPreAccessionRecipients = funding?.Values.Count(f => f.PreAccessionPerOutput > 0) ?? 0,
                EuropeanSettledContributors = eu?.Accounts.Values.Count(a => a.Contribution > 0) ?? 0,
                SettledGovernments = settledGovernments,
                SettledRegions = settledRegions,
                DemographicRateRegions = vitalRates.Length,
                LocalDemographicRateRegions = localVitalRegions.Count,
                EstimatedDemographicRateRegions = vitalRates.Length - localVitalRegions.Count,
                DemographicSourceAreas = vitalRates.Select(item => item.Evidence!.AreaId).Distinct(StringComparer.Ordinal).Count(),
                SettledVitalRegions = settledVitalRegions,
                ActiveCurrencies = scenario.Currencies.Length,
                SharedMonetaryAreas = countries.Values.GroupBy(country => country.CurrencyId).Count(group => group.Count() > 1),
                CurrencyDeviations = history.Currencies.Count(row => row.Value.Deviation is not null),
                DocumentedMonetaryAuthorities = history.Currencies.Count(row => row.Value.AuthoritySource is not null),
                HistoricalMonetaryAuthorityCoverage = history.Currencies.Values.Count(currency =>
                    currency.HistoricalAuthority is not null || currency.Deviation is null && currency.AuthoritySource is not null),
                OpeningBanknoteIssuers = history.Currencies.Values.Count(currency => currency.OpeningCashIssuer is not null),
                HistoricalExchangeArrangements = history.Currencies.Count(row => row.Value.HistoricalRegimeSource is not null),
                MonetaryCalendarAreas = monetaryCalendar?.Countries.Count ?? 0,
                GovernmentFlagAssets = countries.Keys.Count(id => flags[id]),
                PeriodGovernmentFlagDescriptions = history.FlagReferences?.Territories.Count ?? 0,
                ComparedGovernmentFlagArtwork = artworkRows.Count,
                DatedGovernmentFlagVariants = countries.Keys.Count(id => history.Territories[id].FlagValidFrom is not null),
                VerifiedRegionalFlagAssets = verifiedRegions.Count(pair => flags[pair.Key]),
                DocumentedRegionalFlagDesigns = history.Territories.Count(pair => pair.Value.FlagStatus == "Documented regional design"),
                DocumentedRegionalFlagAbsences = history.Territories.Count(pair => pair.Value.FlagStatus == "No separate official flag"),
                ReconstructedRegionalBoundaries = checkedBoundaries.Count,
                OpeningCivilAuthorityCases = history.OpeningAdministration?.Cases.Count ?? 0,
                OpeningCivilAuthorityProfiles = civilAuthorityAreas.Count,
                ReligionProfiles = history.Religions.Count,
                InstitutionEvidenceProfiles = countries.Values.Count(country => country.InstitutionEvidence is not null),
                Organizations = history.Organizations.Count,
                DatedOrganizationRosters = history.Organizations.Count(organization => organization.MemberSince is not null),
                PublicNuclearPolicies = history.NuclearPolicies.Count,
                NptRecordedParties = nptRecordedParties,
                CtbtSignatures = ctbtParties,
                CtbtRatifications = ctbtRatifications,
                NuclearFreeZones = openingZones.Count,
                SecurityAssurances = history.Assurances.Count
            },
            MonetaryAreas = countries.Values.GroupBy(country => country.CurrencyId)
                .OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => new
                {
                    Id = group.Key,
                    Authority = history.Currencies[group.First().Id].Authority,
                    Countries = group.Select(country => country.Id).Order(StringComparer.Ordinal)
                }),
            Governments = countries.Values.OrderBy(country => country.Id, StringComparer.Ordinal).Select(country => new
            {
                country.Id,
                country.Name,
                OpeningCurrency = history.Currencies[country.Id],
                Identity = history.Territories[country.Id],
                FlagAssetMatches = flags[country.Id],
                PeriodFlagReference = history.FlagReferences?.Territories.GetValueOrDefault(country.Id),
                FlagArtworkComparison = artworkRows.TryGetValue(country.Id, out var compared) ? compared : (JsonElement?)null,
                BoundaryQuality = "Reference outline with dated administrative assignments",
                Religion = history.Religions.GetValueOrDefault(country.Id),
                OpeningPoliticalAffiliation = country.Affiliations?.Leader,
                InstitutionEvidence = country.InstitutionEvidence,
                StatisticalComparison = statisticsRows.TryGetValue(country.Id, out var comparison) ? comparison : (JsonElement?)null,
                NuclearPolicy = history.NuclearPolicies[country.Id],
                Ctbt = history.Ctbt?.Parties.GetValueOrDefault(country.Id),
                NuclearFreeZones = openingZones.Where(zone => zone.Parties.ContainsKey(country.Id))
                    .Select(zone => new { zone.Id, Participation = zone.Parties[country.Id] }),
                Organizations = history.Organizations.Where(organization => organization.Members.Contains(country.Id)).Select(row => row.Id),
                OrganizationRestrictions = history.Organizations.Where(organization => organization.Restrictions?.ContainsKey(country.Id) == true)
                    .Select(organization => new { organization.Id, Restriction = organization.Restrictions![country.Id] }),
                Regions = country.Regions.Select(region => new
                {
                    region.Id,
                    region.Name,
                    region.Population,
                    region.AreaKm2,
                    BoundaryQuality = history.Territories[region.Id].BoundaryQuality ??
                        (history.Territories[region.Id].Source == "czRegions" ? "Dated name with reference boundary" : "Reference subdivision"),
                    history.Territories[region.Id].BoundarySources,
                    BoundaryAssetMatches = reconstructed.ContainsKey(region.Id) ? checkedBoundaries.Contains(region.Id) : (bool?)null,
                    Terrain = history.Terrain[region.Id],
                    Physical = history.PhysicalAtlas?.Regions.GetValueOrDefault(region.Id),
                    FlagAssetMatches = flags[region.Id],
                    FlagStatus = history.Territories[region.Id].FlagStatus,
                    history.Territories[region.Id].FlagEvidence,
                    PopulationEvidence = populationRows.TryGetValue(region.Id, out var evidence) ? evidence : (JsonElement?)null,
                    SocioeconomicBasis = "National opening estimates and regional allocations"
                })
            }),
            history.Organizations,
            history.Assurances,
            history.OpeningAdministration,
            NuclearFreeZones = openingZones,
            history.Sources,
            CtbtSource = history.Ctbt?.Source,
            FlagReferenceSource = history.FlagReferences?.Source,
            FlagArtworkSource = artwork.GetProperty("source"),
            FlagArtworkMethod = artwork.GetProperty("methodology").GetString(),
            PhysicalSources = history.PhysicalAtlas?.Sources,
            TransportSources = infrastructure.SourceGroups,
            TransportMeasurementSources = infrastructure.MeasurementSources,
            StatisticalComparisonMethod = statistics.GetProperty("method").GetString(),
            StatisticalComparisonSources = statistics.GetProperty("sources"),
            RegionalPopulationSource = population.GetProperty("source"),
            RegionalPopulationMethod = population.GetProperty("methodology"),
            RegionalPopulationGridTotal = population.GetProperty("rasterPopulation"),
            RegionalCensuses = censuses.ToDictionary(entry => entry.Name, entry => entry.Value, StringComparer.Ordinal),
            RegionalPopulationReferences = references.ToDictionary(entry => entry.Name, entry => entry.Value, StringComparer.Ordinal),
            ObservedTransport = infrastructure.Sites.Where(site => site.Traffic is not null ||
                site.ContainerVesselCalls is not null || site.ContainerThroughput is not null || site.CargoThroughput is not null)
        };
        output.WriteLine(JsonSerializer.Serialize(report, Options));
        if (sheetPath is not null) WriteFlagSheet(sheetPath, countries.Values, history, flags, symbols);
        return issues.Count == 0;
    }

    private static bool ValidPopulationRow(JsonElement row, string government, long population)
    {
        var samples = row.GetProperty("samples").GetInt32();
        var gridPopulation = row.GetProperty("gridPopulation");
        return row.GetProperty("government").GetString() == government &&
            row.GetProperty("openingPopulation").GetInt64() == population &&
            !string.IsNullOrWhiteSpace(row.GetProperty("basis").GetString()) &&
            (samples > 0 ? gridPopulation.TryGetInt32(out var count) && count >= 0 :
                samples == 0 && gridPopulation.ValueKind == JsonValueKind.Null);
    }

    private static string? PopulationReferenceKind(JsonElement reference) =>
        reference.TryGetProperty("kind", out var kind) ? kind.GetString() : "census";

    private static bool ValidPopulationReference(JsonElement reference, IEnumerable<JsonElement> regions)
    {
        var rows = regions.ToArray();
        var source = reference.GetProperty("source").GetString();
        var date = reference.GetProperty("date").GetString();
        var description = reference.GetProperty("basis").GetString();
        var total = reference.GetProperty("total").GetInt64();
        var allocation = PopulationReferenceKind(reference) switch
        {
            "census" => CensusAllocation,
            "population-estimate" => EstimateAllocation,
            _ => null
        };
        if (rows.Length == 0 || rows.Length != reference.GetProperty("regionCount").GetInt32() || total <= 0 ||
            allocation is null || string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(description) ||
            !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var referenceDate) ||
            referenceDate < (allocation == CensusAllocation ? new DateOnly(1999, 1, 1) : new DateOnly(1999, 12, 31)) ||
            referenceDate > new DateOnly(2000, 12, 31) ||
            rows.Any(row => !row.TryGetProperty("referencePopulation", out var count) || count.GetInt64() <= 0 ||
                row.GetProperty("basis").GetString() != allocation ||
                row.GetProperty("referenceDate").GetString() != date || row.GetProperty("reference").GetString() != source ||
                row.GetProperty("referenceBasis").GetString() != description) ||
            rows.Sum(row => row.GetProperty("referencePopulation").GetInt64()) != total)
            return false;

        var remaining = rows.Sum(row => row.GetProperty("openingPopulation").GetInt64()) - rows.Length;
        return rows.All(row =>
        {
            // The allocator reserves one resident per region before distributing the rest by the reference shares.
            var expected = 1 + (double)row.GetProperty("referencePopulation").GetInt64() / total * remaining;
            return Math.Abs(row.GetProperty("openingPopulation").GetInt64() - expected) <= 1;
        });
    }

    private static int VerifyPhysicalTiles(PhysicalAtlas? atlas, string directory, List<string> issues)
    {
        var expected = PhysicalLayers.SelectMany(layer =>
            Enumerable.Range(0, 4).SelectMany(zoom =>
                from x in Enumerable.Range(0, 1 << zoom)
                from y in Enumerable.Range(0, 1 << zoom)
                select $"physical/{layer}/{zoom}/{x}/{y}.png")).ToArray();
        if (atlas is null || atlas.Tiles.Count != expected.Length)
            issues.Add("The opening atlas requires both complete physical tile pyramids.");

        var verified = 0;
        foreach (var name in expected)
        {
            var path = Path.Combine(directory, "maps", name);
            if (atlas?.Tiles.GetValueOrDefault(name) is not { } expectedHash || !File.Exists(path) ||
                Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) != expectedHash)
            {
                issues.Add($"Missing or changed physical tile {name}.");
                continue;
            }
            verified++;
        }
        return verified;
    }

    private static IEnumerable<KeyValuePair<(string Sprite, string Id), string>> ReadFlagSymbols(string directory, string sprite)
    {
        var file = Path.Combine(directory, "flags", sprite + ".svg");
        if (sprite != "catalog" && !File.Exists(file)) yield break;
        var contents = File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (Match match in FlagSymbols().Matches(contents))
            yield return new((sprite, match.Groups[1].Value), match.Value);
    }

    private static void VerifyAtlasDirectory(string publicDirectory, Scenario scenario,
        KeyValuePair<string, TerritoryIdentity>[] verifiedRegions, List<string> issues)
    {
        using var stream = File.OpenRead(Path.Combine(publicDirectory, "maps", "atlas.json"));
        using var atlas = JsonDocument.Parse(stream);
        var governments = atlas.RootElement.GetProperty("countries").EnumerateArray()
            .ToDictionary(country => country.GetProperty("id").GetString()!, StringComparer.Ordinal);
        var rates = scenario.Currencies.ToDictionary(currency => currency.Id, currency => currency.UnitsPerDollar, StringComparer.Ordinal);
        if (governments.Count != scenario.Countries.Length)
            issues.Add("The atlas directory and opening governments have different sizes.");
        foreach (var country in scenario.Countries)
        {
            var population = country.Regions.Sum(region => region.Population);
            var area = country.Regions.Sum(region => region.AreaKm2);
            var gdp = country.Regions.Sum(region => region.MonthlyOutputMillions) * 12_000_000 / rates[country.CurrencyId] / population;
            if (!governments.TryGetValue(country.Id, out var entry) ||
                entry.GetProperty("population").GetInt64() != population ||
                !Matches(entry, "areaKm2", area) || !Matches(entry, "gdpPerCapita", gdp) ||
                !country.Regions.Select(region => region.Id).ToHashSet(StringComparer.Ordinal).SetEquals(
                    entry.GetProperty("regions").EnumerateArray().Select(region => region.GetProperty("id").GetString()!)
                        .DefaultIfEmpty(country.Id)))
                issues.Add($"Atlas population, area, output or regional membership differs from the opening model for {country.Id}.");
        }

        var regions = governments.Values.SelectMany(country => country.GetProperty("regions").EnumerateArray())
            .ToDictionary(region => region.GetProperty("id").GetString()!, StringComparer.Ordinal);
        foreach (var (id, identity) in verifiedRegions)
        {
            if (!regions.TryGetValue(id, out var region) || !region.TryGetProperty("flag", out var flag) ||
                flag.GetString() != identity.Flag || !region.TryGetProperty("flagSprite", out var sprite) || sprite.GetString() != identity.FlagSprite)
                issues.Add($"Atlas directory flag assignment mismatch for {id}.");
        }

        static bool Matches(JsonElement entry, string property, double expected) =>
            Math.Abs(entry.GetProperty(property).GetDouble() - expected) <= Math.Max(1e-6, Math.Abs(expected) * 1e-10);
    }

    private static (string Id, string? Owner, string? Hash, string? Name)[] Geometry(string publicDirectory, string file,
        Dictionary<string, string>? reconstructed = null)
    {
        using var stream = File.OpenRead(Path.Combine(publicDirectory, "maps", file));
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.GetProperty("features").EnumerateArray().Select(feature =>
        {
            var properties = feature.GetProperty("properties");
            var id = properties.GetProperty("id").GetString() ?? throw new InvalidDataException("Missing map ID.");
            var hash = reconstructed?.ContainsKey(id) == true
                ? Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(feature.GetProperty("geometry").GetRawText()))) : null;
            return (id, properties.TryGetProperty("countryId", out var owner) ? owner.GetString() : null, hash,
                properties.TryGetProperty("name", out var name) ? name.GetString() : null);
        }).ToArray();
    }

    private static void WriteFlagSheet(string path, IEnumerable<CountryDefinition> countries, HistoricalWorld history,
        Dictionary<string, bool> flags, Dictionary<(string Sprite, string Id), string> symbols)
    {
        using var output = File.CreateText(path);
        var encode = HtmlEncoder.Default;
        output.WriteLine("""
            <!doctype html><html lang="en"><head><meta charset="utf-8"><title>World 2000 opening flags</title>
            <style>body{font:16px system-ui;margin:2rem}main{display:grid;grid-template-columns:repeat(auto-fill,minmax(180px,1fr));gap:1rem}
            article{border:1px solid #999;padding:.6rem}svg{width:100%;height:90px;display:block}small{display:block;color:#444}
            details{margin-top:.4rem;font-size:.85rem}summary{cursor:pointer}</style>
            </head><body><svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" aria-hidden="true"
            style="position:absolute;width:0;height:0">
            """);
        var national = countries.OrderBy(country => country.Name, StringComparer.Ordinal).Select(country => (country.Id, country.Name)).ToArray();
        var regional = countries.SelectMany(country => country.Regions.Where(region =>
                history.Territories[region.Id].FlagStatus is "Verified regional flag" or "Documented regional design" or "Documented flag in use")
            .Select(region => (region.Id, Name: region.Name + " · " + country.Name))).OrderBy(region => region.Name, StringComparer.Ordinal).ToArray();
        (string Sprite, string Id) FlagKey(string id)
        {
            var identity = history.Territories[id];
            return (identity.FlagSprite ?? "catalog", identity.Flag ?? "");
        }
        foreach (var key in national.Concat(regional).Where(entry => flags[entry.Id]).Select(entry => FlagKey(entry.Id)).Distinct())
            output.WriteLine(symbols[key]);
        output.WriteLine("</svg><h1>World 2000 opening flags</h1><main>");
        WriteCards(national);
        output.WriteLine("</main><h2>Regional flags with dated evidence</h2><main>");
        WriteCards(regional);
        output.WriteLine("</main></body></html>");

        void WriteCards((string Id, string Name)[] entries)
        {
            foreach (var (id, label) in entries)
            {
                var name = encode.Encode(label);
                var status = encode.Encode(history.Territories[id].FlagStatus);
                output.WriteLine(flags[id]
                    ? $"""<article><svg viewBox="0 0 640 480" aria-hidden="true"><use href="#flag-{FlagKey(id).Id}" width="100%" height="100%"/></svg>{name}<small>{status}</small>"""
                    : $"""<article>{name}<small>Missing or invalid asset</small>""");
                if (history.FlagReferences?.Territories.GetValueOrDefault(id) is { } reference)
                    output.WriteLine($"<details><summary>1999 Factbook description</summary>{encode.Encode(reference.Description)}</details>");
                output.WriteLine("</article>");
            }
        }
    }

    [GeneratedRegex("""<symbol id="flag-([^"]+)"[^>]*>[\s\S]*?</symbol>""", RegexOptions.CultureInvariant)]
    private static partial Regex FlagSymbols();
}
