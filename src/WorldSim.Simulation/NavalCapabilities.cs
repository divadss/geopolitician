using WorldSim.Core;

namespace WorldSim.Simulation;

internal enum CarrierClass { Light, Medium, Heavy }

internal readonly record struct CarrierCapability(CarrierClass Class, double NuclearShare, int Capacity, double Tempo)
{
    internal static CarrierCapability For(SecurityDefinition rules, string id, int grade)
    {
        var stock = rules.EquipmentEstimates?.GetValueOrDefault(id);
        var decks = stock?.AircraftCarriers ?? 0;
        var mix = stock?.Fleet;
        var capacity = decks > 0 && mix != null ? mix.DeckSlots / decks :
            grade >= 88 ? 56 : grade >= 60 ? 32 : 16;
        var type = capacity > 40 ? CarrierClass.Heavy : capacity > 20 ? CarrierClass.Medium : CarrierClass.Light;
        var nuclear = decks > 0 && mix != null ? (double)mix.NuclearCarriers / decks : 0;
        return new(type, nuclear, capacity, (.29 + grade * .003) * (.86 + .14 * nuclear));
    }
}

// Integer partitions of the ready inventory. Patrol craft, auxiliaries and ballistic
// submarines never double as surface combatants or attack submarines.
internal readonly record struct NavalCapabilities(int Corvettes, int Frigates, int Destroyers, int Cruisers,
    int Replenishment, int Sweepers, int Patrol, int Diesel, int NuclearAttack, int Strategic, int CoastalSubs,
    int Carriers, double PatrolAircraft, ServiceTechnology Ships, ServiceTechnology Subs, ServiceTechnology Decks,
    int Landing = 0, int Auxiliary = 0)
{
    internal int Combatants => Corvettes + Frigates + Destroyers + Cruisers;
    internal int AttackSubs => Diesel + NuclearAttack + CoastalSubs;
    internal double Endurance => Math.Clamp((Replenishment * 12d + Destroyers + Cruisers * 2) /
        Math.Max(1, Combatants), 0, 1) * Ships.Availability;
    internal double Defence => (Frigates * .55 + Destroyers + Cruisers * 1.4) * Ships.Sensors * Ships.Availability;
    internal double Escorts => Carriers == 0 ? 0 : Math.Clamp(Defence / (Carriers * 4), 0, 1);
    internal double ConvoyEscort => Math.Clamp((Frigates + .8 * Destroyers + .4 * Corvettes) *
        Ships.Sensors * Ships.Availability / Math.Max(4, 4 + Patrol * .03 + Carriers * 2), 0, 1);
    internal double Shore => (Corvettes + Patrol * .15) * Ships.Weapons * Ships.Availability;
    internal double Detection => (Frigates + .65 * Destroyers + .25 * Corvettes + .45 * NuclearAttack +
        1.6 * PatrolAircraft) * Ships.Sensors * Ships.Training * Ships.Availability;
    internal double Quiet => Math.Clamp(.15 + .63 * Subs.Power + .12 * Subs.Training, 0, .95);
    internal double Sweep => Sweepers * Ships.Sensors * Ships.Availability;
    internal double SecondStrike => Math.Clamp(Strategic * Subs.Availability * Quiet * .38, 0, .95);

    internal double Underwater(bool home) => (NuclearAttack + Diesel * (home ? 1.1 : .18 * Endurance) +
        (home ? CoastalSubs * .76 : 0)) * Subs.Availability * (.25 + Subs.Weapons) * Quiet;
    internal double Screening(NavalCapabilities enemy) =>
        Math.Clamp(Detection / (Detection + 5 + enemy.AttackSubs * enemy.Quiet * .7), 0, .95);
    internal double Surface(bool home) => ((home ? 1 : .25) * Corvettes + Frigates * 1.45 +
        Destroyers * 2.45 + Cruisers * 3.2 + Patrol * (home ? .08 : .01)) *
        (.28 + Ships.Power) * Ships.Availability * (home ? 1 : .42 + .58 * Endurance);
    internal double Control(bool home) => Math.Sqrt(Math.Max(0, Surface(home) + Underwater(home) * 2 +
        Carriers * (2 + 5 * Escorts) * Decks.Power * Decks.Availability + (home ? Shore : 0)));

    internal static NavalCapabilities Read(SecurityDefinition rules, DefenseState force, DateOnly date)
    {
        var id = force.CountryId;
        var stock = EquipmentRoster.DetailedAt(rules, id, date, force).Concat(EquipmentRoster.PurchasesAt(force, date)).ToArray();
        var baseline = rules.EquipmentEstimates?.GetValueOrDefault(id)?.TechBaseline ?? 50;
        var profile = EquipmentTechnology.Opening(id, baseline);
        var groups = stock.SelectMany(e => (e.Groups ?? (e.Type is { } type && e.Count is { } total
            ? new EquipmentTechGroup[] { new(type, total, e.Level ?? profile.Grade(e.Category)) } : [])).Select(g =>
            (e.Category, e.Purchased, g.Type, g.TechPower, Count: g.ReadyCount ?? g.Count))).ToArray();
        ServiceTechnology Grade(EquipmentCategory category)
        {
            var lots = groups.Where(g => g.Category == category).ToArray();
            var count = lots.Sum(g => g.Count);
            var grade = count == 0 ? profile.Grade(category) : (int)(lots.Sum(g => (double)g.TechPower * g.Count) / count);
            return ServiceTechnology.For(force, category, grade, date, lots.Any(l => l.Purchased && l.Count * 2 > count), baseline);
        }
        int Count(EquipmentType type) => groups.Where(g => g.Type == type).Sum(g => g.Count);
        var subs = Count(EquipmentType.Submarines);
        var warships = Count(EquipmentType.SurfaceCombatants);
        var auxiliaries = Count(EquipmentType.PatrolAndSupportShips);
        // Generic deliveries and captured hulls do not acquire a nuclear or specialist role.
        var opening = rules.EquipmentEstimates?.GetValueOrDefault(id);
        var mix = opening?.Fleet ?? FleetMix.Conventional;
        int Original(EquipmentType type, int limit) =>
            Math.Min(limit, groups.Where(g => !g.Purchased && g.Type == type).Sum(g => g.Count));
        var combat = Original(EquipmentType.SurfaceCombatants, (opening?.Warships ?? 0) - (opening?.AircraftCarriers ?? 0));
        var support = Original(EquipmentType.PatrolAndSupportShips, (opening?.SurfaceFleet ?? 0) - (opening?.Warships ?? 0));
        var boats = Original(EquipmentType.Submarines, opening?.Submarines ?? 0);
        var fleet = mix.Available(combat, support, boats);
        var recon = Count(EquipmentType.ReconnaissanceAircraft);
        var dedicated = rules.EquipmentEstimates?.GetValueOrDefault(id)?.Airframes != null;
        var air = AirSupport.From(force, date, profile.Air, stock, dedicated);
        var patrol = Math.Min(Math.Max(0, recon - (dedicated ? 0 : air.Warning) - air.Jammers) * .22, (warships + subs) * .24);
        return new(fleet.Corvettes + warships - combat, fleet.Frigates, fleet.Destroyers, fleet.Cruisers,
            fleet.Replenishment, fleet.Sweepers, fleet.Patrol + auxiliaries - support,
            fleet.Diesel + subs - boats, fleet.NuclearAttack, fleet.Strategic, fleet.CoastalSubs,
            Count(EquipmentType.AircraftCarriers), patrol * Grade(EquipmentCategory.Aircraft).Availability,
            Grade(EquipmentCategory.SurfaceShips), Grade(EquipmentCategory.Submarines), Grade(EquipmentCategory.AircraftCarriers),
            fleet.Landing, fleet.Auxiliary);
    }
}

