using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DefensePolitics
{
    internal static DefenseReview Review(CountryState government, DefenseState force, DateOnly month,
        double education, double health, double infrastructure, double output, double exchange,
        bool authorized, ImmutableArray<WorldEvent>.Builder events, double conversion = 0)
    {
        var old = force.Industry;
        var preference = DefenseIndustryMarket.Preference(government);
        var sales = old?.Firms.Sum(f => f.Revenue) ?? 0;
        var lost = old?.Firms.Sum(f => f.Cancelled) ?? 0;
        var exposure = Math.Clamp(lost / Math.Max(.001, lost + sales), 0, 1);
        var utilisation = Math.Clamp(sales / Math.Max(.001, old?.Firms.Sum(f => f.Capacity) ?? 0), 0, 1);
        var employment = government.Development?.Observation.Employment ?? .9;
        var labor = old?.Firms.Sum(f => (double)f.Jobs) ?? 0;
        var residents = government.Development?.Observation.Population ?? 1;
        var union = Math.Clamp(2300 * labor / Math.Max(1, residents) + 60 * exposure + 30 * (.95 - employment), 0, 100);
        var business = old is { Firms.Length: > 0 } ? Math.Clamp(15 + 60 * (1 - utilisation) + 45 * exposure +
            20 * (old.CostIndex - 1), 0, 100) : 0;
        var debt = Math.Clamp(government.Debt / Math.Max(.001, 12 * output), 0, 2);
        var gap = Math.Clamp(.36 * education + .39 * health + .25 * infrastructure, 0, 1);
        var active = force.ActiveDaysThisMonth > 0;
        var voters = government.Politics?.Parties ?? [];
        var total = voters.Sum(p => p.Support);
        var preferences = total > 0
            ? voters.Sum(p => p.Support * p.Program.Defence) / total : preference;
        var burden = Math.Clamp((old?.Budget ?? 0) * exchange / Math.Max(.001, output), 0, .1);
        var alert = StrategicReview.Last(government)?.Alert ?? 0;
        var polling = Math.Clamp(37 + 10 * alert + .46 * (preferences - 50) + .25 * government.GovernmentSupport +
            .13 * union + (active ? 14 : 0) - 25 * gap - 7 * debt - 100 * burden, 0, 100);
        var support = old is null ? polling : Economy.Adjust(old.Review.PublicSupport, polling, .35);
        var report = new DefenseReview(preference, support, business, union, education, health, infrastructure, 0, 0, null);
        // Extraordinary appropriations apply once. Calendar authorizations and caretaker limits prevail.
        if (!authorized || force.Governance?.CanAuthorize == false || government.Assembly?.Caretaker == true ||
            force.PendingBudget != null || force.ApprovedMonthlyBudget is not > 0 || output <= 0 ||
            month.Month % 3 != 0 || old is null || !(active || alert > .45 || exposure > .12 || business > 35 || preference > 61))
            return report;

        var mobilisation = force.Deployment?.Theatres.Sum(t => t.Requested * (1 - t.Exhaustion / 100)) /
            Math.Max(1, force.ActivePersonnel ?? 0) ?? 0;
        var request = force.ApprovedMonthlyBudget.Value * Math.Clamp(.018 + .045 * (government.Politics?.Direction?.Defence ?? 0) + .02 * alert + .035 * exposure + .06 * Math.Min(1, mobilisation) +
            .0002 * business + .00015 * union + (active ? .02 + .12 * conversion : 0), .01, .08 + .1 * conversion);
        var reason = active ? "Emergency appropriation" : exposure > .12 ? "Regional job losses" : "Industrial investment";
        var vote = Decide(government, report, request, debt, reason, month);
        events.Add(new($"industry-vote-{force.CountryId}-{month:yyyyMM}", "DefenseAppropriation", month.AddMonths(1),
            force.CountryId, null, vote.Approved > 0 ? "Extraordinary spending approved" : "Extraordinary spending rejected",
            FormattableString.Invariant($"{vote.Authority} · {vote.Yes}/{vote.Total} · {vote.Reason} · public support {support:F1}%"), null));
        // Limit the squeeze to a fraction of the appropriation. A sector already
        // short of coverage is protected. The remainder is financed by the normal treasury.
        var pressure = vote.Approved / output * Math.Clamp(.35 + debt * .3, .35, .9);
        return report with
        {
            Vote = vote,
            ServiceCut = Math.Clamp(pressure * 2.4 * (1 - .5 * (education + health)), 0, .025),
            ProjectCut = Math.Clamp(pressure * 7 * (1 - infrastructure), 0, .08)
        };
    }

    internal static DefenseVote Decide(CountryState government, DefenseReview review, double request, double debt, string reason,
        DateOnly? on = null)
    {
        var assembly = government.Assembly;
        var politics = government.Politics;
        var parties = politics?.Parties ?? [];
        var pressure = .23 * (review.PublicSupport - 50) + .095 * review.BusinessPressure +
            .08 * review.UnionPressure - 8 * debt - 16 * (review.SchoolGap + review.HealthGap + review.InfrastructureGap) / 3;
        if (government.Institutions?.Government?.Suspended == true || assembly is not { Provisional: false, Constituent: false } ||
            !parties.Any(p => assembly.Seats.GetValueOrDefault(p.Id) > 0))
        {
            var backing = .52 * review.CabinetPreference + .48 * (politics?.Power.Loyalty ?? government.GovernmentSupport);
            var assent = (int)Math.Round(Math.Clamp(backing + pressure, 0, 100));
            return new("Executive council", assent, 100, null, null, request, assent > 50 ? request : 0, reason);
        }
        var ministry = new CabinetMandate(government);
        bool Supports(PoliticalParty p)
        {
            var discipline = ministry.Includes(p.Id) ? .26 * p.Cohesion :
                assembly.Confidence?.Backs(p.Id, on ?? politics!.AsOf) == true ? 6 : -8;
            return p.Program.Defence + discipline + pressure - .12 * (p.Program.Welfare - 50) >= 50;
        }
        var coalition = parties.Where(Supports).Select(p => p.Id).ToHashSet();
        var seats = assembly.VotingSize();
        var yes = coalition.Sum(id => assembly.Seats.GetValueOrDefault(id));
        var senate = politics?.Senate;
        var upperTotal = senate?.Values.Sum();
        var upperYes = senate == null ? (int?)null : coalition.Sum(id => senate.GetValueOrDefault(id));
        var adopted = yes > seats / 2 && (upperTotal is null or 0 || upperYes > upperTotal / 2);
        return new("Parliament", yes, seats, upperYes, upperTotal, request, adopted ? request : 0, reason);
    }
}
