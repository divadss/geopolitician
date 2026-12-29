using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record FoundingRegion(string Id, string Name, string Parent, string Country, int Credits);

// One pass over administration, active hostilities and population movements
// per immutable snapshot. The list, the quote and checkout use the same test.
internal sealed class FoundingEligibility
{
    private readonly Dictionary<string, long> _moves;
    private readonly Dictionary<string, RegionalAdministration> _titles;
    private readonly HashSet<string> _contested;
    private readonly Dictionary<string, StatusBallot> _ballots;
    private readonly HashSet<string>? _protected;
    private readonly Scenario _scenario;
    private readonly WorldState _world;

    internal FoundingEligibility(Scenario current, WorldState world)
    {
        _scenario = current;
        _world = world;
        _moves = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        _titles = (world.Security?.Administration ?? []).ToDictionary(a => a.RegionId, StringComparer.Ordinal);
        _protected = PlayerProtection.Territories(current, world);
        _contested = (world.Security?.Occupations ?? []).Select(o => o.RegionId).ToHashSet(StringComparer.Ordinal);
        foreach (var item in world.Security?.ContestedControl ?? []) _contested.Add(item.RegionId);
        foreach (var d in world.Security?.Disputes ?? [])
            foreach (var b in d.Battles)
                if (b.ClosedOn == null && !b.Suspended && b.CeasefireUntil == null) _contested.Add(b.RegionId);
        _ballots = (world.Constitution?.Order?.Ballots ?? []).Where(b => b.Active && b.Opened <= world.Date)
            .ToDictionary(b => b.Region, StringComparer.Ordinal);
    }

    internal long People(RegionDefinition region) => Math.Max(0, region.Population + _moves.GetValueOrDefault(region.Id));
    internal long Total(CountryDefinition parent, CountryState c) =>
        c.Development?.Observation.Population ?? parent.Regions.Sum(People);

    internal string? ParentObstacle(CountryDefinition parent)
    {
        var ledger = _world.PlayerStates;
        var title = _scenario.History?.Territories.GetValueOrDefault(parent.Id);
        if (ledger?.Protected(parent.Id) == true) return "Z hráčského státu nelze koupit další odtržení.";
        if (ledger?.Reserved(parent.Id) == true) return "V této zemi už probíhá příprava odtržení.";
        if (parent.Regions.Length < 2) return "Původní zemi musí zůstat alespoň jeden region.";
        if (ledger?.States.Any(p => p.Parent == parent.Id && p.Status == "Founded" &&
            _world.Date.DayNumber - p.Effective.DayNumber < 365) == true)
            return "Od posledního placeného odtržení musí uplynout rok.";
        return _world.Constitution?.Order?.Status(parent.Id)?.Sovereign ?? (title == null || title.Status == "Sovereign government")
            ? null : "Svrchovanost původní země není vyřešena.";
    }

    internal string? Obstacle(string parent, string region, long people, long population, out StatusBallot? mandate)
    {
        mandate = null;
        if (_protected?.Contains(region) == true) return "Region je pod kontrolou hráčského státu nebo je již rezervován.";
        if (people < 10000 || population - people < 10000) return "Oběma zemím musí zůstat alespoň 10 000 obyvatel.";
        if (_titles.TryGetValue(region, out var a) && (a.Administrator != parent || a.AccountingAuthority != parent ||
            a.Sovereign != null && a.Sovereign != parent))
            return "Region je pod jinou správou nebo má sporný právní status.";
        if (_contested.Contains(region)) return "V regionu probíhají boje nebo se o něj vede spor.";
        // A reservation pauses the ordinary territorial review. Only a
        // certified, unsuspended mandate for independence can be carried over.
        if (!_ballots.TryGetValue(region, out var ballot)) return null;
        if (ballot.Parent != parent || ballot.Changed > _world.Date ||
            ballot is not { Stage: "Ratified", Interrupted: null, Vote: { } vote } ||
            vote.On > _world.Date || vote.Electorate <= 0 || vote.Yes <= vote.No || vote.Cast * 5 < vote.Electorate * 2 ||
            _world.Date.Year - ballot.Opened.Year >= 4 && ballot.Opened.AddYears(4) <= _world.Date)
            return "Právě se rozhoduje o postavení tohoto regionu.";
        if (ballot.Recipient != null) return "V tomto regionu už bylo schváleno připojení k jiné zemi.";
        mandate = ballot;
        return null;
    }
}

public sealed partial class FoundingMarket
{
    public static IEnumerable<FoundingRegion> Candidates(Scenario opening, WorldState world,
        IReadOnlyDictionary<string, RegionPrice> tariff)
    {
        if (tariff.Count == 0 || world.Security == null) yield break;
        var current = opening.At(world);
        var eligibility = new FoundingEligibility(current, world);
        var countries = world.Countries.ToDictionary(c => c.Id, StringComparer.Ordinal);
        foreach (var parent in current.Countries)
        {
            if (eligibility.ParentObstacle(parent) != null || !countries.TryGetValue(parent.Id, out var c) ||
                c.Institutions?.HasState != true) continue;
            var population = eligibility.Total(parent, c);
            foreach (var region in parent.Regions)
            {
                if (!tariff.TryGetValue(region.Id, out var price) ||
                    eligibility.Obstacle(parent.Id, region.Id, eligibility.People(region), population, out _) != null) continue;
                yield return new(region.Id, region.Name, parent.Id, parent.Name, price.Credits);
            }
        }
    }
}
