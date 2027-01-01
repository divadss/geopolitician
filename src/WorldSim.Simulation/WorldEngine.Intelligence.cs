using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Simulation.IntelligenceDirectorate;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private WorldState RespondToCase(WorldState world, CountryState c, ServiceOrder order)
    {
        var bureau = Bureau.Open(c);
        var item = bureau.Cases.First(x => x.Id == order.Case);
        var response = order.Response!;
        bureau = bureau with { Cases = bureau.Cases.Replace(item, item with { Response = response }) };
        var countries = world.Countries.SetItem(_countryIndex[c.Id], c with { Bureau = bureau });
        if (response == "seal") return world with { Countries = countries };
        var security = world.Security!;
        if (item.Finding is { } peer && _countryIndex.TryGetValue(peer, out var i))
        {
            security = Respond(_scenario.Security, security, c.Id, peer, response switch
            { "expel" => 12, "protest" => 7, _ => 3 });
            if (response == "expel" && countries[i].Bureau is { } other)
                countries = countries.SetItem(i, countries[i] with
                {
                    Bureau = other with { Networks = [.. other.Networks.Select(n => n.Country == c.Id ? Expel(n, world.Date) : n)] }
                });
        }
        var title = response switch
        {
            "expel" => "Vyhoštění diplomatů",
            "protest" => "Diplomatický protest",
            _ => "Zveřejnění vyšetřovací zprávy"
        };
        return world with
        {
            Countries = countries,
            Security = security,
            Events = world.Events.Add(new(item.Id + "/response", "service_response", world.Date,
                c.Id, item.Region, title, "Vláda reagovala na závěry vyšetřování. Zjištění mohou být neúplná.",
                null, PartnerCountryId: item.Finding))
        };
    }

    // One simultaneous monthly round. Selection reads the opening snapshot, never a
    // rival's decisions later in this loop. Bound work by active files, not all pairs.
    internal WorldState CloseIntelligence(WorldState world, Action<ThreatReview>? audit = null)
    {
        if (world.Security is not { Intelligence: { Length: > 0 } services } security) return world;
        var date = world.Date;
        var countries = world.Countries.ToBuilder();
        var regions = world.Regions.ToBuilder();
        var events = world.Events.ToBuilder();
        var rivals = (security.Geopolitics?.Rivalries ?? []).ToLookup(r => r.Actor);
        var groups = (security.Geopolitics?.Organizations ?? []).ToLookup(g => g.Host);
        var wars = security.Disputes.Where(w => w.WarSince <= date && w.PeaceOn == null).ToArray();
        var plans = new (IntelligencePolicy Policy, string? Target, string Focus, string Risk)[countries.Count];
        var threatened = groups.Where(g => g.Any(x => x.Strength > 20)).Select(g => g.Key).ToHashSet();
        var conflicts = new HashSet<string>();
        var hostile = new Dictionary<string, string>(StringComparer.Ordinal);
        // Include only active belligerents. A domestic faction is not a foreign country.
        foreach (var w in wars)
        {
            foreach (var id in new[] { w.SideA, w.SideB }.Concat(w.Members().Select(m => m.CountryId)))
            {
                if (!w.Involves(id, date)) continue;
                conflicts.Add(id);
                var other = w.SideOf(id) == w.SideA ? w.SideB : w.SideA;
                if (w.Opposes(id, other, date)) hostile.TryAdd(id, other);
            }
        }
        var active = new List<int>();
        var military = security.Defense.ToDictionary(f => f.CountryId);
        var violence = new List<(string Country, string Role, bool Fatal)>();
        foreach (var service in services.OrderBy(s => s.CountryId, StringComparer.Ordinal))
        {
            if (!_countryIndex.TryGetValue(service.CountryId, out var i)) continue;
            var c = countries[i];
            if (c.Institutions is not { HasState: true } || c.Bureau?.Reviewed >= date) continue;
            var bureau = Bureau.Open(c);
            var directed = bureau.Policy != null || c.DeploymentMandate != null || world.PlayerStates?.Find(c.Id)?.HasExecutive == true;
            var rivalry = rivals[c.Id].Where(r => r.HybridMonths > 0 ||
                r.Pressure >= 8 && (r.Claim > 0 || r.AccessLoss > 0 || r.MinorityGrievance > 0))
                .OrderByDescending(r => r.HybridMonths > 0).ThenByDescending(r => r.Pressure).FirstOrDefault();
            var enemy = hostile.GetValueOrDefault(c.Id);
            var p = directed ? Instructions(c) :
                Allocation(c, conflicts.Contains(c.Id), threatened.Contains(c.Id), rivalry != null);
            var campaign = directed ? null : enemy ?? rivalry?.Target;
            var focus = directed ? p.Focus : enemy != null ? "disruption" : rivalry == null ? "research" :
                rivalry.HybridMonths > 0 ? "pressure" : "influence";
            var risk = directed ? p.Risk : enemy != null || rivalry?.HybridMonths > 0 ? "high" : "balanced";
            plans[i] = (p, campaign, focus, risk);
            var skills = Train(c, c.IntelligencePosts == 0 ? 0 : service.Quality, p, date);
            var targets = (p.Priorities ?? []).Concat(campaign == null ? [] : new[] { campaign })
                .Concat(rivals[c.Id].OrderByDescending(r => r.Pressure).Select(r => r.Target))
                .Concat(service.Reports.Select(r => r.Subject)).Concat((service.Assessments ?? []).Select(x => x.Subject))
                .Where(id => id != c.Id && _countryIndex.TryGetValue(id, out var index) &&
                    world.Countries[index].Institutions?.HasState == true).Distinct().Take(5).ToArray();
            var networks = ImmutableArray.CreateBuilder<ForeignNetwork>();
            foreach (var n in bureau.Networks)
            {
                if (!_countryIndex.TryGetValue(n.Country, out var hostIndex) ||
                    world.Countries[hostIndex].Institutions?.HasState != true) continue;
                var dormant = n.ClosedUntil > date;
                if (dormant) networks.Add(n);
                else if (!targets.Contains(n.Country) && n.Reach > 6)
                    networks.Add(n with { Reach = n.Reach - 6, Exposure = Math.Max(0, n.Exposure - 4) });
            }
            foreach (var target in targets)
            {
                var old = bureau.Networks.FirstOrDefault(n => n.Country == target);
                if (old?.ClosedUntil > date) continue;
                var host = world.Countries[_countryIndex[target]];
                var familiarity = Affinity(c, host);
                var growth = skills.Foreign == 0 ? -8 : 1 + (skills.Human + familiarity) / 30 +
                    (campaign == target || (p.Priorities ?? []).Contains(target) ? 2 : 0);
                var reach = IntelligenceDirectorate.Score((old?.Reach ?? 0) * .96 + growth);
                if (reach == 0) continue;
                networks.Add(new(target, reach, Math.Max(0, (old?.Exposure ?? 0) - 3),
                    old?.ClosedUntil == null ? old?.Since ?? date : date));
            }
            bureau = bureau with
            {
                Networks = [.. networks.OrderByDescending(n => n.ClosedUntil != null).ThenByDescending(n => n.Reach).Take(12)],
                Reviewed = date,
                Skills = skills,
                Unrest = Math.Max(0, bureau.Unrest - 3),
                Subversion = Math.Max(0, bureau.Subversion - 4),
                IndustrialKnowledge = bureau.IndustrialKnowledge * .98,
                MilitaryKnowledge = bureau.MilitaryKnowledge * .98,
                Office = bureau.IncapacitatedUntil > date ? bureau.Office : null,
                IncapacitatedUntil = bureau.IncapacitatedUntil > date ? bureau.IncapacitatedUntil : null
            };
            if (c.IntelligencePosts > 0 && service.Quality > 0)
                bureau = bureau.Note(new(date, "briefing", Confidence: skills.Analysis)
                {
                    Warnings = service.Reports.Count(r => r.Kind == "warning" && r.Concerned == c.Id &&
                        date.DayNumber - r.On.DayNumber < 31),
                    ActiveNetworks = bureau.Networks.Count(n => n.ClosedUntil == null)
                });
            foreach (var file in bureau.Cases.Where(x => x.Closed == null))
            {
                // Keep the quality of the original evidence fixed, even across a reload.
                var leads = ServiceDraw(file.On, file.Id, "leads");
                var candidate = targets.Where(t => t != file.Origin)
                    .MaxBy(t => ServiceDraw(file.On, file.Id + "/" + t, "suspect"));
                var updated = Investigate(file, date, skills.Counter, candidate, ServiceDraw(date, file.Id, "attribution"), leads);
                if (updated.Closed != null)
                {
                    bureau = bureau.Note(new(date, "inquiry", updated.Finding, file.Region, updated.Evidence));
                    if (updated.Parliamentary || world.PlayerStates?.Find(c.Id)?.InOffice != true)
                    {
                        updated = updated with { Response = "publish" };
                        if (updated.Finding is { } peer && _countryIndex.ContainsKey(peer))
                            security = Respond(_scenario.Security, security, c.Id, peer, 6);
                        events.Add(new(file.Id + "/report", "service_report", date, c.Id, file.Region,
                            updated.Parliamentary ? "Závěry parlamentní komise" : "Výsledek vyšetřování",
                            updated.Domestic ? "Vyšetřování potvrdilo domácí původ incidentu." :
                            updated.Finding == null ? "Původce se nepodařilo určit." : "Vyšetřovatelé označili podezřelou vládu.",
                            null, PartnerCountryId: updated.Finding));
                    }
                }
                bureau = bureau with { Cases = bureau.Cases.Replace(file, updated) };
            }
            if (skills.Counter > 0 && !p.Oversight && c.Assembly != null &&
                ServiceDraw(date, c.Id, "abuse") < .002 * Math.Max(0, 60 - skills.Loyalty))
            {
                c = PoliticalShock(c, 4);
                bureau = OpenCase(bureau, date, c.Id, "abuse", null, null, 55, true);
                events.Add(new($"{date:yyyyMMdd}/oversight/{c.Id}", "service_abuse", date, c.Id, null,
                    "Parlament vyšetřuje zneužití zpravodajské služby", "Podezření na sledování opozice oslabilo vládu.", null));
            }
            countries[i] = c with { Bureau = bureau };
            active.Add(i);
        }
        if (active.Count == 0) return world;
        foreach (var i in active)
        {
            var c = countries[i];
            var b = c.Bureau!;
            var skills = b.Skills!;
            var (policy, campaign, focus, risk) = plans[i];
            var priorities = policy.Priorities ?? [];
            var network = b.Networks.Where(n => n.ClosedUntil == null &&
                (priorities.Length == 0 || priorities.Contains(n.Country)) &&
                (campaign == null || n.Country == campaign))
                .OrderByDescending(n => n.Reach +
                    (priorities.Length == 0 ? 0 : (3 - priorities.IndexOf(n.Country)) * 6) + ServiceDraw(date, c.Id + "/" + n.Country, "watch") * 20)
                .FirstOrDefault();
            if (network == null || skills.Foreign == 0) continue;
            var targetIndex = _countryIndex[network.Country];
            var host = countries[targetIndex];
            if (host.Bureau?.Skills is not { } defence) continue;
            var key = c.Id + "/" + host.Id;
            double Draw(string kind) => ServiceDraw(date, key, kind);
            var aggressive = focus is "influence" or "pressure" or "disruption";
            var ally = (security.DefensePacts ?? []).Any(t => t.DissolvedOn == null && t.Since <= date &&
                t.Members.Contains(c.Id) && t.Members.Contains(host.Id));
            var permitted = !aggressive || risk != "low";
            var operation = focus is not ("observe" or "defence") && !ally && network.Reach >= 20 &&
                permitted && (b.LastOperation == null || date.DayNumber - b.LastOperation.Value.DayNumber >= 90) &&
                Draw("operation") < (risk == "high" ? .26 : risk == "balanced" ? .12 : .035);
            var heat = IntelligenceDirectorate.Score(network.Exposure + (operation ? 21 : 1));
            var detection = Math.Clamp((defence.Counter + heat - skills.Loyalty * .5) / 140, .02, .92);
            if (defence.Counter > 0 && Draw("network") < detection * (operation ? .32 : .008))
            {
                var file = OpenCase(host.Bureau, date, host.Id, "network", null, c.Id, 35, false);
                countries[targetIndex] = host with { Bureau = file.Note(new(date, "network")) };
                countries[i] = c with
                {
                    Bureau = (b with
                    {
                        Networks = b.Networks.Replace(network, Expel(network, date)),
                        LastOperation = operation ? date : b.LastOperation
                    })
                        .Note(new(date, "lost", host.Id))
                };
                continue;
            }
            if (network.Reach > 30 && world.PlayerStates?.Find(host.Id)?.Office?.Continuity?.Accords.FirstOrDefault(x =>
                x.Secret && !x.Disclosed && x.Status == "active" && x.From != c.Id && x.To != c.Id) is { } agreement &&
                Draw("accord") < .001 * network.Reach * skills.Analysis / 50)
                b = b.Note(new(date, "accord", host.Id, Confidence: skills.Analysis)
                { Partner = agreement.From == host.Id ? agreement.To : agreement.From, Treaty = agreement.Kind });
            if (operation)
            {
                b = b with { LastOperation = date, Networks = b.Networks.Replace(network, network with { Exposure = heat }) };
                var success = Draw("result") < Math.Clamp(.36 + (network.Reach + skills.Analysis - defence.Counter) * .0035, .08, .86);
                var kind = success ? OperationKind(focus, risk, Draw("intent")) : "failed";
                if (kind is "industry" or "technology")
                {
                    var hostCapacity = kind == "industry" ? defence.Signals : defence.Military;
                    var ownCapacity = kind == "industry" ? skills.Signals : skills.Military;
                    var advance = (.001 + .002 * skills.Analysis / 100) *
                        Math.Clamp((hostCapacity - .6 * ownCapacity) / 40, 0, 1);
                    if (advance <= 0) kind = "failed";
                    b = kind == "industry" ? b with { IndustrialKnowledge = Math.Min(.012, b.IndustrialKnowledge + advance) } :
                        b with { MilitaryKnowledge = Math.Min(.04, b.MilitaryKnowledge + 3 * advance) };
                }
                else if (kind is "power" or "transport" or "factory" or "supply" or "communications" or "payments")
                {
                    var areas = _countryRegions[targetIndex].RegionIndexes;
                    var force = military.GetValueOrDefault(host.Id);
                    if (kind == "factory")
                    {
                        var plants = force?.Industry?.Firms.Select(f => f.RegionId).ToHashSet();
                        var works = areas.Where(j => plants?.Contains(regions[j].Id) == true).ToArray();
                        if (works.Length > 0) areas = works;
                        else kind = "communications";
                    }
                    if (kind == "supply")
                    {
                        var bases = force?.DeploymentSupply?.Regions.Where(d => d.Personnel > 0).Select(d => d.RegionId).ToHashSet();
                        var served = areas.Where(j => bases?.Contains(regions[j].Id) == true).ToArray();
                        if (served.Length > 0) areas = served;
                        else kind = "transport";
                    }
                    var free = areas.Where(j => regions[j].ServiceDamage == null).ToArray();
                    if (free.Length == 0)
                    {
                        countries[i] = c with { Bureau = b.Note(new(date, "failed", host.Id)) };
                        continue;
                    }
                    areas = free;
                    var j = areas[(int)(Draw("region") * areas.Length) % areas.Length];
                    var area = regions[j];
                    // Capital destroyed is a fraction of a region, separate from the temporary outage.
                    var hardened = plans[targetIndex].Policy?.Harden ?? Instructions(host).Harden;
                    var severity = (.00005 + .00045 * Draw("severity")) * (hardened ? .45 : 1) *
                        (1 - .004 * defence.Counter);
                    regions[j] = area with { ServiceDamage = new(date, kind, severity) };
                    if (kind is "supply" or "transport" && force != null)
                    {
                        var hit = StrikeOperations.Disrupt(force, area.Id, date, false, 900 * severity);
                        security = security with { Defense = security.Defense.Replace(force, hit) };
                        military[host.Id] = hit;
                    }
                    host = PoliticalShock(host, 1.5);
                    host = host with { Bureau = OpenCase(host.Bureau!, date, host.Id, kind, area.Id, c.Id, 15, false) };
                    events.Add(new($"{date:yyyyMMdd}/outage/{area.Id}", "service_outage", date, host.Id, area.Id,
                        IncidentTitle(kind), "Provoz v regionu byl omezen. Příčina se vyšetřuje.", null));
                }
                else if (kind != "failed")
                {
                    if (kind == "election" && host.NextElection > date.AddMonths(4)) kind = "opposition";
                    host = Influence(host, kind);
                    if (Draw("trace") < .003 * defence.Counter)
                        host = host with { Bureau = OpenCase(host.Bureau!, date, host.Id, "influence", null, c.Id, 20, false) };
                }
                b = b.Note(new(date, kind, host.Id, Confidence: skills.Analysis));
                countries[targetIndex] = host;
            }
            countries[i] = c with { Bureau = b };
        }
        var rule = _scenario.RandomEvents?.FirstOrDefault(r => r.Id == "presidential_assassination");
        if (rule != null)
        {
            foreach (var i in active)
            {
                var country = countries[i];
                countries[i] = PoliticalViolence(rule, country, date, threatened.Contains(country.Id),
                    conflicts.Contains(country.Id), events, violence, audit);
            }
        }
        world = world with
        {
            Events = events.ToImmutable(),
            Countries = countries.ToImmutable(),
            Regions = regions.ToImmutable(),
            Security = security
        };
        foreach (var (id, role, fatal) in violence) world = OfficeIncident(world, id, role, fatal);
        return world;
    }

    private double ServiceDraw(DateOnly date, string id, string field) =>
        RandomEventCalendar.Sample(_scenario.EventSeed, date, "service/" + field, id);

    internal static ServiceCase NewCase(DateOnly date, string home, string kind, string? region, string? origin,
        int evidence, bool inquiry, int serial) =>
        new($"{date:yyyyMMdd}/case/{home}/{kind}/{serial}", date, kind, region, origin, evidence, Parliamentary: inquiry);

    private static Bureau OpenCase(Bureau b, DateOnly date, string home, string kind, string? region, string? origin,
        int evidence, bool inquiry)
    {
        var item = NewCase(date, home, kind, region, origin, evidence, inquiry, b.Cases.Count(x => x.On == date));
        return (b with { Cases = [item, .. b.Cases.Take(15)] }).Note(new(date, kind, Region: region));
    }

    internal static string OperationKind(string focus, string risk, double roll) => focus switch
    {
        "research" => roll < .55 ? "industry" : "technology",
        "influence" => roll < .3 ? "party" : roll < .6 ? "opposition" : roll < .8 ? "election" : "disinformation",
        "disruption" => Outage(roll),
        "pressure" when risk == "high" && roll < .12 => "coup",
        "pressure" when roll < .38 => "protest",
        "pressure" when roll < .72 => "disinformation",
        "pressure" => Outage((roll - .72) / .28),
        _ => "failed"
    };

    private static string Outage(double roll) => roll switch
    {
        < .18 => "power",
        < .36 => "transport",
        < .52 => "factory",
        < .68 => "supply",
        < .84 => "communications",
        _ => "payments"
    };

    private static string IncidentTitle(string kind) => kind switch
    {
        "power" => "Výpadek dodávek elektřiny",
        "transport" => "Přerušení dopravy",
        "factory" => "Omezení vojenské výroby",
        "supply" => "Přerušení zásobování armády",
        "communications" => "Výpadek spojení",
        _ => "Omezení platebního styku"
    };
}
