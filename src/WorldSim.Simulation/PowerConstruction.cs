using WorldSim.Core;

namespace WorldSim.Simulation;

// Orders belong to this close only. Settled advances become usable next month.
// Both partners must fund the same fraction of a cross-border line.
internal sealed class PowerConstruction
{
    internal const double InvestmentLimit = .35;
    internal const int TrainMonths = 10;
    internal const int ProgrammeMonths = 4 * TrainMonths;
    internal readonly Dictionary<string, double> GasAdditions = [];
    private readonly List<(string Country, int Index, int Duration, double Work)> Plants = [];
    private readonly List<(string Country, int Fuel, WellDevelopment Project, double Work)> Wells = [];
    private readonly List<(string Country, GasTerminalProject Project, double Work)> Terminals = [];
    internal readonly List<(string Country, int Index, double Addition)> Grids = [];
    private readonly List<(string Country, int Index, double Work)> Ties = [];
    internal readonly List<(string A, string B, int Carrier, double Cost, double Expansion)> Lines = [];

    // The equipment available at the last close limits work that can be put
    // out to tender. The same fraction goes into the order and the physical
    // schedule, so a partially funded month is never charged twice.
    internal double SchedulePlant(string country, int index, int duration, double progress, double monthlyCost,
        double inputs)
    {
        // Civil works and final checks continue independently. Contractors
        // can use the on-site buffer for small shortfalls during installation.
        var fitting = progress >= .35 * duration && progress < .85 * duration;
        var delay = fitting ? Math.Max(0, .9 - Math.Clamp(inputs, 0, 1)) : 0;
        var work = Math.Min(1 - delay, Math.Max(0, duration - progress));
        if (work <= 0) return 0;
        Plants.Add((country, index, duration, work));
        return monthlyCost * work;
    }

    // Replacement wells in a previously producing basin. Discovery adds to
    // the deposit only. Development competes with the grid and generators.
    internal double ScheduleWells(string country, int fuel, FuelBook prior, double baseline, double capacity,
        double reserve, double price, double outputUsd, double inputs)
    {
        if (fuel is not (0 or 1) || reserve <= 0 || price < .65 || inputs <= 0) return 0;
        var unitCost = fuel == 0 ? 300d : 90d;
        var project = prior.Wells;
        if (project == null)
        {
            if (baseline <= 0 || reserve < 3 * baseline || outputUsd <= 0) return 0;
            // Do not plan for more than eight years' sustainable monthly
            // extraction or the capacity of the original industry.
            var target = Math.Min(baseline, reserve / 96);
            if (capacity >= .65 * target) return 0;
            var duration = fuel == 0 ? 24 : 18;
            var addition = Math.Min(target - capacity, .01 * outputUsd * duration / unitCost);
            project = new(addition, 0, duration);
        }
        var work = Math.Min(Math.Clamp(inputs, 0, 1), project.Duration - project.FundedMonths);
        if (work <= 0 || project.Capacity <= 0) return 0;
        Wells.Add((country, fuel, project, work));
        return unitCost * project.Capacity * work / project.Duration;
    }

    internal double ScheduleTerminal(string country, GasTerminalProject project, double inputs)
    {
        var work = Math.Min(Math.Clamp(inputs, 0, 1), project.Duration - project.FundedMonths);
        if (work <= 0 || project.Capacity <= 0) return 0;
        Terminals.Add((country, project, work));
        return project.MonthlyCostUsd * work;
    }

    internal double ScheduleTie(string country, int index, DomesticTie tie)
    {
        if (tie.BuildingMw <= 0) return 0;
        var work = Math.Min(1, DomesticTie.Duration - tie.FundedMonths);
        if (work <= 0) return 0;
        Ties.Add((country, index, work));
        return work * tie.BuildingMw * DomesticTie.CostPerMw / DomesticTie.Duration;
    }

