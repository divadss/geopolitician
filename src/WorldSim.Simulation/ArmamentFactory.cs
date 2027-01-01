using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// The monthly accounts own the money. This ledger assigns a portion of that
// paid work to physical lots. Materials, exports and naval contracts are not
// charged to the treasury a second time.
internal sealed partial class ArmamentFactory
{
    private readonly Scenario scenario;
    private readonly WorldState world;
    private readonly SecurityState state;
    private readonly Dictionary<string, DefenseState> opening;
    private readonly Dictionary<string, double> outages;
    private readonly Dictionary<string, double> rates;
    private readonly Dictionary<string, CountryState> governments;
    private readonly Dictionary<string, string> controllers;
    private readonly Dictionary<(string Country, string Plant, string Family), double> reserved = [];
    private readonly Dictionary<string, Work> books = new(StringComparer.Ordinal);
    private readonly TransitRoutes.CommercialAccess access;

    internal ArmamentFactory(Scenario scenario, WorldState world, SecurityState state,
        Dictionary<string, CountryState> governments, Dictionary<string, string> controllers)
    {
        this.scenario = scenario;
        this.world = world;
        outages = world.Regions.Where(r => r.ServiceDamage?.Sector == "factory" || r.Infrastructure?.Industry > 0)
            .ToDictionary(r => r.Id, r => Math.Max(InfrastructureLedger.Industry(r),
                r.ServiceDamage?.Sector == "factory" ? .2 : 0));
        this.state = state;
        this.governments = governments;
        this.controllers = controllers;
        opening = state.Defense.ToDictionary(f => f.CountryId);
        var money = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        rates = scenario.Countries.ToDictionary(c => c.Id, c => money[c.CurrencyId]);
        access = new(world);
    }

    internal static (int Months, string? Supplier, string? Plant) Quote(Scenario scenario, WorldState world,
        DefenseState buyer, EquipmentOffer offer, int grade, double cost)
    {
        if (!scenario.GlobalCalibration || scenario.Id != "world-2000") return (offer.Instalments, null, null);
        // Before the first close no works have reported. Route at the first
        // close with a confirmed line instead of fabricating opening capacity.
        if (buyer.Armaments == null && buyer.Industry == null)
            return (offer.ProductionMonths, "", null);
        var line = AvailableLines(scenario, world, buyer, offer).FirstOrDefault(l => l.Grade >= grade);
        if (line == null || cost / line.Capacity > 180) return default;
        return (Math.Max(offer.ProductionMonths, (int)Math.Ceiling(cost / line.Capacity)) + (line.Foreign ? 1 : 0),
            line.Supplier, line.Plant);
    }

    internal sealed record AvailableLine(string Supplier, string Plant, int Grade, bool Foreign, double Capacity);

    internal static AvailableLine[] AvailableLines(Scenario scenario, WorldState world, DefenseState buyer, EquipmentOffer offer)
    {
        var family = ArmamentPlan.Family(offer.Type);
        var lines = new List<AvailableLine>();
        foreach (var seller in world.Security!.Defense)
        {
            var domestic = buyer.CountryId == seller.CountryId;
            if (!domestic && (buyer.Industry?.Deals.Any(d => d.Buyer == buyer.CountryId && d.Seller == seller.CountryId && d.Value > 0) != true ||
                world.PlayerStates?.Restrictions(seller.CountryId, buyer.CountryId, world.Date) is { Sanctions: true } or { Embargo: true } ||
                world.Security.Disputes.Any(w => w.Opposes(seller.CountryId, buyer.CountryId)))) continue;
            var limit = Math.Clamp(EquipmentMarket.Grade(scenario, world, seller, offer) + (domestic ? 5 : 0), 0, 100);
            var line = seller.Armaments?.Lines.Where(l => l.Family == family && CanBuild(scenario, seller, l, offer.Type))
                .MaxBy(l => l.Capacity);
            if (line != null && line.Capacity > 0) lines.Add(new(seller.CountryId, line.Region, limit, !domestic, line.Capacity));
        }
        // Keep the fastest accessible supplier at each quality threshold.
        var best = -1;
        return [.. lines.OrderByDescending(l => l.Capacity).ThenBy(l => l.Foreign).Where(l =>
        {
            if (l.Grade <= best) return false;
            best = l.Grade;
            return true;
        })];
    }

