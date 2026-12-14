namespace WorldSim.Simulation;

internal static class RetirementRules
{
    // Approximate normal pension eligibility. Equal weighting is used when
    // sex-specific labour-force cohorts are unavailable.
    internal static (double Men, double Women) Ages(string id, int year)
    {
        static double Ramp(int year, int first, double speed, double cap) =>
            Math.Clamp((year - first + 1) * speed, 0, cap);
        var russian = year switch { < 2019 => 0, < 2021 => .5, < 2024 => 1.5, < 2026 => 3, < 2028 => 4, _ => 5 };
        return id switch
        {
            "RUS" => (60 + russian, 55 + russian),
            "UKR" => (60, 55 + Ramp(year, 2012, .5, 5)),
            "BLR" => (60 + Ramp(year, 2017, .5, 3), 55 + Ramp(year, 2017, .5, 3)),
            "UZB" => (60, 55),
            "KAZ" => (year < 2001 ? 62.5 : 63, year < 2001 ? 57.5 :
                58 + Ramp(year, 2018, .5, 3) + Ramp(year, 2028, .5, 2)),
            "POL" => (65 + (year >= 2017 ? 0 : Ramp(year, 2013, .25, 1)),
                60 + (year >= 2017 ? 0 : Ramp(year, 2013, .25, 1))),
            "NOR" => (67, 67),
            "USA" => (65 + Ramp(year, 2003, 1d / 6, 1) + Ramp(year, 2021, 1d / 6, 1),
                65 + Ramp(year, 2003, 1d / 6, 1) + Ramp(year, 2021, 1d / 6, 1)),
            _ => (65, 65)
        };
    }

    internal static double Mean(string id, int year)
    {
        var ages = Ages(id, year);
        return (ages.Men + ages.Women) / 2;
    }
}
