using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    private readonly ILookup<string, CivilTerminal> frontTerminals =
        ScenarioIndex.For(scenario).Terminals.Values.ToLookup(t => t.RegionId);

    // Terminals have coordinates. Roads, passes, the urban centre and crossings
    // use a regional abstraction where the atlas has no street-level geometry.
    private ImmutableArray<FrontSite> Sites(RegionDefinition region, double bearing, double width, double depth,
        double urban, double rough, double river)
    {
        var angle = bearing * Math.PI / 180;
        FieldPoint Project(double lon, double lat)
        {
            var east = 111 * Math.IEEERemainder(lon - region.Longitude, 360) * Math.Cos(region.Latitude * Math.PI / 180);
            var north = 111 * (lat - region.Latitude);
            return new(Math.Clamp(.5 + (north * Math.Cos(angle) - east * Math.Sin(angle)) / width, .03, .97),
                Math.Clamp(.5 + (east * Math.Cos(angle) + north * Math.Sin(angle)) / depth, .03, .97));
        }
        var sites = ImmutableArray.CreateBuilder<FrontSite>();
        if (urban > .05) sites.Add(new("city", region.Id, new(.5, .5), 2 * urban + region.IndustrialShare));
        foreach (var t in frontTerminals[region.Id])
            if (t.Mode is "port" or "airport")
                sites.Add(new(t.Mode, t.Id, Project(t.Longitude, t.Latitude), t.SmallLanding ? .2 : 1));
        foreach (var id in land[region.Id])
        {
            if (!regions.TryGetValue(id, out var adjacent)) continue;
            var edge = Project(adjacent.Longitude, adjacent.Latitude);
            var lane = .5 + .72 * (edge.Along - .5);
            sites.Add(new(rough >= .45 ? "pass" : "road", id, new(lane, .5 + .68 * (edge.Depth - .5)), .45));
            if (river >= .12) sites.Add(new("bridge", id, new(lane, RiverDepth(lane)), .6));
        }
        return sites.ToImmutable();
    }

    private static double RiverDepth(double along) => .48 + .13 * Math.Sin(6 * along);

    private static (bool Town, bool Crossing, double Resistance) Landscape(ImmutableArray<FrontSite> sites,
        double along, double centre, int count, double river, double rough, double urban, bool campaign)
    {
        var radius = Math.Abs(along - .5) + Math.Abs(centre - .5);
        var city = radius < .10 + .14 * urban;
        var suburb = radius < .26 + .18 * urban;
        var crossing = river >= .12 && Math.Abs(centre - RiverDepth(along)) < .06;
        var road = false;
        var bridge = false;
        foreach (var site in sites)
        {
            if (Math.Abs(site.Point.Along - along) > .5 / count) continue;
            road |= site.Kind is "pass" or "road";
            bridge |= site.Kind == "bridge";
        }
        var resistance = (city ? campaign ? 1.05 : .7 : suburb ? .46 : .09) * urban +
            rough * (road ? .32 : .62) + (crossing ? river * (bridge ? .14 : .65) : 0);
        return (city, crossing, resistance);
    }

    internal static double Corridor(FieldFront line, bool left)
    {
        if (line.Sites.IsDefaultOrEmpty) return 1;
        double total = 0, accessible = 0;
        foreach (var site in line.Sites)
        {
            if (site.Kind == "city") continue;
            var held = site.Holder(line.Sectors);
            total += site.Weight;
            if (held == (left ? 1 : -1))
                accessible += site.Weight * (site.Kind == "bridge" ? 1 - (line.Works?.BridgeDamage ?? 0) : 1);
        }
        // A supply route from the boundary remains possible without a hub.
        return total == 0 ? 1 : .72 + .28 * accessible / total;
    }
}
