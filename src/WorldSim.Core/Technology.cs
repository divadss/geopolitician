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
}

// Indexes refer to the stable order of Countries, checked when a world is restored.
public readonly record struct TradeContact(int First, int Second);

public sealed record TechnologyState(SectorTechnology Frontier, ImmutableArray<NationalTechnology> Countries,
    ImmutableArray<TradeContact>? TradeContacts = null);
