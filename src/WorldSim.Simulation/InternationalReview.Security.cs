using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class InternationalReview
{
    // Personnel are earmarked from the active force, never recruited or added to the roster here.
    private double Deploy(string kind, string host, string? enemy = null, bool naval = false)
    {
        var assigned = 0;
        var target = 1600;
        if (kind == "peace" && scenario.Countries.FirstOrDefault(c => c.Id == host) is { } country && Microstates.Includes(country))
            target = Math.Clamp(country.Regions.Sum(Microstates.Capacity) / 10, 20, 1600);
        var top = policies.Values.Where(p => p.MajorPower && Live(p.Country) && p.Country != host &&
            p.Country != enemy && !War(p.Country, host) && Opinion(p.Country, host) >= -10 &&
            forces.GetValueOrDefault(p.Country) is { ActivePersonnel: > 0, Readiness: >= 35 } f &&
            f.Governance?.CanAuthorize != false && (!naval || f.Navy != null))
            .OrderByDescending(p => Opinion(p.Country, host)).ThenBy(p => p.Country, StringComparer.Ordinal);
        foreach (var p in top)
        {
            var id = p.Country;
            var donor = countries[id];
            if (donor.Budget is not { } budget || donor.GovernmentSupport < 35) continue;
            var force = forces[id];
            var left = (force.ActivePersonnel ?? 0) / 100 - missions.Where(m => m.Contributor == id).Sum(m => m.Personnel);
            if (naval)
            {
                var sailors = force.Composition?.Services.FirstOrDefault(s => s.Plan.Branch == MilitaryBranch.Navy)?.Plan.Personnel ?? 0;
                left = Math.Min(left, sailors / 20 - missions.Where(m => m.Contributor == id && m.Kind == "escort").Sum(m => m.Personnel));
            }
            var unit = .003 * quotes[id];
            // A mission may use the operations share of a paid defence budget
            // even when the treasury has no uncommitted cash. Count it once, in
            // local currency, across all missions. Only supplements cost new cash.
            var committed = missions.Where(m => m.Contributor == id).Sum(m => m.OperationsUsd) * quotes[id];
            var operations = Math.Max(0, .0025 * (force.LastMonthlySpending ?? 0) - committed);
            var grant = budget.GrantCapacity * .01;
            var count = (int)Math.Min(Math.Min(800, left), (grant + operations) / unit);
            if (target < 1600) count = Math.Min(count, target - assigned);
            if (count < 20) continue;
            var supplement = Math.Min(grant, count * unit);
            if (supplement > 0) countries[id] = donor.PayGrant(supplement);
            missions.Add(new(kind, host, id, count, count * .003, (count * unit - supplement) / quotes[id]));
            assigned += count;
            if (old?.Missions.Any(m => m.Host == host && m.Contributor == id && m.Kind == kind) != true)
                News("mission_" + kind, id, kind switch
                {
                    "escort" => "International shipping patrol",
                    "peace" => "UN peace mission",
                    _ => "Counterterrorism coalition"
                },
                    "The sending country is paying the deployment costs.", host);
            if (assigned >= target) break;
        }
        return Unit(assigned / (double)target);
    }

    private ImmutableArray<Faction> Networks()
    {
        var claims = new Dictionary<string, Faction>();
        var instability = new Dictionary<string, double>();
        var prior = (old?.Factions ?? []).ToDictionary(x => x.Region);
        var armies = (security.Stations?.Sites ?? []).Where(s => s.Country != s.Host && Live(s.Country) &&
                !War(s.Host, s.Country) && s.Status != "Closed")
            .ToLookup(s => s.Host);
        var civil = (security.CivilConflicts ?? []).Where(c => c.ResolvedOn == null).ToLookup(c => c.CountryId);
        var unrest = security.Disputes.Where(d => d.DomesticOpposition != null && d.WarSince != null && d.PeaceOn == null)
            .Select(d => d.SideA).ToHashSet();
        var monitored = (world.Organizations?.Actions ?? []).Where(a => a.Decision == "Peace monitoring mission" &&
            !security.Disputes.Any(d => d.Initiator == a.Country && (d.SideA == a.Partner || d.SideB == a.Partner) && Microstates.Invaded(d)))
            .Select(a => a.Country).Distinct().Order(StringComparer.Ordinal).ToArray();
        foreach (var id in monitored.Where(Live))
        {
            var peace = Deploy("peace", id);
            if (peace > 0) effects[id] = Effect(id) with { ForeignShield = .35 * peace };
        }
        foreach (var id in policies.Keys.Where(Live).Order(StringComparer.Ordinal))
        {
            var c = countries[id];
            var government = c.Institutions?.Government;
            var contested = unrest.Contains(id) || civil.Contains(id) || government is { RivalControl: > 20 } ||
                government?.Authority == RegimeState.Collapse;
            var shield = Unit(armies[id].Sum(s => (double)s.Permanent + s.Temporary) /
                Math.Max(500, .25 * (forces.GetValueOrDefault(id)?.ActivePersonnel ?? 0)));
            var priorShield = c.Exposure?.ForeignShield ?? 0;
            var loss = contested ? Math.Max(0, priorShield - Math.Max(shield, Effect(id).ForeignShield)) : 0;
            var withdrawal = Math.Max(loss, .72 * (c.Exposure?.Withdrawal ?? 0));
            if (shield > 0 || withdrawal > .01 || Effect(id).ForeignShield > 0)
                effects[id] = Effect(id) with { ForeignShield = Math.Max(shield, Effect(id).ForeignShield), Withdrawal = withdrawal };
            if (loss > .45) News("foreign_withdrawal", id, "Foreign garrison withdrawn", "The government lost a substantial share of its security support.");
            var weakness = Unit(.34 * (c.Politics?.Direction?.Breakdown ?? 0) + (55 - (c.Safety?.SenseOfSafety ?? 50)) / 65 + (contested ? .55 : 0) +
                (government?.Protest ?? 0) / 250 + (c.Progress?.Damage ?? 0) - .3 * shield);
            instability[id] = weakness;
            foreach (var r in civil[id].SelectMany(s => s.Regions).Where(r => r.Opposition >= 25))
                Claim("civil-" + id, id, r.RegionId, r.Opposition / 100, null);
            if (weakness > .55 && Draw("splinter", id) < .018 * weakness)
            {
                var region = scenario.Countries.First(x => x.Id == id).Regions.Where(r => !prior.ContainsKey(r.Id))
                    .MaxBy(r => r.Population)?.Id;
                if (region != null) Claim("movement-" + region, id, region, .14, null);
            }
        }
        foreach (var group in geo.Organizations.Where(g => Live(g.Host) && g.Strength > 15))
            Claim(group.Id, group.Host, group.Region, .003 * group.Strength + .001 * group.Support, group.Patron);
        foreach (var f in prior.Values.Where(f => Live(f.Host) && owners.GetValueOrDefault(f.Region) == f.Host))
        {
            var power = f.Control + .085 * (instability[f.Host] - .44) + .014 * f.Defection;
            if (power > .04) Claim(f.Network, f.Host, f.Region, Unit(power), f.RecognizedBy);
            if (power < .26 || Draw("network-crossing", f.Region) >= tuning.BranchRisk * power) continue;
            var next = borders[f.Host].Where(b => instability.GetValueOrDefault(b.Country) >= .32 &&
                !prior.ContainsKey(b.Region)).OrderByDescending(b => instability[b.Country])
                .ThenBy(b => b.Region, StringComparer.Ordinal).FirstOrDefault();
            if (next.Country != null) Claim(f.Network, next.Country, next.Region, .13, f.RecognizedBy);
        }
        var result = ImmutableArray.CreateBuilder<Faction>();
        var operations = new Dictionary<string, double>();
        foreach (var group in claims.Values.OrderBy(x => x.Region, StringComparer.Ordinal).GroupBy(f => f.Network))
        {
            var transnational = group.Select(x => x.Host).Distinct().Skip(1).Any();
            var proclaimed = group.Where(f => f.Control >= .55).Select(f => f.Host).Distinct().Skip(1).Any();
            foreach (var f in group)
            {
                var last = prior.GetValueOrDefault(f.Region);
                var id = f.Host;
                if (last?.Network != group.Key && (transnational || group.Key.StartsWith("movement-", StringComparison.Ordinal)))
                    News("network_branch", id, transnational ? "Cross-border insurgency" : "New armed group",
                        "The local administration lost control of part of the region.", region: f.Region);
                if (proclaimed && last?.Proclaimed != true)
                    News("proclaimed_state", id, "Declaration of a self-proclaimed state", "The movement controls parts of several countries. International boundaries remain disputed.", region: f.Region);
                if ((transnational || f.Control > .45 || geo.Organizations.Any(g => g.Id == f.Network &&
                    g.Rival != id && g.LastIncident >= date.AddMonths(-3))) && !operations.ContainsKey(id))
                    operations[id] = Deploy("coalition", id, f.RecognizedBy);
                var control = Unit(f.Control - .045 * operations.GetValueOrDefault(id) - .02 * Effect(id).ForeignShield);
                if (control < .04) continue;
                result.Add(f with { Control = control, Proclaimed = proclaimed });
                if (control >= .28 && Draw("major-incident", f.Region) < .014 * control)
                {
                    var target = geo.Organizations.FirstOrDefault(g => g.Id == f.Network)?.Rival;
                    if (target == null || !Live(target)) target = id;
                    Shock(target, .04, 8);
                    News("international_attack", target, "Major terrorist attack", "Disruption to services and a loss of public trust triggered security consultations.", target == id ? null : id);
                    if (id != target) Incident(target, id, f.Region, "International security crisis", 38);
                }
            }
        }
        return result.ToImmutable();

        void Claim(string network, string id, string region, double control, string? patron)
        {
            if (owners.GetValueOrDefault(region) != id || claims.GetValueOrDefault(region)?.Control >= control) return;
            var defection = forces.GetValueOrDefault(id)?.ActivePersonnel > 0 ?
                Unit((55 - (countries[id].Institutions?.Government?.ArmyLoyalty ?? 55)) / 55) * control : 0;
            if (patron == null || !Live(patron) || Opinion(id, patron) > 30) patron = null;
            claims[region] = new(network, id, region, Unit(control), defection, patron, false);
        }
    }

    private void Shock(string id, double loss, double trust)
    {
        var e = Effect(id);
        effects[id] = e with { Disruption = Math.Min(.15, e.Disruption + loss), ConfidenceLoss = Math.Min(18, e.ConfidenceLoss + trust) };
    }

    private ImmutableArray<SeaRisk> Sea(ImmutableArray<Faction> factions)
    {
        var shipping = ImmutableArray.CreateBuilder<SeaRisk>();
        var controls = ArmyFormations.Controllers(security);
        foreach (var (passage, channel) in SeaPassages.Channels)
        {
            var coast = SeaPassages.Holders(ScenarioIndex.For(scenario), controls, channel);
            var last = old?.Shipping.FirstOrDefault(s => s.Passage == passage);
            var host = coast.Where(Live).OrderByDescending(Threat).FirstOrDefault();
            if (host == null) continue;
            var risk = Threat(host);
            var raid = Draw("piracy", passage) < .12 * risk;
            var threat = Unit(.8 * (last?.Threat ?? 0) + .13 * risk + (raid ? .32 : 0));
            var disruption = world.CivilTransport?.Maritime?.Passages.FirstOrDefault(p => p.Id == passage)?.Channel;
            var relief = disruption is { Blockade: > .3 } or { Mines: > .3 };
            if (disruption is { History.Length: > 0 } && disruption.History[^1].Loss >= .6 &&
                disruption.Status != "ice" && (disruption.History.Length == 1 || disruption.History[^2].Loss < .6))
                News("maritime_delay", host, "Maritime trade disrupted", "Major loss of passage capacity.",
                    region: channel.Banks[0]);
            if (threat < .01 && !relief) continue;
            var protection = threat > .18 || relief ? Deploy("escort", host, naval: true) : 0;
            if (raid) News("sea_raid", host, "Shipping under threat", "Insurance premiums and shipping delays increased on this route.");
            shipping.Add(new(passage, threat, protection));

            double Threat(string id) => Unit(factions.Where(f => f.Host == id).Select(f => f.Control).DefaultIfEmpty().Max() +
                Math.Max(0, 30 - (countries[id].Safety?.SenseOfSafety ?? 50)) / 60 +
                (security.Disputes.Any(d => d.WarSince != null && d.PeaceOn == null &&
                    (d.SideA == id || d.SideB == id) && d.Campaign?.MaritimeDays > 0) ? .45 : 0));
        }
        return shipping.ToImmutable();
    }
}
