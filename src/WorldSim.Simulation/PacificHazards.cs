using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PacificHazards
{
    // One national storm track per month, local seismic and volcanic risk.
    internal static (string? Event, double Loss) Draw(int seed, DateOnly month, string region)
    {
        if (!region.StartsWith("JP-", StringComparison.Ordinal) || !int.TryParse(region.AsSpan(3), out var n))
            return default;
        double DrawLocal(string channel) => RandomEventCalendar.Sample(seed, month, channel, region);
        var pacific = n is 1 or 2 or 3 or 4 or 7 or 8 or 12 or 13 or 14 or 22 or 23 or 24 or 30 or 36 or 39 or 45 or 46;
        var severity = Math.Pow(DrawLocal("seismic-intensity"), 4);
        if (DrawLocal("seismic") < (pacific ? .00085 : .00034))
            return pacific && severity > .55 && DrawLocal("tsunami") < .32
                ? ("Earthquake and tsunami", .24 * severity)
                : ("Earthquake", .013 + .12 * severity);
        if (n is 1 or 10 or 19 or 20 or 22 or 42 or 43 or 45 or 46 && DrawLocal("eruption") < .00024)
            return ("Volcanic eruption", .028);
        if (month.Month is >= 6 and <= 10 && RandomEventCalendar.Sample(seed, month, "typhoon", "JPN") < .23)
        {
            var landfall = 1 + (int)(47 * Math.Sqrt(RandomEventCalendar.Sample(seed, month, "track", "JPN")));
            if (n == landfall || n != 47 && landfall != 47 && Math.Abs(n - landfall) == 1 && DrawLocal("wind") < .4)
                return ("Typhoon", .008 + .049 * DrawLocal("flooding"));
        }
        return default;
    }

    // The reserve is an earmarked share of household savings, never added to GDP or cash.
    internal static DisasterCover Settle(DisasterCover? old, double savings, double output, double loss,
        double investment, double delivery)
    {
        var protection = .98 * (old?.Protection ?? .58) + .02 * Math.Clamp(delivery * (.55 + investment), 0, .95);
        var balance = Math.Max(0, Math.Min(savings, old?.Reserve ?? .06 * output));
        var premium = Math.Clamp(.002 * output * delivery, 0, Math.Max(0, Math.Min(savings, .3 * output) - balance));
        var paid = Math.Min(balance, loss * output * 2);
        return new(protection, balance + premium - paid, premium, paid);
    }
}
