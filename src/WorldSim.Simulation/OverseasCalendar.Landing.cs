using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    internal readonly record struct Surf(double Waves, double Suitability, int People, int Cargo,
        double Delivery, double Exposure, double? SupplyTons = null, double NominalTons = 0);

    private readonly Dictionary<string, double> _latitude = scenario.Countries.SelectMany(c => c.Regions)
        .ToDictionary(r => r.Id, r => r.Latitude);

    private bool Harbour(string region) => _byRegion[region].Any(t =>
        t.Mode == "port" && !t.Caspian && !t.SmallLanding) &&
        scenario.Security?.FormationNetwork?.InlandPorts?.Contains(region) != true;

    private LandingCoast Geography(string region) =>
        scenario.Security?.FormationNetwork?.LandingCoasts?.GetValueOrDefault(region) ?? new(50, .25, .25, .3);

    // All participants see the same three-day weather system. Hemisphere,
    // season and shelf exposure affect waves, with a smaller daily variation.
    internal Surf Conditions(LandingSite site, DateOnly date, double balance)
    {
        var zone = DateOnly.FromDayNumber(date.DayNumber - date.DayNumber % 3);
        var storm = RandomEventCalendar.Sample(scenario.EventSeed, zone, "surf", site.Region);
        var wind = RandomEventCalendar.Sample(scenario.EventSeed, date, "wind", site.Region);
        var latitude = _latitude[site.Region];
        var winter = Math.Max(0, Math.Sign(latitude) * Math.Cos((date.DayOfYear - 15) * 2 * Math.PI / 365));
        var geo = Geography(site.Region);
        var waves = (.3 + .6 * wind + Math.Pow(storm, 4) * 3.8 + winter * Math.Abs(latitude) / 80) *
            (.75 + geo.Exposure * .65);
        return Handling(geo, scenario.History?.Terrain.GetValueOrDefault(site.Region)?.RuggedShare ?? .2,
            site, waves, balance);
    }

    internal static Surf Handling(LandingCoast coast, double rugged, LandingSite site, double waves, double balance)
    {
        var width = Math.Clamp(Math.Sqrt(coast.Km / 100), .12, 1);
        var terrain = Math.Clamp(1 - .5 * coast.Steep - .2 * rugged - .28 * coast.Shoal, .08, 1);
        var access = Math.Clamp(1 + .75 * balance, .2, 1.15);
        var works = Math.Clamp(site.WorkDays / 28d, 0, 1);
        var harbour = site.Harbour;
        var shelter = harbour ? .4 : site.Pier ? .72 : 1;
        var sea = Math.Clamp((3.2 - waves * shelter) / 2.2, 0, 1);
        var landing = harbour ? 1 : width * terrain;
        var people = (harbour ? 16500 : 7200 * landing * (1 + .6 * works) + (site.Pier ? 3200 : 0)) * sea * access;
        var cargo = (harbour ? 11500 : 1350 * landing * (1 - .6 * coast.Shoal) * (1 + works) +
            (site.Pier ? 3400 : 0)) * sea * sea * access;
        var delivery = Math.Clamp((harbour ? 1 : .38 + .33 * landing + .13 * works + (site.Pier ? .19 : 0)) * sea * access, 0, 1);
        var exposure = (harbour ? .2 : .45 + .55 * (1 - terrain)) + .4 * (1 - sea) + .35 * Math.Max(0, -balance);
        // Metric tonnes per day for one developed landing area. See
        // docs/calibration/landing-coasts.md for the historical reference.
        var days = Math.Clamp(site.WorkDays, 0, 28);
        var beach = 1700 + 620 * Math.Min(9, days) + 230 * Math.Clamp(days - 9, 0, 14);
        var tonnage = beach * landing * (1 - .4 * coast.Shoal) * access;
        return new(waves, landing, (int)people, (int)cargo, delivery, exposure * (1 - .45 * works),
            harbour ? null : tonnage * sea, tonnage);
    }

    // Plan for an interruption one day in five. Short-lived weather limits
    // actual unloading, while the dispatch decision uses sustainable volume.
    internal static int Supported(Surf conditions, double access, int partners, RegionalDeploymentSupply? previous)
    {
        if (conditions.SupplyTons == null) return int.MaxValue;
        var load = previous is { Personnel: > 0, Warehouse: { } depot }
            ? Math.Max(CampaignFreight.StandardLoad, depot.Demand.Tons / previous.Personnel)
            : CampaignFreight.StandardLoad;
        return (int)(.8 * conditions.NominalTons * access / (Math.Max(1, partners) * load));
    }

    // Friendly port traffic can use commercial hulls before drawing on the
    // navy. All traffic shares the total limit, but a chartered freighter on
    // a supply run does not take a landing craft out of service.
    internal struct SealiftCapacity(double naval, double charter, double service, int occupied, int hired)
    {
        private readonly int charterSlots = (int)Math.Min(int.MaxValue, charter * service);
        private int chartered = hired;
        public int Available { get; private set; } = Math.Max(0, (int)Math.Min(int.MaxValue, (naval + charter) * service) - occupied);
        public int NavalUsed { get; private set; } = occupied - hired;
        public readonly double FreeCharter => service <= 0 ? 0 : Math.Max(0, charter - chartered / service);

        public int Book(int load, bool portTransfer)
        {
            var civil = portTransfer ? Math.Min(load, Math.Max(0, charterSlots - chartered)) : 0;
            chartered += civil;
            NavalUsed += load - civil;
            Available = Math.Max(0, Available - load);
            return civil;
        }
    }

    // Before a pier is operational, the last leg needs dedicated landing
    // craft. Once built, a pier can take a share of the chartered tonnage.
    // Tours already booked include the return leg and are shared by all wars.
    internal static int AssaultLift(double fleet, double escort, double charter, double service,
        int occupied, int workDays, double balance)
    {
        if (fleet <= 0 || balance <= -.5) return 0;
        var dedicated = fleet * 2200;
        var access = Math.Clamp(1 + balance, 0, 1);
        // Lighters can shuttle a small part of the chartered cargo as
        // shore works progress. A completed pier allows direct transfers.
        var transfer = workDays >= 12 ? 1 : Math.Clamp(workDays / 24d, 0, .5);
        var civilian = transfer * Math.Min(charter, dedicated * 2) * escort;
        return Math.Max(0, (int)Math.Min(int.MaxValue, (dedicated + civilian) * service * access) - occupied);
    }

    internal static OverseasLift UnloadCargo(OverseasLift lift, LandingSite site, Surf conditions, MovementDay day)
    {
        var pending = lift.Landing?.CargoPending ?? lift.Cargo;
        pending -= day.Unload(site.Region, true, pending, conditions.Cargo);
        var transfer = new ShoreTransfer(lift.Landing?.On ?? day.Date, pending, conditions.Delivery,
            lift.Landing?.Exposure ?? conditions.Exposure);
        return lift with { Landing = transfer };
    }

    internal static LandingSite Develop(LandingSite site, Surf conditions, bool supplied, double balance)
    {
        if (site.Harbour) return site;
        var loss = balance <= -.5 || conditions.Waves > 4.5;
        var change = loss ? -2 : supplied && balance > -.3 && conditions.People > 0 && conditions.Cargo > 0 ? 1 : 0;
        return site with { WorkDays = Math.Clamp(site.WorkDays + change, 0, 28) };
    }

    // Only a functioning, adjacent harbour can be the immediate land objective.
    private LandingSite Site(string region, bool harbour, IReadOnlyDictionary<string, string> controllers,
        ImmutableArray<string>? blocked = null)
    {
        var host = _owners[region];
        var next = harbour ? null : _links[region].Where(r => _owners.GetValueOrDefault(r) == host &&
                blocked?.Contains(r) != true && controllers.GetValueOrDefault(r, host) == host && Harbour(r))
            .OrderBy(r => _routes!.Distance(region, r)).ThenBy(r => r, StringComparer.Ordinal).FirstOrDefault();
        return new(region, harbour, next);
    }

    internal static double LandingCost(Surf surf, bool harbour, double defenders, bool nearbyPort)
    {
        var guarded = Math.Clamp(Math.Sqrt(Math.Max(0, defenders) / 20000), 0, 2);
        return (harbour ? 2100 : 650) * guarded + (harbour ? 0 : 380 + 750 * (1 - surf.Suitability)) +
            (surf.People == 0 ? 1800 : 250000d / Math.Max(150, surf.People)) - (nearbyPort ? 250 : 0);
    }

    // All planners looking at a shore on the same morning see the same
    // garrison, weather, obstacles and port access. Fleet reach is separate.
    internal sealed class LandingSurvey(OverseasCalendar owner, SecurityState state, DateOnly date,
        IReadOnlyDictionary<string, string> controllers)
    {
        private readonly Dictionary<string, (LandingSite Site, double Cost)> sites = [];
        private readonly Dictionary<string, Dictionary<string, int>> defenders = [];
        internal SecurityState State => state;

        internal (LandingSite Site, double Cost) At(string region)
        {
            if (sites.TryGetValue(region, out var item)) return item;
            var country = owner._owners[region];
            if (!defenders.TryGetValue(country, out var garrison))
            {
                defenders[country] = garrison = [];
                var force = state.Defense.FirstOrDefault(f => f.CountryId == country);
                foreach (var group in force?.Composition?.Formations ?? [])
                    if (OnShore(group))
                        garrison[group.RegionId] = checked(garrison.GetValueOrDefault(group.RegionId) + group.Personnel);
            }
            var site = owner.ApproachSite(region, state, date, controllers, out var cost, garrison.GetValueOrDefault(region));
            return sites[region] = (site, cost);
        }
    }

    private static bool OnShore(ArmyFormation group) => group.Branch == MilitaryBranch.Land &&
        group.Movement == null && group.Mission?.Lift == null;

    private LandingSite ApproachSite(string region, SecurityState state, DateOnly date,
        IReadOnlyDictionary<string, string> controllers, out double cost, int? garrison = null)
    {
        var owner = _owners[region];
        var defenders = garrison ?? (state.Defense.FirstOrDefault(f => f.CountryId == owner)?.Composition?.Formations ?? [])
            .Where(g => g.RegionId == region && OnShore(g)).Sum(g => g.Personnel);
        var beach = Site(region, false, controllers, state.BufferRegions);
        cost = LandingCost(Conditions(beach, date, 0), false, defenders, beach.PortObjective != null);
        if (!Harbour(region)) return beach;
        var port = Site(region, true, controllers);
        var direct = LandingCost(Conditions(port, date, 0), true, defenders, false);
        if (direct >= cost) return beach;
        cost = direct;
        return port;
    }

    private ImmutableArray<DisputeState> PrepareShores(ImmutableArray<DisputeState> disputes,
        SecurityState state, DateOnly date)
    {
        ImmutableArray<DisputeState>.Builder? updated = null;
        IReadOnlyDictionary<string, string>? controllers = null;
        foreach (var (index, d) in disputes.Index())
        {
            if (d.PeaceOn != null || d.Campaign is not { } c ||
                c.Theatre == null && c.Operation != "Amphibious" || WarStrategyCalendar.Paused(d)) continue;

            // Work beside a contested quay uses the exposed coast. It cannot
            // open the terminal itself. Each command needs its own supplied line.
            LandingSite Review(LandingSite site, string key, double balance)
            {
                var battle = d.Battles.FirstOrDefault(b => b.Id == key && b.RegionId == site.Region);
                if (battle is not { ClosedOn: null, CeasefireUntil: null, Line: { } line } ||
                    line.On.DayNumber != date.DayNumber - 1) return site;
                var side = d.Initiator == d.SideA ? line.Left : line.Right;
                var shore = site.Harbour ? site with { Harbour = false } : site;
                var works = Develop(shore, Conditions(shore, date, balance),
                    side.Committed > 0 && side.Delivery >= .2 && side.Isolation == 0, balance);
                return works.WorkDays == site.WorkDays ? site : site with { WorkDays = works.WorkDays };
            }

            var main = c.Site;
            if (c.LandingBattle is { } key && (c.Theatre?.Coast ?? c.Destination) is { } region)
                main = Review(main ?? ApproachSite(region, state, date, controllers ??= ArmyFormations.Controllers(state), out _),
                    key, c.SeaBalance);
            ImmutableArray<ExpeditionCommand>.Builder? orders = null;
            foreach (var (i, order) in (c.Commands ?? []).Index())
            {
                if (order.Battle == null) continue;
                var site = Review(order.Site, order.Battle, order.Theatre.SeaBalance);
                if (site == order.Site) continue;
                orders ??= c.Commands!.Value.ToBuilder();
                orders[i] = order with { Site = site };
            }
            if (main == c.Site && orders == null) continue;
            updated ??= disputes.ToBuilder();
            updated[index] = d with { Campaign = c with { Site = main, Commands = orders?.ToImmutable() ?? c.Commands } };
        }
        return updated?.ToImmutable() ?? disputes;
    }
}
