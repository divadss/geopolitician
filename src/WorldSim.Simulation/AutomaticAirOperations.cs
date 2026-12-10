using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class AutomaticAirOperations(Scenario scenario, SecurityDefinition rules)
{
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly Dictionary<string, DefenseDefinition> _inventories = rules.Defense.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
    private readonly HashSet<string> _impactRegions = (rules.CivilianImpacts ?? []).Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
    private readonly Dictionary<(string Country, string Region), RegionalAirDefense> _defenses =
        (rules.AirDefenses ?? []).ToDictionary(item => (item.CountryId, item.RegionId));

    public SecurityState Advance(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var controllers = ArmyFormations.Controllers(state);
        var formations = state.Defense.Where(item => item.Composition is not null).ToDictionary(item => item.CountryId,
            item => item.Composition!, StringComparer.Ordinal);
        var history = (state.StrategicHistory ?? []).ToBuilder();
        var lastRaids = history.Where(item => item.Incident.Kind == StrategicIncidentKind.Bombardment)
            .GroupBy(item => item.Incident.CountryId, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Max(item => item.Incident.On), StringComparer.Ordinal);

        foreach (var dispute in state.Disputes.Where(item => item.WarSince is not null && item.PeaceOn is null &&
            item.DomesticOpposition is null))
        {
            foreach (var battle in dispute.Battles.Where(item => item is
                { ActiveDays: >= 2, Suspended: false, ClosedOn: null, CeasefireUntil: null } && _impactRegions.Contains(item.RegionId)))
            {
                var defender = controllers.GetValueOrDefault(battle.RegionId, _owners[battle.RegionId]);
                var attacker = defender == dispute.SideA ? dispute.SideB : dispute.SideA;
                if (defender != dispute.SideA && defender != dispute.SideB ||
                    lastRaids.TryGetValue(attacker, out var previous) && date.DayNumber - previous.DayNumber < 7 ||
                    AirStrength(attacker, battle.Id) is not { } air) continue;

                var defense = _defenses.GetValueOrDefault((defender, battle.RegionId));
                var groundScore = defense is null ? 0 : defense.Level * Math.Min(1, defense.Systems / 4d);
                var fighterScore = (AirStrength(defender, battle.Id)?.Level ?? 0) / 4;
                var defenseLevel = (int)Math.Round(Math.Min(100, groundScore + fighterScore));
                // These scores govern outcomes in the fictional scenario's abstract air contest.
                var committed = (int)Math.Min(4, air.Count);
                var opposition = defenseLevel == 0 ? 0 : Math.Clamp((defenseLevel + 50 - air.Level) / 100, 0, 1);
                var outcome = new AirRaidOutcome(committed, (int)Math.Round(committed * opposition, MidpointRounding.AwayFromZero),
                    defenseLevel);
                var id = FormattableString.Invariant($"air-raid-{battle.Id}-{attacker}-{date:yyyy-MM-dd}");
                var incident = new StrategicIncident(id, date, dispute.Id, attacker, battle.RegionId, StrategicIncidentKind.Bombardment);
                var title = outcome.Reached == 0 ? "Air raid intercepted" : "Air raid";
                var description = FormattableString.Invariant($"{outcome.Intercepted} of {outcome.Committed} aircraft were turned back.");
                history.Add(new(incident, id, outcome));
                events.Add(new(id, "fictional_bombardment", date, attacker, battle.RegionId, title, description, null));
                lastRaids[attacker] = date;
            }
        }

        return history.Count == (state.StrategicHistory?.Length ?? 0) ? state : state with { StrategicHistory = history.ToImmutable() };

        (long Count, double Level)? AirStrength(string country, string battle)
        {
            if (!formations.TryGetValue(country, out var composition)) return null;
            var mission = ArmyFormations.For(composition).FirstOrDefault(item => item is
                { Branch: MilitaryBranch.Air, Movement: null, Personnel: > 0 } &&
                item.Mission?.BattleId == battle);
            if (mission is null || !ArmyFormations.Stationable(scenario, _owners, controllers, country, date).Contains(mission.RegionId))
                return null;
            var inventory = EquipmentRoster.At(rules, _inventories.GetValueOrDefault(country), date);
            var aircraft = EquipmentRoster.ForRegion(inventory, composition, mission.RegionId)
                .Where(item => item is { Category: EquipmentCategory.Aircraft, Count: > 0, Level: not null }).ToArray();
            var count = aircraft.Sum(item => (long)item.Count.GetValueOrDefault());
            return count > 0 ? (count, aircraft.Sum(item => (double)item.Count.GetValueOrDefault() * item.Level.GetValueOrDefault()) / count) : null;
        }
    }
}
