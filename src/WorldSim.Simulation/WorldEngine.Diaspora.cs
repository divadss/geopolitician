using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private sealed record CommunitySettlement(ImmutableArray<MigrationCommunity>[] Links, double[] Skills,
        long[] Issued, long[] Expired, IReadOnlySet<string> Wars, MigrationProfile[] Profiles);

    private MigrationProfile[] MigrationProfiles(WorldState world)
    {
        var empty = new Movement(0, 0, 0, 0, 0);
        var profiles = world.Countries.Select(_ => new MigrationProfile(empty, empty)).ToArray();
        foreach (var flow in world.Migration?.Flows ?? [])
        {
            if (flow.Moved <= 0 || flow.FromCountryId == flow.ToCountryId) continue;
            var from = _countryIndex[flow.FromCountryId];
            var to = _countryIndex[flow.ToCountryId];
            var forced = flow.Id.Contains("/refugee_", StringComparison.Ordinal) ||
                flow.Id.StartsWith("political-", StringComparison.Ordinal) || flow.Id.StartsWith("faith-", StringComparison.Ordinal);
            var people = PopulationDynamics.Migrants(world.Countries[from], world.Countries[to], flow.Moved, forced);
            profiles[from] = profiles[from] with { Departures = profiles[from].Departures + people };
            profiles[to] = profiles[to] with { Arrivals = profiles[to].Arrivals + people };
        }
        return profiles;
    }

    private CommunitySettlement SettleCommunities(WorldState world, WorldState opening, MigrationProfile[] profiles)
    {
        var countries = world.Countries;
        var skilled = new double[countries.Length];
        var issued = new long[countries.Length];
        var expired = new long[countries.Length];
        var wars = WarCoalition.HostilePairs(world.Security);
        var links = countries.Select(c => (c.Progress?.Diaspora ?? []).Where(x => x.Residents > 0 && _countryIndex.ContainsKey(x.Host))
            .ToDictionary(x => x.Host, x => x with
            {
                Integrating = (long)Math.Floor(x.Integrating *
                (.975 - .017 * (countries[_countryIndex[x.Host]].Development?.Education ?? .5))),
                Returned = 0,
                SkilledDepartures = 0,
                SkilledReturns = 0,
                SavingsBroughtHomeUsd = 0
            })).ToArray();
        // These people are already included in the opening census. Never add them
        // again on reload, or retroactively replace a running world's communities.
        if (world.Date == _scenario.Start.AddMonths(1))
            foreach (var m in _scenario.Migration?.OpeningCommunities ?? [])
            {
                // A regional scenario may keep the full migration catalog with only a subset of countries.
                if (!_countryIndex.TryGetValue(m.Home, out var home) || !_countryIndex.ContainsKey(m.Host)) continue;
                var share = OrganizationPolicy.LabourAccess(opening, m.Home, m.Host) ? 0 : WorkPermits.ContractShare(m.Host);
                links[home].TryAdd(m.Host, new(m.Host, m.Residents, (long)(m.Residents * .30), 0, 0, 0, 0,
                    (long)(m.Residents * share)));
            }

        // Resolve both directions against opening stocks before committing either.
        var flows = (world.Migration?.Flows ?? []).Where(f => f.Moved > 0 && f.FromCountryId != f.ToCountryId)
            .GroupBy(f => (f.FromCountryId, f.ToCountryId)).Select(group =>
            {
                var (a, b) = group.Key;
                var from = _countryIndex[a];
                var to = _countryIndex[b];
                var total = group.Sum(f => (long)f.Moved);
                var existing = links[to].GetValueOrDefault(a);
                var repatriated = group.Where(f => f.Id.Contains("/refugee_return/", StringComparison.Ordinal) ||
                    f.Id.StartsWith("homeward-", StringComparison.Ordinal)).Sum(f => (long)f.Moved);
                var ordinary = group.Where(f => !f.Id.Contains("/refugee_", StringComparison.Ordinal) &&
                    !f.Id.StartsWith("political-", StringComparison.Ordinal) && !f.Id.StartsWith("homeward-", StringComparison.Ordinal)).Sum(f => (long)f.Moved);
                var homeCountry = countries[to];
                var opportunity = Math.Clamp((homeCountry.Development?.Observation.Employment ?? .85) -
                    (homeCountry.Society?.Civic?.Risk ?? 0), 0, 1);
                var returnRate = (.001 + .0013 * opportunity) * (MigrationMarket.ReturnPriority(b) ? 2 : 1);
                if (homeCountry.EconomyReport?.Petroleum is { Scarring: > .05 } oil)
                    returnRate *= oil.Stress < .10 ? 1.6 : 1 - .8 * oil.DeparturePressure;
                var voluntary = Math.Min(ordinary, (existing?.PendingReturns ?? 0) + (long)Math.Round((existing?.Residents ?? 0) * returnRate));
                var back = Math.Min(existing?.Residents ?? 0, repatriated + voluntary);
                var experienced = Math.Min(back, (long)Math.Round(back * (existing?.Qualified ?? 0) /
                    (double)Math.Max(1L, existing?.Residents ?? 0)));
                return (from, to, total, back, experienced, eligible: ordinary - Math.Max(0, back - repatriated),
                    workersReturning: Math.Max(0, back - repatriated));
            }).ToArray();
        var eligible = new Dictionary<(int, string), long>();
        foreach (var (from, to, total, back, returningSkilled, applicants, workersReturning) in flows)
        {
            var a = countries[from];
            var b = countries[to];
            var migrants = total - back;
            var pull = Math.Clamp(Math.Log(Math.Max(.01, b.EconomyReport?.RealPerCapita ?? 1) /
                Math.Max(.01, a.EconomyReport?.RealPerCapita ?? 1)), -2, 2);
            var selection = 1 + .55 * (a.Politics?.Direction?.Capture ?? 0) + .28 * (a.EconomyReport?.Petroleum?.DeparturePressure ?? 0)
                + .11 * pull + .28 * ((a.Society?.Civic?.Risk ?? 0) - (b.Society?.Civic?.Risk ?? 0))
                + .25 * ((b.Development?.Observation.Employment ?? .85) - .85);
            var share = Math.Clamp(selection * (a.EconomyReport?.Labour.SkilledShare ?? .35) *
                (1 + .35 * Math.Max(0, (b.Development?.Education ?? 0) - (a.Development?.Education ?? 0))), 0, .9);
            var ordinaryShare = Math.Clamp(applicants / Math.Max(1d, migrants), 0, 1);
            var trained = (long)Math.Round(migrants * share * (.65 + .26 * ordinaryShare));
            var room = Math.Min(profiles[from].Departures.Educated - profiles[from].Departures.Skilled,
                profiles[to].Arrivals.Educated - profiles[to].Arrivals.Skilled);
            var experienced = Math.Min(room, returningSkilled);
            trained = Math.Min(room - experienced, trained);
            Movement Include(Movement movement)
            {
                var count = movement.Skilled + trained + experienced;
                return movement with { Skilled = count };
            }
            profiles[from] = profiles[from] with { Departures = Include(profiles[from].Departures) };
            profiles[to] = profiles[to] with { Arrivals = Include(profiles[to].Arrivals) };
            var outgoing = links[from].GetValueOrDefault(b.Id) ?? new MigrationCommunity(b.Id, 0, 0, 0, 0, 0, 0);
            links[from][b.Id] = outgoing with
            {
                Residents = outgoing.Residents + migrants,
                Integrating = outgoing.Integrating + migrants,
                Qualified = outgoing.Qualified + trained,
                SkilledDepartures = trained
            };
            eligible[(from, b.Id)] = applicants;
            if (back > 0)
            {
                var home = links[to][a.Id];
                var savings = back * .5 * (a.Development?.Observation.NominalOutputUsd ?? 0) /
                    Math.Max(1L, a.Development?.Observation.Population ?? 0);
                links[to][a.Id] = home with
                {
                    Residents = home.Residents - back,
                    Integrating = Math.Min(home.Integrating, home.Residents - back),
                    Qualified = Math.Clamp(home.Qualified - experienced, 0, home.Residents - back),
                    PendingReturns = Math.Max(0, home.PendingReturns - workersReturning),
                    Returned = back,
                    SkilledReturns = experienced,
                    SavingsBroughtHomeUsd = savings
                };
            }
            skilled[from] -= trained + experienced;
            skilled[to] += trained + experienced;
        }
        foreach (var (from, communities) in links.Index())
            foreach (var (id, community) in communities)
            {
                var arrivals = eligible.GetValueOrDefault((from, id));
                if (arrivals == 0 && community.TemporaryWorkers == 0 && community.PendingReturns == 0) continue;
                var to = _countryIndex[id];
                var home = countries[from];
                var host = countries[to];
                var jobs = host.EconomyReport?.Labour;
                var demand = Math.Clamp((host.Development?.Observation.Employment ?? 0) +
                    (jobs?.Vacancies ?? 0) / Math.Max(1, jobs?.Workforce ?? 0), 0, 1);
                if (jobs != null && WorkPermits.ResidentGroups(id) && host.EconomyReport is { } report)
                {
                    var orders = report.Industries.Sum(i => i.Demand) /
                        Math.Max(.001, report.Industries.Sum(i => i.ValueAdded));
                    demand = Math.Clamp(demand + .2 * Math.Clamp(orders - 1, -.8, .25) -
                        .45 * Math.Max(0, report.Housing.RentBurden - .32), 0, 1);
                }
                var access = wars.Contains(BilateralDiplomacy.Key(home.Id, id)) || home.CivicAccess?.Exit >= .9 || host.CivicAccess?.Entry >= .9
                    ? 0 : (1 - (home.CivicAccess?.Exit ?? 0)) * (1 - (host.CivicAccess?.Entry ?? 0));
                if (access > 0 && OrganizationPolicy.LabourAccess(opening, home.Id, id))
                {
                    // They remain residents, but their jobs no longer depend on a temporary permit.
                    communities[id] = community with { TemporaryWorkers = 0, PendingReturns = 0 };
                    continue;
                }
                var result = WorkPermits.Close(community, arrivals, access, world.Date, demand);
                communities[id] = result.Community;
                issued[to] += result.Issued;
                expired[to] += result.Expired;
            }
        return new([..links.Select(dict => dict.Values.Where(x => x.Residents + x.Returned > 0)
            .OrderByDescending(x => x.Residents).ThenBy(x => x.Host,StringComparer.Ordinal).ToImmutableArray())],
            skilled, issued, expired, wars, profiles);
    }
}

