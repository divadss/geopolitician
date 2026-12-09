using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record TechnologyDefinition(double ResearchInvestmentShare = 0.045, double MonthlyAdoptionLimit = 0.12,
    double AnnualTradeDiffusion = 0.3);

public sealed record SectorTechnology(double Industry, double Services);

public sealed record TechnologyAdoption(SectorTechnology InUse, double AdoptionRate, string? Limitation);

public sealed record NationalTechnology(string CountryId, SectorTechnology Knowledge, SectorTechnology FinancedResults,
    double FundedResearch, double ResearchOutput, double LastResearchShare = 0);

public sealed record TechnologyState(SectorTechnology Frontier, ImmutableArray<NationalTechnology> Countries);
