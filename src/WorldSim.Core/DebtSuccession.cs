using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed partial record PlayerState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DebtHandover? DebtHandover { get; init; }
}

// The successor's allocated principal already belongs to public debt. Until
// substitution, its payee is the original treasury, which owes the matching
// amount to the lender. This is a breakdown, never another bond issue.
// Original is in the currency of separation, subsequent figures in the
// successor's accounting unit (continuity at par on a monetary transition).
public sealed record DebtAssignment(string Group, string? Creditor, double Original, double Balance,
    double DollarFraction, double CouponWeight)
{
    public DateOnly? Reviewed { get; init; }
    public bool? Consent { get; init; }
    public string? Reason { get; init; }
    public double PrincipalPaid { get; init; }
    public double InterestPaid { get; init; }
    public double WrittenOff { get; init; }
    public double Revaluation { get; init; }
    public double ViaPredecessor { get; init; }
    public double Advances { get; init; }
    public double Overdue { get; init; }
    [JsonIgnore] public double Intergovernmental => (Consent == true ? 0 : Balance) + Advances;
}

public sealed record DebtHandover(ImmutableArray<DebtAssignment> Claims, DateOnly? Settled = null)
{
    public double Reimbursed { get; init; }
    public double Advanced { get; init; }
    public double Intergovernmental => Claims.Sum(c => c.Intergovernmental);
    public double Advances => Claims.Sum(c => c.Advances);
    public double Overdue => Claims.Sum(c => c.Overdue);
}
