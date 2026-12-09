namespace WorldSim.Core;

public sealed record AdministrationAgreement(string Id, string RegionId, string From, string To,
    DateOnly EffectiveOn, string Basis, string? DisputeId = null, bool TransferAccounts = true);

public sealed record RegionalAdministration(string RegionId, string RecognizedTerritory, string Administrator,
    string AccountingAuthority, string AgreementId, DateOnly EffectiveOn, string Basis);
