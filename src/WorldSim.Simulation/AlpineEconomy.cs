using WorldSim.Core;

namespace WorldSim.Simulation;

// Ratios to opening prices unless noted. Portfolios belong to clients, not the bank.
internal static class AlpineEconomy
{
    // The banking balance and annual output are both in local currency.
    // Foreign funding and asset depth support intermediation, but distress
    // and a closed capital account can remove the advantage again.
    internal static double Fees(CountryState country)
    {
        if (country.Banking?.Balance is not { Assets: > 0, Equity: > 0 } bank ||
            country.EconomyReport is not { Treasury.AnnualNominal: > 0 } report) return 0;
        var depth = Math.Clamp((bank.Assets / report.Treasury.AnnualNominal.Value - .8) / 2, 0, 1);
        var business = Math.Clamp((bank.OtherAssets + bank.OtherFunding) / bank.Assets, 0, 1);
        var access = Math.Clamp(report.External.Openness - (report.Funding?.Stress ?? 0), 0, 1);
        return .04 * depth * Math.Min(1, 2 * business) * access;
    }

    internal static double Haven(CountryState country)
    {
        if (country.Banking?.Balance is not { Equity: > 0 } bank || country.EconomyReport is not { } report) return 0;
        var trust = Math.Clamp((report.External.Credibility - .55) / .35, 0, 1);
        var safety = Math.Clamp(1 - 4 * bank.NonperformingShare - 10 * report.Finance.RunShare
            - 3 * Math.Abs(report.External.ExchangePressure) - (report.Funding?.Stress ?? 0), 0, 1);
        // Even a credible issuer needs a liquid market for reserve assets.
        var depth = Math.Clamp(bank.Assets / Math.Max(.001, report.Treasury.AnnualNominal ?? double.MaxValue) - .8, 0, 1);
        return Math.Min(.12, .025 * depth + 3 * Fees(country)) * safety * trust;
    }

    internal static double HavenDemand(double haven, double stress, double confidence) =>
        haven * Math.Clamp(stress, 0, 1) * Math.Clamp(confidence, 0, 1);

    internal static double Elasticity(string? sector) => sector switch
    {
        "Pharmaceuticals" => .18,
        "Precision machinery" => .42,
        "Finance" => .36,
        "Tourism" => 1.15,
        "Electronics" => .85,
        _ => .65
    };

    internal static double Tax(double federal, StateBudget? ledger)
    {
        if (ledger is not { Spending: > 0, Coverage: > 0 }) return federal;
        var service = ledger.Interest / ledger.Spending;
        var resources = ledger.OwnReceipts / ledger.Spending;
        return Math.Clamp(federal * (1 + ledger.Coverage * Math.Clamp(service - .10 * resources, -.10, .12)), 0, .60);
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

    internal static double Access(RegionState destination)
    {
        var capacity = destination.Transport is { } t ? .65 + .0035 * (t.MotorwayAccess + t.RailAccess) : 1;
        return capacity * (1 - InfrastructureLedger.Transport(destination));
    }
}
