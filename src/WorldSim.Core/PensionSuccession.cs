using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Entitlement shares need not equal head-count shares. These two fractions
// are sufficient to restore the contribution and recipient bases after a load.
public sealed record PensionShares(double Recipients, double Awards);

// Residence decides which administration delivers the payment. Insurance
// periods determine the contributory component and the share to reimburse.
public sealed record PensionCohort(string Band, long ShortService, long Standard, long LongService,
    double InsuredYears, double YearsElsewhere, double Monthly)
{
    public long Recipients => ShortService + Standard + LongService;
}

public sealed record PensionDivision(ImmutableArray<PensionCohort> Cohorts, long Retained, double PreviousMonthly,
    double RetainedMonthly, double Incoming, double Outgoing)
{
    public long Recipients => Cohorts.Sum(g => g.Recipients);
    public double Monthly => Cohorts.Sum(g => g.Monthly);

    // Checkpoint replay rebuilds the array. Compare the entitlements, not the backing storage.
    public bool Equals(PensionDivision? other) => other != null && Retained == other.Retained &&
        PreviousMonthly.Equals(other.PreviousMonthly) && RetainedMonthly.Equals(other.RetainedMonthly) &&
        Incoming.Equals(other.Incoming) && Outgoing.Equals(other.Outgoing) &&
        (Cohorts.IsDefault ? other.Cohorts.IsDefault : !other.Cohorts.IsDefault && Cohorts.SequenceEqual(other.Cohorts));

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Retained);
        hash.Add(PreviousMonthly);
        hash.Add(RetainedMonthly);
        hash.Add(Incoming);
        hash.Add(Outgoing);
        if (!Cohorts.IsDefault)
            foreach (var cohort in Cohorts) hash.Add(cohort);
        return hash.ToHashCode();
    }
}

public sealed record PensionSettlement(DateOnly Through, double ForeignRights, double DomesticRights, double Transfer,
    double Balance, double Received, double Sent)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Hold { get; init; }
}

public sealed partial record PlayerState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PensionSettlement? PensionSettlement { get; init; }
}
