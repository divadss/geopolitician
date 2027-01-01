using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Data;

internal static class HistoricalWorldLoader
{
    public static Scenario Apply(Scenario scenario, string scenarioPath)
    {
        if (scenario.HistoricalCatalog is not { } file) return scenario;
        if (file != Path.GetFileName(file) || string.IsNullOrWhiteSpace(file))
            throw new InvalidDataException("A historical catalog must be a file in the catalog directory.");

        var directory = Path.GetDirectoryName(Path.GetFullPath(scenarioPath))!;
        var catalog = Path.Combine(directory, "..", "catalogs");
        using var stream = File.OpenRead(Path.Combine(catalog, file));
        var history = JsonSerializer.Deserialize<HistoricalWorld>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("A historical world catalog is required.");
        var localCover = Path.Combine(directory, "..", "..", ".local", "land-cover-2000.json");
        if (File.Exists(localCover)) history = WithLocalLandCover(history, localCover);
        if (file == "world-2000-profile.json")
            history = history with
            {
                Ctbt = ReadCatalog<CtbtOpening>(catalog, "ctbt-2000.json"),
                PhysicalAtlas = ReadCatalog<PhysicalAtlas>(catalog, "physical-atlas-2000.json"),
                NuclearFreeZones = ReadCatalog<NuclearFreeZoneCatalog>(catalog, "nuclear-free-zones-2000.json"),
                FlagReferences = ReadCatalog<FlagReferenceCatalog>(catalog, "flag-reference-1999.json"),
                OpeningAdministration = ReadCatalog<OpeningAdministrationCatalog>(catalog, "opening-civil-authority-2000.json"),
                MonetaryCalendar = ReadCatalog<OpeningMonetaryCalendar>(catalog, "monetary-calendar-2000.json"),
                Europe = ReadCatalog<EuropeanOpening>(catalog, "europe-2000.json"),
                LandTransport = ReadCatalog<LandTransportReference[]>(catalog, "land-transport-2000.json")
            };

        var governments = scenario.Countries.Where(country =>
            !history.Territories.TryGetValue(country.Id, out var identity) || identity.Status != "Constituent territory").ToArray();
        var annexes = scenario.Countries.Except(governments)
            .ToLookup(country => history.Territories[country.Id].Sovereign, StringComparer.Ordinal);
        var governmentIds = governments.Select(country => country.Id).ToHashSet(StringComparer.Ordinal);
        var regions = scenario.Countries.SelectMany(country => country.Regions).Select(region => region.Id).ToHashSet(StringComparer.Ordinal);
        Validate(history, scenario.Start, governmentIds, regions);
        if (history.LandTransport is { } transport)
        {
            var owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, c.Id))).ToDictionary();
            var covered = new HashSet<string>(StringComparer.Ordinal);
            var areas = new HashSet<string>(StringComparer.Ordinal);
            foreach (var group in transport)
            {
                if (group is null || string.IsNullOrEmpty(group.Geo) || !areas.Add(group.Geo) ||
                    group.Regions is not { Length: > 0 } ||
                    group.Regions.Any(id => !regions.Contains(id) || !covered.Add(id)) ||
                    group.Regions.Any(id => owners[id] != owners[group.Regions[0]]) ||
                    group.CarsPerThousand is <= 0 or > 800 || group.Cars is <= 0 ||
                    group.CarsPerThousand != null && group.Cars != null ||
                    group.MotorwayKm is < 0 || group.RailwayKm is < 0 ||
                    group.AnnualCarKm is <= 0 || group.LitresPerCarKm is <= 0 or > 1 ||
                    (group.AnnualCarKm == null) != (group.LitresPerCarKm == null) ||
                    group.AnnualCarKm != null && (group.Regions.Length != 1 || group.Cars == null) ||
                    group.Regions.Length > 1 && (group.MotorwayKm > 0 || group.RailwayKm > 0) ||
                    group.CarsPerThousand == null && group.Cars == null && group.MotorwayKm == null && group.RailwayKm == null)
                    throw new InvalidDataException("Invalid or overlapping land transport reference.");
            }
        }
        if (history.Europe is { } europe)
        {
            var members = history.Organizations.Single(o => o.Id == "EU").Members.ToHashSet(StringComparer.Ordinal);
            var participants = members.Concat(europe.Negotiating).Concat(europe.Invited)
                .Concat(europe.Candidates).Concat(europe.EeaPartners).ToArray();
            if (!members.SetEquals(europe.CouncilVotes.Keys) || !members.SetEquals(europe.ParliamentSeats.Keys) ||
                europe.CouncilVotes.Values.Sum() != 87 || europe.ParliamentSeats.Values.Sum() != 626 ||
                europe.CouncilVotes.Values.Concat(europe.ParliamentSeats.Values).Any(n => n <= 0) ||
                participants.Distinct().Count() != participants.Length || participants.Any(id => !governmentIds.Contains(id)) ||
                europe.Schengen.Concat(europe.EuroOptOut).Any(id => !members.Contains(id)) ||
                europe.EuropeAgreements.Concat(europe.CustomsPartners).Any(id => !participants.Contains(id) || members.Contains(id)))
                throw new InvalidDataException("Invalid World 2000 European opening.");
            if (europe.Budget is { } budget)
            {
                var shares = new[] { budget.AgricultureShare, budget.StructuralShare, budget.ResearchShare, budget.PreAccessionShare };
                if (budget.CeilingRate is <= 0 or > 1 || budget.AverageContributionRate is <= 0 or > 1 ||
                    shares.Any(s => s <= 0) || shares.Sum() + .015 > 1 || budget.Countries is null ||
                    !budget.Countries.Keys.ToHashSet().SetEquals(members.Concat(europe.Invited).Concat(europe.Negotiating)) ||
                    budget.Countries.Any(pair => !ValidEuropeanFunding(pair.Key, pair.Value, members.Contains(pair.Key))))
                    throw new InvalidDataException("Invalid European budget reference shares or country coverage.");
            }
        }
        if (history.OpeningAdministration is { } administration)
            ValidateOpeningAdministration(administration, scenario.Start, history.Territories);
        if (annexes.Any(group => group.Key is null || !governmentIds.Contains(group.Key)))
            throw new InvalidDataException("A constituent territory requires a live federal government.");

        var originalCurrencies = scenario.Currencies.ToDictionary(currency => currency.Id, StringComparer.Ordinal);
        var currencies = new Dictionary<string, CurrencyDefinition>(StringComparer.Ordinal);
        var authorities = new Dictionary<string, string>(StringComparer.Ordinal);
        var countries = governments.Select(country =>
        {
            var opening = history.Currencies[country.Id];
            var identity = history.Territories[country.Id];
            var original = originalCurrencies[country.CurrencyId];
            var id = opening.ActiveId ?? opening.HistoricalCode;
            // The preferential rial rate applied to selected imports only.
            // Rebase both debt and output using WDI PA.NUS.ATLS in the loop below.
            var exchange = scenario.Id == "world-2000" && id == "IRR" ? 5731 :
                opening.UnitsPerDollar ?? original.UnitsPerDollar;
            if (!currencies.TryGetValue(id, out var currency))
            {
                var rate = originalCurrencies.GetValueOrDefault(id)?.ReferenceRate ?? original.ReferenceRate;
                currency = new(id, opening.ActiveName, rate, exchange, opening.Peg);
                currencies.Add(id, currency);
                if (!authorities.TryAdd(opening.Authority, id))
                    throw new InvalidDataException($"The authority for {country.Id} has more than one opening currency.");
            }
            if (currency.UnitsPerDollar != exchange || currency.Name != opening.ActiveName || currency.Peg != opening.Peg ||
                authorities.GetValueOrDefault(opening.Authority) != id)
                throw new InvalidDataException($"Inconsistent currency area for {country.Id}.");

            var members = annexes[country.Id].Prepend(country);
            return country with
            {
                Name = identity.Name ?? country.Name,
                CurrencyId = id,
                Flag = identity.Flag ?? country.Flag,
                OpeningDebtMillions = members.Sum(member =>
                    member.OpeningDebtMillions * exchange / originalCurrencies[member.CurrencyId].UnitsPerDollar),
                Regions = [.. members.SelectMany(member =>
                {
                    var factor = exchange / originalCurrencies[member.CurrencyId].UnitsPerDollar;
                    return member.Regions.Select(region => region with
                    {
                        PopulationArea = member.Id,
                        MonthlyOutputMillions = region.MonthlyOutputMillions * factor,
                        Opening = region.Opening ?? member.Opening,
                        Name = history.Territories.GetValueOrDefault(region.Id)?.Name ?? region.Name
                    });
                })]
            };
        }).ToArray();

        foreach (var currency in currencies.Values)
        {
            if (currency.Peg is { } peg && (!currencies.TryGetValue(peg.Anchor, out var anchor) || anchor.Id == currency.Id ||
                anchor.Peg is not null || !double.IsFinite(peg.Ratio) || peg.Ratio <= 0 ||
                Math.Abs(currency.UnitsPerDollar - anchor.UnitsPerDollar * peg.Ratio) > 0.000001))
                throw new InvalidDataException($"Invalid opening exchange-rate commitment for {currency.Id}.");
        }

        if (history.MonetaryCalendar is { } monetaryCalendar)
            ValidateMonetaryCalendar(monetaryCalendar, scenario.Start, countries, currencies);

        var banks = file == "world-2000-profile.json" && scenario.Banking is null
            ? ReadCatalog<BankingDefinition[]>(catalog, "banking-2000.json") : null;
        var openingScenario = scenario with
        {
            Countries = [.. countries],
            Currencies = [.. currencies.Values],
            History = history,
            Banking = banks is null ? scenario.Banking : [.. banks]
        };
        if (file != "world-2000-profile.json") return openingScenario;
        if (ReadCatalog<Dictionary<string, OpeningOwnership>>(catalog, "ownership-2000.json") is { } equity)
        {
            if (equity.Values.Any(e => e.Industry < 0 || e.Services < 0 || e.Cooperative < 0 ||
                Math.Max(e.Industry, e.Services) + e.Cooperative > 100))
                throw new InvalidDataException("Invalid opening ownership shares.");
            openingScenario = openingScenario with
            {
                Countries = [.. openingScenario.Countries.Select(c => c with { Equity = equity.GetValueOrDefault(c.Id) })]
            };
        }
        var access = ReadCatalog<Dictionary<string, AccessProfile>>(catalog, "access-2000.json");
        if (access != null)
        {
            foreach (var (id, p) in access)
            {
                var country = openingScenario.Countries.FirstOrDefault(c => c.Id == id);
                if (country == null || new[] { p.Isolation, p.Exit, p.Entry, p.Residence, p.Censorship, p.Planning,
                        p.PrivateIndustry, p.PrivateServices, p.Rationing }.Any(v => v is < 0 or > 100) ||
                    new[] { p.Patron, p.Embargo }.Any(other => other != null &&
                        (other == id || !openingScenario.Countries.Any(c => c.Id == other))) ||
                    new[] { p.PriorityRegion, p.Zone }.Any(region => region != null && !country.Regions.Any(r => r.Id == region)))
                    throw new InvalidDataException($"Invalid access profile for {id}.");
            }
            openingScenario = openingScenario with
            {
                Countries = [.. openingScenario.Countries.Select(c => c with { Access = access.GetValueOrDefault(c.Id) })]
            };
        }
        var output = ReadCatalog<HistoricalRegionalOutput.Catalog>(catalog, "regional-output-2000.json");
        if (output != null) openingScenario = HistoricalRegionalOutput.Apply(openingScenario, output);
        if (scenario.GlobalCalibration && ReadCatalog<HistoricalAirTraffic.Catalog>(catalog, "airport-opening-2000.json") is { } air)
            openingScenario = HistoricalAirTraffic.Apply(openingScenario, air);
        if (scenario.GlobalCalibration && ReadCatalog<Dictionary<string, string>>(catalog, "airport-regions-2000.json") is { } airportRegions)
        {
            var sites = HistoricalInfrastructure.Load(Path.Combine(catalog, "transport-2000.json"));
            openingScenario = HistoricalAirTraffic.AddSites(openingScenario, airportRegions, sites);
            if (ReadCatalog<Dictionary<string, string>>(catalog, "port-regions-2000.json") is { } portRegions)
                openingScenario = HistoricalPorts.AddSites(openingScenario, portRegions, sites,
                    ReadCatalog<HistoricalPorts.Port[]>(catalog, "island-ports-2000.json") ?? []);
        }
        var evidence = ReadCatalog<OpeningAudit>(catalog, "opening-statistics-audit-2000.json");
        if (evidence == null || evidence.Opening != scenario.Start) return openingScenario;
        return openingScenario with { OpeningEvidence = evidence.ByRegion(openingScenario, output) };
    }

    private static bool ValidEuropeanFunding(string id, EuropeanCountryFunding? row, bool member)
    {
        if (row is null || row.IncomePerOutput <= 0 || row.PreAccessionPerOutput < 0) return false;
        if (!member) return row.ContributionRate is null && row.UkCorrectionRate == 0 &&
            row.AgriculturePerOutput == 0 && row.StructuralPerOutput == 0 && row.ResearchPerOutput == 0;
        return row.ContributionRate is > 0 and <= 1 && row.ContributionRate + row.UkCorrectionRate > 0 &&
            (id == "GBR" ? row.UkCorrectionRate < 0 : row.UkCorrectionRate > 0) &&
            row.AgriculturePerOutput > 0 && row.StructuralPerOutput > 0 &&
            row.ResearchPerOutput > 0 && row.PreAccessionPerOutput == 0;
    }

    private static T? ReadCatalog<T>(string directory, string name) where T : class
    {
        var path = Path.Combine(directory, name);
        if (!File.Exists(path)) return null;
        using var stream = File.OpenRead(path);
        return JsonSerializer.Deserialize<T>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException($"Invalid historical catalog {name}.");
    }

    private static HistoricalWorld WithLocalLandCover(HistoricalWorld history, string path)
    {
        using var stream = File.OpenRead(path);
        var data = JsonSerializer.Deserialize<LocalLandCover>(stream, ScenarioLoader.JsonOptions)
            ?? throw new InvalidDataException("Local land cover summaries must contain profiles.");
        if (data.Profiles.Any(pair => !history.Terrain.ContainsKey(pair.Key) ||
            pair.Value.Values.Any(value => !UnitFraction(value)) || Math.Abs(pair.Value.Values.Sum() - 1) > 0.005))
            throw new InvalidDataException("Invalid regional fractions in the local land cover data.");
        var terrain = history.Terrain.ToDictionary(pair => pair.Key,
            pair => data.Profiles.TryGetValue(pair.Key, out var cover) ? pair.Value with { LandCover = cover } : pair.Value,
            StringComparer.Ordinal);
        var sources = history.Sources.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
        sources["landCover"] = new("European Commission, Joint Research Centre · Global Land Cover 2000 database",
            "https://forobs.jrc.ec.europa.eu/glc2000", "1.1 (2003)", "Local summaries from the GLC2000 data");
        return history with { Terrain = terrain, Sources = sources };
    }

    private static void ValidateMonetaryCalendar(OpeningMonetaryCalendar calendar, DateOnly start,
        IReadOnlyList<CountryDefinition> countries, Dictionary<string, CurrencyDefinition> currencies)
    {
        if (calendar.Opening != start || calendar.Countries is not { Count: > 0 } ||
            calendar.Sources is not { Count: > 0 } || calendar.Sources.Values.Any(source =>
                string.IsNullOrWhiteSpace(source.Name) || !Uri.TryCreate(source.Url, UriKind.Absolute, out var url) ||
                url.Scheme != Uri.UriSchemeHttps))
            throw new InvalidDataException("A monetary calendar must match the opening and cite usable sources.");

        var datedCurrencies = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, changes) in calendar.Countries)
        {
            var country = countries.SingleOrDefault(country => country.Id == id);
            if (country is null || changes is not { Count: > 0 })
                throw new InvalidDataException($"Missing monetary calendar area or entries for {id}.");

            var previous = start.AddDays(-1);
            foreach (var change in changes)
            {
                if (change.On <= previous || change.On.Year >= 9999 || !calendar.Sources.ContainsKey(change.Source) ||
                    string.IsNullOrWhiteSpace(change.Locator) ||
                    change is { Cash: null, OfficialCurrency: null, PaymentsAuthority: null, Peg: null } ||
                    change.Cash is { } cash && (cash.Count == 0 || cash.Any(code => !CurrencyCode(code)) ||
                        cash.Distinct(StringComparer.Ordinal).Count() != cash.Count) ||
                    change.OfficialCurrency is { } official && !CurrencyCode(official) ||
                    change.PaymentsAuthority is not null && string.IsNullOrWhiteSpace(change.PaymentsAuthority))
                    throw new InvalidDataException($"Invalid monetary change for {id} on {change.On}.");

                if (change.Peg is { } peg && (change.On <= start || change.On.Day != 1 ||
                    !double.IsFinite(peg.Ratio) || peg.Ratio <= 0 ||
                    !currencies.TryGetValue(peg.Anchor, out var anchor) || anchor.Peg is not null ||
                    peg.Anchor == country.CurrencyId || peg.Anchor != change.OfficialCurrency ||
                    currencies[country.CurrencyId].Peg is not null ||
                    countries.Count(member => member.CurrencyId == country.CurrencyId) != 1 ||
                    !datedCurrencies.Add(country.CurrencyId)))
                    throw new InvalidDataException($"Invalid dated currency conversion for {id}.");
                previous = change.On;
            }
        }

        if (calendar.Countries.Values.SelectMany(changes => changes)
            .Any(change => change.Peg is { } peg && datedCurrencies.Contains(peg.Anchor)))
            throw new InvalidDataException("A dated currency conversion cannot anchor another conversion.");

        static bool CurrencyCode(string code) => code is { Length: 3 } && code.All(char.IsAsciiLetterUpper);
    }

    private static void ValidateOpeningAdministration(OpeningAdministrationCatalog catalog, DateOnly start,
        IReadOnlyDictionary<string, TerritoryIdentity> territories)
    {
        if (catalog.Opening != start || catalog.Cases is not { Count: > 0 } || catalog.Sources is not { Count: > 0 } ||
            catalog.Sources.Values.Any(source => string.IsNullOrWhiteSpace(source.Name) ||
                !Uri.TryCreate(source.Url, UriKind.Absolute, out var url) || url.Scheme != Uri.UriSchemeHttps))
            throw new InvalidDataException("Opening civil authority must match the scenario and cite usable sources.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in catalog.Cases)
        {
            if (string.IsNullOrWhiteSpace(item.Id) || !ids.Add(item.Id) || string.IsNullOrWhiteSpace(item.Title) ||
                string.IsNullOrWhiteSpace(item.GeographicScope) || item.DisplayFor is not { Count: > 0 } ||
                item.DisplayFor.Distinct(StringComparer.Ordinal).Count() != item.DisplayFor.Count ||
                item.DisplayFor.Any(id => !territories.ContainsKey(id)) || item.Evidence is not { Count: > 0 } ||
                item.Evidence.Any(record => string.IsNullOrWhiteSpace(record.Title) || string.IsNullOrWhiteSpace(record.Detail) ||
                    string.IsNullOrWhiteSpace(record.Locator) || !catalog.Sources.ContainsKey(record.Source) || record.On > start))
                throw new InvalidDataException($"Invalid opening civil authority case {item.Id}.");

            if (item.CivilAreas is not { } areas) continue;
            if (!catalog.Sources.ContainsKey(areas.Source) || areas.AreaA is < 0 or > 100 ||
                areas.AreaB is < 0 or > 100 || areas.AreaA + areas.AreaB > 100 || areas.Transfers is null)
                throw new InvalidDataException($"Invalid opening area coverage for {item.Id}.");
            var previous = start;
            foreach (var move in areas.Transfers)
            {
                if (move.On <= previous || move.FromBToA is < 0 or > 100 || move.FromCToB is < 0 or > 100 ||
                    move.FromCToA is < 0 or > 100 || move.FromBToA > areas.At(previous).AreaB)
                    throw new InvalidDataException($"Invalid civil area transfer for {item.Id}.");
                var next = areas.At(move.On);
                if (next.AreaA + next.AreaB > 100)
                    throw new InvalidDataException($"Civil area transfers exceed the territory of {item.Id}.");
                previous = move.On;
            }
        }
    }

    private static void Validate(HistoricalWorld history, DateOnly start, HashSet<string> governmentIds, HashSet<string> regions)
    {
        if (history.Date != start || !governmentIds.SetEquals(history.Currencies.Keys) ||
            !governmentIds.SetEquals(history.NuclearPolicies.Keys) || !governmentIds.IsSubsetOf(history.Territories.Keys) ||
            !regions.SetEquals(history.Terrain.Keys) || !governmentIds.IsSupersetOf(history.Religions.Keys))
            throw new InvalidDataException("Historical world coverage does not match the opening scenario.");

        foreach (var (id, identity) in history.Territories)
        {
            if (identity.Mandate is not { } m) continue;
            bool ValidPartner(string? partner) => partner == null || partner != id && governmentIds.Contains(partner);
            if (!governmentIds.Contains(id) || m.Kind is not ("International" or "Disputed" or "Interim" or "Autonomy") ||
                string.IsNullOrWhiteSpace(m.Civil) || string.IsNullOrWhiteSpace(m.Military) ||
                m.Sovereign != null || !ValidPartner(identity.Sovereign) || !ValidPartner(m.Claimant) ||
                identity.StateFlag is not { Length: > 0 } flag ||
                flag.Any(ch => !char.IsAsciiLetterLower(ch) && !char.IsAsciiDigit(ch) && ch != '-'))
                throw new InvalidDataException($"Invalid territorial mandate for {id}.");
        }

        bool ValidMonetaryInstitution(OpeningMonetaryInstitution? institution) => institution is null ||
            !string.IsNullOrWhiteSpace(institution.Name) && history.Sources.ContainsKey(institution.Source);

        if (history.Currencies.Values.Any(currency => currency.UnitsPerDollar is { } rate && (!double.IsFinite(rate) || rate <= 0) ||
            string.IsNullOrWhiteSpace(currency.HistoricalCode) || string.IsNullOrWhiteSpace(currency.ActiveName) ||
            string.IsNullOrWhiteSpace(currency.Authority) || !history.Sources.ContainsKey(currency.Source) ||
            currency.AuthoritySource is { } authority && !history.Sources.ContainsKey(authority) ||
            currency.PegSource is { } pegSource && !history.Sources.ContainsKey(pegSource) ||
            !ValidMonetaryInstitution(currency.HistoricalAuthority) || !ValidMonetaryInstitution(currency.OpeningCashIssuer) ||
            (currency.HistoricalRegimeSource is not null) != !string.IsNullOrWhiteSpace(currency.HistoricalRegime) ||
            currency.HistoricalRegimeSource is { } regime && !history.Sources.ContainsKey(regime)) ||
            history.Territories.Values.Any(territory => !history.Sources.ContainsKey(territory.Source) ||
                territory.RegionalFlagChange is { } change && (change.On <= start || string.IsNullOrWhiteSpace(change.Status) ||
                    !Uri.TryCreate(territory.FlagEvidence, UriKind.Absolute, out var evidence) || evidence.Scheme != Uri.UriSchemeHttps) ||
                territory.BoundarySources is { } boundaries &&
                    (boundaries.Count == 0 || boundaries.Any(boundary => !history.Sources.ContainsKey(boundary)) ||
                     string.IsNullOrWhiteSpace(territory.BoundaryHash)) ||
                territory.FlagSprite is not (null or "territorial") || territory.FlagVerifiedYear > start.Year ||
                territory.Flag is { } flag && (flag.Length == 0 || flag.Any(character => !char.IsAsciiLetterLower(character) && !char.IsAsciiDigit(character) && character != '-'))) ||
            history.NuclearPolicies.Values.Any(policy => !history.Sources.ContainsKey(policy.Source) ||
                policy.Warheads is { } stock && (stock.Count <= 0 || stock.On == default || stock.On > start ||
                    string.IsNullOrWhiteSpace(stock.Source) || !history.Sources.ContainsKey(stock.Source)) ||
                policy.NoFirstUse is { } pledge && (pledge.On == default || pledge.On > start ||
                    !history.Sources.ContainsKey(pledge.Source)) ||
                policy.NptEvidence is { } evidence && (string.IsNullOrWhiteSpace(evidence.PublishedName) ||
                    evidence.Date < new DateOnly(1968, 7, 1) || evidence.Date > start ||
                    !history.Sources.ContainsKey(evidence.Source))))
            throw new InvalidDataException("Historical definitions require usable values and known sources.");

        if (history.Terrain.Values.Any(terrain => terrain.Samples < 1 || !double.IsFinite(terrain.MeanElevation) ||
            !UnitFraction(terrain.HighlandShare) || !UnitFraction(terrain.RuggedShare) || !UnitFraction(terrain.TransportAccess)) ||
            history.Religions.Values.Any(religion => religion.Year > start.Year || religion.Shares.Count == 0 ||
                religion.Shares.Values.Any(share => !UnitFraction(share)) || religion.Shares.Values.Sum() > 1.005 ||
                !history.Sources.ContainsKey(religion.Source)))
            throw new InvalidDataException("Invalid historical terrain or religion profile.");

        if (history.Organizations.Select(organization => organization.Id).Distinct(StringComparer.Ordinal).Count() != history.Organizations.Count ||
            history.Organizations.Any(organization => !ValidOrganization(organization, start, governmentIds, history.Sources)) ||
            history.Assurances.Any(assurance => assurance.Since > start ||
                assurance.Procedure is { } rule && (rule.WithdrawalMonths is < 0 or > 120 ||
                    rule.Source != null && !history.Sources.ContainsKey(rule.Source) ||
                    rule.Body != null && !history.Organizations.Any(o => o.Id == rule.Body) ||
                    rule.AccessionArea is { } boundary && (boundary.Length < 3 || boundary.Any(point =>
                        point.Length != 2 || point[0] is not (>= -180 and <= 180) || point[1] is not (>= -90 and <= 90)))) ||
                !ValidMembers(assurance.Providers, governmentIds) || !ValidMembers(assurance.Recipients, governmentIds) ||
                assurance.ExcludedRegions?.Any(id => !regions.Contains(id)) == true || !history.Sources.ContainsKey(assurance.Source)))
            throw new InvalidDataException("Historical commitments must be effective at the opening and reference known governments.");

        if (history.Ctbt is { } ctbt && (ctbt.Opening != start || !governmentIds.IsSupersetOf(ctbt.Parties.Keys) ||
            ctbt.Parties.Values.Any(entry => !ValidDeposit(entry.SignatureDate, entry.RatificationDate, start))))
            throw new InvalidDataException("CTBT records must reference known governments and deposits by the opening date.");

        if (history.NuclearFreeZones is { } zones && (zones.Opening != start ||
            zones.Zones.Select(zone => zone.Id).Distinct(StringComparer.Ordinal).Count() != zones.Zones.Count ||
            zones.Zones.Any(zone => zone.EffectiveSince > start || zone.Sources.Count == 0 ||
                !governmentIds.IsSupersetOf(zone.Parties.Keys) ||
                zone.Parties.Values.Any(entry => !ValidDeposit(entry.SignatureDate, entry.RatificationDate, start) ||
                    entry.EffectiveDate is { } effect &&
                    (effect > start || effect < zone.EffectiveSince || entry.RatificationDate is null || effect < entry.RatificationDate)))))
            throw new InvalidDataException("Nuclear-free zone records require valid opening dates and known governments.");

        if (history.PhysicalAtlas is { } atlas && (atlas.Opening != start || !regions.SetEquals(atlas.Regions.Keys) ||
            atlas.Regions.Values.Any(row => !ValidGrid(row.Climate) || !ValidGrid(row.LandCover))))
            throw new InvalidDataException("Historical physical layers must cover the opening atlas and contain valid fractions.");

        if (history.FlagReferences is { } references && (!governmentIds.IsSupersetOf(references.Territories.Keys) ||
            references.Territories.Values.Any(reference => string.IsNullOrWhiteSpace(reference.Title) ||
                string.IsNullOrWhiteSpace(reference.Description))))
            throw new InvalidDataException("Flag references must describe known opening governments.");
    }

    private static bool ValidGrid(GridProfile? grid) => grid is null || grid.Samples > 0 && grid.Shares.Count > 0 &&
        grid.Shares.Values.All(UnitFraction) && Math.Abs(grid.Shares.Values.Sum() - 1) <= 0.001;

    private static bool ValidDeposit(DateOnly signature, DateOnly? ratification, DateOnly start) =>
        signature != default && signature <= start && !(ratification > start || ratification < signature);

    private static bool ValidMembers(string[] members, HashSet<string> governmentIds) => members.Length > 0 &&
        members.Distinct(StringComparer.Ordinal).Count() == members.Length && governmentIds.IsSupersetOf(members);

    private static bool ValidOrganization(HistoricalOrganization organization, DateOnly start, HashSet<string> governmentIds,
        IReadOnlyDictionary<string, WorldSim.Core.HistoricalSource> sources)
    {
        bool ValidDate(DateOnly date) => date != default && date >= organization.EffectiveSince && date <= start;
        return ValidDate(organization.EffectiveSince) && ValidMembers(organization.Members, governmentIds) &&
            sources.ContainsKey(organization.Source) &&
            (organization.Preference is not { } terms ||
                UnitFraction(terms.IndustrialRelief) && UnitFraction(terms.PrimaryRelief)) &&
            (organization.SupportingSources?.All(sources.ContainsKey) ?? true) &&
            (organization.MemberSince is not { } dates || dates.Count == organization.Members.Length &&
                organization.Members.All(id => dates.TryGetValue(id, out var date) && ValidDate(date))) &&
            (organization.OtherMembers?.All(entry => !string.IsNullOrWhiteSpace(entry.Key) &&
                !governmentIds.Contains(entry.Key) && ValidDate(entry.Value)) ?? true) &&
            (organization.Restrictions?.All(entry => governmentIds.Contains(entry.Key) &&
                !string.IsNullOrWhiteSpace(entry.Value.Status) && ValidDate(entry.Value.Since) &&
                sources.ContainsKey(entry.Value.Source) && !(entry.Value.Since < organization.MemberSince?.GetValueOrDefault(entry.Key)))
                ?? true);
    }

    private static bool UnitFraction(double number) => double.IsFinite(number) && number is >= 0 and <= 1;

    private sealed record LocalLandCover(Dictionary<string, Dictionary<string, double>> Profiles);
}
