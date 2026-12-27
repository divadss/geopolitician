using WorldSim.Core;

namespace WorldSim.Cli;

// Observational only. The engine is never given the comparison panel, the
// country counters or any knowledge of a future observation date.
internal sealed class InstitutionAudit
{
    private readonly CabinetLedger ledger = new();
    private readonly CivilMandateAudit civil = new();
    private readonly FoundingMandates founding = new();
    private readonly InterventionPanel panel = new();
    internal AuthorityPeriods Periods { get; } = new();
    private readonly Dictionary<string, int> ballots = new();
    private readonly Dictionary<string, int> delays = new();
    private readonly Dictionary<string, int> appointments = new();
    private readonly Dictionary<string, int> refusals = new();
    private readonly Dictionary<string, DateOnly> caretakerSince = new();
    private readonly Dictionary<string, DateOnly> formed = new();
    private readonly List<int> cabinets = [];
    private readonly List<int> negotiations = [];
    public int Affected => levelChanges.Count;
    public int Crossed => crossed.Count;
    private readonly HashSet<string> crossed = [];
    private readonly Dictionary<string, (int Generation, int Transfers)> succession = [];
    private readonly List<(string Country, DateOnly Since)> revolutions = [];
    private readonly Dictionary<string, int> exposures = new();
    private readonly Dictionary<string, int> interventionMonths = new();
    private readonly Dictionary<string, int> attempts = new();
    private readonly Dictionary<string, int> takeovers = new();
    private readonly Dictionary<string, int> priorMonths = new();
    private readonly Dictionary<string, int> priorAttempts = new();
    private readonly Dictionary<string, int> priorTakeovers = new();
    private readonly Dictionary<string, int> origins = new();
    private readonly Dictionary<string, int> transfersByOrigin = new();
    private readonly Dictionary<string, int> postRevolution = new();
    private readonly Dictionary<string, int> regimeMoves = new();
    private readonly Dictionary<string, int> levelChanges = new();
    private readonly Dictionary<string, int> lastTerm = new();
    private readonly HashSet<string> previous = [];
    private int invalidated;

    internal void Transition(string id, int from, int to)
    {
        if (from / 2 != to / 2) crossed.Add(id);
        Increment(regimeMoves, $"{from}-{to}");
        Increment(levelChanges, id);
    }

    private static void Increment(Dictionary<string, int> counts, string key, int delta = 1) =>
        counts[key] = counts.GetValueOrDefault(key) + delta;

