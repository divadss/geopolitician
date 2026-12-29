using System.Collections.Frozen;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed record PriceFactors(double Coast, double Transport, double Production, double Services,
    double SelfReliance, double Land, double Administration)
{
    public double Adjustment => Math.Clamp(Coast + Transport + Production + Services + SelfReliance + Land + Administration, -25, 45);

    internal PriceFactors RelativeTo(PriceFactors other) => new(
        Math.Round(Coast - other.Coast, 5), Math.Round(Transport - other.Transport, 5),
        Math.Round(Production - other.Production, 5), Math.Round(Services - other.Services, 5),
        Math.Round(SelfReliance - other.SelfReliance, 5), Math.Round(Land - other.Land, 5),
        Math.Round(Administration - other.Administration, 5));
}

public sealed record RegionPrice(string Id, int Credits, double OutputPoints, double PopulationPoints, double AreaPoints,
    PriceFactors Factors, long Residents, double OutputUsd, double AreaKm2, double CoastKm, string Port,
    int Neighbours, int ExternalNeighbours, bool Airport, double? HarvestCover, double? EnergyCover, double? FoodMonths);

// A once-per-scenario tariff. In-game inflation, paid interventions and damage
// cannot lower the purchase price. Each score is relative to the same benchmark.
public static class StatePrices
{
    public static int Round(double credits) => checked(25 * (int)Math.Round(credits / 25, MidpointRounding.AwayFromZero));

    public static FrozenDictionary<string, RegionPrice> Prepare(Scenario scenario, WorldState opening)
    {
        if (scenario.StatePriceReference is not { } basis) return FrozenDictionary<string, RegionPrice>.Empty;
        if (opening.Date != scenario.Start || opening.Revision != 0)
            throw new ArgumentException("Pricing requires the unmodified opening.", nameof(opening));

        var network = scenario.Security?.FormationNetwork;
        var owners = scenario.Countries.SelectMany(c => c.Regions.Select(r => (r.Id, Owner: c.Id)))
            .ToDictionary(x => x.Id, x => x.Owner, StringComparer.Ordinal);
        var links = owners.Keys.ToDictionary(k => k, _ => new HashSet<string>(StringComparer.Ordinal), StringComparer.Ordinal);
        foreach (var edge in network?.Links ?? [])
        {
            if (edge.SeaCrossing || edge.FleetOnly || edge.BorderKm is not > 0 ||
                !links.TryGetValue(edge.From, out var from) || !links.TryGetValue(edge.To, out var to)) continue;
            from.Add(edge.To);
            to.Add(edge.From);
        }
        var ports = (network?.OceanPorts() ?? []).ToHashSet(StringComparer.Ordinal);
        var inland = (network?.InlandPorts ?? []).ToHashSet(StringComparer.Ordinal);
        var transport = (scenario.CivilTransport?.Terminals ?? []).ToLookup(t => t.RegionId, StringComparer.Ordinal);
        var beds = (scenario.Tourism?.Destinations ?? []).ToDictionary(t => t.RegionId, t => t.Beds, StringComparer.Ordinal);
        var homes = (scenario.Migration?.Regions ?? []).ToDictionary(t => t.RegionId, t => t.HousingCapacity, StringComparer.Ordinal);
        var food = (scenario.FoodMarket?.Regions ?? []).ToDictionary(t => t.RegionId, StringComparer.Ordinal);
        var capitals = (scenario.CapitalRegions ?? []).ToHashSet(StringComparer.Ordinal);
        var troops = (opening.Security?.Stations?.Sites ?? []).Where(t => t.Status == "Active" && t.Permanent > 0 &&
            owners.GetValueOrDefault(t.Region) == t.Country).ToLookup(t => t.Region, StringComparer.Ordinal);
        var rates = opening.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar, StringComparer.Ordinal);
        var regions = opening.Regions.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var sheets = new Dictionary<string, RegionPrice>(regions.Count, StringComparer.Ordinal);

