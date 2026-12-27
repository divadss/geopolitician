using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CoupHistory
{
    // Powell & Thyne (2026), 1982–99 only. Keep the last actual transfer
    // of power separately from up to three recent attempts of either outcome.
    internal static (DateOnly? Takeover, InterventionHistory? Attempts) Opening(string country) => country switch
    {
        "AFG" => (new(1992, 4, 15), new(new(1992, 4, 15), new(1990, 3, 7))),
        "ARE" => (null, new(new(1987, 6, 16))),
        "ARG" => (null, new(new(1988, 12, 2))),
        "AZE" => (null, new(new(1995, 3, 13), new(1994, 10, 4))),
        "BDI" => (new(1996, 7, 25), new(new(1996, 7, 25), new(1993, 10, 21), new(1993, 7, 3))),
        "BFA" => (new(1987, 10, 15), new(new(1987, 10, 15), new(1983, 8, 4), new(1982, 11, 7))),
        "BGD" => (new(1982, 3, 24), new(new(1996, 5, 20), new(1982, 3, 24))),
        "BOL" => (null, new(new(1984, 6, 30))),
        "CIV" => (new(1999, 12, 24), new(new(1999, 12, 24))),
        "CMR" => (null, new(new(1984, 4, 6))),
        "COM" => (new(1999, 4, 30), new(new(1999, 4, 30), new(1992, 9, 26), new(1991, 8, 3))),
        "DZA" => (new(1992, 1, 11), new(new(1992, 1, 11))),
        "ECU" => (null, new(new(1986, 3, 8))),
        "ETH" => (null, new(new(1989, 5, 16))),
        "FJI" => (new(1987, 5, 14), new(new(1987, 5, 14))),
        "GHA" => (null, new(new(1984, 3, 23), new(1983, 6, 19), new(1982, 11, 23))),
        "GIN" => (new(1984, 4, 3), new(new(1996, 2, 3), new(1985, 7, 4), new(1984, 4, 3))),
        "GMB" => (new(1994, 7, 23), new(new(1994, 11, 11), new(1994, 7, 23))),
        "GNB" => (new(1999, 5, 7), new(new(1999, 5, 7), new(1998, 6, 7))),
        "GRD" => (new(1983, 10, 14), new(new(1983, 10, 14))),
        "GTM" => (new(1983, 8, 8), new(new(1989, 5, 9), new(1988, 5, 11), new(1983, 8, 8))),
        "HND" => (null, new(new(1999, 7, 30))),
        "HTI" => (new(1991, 9, 30), new(new(1991, 9, 30), new(1991, 1, 7), new(1989, 4, 5))),
        "IRQ" => (null, new(new(1995, 6, 15), new(1992, 6, 15), new(1991, 9, 23))),
        "KEN" => (null, new(new(1982, 8, 1))),
        "KHM" => (new(1997, 7, 5), new(new(1997, 7, 5))),
        "LBR" => (null, new(new(1994, 9, 15), new(1985, 11, 12), new(1985, 4, 1))),
        "LBY" => (null, new(new(1993, 10, 23))),
        "LSO" => (new(1994, 8, 17), new(new(1994, 8, 17), new(1991, 4, 30), new(1986, 1, 20))),
        "MDG" => (null, new(new(1992, 7, 29))),
        "MLI" => (new(1991, 3, 26), new(new(1991, 7, 14), new(1991, 3, 26))),
        "MMR" => (new(1988, 9, 18), new(new(1988, 9, 18))),
        "MRT" => (new(1984, 12, 12), new(new(1984, 12, 12), new(1982, 2, 6))),
        "NER" => (new(1999, 4, 9), new(new(1999, 4, 9), new(1996, 1, 27), new(1983, 10, 5))),
        "NGA" => (new(1993, 11, 17), new(new(1993, 11, 17), new(1990, 4, 22), new(1985, 8, 27))),
        "PAK" => (new(1999, 10, 12), new(new(1999, 10, 12))),
        "PAN" => (null, new(new(1989, 10, 3), new(1988, 3, 16))),
        "PER" => (null, new(new(1992, 11, 13))),
        "PHL" => (null, new(new(1990, 10, 4), new(1989, 12, 1), new(1987, 8, 27))),
        "PNG" => (null, new(new(1990, 3, 14))),
        "PRY" => (new(1989, 2, 3), new(new(1989, 2, 3))),
        "QAT" => (new(1995, 6, 27), new(new(1996, 2, 20), new(1995, 6, 27))),
        "RUS" => (null, new(new(1991, 8, 21))),
        "RWA" => (new(1994, 4, 7), new(new(1994, 4, 7))),
        "SDN" => (new(1989, 6, 30), new(new(1989, 6, 30), new(1985, 4, 6))),
        "SLE" => (new(1997, 5, 25), new(new(1997, 5, 25), new(1996, 1, 16), new(1995, 10, 2))),
        "STP" => (null, new(new(1995, 8, 15))),
        "SWZ" => (new(1983, 8, 10), new(new(1983, 8, 10))),
        "SYR" => (null, new(new(1982, 1, 31))),
        "TCD" => (null, new(new(1993, 1, 27), new(1991, 10, 13), new(1989, 4, 1))),
        "TGO" => (null, new(new(1991, 12, 15), new(1991, 11, 28), new(1991, 10, 7))),
        "THA" => (new(1991, 2, 23), new(new(1991, 2, 23), new(1985, 9, 9))),
        "TUN" => (new(1987, 11, 7), new(new(1987, 11, 7))),
        "UGA" => (new(1985, 7, 27), new(new(1985, 7, 27))),
        "VEN" => (null, new(new(1992, 11, 27), new(1992, 2, 4))),
        "ZMB" => (null, new(new(1997, 10, 28), new(1990, 6, 30))),
        _ => default
    };
}