internal static class WorkPermits
{
    internal static bool ResidentGroups(string host) =>
        ExporterProfile.For(host) is { ContractShare: > .3 } || IslandEconomy.For(host) is { ContractShare: > .2 };

    internal static double WageRatio(string host) =>
        ExporterProfile.For(host)?.ContractWage ?? (IslandEconomy.For(host) is { ContractShare: > .2 } ? .72 : .78);

    // Estimates of temporary workers among all international residents, including children.
    internal static double ContractShare(string host) =>
        ExporterProfile.For(host)?.ContractShare ?? IslandEconomy.For(host)?.ContractShare ?? (host is "SGP" or "MYS" ? .31 : .07);

    internal static (MigrationCommunity Community, long Issued, long Expired) Close(
        MigrationCommunity community, long arrivals, double access, DateOnly month, double hiring = 1)
    {
        var pending = Math.Min(community.Residents, community.PendingReturns);
        var current = Math.Min(community.Residents - pending, community.TemporaryWorkers);
        var share = ContractShare(community.Host);
        // Stagger reviews over two or three years. Rotating the rounding threshold
        // lets even a single worker come up for review without a random draw.
        int term = share > .3 ? 24 : 36;
        int offset = (month.Year * 12 + month.Month) % term;
        var reviewed = (current + offset) / term;
        // Renewing an existing job does not entail crossing the border again.
        // Ordinary admission restrictions therefore apply only to new hires.
        var renewal = access <= 0 ? 0 : hiring * (share > .3 ? .97 : .85);
        var expired = reviewed - (long)Math.Round(reviewed * renewal);
        var issued = Math.Min(community.Residents - pending - current,
            (long)Math.Round(arrivals * Math.Min(.8, share * 1.65) * hiring * access));
        return (community with { TemporaryWorkers = current - expired + issued, PendingReturns = pending + expired },
            issued, expired);
    }
}
