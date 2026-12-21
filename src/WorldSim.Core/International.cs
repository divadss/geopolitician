using System.Collections.Immutable;

namespace WorldSim.Core;

// A closed month. Monetary amounts in millions of USD, rates and control as fractions.
// Branches share a network id but hold a separate, exclusive local claim.
public sealed record Faction(string Network, string Host, string Region, double Control, double Defection,
    string? RecognizedBy, bool Proclaimed);
public sealed record Mission(string Kind, string Host, string Contributor, int Personnel, double CostUsd, double OperationsUsd = 0);
public sealed record DiplomaticChannel(string A, string B, string Stage, int Months, int Quiet);
public sealed record PaymentArea(string Anchor, ImmutableArray<string> Members, double SettlementShare);
public sealed record RiverCompact(string Upstream, string Downstream, string Region, double Reservoir,
    double Shortfall, bool Treaty);
public sealed record SeaRisk(string Passage, double Threat, double Protection);
public sealed record BorderDeal(string Origin, string Destination, bool Pressure, int Months);
public sealed record ChipCapacity(string Country, double Share, double Projects, double Advanced);
public sealed record Outbreak(string Origin, int Months, double Severity);
public sealed record InternationalMonth(DateOnly Date, Outbreak? Pandemic, ImmutableArray<Faction> Factions,
    ImmutableArray<Mission> Missions, ImmutableArray<DiplomaticChannel> Channels, ImmutableArray<PaymentArea> Areas,
    ImmutableArray<RiverCompact> Rivers, ImmutableArray<SeaRisk> Shipping, ImmutableArray<BorderDeal> Borders,
    ImmutableArray<ChipCapacity>? Chips = null);

// Temporary national effects are applied to the next settlement, then reviewed.
public sealed record CrisisExposure(double Illness = 0, double Restrictions = 0, double Disruption = 0,
    double MigrationPressure = 0, double PaymentBlock = 0, double TechnologyGap = 0, double WaterLoss = 0,
    double ForeignShield = 0, double Withdrawal = 0, double Influence = 0, double ConfidenceLoss = 0,
    string? Creditor = null, double CreditLeverage = 0, double AlternativePayments = 0)
{
    public double ProductionLoss => Math.Min(.30, .055 * Illness + .08 * Restrictions + Disruption +
        .035 * TechnologyGap + .025 * WaterLoss);
}
