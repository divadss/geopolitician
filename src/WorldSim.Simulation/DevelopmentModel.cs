using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DevelopmentModel
{
    private static readonly (string Name, double Cost)[] Milestones =
    [
        ("Broadband networks", 1.1), ("Mobile internet", 1.6), ("Digital public services", 1.8),
        ("Industrial automation", 2.4), ("Smart electricity grids", 2.8), ("Machine learning", 3.2),
        ("Advanced energy storage", 3.8), ("AI-assisted services", 4.5)
    ];

    internal static double NextMilestoneCost(int count) => count < Milestones.Length ? Milestones[count].Cost : 0;

    public static (double Coverage, double Reserve) Supply(double reserve, double ordered, double delivered)
    {
        if (ordered <= 0) return (1, reserve);
        var deficit = Math.Clamp(1 - delivered / ordered, 0, 1);
        var used = Math.Min(reserve, deficit);
        var surplus = Math.Clamp(delivered / ordered - 1, 0, 0.1);
        return (1 - deficit + used, Math.Min(0.5, reserve - used + surplus));
    }

    public static AgeStructure Age(AgeStructure? old, long population, long births, long deaths, long migration,
        double birthRate, double seniorShare)
    {
        // Rebase the prior shares for boundary changes. Most voluntary moves are made by working-age people.
        var start = Math.Max(1L, population - births + deaths - migration);
        var young = old?.InitialChildShare ?? Math.Clamp(birthRate * 14, 0.13, 0.45);
        var retired = old?.InitialSeniorShare ?? Math.Clamp(seniorShare, 0.025, 0.23);
        var scale = old is null ? 1 : (double)start / Math.Max(1, old.Children + old.WorkingAge + old.Seniors);
        var children = old is null ? start * young : old.Children * scale + old.ChildRemainder;
        var seniors = old is null ? start * retired : old.Seniors * scale + old.SeniorRemainder;
        var working = Math.Max(0, start - children - seniors);
        var mortalityWeight = Math.Max(1, children * 0.35 + working + seniors * 14);
        var nextChildren = Math.Clamp(children + births - children / 180 - deaths * children * 0.35 / mortalityWeight
            + migration * 0.18, 0, population);
        var nextSeniors = Math.Clamp(seniors + working / 600 - deaths * seniors * 14 / mortalityWeight
            + migration * 0.04, 0, population - nextChildren);
        var c = (long)nextChildren;
        var s = (long)nextSeniors;
        return new(c, population - c - s, s, 1 - young - retired, retired, young, nextChildren - c, nextSeniors - s);
    }

    public static CabinetPolicy Review(CountryDefinition country, CountryState government, CountryObservation data,
        double investment, double education, bool stressed)
    {
        var date = data.Published;
        var previous = government.Development?.Policy;
        CabinetPolicy Plan(string priority, string reason, double services = 1, double transfers = 1, double research = 1) =>
            new(priority, reason, date, government.GovernmentTerm, services, transfers, research);
        if (government.Institutions is { HasState: false } or { UsesMoney: false } || government.Assembly?.Caretaker == true)
            return Plan("Continuity", "No mandate for a discretionary spending change.");
        var overdue = government.Budget?.PaymentArrears > 0;
        if (previous is not null && previous.Term == government.GovernmentTerm && previous.Priority != "Continuity" &&
            (date.Month - 1) % 3 != 0 && !overdue && !stressed) return previous;
        var market = (PartyPlatform.ForGovernment(country, government, date)?.EconomicFreedom ??
            government.Institutions?.Practice.Axes.MarketCoordination ?? 50) / 100;
        var redistribution = (government.Institutions?.Practice.Axes.Redistribution ?? 50) / 100;
        var debt = data.DebtUsd / Math.Max(0.001, data.NominalOutputUsd * 12);
        var options = new (double Score, CabinetPolicy Plan)[]
        {
            (overdue ? 5 : debt + market * 0.3, Plan("Debt stabilization", "Debt service and unpaid bills constrain spending.", 0.96, 0.94)),
            ((stressed ? 2 : 0) + (1 - data.Employment) * 3 + redistribution * 0.5 + (100 - data.Support) / 200,
                Plan("Household relief", "Low employment or household pressure favors transfers.", 0.99, 1.12)),
            ((1 - education) * 2 + redistribution * 0.4, Plan("Public services", "Access to education lags behind demand.", 1.025, 0.96)),
            (market + Math.Max(0, 0.23 - investment), Plan("Innovation", "The cabinet prioritizes research within the investment budget.", 1, 1, 1.18))
        };
        var chosen = options.MaxBy(item => item.Score).Plan;
        return previous?.Priority == chosen.Priority && previous.Term == government.GovernmentTerm ? previous : chosen;
    }

    public static (double Progress, ImmutableArray<TechnologyMilestone> Achieved) Innovate(Development? old,
        double research, double education, double energy, double investment, double peerLead, DateOnly date)
    {
        var achieved = old?.Milestones ?? [];
        if (achieved.Length >= Milestones.Length) return (0, achieved);
        var progress = (old?.Innovation ?? 0) + Math.Sqrt(Math.Clamp(research, 0, 0.10) / 0.02) *
            education * energy * Math.Clamp(investment / 0.2, 0, 1.25) * (1 + Math.Min(0.5, peerLead * 0.1)) / 12;
        var next = Milestones[achieved.Length];
        return progress < next.Cost ? (progress, achieved) : (progress - next.Cost, achieved.Add(new(next.Name, date)));
    }

    public static SocialPressure? Escalate(CountryState country, CountryObservation data, string? trigger,
        ImmutableArray<WorldEvent>.Builder events)
    {
        var old = country.Development;
        var prior = old?.Pressure;
        var jump = old is null ? 0 : data.PriceIndex / Math.Max(0.000001, old.Observation.PriceIndex) - 1;
        var stress = Math.Max(data.Shortfall * 4, Math.Max((1 - data.EnergyCoverage) * 0.35, jump));
        var relief = old?.Policy.Priority == "Household relief";
        var threshold = relief ? 0.065 : 0.04;
        var date = data.Published;
        if (stress < threshold && prior is null) return null;
        var months = (prior?.Months ?? 0) + 1;
        var severity = Math.Clamp((prior?.Severity ?? 0) * (relief ? 0.5 : 0.78) + Math.Min(stress, 0.35), 0, 1);
        var stage = stress < threshold && severity < 0.05 ? "Recovery" :
            months >= 4 && severity >= 0.48 && country.GovernmentSupport < 45 ? "Confidence crisis" :
            months >= 2 && severity >= 0.18 ? "Public protests" : "Cost pressure";
        if (prior?.Stage == stage) return prior with { Months = months, Severity = severity };
        var id = FormattableString.Invariant($"{date:yyyyMMdd}/living-costs/{country.Id}");
        var reason = FormattableString.Invariant($"Food shortfall {data.Shortfall:P1}, industrial energy coverage {data.EnergyCoverage:P1}, monthly price change {jump:+0.0%;-0.0%;0%}.");
        events.Add(new(id, "living_costs_" + stage.ToLowerInvariant().Replace(' ', '_'), date, country.Id,
            null, stage, reason, prior?.CauseId ?? trigger));
        return stage == "Recovery" ? null : new(stage, id, months, severity);
    }
}
