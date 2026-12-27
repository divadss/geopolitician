using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Dated electoral returns, votes of no confidence and later constitutional
// amendments belong to the comparison data. Remove them once, before the
// agenda, electorates and public projections are built from the same world.
internal static class PoliticalOpening
{
    internal static CountryDefinition Prepare(CountryDefinition country, DateOnly start)
    {
        var assembly = country.Assembly;
        if (assembly?.Opening.Date > start)
        {
            // A chamber which has not even been elected is not a scheduled
            // opening sitting. Its formation requires a domestic transition.
            assembly = null;
        }
        else if (assembly != null)
        {
            assembly = assembly with
            {
                Results = FrozenDictionary<int, AssemblyBaseline>.Empty,
                EarlyElectionMotions = null,
                NoConfidenceMotions = null,
                ConfidenceWithdrawals = null,
                PollReviews = null,
                ChamberTransitions = null,
                Caucuses = assembly.Caucuses?.Since <= start ? assembly.Caucuses : null
            };
        }

        // A certified transfer or unfinished runoff at the start is an
        // existing mandate. Do not lose either when discarding later ballots.
        var law = country.ElectionLaw;
        var executive = country.ExecutiveElectionLaw;
        var legislature = law == null || law.PreviousElection > start ? null : Chamber(law, start);
        return country with
        {
            Assembly = assembly,
            ElectionLaw = legislature,
            ExecutiveElectionLaw = executive == null ? null : Presidency(executive, start),
            CompetitiveElections = country.CompetitiveElections is { } candidates ? new(
                Opening(candidates.Legislature), Opening(candidates.Presidency)) : null,
            // The archival name pool is finite. Reusing an identity can
            // reinstate a deceased holder or consume a successor's term.
            Leadership = country.Leadership is { } office && (office.Appointments != null || office.FictionalNames.Count != 0)
                ? office with { Appointments = null, FictionalNames = [] } : country.Leadership,
            ParliamentaryProfile = country.ParliamentaryProfile is { Successions: not null } parliament
                ? parliament with { Successions = null } : country.ParliamentaryProfile
        };
    }

    private static ElectionLaw Chamber(ElectionLaw law, DateOnly start)
    {
        var notice = Active(law.Notice, start);
        var month = law.Window != null ? null : law.PollingMonth ?? (law.SharedSchedule == null ? law.PreviousElection.Month : (int?)null);
        // A synthetic phase has no evidence for a weekday. Keep its exact
        // cycle. An observed preceding poll provides a usual weekday even
        // when there is no statutory month.
        var knownDay = law.LawSource != null || law.ElectionSource != null;
        law = law with
        {
            Notice = notice,
            PollingMonth = month,
            Window = law.Window ?? (month == null && knownDay
                ? new(law.PreviousElection.DayOfWeek, law.TermIsMaximum ? -6 : -3) : null),
            HasObservedFirstPoll = notice is { Provisional: false },
            ObservedFollowingPolls = null,
            Amendments = Enacted(law.Amendments, start, static a => a.AdoptedOn ?? a.EffectiveDate)
        };
        var first = notice?.Vote ?? ElectionCalendar.ProjectRegularPoll(law, new(law.PreviousElection, law.TermYears), start);
        return law with { FirstElection = PrepareVote(first, start) };
    }

    private static ExecutiveElectionLaw Presidency(ExecutiveElectionLaw law, DateOnly start)
    {
        var notice = Active(law.Notice, start);
        var previous = law.Transfer?.Poll ?? law.OpeningRunoff?.FirstRound ?? law.PreviousElection;
        var window = law.Window ?? (law.ProjectByAnniversary ? new PollingWindow(
            notice?.Vote.DayOfWeek ?? previous.DayOfWeek, -3) : null);
        law = law with
        {
            Notice = notice,
            Window = window,
            PollingMonth = law.PollingMonth ?? notice?.Vote.Month ?? previous.Month,
            Estimated = notice is not { Provisional: false },
            Amendments = Enacted(law.Amendments, start, static a => a.AdoptedOn ?? a.EffectiveDate)
        };
        var first = PrepareVote(notice?.Vote ?? ExecutiveCalendar.ProjectElection(law, previous, law.TermYears), start);
        // A projected inauguration follows the incumbent's term, or the
        // certified incoming mandate. Fixed-date systems supply a statutory
        // month/day. Never adopt the year of a future crisis or delayed oath.
        var next = notice?.Inauguration ?? Inauguration(law, first);
        return law with { FirstElection = first, FirstInauguration = next };
    }

    private static DateOnly Inauguration(ExecutiveElectionLaw law, DateOnly first)
    {
        if (first == DateOnly.MaxValue) return first;
        if (!law.ProjectByAnniversary || law.OpeningRunoff != null)
        {
            var next = new DateOnly(first.Year, law.FirstInauguration.Month, law.FirstInauguration.Day);
            return next > first ? next : ElectionCalendar.AddYears(next, 1);
        }
        var previous = law.Transfer?.Transition.Inauguration ?? law.OpeningOfficeholder.TermStarted;
        var scheduled = ElectionCalendar.AddYears(previous, law.TermYears);
        if (scheduled > first && scheduled.DayNumber - first.DayNumber <= 365)
            return scheduled is { Month: 2, Day: 29 } ? scheduled.AddDays(1) : scheduled;
        // An expired term cannot add another year to the interim office.
        return Later(first, 1);
    }

    private static OpeningPoll? Active(OpeningPoll? notice, DateOnly start) =>
        notice?.KnownBy <= start && notice.Vote > start ? notice : null;

    // Overdue mandates without a recorded call get a preparation interval.
    // None of the opening chambers with an operative call need this fallback.
    private static DateOnly PrepareVote(DateOnly poll, DateOnly start) =>
        poll > start ? poll : Later(start, 90);

    private static DateOnly Later(DateOnly date, int days) =>
        date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber));

    private static ElectionRoster? Opening(ElectionRoster? roster) =>
        roster == null ? null : roster with { Ballots = FrozenDictionary<int, ElectionCandidate[]>.Empty };

    private static T[]? Enacted<T>(IReadOnlyList<T>? changes, DateOnly start, Func<T, DateOnly> adopted) =>
        changes?.Where(change => adopted(change) <= start).ToArray() is { Length: > 0 } known ? known : null;
}
