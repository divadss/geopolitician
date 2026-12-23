using System.Numerics;

namespace WorldSim.Core;

public sealed partial class FormationRoutes
{
    // Five-degree latitude bands span all longitudes, including the date
    // line and poles. Reject only when the meridional arc alone is too far.
    internal sealed class SiteGrid(FormationRoutes routes, IEnumerable<string> sites)
    {
        private readonly Dictionary<int, (int Index, string Item)[]> bands = sites.Index()
            .GroupBy(s => Band(routes.Latitude(s.Item))).ToDictionary(g => g.Key, g => g.ToArray());

        private static int Band(double latitude) => (int)Math.Floor(latitude / 5);

        internal string? Nearest(string target, double radius, Dictionary<string, int> slots, Func<string, double> distance)
        {
            var limit = radius / (6371 * routes.Scale) * (180 / Math.PI) + 1e-8;
            var latitude = routes.Latitude(target);
            int low = Band(latitude - Math.Min(180, limit)), high = Band(latitude + Math.Min(180, limit));
            string? best = null;
            var order = int.MaxValue;
            foreach (var (band, candidates) in bands)
            {
                if (band < low || band > high) continue;
                foreach (var (index, site) in candidates)
                {
                    if (slots[site] <= 0) continue;
                    var km = distance(site);
                    if (km < radius || km == radius && index < order)
                        (best, radius, order) = (site, km, index);
                }
            }
            return best;
        }
    }

    private double Scale => network.DistanceScale;

    // Keep platform trig functions and the scalar multiplication order.
    // The target may be a military hub or any other fixed geographic site.
    internal void DistancesTo(string target, ReadOnlySpan<string> sites, Span<double> km)
    {
        const double radians = Math.PI / 180;
        var b = _locations[target];
        var cos = Math.Cos(b.Latitude * radians);
        var width = Vector<double>.Count;
        int i = 0;
        if (NumericBatch.Enabled && sites.Length >= width)
        {
            Span<double> lat = stackalloc double[width];
            Span<double> lon = stackalloc double[width];
            Span<double> factor = stackalloc double[width];
            for (; i <= sites.Length - width; i += width)
            {
                for (int j = 0; j < width; j++)
                {
                    var a = _locations[sites[i + j]];
                    lat[j] = Math.Sin((a.Latitude - b.Latitude) * radians / 2);
                    lon[j] = Math.Sin((a.Longitude - b.Longitude) * radians / 2);
                    factor[j] = Math.Cos(a.Latitude * radians);
                }
                var x = new Vector<double>(lat);
                var y = new Vector<double>(lon);
                var chord = x * x + new Vector<double>(factor) * cos * y * y;
                Vector.SquareRoot(Vector.Clamp(chord, Vector<double>.Zero, Vector<double>.One)).CopyTo(lat);
                for (int j = 0; j < width; j++)
                    km[i + j] = 12_742 * Math.Asin(lat[j]) * network.DistanceScale;
            }
        }
        for (; i < sites.Length; i++) km[i] = Distance(sites[i], target);
    }
}
