using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// The regional books own total jobs, capital and GDP. This allocation changes
// their composition, never their sum. All signals used for orders, hiring and
// productivity refer to the previous close.
internal static class SectorNetwork
{
    // Rows are users, columns suppliers. Estimated direct intermediate inputs
    // per unit of activity, aggregated to six groups. Energy and farm inputs
    // affect availability but are not reordered through residual commerce.
    private static readonly double[,] Inputs =
    {
        { .09, .12, .09, .08, .01, .02 },
        { .07, .23, .12, .10, .06, .02 },
        { .01, .16, .08, .09, .03, .03 },
        { .05, .09, .04, .13, .05, .04 },
        { .00, .17, .03, .09, .15, .04 },
        { .00, .03, .01, .11, .13, .08 }
    };

    internal static double Input(int user, int supplier) => Inputs[user, supplier];

    internal static int Group(string sector) => sector switch
    {
        "Agriculture" => 0,
        "Metals" or "Chemicals" or "Machinery" or "Vehicles" or "Textiles" or "Construction" => 1,
        "Mining" or "Energy" => 2,
        "Electronics" or "IT and communications" => 4,
        "Finance" => 5,
        _ => 3
    };

    // Depreciation rates differ by industry. Reconcile surviving assets and
    // commissioned investment to the already depreciated regional stock.
    internal static double[] Capital(ImmutableArray<IndustryBranch> old, double stock, double[] shares,
        double[]? investments, double wear)
    {
        var allocation = new double[shares.Length];
        double surviving = 0;
        if (old.Length == shares.Length)
            for (int i = 0; i < old.Length; i++)
            {
                var rate = Group(old[i].Name) switch { 4 => 1.8, 2 => .75, 0 => .85, _ => 1 };
                allocation[i] = Math.Max(0, old[i].Capital * (1 - wear * rate));
                surviving += allocation[i];
            }
        var weights = surviving > 0 && investments != null ? investments : shares;
        var total = weights.Sum();
        var scale = surviving > stock ? stock / surviving : 1;
        var newStock = Math.Max(0, stock - surviving);
        NumericBatch.Scale(allocation, scale);
        for (int i = 0; i < allocation.Length; i++)
            allocation[i] += newStock * (total > 0 ? weights[i] / total : 1d / shares.Length);
        return allocation;
    }

    private static double Ratio(double part, double total) => total > 1e-10 ? Math.Clamp(part / total, 0, 1) : 0;
    private static double Ease(double old, double target, double speed) => old + speed * (target - old);

