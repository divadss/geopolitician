using System.Globalization;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class MerchandiseData
{
    internal static readonly string[] Products = ["Chemicals", "Medicines", "Polymers", "Paper", "Textiles",
        "Steel", "Metals", "Parts", "Machinery", "Electronics", "Chips", "Vehicles", "TransportEquipment",
        "Instruments", "Consumer", "IT", "Finance", "Freight", "Insurance", "Licences"];
    internal const int Goods = 15, Count = 20;
    internal static int Use(int k) => k switch { >= Goods => 3, 8 or 11 or 12 or 13 => 0, 1 or 4 or 14 => 2, _ => 1 };
    internal static double CargoValue(TradeInvoice invoice)
    {
        var amount = 0d;
        for (var k = 0; k < Goods && k < invoice.Goods.Length; k++)
            amount += invoice.Goods[k];
        return amount;
    }

    internal sealed class Pattern
    {
        internal readonly double[] Exports = new double[22], Imports = new double[22];
        internal double Exposure, Size;
        internal NationalIndustry Industry = null!;

        internal void Finish(string id)
        {
            var trade = EconomicHistory.Commerce(id);
            Size = Imports.Take(Goods).Sum();
            var total = Exports.Take(18).Sum();
            var mining = total > 0 ? (Exports[16] + Exports[17]) / total : Math.Clamp(trade?.Exports ?? .12, .02, .5);
            Exposure = total > 0 ? mining + (.85 * Exports[15] + .55 * (Exports[5] + Exports[6])) / total : mining;
            string[] groups = ["Chemicals", "Textiles", "Metals", "Machinery", "Electronics", "Vehicles"];
            int[] industry = [0, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4, 5, 5, 3, 1];
            var inputs = new Dictionary<string, InputDependence>();
            var weights = new double[groups.Length];
            for (var j = 0; j < groups.Length; j++)
            {
                double imports = 0, exports = 0;
                for (int k = 0; k < Goods; k++)
                    if (industry[k] == j) { imports += Imports[k]; exports += Exports[k]; }
                var penetration = (imports + 1) / (imports + exports + 2);
                weights[j] = Math.Sqrt(1 + 18 * (exports + .2 * imports) / (1 + total + .2 * Size));
                inputs[groups[j]] = new(Math.Clamp(.10 + .37 * penetration + .22 * (trade?.Imports ?? .2), .1, .84),
                    .32 + .15 * penetration + (j > 2 ? .11 : 0));
            }
            IndustryWeights Mix(double capital)
            {
                var shares = weights.Select((x, j) => x * (j == 1 ? 2 - capital : j == 2 ? capital : 1)).ToArray();
                var sum = shares.Sum();
                return new((.05 + .43 * mining) * capital, .32 - .15 * mining,
                    groups.Index().ToDictionary(p => p.Item, p => .46 * shares[p.Index] / sum));
            }
            Industry = new(Mix(1), Mix(.83), inputs, Mix(.75), Mix(1.16));
            var supply = Exports.Take(Goods).Sum();
            for (int k = 0; k < Goods; k++)
            {
                Imports[k] = (Imports[k] + 1) / (Size + Goods);
                Exports[k] = (Exports[k] + 1) / (supply + Goods);
            }
        }
    }

    private static readonly Dictionary<(string, string), double[]> Pairs = [];
    private static readonly Dictionary<string, Pattern> Profiles = new(StringComparer.Ordinal);
    private static readonly Pattern Empty = new();
    static MerchandiseData()
    {
        using var stream = typeof(MerchandiseData).Assembly.GetManifestResourceStream("merchandise-2000.tsv");
        using var input = new StreamReader(stream!);
        if (input.ReadLine()?.Split('\t').Skip(2).Take(Goods).SequenceEqual(Products.Take(Goods)) != true)
            throw new InvalidDataException("Invalid merchandise chapters");
        while (input.ReadLine() is { } line)
        {
            var fields = line.Split('\t');
            var row = new double[22];
            var seller = Get(fields[0]);
            var buyer = Get(fields[1]);
            for (int i = 0; i < row.Length; i++)
            {
                row[i] = long.Parse(fields[i + 2], NumberStyles.None, CultureInfo.InvariantCulture);
                seller.Exports[i] += row[i];
                buyer.Imports[i] += row[i];
            }
            Pairs.Add((fields[0], fields[1]), row);
        }
        foreach (var id in EconomicHistory.TradeCountries) Get(id);
        foreach (var (id, p) in Profiles) p.Finish(id);
        Empty.Finish("");
        static Pattern Get(string id)
        {
            if (!Profiles.TryGetValue(id, out var p)) Profiles.Add(id, p = new());
            return p;
        }
    }
    internal static Pattern Profile(string id) => Profiles.GetValueOrDefault(id, Empty);
    internal static double[]? Route(string from, string to) => Pairs.GetValueOrDefault((from, to));
    internal static IndustrialBasket Basket(string from, string to)
    {
        var row = Route(from, to);
        var weights = new double[4];
        for (int i = 0; i < weights.Length; i++)
            weights[i] = 1 + (row?[18 + i] ?? 0) + .002 * Math.Sqrt(Profile(from).Exports[18 + i] * Profile(to).Imports[18 + i]);
        var sum = weights.Sum();
        for (int i = 0; i < weights.Length; i++) weights[i] /= sum;
        return new(weights, null, null, null);
    }
}
