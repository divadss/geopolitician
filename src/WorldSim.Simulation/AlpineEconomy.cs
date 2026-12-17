using WorldSim.Core;

namespace WorldSim.Simulation;

// Ratios to opening prices unless noted. Portfolios belong to clients, not the bank.
internal static class AlpineEconomy
{
    internal static double Fees(string id) => id switch
    {
        "CHE" => .025,
        "LUX" => .04,
        "SGP" => .018,
        _ => 0
    };

    internal static double HavenDemand(string id, double stress, double confidence) =>
        (id switch { "CHE" => .12, "JPN" => .045, "USA" => .025, _ => 0 }) *
        Math.Clamp(stress, 0, 1) * Math.Clamp(confidence, 0, 1);

    internal static double Elasticity(string? sector) => sector switch
    {
        "Pharmaceuticals" => .18,
        "Precision machinery" => .42,
        "Finance" => .36,
        "Tourism" => 1.15,
        "Electronics" => .85,
        _ => .65
    };

    internal static double Tax(string region, double federal, StateBudget? ledger)
    {
        var local = region switch
        {
            "CH-ZG" or "CH-SZ" or "CH-NW" => -.22,
            "CH-GE" or "CH-VD" or "CH-NE" or "CH-JU" => .12,
            "CH-ZH" or "CH-OW" => -.06,
            _ => .02
        };
        var service = ledger is { Spending: > 0 } ? Math.Clamp(ledger.Interest / ledger.Spending - .04, -.04, .1) : 0;
        return Math.Clamp(federal * (1 + local + service), 0, .6);
    }

    internal static double Matching(RegionDefinition region, EconomicReport report)
    {
        var labour = report.Labour;
        var skill = Math.Clamp((labour.SkillShortage + .3 * labour.Vacancies) / Math.Max(1, labour.Workforce), 0, .08);
        var housing = Math.Clamp(report.Housing.RentBurden - .2, 0, .5);
        var skilled = RegionalProfile.For(region.Id)?.Research ?? 1;
        var commute = (labour.Mobility?.IncomingCommuters ?? 0) / Math.Max(1, labour.Workforce);
        return Math.Clamp(.018 * skilled + .5 * skill + .04 * housing + .15 * Math.Max(0, .02 - (report.AnnualGrowth ?? .02))
            - .05 * commute, 0, .045);
    }

    internal static double Access(string region, DateOnly month, RegionState destination)
    {
        var phase = month < new DateOnly(2002, 6, 1) ? 1 : month < new DateOnly(2004, 6, 1) ? 1.08 :
            month < new DateOnly(2007, 6, 1) ? 1.17 : 1.25;
        var border = region switch
        {
            "CH-GE" or "CH-TI" or "CH-BS" => 1.35,
            "CH-NE" or "CH-JU" or "CH-BL" or "CH-SH" => 1.15,
            _ => .9
        };
        var capacity = destination.Transport is { } t ? .65 + .0035 * (t.MotorwayAccess + t.RailAccess) : 1;
        return phase * border * capacity * (1 - InfrastructureLedger.Transport(destination));
    }
}
