using WorldSim.Core;

namespace WorldSim.Simulation;

// Support aircraft are a share of the existing transport/reconnaissance pool.
// The daily wing owns their remaining capacity across all wars.
internal readonly record struct AirSupport(int Refuelling, int Warning, int Jammers, double Satellites,
    double Precision, double Stealth, bool Strategic, ServiceTechnology Equipment)
{
    internal bool DedicatedTankers { get; init; }

    internal static AirSupport From(DefenseState force, DateOnly date, int grade,
        IEnumerable<EquipmentInventoryEntry> inventory, bool detailed)
    {
        int lift = 0, heavy = 0, tankers = 0, warning = 0, recon = 0;
        void Add(EquipmentType type, int n)
        {
            if (AircraftMix.Transport(type)) lift += n;
            if (type is EquipmentType.HeavyTransport or EquipmentType.OutsizeTransport) heavy += n;
            if (type == EquipmentType.TankerAircraft) tankers += n;
            if (type == EquipmentType.EarlyWarningAircraft) warning += n;
            if (type == EquipmentType.ReconnaissanceAircraft) recon += n;
        }
        foreach (var e in inventory)
        {
            if (e.Category != EquipmentCategory.Aircraft) continue;
            if (e.Groups != null)
            {
                foreach (var g in e.Groups) Add(g.Type, Math.Clamp(g.ReadyCount ?? g.Count, 0, g.Count));
            }
            else if (e.Type is { } type) Add(type, e.Count ?? 0);
        }
        return For(force, date, grade, lift, recon, detailed || tankers > 0 ? tankers : null,
            detailed || warning > 0 ? warning : null, detailed ? heavy : null);
    }

    internal static AirSupport For(DefenseState force, DateOnly date, int grade, int transports, int reconnaissance,
        int? tankerCount = null, int? warningCount = null, int? heavyCount = null)
    {
        var tech = ServiceTechnology.For(force, EquipmentCategory.Aircraft, grade, date);
        var support = force.ApprovedMonthlyBudget > 0 ? tech.Availability * tech.Training : 0;
        var network = tech.Sensors >= .55 && tech.Training >= .38;
        var refuel = grade >= 62 && tech.Training >= .40 && transports >= 10;
        var scale = Math.Clamp((transports - 30) / 200d, 0, 1);
        var tankers = tankerCount is { } dedicated ? (int)Math.Round(dedicated * support) : refuel ? (int)(transports * (.085 + .175 * scale) * support) : 0;
        var warning = warningCount is { } aew ? (int)Math.Ceiling(aew * support) : network ? (int)Math.Ceiling(reconnaissance * .12 * support) : 0;
        var jammers = (int)(Math.Max(0, reconnaissance - (warningCount.HasValue ? 0 : warning)) * .28 * support);
        var orbit = Math.Clamp((tech.Sensors - .45) * (1 + scale), 0, 1);
        var refit = Math.Clamp((force.Refits?.Air ?? 0) / 18, 0, 1);
        var fifth = Math.Clamp((refit - .18) * 1.25, 0, 1) * tech.Weapons * support;
        var guidance = (.4 + .6 * refit) * tech.Sensors * support;
        return new(tankers * 4, warning, jammers, orbit * support, guidance, fifth,
            (heavyCount is { } strategic ? strategic > 0 : transports >= 80) && grade >= 60 && support > .25, tech)
        { DedicatedTankers = tankerCount.HasValue };
    }

    internal int Generation(int grade) => grade >= 80 && Stealth > 0 ? 5 : grade >= 54 ? 4 : grade >= 31 ? 3 : 2;
    internal double Radius(StrikePlatform platform, int level, bool refuel) =>
        AirCapabilities.Range(platform, level, refuel) * (platform == StrikePlatform.Bomber && !Strategic ? .47 : 1);

    internal int Reachable(StrikePlatform platform, int level, double distance, int requested, ref int tankerSlots)
    {
        if (distance <= Radius(platform, level, false)) return requested;
        if (tankerSlots <= 0 || distance > Radius(platform, level, true)) return 0;
        var served = Math.Min(requested, tankerSlots);
        tankerSlots -= served;
        return served;
    }

    internal static int MissileDefence(string id, int year, int level, bool ballistic)
    {
        if (!ballistic) return level;
        var industrial = EquipmentTechnology.Opening(id, level).Air / 100d;
        var maturity = Math.Clamp((year - 2000) * industrial / 20, 0, 1);
        return level < 55 || maturity < .16 ? 0 : (int)(level * (.25 + .53 * maturity));
    }
}
