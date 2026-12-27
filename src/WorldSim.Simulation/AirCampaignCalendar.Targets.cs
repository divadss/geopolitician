using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class AirCampaignCalendar
{
    // One geographic index per day shared by all missions, including defence.
    // It contains geometry only. Intelligence and targeting remain per observer.
    private sealed class TargetIndex(FormationRoutes routes)
    {
        private readonly Dictionary<string, TargetRange> fixedSites = [];
        private readonly Dictionary<SeaPosition, TargetRange> moving = [];

        private readonly Dictionary<(string, string), double> ferry = [];
        internal double Ferry(string from, string to)
        {
            if (!ferry.TryGetValue((from, to), out var km))
                ferry[(from, to)] = km = routes.Distance(from, to);
            return km;
        }

        internal TargetRange At(AirContact contact)
        {
            if (contact.Position is { } location)
            {
                if (!moving.TryGetValue(location, out var sea))
                    moving[location] = sea = new(routes, contact.Region, location);
                return sea;
            }
            if (!fixedSites.TryGetValue(contact.Region, out var site))
                fixedSites[contact.Region] = site = new(routes, contact.Region, null);
            return site;
        }
    }

    internal sealed class TargetRange
    {
        private readonly FormationRoutes routes;
        private readonly string region;
        private readonly SeaPosition? position;
        private readonly double latitude, margin;
        private readonly Dictionary<string, double> distances = [];

        internal TargetRange(FormationRoutes routes, string region, SeaPosition? position)
        {
            (this.routes, this.region, this.position) = (routes, region, position);
            if (position == null)
            {
                latitude = routes.Latitude(region);
                return;
            }
            var leg = routes.SailingLeg(position);
            var fraction = Math.Clamp(leg.Progress, 0, 1);
            latitude = routes.Latitude(fraction <= .5 ? leg.From : leg.To);
            margin = Math.Min(fraction, 1 - fraction) * routes.Distance(leg.From, leg.To);
        }

        // A meridional arc is a lower bound. Keep the full exact distance
        // check at the boundary, also for ships crossing the date line.
        internal bool Possible(string site, double radius) =>
            routes.LatitudeDistance(routes.Latitude(site) - latitude) <= radius + margin + 1e-5;

        internal double Distance(string site)
        {
            if (!distances.TryGetValue(site, out var km))
                distances[site] = km = position != null ? routes.Distance(site, position) : routes.Distance(site, region);
            return km;
        }
    }
}