    public void Day(WorldState before, WorldState world)
    {
        ledger.Observe(world);
        foreach (var e in world.Events)
        {
            switch (e.Type)
            {
                case "political_change" when e.Title == "No-confidence motion carried":
                    Increment(ballots, "censureCarried");
                    break;
                case "political_change" when e.Title == "No-confidence motion rejected":
                    Increment(ballots, "censureRejected");
                    break;
                case "general_election":
                    Increment(ballots, e.Type);
                    civil.BeforeBallot(before.Countries.FirstOrDefault(c => c.Id == e.CountryId), e.Date);
                    break;
                case "constitutional_poll":
                case "constitutional_presidency":
                case "legislature_convened":
                case "early_election_called":
                case "cabinet_formed":
                case "cabinet_nomination":
                case "cabinet_dismissal":
                case "cabinet_resignation":
                case "cabinet_censure":
                case "cabinet_formation_failed":
                case "confidence_agreement":
                case "premier_election":
                case "executive_election":
                case "government_lost_confidence":
                case "war_consent":
                case "war_consent_denied":
                case "mandate_opened":
                case "war_opened":
                case "revolution":
                    Increment(ballots, e.Type);
                    break;
            }
            if (e.Type == "revolution") revolutions.Add((e.CountryId, e.Date));
            if (e.Type == "cabinet_formation_failed") Increment(refusals, e.CountryId);
            if (e.Type != "cabinet_formed") continue;
            var government = world.Countries.FirstOrDefault(c => c.Id == e.CountryId);
            if (government?.Assembly is not { } chamber) continue;
            if (government.Institutions?.Government?.Charter?.Articles?.Ministry != null &&
                chamber.AppointedOn == e.Date) Increment(appointments, e.CountryId);
            if (formed.TryGetValue(e.CountryId, out var start)) cabinets.Add(e.Date.DayNumber - start.DayNumber);
            formed[e.CountryId] = e.Date;
            lastTerm[e.CountryId] = government.GovernmentTerm;
            if (chamber.Caretaker) Increment(ballots, "caretaker");
            else
            {
                if (chamber.Cabinet?.Count > 1) Increment(ballots, "coalition");
                if (e.CauseId is { } cause && e.Date >= chamber.Election &&
                    (cause.EndsWith("/general_election/" + e.CountryId, StringComparison.Ordinal) ||
                     cause.EndsWith("/constitutional_poll/" + e.CountryId, StringComparison.Ordinal)))
                    negotiations.Add(e.Date.DayNumber - chamber.Election.DayNumber);
            }
        }
        if (world.Date.Day != 1) return;
        previous.Clear();
        foreach (var c in world.Countries)
        {
            if (c.Institutions?.Government is not { } g || !c.Institutions.HasState) continue;
            previous.Add(c.Id);
            Periods.Observe(c.Id, g.Suspended ? g.Authority : null);
            if (g.PermitsElections(c) && c.Assembly is { Caretaker: true } outgoing)
            {
                if (!caretakerSince.TryGetValue(c.Id, out var interim))
                    caretakerSince[c.Id] = interim = outgoing.OutgoingSince ?? outgoing.ConfidenceLostOn ?? world.Date;
                if (world.Date.DayNumber - interim.DayNumber >= 180) Increment(delays, c.Id);
            }
            else caretakerSince.Remove(c.Id);
            // Do not attribute a coup, loss of a legislature or a change of
            // constitution to a cabinet appointed years earlier.
            if (formed.TryGetValue(c.Id, out var start) &&
                (g.Suspended || c.Assembly == null || lastTerm[c.Id] != c.GovernmentTerm))
            {
                cabinets.Add(world.Date.DayNumber - start.DayNumber);
                formed.Remove(c.Id);
            }
            Observe(c, g, world.Date);
            founding.Observe(before, c, g, world.Date);
        }
        Periods.CloseMonth(previous);
        founding.CloseMonth(previous);
        foreach (var id in caretakerSince.Keys.Where(id => !previous.Contains(id)).ToArray()) caretakerSince.Remove(id);
        foreach (var id in formed.Keys.Where(id => !previous.Contains(id)).ToArray())
        {
            formed.Remove(id);
            invalidated++;
        }
        for (var i = revolutions.Count - 1; i >= 0; i--)
        {
            var (country, when) = revolutions[i];
            if (when.Year > world.Date.Year - 3 || when.AddYears(3) > world.Date) continue;
            var current = world.Countries.FirstOrDefault(c => c.Id == country)?.Institutions;
            var government = current?.Government;
            Increment(postRevolution, current?.HasState != true || government == null ? "missing" :
                government.Suspended ? "suspended" : government.Democracy ? "democracy" : "autocracy");
            if (current?.HasState == true && government != null) civil.ThreeYears(government);
            revolutions.RemoveAt(i);
        }
    }

