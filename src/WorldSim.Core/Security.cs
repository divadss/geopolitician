using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record SecurityDefinition(ImmutableArray<DefenseDefinition> Defense, ImmutableArray<DisputeDefinition> Disputes,
    bool DisableContestNoise = false, ImmutableArray<DeterrenceGuarantee>? Guarantees = null,
    ImmutableArray<VotingBody>? VotingBodies = null, ImmutableArray<InternationalProposal>? Proposals = null,
    ImmutableArray<FoodAidOffer>? FoodAid = null, ImmutableArray<EnergySanction>? Sanctions = null,
    ImmutableArray<AdministrationAgreement>? AdministrationAgreements = null,
    ImmutableArray<ConflictImpactPolicy>? CivilianImpacts = null,
    ImmutableArray<MembershipChange>? MembershipChanges = null, string? PersonnelCatalog = null,
    ImmutableArray<StrategicIncident>? StrategicIncidents = null, ImmutableArray<NuclearReserve>? NuclearReserves = null,
    ImmutableArray<BasingPermit>? BasingPermits = null, ImmutableArray<ServiceLossPolicy>? ServiceLosses = null,
    ImmutableArray<RegionalVitalRate>? VitalRates = null, ImmutableArray<ReconstructionGrant>? ReconstructionGrants = null,
    ImmutableArray<DefenseEvidence>? PeriodEvidence = null,
    ImmutableArray<MediationChannel>? MediationChannels = null, string? VitalRatesCatalog = null,
    ImmutableArray<TradeCaseDefinition>? TradeCases = null, ImmutableArray<HistoricalTradeCase>? TradeArchive = null,
    string? RegionalVitalRatesCatalog = null, ImmutableArray<NavalInventory>? NavalInventories = null,
    ImmutableArray<GameEquipmentMatch>? EquipmentMatches = null, string? FormationNetworkCatalog = null,
    FormationNetwork? FormationNetwork = null, ImmutableArray<EquipmentObservation>? EquipmentInventories = null,
    ImmutableArray<EquipmentModelObservation>? EquipmentModelInventories = null,
    bool AutomaticAirRaids = false, ImmutableArray<RegionalAirDefense>? AirDefenses = null,
    ImmutableArray<ConflictTransportRestriction>? TransportRestrictions = null, string? EquipmentEstimatesCatalog = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableDictionary<string, OpeningMissiles>? OpeningMissiles { get; init; }

    [JsonIgnore]
    public IReadOnlyDictionary<string, EquipmentEstimate>? EquipmentEstimates { get; init; }

    [JsonIgnore]
    public IReadOnlyDictionary<string, ImmutableArray<BilateralRelationship>>? OpeningRelationships { get; init; }
}

public sealed record BilateralRelationship(string PartnerId, double TowardPartner, double FromPartner);

public sealed record NavalInventory(string CountryId, DateOnly EffectiveOn, int? SurfaceFleet, int? Submarines,
    EvidenceStatus Evidence, string Source, DateOnly? ObservedOn = null, int? AircraftCarriers = null);

public sealed record MediationChannel(string Id, string DisputeId, string Mediator, string Title,
    DateOnly From, DateOnly? Until, double PoliticalSupport, string Source)
{
    public bool IsAvailable(DateOnly date) => From <= date && (Until is null || date < Until);
}

public sealed record DeterrenceGuarantee(string Provider, string Recipient, DateOnly Since, DateOnly? Until,
    double Credibility, string Title, string Source);

public sealed record EscalationAssessment(double Risk, double PoliticalCost, string Level, string Reason,
    double? Change);

public sealed record EscalationReview(DateOnly On, EscalationAssessment ViewedByA, EscalationAssessment ViewedByB);

public sealed record DefenseDefinition(string CountryId, int? ActivePersonnel, int? Reserves, double? BudgetShare,
    double OpeningReadiness, MilitaryComposition? Composition = null, MobilizationPolicy? Mobilization = null,
    ImmutableArray<DefenseBudgetRevision>? BudgetRevisions = null, ImmutableArray<BranchAssignment>? BranchAssignments = null,
    ImmutableArray<GameEquipment>? Equipment = null, DefenseReadinessPolicy? ReadinessPolicy = null,
    MilitaryGovernancePolicy? Governance = null, DeploymentLogisticsPolicy? Logistics = null, bool EstimateOpeningReadiness = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ProtectiveGuard = false);

