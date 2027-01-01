using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record CampaignOptions(string[] Districts, string[] Historic, string[] Occupied, string[] Separable);

public static class CampaignAims
{
    internal const string Annex = "Full annexation", Several = "Selected territories", Historic = "Historic frontiers",
        Surrender = "Unconditional surrender", Overthrow = "Overthrow government", Friendly = "Friendly government",
        Puppet = "Puppet state", Protectorate = "Protectorate", Partition = "Partition", Liberate = "Liberation";

    internal static string? Goal(string? option) => option switch
    {
        "annex" => Annex,
        "territories" => Several,
        "historic" => Historic,
        "surrender" => Surrender,
        "overthrow" => Overthrow,
        "friendly" => Friendly,
        "puppet" => Puppet,
        "protectorate" => Protectorate,
        "partition" => Partition,
        "liberate" => Liberate,
        _ => null
    };

    internal static bool Restricted(CountryState country, string opponent) =>
        country.Mandate?.ExternalDefense == true ||
        country.Settlement is { } status && (status.Kind is Puppet or Protectorate ||
            status.Kind == Friendly && status.Sponsor == opponent && country.GovernmentTerm == status.Term);

    internal static bool Existential(string? goal) => goal is Annex or Puppet or Partition or Surrender;
    internal static bool Political(string? goal) => goal is Overthrow or Friendly or Puppet or Protectorate;

    // Project the same legal geography for the cabinet and the execution-time check.
    public static Dictionary<string, CampaignOptions> Options(Scenario scenario, WorldState world, string actor)
    {
        var security = world.Security!;
        var titles = (security.Administration ?? []).Where(a => a.EffectiveOn <= world.Date).ToDictionary(a => a.RegionId);
        var former = (security.FormerSovereignty ?? []).Where(t => t.Sovereign == actor && t.UntilExclusive <= world.Date)
            .Select(t => t.RegionId).Concat((world.Constitution?.States ?? []).Where(s => s.Parent == actor)
                .SelectMany(s => s.Regions)).ToHashSet();
        var occupations = (security.Occupations ?? []).ToLookup(o => o.Controller);
        var owners = ScenarioIndex.For(scenario).Owners;
        var land = owners.Keys.ToLookup(id => titles.GetValueOrDefault(id)?.Sovereign ?? owners[id]);
        return scenario.Countries.Where(c => c.Id != actor).ToDictionary(c => c.Id, c =>
        {
            var districts = land[c.Id].Order(StringComparer.Ordinal).ToArray();
            var historic = districts.Where(id => former.Contains(id) || owners[id] == actor ||
                titles.GetValueOrDefault(id)?.RecognizedTerritory == actor).ToArray();
            var occupied = occupations[c.Id].Where(o => o.Sovereign != c.Id && o.CessionOn == null)
                .Select(o => o.RegionId).Order(StringComparer.Ordinal).ToArray();
            var separable = districts.Where(id => owners[id] == c.Id && !titles.ContainsKey(id)).ToArray();
            return new CampaignOptions(districts, historic, occupied, separable);
        });
    }

    internal static string? Validate(Scenario scenario, WorldState world, string actor, string enemy, OfficialMotion motion)
    {
        var goal = Goal(motion.Option);
        if (motion.Region != null || motion.WarRegions != null && goal is not (Several or Partition))
            return "Nepřípustný výběr regionů.";
        if (!Options(scenario, world, actor).TryGetValue(enemy, out var map) || map.Districts.Length == 0)
            return "Cílový stát už nemá vlastní území.";
        if (goal == Historic && map.Historic.Length == 0) return "Neexistují doložené dřívější hranice.";
        if (goal == Liberate && map.Occupied.Length == 0) return "Cílový stát neokupuje cizí území.";
        if (goal is not (Several or Partition)) return null;
        var selected = motion.WarRegions ?? [];
        var eligible = goal == Partition ? map.Separable : map.Districts;
        if (selected.Length < (goal == Several ? 2 : 1) || selected.Length >= map.Districts.Length ||
            selected.Distinct().Count() != selected.Length || selected.Any(id => !eligible.Contains(id)))
            return "Vyberte různé regiony cílového státu a ponechte mu alespoň jeden region.";
        if (goal == Partition && (scenario.Countries.Single(c => c.Id == enemy).Regions.Length <= selected.Length ||
            world.Countries.First(c => c.Id == enemy).Development == null))
            return "Tento stát nelze rozdělit.";
        return null;
    }

