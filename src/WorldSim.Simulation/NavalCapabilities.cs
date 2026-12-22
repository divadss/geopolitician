using WorldSim.Core;

namespace WorldSim.Simulation;

internal enum CarrierClass { Light, Medium, Heavy }

internal readonly record struct CarrierCapability(CarrierClass Class, double NuclearShare, int Capacity, double Tempo)
{
    internal static CarrierCapability For(string id, int grade)
    {
        var type = id switch
        {
            "USA" => CarrierClass.Heavy,
            "GBR" => CarrierClass.Light,
            "ITA" or "ESP" or "BRA" or "THA" => CarrierClass.Light,
            "FRA" or "IND" or "RUS" or "CHN" => CarrierClass.Medium,
            _ => grade >= 88 ? CarrierClass.Heavy : grade >= 60 ? CarrierClass.Medium : CarrierClass.Light
        };
        // Nine nuclear and three conventional US decks at the opening. Use the
        // aggregate share, preserving mixed propulsion without individual ships.
        var nuclear = id == "USA" ? .75 : 0;
        var capacity = type switch { CarrierClass.Heavy => 56, CarrierClass.Medium => 32, _ => 16 };
        return new(type, nuclear, capacity, (.29 + grade * .003) * (.86 + .14 * nuclear));
    }
}

// Integer partitions of the ready inventory. Patrol craft, auxiliaries and ballistic
// submarines never double as surface combatants or attack submarines.
internal readonly record struct NavalCapabilities(int Corvettes, int Frigates, int Destroyers, int Cruisers,
    int Replenishment, int Sweepers, int Patrol, int Diesel, int NuclearAttack, int Strategic, int CoastalSubs,
    int Carriers, double PatrolAircraft, ServiceTechnology Ships, ServiceTechnology Subs, ServiceTechnology Decks)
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
        var strategic = Math.Min(subs, id switch
        {
            "USA" => 18,
            "RUS" => 12,
            "FRA" or "GBR" => 4,
            "CHN" => 1,
            _ => 0
        });
        var remaining = subs - strategic;
        var attack = id switch
        {
            "USA" or "GBR" => remaining,
            "FRA" => Math.Min(6, remaining),
            "RUS" => remaining * 2 / 3,
            "CHN" => Math.Min(5, remaining),
            _ => 0
        };
        var small = id switch
        {
            "PRK" => remaining * 3 / 4,
            "KOR" => remaining / 3,
            "HRV" => remaining,
            _ => 0
        };
        var warships = Count(EquipmentType.SurfaceCombatants);
        var auxiliaries = Count(EquipmentType.PatrolAndSupportShips);
        var ocean = id is "USA" or "GBR" or "FRA" or "RUS" or "JPN";
        var coastal = id is "PRK" or "IRN" || profile.Surface < 40;
        // The broad warship count includes fast attack and patrol craft. Never turn
        // every small coastal craft into an ocean combatant.
        var smallCombatants = warships * (id switch
        {
            "PRK" => 96,
            "IRN" => 88,
            "USA" => 0,
            "RUS" => 72,
            "CHN" => 68,
            "JPN" => 8,
            "GBR" or "FRA" => 58,
            _ => coastal ? 75 : 40
        }) / 100;
        warships -= smallCombatants;
        // Scale the mix to surviving combatants instead of protecting all cruisers until last.
        var cruisers = id == "USA" ? (int)Math.Round(warships * (27d / 116)) : id == "RUS" ? Math.Min(warships, 6) : 0;
        var destroyers = id == "USA" ? (int)Math.Round(warships * (52d / 116)) :
            (warships - cruisers) * (ocean ? 42 : coastal ? 0 : 12) / 100;
        var frigates = (warships - cruisers - destroyers) * (id == "USA" ? 100 : ocean ? 65 : coastal ? 4 : 42) / 100;
        var supply = auxiliaries * (ocean ? 6 : coastal ? 0 : 2) / 100;
        var sweepers = auxiliaries / 14;
        var recon = Count(EquipmentType.ReconnaissanceAircraft);
        var air = AirSupport.For(force, date, profile.Air, 0, recon);
        var patrol = Math.Min(Math.Max(0, recon - air.Warning - air.Jammers) * .22, (warships + subs) * .24);
        return new(warships - frigates - destroyers - cruisers, frigates, destroyers, cruisers, supply, sweepers,
            auxiliaries - supply - sweepers + smallCombatants, remaining - small - attack, attack, strategic, small,
            Count(EquipmentType.AircraftCarriers), patrol * Grade(EquipmentCategory.Aircraft).Availability,
            Grade(EquipmentCategory.SurfaceShips), Grade(EquipmentCategory.Submarines), Grade(EquipmentCategory.AircraftCarriers));
    }
}

// A read-only view calculated from the same surviving cohorts as the combat calendar.
public sealed record FleetReadiness(int Corvettes, int Frigates, int Destroyers, int Cruisers, int Replenishment,
    int Sweepers, int Patrol, int Diesel, int NuclearAttack, int Strategic, int CoastalSubs, int Carriers,
    string? CarrierType, int DeckCapacity, double Mines, double Interdiction)
{
    public static FleetReadiness? At(SecurityDefinition rules, DefenseState force, DateOnly date)
    {
        if (force.Composition?.Services.Any(s => s.Plan.Branch == MilitaryBranch.Navy && s.Plan.Personnel > 0) != true)
            return null;
        var fleet = NavalCapabilities.Read(rules, force, date);
        var grade = EquipmentTechnology.Opening(force.CountryId, rules.EquipmentEstimates?.GetValueOrDefault(force.CountryId)?.TechBaseline ?? 50).Deck;
        var deck = CarrierCapability.For(force.CountryId, grade);
        return new(fleet.Corvettes, fleet.Frigates, fleet.Destroyers, fleet.Cruisers, fleet.Replenishment,
            fleet.Sweepers, fleet.Patrol, fleet.Diesel, fleet.NuclearAttack, fleet.Strategic, fleet.CoastalSubs,
            fleet.Carriers, fleet.Carriers == 0 ? null : deck.Class.ToString(), fleet.Carriers * deck.Capacity,
            force.Approaches?.Mines ?? 0, force.Approaches?.Interdiction ?? 0);
    }
}