[JsonConverter(typeof(JsonStringEnumConverter<EquipmentCategory>))]
public enum EquipmentCategory { Tanks, ArmoredVehicles, Aircraft, SurfaceShips, AircraftCarriers, Submarines, Artillery }

[JsonConverter(typeof(JsonStringEnumConverter<EquipmentType>))]
public enum EquipmentType
{
    MainBattleTanks, LightTanks, InfantryFightingVehicles, ArmoredPersonnelCarriers, ArmoredReconnaissanceVehicles,
    TowedArtillery, SelfPropelledArtillery, RocketArtillery, Bombers, Fighters, TransportAircraft, TrainerAircraft,
    ReconnaissanceAircraft, AttackHelicopters, SurfaceCombatants, PatrolAndSupportShips, AircraftCarriers, Submarines,
    LightTransport, TacticalTransport, HeavyTransport, OutsizeTransport,
    TankerAircraft, EarlyWarningAircraft, UtilityAircraft, SupportHelicopters
}

public sealed record EquipmentTechGroup(EquipmentType Type, int Count, int TechPower, int? ReadyCount = null);

public sealed record EquipmentEstimate(DateOnly EffectiveOn, int Tanks, int ArmoredVehicles, int Artillery,
    int CombatAircraft, int AttackHelicopters, int Aircraft, int Warships, int SurfaceFleet, int Submarines,
    int AircraftCarriers, int TechBaseline, int BomberShare, AircraftMix? Airframes = null,
    GroundMix? Ground = null, FleetMix? Fleet = null, OpeningMissiles? Missiles = null);

public sealed record GameEquipment(EquipmentCategory Category, int Level, int? Count = null);
public sealed record EquipmentObservation(string CountryId, EquipmentCategory Category, DateOnly EffectiveOn,
    int? Count, EvidenceStatus Evidence, string Source, DateOnly? ObservedOn = null, int? Level = null);

public sealed record EquipmentModelObservation(string CountryId, EquipmentCategory Category, string Model,
    DateOnly EffectiveOn, int Count, int Level, EvidenceStatus Evidence, string Source, DateOnly? ObservedOn = null,
    string? LevelSource = null, EquipmentType? Type = null);

public sealed record EquipmentInventoryEntry(EquipmentCategory Category, int? Count, int? Level,
    DateOnly? ObservedOn = null, EvidenceStatus? Evidence = null, string? Source = null, string? LevelSource = null,
    string? Model = null, IReadOnlyList<EquipmentTechGroup>? Groups = null, EquipmentType? Type = null, bool Purchased = false);

public sealed record GameEquipmentMatch(EquipmentCategory First, EquipmentCategory Second);
public sealed record EquipmentComparison(EquipmentCategory Category, double SideA, double SideB, double Adjustment,
    EquipmentCategory? OpposingCategory = null, EquipmentType? Type = null, double? UnitsA = null, double? UnitsB = null)
{
    [JsonIgnore]
    internal double ComparisonWeight => (UnitsA ?? 0) + (UnitsB ?? 0);
}

public sealed record BranchAssignment(DateOnly Month, MilitaryBranch From, MilitaryBranch To, int Personnel);

public sealed record DefenseBudgetRevision(string Id, DateOnly ApprovedOn, DateOnly EffectiveMonth, string Reason,
    double? BudgetShare = null, IReadOnlyDictionary<MilitaryBranch, double>? Allocations = null);

public sealed record DefenseAuthorization(string Id, DateOnly ApprovedOn, DateOnly EffectiveMonth, string Reason,
    double? Ceiling, IReadOnlyDictionary<MilitaryBranch, double>? Allocations);

public sealed record DefenseLedgerMonth(DateOnly Month, double? Approved, double? Spending,
    IReadOnlyDictionary<MilitaryBranch, double?> BranchSpending,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ServiceMonth? Service = null);

[JsonConverter(typeof(JsonStringEnumConverter<MilitaryBranch>))]
public enum MilitaryBranch { Land, Navy, Air, Strategic, Joint, Unallocated }

