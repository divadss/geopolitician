namespace WorldSim.Core;

// A legal redenomination changes the display unit. All accounting is kept in
// opening units, so a change of scale cannot create a gain, a default or inflation.
public sealed record CurrencyScale(string Code, int Divisor)
{
    public static CurrencyScale? On(string currency, DateOnly date) => currency switch
    {
        "TJR" when date >= new DateOnly(2000, 10, 30) => new("TJS", 1000),
        "AFA" when date >= new DateOnly(2002, 10, 7) => new("AFN", 1000),
        "SRG" when date >= new DateOnly(2004, 1, 1) => new("SRD", 1000),
        "MGF" when date >= new DateOnly(2005, 1, 1) => new("MGA", 5),
        "AZM" when date >= new DateOnly(2006, 1, 1) => new("AZN", 5000),
        "TRL" when date >= new DateOnly(2005, 1, 1) => new("TRY", 1000000),
        "ROL" when date >= new DateOnly(2005, 7, 1) => new("RON", 10000),
        "MZM" when date >= new DateOnly(2006, 7, 1) => new("MZN", 1000),
        "ZWD" when date >= new DateOnly(2006, 8, 1) => new("ZWN", 1000),
        "SDD" when date >= new DateOnly(2007, 1, 10) => new("SDG", 100),
        "GHC" when date >= new DateOnly(2007, 7, 1) => new("GHS", 10000),
        "ZMK" when date >= new DateOnly(2013, 1, 1) => new("ZMW", 1000),
        "BYR" when date >= new DateOnly(2016, 7, 1) => new("BYN", 10000),
        "MRO" when date >= new DateOnly(2018, 1, 1) => new("MRU", 10),
        "STD" when date >= new DateOnly(2018, 1, 1) => new("STN", 1000),
        "SLL" when date >= new DateOnly(2022, 7, 1) => new("SLE", 1000),
        _ => null
    };
}
