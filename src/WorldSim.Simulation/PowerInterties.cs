using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    // Zone 1 is the central grid. The other zone may be an island or a
    // different synchronous area. Only the opening ratings are inherited.
    private readonly record struct GridBoundary(int Area, string Site, string Peer, int Megawatts);
    private static readonly GridBoundary[] FrequencyInterfaces =
        [new(2, "JP-01", "JP-02", 600), new(0, "JP-20", "JP-19", 900)];
    private static readonly GridBoundary[] StraitInterfaces = [new(0, "DK-83", "DK-85", 0)];

    internal static DomesticTie AssessTie(DomesticTie previous, double stranded, double finance, double gdp,
        DateOnly month)
    {
        if (previous.BuildingMw > 0) return previous;
        var mw = Math.Max(0, stranded) * 1e6 / (24 * DateTime.DaysInMonth(month.Year, month.Month));
        var pressure = mw >= 20 ? Math.Min(6, previous.CongestedMonths + 1) : Math.Max(0, previous.CongestedMonths - 1);
        // Keep enough room in the investment programme for ordinary grid work.
        var feasible = Math.Min(500, .004 * gdp * DomesticTie.Duration / DomesticTie.CostPerMw);
        if (pressure < 6 || finance < .5 || feasible < 20) return previous with { CongestedMonths = pressure };
        return previous with { BuildingMw = Math.Min(mw, feasible), CongestedMonths = 0 };
    }

    private static void ExchangeAcrossZones(Book b, PowerGrid[] grid, Dictionary<string, PowerGrid>? prior,
        DateOnly month, ReadOnlySpan<GridBoundary> ties, ReadOnlySpan<double> exports, ReadOnlySpan<double> deficits,
        Span<double> sent, Span<double> received, ref double spill, bool autonomous)
    {
        foreach (var channel in ties)
        {
            var index = Array.FindIndex(grid, g => g.Region == channel.Site);
            if (index < 0 || !Array.Exists(grid, g => g.Region == channel.Peer)) continue;
            var other = channel.Area;
            var state = prior?.GetValueOrDefault(channel.Site)?.Tie ?? new DomesticTie(channel.Peer, channel.Megawatts);
            var mw = state.CapacityMw;
            if (!autonomous)
                mw = other == 2 ? (month.Year >= 2019 ? 900 : 600) :
                    month.Year >= 2021 ? 2100 : month.Year >= 2013 ? 1200 : month.Year >= 2006 ? 1000 : 900;
            var from = exports[other] > deficits[other] ? other : 1;
            var to = from == 1 ? other : 1;
            var amount = Intertie(exports[from] - sent[from], deficits[to] - received[to], mw, month);
            sent[from] += amount;
            received[to] += amount;
            spill -= amount;
            if (!autonomous) continue;
            var stranded = Math.Min(exports[from] - sent[from], deficits[to] - received[to]);
            var proposal = AssessTie(state, stranded, b.Finance, b.Gdp, month);
            b.Investment += b.Construction.ScheduleTie(b.Id, index, proposal);
            grid[index] = grid[index] with { Tie = proposal };
        }
    }
}
