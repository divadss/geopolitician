namespace WorldSim.Core;

public sealed record HistoricalWorld(
    DateOnly Date,
    IReadOnlyDictionary<string, OpeningCurrency> Currencies,
    IReadOnlyDictionary<string, TerritoryIdentity> Territories,
    IReadOnlyList<HistoricalOrganization> Organizations,
    IReadOnlyList<SecurityAssurance> Assurances,
    IReadOnlyDictionary<string, NuclearPolicy> NuclearPolicies,
    IReadOnlyDictionary<string, ReligionProfile> Religions,
    IReadOnlyDictionary<string, TerrainProfile> Terrain,
    IReadOnlyDictionary<string, HistoricalSource> Sources,
    IReadOnlyList<string> AuthoredEnergyRoutes,
    CtbtOpening? Ctbt = null,
    PhysicalAtlas? PhysicalAtlas = null,
    NuclearFreeZoneCatalog? NuclearFreeZones = null,
    FlagReferenceCatalog? FlagReferences = null,
    OpeningAdministrationCatalog? OpeningAdministration = null,
    OpeningMonetaryCalendar? MonetaryCalendar = null,
    EuropeanOpening? Europe = null,
    IReadOnlyList<LandTransportReference>? LandTransport = null);

public sealed record LandTransportReference(string Geo, string[] Regions,
    double? CarsPerThousand = null, long? Cars = null, double? MotorwayKm = null, double? RailwayKm = null,
    double? AnnualCarKm = null, double? LitresPerCarKm = null);

public sealed record OpeningMonetaryCalendar(DateOnly Opening, IReadOnlyDictionary<string, HistoricalSource> Sources,
    IReadOnlyDictionary<string, IReadOnlyList<MonetaryChange>> Countries);

public sealed record MonetaryChange(DateOnly On, string Source, string Locator,
    IReadOnlyList<string>? Cash = null, string? OfficialCurrency = null, string? PaymentsAuthority = null,
    CurrencyPeg? Peg = null);

public sealed record OpeningAdministrationCatalog(DateOnly Opening, IReadOnlyList<OpeningAdministrationCase> Cases,
    IReadOnlyDictionary<string, HistoricalSource> Sources);

public sealed record OpeningAdministrationCase(string Id, string Title, string GeographicScope, IReadOnlyList<string> DisplayFor,
    IReadOnlyList<CivilAuthorityEvidence> Evidence, CivilAreaHistory? CivilAreas = null);

public sealed record CivilAreaTransfer(DateOnly On, decimal FromCToB, decimal FromBToA, decimal FromCToA);

public sealed record CivilAreaShares(decimal AreaA, decimal AreaB, DateOnly? LastTransfer);

// Percentages of West Bank land only. The estimates for C use a different
// geographic base, so the remaining share cannot be assigned to C.
public sealed record CivilAreaHistory(decimal AreaA, decimal AreaB, string Source, IReadOnlyList<CivilAreaTransfer> Transfers)
{
    public CivilAreaShares At(DateOnly date)
    {
        var a = AreaA;
        var b = AreaB;
        DateOnly? last = null;
        foreach (var transfer in Transfers)
        {
            if (transfer.On > date) break;
            a += transfer.FromBToA + transfer.FromCToA;
            b += transfer.FromCToB - transfer.FromBToA;
            last = transfer.On;
        }
        return new(a, b, last);
    }
}

public sealed record CivilAuthorityEvidence(string Title, string Detail, string Source, string Locator, DateOnly? On = null);

public sealed record OpeningCurrency(
    string HistoricalCode, string HistoricalName, string ActiveName, string Authority, string Regime,
    string Quality, string Source, string? ActiveId = null, double? UnitsPerDollar = null,
    IReadOnlyList<string>? Cash = null, string? Deviation = null, int? MinorUnits = null, CurrencyPeg? Peg = null, string? PegSource = null,
    string? AuthoritySource = null, string? HistoricalRegime = null, string? HistoricalRegimeSource = null,
    OpeningMonetaryInstitution? HistoricalAuthority = null, OpeningMonetaryInstitution? OpeningCashIssuer = null);

public sealed record OpeningMonetaryInstitution(string Name, string Source);

// Legal title is independent of the local fiscal area and of wartime control.
public sealed record TerritorialMandate(string Kind, string Civil, string Military,
    bool ExternalDefense, bool ExternalDiplomacy, string? Sovereign = null, string? Claimant = null);

