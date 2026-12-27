using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class CarrierAviation(Scenario scenario, SecurityDefinition rules)
{
    // Restrict daily inventory work to countries with a carrier in the scenario or a delivery.
    private readonly HashSet<string> _owners = (rules.EquipmentEstimates ?? new Dictionary<string, EquipmentEstimate>())
        .Where(p => p.Value.AircraftCarriers > 0).Select(p => p.Key)
        .Concat((rules.NavalInventories ?? []).Where(n => n.AircraftCarriers > 0).Select(n => n.CountryId))
        .Concat(rules.Defense.Where(d => d.Equipment?.Any(e => e.Category == EquipmentCategory.AircraftCarriers) == true)
            .Select(d => d.CountryId))
        .Concat((rules.EquipmentModelInventories ?? []).Where(m => m.Category == EquipmentCategory.AircraftCarriers)
            .Select(m => m.CountryId)).ToHashSet(StringComparer.Ordinal);

    private readonly Dictionary<string, string[]> _areas = FlightAreas(rules.FormationNetwork);

    private static Dictionary<string, string[]> FlightAreas(FormationNetwork? network)
    {
        var sea = (network?.SeaRegions ?? []).Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        return (network?.Links ?? []).Where(l => l.SeaCrossing)
            .SelectMany(l => new[] { (From: l.From, To: l.To), (From: l.To, To: l.From) })
            .Where(l => sea.Contains(l.To)).GroupBy(l => l.From)
            .ToDictionary(g => g.Key, g => g.Select(l => l.To).Distinct().Order(StringComparer.Ordinal).ToArray());
    }

    public SecurityState Update(SecurityState state, DateOnly date, bool advance = false)
    {
        ImmutableArray<DefenseState>.Builder? updated = null;
        foreach (var (index, force) in state.Defense.Index())
        {
            if (force.Composition is not { } roster || (roster.CarrierAirGroups == null && !_owners.Contains(force.CountryId)
                && force.EquipmentPurchases?.Any(p => p.Type == EquipmentType.AircraftCarriers) != true)) continue;
            var before = roster.CarrierAirGroups ?? [];
            var groups = Assign(force, roster, date, advance);
            if (groups.SequenceEqual(before)) continue;
            updated ??= state.Defense.ToBuilder();
            updated[index] = force with { Composition = roster with { CarrierAirGroups = groups.IsEmpty ? null : groups } };
        }
        return updated == null ? state : state with { Defense = updated.MoveToImmutable() };
    }

    private ImmutableArray<CarrierAirGroup> Assign(DefenseState force, MilitaryCompositionState roster, DateOnly date, bool advance)
    {
        var inventory = EquipmentRoster.DetailedAt(rules, force.CountryId, date, force);
        var ships = inventory.Where(e => e.Category == EquipmentCategory.AircraftCarriers).ToArray();
        var previous = roster.CarrierAirGroups ?? [];
        var slots = new List<ArmyFormation>();
        var navy = ArmyFormations.For(roster).Where(f => f.Branch == MilitaryBranch.Navy && f.Personnel > 0)
            .OrderBy(f => f.Id, StringComparer.Ordinal).ToArray();
        static int ReadyHulls(IEnumerable<EquipmentInventoryEntry> stock) =>
            stock.Where(e => e.Category == EquipmentCategory.AircraftCarriers)
                .Sum(e => e.Groups?.Sum(EquipmentRoster.Serviceable) ?? e.Count ?? 0);
        var ready = ReadyHulls(ships.Concat(EquipmentRoster.PurchasesAt(force, date)));
        if (ready == 0) return [];
        var carriers = EquipmentRoster.ByRegion(ships, roster, EquipmentCategory.AircraftCarriers);
        foreach (var area in navy.GroupBy(f => f.RegionId))
        {
            var count = ReadyHulls(carriers(area.Key).Concat(EquipmentRoster.PurchasesAt(force, date, area.Key)));
            var formations = area.ToArray();
            for (var i = 0; i < count && slots.Count < ready; i++) slots.Add(formations[i % formations.Length]);
        }
        if (slots.Count == 0) return [];

        // A game allocation from the existing fighter pool, shared evenly across ships.
        var grade = EquipmentTechnology.Opening(force.CountryId, rules.EquipmentEstimates?.GetValueOrDefault(force.CountryId)?.TechBaseline ?? 50).Deck;
        var type = CarrierCapability.For(rules, force.CountryId, grade);
        var fighters = Math.Min(type.Capacity * slots.Count, (inventory.Sum(EquipmentRoster.Fighters) + 4) / 5);
        fighters = Math.Min(fighters, inventory.Sum(EquipmentRoster.ReadyFighters));
        if (scenario.OpeningDeckAircraft?.GetValueOrDefault(force.CountryId) is > 0 and var compatible)
        {
            // Deck qualifications survive only with investment and ready aircraft.
            var qualified = (int)Math.Floor(compatible * Math.Clamp(force.Readiness / 35, 0, 1)
                + (force.Refits?.Navy ?? 0) * (force.Refits?.Air ?? 0) / 30);
            fighters = Math.Min(fighters, qualified);
        }
        var assigned = new ArmyFormation?[slots.Count];
        foreach (var group in previous.Where(g => g.Ship <= assigned.Length))
        {
            var index = slots.FindIndex(f => f.Id == group.FormationId);
            if (index < 0) continue;
            assigned[group.Ship - 1] = slots[index];
            slots.RemoveAt(index);
        }
        var result = ImmutableArray.CreateBuilder<CarrierAirGroup>(assigned.Length);
        var next = 0;
        for (var ship = 1; ship <= assigned.Length; ship++)
        {
            var formation = assigned[ship - 1] ?? slots[next++];
            var prior = ship <= previous.Length ? previous[ship - 1] : null;
            var count = fighters / assigned.Length + (ship <= fighters % assigned.Length ? 1 : 0);
            var group = (prior ?? new(ship, formation.Id, count)) with { FormationId = formation.Id, Fighters = count };
            if (group.Flight is { } flight && flight.Count > count)
                group = group with { Flight = count == 0 ? null : flight with { Count = count } };
            result.Add(advance ? Step(group, formation, date, force.Governance?.CanContinue != false, type) : group);
        }
        return result.MoveToImmutable();
    }

    private CarrierAirGroup Step(CarrierAirGroup group, ArmyFormation ship, DateOnly date, bool active, CarrierCapability type)
    {
        if (group.Flight is { } flight)
        {
            var days = date.DayNumber - flight.Departed.DayNumber;
            if (days < 1) return group;
            if (days == 1) return group with { Flight = flight with { Returning = true } };
            // The formation can have moved since departure. Rejoin by ship identity.
            return group with { Flight = null, CompletedFlights = group.CompletedFlights + 1, LastReturn = date };
        }
        // A carrier can launch while under way. Its crew must still be on duty.
        if (!active || group.Fighters == 0 || !StrikeOperations.OnDuty(ship, date)) return group;
        var day = date.DayNumber - scenario.Start.DayNumber;
        if ((day + group.Ship - 2) % (int)Math.Round(7 - 2 * type.NuclearShare) != 0 && ship.Movement?.StartedOn != date) return group;
        if (!_areas.TryGetValue(ship.RegionId, out var areas)) return group;
        var area = areas[group.CompletedFlights % areas.Length];
        return group with { Flight = new(Math.Max(1, (int)(type.Tempo * group.Fighters)), area, date) };
    }
}
