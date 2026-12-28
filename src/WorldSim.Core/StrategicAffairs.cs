using System.Collections.Immutable;

namespace WorldSim.Core;

// Closing stocks, signed payments and decisions only. Fractions except for USD millions.
public sealed record StrategicAffairs(string Doctrine, DateOnly Adopted, string Goal, string Complement,
    int Term, double Baseline, double Progress, int FailedReviews, double SwitchingCost,
    double Alert, double Credibility, string? Patron, string? Rival, double Dependence,
    InterestGroups Interests, ProductiveLinks Production, ImmutableArray<ExternalClaim> Claims,
    ImmutableArray<PressureReport> History);

public sealed record InterestGroups(double Defence, double Business, double Labour, double Faith, double Regional);
public sealed record ExternalClaim(string Creditor, string Currency, double Outstanding, int RemainingMonths,
    double NextPrincipal, int Arrears);
public sealed record ProductiveLinks(double Disruption, double KnowHow, double Reliance, double Defaults,
    double Reorganization, double HousingExcess, double Correction, double Hidden, double Ownership,
    double MobilityBarrier, double Refinancing, ImmutableArray<InputAgreement> Contracts);
public sealed record InputAgreement(string Supplier, DateOnly Until, double Volume, double Reliability);
public sealed record CivicMovement(string Demand, int Months, double Support, double Funding,
    double Organization, double ControlLoss);
public sealed record DiplomaticDemand(string Issuer, string Target, string Request, DateOnly Deadline,
    string Status, double Leverage, double PerceivedOdds)
{
    // Private information. Public profiles project only the stated request.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Bluff { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool Challenged { get; init; }
}
public sealed record ProxyBacking(string Sponsor, string Recipient, double Effort, int Months);
public sealed record PressureFactor(string Name, double Points, string? Partner = null);
public sealed record PressureReport(DateOnly On, string Kind, double Score, ImmutableArray<PressureFactor> Factors);
