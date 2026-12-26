using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Phase and length of a legal cycle. Results are never part of this data.
public readonly record struct LocalCycle(int Year, int Month, int Years)
{
    internal bool Valid => Year is >= 1 and <= 9999 && Month is >= 1 and <= 12 && Years is >= 1 and <= 10;

    public bool Due(DateOnly date) => date.Month == Month && date.Year >= Year && (date.Year - Year) % Years == 0;
}

public sealed record LocalSchedule(LocalCycle? Ordinary = null, IReadOnlyDictionary<string, LocalCycle>? Districts = null,
    ImmutableArray<string>? Excluded = null, bool NoBallot = false, bool Nonpartisan = false,
    ImmutableArray<string>? IndependentDistricts = null)
{
    public LocalCycle? For(string region)
    {
        if (NoBallot || Excluded is { } scope && scope.Contains(region)) return null;
        return Districts != null && Districts.TryGetValue(region, out var cycle) ? cycle : Ordinary;
    }

    public bool Independent(string region) => Nonpartisan || IndependentDistricts?.Contains(region) == true;

    internal bool Valid()
    {
        if (IndependentDistricts is { } separate && (Nonpartisan || NoBallot || separate.IsDefaultOrEmpty ||
            separate.Any(id => string.IsNullOrWhiteSpace(id) || For(id) == null) ||
            separate.Distinct().Count() != separate.Length)) return false;
        if (NoBallot) return Ordinary == null && Districts == null && Excluded == null && !Nonpartisan;
        if (Ordinary == null && Districts == null || Ordinary is { Valid: false }) return false;
        if (Districts != null && (Districts.Count == 0 ||
            Districts.Any(p => string.IsNullOrWhiteSpace(p.Key) || !p.Value.Valid))) return false;
        return Excluded is not { } outside || Ordinary != null && !outside.IsDefaultOrEmpty &&
            outside.All(id => !string.IsNullOrWhiteSpace(id) && Districts?.ContainsKey(id) != true) &&
            outside.Distinct().Count() == outside.Length;
    }

    internal bool Matches(HashSet<string> ids, int start) =>
        (Ordinary == null || Ordinary.Value.Year <= start) &&
        (Districts == null || Districts.All(d => ids.Contains(d.Key) && d.Value.Year <= start)) &&
        (Excluded == null || Excluded.Value.All(ids.Contains)) &&
        (IndependentDistricts == null || IndependentDistricts.Value.All(ids.Contains));
}

public sealed record LocalBallots(LocalSchedule? Regional = null, LocalSchedule? Municipal = null,
    ImmutableArray<string>? SharedCouncil = null)
{
    public void Validate(string id)
    {
        if (Regional == null && Municipal == null || Regional?.Valid() == false || Municipal?.Valid() == false ||
            SharedCouncil is { } shared && (shared.IsDefaultOrEmpty || shared.Any(s => string.IsNullOrWhiteSpace(s) ||
                Regional == null || Regional.For(s) != null || Municipal?.For(s) == null) ||
                shared.Distinct().Count() != shared.Length))
            throw new InvalidDataException($"Invalid local election calendar for {id}.");
    }

    public bool Matches(CountryDefinition country, DateOnly start)
    {
        var ids = country.Regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        return (SharedCouncil == null || SharedCouncil.Value.All(ids.Contains)) &&
            Regional?.Matches(ids, start.Year) != false && Municipal?.Matches(ids, start.Year) != false;
    }
}

public sealed record LocalMandate(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? Elected,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateOnly? Postponed = null);
