using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    internal static FieldInventory Settle(FieldInventory row, DateOnly on, int ready, double exposure,
        double isolation, double supply, double industry, double? output = null)
    {
        if (EquipmentRoster.UsesFleetRegister(row.Category))
            return SettleFleet(row, on, ready, exposure, supply, industry, replace: true);
        var credit = row.LossCredit + Math.Max(0, exposure);
        var lost = (int)Math.Min(ready, credit);
        // Accumulate small losses before rounding. Repair work cannot be banked before damage.
        var disabled = row.InRepair + row.Repaired;
        var writeOff = row.Destroyed + row.Abandoned;
        var permanent = Math.Clamp((int)Math.Floor((disabled + writeOff + lost) * .38) - writeOff, 0, lost);
        var abandoned = Math.Clamp((int)Math.Round(permanent * isolation * .6), 0, permanent);
        var repairCredit = row.RepairCredit + row.InRepair * (.01 + .06 * supply) * (.25 + .75 * industry);
        var fixedCount = Math.Min(row.InRepair, (int)repairCredit);
        var deficit = Math.Max(0, writeOff - row.Replaced);
        var production = row.ReplacementCredit + Math.Min(deficit, output ?? (ready + deficit) * .00045 * industry);
        var deliveries = Math.Min(deficit, (int)production);
        return new FieldInventory(row.Category, on, row.Destroyed + permanent - abandoned,
            row.InRepair + lost - permanent - fixedCount, row.Repaired + fixedCount,
            row.Abandoned + abandoned, row.Replaced + deliveries, credit - Math.Floor(credit),
            fixedCount == row.InRepair ? 0 : repairCredit - fixedCount,
            deliveries == deficit ? 0 : production - deliveries)
        { Salvaged = row.Salvaged };
    }

    // One ordinary and one heavy work stream per category. Separate progress prevents
    // extra casualties from accelerating the first return. See naval-history.md.
    private static FieldInventory SettleFleet(FieldInventory row, DateOnly on, int ready, double exposure,
        double supply, double industry, bool replace)
    {
        var (routineDays, majorDays, buildDays) = row.Category switch
        {
            EquipmentCategory.AircraftCarriers => (202, 540, 2190),
            EquipmentCategory.Submarines => (90, 1530, 1095),
            _ => (30, 350, 730)
        };
        var work = Unit(supply) * (.15 + .85 * Unit(industry));
        static (int Finished, double Credit) Advance(int waiting, double credit, double progress)
        {
            if (waiting <= 0) return default;
            var total = credit + progress;
            if (total < 1 - 1e-9) return (0, total);
            return (1, waiting == 1 ? 0 : Math.Max(0, total - 1));
        }
        var (routine, routineCredit) = Advance(row.InRepair - row.MajorRepairs, row.RepairCredit, work / routineDays);
        var (major, majorCredit) = Advance(row.MajorRepairs, row.MajorRepairCredit, work / majorDays);
        var (built, buildCredit) = Advance(replace ? row.Destroyed - row.Replaced : 0,
            row.ReplacementCredit, Unit(industry) / buildDays);

        // Only new field exposure can cause additional losses. Raids and naval
        // engagements already attributed their own sinkings and casualties.
        var credit = row.LossCredit + Math.Max(0, exposure);
        var hits = (int)Math.Min(ready, credit);
        var prior = row.Destroyed + row.Repaired + row.InRepair;
        var sunk = (int)((prior + hits) * .4) - (int)(prior * .4);
        return row with
        {
            On = on,
            Destroyed = row.Destroyed + sunk,
            LossCredit = credit - Math.Floor(credit),
            InRepair = row.InRepair - routine - major + hits - sunk,
            Repaired = row.Repaired + routine + major,
            MajorRepairs = row.MajorRepairs - major,
            RepairCredit = routineCredit,
            MajorRepairCredit = majorCredit,
            Replaced = row.Replaced + built,
            ReplacementCredit = buildCredit
        };
    }

    internal SecurityState Inventory(SecurityState security, DateOnly date)
    {
        var fought = security.BattleUpdates.Where(u => u.Calculation != null && u.Line is { Unopposed: false })
            .SelectMany(u => (u.Participation ?? []).Where(p => p.ActorName == null)
                .Select(p => (Member: p, Line: u.Line!, u.Participation))).ToLookup(x => x.Member.CountryId);
        if (fought.Count == 0 && !security.Defense.Any(f => f.FieldInventory.HasValue || f.SupportWork.HasValue || f.EquipmentPurchases?.Any(p => p.FieldLoss?.InRepair > 0) == true)) return security;
        var updated = security.Defense.ToBuilder();
        Dictionary<string, double>? priorities = null;
        foreach (var war in security.Disputes)
        {
            if (war.Initiator is not { } sponsor || war.WarSince == null || war.PeaceOn != null ||
                WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, sponsor, true)?.Limits?.Directive is not { } policy) continue;
            var weight = policy.Spending switch { "repair" => 1.15, "transport" or "civil" => .9, _ => 1 };
            if (weight != 1)
            {
                priorities ??= [];
                priorities[sponsor] = Math.Min(priorities.GetValueOrDefault(sponsor, weight), weight);
            }
        }
        var incidents = security.BattleUpdates.Where(u => u.Calculation != null && u.Line is { Unopposed: false })
            .SelectMany(u => (u.Line!.Left.Report?.Incidents ?? []).Concat(u.Line.Right.Report?.Incidents ?? [])).ToArray();
        static EquipmentCategory? Category(FieldIncident i) => Enum.TryParse<EquipmentType>(i.Role, out var type)
            ? EquipmentRoster.CategoryOf(type) : null;
        foreach (var (index, force) in security.Defense.Index())
        {
            var country = force.CountryId;
            var engagements = fought[country].ToArray();
            var incidentsHere = incidents.Where(i => i.Country == country).ToArray();
            var captures = incidents.Where(i => i.Captor == country).ToArray();
            if (engagements.Length == 0 && captures.Length == 0 && force.SupportWork == null && force.EquipmentPurchases?.Any(p => p.FieldLoss?.InRepair > 0) != true &&
                force.FieldInventory?.Any(r =>
                r.Workshops?.Any(w => w.Inspection > 0) == true || r.InRepair > 0 || r.Destroyed + r.Abandoned > r.Replaced) != true) continue;
            var old = force.FieldInventory ?? [];
            // A mission order is not evidence that the unit fought. Credit
            // only those deployed in sectors with recorded hours of contact.
            var experience = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var engagement in engagements)
            {
                var line = engagement.Line;
                if (!line.FoughtOn(date)) continue;
                foreach (var unit in line.Side(engagement.Member.Side).Report?.Units ?? [])
                {
                    if (unit.Country != country || unit.Position is not { } position || unit.Present <= 0) continue;
                    var active = position.InContact(line.Sectors);
                    if (active == 0) continue;
                    experience[unit.Formation] = Math.Max(experience.GetValueOrDefault(unit.Formation),
                        line.Intensity * active / unit.Present);
                }
            }
            var revised = force;
            if (experience.Count > 0 && force.Composition?.Formations is { } stationed)
            {
                var trained = stationed.Select(g => g.Movement == null && g.Mission?.Lift is not { Arrived: false } &&
                    experience.TryGetValue(g.Id, out var intensity)
                    ? g with
                    {
                        Experience = Unit(g.Experience + .002 * intensity),
                        JointDays = Math.Min(365, g.JointDays + 1),
                        CrewPractice = Unit(g.CrewPractice + .003 * intensity * (force.Sustainment?.PartsCoverage ?? 1)),
                        StaffPractice = Unit(g.StaffPractice + .002 * intensity * (force.Sustainment?.Officers ?? 1))
                    } : g).ToImmutableArray();
                revised = force with { Composition = force.Composition with { Formations = trained } };
            }
            var purchases = force.EquipmentPurchases?.ToBuilder();
            var ledger = ImmutableArray.CreateBuilder<FieldInventory>();
            var equipment = EquipmentRoster.DetailedAt(scenario.Security!, country, date, force);
            var supply = engagements.Length == 0 ? 1 :
                engagements.Average(x => x.Line.Side(x.Member.Side).Delivery * x.Line.Side(x.Member.Side).Parts);
            supply = Math.Min(supply, force.Sustainment?.PartsCoverage ?? 1);
            if (!force.Depots.IsDefaultOrEmpty) supply *= .7 + .3 * force.Depots.Average(d => d.Mechanics);
            var industry = force.Industry is { Budget: > 0 } plants
                ? Unit((plants.Domestic + plants.Imports) / plants.Budget) * (force.Stores?.Availability ?? 1) : 0;
            var workshop = engagements.Select(x => x.Line.Side(x.Member.Side).Report?.Workshop ?? 1)
                .DefaultIfEmpty(1).Average() * (.35 + .65 * industry) * (force.Sustainment?.Capacity?.Specialists ?? 1);
            workshop *= priorities?.GetValueOrDefault(country, 1) ?? 1;
            var transport = (force.SupportWork ?? []).ToDictionary(x => x.Role,
                x => Service(x, supply, workshop, date.Day == 1 ? (int)Math.Ceiling(x.Missing * industry * .1) : 0));
            foreach (var hit in incidentsHere.Where(i => Category(i) == null))
                transport[hit.Role] = Damage(transport.GetValueOrDefault(hit.Role) ?? new(hit.Role, 0), hit);
            if (transport.Count > 0) revised = revised with { SupportWork = [.. transport.Values] };
            // All hull programmes compete for the same orders in millions of USD.
            static int YardDemand(FieldInventory row, bool replace)
            {
                if (!EquipmentRoster.UsesFleetRegister(row.Category)) return 0;
                var (build, repair) = row.Category switch
                {
                    EquipmentCategory.AircraftCarriers => (80, 18),
                    EquipmentCategory.Submarines => (18, 4),
                    _ => (10, 2)
                };
                return (replace && row.Destroyed > row.Replaced ? build : 0) +
                    (row.InRepair > row.MajorRepairs ? repair : 0) + (row.MajorRepairs > 0 ? 2 * repair : 0);
            }
            var yardDemand = old.Sum(r => YardDemand(r, force.Armaments == null)) +
                (force.EquipmentPurchases ?? []).Sum(p => p.FieldLoss is { } loss ? YardDemand(loss, false) : 0);
            var yardShare = industry * Unit((force.Navy?.YardOrdersUsd ?? 0) / Math.Max(1, yardDemand));
            foreach (var category in new[] { EquipmentCategory.Tanks, EquipmentCategory.ArmoredVehicles, EquipmentCategory.Artillery,
                EquipmentCategory.SurfaceShips, EquipmentCategory.Submarines, EquipmentCategory.AircraftCarriers })
            {
                if (!EquipmentRoster.UsesFleetRegister(category))
                {
                    if (purchases != null)
                        for (int i = 0; i < purchases.Count; i++)
                        {
                            var order = purchases[i];
                            if (EquipmentRoster.CategoryOf(order.Type) != category) continue;
                            var hits = incidentsHere.Where(x => x.Order == order.Id).ToArray();
                            if (hits.Length == 0 && order.FieldLoss == null) continue;
                            var before = order.FieldLoss ?? new(category, date, 0, 0, 0, 0, 0, 0, 0, 0);
                            purchases[i] = order with { FieldLoss = SettleLand(before, date, hits, [], supply, workshop, 0) };
                        }
                    var loss = incidentsHere.Where(x => x.Order == null && Category(x) == category).ToArray();
                    var taken = captures.Where(x => Category(x) == category).ToArray();
                    var prior = old.FirstOrDefault(r => r.Category == category);
                    if (prior == null && loss.Length + taken.Length == 0) continue;
                    prior ??= new(category, date, 0, 0, 0, 0, 0, 0, 0, 0);
                    var output = category switch
                    {
                        EquipmentCategory.Tanks => force.Sustainment?.TankOutput,
                        EquipmentCategory.ArmoredVehicles => force.Sustainment?.ArmourOutput,
                        _ => force.Sustainment?.GunOutput
                    };
                    var stock = equipment.Where(e => e.Category == category).Sum(e => e.Count ?? 0);
                    ledger.Add(SettleLand(prior, date, loss, taken, supply, workshop,
                        force.Armaments != null ? 0 : output ?? (stock + prior.Destroyed + prior.Abandoned - prior.Replaced) * .00045 * industry));
                    continue;
                }
                var special = category is EquipmentCategory.Submarines or EquipmentCategory.AircraftCarriers;
                if (special && !old.Any(row => row.Category == category) &&
                    purchases?.Any(p => p.FieldLoss?.Category == category) != true) continue;
                var ready = equipment.Where(e => e.Category == category).Sum(e => e.Groups?.Sum(g => g.ReadyCount ?? g.Count) ?? 0);
                double exposure = 0, purchaseRisk = 0;
                foreach (var (member, line, _) in engagements)
                {
                    if (special) break;
                    var side = line.Side(member.Side);
                    if (side.Engaged == 0 || side.Ships == 0) continue;
                    var deployed = Math.Min(side.Ships, Math.Floor(ready * member.AllocatedShare));
                    const double rate = .0004;
                    var vulnerability = Math.Max(Unit(side.Isolation / 15d), Collapse(line, member.Side));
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
                        var risk = Math.Min(count, crew) * purchaseRisk;
                        purchases[i] = order with { FieldLoss = SettleFleet(before, date, count, risk, supply, yardShare, replace: false) };
                    }
                var item = old.FirstOrDefault(x => x.Category == category);
                if (item == null && exposure <= 0) continue;
                item ??= new(category, date, 0, 0, 0, 0, 0, 0, 0, 0);
                ledger.Add(SettleFleet(item, date, ready, exposure, supply, yardShare, replace: force.Armaments == null));
            }
            if (purchases != null) revised = revised with { EquipmentPurchases = purchases.ToImmutable() };
            updated[index] = ledger.Count == 0 ? revised : revised with { FieldInventory = ledger.ToImmutable() };
        }
        return security with { Defense = updated.ToImmutable() };
    }
}