[JsonConverter(typeof(JsonStringEnumConverter<EvidenceStatus>))]
public enum EvidenceStatus { Reported, Estimated, Unknown, NotSeparate }

public sealed record MilitaryComposition(ImmutableArray<ServiceDefinition> Services,
    ImmutableArray<MilitaryPresence> Presence, string Source, EvidenceStatus Evidence,
    ImmutableArray<PresenceTransfer>? Transfers = null, DefenseExpenditure? NationalExpenditure = null);

// All three amounts come from the same national account. Only their ratios apply to the simulation ceiling.
public sealed record DefenseExpenditure(int Year, double Total, double Compensation, double Investment, string Source);

public sealed record ServiceDefinition(MilitaryBranch Branch, int? Personnel, int? Reserves, double BudgetShare,
    double PayrollShare = 0.6, double InvestmentShare = 0.1, int? Infantry = null, int? SurfaceFleet = null,
    int? SubmarinePersonnel = null, int? Submarines = null, int? Aircraft = null,
    string? StrategicStatus = null, EvidenceStatus? SubmarineEvidence = null, double? IncludedSubmarineShare = null,
    double? IncludedStrategicShare = null, EvidenceStatus? PersonnelEvidence = null);

public sealed record MilitaryPresence(string RegionId, MilitaryBranch Branch, int Personnel,
    bool ApproximateSite = false, string? SharedTerminalId = null, string? SiteName = null,
    GroundMobility? Mobility = null);

public sealed record PresenceTransfer(DateOnly On, MilitaryBranch Branch, string FromRegionId,
    string ToRegionId, int Personnel);

public sealed record MobilizationPolicy(int MonthlyCallups, int MonthlyReleases, double MinimumCivilianWorkforceShare,
    string ServiceSystem = "Reserve call-up", int? CommitmentMonths = null);

public sealed record MilitaryCompositionState(ImmutableArray<ServiceAccounts> Services,
    ImmutableArray<MilitaryPresence> Presence, int? UnassignedPersonnel, string Source, EvidenceStatus Evidence,
    DateOnly? LastPresenceChange = null, ImmutableArray<ArmyFormation>? Formations = null, DateOnly? LastStaffingChange = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<CarrierAirGroup>? CarrierAirGroups = null);

public sealed record CarrierAirGroup(int Ship, string FormationId, int Fighters,
    CarrierFlight? Flight = null, int CompletedFlights = 0, DateOnly? LastReturn = null);

public sealed record CarrierFlight(int Count, string RegionId, DateOnly Departed, bool Returning = false);

public sealed record ServiceAccounts(ServiceDefinition Plan, double? Approved, double? Spent = null,
    double? Payroll = null, double? Operations = null, double? Investment = null, double? SpentYearAgo = null);

public sealed record DisputeDefinition(string Id, string Name, string SideA, string SideB, string ObjectiveA, string ObjectiveB,
    double AttitudeA, double AttitudeB, DateOnly? WarSince, ImmutableArray<FrontDefinition> Fronts, string? OpeningSource = null,
    bool OngoingAtOpening = false, ImmutableArray<ConflictRenewal>? Renewals = null,
    DomesticConflictParty? DomesticOpposition = null, bool Modeled = false, DateOnly? OpeningPeaceReviewOn = null);

public sealed record DomesticConflictParty(string Id, string Name, double PublicSupport, double Readiness, string Source);

public sealed record ConflictRenewal(string Id, DateOnly ReviewOn, string Reason,
    double RelationshipShock, double MinimumGovernmentSupport = 50);

public sealed record PreviousConflictEpisode(string Id, DateOnly BeganOn, bool StartKnown, DateOnly EndedOn,
    string Decision, ImmutableArray<BattleState> Battles, ConflictHistory? Chronicle = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Initiator = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<DefenseCouncil>? Councils = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OverseasCampaign? Campaign = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<WarPartner>? Partners = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CampaignTerms? Terms = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<CoalitionRefusal>? Refusals = null);

