using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class AutomaticAirOperations(Scenario scenario, SecurityDefinition rules)
{
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    private readonly HashSet<string> _impactRegions = (rules.CivilianImpacts ?? []).Select(item => item.RegionId).ToHashSet(StringComparer.Ordinal);
    private readonly Dictionary<(string Country, string Region), RegionalAirDefense> _defenses =
        (rules.AirDefenses ?? []).ToDictionary(item => (item.CountryId, item.RegionId));

    public SecurityState Advance(SecurityState state, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var active = state.Disputes.Where(item => item.WarSince is not null && item.PeaceOn is null &&
            item.DomesticOpposition is null && item.Battles.Any(CanBomb)).ToArray();
        if (active.Length == 0) return state;
        var controllers = ArmyFormations.Controllers(state);
        var forces = state.Defense.ToDictionary(item => item.CountryId, StringComparer.Ordinal);
        var history = state.StrategicHistory ?? [];
        var raids = ImmutableArray.CreateBuilder<StrategicIncidentRecord>();
        var recentAttackers = history.Reverse().TakeWhile(item => date.DayNumber - item.Incident.On.DayNumber < 7)
            .Where(item => item.Incident.Kind == StrategicIncidentKind.Bombardment)
            .Select(item => item.Incident.CountryId).ToHashSet(StringComparer.Ordinal);

        foreach (var dispute in active)
        {
            foreach (var battle in dispute.Battles.Where(CanBomb))
            {
                var defender = controllers.GetValueOrDefault(battle.RegionId, _owners[battle.RegionId]);
                var attacker = defender == dispute.SideA ? dispute.SideB : dispute.SideA;
                if (defender != dispute.SideA && defender != dispute.SideB ||
                    recentAttackers.Contains(attacker) ||
                    !forces.TryGetValue(attacker, out var attackingForce) || attackingForce.Composition is not { } aviation ||
                    attackingForce.Governance?.CanContinue == false) continue;
                var mission = ArmyFormations.For(aviation).FirstOrDefault(item =>
                    item is { Branch: MilitaryBranch.Air, Movement: null, Personnel: > 0 } && item.Mission?.BattleId == battle.Id);
                if (mission is null || !ArmyFormations.Stationable(scenario, _owners, controllers, attacker, date).Contains(mission.RegionId))
                    continue;
                var bombers = Aircraft(attackingForce, mission.RegionId, EquipmentType.Bombers)
                    .OrderByDescending(item => item.TechPower).SelectMany(item => Enumerable.Repeat(item, Math.Min(4, item.Count)))
                    .Take(4).ToArray();
                if (bombers.Length == 0) continue;

                var id = FormattableString.Invariant($"air-raid-{battle.Id}-{attacker}-{date:yyyy-MM-dd}");
                var (outcome, lost) = InterceptionModel.Resolve(id, bombers.Select(item => item.TechPower).ToArray(),
                    Defenses(defender, battle.RegionId));
                if (outcome.Intercepted > 0)
                {
                    var losses = (attackingForce.AircraftLosses ?? []).ToBuilder();
                    foreach (var group in bombers.Where((_, index) => lost[index]).GroupBy(item => (item.TechPower, item.Model, item.Purchased)))
                        losses.Add(new(date, mission.RegionId, EquipmentType.Bombers, group.Key.TechPower, group.Key.Model,
                            group.Key.Purchased, group.Count()));
                    forces[attacker] = attackingForce with { AircraftLosses = losses.ToImmutable() };
                }
                var incident = new StrategicIncident(id, date, dispute.Id, attacker, battle.RegionId, StrategicIncidentKind.Bombardment);
                var title = outcome.Reached == 0 ? "Air raid intercepted" : "Air raid";
                var description = FormattableString.Invariant(
                    $"{outcome.Intercepted} of {outcome.Committed} aircraft were shot down. {outcome.Reached} reached the region.");
                raids.Add(new(incident, id, outcome));
                var type = scenario.Map == "fiction" ? "fictional_bombardment" : "air_raid";
                events.Add(new(id, type, date, attacker, battle.RegionId, title, description, null));
                recentAttackers.Add(attacker);
            }
        }

        return raids.Count == 0 ? state : state with
        {
            StrategicHistory = history.AddRange(raids),
            Defense = [.. state.Defense.Select(item => forces[item.CountryId])]
        };

        bool CanBomb(BattleState battle) => battle is
        { ActiveDays: >= 2, Suspended: false, ClosedOn: null, CeasefireUntil: null } && _impactRegions.Contains(battle.RegionId);

        IEnumerable<InterceptionLayer> Defenses(string owner, string region)
        {
            if (_defenses.GetValueOrDefault((owner, region)) is { Systems: > 0 } ground)
                yield return new(region, InterceptionSource.AirDefense, ground.Level, ground.Systems);
            if (!forces.TryGetValue(owner, out var force) || force.Governance?.CanContinue == false ||
                force.Composition is not { } composition || !ArmyFormations.For(composition).Any(item =>
                    item is { Branch: MilitaryBranch.Air, Movement: null, Personnel: > 0 } && item.RegionId == region)) yield break;
            foreach (var group in Aircraft(force, region, EquipmentType.Fighters).GroupBy(item => item.TechPower).OrderByDescending(item => item.Key))
                yield return new(region, InterceptionSource.Fighters, group.Key, group.Sum(item => item.Count));
        }

        IEnumerable<AircraftGroup> Aircraft(DefenseState force, string region, EquipmentType type)
        {
            if (force.Composition is not { } composition) yield break;
            var national = EquipmentRoster.DetailedAt(rules, force.CountryId, date, force);
            foreach (var entry in EquipmentRoster.ForRegion(national, composition, region)
                .Concat(EquipmentRoster.PurchasesAt(force, date, region)).Where(entry => entry.Category == EquipmentCategory.Aircraft))
            {
                if (entry.Groups is { } groups)
                    foreach (var group in groups.Where(group => group.Type == type && (group.ReadyCount ?? group.Count) > 0))
                        yield return new(group.ReadyCount ?? group.Count, group.TechPower, entry.Model, entry.Purchased);
                else if (entry.Type == type && entry is { Count: > 0, Level: { } level })
                    yield return new(entry.Count.Value, level, entry.Model, entry.Purchased);
            }
        }
    }

    private readonly record struct AircraftGroup(int Count, int TechPower, string? Model, bool Purchased);
}
