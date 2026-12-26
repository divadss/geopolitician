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

        internal bool CanApproach(double km) => km <= 800 || Capacity(km, 0) >= MinimumLandingStrength;
    }

    internal readonly record struct Passage(double Longest, double Distance, int Days, string? Stop = null, int DepartureDay = 0);

    // Reach depends on the longest unsupported leg. The convoy must still
    // sail the whole itinerary, including the detour and the call at port.
    internal Passage Voyage(string origin, string coast, Projection deck, Station[] bases)
    {
        var direct = _routes!.SailingDistance(origin, coast);
        var best = new Passage(direct, direct, SailingDays(direct));
        if (direct < 1200 || deck.CanApproach(direct)) return best;
        var viable = false;
        foreach (var station in bases)
        {
            var stop = station.Region;
            if (station.Condition < .5 || stop == origin || stop == coast ||
                !_coast.Contains(stop) && !Harbour(stop)) continue;
            var first = _routes.SailingDistance(origin, stop);
            if (first >= direct) continue;
            var second = _routes.SailingDistance(stop, coast);
            var longest = Math.Max(first, second);
            if (longest >= direct) continue;
            var enough = deck.CanApproach(longest);
            var distance = first + second;
            var departure = SailingDays(first);
            var days = departure + SailingDays(second) - 1;
            if (viable ? !enough || days > best.Days || days == best.Days && distance >= best.Distance
                : !enough && longest >= best.Longest) continue;
            best = new(longest, distance, days, stop, departure);
            viable = enough;
        }
        return best;
    }

    private static int SailingDays(double km) => 2 + (int)Math.Ceiling(km / 650);

    internal double ApproachKm(string[] ports, string coast, Projection deck, Station[] bases, double nearest)
    {
        // Great-circle distance is only a lower bound. Even with one call
        // at a base, at least one of the two legs covers half that distance.
        if (!deck.CanApproach(bases.Length == 0 ? nearest : nearest / 2)) return double.PositiveInfinity;
        var shortest = double.PositiveInfinity;
        foreach (var port in ports)
        {
            if (port == coast || double.IsFinite(shortest) && _routes!.Distance(port, coast) >= shortest) continue;
            var route = Voyage(port, coast, deck, bases);
            if (deck.CanApproach(route.Longest)) shortest = Math.Min(shortest, route.Distance);
        }
        return shortest;
    }

    private bool DeparturePort(CivilTerminal port, string country, IReadOnlyDictionary<string, string> controllers) =>
        port.Mode == "port" && !port.Caspian && controllers.GetValueOrDefault(port.RegionId, country) == country &&
        scenario.Security?.FormationNetwork?.InlandPorts?.Contains(port.RegionId) != true;

    // Ships on station may operate from an active naval base. An assault
    // carrying ground formations still has to start at a real embarkation port.
    internal double PatrolDistance(string country, string coast, MovementDay? day)
    {
        if (_routes == null) return double.PositiveInfinity;
        var shortest = double.PositiveInfinity;
        foreach (var port in _ports[country])
        {
            if (!DeparturePort(port, country, day?.Controllers ?? _owners) ||
                day != null && (day.Blocked(port.RegionId) || day.Contested.Contains(port.RegionId))) continue;
            shortest = Math.Min(shortest, _routes.SailingDistance(port.RegionId, coast));
        }
        if (day != null)
            foreach (var site in day.NavalSites(day.Security.Stations, country, day.Date))
                if ((_coast.Contains(site.Region) || Harbour(site.Region)) &&
                    !day.Blocked(site.Region) && !day.Contested.Contains(site.Region))
                    shortest = Math.Min(shortest, _routes.SailingDistance(site.Region, coast));
        return shortest;
    }
}
