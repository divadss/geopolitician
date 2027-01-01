using System.Collections.Immutable;

namespace WorldSim.Core;

// Public facts as of the snapshot. Upcoming votes, draws and thresholds stay in the engine.
public sealed record TerritorialOrder(ImmutableArray<PoliticalStatus> Governments,
    ImmutableArray<RegionalMovement> Movements, ImmutableArray<ControlZone> Zones)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<StatusBallot>? Ballots { get; init; }

    public static readonly TerritorialOrder Empty = new([], [], []);
    public PoliticalStatus? Status(string id)
    {
        foreach (var government in Governments)
            if (government.Id == id) return government;
        return null;
    }
}

public sealed record PoliticalStatus(string Id, string Name, string Flag, string Status, DateOnly Since,
    string? Claimant, string? Guarantor, ImmutableArray<string> Recognition, bool UnitedNations = false,
    string? Host = null, string? Predecessor = null, DateOnly? ExiledOn = null, string? PreviousStatus = null)
{
    public bool Lost => Status is "In exile" or "Dissolved";
    public bool Sovereign => !Lost && (UnitedNations || Status is "Independent" or "Federation" or "Union" or "Restored");
}

// Cultural shares are overlapping dimensions, not a division of citizens into two camps.
public sealed record RegionalMovement(string Id, string Parent, string Region, string Name, double Identity,
    double LocalLanguage, double LocalCommunity, double Memory, double Autonomy, double Support,
    double Dependency, double Control, int Years, string Phase, string? Sponsor, double FundingUsd,
    int Defectors, int QuietYears, string? Partner = null,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    int PeaceYear = 0, double ResourceShare = 0,
    bool Transit = false, double LocalRevenueUsd = 0, int Disarmed = 0);

// Every entry is a dated observation. A mandate to hold a ballot is
// independent of the vote itself and ratification of the result.
public sealed record StatusBallot(string Region, string Parent, string Name, string Movement, string? Recipient,
    DateOnly Opened, DateOnly Changed, string Stage, string? Reason, bool PeaceSettlement,
    ImmutableArray<string> Observers, ImmutableArray<TreatyDecision> Decisions, TerritorialVote? Vote = null,
    DateOnly? Interrupted = null, DateOnly? QuietSince = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Active => Stage is "Petition" or "Authorized" or "Recount" or "Certified" or "Ratified";
}

public sealed record TerritorialVote(DateOnly On, long Electorate, long Displaced, long Inaccessible, long Yes,
    long No, long Invalid)
{
    public long Cast => Yes + No + Invalid;
}

public sealed record ControlZone(string Region, string Sovereign, string Controller, double Share, DateOnly Since,
    string Status, string? CivilAuthority, bool Demilitarized, ImmutableArray<string> Claims, DateOnly Updated);

public static class TerritorialLaw
{
    public static int SovereignCount(Scenario scenario, WorldState world)
    {
        var history = scenario.History;
        var order = world.Constitution?.Order;
        bool Counts(string id) => order?.Status(id)?.Sovereign ??
            (history == null || history.Territories.GetValueOrDefault(id)?.Status == "Sovereign government" ||
             world.Constitution?.States.Any(s => s.Id == id) == true);
        return world.Countries.Count(c => c.Mandate == null && Counts(c.Id)) - (world.Constitution?.Federations
            .Sum(f => Math.Max(0, f.Members.Count(Counts) - 1)) ?? 0);
    }

    public static double MarketAccess(this ConstitutionalState? state, string id)
    {
        if (state?.Order is not { } order) return 1;
        var g = order.Status(id);
        if (g == null || g.Sovereign) return 1;
        if (g.Lost) return 0;
        return Math.Min(1, .52 + .0035 * g.Recognition.Length + (g.Guarantor == null ? 0 : .10));
    }
}
