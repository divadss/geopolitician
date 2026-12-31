#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false
#:property NuGetAudit=false

using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var seed = int.Parse(args.FirstOrDefault() ?? "2000", CultureInfo.InvariantCulture);
var months = int.Parse(args.ElementAtOrDefault(1) ?? "120", CultureInfo.InvariantCulture);
ArgumentOutOfRangeException.ThrowIfNegativeOrZero(months);
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json") with { EventSeed = seed };
var engine = new WorldEngine(scenario);
var world = engine.Create();
Console.WriteLine("month,id,budget,domestic,imports,firms,newSites,lines,used,orders,stalled,built,delivered,foreign,exported,licensed,retired,tanks,armor,guns,aircraft,ships,drones,missiles,heads,added,renewed,withdrawn,programme,airLosses,restored,inTransit,writtenOff");
var transit = 0;
for (var month = 1; month <= months; month++)
{
    while (world.Date < scenario.Start.AddMonths(month)) world = engine.Advance(world, true);
    var state = world.Security!;
    var forces = state.Defense;
    var imbalance = forces.Sum(f => (f.Industry?.Imports ?? 0) - (f.Industry?.Exports ?? 0));
    if (Math.Abs(imbalance) > .00001) throw new InvalidDataException("Trade imbalance " + month);
    var currentMonth = forces.Select(f => f.Armaments?.History.LastOrDefault()).OfType<OutputMonth>().ToArray();
    var shipments = forces.Sum(f => f.Armaments?.Orders.Where(l => l.InTransit).Sum(l => l.Quantity) ?? 0);
    if (transit + currentMonth.Sum(r => r.Exported - r.Imported - r.WrittenOff) != shipments ||
        transit + currentMonth.Sum(r => r.Built - r.Delivered - r.WrittenOff) != shipments)
        throw new InvalidDataException("Unbalanced shipments " + month);
    transit = shipments;
    foreach (var force in forces)
    {
        var id = force.CountryId;
        var ledger = force.Industry;
        var plan = force.Armaments;
        var current = plan?.History.LastOrDefault();
        var position = state.NuclearAffairs!.Countries[id];
        var n = position.Programme;
        if (position.Doctrine is { Inventory: { } stock } policy && !stock.Balances(policy))
            throw new InvalidDataException("Unbalanced inventory " + id);
        if (plan != null && (plan.On != world.Date || plan.Lines.Any(l => !double.IsFinite(l.Used) ||
            l.Used < 0 || l.Used > l.Capacity + .000001) || plan.Orders.Any(o => o.Paid < 0 || o.Paid > o.Price + .000001) ||
            plan.Drones < 0 || plan.History.Length > 24 || plan.Receipts.Length > 60))
            throw new InvalidDataException($"Invalid orders {id} {month}");
        var receipts = (plan?.Receipts ?? []).Where(r => r.On == world.Date).ToArray();
        if (receipts.Sum(r => r.Quantity) != (current?.Delivered ?? 0)) throw new InvalidDataException("Receipts " + id);
        var inv = EquipmentRoster.DetailedAt(scenario.Security!, id, world.Date, force);
        int Units(EquipmentCategory category) => inv.Where(e => e.Category == category).Sum(e => e.Count ?? 0);
        if (inv.Any(e => e.Count < 0 || e.Groups?.Any(g => g.Count < 0 || g.ReadyCount > g.Count) == true))
            throw new InvalidDataException("Invalid equipment " + id);
        Console.WriteLine(string.Join(',', month, id, ledger?.Budget ?? 0, ledger?.Domestic ?? 0, ledger?.Imports ?? 0,
            ledger?.Firms.Count(f => f.Capacity > 0) ?? 0, plan?.NewSites ?? 0, plan?.Lines.Length ?? 0, current?.Value ?? 0,
            plan?.Orders.Length ?? 0, current?.Stalled ?? 0, current?.Built ?? 0, current?.Delivered ?? 0,
            current?.Imported ?? 0, current?.Exported ?? 0, receipts.Where(r => r.Mode == "License").Sum(r => r.Quantity),
            current?.Retired ?? 0, Units(EquipmentCategory.Tanks), Units(EquipmentCategory.ArmoredVehicles),
            Units(EquipmentCategory.Artillery), Units(EquipmentCategory.Aircraft), Units(EquipmentCategory.SurfaceShips) +
            Units(EquipmentCategory.Submarines) + Units(EquipmentCategory.AircraftCarriers), current?.Drones ?? 0,
            current?.Missiles ?? 0, position.Doctrine?.Reserve ?? 0, n?.Added ?? 0, n?.Renewed ?? 0, n?.Withdrawn ?? 0,
            n?.Status ?? "-", force.AircraftLosses?.Sum(l => l.Count) ?? 0, receipts.Sum(r => r.Restored),
            plan?.Orders.Where(l => l.InTransit).Sum(l => l.Quantity) ?? 0, current?.WrittenOff ?? 0));
    }
    if (month % 6 == 0) Console.Error.WriteLine($"{DateTime.UtcNow:T} {world.Date:yyyy-MM-dd} {seed} {forces.Length}");
}
