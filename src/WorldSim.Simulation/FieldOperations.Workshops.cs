using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    internal static IReadOnlyList<EquipmentComparison> LocalComparison(FieldForce a, FieldForce b, BattleCalculation basic)
    {
        var result = (basic.Equipment ?? []).Where(e => EquipmentRoster.UsesFleetRegister(e.Category) &&
            (e.OpposingCategory == null || EquipmentRoster.UsesFleetRegister(e.OpposingCategory.Value))).ToList();
        var left = (a.Report?.Lots ?? []).Where(l => l.Ready > 0 && l.Type != null).ToLookup(l => AircraftMix.Transport(l.Type) ? EquipmentType.TransportAircraft : l.Type!.Value);
        var right = (b.Report?.Lots ?? []).Where(l => l.Ready > 0 && l.Type != null).ToLookup(l => AircraftMix.Transport(l.Type) ? EquipmentType.TransportAircraft : l.Type!.Value);
        foreach (var type in left.Select(g => g.Key).Union(right.Select(g => g.Key)).Order())
        {
            var limit = type is EquipmentType.TransportAircraft or EquipmentType.ReconnaissanceAircraft ? 1 : 4;
            double Power(IEnumerable<FieldLot> lots) => lots.Sum(l => l.Ready * l.Power);
            var x = Power(left[type]);
            var y = Power(right[type]);
            result.Add(new(EquipmentRoster.CategoryOf(type)!.Value, x, y, limit * (x - y) / Math.Max(1, x + y),
                Type: type, UnitsA: left[type].Sum(l => l.Ready), UnitsB: right[type].Sum(l => l.Ready)));
        }
        return result;
    }

    internal FieldForce CloseField(FieldFront line, ConflictSide side, string battle)
    {
        var own = line.Side(side);
        var left = side == ConflictSide.A;
        var enemy = left ? line.Right : line.Left;
        if (own.Report is not { } report || own.Engaged == 0 || enemy.Engaged == 0 || line.Intensity <= 0 ||
            !line.Sectors.Any(s => s.Hours > 0)) return own;
        var control = left ? line.ControlA : line.ControlB;
        var isolation = Math.Max(Collapse(line, side), Unit(own.Isolation / 12d));
        var rescue = Unit(.34 * control + .36 * report.Recovery + .3 * own.Delivery) * (1 - isolation);
        var captor = enemy.Report?.Units.Where(x => x.Present > 0).MaxBy(x => x.Present)?.Country;
        var engaged = Unit(own.Engaged / (double)Math.Max(1, own.Committed));
        // Weigh sector fire by actual combat hours. Global intensity has already
        // shortened contact and does not need to be squared again.
        var contact = line.Sectors.Sum(s => (left ? s.EngagedA : s.EngagedB) * s.Hours *
            (.45 + .55 * s.Intensity)) / (12d * own.Engaged);
        var pressure = 1 + .35 * Unit(line.ConsecutiveContactDays / 28d) + .25 * line.Urban;
        var incidents = ImmutableArray.CreateBuilder<FieldIncident>();
        var groups = report.Lots.Where(l => l.Ready > 0 && l.Category != EquipmentCategory.Aircraft)
            .GroupBy(l => (l.Country, l.Role, l.Grade, l.Order)).ToArray();
        Span<double> wear = groups.Length <= 256 ? stackalloc double[groups.Length] : new double[groups.Length];
        Span<double> exposure = groups.Length <= 256 ? stackalloc double[groups.Length] : new double[groups.Length];
        Span<int> survivors = groups.Length <= 256 ? stackalloc int[groups.Length] : new int[groups.Length];
        Span<int> damage = groups.Length <= 256 ? stackalloc int[groups.Length] : new int[groups.Length];
        var channel = RandomEventCalendar.Hash(battle);
        uint Prefix(FieldLot lot) => RandomEventCalendar.Hash(FormattableString.Invariant($"{side}/{lot.Country}/{lot.Role}/{lot.Grade}/{lot.Order}"));
        int Roll(uint prefix, double x, string purpose) => (int)Math.Floor(x +
            RandomEventCalendar.Roll(scenario.EventSeed, line.On, channel, RandomEventCalendar.Append(prefix, purpose)));
        Span<uint> keys = groups.Length <= 256 ? stackalloc uint[groups.Length] : new uint[groups.Length];
        for (int i = 0; i < groups.Length; i++)
        {
            var g = groups[i];
            var lot = g.First();
            var active = g.Sum(l => l.Ready);
            keys[i] = Prefix(lot);
            var vulnerability = lot.Category switch
            {
                EquipmentCategory.Tanks => .0023 * (1 + (enemy.Report?.AntiTank ?? 0)),
                EquipmentCategory.ArmoredVehicles => .0025,
                EquipmentCategory.Artillery => .0011 * (1 + 1.6 * (enemy.Report?.CounterBattery ?? 0)) *
                    (lot.Type == EquipmentType.TowedArtillery ? 1.25 : .85),
                _ => .00075 * (1 + enemy.Air)
            };
            var rate = vulnerability * (1 + isolation + own.Fatigue) * (1.16 - .36 * lot.Power);
            var hits = damage[i] = Math.Min(active, Roll(keys[i], active * engaged * rate * contact * pressure, "battle"));
            wear[i] = survivors[i] = active - hits;
            exposure[i] = 1 + lot.Age / 20 + report.Exposure + (1 - report.Service) * 2;
        }
        NumericBatch.Scale(wear, engaged);
        NumericBatch.Scale(wear, .00058);
        NumericBatch.Product(wear, exposure, wear);
        NumericBatch.Scale(wear, line.Intensity);
        for (int i = 0; i < groups.Length; i++)
        {
            var lot = groups[i].First();
            var hits = damage[i];
            var failures = Math.Min(survivors[i], Roll(keys[i], wear[i], "wear"));
            if (hits + failures == 0) continue;
            var retreat = Unit(line.Sectors.Average(x => x.Momentum) * (left ? -1 : 1));
            var abandoned = Roll(keys[i], hits * Unit(isolation + retreat) * (1 - rescue) * .68, "left");
            var destroyed = Roll(keys[i], (hits - abandoned) * (.49 - .2 * rescue + .08 * enemy.Air), "lost");
            var repair = hits - abandoned - destroyed;
            var heavy = Roll(keys[i], repair * (.34 - .14 * rescue), "heavy");
            var medium = Roll(keys[i], (repair - heavy) * .5, "medium");
            var risk = destroyed * lot.Crew * (.52 - .17 * lot.Power - .08 * own.Experience);
            incidents.Add(new(lot.Country, lot.Role, lot.Grade, lot.Order, destroyed, abandoned,
                repair - heavy - medium + failures, medium, heavy, failures, risk,
                abandoned > 0 && lot.Type != null ? captor : null));
        }
        return own with { Report = report with { Incidents = incidents.ToImmutable() } };
    }

    internal static WorkshopLot Service(WorkshopLot shop, double supply, double skill, int output)
    {
        var work = shop.Progress + Math.Min(1 + 10 * skill, shop.Repairs * (.04 + .14 * skill)) * supply;
        var light = Math.Min(shop.Light, (int)work);
        work -= light;
        var medium = Math.Min(shop.Medium, (int)(work / 3));
        work -= 3 * medium;
        var heavy = Math.Min(shop.Heavy, (int)(work / 7));
        work -= 7 * heavy;
        var inspection = shop.InspectionProgress + shop.Inspection * supply * skill / 21;
        var accepted = Math.Min(shop.Inspection, (int)inspection);
        return shop with
        {
            Light = shop.Light - light,
            Medium = shop.Medium - medium,
            Heavy = shop.Heavy - heavy,
            Progress = light + medium + heavy == shop.Repairs ? 0 : work,
            Missing = Math.Max(0, shop.Missing - output),
            Inspection = shop.Inspection - accepted,
            InspectionProgress = shop.Inspection == accepted ? 0 : inspection - accepted,
            Captured = shop.Captured + accepted
        };
    }

    private static WorkshopLot Damage(WorkshopLot shop, FieldIncident loss) => shop with
    {
        Light = shop.Light + loss.Light,
        Medium = shop.Medium + loss.Medium,
        Heavy = shop.Heavy + loss.Heavy,
        Breakdowns = shop.Breakdowns + loss.Breakdown,
        Missing = shop.Missing + loss.Destroyed + loss.Abandoned,
        // Recover usable parts, never a complete replacement vehicle.
        Progress = shop.Progress + .16 * loss.Destroyed
    };

    internal static FieldInventory SettleLand(FieldInventory row, DateOnly date, FieldIncident[] losses,
        FieldIncident[] captures, double supply, double skill, double output)
    {
        var deficit = row.Destroyed + row.Abandoned - row.Replaced;
        var credit = row.ReplacementCredit + Math.Min(deficit, Math.Max(0, output));
        var built = Math.Min(deficit, (int)credit);
        var free = built;
        var shops = new Dictionary<(string, int), WorkshopLot>();
        var repaired = 0;
        var stripped = 0;
        var legacy = row.InRepair;
        foreach (var old in row.Workshops ?? [])
        {
            legacy -= old.Repairs;
            var donor = supply < .35 && old.Heavy > 0 && old.Light + old.Medium > 0 && old.Progress < 1 && skill > .2 ? 1 : 0;
            stripped += donor;
            var input = old with { Heavy = old.Heavy - donor, Missing = old.Missing + donor, Progress = old.Progress + donor * 2 };
            var next = Service(input, supply, skill, Math.Min(old.Missing, free));
            repaired += input.Repairs - next.Repairs;
            free -= input.Missing - next.Missing;
            shops[(old.Role, old.Grade)] = next;
        }
        var progress = row.RepairCredit + legacy * (.01 + .06 * supply) * (.25 + .75 * skill);
        repaired += Math.Min(legacy, (int)progress);
        foreach (var hit in losses)
        {
            var key = (hit.Role, hit.Grade);
            shops[key] = Damage(shops.GetValueOrDefault(key) ?? new(hit.Role, hit.Grade), hit);
        }
        foreach (var hit in captures)
        {
            var key = (hit.Role, hit.Grade);
            var old = shops.GetValueOrDefault(key) ?? new(hit.Role, hit.Grade);
            shops[key] = old with { Inspection = old.Inspection + hit.Abandoned };
        }
        return row with
        {
            On = date,
            Workshops = [.. shops.Values],
            Repaired = row.Repaired + repaired,
            Cannibalized = row.Cannibalized + stripped,
            InRepair = row.InRepair - stripped - repaired + losses.Sum(x => x.Damaged),
            RepairCredit = progress >= legacy ? 0 : progress - Math.Floor(progress),
            MajorRepairs = shops.Values.Sum(x => x.Heavy),
            Replaced = row.Replaced + built,
            ReplacementCredit = built == deficit ? 0 : credit - built,
            Destroyed = row.Destroyed + stripped + losses.Sum(x => x.Destroyed),
            Abandoned = row.Abandoned + losses.Sum(x => x.Abandoned),
            Salvaged = row.Salvaged + captures.Sum(x => x.Abandoned)
        };
    }
}
