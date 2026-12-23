using WorldSim.Core;

namespace WorldSim.Cli;

internal sealed class MaterialAudit
{
    public long Requests { get; private set; }
    public long ConfirmedIncomingDays { get; private set; }
    public long ReadyDays { get; private set; }
    public long TransitDays { get; private set; }
    public long Destroyed { get; private set; }
    public long Damaged { get; private set; }
    public long Abandoned { get; private set; }
    public long Breakdowns { get; private set; }
    public long Arrivals { get; private set; }
    public int Samples { get; private set; }
    public double Mobility { get; private set; }
    public double AttackDrones { get; private set; }
    public double Fpv { get; private set; }
    public double Firepower { get; private set; }

    public int CohortChecks { get; private set; }

    internal void Observe(SecurityState state, DateOnly date, DisputeState war, SecurityDefinition rules, SecurityState opening)
    {
        // Count all wars together, including the other side of a coalition front.
        var lots = state.BattleUpdates.Where(u => u.Calculation != null && u.Line?.On == date)
            .SelectMany(u => (u.Line!.Left.Report?.Lots ?? []).Concat(u.Line.Right.Report?.Lots ?? []))
            .Where(l => l.Category is EquipmentCategory.Tanks or EquipmentCategory.ArmoredVehicles or EquipmentCategory.Artillery);
        foreach (var country in lots.GroupBy(l => l.Country))
        {
            var owner = opening.Defense.FirstOrDefault(x => x.CountryId == country.Key);
            if (owner == null) continue;
            var inventory = EquipmentRoster.DetailedAt(rules, country.Key, date, owner)
                .SelectMany(e => e.Groups ?? []).ToLookup(g => (g.Type, g.TechPower));
            foreach (var g in country.GroupBy(l => (Type: l.Type!.Value, l.Grade, l.Order)))
            {
                var count = g.Key.Order is { } id
                    ? state.Defense.First(x => x.CountryId == country.Key).EquipmentPurchases?.FirstOrDefault(p => p.Id == id)?.Quantity ?? 0
                    : inventory[(g.Key.Type, g.Key.Grade)].Sum(t => t.ReadyCount ?? t.Count);
                var assigned = g.Sum(l => l.Assigned);
                if (assigned > count)
                    throw new InvalidDataException($"{country.Key} {date} {g.Key} assigned {assigned} of {count}");
                CohortChecks++;
            }
        }
        foreach (var f in state.Defense)
            foreach (var w in f.FieldInventory ?? [])
                if (w.InRepair < 0 || w.Replaced > w.Destroyed + w.Abandoned ||
                    (w.Workshops ?? []).Sum(x => x.Repairs) > w.InRepair ||
                    (w.Workshops ?? []).Sum(x => x.Missing) > w.Destroyed + w.Abandoned - w.Replaced)
                    throw new InvalidDataException(f.CountryId + " workshop mismatch");
        foreach (var b in war.Battles.Where(b => b.Line?.On == date))
            foreach (var side in new[] { b.Line!.Left, b.Line.Right })
            {
                if (side.Report is not { } r) continue;
                if (r.Ammunition.Any(x => x.Balance is < 0 or > 1 || !double.IsFinite(x.Balance)) ||
                    r.Lots.Any(x => x.Ready < 0 || x.Transit < 0 || x.Reserve < 0) ||
                    r.Lots.Where(x => x.Category != EquipmentCategory.Aircraft).Sum(x => x.Crew * x.Ready) > side.Committed)
                    throw new InvalidDataException(b.Id + " inventory mismatch");
                foreach (var loss in r.Incidents)
                    if (loss.Destroyed + loss.Damaged + loss.Abandoned > r.Lots.Where(x => x.Country == loss.Country &&
                        x.Role == loss.Role && x.Grade == loss.Grade && x.Order == loss.Order).Sum(x => x.Ready))
                        throw new InvalidDataException(b.Id + " exposure mismatch");
                if (side.Engaged == 0) continue;
                Samples++;
                Requests += r.Requested;
                ConfirmedIncomingDays += r.Units.Where(u => u.Days > 0).Sum(u => u.Incoming);
                Mobility += r.Mobility;
                AttackDrones += r.AttackDrones;
                Fpv += r.Fpv;
                Firepower += r.Firepower;
                ReadyDays += r.Lots.Sum(x => x.Ready);
                TransitDays += r.Lots.Sum(x => x.Transit);
                Destroyed += r.Incidents.Sum(x => x.Destroyed);
                Damaged += r.Incidents.Sum(x => x.Damaged);
                Abandoned += r.Incidents.Sum(x => x.Abandoned);
                Breakdowns += r.Incidents.Sum(x => x.Breakdown);
                Arrivals += r.Units.Sum(x => x.Arrived);
            }
    }
}