    internal DefenseState Route(DefenseState force)
    {
        if (force.EquipmentPurchases is not { } orders || force.Armaments == null) return force;
        for (int i = 0; i < orders.Length; i++)
        {
            var p = orders[i];
            if (p.Status != ProcurementStatus.Pending || p.Supplier != "") continue;
            var quote = Quote(scenario, world, force, Offers[p.Type], p.TechPower, p.CostMillions / rates[force.CountryId]);
            if (quote.Months > 0)
                orders = orders.SetItem(i, p with { Supplier = quote.Supplier, Plant = quote.Plant, Instalments = quote.Months });
        }
        return force with { EquipmentPurchases = orders };
    }

    internal bool Reserve(string buyer, EquipmentPurchase order)
    {
        if (order.Supplier is not { } id || !opening.TryGetValue(id, out var seller) || order.Plant is not { } plant ||
            controllers.GetValueOrDefault(plant, id) != id || seller.Governance?.CanAuthorize == false) return false;
        if (buyer != id && (state.Disputes.Any(w => w.Opposes(id, buyer)) ||
            access.DefenceRestriction(BilateralDiplomacy.Key(buyer, id)) != null ||
            opening[buyer].Industry?.Restrictions.Any(r => r.Seller == id && r.Buyer == buyer) == true)) return false;
        var family = ArmamentPlan.Family(order.Type);
        var key = (id, plant, family);
        var room = seller.Armaments?.Lines.FirstOrDefault(l => l.Region == plant && l.Family == family)?.Capacity ?? 0;
        var total = reserved.GetValueOrDefault(key) + order.MonthlyPayment / rates[buyer];
        if (total > room + 1e-8) return false;
        reserved[key] = total;
        return true;
    }

    private sealed class Work(DefenseState force, List<AssemblyLine> lines)
    {
        public DefenseState Force = force;
        public readonly List<AssemblyLine> Lines = lines;
        public readonly List<ProductionLot> Orders = [];
        public readonly List<MaterielReceipt> Receipts = [];
        public readonly Dictionary<(EquipmentType Type, int Grade), EquipmentChange> Changes =
            (force.Armaments?.Changes ?? []).ToDictionary(x => (x.Type, x.Grade));
        public MissileMagazine[] Magazines = force.Conventional?.Stocks.ToArray() ?? [];
        public readonly Dictionary<string, double> MissileFunds = new(StringComparer.Ordinal);
        public EquipmentTechnology Technology;
        public OpeningMissiles? Programmes;
        public bool AtWar;
        public int Built, Exported, Imported, Retired, Missiles, Drones, Held, WrittenOff;
        public double Yard = (force.Navy?.YardOrdersUsd ?? 0) * .55;
        public double Value;
        public string Id => Force.CountryId;
        public DefenseIndustryMonth Account => Force.Industry!;
        public readonly Dictionary<string, double> Money = (force.Industry?.Deals ?? [])
            .Where(d => d.Buyer == force.CountryId).ToDictionary(d => d.Seller, d => d.Value * .38);
    }

    private static double Coverage(CountryState country, string family)
    {
        var result = 1d;
        foreach (var m in country.Progress?.Minerals ?? [])
        {
            if (m.Processing is not { DefenceDemand: > 0 } p) continue;
            var used = family switch
            {
                "Air" => m.Mineral is "Titanium minerals" or "Bauxite" or "High-purity silicon",
                "Naval" => m.Mineral is "Nickel" or "Copper" or "Iron ore",
                "Systems" or "AirMissiles" or "NavalMissiles" or "LandMissiles" => m.Mineral is "High-purity silicon" or "Rare earths" or "Copper",
                "Guns" => m.Mineral is "Tungsten" or "Chromite" or "Iron ore",
                _ => m.Mineral is "Iron ore" or "Manganese" or "Chromite"
            };
            if (used) result = Math.Min(result, Math.Clamp(p.DefenceDelivered / p.DefenceDemand, 0, 1));
        }
        return result;
    }

