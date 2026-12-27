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

    private struct GradeTotals
    {
        private int total, largestOrder;
        private double power;

        internal void Add(int count, int level, bool purchased)
        {
            total = checked(total + count);
            power += (double)level * count;
            if (purchased) largestOrder = Math.Max(largestOrder, count);
        }

        internal readonly ServiceTechnology Grade(DefenseState force, DateOnly date, EquipmentCategory category,
            EquipmentTechnology profile, int baseline) =>
            ServiceTechnology.For(force, category, total == 0 ? profile.Grade(category) : (int)(power / total),
                date, largestOrder * 2 > total, baseline);
    }

    internal static NavalCapabilities Read(SecurityDefinition rules, DefenseState force, DateOnly date)
    {
        var stock = EquipmentRoster.DetailedAt(rules, force.CountryId, date, force);
        if (force.EquipmentPurchases is { IsEmpty: false })
            stock = [.. stock, .. EquipmentRoster.PurchasesAt(force, date)];
        return FromInventory(rules, force, date, stock);
    }

    internal static NavalCapabilities FromInventory(SecurityDefinition rules, DefenseState force, DateOnly date,
        IReadOnlyList<EquipmentInventoryEntry> stock)
    {
        var id = force.CountryId;
        var opening = rules.EquipmentEstimates?.GetValueOrDefault(id);
        var baseline = opening?.TechBaseline ?? 50;
        var profile = EquipmentTechnology.Opening(id, baseline);
        GradeTotals surface = default, underwater = default, decks = default, aircraft = default;
        int subs = 0, warships = 0, auxiliaries = 0, carriers = 0, recon = 0;
        int combat = 0, support = 0, boats = 0;
        // Tally capabilities and grades together without flattening every entry
        // in the national inventory into a new list for each fleet review.
        void Add(EquipmentInventoryEntry entry, EquipmentType type, int grade, int count)
        {
            switch (entry.Category)
            {
                case EquipmentCategory.SurfaceShips: surface.Add(count, grade, entry.Purchased); break;
                case EquipmentCategory.Submarines: underwater.Add(count, grade, entry.Purchased); break;
                case EquipmentCategory.AircraftCarriers: decks.Add(count, grade, entry.Purchased); break;
                case EquipmentCategory.Aircraft: aircraft.Add(count, grade, entry.Purchased); break;
            }
            checked
            {
                switch (type)
                {
                    case EquipmentType.SurfaceCombatants:
                        warships += count;
                        if (!entry.Purchased) combat += count;
                        break;
                    case EquipmentType.PatrolAndSupportShips:
                        auxiliaries += count;
                        if (!entry.Purchased) support += count;
                        break;
                    case EquipmentType.Submarines:
                        subs += count;
                        if (!entry.Purchased) boats += count;
                        break;
                    case EquipmentType.AircraftCarriers: carriers += count; break;
                    case EquipmentType.ReconnaissanceAircraft: recon += count; break;
                }
            }
        }
        for (var i = 0; i < stock.Count; i++)
        {
            var entry = stock[i];
            if (entry.Groups is { } groups)
            {
                for (var j = 0; j < groups.Count; j++)
                {
                    var g = groups[j];
                    Add(entry, g.Type, g.TechPower, g.ReadyCount ?? g.Count);
                }
            }
            else if (entry.Type is { } type && entry.Count is { } total)
                Add(entry, type, entry.Level ?? profile.Grade(entry.Category), total);
        }
        // Generic deliveries and captured hulls do not acquire a nuclear or specialist role.
        var mix = opening?.Fleet ?? FleetMix.Conventional;
        combat = Math.Min(combat, (opening?.Warships ?? 0) - (opening?.AircraftCarriers ?? 0));
        support = Math.Min(support, (opening?.SurfaceFleet ?? 0) - (opening?.Warships ?? 0));
        boats = Math.Min(boats, opening?.Submarines ?? 0);
        var fleet = mix.Available(combat, support, boats);
        double patrol = 0;
        if (recon > 0 && (warships > 0 || subs > 0))
        {
            var dedicated = opening?.Airframes != null;
            var air = AirSupport.From(force, date, profile.Air, stock, dedicated);
            patrol = Math.Min(Math.Max(0, recon - (dedicated ? 0 : air.Warning) - air.Jammers) * .22, (warships + subs) * .24)
                * aircraft.Grade(force, date, EquipmentCategory.Aircraft, profile, baseline).Availability;
        }
        return new(fleet.Corvettes + warships - combat, fleet.Frigates, fleet.Destroyers, fleet.Cruisers,
            fleet.Replenishment, fleet.Sweepers, fleet.Patrol + auxiliaries - support,
            fleet.Diesel + subs - boats, fleet.NuclearAttack, fleet.Strategic, fleet.CoastalSubs,
            carriers, patrol, surface.Grade(force, date, EquipmentCategory.SurfaceShips, profile, baseline),
            underwater.Grade(force, date, EquipmentCategory.Submarines, profile, baseline),
            decks.Grade(force, date, EquipmentCategory.AircraftCarriers, profile, baseline),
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
