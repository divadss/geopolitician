using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState CloseNationalPlans(WorldState opening, WorldState world)
    {
        var countries = world.Countries.ToBuilder();
        var events = world.Events.ToBuilder();
        var previous = opening.Countries.ToDictionary(c => c.Id);
        var defense = (world.Security?.Defense ?? []).ToDictionary(f => f.CountryId);
        var wars = (world.Security?.Disputes ?? []).Where(d => d.WarSince != null && d.PeaceOn == null).ToArray();
        // Compare value-added shares in one currency, independent of country ordering.
        var shares = new Dictionary<string, double>();
        var total = 0d;
        foreach (var (i, c) in world.Countries.Index())
        {
            var rate = world.Currencies[_countryCurrencies[i]].UnitsPerDollar;
            foreach (var sector in c.EconomyReport?.Industries ?? [])
            {
                var value = Math.Max(0, sector.ValueAdded) / rate;
                shares[sector.Name] = shares.GetValueOrDefault(sector.Name) + value;
                total += value;
            }
        }
        foreach (var name in shares.Keys) shares[name] /= Math.Max(.001, total);
        foreach (var (i, c) in world.Countries.Index())
        {
            if (c is not { Institutions.HasState: true, Development: not null, EconomyReport: not null, Progress: { } progress } ||
                !previous.TryGetValue(c.Id, out var before)) continue;
            var conversion = defense.GetValueOrDefault(c.Id)?.Stores?.Conversion ?? 0;
            var course = NationalPlanning.Close(before, c, world.Date, wars.Any(w => w.Involves(c.Id)),
                conversion, shares, previous, events);
            countries[i] = c with { Progress = progress with { Course = course } };
        }
        return world with { Countries = countries.MoveToImmutable(), Events = events.ToImmutable() };
    }
}