// A read-only view calculated from the same surviving cohorts as the combat calendar.
public sealed record FleetReadiness(int Corvettes, int Frigates, int Destroyers, int Cruisers, int Replenishment,
    int Sweepers, int Patrol, int Diesel, int NuclearAttack, int Strategic, int CoastalSubs, int Carriers,
    string? CarrierType, int DeckCapacity, double Mines, double Interdiction, int Landing, int Auxiliary)
{
    public static FleetReadiness? At(SecurityDefinition rules, DefenseState force, DateOnly date)
    {
        if (force.Composition?.Services.Any(s => s.Plan.Branch == MilitaryBranch.Navy && s.Plan.Personnel > 0) != true)
            return null;
        var fleet = NavalCapabilities.Read(rules, force, date);
        var grade = EquipmentTechnology.Opening(force.CountryId, rules.EquipmentEstimates?.GetValueOrDefault(force.CountryId)?.TechBaseline ?? 50).Deck;
        var deck = CarrierCapability.For(rules, force.CountryId, grade);
        return new(fleet.Corvettes, fleet.Frigates, fleet.Destroyers, fleet.Cruisers, fleet.Replenishment,
            fleet.Sweepers, fleet.Patrol, fleet.Diesel, fleet.NuclearAttack, fleet.Strategic, fleet.CoastalSubs,
            fleet.Carriers, fleet.Carriers == 0 ? null : deck.Class.ToString(), fleet.Carriers * deck.Capacity,
            force.Approaches?.Mines ?? 0, force.Approaches?.Interdiction ?? 0, fleet.Landing, fleet.Auxiliary);
    }
}
