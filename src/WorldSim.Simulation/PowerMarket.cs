using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A physical satellite account. Monetary settlement remains in the national accounts.
internal sealed partial class PowerMarket
{
    private readonly Scenario _scenario;
    private static readonly EnergyAtlas OpeningAtlas = EnergyAtlas.Load();
    private readonly EnergyAtlas Atlas = OpeningAtlas;
    private readonly Dictionary<(int Carrier, string Buyer), Route[]> _paths = [];
    private readonly Dictionary<string, int> _regions;
    private readonly double[] _normalPumping;
    private readonly Dictionary<string, int> _currency;
    private readonly Dictionary<string, HashSet<string>> _borders;
    private readonly int[][] _supplierRank;
    private readonly Dictionary<(string, string), int> _links = [];
    private static readonly double[] Conversion = [.37, .45, .34];
    private static readonly double[] Life = [43, 32, 35, 54, 80, 24, 28, 35];
    private static readonly double[] UnitCost = [34, 39, 61, 31, 22, 75, 235, 52];
    private static readonly double[] UnitPrice = [17, 11, 6, 24, 45];
    internal static double FuelValue(int kind, double price) => UnitPrice[kind] * price;

    // Sanction definitions follow the new scenario. The physical network
    // and supplier order remain fixed until the country catalog changes.
    internal PowerMarket(Scenario scenario, PowerMarket network)
    {
        _scenario = scenario;
        Atlas = network.Atlas;
        _regions = network._regions;
        _normalPumping = network._normalPumping;
        _currency = network._currency;
        _gasSites = network._gasSites;
        _crossings = network._crossings;
        _openingLines = network._openingLines;
        _legacyTargets = network._legacyTargets;
        _borders = network._borders;
        _links = network._links;
        _paths = network._paths;
        _supplierRank = network._supplierRank;
    }

