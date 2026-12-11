using WorldSim.Core;

namespace WorldSim.Data;

internal static class PublicInvestmentData
{
    public static void Validate(Scenario scenario)
    {
        if (scenario.PublicInvestment is not { } settings) return;
        if (!double.IsFinite(settings.RevenueShare) || settings.RevenueShare is <= 0 or > 1 ||
            !double.IsFinite(settings.DebtToAnnualOutputLimit) || settings.DebtToAnnualOutputLimit <= 0 ||
            settings.Projects.IsDefault || (settings.Projects.IsEmpty && (settings.Maintenance ?? []).IsEmpty))
            throw new InvalidDataException("Invalid public investment policy.");

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var targets = new HashSet<(string, PublicCapacityKind)>();
        var services = (scenario.PublicServices?.Regions ?? []).ToDictionary(item => item.RegionId, StringComparer.Ordinal);
        var terminals = (scenario.CivilTransport?.Terminals ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        foreach (var project in settings.Projects)
        {
            if (string.IsNullOrWhiteSpace(project.Id) || !ids.Add(project.Id) || string.IsNullOrWhiteSpace(project.Name) ||
                string.IsNullOrWhiteSpace(project.TargetId) || !targets.Add((project.TargetId, project.Kind)) ||
                !double.IsFinite(project.AddedCapacity) || project.AddedCapacity <= 0 ||
                !double.IsFinite(project.CostMillionsUsd) || project.CostMillionsUsd <= 0 ||
                project.ConstructionMonths is < 1 or > 120 || !double.IsFinite(project.MonthlyOperatingCostMillionsUsd) ||
                project.MonthlyOperatingCostMillionsUsd < 0 || !Enum.IsDefined(project.Kind))
                throw new InvalidDataException("Invalid public construction project.");

            var service = services.GetValueOrDefault(project.TargetId);
            var valid = project.Kind switch
            {
                PublicCapacityKind.Education => validService(service?.Education),
                PublicCapacityKind.Healthcare => validService(service?.Healthcare),
                _ => terminals.TryGetValue(project.TargetId, out var terminal) &&
                    (project.Kind != PublicCapacityKind.Passengers || project.AddedCapacity == Math.Floor(project.AddedCapacity) &&
                        terminal.MonthlyCapacity.Passengers + project.AddedCapacity <= int.MaxValue) &&
                    double.IsFinite(terminal.CapacityFor(project.Kind) + project.AddedCapacity) &&
                    scenario.CivilTransport!.Connections.Any(connection =>
                        string.Equals(connection.Traffic, project.Kind.ToString(), StringComparison.OrdinalIgnoreCase) &&
                        (connection.FromTerminalId == terminal.Id || connection.ToTerminalId == terminal.Id)),
            };
            if (!valid) throw new InvalidDataException($"Invalid public construction target for {project.Id}.");

            bool validService(ServiceCapacityDefinition? capacity) => capacity is not null &&
                project.AddedCapacity == Math.Floor(project.AddedCapacity) &&
                Math.Max(capacity.PhysicalUnits, capacity.FundedUnits) + project.AddedCapacity <= int.MaxValue &&
                project.MonthlyOperatingCostMillionsUsd > 0;
        }

        targets.Clear();
        foreach (var asset in settings.Maintenance ?? [])
        {
            if (string.IsNullOrWhiteSpace(asset.TargetId) || !targets.Add((asset.TargetId, asset.Kind)) ||
                !double.IsFinite(asset.MonthlyCostMillionsUsd) || asset.MonthlyCostMillionsUsd <= 0)
                throw new InvalidDataException("Invalid public maintenance budget.");

            var service = services.GetValueOrDefault(asset.TargetId);
            var hasCapacity = asset.Kind switch
            {
                PublicCapacityKind.Education => service?.Education?.PhysicalUnits > 0,
                PublicCapacityKind.Healthcare => service?.Healthcare?.PhysicalUnits > 0,
                _ => terminals.TryGetValue(asset.TargetId, out var terminal) && terminal.CapacityFor(asset.Kind) > 0
            };
            if (!hasCapacity) throw new InvalidDataException($"Invalid public maintenance target for {asset.TargetId}.");
        }
    }

    public static bool CanHandle(Scenario scenario, CivilTerminal terminal, PublicCapacityKind kind) =>
        terminal.CapacityFor(kind) > 0 || (scenario.PublicInvestment?.Projects ?? [])
            .Any(project => project.TargetId == terminal.Id && project.Kind == kind);
}
