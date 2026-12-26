using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Public offices and informal interests share a reporting scale. Power is a
// distribution of 100 points. Trust is a separate score (0–100) for each body.
public readonly record struct InstitutionalWeights(
    double Head, double Cabinet, double Parliament, double Courts, double Regions,
    double Military, double Party, double Clergy, double Business, double Communities)
{
    [JsonIgnore]
    public double Total => Head + Cabinet + Parliament + Courts + Regions + Military + Party +
        Clergy + Business + Communities;

    public InstitutionalWeights Normalized()
    {
        if (Total <= 0) return default;
        var k = 100 / Total;
        return new(Head * k, Cabinet * k, Parliament * k, Courts * k, Regions * k,
            Military * k, Party * k, Clergy * k, Business * k, Communities * k);
    }

    public InstitutionalWeights Towards(in InstitutionalWeights target, double rate) => new(
        Head + rate * (target.Head - Head), Cabinet + rate * (target.Cabinet - Cabinet),
        Parliament + rate * (target.Parliament - Parliament), Courts + rate * (target.Courts - Courts),
        Regions + rate * (target.Regions - Regions), Military + rate * (target.Military - Military),
        Party + rate * (target.Party - Party), Clergy + rate * (target.Clergy - Clergy),
        Business + rate * (target.Business - Business), Communities + rate * (target.Communities - Communities));
}

[JsonConverter(typeof(JsonStringEnumConverter<ExecutiveRelationship>))]
public enum ExecutiveRelationship
{
    Unified, Coalition, Cohabitation, DividedLegislature, Independent, Collective, Interim, Suspended
}

public sealed record InstitutionalAuthority(InstitutionalWeights Legal, InstitutionalWeights Actual,
    InstitutionalWeights Trust, ExecutiveRelationship Relationship, int Months, string? HeadParty,
    string? CabinetParty, double Friction, double SecurityShare, double Capacity, double Distortion);
