using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    // One load unit is a passenger with personal stores or its freight equivalent.
    // The register separates dedicated landing ships from other auxiliary hulls.
    internal readonly record struct Projection(double RangeKm, double Escort, double Tons, double Service)
    {
        internal static Projection For(NavalCapabilities fleet, WarReadiness? stores, int parallel)
        {
            var split = Math.Max(1, parallel);
            var fuel = stores?.FuelCoverage ?? 1;
            var wear = (1 - .5 * (stores?.TransportLoad ?? 0)) * (.35 + .65 * (stores?.PartsCoverage ?? 1));
            var range = (1300 + 3000 * fleet.Endurance + 720 * Math.Sqrt(fleet.Replenishment / (double)split)) *
                (.25 + .75 * fuel);
            var screen = (fleet.Frigates + fleet.Destroyers + fleet.Cruisers + .4 * fleet.Corvettes) *
                fleet.Ships.Availability / split;
            // Patrol craft contribute local lift. Large landing ships add dedicated cargo space.
            var tons = 90 * Math.Sqrt(fleet.Patrol) + 2400 * fleet.Landing + 180 * fleet.Corvettes +
                420 * (fleet.Frigates + fleet.Destroyers + fleet.Cruisers) + 3200 * fleet.Replenishment;
            return new(range, screen, tons * fleet.Ships.Availability / split, wear * fuel);
        }

        internal double Capacity(double km, double balance)
        {
            if (km > RangeKm || balance <= -.5 || km > 1500 && Escort < 1) return 0;
            var fraction = km / Math.Max(1, RangeKm);
            var cover = Math.Clamp((Escort + (km <= 800 ? 2 : 0)) / (1 + 4 * fraction), 0, 1);
            return Tons / 2.5 * Service * cover * (1 - .55 * fraction) * Math.Clamp(1 + balance, 0, 1);
        }
    }

    private double Leg(string id, string origin, string coast, SecurityState state, DateOnly date,
        IReadOnlyDictionary<string, string> controllers)
    {
        var leg = _routes!.SailingDistance(origin, coast);
        if (leg < 1200 || state.Stations is not { } register) return leg;
        foreach (var station in register.Sites)
        {
            if (station.Country != id || station.Branch != MilitaryBranch.Navy || station.Condition < .5 ||
                station.Permanent + station.Temporary <= 0 || station.Region == origin || station.Region == coast ||
                controllers.GetValueOrDefault(station.Region, station.Host) != station.Host ||
                station.Host != id && !register.Agreements.Any(a => a.Guest == id && a.Host == station.Host &&
                    a.Region == station.Region && a.Allows(MilitaryBranch.Navy, date))) continue;
            leg = Math.Min(leg, Math.Max(_routes.SailingDistance(origin, station.Region),
                _routes.SailingDistance(station.Region, coast)));
        }
        return leg;
    }
}