    internal static WarObjective Create(Scenario scenario, WorldState world, string actor, OfficialMotion motion)
    {
        var goal = Goal(motion.Option)!;
        var map = Options(scenario, world, actor)[motion.Target!];
        var regions = goal switch
        {
            Several or Partition => motion.WarRegions!.Value.ToArray(),
            Historic => map.Historic,
            Liberate => map.Occupied,
            _ => map.Districts
        };
        var targets = regions.OrderByDescending(id => scenario.CapitalRegions?.Contains(id) == true)
            .ThenByDescending(id => ScenarioIndex.For(scenario).Regions[id].Population)
            .ThenBy(id => id, StringComparer.Ordinal).ToImmutableArray();
        return new(goal, targets[0], Existential(goal) ? 100 : Political(goal) ? 90 : 82, 0) { Targets = targets };
    }

    internal static bool Defeated(DisputeState war, string enemy) =>
        war.Surrender is { SignedOn: { } signed, Kind: "Unconditional surrender" } surrender &&
        surrender.Country == enemy && signed >= war.WarSince && (war.PeaceOn == null || signed <= war.PeaceOn);

    internal static WarObjective Evaluate(DisputeState war, SecurityState security, WarObjective goal)
    {
        if (goal.Targets is not { Length: > 0 } targets || war.Initiator is not { } actor) return goal;
        var enemy = actor == war.SideA ? war.SideB : war.SideA;
        var surrendered = Defeated(war, enemy);
        string? next = null;
        var secured = 0;
        var positions = targets.Length > 8 && security.Occupations is { Length: > 8 } troops ?
            troops.ToDictionary(o => o.RegionId) : null;
        foreach (var id in targets)
        {
            var garrison = positions != null ? positions.GetValueOrDefault(id) :
                security.Occupations?.FirstOrDefault(o => o.RegionId == id);
            var held = goal.Goal == Liberate ? garrison == null :
                garrison != null && garrison.Controller == actor && garrison.Sovereign == enemy &&
                garrison.DisputeId == war.Id && garrison.WarId == (war.ActiveWarId ?? war.Id) && !garrison.Disrupted && garrison.WithdrawalOn == null ||
                security.Administration?.Any(a => a.RegionId == id && a.Sovereign == actor && a.Administrator == actor) == true;
            if (held && security.ContestedControl?.Any(r => r.RegionId == id) != true &&
                !WarStrategyCalendar.ContestedObjective(war, id)) secured++;
            else next ??= id;
        }
        var complete = goal.Goal switch
        {
            Surrender or Overthrow or Friendly or Puppet or Protectorate => surrendered,
            Annex or Partition => surrendered && secured == targets.Length,
            _ => secured == targets.Length
        };
        var progress = complete ? 100 : 80d * secured / targets.Length;
        if (complete) next = null;
        return goal.Region == next && goal.Progress == progress ? goal : goal with { Region = next, Progress = progress };
    }

    internal static TerritorialTerm? Term(DisputeState war, SecurityState security, RegionalOccupation area)
    {
        if (war.Initiator != area.Controller || Active(war) is not { Targets: { } targets } goal) return null;
        if (area.DisputeId != war.Id || area.WarId != (war.ActiveWarId ?? war.Id) ||
            area.Sovereign != (war.SideA == war.Initiator ? war.SideB : war.SideA) ||
            !targets.Contains(area.RegionId) || area.Disrupted || area.WithdrawalOn != null ||
            security.ContestedControl?.Any(r => r.RegionId == area.RegionId) == true)
            return TerritorialTerm.ReturnControl;
        var surrender = Defeated(war, area.Sovereign);
        var cede = goal.Goal switch
        {
            Annex => surrender && Evaluate(war, security, goal).Progress == 100,
            Several or Historic => surrender || war.Chronicle?.Strategy?.Accepted == true &&
                Evaluate(war, security, goal).Progress == 100,
            _ => false
        };
        return cede ? TerritorialTerm.Cede : TerritorialTerm.ReturnControl;
    }

    internal static double Resistance(RegionalAdministration a, DateOnly month)
    {
        var days = month.DayNumber - a.EffectiveOn.DayNumber;
        return days < 0 || days >= 3650 ? 0 : a.ResidualResistance * Math.Exp(-days / 1095d);
    }

    internal static WarObjective? Active(DisputeState war) => war.Initiator is { } actor ?
        WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, actor, true)?.Primary : null;
}
