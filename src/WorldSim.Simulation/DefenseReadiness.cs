using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DefenseReadiness
{
    public static DefenseState Settle(DefenseState force, DefenseDefinition definition, DateOnly month, double? spending,
        double openingOutput, double policyCost = 0)
    {
        if (definition.ReadinessPolicy is not { } policy)
        {
            var readiness = force.ApprovedMonthlyBudget is > 0 && spending is { } actual
                ? Economy.Adjust(force.Readiness, 100 * actual / force.ApprovedMonthlyBudget.Value, 0.2) : force.Readiness;
            return force with { Readiness = readiness };
        }

        var baselineBudget = definition.BudgetShare.GetValueOrDefault() * openingOutput * 0.75;
        var baseline = MilitaryAccounting.Open(definition, baselineBudget)?.Services ?? [];
        var baselineOperations = baseline.Sum(service =>
            service.Approved.GetValueOrDefault() * (1 - service.Plan.PayrollShare - service.Plan.InvestmentShare));
        var baselineInvestment = baseline.Sum(service => service.Approved.GetValueOrDefault() * service.Plan.InvestmentShare);
        var services = force.Composition?.Services ?? [];
        var operations = Math.Max(0, services.Sum(service => service.Operations.GetValueOrDefault())
            - (force.DeploymentSupply?.LastMonthSpending ?? 0) - (force.Travel?.LastMonth.Total ?? 0) - policyCost);
        var investment = Math.Max(0, services.Sum(service => service.Investment.GetValueOrDefault()) - force.EquipmentSpending);
        var old = force.Capacity;
        var queue = old?.PendingInvestments ?? [];
        var commissioned = queue.Where(item => item.AvailableMonth <= month).Sum(item => item.Millions);
        queue = queue.RemoveAll(item => item.AvailableMonth <= month);
        var monthsRemaining = (9999 - month.Year) * 12 + 12 - month.Month;
        if (investment > 0 && policy.InvestmentLeadMonths <= monthsRemaining)
            queue = queue.Add(new(month.AddMonths(policy.InvestmentLeadMonths), investment));

        var serviceRatio = force.ActivePersonnel.GetValueOrDefault() / (double)definition.ActivePersonnel.GetValueOrDefault(1);
        var training = operations * policy.TrainingShare;
        var maintenance = operations - training;
        var trainingCoverage = Coverage(training, baselineOperations * policy.TrainingShare * serviceRatio);
        var maintenanceCoverage = Coverage(maintenance, baselineOperations * (1 - policy.TrainingShare));
        var installed = (old?.EquipmentIndex ?? 1) * (1 - policy.MonthlyWear)
            + Coverage(commissioned, baselineInvestment) * policy.MonthlyWear;
        var sustainableReadiness = Math.Clamp(definition.OpeningReadiness *
            (0.45 * trainingCoverage + 0.35 * maintenanceCoverage + 0.20 * installed), 0, 100);
        return force with
        {
            Readiness = Economy.Adjust(force.Readiness, sustainableReadiness, policy.MonthlyAdaptation),
            Capacity = new(installed, trainingCoverage, maintenanceCoverage, training, maintenance, commissioned, queue)
        };
    }

    private static double Coverage(double amount, double reference) => reference > 0 ? Math.Min(2, amount / reference) : 0;
}