public sealed record FrontDefinition(string RegionId, double ParticipationA, double ParticipationB,
    double ExhaustionA = 0, double ExhaustionB = 0, double Availability = 1,
    BattleIntensity OpeningIntensity = BattleIntensity.Medium, double? MoraleA = null, double? MoraleB = null,
    ImmutableArray<CoalitionMandate>? Coalition = null, OpeningCeasefire? Ceasefire = null,
    ImmutableArray<RegionalAccessRestriction>? AccessRestrictions = null, bool? AllowCessionInPeace = null,
    bool IncludesNavalEquipment = false);

public sealed record RegionalAccessRestriction(string Id, DateOnly From, DateOnly Until,
    double Factor, string Reason);

public sealed record OpeningCeasefire(string Name, DateOnly SignedOn, DateOnly ReviewOn, string Source);

[JsonConverter(typeof(JsonStringEnumConverter<ConflictSide>))]
public enum ConflictSide { A, B }

public sealed record CoalitionMandate(string CountryId, ConflictSide Side, DateOnly From, DateOnly? Until,
    double Commitment, string Reason, double Morale = 50);

public sealed record CoalitionParticipation(string CountryId, ConflictSide Side, DateOnly JoinedOn,
    DateOnly? LeftOn, string Reason, DateOnly MandatedFrom);

public sealed record BattleParticipation(string CountryId, ConflictSide Side, double AllocatedShare, double Readiness, double Morale,
    string? ActorName = null, int? DeployedPersonnel = null);

[JsonConverter(typeof(JsonStringEnumConverter<BattleIntensity>))]
public enum BattleIntensity { Quiet, Low, Medium, High }

public sealed record ConflictImpactPolicy(string RegionId, double ProductionCapacityLoss, double TreatmentCapacityLoss, int AdditionalCareDemand,
    string Source, DisplacementPolicy? Displacement = null, CivilianCasualtyPolicy? Casualties = null,
    double CapitalDamageSharePerMonth = 0);

public sealed record CivilianCasualtyPolicy(double DeathsPerHighIntensityDay, double InjuriesPerHighIntensityDay);

public sealed record CivilianCasualtyLedger(string RegionId, long Deaths = 0, long Injuries = 0, long AwaitingCare = 0,
    long DeathsThisMonth = 0, long InjuriesThisMonth = 0, long LastMonthDeaths = 0, long LastMonthInjuries = 0,
    long LastMonthTreated = 0, double DeathRemainder = 0, double InjuryRemainder = 0);

public sealed record DisplacementPolicy(string HostRegionId, int DailyArrivalsAtHighIntensity,
    int DailyReturnCapacity, int ShelterCapacity, int MinimumQuietDays = 7);

public sealed record DisplacementLedger(string OriginRegionId, string HostRegionId, int Away = 0, long DisplacedThisMonth = 0,
    long ReturnedThisMonth = 0, long LastMonthDisplaced = 0, long LastMonthReturned = 0, DateOnly? LastActiveOn = null)
{
    public static Dictionary<string, long> PresenceChanges(SecurityState? security, MigrationState? migration = null)
    {
        // These two ledgers each contain at most one row per region and
        // usually cover the same regions. Avoid repeated growth on full maps.
        var capacity = Math.Max(security?.VitalBalances?.Length ?? 0, migration?.Regions.Length ?? 0);
        var changes = new Dictionary<string, long>(capacity, StringComparer.Ordinal);
        // Consume each reference before inserting another key. Callers that
        // debit new casualties must still receive an independent ledger.
        ref long Balance(string id) => ref CollectionsMarshal.GetValueRefOrAddDefault(changes, id, out _);
        foreach (var item in security?.Displacement ?? [])
        {
            if (item.Away <= 0) continue;
            Balance(item.OriginRegionId) -= item.Away;
            Balance(item.HostRegionId) += item.Away;
        }
        foreach (var item in security?.CivilianCasualties ?? [])
            if (item.Deaths > 0) Balance(item.RegionId) -= item.Deaths;
        if (security?.ServiceDeathsByResidence is { } serviceDeaths)
            foreach (var (region, deaths) in serviceDeaths) Balance(region) -= deaths;
        foreach (var item in security?.VitalBalances ?? [])
            Balance(item.RegionId) += item.TotalBirths - item.TotalOrdinaryDeaths;
        foreach (var item in migration?.Regions ?? [])
            Balance(item.RegionId) += item.TotalArrivals - item.TotalDepartures;
        if (security?.PlayerEffects is { } effects)
            foreach (var (region, effect) in effects) Balance(region) += effect.Population;
        return changes;
    }
}

