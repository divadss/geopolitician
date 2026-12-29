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

    private static bool Open(CountryState c, DateOnly on, bool chamberVote = false, bool formation = false)
    {
        var g = c.Institutions?.Government;
        if (c.Institutions?.HasState == false || g?.PermitsElections(c) == false ||
            g?.Emergency?.Applies(on) == true ||
            c.ElectionCycle is not { EarlyElectionCalledOn: null, ReviewOn: null, RerunOrderedOn: null, SuspendedOn: null } ||
            c.Assembly is not { Constituent: false, Provisional: false, Pending: null, Premier: null, Nomination: null } chamber ||
            !formation && chamber.Formation != null || ElectionDate(on, g?.Charter) >= c.NextElection) return false;
        if (g?.Charter == null) return true;
        var procedure = g.Charter.Procedure;
        if (chamberVote) return true;
        if (procedure.Dissolution == DissolutionRule.Fixed) return false;
        var last = c.ElectionCycle.LastDissolution ?? g.Legislature?.Dissolved;
        var early = c.ElectionCycle.LastEarlyPoll;
        if (procedure.Limits is { } limits)
        {
            if (limits.OncePerYear && last?.Year == on.Year ||
                limits.FirstMonths > 0 && (!formation || !limits.FormationException) &&
                (!limits.RetainCalendar || chamber.Election != early) &&
                chamber.Election > on.AddMonths(-limits.FirstMonths)) return false;
            if (limits.LastMonths > 0)
            {
                // A scheduled handover still belongs to the outgoing term.
                var expires = g.Presidency?.Next ?? g.Indirect?.Next;
                if (expires == null && !g.NewConstitution && c.ExecutiveCycle is { } office)
                    expires = office.PendingTransition?.Inauguration ?? office.NextElection;
                if (expires is { } end && end != DateOnly.MaxValue && end >= on &&
                    end.AddMonths(-limits.LastMonths) <= on &&
                    !(limits.Overlap && c.NextElection.AddMonths(-limits.LastMonths) <= end)) return false;
            }
        }
        // A later regular election must not restart an old dissolution ban.
        // Old saves only recorded the decision, not its polling date.
        if (formation && procedure.Formation?.OverrideInterval == true) return true;
        var since = last > early || early == null ? last : early;
        if (last != null && early == null && chamber.Election >= last &&
            chamber.Election.DayNumber - last.Value.DayNumber <= 180) since = chamber.Election;
        return since == null || since <= on.AddMonths(-procedure.DissolutionInterval);
    }

    internal static bool MayDissolve(CountryState c, DateOnly on, bool failed, bool emergency = false,
        bool cabinet = false)
    {
        if (emergency || c.Assembly?.EarlyVote?.On == on || !Open(c, on)) return false;
        var procedure = c.Institutions?.Government?.Charter?.Procedure;
        if (failed && procedure?.Ministry is { DissolveDays: > 0 } limit &&
            (c.Assembly?.Censure is not { Approved: true } vote || vote.On > on ||
             on.DayNumber - vote.On.DayNumber > limit.DissolveDays))
            return false;
        return procedure?.Dissolution switch
        {
            DissolutionRule.FailedFormation => false,
            DissolutionRule.FailedConfidence => failed,
            DissolutionRule.CabinetAdvice => cabinet || failed,
            _ => true
        };
    }

    internal static bool AfterPresidentialRefusals(CountryState c, DateOnly on, int count) =>
        c.Assembly is { Caretaker: true } &&
        c.Institutions?.Government?.Charter?.Articles?.Ministry is { Refusals: > 0 } law &&
        count >= law.Refusals && Open(c, on, formation: true);

    internal static bool AfterRejections(CountryState c, DateOnly on, FormationLaw law) =>
        c.Assembly is { Caretaker: true, Formation: not null } &&
        c.Institutions?.Government?.Charter?.Articles?.Formation == law && Open(c, on, formation: true);

    internal static bool MayVoteOnTerm(CountryState c, DateOnly on) =>
        c.Institutions?.Government?.Charter?.Articles?.EarlyVote != null &&
        c.Assembly is { Caretaker: false } chamber &&
        (chamber.EarlyVote == null || chamber.EarlyVote.On <= on.AddMonths(-3)) && Open(c, on, chamberVote: true);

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

    // The treasury can carry an unfunded month across an election.
    // The newly elected chamber cannot have rejected a bill, or failed
    // to form a government, for longer than it has actually sat.
    internal static int PriorStall(AssemblyState? chamber, RegimeState? order, DateOnly on)
    {
        if (chamber == null || order?.Legislature is not { StalledMonths: > 0 } previous) return 0;
        var elected = chamber.Election;
        var months = (on.Year - elected.Year) * 12 + on.Month - elected.Month;
        if (on.Day < elected.Day) months--;
        return Math.Clamp(months, 0, previous.StalledMonths);
    }

    // A presidential ministry has a separate censure procedure. It
    // skips the parliamentary confidence-and-supply division in Floor.
    // Its fiscal vote is the evidence of funding for the current term.
    internal static FiscalMandate? MinistrySupply(CountryState country, ConstitutionalRules? rules) =>
        rules?.Articles?.Ministry != null && country.Politics?.Congress == null
            ? country.PublicAccounts?.Law : null;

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
        var deadline = date.Month == (c.PublicAccounts?.Law.Start.Month ?? 12);
        if (funds != null) budget = funds == "Funded" ? 0 : budget + 1;
        else if (MinistrySupply(c, rules) is { } appropriation)
        {
            budget = appropriation.ProvisionalMonths == 0 ? 0 :
                Math.Max(appropriation.ProvisionalMonths, budget + 1);
            if (appropriation.Status == "Shutdown") funds = "Shutdown";
        }
        else if (rules.Confidence && life.PartiesDetail?.Pact.Budget == "Provisional") budget++;
        else if (pending && (deadline || budget > 0)) budget++;
        else if (!rules.Confidence && (deadline || budget > 0) && divided)
        {
            var gap = 1 - (life.PresidentialPact?.Seats ?? chamber.Seats.GetValueOrDefault(g.Influence?.HeadParty ?? "")) /
                Math.Max(1d, PoliticalBallots.Occupied(chamber) * .5);
            var chance = Math.Clamp(.04 + .45 * gap + .25 * g.Influence!.Friction +
                .16 * (c.EconomyReport?.Funding?.Stress ?? 0) - .07 * budget, 0, .8);
            budget = compromise < chance ? budget + 1 : 0;
        }
        else budget = 0;
        funds ??= Appropriations(budget, rules.Procedure.AppropriationMonths);
        var stalled = PriorStall(chamber, g, date);
        var rejection = rejected ? date : last?.LastRejection >= chamber.Election ? last.LastRejection : null;
        var recent = rejection >= date.AddMonths(-2);
        var deadlock = budget > 0 || veto || !enacted && (pending && (chamber.ConfidenceLostOn != null || chamber.Formation != null) ||
            divided && recent && (rejected || stalled > 0));
        // A government that has just resolved the dispute cannot
        // dissolve the chamber on the strength of the old impasse.
        stalled = deadlock ? stalled + 1 : 0;
        var dispute = budget > 0 ? "Appropriations" : veto ? "Veto" : stalled > 0 ?
            pending ? "Investiture" : "Legislation" : null;
        return new(stalled, budget, funds, dissolved, rejection, dispute, last?.Case, caretakerUntil);
    }
}
