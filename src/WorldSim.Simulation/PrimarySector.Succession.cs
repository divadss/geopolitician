using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class PrimarySector
{
    // Allocate the opening survey once in its original borders. A country's
    // successor inherits the regional endowment, not a second national survey.
    private static IEnumerable<CountryDefinition> SurveyAreas(Scenario scenario)
    {
        var roots = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var state in scenario.Successions)
            roots[state.Id] = roots.GetValueOrDefault(state.Parent, state.Parent);
        var territories = scenario.Countries.GroupBy(c => roots.GetValueOrDefault(c.Id, c.Id));
        foreach (var group in territories)
        {
            // Several surveyed territories may start under one government.
            // Keep a joint survey if separate land totals were not reported.
            var parent = group.First(c => c.Id == group.Key);
            string Source(RegionDefinition r) => r.PopulationArea is { } area && area != parent.Id &&
                Catalog.GetValueOrDefault(area) is { Farms: > 0 } ? area : parent.Id;
            foreach (var zone in group.SelectMany(c => c.Regions).GroupBy(Source))
                yield return parent with { Id = zone.Key, Regions = [.. zone] };
        }
    }

    internal static (RuralInventory? Retained, RuralInventory? Released) Partition(Scenario scenario, WorldState world,
        CountryState parent, CountryDefinition territory, IReadOnlyDictionary<string, int> regionIndex,
        HashSet<string> leaving, double populationShare)
    {
        var stocks = parent.InheritedRural;
        if (stocks == null)
        {
            if (parent.Primary is not { } last) return (null, null);
            stocks = new(last.Nitrogen.Closing, last.Feed.Closing, last.Timber.Closing, last.MillCapacity,
                last.Paper, last.Recycled);
        }
        var basis = Opening.GetValue(scenario, Allocate);
        double totalFields = 0, fields = 0, totalFeed = 0, feed = 0, totalWood = 0, wood = 0;
        foreach (var r in territory.Regions)
        {
            var b = basis[r.Id];
            var district = world.Regions[regionIndex[r.Id]].RuralLand ?? b.District;
            var grazing = b.Feed * district.Farm.Herd;
            totalFields += district.Land.Fields;
            totalFeed += grazing;
            totalWood += b.WoodDemand;
            if (!leaving.Contains(r.Id)) continue;
            fields += district.Land.Fields;
            feed += grazing;
            wood += b.WoodDemand;
        }
        double Portion(double local, double all) => Unit(all > 0 ? local / all : populationShare);
        var share = Portion(wood, totalWood);
        var child = new RuralInventory(stocks.Nitrogen * Portion(fields, totalFields), stocks.Feed * Portion(feed, totalFeed),
            stocks.Timber * share, stocks.MillCapacity * share, stocks.Paper * share, stocks.Recycled * share);
        return (new(stocks.Nitrogen - child.Nitrogen, stocks.Feed - child.Feed, stocks.Timber - child.Timber,
            stocks.MillCapacity - child.MillCapacity, stocks.Paper - child.Paper, stocks.Recycled - child.Recycled), child);
    }
}