public sealed record ConflictImpactState(string RegionId, double WeightedDays, ImmutableArray<string> BattleIds,
    double LastExposure = 0, DateOnly? LastSettledMonth = null, string? LastCauseId = null, string? IncidentCauseId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<CivilDamageReport>? Reports = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double ProtectedCareDays = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double ServiceDisruption = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableDictionary<string, double>? WarExposure = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double CareCollapse = 0);

public sealed record CivilDamageReport(DateOnly On, string DisputeId, string Source, string EventId);

[JsonConverter(typeof(JsonStringEnumConverter<StrategicIncidentKind>))]
public enum StrategicIncidentKind { Bombardment, NuclearUse }

public sealed record StrategicIncident(string Id, DateOnly On, string DisputeId, string CountryId, string RegionId,
    StrategicIncidentKind Kind, string? ReserveRegionId = null, IntercontinentalFlight? Flight = null);

public sealed record IntercontinentalFlight(int TechPower, ImmutableArray<string>? OverflightRegions = null);

public sealed record NuclearReserve(string CountryId, string RegionId, int GameUnits);

public sealed record RegionalAirDefense(string CountryId, string RegionId, int Systems, int Level,
    int MissileDefenseSystems = 0, int MissileDefenseLevel = 0);

public sealed record AirRaidOutcome(int Committed, int Intercepted, int DefenseLevel,
    ImmutableArray<InterceptionEngagement>? Engagements = null)
{
    public int Reached => Committed - Intercepted;
}

public sealed record StrategicIncidentRecord(StrategicIncident Incident, string EventId, AirRaidOutcome? AirRaid = null,
    AirRaidOutcome? MissileFlight = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MissionReport? Mission { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool NavalLaunch { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MissileKind? ConventionalStrike { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<InterceptionSource>))]
public enum InterceptionSource { AirDefense, Fighters, MissileDefense }

public sealed record InterceptionEngagement(string RegionId, InterceptionSource Source, int DefenseTechPower, int TargetTechPower,
    double Chance, int Attempts, int ShotDown)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Shipborne { get; init; }
}

public sealed record AircraftLoss(DateOnly On, string RegionId, EquipmentType Type, int TechPower, string? Model, bool Purchased, int Count)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? IncidentId { get; init; }
}

public sealed partial record SecurityState(ImmutableArray<DefenseState> Defense, ImmutableArray<DisputeState> Disputes,
    [property: JsonIgnore] ImmutableArray<BattleDay> BattleUpdates = default,
    ImmutableArray<InternationalDecision>? InternationalDecisions = null, ImmutableArray<FoodAidState>? FoodAid = null,
    ImmutableArray<SanctionState>? Sanctions = null, ImmutableArray<RegionalAdministration>? Administration = null,
    ImmutableArray<ConflictImpactState>? CivilianImpacts = null,
    ImmutableArray<OrganizationMembership>? Memberships = null, ImmutableArray<DisplacementLedger>? Displacement = null,
    ImmutableArray<CivilianCasualtyLedger>? CivilianCasualties = null,
    ImmutableArray<RegionalOccupation>? Occupations = null, ImmutableArray<StrategicIncidentRecord>? StrategicHistory = null,
    ImmutableArray<ServiceLossAccount>? ServiceLosses = null, ImmutableArray<RegionalVitalBalance>? VitalBalances = null,
    ImmutableArray<ReconstructionGrantAccount>? ReconstructionGrants = null,
    ImmutableArray<TerritorialOffer>? TerritorialOffers = null, ImmutableArray<TradeCaseState>? TradeCases = null,
    ImmutableArray<TradeImpact>? TradeImpacts = null, ImmutableArray<CeasefireOffer>? CeasefireOffers = null,
    ImmutableArray<ServiceRecoveryCohort>? ServiceRecovery = null, ImmutableArray<VeteranBenefitCohort>? VeteranBenefits = null,
    ImmutableDictionary<string, long>? ServiceDeathsByResidence = null, ConflictTransportState? Transport = null,
    ImmutableArray<TradeCaseDefinition>? ModeledTradeCases = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<EnergyExportCut>? EnergyExportCuts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool BilateralBaselinesApplied = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableDictionary<string, BilateralScore>? DiplomaticRelations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<RegionalControlDispute>? ContestedControl = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NuclearAffairs? NuclearAffairs = null, StationRegister? Stations = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableDictionary<string, RegionalEffect>? PlayerEffects = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<DisputeDefinition>? AdditionalDisputes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<TradeMeasure>? Measures = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<ReconstructionGrant>? RepairAwards = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<DefensePact>? DefensePacts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<CivilBulletin>? CivilBulletins = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<IntelligenceService>? Intelligence = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<OpinionCrisis>? OpinionCrises = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<CivilConflict>? CivilConflicts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ImmutableArray<string>? BufferRegions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    GeopoliticalState? Geopolitics = null);

