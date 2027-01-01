using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record RegionDefinition(
    string Id, string Name, long Population, double AreaKm2, double IndustrialShare,
    double MonthlyOutputMillions, double EnergyProduction, double EssentialEnergy,
    double IndustrialEnergy, double OpeningEnergyStock, double Longitude, double Latitude, OpeningStatistics? Opening = null,
    PoliticalPreferences? Preferences = null, RegionalLaborBaseline? Labor = null,
    double OpeningTechnology = 1, double? OpeningInflation = null, IReadOnlyList<double>? HouseholdEnergySeason = null, double? OpeningUrban = null)
{
    // Keep the source population geography when several territories start
    // under one government. It has no bearing on later sovereignty.
    [JsonIgnore]
    public string? PopulationArea { get; init; }
}

public sealed record RegionalLaborBaseline(double IndustrialJobShare, double MonthlyHoursPerJob, double WageMultiplier,
    double? ReferenceMonthlyHoursPerJob = null);

public sealed record CountryDefinition(
    string Id, string Name, string CurrencyId, string Flag, string Regime,
    double IncomeTaxRate, double SalesTaxRate, double OpeningDebtMillions,
    ImmutableArray<RegionDefinition> Regions, ElectionLaw? ElectionLaw = null, OpeningStatistics? Opening = null,
    ExecutiveElectionLaw? ExecutiveElectionLaw = null, ParliamentaryProfile? ParliamentaryProfile = null,
    CompetitiveElections? CompetitiveElections = null, LeadershipProfile? Leadership = null, AssemblyDefinition? Assembly = null,
    PoliticalAffiliations? Affiliations = null, SafetyCalibration? Safety = null, InstitutionalProfile? Institutions = null,
    InstitutionEvidence? InstitutionEvidence = null, bool ModeledPolitics = false, FiscalBaseline? Fiscal = null,
    double? ResearchOutputShare = null, OpeningDemandCalibration? OpeningDemand = null,
    IReadOnlyList<HistoricalYearCalibration>? Historical = null, PoliticalBaseline? PoliticalBaseline = null, AccessProfile? Access = null,
    ConstitutionalRules? Charter = null, OpeningAuthority? Authority = null, OpeningOwnership? Equity = null);

public sealed record HistoricalYearCalibration(int Year, double? BirthRate = null, double? DeathRate = null,
    double? Inflation = null, int? NetMigration = null);

public sealed record OpeningDemandCalibration(double ConsumptionShare, double InvestmentShare, double PotentialGrowth, double GrossSavingShare,
    double OpeningCycle = 0, double OilExpansion = 0, double OpeningOilTwh = 0, double OpeningGasTwh = 0,
    IReadOnlyList<double>? IncomeShares = null);

public sealed record OpeningStatistics(double Employment, double LaborForceShare, double PurchasingPower,
    double Satisfaction, double EducationCoverage, double HealthCoverage, double GovernmentSupport)
{
    public static OpeningStatistics Default { get; } = new(0.94, 0.50, 100, 65, 0.90, 0.93, 58);
}

public sealed record CurrencyDefinition(string Id, string Name, double ReferenceRate, double UnitsPerDollar, CurrencyPeg? Peg = null)
{
    // Foreign notes circulate at par. A legacy unit can instead be an
    // irrevocable denomination of the issuer's money at a different ratio.
    [JsonIgnore] public string? PolicyRateIssuer => Peg is { SharesPolicyRate: true } ? Peg.Anchor : IslandEconomy.Issuer(Id);
}
public sealed record MonetaryMandate(double? EuroParity = null, double Width = .0225, double? ManagedShare = null,
    double? Official = null, double? Commercial = null, int ConvergenceMonths = 0, string[]? ExternalUsers = null);
