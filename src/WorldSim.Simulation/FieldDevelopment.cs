namespace WorldSim.Simulation;

// Staged appraisal adds recoverable energy to the underground stock.
// Capacity is monthly throughput, subject to the same utilisation,
// maintenance, route and settlement rules as the existing wells.
internal readonly record struct FieldDevelopment(double Deposit, double Capacity, double Decline)
{
    // Proved reserves change as operators appraise extensions of producing
    // fields. Development takes years and the marginal prospects run out.
    internal static double Appraisal(double baseline, double reserves, double effort, double technology, int months, double yieldFactor)
    {
        if (baseline <= 0 || reserves <= 0 || months <= 60) return 0;
        var scarcity = Math.Clamp((240 - reserves / baseline) / 144, 0, 1);
        var funding = Math.Clamp(effort, 0, 1);
        var rollout = Math.Min(1, (months - 60) / 36d) * Math.Exp(-Math.Max(0, months - 192) / 216d);
        return baseline * yieldFactor * scarcity * funding * Math.Clamp(Math.Sqrt(technology), .6, 1.3) * rollout;
    }

    // Recorded development programmes are an input to historical experiments only.
    internal static FieldDevelopment For(string id, int fuel, DateOnly month, double baseline, double effort)
    {
        if (baseline <= 0) return default;
        var funded = Math.Clamp(effort / .8, 0, 1);
        return (id, fuel) switch
        {
            // Caspian appraisal, then the offshore Kashagan production ramp.
            ("KAZ", 0) => new(
                month.Year is >= 2005 and < 2018 ? 49000d / (13 * 12) * funded : 0,
                month.Year is >= 2017 and < 2020 ? baseline * .36 / 36 * funded : 0, month.Year >= 2015 ? .0016 : 0),
            // Pressure maintenance absorbs part of investment in mature Gulf fields.
            ("KWT", 0) when month.Year >= 2006 => new(0, 0, .0026),
            // Southern gas fields feeding the Brazilian and Argentine pipelines.
            ("BOL", 1) when month.Year is >= 2000 and < 2015 =>
                new(2700d / 180 * funded, baseline * 5 / 180 * funded, 0),
            ("BOL", 1) when month.Year >= 2015 => new(0, 0, .006),
            _ => default
        };
    }
}
