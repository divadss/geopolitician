using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CivicContinuity
{
    private static bool Representative(CountryState c, CountryDefinition definition) =>
        c.Institutions?.Government is { } order
            ? !order.Suspended && order.Level is RegimeState.Liberal or RegimeState.Electoral or RegimeState.Restricted
            : definition.ModeledPolitics;

    // A replacement charter can create a legislature where there was no
    // opening chamber. Old procedures do not survive that constitution.
    internal static bool ReviewPoll(CountryState c, CountryDefinition definition, DateOnly date, int seed = 0) =>
        Representative(c, definition) &&
        (c.Institutions?.Government?.NewConstitution == true ||
            definition.Assembly is { } chamber && chamber.PollReviews?.Any(r => r.PollOn == date) != true) &&
        c.Politics?.Power is { CrisisMonths: >= 2, Stability: < 30, Corruption: > 65 } &&
        // Even a sustained court shutdown can erode at most five points from the local baseline.
        c.Safety is { } safety &&
        (safety.CourtTrust < 40 || safety.CourtTrust <= PublicSafetyModel.StartingTrust(definition) - 4) &&
        date.DayNumber <= DateOnly.MaxValue.DayNumber - 67 &&
        RandomEventCalendar.Sample(seed, date, "poll-review", c.Id) < .15;

    internal static bool Tolerated(AssemblyState chamber, CountryState c, ConfidenceAgreement pact)
    {
        if (chamber.Cabinet is not { Count: > 0 } partners) return false;
        foreach (var id in pact.Parties)
        {
            if (partners.Contains(id) || chamber.Seats.GetValueOrDefault(id) <= 0 ||
                id == c.Institutions?.Government?.SuppressedParty ||
                c.Politics is { } life && !life.Parties.Any(p => p.Id == id && p.Admitted) ||
                c.Politics?.PartiesDetail?.Trust(partners[0], id) < 30) return false;
        }
        return true;
    }

    internal static CountryState Review(CountryState c, CountryDefinition definition, DateOnly date,
        ImmutableArray<WorldEvent>.Builder? events)
    {
        var replacement = c.Institutions?.Government?.NewConstitution == true;
        if (c.ElectionCycle is not { } cycle || !replacement && definition.Assembly == null) return c;
        if (cycle.ReviewOn == date)
        {
            events?.Add(new(ElectionCalendar.EventId(date, "poll_annulled", c.Id), "poll_annulled", date, c.Id,
                null, "Legislative result annulled", "The electoral review found irregularities and ordered a repeat vote.",
                ElectionCalendar.EventId(cycle.LastElection, replacement ? "constitutional_poll" : "general_election", c.Id)));
            return c with
            {
                LegislativeWinner = null,
                NextElection = date.AddDays(60),
                ElectionCycle = cycle with { ReviewOn = null, RerunOrderedOn = date }
            };
        }
        if (date.Day != 1 || !Representative(c, definition) ||
            c.Assembly is not { Pending: null, Provisional: false, Constituent: false, Premier: null, Nomination: null } chamber ||
            cycle.SuspendedOn != null || cycle.EarlyElectionCalledOn != null || cycle.RerunOrderedOn != null ||
            c.NextElection.DayNumber - date.DayNumber <= 95 ||
            !replacement && ExtraordinaryCalendar.IsDue(definition.Assembly, date)) return c;

        if (c.Politics?.Power is { CrisisMonths: >= 4, Stability: < 20 } && c.GovernmentSupport < 20 &&
            c.Institutions?.Practice.Axes.ExecutiveChecks < 35 && chamber.Election.AddYears(1) < date)
        {
            events?.Add(new(ElectionCalendar.EventId(date, "legislature_suspended", c.Id), "legislature_suspended", date,
                c.Id, null, "Legislature suspended", "A constitutional crisis interrupted legislative business.", null));
            return c with
            {
                Assembly = null,
                LegislativeWinner = null,
                NextElection = date.AddDays(90),
                ElectionCycle = cycle with { SuspendedOn = date }
            };
        }
        if (chamber.Confidence is { Parties.Count: > 0 } pact && pact.Active(date) &&
            (c.GovernmentSupport < 25 && c.Politics?.Power.CrisisMonths >= 2 ||
             pact.AbstainOnly && !Tolerated(chamber, c, pact)))
        {
            events?.Add(new(ElectionCalendar.EventId(date, "confidence_withdrawn", c.Id), "confidence_withdrawn",
                date, c.Id, null, pact.AbstainOnly ? "Tolerance agreement withdrawn" : "Confidence and supply withdrawn", "Support parties withdrew from the agreement.", null));
            return c with { Assembly = chamber with { Confidence = null, LastConfidenceWithdrawal = date } };
        }
        return c;
    }

    private const int SuspensionMonths = 6;

    // The final month before a possible suspension of state authority.
    internal static bool AuthorityAtRisk(CountryState c) =>
        c.Institutions is { HasState: true, Transition: null, SuspendedPractice: null } &&
        c.ElectionCycle?.ReviewOn == null && c.Politics?.Power is { CrisisMonths: >= SuspensionMonths - 1, Stability: < 15 } &&
        c.Society is { Administration: < 25 } && c.Safety is { SenseOfSafety: < 25 } && c.GovernmentSupport < 15;

    internal static CountryState Authority(CountryState c, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (c.Institutions is not { Transition: null } s) return c;
        if (s.SuspendedPractice is { } restored)
        {
            if (date < s.Since.AddMonths(6) || !(c.Safety?.SenseOfSafety >= 35 ||
                c.Safety is { CourtTrust: >= 45, PoliceTrust: >= 45 }))
                return c;
            var id = $"{date:yyyyMMdd}/authority_restored/{c.Id}";
            events.Add(new(id, "authority_restored", date, c.Id, null, "State administration restored",
                "Public offices and tax collection resume after an interim period.", s.LastChangeId));
            return ElectionCalendar.Resume(c with
            {
                Institutions = s with
                {
                    Practice = restored,
                    Since = date,
                    SuspendedPractice = null,
                    Arrangement = null,
                    LastChangeId = id
                }
            }, date);
        }
        if (!AuthorityAtRisk(c) || c.Politics!.Power.CrisisMonths < SuspensionMonths) return c;

        var local = s.Practice.Axes.MarketCoordination < 50;
        var ownership = local ? new OwnershipShares(.15, 0, .2, .65) : new OwnershipShares(.75, 0, .2, .05);
        var practice = s.Practice with
        {
            Authority = local ? InstitutionRules.Community : InstitutionRules.Contract,
            Financing = local ? new(0, 0, .2, .8) : new(0, .7, .3, 0),
            Axes = s.Practice.Axes with { DirectParticipation = 70, Decentralization = 90 },
            ProviderChoice = local ? 30 : 80,
            Ownership = new(ownership, ownership)
        };
        var cause = $"{date:yyyyMMdd}/authority_suspended/{c.Id}";
        events.Add(new(cause, "authority_suspended", date, c.Id, null, "State administration suspended",
            local ? "Communities organize essential services." : "Local contracts finance essential services.", null));
        return c with
        {
            Institutions = s with
            {
                Practice = practice,
                SuspendedPractice = s.Practice,
                Arrangement = local ? "Anarcho-communism" : "Anarcho-capitalism",
                Since = date,
                LastChangeId = cause
            }
        };
    }
}