    private static bool CanBuild(Scenario scenario, DefenseState producer, AssemblyLine line, EquipmentType type)
    {
        if (line.Capacity <= 0 || producer.Governance?.CanAuthorize == false) return false;
        var technology = EquipmentTechnology.Opening(producer.CountryId,
            scenario.Security!.EquipmentEstimates?.GetValueOrDefault(producer.CountryId)?.TechBaseline ?? 40);
        var land = technology.LandIndustry + .012 * (producer.Refits?.Land ?? 0);
        var air = technology.AirIndustry + .012 * (producer.Refits?.Air ?? 0);
        var sea = technology.NavalIndustry + .012 * (producer.Refits?.Navy ?? 0);
        return type switch
        {
            EquipmentType.AircraftCarriers => sea >= .65 && line.Capacity >= 35 && producer.Navy?.YardOrdersUsd >= 15,
            EquipmentType.Submarines => sea >= .45 && line.Capacity >= 2 && producer.Navy?.YardOrdersUsd >= 1,
            EquipmentType.SurfaceCombatants => sea >= .35,
            EquipmentType.Bombers or EquipmentType.HeavyTransport or EquipmentType.OutsizeTransport => air >= .65 && line.Capacity >= 2,
            EquipmentType.Fighters => air >= .45 && line.Capacity >= .7,
            EquipmentType.MainBattleTanks => land >= .4,
            EquipmentType.InfantryFightingVehicles or EquipmentType.SelfPropelledArtillery => land >= .29,
            _ => true
        };
    }

    private List<AssemblyLine> Lines(DefenseState force)
    {
        var id = force.CountryId;
        var factories = force.Industry!.Firms.Where(f => f.Capacity > 0 && controllers.GetValueOrDefault(f.RegionId, id) == id)
            .OrderByDescending(f => f.Capacity).ThenBy(f => f.Id, StringComparer.Ordinal).ToArray();
        var result = new List<AssemblyLine>();
        var technology = EquipmentTechnology.Opening(id, scenario.Security!.EquipmentEstimates?.GetValueOrDefault(id)?.TechBaseline ?? 40);
        var labour = force.Sustainment?.SkilledLabour ?? 1;
        var effort = 1 + .42 * (force.Sustainment?.Conversion ?? 0);
        var common = (.28 + .72 * MaterialMarket.MilitarySupply(governments[id])) * labour * effort;
        for (int i = 0; i < factories.Length; i++)
        {
            var f = factories[i];
            var capacity = f.Capacity * common * (1 - outages.GetValueOrDefault(f.RegionId)) *
                (1 + (governments[id].Bureau?.MilitaryKnowledge ?? 0));
            // Each works has one principal line and a smaller flexible shop.
            var shares = new (string Name, double Weight)[] {
                ("Land", technology.LandIndustry * (i % 3 == 0 ? 4 : 1)),
                ("Guns", technology.LandIndustry * (i % 3 == 2 ? 3 : .7)),
                ("Air", technology.AirIndustry >= .24 || force.Refits?.Air >= 4 ? technology.AirIndustry * (i % 3 == 1 ? 4 : 1) : 0),
                ("Systems", .12 + .10 * technology.AirIndustry),
                ("AirMissiles", (.14 + .26 * technology.AirIndustry) * (i % 3 == 1 ? 1.6 : 1)),
                ("NavalMissiles", technology.NavalIndustry * (i % 3 == 2 ? .53 : .31)),
                ("LandMissiles", (.12 + technology.LandIndustry * .27) * (i % 3 == 0 ? 1.45 : 1))
            };
            var totalWeight = shares.Sum(p => p.Weight);
            foreach (var (name, weight) in shares)
                if (weight > 0) Add(f.RegionId, name, capacity * weight / totalWeight);
        }
        var yards = force.Navy?.Yards ?? [];
        var total = yards.Sum(y => y.OutputUsd);
        foreach (var yard in yards)
            if (total > 0 && controllers.GetValueOrDefault(yard.RegionId, id) == id)
                Add(yard.RegionId, "Naval", (force.Navy?.YardOrdersUsd ?? 0) * yard.OutputUsd / total * common * technology.NavalIndustry);
        return result;

        void Add(string region, string family, double gross)
        {
            var inputs = Coverage(governments[id], family);
            var ceiling = gross * (.2 + .8 * inputs);
            if (ceiling <= 0) return;
            result.Add(new(region, family, ceiling, Math.Min(ceiling, reserved.GetValueOrDefault((id, region, family))), inputs));
        }
    }

