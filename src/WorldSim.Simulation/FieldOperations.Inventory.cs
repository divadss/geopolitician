using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    internal static FieldInventory Settle(FieldInventory row, DateOnly on, int ready, double exposure,
        double isolation, double supply, double industry)
    {
        var credit = row.LossCredit + Math.Max(0, exposure);
        var lost = (int)Math.Min(ready, credit);
        // Accumulate small losses before rounding. Repair work cannot be banked before damage.
        var disabled = row.InRepair + row.Repaired;
        var writeOff = row.Destroyed + row.Abandoned;
        var permanent = Math.Max(0, (int)Math.Floor((disabled + writeOff + lost) * .38) - writeOff);
        var abandoned = Math.Clamp((int)Math.Round(permanent * isolation * .6), 0, permanent);
        var repairCredit = row.RepairCredit + row.InRepair * (.01 + .06 * supply) * (.25 + .75 * industry);
        var fixedCount = Math.Min(row.InRepair, (int)repairCredit);
        var deficit = Math.Max(0, writeOff - row.Replaced);
        var production = row.ReplacementCredit + Math.Min(deficit, (ready + deficit) * .00045) * industry;
        var deliveries = Math.Min(deficit, (int)production);
        return new FieldInventory(row.Category, on, row.Destroyed + permanent - abandoned,
            row.InRepair + lost - permanent - fixedCount, row.Repaired + fixedCount,
            row.Abandoned + abandoned, row.Replaced + deliveries, credit - Math.Floor(credit),
            fixedCount == row.InRepair ? 0 : repairCredit - fixedCount,
            deliveries == deficit ? 0 : production - deliveries)
        { Salvaged = row.Salvaged };
    }

    internal SecurityState Inventory(SecurityState security, DateOnly date)
    {
        var fought = security.BattleUpdates.Where(u => u.Calculation != null && u.Line is { Unopposed: false })
            .SelectMany(u => (u.Participation ?? []).Where(p => p.ActorName == null)
                .Select(p => (Member: p, Line: u.Line!, u.Participation))).ToLookup(x => x.Member.CountryId);
        if (fought.Count == 0 && !security.Defense.Any(f => f.FieldInventory.HasValue || f.EquipmentPurchases?.Any(p => p.FieldLoss?.InRepair > 0) == true)) return security;
        var updated = security.Defense.ToBuilder();
        var salvage = new Dictionary<(string Country, EquipmentCategory Category), int>();
        foreach (var (index, force) in security.Defense.Index())
        {
            var country = force.CountryId;
            var engagements = fought[country].ToArray();
            if (engagements.Length == 0 && force.EquipmentPurchases?.Any(p => p.FieldLoss?.InRepair > 0) != true &&
                force.FieldInventory?.Any(r =>
                r.InRepair > 0 || r.Destroyed + r.Abandoned > r.Replaced) != true) continue;
            var old = force.FieldInventory ?? [];
            var experience = security.BattleUpdates.Where(u => u.Calculation != null && u.Line is { Unopposed: false } &&
                u.Participation?.Any(p => p.CountryId == country) == true).ToDictionary(u => u.BattleId, u => u.Line!.Intensity);
            var revised = force;
            if (experience.Count > 0 && force.Composition?.Formations is { } stationed)
            {
                var trained = stationed.Select(g => g.Movement == null && g.Mission is { } mission &&
                    (mission.Lift == null || mission.Lift.Arrived) &&
                    experience.TryGetValue(mission.Lift?.LandingBattle ?? mission.BattleId, out var intensity)
                    ? g with { Experience = Unit(g.Experience + .002 * intensity) } : g).ToImmutableArray();
                revised = force with { Composition = force.Composition with { Formations = trained } };
            }
            var purchases = force.EquipmentPurchases?.ToBuilder();
            var ledger = ImmutableArray.CreateBuilder<FieldInventory>();
            var equipment = EquipmentRoster.DetailedAt(scenario.Security!, country, date, force);
            var supply = engagements.Length == 0 ? 1 :
                engagements.Average(x => x.Line.Side(x.Member.Side).Delivery * x.Line.Side(x.Member.Side).Parts);
            var industry = force.Industry is { Budget: > 0 } plants
                ? Unit((plants.Domestic + plants.Imports) / plants.Budget) * (force.Stores?.Availability ?? 1) : 0;
            foreach (var category in new[] { EquipmentCategory.Tanks, EquipmentCategory.ArmoredVehicles, EquipmentCategory.Artillery, EquipmentCategory.SurfaceShips })
            {
                var ready = equipment.Where(e => e.Category == category).Sum(e => e.Groups?.Sum(g => g.ReadyCount ?? g.Count) ?? 0);
                double exposure = 0, isolation = 0, purchaseRisk = 0;
                string? captor = null;
                foreach (var (member, line, participants) in engagements)
                {
                    var side = line.Side(member.Side);
                    if (side.Engaged == 0 || category == EquipmentCategory.SurfaceShips && side.Ships == 0) continue;
                    var deployed = Math.Floor(ready * member.AllocatedShare);
                    var rate = category switch
                    {
                        EquipmentCategory.Artillery => .0011,
                        EquipmentCategory.SurfaceShips => .0004,
                        _ => .0022
                    };
                    var vulnerability = Math.Max(Unit(side.Isolation / 15d), Collapse(line, member.Side));
                    if (vulnerability > isolation)
                    {
                        isolation = vulnerability;
                        captor = participants?
                            .Where(p => p.Side != member.Side && p.ActorName == null).MaxBy(p => p.DeployedPersonnel)?.CountryId;
                    }
                    purchaseRisk += member.AllocatedShare * rate * (1 + vulnerability + side.Fatigue) *
                        line.Intensity * line.Intensity * side.Engaged / Math.Max(1d, side.Committed);
                    exposure += deployed * rate * (1 + vulnerability + side.Fatigue) * line.Intensity * line.Intensity *
                        side.Engaged / Math.Max(1d, side.Committed);
                }
                if (purchases != null)
                    for (int i = 0; i < purchases.Count; i++)
                    {
                        var order = purchases[i];
                        if (order.Status != ProcurementStatus.Delivered || order.SettledOn > date ||
                            EquipmentRoster.CategoryOf(order.Type) != category) continue;
                        var before = order.FieldLoss ?? new(category, date, 0, 0, 0, 0, 0, 0, 0, 0);
                        var count = Math.Max(0, order.Quantity - before.Destroyed - before.Abandoned - before.InRepair);
                        var crew = (force.Composition?.Formations ?? []).Where(g => g.EquipmentPurchaseId == order.Id)
                            .Sum(g => g.Personnel) / Math.Max(1, order.CrewPerUnit);
                        var after = Settle(before, date, count, Math.Min(count, crew) * purchaseRisk, isolation, supply, 0);
                        purchases[i] = order with { FieldLoss = after };
                        Salvage(after.Abandoned - before.Abandoned);
                    }
                void Salvage(int amount)
                {
                    if (captor == null || amount == 0 || category == EquipmentCategory.SurfaceShips) return;
                    var key = (captor, category);
                    salvage[key] = salvage.GetValueOrDefault(key) + amount;
                }
                var item = old.FirstOrDefault(x => x.Category == category);
                if (item == null && exposure <= 0) continue;
                item ??= new(category, date, 0, 0, 0, 0, 0, 0, 0, 0);
                var settled = Settle(item, date, ready, exposure, isolation, supply, industry);
                Salvage(settled.Abandoned - item.Abandoned);
                ledger.Add(settled);
            }
            if (purchases != null) revised = revised with { EquipmentPurchases = purchases.ToImmutable() };
            updated[index] = ledger.Count == 0 ? revised : revised with { FieldInventory = ledger.ToImmutable() };
        }
        // Captured hulls are stripped for spares. They never create new crews.
        foreach (var ((country, category), captured) in salvage)
        {
            var unit = updated.FirstOrDefault(f => f.CountryId == country);
            if (unit == null) continue;
            var rows = (unit.FieldInventory ?? []).ToBuilder();
            var row = rows.FirstOrDefault(r => r.Category == category);
            if (row == null)
            {
                row = new(category, date, 0, 0, 0, 0, 0, 0, 0, 0);
                rows.Add(row);
            }
            var repaired = Math.Min(captured, row.InRepair);
            rows[rows.IndexOf(row)] = row with
            {
                Salvaged = row.Salvaged + captured,
                Repaired = row.Repaired + repaired,
                InRepair = row.InRepair - repaired
            };
            updated[updated.IndexOf(unit)] = unit with { FieldInventory = rows.ToImmutable() };
        }
        return security with { Defense = updated.ToImmutable() };
    }
}
