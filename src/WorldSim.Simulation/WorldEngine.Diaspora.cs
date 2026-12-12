using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private ImmutableArray<MigrationCommunity>[] SettleCommunities(WorldState world, out double[] skilled)
    {
        var countries = world.Countries;
        skilled = new double[countries.Length];
        var links = countries.Select(c => (c.Progress?.Diaspora ?? []).Where(x => x.Residents > 0)
            .ToDictionary(x => x.Host, x => new MigrationCommunity(x.Host, x.Residents, x.Qualified, 0, 0, 0, 0))).ToArray();
        // Returnees must have lived abroad before this close and are already
        // part of actual, housing- and admission-constrained reverse flows.
        var flows = (world.Migration?.Flows ?? []).Where(f => f.Moved > 0 && f.FromCountryId != f.ToCountryId)
            .GroupBy(f => (f.FromCountryId, f.ToCountryId)).Select(group =>
            {
                var (a, b) = group.Key;
                var from = _countryIndex[a];
                var to = _countryIndex[b];
                var total = group.Sum(f => (long)f.Moved);
                var existing = links[to].GetValueOrDefault(a);
                var repatriated = group.Where(f => f.Id.Contains("/refugee_return/", StringComparison.Ordinal)).Sum(f => (long)f.Moved);
                var back = Math.Min(existing?.Residents ?? 0, Math.Min(total, repatriated + (long)Math.Round((existing?.Residents ?? 0) * .002)));
                var experienced = Math.Min(back, (long)Math.Round(back * (existing?.Qualified ?? 0) /
                    (double)Math.Max(1L, existing?.Residents ?? 0)));
                return (from, to, total, back, experienced);
            }).ToArray();
        foreach (var (from, to, total, back, experienced) in flows)
        {
            var a = countries[from];
            var b = countries[to];
            var migrants = total - back;
            var share = Math.Clamp((a.EconomyReport?.Labour.SkilledShare ?? .35) *
                (1 + .35 * Math.Max(0, (b.Development?.Education ?? 0) - (a.Development?.Education ?? 0))), 0, .9);
            var trained = (long)Math.Round(migrants * share);
            var outgoing = links[from].GetValueOrDefault(b.Id) ?? new MigrationCommunity(b.Id, 0, 0, 0, 0, 0, 0);
            links[from][b.Id] = outgoing with
            {
                Residents = outgoing.Residents + migrants,
                Qualified = outgoing.Qualified + trained,
                SkilledDepartures = trained
            };
            if (back > 0)
            {
                var home = links[to][a.Id];
                var savings = back * .5 * (a.Development?.Observation.NominalOutputUsd ?? 0) /
                    Math.Max(1L, a.Development?.Observation.Population ?? 0);
                links[to][a.Id] = home with
                {
                    Residents = home.Residents - back,
                    Qualified = Math.Clamp(home.Qualified - experienced, 0, home.Residents - back),
                    Returned = back,
                    SkilledReturns = experienced,
                    SavingsBroughtHomeUsd = savings
                };
            }
            skilled[from] -= trained + experienced;
            skilled[to] += trained + experienced;
        }
        return [..links.Select(dict => dict.Values.Where(x => x.Residents + x.Returned > 0)
            .OrderByDescending(x => x.Residents).ThenBy(x => x.Host,StringComparer.Ordinal).ToImmutableArray())];
    }
}
