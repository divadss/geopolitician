using WorldSim.Core;

namespace WorldSim.Simulation;

// Adoption describes a capability class, not an inventory of individual weapons.
// Readiness limits use of equipment delivered through domestic production or imports.
internal readonly record struct AirCapabilities(double Recon, double Armed, double Loitering, double Electronic,
    bool Multirole)
{
    internal static AirCapabilities For(DefenseState force, DateOnly date, double technology)
    {
        var modern = Math.Clamp(technology, 0, 1);
        var ready = Math.Clamp(force.Readiness / 100, 0, 1);
        var industry = Math.Clamp(force.Stores?.Conversion ?? .25, 0, 1);
        var maturity = .45 * modern + .35 * ready + .20 * industry;
        var budget = force.ApprovedMonthlyBudget ?? 0;
        var support = budget <= 0 ? 0 : Math.Min(1, .2 + Math.Sqrt(budget / 600)) *
            (force.Stores?.Availability ?? 1);
        var equipment = ServiceTechnology.For(force, EquipmentCategory.Aircraft, (int)(100 * modern), date);
        var research = Math.Clamp((force.Refits?.Air ?? 0) / 12d, 0, 1);
        var production = research * (.35 + .65 * industry);
        var licensed = research * equipment.Imported * equipment.Availability;
        var integration = Math.Max(production, licensed) * (.55 + .45 * equipment.Training);
        var recon = Math.Clamp(2 * (modern - .65) + integration, 0, 1);
        var armed = Math.Clamp(1.7 * integration + .65 * (modern - .95) - .035, 0, 1);
        var loitering = Math.Clamp(1.9 * integration + .5 * (modern - .90) - .18, 0, 1);
        var electronics = modern * (.44 + .56 * integration);
        return new(recon * support * maturity, armed * support * maturity, loitering * support * maturity,
            electronics * support, modern >= .45 && equipment.Training > .25);
    }

    // A sustained strike-only allowance at full effort. Support flights,
    // interceptions and escorts still draw on the common rotation pool.
    internal static int StrikeAllowance(int planes, double effort, double readiness) =>
        (int)Math.Ceiling(planes * (.035 + .100 * Math.Clamp(effort, 0, 1)) * Math.Clamp(readiness, 0, 1));

    internal static double Range(StrikePlatform platform, int level, bool tankers)
    {
        var radius = platform switch
        {
            StrikePlatform.Bomber => 1400 + 51 * level,
            StrikePlatform.Multirole => 450 + 12 * level,
            StrikePlatform.Fighter or StrikePlatform.Carrier => 290 + 9 * level,
            StrikePlatform.ArmedDrone => 180 + 7 * level,
            StrikePlatform.Loitering => 70 + 3 * level,
            _ => 120 + 5 * level
        };
        return radius * (tankers && platform is StrikePlatform.Multirole or StrikePlatform.Bomber or StrikePlatform.Fighter ? 1.5 : 1);
    }

    // An alert can remain useful longer than an exact firing solution.
    // Ignore future sightings and former or prospective belligerents.
    internal static bool Warns(DisputeState war, string defender, AirContact contact, DateOnly date) =>
        contact.War == war.Id && contact.Quality >= .35 && date.DayNumber - contact.Seen.DayNumber is >= 0 and <= 7 &&
        war.Opposes(defender, contact.Enemy, date);

    internal static double Freshness(AirContact contact, DateOnly date) => Freshness(contact, date, contact.Quality);

    internal static double Freshness(AirContact contact, DateOnly date, double quality)
    {
        var age = date.DayNumber - contact.Seen.DayNumber;
        var life = contact.Target switch
        {
            StrikeTarget.Column or StrikeTarget.Fleet or StrikeTarget.Transport or StrikeTarget.Convoy => 2,
            StrikeTarget.Port or StrikeTarget.Airfield or StrikeTarget.Depot or StrikeTarget.TransportLink => 7,
            _ => 4
        };
        return age < 0 ? 0 : quality * Math.Max(0, 1 - age / (double)life);
    }
}
