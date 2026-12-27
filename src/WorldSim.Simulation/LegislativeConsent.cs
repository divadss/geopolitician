using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class LegislativeConsent
{
    internal static string Assent(AssentRule veto, bool opposed, int votes, int seats,
        int? upperVotes, int upperSeats, bool reconsidered)
    {
        if (!opposed || veto == AssentRule.Formal) return "Assented";
        if (veto == AssentRule.Absolute) return "Vetoed";
        if (veto == AssentRule.Judicial) return "Constitutional objection";
        if (!reconsidered) return "Returned for reconsideration";
        bool Sufficient(int yes, int total) => total > 0 && veto switch
        {
            AssentRule.TwoThirds => yes * 3 >= total * 2,
            AssentRule.ThreeFifths => yes * 5 >= total * 3,
            _ => yes > total / 2
        };
        return Sufficient(votes, seats) && (upperVotes == null || Sufficient(upperVotes.Value, upperSeats))
            ? "Veto overridden" : "Vetoed";
    }

    internal static DateOnly ElectionDate(DateOnly on, ConstitutionalRules? rules, int months = 0)
    {
        if (rules?.Representation?.Premier is { } direct) return PremierCalendar.SpecialDate(on, direct);
        if (rules?.Articles?.ElectionDays is not { } days)
        {
            if (months > 0) return on.Year == 9999 && on.Month + months > 12 ? DateOnly.MaxValue : on.AddMonths(months);
            days = 60;
        }
        return on.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - on.DayNumber));
    }

    private static bool Open(CountryState c, DateOnly on)
    {
        var g = c.Institutions?.Government;
        if (c.Institutions?.HasState == false || g is { Suspended: true } or { Level: RegimeState.Closed } ||
            g?.Emergency?.Applies(on) == true ||
            c.ElectionCycle is not { EarlyElectionCalledOn: null, ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null } ||
            c.Assembly is not { Constituent: false, Provisional: false, Pending: null, Premier: null, Nomination: null } chamber ||
            ElectionDate(on, g?.Charter) >= c.NextElection) return false;
        if (g?.Charter == null) return true;
        var procedure = g.Charter.Procedure;
        if (procedure.Dissolution == DissolutionRule.Fixed) return false;
        // A regular election alone does not count as a previous dissolution.
        return g.Legislature?.Dissolved is not { } last ||
            (chamber.Election >= last ? chamber.Election : last) <= on.AddMonths(-procedure.DissolutionInterval);
    }

    internal static bool MayDissolve(CountryState c, DateOnly on, bool failed, bool emergency = false,
        bool cabinet = false)
    {
        if (emergency || c.Assembly?.EarlyVote?.On == on || !Open(c, on)) return false;
        return c.Institutions?.Government?.Charter?.Procedure.Dissolution switch
        {
            DissolutionRule.FailedConfidence => failed,
            DissolutionRule.CabinetAdvice => cabinet || failed,
            _ => true
        };
    }

    internal static bool MayVoteOnTerm(CountryState c, DateOnly on) =>
        c.Institutions?.Government?.Charter?.Articles?.EarlyVote != null &&
        c.Assembly is { Caretaker: false } chamber &&
        (chamber.EarlyVote == null || chamber.EarlyVote.On <= on.AddMonths(-3)) && Open(c, on);

    internal static bool CanReplace(ConstitutionalRules? rules, bool majority, bool tolerated) =>
        majority || tolerated && rules?.Procedure.Constructive != true;

    internal static double Spending(PoliticalLife life, RegimeState? g)
    {
        // The bicameral federal calendar already records the same restriction.
        if (life.Congress != null) return FederalPolitics.Funding(life.Congress);
        return g?.Legislature?.Appropriations switch
        {
            "Shutdown" => .88,
            "Continuing resolution" => .97,
            _ => life.PartiesDetail?.Pact.Budget == "Provisional" ? .97 : 1
        };
    }

    internal static string Appropriations(int months, int? carry)
    {
        if (months == 0) return "Funded";
        return carry != null && months > carry ? "Shutdown" : "Continuing resolution";
    }

    internal static LegislativeCrisis Track(CountryState c, RegimeState g, DateOnly date, double compromise)
    {
        var last = g.Legislature;
        var life = c.Politics!;
        var chamber = c.Assembly!;
        var rules = g.Charter!;
        var divided = g.Influence?.Relationship is ExecutiveRelationship.DividedLegislature or ExecutiveRelationship.Cohabitation;
        var pending = chamber.Pending is { LeadershipChange: false } || chamber.Caretaker;
        var caretakerUntil = CaretakerMandate.Expires(chamber);
        var dissolved = c.ElectionCycle?.EarlyElectionCalledOn ?? last?.Dissolved;
        var rejected = false;
        var enacted = false;
        var veto = false;
        foreach (var bill in life.Bills)
        {
            if (bill.Decided != date) continue;
            rejected |= bill.Status == "Rejected";
            enacted |= bill.Status is "In force" or "Adopted";
            veto |= bill.Review is "Vetoed" or "Constitutional objection" or "Community veto";
        }
        var budget = last?.BudgetMonths ?? 0;
        var funds = life.Congress?.Appropriations;
        if (funds != null) budget = funds == "Funded" ? 0 : budget + 1;
        else if (rules.Confidence && life.PartiesDetail?.Pact.Budget == "Provisional") budget++;
        else if (pending && (date.Month == 12 || budget > 0)) budget++;
        else if (!rules.Confidence && (date.Month == 12 || budget > 0) && divided)
        {
            var gap = 1 - (life.PresidentialPact?.Seats ?? chamber.Seats.GetValueOrDefault(g.Influence?.HeadParty ?? "")) /
                Math.Max(1d, PoliticalBallots.Occupied(chamber) * .5);
            var chance = Math.Clamp(.04 + .45 * gap + .25 * g.Influence!.Friction +
                .16 * (c.EconomyReport?.Funding?.Stress ?? 0) - .07 * budget, 0, .8);
            budget = compromise < chance ? budget + 1 : 0;
        }
        else budget = 0;
        funds ??= Appropriations(budget, rules.Procedure.AppropriationMonths);
        var stalled = last?.StalledMonths ?? 0;
        var rejection = rejected ? date : last?.LastRejection;
        var recent = rejection >= date.AddMonths(-2);
        var deadlock = budget > 0 || veto || !enacted && (pending && chamber.ConfidenceLostOn != null ||
            divided && recent && (rejected || stalled > 0));
        stalled = deadlock ? stalled + 1 : Math.Max(0, stalled - (enacted ? 3 : 1));
        var dispute = budget > 0 ? "Appropriations" : veto ? "Veto" : stalled > 0 ?
            pending ? "Investiture" : "Legislation" : null;
        return new(stalled, budget, funds, dissolved, rejection, dispute, last?.Case, caretakerUntil);
    }
}
