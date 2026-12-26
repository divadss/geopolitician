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

    public static InstitutionalWeights Constitutional(ConstitutionalRules rules, PoliticalAxes law)
    {
        var executive = rules.Executive;
        var authority = executive is ExecutiveModel.Party or ExecutiveModel.Council ? 43 :
            executive == ExecutiveModel.Royal ? 65 : rules.Confidence ? 41 : 49;
        var fraction = rules.HeadPower / 100d;
        var upper = rules.Structure switch
        {
            StateStructure.Confederation => 31,
            StateStructure.Federal => 18,
            StateStructure.Devolved => 11,
            _ => 2 + law.Decentralization * .045
        };
        return new InstitutionalWeights(authority * fraction, authority * (1 - fraction),
            rules.Confidence ? 35 : executive == ExecutiveModel.Royal ? 12 : 25,
            4 + .16 * law.ExecutiveChecks, upper,
            rules.Head == HeadSelection.Officers ? 36 : 0, executive == ExecutiveModel.Party ? 40 : 0,
            rules.Head == HeadSelection.ReligiousCouncil ? 29 : 0, 0,
            10 * Math.Clamp((law.DirectParticipation - 35) / 65, 0, 1) +
                (rules.Sharing is { VitalInterest: true } ? 12 : rules.Sharing is { Chiefs: not ChiefsRole.None } ? 5 : 0)).Normalized();
    }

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
