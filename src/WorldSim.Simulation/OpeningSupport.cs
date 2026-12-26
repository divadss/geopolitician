using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class OpeningSupport
{
    // One fit at the first survey. The margins are residents by region
    // and opening support by party, never seats at a later election.
    internal static double[][] Fit((string Id, long Residents)[] regions, double[] target, PartyBase?[] profiles)
    {
        var rows = new double[regions.Length][];
        double population = 0;
        var known = target.Sum();
        for (var r = 0; r < regions.Length; r++)
        {
            var (region, residents) = regions[r];
            population += residents;
            var row = rows[r] = new double[target.Length];
            for (var i = 0; i < row.Length; i++)
            {
                var scale = profiles[i] is { } area ? area.Regions.GetValueOrDefault(region, area.Elsewhere) : 1;
                row[i] = target[i] * scale;
            }
            PoliticalMonth.Normalize(row);
        }
        if (population <= 0 || known <= 0) return rows;
        var factors = new double[target.Length];
        // Iterative proportional fitting preserves the relative local odds.
        // Tight local concentrations can take more iterations to balance.
        for (var step = 0; step < 80; step++)
        {
            Array.Clear(factors);
            for (var r = 0; r < rows.Length; r++)
            {
                var row = rows[r];
                var weight = regions[r].Residents / population;
                for (var i = 0; i < row.Length; i++) factors[i] += row[i] * weight;
            }
            double largest = 0;
            for (var i = 0; i < factors.Length; i++)
            {
                var expected = target[i] * 100 / known;
                largest = Math.Max(largest, Math.Abs(expected - factors[i]));
                factors[i] = factors[i] > 0 ? expected / factors[i] : 0;
            }
            if (largest < .0001) break;
            foreach (var row in rows)
            {
                for (var i = 0; i < row.Length; i++) row[i] *= factors[i];
                PoliticalMonth.Normalize(row);
            }
        }
        return rows;
    }
}
