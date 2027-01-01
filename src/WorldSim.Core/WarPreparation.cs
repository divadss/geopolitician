using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// A voted cabinet instruction, not a declaration or authorization to cross a frontier.
public sealed record WarPreparation(string Country, string Opponent, int Term, DateOnly Since,
    string Mode, OfficialMotion Motion, WarObjective Aim, double Readiness = 0, int Present = 0);

public sealed partial record SecurityState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<WarPreparation>? Preparations { get; init; }
}

public sealed partial record DefenseState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<AssemblyPlan>? OtherAssemblies { get; init; }

    public AssemblyPlan? AssemblyFor(string opponent) => Assembly?.Opponent == opponent ? Assembly :
        OtherAssemblies?.FirstOrDefault(p => p.Opponent == opponent);
}

public sealed record BorderObservation(string Region, int Personnel, int Equipment, int Supply, string Activity);