public sealed record OpinionCrisis(string Country, string Partner, DateOnly Since, string EventId)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<string>? Invited { get; init; }
}

public sealed record CivilBulletin(CivilDamageReport Report, string CountryId, string? RegionId);

public sealed record TradeMeasure(EnergySanction Restriction, TradeCaseDefinition? Challenge);

public sealed partial record DefenseState(string CountryId, int? ActivePersonnel, int? Reserves, double? ApprovedMonthlyBudget,
    double Readiness, int ActiveDaysThisMonth = 0, double? LastMonthlySpending = null, DateOnly? SettledMonth = null,
    MilitaryCompositionState? Composition = null, int MobilizedPersonnel = 0, int LastCallups = 0, int LastReleases = 0,
    string? ServiceSystem = null, int? CommitmentMonths = null, double? LastPayroll = null,
    ImmutableArray<ReserveCohort>? ReserveCohorts = null, DefenseAuthorization? PendingBudget = null,
    DefenseAuthorization? BudgetAuthority = null, ImmutableArray<DefenseLedgerMonth>? BudgetHistory = null,
    double? SpendingYearAgo = null, double? StandingPayroll = null, double LastVeteranBenefits = 0,
    DefenseCapacity? Capacity = null, MilitaryGovernanceState? Governance = null, DeploymentSupply? DeploymentSupply = null,
    ImmutableArray<EquipmentPurchase>? EquipmentPurchases = null, double EquipmentSpending = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<AircraftLoss>? AircraftLosses = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ServiceMonth? Service = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] MovementAccount? Travel = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] NavyLedger? Navy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DefenseIndustryMonth? Industry = null, SocialBurden? Burden = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<MilitaryPresence>? RegionalStaff = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double ActivityDiscount = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CampaignStores? Stores = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<FieldInventory>? FieldInventory = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] StrikeReserve? Strikes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<BaseDamage>? Bases = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WarReadiness? Sustainment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DefenceOrders? Orders { get; init; }
    // Preserve the ordinary system underneath a temporary cabinet instruction.
    [JsonIgnore]
    public string? EffectiveService => Orders?.Service ?? ServiceSystem;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CommandCycle? Command { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<AirDistrict>? AirDistricts { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Modernisation? Refits { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public MaritimePressure? Approaches { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OperationPlan? Operations { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AirCampaignState? AirCampaign { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BaseDamage? SealiftDamage { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<MilitaryDisruption>? Disruptions { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ForceBudget? Deployment { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AssemblyPlan? Assembly { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RecruitingState? Recruiting { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<ReturnLift>? ReturningLift { get; init; }
}

public sealed record OperationPlan(DateOnly Reviewed, double Reserve, ImmutableArray<FrontOrder> Orders);
public sealed record FrontOrder(string Battle, string Region, bool Main, int Priority, int Confidence,
    int Pressure, string Phase, bool Air, bool Naval, double Share, string? Expansion);

public sealed record StrikeReserve(DateOnly On, double Missiles, double Sorties, int ConsecutiveDays);
public sealed record BaseDamage(string Region, DateOnly On, double Damage);

public sealed record ReserveCohort(DateOnly CalledOn, int Personnel,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Assigned = 0);

public sealed record CapitulationState(string Country, string Kind, DateOnly Since, DateOnly? SignedOn,
    double TerritoryLost, double PopulationLost);

public sealed record DisputeState(string Id, string Name, string SideA, string SideB, string ObjectiveA, string ObjectiveB,
    double AttitudeA, double AttitudeB, DateOnly? WarSince, DateOnly? PeaceOn, DateOnly? AllQuietSince,
    string Decision, ImmutableArray<BattleState> Battles, ImmutableArray<EscalationReview>? Escalation = null,
    DateOnly? LastConsultation = null, DateOnly? MediationOfferedOn = null, bool WarStartKnown = true,
    string? ActiveWarId = null, ImmutableArray<PreviousConflictEpisode>? EarlierWars = null,
    DomesticConflictParty? DomesticOpposition = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ConflictPolitics? Politics = null, ConflictHistory? Chronicle = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Initiator = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<DefenseCouncil>? Councils = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] OverseasCampaign? Campaign = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<WarPartner>? Partners = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ImmutableArray<CoalitionRefusal>? Refusals = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CampaignTerms? Terms = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CapitulationState? Surrender = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<DeploymentBlock>? FrontReview { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DeploymentConsent? OpeningConsent { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public WarResponsibility? Responsibility { get; init; }
}

public sealed partial record BattleState(string Id, string RegionId, string Administrator, DateOnly OpenedOn,
    double Score, int ActiveDays, double ExhaustionA, double ExhaustionB, ImmutableArray<double> RecentScores,
    int LeadingSide = 0, int CandidateSide = 0, int LeadingStreak = 0,
    DateOnly? CeasefireUntil = null, DateOnly? ClosedOn = null, string? Outcome = null, bool Suspended = false,
    BattleIntensity MandatedIntensity = BattleIntensity.Medium, double? MoraleA = null, double? MoraleB = null,
    ImmutableArray<CoalitionParticipation>? Coalition = null, string? PreviousBattleId = null,
    OpeningCeasefire? OpeningAgreement = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PeakExhaustionA = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double PeakExhaustionB = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PauseReason = null, bool Dynamic = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RegionalParties? LocalParties = null)
{
    // A cabinet can open this episode on a land border outside the original dispute catalog.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DeclaredObjective { get; init; }

    public bool IsStalemate => RecentScores.Length == (Dynamic ? 22 : 8) &&
        RecentScores.Max() - RecentScores.Min() <= (Dynamic ? 1.5 : 4) &&
        (Track is not { Length: >= 2 } track || StableTerritory(track));

    private static bool StableTerritory(ImmutableArray<LineSample> track)
    {
        var recent = track.TakeLast(22).ToArray();
        return recent.Max(s => s.A) - recent.Min(s => s.A) <= .015 &&
            recent.Max(s => s.B) - recent.Min(s => s.B) <= .015;
    }
    public string Status => ClosedOn is not null ? "Closed" : CeasefireUntil is not null ? "Ceasefire" :
        Suspended ? "Suspended" : IsStalemate ? "Stalemate" : "Active";
}

public sealed partial record BattleDay(string BattleId, DateOnly Date, string Status, double Score, double Change,
    int ActiveDays, string? Outcome, string Decision, DateOnly? CeasefireUntil = null,
    BattleCalculation? Calculation = null, BattleIntensity? Intensity = null,
    ImmutableArray<BattleParticipation>? Participation = null, string? RegionId = null);

public sealed record BattleCalculation(double PreviousScore, double Participation, double Readiness, double Morale,
    double Exhaustion, double Noise, double Availability, double BaseChange,
    double? StandingAvailability = null, IReadOnlyList<RegionalAccessRestriction>? AccessRestrictions = null,
    IReadOnlyList<EquipmentComparison>? Equipment = null)
{
    public double EquipmentAdjustment => Equipment?.Count > 0
        ? Equipment.GroupBy(item => (item.Category, item.OpposingCategory)).Average(group =>
        {
            var weight = group.Sum(item => item.ComparisonWeight);
            return weight > 0 ? group.Sum(item => item.Adjustment * item.ComparisonWeight) / weight
                : group.Average(item => item.Adjustment);
        })
        : 0;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double FieldAdjustment { get; init; }
    public double Difference => Participation + Readiness + Morale + Exhaustion + EquipmentAdjustment + FieldAdjustment;
}
