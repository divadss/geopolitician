using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // Allocate only the national remainder after all stationary participants have
    // reserved their shares. A march cannot use the equipment at either endpoint.
    internal static void PlanFreight(SecurityDefinition rules, ILookup<string, BattleParticipation> allocation,
        IReadOnlyDictionary<string, DefenseState> forces, MovementDay day)
    {
        if (day.Fronts == null) return;
        var reserved = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var group in allocation)
            foreach (var p in group)
                if (p.ActorName == null) reserved[p.CountryId] = reserved.GetValueOrDefault(p.CountryId) + p.AllocatedShare;
        foreach (var country in day.Fronts.SelectMany(g => g).Select(f => f.CountryId).Distinct(StringComparer.Ordinal))
        {
            if (forces.GetValueOrDefault(country) is not { ActivePersonnel: > 0 } force) continue;
            var roster = force.Composition?.Formations ?? [];
            var marching = roster.Where(u => u is
            {
                Branch: MilitaryBranch.Land, Personnel: > 0,
                EquipmentPurchaseId: null, Mission: not null
            } &&
                (u.Movement?.Purpose == MarchPurpose.Deployment || u.Mission.Lift is { Arrived: false, Returning: false }))
                .OrderBy(u => u.Id, StringComparer.Ordinal).ToArray();
            if (marching.Length == 0) continue;
            var people = marching.Sum(g => g.Personnel);
            var share = Math.Min(Unit(1 - reserved.GetValueOrDefault(country)), people / (double)force.ActivePersonnel.Value);
            var stocks = EquipmentRoster.DetailedAt(rules, country, day.Date, force)
                .Where(e => e.Category is EquipmentCategory.Tanks or EquipmentCategory.ArmoredVehicles or EquipmentCategory.Artillery)
                .SelectMany(e => e.Groups ?? []).GroupBy(g => (g.Type, g.TechPower));
            foreach (var cohort in stocks)
            {
                var (type, grade) = cohort.Key;
                var count = (int)Math.Floor(share * cohort.Sum(g => g.ReadyCount ?? g.Count));
                if (count < 1) continue;
                var assigned = 0;
                long cumulative = 0;
                foreach (var g in marching)
                {
                    cumulative += g.Personnel;
                    var pieces = (int)(count * cumulative / people) - assigned;
                    assigned += pieces;
                    if (pieces == 0) continue;
                    var key = (g.Mission!.Lift?.LandingBattle ?? g.Mission.BattleId, country);
                    if (!day.Freight.TryGetValue(key, out var lots)) day.Freight[key] = lots = [];
                    lots.Add(new(country, g.Id, type.ToString(), grade, 0, pieces, 0, Crews[type], 0, 0, 0));
                }
            }
        }
    }
}
