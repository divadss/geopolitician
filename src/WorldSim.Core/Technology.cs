using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record TechnologyDefinition(double ResearchInvestmentShare = 0.045, double MonthlyAdoptionLimit = 0.12,
    double AnnualTradeDiffusion = 0.3);

public sealed record SectorTechnology(double Industry, double Services);

public sealed record TechnologyAdoption(SectorTechnology InUse, double AdoptionRate, string? Limitation);

public sealed record NationalTechnology(string CountryId, SectorTechnology Knowledge, SectorTechnology FinancedResults,
    double FundedResearch, double ResearchOutput, double LastResearchShare = 0)
{
    // Fraction above the regular research budget committed to ongoing programmes.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public double ResearchAdjustment { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ResearchLedger? Research { get; init; }
}

// Funding and output use the same constant prices as FundedResearch.
// The previous review contains observed changes only. Work awaiting
// publication is internal to the simulation.
public sealed record ResearchLedger(DateOnly Through, int Months, double PublicResearch, double EducationOutput,
    double LatestFunding, double UnpaidShare, ResearchYear? Review, int ReportedMonths = 0)
{
    public ResearchLedger Portion(double share, bool successor) => this with
    {
        PublicResearch = PublicResearch * share,
        EducationOutput = EducationOutput * share,
        LatestFunding = LatestFunding * share,
        Review = successor ? null : Review
    };
}

public sealed record ResearchYear(int Year, int Months, double OutputShare, double? GovernmentShare,
    int Partners, int Restricted, SectorLearning Industry, SectorLearning Services);
public sealed record SectorLearning(double ResearchGain, double TransferGain, string? Partner, int ContactMonths);

// Indexes refer to the stable order of Countries, checked when a world is restored.
public readonly record struct TradeContact(int First, int Second);

public sealed record TechnologyState(SectorTechnology Frontier, ImmutableArray<NationalTechnology> Countries,
    ImmutableArray<TradeContact>? TradeContacts = null)
{
    // Parallel to the sorted trade pairs. One delivery is enough to count
    // the month, irrespective of how many sectors used the same route.
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<byte>? ContactMonths { get; init; }
}