public sealed record CurrencyPeg(string Anchor, double Ratio)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool SharesPolicyRate { get; init; }
}
public sealed record EnergyLink(string FromRegionId, string ToRegionId, double MonthlyUnits);
public sealed record EnergyShock(string SourceCountryId, DateOnly Start, DateOnly End, double LostShare);
public sealed record EnergyExportCut(string Exporter, string Importer, double UnitsRetained, double Pressure, DateOnly Month);
public sealed record Scenario(
    int Version, string Id, string Name, string Map, DateOnly Start,
    ImmutableArray<CountryDefinition> Countries, ImmutableArray<CurrencyDefinition> Currencies,
    ImmutableArray<EnergyLink> EnergyLinks, EnergyShock? Shock, FoodMarketDefinition? FoodMarket = null,
    TourismDefinition? Tourism = null, PublicServicesDefinition? PublicServices = null,
    CivilTransportDefinition? CivilTransport = null, int SaveGeneration = 0, string? ElectionCatalog = null,
    IReadOnlyList<CivicInput>? CivicInputs = null, IReadOnlyList<InstitutionalReform>? InstitutionalReforms = null,
    string? HistoricalCatalog = null, HistoricalWorld? History = null, string? RegionalCalibration = null,
    SecurityDefinition? Security = null, string? SecurityCatalog = null, TechnologyDefinition? Technology = null,
    MigrationDefinition? Migration = null, ImmutableArray<BankingDefinition>? Banking = null,
    ImmutableArray<SeasonalHarvestShortfall>? SeasonalHarvestShortfalls = null, PublicInvestmentDefinition? PublicInvestment = null,
    bool SeasonalHouseholdEnergy = false, HarvestWeatherDefinition? HarvestWeather = null,
    ImmutableArray<PensionDefinition>? Pensions = null, bool GlobalCalibration = false, string? WorkServicesCatalog = null,
    string? OpeningRelationsCatalog = null, string? EventCatalog = null, int EventSeed = 2000,
    string? OpeningCalibrationCatalog = null)
{
    [JsonIgnore]
    public bool ReferenceExperiment { get; init; }

    // Opening region corresponding to 1,000 credits. Omit for worlds without a founding market.
    public string? StatePriceReference { get; init; }
    public string? PublicFinanceCatalog { get; init; }
    public IReadOnlyList<string>? CapitalRegions { get; init; }
    public IReadOnlyDictionary<string, int>? OpeningDeckAircraft { get; init; }
    public IReadOnlyDictionary<string, Statutes>? OpeningLaws { get; init; }
    public IReadOnlyDictionary<string, MonetaryMandate>? MonetaryMandates { get; init; }
    public MonetaryMandate? Mandate(string currency) => MonetaryMandates?.GetValueOrDefault(currency);

    [JsonIgnore]
    public IReadOnlyList<EventDefinition>? RandomEvents { get; init; }

    [JsonIgnore]
    public IReadOnlyDictionary<string, RegionalOpeningEvidence>? OpeningEvidence { get; init; }

    [JsonIgnore]
    public CivilCalibration? Civil { get; init; }

    [JsonIgnore]
    public IReadOnlyDictionary<string, double>? OriginalRegionalOutput { get; init; }

    [JsonIgnore]
    public int? OriginalEnergyRouteCount { get; init; }

    [JsonIgnore]
    public IReadOnlyDictionary<string, OpeningTariffs> Tariffs { get; init; } = new Dictionary<string, OpeningTariffs>();

    // Derived from the saved territorial history. Never part of the opening scenario.
    [JsonIgnore]
    public ImmutableArray<Independence> Successions { get; init; } = [];

    [JsonIgnore]
    public IReadOnlyDictionary<string, EnergyOrigin> EnergyOrigins { get; init; } = new Dictionary<string, EnergyOrigin>();

    [JsonIgnore]
    public IReadOnlyList<IndustrialTradeLink> IndustrialTrade { get; init; } = [];

    [JsonIgnore]
    public IReadOnlySet<string>? SeismicRegions { get; init; }

    [JsonIgnore]
    public IReadOnlySet<string>? VolcanicRegions { get; init; }
}

public sealed record OpeningReference(string Name, string Url, bool Matches);
public sealed record RegionalOpeningEvidence(int Year, string Country, string? OutputSource,
    OpeningReference? NationalGdp, OpeningReference? Education, OpeningReference? Consumption,
    string? IncomeSource = null);

public sealed record RegionState(
    string Id, double EnergyStock, double EnergyCoverage, double EnergyImports, double EnergyExports,
    double Employment, double PurchasingPower, double Satisfaction, double PriceIndex,
    double NominalOutput, double RealOutput, double OutputExpenditure, double Technology,
    double FoodStock, double EducationCoverage, double HealthCoverage, double TourismOutput,
    string? CauseId, MonthlyAccounts? Accounts = null, RegionalPublicServices? PublicServices = null,
    TechnologyAdoption? TechnologyAdoption = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? TechnologyReference = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HousingMarket? Housing = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Community? Community = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RegionalTransport? Transport = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DistrictProfile? District = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EnergyShortageId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] InfrastructureRecovery? Infrastructure = null)
{
    // Purchasing power per resident, relative to the district's own
    // opening basket. Survives changes of government and sovereignty.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? IncomeStandard { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FaithDistrict? Faith { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CommunityDistrict? Communities { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HazardLoss? Hazard { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ServiceDamage? ServiceDamage { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public RuralDistrict? RuralLand { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RegionalRecreation? Recreation { get; init; }
}

// Real stocks and nominal spending are in millions of regional currency units.
public sealed record DamageMonth(DateOnly Month, double Loss, double Restored, double Spending, double Grants,
    double Outstanding, int AirReports, int SeaReports);

public sealed record InfrastructureRecovery(double Power, double Transport, double Industry, double Services,
    double CapitalShare, double TotalLoss, double TotalRestored, double TotalSpending, double TotalGrants,
    ImmutableArray<DamageMonth> History, string? CauseId);

