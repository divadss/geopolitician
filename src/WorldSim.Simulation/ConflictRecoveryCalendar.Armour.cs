using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    // Only irreparable, occupied vehicles generate crew exposure. Split the
    // national increment once across active land battles, before rounding.
    internal static Dictionary<(string Country, string Region), double> DestroyedCrews(
        SecurityState state, SecurityState prior)
    {
        var result = new Dictionary<(string, string), double>();
        if (state.BattleUpdates.IsDefaultOrEmpty) return result;
        static double Occupants(EquipmentCategory? category) => category switch
        {
            EquipmentCategory.Tanks => 3.5,
            EquipmentCategory.ArmoredVehicles => 3,
            EquipmentCategory.Artillery => 4,
            _ => 0
        };
        static double Cases(DefenseState force) =>
            (force.FieldInventory ?? []).Sum(row => Occupants(row.Category) * row.Destroyed) +
            (force.EquipmentPurchases ?? []).Sum(order => (order.FieldLoss?.Destroyed ?? 0) *
                Math.Min(order.CrewPerUnit, Occupants(EquipmentRoster.CategoryOf(order.Type))));
        var exposures = state.BattleUpdates.Where(u => u.Calculation != null && u.RegionId != null &&
                u.Line is { Unopposed: false })
            .SelectMany(u => (u.Participation ?? []).Where(p => p.ActorName == null)
                .Select(p => (p.CountryId, Region: u.RegionId!, Weight: p.AllocatedShare *
                    u.Line!.Intensity * u.Line.Intensity * u.Line.Side(p.Side).Engaged /
                    Math.Max(1d, u.Line.Side(p.Side).Committed))));
        foreach (var group in exposures.GroupBy(x => x.CountryId))
        {
            var current = state.Defense.FirstOrDefault(x => x.CountryId == group.Key);
            var before = prior.Defense.FirstOrDefault(x => x.CountryId == group.Key);
            if (current == null || before == null) continue;
            var risk = (Cases(current) - Cases(before)) * .45;
            var total = group.Sum(x => x.Weight);
            if (risk <= 0 || total <= 0) continue;
            foreach (var row in group)
            {
                var key = (row.CountryId, row.Region);
                result[key] = result.GetValueOrDefault(key) + risk * row.Weight / total;
            }
        }
        return result;
    }
}
