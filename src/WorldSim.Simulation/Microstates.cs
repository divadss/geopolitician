using WorldSim.Core;

namespace WorldSim.Simulation;

// Use opening totals so migration or wartime losses cannot change the rules mid-battle.
internal static class Microstates
{
    internal static bool Includes(CountryDefinition country) =>
        country.Regions.Sum(r => (double)r.Population) is > 0 and <= 100_000 &&
        country.Regions.Sum(r => (double)r.AreaKm2) is > 0 and <= 1_000;

    internal static bool Invaded(DisputeState war) => war.Initiator != null &&
        war.Battles.Any(b => b.Line?.LimitedTheatre == true && b.Administrator != war.Initiator &&
            b.LocalParties == null && (war.Initiator == war.SideA ? b.Score : -b.Score) == 100);

    // Space for a forward force and its immediate reserves. Coalitions share this ceiling.
    internal static int Capacity(RegionDefinition region) =>
        (int)Math.Ceiling(300 * Math.Sqrt(region.AreaKm2) + .08 * region.Population);

    internal static IEnumerable<ParticipationRequest> Limit(RegionDefinition region, string sovereign,
        IEnumerable<ParticipationRequest> requests, IReadOnlyDictionary<string, DefenseState> forces)
    {
        var capacity = Capacity(region);
        foreach (var side in requests.GroupBy(p => p.Side))
        {
            double Strength(ParticipationRequest p) => forces.GetValueOrDefault(p.CountryId)?.ActivePersonnel ?? 0;
            // A home guard has no distant garrisons to cover. Do not invent personnel for unarmed states.
            double Requested(ParticipationRequest p) => p.CountryId == sovereign && p.Commitment > 0
                ? Math.Min(Strength(p), Math.Max(1, Strength(p) * Math.Max(.75, p.Commitment)))
                : Strength(p) * p.Commitment;
            var scale = capacity / Math.Max(capacity, side.Sum(Requested));
            foreach (var p in side)
                yield return p with { Commitment = Strength(p) > 0 ? Math.Floor(Requested(p) * scale + 1e-8) / Strength(p) : 0 };
        }
    }
}

internal sealed partial class FieldOperations
{
    private readonly HashSet<string> microstates = scenario.Countries.Where(Microstates.Includes).Select(c => c.Id).ToHashSet();

    internal int? Capacity(string region) => owners.TryGetValue(region, out var owner) && microstates.Contains(owner)
        ? Microstates.Capacity(regions[region]) : null;

    internal bool Limited(DisputeState war, BattleState battle) =>
        war.DomesticOpposition == null && microstates.Contains(owners[battle.RegionId]);

    internal IEnumerable<ParticipationRequest> Limit(BattleState battle, IEnumerable<ParticipationRequest> requests,
        IReadOnlyDictionary<string, DefenseState> forces) =>
        Microstates.Limit(regions[battle.RegionId], owners[battle.RegionId], requests, forces);
}