    public PowerMarket(Scenario scenario)
    {
        _scenario = scenario;
        _regions = scenario.Countries.SelectMany(c => c.Regions).Select((r, i) => (r.Id, i)).ToDictionary();
        _normalPumping = PrimarySector.NormalPumping(scenario);
        _currency = scenario.Currencies.Select((c, i) => (c.Id, i)).ToDictionary();
        var owner = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Country: c.Id))).ToDictionary();
        _gasSites = (scenario.CivilTransport?.Terminals ?? [])
            .Where(t => SuitablePort(t) && owner.ContainsKey(t.RegionId))
            .GroupBy(t => owner[t.RegionId])
            .ToDictionary(g => g.Key, g => g.OrderByDescending(t => t.MonthlyCapacity.Energy)
                .ThenByDescending(t => t.MonthlyCapacity.Food).ThenBy(t => t.Id, StringComparer.Ordinal).ToArray());
        _borders = scenario.Countries.ToDictionary(c => c.Id, _ => new HashSet<string>(StringComparer.Ordinal));
        foreach (var link in scenario.Security?.FormationNetwork?.Links ?? [])
        {
            if (link.SeaCrossing || link.FleetOnly || !owner.TryGetValue(link.From, out var a) ||
                !owner.TryGetValue(link.To, out var b) || a == b ||
                Atlas.Islands.Contains(link.From) || Atlas.Islands.Contains(link.To)) continue;
            _borders[a].Add(b);
            _borders[b].Add(a);
        }
        // The small enclaves have no regional transport edge in some map resolutions.
        foreach (var (buyer, seller) in new (string, string)[] { ("AND", "ESP"), ("AND", "FRA"),
            ("MCO", "FRA"), ("SMR", "ITA"), ("VAT", "ITA"), ("LIE", "AUT"), ("LIE", "CHE"),
            ("LUX", "DEU"), ("LUX", "BEL"), ("PSX", "ISR") })
            if (_borders.TryGetValue(buyer, out var from) && _borders.TryGetValue(seller, out var to))
            {
                from.Add(seller);
                to.Add(buyer);
            }
        foreach (var (i, link) in scenario.EnergyLinks.Index())
        {
            var a = owner[link.FromRegionId];
            var b = owner[link.ToRegionId];
            if (a != b) _links.TryAdd((a, b), i);
        }
        if (scenario.Successions.Length != 0) Atlas = InheritedAtlas(scenario, owner);
        if (AutonomousNetwork)
        {
            _crossings = Crossings(scenario, owner);
            foreach (var l in Atlas.Lines)
            {
                var key = Endpoints(l.Carrier, l.A, l.B);
                if (l.Year <= scenario.Start.Year) _openingLines.Add(key);
                else _legacyTargets[key] = l.Annual / 12;
            }
            Atlas = Atlas with
            {
                Lines = Atlas.Lines.Where(l => l.Year <= scenario.Start.Year).ToArray(),
                Terminals = Atlas.Terminals.Where(t => t.Year <= scenario.Start.Year).ToArray()
            };
        }
        BuildPaths();
        var sites = scenario.Countries.ToDictionary(c => c.Id, c => c.Regions.MaxBy(r => r.Population)!);
        // The shipping fee needs the position in this ordering for every quote.
        // Books use the same country indices throughout the simulation.
        var index = scenario.Countries.Select((c, i) => (c.Id, i)).ToDictionary();
        _supplierRank = new int[sites.Count][];
        foreach (var (buyer, site) in sites)
        {
            var ranks = _supplierRank[index[buyer]] = new int[sites.Count];
            ranks[index[buyer]] = -1;
            var ordered = sites.Keys.Where(id => id != buyer)
                .OrderBy(id => _borders[buyer].Contains(id) ? -2 : _links.ContainsKey((id, buyer)) ? -1 :
                    Math.Abs(site.Latitude - sites[id].Latitude) +
                    Math.Abs(Math.IEEERemainder(site.Longitude - sites[id].Longitude, 360)))
                .ThenBy(id => id, StringComparer.Ordinal);
            foreach (var (position, id) in ordered.Index()) ranks[index[id]] = position;
        }
    }

    internal static PowerAccount Partition(PowerAccount b, HashSet<string> ids, bool child, double share,
        double? portShare = null)
    {
        var regions = b.Regions.Where(r => ids.Contains(r.Region) == child)
            .Select(r => r.Tie is { } tie && ids.Contains(tie.Peer) != child ? r with { Tie = null } : r).ToArray();
        // Only assets without a recorded location use the inherited port share.
        var sites = b.TerminalSites?.Where(t => ids.Contains(t.Region) == child).ToArray();
        var ports = portShare ?? share;
        double Divide(double capacity, Func<GasTerminalSite, double> amount) =>
            Math.Max(0, capacity - (b.TerminalSites?.Sum(amount) ?? 0)) * ports + (sites?.Sum(amount) ?? 0);
        var receive = Divide(b.LngImportCapacity, t => t.Receive);
        var liquefy = Divide(b.LngExportCapacity, t => t.Liquefy);
        // Follow the physical sites. Dividing every nuclear station by population
        // would duplicate refuelling, closures and evacuations across both states.
        var nuclear = b.Nuclear;
        var unit = b.Plants[3];
        if (nuclear != null)
        {
            var nuclearSites = nuclear.Stations.Where(s => ids.Contains(s.Region) == child).ToArray();
            var capacity = nuclearSites.Sum(s => s.Capacity);
            var part = unit.Capacity > 0 ? capacity / unit.Capacity : share;
            var here = ids.Contains(unit.Region) == child;
            var output = nuclearSites.Sum(s => s.Output);
            var f = nuclear.Fuel;
            var usedShare = f.Used > 0 ? output / f.Used : part;
            // Allocate the opening stock consumed by each site first, then
            // divide the unused stock and monthly fabrication by capacity.
            var opening = (f.Opening - f.Used) * part + f.Used * usedShare;
            var contract = f.Contract;
            nuclear = nuclear with
            {
                Stations = nuclearSites,
                LegacyTonnes = nuclear.LegacyTonnes * part,
                ReleasedTonnes = nuclear.ReleasedTonnes * part,
                ExtensionUsd = nuclear.ExtensionUsd * part,
                DecommissionUsd = nuclear.DecommissionUsd * part,
                EmergencyUsd = nuclear.EmergencyUsd * part,
                Fuel = new(opening, f.Feed * part, f.Processed * part, f.Imports * part,
                    f.Exports * part, output, f.Closing * part, f.Pending * part, f.SalesUsd * part,
                    contract == null || part == 0 ? null : contract with
                    { Volume = contract.Volume * part, Delivered = contract.Delivered * part })
            };
            unit = unit with
            {
                Region = here ? unit.Region : nuclearSites.FirstOrDefault()?.Region ?? regions[0].Region,
                Capacity = capacity,
                Output = output,
                Jobs = capacity * 510 + (here ? unit.Building * 1550 : 0),
                Age = capacity > 0 ? nuclearSites.Sum(s => s.Age * s.Capacity) / capacity : 0,
                Offline = unit.Offline * part,
                Retired = unit.Retired * part,
                Building = here ? unit.Building : 0,
                Progress = here ? unit.Progress : 0,
                FuelRequirement = unit.FuelRequirement * part
            };
        }
        return b with
        {
            Regions = regions,
            History = [],
            Nuclear = nuclear,
            Plants = b.Plants.Select((p, index) => index == 3 && nuclear != null ? unit : p with
            {
                Region = ids.Contains(p.Region) == child ? p.Region : regions[0].Region,
                Capacity = p.Capacity * share,
                Output = p.Output * share,
                Offline = p.Offline * share,
                Retired = p.Retired * share,
                Building = p.Building * share,
                Jobs = p.Jobs * share
            }).ToArray(),
            Fuels = b.Fuels.Select(f => new FuelBook(f.Opening * share, f.Production * share, f.Imports * share,
                f.Exports * share, f.Demand * share, f.Used * share, f.Closing * share, f.ReserveDays,
                f.Deposit * share, f.Discovery * share, f.Capacity * share, f.TargetStock * share, f.Released * share, f.InTransit * share)
            {
                Wells = f.Wells is { } wells && share > 0 ? wells with { Capacity = wells.Capacity * share } : null
            }).ToArray(),
            Storage = b.Storage.Select(s => new StorageBook(s.Capacity * share, s.Opening * share,
                s.Charge * share, s.Discharge * share, s.Closing * share, s.Efficiency)).ToArray(),
            Purchases = b.Purchases.Select(f => f with
            {
                Volume = f.Volume * share,
                Capacity = f.Capacity * share,
                InvoiceUsd = f.InvoiceUsd * share,
                TransitUsd = f.TransitUsd * share,
                Minimum = f.Minimum * share
            }).ToArray(),
            Contracts = b.Contracts?.Select(c => c with { Minimum = c.Minimum * share }).ToArray(),
            Trade = b.Trade is { } t ? new(t.PurchasesUsd * share, t.SalesUsd * share, t.TransitUsd * share) : null,
            Lines = child ? [] : b.Lines,
            Terminal = b.Terminal is { } terminal && ids.Contains(terminal.Region) == child ? terminal : null,
            TerminalPressure = 0,
            TerminalSites = sites is { Length: > 0 } ? sites : null,
            LngImportCapacity = receive,
            LngExportCapacity = liquefy,
            ReservoirTwh = b.ReservoirTwh * share,
            Basins = b.Basins?.Select(x => new HydroBasin(x.Name, x.Opening * share, x.Inflow * share, x.Release * share,
                x.Spill * share, x.Stored * share, x.Drought)).ToArray(),
            GasSupportUsd = b.GasSupportUsd * share,
            Sectors = b.Sectors.Select(x => x * share).ToArray(),
            Generation = b.Generation * share,
            Demand = b.Demand * share,
            Imports = b.Imports * share,
            Exports = b.Exports * share,
            Used = b.Used * share,
            Lost = b.Lost * share,
            Spill = b.Spill * share,
            Unserved = b.Unserved * share,
            InvestmentUsd = b.InvestmentUsd * share,
            Jobs = b.Jobs * share,
            LngCapacity = b.TerminalSites == null ? b.LngCapacity * ports : Math.Max(receive, liquefy),
            LngSent = b.LngSent * (b.LngExportCapacity > 0 ? liquefy / b.LngExportCapacity : ports),
            AtSea = b.AtSea * (b.LngImportCapacity > 0 ? receive / b.LngImportCapacity : ports),
            TransitRevenue = b.TransitRevenue * share,
            Quota = b.Quota * share,
            Accident = b.Accident is not null && ids.Contains(b.Accident) == child ? b.Accident : null
        };
    }

    private sealed class Book(CountryDefinition country, EnergyOrigin origin, PowerAccount? old, int index, PowerConstruction construction)
    {
        internal readonly CountryDefinition Country = country;
        internal readonly EnergyOrigin Origin = origin;
        internal readonly PowerAccount? Old = old;
        internal int Index => index;
        internal PowerConstruction Construction => construction;
        internal Action<PlantMonth>? ObservePlants { get; init; }
        internal string Id => Country.Id;
        internal readonly double[] Opening = new double[5], Output = new double[5], Need = new double[5],
            Imports = new double[5], Exports = new double[5], Target = new double[5], Deposit = new double[4],
            Discovery = new double[4], Capacity = new double[4], Prices = new double[5], Sectors = new double[5];
        internal readonly FuelBook[] Fuels = new FuelBook[4];
        internal CivilNuclear Nuclear = null!;
        internal readonly GeneratorFleet[] Plants = new GeneratorFleet[8];
        internal readonly List<PowerFlow> Purchases = [];
        internal readonly List<EnergyContract> Contracts = [];
        internal readonly List<EnergyLine> Lines = [];
        internal List<(int Carrier, Route Route)>? DirectRoutes;
        internal double Paid, Earned, Receive, Liquefy, Wholesale, IslandShare;
        internal double PipelineCapacity;
        internal RegionalPower? Profile;
        internal double[]? GenerationWeights, LoadWeights;
        internal double IslandGenerationShare;
        internal double GridOutput => Output[4] * (1 - IslandGenerationShare);
        internal double GridDemand => Need[4] * (1 - IslandShare);
        internal Dictionary<string, double>? WindWeights;
        internal double Reservoir, PriceCap;
        internal GasTerminalProject? Terminal;
        internal int TerminalPressure;
        internal HydroBasin[]? Basins;
        internal readonly double[] Afloat = new double[4];
        internal readonly double[] Overdue = new double[4];
        internal double AtSea => Afloat[1];
        internal double Lng, Sent, Fees, Quota, Compliance, Temperature, Runoff, Fx, Efficiency,
            Welfare, Green, Finance, Gdp, Investment, Industry, Wealth, Technology, Weather, BaseOil;
        internal string? Accident;
        internal double Balance(int k) => Opening[k] + Output[k] + Imports[k] - Exports[k];
        internal double Available(int k) => Math.Max(0, Balance(k) - Need[k] - Target[k]);
    }

    // Additional days of storage sought after a disruption. Use only the
    // preceding fuel ledger and past purchases. The increment is an unfunded
    // target until a supplier actually ships and a port accepts the fuel.
    internal static double Precaution(FuelBook fuel, double concentration, double finance)
    {
        if (fuel.Demand <= 0) return 0;
        var dependence = Math.Clamp(1 - fuel.Production / fuel.Demand, 0, 1);
        var shortage = Math.Clamp(1 - fuel.Used / fuel.Demand, 0, 1);
        var draw = Math.Clamp(fuel.Released / fuel.Demand, 0, 1);
        var risk = Math.Clamp(shortage + .5 * draw, 0, 1);
        return 12 * dependence * risk * (.5 + .5 * concentration) * Math.Clamp(finance, 0, 1);
    }

    internal static string CargoType(int k) => k switch { 0 => "oil", 1 => "lng", 2 => "coal", _ => "products" };

    internal PowerSystem Close(WorldState world, DateOnly month, double[] flows, MaritimeTrade? shipping,
        ImmutableArray<WorldEvent>.Builder events, TransportFuel[]? transport = null, CustomsMonth? customs = null,
        PowerConstruction? pending = null, CalibrationParameters? parameters = null, Action<PlantMonth>? observePlants = null)
    {
        var construction = pending ?? new PowerConstruction();
        var before = world.Power?.Prices ?? [1, 1, 1, 1, 1];
        var books = new Dictionary<string, Book>(StringComparer.Ordinal);
        var producers = OrganizationPolicy.Roster(_scenario, world, "OPEC");
        // Median of members' preferred utilisation. Fiscal pressure favours greater production.
        var proposals = world.Countries.Where(c => producers.Contains(c.Id)).Select(c =>
            .90 + .16 * (before[0] - 1) + .04 * (c.EconomyReport?.Funding?.Stress ?? 0)
            - .02 * (1 - (c.GovernmentSupport / 100))).Order().ToArray();
        var wars = WarCoalition.HostilePairs(world.Security);
        var dependency = (world.CivilTransport?.Maritime?.Passages ?? [])
            .SelectMany(p => p.Channel?.Exposure ?? []).Where(e => e.Share > .35 && e.CargoUsd > 1)
            .GroupBy(e => e.Country).ToDictionary(g => g.Key, g => g.Max(e => e.Share));
        var opening = month == _scenario.Start ? OpeningPurchases(month) : null;
        var quota = proposals.Length < 2 ? 0 : Math.Clamp(proposals[proposals.Length / 2], .72, 1);
        foreach (var (index, country) in _scenario.Countries.Index())
        {
            if (!_scenario.EnergyOrigins.TryGetValue(country.Id, out var origin)) continue;
            var b = new Book(country, origin, world.Power?.Countries.GetValueOrDefault(country.Id), index, construction) { ObservePlants = observePlants };
            if (b.Old == null && opening?.GetValueOrDefault(b.Id) is { } contracts) b.Contracts.AddRange(contracts);
            Prepare(b, world, wars, world.Countries[index], month, before, producers.Contains(b.Id) ? quota : 0, events, transport?[index] ?? default, parameters ?? CalibrationParameters.Default);
            for (var k = 0; k < 4; k++)
            {
                // Exposed importers buy a buffer on the same market as ordinary fuel.
                if (b.Output[k] < b.Need[k] && dependency.TryGetValue(b.Id, out var share))
                    b.Target[k] += .35 * share * (b.Need[k] - b.Output[k]);
                // Older saves record just the aggregate LNG on its way.
                // A standalone power market can also run without port history.
                if (shipping != null && world.CivilTransport?.Maritime?.Afloat != null)
                {
                    var carry = shipping.Transit(CargoType(k), b.Id);
                    b.Imports[k] = carry.Landed(0);
                    b.Afloat[k] = carry.Closing;
                    b.Overdue[k] = carry.Closing;
                }
                else b.Imports[k] = k == 1 ? b.Old?.AtSea ?? 0 : b.Old?.Fuels[k].InTransit ?? 0;
            }
            books.Add(b.Id, b);
        }
        SettleFuel(books, world, month, wars);
        var disputes = BilateralDiplomacy.IndexDisputes(world.Security?.Disputes ?? [], new HashSet<string>());
        var bans = EnergyRestrictions(world, month);
        bool Permitted(string a, string b)
        {
            var key = BilateralDiplomacy.Key(a, b);
            if (wars.Contains(key) || bans.GetValueOrDefault((a, b)) > 0 || bans.GetValueOrDefault((b, a)) > 0 ||
                TradeAccess.Fraction(a, b, month, TradeSector.Energy, world.Security) < 1 ||
                TradeAccess.Fraction(b, a, month, TradeSector.Energy, world.Security) < 1 ||
                TradeAccess.Fraction(a, b, month, TradeSector.Payments, world.Security) < 1 ||
                TradeAccess.Fraction(b, a, month, TradeSector.Payments, world.Security) < 1) return false;
            var relations = BilateralDiplomacy.Score(a, b, null, disputes.GetValueOrDefault(key),
                world.Security?.DiplomaticRelations, key);
            var worst = Math.Min(relations.FromFirst, relations.FromSecond);
            if (worst < -25) return false;
            return worst >= 20 || _scenario.Countries[books[a].Index].Access?.Embargo != b &&
                _scenario.Countries[books[b].Index].Access?.Embargo != a;
        }
        var network = OpenNetwork(books, month, AutonomousNetwork ? Permitted : null);
        if (AutonomousNetwork)
        {
            DevelopTerminals(books, world, shipping, Permitted);
            network = DevelopCorridors(books, network, month, Permitted);
        }
        var prices = new double[5];
        for (var k = 0; k < 5; k++)
        {
            var supply = books.Values.Sum(b => b.Output[k]);
            var demand = books.Values.Sum(b => b.Need[k]);
            var cover = books.Values.Sum(b => b.Opening[k]) / Math.Max(.001, books.Values.Sum(b => b.Target[k]));
            var imbalance = 1 - supply / Math.Max(.001, demand);
            var target = 1 + 2.8 * imbalance + (k == 4 ? 0 : .35 * (1 - cover));
            prices[k] = Math.Clamp(.84 * before[k] + .16 * target, .45, 3.5);
            foreach (var b in books.Values) b.Prices[k] = prices[k];
            Trade(k, books, flows, shipping, world, disputes, wars, month, prices[k], network, customs, bans);
            if (k == 4) break;
            foreach (var b in books.Values)
            {
                var used = Math.Min(b.Need[k], Math.Max(0, b.Balance(k)));
                var stock = Math.Max(0, b.Balance(k) - used);
                b.Fuels[k] = new(b.Opening[k], b.Output[k], b.Imports[k], b.Exports[k], b.Need[k], used, stock,
                    b.Need[k] > 0 ? stock * DateTime.DaysInMonth(month.Year, month.Month) / b.Need[k] : 0,
                    b.Deposit[k], b.Discovery[k], b.Capacity[k], b.Target[k],
                    Math.Max(0, Math.Min(b.Opening[k], b.Target[k]) - stock), b.Afloat[k])
                {
                    Wells = b.Old?.Fuels[k].Wells
                };
                if (k == 0) b.Output[3] = used * .92;
                if (k == 3) Dispatch(b);
            }
        }
        SaveNetwork(books, network);
        var result = new PowerSystem(month, books.ToDictionary(x => x.Key, x => Settle(x.Value, month, events)), prices);
        // Isolated energy scenarios have no macroeconomic payment stage.
        if (pending == null) construction.Settle(result);
        return result;
    }

    internal static double OpeningProducts(EnergyOrigin origin) =>
        Math.Max(0, origin.Use[0] - origin.Generation[2] / Conversion[2]) * .92 / 12;

    // Normalised monthly river flow. Only the weather anomaly persists into the next month.
    internal static double Flow(int month) =>
        ((ReadOnlySpan<double>)[.60, .55, .60, .74, .94, 1.25, 1.55, 1.60, 1.48, 1.16, .86, .67])[month - 1];

    internal static (double Temperature, double Runoff) Weather(int seed, DateOnly month, string country, PowerAccount? old)
    {
        var temperature = (RandomEventCalendar.Sample(seed, month, "power-temperature", country) - .5) * 7;
        var rain = RandomEventCalendar.Sample(seed, month, "runoff", country);
        return (temperature, Math.Clamp(.72 * (old?.Runoff ?? 1) + .28 * (.55 + .9 * rain) - .012 * temperature, .45, 1.4));
    }

    private void Prepare(Book b, WorldState world, IReadOnlySet<string> wars, CountryState state, DateOnly month, double[] prices, double quota,
        ImmutableArray<WorldEvent>.Builder events, TransportFuel transport, CalibrationParameters parameters)
    {
        var d = b.Country;
        var old = b.Old;
        var opening = b.Origin;
        var money = _currency[d.CurrencyId];
        var currency = _scenario.Currencies[money].UnitsPerDollar;
        b.Fx = Math.Clamp(world.Currencies[money].UnitsPerDollar / currency, .4, 3);
        var population = d.Regions.Sum(r => (double)r.Population);
        var residents = Math.Clamp((state.Development?.Observation.Population ?? population) / population, .1, 10);
        var output = d.Regions.Sum(r => r.MonthlyOutputMillions);
        b.Gdp = Math.Max(.001, d.Regions.Sum(r => world.Regions[_regions[r.Id]].RealOutput) / currency);
        var income = Math.Clamp(b.Gdp * currency / output / residents, .3, 5);
        b.Wealth = Math.Clamp(output * 12e6 / currency / population / 32000, .03, 1);
        b.Technology = Math.Clamp(d.Regions.Sum(r => r.Population * world.Regions[_regions[r.Id]].Technology /
            Math.Max(.1, r.OpeningTechnology)) / population, .4, 4);
        b.Industry = d.Regions.Sum(r => r.MonthlyOutputMillions * r.IndustrialShare) / output;
        var policy = new CabinetMandate(state).Utilities();
        b.Green = Math.Clamp(policy.Environment / 100 + .18 * state.Effect("Clean energy"), 0, 1);
        b.Welfare = state.Institutions?.HasState == false ? 0 : policy.Welfare / 100;
        var annual = state.EconomyReport is { History.Length: > 0 } report
            ? EconomicFinance.AnnualNominal(report.History, output) : 12 * output;
        b.Finance = Math.Clamp((1 - (state.EconomyReport?.Funding?.Stress ?? 0) * .55) /
            (1 + Math.Max(0, state.Debt / Math.Max(.001, annual) - .6) * .5), .18, 1);
        var price = old?.Price ?? 1;
        b.Efficiency = Math.Min(1.95, (old?.Efficiency ?? 1) * (1 + parameters.PowerEfficiencyGain * b.Finance *
            (.3 + b.Green + .4 * Math.Max(0, price - 1)) * Math.Sqrt(b.Technology)));
        double Draw(string key) => RandomEventCalendar.Sample(_scenario.EventSeed, month, key, b.Id);
        var latitude = d.Regions.Sum(r => r.Latitude * r.Population) / population;
        var winter = Math.Cos((month.Month - 1) * Math.PI / 6) * Math.Clamp(latitude / 55, -1, 1);
        var development = EconomicHistory.Development(b.Id);
        var monsoon = development?.Monsoon == true;
        double River(DateOnly at)
        {
            var wet = SeasonalClimate.Monsoon(_scenario.EventSeed, at, b.Id);
            return monsoon ? Flow(at.Month) * (1 + .35 * wet) : 1 + .9 * wet;
        }
        var weather = old != null ? old with { Runoff = old.Runoff / River(month.AddMonths(-1)) } : old;
        (b.Temperature, b.Runoff) = Weather(_scenario.EventSeed, month, b.Id, weather);
        b.Runoff *= River(month);
        var heat = Math.Max(0, winter - .12 * b.Temperature);
        var cooling = Math.Max(0, .35 - winter + .10 * b.Temperature);
        var seasonal = d.Regions[0].HouseholdEnergySeason?[month.Month - 1] ?? (1 + .19 * heat + .1 * cooling - .085);
        var scale = residents * Math.Pow(income, .42) / b.Efficiency / Math.Pow(price, .10);
        var demand = Atlas.NetImports.TryGetValue(b.Id, out var net) ? opening.Generation.Sum() + net : opening.Demand;
        // Reconcile gross generation with UCTE net exchange, allowing for
        // seasonal demand and station use in the opening calibration.
        var normalisation = b.Id switch { "POL" => .938, "DEU" => .9955, "CZE" => .98, "SVK" => .987, _ => 1 };
        var baseLoad = demand / 12 * scale * normalisation;
        var exporter = ExporterProfile.For(b.Id);
        var elapsed = (month.Year - _scenario.Start.Year) * 12 + month.Month - _scenario.Start.Month;
        // Delayed electrification of industry and households. The opening
        // intensity gap shrinks as per-capita use approaches a mature grid.
        if (elapsed > 60 && _scenario.GlobalCalibration)
        {
            var perHead = demand * 1e9 / Math.Max(1, population);
            var gap = Math.Clamp(1 - perHead / 3650, 0, 1);
            var progress = 1 - Math.Exp(-(elapsed - 60) / 204d);
            var investment = Math.Clamp((state.Development?.InvestmentShare ?? 0) / .2, 0, 1);
            var industrial = Math.Clamp((b.Industry - .15) / .35, 0, 1);
            baseLoad *= 1 + gap * progress * investment * (.51 + .64 * industrial + .33 * Math.Max(0, income - 1));
        }
        if (EconomicHistory.Emerging(b.Id) is { ElectricityGrowth: > 0 } loadGrowth)
        {
            var access = Math.Max(0, (state.Development?.Rural?.Electricity ?? 0) - (RuralProfile.For(b.Id)?.Electricity ?? 0));
            baseLoad *= 1 + loadGrowth.ElectricityGrowth * Math.Clamp((elapsed - 5) / 12d, 0, 5) + .28 * access;
        }
        if (b.Id == "ZAF") baseLoad *= 1 + .003 * Math.Clamp((elapsed - 5) / 12d, 0, 5);
        if (b.Id is "BWA" or "NAM") baseLoad *= 1 + .036 * Math.Clamp((elapsed - 5) / 12d, 0, 5);
        if (b.Id == "IND") baseLoad *= 1 + .017 * Math.Clamp(elapsed / 12d, 0, 5);
        if (exporter != null)
        {
            // Industrial electrification and summer cooling above the generic income response.
            var expansion = Math.Clamp(elapsed / 12d, 0, 5);
            // After the opening expansion, downstream industry and cooling
            // still electrify. Slow the uptake as the market matures and
            // constrain it by financed investment, without promising supply.
            if (elapsed > 60 && _scenario.GlobalCalibration)
            {
                var funded = Math.Clamp((state.Development?.InvestmentShare ?? 0) / .20, 0, 1);
                expansion += 8 * (1 - Math.Exp(-(elapsed - 60) / 144d)) * funded;
            }
            baseLoad *= 1 + exporter.ElectricityGrowth * expansion;
            if (exporter.Gulf) seasonal += .34 * (cooling - .35);
        }
        b.IslandShare = d.Regions.Where(r => Atlas.Islands.Contains(r.Id)).Sum(r =>
            .48 * r.Population / population + .52 * r.MonthlyOutputMillions / output);
        // After a partition the original state totals no longer describe the country.
        if (Atlas.Regional.TryGetValue(b.Id, out var profile) &&
            d.Regions.Count(r => profile.Mix.ContainsKey(r.Id)) == profile.Mix.Count)
            b.Profile = profile.MonthlyDemand is { } monthly ? profile with { Demand = monthly[month.Month - 1] } : profile;
        var industry = Math.Clamp(.22 + .55 * b.Industry, .2, .60);
        b.Sectors[0] = baseLoad * industry * Math.Pow(income, .15);
        b.Sectors[1] = baseLoad * .035 * (1 + .18 * (1 - b.Runoff));
        // The benchmark includes irrigation at normal flow. Meter only the
        // change, so the survey doesn't create a second bill for the same pump.
        if (b.Index < _normalPumping.Length && state.Primary is { } rural)
            b.Sectors[1] = IrrigationModel.FarmPower(b.Sectors[1], baseLoad, _normalPumping[b.Index], rural.Pumping);
        b.Sectors[2] = baseLoad * .025 * Math.Sqrt(b.Technology);
        b.Sectors[3] = baseLoad * .27 * Math.Clamp(seasonal + .03 * (heat + cooling - .8), .65, 1.65);
        b.Sectors[4] = baseLoad * (.67 - industry) * (1 + .05 * (cooling - .5));
        b.Sectors[0] += baseLoad * d.Regions.Sum(r => r.Population *
            (world.Regions[_regions[r.Id]].Community?.Resilience?.ElectricityShare ?? .11 * (exporter?.Desalination ?? 0))) / population;
        if (development != null)
        {
            if (RuralProfile.For(b.Id)?.Electricity is > 0 and { } initial && state.Development?.Rural?.Electricity is { } access)
                b.Sectors[3] *= Math.Pow(Math.Clamp(access / initial, .5, 4), .8);
            var connection = state.Progress?.Industry is { Sector: "Hydropower" } plant ? plant.OperatingShare :
                Math.Clamp(elapsed / 48d, 0, 1);
            b.Sectors[0] += development.IndustrialLoad / 12 * connection * Math.Pow(income, .5);
        }
        // Equipment commissioned at the preceding close reduces the
        // industrial load. Household demand and available generation are unchanged.
        var saved = d.Regions.Sum(r => r.MonthlyOutputMillions * r.IndustrialShare *
            (world.Regions[_regions[r.Id]].Accounts?.IndustrialEnergySaving ?? 0));
        if (saved > 0 && b.Industry > 0) b.Sectors[0] *= 1 - saved / (b.Industry * output);
        b.Need[4] = b.Sectors.Sum();
        b.Weather = .08 * (heat + cooling - .85) + .2 * (1 - b.Runoff) * opening.Generation[4] / Math.Max(.001, opening.Demand);
        if (Draw("energy-incident") < .00024 * (2 - b.Wealth) * Math.Clamp(Math.Sqrt(opening.Demand / 60), .25, 4))
        {
            b.Accident = d.Regions.MaxBy(r => r.EnergyProduction + r.MonthlyOutputMillions * .0001)!.Id;
            events.Add(new($"power-fault-{b.Id}-{month:yyyyMM}", "EnergyAccident", month.AddMonths(1), b.Id, b.Accident,
                "Industrial energy accident", "Emergency shutdowns reduced available capacity and required repairs.", null));
        }
        var wind = Draw("wind");
        if (EconomicHistory.Northern(b.Id) || b.Id is "DEU" or "NLD" or "BEL")
            wind = .55 * RandomEventCalendar.Sample(_scenario.EventSeed, month, "wind", "North Sea") + .45 * wind;
        if (b.Id == "DNK" && b.Profile is { } windMap)
        {
            var weights = windMap.Mix.ToDictionary(r => r.Key, r => r.Value[5] *
                (.80 + .40 * RandomEventCalendar.Sample(_scenario.EventSeed, month, "regional-wind", r.Key)));
            var sum = weights.Values.Sum();
            if (sum > 0)
            {
                b.WindWeights = weights.ToDictionary(r => r.Key, r => r.Value / sum);
                wind = Math.Clamp(wind + .6 * (sum - 1), 0, 1);
            }
        }
        if (b.Id is "NOR" or "SWE")
        {
            // Reservoirs can shift production between months but cannot create
            // additional water. Carry unused inflow forward in TWh.
            var inflow = opening.Generation[4] / 12 * b.Runoff;
            var reserve = old?.ReservoirTwh ?? 0;
            var store = Math.Min(.07 * inflow, Math.Max(0, wind - .5) * .2 * inflow);
            var release = Math.Min(reserve, Math.Max(0, .5 - wind) * .32 * inflow);
            b.Reservoir = Math.Clamp(reserve + store - release, 0, opening.Generation[4] * .18);
            if (inflow > 0) b.Runoff *= 1 + (reserve - b.Reservoir) / inflow;
        }
        var petroleum = state.EconomyReport?.Petroleum;
        b.PriceCap = petroleum?.PriceCap ?? 0;
        if (b.Id == "VEN" && opening.Generation[4] > 0)
        {
            // Store wet-season excess and draw on it in drought. Opening water is a stock.
            var normal = opening.Generation[4] / 12;
            var reserve = old?.ReservoirTwh ?? 1.2 * normal;
            var inflow = normal * b.Runoff;
            var release = Math.Min(reserve, Math.Max(0, normal - inflow) * .85);
            var store = Math.Min(Math.Max(0, 3 * normal - reserve), .8 * Math.Max(0, inflow - normal));
            b.Reservoir = reserve + store - release;
            b.Runoff = (inflow + release - store) / normal;
        }
        b.Nuclear = Learn(b, state, world.Security?.NuclearAffairs?.Countries.GetValueOrDefault(d.Id)?.Programme);
        Invest(b, month, prices, winter, wind, world, wars, parameters.GridPlanning, events);
        // Split primary demand into power station fuel and direct end uses, then refine crude once.
        var fuel = new[] { 2, 1, 0 };
        for (var k = 0; k < 3; k++)
        {
            var i = fuel[k];
            var direct = Math.Max(0, opening.Use[k] - opening.Generation[i] / Conversion[i]) / 12;
            // New distribution connections follow completed gas projects.
            // Commissioned capacity alone is not a request for fuel. Only
            // direct consumers switch, plants are counted by dispatch below.
            if (k == 1 && old is { GasBuildMonths: > 0 } && exporter != null)
            {
                var connected = b.Id switch
                {
                    "IRN" => .54,
                    "EGY" => .78,
                    "SAU" => .13,
                    "UZB" => .05,
                    _ => 0
                };
                var stages = Math.Floor(old.GasBuildMonths / PowerConstruction.TrainMonths) / 4;
                direct *= 1 + connected * stages * Math.Clamp((elapsed - 10) / 36d, 0, 1);
            }
            // The Brazil-Bolivia pipeline opened access to gas for new
            // industrial customers. Supply still competes through the network.
            if (_scenario.ReferenceExperiment && _scenario.GlobalCalibration && k == 1 && b.Id == "BRA")
                direct *= 1 + .85 * Math.Clamp((elapsed - 60) / 96d, 0, 1);
            // Recovered district heat displaces boiler gas, without a second
            // electricity credit. Missing fuel reduces the next month's recovery.
            if (k == 1 && b.Id is "DNK" or "FIN" or "SWE")
            {
                var thermal = (old?.Plants ?? b.Plants).Take(2).Sum(p => p.Output);
                direct -= Math.Min(.25 * direct, .18 * thermal * Math.Max(0, winter));
            }
            var domesticPrice = k == 1 ? old?.RetailGas ?? prices[k] : prices[k];
            b.Need[k] = direct * scale * Math.Pow(domesticPrice, -.16) * (k == 1 ? 1 + .18 * winter : 1)
                + b.Plants[i].Output / Conversion[i];
        }
        // The primary oil series includes refining losses. Only end use is expressed in products.
        var boilerOil = b.Plants[2].Output / Conversion[2];
        // Replace the implicit opening road/rail/river component in end use.
        var products = Math.Max(0, b.Need[0] - boilerOil) * .92 *
            (1 + .055 * b.PriceCap + .03 * (petroleum?.Informal ?? 0));
        var implicitTransport = transport.Reference * scale * Math.Pow(prices[0], -.16);
        b.Need[3] = boilerOil + Math.Max(0, products - implicitTransport) + transport.Demand;
        if (opening.EstimatedFuels && opening.Extraction[1] == 0 && _paths[(1, b.Id)].Length == 0 &&
            old?.Lines?.Any(l => l.Carrier == 1 && l.Capacity > 0) != true &&
            !HasReceivingTerminal(b, month))
        {
            // Residual primary use was imputed without evidence of gas access.
            var gasForPower = b.Plants[1].Output / Conversion[1];
            b.Need[3] += Math.Max(0, b.Need[1] - gasForPower);
            b.Need[1] = gasForPower;
        }
        b.BaseOil = opening.Use[0] / 12;
        var refinery = Math.Min(b.BaseOil * 1.05 + opening.Extraction[0] * .012,
            b.BaseOil * (.45 + .62 * Math.Sqrt(b.Wealth)) + opening.Extraction[0] * .02);
        var hub = b.Id is "SGP" or "NLD" or "KOR" or "IND" or "BEL" or "ITA" or "USA";
        if (hub) refinery = Math.Max(refinery, b.BaseOil * 1.15);
        if (opening.Extraction[0] == 0 && (opening.Use[0] < 20 || _paths[(0, b.Id)].Length == 0 &&
            !(_scenario.CivilTransport?.Terminals ?? []).Any(t => t.Mode == "port" && d.Regions.Any(r => r.Id == t.RegionId))))
            refinery = 0;
        var installed = old?.Fuels[3].Capacity ?? Atlas.Refineries.GetValueOrDefault(b.Id, refinery * 12) / 12;
        b.Capacity[3] = installed <= 0 ? 0 : installed + .005 * b.Finance * Math.Max(0, b.Need[3] * 1.12 - installed);
        var excess = Math.Max(0, (old?.Fuels[3].Closing ?? 0) - b.Need[3] * (1.3 + .5 * b.Wealth));
        var feed = b.Need[3] / .92 + opening.Extraction[0] * .009 + (hub ? b.BaseOil * .10 : 0);
        if (Atlas.Refineries.ContainsKey(b.Id))
            feed = Math.Max(feed, b.Capacity[3] * .83 - excess / .92);
        b.Need[0] = Math.Min(b.Capacity[3] * (b.Accident is null ? 1 : .55), Math.Max(0, feed - excess / .92));
        b.Need[0] *= petroleum?.RefineryYield ?? 1;
        foreach (var t in Atlas.Terminals)
        {
            if (t.Country != b.Id || month.Year < t.Year) continue;
            var cap = t.Annual / 12 * (AutonomousNetwork ? 1 : Math.Min(3, 1 + .045 * (month.Year - t.Year)));
            if (t.Export && exporter is { GasExpansion: > 0 })
            {
                var trains = Math.Floor((old?.GasBuildMonths ?? 0) / PowerConstruction.TrainMonths);
                b.Liquefy = t.Annual / 12 + trains * opening.Extraction[1] / 12 * exporter.GasExpansion / 4;
            }
            else if (t.Export) b.Liquefy = cap;
            else b.Receive = cap;
        }
        if (AutonomousNetwork && old != null)
        {
            foreach (var site in old.TerminalSites ?? [])
            {
                b.Receive += site.Receive;
                b.Liquefy += site.Liquefy;
            }
            b.Receive = Math.Max(b.Receive, old.LngImportCapacity);
            b.Liquefy = Math.Max(b.Liquefy, old.LngExportCapacity);
        }
        b.Lng = Math.Max(b.Receive, b.Liquefy);
        for (var k = 0; k < 4; k++)
        {
            var days = k switch { 0 => 26 + 55 * b.Wealth, 1 => 14 + Math.Abs(latitude) * .62, 2 => 45, _ => 18 + 14 * b.Wealth };
            if (k == 3 && IslandEconomy.For(b.Id) is { } island) days = island.FuelDays;
            // Accumulate before winter and draw down in the heating season.
            var target = days / 30 * b.Need[k];
            if (k == 1) target = days / 30 * opening.Use[k] / 12 * scale *
                Math.Clamp(1 + .5 * Math.Cos((month.Month - 10) * Math.PI / 6) * latitude / 50, .4, 1.6);
            // Cycling a CHP plant off for a windy month does not empty
            // its coal yard. Keep a working stock based on annual burn.
            if (k == 2 && b.Id is "DNK" or "FIN" or "SWE")
                target = Math.Max(target, 2 * opening.Use[k] / 12 * scale);
            if (b.Id is "JPN" or "KOR" && k is 1 or 2)
                target = Math.Max(target, opening.Use[k] / 12 * scale * (k == 1 ? 1.25 : 2.4));
            if (old != null)
                target += b.Need[k] * Precaution(old.Fuels[k], old.Concentration, b.Finance) / 30;
            b.Target[k] = b.Need[k] > 0 || k == 2 ? target : 0;
            b.Opening[k] = old?.Fuels[k].Closing ?? b.Target[k];
            if (k == 3) break;
            var baseline = opening.Extraction[k] / 12;
            var observed = k switch { 0 => opening.OilReserves, 1 => opening.GasReserves, _ => null };
            var reserves = old?.Fuels[k].Deposit ?? observed ?? baseline * (k == 2 ? 1320 : 480) * (.6 + Draw("geology-" + k));
            var effort = b.Finance * Math.Min(2, prices[k]);
            b.Discovery[k] = Draw("exploration-" + k) < .024 * effort ? baseline * 18 * Draw("field-" + k) : 0;
            var project = k == 0 && state.Progress?.Industry is { Sector: "Oil" } field ? field : null;
            var fields = _scenario.GlobalCalibration && _scenario.ReferenceExperiment && project == null
                ? FieldDevelopment.For(b.Id, k, month, baseline, effort) : default;
            b.Discovery[k] += (project?.NewDepositTwh ?? 0) + fields.Deposit;
            if (parameters.FieldAppraisal > 0 && k is 0 or 1 && _scenario.GlobalCalibration &&
                observed > 0 && project == null && fields == default)
                b.Discovery[k] += FieldDevelopment.Appraisal(baseline, reserves, effort, b.Technology, elapsed, parameters.FieldAppraisal);
            reserves += b.Discovery[k];
            var months = (month.Year - _scenario.Start.Year) * 12 + month.Month - _scenario.Start.Month;
            var expansion = k == 0 && project is null && reserves > baseline * 60 && baseline > 0
                ? .025 * (d.OpeningDemand?.OilExpansion ?? 0) * Math.Min(1, effort)
                    * Math.Clamp(months / 12d, 0, 1) * Math.Clamp(2 - months / 36d, 0, 1)
                : 0;
            if (exporter != null && k == 0 && project == null)
                expansion = exporter.OilGrowth / 12 * Math.Clamp((72 - elapsed) / 12d, 0, 1) *
                    (exporter.OilGrowth > 0 ? Math.Min(1, effort) : 1);
            if (k == 1 && exporter is { GasExpansion: > 0 } && baseline > 0 && reserves > baseline * 60 &&
                (old?.GasBuildMonths ?? 0) < PowerConstruction.ProgrammeMonths && prices[k] > .55)
            {
                // Four stages. Investment competes with grid and plant orders.
                var addition = baseline * 1.12 * exporter.GasExpansion / 4;
                b.Construction.GasAdditions[b.Id] = addition;
                b.Investment += addition * (b.Liquefy > 0 ? 180 : 90) / PowerConstruction.TrainMonths *
                    Math.Min(1, PowerConstruction.ProgrammeMonths - (old?.GasBuildMonths ?? 0));
            }
            // The profile of a mature field already includes its decline.
            // Avoid applying a second generic five-year decline to the same wells.
            var depletionMonths = k == 0 && project == null && exporter is { OilGrowth: < 0 } ? 12 : 60;
            var wellCapacity = old?.Fuels[k].Capacity ?? baseline * 1.12;
            // Size depletion pressure against today's wells after a field has
            // contracted. The original, larger flow would keep penalising it.
            var rate = k < 2 ? Math.Min(baseline, wellCapacity) : baseline;
            var depletion = reserves < rate * depletionMonths ? .01 : 0;
            b.Capacity[k] = Math.Min(reserves, (project?.AddedCapacity ?? 0) + fields.Capacity + wellCapacity *
                (Math.Clamp(1 + .003 * (effort - .87) - depletion, .985, 1.004) + expansion - fields.Decline));
            if (k == 0 && petroleum != null)
                b.Capacity[k] *= 1 - .007 * (1 - petroleum.Maintenance);
            var extraction = b.Capacity[k] * Math.Clamp(.92 + parameters.ExtractionPriceResponse * (prices[k] - 1), .65, 1);
            if (k == 0 && petroleum != null)
            {
                var profitable = Math.Clamp(FuelValue(0, prices[k]) / Math.Max(.01, 1.2 * petroleum.UnitCost), .35, 1);
                extraction *= profitable * (petroleum.StrikeMonths > 0 ? .46 : 1) *
                    (1 - .28 * petroleum.GridStress - .18 * (1 - petroleum.Expertise) -
                        .21 * (1 - petroleum.DiluentCoverage) - .08 * (1 - petroleum.Maintenance));
            }
            if (k == 0 && quota > 0)
            {
                b.Quota = b.Capacity[k] * quota;
                b.Compliance = Math.Clamp(.55 + .38 * b.Finance - .12 * Draw("quota"), 0, 1);
                extraction -= Math.Max(0, extraction - b.Quota) * b.Compliance;
            }
            b.Output[k] = Math.Min(extraction * (b.Accident is null ? 1 : .8),
                Math.Max(0, b.Need[k] + b.Target[k] + b.Capacity[k] * 1.5 - b.Opening[k]));
            b.Deposit[k] = reserves - b.Output[k];
            if (k is 0 or 1 && old != null && project == null && fields.Capacity == 0 &&
                (k != 1 || !b.Construction.GasAdditions.ContainsKey(b.Id)))
            {
                b.Investment += b.Construction.ScheduleWells(b.Id, k, old.Fuels[k], baseline, b.Capacity[k],
                    b.Deposit[k], prices[k], b.Gdp, state.Development?.InputCoverage ?? 1);
            }
        }
    }
}
