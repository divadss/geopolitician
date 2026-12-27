using System.Collections.Immutable;

namespace WorldSim.Core;

// Votes cast outside the state never become the population of a domestic
// region. A fixed number of seats and a quota tied to turnout are distinct.
public sealed record NonresidentRegister(int Registered, int ValidVotes, int Seats,
    IReadOnlyDictionary<string, double> Support);

public sealed record NonresidentDistricts(int DomesticSeats, NonresidentRegister[] Abroad, double DomesticTurnout,
    bool ByTurnout = false, int Reserved = 0, string? ReservedGroup = null, int? PreviousSize = null,
    IReadOnlyDictionary<string, int>? Electorate = null, IReadOnlyDictionary<string, double>[]? Areas = null)
{
    internal bool Valid(HashSet<string> ids, AssemblyDefinition chamber)
    {
        if (DomesticSeats is < 1 or > 10000 || Reserved is < 0 or > 1000 ||
            !double.IsFinite(DomesticTurnout) || DomesticTurnout is <= 0 or > 100 ||
            (Reserved != 0) != (ReservedGroup != null) ||
            ReservedGroup != null && (AssemblyState.Vacant(ReservedGroup) ||
                chamber.Parties.GetValueOrDefault(ReservedGroup)?.Unaffiliated != true) ||
            Abroad is not { Length: > 0 and <= 100 } || ByTurnout && Abroad.Length != 1 ||
            Abroad.Any(r => r == null || r.Registered <= 0 || r.ValidVotes < 0 || r.ValidVotes > r.Registered ||
                r.Seats is < 1 or > 1000 || r.Support == null ||
                r.Support.Values.Sum() > 100.001 || r.Support.Any(p => !double.IsFinite(p.Value) ||
                    p.Value is <= 0 or > 100 || chamber.Parties.GetValueOrDefault(p.Key)?.Unaffiliated != false)))
            return false;
        var maximum = DomesticSeats + Reserved + Abroad.Sum(s => s.Seats);
        if (maximum > 10000 || (PreviousSize ?? maximum) != chamber.Opening.Size) return false;
        if (Areas == null)
            return Electorate != null && ids.SetEquals(Electorate.Keys) && Electorate.Values.All(n => n > 0);
        if (Electorate != null || Areas.Length == 0 || DomesticSeats % Areas.Length != 0 ||
            Areas.Any(group => group == null || group.Count == 0 ||
                group.Any(kv => !ids.Contains(kv.Key) || !double.IsFinite(kv.Value) || kv.Value is <= 0 or > 1)))
            return false;
        // A region cut by a district boundary must be represented exactly once.
        return ids.All(id => Math.Abs(Areas.Sum(group => group.GetValueOrDefault(id)) - 1) < 1e-8);
    }

    public bool Applies(PoliticalSystem system, ImmutableArray<Constituency> regions, int size, bool opening)
    {
        if (system is not { Method: "D’Hondt", Preferential: false } ||
            system.Act is { Allocation: not null } or { Method: not null } or { ReservedParty: not null } or
            { Districts: not null } or { Seats: not null })
            return false;
        var ordinary = DomesticSeats + Reserved + (ByTurnout ? 0 : Abroad.Sum(r => r.Seats));
        if (size != ordinary && (!opening || size != PreviousSize)) return false;
        if (regions.IsDefaultOrEmpty) return false;
        var active = regions.Select(r => r.Id).ToHashSet(StringComparer.Ordinal);
        return active.Count == regions.Length && active.SetEquals(Electorate?.Keys ?? Areas!.SelectMany(x => x.Keys));
    }
}

public sealed record NonresidentTally(long Registered, long Votes, int Seats, int Reserved, bool ByTurnout);
