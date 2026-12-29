using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    internal static readonly string[] Policies = ["Tax reform", "Social insurance", "Housing", "Migration",
        "Clean energy", "Trade", "Transport", "Education", "Healthcare", "Regional powers", "Cooperation"];

    private readonly Dictionary<string, double> enacted = state.Politics?.PartiesDetail?.Policies.ToDictionary(StringComparer.Ordinal) ?? [];
    private List<Commitment> pledges = [];
    private LegislativeTerm pact = null!;
    private double taxChange;
    private double institutionalShift;

    private string LeadingIssue()
    {
        (string Issue, double Severity)[] pressures =
        [
            ("Cost of living", (economy.Inflation ?? 0) / .07),
            ("Employment", economy.Labour.YouthRate / .18),
            ("Housing", economy.Housing.RentBurden / .32),
            ("Public debt", economy.Treasury.DebtRatio / .9),
            ("Inequality", economy.Households.Gini / .4),
            ("Energy", (1 - society.Observation.EnergyCoverage) * 10),
            ("Public services", 1 + .6 * (1 - society.Health))
        ];
        return pressures.MaxBy(p => p.Severity + (prior?.Issue == p.Issue ? .07 : 0)).Issue;
    }

    private static double Position(Manifesto p, string key) => key switch
    {
        "Collective defence mandate" => .5 * (p.Defence + p.Integration) + 8,
        "Tax reform" => p.Taxes,
        "Social insurance" => p.Welfare,
        "Clean energy" => p.Environment,
        "Migration" => p.Migration,
        "Trade" => p.Openness,
        "Regional powers" => p.Devolution,
        "Cooperation" => p.Integration,
        "Housing" => .6 * p.Welfare + .4 * (100 - p.Market),
        "Transport" => .5 * p.Devolution + .5 * p.Market,
        "Healthcare" => .7 * p.Welfare + .3 * p.Taxes,
        "Education" => .6 * p.Progress + .4 * p.Welfare,
        "Payroll relief" => 100 - p.Taxes,
        "Public investment" => (p.Environment + p.Welfare) / 2,
        "Executive powers" => 100 - p.Liberties,
        _ => p.Liberties
    };

    // Tax and service outcomes use percentage points. Other pledges track enacted policy.
    private double Measure(string key) => key switch
    {
        "Tax reform" => 100 * state.IncomeTaxRate,
        "Housing" => economy.Housing.RentBurden * 100,
        "Social insurance" => economy.Households.Poverty * 100,
        "Healthcare" => society.Health * 100,
        "Education" => society.Education * 100,
        _ => 100 * enacted.GetValueOrDefault(key)
    };

    private static double Direction(Commitment goal) => Math.Sign(goal.Target - goal.Start) *
        (goal.Policy is "Social insurance" or "Housing" ? -1 : 1);

    private void Programme(ImmutableArray<PoliticalParty> parties, string issue)
    {
        var term = state.GovernmentTerm;
        var old = Previous?.Pact;
        var changed = old?.Term != term;
        var lead = Incumbent == null ? null : parties.FirstOrDefault(p => p.Id == Incumbent);
        IReadOnlyList<string> members;
        if (state.Institutions?.Government?.Suspended == true || state.Assembly?.IndependentCaretaker == true)
            members = [];
        else if (Charter.Council)
        {
            var council = SwissInstitutions.Council(state.Assembly, parties);
            members = [.. parties.Where(p => council.Any(m => m.Party == p.Name)).Select(p => p.Id)];
        }
        else if (presidential != null) members = presidential.Partners;
        else if (state.Assembly?.Cabinet is { Count: > 0 } cabinet) members = cabinet;
        else members = lead == null ? [] : [lead.Id];
        var priority = issue switch
        {
            "Public debt" or "Cost of living" => "Tax reform",
            "Housing" => "Housing",
            "Employment" => "Transport",
            "Energy" => "Clean energy",
            "Inequality" => "Social insurance",
            _ => "Healthcare"
        };
        var previous = Previous?.Commitments ?? [];
        pledges = [.. previous.Where(g => g.Term == term - 1 && g.Agreed)];
        foreach (var p in parties.Where(x => x.Admitted || x == lead))
        {
            var campaign = p.Campaign > 0;
            var carried = previous.Where(g => g.Sponsor == p.Id &&
                (g.Term == term || changed && g.Status == "Campaign")).ToArray();
            if (carried.Length == 0 && !campaign && !members.Contains(p.Id)) continue;
            var topics = Policies.OrderByDescending(k => Math.Abs(Position(p.Program, k) - 50) +
                (k == priority ? 26 : 0) + (p.Organization?.Character == "Regional" && k == "Regional powers" ? 30 : 0) +
                Draw("priority" + p.Id + k) * 15).Take(3);
            // Once announced the target cannot be moved to match a later outcome.
            if (carried.Length == 0 || campaign && !carried.Any(g => g.Status == "Campaign"))
            {
                foreach (var key in topics)
                {
                    var start = Measure(key);
                    var dir = key is "Social insurance" or "Housing" ? -1 :
                        key is "Healthcare" or "Education" or "Transport" ? 1 : Position(p.Program, key) >= 50 ? 1 : -1;
                    var size = key == "Tax reform" ? 1 : key is "Social insurance" or "Housing" or "Education" or "Healthcare" ? 2 : 25;
                    var target = Math.Clamp(start + dir * size, size == 25 ? -100 : 0, key == "Tax reform" ? 60 : 100);
                    if (target != start)
                        pledges.Add(new(p.Id, key, start, target, start, date, campaign ? "Campaign" : "Pending", null, term, false));
                }
            }
            foreach (var g in carried)
            {
                if (g.Status == "Campaign" && !changed && (campaign || state.Assembly?.Pending != null))
                {
                    pledges.Add(g);
                    continue;
                }
                if (!members.Contains(p.Id)) continue;
                if (g.Status == "Campaign" && !changed && carried.Any(x => x.Status != "Campaign")) continue;
                pledges.Add(g with { Term = term, Status = g.Status == "Campaign" ? "Pending" : g.Status });
            }
        }
        var goals = pledges.Where(g => g.Term == term && g.Status != "Campaign" && members.Contains(g.Sponsor)).ToArray();
        var priorities = goals.Where(g => !parties.Any(p => members.Contains(p.Id) && p.Id != g.Sponsor &&
                Direction(g) * (Position(p.Program, g.Policy) - 50) < -29))
            .OrderByDescending(g => g.Policy == priority).ThenByDescending(g => state.Assembly?.Seats.GetValueOrDefault(g.Sponsor) ?? 0)
            .Select(g => g.Policy).Distinct().Take(5).ToArray();
        // A new ministry inherits the current appropriation. A ministry
        // change cannot itself pass the previous cabinet's rejected budget.
        var order = state.Institutions?.Government;
        var ministry = LegislativeConsent.MinistrySupply(state, order?.Charter);
        var provisional = ministry != null ? ministry.ProvisionalMonths > 0 :
            old?.Budget == "Provisional" || order?.Legislature?.BudgetMonths > 0;
        var budget = provisional ? "Provisional" : "In force";
        pact = changed ? new(term, 1, 0, budget, null, members, priorities) :
            old! with
            {
                Months = old.Months + 1,
                Budget = ministry != null ? budget : old.Budget,
                Partners = members,
                Priorities = old.Priorities.Count == 0 || !old.Partners.SequenceEqual(members) ? priorities : old.Priorities
            };
        for (int i = 0; i < pledges.Count; i++)
        {
            var g = pledges[i];
            if (g.Term != term || g.Status == "Campaign") continue;
            var agreed = pact.Priorities.Contains(g.Policy);
            var outcome = Measure(g.Policy);
            var ratio = (outcome - g.Start) / (g.Target - g.Start);
            var rejected = prior?.Bills.LastOrDefault(b => b.Title == g.Policy && b.Proposed >= g.Announced)?.Status == "Rejected";
            var status = !agreed || rejected ? "Blocked" : ratio >= 1 ? "Delivered" :
                pact.Months >= 42 ? "Missed" : ratio > .1 ? "Partial" : "Pending";
            var reason = !agreed ? "Coalition veto" : rejected ? "Vote lost" : status == "Delivered" ? null :
                economy.Funding?.PartnerStress > .65 || society.Observation.EnergyCoverage < .75 ? "External shock" :
                economy.Funding?.Stress > .55 ? "Budget stress" : null;
            pledges[i] = g with { Actual = outcome, Agreed = agreed, Reason = reason, Status = status };
        }
    }

    private Bill Proposal(ImmutableArray<PoliticalParty> parties, PoliticalParty? lead, string fallback, bool opposition)
    {
        var sponsor = opposition ? parties.Where(p => p.Admitted && !pact.Partners.Contains(p.Id) &&
            state.Assembly?.Seats.GetValueOrDefault(p.Id) > 0).MaxBy(p => p.Support) : null;
        var options = pledges.Where(g => g.Term == pact.Term && g.Agreed && g.Status != "Delivered" &&
            prior?.Bills.Any(b => b.Title == g.Policy && b.Proposed > date.AddMonths(-12)) != true).ToArray();
        var goal = options.Length == 0 ? null : options[(int)(Draw("priority bill") * options.Length) % options.Length];
        var policy = sponsor != null ? Policies.MaxBy(k => Math.Abs(Position(sponsor.Program, k) -
            (lead == null ? 50 : Position(lead.Program, k))))! :
            fallback is "Executive powers" or "Electoral safeguards" || goal == null ? fallback : goal.Policy;
        sponsor ??= parties.FirstOrDefault(p => p.Id == goal?.Sponsor) ?? lead;
        // A non-partisan executive can propose a measure in its own right.
        // Leave the sponsor empty to avoid awarding a party extra votes.
        if (sponsor == null) return new(policy, date, null, 0, 0, "Proposed", 0);
        if (EconomicHistory.Advanced(country.Id) != null && Policies.Contains(policy) && prior != null)
        {
            var recent = prior.Bills.Where(b => b.Proposed > date.AddMonths(-21)).Select(b => b.Title).ToHashSet();
            if (recent.Contains(policy))
                policy = Policies.Where(k => !recent.Contains(k)).MaxBy(k =>
                    Math.Abs(Position(sponsor.Program, k) - 50) + (k == fallback ? 15 : 0) +
                    (k == "Tax reform" ? 20 * (economy.Funding?.Stress ?? 0) : 0) + 10 * Draw("agenda/" + k)) ?? policy;
        }
        var sign = policy == goal?.Policy && sponsor.Id == goal.Sponsor ? Direction(goal) :
            policy is "Tax reform" or "Migration" or "Trade" or "Cooperation" or "Regional powers" or "Clean energy"
                && Position(sponsor.Program, policy) < 50 ? -1 : 1;
        var amendment = parties.Where(p => p.Admitted && p != sponsor && state.Assembly?.Seats.GetValueOrDefault(p.Id) > 0 &&
            Math.Abs(Position(p.Program, policy) - Position(sponsor.Program, policy)) > 22).MaxBy(p => p.Support);
        return new(policy, date, null, 0, 0, "Proposed", 0, Sponsor: sponsor.Id, Amendment: amendment?.Id,
            Direction: amendment == null ? sign : .75 * sign);
    }

    private void Implement(Bill bill, double step)
    {
        if (!Policies.Contains(bill.Title)) return;
        var old = enacted.GetValueOrDefault(bill.Title);
        var now = Math.Clamp(old + step * bill.Direction * .4, -1, 1);
        enacted[bill.Title] = now;
        if (bill.Title == "Tax reform") taxChange += (now - old) * .025;
        if (bill.Title == "Regional powers") institutionalShift += (now - old) * 5;
    }
}
