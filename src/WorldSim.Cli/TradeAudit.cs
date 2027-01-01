using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

internal static class TradeAudit
{
    private static readonly string[] Tests = ["cars", "duties", "chips", "energy", "suez", "hormuz", "inland",
        "island", "currency", "war"];

    internal static int Run(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[2], CultureInfo.InvariantCulture, out var months) ||
            months is < 1 or > 600 || !int.TryParse(args[3], CultureInfo.InvariantCulture, out var seed) ||
            args[4] is not ("world" or "stress" or "control" or "passages") && !Tests.Contains(args[4]))
        {
            Console.Error.WriteLine("trade-audit <world-2000.json> <months> <seed> world|control|stress|passages|" + string.Join('|', Tests));
            return 2;
        }
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (args[4] == "passages")
        {
            Console.WriteLine("seed,month,passage,operator,status,capacity,available,used,waitDays,feesUsd,loss,mines,blockade,escort,damage,water,customers,tonnes,fuelTonnes");
            Episode(scenario, args[4], months);
            return 0;
        }
        Console.WriteLine("scenario,seed,month,countries,gdp,imports,exports,reserves,approved,bought,services,transit,reexport,arrears,unmet,days,price,concentration,focus,warDays,error,ms" +
            (args[4] == "control" ? "," + string.Join(',', Tests) : ""));
        foreach (var test in args[4] == "stress" ? Tests : [args[4]]) Episode(scenario, test, months);
        return 0;
    }

    private static void Episode(Scenario scenario, string test, int months)
    {
        var start = scenario.Start.AddMonths(2);
        var end = scenario.Start.AddMonths(Math.Max(3, months - 2));
        string[] importers = ["DEU", "ITA", "FRA", "POL", "NLD", "AUT", "CZE", "SVK", "HUN", "FIN"];
        if (test == "energy")
        {
            var bans = importers.Select(id => new EnergySanction("trade-audit-" + id, "RUS", id, start.AddDays(1),
                start.AddDays(2), start.AddMonths(1), end, .95, "Energy export restrictions"));
            scenario = scenario with { Security = scenario.Security! with { Sanctions = [.. scenario.Security.Sanctions ?? [], .. bans] } };
        }
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var warDays = 0;
        var elapsed = Stopwatch.StartNew();
        var pipeline = new Dictionary<(string, string), double>();
        for (int m = 1; m <= months; m++)
        {
            if (world.Date == start)
            {
                engine.TradeTrial = test switch
                {
                    "cars" => new(Buyer: "CZE", Supplier: "DEU"),
                    "duties" => new(TariffFrom: "CHN", TariffTo: "USA"),
                    "suez" => new(Passages: new Dictionary<string, double> { ["Suez"] = 1 }),
                    "hormuz" => new(Passages: new Dictionary<string, double> { ["Hormuz"] = .9 }),
                    "inland" => new(CutTransit: "UGA"),
                    "island" => new(Isolated: "PLW"),
                    "currency" => new(FxCrisis: "ARG"),
                    _ => null
                };
                if (test == "chips") world = Declare(engine, world, "CHN", "TWN", false);
                if (test == "war") world = Declare(engine, world, "RUS", "USA", true);
            }
            if (world.Date == end) engine.TradeTrial = null;
            while (world.Date < scenario.Start.AddMonths(m))
            {
                if (test is "chips" or "war" && WorldEngine.Pair(scenario, world.Security!, test == "chips" ? "CHN" : "RUS",
                    test == "chips" ? "TWN" : "USA") is { WarSince: not null, PeaceOn: null }) warDays++;
                world = engine.Advance(world, true);
            }
            if (test == "passages")
            {
                var sea = world.CivilTransport?.Maritime ?? throw new InvalidDataException("Missing maritime ledger");
                if (Math.Abs(sea.Passages.Sum(p => p.FeesUsd) - sea.Shipments.Sum(s => s.FeesUsd)) > .00001)
                    throw new InvalidDataException($"Unbalanced tolls in {sea.Month}");
                var loads = new Dictionary<string, (double Total, double Fuel)>();
                foreach (var shipment in sea.Shipments)
                {
                    if (!double.IsFinite(shipment.BookedTonnes) || shipment.BookedTonnes < 0 ||
                        (shipment.ValueUsd + shipment.DivertedUsd > 0) != (shipment.BookedTonnes > 0))
                        throw new InvalidDataException($"Invalid cargo weight in {sea.Month}");
                    var fuel = shipment.Traffic is "oil" or "crude" or "coal" or "lng" or "products";
                    for (var i = shipment.RebookedFrom ?? 0; i < shipment.Via.Length; i++)
                    {
                        var id = shipment.Via[i];
                        var load = loads.GetValueOrDefault(id);
                        loads[id] = (load.Total + shipment.BookedTonnes, load.Fuel + (fuel ? shipment.BookedTonnes : 0));
                    }
                }
                foreach (var p in sea.Passages)
                {
                    var (tonnes, fuelTonnes) = loads.GetValueOrDefault(p.Id);
                    if (Math.Abs(p.Used * SeaPassages.TonnesPerUnit - tonnes) > .01)
                        throw new InvalidDataException($"Unbalanced cargo for {p.Id} in {sea.Month}");
                    if (p.Channel is not { } c || !double.IsFinite(p.Used) || p.Used > p.Available + .00001 ||
                        p.Used < 0 || p.Available > p.Capacity || c.Exposure.Any(e => e.Share is < 0 or > 1.00001))
                        throw new InvalidDataException($"Invalid passage report for {p.Id} in {sea.Month}");
                    Console.WriteLine(FormattableString.Invariant(
                        $"{scenario.EventSeed},{sea.Month:yyyy-MM},{p.Id},{c.Operator},{c.Status},{p.Capacity:F2},{p.Available:F2},{p.Used:F2},{p.WaitDays:F3},{p.FeesUsd:F4},{p.RestrictedShare:F4},{c.Mines:F4},{c.Blockade:F4},{c.Escort:F4},{c.Damage:F4},{c.Water:F4},{c.Exposure.Length},{tonnes:F2},{fuelTonnes:F2}"));
                }
                continue;
            }
            var countries = world.Countries.Where(c => c.EconomyReport?.Merchandise != null).ToArray();
            if (countries.Length < 180) throw new InvalidDataException($"Missing accounts {countries.Length}");
            var reports = countries.Select(c => c.EconomyReport!).ToArray();
            var books = reports.Select(r => r.Merchandise!).ToArray();
            var products = books.SelectMany(b => b.Products).ToArray();
            double error = 0;
            void Check(double value)
            {
                if (!double.IsFinite(value) || Math.Abs(value) > .00001)
                    throw new InvalidDataException($"{test} {m} unbalanced {value:R}");
                error = Math.Max(error, Math.Abs(value));
            }
            foreach (var c in countries)
            {
                var report = c.EconomyReport!;
                var book = report.Merchandise!;
                var purchases = book.Products.Sum(p => p.Imports);
                Check(purchases - book.Invoices.Sum(v => v.Amount));
                Check(purchases - (report.External.Other?.Purchases ?? 0));
                Check(book.Products.Sum(p => p.Exports) - (report.External.Other?.Sales ?? 0));
                Check(book.Regions.Sum(x => x.Delivered - x.Distributed));
                Check(Math.Max(0, purchases - (report.External.Other?.Orders?.ApprovedUsd ?? 0)));
                foreach (var p in book.Products)
                {
                    Check(p.Opening + p.Output + p.Received - p.Sold - p.Stock - p.Waste - p.Used);
                    Check(pipeline.GetValueOrDefault((c.Id, p.Id)) + p.Dispatched - p.Received - p.Transit);
                    pipeline[(c.Id, p.Id)] = p.Transit;
                    if (p.Stock < 0 || p.Sold < 0 || p.ForeignStock > p.Stock || p.Price is <= 0 or > 4 ||
                        p.Concentration > 1.00001 || !double.IsFinite(p.Price + p.Quality + p.Capacity))
                        throw new InvalidDataException($"{test} {m} {c.Id} {p.Id} invalid ledger");
                }
            }
            foreach (var sector in products.GroupBy(p => p.Id))
            {
                Check(sector.Sum(p => p.Imports - p.Exports));
                Check(sector.Sum(p => p.Dispatched - p.Sold));
            }
            var settlements = books.SelectMany(b => b.Invoices).Where(v => v.Amount > 0).ToArray();
            var goods = products.Where(p => p.Target > 0).ToArray();
            var gdp = countries.Sum(c => c.Development?.Observation.NominalOutputUsd ?? 0);
            var imports = reports.Sum(r => r.External.ImportsUsd);
            var exports = reports.Sum(r => r.External.ExportsUsd);
            var reserves = reports.Sum(r => r.External.ReservesUsd);
            var approved = reports.Sum(r => r.External.Other?.Orders?.ApprovedUsd ?? 0);
            var bought = products.Sum(p => p.Imports);
            var services = reports.Sum(r => r.External.Other?.Services ?? 0);
            var unmet = products.Sum(p => p.Unmet) / Math.Max(.001, products.Sum(p => p.Demand));
            var days = settlements.Sum(v => v.Days * v.Amount) / Math.Max(.001, bought);
            var price = products.Average(p => p.Price);
            var concentration = goods.Average(p => p.Concentration);
            MerchandiseAccount Book(string id) => countries.First(c => c.Id == id).EconomyReport!.Merchandise!;
            double Link(string buyer, string seller) => Book(buyer).Invoices.FirstOrDefault(v => v.Seller == seller)?.Amount ?? 0;
            double Focus(string name) => name switch
            {
                "cars" => Book("CZE").Invoices.Where(v => v.Seller == "DEU").Sum(v => v.Goods[7] + v.Goods[11]),
                "duties" => Link("USA", "CHN"),
                "chips" => Book("TWN").Products[10].Exports,
                "energy" => world.Power?.Countries.Where(c => importers.Contains(c.Key))
                    .Sum(c => c.Value.Purchases.Where(p => p.Supplier == "RUS").Sum(p => p.InvoiceUsd)) ?? 0,
                "suez" or "hormuz" => world.CivilTransport?.Maritime?.Passages.FirstOrDefault(p =>
                    p.Id.Equals(name, StringComparison.OrdinalIgnoreCase))?.RestrictedShare ?? 0,
                "inland" => Book("UGA").Products.Take(15).Sum(p => p.Imports),
                "island" => Book("PLW").Products.Sum(p => p.Imports),
                "currency" => Book("ARG").Products.Sum(p => p.Imports),
                "war" => Link("USA", "RUS") + Link("USA", "CHN"),
                _ => books.Sum(b => b.Duties)
            };
            var focus = Focus(test);
            if (world.Date > start && world.Date <= end)
            {
                if (test == "energy" && world.Security!.Sanctions?.Count(s =>
                    s.Id.StartsWith("trade-audit-", StringComparison.Ordinal) && s.ImplementedOn != null && (s.EndedOn == null || s.EndedOn >= world.Date)) != importers.Length)
                    throw new InvalidDataException("Energy restrictions were not implemented");
                if (test == "suez") Check(1 - focus);
                if (test == "hormuz" && focus < .899) throw new InvalidDataException("Passage restriction missing");
                if (test is "inland" or "island") Check(focus);
                if (test is "chips" or "war" && m == 3 && warDays == 0) throw new InvalidDataException("War did not start");
            }
            if (!double.IsFinite(gdp + imports + exports + reserves + focus)) throw new InvalidDataException("Invalid macro series");
            var controls = test == "control" ? "," + string.Join(',', Tests.Select(key =>
                Focus(key).ToString("F6", CultureInfo.InvariantCulture))) : "";
            Console.WriteLine(FormattableString.Invariant(
                $"{test},{scenario.EventSeed},{m},{countries.Length},{gdp:F4},{imports:F4},{exports:F4},{reserves:F4},{approved:F4},{bought:F4},{services:F4},{products.Sum(p => p.Transit):F4},{books.Sum(b => b.Reexports):F4},{books.Sum(b => b.Arrears):F4},{unmet:F7},{days:F4},{price:F6},{concentration:F6},{focus:F6},{warDays},{error:E3},{elapsed.ElapsedMilliseconds}{controls}"));
        }
    }

    private static WorldState Declare(WorldEngine engine, WorldState world, string a, string b, bool coalition)
    {
        world = engine.Declare(world, a, b, null);
        var war = WorldEngine.Pair(engine.PlayableScenario, world.Security!, a, b);
        if (war?.WarSince == null) throw new InvalidDataException("Declaration failed");
        if (!coalition) return world;
        var members = new Dictionary<string, string>();
        foreach (var id in "CHN IND BRA IRN MEX EGY ZAF".Split(' ')) members[id] = a;
        foreach (var id in "AUS ARG GBR CAN FRA DEU JPN".Split(' ')) members[id] = b;
        var combined = war with
        {
            Partners = [.. (war.Partners ?? []).Where(p => !members.ContainsKey(p.CountryId)),
                .. members.Select(p => new WarPartner(p.Key, p.Value, p.Value, world.Date, "Diplomatic agreement", true))],
            Refusals = war.Refusals?.Where(p => !members.ContainsKey(p.CountryId)).ToImmutableArray()
        };
        var security = world.Security! with { Disputes = world.Security.Disputes.Replace(war, combined) };
        return world with { Security = IntelligenceCalendar.OnDeclaration(security, world.Date) };
    }
}