    internal static ProductionNetwork Close(ProductionNetwork? previous, ImmutableArray<IndustryBranch> branches,
        double coverage, double price, double education, double stress, CalibrationParameters p)
    {
        var speed = 1 / p.AdjustmentMonths;
        var ramp = Ease(previous?.Adjustment ?? 0, 1, speed);
        var va = branches.Sum(b => Math.Max(0, b.ValueAdded));
        var jobs = branches.Sum(b => b.Workers);
        var capital = branches.Sum(b => b.Capital);
        Span<double> mix = stackalloc double[6];
        Span<double> available = stackalloc double[6];
        Span<double> activity = stackalloc double[6];
        for (var i = 0; i < branches.Length; i++)
        {
            var b = branches[i];
            var k = Group(b.Name);
            var weight = .7 * Ratio(b.ValueAdded, va) + .3 * Ratio(b.Workers, jobs);
            mix[k] += weight;
            activity[k] += weight * Math.Clamp(b.Demand / Math.Max(.001, b.ValueAdded), .5, 1.5);
            available[k] += weight * Ratio(b.ValueAdded, Math.Max(.001, b.Demand));
        }
        var sum = 0d;
        for (int k = 0; k < 6; k++)
        {
            available[k] = mix[k] > 0 ? available[k] / mix[k] : 0;
            sum += mix[k];
        }
        if (sum == 0) mix[3] = 1;
        else NumericBatch.Divide(mix, sum);
        var m = previous?.Mix;
        var profile = m == null ? new EconomicMix(mix[0], mix[1], mix[2], mix[3], mix[4], mix[5]) :
            new(Ease(m.Farm, mix[0], speed), Ease(m.Industry, mix[1], speed), Ease(m.Resources, mix[2], speed),
                Ease(m.Services, mix[3], speed), Ease(m.Technology, mix[4], speed), Ease(m.Finance, mix[5], speed));
        Span<double> supplied = stackalloc double[6];
        double importNeed = 0;
        Span<double> coefficients = stackalloc double[6];
        Span<double> effective = stackalloc double[6];
        for (int source = 0; source < 6; source++)
        {
            var imported = source is 0 or 2 ? 0 : p.InputDependence * (1 - mix[source]);
            effective[source] = (1 - imported) * available[source] + imported * coverage;
        }
        for (int user = 0; user < 6; user++)
        {
            double required = 0;
            for (int source = 0; source < 6; source++)
            {
                var flow = Inputs[user, source];
                var imported = source is 0 or 2 ? 0 : p.InputDependence * (1 - mix[source]);
                required += flow;
                coefficients[source] = flow;
                importNeed += activity[user] * flow * imported;
            }
            supplied[user] = Ratio(NumericBatch.OrderedDot(coefficients, effective), required);
        }

        var rows = ImmutableArray.CreateBuilder<SectorPosition>(branches.Length);
        double output = 0, quality = 0, slack = 0;
        Span<double> capitalPower = branches.Length <= 128 ? stackalloc double[branches.Length] : new double[branches.Length];
        Span<double> labourPower = branches.Length <= 128 ? stackalloc double[branches.Length] : new double[branches.Length];
        for (int i = 0; i < branches.Length; i++)
        {
            var b = branches[i];
            var alpha = Group(b.Name) switch { 2 => .67, 1 => .41, 4 => .37, 0 => .31, _ => .24 };
            capitalPower[i] = Math.Pow(Ratio(b.Capital, capital), alpha);
            labourPower[i] = Math.Pow(Ratio(b.Workers, jobs), 1 - alpha);
        }
        NumericBatch.Product(capitalPower, labourPower, capitalPower);
        for (int i = 0; i < branches.Length; i++)
        {
            var b = branches[i];
            var prior = previous != null && i < previous.Sectors.Length && previous.Sectors[i].Sector == b.Name
                ? previous.Sectors[i] : null;
            var sector = Group(b.Name);
            var v = Ratio(b.ValueAdded, va);
            var labour = Ratio(b.Workers, jobs);
            // Cobb-Douglas in shares measures relative capacity only. Total
            // capital deepening and aggregate labour are already in real GDP.
            var potential = capitalPower[i];
            var relative = v > 1e-8 ? Math.Clamp(potential / v, .45, 1.65) : 1;
            var inputs = supplied[sector];
            var orders = Math.Clamp(b.Demand / Math.Max(.001, b.ValueAdded), 0, 1.5);
            var desired = Math.Min(1, .84 * orders / relative) * (1 - p.InputDependence * (1 - inputs));
            var utilization = Ease(prior?.Utilization ?? .84, desired, Math.Min(1, 4 * speed));
            // Internal allocation of retained profit in constant local prices.
            // Drawing the buffer cushions closures, never adds a sale or GDP.
            var realProfit = b.Profit / Math.Max(.001, price);
            var cash = prior?.Cash ?? 0;
            var saved = Math.Min(Math.Max(0, .35 * Math.Max(0, b.ValueAdded) / Math.Max(.001, price) - cash),
                p.CashRetention * Math.Max(0, realProfit));
            var used = Math.Min(cash, Math.Max(0, -realProfit));
            var hiring = p.LabourMobility * ramp * Math.Clamp(orders - 1 + .6 * (utilization - .84)
                + .12 * (relative - 1) - .2 * (1 - inputs), -.4, .4);
            rows.Add(new(b.Name, cash + saved - used, utilization, inputs, relative, hiring, saved, used));
            output += v * Math.Clamp(relative * utilization / .84 - 1, -.35, .35);
            quality += v * (.55 * (relative - 1) + .25 * (education - .5) - .2 * (1 - inputs));
            slack += labour * Math.Max(0, .84 - utilization);
        }
        // Structural changes operate as bounded levels, not monthly growth.
        var intensity = Math.Clamp(importNeed - .10 + .14 * profile.Industry + .22 * profile.Technology
            - .08 * profile.Resources, -.25, .4);
        var qualityTarget = Math.Clamp(quality + .18 * profile.Technology + .06 * profile.Finance, -.4, .4);
        var informal = p.InformalityResponse * (slack + .35 * stress + .3 * profile.Farm - .15 * education);
        return new(profile, rows.MoveToImmutable(), Ease(previous?.ImportIntensity ?? 0, intensity, speed),
            Ease(previous?.ExportQuality ?? 0, qualityTarget, speed),
            Ease(previous?.OutputEffect ?? 0, p.ProductionResponse * output, speed),
            Ease(previous?.InformalPressure ?? 0, informal, speed), ramp);
    }
}
