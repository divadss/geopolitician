using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ArmamentFactory
{
    private static readonly Dictionary<EquipmentType, EquipmentOffer> Offers = EquipmentMarket.Offers.ToDictionary(o => o.Type);
    private static readonly EquipmentCategory[] Categories = Enum.GetValues<EquipmentCategory>();

    private static void Record(Work b, DateOnly on, EquipmentType type, int quantity, string supplier,
        string mode, string plant, int restored, int grade)
    {
        b.Receipts.Add(new(on, type, quantity, supplier, mode, plant, restored, grade));
        if (mode == "Import" || mode == "Cabinet" && b.Id != supplier) b.Imported += quantity;
    }

    private static double Use(Work seller, int index, double request)
    {
        var line = seller.Lines[index];
        var debit = Math.Clamp(request, 0, Math.Max(0, line.Capacity - line.Used));
        // Adding the remaining capacity back to a partial debit can round
        // one ULP past the ceiling. Keep the physical limit exact.
        seller.Lines[index] = line with { Used = Math.Min(line.Capacity, line.Used + debit) };
        seller.Value += debit;
        return debit;
    }

    private static void Hold(Work b, ProductionLot order)
    {
        // A cancelled shipment must remain visible in the global delivery balance.
        if (order.Held >= 11)
        {
            if (order.InTransit) b.WrittenOff += order.Quantity;
            return;
        }
        b.Held++;
        b.Orders.Add(order with { Held = order.Held + 1 });
    }

    private void Advance(Work b, ProductionLot lot, DateOnly on)
    {
        var producer = lot.Mode == "Import" ? lot.Supplier : b.Id;
        if (!books.TryGetValue(producer, out var factory) || b.Force.Governance?.CanAuthorize == false ||
            !lot.InTransit && b.Account.Budget <= 0 || lot.Supplier != b.Id && (b.Account.Restrictions.Any(x =>
                x.Seller == lot.Supplier && x.Buyer == b.Id) || !lot.InTransit && !b.Money.ContainsKey(lot.Supplier) ||
                state.Disputes.Any(w => w.Opposes(b.Id, lot.Supplier)) ||
                access.DefenceRestriction(BilateralDiplomacy.Key(b.Id, lot.Supplier)) != null))
        {
            Hold(b, lot);
            return;
        }
        if (lot.InTransit)
        {
            Receive(b, lot, on);
            return;
        }
        var offer = Offers[lot.Type];
        var family = ArmamentPlan.Family(lot.Type);
        var index = factory.Lines.FindIndex(l => l.Region == lot.Plant && l.Family == family);
        if (index < 0 || !CanBuild(scenario, factory.Force, factory.Lines[index], lot.Type))
        {
            Hold(b, lot);
            return;
        }
        var naval = family == "Naval" && producer == b.Id;
        var license = lot.Mode == "License";
        var limit = naval ? b.Yard : b.Money.GetValueOrDefault(producer);
        if (license) limit = Math.Min(limit / .85, b.Money[lot.Supplier] / .15);
        var paid = Use(factory, index, Math.Min(limit, Math.Min(lot.Price - lot.Paid, lot.Price / offer.ProductionMonths)));
        if (paid < 1e-10)
        {
            Hold(b, lot);
            return;
        }
        if (license) b.Money[lot.Supplier] -= .15 * paid;
        var work = paid * (license ? .85 : 1);
        if (naval) b.Yard -= work;
        else b.Money[producer] -= work;
        lot = lot with { Paid = lot.Paid + paid, Stages = lot.Stages + 1, Held = 0 };
        if (lot.Stages < offer.ProductionMonths || lot.Paid + 1e-8 < lot.Price)
        {
            b.Orders.Add(lot);
            return;
        }
        factory.Built += lot.Quantity;
        if (producer == b.Id) Receive(b, lot, on);
        else
        {
            factory.Exported += lot.Quantity;
            b.Orders.Add(lot with { InTransit = true });
        }
    }

    private void Plan(Work b, DateOnly on)
    {
        var f = b.Force;
        if (f.Composition == null || f.ActivePersonnel is not > 0 || f.Governance?.CanAuthorize == false ||
            b.Account.Budget <= 0 || governments[b.Id].Institutions is { HasState: false } or { UsesMoney: false }) return;
        var baseStock = EquipmentRoster.DetailedAt(scenario.Security!, b.Id, on);
        var engaged = b.AtWar;
        var growth = Math.Clamp(.015 + b.Account.Review.CabinetPreference * .0009 +
            (engaged ? .13 : 0) + .002 * (on.Year - scenario.Start.Year), .01, .28);
        foreach (var category in Categories.OrderByDescending(c => Deficit(f, c)))
        {
            if (b.Orders.Any(o => EquipmentRoster.CategoryOf(o.Type) == category)) continue;
            var options = baseStock.Where(e => e.Category == category).SelectMany(EquipmentRoster.AircraftGroups)
                .Where(g => g.Count > 0 && Offers.ContainsKey(g.Type)).ToArray();
            var starting = options.Sum(g => g.Count);
            var losses = Deficit(f, category);
            var additions = b.Changes.Values.Where(x => EquipmentRoster.CategoryOf(x.Type) == category)
                .Sum(x => x.Added - x.Retired);
            var navy = EquipmentRoster.UsesFleetRegister(category);
            var expansion = (int)Math.Floor(starting * growth);
            if (category is EquipmentCategory.AircraftCarriers or EquipmentCategory.Submarines)
                expansion = Math.Min(expansion, 1);
            var needed = losses + expansion - additions;
            if (needed <= 0) continue;
            var type = LossType(f, category, b.Changes) ?? options.MaxBy(g => g.Count)?.Type;
            if (type == null || !Offers.TryGetValue(type.Value, out var offer)) continue;
            var staff = f.Composition.Services.FirstOrDefault(x => x.Plan.Branch == offer.Branch)?.Plan.Personnel ?? 0;
            if (staff < offer.CrewPerUnit || offer.Branch != MilitaryBranch.Land &&
                !f.Composition.Presence.Any(x => x.Branch == offer.Branch && x.Personnel > 0)) continue;
            var crewRoom = Math.Max(0, (int)(staff * .08 / offer.CrewPerUnit) - additions);
            needed = Math.Min(needed, Math.Max(losses, crewRoom));
            if (needed <= 0) continue;
            var family = ArmamentPlan.Family(type.Value);
            var candidates = new List<(Work Seller, AssemblyLine Line, double Rate, int Grade, double Score)>();
            foreach (var (source, money) in b.Money)
            {
                if (!books.TryGetValue(source, out var plant)) continue;
                var spend = navy && source == b.Id ? b.Yard : money;
                if (spend <= 0) continue;
                var line = plant.Lines.Where(l => l.Family == family && CanBuild(scenario, plant.Force, l, type.Value))
                    .MaxBy(l => l.Capacity - l.Used);
                if (line == null) continue;
                var rate = Math.Min(spend, line.Capacity - line.Used);
                var grade = Math.Clamp(EquipmentMarket.Grade(scenario, world, plant.Force, offer), 1, 100);
                if (rate * 60 < offer.UnitPrice(grade)) continue;
                var score = Math.Min(rate * offer.ProductionMonths / offer.UnitPrice(grade), needed) *
                    (1 + grade / 120d) * (source == b.Id ? 1.65 : 1);
                candidates.Add((plant, line, rate, grade, score));
            }
            if (candidates.Count == 0) continue;
            var best = candidates.MaxBy(c => c.Score);
            var partner = b.Account.Program;
            var builder = best;
            var mode = best.Seller == b ? "Domestic" : "Import";
            if (partner != null && candidates.FirstOrDefault(c => c.Seller == b) is { Seller: not null } local &&
                candidates.FirstOrDefault(c => c.Seller != b && (c.Seller.Id == partner.First || c.Seller.Id == partner.Second)
                    && c.Grade > local.Grade) is { Seller: not null } partnerLine)
            {
                builder = local;
                best = partnerLine;
                mode = "License";
            }
            var price = offer.UnitPrice(best.Grade) * Math.Clamp(builder.Seller.Account.CostIndex, .75, 2);
            var batch = Math.Max(1, (int)Math.Floor(.68 * builder.Rate * offer.ProductionMonths / price));
            var units = Math.Min(needed, batch);
            Advance(b, new(type.Value, units, best.Grade, best.Seller.Id, mode, builder.Line.Region, price * units, 0, 0), on);
        }
    }

    private static int Missing(FieldInventory? row) => row == null ? 0 : Math.Max(0, row.Destroyed + row.Abandoned - row.Replaced);

    private static int Deficit(DefenseState force, EquipmentCategory category) => category == EquipmentCategory.Aircraft
        ? (force.AircraftLosses ?? []).Sum(x => x.Count)
        : Missing(force.FieldInventory?.FirstOrDefault(r => r.Category == category)) +
            (force.EquipmentPurchases ?? []).Where(x => x.FieldLoss?.Category == category).Sum(x => Missing(x.FieldLoss));

    private static EquipmentType? LossType(DefenseState f, EquipmentCategory category,
        Dictionary<(EquipmentType Type, int Grade), EquipmentChange> changes)
    {
        if (category == EquipmentCategory.Aircraft)
            return (f.AircraftLosses ?? []).GroupBy(x => x.Type)
                .Where(g => Offers.ContainsKey(g.Key) && g.Sum(x => x.Count) > changes.Values.Where(c => c.Type == g.Key).Sum(c => c.Added))
                .MaxBy(g => g.Sum(x => x.Count))?.Key;
        var order = f.EquipmentPurchases?.FirstOrDefault(p => p.FieldLoss?.Category == category && Missing(p.FieldLoss) > 0);
        if (order != null) return order.Type;
        var workshop = f.FieldInventory?.FirstOrDefault(r => r.Category == category)?.Workshops?.MaxBy(x => x.Missing);
        return workshop?.Missing > 0 && Enum.TryParse<EquipmentType>(workshop.Role, out var type) && Offers.ContainsKey(type) ? type : null;
    }

    internal static FieldInventory Restore(FieldInventory row, int count, EquipmentType type)
    {
        var issued = Math.Clamp(count, 0, Missing(row));
        var left = issued;
        var shops = row.Workshops;
        if (shops != null)
        {
            var next = shops.Value.ToBuilder();
            var untyped = Math.Max(0, Missing(row) - next.Sum(x => x.Missing));
            for (int i = 0; i < next.Count && left > 0; i++)
            {
                if (next[i].Role != type.ToString()) continue;
                var used = Math.Min(left, next[i].Missing);
                next[i] = next[i] with { Missing = next[i].Missing - used };
                left -= used;
            }
            issued -= Math.Max(0, left - untyped);
            shops = next.ToImmutable();
        }
        return row with { Replaced = row.Replaced + issued, Workshops = shops };
    }

    private static void Receive(Work b, ProductionLot lot, DateOnly on)
    {
        var f = b.Force;
        var category = EquipmentRoster.CategoryOf(lot.Type)!.Value;
        var free = lot.Quantity;
        if (f.EquipmentPurchases is { } orders)
        {
            for (int i = 0; i < orders.Length && free > 0; ++i)
            {
                var order = orders[i];
                if (order.Type != lot.Type || order.FieldLoss is not { } loss || Missing(loss) == 0) continue;
                var next = Restore(loss, free, lot.Type);
                free -= next.Replaced - loss.Replaced;
                orders = orders.SetItem(i, order with { FieldLoss = next });
            }
            f = f with { EquipmentPurchases = orders };
        }
        if (free > 0 && f.FieldInventory is { } stock && stock.FirstOrDefault(r => r.Category == category) is { } row)
        {
            var next = Restore(row, free, lot.Type);
            free -= next.Replaced - row.Replaced;
            f = f with { FieldInventory = stock.Replace(row, next) };
        }
        b.Force = f;
        if (free > 0) Adjust(b, lot.Type, free, lot.Grade, 0);
        Record(b, on, lot.Type, lot.Quantity, lot.Supplier, lot.Mode, lot.Plant, lot.Quantity - free, lot.Grade);
    }

    private static void Adjust(Work b, EquipmentType type, int added, int grade, int retired)
    {
        var key = (type, grade);
        var prior = b.Changes.GetValueOrDefault(key) ?? new(type, 0, grade, 0);
        b.Changes[key] = prior with { Added = prior.Added + added, Retired = prior.Retired + retired };
        b.Retired += retired;
        var change = added - retired;
        if (change == 0 || b.Force.Composition is not { } c) return;
        var category = EquipmentRoster.CategoryOf(type);
        var branch = Offers[type].Branch;
        if (branch == MilitaryBranch.Land || c.Services.FirstOrDefault(s => s.Plan.Branch == branch) is not { } service) return;
        var plan = service.Plan;
        var next = category switch
        {
            EquipmentCategory.Aircraft => plan with { Aircraft = Math.Max(0, (plan.Aircraft ?? 0) + change) },
            EquipmentCategory.Submarines => plan with { Submarines = Math.Max(0, (plan.Submarines ?? 0) + change) },
            _ => plan with { SurfaceFleet = Math.Max(0, (plan.SurfaceFleet ?? 0) + change) }
        };
        b.Force = b.Force with { Composition = c with { Services = c.Services.Replace(service, service with { Plan = next }) } };
    }

    private void Retire(Work b, DateOnly on)
    {
        if (on.Month != 1 || b.Force.Composition == null) return;
        var years = on.Year - scenario.Start.Year;
        var stock = EquipmentRoster.DetailedAt(scenario.Security!, b.Id, on, b.Force);
        foreach (var group in EquipmentRoster.DetailedAt(scenario.Security!, b.Id, on).SelectMany(EquipmentRoster.AircraftGroups)
            .Where(x => Offers.ContainsKey(x.Type)).GroupBy(x => x.Type))
        {
            var count = group.Sum(g => g.Count);
            var grade = group.Min(g => g.TechPower);
            var life = Offers[group.Key].Branch == MilitaryBranch.Navy ? 45 : 35;
            var due = (int)(count * Math.Clamp((years - grade / 25) / (life * 1.5), 0, 1));
            var previous = b.Changes.Values.Where(x => x.Type == group.Key).Sum(x => x.Retired);
            if (due <= previous) continue;
            var available = stock.SelectMany(EquipmentRoster.AircraftGroups).Where(g => g.Type == group.Key).Sum(EquipmentRoster.Serviceable);
            var number = Math.Min(due - previous, Math.Min((int)Math.Ceiling(count * .025), available / 3));
            if (number > 0) Adjust(b, group.Key, 0, 0, number);
        }
    }
}
