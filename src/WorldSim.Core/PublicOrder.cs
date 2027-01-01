using System.Collections.Immutable;

namespace WorldSim.Core;

// Stocks are reviewed even in quiet months. The report is a dated flow,
// never used as a recurring source of casualties or arrests.
public sealed record PublicOrderState(DateOnly Reviewed, double Memory, double Radicalization,
    DateOnly? SanctionsUntil, ImmutableArray<PublicOrderDistrict> Districts, UnrestReport? Last);

public sealed record PublicOrderDistrict(string Region, double Memory, long Detained,
    double CustodyLoss, double Relief, DateOnly? CurfewUntil, double CurfewLoss = 0)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public double Disruption => CustodyLoss + CurfewLoss;
}

public sealed record UnrestReport(DateOnly On, string Response, bool Local, bool Settled,
    string? Constraint, bool Sanctions, ImmutableArray<UnrestImpact> Impacts);

public sealed record UnrestImpact(string Region, double Intensity, long Arrests, long Injuries, long Deaths, bool Curfew);
