using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Server;

internal static class FaithViews
{
    internal static object? Summary(FaithReport? country, FaithDistrict? local, string id)
    {
        if (local != null) return new
        {
            local.Practice,
            local.Tension,
            local.Exclusion,
            Services = local.Outreach,
            Site = FaithPopulation.Shrine(id)
        };
        if (country == null) return null;
        return new
        {
            country.Practice,
            country.Law,
            country.Freedom,
            country.Tolerance,
            country.Tension,
            country.Exclusion,
            country.Polarization,
            country.Relations,
            country.Services,
            country.SchoolInfluence,
            country.Refugees,
            country.Protest,
            History = country.History.Select(y => new
            {
                y.Date,
                y.Practice,
                Shares = Beliefs.Distribution(y.Shares)
            })
        };
    }

    // Members retain local government and law. Only the federal population distribution is combined.
    internal static ImmutableArray<double> Federal(WorldState world, Federation union)
    {
        var mix = new double[Beliefs.Names.Length];
        foreach (var member in world.Countries)
        {
            if (!union.Members.Contains(member.Id) || member.Faith == null) continue;
            var people = member.Development?.Observation.Population ?? 0;
            for (var k = 0; k < mix.Length; k++) mix[k] += people * member.Faith.Shares[k];
        }
        return FaithPopulation.Normalize(mix);
    }

    internal static object Layer(WorldState world, string? group)
    {
        int[] Value(ImmutableArray<double> shares)
        {
            var index = Beliefs.Largest(shares);
            var share = group == null ? shares[index] : Beliefs.Adherents(shares, group);
            return [index, (int)Math.Round(share * 10000)];
        }
        var national = world.Countries.Where(c => c.Faith != null).ToDictionary(c => c.Id, c => Value(c.Faith!.Shares));
        foreach (var union in world.Constitution?.Federations ?? [])
        {
            var value = Value(Federal(world, union));
            national[union.Id] = value;
            foreach (var id in union.Members) national[id] = value;
        }
        return new
        {
            world.Date,
            Beliefs.Names,
            National = national,
            Local = world.Regions.Where(r => r.Faith != null).ToDictionary(r => r.Id, r => Value(r.Faith!.Shares))
        };
    }
}
