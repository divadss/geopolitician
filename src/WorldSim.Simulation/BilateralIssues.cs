using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class BilateralIssues
{
    private readonly Dictionary<(string Country, string Counterpart), double> _pressure = [];

    public BilateralIssues(SecurityDefinition definition, SecurityState state, DateOnly date)
    {
        foreach (var cut in state.EnergyExportCuts ?? []) Add(cut.Importer, cut.Exporter, cut.Pressure);

        var activeRestrictions = (state.Sanctions ?? []).Where(item => item.ImplementedOn <= date && item.EndedOn is null)
            .Select(item => item.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var restriction in definition.Sanctions ?? [])
        {
            if (!activeRestrictions.Contains(restriction.Id)) continue;
            Add(restriction.Target, restriction.Issuer, 10 + 60 * restriction.RestrictedShare);
            Add(restriction.Issuer, restriction.Target, restriction.RestrictedShare * 15);
        }

        var cases = (definition.TradeCases ?? []).Concat(state.ModeledTradeCases ?? [])
            .ToDictionary(item => item.Id, StringComparer.Ordinal);
        foreach (var progress in state.TradeCases ?? [])
        {
            if (progress.SettledOn <= date || progress.Panel?.ClosedOn <= date ||
                !cases.TryGetValue(progress.CaseId, out var item)) continue;
            var overdue = progress.Panel is { ImplementationDueOn: { } due, ImplementedOn: null } && due < date;
            Add(item.Complainant, item.Respondent, overdue ? 32 : progress.PanelRequestedOn.HasValue ? 12 : 5);
        }
    }

    public double Pressure(string country, string counterpart) => _pressure.GetValueOrDefault((country, counterpart));

    private void Add(string country, string counterpart, double change)
    {
        var direction = (country, counterpart);
        _pressure[direction] = Math.Min(90, _pressure.GetValueOrDefault(direction) + change);
    }
}
