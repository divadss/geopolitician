using System.Collections.Immutable;

namespace WorldSim.Core;

// Funds are held by members, expressed in days of pay per member. No extra money is issued.
public sealed record LabourBranch(string Sector, long Members, double Density, double FundDays, double Pressure,
    int Months, int Demand, double Payroll, double Absent, DateOnly? LastEnd = null,
    WorkplaceDeal? Contract = null, DateOnly? Opened = null);
public sealed record WorkplaceDeal(string Kind, int Amount, int Years, DateOnly SignedOn, DateOnly Until,
    double MonthlyCeiling, long Mandate, double LastPaid = 0, int Missed = 0);
public sealed record SocialPartner(string Group, double Balance, DateOnly Last, int Kept, int Broken);
public sealed record CivicCampaign(string Cause, int Months, double Support, ImmutableArray<string> Districts,
    bool Organized, bool Coordinated);
public sealed record NationalInitiative(string Kind, string Region, DateOnly Started, DateOnly Due, int Stages,
    double Instalment, string Status, int Completed = 0, double Paid = 0, int Delays = 0,
    double Quality = 0, string? Partner = null, DateOnly? Closed = null);
// One funding step is 0.05% of the monthly budget output base. An explicit
// zero is distinct from leaving allocation to the government.
public sealed record RecreationPolicy(int Culture, int Sport);
public sealed record RegionalRecreation(double Culture, double Facilities, double Participation,
    double OpeningCulture, double OpeningParticipation, double CulturePaid, double SportPaid);
public sealed record RecreationReport(DateOnly Month, double CulturePaid, double SportPaid, double Requested,
    double Culture, double Facilities, double Participation, double ParticipationGain, double SportStrength, double SoftPower);
public sealed record PublicAffairs
{
    public ProductionPolicy? EconomicPolicy { get; init; }
    public DateOnly? EconomicSince { get; init; }
    public ProductionOrder? Production { get; init; }
    public RecreationPolicy? Grants { get; init; }
    public RecreationReport? Recreation { get; init; }
    public DateOnly? Reviewed { get; init; }
    public ImmutableArray<LabourBranch> Unions { get; init; } = [];
    public ImmutableArray<SocialPartner> Memory { get; init; } = [];
    public CivicCampaign? Campaign { get; init; }
    public double Resistance { get; init; }
    public double Prestige { get; init; }
    public double Research { get; init; }
    public NationalInitiative? Initiative { get; init; }
    public ImmutableArray<NationalInitiative> Archive { get; init; } = [];
}
public sealed record BargainingMandate(int Raise, int Years, string Alternative, int Spending,
    int InvestmentFloor, int ContributionLimit, int Duration, string? Partner, DateOnly Until);
public sealed record CabinetExperience(string Issue, string Approach, int Successes, int Failures, DateOnly Last);
public sealed record SideAgreement(Guid Bill, string Party, string Chapter, DateOnly SignedOn, DateOnly Until,
    DateOnly? Exposed = null, string? Result = null);
