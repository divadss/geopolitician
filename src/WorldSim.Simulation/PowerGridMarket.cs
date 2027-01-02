using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    private static int BuildMonths(int type) => type switch { 3 => 84, 4 => 54, 5 or 6 => 12, _ => 30 };

    internal static double FuelCoverage(int type, FuelBook[]? fuels, bool gasAccess)
    {
        if (type >= 3) return 1;
        if (type == 1 && !gasAccess) return 0;
        var fuel = fuels?[type switch { 0 => 2, 1 => 1, _ => 3 }];
        return fuel is { Demand: > 0 } ? Math.Clamp(fuel.Used / fuel.Demand, 0, 1) : 1;
    }

    internal static double DependableOutput(int type, GeneratorFleet plant, double coverage)
    {
        // Include committed projects once in the plan. Only settled capacity can dispatch.
        var maintenance = Math.Min(.85, .32 * plant.MaintenanceBacklog + .018 + .035 * plant.Age / Life[type]);
        return (plant.Capacity * (1 - maintenance) + plant.Building * .982) * coverage;
    }

    internal static double DemandForecast(PowerPoint[]? history, int months)
    {
        // Compare whole years to avoid extrapolating a winter peak into a building boom.
        if (history is not { Length: >= 24 }) return 1;
        var previous = history.TakeLast(24).Take(12).Sum(h => h.Demand);
        if (previous <= 0) return 1;
        var annual = history.TakeLast(12).Sum(h => h.Demand) / previous;
        return Math.Pow(Math.Clamp(annual, 1, 1.06), Math.Min(3, months / 12d));
    }

    internal static double ExportBottleneck(PowerGrid? grid, double unmet, double spilled)
    {
        if (grid is not { Capacity: > 0, NetIn: < 0 } || -grid.NetIn < .98 * grid.Capacity) return 0;
        // Reinforce the sending side only if usable power is stranded while
        // customers elsewhere go short. Construction still requires investment.
        var excess = Math.Max(0, grid.Generation - grid.Demand - grid.Lost + grid.NetIn);
        return Math.Min(excess, Math.Min(unmet, spilled));
    }

    // Isolated grids cannot cover repeated generation deficits through a
    // neighbouring network. Compare the energy delivered over a full year
    // with local load. One bad month alone does not justify a new fleet.
    internal static double IslandDeficit(PowerPoint[]? history)
    {
        if (history is not { Length: >= 12 }) return 0;
        var load = 0d;
        var missing = 0d;
        for (var i = 1; i <= 12; i++)
        {
            load += history[^i].Demand;
            missing += Math.Max(0, history[^i].Demand - history[^i].Generation);
        }
        return load > 0 ? Math.Clamp((missing / load - .10) / .30, 0, 1) : 0;
    }

    // Wind and solar share installers and grid connections. A project
    // ties up its share of the pipeline until the last funded instalment.
    internal static double ConnectionRoom(double target, double committed, double years, double technology,
        double green, double shortage)
    {
        var maturity = Math.Clamp(years / 30, 0, 1);
        var rate = (.012 + .045 * maturity * maturity) * (.6 + green) * Math.Sqrt(technology);
        return Math.Max(0, target * Math.Min(.084, rate + .20 * shortage) - committed);
    }

    // A firm supply contract can defer some domestic construction.
    // Spot deals, interrupted service and the uncontracted share of
    // a line cannot provide the same assurance as a paid reservation.
    internal static double FirmCapacity(string buyer, IReadOnlyList<EnergyContract> deals, EnergyLine[]? lines,
        IReadOnlySet<string> wars, DateOnly month, double target, double outageRisk, bool opening,
        double outageAllowance = 0, SecurityState? security = null)
    {
        double reserved = 0;
        for (var i = 0; i < deals.Count; i++)
        {
            var c = deals[i];
            if (c.Carrier != 4 || c.Mode != "grid" || c.Minimum <= 0 ||
                c.Months <= (opening ? 0 : 1) ||
                wars.Count > 0 && wars.Contains(BilateralDiplomacy.Key(buyer, c.Supplier))) continue;
            var available = opening ? c.Minimum : 0;
            if (!opening && lines != null)
            {
                foreach (var line in lines)
                    if (line.Carrier == 4 && (line.A == buyer && line.B == c.Supplier || line.B == buyer && line.A == c.Supplier))
                        available += line.Capacity;
                // Two contracts can survive a territorial transfer on
                // the same line. Earlier tranches already used this room.
                for (var j = 0; j < i && available > 0; j++)
                    if (deals[j] is { Carrier: 4, Mode: "grid", Months: > 1, Minimum: > 0 } earlier &&
                        earlier.Supplier == c.Supplier)
                        available -= earlier.Minimum;
            }
            if (available <= 0) continue;
            reserved += Math.Min(c.Minimum, available) * TradeAccess.Fraction(c.Supplier, buyer, month, TradeSector.Energy, security);
        }
        // A supply interruption already raises the local reserve margin. Only
        // the uncovered part of the same risk should call for additional plant.
        var firm = Math.Min(.48 * target, reserved);
        var exposed = firm * Math.Clamp(4 * outageRisk, 0, 1);
        return firm - Math.Max(0, exposed - outageAllowance);
    }

    private void Invest(Book b, DateOnly month, double[] prices, double winter, double wind, WorldState world,
        IReadOnlySet<string> wars, double gridPlanning, ImmutableArray<WorldEvent>.Builder events)
    {
        var old = b.Old;
        var years = Math.Max(0, month.Year - _scenario.Start.Year);
        var normal = old is { History.Length: > 0 } ? old.History.TakeLast(12).Average(h => h.Demand) /
            (.895 + .06 * b.Wealth) : b.Origin.Demand / 12;
        var outageRisk = old is { Demand: > 0 } ? Math.Min(.2, old.Unserved / old.Demand) : 0;
        var load = .8 * normal + .2 * b.Need[4];
        var target = load * (1.055 + outageRisk);
        // Winter CHP and cross-border sales need spare Danish thermal capacity.
        if (b.Id == "ZAF") target *= 1.11;
        if (b.Id == "DNK") target *= 1.16;
        var fastGrid = ExporterProfile.For(b.Id) is { ElectricityGrowth: > 0 } ||
            b.Id is "IND" or "PHL" or "BGD";
        var expansion = EconomicHistory.Emerging(b.Id)?.ElectricityGrowth ?? 0;
        if (b.Id == "ZAF") expansion = .023;
        fastGrid |= expansion >= .02;
        if (years > 5 && _scenario.GlobalCalibration && old is { History.Length: >= 24 })
            fastGrid |= DemandForecast(old.History, 24) > 1.065 || outageRisk > .065;
        if (fastGrid) target *= 1.16;
        IReadOnlyList<EnergyContract> deals = old?.Contracts is { } prior ? prior : b.Contracts;
        var reserved = FirmCapacity(b.Id, deals, old?.Lines, wars, month, target, outageRisk, old == null,
            load * outageRisk, world.Security);
        // Power supplied under joint ownership may already be part of a
        // firm purchase. Do not count the same import twice.
        var entitlement = Itaipu(b, world);
        target = Math.Max(0, target - Math.Max(reserved, entitlement));
        // Undeveloped deposits alone cannot fuel a power station.
        var localGas = old is null ? b.Origin.Extraction[1] > 0 : old.Fuels[1] is { Deposit: > 0, Capacity: > 0 };
        var gasAccess = localGas ||
            (old?.Lines?.Any(l => l.Carrier == 1 && l.Capacity > 0) ??
                Atlas.Lines.Any(l => l.Carrier == 1 && l.Year <= month.Year && (l.A == b.Id || l.B == b.Id))) ||
            HasReceivingTerminal(b, month);
        var isolated = IslandEconomy.For(b.Id) != null;
        var shortfall = isolated ? IslandDeficit(old?.History) : 0;
        var existing = old == null ? b.Origin.Generation.Sum() / 12 : 0;
        var costs = new double[8];
        // The opening construction programme is committed for five years.
        // Subsequently allow for weather risk in the planning reserve only.
        var planning = _scenario.GlobalCalibration && years >= 5 ? gridPlanning : 0;
        var connections = double.MaxValue;
        if (planning > 0 && old != null)
        {
            var room = ConnectionRoom(target, old.Plants[5].Building + old.Plants[6].Building,
                years, b.Technology, b.Green, Math.Max(shortfall, outageRisk));
            connections = (1 - planning) * .042 * target + planning * room;
        }
        var best = -1;
        var bestCost = double.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var learning = i == 6 ? .076 : i == 5 ? .035 : .004;
            var raw = i < 3 ? prices[2 - i] : 1;
            costs[i] = UnitCost[i] * (.35 + .65 * raw) * Math.Max(.17, Math.Exp(-learning * years)) /
                Math.Pow(b.Technology, .18);
            var coverage = FuelCoverage(i, old?.Fuels, gasAccess);
            if (old != null)
            {
                var firm = i switch { 5 => 1 - .20 * planning, 6 => 1 - .25 * planning, _ => 1 };
                existing += firm * DependableOutput(i, old.Plants[i], coverage);
            }
            if (coverage <= 0 || old?.Plants[i].Building > 0) continue;
            if (i is 4 or 7 && b.Origin.Generation[i] == 0) continue;
            if (i == 3 && ((old?.Plants[3].Capacity ?? b.Origin.Generation[3]) == 0 ||
                b.Nuclear.Staffing < .4 || b.Finance < .6)) continue;
            var score = costs[i] * (i < 3 ? 1 + .65 * b.Green : i is 5 or 6 ? 1 - .5 * b.Green : 1) / coverage;
            if (b.Id == "DNK" && i == 4) continue;
            // Existing mine-mouth supply favours coal. Early wind integration
            // and access to biomass are limited until the network develops.
            if (b.Id == "ZAF")
            {
                if (i == 0) score *= .82 + .18 * Math.Min(1, years / 15d);
                if (i is 5 or 6) score *= 1 + .85 * Math.Max(0, 1 - years / 12d);
                if (i == 7 && (old?.Plants[7].Capacity ?? 0) >= .005 * target) continue;
            }
            if (b.Id == "DNK" && i == 5) score *= .72;
            if (i == 4 && (old?.Plants[i].Capacity ?? 0) > b.Origin.Generation[i] / 10) continue;
            if (i == 3) score *= 1.48;
            if (i == 4) score *= 2.15;
            if (i == 7) score *= 1.25;
            if (i is 5 or 6)
            {
                var variableShare = ((old?.Plants[5].Capacity ?? 0) + (old?.Plants[6].Capacity ?? 0)) / Math.Max(.001, target);
                score *= 1 + 4 * variableShare * variableShare / b.Technology;
                if (connections <= 0) continue;
            }
            if (i < 3 && b.Origin.Extraction[2 - i] == 0) score *= 1.25 + 3 * shortfall;
            if (score < bestCost) (best, bestCost) = (i, score);
        }
        if (best >= 0) target *= DemandForecast(old?.History, BuildMonths(best));
        var gap = Math.Max(0, target - existing);
        if (shortfall > 0 && old != null && best is 5 or 6)
        {
            // A single month of restored diesel deliveries can overstate
            // dependable supply. Allow a local replacement for part of the
            // deficit, net of committed wind and solar projects.
            var pending = old.Plants[5].Building + old.Plants[6].Building;
            gap = Math.Max(gap, .25 * shortfall * normal - pending);
        }
        if (world.Countries[b.Index].Institutions is { HasState: true, UsesMoney: true } &&
            NewNuclearProject(b, old, gap, month, _scenario.EventSeed)) best = 3;
        var sites = b.Country.Regions.OrderByDescending(r => r.EnergyProduction + r.MonthlyOutputMillions * .0001).ToArray();
        for (var i = 0; i < 8; i++)
        {
            var last = old?.Plants[i];
            var site = b.Id == "ZAF" && b.Profile?.Sites is { } mapped ? mapped[i] :
                last is not null && b.Country.Regions.Any(r => r.Id == last.Region)
                ? last.Region : b.Profile?.Sites?[i] ?? sites[i % sites.Length].Id;
            var capacity = last?.Capacity ?? b.Origin.Generation[i] / 12 * 1.04;
            // Opening generation is an average. Peaking turbines and oil
            // units have lower utilisation than baseload coal plants.
            if (last == null && b.Id == "ZAF" && i == 0) capacity *= 1.038;
            if (last == null && b.Id == "DNK" && i < 3)
                capacity *= i switch { 0 => 1.32, 1 => 2.25, _ => 2.6 };
            if (last == null && b.Id is "JPN" or "KOR" && i < 3)
                capacity *= i switch { 0 => 1.08, 1 => 1.48, _ => 1.86 };
            var age = (last?.Age ?? Life[i] * (.16 + .53 * RandomEventCalendar.Sample(_scenario.EventSeed,
                _scenario.Start, "plant-age-" + i, b.Id))) + 1d / 12;
            if (i == 4 && world.Countries[b.Index].Progress?.Industry is { Sector: "Hydropower", AddedCapacity: > 0 } hydro)
            {
                age *= capacity / (capacity + hydro.AddedCapacity);
                capacity += hydro.AddedCapacity;
            }
            var retired = capacity * Math.Clamp((age / Life[i] - .65) * .013, 0, .018);
            if (i == 3) retired = 0; // station-specific retirement and extension
            var project = last?.Building ?? 0;
            var progress = last?.Progress ?? 0;
            var duration = BuildMonths(i);
            // At the start of the scenario a growing grid already has projects
            // under construction. Remaining work competes for investment and
            // cannot supply electricity until the last funded instalment.
            if (old == null && expansion > 0 && (i < 3 || i == 4) && capacity > 0 && FuelCoverage(i, null, gasAccess) > 0)
            {
                project = capacity * Math.Min(.28, 2.6 * expansion + .048);
                progress = duration * .67;
            }
            if (project <= 0 && i == best && gap > 0)
            {
                var limit = i is 5 or 6 ? Math.Min(.042 * target, connections) : target * (fastGrid ? .16 : .075);
                project = Math.Min(gap, Math.Min(limit, b.Gdp * (fastGrid ? .016 : .006) * duration / (costs[i] * 110))) * b.Finance;
                if (i == 3) project = project < .1 ? 0 : Math.Min(project, 2.4);
            }
            capacity -= retired;
            if (project > 0)
            {
                var inputs = world.Countries[b.Index].EconomyReport?.External.Other?.InputCoverage ?? 1;
                b.Investment += b.Construction.SchedulePlant(b.Id, i, duration, progress,
                    project * costs[i] * 110 / duration, inputs);
            }
            var backlog = 0d;
            if (i == 0 && capacity > 0 && b.Id is "ZAF" or "ZWE" or "BWA")
            {
                var country = world.Countries[b.Index];
                var workforce = country.EconomyReport?.Labour;
                var skillGap = (workforce?.SkillShortage ?? 0) / Math.Max(1, workforce?.Workforce ?? 1);
                var parts = country.Development?.InputCoverage ?? 1;
                var management = (country.Society?.Administration ?? 60) / 100;
                var service = b.Finance * (.45 + .55 * parts) * (.65 + .5 * management) * (1 - skillGap);
                var wear = .43 + .68 * age / Life[i] + .55 * outageRisk;
                backlog = Math.Clamp((last?.MaintenanceBacklog ?? 0) + .022 * (wear - service), 0, 1);
            }
            var outage = .32 * backlog + .018 + .035 * age / Life[i] + (b.Accident == site ? .45 : 0);
            var damage = b.Id == "ZAF" && b.Profile is { } profile
                ? profile.Mix.Sum(r => r.Value[i] * InfrastructureLedger.Power(world.Regions[_regions[r.Key]]))
                : InfrastructureLedger.Power(world.Regions[_regions[site]]);
            outage = Math.Min(.85, outage + damage);
            outage += .18 * (world.Countries[b.Index].EconomyReport?.Petroleum?.GridStress ?? 0);
            var weather = i switch
            {
                4 => b.Runoff,
                5 => .68 + .55 * wind + .12 * winter,
                6 => 1 - .42 * winter,
                _ => 1
            };
            var potential = capacity * (1 - Math.Min(.85, outage)) * weather;
            if (i == 4 && b.Id is "CHE" or "AUT")
            {
                // Inflow is measured after outages. Snow shifts the annual cycle towards summer.
                var inflow = potential * (1 - .46 * winter);
                var storage = b.Id == "CHE" ? 8.8 : 3.2;
                var opening = Math.Clamp(old?.ReservoirTwh ?? .57 * storage, 0, storage);
                var dispatchTarget = capacity * (.96 + .08 * winter);
                var shift = Math.Clamp(dispatchTarget - inflow, -Math.Min(.40 * inflow, storage - opening),
                    Math.Min(.18 * capacity, opening));
                b.Reservoir = opening - shift;
                potential = inflow + shift;
            }
            // Other renewables include biomass. Constrain only the wood-fired share.
            if (i == 7 && world.Countries[b.Index].Primary is { } primary)
                potential = .75 * potential + Math.Min(.25 * potential, .31 * primary.Bioenergy);
            b.Plants[i] = new(site, capacity, potential, age, capacity * outage, retired, project, progress, costs[i],
                capacity * (i is 5 or 6 ? 265 : 510) + project * 1550)
            { MaintenanceBacklog = backlog };
            if (i == 3 && (capacity > 0 || b.Nuclear.Stations.Length != 0))
                b.Plants[i] = OperateStations(b, world, month, b.Plants[i], events);
        }
        if (b.Id is "BRA" or "PRY" && b.Origin.Generation[4] > 0) DispatchBasins(b, world, month);
        var openingNet = Atlas.NetImports.TryGetValue(b.Id, out var net) ? -net :
            b.Origin.Generation.Sum() - b.Origin.Demand;
        var lastNet = old == null ? 0 : old.Exports - old.Imports;
        var expected = openingNet / 12 + (lastNet - openingNet / 12) *
            Math.Clamp((old?.History.Length ?? 0) / 12d, 0, 1);
        var exchangeRoom = 0d;
        void Include(string a, string other, double capacity)
        {
            var partner = a == b.Id ? other : a;
            if (capacity <= 0 || wars.Count > 0 && wars.Contains(BilateralDiplomacy.Key(b.Id, partner))) return;
            exchangeRoom += capacity * (expected > 0 ? TradeAccess.Fraction(b.Id, partner, month, TradeSector.Energy, world.Security) :
                TradeAccess.Fraction(partner, b.Id, month, TradeSector.Energy, world.Security));
        }
        if (old?.Lines is { } lines)
        {
            foreach (var line in lines)
                if (line.Carrier == 4) Include(line.A, line.B, line.Capacity);
        }
        else
        {
            foreach (var line in Atlas.Lines)
                if (line.Carrier == 4 && line.Year <= month.Year && (line.A == b.Id || line.B == b.Id) &&
                    _scenario.EnergyOrigins.ContainsKey(line.A) && _scenario.EnergyOrigins.ContainsKey(line.B))
                    Include(line.A, line.B, line.Annual / 12);
        }
        var planned = DispatchPlan(b.Need[4], b.Origin.Generation.Sum() / 12, expected,
            exchangeRoom, outageRisk, reserved, entitlement);
        if (b.Id == "ZAF") planned += .52;
        if (b.Id == "DNK")
        {
            double Scarcity(string id) => 1 - (world.Power?.Countries.GetValueOrDefault(id)?.Runoff ?? 1);
            var scarcity = (Scarcity("NOR") + Scarcity("SWE")) / 2;
            planned *= 1 + Math.Clamp(.085 + .06 * winter + .42 * scarcity - .10 * (wind - .5), -.12, .26);
        }
        PlanDispatch(b.Plants, old?.Fuels, gasAccess, planned);
    }

    // The survey measures gross production including the station's own use.
    // Preserve this base schedule while allowing reachable commitments to
    // change dispatch at the margin. A net import alone is not a firm sale.
    internal static double DispatchPlan(double load, double initial, double expected, double room,
        double outageRisk, double firm, double entitlement)
    {
        if (entitlement > 0) return Math.Max(0, load - entitlement);
        var trade = Math.Clamp(expected, -Math.Min(firm, room), room) * Math.Clamp(1 - 4 * outageRisk, 0, 1);
        return Math.Max(initial, load + trade);
    }

    internal static void PlanDispatch(GeneratorFleet[] plants, FuelBook[]? previous, bool gasAccess, double grossDemand)
    {
        // Avoid curtailing a working plant on the strength of missing fuel.
        // Leave fuel orders open for a recovery. Dispatch settles actual deliveries once.
        double supply = 0;
        for (var i = 0; i < plants.Length; i++)
            supply += plants[i].Output * FuelCoverage(i, previous, gasAccess);
        var surplus = supply - grossDemand;
        if (surplus <= 0) return;
        foreach (var i in Enumerable.Range(0, 3).OrderByDescending(i => plants[i].Cost))
        {
            var coverage = FuelCoverage(i, previous, gasAccess);
            if (coverage <= 0) continue;
            var cut = Math.Min(surplus / coverage, plants[i].Output);
            plants[i] = plants[i] with { Output = plants[i].Output - cut };
            surplus -= cut * coverage;
            if (surplus <= 0) break;
        }
    }

    internal static double BackupGeneration(GeneratorFleet[] plants, FuelBook[] fuels, int days, double shortage)
    {
        Span<ReserveGrid> grid = [new(shortage, 1, 1)];
        return BackupGeneration(plants, fuels, days, grid);
    }

    internal struct ReserveGrid(double shortfall, double gas, double oil)
    {
        internal double Gas = gas, Oil = oil;
        internal double Shortfall = shortfall, Supplied, Requested;
    }

    // Only units on the grid with unmet load may run. For each fuel, ration
    // the available national inventory proportionally to feasible calls.
    internal static double BackupGeneration(GeneratorFleet[] plants, FuelBook[] fuels, int days, Span<ReserveGrid> grids)
    {
        var recovered = 0d;
        for (var i = 1; i <= 2; i++)
        {
            var k = i == 1 ? 1 : 3;
            var fuel = fuels[k];
            var plant = plants[i];
            var spare = plant.Capacity - plant.Offline - plant.Output;
            if (spare <= 0 || fuel.Closing <= 0) continue;
            var requested = 0d;
            for (var j = 0; j < grids.Length; j++)
            {
                ref var grid = ref grids[j];
                var share = i == 1 ? grid.Gas : grid.Oil;
                grid.Requested = Math.Min(Math.Max(0, grid.Shortfall - grid.Supplied), spare * Math.Max(0, share));
                requested += grid.Requested;
            }
            if (requested <= 0) continue;
            var burn = Math.Min(fuel.Closing, Math.Min(requested, spare) / Conversion[i]);
            var stock = fuel.Closing - burn;
            fuels[k] = fuel with
            {
                Demand = fuel.Demand + burn,
                Used = fuel.Used + burn,
                Closing = stock,
                ReserveDays = stock * days / (fuel.Demand + burn),
                Released = Math.Max(0, Math.Min(fuel.Opening, fuel.TargetStock) - stock)
            };
            var output = burn * Conversion[i];
            plants[i] = plant with { Output = plant.Output + output };
            var fill = output / requested;
            for (var j = 0; j < grids.Length; j++) grids[j].Supplied += grids[j].Requested * fill;
            recovered += output;
        }
        return recovered;
    }

    private static double[]? DispatchReserves(Book b, int days, ref double pool)
    {
        var regions = b.Country.Regions;
        var load = b.Need[4];
        var before = b.Output[4];
        var isolated = b.IslandShare > 0;
        var shortage = Math.Max(0, b.GridDemand - pool);
        if (!isolated && shortage <= 1e-9) return null;
        Span<ReserveGrid> grids = isolated ? new ReserveGrid[regions.Length + 1] : stackalloc ReserveGrid[1];
        grids[0] = new(shortage, 1, 1);
        // Keep separate balances even for two islands of the same country.
        // Unprofiled territories retain their share of both demand and capacity.
        double[]? local = null;
        if (isolated)
        {
            local = new double[regions.Length];
            var population = regions.Sum(r => (double)r.Population);
            var output = regions.Sum(r => r.MonthlyOutputMillions);
            var covered = b.Profile == null ? 0 : regions.Index().Where(p => b.Profile.Mix.ContainsKey(p.Item.Id))
                .Sum(p => .48 * p.Item.Population / population + .52 * p.Item.MonthlyOutputMillions / output);
            foreach (var (i, region) in regions.Index())
            {
                if (!OpeningAtlas.Islands.Contains(region.Id)) continue;
                var weight = b.LoadWeights?[i] ?? .48 * region.Population / population + .52 * region.MonthlyOutputMillions / output;
                local[i] = before * (b.GenerationWeights?[i] ?? weight);
                var mix = b.Profile?.Mix.GetValueOrDefault(region.Id);
                var gas = mix == null ? weight : covered * mix[1];
                var oil = mix == null ? weight : covered * mix[2];
                grids[i + 1] = new(load * weight - local[i], gas, oil);
                grids[0].Gas -= gas;
                grids[0].Oil -= oil;
            }
        }
        var backup = BackupGeneration(b.Plants, b.Fuels, days, grids);
        if (backup <= 0) return null;
        b.Need[1] = b.Fuels[1].Demand;
        b.Need[3] = b.Fuels[3].Demand;
        b.Output[4] += backup;
        pool += grids[0].Supplied;
        if (b.Profile is { } profile) AllocateRegionalPower(b, profile);
        if (local == null) return null;
        var connected = 1 - b.IslandGenerationShare;
        var islandShare = 0d;
        for (var i = 0; i < regions.Length; i++)
        {
            local[i] = (local[i] + grids[i + 1].Supplied) / b.Output[4];
            islandShare += local[i];
        }
        b.IslandGenerationShare = Math.Clamp(islandShare, 0, 1);
        if (b.GenerationWeights is not { } weights) return local;
        var factor = (1 - b.IslandGenerationShare) / Math.Max(1e-12, connected);
        for (var i = 0; i < regions.Length; i++)
            weights[i] = OpeningAtlas.Islands.Contains(regions[i].Id) ? local[i] : weights[i] * factor;
        return null;
    }

    private static void Dispatch(Book b)
    {
        for (var i = 0; i < 3; i++)
        {
            var f = b.Fuels[i switch { 0 => 2, 1 => 1, _ => 3 }];
            var share = f.Demand > 0 ? f.Used / f.Demand : 1;
            b.Plants[i] = b.Plants[i] with { Output = b.Plants[i].Output * share };
        }
        b.Output[4] = b.Plants.Sum(p => p.Output);
        b.IslandGenerationShare = b.IslandShare;
        if (b.Profile is { } profile) AllocateRegionalPower(b, profile);
    }

    private static void AllocateRegionalPower(Book b, RegionalPower profile)
    {
        // Preserve the modelled share of territories outside the statistical coverage.
        var regions = b.Country.Regions;
        var population = regions.Sum(r => (double)r.Population);
        var output = regions.Sum(r => r.MonthlyOutputMillions);
        var load = regions.Select(r => .48 * r.Population / population + .52 * r.MonthlyOutputMillions / output).ToArray();
        var generation = new double[regions.Length];
        var covered = regions.Index().Where(pair => profile.Mix.ContainsKey(pair.Item.Id)).Sum(pair => load[pair.Index]);
        b.IslandShare = 0;
        b.IslandGenerationShare = 0;
        foreach (var (i, region) in regions.Index())
        {
            if (profile.Mix.TryGetValue(region.Id, out var shares))
            {
                if (profile.Demand != null) load[i] = covered * profile.Demand[region.Id];
                if (b.Output[4] > 0)
                {
                    for (var k = 0; k < shares.Length; k++)
                        // Keep the observed opening dispatch. Subsequent monthly
                        // weights follow each station's actual availability.
                        generation[i] += k == 3 && b.Old != null && b.Nuclear.Stations.Length != 0
                            ? b.Nuclear.Stations.Where(s => s.Region == region.Id).Sum(s => s.Output)
                            : b.Plants[k].Output * shares[k];
                    if (b.WindWeights != null)
                        generation[i] += b.Plants[5].Output * (b.WindWeights[region.Id] - shares[5]);
                    generation[i] *= covered / b.Output[4];
                }
                else generation[i] = load[i];
            }
            else generation[i] = load[i];
            if (!OpeningAtlas.Islands.Contains(region.Id)) continue;
            b.IslandShare += load[i];
            b.IslandGenerationShare += generation[i];
        }
        if (b.Id == "JPN")
        {
            // Catalog weights are rounded independently. Reconcile only the
            // covered grid, leaving the island's share of both accounts untouched.
            var demand = load.Sum() - b.IslandShare;
            var supply = generation.Sum() - b.IslandGenerationShare;
            for (var i = 0; i < regions.Length; i++)
            {
                if (OpeningAtlas.Islands.Contains(regions[i].Id)) continue;
                if (demand > 0) load[i] *= (1 - b.IslandShare) / demand;
                if (supply > 0) generation[i] *= (1 - b.IslandGenerationShare) / supply;
            }
        }
        b.LoadWeights = load;
        b.GenerationWeights = generation;
    }

    internal static int JapanGrid(string id) => id switch
    {
        "JP-01" => 2,
        "JP-02" or "JP-03" or "JP-04" or "JP-05" or "JP-06" or "JP-07" or "JP-08" or "JP-09" or
        "JP-10" or "JP-11" or "JP-12" or "JP-13" or "JP-14" or "JP-15" or "JP-19" => 1,
        _ => 0
    };

    // TWh per month. A tie consumes surplus and serves load on opposite sides.
    internal static double Intertie(double surplus, double need, double mw, DateOnly month) =>
        Math.Clamp(surplus, 0, Math.Max(0, Math.Min(need, mw * 24 * DateTime.DaysInMonth(month.Year, month.Month) / 1e6)));

    private PowerAccount Settle(Book b, DateOnly month, ImmutableArray<WorldEvent>.Builder events)
    {
        var old = b.Old;
        var total = b.Need[4];
        var generation = b.Output[4];
        // Isolated territories receive their own share of generation. Only
        // mainland load can use national storage and cross-border transfers.
        var connected = Math.Clamp(1 - b.IslandGenerationShare, 0, 1);
        var mainDemand = b.GridDemand;
        // Purchases and exports are metered at origin. Extra legs lose
        // electricity once on receipt, never on a second trade invoice.
        var transitLoss = b.Purchases.Where(p => p.Carrier == 4).Sum(p => p.Volume * .018 * (p.Via?.Length ?? 0));
        transitLoss = Math.Min(transitLoss, Math.Max(0, b.GridOutput + b.Imports[4] - b.Exports[4]));
        var pool = Math.Max(0, b.GridOutput + b.Imports[4] - b.Exports[4] - transitLoss);
        var storage = new StorageBook[2];
        for (var i = 0; i < storage.Length; i++)
        {
            var last = old?.Storage[i];
            var eta = i == 0 ? .77 : .89;
            var ceiling = i == 0 ? b.Origin.Generation[4] * .0018 :
                total * Math.Clamp(.00012 * Math.Pow(b.Technology, 2) * Math.Exp(Math.Min(6, (month.Year - 2000) * .11)), 0, .04);
            var cap = last is null ? ceiling : last.Capacity + Math.Max(0, ceiling - last.Capacity) * .06 * b.Finance;
            var initial = last?.Closing ?? cap * .5;
            var charge = Math.Min(Math.Max(0, pool - mainDemand), (cap - initial) / eta);
            var discharge = Math.Min(Math.Max(0, mainDemand - pool), initial);
            pool += discharge - charge;
            storage[i] = new(cap, initial, charge, discharge, Math.Clamp(initial + eta * charge - discharge, 0, cap), eta);
        }
        var islandWeights = DispatchReserves(b, DateTime.DaysInMonth(month.Year, month.Month), ref pool);
        generation = b.Output[4];
        connected = Math.Clamp(1 - b.IslandGenerationShare, 0, 1);
        var spill = Math.Max(0, pool - mainDemand);
        pool = Math.Min(pool, mainDemand);
        var mainlandProduction = b.Country.Regions.Where(r => !OpeningAtlas.Islands.Contains(r.Id)).Sum(r => r.EnergyProduction);
        var mainlandPlants = b.Plants.Where(p => !OpeningAtlas.Islands.Contains(p.Region)).Sum(p => p.Output);
        var regions = b.Country.Regions;
        var useWeight = regions.Sum(r => r.MonthlyOutputMillions);
        var population = regions.Sum(r => (double)r.Population);
        var prior = old?.Regions.ToDictionary(r => r.Region);
        var grid = new PowerGrid[regions.Length];
        var excess = 0d;
        // The frequency boundary survives a change of government or borders
        // even when the opening generation profile no longer fits the country.
        var historicalUnion = _scenario.ReferenceExperiment && month >= new DateOnly(2010, 9, 1);
        var split = !historicalUnion && regions.Any(r => r.Id is "DK-84" or "DK-85");
        var japan = regions.Any(r => JapanGrid(r.Id) != 0);
        int Zone(string id) => japan ? JapanGrid(id) : split && id is "DK-84" or "DK-85" ? 1 : 0;
        // Thermal units within each zone follow residual demand before
        // making interregional transfers. Redispatch is limited by the
        // available thermal fleet and leaves wind and total output intact.
        if ((split || japan) && b.GenerationWeights is { } weights && b.LoadWeights is { } loads)
        {
            var east = regions.Index().Where(t => Zone(t.Item.Id) == 1).Select(t => t.Index).ToArray();
            var baseShare = east.Sum(i => weights[i]);
            var limit = japan ? Math.Min(.055, b.Plants.Take(3).Sum(p => p.Output) / Math.Max(.001, total) * .1) : .075;
            // Hokkaido has its own dispatchable capacity. Do not assign it
            // residual generation from the west of Honshu.
            var north = japan ? regions.Index().Where(p => p.Item.Id == "JP-01").Select(p => p.Index).FirstOrDefault(-1) : -1;
            var west = connected - baseShare - (north < 0 ? 0 : weights[north]);
            var local = north < 0 ? 0 : Math.Clamp(loads[north] - weights[north], -limit * .2, limit * .2);
            var adjustment = Math.Clamp(east.Sum(i => loads[i]) - baseShare, -limit, limit);
            if (baseShare > 0 && west > 0)
            {
                if (north >= 0) weights[north] += local;
                adjustment = Math.Min(adjustment, west - local);
                for (var j = 0; j < weights.Length; j++)
                    if (j != north && !OpeningAtlas.Islands.Contains(regions[j].Id))
                        weights[j] *= Zone(regions[j].Id) == 1 ? 1 + adjustment / baseShare : 1 - (adjustment + local) / west;
            }
        }
        Span<double> exports = stackalloc double[3];
        Span<double> deficits = stackalloc double[3];
        exports.Clear();
        deficits.Clear();
        var lossRate = Math.Clamp(.105 - .06 * b.Wealth - .018 * (b.Efficiency - 1), .03, .12);
        var net = total * (1 - lossRate);
        for (var i = 0; i < regions.Length; i++)
        {
            var r = regions[i];
            var weight = b.LoadWeights?[i] ?? (.48 * r.Population / population + .52 * r.MonthlyOutputMillions / useWeight);
            var isolated = OpeningAtlas.Islands.Contains(r.Id);
            var share = b.GenerationWeights?[i] ?? weight;
            if (islandWeights != null) share = isolated ? islandWeights[i] : weight * connected / Math.Max(1e-12, 1 - b.IslandShare);
            if (b.GenerationWeights == null && !isolated && mainlandProduction > 0)
                share = .75 * share + .25 * connected * r.EnergyProduction / mainlandProduction;
            if (b.GenerationWeights == null && !isolated && mainlandPlants > 0)
            {
                var local = b.Plants.Where(p => p.Region == r.Id).Sum(p => p.Output);
                if (b.Nuclear.Stations.Length > 0)
                {
                    if (b.Plants[3].Region == r.Id) local -= b.Plants[3].Output;
                    foreach (var s in b.Nuclear.Stations)
                        if (s.Region == r.Id) local += s.Output;
                }
                share = .95 * share + .05 * connected * local / mainlandPlants;
            }
            var previous = prior?.GetValueOrDefault(r.Id);
            // The opening grid can carry the observed regional imbalance at normal load.
            var initial = Math.Max(.36 * weight + .16 * share, b.Profile == null && EconomicHistory.Development(b.Id)?.PowerSales is not > 0 ? 0 : Math.Abs(weight - share));
            var developing = EconomicHistory.Emerging(b.Id) != null;
            if (developing)
            {
                var coverage = .35 + .35 * (r.OpeningUrban ?? .5) + .30 * Math.Clamp(r.OpeningTechnology, 0, 1);
                initial = Math.Max(initial * coverage, .92 * Math.Abs(weight - share));
            }
            if (b.Id == "ZAF") initial = Math.Max(initial, .14 * weight + 1.18 * Math.Abs(weight - share));
            if (japan) initial = Math.Max(initial, .4 * weight + 1.4 * Math.Abs(weight - share));
            var cap = previous?.Capacity ?? total * initial;
            var stranded = ExportBottleneck(previous, old?.Unserved ?? 0, old?.Spill ?? 0);
            var addition = b.Finance * ((developing ? .002 : .0007) * cap + (developing ? .06 : .028) * ((previous?.Unserved ?? 0) + stranded));
            if (!isolated)
            {
                b.Investment += addition * 65;
                b.Construction.Grids.Add((b.Id, i, addition));
            }
            if (isolated)
            {
                var available = Math.Min(generation * share, total * weight);
                spill += Math.Max(0, generation * share - available);
                grid[i] = new(r.Id, generation * share, net * weight, 0, available * lossRate,
                    (total * weight - available) * (1 - lossRate), 0, 0);
                continue;
            }
            var difference = pool * share / Math.Max(1e-12, connected) - total * weight;
            excess += Math.Max(0, difference);
            exports[Zone(r.Id)] += Math.Min(cap, Math.Max(0, difference));
            deficits[Zone(r.Id)] += Math.Min(cap, Math.Max(0, -difference));
            grid[i] = new(r.Id, generation * share, net * weight, difference, 0, 0, cap, 0);
        }
        Span<double> sent = stackalloc double[3];
        Span<double> received = stackalloc double[3];
        spill += excess;
        for (var z = 0; z < 3; z++)
        {
            sent[z] = received[z] = Math.Min(exports[z], deficits[z]);
            spill -= sent[z];
        }
        if (japan || split && AutonomousNetwork)
            ExchangeAcrossZones(b, grid, prior, month, japan ? FrequencyInterfaces : StraitInterfaces,
                exports, deficits, sent, received, ref spill, AutonomousNetwork);
        spill = Math.Max(0, spill);
        var lost = transitLoss;
        var unserved = 0d;
        for (var i = 0; i < grid.Length; i++)
        {
            var g = grid[i];
            if (OpeningAtlas.Islands.Contains(g.Region))
            {
                lost += g.Lost;
                unserved += g.Unserved;
                continue;
            }
            var surplus = exports[Zone(g.Region)];
            var deficit = deficits[Zone(g.Region)];
            var transferred = g.NetIn > 0 ? sent[Zone(g.Region)] : received[Zone(g.Region)];
            var difference = g.NetIn;
            var flow = difference > 0 ? (surplus > 0 ? -transferred * Math.Min(g.Capacity, difference) / surplus : 0) :
                deficit > 0 ? transferred * Math.Min(g.Capacity, -difference) / deficit : 0;
            var shortage = Math.Max(0, -difference - flow) * (1 - lossRate);
            var loss = (g.Demand - shortage) * lossRate / (1 - lossRate);
            unserved += shortage;
            lost += loss;
            grid[i] = g with { NetIn = flow, Unserved = shortage, Lost = loss };
        }
        var outage = Math.Clamp(unserved / Math.Max(1e-12, net), 0, 1);
        var fuel = b.Prices[2] * b.Plants[0].Output + b.Prices[1] * b.Plants[1].Output + b.Prices[3] * b.Plants[2].Output;
        var cost = generation > 0 ? b.Plants.Sum(p => p.Cost * p.Output) / generation : 45;
        var baseCost = .56 + .009 * cost + .22 * (fuel - b.Plants.Take(3).Sum(p => p.Output)) / Math.Max(.001, total);
        var fx = .26 * (b.Fx - 1);
        var gridCost = 1.55 * outage + (.16 + .6 * (b.Prices[4] - 1)) * b.Imports[4] / Math.Max(.001, total);
        var wholesale = Math.Clamp(baseCost + b.Weather + fx + gridCost, .4, 4);
        var discount = Math.Max(0, wholesale - (1.36 - .33 * b.Welfare)) * b.Welfare * b.Finance;
        if (DrylandProfile.For(b.Id)?.PowerCeiling is { } retailCeiling)
        {
            // Retail support is paid only on delivered electricity. Forgone
            // export margin is not a second transfer from the treasury.
            var regulated = Math.Max(0, wholesale - retailCeiling) * b.Finance;
            discount = Math.Max(discount, regulated * Math.Clamp(1 - outage, 0, 1));
        }
        if (b.PriceCap > 0)
            discount = Math.Max(discount, Math.Max(0, wholesale - (1.2 - .45 * b.PriceCap)) * b.Finance * (1 - outage));
        var relief = Math.Min(.018, discount * total * 45 / b.Gdp);
        discount = relief * b.Gdp / Math.Max(1e-10, total * 45);
        var price = wholesale - discount;
        double? retailGas = null;
        double gasSupport = 0;
        if (DrylandProfile.For(b.Id)?.PowerCeiling is { } regulatedPrice && b.Gdp > 0)
        {
            // Only gas delivered to end users is eligible. Fuel burned by
            // generators is already reflected in the electricity tariff.
            var delivered = Math.Max(0, b.Fuels[1].Used - b.Plants[1].Output / Conversion[1]);
            if (delivered > 0)
            {
                var reduction = Math.Max(0, b.Prices[1] - regulatedPrice) * b.Finance;
                gasSupport = Math.Min(.004 * b.Gdp, delivered * FuelValue(1, reduction));
                retailGas = b.Prices[1] - gasSupport / (delivered * UnitPrice[1]);
                relief += gasSupport / b.Gdp;
            }
        }
        var poverty = Math.Clamp((.015 + .21 * (1 - Math.Sqrt(b.Wealth))) * price / b.Efficiency + .24 * outage, 0, 1);
        for (var i = 0; i < grid.Length; i++)
            grid[i] = grid[i] with { Price = price * (1 + .33 * (grid[i].Unserved / Math.Max(1e-10, grid[i].Demand) - outage)) };
        var point = new PowerPoint(month, price, net, generation, wholesale - 1 - b.Weather - fx - gridCost,
            b.Weather, fx, gridCost, -discount);
        if (outage > .15 && (old is null || old.Unserved < .15 * old.Demand))
            events.Add(new($"power-outage-{b.Id}-{month:yyyyMM}", "Blackout", month.AddMonths(1), b.Id,
                grid.MaxBy(g => g.Unserved)!.Region, "Rolling blackouts", "Electricity shortages disrupted production and public services.", null));
        var imports = b.Purchases.Sum(f => f.Volume);
        var concentration = imports <= 0 ? 0 : b.Purchases.GroupBy(f => f.Supplier).Sum(g => Math.Pow(g.Sum(f => f.Volume) / imports, 2));
        var primary = b.Need[0] + b.Need[1] + b.Need[2] + Math.Max(0, b.Need[3] - b.Output[3]) + total;
        return new(b.Fuels, b.Plants, grid, [.. b.Purchases], storage, b.Sectors, generation, net, b.Imports[4], b.Exports[4],
            Math.Max(0, net - unserved), lost, spill, unserved, price, b.Efficiency, poverty, relief, b.Investment,
            b.Plants.Sum(p => p.Jobs), Math.Clamp(1 - imports / Math.Max(1e-10, primary), 0, 1), concentration,
            b.Lng, b.Sent, b.AtSea, b.Fees, b.Quota, b.Compliance, b.Temperature, b.Runoff, b.Accident,
            [.. (old?.History ?? []).TakeLast(59), point], new(b.Paid, b.Earned, b.Fees), [.. b.Lines],
            [.. b.Contracts], b.Prices[1], b.Wholesale, b.Receive, b.Liquefy)
        {
            Nuclear = b.Nuclear,
            Restrictions = SouthernAfrica.Sacu(b.Id) || b.Id is "ZMB" or "ZWE" or "MOZ"
                ? PowerRestrictions.Allocate(outage) : null,
            ReservoirTwh = b.Reservoir,
            Basins = b.Basins,
            GasBuildMonths = old?.GasBuildMonths ?? 0,
            Terminal = b.Terminal,
            TerminalPressure = b.TerminalPressure,
            TerminalSites = old?.TerminalSites,
            RetailGas = retailGas,
            GasSupportUsd = gasSupport
        };
    }
}
