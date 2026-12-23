using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class PublicSafetyModel(CountryDefinition country, IReadOnlyList<CivicInput> inputs,
    IReadOnlyDictionary<string, long> regionalPopulation)
{
    private const int CoverageMonths = 12;
    private static readonly string[] Categories = ["Property", "Violence", "Fraud", "Corruption"];
    private static readonly SafetyCalibration Default = new(2100, 360, 235, 70, 0.47, 0.88, 85, 180);
    private readonly SafetyCalibration _calibration = country.Safety ?? Default;
    private readonly long _population = country.Regions.Sum(region => region.Population);
    private readonly double? _referenceServices = country.Fiscal is { CivilPurchasesShare: > 0 } fiscal
        ? country.Regions.Sum(region => region.MonthlyOutputMillions) * fiscal.CivilPurchasesShare : null;
    private readonly double _startingTrust = StartingTrust(country);
    private readonly ILookup<DateOnly, CivicInput> _inputs = inputs.OrderBy(input => input.Id, StringComparer.Ordinal).ToLookup(input => input.Date);

    internal static double StartingTrust(CountryDefinition definition) =>
        Math.Clamp(25 + (definition.Opening ?? OpeningStatistics.Default).GovernmentSupport * 0.5, 0, 100);

    public SafetyState Create() => new(_population * _calibration.PoliceFtePer100k / 100_000,
        _startingTrust, _startingTrust, _startingTrust, _calibration.Reporting, 0, 0, 0, [], [], []);

    public SafetyState Settle(SafetyState state, DateOnly month, double purchasingPower, double publicSpending,
        WorldEvent? cause, ImmutableArray<WorldEvent>.Builder events, long population, string authority = "National government",
        double safetyChange = 0, double? realPublicSpending = null, CountryState? prior = null, double riskResponse = .25)
    {
        var closedOn = month.AddMonths(1);
        var initialPower = (country.Opening ?? OpeningStatistics.Default).PurchasingPower;
        var incomePressure = Math.Clamp(1 - purchasingPower / initialPower, -1, 1);
        var funding = Math.Max(0, publicSpending) * 0.025;
        var staffingTarget = population * _calibration.PoliceFtePer100k / 100_000;
        // Keep nominal outlays on the statement, but compare real purchasing power per resident.
        var fundingRatio = _referenceServices is > 0
            ? Math.Clamp((realPublicSpending ?? publicSpending) / _referenceServices.Value *
                (_population / (double)Math.Max(1L, population)), 0, 1.15)
            : funding > 0 ? 1 : 0;
        var availability = Math.Min(1, 0.875 * fundingRatio);
        var fte = Economy.Adjust(state.PoliceFte, staffingTarget * (0.6 + 0.4 * fundingRatio), 0.12);
        var capacity = Whole(fte * 16 * availability);
        var quality = Math.Clamp(state.PoliceTrust / 100, 0, 1);
        var recording = _calibration.Recording;
        var reportingTarget = Math.Clamp(_calibration.Reporting + state.ReportingReform + (state.PoliceTrust - _startingTrust) * 0.003, 0, 1);
        var reporting = Economy.Adjust(state.Reporting, reportingTarget, 0.25);
        var rates = new[] { _calibration.Property, _calibration.Violence, _calibration.Fraud, _calibration.Corruption };
        var deviations = new[] { incomePressure * 0.3 - quality * 0.1, incomePressure * 0.1,
            incomePressure * 0.16, (_startingTrust - state.CourtTrust) * 0.003 };
        if (prior?.EconomyReport is { } economic && SouthernAfrica.Labour(country.Id) is { } opening)
        {
            var organized = .004 * (prior.Politics?.Power.Corruption ?? 30)
                + .18 * Math.Min(1, state.OpenCourtCases / Math.Max(1d, population * .01));
            var policing = .18 * quality * availability + .002 * state.CourtTrust;
            deviations[1] += .55 * (economic.Labour.YouthRate - opening.Youth)
                + .45 * (economic.Households.Gini - .42) + organized - policing;
            deviations[0] += .5 * organized - .3 * policing;
        }
        var seed = Seed(month, country.Id);
        var monthShare = DateTime.DaysInMonth(month.Year, month.Month) / (DateTime.IsLeapYear(month.Year) ? 366.0 : 365.0);
        var previous = state.Months.IsEmpty ? null : state.Months[^1];
        var crime = ImmutableArray.CreateBuilder<CrimeMonth>(Categories.Length);
        for (var index = 0; index < Categories.Length; index++)
        {
            var random = new Random(unchecked(seed * 31 + index));
            var risk = Economy.Adjust(previous?.Crime[index].Risk ?? 1, Math.Clamp(1 + deviations[index], 0.5, 2), riskResponse);
            var occurs = Poisson(random, population * monthShare * rates[index] * risk / 100_000);
            var reports = Binomial(random, occurs, reporting);
            var recorded = Binomial(random, reports, recording);
            crime.Add(new(Categories[index], occurs, reports, recorded, risk));
        }

        // One victim per selected violent incident. Sampling separately keeps
        // reports, case intake and the demographic all-cause death count intact.
        long? homicideVictims = _calibration.IntentionalHomicideVictimsPer100k is { } rate && _calibration.Violence > 0
            ? Binomial(new Random(unchecked(seed * 31 + Categories.Length)), crime[1].Incidents,
                Math.Clamp(rate / _calibration.Violence, 0, 1))
            : null;
        var recordedCount = crime.Sum(category => category.Recorded);
        var cohorts = state.PoliceCohorts.Add(new(month, recordedCount, recordedCount, 0)).ToBuilder();
        var olderClosed = Math.Min(capacity, state.OlderPoliceCases);
        var olderOpen = state.OlderPoliceCases - olderClosed;
        var cleared = Whole(olderClosed * quality);
        var remaining = capacity - olderClosed;
        for (var index = 0; index < cohorts.Count && remaining > 0; index++)
        {
            var cohort = cohorts[index];
            var closed = Math.Min(cohort.Open, remaining);
            var solved = Whole(closed * quality);
            cohorts[index] = cohort with { Open = cohort.Open - closed, Cleared = cohort.Cleared + solved };
            remaining -= closed;
            cleared += solved;
        }
        CaseCohort? mature = null;
        if (cohorts.Count >= CoverageMonths)
        {
            mature = cohorts[0];
            olderOpen += mature.Open;
            cohorts.RemoveAt(0);
        }

        var closedByPolice = capacity - remaining;
        var policeOpen = olderOpen + cohorts.Sum(cohort => cohort.Open);
        var pendingReferrals = Whole(cleared * 0.55);
        var otherCourtIntake = Whole(population * monthShare * _calibration.CourtCasesPer100k * 0.1 / 100_000);
        var slots = population * monthShare * _calibration.CourtCasesPer100k / 100_000;
        // Reassign spare court time to pending cases without exceeding funded capacity.
        var surge = Math.Min(.125 * fundingRatio, state.OpenCourtCases / Math.Max(1, slots) * .06);
        var courtCapacity = Whole(slots * Math.Min(1, availability + surge));
        var courtIntake = state.OpenCourtCases + state.PendingReferrals + otherCourtIntake;
        var courtClosed = Math.Min(courtIntake, courtCapacity);
        var courtOpen = courtIntake - courtClosed;
        var policeTarget = Math.Clamp(_startingTrust + 12 * (1 - BacklogShare(policeOpen, capacity)) - 6, 0, 100);
        var courtTarget = Math.Clamp(_startingTrust + 10 * (1 - BacklogShare(courtOpen, courtCapacity)) - 5, 0, 100);
        var policeTrust = Economy.Adjust(state.PoliceTrust, policeTarget, 0.16);
        var courtTrust = Economy.Adjust(state.CourtTrust, courtTarget, 0.16);
        var victimRisk = crime.Sum(category => category.Incidents) / (double)Math.Max(1, population);
        var safety = Math.Clamp(Economy.Adjust(state.SenseOfSafety,
            Math.Clamp((policeTrust + courtTrust) * 0.5 - victimRisk * 100, 0, 100), 0.25) + safetyChange, 0, 100);
        var report = new SafetyMonth(month, closedOn, crime.MoveToImmutable(), fte, capacity, closedByPolice, cleared,
            policeOpen, pendingReferrals, courtClosed, courtOpen, policeTrust, courtTrust, safety, reporting, recording,
            mature?.Intake, mature?.Cleared, funding, otherCourtIntake, courtCapacity, Whole(courtClosed * 0.52), state.PendingReferrals,
            population, homicideVictims);
        var months = (state.Months.Length == CoverageMonths ? state.Months.RemoveAt(0) : state.Months).Add(report);
        var issues = state.Issues;
        if (cause?.RegionId is { } region)
        {
            var id = $"energy-access/{region}";
            if (!issues.Any(issue => issue.Id == id))
            {
                var petition = new CivicEpisode(closedOn, "Petition", "Residents request a review of industrial disruption assistance.", cause.Id);
                var provider = ContractReforms.Share(prior, region) >= ContractReforms.Minimal ? "Contractual service providers" : authority;
                var issue = new CivicIssue(id, region, petition.Detail, provider, "Open",
                    Offset(closedOn, 7), [petition]);
                issues = issues.Add(issue);
                Dispatch(issue, petition, events);
            }
        }
        return new(fte, policeTrust, courtTrust, safety, reporting, olderOpen, courtOpen, pendingReferrals, cohorts.ToImmutable(), months,
            issues, state.ReportingReform);
    }

    public IEnumerable<DateOnly> Dates => _inputs.Select(group => group.Key);

    public bool IsDue(SafetyState? state, DateOnly date)
    {
        if (state is null || date == DateOnly.MaxValue) return false;
        if (_inputs.Contains(date)) return true;
        foreach (var issue in state.Issues)
        {
            if (issue.ReviewOn == date) return true;
        }
        return false;
    }

    public SafetyState Advance(SafetyState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var issues = state.Issues;
        var reportingReform = state.ReportingReform;
        var budget = state.Months.IsEmpty ? 0 : state.Months[^1].Funding;
        var available = Math.Max(0, budget - issues.Where(issue => issue.Status == "Resolved" &&
            issue.Timeline[^1].Date.Year == date.Year && issue.Timeline[^1].Date.Month == date.Month).Sum(issue => issue.FulfilledFunding));
        for (var index = 0; index < issues.Length; index++)
        {
            var issue = issues[index];
            if (issue.ReviewOn != date) continue;

            var transition = issue.Status switch
            {
                "Open" => ("Assembly", "Residents gather peacefully to present their request.", "Awaiting response", 7),
                "Awaiting response" => ("Negotiation", "The responsible authority opens a review with the affected region.", "In negotiation", 7),
                "In negotiation" => ("Agreement", "The responsible authority agrees to publish a regional assistance review.", "Commitment", 21),
                "Disruption" => ("Review", "The documented disruption has ended. The responsible authority opens a follow-up review.", "In negotiation", 7),
                "Commitment" when available >= issue.CommittedFunding =>
                    ("Fulfillment", "The assistance review is delivered and the allocated funding is used.", "Resolved", 0),
                _ => ("Review", "The responsible authority revisits the funding for the outstanding review.", "Commitment", 30),
            };
            var (kind, detail, status, interval) = transition;
            var regionPopulation = regionalPopulation[issue.RegionId];
            var participation = kind == "Assembly" ? (int)Math.Min(regionPopulation, Math.Clamp(regionPopulation * 0.00015, 5, 100_000)) : (int?)null;
            var episode = new CivicEpisode(date, kind, detail, IssueEventId(issue, issue.Timeline[^1]),
                LowAttendance: participation, HighAttendance: participation.HasValue ? (int)Math.Min(regionPopulation, participation.Value * 2) : null);
            var next = issue with
            {
                Timeline = issue.Timeline.Add(episode),
                Status = status,
                ReviewOn = interval == 0 ? DateOnly.MaxValue : Offset(date, interval),
                CommittedFunding = kind == "Agreement" ? budget * 0.03 : issue.CommittedFunding,
                FulfilledFunding = kind == "Fulfillment" ? issue.CommittedFunding : issue.FulfilledFunding,
            };
            issues = issues.SetItem(index, next);
            if (kind == "Fulfillment") available -= issue.CommittedFunding;
            Dispatch(next, episode, events);
        }
        foreach (var input in _inputs[date])
        {
            if (input.Kind == "reportingReform")
            {
                reportingReform = Math.Min(1, reportingReform + 0.05);
                events.Add(new(ElectionCalendar.EventId(date, "reporting_reform", input.Id), "reporting_reform", date,
                    country.Id, input.RegionId, "Reporting reform", input.Topic, input.ConfirmedCause));
                continue;
            }

            var strike = input.Kind == "strike";
            var hours = strike
                ? CivicAccounting.SettleStrike(input.PlannedHours, input.OtherAbsences, input.InterruptedHours, input.Overlap).NetStrikeHours
                : input.InterruptedHours;
            var episode = new CivicEpisode(date, strike ? "Strike" : "Verified disorder", input.Topic, input.ConfirmedCause, hours);
            var issue = new CivicIssue(input.Id, input.RegionId, input.Topic, "National government", "Disruption", Offset(date, 1), [episode]);
            issues = issues.Add(issue);
            Dispatch(issue, episode, events);
        }
        return issues == state.Issues && reportingReform == state.ReportingReform ? state :
            state with { Issues = issues, ReportingReform = reportingReform };
    }

    private void Dispatch(CivicIssue issue, CivicEpisode episode, ImmutableArray<WorldEvent>.Builder events) =>
        events.Add(new(IssueEventId(issue, episode), "civic_episode", episode.Date, country.Id, issue.RegionId,
            episode.Kind, episode.Detail, episode.CauseId));

    private static string IssueEventId(CivicIssue issue, CivicEpisode episode) =>
        FormattableString.Invariant($"{episode.Date:yyyy-MM-dd}/civic_episode/{issue.Id}/{episode.Kind}");

    private static double BacklogShare(long open, long capacity) => capacity == 0 ? 1 : Math.Clamp((double)open / capacity, 0, 1);

    private static DateOnly Offset(DateOnly date, int days) =>
        date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));

    private static long Whole(double number) => checked((long)Math.Floor(Math.Max(0, number)));

    private static int Seed(DateOnly date, string id)
    {
        var value = date.DayNumber;
        foreach (var character in id) value = unchecked(value * 31 + character);
        return value;
    }

    private static long Poisson(Random random, double mean)
    {
        if (mean >= 24) return Whole(mean + Math.Sqrt(mean) * Normal(random) + 0.5);

        var target = Math.Exp(-mean);
        var accumulator = random.NextDouble();
        long count = 0;
        while (accumulator > target)
        {
            accumulator *= random.NextDouble();
            count++;
        }
        return count;
    }

    private static long Binomial(Random random, long count, double probability)
    {
        if (probability <= 0 || count == 0) return 0;
        if (probability >= 1) return count;
        if (count >= 48)
        {
            var mean = count * probability;
            return Math.Min(count, Whole(mean + Math.Sqrt(mean * (1 - probability)) * Normal(random) + 0.5));
        }

        long successes = 0;
        for (var trial = 0; trial < count; trial++)
        {
            if (random.NextDouble() < probability) successes++;
        }
        return successes;
    }

    private static double Normal(Random random) =>
        Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());
}
