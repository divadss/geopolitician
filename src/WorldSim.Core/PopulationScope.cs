namespace WorldSim.Core;

/// <summary>Separate statistical areas within a simulated sovereign country.</summary>
public static class PopulationScope
{
    public static bool Separate(string country, string region) => country switch
    {
        "USA" => region is "ASM" or "GUM" or "MNP" or "PRI" or "UMI" or "VIR",
        "CHN" => region is "HKG" or "MAC",
        "DNK" => region is "FRO" or "GRL",
        "AUS" => region is "ATC" or "IOA" or "CSI" or "HMD" or "NFK",
        "NLD" => region is "ABW" or "CUW" or "SXM",
        "FRA" => region is "CLP" or "PYF" or "ATF" or "NCL" or "BLM" or "MAF" or "SPM" or "WLF",
        "GBR" => region is "WSB" or "AIA" or "BMU" or "IOT" or "VGB" or "CYM" or "ESB" or "FLK"
            or "GIB" or "GGY" or "IMN" or "JEY" or "MSR" or "PCN" or "SHN" or "SGS" or "TCA",
        _ => false
    };
}
