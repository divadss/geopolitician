using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class MaterialMarket
{
    // Opening districts within the historical producing footprint. No country-specific operating rules.
    private static readonly string[] Districts =
    [
        "AU-WA BR-PA BR-MG IN-OR US-MN ZA-NC KZ-KUS SE-BD", "CL-AN CL-AT US-AZ AU-QLD ZM-08 PL-DS CD-KA CA-ON",
        "CL-AN AU-WA", "RU-KYA RU-MUR CA-ON CA-MB AU-WA ID-SN ID-SG ZA-NW", "AU-NT AU-SA BR-BA CA-SK CN-JX CN-XJ CZ-63 CZ-51 FR-87 DE-SN DE-TH HU-BA IN-JH KZ-YUZ KZ-KZY NA-ER NE-1 PK-PB PT-18 RO-SV RU-ZAB ZA-NW ZA-GT ES-SA UA-35 US-WY US-NE US-TX UZ-NW " +
        "DZ-11 AR-U BG-16 CF-BK CD-KA GRL FI-13 GA-2 GR-A ID-KB IT-BG IR-25 JP-33 MW-RU MX-CHH MN-061 PE-PUN SI-NORTHWEST SO-GA SE-O TH-54 TR-66 VN-27 ZW-MC",
        "US-NV AU-WA CN-SD CA-ON", "CN-NM CN-JX", "MA-09 US-FL", "ZA-NW ZA-LP RU-KYA CA-ON",
        "ZA-NW ZA-LP IN-OR", "ZA-NC AU-NT IN-OR", "RU-SA AU-WA ZA-NC",
        "CD-KA ZM-08 RU-KYA CA-ON AU-WA", "AU-QLD AU-WA GN-BK BR-PA IN-OR", "CN-SD", "CN-JX",
        "AU-WA ZA-NL", "AU-QLD US-AK IN-RJ", "CN-YN ID-BB", "AU-QLD", "US-NC",
        "CA-SK RU-PER", "CN-GX", "CN-YN", "AU-WA CD-NK CD-SK", "CL-AN US-CO", "RU-KYA ZA-NW ZA-LP CA-ON"
    ];

    private sealed class Geography
    {
        internal readonly Dictionary<string, int> Owners = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, RegionState> Regions;
        internal readonly HashSet<string> Seized = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, CountryDefinition> Origins;
        internal readonly RegionDefinition?[] Hubs;
        internal readonly double[] Damage;
        internal Geography(WorldState world, Scenario scenario, Dictionary<string, int> indices)
        {
            Regions = world.Regions.ToDictionary(r => r.Id);
            Origins = scenario.Countries.ToDictionary(c => c.Id);
            Hubs = new RegionDefinition?[indices.Count];
            Damage = new double[indices.Count];
            foreach (var c in scenario.Countries)
                if (indices.TryGetValue(c.Id, out var i))
                    foreach (var r in c.Regions) Owners[r.Id] = i;
            foreach (var c in world.Constitution?.States ?? [])
                if (c.Since <= world.Date && indices.TryGetValue(c.Id, out var i))
                    foreach (var id in c.Regions) Owners[id] = i;
            foreach (var a in world.Security?.Administration ?? [])
                if (a.EffectiveOn <= world.Date && indices.TryGetValue(a.AccountingAuthority, out var i)) Owners[a.RegionId] = i;
            var weight = new double[indices.Count];
            foreach (var c in scenario.Countries)
                foreach (var r in c.Regions)
                    if (Owners.TryGetValue(r.Id, out var i) && Regions.TryGetValue(r.Id, out var current))
                    {
                        if (Hubs[i] == null || r.MonthlyOutputMillions > Hubs[i]!.MonthlyOutputMillions) Hubs[i] = r;
                        var value = r.MonthlyOutputMillions * r.IndustrialShare;
                        weight[i] += value;
                        Damage[i] += InfrastructureLedger.Industry(current) * value;
                    }
            for (var i = 0; i < weight.Length; i++) Damage[i] /= Math.Max(.001, weight[i]);
            foreach (var o in world.Security?.Occupations ?? [])
                if (o.Since <= world.Date && !(o.WithdrawalOn <= world.Date) && !(o.CessionOn <= world.Date) &&
                    indices.TryGetValue(o.Controller, out var i))
                {
                    Owners[o.RegionId] = i;
                    Seized.Add(o.RegionId);
                }
        }

        internal List<MineSite>?[] Allocate(WorldState world, Scenario scenario, int k)
        {
            var result = new List<MineSite>?[world.Countries.Length];
            void Place(MineSite site, int fallback)
            {
                var owner = Owners.GetValueOrDefault(site.Region, fallback);
                (result[owner] ??= []).Add(site);
            }
            foreach (var (i, c) in world.Countries.Index())
            {
                var old = Previous(c, k);
                if (old is { Sites.IsDefaultOrEmpty: false })
                {
                    foreach (var s in old.Sites)
                        Place(old.Reserves <= 0 && s.Economic > 0 ? s with { Economic = 0, Capacity = 0 } : s, i);
                    continue;
                }
                // A settled empty ledger means that a mine was lost, not a fresh historical opening.
                if (old?.Processing != null) continue;
                var deposit = old?.Deposit ?? Surveys[k].GetValueOrDefault(c.Id).Deposit;
                if (deposit is not { InitialTonnes: > 0 } || !Origins.TryGetValue(c.Id, out var origin)) continue;
                var candidates = origin.Regions.Where(r => Regions.ContainsKey(r.Id)).ToArray();
                var locations = candidates.Where(r => Districts[k].Split(' ').Contains(r.Id)).ToArray();
                if (locations.Length == 0)
                    locations = [..candidates.OrderByDescending(r=>(RegionalProfile.Specialization(r.Id)=="Mining"?5:1)*
                        Math.Sqrt(r.AreaKm2+1)*(.5+r.IndustrialShare)*(.5+Sample(r.Id))).Take(candidates.Length>=12?2:1)];
                var rest = old?.Reserves ?? deposit.InitialTonnes;
                for (int n = 0; n < locations.Length; n++)
                {
                    var r = locations[n];
                    var share = locations.Length == 1 ? 1 : n == 0 ? .68 : .32 / (locations.Length - 1);
                    var initial = deposit.InitialTonnes * share;
                    var annual = deposit.AnnualTonnes * share;
                    var grade = .81 + .44 * Sample(r.Id);
                    Place(new(r.Id, initial, annual, grade, deposit.Finite ? rest * share : Math.Max(rest * share, initial * (1.4 + grade)),
                        rest * share, (old is { Capacity: > 0 } ? old.Capacity * share : annual / 12 * 1.08), 0, 0, 0, 0, 0, 0, 0, 0,
                        Quality: deposit.Quality, Finite: deposit.Finite), i);
                }
                double Sample(string id) => RandomEventCalendar.Sample(2000, scenario.Start, Ores[k].Name, id);
            }
            return result;
        }
    }

    // A prospect is an additional shaft within a mapped district. Transfer the uneconomic
    // part out of the parent deposit instead of copying rock into the project.
    private static void StartShaft(List<MineSite> sites, int index, double price, double cost, double funded)
    {
        var source = sites[index];
        if (source.Discovery <= 0 || source.Finite || source.Occupied || source.Capacity <= 0 ||
            sites.Count(s => s.Region == source.Region) > 1 || (price < cost * 1.08 && funded <= 0)) return;
        var reserve = source.Discovery;
        var potential = Math.Min(source.Geological - source.Economic, reserve);
        var rate = Math.Min(.24 * source.Annual, reserve / 16);
        if (rate <= 0) return;
        sites[index] = source with { Economic = source.Economic - reserve, Geological = source.Geological - reserve - potential, Discovery = 0 };
        sites.Add(new(source.Region, reserve, rate, Math.Max(.64, .94 * source.Grade), reserve + potential, reserve, 0, 0,
            reserve, 0, 0, 0, 42, rate / 12, 0, Quality: source.Quality));
    }

    // Each site represents a district with several shifts and pits. After a year of
    // cash losses, idle one twelfth at a time. Viable shifts can return before closure.
    internal static (int Losses, double Staffed) MineShifts(int previous, double price, double cost)
    {
        var losses = price < cost * .87 ? Math.Min(24, previous + 1) :
            Math.Max(0, Math.Min(previous, 24) - (price >= cost * .98 ? 3 : 1));
        return (losses, 1 - Math.Max(0, losses - 12) / 12d);
    }

    private static MineSite Operate(WorldState world, Scenario scenario, Geography geography, CountryState c,
        MineSite s, int k, double price, double tech, MineralDirective? directive, int sites, out double cost)
    {
        var ore = Ores[k];
        var r = geography.Regions[s.Region];
        var occupied = geography.Seized.Contains(s.Region);
        var water = Math.Clamp(1 - .24 * (r.Community?.Stress ?? 0) - .16 * (r.Community?.DroughtStress ?? 0), .55, 1);
        var rail = r.Transport is not { } t ? 1 : Math.Clamp(.84 + .001 * (t.RailAccess + t.RailQuality) + .0005 * t.MotorwayQuality, .84, 1);
        var logistics = rail * (1 - InfrastructureLedger.Transport(r));
        var power = Math.Clamp(r.EnergyCoverage, 0, 1);
        var depth = Math.Clamp(1 - s.Economic / Math.Max(1e-12, s.Initial), 0, 1);
        var resistance = Math.Clamp(.91 * s.Opposition + .09 * s.Pollution * (1.35 - .007 * r.Satisfaction), 0, 1);
        var modern = Math.Min(1, s.Modernisation + .002 * s.ForeignShare);
        cost = ore.Cost * (.79 + .72 * depth + .12 * (1 - water) + .11 * resistance) /
            (tech * s.Grade * (1 + .18 * modern) * (.75 + .25 * logistics));
        var (losses, staffed) = MineShifts(s.LossMonths, price, cost);
        // A surveyed deposit with no mine requires a financed opening. Assign
        // design throughput once, but no output until construction has finished.
        if (s.Annual == 0 && s.Economic > 0 && !occupied && world.Date > scenario.Start.AddMonths(1) &&
            (directive?.ExpansionUsd > 0 || price > 1.15 * Math.Max(cost, ore.Cost) && s.Economic > 1000))
        {
            var design = Math.Min(ore.WorldTonnes * .025, s.Economic / 35);
            s = s with { Annual = design, BuildMonths = 43, Project = design / 12 };
        }
        var baseCapacity = s.Annual / 12;
        var capital = Math.Max(1e-6, s.Annual * ore.Cost / 1e6 * sites);
        var paid = Math.Min(1, (directive?.ExpansionUsd ?? 0) / capital * 5);
        var survey = Math.Min(1, (directive?.ExplorationUsd ?? 0) / capital * 20);
        var funds = Math.Clamp(1 - (c.EconomyReport?.Funding?.Stress ?? 0) + .5 * s.ForeignShare - (s.Nationalised ? .08 : 0), 0, 1);
        var test = RandomEventCalendar.Sample(scenario.EventSeed, world.Date, ore.Name, s.Region);
        var discovery = s.Finite || occupied || test >= .003 * tech * funds + .65 * survey ? 0 :
            Math.Min(Math.Max(0, s.Geological - s.Economic), s.Annual * (.7 + tech + 2 * survey));
        var project = s.Project;
        var months = s.BuildMonths;
        var capacity = s.Capacity;
        if (!occupied && months > 0 && --months == 0)
        {
            capacity += project;
            project = 0;
            modern = Math.Min(1, modern + .12);
        }
        var profitable = Math.Clamp((price / cost - .94) * 2 + .18 * s.ForeignShare, 0, 1);
        if (months > 0 && paid > 0) project += baseCapacity * .14 * paid;
        if (!occupied && baseCapacity > 0 && months == 0 && s.Economic + discovery > capacity * 12 &&
            (paid > 0 || (price > ore.Cost * 1.04 || capacity == 0) && test < .14 * funds * profitable))
        {
            months = capacity <= 0 ? 42 : 24;
            project = baseCapacity * (capacity <= 0 ? 1 : .16 + .22 * paid);
        }
        if (!occupied && losses < 12 && capacity > 0)
        {
            modern = Math.Min(1, modern + .0015 * profitable * funds + .20 * paid);
            capacity += Math.Min(Math.Max(0, baseCapacity * 3 - capacity), baseCapacity * (.0028 * profitable * funds + .04 * paid));
        }
        if (staffed <= 0 || s.Economic <= 0) capacity = 0;
        var efficiency = water * logistics * power * (1 - InfrastructureLedger.Industry(r)) * (1 - .38 * resistance) *
            (occupied ? .38 : 1) * Math.Clamp(price / cost, .25, 1);
        var output = Math.Min(s.Economic, capacity * staffed * efficiency);
        var pollution = Math.Clamp(.986 * s.Pollution + .0035 * output / Math.Max(.000001, baseCapacity) / s.Grade * (1 - .62 * modern), 0, 1);
        return s with
        {
            Economic = s.Economic - output + discovery,
            Geological = s.Geological - output,
            Discovery = discovery,
            Capacity = capacity,
            Output = output,
            LossMonths = losses,
            Pollution = pollution,
            Opposition = resistance,
            Project = project,
            BuildMonths = months,
            Modernisation = modern,
            Occupied = occupied
        };
    }
}
