using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Internal political intentions and stocks use fractions, except the published manifesto (0–100).
public sealed record PoliticalOutlook(double Democracy, double Nationalism, double Militarism,
    double EconomicRadicalism, double Fundamentalism, double Violence, double Courts, double Press,
    double Revisionism, string Character);

public sealed record ForeignAgenda(string? Head, DateOnly Since, Manifesto Platform,
    PoliticalOutlook Intent, double Distance, double Power);

public sealed record GovernmentDirection(string Party, int Term, DateOnly Since, Manifesto Platform,
    PoliticalOutlook Intent, double Distance, double Power, bool Veto, double Pressure, double Recovery,
    double Appointments, double Capture, double MarketShock, double Controls, double BankPressure,
    double Polarization, double Militias, double Resistance, int CrisisMonths, bool? Draft)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ForeignAgenda? External { get; init; }
    [JsonIgnore]
    public Manifesto ForeignPolicy => External?.Platform ?? Platform;
    [JsonIgnore]
    public PoliticalOutlook ForeignIntent => External?.Intent ?? Intent;
    [JsonIgnore]
    public double ForeignPower => External?.Power ?? Power;
    [JsonIgnore]
    public double ForeignDistance => External?.Distance ?? Distance;
    [JsonIgnore]
    public DateOnly ForeignSince => External?.Since ?? Since;

    public bool FirstHundred(DateOnly date) => date >= Since && date.DayNumber - Since.DayNumber < 100;
    public bool Review(DateOnly date) => date == Since.AddMonths(1) && Distance > 0;
    [JsonIgnore]
    public double Risk => Math.Min(1, MarketShock + .4 * Capture + .2 * Controls + .2 * BankPressure);
    [JsonIgnore]
    public double Defence => ForeignPower * (2 * ForeignIntent.Militarism - 1);
    [JsonIgnore]
    public double Isolation => ForeignPower * Math.Max(0, ForeignIntent.Nationalism - .65) / .35;
    [JsonIgnore]
    public double Escalation => ForeignPower * ForeignIntent.Revisionism * ForeignIntent.Violence;
    [JsonIgnore]
    public double Breakdown => Math.Min(1, CrisisMonths / 18d) * Militias * Polarization;
}
