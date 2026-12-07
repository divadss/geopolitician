namespace WorldSim.Core;

public sealed record ParliamentaryProfile(OpeningOffice HeadOfGovernment, OpeningOffice HeadOfState,
    IReadOnlyList<string> OpeningGoverningParties, string CabinetSource, int? HeadOfStateTermYears = null, string? HeadOfStateTermSource = null);

public sealed record OpeningOffice(string Title, string Holder, DateOnly InOfficeSince, string Source);

public sealed record ParliamentaryOffices(ParliamentaryOfficeholder HeadOfGovernment, ParliamentaryOfficeholder HeadOfState);

public sealed record ParliamentaryOfficeholder(string? Name, DateOnly InOfficeSince);