    internal void Settle(PowerSystem power, Func<PowerGrid, double>? investmentUsd = null)
    {
        var shares = new Dictionary<string, double>();
        var paid = new Dictionary<string, double>();
        foreach (var (country, book) in power.Countries)
        {
            var order = book.InvestmentUsd;
            var payment = investmentUsd == null ? order : book.Demand <= 0 ? 0 :
                book.Regions.Sum(g => Math.Min(order * g.Demand / book.Demand,
                    InvestmentLimit * Math.Max(0, investmentUsd(g))));
            // Joint funding lets an undersupplied district finish a project
            // with unused national investment. Respect the same aggregate cap.
            if (order > payment && investmentUsd != null && book.Demand > 0 &&
                EconomicHistory.Emerging(country) is { Devolution: > 0 } policy)
            {
                var spare = book.Regions.Sum(g => Math.Max(0, InvestmentLimit * investmentUsd(g)
                    - order * g.Demand / book.Demand));
                payment += Math.Min(order - payment, policy.Devolution * spare);
            }
            shares[country] = order <= 0 ? 0 : Math.Clamp(payment / order, 0, 1);
            paid[country] = order * shares[country];
        }
        foreach (var (country, index, duration, work) in Plants)
        {
            var plants = power.Countries[country].Plants;
            var plant = plants[index];
            var progress = plant.Progress + work * shares[country];
            if (progress < duration - 1e-9)
            {
                plants[index] = plant with { Progress = progress };
                continue;
            }
            var capacity = plant.Capacity + plant.Building;
            if (index == 3 && power.Countries[country].Nuclear is { } sector)
            {
                var station = new NuclearStation("", plant.Region, plant.Building, 0, 54);
                power.Countries[country] = power.Countries[country] with
                {
                    Nuclear = sector with { Stations = [.. sector.Stations, station] }
                };
            }
            plants[index] = plant with
            {
                Capacity = capacity,
                // Construction clears after dispatch. The first operating month
                // is next month, so commissioning is not a fuel shortfall.
                Offline = plant.Offline + (index == 3 ? plant.Building : 0),
                Age = plant.Age * plant.Capacity / capacity,
                Progress = 0,
                Building = 0,
                Jobs = capacity * (index is 5 or 6 ? 265 : 510)
            };
        }
        foreach (var (country, fuel, project, work) in Wells)
        {
            if (shares[country] <= 0) continue;
            var book = power.Countries[country].Fuels;
            var line = book[fuel];
            var progress = project.FundedMonths + work * shares[country];
            book[fuel] = progress < project.Duration - 1e-9
                ? line with { Wells = project with { FundedMonths = progress } }
                : line with
                {
                    Capacity = line.Capacity + Math.Min(project.Capacity, Math.Max(0, line.Deposit - line.Capacity)),
                    Wells = null
                };
        }
        foreach (var (country, project, work) in Terminals)
        {
            var book = power.Countries[country];
            var progress = project.FundedMonths + work * shares[country];
            if (progress < project.Duration - 1e-9)
            {
                power.Countries[country] = book with { Terminal = project with { FundedMonths = progress } };
                continue;
            }
            var sites = book.TerminalSites ?? [];
            var asset = sites.FirstOrDefault(x => x.Region == project.Region) ?? new(project.Region, 0, 0);
            asset = project.Export ? asset with { Liquefy = asset.Liquefy + project.Capacity }
                : asset with { Receive = asset.Receive + project.Capacity };
            var receive = book.LngImportCapacity + (project.Export ? 0 : project.Capacity);
            var export = book.LngExportCapacity + (project.Export ? project.Capacity : 0);
            power.Countries[country] = book with
            {
                Terminal = null,
                TerminalSites = [.. sites.Where(x => x.Region != project.Region), asset],
                LngCapacity = Math.Max(receive, export),
                LngImportCapacity = receive,
                LngExportCapacity = export
            };
        }
        foreach (var (country, index, addition) in Grids)
        {
            var grid = power.Countries[country].Regions;
            grid[index] = grid[index] with { Capacity = grid[index].Capacity + addition * shares[country] };
        }
        foreach (var (country, index, work) in Ties)
        {
            var grid = power.Countries[country].Regions;
            var tie = grid[index].Tie!;
            var funded = tie.FundedMonths + work * shares[country];
            grid[index] = grid[index] with
            {
                Tie = funded < DomesticTie.Duration - 1e-9 ? tie with { FundedMonths = funded }
                    : new DomesticTie(tie.Peer, tie.CapacityMw + tie.BuildingMw)
            };
        }
        foreach (var (a, b, carrier, cost, expansion) in Lines)
        {
            var share = Math.Min(shares[a], shares[b]);
            foreach (var country in new[] { a, b })
            {
                paid[country] -= cost * (shares[country] - share);
                var lines = power.Countries[country].Lines!;
                var index = Array.FindIndex(lines, l => l.A == a && l.B == b && l.Carrier == carrier);
                var l = lines[index];
                var remaining = l.ConstructionMonths - Math.Min(1, l.ConstructionMonths) * share;
                var complete = remaining < 1e-9;
                lines[index] = l with
                {
                    ConstructionMonths = complete ? 0 : remaining,
                    Capacity = l.Capacity + (complete ? expansion + l.PendingCapacity : 0),
                    PendingCapacity = complete ? 0 : l.PendingCapacity,
                    Added = l.Added + (complete ? expansion : 0)
                };
            }
        }
        foreach (var (country, value) in paid)
        {
            var book = power.Countries[country];
            if (GasAdditions.TryGetValue(country, out var addition))
            {
                var advance = Math.Min(1, ProgrammeMonths - book.GasBuildMonths) * shares[country];
                var next = book.GasBuildMonths + advance;
                if (Math.Floor((next + 1e-9) / TrainMonths) > Math.Floor(book.GasBuildMonths / TrainMonths))
                {
                    next = Math.Max(next, Math.Round(next));
                    var gas = book.Fuels[1];
                    book.Fuels[1] = gas with { Capacity = gas.Capacity + Math.Min(addition, Math.Max(0, gas.Deposit - gas.Capacity)) };
                }
                book = book with { GasBuildMonths = next };
            }
            power.Countries[country] = book with { InvestmentUsd = Math.Max(0, value), Jobs = book.Plants.Sum(p => p.Jobs) };
        }
    }
}
