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
        scenario = PoliticalCatalogLoader.Apply(scenario, path);
        scenario = HistoricalWorldLoader.Apply(scenario, path);
        scenario = SecurityData.Apply(scenario, path);
        if (scenario.GlobalCalibration) scenario = WorldCalibration.Apply(scenario, path);
        if (scenario.EventCatalog is { } catalog)
        {
            if (Path.GetFileName(catalog) != catalog || !catalog.EndsWith(".json", StringComparison.Ordinal))
                throw new InvalidDataException("A random event catalog must be a JSON file in the scenario's catalogs directory.");
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            var events = EventCatalog.Load(Path.Combine(directory, "..", "catalogs", catalog));
            if (events.Count == 0 || events.Values.Any(item => item.Runtime is null))
                throw new InvalidDataException("All definitions in a live random event catalog must specify an effect.");
            scenario = scenario with { RandomEvents = [.. events.Values.OrderBy(item => item.Id, StringComparer.Ordinal)] };
        }
        Validate(scenario);
        InstitutionalData.Validate(scenario);
        SecurityData.Validate(scenario);
        return scenario with
        {
            Countries = [.. scenario.Countries.Select(country => country with { Institutions = InstitutionProfiles.Opening(country) })],
        };
    }

    private static void Validate(Scenario scenario)
    {
        if (scenario.Version != 1 || scenario.SaveGeneration < 0 || scenario.Countries.IsDefaultOrEmpty || scenario.Currencies.IsDefaultOrEmpty
            || scenario.EnergyLinks.IsDefault || scenario.Start.Day != 1 || scenario.Start.Year >= 9999)
        {
            throw new InvalidDataException("The scenario version, dates or required collections are invalid.");
        }

        var countries = scenario.Countries.ToDictionary(country => country.Id, StringComparer.Ordinal);
        BankingData.Validate(scenario, countries);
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
            if (country.OpeningDemand is { } demand && (!InRange(demand.ConsumptionShare) ||
                demand.ConsumptionShare <= 0 || !InRange(demand.InvestmentShare) || demand.InvestmentShare <= 0 ||
                !double.IsFinite(demand.PotentialGrowth) || demand.PotentialGrowth is < 0 or > 0.15 || !InRange(demand.GrossSavingShare) ||
                !double.IsFinite(demand.OpeningCycle) || demand.OpeningCycle is < -.08 or > .12 ||
                !InRange(demand.OilExpansion) || !double.IsFinite(demand.OpeningOilTwh) || demand.OpeningOilTwh < 0 ||
                demand.OilExpansion > 0 && demand.OpeningOilTwh == 0))
                throw new InvalidDataException($"Invalid opening demand for {country.Id}.");
            if (country.OpeningDemand?.IncomeShares is { } shares &&
                (shares.Count != 5 || shares.Any(s => !InRange(s) || s <= 0) ||
                 !shares.SequenceEqual(shares.Order()) || Math.Abs(shares.Sum() - 1) > .003))
                throw new InvalidDataException($"Invalid household income shares for {country.Id}.");
            if (country.ResearchOutputShare is { } research && !InRange(research))
                throw new InvalidDataException($"Invalid research share for {country.Id}.");
            if (country.Fiscal is { } fiscal && (!Nonnegative(fiscal.PayrollContributionRate) || fiscal.PayrollContributionRate > 0.6 ||
                !Nonnegative(fiscal.CivilPurchasesShare) || fiscal.CivilPurchasesShare > 1))
                throw new InvalidDataException($"Invalid fiscal calibration for {country.Id}.");
            if (country.Safety is { } safety &&
                (!Nonnegative(safety.Property) || !Nonnegative(safety.Violence) || !Nonnegative(safety.Fraud) ||
                 !Nonnegative(safety.Corruption) || !Nonnegative(safety.Reporting) || safety.Reporting > 1 ||
                 !Nonnegative(safety.Recording) || safety.Recording > 1 || !Nonnegative(safety.PoliceFtePer100k) ||
                 !Nonnegative(safety.CourtCasesPer100k) ||
                 safety.IntentionalHomicideVictimsPer100k is { } victims && (!Nonnegative(victims) || victims > safety.Violence)))
            {
                throw new InvalidDataException($"Invalid public safety calibration for {country.Id}.");
            }
            if (country.Opening is { } opening)
            {
                ValidateOpening(opening);
            }
            if (country.ElectionLaw is { } law)
            {
                ValidateElectionLaw(law, scenario.Start, country.Assembly?.ConvenesOn);
            }
            if (country.ExecutiveElectionLaw is { } executive)
            {
                ValidateExecutiveElectionLaw(executive, scenario.Start);
            }
            if (country.Leadership is { } leadership &&
                (!ValidOpeningOffice(leadership.Opening, scenario.Start) ||
                 leadership.FictionalNames is not { Count: 0 or >= 2 } names || names.Any(string.IsNullOrWhiteSpace) ||
                 names.Distinct(StringComparer.Ordinal).Count() != names.Count))
            {
                throw new InvalidDataException($"Invalid leadership profile for {country.Id}.");
            }
            if (country.Assembly is { } assembly)
            {
                ValidateAssembly(country, assembly, scenario.Start);
            }
            country.PoliticalBaseline?.Landscape?.Validate(country, scenario.Start);
            if (country.Leadership?.Appointments is { } appointments)
            {
                var previousAppointment = scenario.Start;
                foreach (var appointment in appointments)
                {
                    if (country.ExecutiveElectionLaw is not null || country.ParliamentaryProfile is not null ||
                        country.Leadership.ChangesWithCabinet || appointment.Date <= previousAppointment ||
                        appointment.Date.Year >= 9999 || string.IsNullOrWhiteSpace(appointment.Authority) ||
                        string.IsNullOrWhiteSpace(appointment.Affiliation) || !IsHistoricalSource(appointment.Source))
                        throw new InvalidDataException($"Invalid executive appointment for {country.Id}.");
                    previousAppointment = appointment.Date;
                }
            }
            if (country.ParliamentaryProfile is { } profile)
            {
                ValidateParliamentaryProfile(country, profile, scenario.Start);
            }
        }

        var regions = scenario.Countries.SelectMany(country => country.Regions)
            .ToDictionary(region => region.Id, StringComparer.Ordinal);
        if (scenario.CivicInputs is { } inputs &&
            (inputs.Any(input => string.IsNullOrWhiteSpace(input.Id) || string.IsNullOrWhiteSpace(input.Topic) ||
                !regions.ContainsKey(input.RegionId) || input.Date <= scenario.Start || input.Date.Year >= 9999 ||
                input.Kind is not ("strike" or "confirmedDisorder" or "reportingReform") ||
                input.Kind == "confirmedDisorder" && string.IsNullOrWhiteSpace(input.ConfirmedCause) ||
                input.PlannedHours < 0 || input.InterruptedHours < 0 || input.OtherAbsences < 0 || input.Overlap < 0 ||
                input.Kind == "strike" && (input.InterruptedHours > input.PlannedHours ||
                    input.OtherAbsences > input.PlannedHours || input.Overlap > Math.Min(input.InterruptedHours, input.OtherAbsences))) ||
             inputs.Select(input => input.Id).Distinct(StringComparer.Ordinal).Count() != inputs.Count ||
             inputs.Where(input => input.Kind == "confirmedDisorder").GroupBy(input =>
                (input.RegionId, input.Date, input.ConfirmedCause)).Any(cause => cause.Count() != 1)))
        {
            throw new InvalidDataException("A civic input requires a unique id, valid date and regional evidence.");
        }
        if (regions.Values.Any(region => region.Population <= 0 || region.AreaKm2 <= 0
            || region.MonthlyOutputMillions <= 0 || region.IndustrialShare is < 0 or > 0.97
            || region.OpeningEnergyStock < 0 || region.EnergyProduction < 0 || region.EssentialEnergy < 0
            || region.IndustrialEnergy < 0))
        {
            throw new InvalidDataException("Regional calibration values are out of range.");
        }

        foreach (var region in regions.Values)
        {
            if (!double.IsFinite(region.OpeningTechnology) || region.OpeningTechnology <= 0 ||
                region.Labor is { } labor && (!InRange(labor.IndustrialJobShare) || !double.IsFinite(labor.MonthlyHoursPerJob) ||
                    labor.MonthlyHoursPerJob <= 0 || !double.IsFinite(labor.WageMultiplier) || labor.WageMultiplier <= 0 ||
                    labor.ReferenceMonthlyHoursPerJob is { } hours && (!double.IsFinite(hours) || hours <= 0)) ||
                region.OpeningInflation is { } inflation && (!double.IsFinite(inflation) || inflation <= -1) ||
                region.HouseholdEnergySeason is { } season && (season.Count != 12 ||
                    season.Any(weight => !double.IsFinite(weight) || weight <= 0) || Math.Abs(season.Sum() - 12) > 1e-8))
                throw new InvalidDataException($"Invalid regional opening references for {region.Id}.");
            if (region.Opening is { } opening)
            {
                ValidateOpening(opening);
            }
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
        var seasonalShortfalls = scenario.SeasonalHarvestShortfalls ?? [];
        if (seasonalShortfalls.Any(item => string.IsNullOrEmpty(item.CountryId) || !countries.ContainsKey(item.CountryId) ||
            item.Month.Day != 1 || item.Month.Month != SeasonalHarvestShortfall.HarvestMonth || item.Month < scenario.Start || item.Month.Year >= 9999 ||
            !double.IsFinite(item.LostShare) || item.LostShare is <= 0 or > 1 || string.IsNullOrWhiteSpace(item.Source)) ||
            seasonalShortfalls.Select(item => (item.CountryId, item.Month)).Distinct().Count() != seasonalShortfalls.Length)
        {
            throw new InvalidDataException("A seasonal shortfall must reference a unique country and harvest month.");
        }
        if (scenario.HarvestWeather is { } weather)
        {
            var areas = new HashSet<string>(StringComparer.Ordinal);
            var assigned = new HashSet<string>(StringComparer.Ordinal);
            var observed = new HashSet<(string, DateOnly)>();
            if ((weather.ObservedHarvests ?? []).Any(item => !countries.ContainsKey(item.CountryId) || item.Month.Day != 1 ||
                item.Month < scenario.Start || !observed.Add((item.CountryId, item.Month))))
                throw new InvalidDataException("Observed harvests must have a unique country and month.");
            if (weather.Areas.IsDefaultOrEmpty || weather.Areas.Any(area => string.IsNullOrWhiteSpace(area.Id) || !areas.Add(area.Id) ||
                string.IsNullOrWhiteSpace(area.Name) || area.RegionIds.IsDefaultOrEmpty ||
                area.RegionIds.Any(region => string.IsNullOrWhiteSpace(region) || !regions.ContainsKey(region) || !assigned.Add(region))))
                throw new InvalidDataException("Invalid harvest weather areas. Regions must be known and assigned only once.");
        }
        var pensionCountries = new HashSet<string>(StringComparer.Ordinal);
        if ((scenario.Pensions ?? []).Any(pension => string.IsNullOrWhiteSpace(pension.CountryId) ||
            !countries.TryGetValue(pension.CountryId, out var country) || !pensionCountries.Add(pension.CountryId) ||
            !double.IsFinite(pension.AnnualSpendingMillions) || pension.AnnualSpendingMillions < 0 ||
            pension.OpeningBeneficiaries < 0 || pension.OpeningBeneficiaries > country.Regions.Sum(region => region.Population) ||
            (pension.AnnualSpendingMillions == 0) != (pension.OpeningBeneficiaries == 0) ||
            pension.OpeningBeneficiaries == 0 && country.Fiscal?.Treasury?.BeneficiaryShare != 0 ||
            !IsHistoricalSource(pension.Source)))
            throw new InvalidDataException("Invalid pension calibration.");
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
            if (scenario.Migration is { } migration)
                MigrationData.Validate(migration, regions.Keys, countries.Keys);
        }
        PublicInvestmentData.Validate(scenario);
        if (scenario.Technology is { } technology &&
            (!InRange(technology.ResearchInvestmentShare) || !InRange(technology.MonthlyAdoptionLimit) || !InRange(technology.AnnualTradeDiffusion)))
            throw new InvalidDataException("Technology policy shares must be between zero and one.");

        static bool InRange(double value) => value is >= 0 and <= 1;
    }

    private static void ValidateOpening(OpeningStatistics opening)
    {
        if (!Nonnegative(opening.Employment) || opening.Employment is <= 0 or > 1 ||
            !Nonnegative(opening.LaborForceShare) || opening.LaborForceShare is <= 0 or > 1 ||
            !Nonnegative(opening.PurchasingPower) || opening.PurchasingPower == 0 ||
            !Nonnegative(opening.Satisfaction) || opening.Satisfaction > 100 ||
            !Nonnegative(opening.EducationCoverage) || opening.EducationCoverage > 1 ||
            !Nonnegative(opening.HealthCoverage) || opening.HealthCoverage > 1 ||
            !Nonnegative(opening.GovernmentSupport) || opening.GovernmentSupport > 100)
        {
            throw new InvalidDataException("Opening statistics are out of range.");
        }
    }

    private static void ValidatePollingCalendar(OpeningPoll? notice, PollingWindow? window, DateOnly start,
        bool executive)
    {
        if (notice is { } call && (call.KnownBy == default || call.KnownBy > start ||
            call.Vote <= start || call.Vote.Year >= 9999 || !IsHistoricalSource(call.Source) ||
            call.Inauguration is { } ceremony && (!executive || ceremony <= call.Vote ||
            ceremony.DayNumber - call.Vote.DayNumber > 365 || ceremony is { Month: 2, Day: 29 })))
            throw new InvalidDataException("A call to the polls requires an opening record and a valid future poll.");
        if (window is { } rule && (!Enum.IsDefined(rule.Weekday) || rule.OffsetDays is < -180 or > 180 ||
            rule.Month.HasValue != rule.Day.HasValue || rule.Month is < 1 or > 12 ||
            rule.Month is int month && (rule.Day < 1 || rule.Day > DateTime.DaysInMonth(2001, month)) ||
            !IsHistoricalSource(rule.Source)))
            throw new InvalidDataException("An expiry-based election window requires a weekday, term anchor and source.");
    }

    private static void ValidateElectionLaw(ElectionLaw law, DateOnly start, DateOnly? convening)
    {
        ValidatePollingCalendar(law.Notice, law.Window, start, false);
        var activeFrom = convening ?? start;
        var validPreviousPoll = convening.HasValue
            ? law.PreviousElection >= start && law.PreviousElection <= activeFrom
            : law.PreviousElection < start;
        if (string.IsNullOrWhiteSpace(law.Chamber) || law.TermYears is < 1 or > 12 ||
            !validPreviousPoll || law.FirstElection <= activeFrom || law.FirstElection.Year >= 9999 ||
            law.PollingMonth is < 1 or > 12 || !ValidPollingRule(law.PollingWeekday, law.PollingWeek, law.PollingStartDay) ||
            (law.SharedSchedule?.TermIsEstimated != true && !IsHistoricalSource(law.LawSource)) ||
            (law.HasObservedFirstPoll && !IsHistoricalSource(law.ElectionSource)))
        {
            throw new InvalidDataException("A historical election law requires a sourced date, term and polling schedule.");
        }

        var previous = activeFrom;
        foreach (var amendment in law.Amendments ?? [])
        {
            if (amendment.EffectiveDate <= previous || amendment.EffectiveDate == DateOnly.MaxValue ||
                amendment.AdoptedOn > amendment.EffectiveDate || amendment.AdoptedOn == DateOnly.MinValue ||
                amendment.TermYears is < 1 or > 12 || amendment.PollingMonth is < 1 or > 12 ||
                (amendment.PollingWeek is { } week &&
                    (amendment.PollingMonth is null || !ValidPollingRule(law.PollingWeekday, week, law.PollingStartDay))))
            {
                throw new InvalidDataException("Election law amendments must be in effective-date order and have a valid term.");
            }
            previous = amendment.EffectiveDate;
        }

        if (law.ObservedFollowingPolls is not { Count: > 0 } followingPolls) return;
        if (!law.HasObservedFirstPoll)
        {
            throw new InvalidDataException("Legislative poll history requires sourced dates following an observed first poll.");
        }

        previous = law.FirstElection;
        foreach (var poll in followingPolls)
        {
            if (poll <= previous || poll.Year >= 9999)
            {
                throw new InvalidDataException("Historical legislative polling dates must be in chronological order.");
            }
            previous = poll;
        }
    }

    private static void ValidateAssembly(CountryDefinition country, AssemblyDefinition assembly, DateOnly start)
    {
        var convening = assembly.ConvenesOn;
        var validOpeningDate = assembly.Opening is { } baseline && (convening is { } date
            ? date > start && date.Year < 9999 && baseline.Date >= start && baseline.Date <= date &&
                IsHistoricalSource(assembly.ConveningSource)
            : baseline.Date < start && assembly.ConveningSource is null);
        if ((country.ElectionLaw is null && (string.IsNullOrWhiteSpace(assembly.Chamber) || assembly.Results is { Count: > 0 })) ||
            assembly.Parties is not { Count: > 0 } ||
            assembly.Parties.Any(pair => string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value?.Name) ||
                pair.Value.Wings is { } wings && (pair.Value.Unaffiliated || wings.Count != 3 ||
                    wings.Any(string.IsNullOrWhiteSpace) || wings.Distinct(StringComparer.Ordinal).Count() != wings.Count) ||
                pair.Value.Platform is { } platform && (pair.Value.Unaffiliated || platform.From == default || platform.Until <= platform.From ||
                    !InScoreRange(platform.EconomicFreedom) || !InScoreRange(platform.SocialProgress))) ||
            !validOpeningDate || !ValidAssemblyBaseline(assembly.Opening, assembly.Parties) ||
            assembly.Caucuses is { } sitting && (sitting.Since < assembly.Opening.Date || sitting.Since > start ||
                !ValidAssemblyBaseline(new(sitting.Since, assembly.Opening.Size, sitting.Seats, sitting.Cabinet), assembly.Parties)) ||
            assembly.Results is null || assembly.Results.Any(pair => pair.Value is not { } result ||
                result.ExecutiveCaucus != null || pair.Key != result.Date.Year || result.Date < start || result.Date <= convening ||
                !ValidAssemblyBaseline(result, assembly.Parties)))
        {
            throw new InvalidDataException($"Invalid assembly data for {country.Id}.");
        }
        assembly.Opening.ExecutiveCaucus?.Validate(country, assembly);
        assembly.Map?.Validate(country);
        ValidateEarlyElectionMotions(country, assembly, start);
        ParliamentaryEventsData.Validate(country, assembly, start);
    }

    private static bool InScoreRange(double value) => value is >= 0 and <= 100;

    private static void ValidateEarlyElectionMotions(CountryDefinition country, AssemblyDefinition assembly, DateOnly start)
    {
        var previousVote = start;
        foreach (var motion in assembly.EarlyElectionMotions ?? [])
        {
            if (motion is null || country.ElectionLaw is not { FormsGovernment: true } || motion.VoteOn <= previousVote ||
                motion.AssemblyElectedOn < assembly.Opening.Date || motion.AssemblyElectedOn >= motion.VoteOn ||
                motion.VoteOn >= motion.PollOn || motion.PollOn.Year >= 9999 ||
                motion.SupportNumerator <= 0 || motion.SupportDenominator <= motion.SupportNumerator ||
                motion.SupportingParties is not { Count: > 0 } supporters || string.IsNullOrWhiteSpace(motion.Sponsor) ||
                !supporters.Contains(motion.Sponsor, StringComparer.Ordinal) ||
                supporters.Distinct(StringComparer.Ordinal).Count() != supporters.Count ||
                supporters.Any(id => string.IsNullOrWhiteSpace(id) || !assembly.Parties.TryGetValue(id, out var party) || party.Unaffiliated) ||
                !IsHistoricalSource(motion.Source))
            {
                throw new InvalidDataException($"Invalid early election motion for {country.Id}.");
            }
            previousVote = motion.VoteOn;
        }
    }

    private static bool ValidAssemblyBaseline(AssemblyBaseline baseline, IReadOnlyDictionary<string, AssemblyParty> parties) =>
        baseline.Date != default && baseline.Size is >= 2 and <= 10000 && baseline.Seats is { Count: > 0 } seats &&
        seats.All(pair => pair.Value > 0 && pair.Value <= baseline.Size && parties.ContainsKey(pair.Key)) &&
        seats.Sum(pair => (long)pair.Value) == baseline.Size &&
        (baseline.Appointed is not { } appointed || (baseline.Cabinet is not null &&
            appointed >= baseline.Date && appointed.DayNumber - baseline.Date.DayNumber <= 180)) &&
        (baseline.Cabinet is null || (baseline.Cabinet.Count > 0 && baseline.Cabinet.Distinct(StringComparer.Ordinal).Count() == baseline.Cabinet.Count &&
            baseline.Cabinet.All(id => seats.ContainsKey(id) && !parties[id].Unaffiliated))) &&
        (baseline.Confidence is null || (baseline.Cabinet is { } cabinet &&
            baseline.Confidence.Parties is { Count: > 0 } supporters &&
            supporters.Distinct(StringComparer.Ordinal).Count() == supporters.Count &&
            supporters.All(id => !string.IsNullOrWhiteSpace(id) && seats.ContainsKey(id) &&
                !parties[id].Unaffiliated && !cabinet.Contains(id, StringComparer.Ordinal)) &&
            IsHistoricalSource(baseline.Confidence.Source) &&
            (baseline.Confidence.EffectiveOn is not { } effective ||
                (effective >= (baseline.Appointed ?? baseline.Date) && effective < DateOnly.MaxValue))));

    private static void ValidateParliamentaryProfile(CountryDefinition country, ParliamentaryProfile profile, DateOnly start)
    {
        var last = start;
        foreach (var succession in profile.Successions ?? [])
        {
            if (succession.Date <= last || succession.Date.Year >= 9999 ||
                succession.Procedure is not ("dynastic succession" or "constitutional appointment") || !IsHistoricalSource(succession.Source))
                throw new InvalidDataException($"Invalid head-of-state succession in {country.Id}.");
            last = succession.Date;
        }

        if (country.ElectionLaw is not { FormsGovernment: true } || country.ExecutiveElectionLaw is not null ||
            !ValidOpeningOffice(profile.HeadOfGovernment, start) || !ValidOpeningOffice(profile.HeadOfState, start) ||
            profile.HeadOfStateTermYears is < 1 or > 12 || !IsHistoricalSource(profile.CabinetSource) ||
            profile.OpeningGoverningParties is not { Count: > 0 } parties || parties.Any(string.IsNullOrWhiteSpace) ||
            parties.Distinct(StringComparer.OrdinalIgnoreCase).Count() != parties.Count)
        {
            throw new InvalidDataException("A parliamentary profile requires a cabinet-forming legislature and sourced opening officeholders.");
        }
        if (profile.HeadOfStateTermYears is { } years &&
            (!IsHistoricalSource(profile.HeadOfStateTermSource) || profile.HeadOfState.InOfficeSince.Year > 9999 - years ||
                profile.HeadOfState.InOfficeSince.AddYears(years) <= start))
        {
            throw new InvalidDataException("A fixed head-of-state term requires a source and an incumbent with an active term.");
        }
    }

    private static bool ValidOpeningOffice(OpeningOffice? office, DateOnly start) =>
        office is not null && !string.IsNullOrWhiteSpace(office.Title) && !string.IsNullOrWhiteSpace(office.Holder) &&
        office.InOfficeSince != default && office.InOfficeSince <= start && IsHistoricalSource(office.Source);

    private static void ValidateExecutiveElectionLaw(ExecutiveElectionLaw law, DateOnly start)
    {
        ValidatePollingCalendar(law.Notice, law.Window, start, true);
        if (law.PollingMonth is < 1 or > 12 || law.Notice != null && (law.OpeningRunoff != null || law.Transfer != null))
            throw new InvalidDataException("Invalid presidential calendar or conflicting opening mandate.");
        law.Voting?.Validate(law.RunoffDelayDays);
        if (law.Transfer is { } transfer && (law.OpeningRunoff != null || transfer.Poll >= start ||
                transfer.Poll <= law.OpeningOfficeholder?.TermStarted || transfer.Transition is not { Winner: { } incoming } ||
                transfer.Transition.Inauguration <= start || transfer.Transition.Inauguration >= law.FirstElection ||
                transfer.Transition.IncumbentReelected != (incoming.Name == law.OpeningOfficeholder?.Name)) ||
            law.OpeningRunoff is { } runoff && (law.RunoffDelayDays == null || runoff.FirstRound >= start ||
                runoff.FirstRound <= law.PreviousElection || runoff.Poll <= start || runoff.Poll >= law.FirstElection ||
                runoff.First.PartyId == runoff.Second.PartyId || runoff.FirstShare < runoff.SecondShare ||
                runoff.FirstShare > 50 || runoff.SecondShare <= 0 || runoff.FirstShare + runoff.SecondShare > 100) ||
            law.Interval is < 1 or > 12 || law.Interval > 1 && (law.MaximumConsecutiveTerms != 1 || law.LifetimeLimit))
            throw new InvalidDataException("Inconsistent opening mandate or transfer.");
        if (string.IsNullOrWhiteSpace(law.Office) || law.TermYears is < 1 or > 12 || law.MaximumConsecutiveTerms < 1 ||
            law.OpeningOfficeholder is not { } opening || string.IsNullOrWhiteSpace(opening.Name) ||
            opening.ConsecutiveTerms < 0 || opening.ConsecutiveTerms > law.MaximumConsecutiveTerms ||
            law.PreviousElection == default || law.PreviousElection >= start ||
            opening.TermStarted <= law.PreviousElection || opening.TermStarted > start ||
            law.FirstElection <= start || law.FirstElection.Year >= 9999 || law.FirstInauguration <= law.FirstElection ||
            law.FirstInauguration.Year > law.FirstElection.Year + 1 ||
            (law.FirstInauguration.Month == 2 && law.FirstInauguration.Day == 29) ||
            (!law.ProjectByAnniversary && !ValidPollingRule(law.PollingWeekday, law.PollingWeek, law.PollingStartDay)) ||
            law.RunoffDelayDays is < 1 or > 90 || (!law.Estimated &&
                (!IsHistoricalSource(law.LawSource) || !IsHistoricalSource(law.PollingSource) || !IsHistoricalSource(law.ElectionSource))) ||
            !IsHistoricalSource(law.OfficeholderSource))
        {
            throw new InvalidDataException($"The executive schedule for {law.OpeningOfficeholder?.Name ?? law.Office} has invalid terms, dates or sources.");
        }

        // Check the whole recurring window so a calendar shift cannot move inauguration ahead of polling.
        var pollingStart = law.ProjectByAnniversary ? law.FirstElection.Day : law.PollingStartDay + (law.PollingWeek - 1) * 7;
        var pollingMonth = law.FirstElection.Month;
        var latestPollingDay = law.ProjectByAnniversary ? pollingStart : pollingStart + 6;
        if (latestPollingDay > DateTime.DaysInMonth(2001, pollingMonth) ||
            (law.FirstInauguration.Year == law.FirstElection.Year &&
                law.FirstInauguration <= new DateOnly(law.FirstElection.Year, pollingMonth, latestPollingDay)) ||
            (law.TermYears == 1 && law.FirstInauguration >= new DateOnly(law.FirstElection.Year + 1, pollingMonth, pollingStart)))
        {
            throw new InvalidDataException("The executive inauguration must fall between ordinary polling dates.");
        }
        var previousAmendment = start;
        foreach (var amendment in law.Amendments ?? [])
        {
            if (amendment.EffectiveDate <= previousAmendment || amendment.EffectiveDate == DateOnly.MaxValue ||
                amendment.AdoptedOn > amendment.EffectiveDate || amendment.AdoptedOn == DateOnly.MinValue ||
                amendment.ElectionsFrom < amendment.EffectiveDate ||
                amendment.TermYears is < 1 or > 12 || amendment.MaximumConsecutiveTerms is < 1 ||
                (amendment.TermYears is null && amendment.MaximumConsecutiveTerms is null && amendment.Inauguration is null) ||
                (amendment.AppliesToSittingTerm && (amendment.TermYears is null || amendment.ElectionsFrom is not null)) ||
                string.IsNullOrWhiteSpace(amendment.Description) || !IsHistoricalSource(amendment.Source))
            {
                throw new InvalidDataException("Executive amendments require ordered effective dates, sourced descriptions and valid rules.");
            }

            if (amendment.Inauguration is { } inauguration &&
                (inauguration.Month is < 1 or > 12 || inauguration.Day < 1 ||
                    inauguration.Day > DateTime.DaysInMonth(2001, inauguration.Month) ||
                    (law.FirstInauguration.Year == law.FirstElection.Year &&
                        (inauguration.Month, inauguration.Day).CompareTo((pollingMonth, latestPollingDay)) <= 0)))
            {
                throw new InvalidDataException("An amended executive inauguration must follow the recurring polling window.");
            }

            previousAmendment = amendment.EffectiveDate;
        }
    }

    private static bool ValidPollingRule(DayOfWeek weekday, int week, int startDay) =>
        Enum.IsDefined(weekday) && week is >= 1 and <= 4 && startDay >= 1 && startDay <= 29 - week * 7;

    private static bool IsHistoricalSource(string? source) =>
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
        var boundRoutes = new HashSet<(string Traffic, string Mode, string From, string To)>();
        foreach (var connection in transport.Connections)
        {
            if (string.IsNullOrEmpty(connection.FromTerminalId) || string.IsNullOrEmpty(connection.ToTerminalId) ||
                !terminals.TryGetValue(connection.FromTerminalId, out var from)
                || !terminals.TryGetValue(connection.ToTerminalId, out var to)
                || from.Mode != to.Mode || from.Id == to.Id || !boundRoutes.Add((connection.Traffic, from.Mode, from.RegionId, to.RegionId))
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
            "energy" => from.Mode == "port" && PublicInvestmentData.CanHandle(scenario, from, PublicCapacityKind.Energy)
                && PublicInvestmentData.CanHandle(scenario, to, PublicCapacityKind.Energy)
                && scenario.EnergyLinks.Count(link => link.FromRegionId == from.RegionId && link.ToRegionId == to.RegionId) == 1,
            "food" => PublicInvestmentData.CanHandle(scenario, from, PublicCapacityKind.Food)
                && PublicInvestmentData.CanHandle(scenario, to, PublicCapacityKind.Food)
                && scenario.FoodMarket?.Links.Count(link => link.FromRegionId == from.RegionId && link.ToRegionId == to.RegionId) == 1,
            "passengers" => PublicInvestmentData.CanHandle(scenario, from, PublicCapacityKind.Passengers)
                && PublicInvestmentData.CanHandle(scenario, to, PublicCapacityKind.Passengers)
                && scenario.Tourism?.Links.Any(link => (link.DepartureRegionId ?? link.FromRegionId) == from.RegionId
                    && (link.GatewayRegionId ?? link.ToRegionId) == to.RegionId
                    && link.Mode == (from.Mode == "airport" ? "air" : "sea")) == true,
            _ => false
        };

    private static void ValidatePublicServices(PublicServicesDefinition services, DateOnly start,
        Dictionary<string, string> owners)
    {
        if (services.AdmissionMonth is < 1 or > 12 || services.Regions.IsDefaultOrEmpty || services.HealthcareLinks.IsDefault ||
            services.Regions.Any(region => string.IsNullOrEmpty(region.RegionId) || !owners.ContainsKey(region.RegionId)
                || (region.Education is null && region.Healthcare is null)
                || region.AdmissionMonth is < 1 or > 12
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
            string.IsNullOrEmpty(staff.RegionId) || !profiles.TryGetValue(staff.RegionId, out var profile) || profile.Education is null
            || staff.Month.Month != (profile.AdmissionMonth ?? services.AdmissionMonth)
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
        static bool InvalidLeg(PassengerTransfer? leg, string? airport) => leg is not null &&
            (airport == null || leg.Mode is not ("road" or "rail" or "sea") || !double.IsFinite(leg.Km) || leg.Km <= 0);
        if (tourism.Links.Any(link => string.IsNullOrEmpty(link.FromRegionId) || string.IsNullOrEmpty(link.ToRegionId)
                || link.FromRegionId == link.ToRegionId || !regions.ContainsKey(link.FromRegionId)
                || !destinations.Contains(link.ToRegionId) || link.Mode is not ("air" or "road" or "rail" or "sea")
                || link.MonthlyCapacity <= 0 || !double.IsFinite(link.AnnualOvernightDemand) || link.AnnualOvernightDemand < 0
                || !double.IsFinite(link.AnnualDayDemand) || link.AnnualDayDemand < 0 || link.NightsPerStay is < 1 or > 365
                || !double.IsFinite(link.FareUsd) || link.FareUsd < 0
                || link.GatewayRegionId is { } gateway && (link.Mode is not ("air" or "sea") || !regions.ContainsKey(gateway)
                    || gateway == link.FromRegionId || gateway == link.ToRegionId)
                || link.DepartureRegionId is { } departure && (link.Mode is not ("air" or "sea") || !regions.ContainsKey(departure)
                    || departure == link.FromRegionId || departure == link.ToRegionId || departure == link.GatewayRegionId)
                || InvalidLeg(link.Access, link.DepartureRegionId) || InvalidLeg(link.Transfer, link.GatewayRegionId)
                || link.OperatorRegionId is { } provider && !regions.ContainsKey(provider))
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
                || profile.SecondHarvest is < 0 or > 12 || profile.SecondHarvest == profile.HarvestMonth
                || !double.IsFinite(profile.SecondShare) || profile.SecondShare is < 0 or >= 1
                || (profile.SecondHarvest == 0) != (profile.SecondShare == 0)
                || profile.ThirdHarvest is < 0 or > 12 || profile.ThirdHarvest == profile.HarvestMonth
                || profile.ThirdHarvest != 0 && (profile.SecondHarvest == 0 || profile.ThirdHarvest == profile.SecondHarvest)
                || !double.IsFinite(profile.ThirdShare) || profile.ThirdShare < 0 || profile.SecondShare + profile.ThirdShare >= 1
                || (profile.ThirdHarvest == 0) != (profile.ThirdShare == 0)
                || !double.IsFinite(profile.YieldPotential) || profile.YieldPotential <= 0
                || profile.Island is { } island && (string.IsNullOrWhiteSpace(island.Land)
                    || island.PeakMonth is < 1 or > 12 || !double.IsFinite(island.Exposure) || island.Exposure is <= 0 or > 1)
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
            || producer.AnnualHarvest == 0 || producer.Fraction(shortfall.Month.Month) <= 0
            || shortfall.Month.Day != 1 || shortfall.Month < start || shortfall.Month.Year >= 9999
            || !double.IsFinite(shortfall.LostShare) || shortfall.LostShare is <= 0 or > 1))
        {
            throw new InvalidDataException("The harvest shortfall must reference a producer's harvest month.");
        }
    }
}