public sealed record TerritoryIdentity(
    string Status, string? Sovereign, string? Administration, string? Flag, string FlagStatus, string Source,
    string? Name = null, string? FlagSource = null, string? FlagHash = null, string? FlagValidFrom = null,
    string? FlagHistoricalUntil = null, string? BoundaryQuality = null, IReadOnlyList<string>? BoundarySources = null,
    string? BoundaryHash = null,
    string? FlagSprite = null, string? FlagEvidence = null, int? FlagVerifiedYear = null,
    RegionalFlagChange? RegionalFlagChange = null,
    TerritorialMandate? Mandate = null, string? StateFlag = null)
{
    public string FlagStatusAt(DateOnly date) =>
        RegionalFlagChange is { } change && date >= change.On ? change.Status : FlagStatus;
}

public sealed record RegionalFlagChange(DateOnly On, string Status);

public sealed record FlagReferenceCatalog(HistoricalSource Source, IReadOnlyDictionary<string, FlagReference> Territories);

public sealed record FlagReference(string Title, string Description);

public sealed record HistoricalOrganization(
    string Id, string Name, DateOnly EffectiveSince, string[] Members, string Source, string? Governance = null,
    IReadOnlyDictionary<string, DateOnly>? MemberSince = null,
    IReadOnlyDictionary<string, DateOnly>? OtherMembers = null,
    IReadOnlyDictionary<string, OrganizationRestriction>? Restrictions = null,
    string[]? SupportingSources = null)
{
    public TradePreference? Preference { get; init; }
    public int MemberCount => Members.Length + (OtherMembers?.Count ?? 0);
}

public sealed record TradePreference(double IndustrialRelief, double PrimaryRelief);

public sealed record OrganizationRestriction(string Status, DateOnly Since, string Source);

public sealed record SecurityAssurance(
    string Name, string Kind, DateOnly Since, string[] Providers, string[] Recipients, string Source, string[]? ExcludedRegions = null)
{
    public TreatyProcedure? Procedure { get; init; }
}

public sealed record TreatyProcedure(int WithdrawalMonths, bool Exclusive, bool SettleCommitments,
    double[][]? AccessionArea = null, string? Source = null, string? Body = null);

public sealed record NuclearPolicy(string PublicStatus, string NptStatus, string Confidence, string Source,
    NptEvidence? NptEvidence = null, PublicPledge? NoFirstUse = null, WarheadEstimate? Warheads = null);

// The count covers the national military stockpile at opening. Public acknowledgement
// and treaty status are separate. A missing estimate is not a measured zero.
public sealed record WarheadEstimate(int Count, DateOnly On, string Source);

public sealed record PublicPledge(DateOnly On, string Source);

public sealed record NptEvidence(string PublishedName, DateOnly Date, string Source);

public sealed record CtbtOpening(DateOnly Opening, HistoricalSource Source, IReadOnlyDictionary<string, CtbtDeposit> Parties);

public sealed record CtbtDeposit(DateOnly SignatureDate, DateOnly? RatificationDate)
{
    public string Status => RatificationDate is null ? "Signed" : "Ratified";
}

public sealed record NuclearFreeZoneCatalog(DateOnly Opening, IReadOnlyList<NuclearFreeZone> Zones);

public sealed record NuclearFreeZone(string Id, string Name, DateOnly EffectiveSince, IReadOnlyList<HistoricalSource> Sources,
    IReadOnlyDictionary<string, ZoneParticipation> Parties);

public sealed record ZoneParticipation(DateOnly SignatureDate, DateOnly? RatificationDate, DateOnly? EffectiveDate)
{
    public string Status => EffectiveDate is not null ? "In force" : RatificationDate is not null ? "Ratified" : "Signed";
}

public sealed record ReligionProfile(int Year, string Quality, IReadOnlyDictionary<string, double> Shares, string Source);

public sealed record PhysicalAtlas(DateOnly Opening, IReadOnlyDictionary<string, HistoricalSource> Sources,
    IReadOnlyDictionary<string, PhysicalRegion> Regions, IReadOnlyDictionary<string, string> Tiles);

public sealed record PhysicalRegion(GridProfile? Climate, GridProfile? LandCover);

public sealed record GridProfile(IReadOnlyDictionary<string, double> Shares, string Quality, int Samples);

public sealed record TerrainProfile(
    int Samples, double MeanElevation, double HighlandShare, double RuggedShare, double TransportAccess, string Quality,
    IReadOnlyDictionary<string, double>? LandCover = null)
{
    public double SurfaceCapacity => Math.Clamp(1 - HighlandShare * 0.17 - RuggedShare * 0.24 + TransportAccess * 0.06, 0.62, 1);
}

public sealed record HistoricalSource(string Name, string Url, string Version, string License, string? Sha256 = null);
