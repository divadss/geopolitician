using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class MaritimeAccounts
{
    // Estimates are subsets of the existing industry and employment accounts.
    internal static Dictionary<string, Shipyard> Yards(Scenario scenario, WorldState world)
    {
        var ports = (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode == "port")
            .Select(t => t.RegionId).ToHashSet();
        var regions = world.Regions.ToDictionary(r => r.Id);
        var rates = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var yards = new Dictionary<string, Shipyard>();
        foreach (var country in scenario.Countries)
        {
            foreach (var r in country.Regions.Where(r => ports.Contains(r.Id)))
            {
                var industry = regions[r.Id].Accounts?.Production.Industry;
                var opening = r.MonthlyOutputMillions * .77 * r.IndustrialShare;
                var rate = rates[country.CurrencyId];
                var capacity = .018 * Math.Max(opening, industry?.GrossOutput ?? 0) / rate;
                if (capacity <= 0) continue;
                var jobs = (int)Math.Round(.018 * (industry?.Jobs ?? r.Population * .42 * r.IndustrialShare));
                var output = .018 * Math.Max(0, industry?.GrossOutput ?? opening) / rate;
                yards.Add(r.Id, new(r.Id, jobs, capacity, output));
            }
        }
        return yards;
    }

    internal static DefenseState Account(DefenseState state, DateOnly date, double rate,
        IEnumerable<Shipyard> yards, bool opening)
    {
        var composition = state.Composition;
        var navy = composition?.Services.FirstOrDefault(s => s.Plan.Branch == MilitaryBranch.Navy);
        if (composition == null || navy == null || navy.Plan.Personnel is not > 0) return state with { Navy = null };
        var staff = navy.Plan.Personnel.Value;
        var groups = ArmyFormations.For(composition).Where(g => g.Branch == MilitaryBranch.Navy && g.Personnel > 0)
            .GroupBy(g => g.Home).OrderBy(g => g.Key, StringComparer.Ordinal).ToArray();
        var previous = state.Navy?.Fleets.ToDictionary(f => f.Id) ?? [];
        var entries = new List<(FleetEntry Fleet, string Location)>();
        var remaining = staff;
        foreach (var group in groups)
        {
            var people = Math.Min(remaining, group.Sum(g => g.Personnel));
            remaining -= people;
            Add(group.Key, people, string.Join(", ", group.Select(g => g.RegionId).Distinct().Order(StringComparer.Ordinal)));
        }
        if (remaining > 0) Add("unassigned", remaining, "unassigned");

        void Add(string home, int people, string location)
        {
            // Accounting divisions share the locations of their home group.
            var count = Math.Clamp((people + 9999) / 10000, 1, 6);
            for (var i = 0; i < count && i < people; i++)
            {
                var id = FormattableString.Invariant($"{state.CountryId}/{home}/{i + 1}");
                var seed = id.Aggregate(17u, (n, ch) => unchecked(31 * n + ch));
                var prior = previous.GetValueOrDefault(id);
                var crew = people / count + (i < people % count ? 1 : 0);
                entries.Add((new(id, home, crew, prior?.AgeYears ?? (8 + seed % 170 / 10d),
                    prior?.Since ?? date, prior?.History ?? []), location));
            }
        }

        var domestic = yards.OrderBy(y => y.RegionId, StringComparer.Ordinal).ToImmutableArray();
        var avgAge = entries.Sum(e => e.Fleet.AgeYears * e.Fleet.Personnel) / staff;
        // The extra operating bill competes only with this service's investment envelope.
        var pressure = Math.Clamp((avgAge - 8) * .009, 0, .35);
        var extra = Math.Min((navy.Investment ?? 0) * .55, (navy.Operations ?? 0) * pressure);
        var capital = navy.Investment - extra;
        var local = Math.Min(capital ?? 0, domestic.Sum(y => y.OutputUsd) * rate);
        var renewal = navy.Spent > 0 ? Math.Clamp(((capital ?? 0) * .65 + local * .35) / navy.Spent.Value / 24, 0, .015) : 0;
        var fleets = entries.Select(e =>
        {
            var f = e.Fleet;
            if (opening) return f;
            var age = (f.AgeYears + 1d / 12) * (1 - renewal);
            var row = new FleetMonth(date, e.Location, f.Personnel, age, navy.Spent * f.Personnel / staff);
            return f with { AgeYears = age, History = [.. f.History.TakeLast(11), row] };
        }).ToImmutableArray();
        var updated = navy with { Operations = navy.Operations + extra, Investment = capital };
        return state with
        {
            Navy = new(fleets, navy.Spent.HasValue ? extra : null, capital.HasValue ? local : null, domestic)
            { YardOrdersUsd = rate > 0 ? local / rate : 0 },
            Composition = composition with { Services = composition.Services.Replace(navy, updated) }
        };
    }

    internal static SecurityState? Register(Scenario scenario, WorldState world, SecurityState? security,
        IReadOnlyDictionary<string, Shipyard> yards, DateOnly date, bool opening = false)
    {
        if (security == null) return null;
        var rates = world.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);
        var currency = scenario.Countries.ToDictionary(c => c.Id, c => rates[c.CurrencyId]);
        var owners = ArmyFormations.RegionOwners(scenario);
        var authorities = (security.Administration ?? []).ToDictionary(a => a.RegionId, a => a.AccountingAuthority);
        var domestic = yards.Values.ToLookup(y => authorities.GetValueOrDefault(y.RegionId, owners[y.RegionId]));
        return security with
        {
            Defense = [.. security.Defense.Select(d => Account(d, date, currency[d.CountryId], domestic[d.CountryId], opening))]
        };
    }
}
