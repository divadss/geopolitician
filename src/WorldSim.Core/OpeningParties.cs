using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Historical parliamentary groups and political support can diverge after
// a party splits, joins an alliance or forms between two general elections.
public sealed record ParliamentaryGroups(DateOnly Since, IReadOnlyDictionary<string, int> Seats, string[]? Cabinet = null);
public sealed record OpeningCampaign(IReadOnlyDictionary<string, double> Support, bool Replace = false)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? AsOf { get; init; }
}
public sealed record ExecutiveCampaign(DateOnly AsOf, IReadOnlyDictionary<string, double> Support,
    string? IncumbentTicket = null, bool RegisteredOnly = false);
public sealed record PartyBase(IReadOnlyDictionary<string, double> Regions, double Elsewhere = 1, double Legacy = 0);
public sealed record ElectoralBloc(string Name, string[] Members);

public sealed record ElectoralLandscape(OpeningCampaign? Campaign = null, ElectoralBloc[]? Blocs = null,
    IReadOnlyDictionary<string, PartyBase>? Bases = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ExecutiveCampaign? Presidency { get; init; }

    public void Validate(CountryDefinition country, DateOnly? start = null)
    {
        bool Active(string id) => country.Assembly?.Parties.GetValueOrDefault(id)?.Unaffiliated == false;
        if (Presidency is { } poll && (country.ExecutiveElectionLaw is not { } law ||
            poll.AsOf == default || poll.AsOf > start || poll.AsOf >= law.FirstElection ||
            poll.Support is not { Count: >= 2 } || poll.Support.Any(item =>
                item.Key != "independent" && !Active(item.Key) || !double.IsFinite(item.Value) || item.Value is <= 0 or > 100) ||
            poll.Support.Values.Sum() > 100.001 ||
            poll.IncumbentTicket is { } incumbent && !poll.Support.ContainsKey(incumbent)))
            throw new InvalidDataException($"Invalid opening presidential campaign for {country.Id}.");
        if (Campaign is { } launch)
        {
            var shares = launch.Support;
            if (launch.AsOf is { } known && (known == default || known > start || known < country.Assembly?.Opening.Date) ||
                shares is not { Count: > 0 } || shares.Any(e => !Active(e.Key) ||
                    e.Value is <= 0 or > 100 || !double.IsFinite(e.Value)) ||
                (launch.Replace ? Math.Abs(shares.Values.Sum() - 100) > .001 :
                    shares.Values.Sum() >= 100 || shares.Keys.Any(country.Assembly!.Opening.Seats.ContainsKey)))
                throw new InvalidDataException($"Invalid starting vote shares for {country.Id}.");
        }
        if (Blocs is { } blocs)
        {
            var used = new HashSet<string>(StringComparer.Ordinal);
            var labels = new HashSet<string>(StringComparer.Ordinal);
            foreach (var bloc in blocs)
                if (bloc == null || string.IsNullOrWhiteSpace(bloc.Name) || !labels.Add(bloc.Name) ||
                    bloc.Members is not { Length: >= 2 } || bloc.Members.Any(id => !Active(id) || !used.Add(id)))
                    throw new InvalidDataException($"Invalid electoral bloc for {country.Id}.");
        }
        if (Bases == null) return;
        var regions = country.Regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var (id, footprint) in Bases)
            if (!Active(id) || footprint == null || !double.IsFinite(footprint.Legacy) || footprint.Legacy is < 0 or > 50 ||
                !double.IsFinite(footprint.Elsewhere) || footprint.Elsewhere is <= 0 or > 200 ||
                footprint.Regions == null || footprint.Regions.Any(e => !regions.Contains(e.Key) ||
                    !double.IsFinite(e.Value) || e.Value is <= 0 or > 200))
                throw new InvalidDataException($"Invalid regional party base for {country.Id}/{id}.");
    }
}

public sealed record PoliticalBaseline(IReadOnlyDictionary<string, PartyEstimate> Parties, double? Turnout = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ElectoralLandscape? Landscape { get; init; }
}