public sealed record CountryState(
    string Id, double GovernmentSupport, double IncomeTaxRate, double IncomeBaseRatio,
    double IncomeTaxCollected, double SalesTaxCollected, double BudgetBalance, double Debt,
    DateOnly NextElection, int GovernmentTerm, BudgetAccounts? Budget = null,
    ElectionCycle? ElectionCycle = null, ExecutiveCycle? ExecutiveCycle = null,
    ParliamentaryOffices? ParliamentaryOffices = null, ElectionCandidate? LegislativeWinner = null, ParliamentaryOfficeholder? NationalOffice = null,
    AssemblyState? Assembly = null, SafetyState? Safety = null, InstitutionState? Institutions = null,
    double CrisisInvestmentRisk = 0, BankingState? Banking = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Development? Development = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EconomicReport? EconomyReport = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PoliticalLife? Politics = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Society? Society = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? InheritedReservesUsd = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CountryProgress? Progress = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ForeignPrincipal? ForeignPrincipal = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AccessState? Access = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BondMaturities? Maturities = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NationalEffect? PlayerEffect = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CrisisExposure? Exposure = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TerritorialMandate? Mandate { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PublicAccounts? PublicAccounts { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PublicAffairs? PublicAffairs { get; init; }

    // Current scope of a standing defence authorization. Its presence
    // also requires explicit consent for voluntary territorial changes.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DeploymentMandate { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImposedGovernment? Settlement { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? DefenceInstruction { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DomesticOrders? Directives { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PublicOrderState? PublicOrder { get; init; }

    // Limited domestic restrictions in economies without a full access
    // profile do not confer exchange controls, patronage or state ownership.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AccessState? DomesticAccess { get; init; }

    [JsonIgnore]
    public AccessState? CivicAccess => Access ?? DomesticAccess;

    [JsonIgnore]
    public AccessState? TravelAccess => Access ?? (DomesticAccess is { Entry: > 0 } or { Exit: > 0 } or { Residence: > 0 }
        ? DomesticAccess : null);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BudgetChapter? CabinetPriority { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IntelligencePosts { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Bureau? Bureau { get; init; }

    // Measured district support during separation. Consumed on the first
    // political close after the provisional administration ends.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<FoundingBranch> FoundingBranches { get; init; }

    // Stocks from a division of territory, up to the first monthly report.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<MineralAccount> InheritedMinerals { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<MineralDirective> MineralPolicy { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CommerceDirective? CommercePolicy { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RuralReport? Primary { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RuralInventory? InheritedRural { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ImmutableArray<MerchandiseStock> InheritedMerchandise { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FaithReport? Faith { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CommunityReport? Communities { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RuralPolicy? LandPolicy { get; init; }

    public double SalesRate(double reference) =>
        Institutions is { HasState: false } or { UsesMoney: false } ? 0 :
        Math.Clamp((PublicAccounts?.Law.Taxes.Standard ?? reference) * (1 + .04 * this.Effect("Tax reform")), 0, 1);

    public CountryState PayGrant(double amount)
    {
        var paid = (Budget ?? throw new InvalidOperationException("The state has no public funds.")).PayGrant(amount);
        return this with { Budget = paid, BudgetBalance = paid.Balance };
    }
}

public sealed record CurrencyState(string Id, double PolicyRate, double UnitsPerDollar,
    MonetaryFacilityAccounts? LiquidityFacility = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? TransmittedRate { get; init; }
}

public sealed record WorldEvent(
    string Id, string Type, DateOnly Date, string CountryId, string? RegionId,
    string Title, string Explanation, string? CauseId, ElectionCandidate? ElectionWinner = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PartnerCountryId = null);

public sealed record WorldState(
    DateOnly Date, long Revision, ImmutableArray<RegionState> Regions,
    ImmutableArray<CountryState> Countries, ImmutableArray<CurrencyState> Currencies, ImmutableArray<double> EnergyFlows,
    ImmutableArray<WorldEvent> Events, FoodMarketState? FoodMarket = null, TourismState? Tourism = null,
    PublicServicesState? PublicServices = null, CivilTransportState? CivilTransport = null, SecurityState? Security = null,
    TechnologyState? Technology = null, MigrationState? Migration = null, ImmutableArray<PublicProjectAccount>? PublicProjects = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<PublicMaintenanceAccount>? PublicMaintenance = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<RandomEventOccurrence>? RandomEvents = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CommodityExchange? Commodities = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<CooperationForum>? Forums = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConstitutionalState? Constitution = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PowerSystem? Power = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<WorldRecord>? Records = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<EconomicBloc>? Blocs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] EuropeanUnion? Europe = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OrganizationPolicy? Organizations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] InternationalMonth? International = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DisasterBook? Disasters { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public FoundingLedger? PlayerStates { get; init; }
}

public sealed record RunState(
    Guid RunId, Guid BranchId, string ScenarioId, bool ShockEnabled, WorldState World,
    int Speed, bool Paused, long ClockRemainder, int SaveGeneration = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyDictionary<string, double>? OpeningRegionalOutput = null);

public sealed record WorldCommand(Guid Id, string Kind, int? Speed, ArmyOrder? Army = null, PeaceOrder? Peace = null,
    TradeOrder? Trade = null, CeasefireOrder? Ceasefire = null, EquipmentOrder? Equipment = null);
public sealed record CommandResult(Guid Id, long Revision, DateOnly Date);
