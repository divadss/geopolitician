using System.Collections.Immutable;

namespace WorldSim.Core;

public sealed record AdministrationAgreement(string Id, string RegionId, string From, string To,
    DateOnly EffectiveOn, string Basis, string? DisputeId = null, bool TransferAccounts = true);

public sealed record RegionalAdministration(string RegionId, string RecognizedTerritory, string Administrator,
    string AccountingAuthority, string AgreementId, DateOnly EffectiveOn, string Basis, string? Sovereign = null);

public sealed record RegionalOccupation(string RegionId, string Sovereign, string Controller, string DisputeId,
    string WarId, string BattleId, DateOnly Since, DateOnly? CessionOn = null, string? SettlementEventId = null)
{
    public double Resistance { get; init; }
    public bool Disrupted { get; init; }
    public bool CanNegotiate(SecurityState security) => CessionOn is null &&
        security.Disputes.Any(item => item.Id == DisputeId && item.PeaceOn is null &&
            (item.ActiveWarId ?? item.Id) == WarId);
}

public sealed record RegionalControlClaim(string CountryId, string DisputeId, string WarId);

public sealed record RegionalControlDispute(string RegionId, DateOnly Since, ImmutableArray<RegionalControlClaim> Claims)
{
    public IEnumerable<string> Claimants => Claims.Select(item => item.CountryId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
}
