using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DeploymentLogistics
{
    public static bool IsAway(ArmyFormation formation) => formation.Mission is { } mission && (mission.Lift != null || formation.Home != mission.RegionId);

    public static bool CanDeploy(DefenseState force, string region, DateOnly date) =>
        force.DeploymentSupply?.Regions.Any(item => item.RegionId == region && item.WithdrawUntil > date) != true;

    public static double EffectivePersonnel(ArmyFormation formation, DefenseState? force)
    {
        var supply = IsAway(formation)
            ? force?.DeploymentSupply?.Regions.FirstOrDefault(item => item.RegionId == formation.Mission!.RegionId)
            : null;
        return formation.Personnel * (supply?.Coverage ?? 1) * (1 - formation.Fatigue / 250);
    }

    public static double FundedCapacity(DefenseState force, DeploymentLogisticsPolicy policy, DateOnly date)
    {
        var days = DateTime.DaysInMonth(date.Year, date.Month);
        var operations = force.Composition!.Services.Sum(item => item.Plan.BudgetShare * (1 - item.Plan.PayrollShare - item.Plan.InvestmentShare));
        var budget = force.ApprovedMonthlyBudget.GetValueOrDefault() * 0.75 * operations * policy.OperationsBudgetShare / days;
        var unitCost = policy.DailyCostMillionsPerThousand / 1_000;
        return Math.Min(policy.DailyTransportCapacity, budget / unitCost);
    }

    public static DefenseState Advance(DefenseState force, DeploymentLogisticsPolicy policy,
        IReadOnlyDictionary<string, double>? regionalLosses, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (force.Composition is not { } composition) return force;
        var demand = ArmyFormations.For(composition).Where(IsAway)
            .GroupBy(item => item.Mission!.RegionId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Sum(item => item.Personnel), StringComparer.Ordinal);
        var old = force.DeploymentSupply;
        if (demand.Count == 0 && old is null) return force;
        var prior = (old?.Regions ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var unitCost = policy.DailyCostMillionsPerThousand / 1_000;
        var available = FundedCapacity(force, policy, date);
        var reachable = demand.ToDictionary(pair => pair.Key,
            pair => Math.Min(pair.Value, policy.DailyTransportCapacity * (1 - (regionalLosses?.GetValueOrDefault(pair.Key) ?? 0))),
            StringComparer.Ordinal);
        var requested = reachable.Values.Sum();
        var fundingRatio = requested > 0 ? Math.Min(1, available / requested) : 0;
        var regions = ImmutableArray.CreateBuilder<RegionalDeploymentSupply>();
        double delivered = 0;
        foreach (var region in demand.Keys.Concat(prior.Keys).Distinct(StringComparer.Ordinal))
        {
            var personnel = demand.GetValueOrDefault(region);
            var previous = prior.GetValueOrDefault(region);
            if (previous?.WithdrawUntil is { } until && until > date)
            {
                regions.Add(previous with { Personnel = personnel, Coverage = 0 });
                continue;
            }
            if (personnel == 0) continue;
            var supplied = reachable[region] * fundingRatio;
            var coverage = supplied / personnel;
            var shortfallDays = coverage < policy.MinimumCoverage ? (previous?.ConsecutiveShortfallDays ?? 0) + 1 : 0;
            DateOnly? withdrawUntil = null;
            if (shortfallDays >= policy.ShortfallDays)
            {
                withdrawUntil = date.AddDays(Math.Min(policy.ReviewDays, DateOnly.MaxValue.DayNumber - date.DayNumber));
                shortfallDays = 0;
                Report("deployment_supply_withdrawal", "Government withdraws an unsustainable deployment",
                    FormattableString.Invariant($"The deployment received {coverage:P0} of its supply requirement. Assignments are suspended until {withdrawUntil:yyyy-MM-dd}."));
                supplied = coverage = 0;
            }
            else if (shortfallDays == 1)
            {
                Report("deployment_supply_shortfall", "Deployment supply falls short",
                    FormattableString.Invariant($"Transport capacity and funding covered {coverage:P0} of the deployment's requirement."));
            }
            delivered += supplied;
            regions.Add(new(region, personnel, coverage, shortfallDays, withdrawUntil));

            void Report(string type, string title, string explanation) => events.Add(new(
                FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{force.CountryId}-{region}"),
                type, date, force.CountryId, region, title, explanation, null));
        }
        return force with
        {
            DeploymentSupply = new(regions.ToImmutable(), (old?.AccruedCost ?? 0) + delivered * unitCost, old?.LastMonthSpending ?? 0)
        };
    }

    public static DefenseState Close(DefenseState force)
    {
        var operations = force.Composition?.Services.Sum(item => item.Operations ?? 0) ?? 0;
        return force with
        {
            DeploymentSupply = force.DeploymentSupply is { } supply
                ? supply with { AccruedCost = 0, LastMonthSpending = Math.Min(operations, supply.AccruedCost) } : null,
            Travel = force.Travel is { } travel ? new(new(), travel.Accrued.Scale(Math.Min(1,
                Math.Max(0, operations - (force.DeploymentSupply?.AccruedCost ?? 0)) / Math.Max(1e-12, travel.Accrued.Total)))) : null
        };
    }
}
