using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class StrategicReview
{
    internal static StrategicAffairs? Last(CountryState c) => c.Progress?.Review?.Affairs;
    private static double Unit(double value) => Math.Clamp(value, 0, 1);

    internal static CivicMovement? Organize(CountryState country, RegionState r, DistrictProfile? old,
        double identity, double gap, double damage)
    {
        var prior = old?.Movement;
        var safety = (country.Safety?.SenseOfSafety ?? 60) / 100;
        var grievance = Unit(.5 * (1 - r.Satisfaction / 100) + .25 * (1 - r.Employment)
            + .35 * Math.Max(0, -gap) + .3 * damage + .22 * identity / 100
            + (country.Development?.Pressure?.Stage == "Public protests" ? .16 : 0));
        if (prior == null && grievance < .47) return null;
        var support = .8 * (prior?.Support ?? 0) + .2 * Unit((grievance - .32) * 2.2);
        if (support < .025 && grievance < .4 && prior?.ControlLoss is not > .02) return null;
        var demand = identity > 57 ? "Autonomy" : r.Employment < .85 ? "Jobs" : "Services";
        var funding = .9 * (prior?.Funding ?? 0) + .1 * support * (.35 + .65 * r.Employment);
        var organization = .9 * (prior?.Organization ?? 0) + .1 * Math.Sqrt(support * funding);
        var control = Unit(.91 * (prior?.ControlLoss ?? 0) + .09 * Unit(
            (organization + damage + .45 * (1 - safety) - .42 - .25 * (r.Community?.Delivery ?? .5)) * 1.8));
        return new(demand, (prior?.Months ?? 0) + 1, support, funding, organization, control);
    }

    private static double Outcome(string goal, CountryState c, double alarm)
    {
        var e = c.EconomyReport!;
        return goal switch
        {
            "Security" => 1 - alarm,
            "Industry" => Math.Log(Math.Max(.01, e.RealPerCapita)),
            "Solvency" => -e.Treasury.DebtRatio,
            "Resilience" => c.Development!.InputCoverage - (c.Progress?.Course?.ImportStress ?? 0),
            "Recovery" => 1 - c.Progress!.Damage,
            _ => c.Development!.Observation.Employment - .3 * e.Households.ConsumptionPressure
        };
    }

    internal static StrategicAffairs Close(CountryState c, NationalCourse plan, ImmutableArray<ForeignPartner> partners,
        IReadOnlyDictionary<string, CountryState> opening, DateOnly date, IEnumerable<DisputeState> disputes,
        ImmutableArray<ExternalClaim> claims, IEnumerable<ForeignResponse> commitments,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var old = Last(opening[c.Id]);
        var e = c.EconomyReport!;
        var d = c.Development!;
        var production = ProductionRisks.Close(c, opening, date, claims);
        var program = c.Politics?.Direction?.ForeignPolicy ??
            c.Politics?.Parties.FirstOrDefault(p => p.Id == PoliticalMonth.IncumbentId(c))?.Program;
        var alarm = 0d;
        var kept = commitments.Count(x => x.Decision == WarCoalition.Military);
        var broken = commitments.Count(x => x.Decision == CollectiveDefense.Declined);
        string? adversary = null;
        foreach (var dispute in disputes)
        {
            var other = c.Id == dispute.SideA ? dispute.SideB : dispute.SideA;
            var tension = (dispute.Politics?.Pressure ?? 0) / 100;
            var hostility = Unit(-Math.Min(dispute.AttitudeA, dispute.AttitudeB) / 100);
            var opponent = opening.GetValueOrDefault(other);
            var arms = opponent == null ? 0 : Last(opponent)?.Alert ?? 0;
            if (dispute.DomesticOpposition != null) arms = 0;
            var threat = dispute.WarSince != null ? 1 : Unit(.55 * tension + hostility * (.45 + .22 * arms));
            if (threat > alarm) (alarm, adversary) = (threat, other);
            if (dispute.Politics?.Demand is { } demand && demand.Issuer == c.Id &&
                date >= demand.Deadline.AddMonths(3) && date < demand.Deadline.AddMonths(4) && demand.Status == "Refused")
            {
                if (dispute.WarSince != null) kept++;
                else broken++;
            }
        }
        alarm = .8 * (old?.Alert ?? 0) + .2 * alarm;
        var relations = c.Society?.Relations ?? [];
        var trust = (2d + relations.Sum(x => x.Honoured)) /
            (4 + relations.Sum(x => x.Honoured + x.Breaches));
        var credibility = Unit(.97 * (old?.Credibility ?? .5) + .03 * trust + .08 * kept - .15 * broken);
        var groups = new InterestGroups(Unit(.55 * alarm + (program?.Defence ?? 50) / 200),
            Unit(.5 * production.Ownership + (program?.Market ?? 50) / 150),
            Unit(2 * (1 - d.Observation.Employment) + (program?.Welfare ?? 50) / 180),
            Unit(1 - (program?.Secularism ?? 50) / 100), Unit(c.Progress!.RegionalGap + (program?.Devolution ?? 50) / 200));
        var pivot = c.Politics?.Direction is { ForeignDistance: > .16, ForeignPower: > .3 } direction &&
            direction.ForeignSince.AddMonths(1) == date;
        var proposed = c.Politics?.Direction?.Defence > .48 ? "Assertive" : groups.Defence > .46 && (program?.Defence ?? 50) > 62 ? "Assertive" :
            (program?.Openness ?? 50) < 34 ? "Isolation" : groups.Business > .4 ? "Commercial" : "Pragmatic";
        // Cabinets can change course, but a change in polling alone is not a new mandate.
        var doctrine = old == null || pivot || old.Term != c.GovernmentTerm || date.Month == 1 ? proposed : old.Doctrine;
        var elapsed = old == null ? 0 : NationalReviewModel.Months(old.Adopted, date);
        var improvement = old == null ? 0 : Outcome(old.Goal, c, alarm) - old.Baseline;
        var failed = old?.FailedReviews ?? 0;
        if (elapsed > 0 && elapsed % 12 == 0) failed = improvement < -.02 ? failed + 1 : 0;
        var renew = old == null || pivot || elapsed >= 120 || failed >= 3 || elapsed >= 60 && improvement > .1;
        var goal = renew ? (failed >= 3 && old!.Goal == plan.Priority ? plan.Secondary : plan.Priority) : old!.Goal;
        var complement = !renew ? old!.Complement : goal == plan.Secondary ? plan.Priority : plan.Secondary;
        var changed = old != null && old.Goal != goal;
        var cost = changed ? Unit(.2 + .6 * (c.Progress.Review?.Strategy.Implementation ?? 0)) :
            .9 * (old?.SwitchingCost ?? 0);
        if (changed)
            events.Add(new($"{date:yyyyMMdd}/strategy/{c.Id}", "strategy_review", date, c.Id, null,
                "National strategy revised", $"{old!.Goal} → {goal}", null));
        var reports = Risks(date, c, production, alarm, adversary);
        var history = old?.History ?? [];
        var last = history.LastOrDefault();
        if (last == null || last.Kind != reports.Kind || Math.Abs(last.Score - reports.Score) > 5 || date.Month == 1)
            history = [.. history.TakeLast(11), reports];
        else history = history.SetItem(history.Length - 1, reports);
        return new(doctrine, renew ? date : old!.Adopted, goal, complement, c.GovernmentTerm,
            renew ? Outcome(goal, c, alarm) : old!.Baseline, renew ? 0 : improvement, renew ? 0 : failed,
            cost, alarm, credibility, partners.FirstOrDefault()?.Country, partners.Skip(1).FirstOrDefault()?.Country,
            partners.FirstOrDefault()?.Weight ?? 0, groups, production, claims, history);
    }

    // Only observed pressures. Contributions are points in the index, not claims about GDP causality.
    internal static PressureReport Risks(DateOnly date, CountryState c, ProductiveLinks p, double alarm, string? rival)
    {
        var e = c.EconomyReport!;
        var o = c.Development!.Observation;
        PressureReport Measure(string kind, params PressureFactor[] items)
        {
            var factors = items.Select(x => x with { Points = Math.Round(Math.Max(0, x.Points), 2) }).ToImmutableArray();
            return new(date, kind, Math.Round(factors.Sum(x => x.Points), 2), factors);
        }
        return new[]
        {
            Measure("security", new("tension", 70 * alarm, rival), new("damage", 30 * Unit(c.Progress!.Damage))),
            Measure("finance", new("credit", 40 * NationalPlanning.Stress(e)), new("arrears", c.Budget?.PaymentArrears > 0 ? 30 : 0),
                new("maturity", 15 * p.Refinancing), new("housing", 15 * p.Correction)),
            Measure("supply", new("inputs", 35 * p.Disruption, e.Suppliers.Where(s => s.OrderedUsd > s.DeliveredUsd).MaxBy(s => s.OrderedUsd - s.DeliveredUsd)?.Supplier),
                new("energy", 35 * Unit(1 - o.EnergyCoverage)), new("closures", 30 * p.Defaults)),
            Measure("food", new("shortfall", 75 * Unit(4 * o.Shortfall)), new("households", 25 * Unit(e.Households.ConsumptionPressure))),
            Measure("cohesion", new("regions", 30 * Unit(c.Progress.RegionalGap)), new("control", 40 * (c.Progress.ControlLoss)),
                new("unrest", 30 * c.Progress.Mobilization))
        }.MaxBy(x => x.Score)!;
    }
}
