#:project ../src/WorldSim.Data/WorldSim.Data.csproj
#:property PublishAot=false

// From the repo root: dotnet run -c Release --file scripts/coalition-audit.cs -- 12
// All runs are in memory. A control has the same synthetic inputs without the initial crisis.
using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

var months = args.Length == 0 ? 12 : int.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture);
var scenario = ScenarioLoader.Load("data/scenarios/00-world.json") with
{
    EventSeed = int.Parse(Environment.GetEnvironmentVariable("WORLDSIM_AUDIT_SEED") ?? "2000", System.Globalization.CultureInfo.InvariantCulture)
};
var initial = new WorldEngine(scenario);
var february = initial.Create();
while (february.Date.Month == 1) february = initial.Advance(february, true);
string[] samples = ["baseline", "remote", "remote-control", "regional", "regional-control", "regional-fresh",
    "natural", "natural-control", "cascade", "cascade-control"];
string[] cases = args.Length > 1 ? args[1..] : samples;
if (months < 1 || cases.Except(samples).Any())
    throw new ArgumentException("Expected a positive month count and known sample names.");
Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = 2 }, Run);

void Run(string sample)
{
    var engine = new WorldEngine(scenario);
    var regional = sample.StartsWith("regional", StringComparison.Ordinal);
    var (leader, target) = regional ? ("CZE", "SVK") : ("FJI", "CZE");
    var world = february;
    var opening = world.Security!;
    if (sample != "baseline")
    {
        var pool = opening.Defense.Where(f => f.ActivePersonnel > 0).Select(f => f.CountryId)
            .Except([leader, target]).Order(StringComparer.Ordinal).ToArray();
        var natural = sample.StartsWith("natural", StringComparison.Ordinal);
        var chain = sample.StartsWith("cascade", StringComparison.Ordinal);
        var first = pool.Take(natural || chain ? 0 : 64).ToArray();
        var second = pool.Skip(first.Length).Take(natural ? 0 : chain ? 96 : 32).ToArray();
        var bloc = first.Concat(second).Append(leader).Append(target).ToHashSet();
        var ties = new Dictionary<string, int>();
        var pacts = opening.DefensePacts;
        if (chain)
        {
            // 24 parallel chains, each four links long. No hostility to the initiator.
            var links = ImmutableArray.CreateBuilder<DefensePact>();
            foreach (var (i, id) in second.Index())
            {
                var previous = i < 24 ? target : second[i - 24];
                ties[BilateralDiplomacy.Key(id, leader)] = 0;
                ties[BilateralDiplomacy.Key(id, previous)] = 100;
                links.Add(new("link-" + id, "Audit " + id, world.Date, false, [previous, id], 100, []));
            }
            pacts = links.ToImmutable();
        }
        else if (!natural)
        {
            pacts = [new("audit", "Audit bloc", world.Date, true, [target, .. second], 100, [])];
            foreach (var id in first.Concat(second))
            {
                ties[BilateralDiplomacy.Key(id, leader)] = first.Contains(id) ? 100 : -100;
                ties[BilateralDiplomacy.Key(id, target)] = second.Contains(id) ? 100 : -100;
            }
        }
        ties[BilateralDiplomacy.Key(leader, target)] = -100;
        var relations = opening.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
        foreach (var (key, value) in ties) relations = relations.SetItem(key, new(value, value));
        world = world with
        {
            Countries = [.. world.Countries.Select(c => !natural && bloc.Contains(c.Id) ? c with { GovernmentSupport = 100 } : c)],
            Security = opening with
            {
                DefensePacts = pacts,
                DiplomaticRelations = relations,
                Disputes = [.. opening.Disputes.Select(d => ties.TryGetValue(BilateralDiplomacy.Key(d.SideA, d.SideB), out var s)
                    ? d with { AttitudeA = s, AttitudeB = s } : d)],
                OpinionCrises = sample.EndsWith("-control", StringComparison.Ordinal) ? null :
                    [new(leader, target, sample == "regional" ? world.Date.AddDays(-5) : world.Date, "audit-crisis")]
            }
        };
    }

    var violations = new HashSet<string>();
    var entrants = new HashSet<string>();
    var opens = new HashSet<string>();
    var involved = new HashSet<string>();
    var onBothSides = new HashSet<string>();
    var peak = 0;
    var peakSameDay = 0;
    var peakNews = 0;
    var later = 0;
    var joint = 0;
    var activeCountries = new HashSet<string>();
    var uncovered = new HashSet<string>();
    var entryDates = new SortedDictionary<DateOnly, int>();
    int totalParticipation = 0, uncoveredParticipation = 0;
    var regionalPolicies = new RegionalServicePolicies(scenario, scenario.Security!);
    var rules = (scenario.Security!.ServiceLosses ?? []).Select(x => (x.CountryId, x.RegionId)).ToHashSet();
    var activePartners = new HashSet<string>();
    string? episode = null;
    DateOnly? crisisClosed = null;
    var energyPairs = new HashSet<string>();
    var goodsPairs = new HashSet<string>();
    double goods = 0, energy = 0;
    var peakEntry = 0;
    double output = 0;
    for (var month = 1; month <= months; month++)
    {
        while (world.Date < february.Date.AddMonths(month))
        {
            var before = world;
            world = engine.Advance(world, true);
            var state = world.Security!;
            var declarations = world.Events.Where(e => e.Type == "war_opened" && e.CauseId == "audit-crisis").ToArray();
            if (declarations.Length > 0) episode = declarations.Single().Id;
            if (world.Events.Any(e => e.Type == "opinion_crisis_closed" && e.CauseId == "audit-crisis"))
                crisisClosed = world.Date;
            peakEntry = Math.Max(peakEntry, world.Events.Count(e => e.Type == "war_entry"));
            if (world.Date.Day == 1 && episode != null &&
                before.Security!.Disputes.FirstOrDefault(w => w.ActiveWarId == episode) is { PeaceOn: null } previous)
            {
                // Only count partners already on opposing sides before the entire settled month.
                var start = world.Date.AddMonths(-1);
                var eligible = previous.Members().Where(p => p.On < start).Select(p => p.CountryId).ToHashSet();
                if (previous.WarSince < start) eligible.UnionWith([leader, target]);
                foreach (var buyer in world.Countries.Where(c => eligible.Contains(c.Id)))
                {
                    foreach (var flow in buyer.EconomyReport?.Suppliers ?? [])
                        if (flow.DeliveredUsd > 1e-6 && eligible.Contains(flow.Supplier) && previous.Opposes(buyer.Id, flow.Supplier))
                        {
                            goodsPairs.Add(BilateralDiplomacy.Key(buyer.Id, flow.Supplier));
                            goods += flow.DeliveredUsd;
                        }
                    foreach (var sale in world.Power?.Countries.GetValueOrDefault(buyer.Id)?.Purchases ?? [])
                        if (sale.InvoiceUsd > 1e-6 && eligible.Contains(sale.Supplier) && previous.Opposes(buyer.Id, sale.Supplier))
                        {
                            energyPairs.Add(BilateralDiplomacy.Key(buyer.Id, sale.Supplier));
                            energy += sale.InvoiceUsd;
                        }
                }
            }
            var news = world.Events.Count(e => e.Type is "war_entry" or "negotiation" or "war_opened" or "foreign_response");
            peakNews = Math.Max(peakNews, news);
            var totals = new Dictionary<string, double>();
            foreach (var front in state.BattleUpdates)
                foreach (var p in front.Participation ?? [])
                    totals[p.CountryId] = totals.GetValueOrDefault(p.CountryId) + p.AllocatedShare;
            if (totals.Values.Any(n => n < 0 || n > 1.000001)) violations.Add("regional capacity");
            var alliancePairs = new HashSet<string>();
            var hostilePairs = new HashSet<string>();
            foreach (var war in state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null && w.DomesticOpposition == null))
            {
                var id = war.ActiveWarId ?? war.Id;
                var members = war.Members().ToArray();
                if (war.WarSince > february.Date) opens.Add(id);
                var sides = members.Select(m => (m.CountryId, m.Ally)).Append((war.SideA, war.SideA)).Append((war.SideB, war.SideB)).ToArray();
                if (sides.Select(x => x.Item1).Distinct().Count() != sides.Length) violations.Add("duplicate member");
                if (members.Any(m => m.On > world.Date || m.On < war.WarSince)) violations.Add("entry date");
                peak = Math.Max(peak, sides.Length);
                foreach (var m in members.Where(m => m.On > february.Date)) entrants.Add(id + "/" + m.CountryId);
                if (members.Length > 0)
                    foreach (var x in sides)
                        foreach (var y in sides.Where(y => string.CompareOrdinal(x.Item1, y.Item1) < 0))
                            (x.Item2 == y.Item2 ? alliancePairs : hostilePairs).Add(BilateralDiplomacy.Key(x.Item1, y.Item1));
                else hostilePairs.Add(BilateralDiplomacy.Key(war.SideA, war.SideB));
                if (war.Campaign is { } c && c.Initiators.Intersect(c.Allies).Any()) violations.Add("campaign overlap");
                if (episode == null || id != episode) continue;
                foreach (var p in members)
                    if (involved.Add(p.CountryId)) entryDates[p.On] = entryDates.GetValueOrDefault(p.On) + 1;
                involved.UnionWith([leader, target]);
                var history = WarCoalition.Members(war.Partners, war.Councils).ToArray();
                var additional = regionalPolicies.Additional(state).Select(p => (p.CountryId, p.RegionId)).ToHashSet();
                joint = history.Count(m => m.JointDeclaration);
                later = history.Count(m => !m.JointDeclaration && m.On.DayNumber - war.WarSince!.Value.DayNumber >= 30);
                var today = state.BattleUpdates.Where(b => war.Battles.Any(f => f.Id == b.BattleId) && b.Calculation != null)
                    .SelectMany(b => b.Participation ?? []).Select(p => p.CountryId).Union(war.Campaign?.Engaged ?? []).ToArray();
                activeCountries.UnionWith(today);
                activePartners.UnionWith(today.Except([leader, target]));
                foreach (var b in state.BattleUpdates.Where(b => war.Battles.Any(f => f.Id == b.BattleId) && b.Calculation != null))
                    foreach (var p in b.Participation ?? [])
                    {
                        totalParticipation++;
                        if (rules.Contains((p.CountryId, b.RegionId!)) || additional.Contains((p.CountryId, b.RegionId!))) continue;
                        uncovered.Add(p.CountryId);
                        uncoveredParticipation++;
                    }
                peakSameDay = Math.Max(peakSameDay, today.Length);
            }
            onBothSides.UnionWith(alliancePairs.Intersect(hostilePairs));
        }
        if (!engine.CanRestore(world)) violations.Add("restore");
        var d = episode == null ? null : world.Security!.Disputes.SingleOrDefault(w => w.ActiveWarId == episode);
        var h = d?.Chronicle;
        var observation = world.Countries.Select(c => c.Development!.Observation).ToArray();
        output += observation.Sum(c => c.RealOutputUsd);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            sample, month, world.Date, scenario.EventSeed, newWars = opens.Count, entries = entrants.Count, peak,
            d?.WarSince, d?.PeaceOn, frontCount = d?.Battles.Length, signatories = d == null ? 0 : joint + 1,
            members = involved.Count, exits = d == null ? 0 : WarCoalition.Members(d.Partners, d.Councils).Count(p => p.LeftOn != null), later, active = activeCountries.Count, activePartners = activePartners.Count,
            missingRegionalLossRule = uncovered.Count, totalParticipation, uncoveredParticipation, entryDates,
            peakSameDay, peakNews, peakEntry, crisisClosed,
            energyPairs = energyPairs.Count, goodsPairs = goodsPairs.Count, energy, goods,
            h?.FirstContact, h?.Days, h?.Rounds, h?.QuietDays, h?.ServiceDeaths, h?.CivilDeaths, h?.Displaced,
            h?.CostUsd, h?.CapitalLossUsd, output, population = observation.Sum(o => o.Population),
            contradictoryPairs = onBothSides.Count, violations = violations.Order().ToArray()
        }));
    }
}