        foreach (var country in scenario.Countries)
            foreach (var r in country.Regions)
            {
                var id = r.Id;
                var live = regions[id];
                var op = r.Opening ?? country.Opening ?? OpeningStatistics.Default;
                var coast = network?.LandingCoasts?.GetValueOrDefault(id);
                var terminals = transport[id].Where(t => t.Mode == "port").ToArray();
                var sea = terminals.Length > 0 && !inland.Contains(id) && !terminals.Any(t => t.Caspian) &&
                    (coast != null || ports.Contains(id));
                var harbour = Harbour(coast, terminals, sea);
                var airport = transport[id].Where(t => t.Mode == "airport").Sum(t => t.MonthlyCapacity.Passengers);
                var adjacent = links[id];
                var external = adjacent.Select(k => owners[k]).Where(k => k != country.Id).Distinct().Count();
                var t = live.Transport;
                var traffic = t == null ? 0 : 3.5 * Math.Sqrt(t.MotorwayAccess * t.MotorwayQuality / 10000) +
                    3.5 * Math.Sqrt(t.RailAccess * t.RailQuality / 10000) + (string.IsNullOrEmpty(t.River) ? 0 : 1.7);
                traffic += 3.6 * Saturate(airport, 225000) + 1.8 * Saturate(adjacent.Count, 3) + 3.5 * Saturate(external, 1);

                var residents = Math.Max(1, r.Population);
                var production = 4 * Unit((live.Technology - .35) / .8) + 2.4 * Unit(r.IndustrialShare / .5) +
                    1.6 * Unit((r.Labor?.IndustrialJobShare ?? r.IndustrialShare) / .45) +
                    2 * Saturate(beds.GetValueOrDefault(id) * 1000d / residents, 20) +
                    3 * Unit(op.Employment * op.LaborForceShare / .6);
                var housing = (double)homes.GetValueOrDefault(id, residents) / residents;
                var services = 3.2 * live.EducationCoverage + 3.2 * live.HealthCoverage + 1.5 * (r.OpeningUrban ?? .5) +
                    1.5 * Unit((housing - .90) / .24) + 1.6 * Unit((op.Satisfaction - 25) / 60);
                var f = food.GetValueOrDefault(id);
                double? harvest = f is { MonthlyDemand: > 0 } ? f.AnnualHarvest / (12 * f.MonthlyDemand) : null;
                double? stock = f is { MonthlyDemand: > 0 } ? f.OpeningStock / f.MonthlyDemand : null;
                var needs = r.EssentialEnergy + r.IndustrialEnergy;
                double? energy = needs > 0 ? r.EnergyProduction / needs : null;
                var autonomy = 5 * Unit(harvest / 1.35 ?? .5) + 1.7 * Unit(stock / 9 ?? .5) +
                    4.8 * Unit(energy / 1.35 ?? .5) + 1.5 * (needs > 0 ? Unit(r.OpeningEnergyStock / needs / .4) : .5);
                var land = Geography(scenario.History?.PhysicalAtlas?.Regions.GetValueOrDefault(id),
                    scenario.SeismicRegions?.Contains(id) == true, scenario.VolcanicRegions?.Contains(id) == true);
                var forces = troops[id];
                var administration = (capitals.Contains(id) ? 3.5 : 0) +
                    2.5 * Saturate(forces.Sum(x => x.Permanent) * 1000d / residents, 6) +
                    2 * Unit(forces.Select(x => x.Branch).Distinct().Count() / 3d);
                var port = !sea ? terminals.Length > 0 ? "inland" : "none" :
                    terminals.All(x => x.SmallLanding) ? "landing" : "ocean";
                sheets.Add(id, new(id, 0, 0, 0, 0, new(harbour, traffic, production, services, autonomy, land, administration),
                    r.Population, live.RealOutput * 12 / rates[country.CurrencyId], r.AreaKm2, coast?.Km ?? 0, port,
                    adjacent.Count, external, airport > 0, harvest, energy, stock));
            }
        if (!sheets.TryGetValue(basis, out var reference) || reference.Residents <= 0 ||
            reference.OutputUsd <= 0 || reference.AreaKm2 <= 0)
            throw new InvalidDataException("A founding tariff needs a valid reference region.");
        return sheets.ToFrozenDictionary(p => p.Key, p => Price(p.Value, reference), StringComparer.Ordinal);
    }

    private static double Unit(double value) => Math.Clamp(value, 0, 1);
    private static double Saturate(double value, double half) => Math.Max(0, value) / (half + Math.Max(0, value));

    private static double Harbour(LandingCoast? coast, CivilTerminal[] ports, bool ocean)
    {
        var points = coast == null ? 0 : 4.5 + 3.5 * Saturate(coast.Km, 90) *
            (1 - .30 * coast.Steep - .22 * coast.Shoal - .12 * coast.Exposure);
        if (ports.Length == 0) return points;
        // Never add tonnes, energy and passenger throughput in their original units.
        var score = 5 + 5 * Saturate(ports.Sum(t => t.MonthlyCapacity.Food), 25) +
            1.2 * Saturate(ports.Sum(t => t.MonthlyCapacity.Energy), .03) +
            .8 * Saturate(ports.Sum(t => t.MonthlyCapacity.Passengers), 100000);
        return points + score * (ocean ? 1 : .30) * (ports.All(t => t.SmallLanding) ? .40 : 1) +
            (ocean && coast == null ? 3 : 0);
    }

    private static double Geography(PhysicalRegion? atlas, bool quake, bool volcano)
    {
        var land = atlas?.LandCover;
        var ground = land?.Quality == "Area-weighted grid" ?
            1.25 * Unit(land.Shares.GetValueOrDefault("Cropland") / .45) +
            1.25 * Unit(land.Shares.GetValueOrDefault("Forest") / .6) +
            1.5 * (1 - land.Shares.GetValueOrDefault("Snow and ice") - land.Shares.GetValueOrDefault("Bare ground")) : 2;
        var climate = atlas?.Climate?.Shares;
        return ground + 1.2 * (1 - (climate?.GetValueOrDefault("Arid") ?? .5)) +
            .8 * (1 - (climate?.GetValueOrDefault("Polar") ?? .5)) -
            (quake ? 1.2 : volcano ? 1 : 0) - (quake && volcano ? .3 : 0);
    }

    // Sum underlying quantities, not rounded regional prices. The opening
    // tariff already expresses local adjustments relative to the reference.
    public static int National(IReadOnlyList<RegionPrice> regions, RegionPrice basis)
    {
        if (regions.Count == 0) throw new ArgumentException("Missing territory.");
        if (regions.Count == 1) return regions[0].Credits;
        var (output, people, size) = Points(regions.Sum(r => r.OutputUsd), regions.Sum(r => r.Residents),
            regions.Sum(r => r.AreaKm2), basis);
        var adjustment = regions.Sum(r => r.Factors.Adjustment * Math.Max(1L, r.Residents)) /
            regions.Sum(r => Math.Max(1d, r.Residents));
        return Math.Max(250, Round((output + people + size) * (1 + adjustment / 100)));
    }

    private static (double, double, double) Points(double usd, long residents, double km2, RegionPrice basis)
    {
        var area = Math.Sqrt(km2 / basis.AreaKm2);
        return (550 * Math.Pow(Math.Max(0, usd) / basis.OutputUsd, .4),
            350 * Math.Pow((double)residents / basis.Residents, .4), 200 * area / (1 + area));
    }

    private static RegionPrice Price(RegionPrice region, RegionPrice basis)
    {
        var (output, people, size) = Points(region.OutputUsd, region.Residents, region.AreaKm2, basis);
        var factors = region.Factors.RelativeTo(basis.Factors);
        var credits = Math.Max(250, Round((output + people + size) * (1 + factors.Adjustment / 100)));
        return region with { Credits = credits, OutputPoints = output, PopulationPoints = people, AreaPoints = size, Factors = factors };
    }
}
