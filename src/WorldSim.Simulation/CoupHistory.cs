using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CoupHistory
{
    // Powell & Thyne (2026), 1990–99 only. Keep the last actual transfer
    // of power separately from up to three recent attempts of either outcome.
    internal static (DateOnly? Takeover, InterventionHistory? Attempts) Opening(string country) => country switch
    {
        "AFG" => (new(1992, 4, 15), new(new(1992, 4, 15), new(1990, 3, 7))),
        "AZE" => (null, new(new(1995, 3, 13), new(1994, 10, 4))),
        "BDI" => (new(1996, 7, 25), new(new(1996, 7, 25), new(1993, 10, 21), new(1993, 7, 3))),
        "BGD" => (null, new(new(1996, 5, 20))),
        "CIV" => (new(1999, 12, 24), new(new(1999, 12, 24))),
        "COM" => (new(1999, 4, 30), new(new(1999, 4, 30), new(1992, 9, 26), new(1991, 8, 3))),
        "DZA" => (new(1992, 1, 11), new(new(1992, 1, 11))),
        "GIN" => (null, new(new(1996, 2, 3))),
        "GMB" => (new(1994, 7, 23), new(new(1994, 11, 11), new(1994, 7, 23))),
        "GNB" => (new(1999, 5, 7), new(new(1999, 5, 7), new(1998, 6, 7))),
        "HND" => (null, new(new(1999, 7, 30))),
        "HTI" => (new(1991, 9, 30), new(new(1991, 9, 30), new(1991, 1, 7))),
        "IRQ" => (null, new(new(1995, 6, 15), new(1992, 6, 15), new(1991, 9, 23))),
        "KHM" => (new(1997, 7, 5), new(new(1997, 7, 5))),
        "LBR" => (null, new(new(1994, 9, 15))),
        "LBY" => (null, new(new(1993, 10, 23))),
        "LSO" => (new(1994, 8, 17), new(new(1994, 8, 17), new(1991, 4, 30))),
        "MDG" => (null, new(new(1992, 7, 29))),
        "MLI" => (new(1991, 3, 26), new(new(1991, 7, 14), new(1991, 3, 26))),
        "NER" => (new(1999, 4, 9), new(new(1999, 4, 9), new(1996, 1, 27))),
        "NGA" => (new(1993, 11, 17), new(new(1993, 11, 17), new(1990, 4, 22))),
        "PAK" => (new(1999, 10, 12), new(new(1999, 10, 12))),
        "PER" => (null, new(new(1992, 11, 13))),
        "PHL" => (null, new(new(1990, 10, 4))),
        "PNG" => (null, new(new(1990, 3, 14))),
        "QAT" => (new(1995, 6, 27), new(new(1996, 2, 20), new(1995, 6, 27))),
        "RUS" => (null, new(new(1991, 8, 21))),
        "RWA" => (new(1994, 4, 7), new(new(1994, 4, 7))),
        "SLE" => (new(1997, 5, 25), new(new(1997, 5, 25), new(1996, 1, 16), new(1995, 10, 2))),
        "STP" => (null, new(new(1995, 8, 15))),
        "TCD" => (null, new(new(1993, 1, 27), new(1991, 10, 13))),
        "TGO" => (null, new(new(1991, 12, 15), new(1991, 11, 28), new(1991, 10, 7))),
        "THA" => (new(1991, 2, 23), new(new(1991, 2, 23))),
        "VEN" => (null, new(new(1992, 11, 27), new(1992, 2, 4))),
        "ZMB" => (null, new(new(1997, 10, 28), new(1990, 6, 30))),
        _ => default
    };
}
