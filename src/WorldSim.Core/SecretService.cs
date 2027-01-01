using System.Collections.Immutable;

namespace WorldSim.Core;

// The mandate belongs to a government. Expertise and pending enquiries belong to the state.
public sealed record IntelligencePolicy(int Foreign = 35, int Counter = 30, int Military = 25, int Guard = 10,
    string Focus = "observe", string Risk = "low", bool Share = true, bool Harden = false,
    ImmutableArray<string>? Priorities = null, bool Oversight = true)
{
    public bool Valid(string home, IEnumerable<CountryState> countries)
    {
        if (Foreign is < 0 or > 100 || Counter is < 0 or > 100 || Military is < 0 or > 100 || Guard is < 0 or > 100 ||
            Foreign + Counter + Military + Guard != 100 || Risk is not ("low" or "balanced" or "high") ||
            Focus is not ("observe" or "research" or "defence" or "influence" or "pressure" or "disruption")) return false;
        var ids = Priorities ?? [];
        return ids.Length <= 3 && ids.Distinct().Count() == ids.Length &&
            ids.All(id => id != home && countries.Any(c => c.Id == id && c.Institutions?.HasState != false));
    }
}

public sealed record ServiceOrder(IntelligencePolicy? Policy = null, string? Case = null, string? Response = null);
public sealed record ServiceSkills(int Foreign, int Counter, int Military, int Guard, int Human, int Signals,
    int Satellite, int Analysis, int Loyalty, int Training);
public sealed record ForeignNetwork(string Country, int Reach, int Exposure, DateOnly Since, DateOnly? ClosedUntil = null);
public sealed record FieldNote(DateOnly On, string Kind, string? Country = null, string? Region = null, int? Confidence = null)
{
    public int? Warnings { get; init; }
    public int? ActiveNetworks { get; init; }
    public string? Treaty { get; init; }
    public string? Partner { get; init; }
}

// Origin is restricted to the engine. A finding can be incorrect or inconclusive.
public sealed record ServiceCase(string Id, DateOnly On, string Kind, string? Region, string? Origin,
    int Evidence, string? Finding = null, DateOnly? Closed = null, string? Response = null, bool Parliamentary = false, bool Domestic = false);
public sealed record Bureau(int Term, IntelligencePolicy? Policy = null, ServiceSkills? Skills = null,
    ImmutableArray<ForeignNetwork> Networks = default, ImmutableArray<ServiceCase> Cases = default,
    ImmutableArray<FieldNote> Digest = default, DateOnly? Reviewed = null, DateOnly? LastAttack = null,
    DateOnly? LastOperation = null, int Allocation = 0, int Unrest = 0, int Subversion = 0,
    double IndustrialKnowledge = 0, double MilitaryKnowledge = 0, DateOnly? IncapacitatedUntil = null,
    string? Office = null, DateOnly? LastFatal = null)
{
    public static Bureau Open(CountryState c) => c.Bureau is { } b ?
        b.Term == c.GovernmentTerm ? b : b with { Term = c.GovernmentTerm, Policy = null, Allocation = 0 } :
        new(c.GovernmentTerm, Networks: [], Cases: [], Digest: []);

    public Bureau Note(FieldNote note) => this with
    {
        Digest = Digest.Length < 24 ? Digest.Insert(0, note) :
        Digest.RemoveAt(Digest.Length - 1).Insert(0, note)
    };
}

public sealed record ServiceDamage(DateOnly On, string Sector, double CapitalShare);
