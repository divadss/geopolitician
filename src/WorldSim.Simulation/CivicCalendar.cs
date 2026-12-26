using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CivicCalendar
{
    internal static CivicRules? Rules(ConstitutionalRules? charter, bool adopted, long eligible)
    {
        if (charter?.Civic != null) return charter.Civic;
        if (!adopted) return null;
        // A newly negotiated right uses electorate shares. Initial charters
        // may instead prescribe exact numbers and fixed collection periods.
        var petition = (int)Math.Clamp(Math.Ceiling(eligible * .01), 1, int.MaxValue);
        var initiative = (int)Math.Clamp(Math.Ceiling(eligible * .02), 1, int.MaxValue);
        return new(petition, initiative, DoubleMajority: charter?.Structure is StateStructure.Federal or
            StateStructure.Confederation, MandatoryCharter: true);
    }

    internal static double Weight(CivicRules rules, string id)
    {
        if (rules.VotingRegions is { } voters && !voters.Contains(id)) return 0;
        return rules.HalfWeights is { } half && half.Contains(id) ? .5 : 1;
    }

    internal static bool Accepted(double popular, double regions, double total, bool doubleMajority,
        double turnout = 1, double quorum = 0) =>
        popular > 50 && (quorum <= 0 || turnout > quorum) &&
        (!doubleMajority || total > 0 && regions > total / 2);

    internal static bool MayRepeal(string title) => title is "Regional powers" or "Migration" or "Clean energy"
        or "Housing" or "Transport" or "Education" or "Healthcare";

    internal static long Collect(long signed, long eligible, int days, double mobilized, bool initiative)
    {
        var increment = Math.Round(eligible * (double)days * mobilized * (initiative ? .000075 : .000115));
        return (long)Math.Clamp(signed + increment, 0, Math.Max(0, eligible));
    }

    internal static PublicVote? Call(CivicRules? rules, NeutralityRule neutrality, string title, DateOnly now)
    {
        var mandatory = title == "Collective defence mandate" ? neutrality == NeutralityRule.Referendum :
            rules?.MandatoryCharter == true && title is "Electoral safeguards" or "Executive powers";
        if (!mandatory && (rules?.Petition == null || rules.RepealOnly)) return null;
        return new(mandatory ? "Constitutional referendum" : "Optional referendum",
            mandatory ? now.AddMonths(3) : now.AddDays(rules!.PetitionDays))
        {
            Required = mandatory ? null : rules!.Petition,
            DoubleMajority = mandatory && rules?.DoubleMajority == true
        };
    }
}

internal sealed partial class PoliticalMonth
{
    private Bill Consult(Bill bill, ImmutableArray<PoliticalParty> parties, ImmutableArray<Constituency> regions,
        CivicRules? rules)
    {
        var ballot = bill.PublicVote!;
        var citizens = ballot.Kind is "Popular initiative" or "Abrogative referendum";
        var mandatory = ballot.Kind == "Constitutional referendum";
        var threshold = ballot.Required ?? (ballot.Kind == "Popular initiative" ? rules?.Initiative : rules?.Petition);
        if (!mandatory && (rules == null || threshold == null))
            return bill with { Status = citizens ? "Rejected" : "Adopted", Decided = date };
        var signatures = ballot.Signatures;
        var eligible = regions.Sum(r => r.Eligible);
        if (!mandatory && ballot.Deadline >= date.AddMonths(-1))
        {
            var start = date.AddMonths(-1);
            if (bill.Proposed > start) start = bill.Proposed;
            var days = Math.Clamp(ballot.Deadline.DayNumber - start.DayNumber, 0, Math.Max(0, date.DayNumber - start.DayNumber));
            var backing = citizens ? parties.FirstOrDefault(p => p.Id == bill.Sponsor)?.Support ?? 10 :
                100d * (bill.Total - bill.Yes) / Math.Max(1, bill.Total);
            var mobilized = (.3 + Draw("petition/" + bill.Title)) * (.3 + backing / 35);
            signatures = CivicCalendar.Collect(signatures, eligible, days, mobilized, ballot.Kind == "Popular initiative");
            ballot = ballot with { Signatures = signatures, Required = threshold };
        }
        if (date < ballot.Deadline) return bill with { PublicVote = ballot };
        if (!mandatory && signatures < threshold)
            return bill with { PublicVote = ballot, Status = citizens ? "Rejected" : "Adopted", Decided = date };

        var regional = ballot.DoubleMajority ?? (rules?.DoubleMajority == true && (mandatory || citizens));
        // An optional vote still reports the territorial breakdown even
        // when only the national majority decides the result.
        var breakdown = regional || rules?.DoubleMajority == true;
        double yes = 0, votes = 0, cantons = 0, total = 0;
        // The regional vectors use the party order of the current month.
        var preferences = new double[parties.Length];
        for (var j = 0; j < preferences.Length; j++)
        {
            var value = Position(parties[j].Program, bill.Title);
            preferences[j] = bill.Direction < 0 ? 100 - value : value;
        }
        foreach (var region in regions)
        {
            double preference = 0, support = 0;
            for (var j = 0; j < Math.Min(parties.Length, region.Support.Length); j++)
            {
                preference += region.Support[j] * preferences[j];
                support += region.Support[j];
            }
            var local = Score(.75 * preference / Math.Max(.001, support) + .25 * (region.LocalSupport ?? state.GovernmentSupport)
                + 18 * (Draw("ballot/" + bill.Title + region.Id) - .5));
            var cast = region.Eligible * region.Turnout / 100;
            yes += cast * local;
            votes += cast;
            if (breakdown && rules != null && region.Eligible > 0)
            {
                var weight = CivicCalendar.Weight(rules, region.Id);
                total += weight;
                if (local > 50 && cast > 0) cantons += weight;
            }
        }
        var result = yes / Math.Max(1, votes);
        var turnout = Math.Clamp(votes / Math.Max(1, eligible), 0, 1);
        var quorum = ballot.Quorum ?? rules?.Quorum ?? 0;
        var passed = CivicCalendar.Accepted(result, cantons, total, regional, turnout, quorum);
        Record(ballot.Kind, bill.Title + (passed ? " · Adopted" : " · Rejected"), true);
        return bill with
        {
            Status = passed ? "Adopted" : "Rejected",
            Decided = date,
            Referendum = result,
            PublicVote = ballot with
            {
                CantonsYes = breakdown ? cantons : null,
                CantonsTotal = breakdown ? total : null,
                DoubleMajority = regional,
                Turnout = turnout,
                Quorum = quorum > 0 ? quorum : null
            }
        };
    }
}
