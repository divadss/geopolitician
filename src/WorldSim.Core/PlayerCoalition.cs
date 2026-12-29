using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed record CoalitionSeat(string Party, bool Outside = false, string? Portfolio = null, string? Pledge = null);

// Requests are compared with the receipt after a JSON round trip. ImmutableArray
// equality by backing buffer alone would turn a network retry into a conflict.
public sealed record CoalitionRequest(ImmutableArray<CoalitionSeat> Members)
{
    public bool Equals(CoalitionRequest? other) => other != null &&
        (Members.IsDefault ? other.Members.IsDefault : !other.Members.IsDefault && Members.SequenceEqual(other.Members));

    public override int GetHashCode()
    {
        if (Members.IsDefault) return 0;
        var hash = new HashCode();
        foreach (var member in Members) hash.Add(member);
        return hash.ToHashCode();
    }
}

public sealed record CoalitionCommitment(CoalitionSeat Seat, DateOnly? PromisedOn, double? Target,
    DateOnly? Deadline, DateOnly? Departed = null, string? Cause = null);

public sealed record CabinetAgreement(DateOnly SignedOn, DateOnly Election, int Term, string Lead,
    ImmutableArray<CoalitionCommitment> Partners, DateOnly? ConfidenceOn = null);

public sealed partial record GovernmentOffice
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CabinetAgreement? Agreement { get; init; }
}
