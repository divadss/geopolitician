using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    internal static (double Hunger, double Outbreak, double FertilityLoss, double Mortality) CivilCrisis(
        ConflictImpactState? impact, RegionalVitalBalance? old, double unmetFood, double health)
    {
        static double Unit(double x) => Math.Clamp(x, 0, 1);
        var exposure = Unit(impact?.LastExposure ?? 0);
        var services = Unit(impact?.ServiceDisruption ?? 0);
        var collapse = Unit(impact?.CareCollapse ?? 0);
        var breach = Math.Max(exposure, services);
        var hunger = Unit(.65 * (old?.Hunger ?? 0) + .55 * breach * Unit((unmetFood - .1) / .55));
        var outbreak = Unit(.55 * (old?.Outbreak ?? 0) + .55 * breach *
            (1 - Unit(health) * (1 - collapse)) * Unit(services + hunger));
        var mortality = .09 * exposure + .18 * services + .5 * collapse +
            3.5 * Math.Pow(Math.Max(0, hunger - .2), 2) + 1.8 * outbreak * outbreak;
        return (hunger, outbreak, .14 * exposure + .16 * hunger + .08 * outbreak, mortality);
    }

    internal static double GenerationGap(ImmutableDictionary<int, double>? gaps, int year) =>
        gaps == null ? 0 : Math.Clamp(gaps.Where(p => year - p.Key is >= 20 and < 40).Sum(p => p.Value) / 20, 0, .35);

    internal static void ShareIndirect(Dictionary<string, long> accounts, ImmutableDictionary<string, double> shares, long count)
    {
        var total = shares.Values.Sum();
        if (total <= 0) return;
        long allocated = 0;
        var cumulative = 0d;
        var ordered = shares.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
        for (int i = 0; i < ordered.Length; i++)
        {
            var (key, weight) = ordered[i];
            cumulative += weight;
            var due = i == ordered.Length - 1 ? count : (long)Math.Round(count * cumulative / total);
            accounts[key] = accounts.GetValueOrDefault(key) + due - allocated;
            allocated = due;
        }
    }

    internal static SecurityState AttributeIndirect(SecurityState state, Dictionary<string, long> counts)
    {
        if (counts.Count == 0) return state;
        ConflictHistory? Credit(string id, ConflictHistory? h) =>
            h == null || !counts.TryGetValue(id, out var extra) ? h : h with { IndirectDeaths = h.IndirectDeaths + extra };
        return state with
        {
            Disputes = [.. state.Disputes.Select(w => w with
            {
                Chronicle = Credit(w.ActiveWarId ?? w.Id, w.Chronicle),
                EarlierWars = w.EarlierWars == null ? null : [.. w.EarlierWars.Value.Select(e =>
                    e with { Chronicle = Credit(e.Id, e.Chronicle) })]
            })]
        };
    }
}
