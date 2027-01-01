using WorldSim.Core;

namespace WorldSim.Simulation;

// Annual incidence rates are regional, not national. Vulnerability and the
// conditional intensity draw are separate from the chance of an incident.
internal sealed class DisasterAtlas
{
    internal sealed record Cell(bool Coast, bool Volcano, bool Seismic, bool River, double Forest,
        double Rugged, double Wet, double Scale, double Latitude, double Tropical, bool Reservoir)
    {
        internal double Risk => Math.Min(100, 100 * (1 - Math.Exp(-.38 * Scale *
            (.4 + Wet + (River ? .8 : 0) + (Seismic ? 1 : 0) + (Volcano ? .6 : 0) + Tropical + Forest + Rugged))));

        internal string? Draw(double roll, int month, double warming, double drought)
        {
            var season = Math.Cos((month - (Latitude >= 0 ? 7 : 1)) * Math.PI / 6);
            var summer = Math.Max(0, season);
            var winter = Math.Max(0, -season);
            var cold = Math.Clamp((Math.Abs(Latitude) - 25) / 28 + .6 * Rugged, 0, 1);
            var thaw = month == (Latitude >= 0 ? 4 : 10) ? cold : 0;
            var draw = roll * 12 / Scale;
            if ((draw -= Seismic ? .019 : .00035) < 0) return "quake";
            if ((draw -= Volcano ? .014 : 0) < 0) return "eruption";
            draw /= warming;
            if ((draw -= .022 * (Wet + (River ? 1 : .15) + thaw)) < 0) return thaw > .4 ? "thaw" : "flood";
            if ((draw -= .014 * (.22 + Wet + Rugged)) < 0) return "flash";
            if ((draw -= .09 * Tropical * Math.Max(0, Math.Cos((month - (Latitude >= 0 ? 9 : 3)) * Math.PI / 6))) < 0) return "cyclone";
            if ((draw -= .003 * summer * (1 - Rugged)) < 0) return "tornado";
            if ((draw -= .024 * summer * Forest * (1 + drought * 2)) < 0) return "fire";
            if ((draw -= .013 * summer * (1 + drought)) < 0) return "heat";
            if ((draw -= .008 * (.25 + summer + drought * 3)) < 0) return "drought";
            if ((draw -= .012 * summer) < 0) return "hail";
            draw *= warming * warming;
            if ((draw -= .019 * winter * cold) < 0) return "snow";
            return draw < .012 * winter * cold ? "cold" : null;
        }
    }

    internal readonly Cell[] Cells;
    internal readonly ILookup<string, (string River, string Target, string Next)> Downstream;

    internal DisasterAtlas(Scenario scenario, RegionDefinition[] regions)
    {
        var coast = (scenario.Security?.FormationNetwork?.LandingRegions() ?? []).ToHashSet();
        // Rivers that share an administrative region need not meet. A change of
        // channel is possible only at an explicit junction. A lock is not a dam.
        var routes = new Dictionary<(string River, string From, string To), string>();
        foreach (var reach in Waterways.Reaches)
            if (reach.Regime != "canal" && reach.A.Region != reach.B.Region)
                routes[(reach.Name, reach.A.Region, reach.B.Region)] = reach.Name;
        var regulated = new HashSet<string>();
        using var file = typeof(DisasterAtlas).Assembly.GetManifestResourceStream("flood-reaches-2000.csv")!;
        using var reader = new StreamReader(file);
        reader.ReadLine();
        while (reader.ReadLine() is { } line)
        {
            var fields = line.Split(',');
            var name = fields[0];
            string? last = null;
            foreach (var station in fields[1].Split(' '))
            {
                var parts = station.Split(':');
                var region = parts[0].TrimEnd('^');
                if (parts[0].EndsWith('^')) regulated.Add(region);
                if (last != null) routes[(name, last, region)] = parts.Length == 2 ? parts[1] : name;
                last = region;
            }
        }
        Downstream = routes.ToLookup(x => x.Key.From, x => (x.Key.River, x.Key.To, x.Value));
        Cells = [.. regions.Select(r =>
        {
            var shore = coast.Contains(r.Id);
            var physical = scenario.History?.PhysicalAtlas?.Regions.GetValueOrDefault(r.Id)?.LandCover;
            var rugged = scenario.History?.Terrain.GetValueOrDefault(r.Id)?.RuggedShare ?? .2;
            var water = physical?.Shares.GetValueOrDefault("Water") ?? .01;
            var forest = physical?.Shares.GetValueOrDefault("Forest") ?? .2;
            var belt = Math.Abs(r.Latitude) is >= 5 and <= 36 && shore;
            var tropical = belt && !(r.Longitude is > -20 and < 40 && r.Latitude > 0) &&
                !(r.Longitude is > -110 and < 10 && r.Latitude < 0) ? 1d : 0;
            return new Cell(shore, scenario.VolcanicRegions?.Contains(r.Id) == true,
                scenario.SeismicRegions?.Contains(r.Id) == true, Waterways.Names.ContainsKey(r.Id) || Downstream.Contains(r.Id),
                forest, rugged, Math.Min(1, .1 + water * 7), Math.Clamp(Math.Pow(r.AreaKm2 / 25000, .28), .25, 3),
                r.Latitude, tropical, regulated.Contains(r.Id));
        })];
    }

    internal static double Distance(RegionDefinition a, RegionDefinition b)
    {
        const double rad = Math.PI / 180;
        var y = Math.Sin((a.Latitude - b.Latitude) * rad / 2);
        var x = Math.Sin((a.Longitude - b.Longitude) * rad / 2);
        return 12742 * Math.Asin(Math.Sqrt(Math.Min(1, y * y + x * x * Math.Cos(a.Latitude * rad) * Math.Cos(b.Latitude * rad))));
    }
}