    private void Observe(CountryState c, RegimeState g, DateOnly on)
    {
        Increment(exposures, "total");
        civil.Observe(c, g);
        if (c.Assembly is { Constituent: true } delegates)
        {
            if (!g.Suspended || delegates.Cabinet is { Count: > 0 } || delegates.Pending != null ||
                delegates.Confidence != null || delegates.Formation != null)
                throw new InvalidDataException($"Constituent assembly exercising a governing mandate for {c.Id} on {on}");
            Increment(exposures, "constituent");
        }
        if (g.LastRatification is { } draft && draft.Date == on && !draft.Amendment)
            Increment(ballots, draft.Passed ? "charterApproved" : "charterRejected");
        if (c.Assembly?.Nonresident is { } abroad)
        {
            if (abroad.Seats < 0 || abroad.Seats + abroad.Reserved > c.Assembly.Seats.Values.Sum() ||
                abroad.Votes < 0 || abroad.Votes > abroad.Registered)
                throw new InvalidDataException($"Invalid overseas electorate for {c.Id} on {on}");
            Increment(exposures, "nonresident");
        }
        // Classify the month using only information from before the event.
        // On a ballot day the live ledger has already advanced one place.
        var memory = g.InterventionAttempts;
        var active = memory?.Latest == on;
        panel.Observe(c.Id, on, active, g.LastCoup == on);
        var prior = active ? memory?.Previous : memory?.Latest;
        var age = prior is { } last ? (on.Year - last.Year) * 12 + on.Month - last.Month : int.MaxValue;
        var interval = age switch
        {
            <= 18 => "recent",
            <= 36 => "recovery",
            <= 72 => "medium",
            <= 120 => "distant",
            _ => "none"
        };
        var earlier = active ? memory?.Earlier : memory?.Previous;
        var cutoff = on.AddYears(-18);
        var count = prior < cutoff || prior == null ? "zero" : earlier >= cutoff ? "multiple" : "one";
        Increment(interventionMonths, interval);
        Increment(priorMonths, count);
        if (active)
        {
            Increment(attempts, interval);
            Increment(priorAttempts, count);
            Increment(origins, memory!.Value.Origin.ToString());
        }
        if (g.LastCoup == on)
        {
            Increment(takeovers, interval);
            Increment(priorTakeovers, count);
            Increment(transfersByOrigin, memory!.Value.Origin.ToString());
        }
        if (g.Suspended) Increment(exposures, "suspended");
        if (g.Democracy && !g.Suspended) Increment(exposures, "democracy");
        if (g.Influence is { } authority)
        {
            if (!(Math.Abs(authority.Actual.Total - 100) < 1e-6 && Math.Abs(authority.Legal.Total - 100) < 1e-6))
                throw new InvalidDataException($"Institutional power outside scale for {c.Id} on {on}");
            if (authority.Relationship == ExecutiveRelationship.Cohabitation) Increment(exposures, "cohabitation");
        }
        else Increment(exposures, "unclassified");
        if (g.Crown is { } crown && g.Monarchy)
        {
            Increment(exposures, "monarchy");
            if (crown.Regency != Regency.None) Increment(exposures, "regency");
        }
        if (g.Committee is { } council)
        {
            Increment(exposures, "committee");
            if (council.Vacancy > 0) Increment(exposures, "leaderVacant");
        }
        var generation = g.Crown?.Generation ?? 0;
        var transfers = g.Committee?.Generations ?? 0;
        var old = succession.GetValueOrDefault(c.Id);
        if (generation > old.Generation) Increment(ballots, "crownTransfer", generation - old.Generation);
        if (transfers > old.Transfers) Increment(ballots, "committeeTransfer", transfers - old.Transfers);
        succession[c.Id] = (generation, transfers);
        if (g.Emergency?.Applies(on) == true) Increment(exposures, "emergency");
        if (g.StrikeMonths > 0)
        {
            Increment(exposures, "strike");
            if (g.StrikeMonths > 6) Increment(exposures, "prolongedStrike");
        }
        if (g.Districts.Length > 0) Increment(exposures, "contested");
        if (c.Assembly?.Caretaker == true) Increment(exposures, "caretaker");
    }

    internal static object Distribution(IEnumerable<double> observations)
    {
        var series = observations.Order().ToArray();
        double? Quantile(double fraction)
        {
            if (series.Length == 0) return null;
            var index = (series.Length - 1) * fraction;
            var low = (int)index;
            return Math.Round(series[low] + (index - low) * (series[(int)Math.Ceiling(index)] - series[low]), 3);
        }
        return new { n = series.Length, p10 = Quantile(.1), median = Quantile(.5), p90 = Quantile(.9) };
    }

