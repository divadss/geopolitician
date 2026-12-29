using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class PresidentialMinistry
{
    internal static bool MayCensure(AssemblyState chamber, MinistryLaw law, DateOnly on)
    {
        if (law.Censure == CensureRule.None || chamber is { Caretaker: true } or { Pending: not null } ||
            chamber.AppointedOn > on.AddMonths(-law.ProtectedMonths)) return false;
        if (chamber.Censure is not { } last) return true;
        if (last.On >= on || law.AnnualCensure && last.Approved && last.On > on.AddYears(-1)) return false;
        if (last.On < chamber.AppointedOn) return true;
        if (last.Outcome == MinistryOutcome.Referred) return true;
        return last.On <= on.AddMonths(-law.RetryMonths);
    }

    private static double Challenge(CountryState c, PoliticalLife life, DateOnly on)
    {
        var stagnation = LegislativeConsent.PriorStall(c.Assembly, c.Institutions?.Government, on);
        var rejection = Math.Max(0, 52 - c.GovernmentSupport) / 52;
        var disputes = life.PartiesDetail?.Pact.Disputes ?? 0;
        var exposure = Math.Min(1, .10 * stagnation + .05 * disputes + .09 * life.Power.CrisisMonths);
        var competition = Math.Clamp(life.Power.Competition / 80, .1, 1);
        var urgent = c.Assembly!.Censure is { Outcome: MinistryOutcome.Referred } previous &&
            previous.On >= on.AddMonths(-3) && !(previous.On < c.Assembly.AppointedOn);
        return (urgent ? .72 : .007) * competition + (.10 * rejection + .23 * exposure) * competition;
    }

    // Only the members of an actual caucus can act as a bloc. Independents,
    // appointees and members with no remaining affiliation vote individually.
    private static (int Total, int Yes) Votes(CountryState c, AssemblyState chamber, PoliticalLife life,
        IReadOnlyDictionary<string, int> seats, string? executive, string? incumbent)
    {
        var opposition = 0;
        var size = 0;
        var pressure = Math.Clamp((52 - c.GovernmentSupport) / 52 + .03 * life.Power.CrisisMonths, 0, 1);
        var head = incumbent == null ? null : CabinetSurvival.Member(life.Parties, incumbent);
        foreach (var (id, count) in seats)
        {
            if (count < 1 || AssemblyState.Vacant(id)) continue;
            size += count;
            var party = CabinetSurvival.Member(life.Parties, id);
            var position = .22 + .48 * pressure;
            if (party is { Admitted: true } && party.Id != c.Institutions!.Government!.SuppressedParty)
            {
                var cohesion = Math.Clamp(party.Cohesion / 100, 0, 1);
                var allied = id == incumbent || id == executive || chamber.Cabinet?.Contains(id) == true;
                var trust = head == null ? 50 : life.PartiesDetail?.Trust(head.Id, id) ?? 50;
                var distance = head == null ? 15 : head.Program.Distance(party.Program);
                var pledged = chamber.Confidence?.Backs(id, life.AsOf) == true;
                position = allied ? .22 * pressure * (1 - cohesion) :
                    pledged ? .07 + .24 * pressure :
                    .44 + .34 * pressure + .19 * cohesion + .005 * (50 - trust) + .004 * distance;
            }
            opposition += (int)Math.Round(count * Math.Clamp(position, 0, 1));
        }
        return (size, opposition);
    }

    internal static MinistryDivision Count(CountryState c, PoliticalLife life, AssemblyState chamber,
        MinistryLaw law, DateOnly on)
    {
        var g = c.Institutions?.Government;
        var executive = InstitutionalReview.President(c, g);
        var incumbent = InstitutionalReview.Cabinet(c, g);
        var (total, yes) = Votes(c, chamber, life, chamber.Seats, executive, incumbent);
        if (chamber.StatutoryMajority) total = chamber.VotingSize();
        var result = new MinistryDivision(on, law.Censure, total, yes, law.Required(total), MinistryOutcome.Defeated);
        if (law.Chambers == MinistryChambers.Assembly) return result;
        var upper = life.Senate != null ? Votes(c, chamber, life, life.Senate, executive, incumbent) : default;
        return result with
        {
            UpperTotal = upper.Total,
            UpperYes = upper.Yes,
            UpperRequired = law.Required(upper.Total),
            UpperOnly = law.Chambers == MinistryChambers.Upper,
            EitherMayCensure = law.EitherMayCensure
        };
    }

    // A parliamentary term does not reset a separately appointed premier's tenure.
    // After two years of service, voluntary departures become more likely with
    // seniority, party disunity and an adverse leadership contest.
    internal static double ResignationRisk(DateOnly since, DateOnly on, PoliticalParty? premier, int disputes)
    {
        if (since >= on) return 0;
        var years = (on.DayNumber - since.DayNumber) / 365.2425;
        var congress = premier?.Organization?.Congress;
        var changed = congress != null && congress.Held == on && congress.Winner != "Incumbent";
        var exposure = Math.Clamp((years - 2) / 5, 0, 1);
        var tension = Math.Clamp(1 - (premier?.Cohesion ?? 60) / 100 + .05 * disputes, 0, 1);
        return (changed ? .30 + .35 * tension : 0) + exposure * (.012 + .020 * tension);
    }

    internal static AssemblyState Review(CountryState c, CountryDefinition definition, AssemblyState chamber,
        PoliticalLife previous, ImmutableArray<PoliticalParty> parties, MinistryLaw law, DateOnly on,
        int seed, ImmutableArray<WorldEvent>.Builder events, out bool callEarly)
    {
        callEarly = false;
        if (!Active(c, on) || chamber.Pending != null || PoliticalBallots.Occupied(chamber) == 0) return chamber;
        if (chamber.Caretaker)
        {
            var voting = ApprovingChamber(chamber, previous, law);
            if (CaretakerMandate.Supported(chamber, on) || on.DayNumber + law.NominationDays >= c.NextElection.DayNumber ||
                !parties.Any(p => Eligible(c, definition, voting, p))) return chamber;
            return Propose(c, definition, previous with { Parties = parties }, chamber, law, on, null, events);
        }

        var g = c.Institutions!.Government!;
        var office = InstitutionalReview.Cabinet(c, g);
        var president = InstitutionalReview.President(c, g);
        var since = chamber.AppointedOn ?? definition.Assembly?.Opening.Appointed ??
            definition.Assembly?.Opening.Date ?? chamber.Election;
        var dismiss = law.Dismissible && since <= on.AddMonths(-6) &&
            (previous.Power.CrisisMonths >= 2 || c.GovernmentSupport < 35 ||
             office != president && g.Influence?.Friction > .5);
        var risk = dismiss ? Math.Clamp(.008 + .008 * previous.Power.CrisisMonths +
            .001 * Math.Max(0, 40 - c.GovernmentSupport) + .04 * (g.Influence?.Friction ?? 0), 0, .35) : 0;
        if (risk > 0 && RandomEventCalendar.Sample(seed, on, "cabinet dismissal", c.Id) < risk)
        {
            var key = ElectionCalendar.EventId(on, "cabinet_dismissal", c.Id);
            events.Add(new(key, "cabinet_dismissal", on, c.Id, null, "Cabinet dismissed",
                "The president exercised the power to dismiss the cabinet.", null));
            return Propose(c, definition, previous with { Parties = parties }, chamber, law, on, key, events, prior: office);
        }
        if (g.Charter?.Executive == ExecutiveModel.Dual && on.DayNumber + law.NominationDays < c.NextElection.DayNumber)
        {
            var premier = office == null ? null : CabinetSurvival.Member(parties, office);
            var retirement = ResignationRisk(since, on, premier, previous.PartiesDetail?.Pact.Disputes ?? 0);
            if (retirement > 0 && RandomEventCalendar.Sample(seed, on, "cabinet resignation", c.Id) < retirement)
            {
                var key = ElectionCalendar.EventId(on, "cabinet_resignation", c.Id);
                events.Add(new(key, "cabinet_resignation", on, c.Id, null, "Prime minister resigns",
                    "The prime minister stepped down. A new nomination is required.", null));
                return Propose(c, definition, previous with { Parties = parties }, chamber, law, on, key, events);
            }
        }
        if (!MayCensure(chamber, law, on) ||
            RandomEventCalendar.Sample(seed, on, "presidential cabinet censure", c.Id) >= Challenge(c, previous, on))
            return chamber;

        return DecideCensure(c, definition, previous with { Parties = parties }, chamber, law, on, seed,
            events, out callEarly);
    }

    internal static AssemblyState DecideCensure(CountryState c, CountryDefinition definition, PoliticalLife life,
        AssemblyState chamber, MinistryLaw law, DateOnly on, int seed, ImmutableArray<WorldEvent>.Builder events,
        out bool callEarly)
    {
        callEarly = false;
        if (!Active(c, on) || !MayCensure(chamber, law, on)) return chamber;
        var vote = Count(c, life, chamber, law, on);
        if (vote.UpperTotal == 0 && !vote.EitherMayCensure) return chamber;
        var order = c.Institutions!.Government!;
        var executive = InstitutionalReview.President(c, order);
        var leader = InstitutionalReview.Cabinet(c, order);
        var successor = law.Censure == CensureRule.ConstructiveTwoThirds
            ? Candidate(c, definition, life, chamber, law, executive, leader, true) : null;
        if (law.Censure == CensureRule.ConstructiveTwoThirds && successor == null || vote.Total == 0) return chamber;

        var repeated = chamber.Censure is { Outcome: MinistryOutcome.Referred } first &&
            first.On >= on.AddMonths(-3) && !(first.On < chamber.AppointedOn);
        var decision = MinistryOutcome.Defeated;
        if (vote.Approved)
        {
            decision = law.Censure switch
            {
                CensureRule.Repeat or CensureRule.Referral when !repeated => MinistryOutcome.Referred,
                CensureRule.Minister => MinistryOutcome.MinisterRemoved,
                CensureRule.ConstructiveTwoThirds => MinistryOutcome.Replacement,
                _ => MinistryOutcome.Dismissed
            };
            var canDissolve = LegislativeConsent.MayDissolve(c with
            {
                Assembly = chamber with { Censure = vote }
            }, on, true);
            if (law.Censure == CensureRule.Referral && repeated && canDissolve)
            {
                var support = Math.Clamp(.6 * c.GovernmentSupport + .4 * life.Power.Legitimacy +
                    16 * (RandomEventCalendar.Sample(seed, on, "cabinet referendum", c.Id) - .5), 0, 100);
                vote = vote with { PublicSupport = support };
                if (support > 50) decision = MinistryOutcome.Dissolved;
            }
            else if ((law.Censure == CensureRule.Repeat && repeated || law.DissolveDays > 0 ||
                law.RepeatDissolution && chamber.PriorCensure && 3 * vote.Yes >= 2 * vote.Total) &&
                canDissolve && RandomEventCalendar.Sample(seed, on, "cabinet censure election", c.Id) <
                    Math.Clamp(.15 + .006 * c.GovernmentSupport, .12, .75))
                decision = MinistryOutcome.Dissolved;
        }
        var id = ElectionCalendar.EventId(on, "cabinet_censure", c.Id);
        events.Add(new(id, "cabinet_censure", on, c.Id, null, "Motion of censure",
            decision switch
            {
                MinistryOutcome.Referred => "The president referred the decision back to parliament.",
                MinistryOutcome.Dismissed => "Parliament withdrew confidence from the appointed government.",
                MinistryOutcome.MinisterRemoved => "The vote removed a minister without ending the presidency.",
                MinistryOutcome.Replacement => "Parliament approved a successor in a constructive vote.",
                MinistryOutcome.Dissolved => "The dispute will be resolved by a new legislative election.",
                _ => "The motion did not reach the required majority."
            }, null));
        var result = chamber with
        {
            Censure = vote with { Outcome = decision },
            PriorCensure = chamber.PriorCensure || law.RepeatDissolution && vote.Approved
        };
        if (decision is MinistryOutcome.Defeated or MinistryOutcome.Referred or MinistryOutcome.MinisterRemoved)
            return result;
        if (decision == MinistryOutcome.Dissolved)
        {
            callEarly = true;
            return result with { ConfidenceLostOn = on };
        }
        result = result with { ConfidenceLostOn = on };
        return Propose(c, definition, life, result, law, on, id, events, prior: leader, successor: successor);
    }
}
