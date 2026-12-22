using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class SouthernAfrica
{
    // WDI/ILO, shares of the corresponding labour force. A discouraged worker is
    // outside the workforce, never a second claim on employment or payroll.
    internal static (double Adult, double Youth)? Labour(string id) => id switch
    {
        "ZAF" => (.22788, .43185),
        "BWA" => (.15880, .32127),
        "NAM" => (.20300, .39243),
        "LSO" => (.16169, .22439),
        "SWZ" => (.24547, .48798),
        "MOZ" => (.02832, .06044),
        "ZWE" => (.05685, .11937),
        "ZMB" => (.12930, .22543),
        "AGO" => (.16646, .39012),
        "BRA" => (.10889, .20327),
        "KEN" => (.02884, .06763),
        "NGA" => (.03953, .07571),
        _ => null
    };

    // WDI, 2000 and 2004. Prevalence and treatment are proportions, TB per 100,000.
    private sealed record Health(double Life, double Later, double Hiv, double HivLater, double Tb, double TbLater, double Therapy);
    private static readonly Dictionary<string, Health> Profiles = new()
    {
        ["ZAF"] = new(58.368, 53.963, .127, .148, 762, 1150, .02),
        ["BWA"] = new(52.263, 53.573, .260, .245, 976, 826, .12),
        ["NAM"] = new(52.946, 52.175, .135, .137, 985, 1260, .03),
        ["ZWE"] = new(46.034, 46.043, .260, .208, 605, 607, .01),
        ["LSO"] = new(48.783, 44.039, .220, .232, 827, 1150, .01),
        ["SWZ"] = new(47.627, 43.906, .231, .259, 981, 1320, .03),
        ["ZMB"] = new(46.577, 50.540, .150, .139, 759, 631, .03),
        ["MOZ"] = new(49.476, 51.855, .088, .106, 336, 341, .01)
    };

    internal static ChronicCare? Care(CountryState country, DateOnly month)
    {
        if (!Profiles.TryGetValue(country.Id, out var h)) return null;
        var years = Math.Max(0, month.Year - 2000 + (month.Month - 6.5) / 12);
        var t = Math.Min(1, years / 4);
        var after = Math.Max(0, years - 4);
        var d = country.Development!;
        var services = Math.Clamp(.55 + d.Health - .45 * (country.EconomyReport?.Funding?.Stress ?? 0)
            - .35 * d.Observation.Shortfall, .25, 1.15);
        var goal = h.Therapy * t * t + (.92 - h.Therapy) * (1 - Math.Exp(-.12 * after));
        var last = country.Progress?.Care;
        var coverage = Math.Clamp(goal * services, Math.Max(0, (last?.Treatment ?? 0) - .01),
            Math.Min(1, (last?.Treatment ?? 0) + .012));
        var hiv = (h.Hiv + t * (h.HivLater - h.Hiv)) * Math.Exp(-.013 * after * coverage);
        var tb = (h.Tb + t * (h.TbLater - h.Tb)) * Math.Exp(-.045 * after * services);
        var burden = hiv * (1 - .86 * coverage) + tb / 30000;
        // The reference trend already includes historical deaths and treatment.
        var excess = burden - ((h.Hiv + t * (h.HivLater - h.Hiv)) * (1 - .86 * h.Therapy * t * t)
            + (h.Tb + t * (h.TbLater - h.Tb)) / 30000);
        var life = h.Life + t * (h.Later - h.Life) - 53 * excess + 7 * (1 - Math.Exp(-after / 24));
        return new(hiv, tb, coverage, burden, life, Math.Clamp(1 + 1.6 * excess, .67, 1.18));
    }

    // Disruption of land tenure and access to imported inputs. Repair is gradual
    // and depends on financing and currency stability after the initial shock.
    internal static double Disruption(CountryState country)
    {
        var old = country.Progress?.FarmDisruption ?? 0;
        var economy = country.EconomyReport;
        var stress = Math.Clamp(.48 * (economy?.Inflation ?? 0) + .35 * (economy?.Funding?.Stress ?? 0)
            + .3 * (1 - (country.Development?.InputCoverage ?? 1)), 0, 1);
        var tenure = 1 - (country.Institutions?.Practice.Axes.Economic.PropertyRights ?? 75) / 100;
        var farms = economy?.Industries.FirstOrDefault(b => b.Name == "Agriculture");
        var exposure = Math.Clamp((farms?.Workers ?? 0) / Math.Max(1, economy?.Labour.Workforce ?? 0) * 4, 0, 1);
        var displacement = Math.Max(0, stress - .25) * exposure * tenure * .12;
        return Math.Clamp(old + displacement * (1 - old) - old * .027 * (1 - .9 * stress), 0, 1);
    }

    internal static bool Sacu(string id) => id is "ZAF" or "BWA" or "LSO" or "SWZ" or "NAM";

    // Settle last month's customs receipts in a common currency. Shares proxy
    // intra-union imports and the development component of the agreement.
    internal static Dictionary<string, double> Pool(WorldState world, Scenario scenario)
    {
        var pool = new Dictionary<string, double>();
        var weights = new Dictionary<string, double>();
        foreach (var (i, c) in world.Countries.Index())
        {
            if (!Sacu(c.Id) || c.EconomyReport is not { } economy || c.Institutions?.HasState != true) continue;
            var quote = world.Currencies.First(f => f.Id == scenario.Countries[i].CurrencyId).UnitsPerDollar;
            pool[c.Id] = -Math.Max(0, economy.Treasury.Receipts.Customs) / quote;
            var weight = c.Id switch { "ZAF" => .49, "NAM" => .18, "BWA" => .17, "SWZ" => .09, _ => .07 };
            var share = economy.Suppliers.Where(s => Sacu(s.Supplier)).Sum(s => s.DeliveredUsd) /
                Math.Max(.001, economy.External.ImportsUsd);
            weights[c.Id] = weight * (1 + .4 * Math.Clamp(share, 0, 1));
        }
        var total = -pool.Values.Sum();
        var sum = weights.Values.Sum();
        foreach (var (id, weight) in weights) pool[id] += total * weight / sum;
        return pool;
    }
}