    public object Report(WorldState world)
    {
        var governments = world.Countries.Where(c => c.Institutions?.HasState == true)
            .Select(c => c.Institutions!.Government).OfType<RegimeState>().ToArray();
        var wars = (world.Security?.Disputes ?? []).Where(w => w.WarSince != null && w.PeaceOn == null).ToArray();
        var parties = wars.SelectMany(w => w.Chronicle?.Strategy?.Members ?? [])
            .Where(m => m.Left == null).ToArray();
        var economies = world.Countries.Select(c => c.EconomyReport).OfType<EconomicReport>().ToArray();
        return new
        {
            on = world.Date,
            ballots,
            cabinetYear = ledger.Report(),
            formation = new { presidentialAppointments = appointments, failedVotes = refusals, monthsBeyond180Days = delays },
            exposures,
            interventions = new { months = interventionMonths, attempts, transfers = takeovers },
            priorAttempts = new { months = priorMonths, attempts = priorAttempts, transfers = priorTakeovers },
            interventionYear = panel.Report(),
            byOrigin = new { attempts = origins, transfers = transfersByOrigin },
            transitions = regimeMoves,
            recurring = levelChanges.Where(kv => kv.Value >= 3).ToDictionary(),
            terms = new
            {
                completedDays = Distribution(cabinets.Select(d => (double)d)),
                negotiationDays = Distribution(negotiations.Select(d => (double)d)),
                serving = formed.Count,
                invalidated
            },
            afterThreeYears = postRevolution,
            participation = civil.Report(),
            founding = founding.Report(),
            pending = revolutions.Count,
            regimes = governments.CountBy(g => g.Level).ToDictionary(),
            forms = governments.CountBy(g => g.Form).ToDictionary(),
            authorities = governments.CountBy(g => g.Authority).ToDictionary(),
            systems = governments.CountBy(g => g.System).ToDictionary(),
            economy = new
            {
                annualGrowth = Distribution(economies.Where(e => e.AnnualGrowth != null).Select(e => e.AnnualGrowth!.Value)),
                publicDebt = Distribution(economies.Select(e => e.Treasury.DebtRatio)),
                support = Distribution(world.Countries.Select(c => c.GovernmentSupport))
            },
            conflicts = new
            {
                ongoing = wars.Length,
                civil = wars.Count(w => w.DomesticOpposition != null),
                participants = parties.Length,
                consent = parties.CountBy(m => m.Consent?.Status.ToString() ?? "Unrecorded").ToDictionary()
            }
        };
    }
}

// Preserve actual country-month coverage, including partial years and changes in statehood.
internal sealed class InterventionPanel
{
    private int year;
    private Dictionary<string, int> months = new(StringComparer.Ordinal);
    private Dictionary<string, int> attempts = new(StringComparer.Ordinal);
    private Dictionary<string, int> transfers = new(StringComparer.Ordinal);

    public void Observe(string id, DateOnly on, bool attempted, bool seized)
    {
        if (seized && !attempted) throw new InvalidDataException($"Missing intervention ledger for {id} on {on}");
        if (year != on.Year)
        {
            if (year > on.Year) throw new InvalidDataException("Intervention observations out of order");
            year = on.Year;
            months = new(StringComparer.Ordinal);
            attempts = new(StringComparer.Ordinal);
            transfers = new(StringComparer.Ordinal);
        }
        var bit = 1 << (on.Month - 1);
        var previous = months.GetValueOrDefault(id);
        if ((previous & bit) != 0) throw new InvalidDataException($"Duplicate observation for {id} on {on}");
        months[id] = previous | bit;
        if (attempted) attempts[id] = attempts.GetValueOrDefault(id) + 1;
        if (seized) transfers[id] = transfers.GetValueOrDefault(id) + 1;
    }

    public object Report() => new { year, months, attempts, transfers };
}
