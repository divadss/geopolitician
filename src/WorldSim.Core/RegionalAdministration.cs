using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record AdministrationAgreement(string Id, string RegionId, string From, string To,
    DateOnly EffectiveOn, string Basis, string? DisputeId = null, bool TransferAccounts = true);

public sealed record SovereigntyPeriod(string RegionId, string Sovereign, DateOnly Since, DateOnly UntilExclusive);

public sealed partial record SecurityState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<SovereigntyPeriod>? FormerSovereignty { get; init; }

    public string? SovereignAt(string regionId, DateOnly day)
    {
        foreach (var item in Administration ?? [])
            if (item.RegionId == regionId && item.EffectiveOn <= day) return item.Sovereign;
        if (FormerSovereignty is { } history)
            for (var i = history.Length - 1; i >= 0; i--)
            {
                var period = history[i];
                if (period.RegionId == regionId && period.Since <= day && day < period.UntilExclusive)
                    return period.Sovereign;
            }
        return null;
    }
}

public sealed record RegionalAdministration(string RegionId, string RecognizedTerritory, string Administrator,
    string AccountingAuthority, string AgreementId, DateOnly EffectiveOn, string Basis, string? Sovereign = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ResidualResistance { get; init; }
    public const string CessionBasis = "Ratified territorial clause of the peace agreement.";
    [global::System.Text.Json.Serialization.JsonIgnore]
    public bool Unilateral => AgreementId.StartsWith("unilateral-", StringComparison.Ordinal);
}

public sealed record RegionalOccupation(string RegionId, string Sovereign, string Controller, string DisputeId,
    string WarId, string BattleId, DateOnly Since, DateOnly? CessionOn = null, string? SettlementEventId = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? WithdrawalOn { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ControlLoss { get; init; }
    public double Resistance { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Cooperation { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ParallelAuthority { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Insurgency { get; init; }
    public bool Disrupted { get; init; }
    public bool CanNegotiate(SecurityState security) => WithdrawalOn is null && CessionOn is null &&
        security.Disputes.Any(item => item.Id == DisputeId && item.PeaceOn is null &&
            (item.ActiveWarId ?? item.Id) == WarId);
}

public sealed record RegionalControlClaim(string CountryId, string DisputeId, string WarId);

public sealed record RegionalControlDispute(string RegionId, DateOnly Since, ImmutableArray<RegionalControlClaim> Claims)
{
    public IEnumerable<string> Claimants => Claims.Select(item => item.CountryId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
}
