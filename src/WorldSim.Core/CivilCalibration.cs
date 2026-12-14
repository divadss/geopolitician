namespace WorldSim.Core;

// Historical inputs are separate from the saved simulation state. A missing
// observation leaves the scenario's existing model in force.
public sealed record CivilCalibration(
    Dictionary<string, string> Sources, Dictionary<string, double> Satisfaction,
    HouseholdSurvey[] Japan, Dictionary<string, WaterServices> WaterServices,
    Dictionary<string, long> Homes, RegisteredMoves[] Registered, int[] Permits,
    Dictionary<string, VitalProfile[]> VitalProfiles, Dictionary<string, UrbanTransitReference[]> Transit)
{
    public VitalProfile? Profile(string country, int year)
    {
        if (!VitalProfiles.TryGetValue(country, out var rows) || year < rows[0].Year) return null;
        return rows[Math.Min(rows.Length - 1, year - rows[0].Year)];
    }

    public HouseholdSurvey? Household(string country, DateOnly close) => country == "JPN"
        ? Japan.LastOrDefault(s => s.SurveyedThrough < close && close <= s.SurveyedThrough.AddYears(1))
        : null;

    // Keep national series attached to their original service territory.
    // In particular, do not export metropolitan values to overseas regions.
    public WaterServices? Networks(string country, string region)
    {
        if (!WaterServices.TryGetValue(country, out var networks)) return null;
        var matches = country switch
        {
            "CYP" => region.StartsWith("CY-", StringComparison.Ordinal),
            "DNK" => region.StartsWith("DK-", StringComparison.Ordinal),
            "FRA" => region.StartsWith("FR-", StringComparison.Ordinal) && region is not ("FR-GP" or "FR-GF" or "FR-RE" or "FR-MQ" or "FR-YT"),
            "GBR" => region.StartsWith("GB-", StringComparison.Ordinal),
            "NLD" => region.StartsWith("NL-", StringComparison.Ordinal) && !region.StartsWith("NL-BQ", StringComparison.Ordinal),
            "NOR" => region.StartsWith("NO-", StringComparison.Ordinal),
            "SRB" => region.StartsWith("RS-", StringComparison.Ordinal),
            _ => true
        };
        return matches ? networks : null;
    }
}

public sealed record WaterObservation(int Year, double Share);
public sealed record WaterServices(WaterObservation? PublicSupply, WaterObservation? Collection,
    WaterObservation? Treated, WaterObservation? UrbanTreatment, WaterObservation? Tertiary);
public sealed record RegisteredMoves(string From, string To, int Annual);
public sealed record HouseholdSurvey(DateOnly SurveyedThrough, double Finances, double Nonfinancial, double Happiness);
public sealed record VitalProfile(int Year, double[] Exposure, double[] Mortality);
public sealed record UrbanTransitReference(int Year, long AnnualTrips, double FareCoverage);
