using System.Text.Json;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Shares are relative to the industrial part of settled value added, wages,
// employment and investment. Other activities retain their own allocations.
internal sealed record IndustryWeights(double Mining, double Construction,
    Dictionary<string, double> Manufacturing)
{
    internal static bool Industrial(int index) => index is >= 2 and <= 8 or 14;

    internal double[] Allocate(string[] names, double[] estimates)
    {
        var total = 0d;
        for (var i = 0; i < names.Length; i++)
            if (Industrial(i) && i is not (2 or 8)) total += estimates[i];
        var residual = 1 - Manufacturing.Values.Sum();
        var result = new double[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            if (!Industrial(i)) continue;
            result[i] = i switch
            {
                2 => Mining,
                8 => Construction,
                _ => (1 - Mining - Construction) *
                    (Manufacturing.GetValueOrDefault(names[i]) + residual * estimates[i] / total)
            };
        }
        return result;
    }

    internal bool Valid => Mining > 0 && Construction > 0 && Mining + Construction < 1 &&
        Manufacturing.All(k => k.Key is ("Metals" or "Chemicals" or "Machinery" or "Vehicles" or "Electronics" or "Textiles")
            && k.Value > 0) && Manufacturing.Values.Sum() < 1;
}

internal sealed record InputDependence(double Imported, double Intensity);

internal sealed record NationalIndustry(IndustryWeights Value, IndustryWeights Payroll,
    Dictionary<string, InputDependence> Inputs, IndustryWeights? Employment, IndustryWeights? Investment)
{
    // Apply the same capacity and demand response to every measured series.
    // Normalize within the original industry envelope so nothing is credited twice.
    internal static double[] Redistribute(double[] total, double[] reference, double[] activity)
    {
        var values = (double[])total.Clone();
        var observed = 0d;
        var adjusted = 0d;
        for (var i = 0; i < total.Length; i++)
        {
            if (!IndustryWeights.Industrial(i)) continue;
            observed += total[i];
            values[i] = reference[i] * activity[i];
            adjusted += values[i];
        }
        if (adjusted <= 0) return total;
        for (var i = 0; i < total.Length; i++)
            if (IndustryWeights.Industrial(i)) values[i] *= observed / adjusted;
        return values;
    }
}

// Order of the four customs chapters is HS 84, 85, 72 and 87.
// Monthly weights are expressed in units of the route's average monthly value.
internal sealed record IndustrialBasket(double[] Weights, double[][]? Months, double[]? Assessed, double[]? Charges)
{
    internal double Factor(int month) => Months?[month - 1].Sum() ?? 1;

    internal IndustrialDuties Apply(IndustrialDuties rates, int month)
    {
        var w = Months?[month - 1] ?? Weights;
        return rates with { Basket = new(w[0], w[1], w[2], w[3]) };
    }

    internal double Average(IndustrialDuties rates, int month) => Apply(rates, month).Average;

    internal IndustrialDuties? EffectiveRates => Assessed == null ? null : new(Assessed[0], Assessed[1], Assessed[2], Assessed[3]);

    internal double? Freight(int month) => Charges == null ? null :
        Average(new(Charges[0], Charges[1], Charges[2], Charges[3]), month);

    internal bool Valid => Weights.Length == 4 && Weights.All(w => w > 0) && Math.Abs(Weights.Sum() - 1) < 1e-10
        && (Assessed == null || Assessed.Length == 4 && Assessed.All(x => x is >= 0 and <= 1))
        && (Charges == null || Charges.Length == 4 && Charges.All(x => x is >= 0 and <= 1))
        && (Months == null || Months.Length == 12 && Months.All(m => m.Length == 4 && m.All(w => w > 0))
            && Enumerable.Range(0, 4).All(i => Math.Abs(Months.Average(m => m[i]) - Weights[i]) < 1e-10));
}

internal static class IndustrialAccounts
{
    private sealed record Catalog(int Year, int[] Chapters, Dictionary<string, NationalIndustry> Industries,
        Dictionary<string, IndustrialBasket> Routes, Dictionary<string, double> BusinessResearch);

    private static readonly Catalog Data = Load();

    internal static NationalIndustry? Survey(string country) => Data.Industries.GetValueOrDefault(country) ?? MerchandiseData.Profile(country).Industry;

    internal static IndustrialBasket? Route(string from, string to) => Data.Routes.GetValueOrDefault(from + "-" + to);

    internal static double? BusinessShare(string country) => Data.BusinessResearch.TryGetValue(country, out var share) ? share : null;

    private static Catalog Load()
    {
        using var stream = typeof(IndustrialAccounts).Assembly.GetManifestResourceStream("industrial-accounts-2000.json");
        var data = JsonSerializer.Deserialize<Catalog>(stream!, JsonSerializerOptions.Web)!;
        if (data.Year != 2000 || data.Chapters is not [84, 85, 72, 87]
            || data.Industries.Values.Any(i => !i.Value.Valid || !i.Payroll.Valid || i.Employment?.Valid == false
                || i.Investment?.Valid == false || i.Inputs.Values.Any(x => x.Imported is < 0 or > 1 || x.Intensity is < 0 or > 1))
            || data.Routes.Values.Any(r => !r.Valid) || data.BusinessResearch.Values.Any(s => s is < 0 or > 1))
            throw new InvalidDataException("Invalid industrial opening accounts.");
        return data;
    }
}
