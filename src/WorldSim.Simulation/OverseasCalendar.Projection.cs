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
    internal Passage Voyage(string origin, string coast, Projection deck, Station[] bases, SecurityState? security = null, string? actor = null)
    {
        double Distance(string a, string b) => SeaPassages.Sailing(scenario, _routes!, security, actor, a, b);
        var direct = Distance(origin, coast);
        var best = new Passage(direct, direct, SailingDays(direct));
        if (direct < 1200 || deck.CanApproach(direct)) return best;
        var viable = false;
        foreach (var station in bases)
        {
            var stop = station.Region;
            if (station.Condition < .5 || stop == origin || stop == coast ||
                !_coast.Contains(stop) && !Harbour(stop)) continue;
            var first = Distance(origin, stop);
            if (first >= direct) continue;
            var second = Distance(stop, coast);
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

    private static int SailingDays(double km) => !double.IsFinite(km) ? 3650 : 2 + (int)Math.Ceiling(km / 650);

    internal double ApproachKm(string[] ports, string coast, Projection deck, Station[] bases, double nearest, SecurityState? security = null, string? actor = null)
    {
        // Great-circle distance is only a lower bound. Even with one call
        // at a base, at least one of the two legs covers half that distance.
        if (!deck.CanApproach(bases.Length == 0 ? nearest : nearest / 2)) return double.PositiveInfinity;
        var shortest = double.PositiveInfinity;
        foreach (var port in ports)
        {
            if (port == coast || double.IsFinite(shortest) && _routes!.Distance(port, coast) >= shortest) continue;
            var route = Voyage(port, coast, deck, bases, security, actor);
            if (deck.CanApproach(route.Longest)) shortest = Math.Min(shortest, route.Distance);
        }
        return shortest;
    }

    internal bool CanReach(DefenseState force, string other, SecurityState state, DateOnly date,
        AirCampaignCalendar? aviation)
    {
        if (_routes == null || force.Governance?.CanContinue == false) return false;
        var actor = force.CountryId;
        var controllers = ArmyFormations.Controllers(state);
        string? Holder(string r) => controllers.GetValueOrDefault(r) ?? _owners.GetValueOrDefault(r);
        bool Open(string r) => state.BufferRegions?.Contains(r) != true &&
            state.ContestedControl?.Any(c => c.RegionId == r) != true;
        var targets = ScenarioIndex.For(scenario).Countries[other].Regions.Select(r => r.Id)
            .Where(r => Holder(r) == other && Open(r)).ToArray();
        if (targets.Length == 0) return false;
        if (targets.Any(t => _links[t].Any(r => Holder(r) == actor && Open(r)))) return true;
        if (state.Stations?.Agreements.Any(a => a.Guest == actor && a.Host != other && Open(a.Region) &&
            _links[a.Region].Any(targets.Contains) && a.Usable(MilitaryBranch.Land, date, state, controllers)) == true) return true;
        if (aviation?.CanReach(force, other, targets, state, date, controllers) == true) return true;
        if (!targets.Any(_coast.Contains) || Fleet(force, date) <= 0) return false;
        var ports = _ports[actor].Where(t => DeparturePort(t, actor, controllers) && Open(t.RegionId))
            .Select(t => t.RegionId).Distinct().ToArray();
        if (ports.Length == 0) return false;
        var stops = state.Stations is { } register
            ? MovementDay.NavalAccess(register, controllers, date, state).GetValueOrDefault(actor) ?? [] : [];
        var deck = Projection.For(NavalCapabilities.Read(scenario.Security!, force, date), force.Sustainment, 1);
        return targets.Any(t => _coast.Contains(t) && double.IsFinite(
            ApproachKm(ports, t, deck, stops, ports.Min(p => _routes.Distance(p, t)), state, actor)));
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
            shortest = Math.Min(shortest, SeaPassages.Sailing(scenario, _routes, day?.Security, country, port.RegionId, coast));
        }
        if (day != null)
            foreach (var site in day.NavalSites(day.Security.Stations, country, day.Date))
                if ((_coast.Contains(site.Region) || Harbour(site.Region)) &&
                    !day.Blocked(site.Region) && !day.Contested.Contains(site.Region))
                    shortest = Math.Min(shortest, SeaPassages.Sailing(scenario, _routes, day.Security, country, site.Region, coast));
        return shortest;
    }
}
