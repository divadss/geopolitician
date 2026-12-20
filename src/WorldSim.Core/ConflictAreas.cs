using System.Collections.Immutable;

namespace WorldSim.Core;

// A focal area may cover only part of its parent region or adjoining waters.
// Its competing claims carry no fiscal or international title.
public sealed record ConflictArea(string First, string Second, string Region, string Name, string Kind,
    double Share = 1, double Salience = 0, double? OpeningControl = null)
{
    public string Pair => BilateralDiplomacy.Key(First, Second);
    public bool Maritime => Kind == "EEZ";
    public static readonly ImmutableArray<ConflictArea> World2000 =
    [
        new("ARM","AZE","AZ-XA","Nagorno-Karabakh","Community",.8,85,90),
        new("RUS","GEO","GE-AB","Abkhazia","Community",.95,36),
        new("SRB","KOS","KOS","Northern Kosovo","Community",.12,78),
        new("ISR","PSX","PS-GZZ","Gaza","Community",1,65),
        new("ISR","PSX","PS-WBK","West Bank","Community",.62,80,60),
        new("ISR","LBN","LB-JA","Southern Lebanon","Community",.25,52,60),
        new("ISR","SYR","SY-QU","Golan Heights","Territory",.55,84,90),
        new("MAR","SAH","SAH","Western Sahara","Territory",.8,90,75),
        new("NGA","CMR","CM-SW","Bakassi","Resources",.04,62,70),
        new("COD","RWA","CD-NK","North Kivu","Resources",.35,48),
        new("THA","KHM","KH-13","Preah Vihear","Territory",.01,30),
        new("ARG","GBR","FLK","Falkland Islands","Territory",1,78),
        new("JPN","RUS","RU-SAK","Southern Kurils","Territory",.08,60),
        new("GRC","TUR","GR-K","Aegean maritime boundary","EEZ",.15,55),
        new("CHN","PHL","PHL-2534","Spratly Islands","EEZ",.1,65),
        new("CHN","VNM","VN-DN","South China Sea","EEZ",.12,68),
        new("CHN","JPN","JP-47","East China Sea","EEZ",.08,60),
        new("CYP","TUR","CYN","Eastern Mediterranean","EEZ",.12,42),
        new("ETH","EGY","ET-BE","Blue Nile basin","Water",.18),
        new("TUR","SYR","SY-RA","Euphrates basin","Water",.25),
        new("TUR","IRQ","IQ-NI","Tigris basin","Water",.25),
        new("IND","PAK","IN-JK","Indus basin","Water",.3),
        new("IRN","IRQ","IQ-BA","Shatt al-Arab","Resources",.12,30),
        new("IRN","SAU","IR-23","Persian Gulf","EEZ",.1,30),
        new("USA","IRQ","IQ-BA","Southern Iraq","Access"),
        new("USA","IRN","IR-23","Persian Gulf coast","Access"),
        new("CHN","IND","IN-AR","Eastern Himalayan border","Territory",.55,75),
        new("CHN","IND","IN-LA","Western Himalayan border","Territory",.25,65)
    ];
    public static readonly ILookup<string, ConflictArea> ByPair = World2000.ToLookup(a => a.Pair);
}

public sealed record RegionalIncident(string First, string Second, string Region, string Cause, DateOnly On,
    double Pressure, string? Organization = null);
public sealed record ArmedOrganization(string Id, string Name, string Host, string Region, string Rival,
    double Strength, double Support, string? Patron, double FundingUsd, int QuietMonths, DateOnly? LastIncident);
public sealed record ProtectionCrisis(string Country, string Region, int Months, string Stage, string? Intervening,
    DateOnly Since, long CivilianDeaths, double ReliefUsd = 0);
public sealed record LocalDispute(string First, string Second, string Name, string Region, string Kind, double Share,
    double FirstControl, double Tension, DateOnly Updated);