    internal ImmutableArray<DefenseState> Close(ImmutableArray<DefenseState> forces, DateOnly on)
    {
        foreach (var f in forces)
        {
            if (f.Industry == null || f.Armaments?.On >= on) continue;
            var estimate = scenario.Security!.EquipmentEstimates?.GetValueOrDefault(f.CountryId);
            var b = new Work(f, Lines(f))
            {
                Technology = EquipmentTechnology.Opening(f.CountryId, estimate?.TechBaseline ?? 40),
                Programmes = estimate?.Missiles,
                AtWar = state.Disputes.Any(w => w.WarSince <= on && w.PeaceOn == null && w.Involves(f.CountryId))
            };
            b.Money[b.Id] = f.Industry.Domestic * (.35 + .2 * (f.Sustainment?.Conversion ?? 0));
            foreach (var (seller, funds) in b.Money)
                b.MissileFunds[seller] = funds * (b.AtWar ? .50 : .26);
            books.Add(b.Id, b);
        }
        foreach (var b in books.Values)
        {
            foreach (var p in b.Force.EquipmentPurchases ?? [])
                if (p.SettledOn == on && p.Status == ProcurementStatus.Delivered)
                    Record(b, on, p.Type, p.Quantity, p.Supplier ?? b.Id, "Cabinet", p.Plant ?? p.RegionId, 0, p.TechPower);
            foreach (var r in b.Receipts)
                if (books.TryGetValue(r.Supplier, out var factory))
                {
                    factory.Built += r.Quantity;
                    if (b != factory) factory.Exported += r.Quantity;
                }
            Drones(b, on);
            Retire(b, on);
        }
        // Existing contracts have first claim. Rotation avoids a fixed priority by country code.
        var order = books.Values.OrderBy(b => RandomEventCalendar.Sample(scenario.EventSeed, on, "factory", b.Id)).ToArray();
        foreach (var b in order)
            foreach (var lot in b.Force.Armaments?.Orders ?? []) Advance(b, lot, on);
        foreach (var b in order) Missiles(b, on);
        foreach (var b in order) Plan(b, on);
        return [.. forces.Select(f => books.TryGetValue(f.CountryId, out var b) ? Finish(b, on) : f)];
    }

    private static DefenseState Finish(Work b, DateOnly on)
    {
        var w = b.Force.Armaments!;
        var month = new OutputMonth(on, b.Built, b.Receipts.Sum(r => r.Quantity), b.Exported, b.Imported, b.Retired,
            b.Missiles, b.Drones, b.Value, b.Held, b.WrittenOff);
        var result = CloseMissiles(b, on);
        return result with
        {
            Armaments = w with
            {
                On = on,
                Lines = [.. b.Lines],
                Orders = [.. b.Orders],
                Changes = [.. b.Changes.Values.OrderBy(x => x.Type).ThenBy(x => x.Grade)],
                Receipts = [.. w.Receipts.Concat(b.Receipts).TakeLast(60)],
                History = [.. w.History.TakeLast(23), month],
                NewSites = w.NewSites + b.Account.Firms.Count(f => f.Change == "Opened")
            }
        };
    }
}
