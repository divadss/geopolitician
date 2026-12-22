using WorldSim.Core;

namespace WorldSim.Simulation;

// Support aircraft are a share of the existing transport/reconnaissance pool.
// The daily wing owns their remaining capacity across all wars.
internal readonly record struct AirSupport(int Refuelling, int Warning, int Jammers, double Satellites,
    double Precision, double Stealth, bool Strategic, ServiceTechnology Equipment)
{
    internal static AirSupport For(DefenseState force, DateOnly date, int grade, int transports, int reconnaissance)
    {
        var tech = ServiceTechnology.For(force, EquipmentCategory.Aircraft, grade, date);
        var support = force.ApprovedMonthlyBudget > 0 ? tech.Availability * tech.Training : 0;
        var network = tech.Sensors >= .55 && tech.Training >= .38;
        var refuel = grade >= 62 && tech.Training >= .40 && transports >= 10;
        var scale = Math.Clamp((transports - 30) / 200d, 0, 1);
        var tankers = refuel ? (int)(transports * (.085 + .175 * scale) * support) : 0;
        var warning = network ? (int)Math.Ceiling(reconnaissance * .12 * support) : 0;
        var jammers = (int)(Math.Max(0, reconnaissance - warning) * .28 * support);
        var orbit = Math.Clamp((tech.Sensors - .45) * (1 + scale), 0, 1);
        var refit = Math.Clamp((force.Refits?.Air ?? 0) / 18, 0, 1);
        var fifth = Math.Clamp((refit - .18) * 1.25, 0, 1) * tech.Weapons * support;
        var guidance = (.4 + .6 * refit) * tech.Sensors * support;
        return new(tankers * 4, warning, jammers, orbit * support, guidance, fifth,
            transports >= 80 && grade >= 60 && support > .25, tech);
    }

    internal int Generation(int grade) => grade >= 80 && Stealth > 0 ? 5 : grade >= 54 ? 4 : grade >= 31 ? 3 : 2;
    internal double Radius(StrikePlatform platform, int level, bool refuel) =>
        AirCapabilities.Range(platform, level, refuel) * (platform == StrikePlatform.Bomber && !Strategic ? .47 : 1);

    internal static int MissileDefence(string id, int year, int level, bool ballistic)
    {
        if (!ballistic) return level;
        var industrial = EquipmentTechnology.Opening(id, level).Air / 100d;
        var maturity = Math.Clamp((year - 2000) * industrial / 20, 0, 1);
        return level < 55 || maturity < .16 ? 0 : (int)(level * (.25 + .53 * maturity));
    }
}
