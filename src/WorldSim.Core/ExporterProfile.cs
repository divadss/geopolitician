namespace WorldSim.Core;

// Opening estimates for World 2000. Volume additions are fractions of initial capacity,
// with no assumption that a financed project will find buyers for all of its output.
public sealed record ExporterProfile(double GasExpansion, double OilGrowth, double MiningShare,
    double ContractShare, double ContractWage, double Desalination, double FoodReserve,
    double PublicTake, int FundYear, double ElectricityGrowth)
{
    public bool Gulf => FoodReserve > 0;
    private static readonly Dictionary<string, ExporterProfile> Profiles = new()
    {
        ["QAT"] = new(.63, .040, .76, .68, .57, .41, 2.5, .47, 2005, .096),
        ["ARE"] = new(.18, .008, .47, .63, .64, .37, 2, .43, 1976, .003),
        ["BHR"] = new(0, -.006, .30, .58, .69, .27, 2.5, .32, 2006, .018),
        ["OMN"] = new(.84, -.062, .70, .61, .65, .21, 1.5, .42, 1980, .074),
        ["KWT"] = new(.135, .016, .78, .54, .58, .44, 2.5, .50, 1953, .050),
        ["SAU"] = new(.32, .022, .70, .59, .61, .23, 1.5, .48, 1971, .055),
        ["BRN"] = new(.115, .003, .76, .43, .73, 0, 0, .43, 1983, .055),
        ["NOR"] = new(.60, -.022, .43, .07, .78, 0, 0, .09, 1996, 0)
    };

    public static ExporterProfile? For(string id) => Profiles.GetValueOrDefault(id);

    public static string? LocalSector(string region) => region switch
    {
        "QA-DA" or "AE-DU" or "KW-KU" or "BH-13" or "OM-MA" or "SA-01" => "Finance",
        "QA-KH" or "QA-WA" or "AE-AZ" or "SA-04" or "KW-AH" or "BH-14" or "OM-WU" => "Energy",
        "QA-ZA" or "QA-RA" => "Services",
        "QA-MS" or "QA-US" => "Agriculture",
        _ => null
    };
}
