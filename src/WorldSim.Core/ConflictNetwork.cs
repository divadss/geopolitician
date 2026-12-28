using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

public sealed partial record SecurityState
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ConflictNetwork? Network { get; init; }
}

// The same dispute can reopen after a treaty. Old mandates cannot be
// transferred to the new episode, even when the parties have not changed.
public readonly record struct WarEpisode(string Id, DateOnly Since)
{
    public bool Matches(DisputeState war) => war.Id == Id && war.WarSince == Since && war.PeaceOn == null;
}

public sealed record ConflictConnection(WarEpisode First, WarEpisode Second, DateOnly Since,
    ImmutableArray<string> Belligerents, ImmutableArray<string> Suppliers,
    string? FirstRegion, string? SecondRegion);

public sealed record FrontierExposure(WarEpisode War, string Country, string Belligerent,
    string Region, string Across, double Pressure, int Incidents, DateOnly Since);

public sealed record ConferenceAgenda(string Convenor, ImmutableArray<WarEpisode> Wars,
    ImmutableArray<string> Parties);

public readonly record struct Endorsement(string Country, int Term, DateOnly On);

public sealed record PeaceConference(Guid Id, ConferenceAgenda Agenda, DateOnly Opened,
    string Phase, DateOnly Changed, ImmutableArray<Endorsement> Signatures,
    DateOnly? Effective = null, DateOnly? Until = null, string? Objection = null)
{
    [JsonIgnore]
    public bool Pending => Phase == "Consulting";

    [JsonIgnore]
    public bool Active => Pending || Phase is "Monitoring" or "Signed" or "Ratifying";
}

public sealed record ConflictNetwork(DateOnly Reviewed, ImmutableArray<ConflictConnection> Connections,
    ImmutableArray<FrontierExposure> Exposures, ImmutableArray<ConferenceAgenda> Agendas,
    ImmutableArray<PeaceConference> Conferences);
