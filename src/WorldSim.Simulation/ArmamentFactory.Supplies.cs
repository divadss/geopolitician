using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ArmamentFactory
{
    private void Drones(Work b, DateOnly on)
    {
        var force = b.Force;
        var old = force.Armaments ?? new(on, [], [], [], [], [], 0, 0, 0, 0);
        var estimate = scenario.Security!.EquipmentEstimates?.GetValueOrDefault(b.Id);
        var air = AirCapabilities.For(force, on, b.Technology.Air / 100d);
        var ceiling = (int)Math.Floor(Math.Min(800, (8 + (estimate?.Aircraft ?? 0) * .24) * (air.Armed + air.Loitering)));
        var need = Math.Max(0, ceiling - old.Drones);
        var funds = b.Money[b.Id] * .12;
        var work = old.DroneWork;
        if (force.Governance?.CanAuthorize != false && need > 0)
            for (int i = 0; i < b.Lines.Count && funds > 0; i++)
            {
                if (b.Lines[i].Family != "Systems") continue;
                var spent = Use(b, i, Math.Min(funds, Math.Max(0, need * .09 - work)));
                work += spent;
                funds -= spent;
                b.Money[b.Id] -= spent;
            }
        b.Drones = Math.Min(need, (int)Math.Floor((work + 1e-9) / .09));
        b.Force = force with
        {
            Armaments = old with
            {
                DroneWork = Math.Max(0, work - b.Drones * .09),
                Drones = old.Drones + b.Drones
            }
        };
    }

    private static string Family(MissileKind kind) => kind switch
    {
        MissileKind.AntiTank or MissileKind.Ballistic => "LandMissiles",
        MissileKind.AntiShip or MissileKind.Cruise => "NavalMissiles",
        _ => "AirMissiles"
    };

    // Abstract costs in millions of opening dollars. The same invoices compete
    // with vehicles and aircraft. They are never charged again on delivery.
    private static double Price(MissileKind kind) => kind switch
    {
        MissileKind.AirDefense => .23,
        MissileKind.AirToAir => .25,
        MissileKind.AirToGround => .14,
        MissileKind.AntiShip => .62,
        MissileKind.Cruise => .86,
        MissileKind.Ballistic => 1.05,
        MissileKind.AntiTank => .06,
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static bool Specialist(Work producer, MissileKind kind, bool licensed = false) =>
        Specialist(producer.Force, producer.Technology, kind, producer.Programmes, licensed);

    internal static bool Specialist(DefenseState force, EquipmentTechnology t, MissileKind kind,
        OpeningMissiles? programmes, bool licensed = false)
    {
        // Generic engineering capacity alone is not a production programme.
        // Foreign designs may be built under licence during modernisation.
        if (!licensed && kind == MissileKind.Cruise && programmes?.CruiseIndustry != true &&
            (force.Refits?.Navy ?? 0) < 5) return false;
        if (!licensed && kind == MissileKind.Ballistic && programmes?.BallisticIndustry != true &&
            (force.Refits?.Land ?? 0) < 6) return false;
        var ability = kind switch
        {
            MissileKind.AntiShip or MissileKind.Cruise => t.NavalIndustry + .012 * (force.Refits?.Navy ?? 0),
            MissileKind.Ballistic or MissileKind.AntiTank => t.LandIndustry + .012 * (force.Refits?.Land ?? 0),
            _ => t.AirIndustry + .012 * (force.Refits?.Air ?? 0)
        };
        var threshold = kind switch
        {
            MissileKind.Cruise => .75,
            MissileKind.AntiShip => .43,
            MissileKind.Ballistic => .42,
            MissileKind.AirToAir => .46,
            MissileKind.AntiTank => .29,
            _ => .33
        };
        return ability >= threshold * (licensed ? .65 : 1);
    }

    private bool Closed(Work buyer, string supplier) => supplier != buyer.Id &&
        (buyer.Account.Restrictions.Any(r => r.Seller == supplier && r.Buyer == buyer.Id) ||
         state.Disputes.Any(w => w.Opposes(buyer.Id, supplier)) ||
         access.DefenceRestriction(BilateralDiplomacy.Key(buyer.Id, supplier)) != null);

    private static double Funds(Work buyer, string source) =>
        Math.Max(0, Math.Min(buyer.Money.GetValueOrDefault(source), buyer.MissileFunds.GetValueOrDefault(source)));

    private static int LineFor(Work plant, string family, string? site)
    {
        var best = -1;
        var free = 0d;
        for (int i = 0; i < plant.Lines.Count; i++)
        {
            var line = plant.Lines[i];
            if (line.Family != family || site != null && line.Region != site || line.Capacity - line.Used <= free) continue;
            best = i;
            free = line.Capacity - line.Used;
        }
        return best;
    }

    private MissileContract? Select(Work buyer, MissileKind kind, int demand)
    {
        var family = Family(kind);
        var best = 0d;
        MissileContract? result = null;
        foreach (var source in buyer.Money.Keys)
        {
            if (Funds(buyer, source) <= 0 || !books.TryGetValue(source, out var seller) || Closed(buyer, source) ||
                seller.Force.Governance?.CanAuthorize == false || !Specialist(seller, kind)) continue;
            var grade = MissileLogistics.Grade(seller.Technology, seller.Force, kind);
            var partner = buyer.Account.Program;
            var license = source != buyer.Id && partner != null && (source == partner.First || source == partner.Second) &&
                Specialist(buyer, kind, true) && Funds(buyer, buyer.Id) > 0 &&
                grade > MissileLogistics.Grade(buyer.Technology, buyer.Force, kind);
            var builder = license ? buyer : seller;
            var index = LineFor(builder, family, null);
            if (index < 0) continue;
            var line = builder.Lines[index];
            var price = Price(kind) * (.52 + .006 * grade) * builder.Account.CostIndex;
            var available = Math.Min(line.Capacity - line.Used, Funds(buyer, builder.Id));
            if (license) available = Math.Min(available, Funds(buyer, source) / .15);
            var score = Math.Min(demand, available / price) * (grade + 70) * (builder == buyer ? 1.6 : 1);
            if (score <= best) continue;
            best = score;
            var batch = Math.Min(demand, Math.Max(1, (int)Math.Ceiling(3 * available / price)));
            result = new(source, line.Region, license ? "License" : source == buyer.Id ? "Domestic" : "Import",
                grade, batch, price);
        }
        return result;
    }

    private void Missiles(Work b, DateOnly on)
    {
        if (b.Force.Conventional is not { } book || book.On >= on) return;
        var estimate = scenario.Security!.EquipmentEstimates?.GetValueOrDefault(b.Id);
        var needs = MissileLogistics.Needs(b.Force, estimate, on);
        var coverage = 1 + .01 * Math.Min(20, on.Year - scenario.Start.Year) +
            (b.AtWar ? .34 + .4 * (b.Force.Sustainment?.Conversion ?? 0) : 0);
        var canOrder = b.Force.Governance?.CanAuthorize != false && b.Account.Budget > 0 &&
            governments[b.Id].Institutions is not ({ HasState: false } or { UsesMoney: false });
        // Handle the deepest shortage first. Rotate all remaining classes so
        // lower priorities still receive work when the budget is tight.
        var urgent = -1;
        var lowest = .55;
        for (int j = 0; j < b.Magazines.Length; j++)
        {
            var bin = b.Magazines[j];
            var target = needs.For(bin.Kind) * coverage;
            if (target < 1 || bin.Incoming != null || bin.Quantity / target >= lowest) continue;
            lowest = bin.Quantity / target;
            urgent = j;
        }
        var first = (on.Year * 12 + on.Month) % b.Magazines.Length;
        for (int k = 0; k < b.Magazines.Length; ++k)
        {
            var i = (first + k) % b.Magazines.Length;
            if (urgent >= 0) i = k == 0 ? urgent : i == urgent ? first : i;
            var stock = MissileLogistics.Age(b.Magazines[i], book.Since, on);
            if (stock.Incoming is { } pending && pending.Sent < on)
            {
                if (!Closed(b, pending.Supplier))
                {
                    stock = MissileLogistics.Receive(stock, pending.Quantity, pending.Sent.Year, pending.Grade) with
                    { Imported = stock.Imported + pending.Quantity, Incoming = null };
                }
                else if (pending.Sent.AddMonths(6) <= on)
                    stock = stock with { LostInTransit = stock.LostInTransit + pending.Quantity, Incoming = null };
            }
            var need = (int)(needs.For(stock.Kind) * coverage) - stock.Quantity;
            var order = stock.Order;
            if (canOrder && stock.Incoming == null && order == null && need > 0)
                order = Select(b, stock.Kind, need);
            b.Magazines[i] = stock;
            if (order == null || stock.Incoming != null) continue;
            if (i == urgent && order.Held > 0 && Funds(b, order.Supplier) <= 0)
                order = Select(b, stock.Kind, need) ?? order;
            if (!canOrder || !Produce(b, i, order, on))
                b.Magazines[i] = stock with { Order = order.Held >= 5 ? null : order with { Held = order.Held + 1 } };
        }
    }

    private bool Produce(Work b, int i, MissileContract order, DateOnly on)
    {
        var stock = b.Magazines[i];
        var license = order.Mode == "License";
        var foreign = order.Mode == "Import";
        if (!books.TryGetValue(foreign ? order.Supplier : b.Id, out var plant) ||
            plant.Force.Governance?.CanAuthorize == false || !Specialist(plant, stock.Kind, license) ||
            Closed(b, order.Supplier)) return false;
        int line = LineFor(plant, Family(stock.Kind), order.Plant);
        if (line < 0) return false;
        var budget = Funds(b, plant.Id);
        if (license) budget = Math.Min(budget / .85, Funds(b, order.Supplier) / .15);
        var spent = Use(plant, line, Math.Min(budget, order.UnitPrice * order.Remaining - order.Credit));
        if (spent <= 0) return false;
        void Debit(string supplier, double amount)
        {
            b.Money[supplier] -= amount;
            b.MissileFunds[supplier] -= amount;
        }
        if (license) Debit(order.Supplier, spent * .15);
        Debit(plant.Id, spent * (license ? .85 : 1));
        var paid = order.Credit + spent;
        var qty = Math.Min(order.Remaining, (int)Math.Floor((paid + 1e-9) / order.UnitPrice));
        stock = stock with
        {
            Order = qty == order.Remaining ? null : order with
            {
                Remaining = order.Remaining - qty,
                Held = 0,
                Credit = Math.Max(0, paid - qty * order.UnitPrice)
            }
        };
        if (qty > 0)
        {
            plant.Missiles += qty;
            if (foreign)
            {
                var export = plant.Magazines[i];
                plant.Magazines[i] = export with { Made = export.Made + qty, Exported = export.Exported + qty };
                stock = stock with { Incoming = new(order.Supplier, qty, order.Grade, on) };
            }
            else stock = MissileLogistics.Receive(stock, qty, on.Year, order.Grade) with
            { Made = stock.Made + qty, Licensed = stock.Licensed + (license ? qty : 0) };
        }
        b.Magazines[i] = stock;
        return true;
    }

    private static DefenseState CloseMissiles(Work b, DateOnly on)
    {
        var f = b.Force;
        if (f.Conventional is not { } book) return f;
        return f with
        {
            Conventional = book with { On = on, Stocks = [.. b.Magazines] },
            Strikes = f.Strikes is { } s ? s with { Missiles = b.Magazines[(int)MissileKind.Cruise].Quantity } : null,
            AirCampaign = f.AirCampaign is { } a ? a with
            {
                AntiShip = b.Magazines[(int)MissileKind.AntiShip].Quantity,
                Precision = b.Magazines[(int)MissileKind.AirToGround].Quantity
            } : null
        };
    }
}
