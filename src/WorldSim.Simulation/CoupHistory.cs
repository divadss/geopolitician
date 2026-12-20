namespace WorldSim.Simulation;

internal static class CoupHistory
{
    // Powell & Thyne (2026), including defeated attempts. Years and counts
    // are censored at the scenario start, independently of regime classification.
    internal static (int Year, int Attempts) PriorCoups(string country) => country switch
    {
        "AFG" => (1992, 2),
        "AZE" => (1995, 2),
        "BDI" => (1996, 3),
        "BGD" => (1996, 1),
        "CIV" => (1999, 1),
        "COM" => (1999, 3),
        "DZA" => (1992, 1),
        "GIN" => (1996, 1),
        "GMB" => (1994, 2),
        "GNB" => (1999, 2),
        "HND" => (1999, 1),
        "HTI" => (1991, 2),
        "IRQ" => (1995, 3),
        "KHM" => (1997, 1),
        "LBR" => (1994, 1),
        "LBY" => (1993, 1),
        "LSO" => (1994, 2),
        "MDG" => (1992, 1),
        "MLI" => (1991, 2),
        "NER" => (1999, 2),
        "NGA" => (1993, 2),
        "PAK" => (1999, 1),
        "PER" => (1992, 1),
        "PHL" => (1990, 1),
        "PNG" => (1990, 1),
        "QAT" => (1996, 2),
        "RUS" => (1991, 1),
        "RWA" => (1994, 1),
        "SLE" => (1997, 5),
        "STP" => (1995, 1),
        "TCD" => (1993, 2),
        "TGO" => (1991, 4),
        "THA" => (1991, 1),
        "VEN" => (1992, 2),
        "ZMB" => (1997, 2),
        _ => (0, 0)
    };
}
