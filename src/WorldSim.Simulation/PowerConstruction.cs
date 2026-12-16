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
    internal readonly List<(string Country, int Index, int Duration)> Plants = [];
    internal readonly List<(string Country, int Index, double Addition)> Grids = [];
    internal readonly List<(string A, string B, int Carrier, double Cost, double Expansion)> Lines = [];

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
        foreach (var (country, index, duration) in Plants)
        {
            var plants = power.Countries[country].Plants;
            var plant = plants[index];
            var progress = plant.Progress + Math.Min(1, duration - plant.Progress) * shares[country];
            if (progress < duration - 1e-9)
            {
                plants[index] = plant with { Progress = progress };
                continue;
            }
            var capacity = plant.Capacity + plant.Building;
            plants[index] = plant with
            {
                Capacity = capacity,
                Age = plant.Age * plant.Capacity / capacity,
                Progress = 0,
                Building = 0,
                Jobs = capacity * (index is 5 or 6 ? 265 : 510)
            };
        }
        foreach (var (country, index, addition) in Grids)
        {
            var grid = power.Countries[country].Regions;
            grid[index] = grid[index] with { Capacity = grid[index].Capacity + addition * shares[country] };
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
                    Capacity = l.Capacity + (complete ? expansion : 0),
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
                    book.Fuels[1] = gas with { Capacity = Math.Min(gas.Deposit, gas.Capacity + addition) };
                }
                book = book with { GasBuildMonths = next };
            }
            power.Countries[country] = book with { InvestmentUsd = Math.Max(0, value), Jobs = book.Plants.Sum(p => p.Jobs) };
        }
    }
}
