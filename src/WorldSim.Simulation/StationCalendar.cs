using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed class StationCalendar(Scenario scenario)
{
    private readonly NavalGeography _sea = new(scenario.Security?.FormationNetwork);
    private readonly Dictionary<string, CountryDefinition> _countries = scenario.Countries.ToDictionary(c => c.Id);
    private readonly IReadOnlyDictionary<string, string> _owners = ArmyFormations.RegionOwners(scenario);
    // Inland sites are assigned separately by AssignInlandPorts, including
    // on legacy saves. A small civil landing does not qualify as a base.
    private readonly ILookup<string, string> _terminals = (scenario.CivilTransport?.Terminals ?? [])
        .Where(t => !t.SmallLanding && (t.Mode != "port" ||
            scenario.Security?.FormationNetwork?.InlandPorts?.Contains(t.RegionId) != true))
        .ToLookup(t => t.RegionId, t => t.Mode);
    private readonly Dictionary<string, double> _quotes = scenario.Currencies.ToDictionary(c => c.Id, c => c.UnitsPerDollar);

    // Treaty context only. Windows, host regions and detachments are simulation estimates.
    private static readonly (string Guest, string Host, string Basis)[] Partnerships =
    [
        ("USA","DEU","NATO"), ("USA","ITA","NATO"), ("USA","GBR","NATO"),
        ("USA","JPN","Bilateral"), ("USA","KOR","Bilateral"),
        ("USA","MHL","Compact of Free Association"), ("USA","FSM","Compact of Free Association"),
        ("USA","PLW","Compact of Free Association"), ("RUS","UKR","Black Sea Fleet agreement")
    ];

    internal static string ExchangeId(string host) => "exchange-" + host;
    internal static string SiteId(string country, string region, MilitaryBranch branch) => $"{country}/{region}/{branch}";

    public SecurityState Open(SecurityState state, Dictionary<string, CountryState> countries)
    {
        var agreements = ImmutableArray.CreateBuilder<StationAgreement>();
        var units = state.Defense.ToBuilder();
        foreach (var (i, f) in state.Defense.Index())
        {
            if (f.Composition is not { } composition || f.ActivePersonnel is not > 0) continue;
            var regions = _countries[f.CountryId].Regions;
            var formation = ImmutableArray.CreateBuilder<ArmyFormation>();
            foreach (var group in ArmyFormations.For(composition).GroupBy(x => x.Branch))
            {
                var branch = group.Key;
                var total = group.Sum(g => g.Personnel);
                var existing = group.Select(g => g.RegionId).ToArray();
                var target = Math.Max(existing.Length, (int)Math.Ceiling(Math.Sqrt(total / (branch == MilitaryBranch.Land ? 1100d : 2400))));
                var hasPort = branch == MilitaryBranch.Navy && regions.Any(r => _sea.Connected(r.Id));
                var hosts = regions.Where(r => hasPort ? _sea.Connected(r.Id) &&
                    (existing.Contains(r.Id) || _terminals[r.Id].Contains("port")) : existing.Contains(r.Id) || branch == MilitaryBranch.Land ||
                    branch == MilitaryBranch.Air && _terminals[r.Id].Contains("airport") ||
                    branch == MilitaryBranch.Navy && _terminals[r.Id].Contains("port"))
                    .OrderByDescending(r => existing.Contains(r.Id)).ThenByDescending(r => r.Population)
                    .ThenBy(r => r.Id, StringComparer.Ordinal).Take(target).ToArray();
                if (hasPort && hosts.Length == 0)
                    hosts = [regions.Where(r => _sea.Connected(r.Id)).OrderByDescending(r => r.Population)
                        .ThenBy(r => r.Id, StringComparer.Ordinal).First()];
                if ((hosts.Length == existing.Length && hosts.All(r => existing.Contains(r.Id))) || hosts.Length > total) { formation.AddRange(group); continue; }
                var weights = hosts.Select(r => Math.Sqrt(Math.Max(1L, r.Population))).ToArray();
                var sum = weights.Sum();
                var remaining = total;
                foreach (var (j, r) in hosts.Index())
                {
                    var n = j == hosts.Length - 1 ? remaining : 1 + (int)((total - hosts.Length) * weights[j] / sum);
                    remaining -= n;
                    formation.Add(new($"{branch}-{r.Id}", r.Id, branch, n, Mobility: group.First().Mobility));
                }
            }
            foreach (var (guest, host, basis) in Partnerships.Where(p => p.Guest == f.CountryId))
            {
                if (!countries.TryGetValue(host, out var local)) continue;
                var source = formation.Where(g => g.Branch == MilitaryBranch.Land && _owners[g.RegionId] == guest).MaxBy(g => g.Personnel);
                if (source is not { Personnel: > 100 }) continue;
                // The shore detachment is drawn from existing personnel just like other host agreements.
                var region = basis == "Black Sea Fleet agreement"
                    ? _countries[host].Regions.FirstOrDefault(r => r.Id == "UA-40")
                    : _countries[host].Regions.MaxBy(r => r.Population);
                if (region == null) continue;
                var size = (int)Math.Min(source.Personnel / 20, Math.Max(5, Math.Min(3500, region.Population / 2000)));
                formation[formation.IndexOf(source)] = source with { Personnel = source.Personnel - size };
                formation.Add(new(ExchangeId(host), region.Id, MilitaryBranch.Land, size, HomeRegionId: region.Id));
                agreements.Add(new(guest, host, region.Id, scenario.Start, scenario.Start.AddYears(5), basis,
                    local.NationalOffice?.Name, 55, 0)
                {
                    Capacity = Math.Max(100, size * 2),
                    Air = _terminals[region.Id].Contains("airport"),
                    Naval = _sea.Connected(region.Id)
                });
            }
            units[i] = f with { Composition = ArmyFormations.Apply(composition, formation, scenario.Start) };
        }
        var opening = state with { Defense = units.ToImmutable(), Stations = new([], agreements.ToImmutable(), []) };
        return Update(AssignInlandPorts(opening, scenario.Start, true), countries, scenario.Start, true);
    }

    // Older runs already have their ocean deployments and financial history.
    // Allocate local crews once, from idle personnel, without replaying the opening.
    internal SecurityState AssignInlandPorts(SecurityState state, DateOnly date, bool opening = false)
    {
        if (state.Stations is not { InlandPortsAssigned: false } register ||
            scenario.Security?.FormationNetwork?.InlandPorts is not { Length: > 0 } ports) return state;
        var units = state.Defense.ToBuilder();
        var controllers = ArmyFormations.Controllers(state);
        foreach (var (index, force) in state.Defense.Index())
        {
            if (force.Composition is not { } roster || force.ActivePersonnel is not > 0) continue;
            var homes = ports.Where(id => _owners.GetValueOrDefault(id) == force.CountryId &&
                controllers.GetValueOrDefault(id, force.CountryId) == force.CountryId).ToArray();
            if (homes.Length == 0) continue;
            var groups = ArmyFormations.For(roster).ToBuilder();
            var navy = roster.Services.FirstOrDefault(s => s.Plan.Branch == MilitaryBranch.Navy);
            if (navy == null || groups.Any(g => g.Branch == MilitaryBranch.Navy && homes.Contains(g.Home))) continue;
            // In countries with only inland ports the original estimate assigned
            // the entire crew pool to other services despite a recorded fleet.
            var inlandOnly = navy.Plan.Personnel == 0 && navy.Plan.SurfaceFleet > 0;
            var branch = inlandOnly ? MilitaryBranch.Joint : MilitaryBranch.Navy;
            var source = groups.Where(g => g.Branch == branch && g.Movement == null && g.Mission == null &&
                g.DetachmentOf == null && g.EquipmentPurchaseId == null && g.RegionId == g.Home).MaxBy(g => g.Personnel);
            if (source == null) continue;
            // Scenario estimate per port, capped to keep ocean fleets at their original bases.
            var crew = Math.Min((source.Personnel - 1) / homes.Length,
                inlandOnly ? force.ActivePersonnel.Value / 100 : Math.Min(200, (navy.Plan.Personnel ?? 0) / 100));
            if (crew <= 0) continue;
            var total = crew * homes.Length;
            if (inlandOnly)
            {
                var joint = roster.Services.Single(s => s.Plan.Branch == branch);
                if (joint.Plan.Personnel is not > 0 || joint.Plan.Personnel <= total) continue;
                var fraction = (double)total / joint.Plan.Personnel.Value;
                var share = joint.Plan.BudgetShare * fraction;
                var funds = joint.Approved * fraction;
                roster = roster with
                {
                    Services = roster.Services
                    .Replace(joint, joint with
                    {
                        Approved = joint.Approved - funds,
                        Plan = joint.Plan with
                        { Personnel = joint.Plan.Personnel - total, BudgetShare = joint.Plan.BudgetShare - share }
                    })
                    .Replace(navy, navy with
                    {
                        Approved = navy.Approved + funds,
                        Plan = navy.Plan with
                        { Personnel = total, BudgetShare = navy.Plan.BudgetShare + share, PersonnelEvidence = EvidenceStatus.Estimated }
                    })
                };
            }
            groups[groups.IndexOf(source)] = source with { Personnel = source.Personnel - total };
            foreach (var home in homes) groups.Add(new($"Navy-{home}", home, MilitaryBranch.Navy, crew));
            var updated = force with { Composition = ArmyFormations.Apply(roster, groups, date) };
            if (!opening)
            {
                var ledger = MaritimeAccounts.Account(updated, date, _quotes[_countries[force.CountryId].CurrencyId],
                    force.Navy?.Yards ?? [], opening: true).Navy!;
                updated = updated with { Navy = force.Navy is { } prior ? prior with { Fleets = ledger.Fleets } : ledger };
            }
            units[index] = updated;
        }
        var result = state with { Defense = units.ToImmutable(), Stations = register with { InlandPortsAssigned = true } };
        return opening ? result : Reconcile(result, date);
    }

    private static HashSet<(string Country, string Region)>? OccupiedHomes(SecurityState state) =>
        state.Occupations is { Length: > 0 } zones ? zones.Select(o => (o.Sovereign, o.RegionId)).ToHashSet() : null;

    // Older saves changed the station's operator at independence but kept
    // the predecessor's ID. A later close could open the successor's site
    // again, or the predecessor could return as a guest under that same ID.
    internal SecurityState RestoreSites(SecurityState state, DateOnly date)
    {
        if (state.Stations is not { } register ||
            !register.Sites.Any(s => s.Id != SiteId(s.Country, s.Region, s.Branch))) return state;

        var sites = new Dictionary<string, Station>(StringComparer.Ordinal);
        var affected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var site in register.Sites)
        {
            var id = SiteId(site.Country, site.Region, site.Branch);
            if (id != site.Id) affected.Add(site.Country);
            if (sites.TryAdd(id, site)) continue;
            // A second record for the same operator is not extra capacity.
            // Keep the new account and its predecessor's earlier history.
            var current = id == site.Id ? site : sites[id];
            var former = id == site.Id ? sites[id] : site;
            var cutoff = current.History.IsEmpty ? DateOnly.MaxValue : current.History[0].Date;
            sites[id] = current with
            {
                History = [.. former.History.Where(h => h.Date < cutoff).Concat(current.History).TakeLast(60)]
            };
        }
        var restored = register with { Sites = [.. sites.Select(p => p.Value.Id == p.Key ? p.Value : p.Value with { Id = p.Key })] };
        return Reconcile(state with { Stations = restored }, date, affected);
    }

    internal SecurityState Reconcile(SecurityState state, DateOnly date, IReadOnlySet<string>? recount = null)
    {
        if (state.Stations is not { } register) return state;
        var forces = state.Defense.ToBuilder();
        var changes = new Dictionary<(string Country, string Region, MilitaryBranch Branch), (int Total, int Home)>();
        var refreshed = new HashSet<string>();
        var occupied = OccupiedHomes(state);
        // A transfer of control can release a site without any formation
        // having moved today. Recount its garrison from the actual roster.
        HashSet<string>? released = null;
        foreach (var site in register.Sites)
            if (site.Status == "Occupied" && occupied?.Contains((site.Country, site.Region)) != true)
                (released ??= new(StringComparer.Ordinal)).Add(site.Country);
        for (var index = 0; index < forces.Count; index++)
        {
            var f = forces[index];
            if (f.Composition is not { } c) continue;
            var count = c.UnassignedPersonnel ?? 0;
            if ((f.RegionalStaff ?? []).Sum(p => p.Personnel) != count)
            {
                // Spread people outside formations over their home population.
                // Cumulative integer rounding conserves even very small cohorts.
                var regions = _countries[f.CountryId].Regions;
                var total = regions.Sum(r => r.Population);
                var staff = ImmutableArray.CreateBuilder<MilitaryPresence>();
                long population = 0;
                var assigned = 0;
                foreach (var r in regions)
                {
                    population += r.Population;
                    var through = (int)Math.Round(count * (double)population / Math.Max(1L, total));
                    if (through > assigned) staff.Add(new(r.Id, MilitaryBranch.Unallocated, through - assigned));
                    assigned = through;
                }
                forces[index] = f with { RegionalStaff = staff.Count > 0 ? staff.ToImmutable() : null };
            }
            if (c.LastPresenceChange != date && released?.Contains(f.CountryId) != true && recount?.Contains(f.CountryId) != true) continue;
            refreshed.Add(f.CountryId);
            foreach (var group in ArmyFormations.For(c))
            {
                if (group.Mission?.Lift != null) continue;
                var region = group.Branch == MilitaryBranch.Navy && _sea.IsWater(group.RegionId) ? group.Home : group.RegionId;
                if (!_owners.ContainsKey(region) || occupied?.Contains((f.CountryId, region)) == true) continue;
                var id = (f.CountryId, region, group.Branch);
                var old = changes.GetValueOrDefault(id);
                changes[id] = (old.Total + group.Personnel, old.Home +
                    (group.Home == region && group.Movement == null ? group.Personnel : 0));
            }
        }
        // Only occupancy changes daily. Financial accounts and site openings
        // are settled monthly. A new temporary host is registered at arrival.
        var sites = register.Sites.ToBuilder();
        for (var i = 0; i < sites.Count; i++)
        {
            var site = sites[i];
            if (occupied?.Contains((site.Country, site.Region)) == true)
            {
                if (site.Status != "Occupied")
                    sites[i] = site with
                    {
                        Permanent = 0,
                        Temporary = 0,
                        Status = "Occupied",
                        History = site.History.Add(new(date, "Occupied", 0))
                    };
                continue;
            }
            var liberated = site.Status == "Occupied";
            if (!liberated && !refreshed.Contains(site.Country)) continue;
            changes.Remove((site.Country, site.Region, site.Branch), out var current);
            var permanent = Math.Min(site.Capacity, current.Home);
            if (!liberated && permanent == site.Permanent && current.Total == site.Permanent + site.Temporary) continue;
            var status = current.Total == 0 ? "Closed" : permanent > 0 ? "Active" : "Temporary";
            sites[i] = site with
            {
                Permanent = permanent,
                Temporary = current.Total - permanent,
                Status = status,
                History = liberated ? site.History.Add(new(date, status, current.Total)) : site.History
            };
        }
        foreach (var (id, current) in changes)
        {
            if (current.Total <= 0) continue;
            var status = current.Home > 0 ? "Active" : "Temporary";
            sites.Add(new(SiteId(id.Country, id.Region, id.Branch), id.Country, id.Region, _owners[id.Region], id.Branch, Math.Max(1, current.Home),
                current.Home, current.Total - current.Home, .85, status, false, 0, 0, 0, 0,
                [new(date, status, current.Total)]));
        }
        return state with { Defense = forces.ToImmutable(), Stations = register with { Sites = sites.ToImmutable() } };
    }

    public SecurityState Update(SecurityState state, Dictionary<string, CountryState> countries, DateOnly date, bool opening = false,
        IReadOnlyDictionary<string, double>? rates = null)
    {
        rates ??= _quotes;
        var previous = state.Stations ?? new StationRegister([], [], []);
        var controlling = ArmyFormations.Controllers(state);
        var occupied = OccupiedHomes(state);
        var contested = state.Disputes.Where(d => d.WarSince != null && d.PeaceOn == null)
            .SelectMany(d => d.Battles).Where(b => b.ClosedOn == null).Select(b => b.RegionId).ToHashSet();
        var units = state.Defense.ToBuilder();
        var accords = previous.Agreements.ToBuilder();
        // A pact permits negotiations, not automatic basing. Offer only spare host capacity.
        if (!opening && date.Month == 1)
        {
            foreach (var pact in state.DefensePacts ?? [])
            {
                if (pact.DissolvedOn != null || pact.Since > date || pact.Credibility < 65) continue;
                foreach (var host in pact.Members.Where(pact.Protects))
                {
                    if (!countries.TryGetValue(host, out var local) || local.GovernmentSupport < 55 ||
                        local.Institutions?.HasState != true || local.Assembly?.Caretaker == true) continue;
                    var site = previous.Sites.Where(s => s.Host == host && s.Country == host && s.Condition >= .7 &&
                        s.Status is "Active" or "Reserve" && controlling.GetValueOrDefault(s.Region, host) == host &&
                        !contested.Contains(s.Region) && !accords.Any(a => a.Region == s.Region && a.Ended == null) &&
                        s.Capacity - s.Permanent - s.Temporary >= 200 && pact.CoversRegion(s.Region))
                        .MaxBy(s => s.Capacity - s.Permanent - s.Temporary);
                    if (site == null) continue;
                    var guest = pact.Members.FirstOrDefault(g => pact.Owes(g, host) && countries.GetValueOrDefault(g)?.GovernmentSupport >= 45 &&
                        !state.AtWar(host, g, date) &&
                        !accords.Any(a => a.Host == host && a.Guest == g && (a.Ended == null || a.Ended.Value.AddYears(3) > date)) &&
                        RandomEventCalendar.Sample(scenario.EventSeed, date, "base/" + host, g) < .008);
                    if (guest == null) continue;
                    accords.Add(new(guest, host, site.Region, date, date.AddYears(3), pact.Name, local.NationalOffice?.Name,
                        local.GovernmentSupport, 0)
                    {
                        Treaty = pact.Id,
                        Capacity = (site.Capacity - site.Permanent - site.Temporary) / 2,
                        Air = site.Branch == MilitaryBranch.Air,
                        Naval = site.Branch == MilitaryBranch.Navy
                    });
                }
            }
        }
        foreach (var (i, p) in previous.Agreements.Index())
        {
            if (p.From > date || p.Ended != null && previous.Agreements.Any(a => a.Guest == p.Guest &&
                a.Host == p.Host && a.Region == p.Region && a.From > p.From && a.From <= date)) continue;
            var idx = 0;
            while (idx < units.Count && units[idx].CountryId != p.Guest) idx++;
            if (idx == units.Count || units[idx].Composition is not { } composition ||
                !countries.TryGetValue(p.Host, out var host) || !countries.TryGetValue(p.Guest, out var guest))
            {
                if (p.Ended == null) accords[i] = p with { Ended = date, Reason = "Authority withdrawn", FeeUsd = 0 };
                continue;
            }
            var force = units[idx];
            var groups = ArmyFormations.For(composition);
            var exchange = ExchangeId(p.Host);
            var foreign = groups.FirstOrDefault(g => g.Id == exchange && g.Home == p.Region);
            if (p.Ended != null && foreign == null) continue;
            var power = host.NationalOffice?.Name;
            var change = power != p.Government;
            var support = Math.Clamp(p.Support * .95 + .05 * host.GovernmentSupport - (change ? 5 : 0), 0, 100);
            var reason = !p.HasAuthority(state, date) ||
                controlling.GetValueOrDefault(p.Region, _owners[p.Region]) != p.Host || host.Institutions?.HasState == false ||
                guest.Institutions?.HasState == false || state.AtWar(p.Host, p.Guest, date)
                ? "Authority withdrawn" :
                support < 30 || change && support < 43 ? "Consent withdrawn" : date >= p.Until && support < 50 ? "Expired" : null;
            // Only a peaceful rotation can be settled in the monthly personnel ledger.
            // Leave a trapped guest in place for the daily retreat and capture rules.
            // If peace or release from a mission comes later, finish that same rotation.
            if ((p.Ended != null || reason != null) && foreign is { Mission: null, Movement: null } && foreign.RegionId == p.Region &&
                !contested.Contains(p.Region) && !state.AtWar(p.Guest, controlling.GetValueOrDefault(p.Region, p.Host), date))
            {
                var home = groups.Where(g => g.Branch == foreign.Branch && g.ServiceType == foreign.ServiceType &&
                    g.DetachmentOf == null && g.EquipmentPurchaseId == null && g.RegionId == g.Home &&
                    _owners.GetValueOrDefault(g.Home) == p.Guest && controlling.GetValueOrDefault(g.Home, p.Guest) == p.Guest &&
                    g.Mission == null && g.Movement == null).MaxBy(g => g.Personnel);
                if (home == null || groups.Any(g => g.DetachmentOf == foreign.Id))
                {
                    var region = _countries[p.Guest].Regions.OrderByDescending(r => r.Population)
                        .FirstOrDefault(r => controlling.GetValueOrDefault(r.Id, p.Guest) == p.Guest);
                    if (region != null)
                        units[idx] = force with
                        {
                            Composition = ArmyFormations.Apply(composition, groups.Replace(foreign,
                                foreign with { RegionId = region.Id, HomeRegionId = region.Id }), date)
                        };
                }
                else
                    units[idx] = force with
                    {
                        Composition = ArmyFormations.Apply(composition, groups.Remove(foreign)
                            .Replace(home, ArmyFormationOperations.Combine(home, foreign)), date)
                    };
            }
            if (p.Ended != null) continue;
            var fee = opening || reason != null ? 0 : Math.Min((foreign?.Personnel ?? 0) * .0004,
                (force.LastMonthlySpending ?? 0) / rates[_countries[p.Guest].CurrencyId] * .001);
            accords[i] = p with
            {
                Government = power,
                Support = support,
                FeeUsd = fee,
                Ended = reason != null ? date : null,
                Reason = reason,
                Until = reason == null && date >= p.Until ? date.AddYears(5) : p.Until
            };
        }
        // The register keeps expired leases for the posting history. Only a
        // current agreement with this host can supply support for a new stay.
        var consent = new Dictionary<(string Guest, string Host, string Region), StationAgreement>();
        foreach (var agreement in accords)
        {
            if (agreement.Ended != null || agreement.From > date || date >= agreement.Until) continue;
            var key = (agreement.Guest, agreement.Host, agreement.Region);
            if (!consent.TryGetValue(key, out var current) || agreement.From > current.From)
                consent[key] = agreement;
        }
        var sites = ImmutableArray.CreateBuilder<Station>();
        var oldSites = previous.Sites.ToDictionary(s => s.Id);
        var postings = previous.Postings.ToBuilder();
        var last = previous.Postings.GroupBy(p => p.Formation).ToDictionary(g => g.Key, g => g.Last());
        for (var index = 0; index < units.Count; index++)
        {
            var f = units[index];
            if (f.Composition is not { } comp) continue;
            var groups = ArmyFormations.For(comp);
            var budget = (f.LastMonthlySpending ?? 0) / rates[_countries[f.CountryId].CurrencyId];
            var funding = Math.Clamp((f.LastMonthlySpending ?? 0) / Math.Max(.0001, f.ApprovedMonthlyBudget ?? 0), 0, 1);
            // Annual consolidation or relocation. Normal travel still takes time.
            if (!opening && date.Month == 1 && date.Year > scenario.Start.Year + 1 &&
                !state.Disputes.Any(x => x.Involves(f.CountryId)))
            {
                var country = f.CountryId;
                var home = groups.Where(g => g.Branch == MilitaryBranch.Land && g.Movement == null && g.Mission == null &&
                    g.DetachmentOf == null && g.EquipmentPurchaseId == null && g.Home == g.RegionId &&
                    _owners.GetValueOrDefault(g.Home) == country && !groups.Any(h => h.DetachmentOf == g.Id)).ToArray();
                var source = home.MinBy(g => g.Personnel);
                if (source != null && home.Length > 2 && oldSites.TryGetValue(SiteId(country, source.Home, MilitaryBranch.Land), out var site))
                {
                    var destination = _countries[country].Regions.Where(r => r.Id != source.Home &&
                        controlling.GetValueOrDefault(r.Id, country) == country && !contested.Contains(r.Id))
                        .Where(r => funding < .55 ? oldSites.TryGetValue(SiteId(country, r.Id, MilitaryBranch.Land), out var target) &&
                            target.Capacity - target.Permanent >= source.Personnel : site.Condition < .6 && !groups.Any(g => g.Home == r.Id))
                        .MaxBy(r => r.Population);
                    if (destination != null)
                    {
                        groups = groups.Replace(source, source with { HomeRegionId = destination.Id });
                        units[index] = f with { Composition = ArmyFormations.Apply(comp, groups, date) };
                    }
                }
            }
            groups = groups.RemoveAll(g => g.Mission?.Lift != null);
            foreach (var g in groups)
            {
                var id = f.CountryId + "/" + g.Id;
                if (last.GetValueOrDefault(id)?.Region != g.RegionId) postings.Add(new(id, g.RegionId, date, g.Personnel));
            }
            // A sea voyage does not close the home station or create a station at sea.
            var rooms = groups.Select(g => g.Branch == MilitaryBranch.Navy && _sea.IsWater(g.RegionId)
                ? g with { RegionId = g.Home } : g).Where(g => _owners.ContainsKey(g.RegionId)).GroupBy(g => (g.RegionId, g.Branch));
            foreach (var room in rooms)
            {
                var (region, branch) = room.Key;
                if (occupied?.Contains((f.CountryId, region)) == true) continue;
                var id = SiteId(f.CountryId, region, branch);
                oldSites.Remove(id, out var old);
                var staff = room.Where(g => g.Home == region && g.Movement == null).Sum(g => g.Personnel);
                var visitors = room.Sum(g => g.Personnel) - staff;
                if (staff == 0 && old == null && visitors == 0) continue;
                var status = staff > 0 ? "Active" : "Temporary";
                var authorized = room.Where(x => x.Home == region).Sum(x => x.Personnel);
                var capacity = old?.Capacity ?? Math.Max(1, (int)Math.Ceiling(authorized * 1.18));
                var build = staff + visitors > capacity * .95 && funding > .6 && !opening;
                var share = (staff + visitors) / (double)Math.Max(1, f.ActivePersonnel ?? 1);
                var costs = share * budget;
                var condition = Math.Clamp((old?.Condition ?? .85) + (opening ? 0 : .012 * (funding - .58)) -
                    (contested.Contains(region) && !opening ? .004 : 0), .1, 1);
                var work = build || !opening && old == null && staff > 0 || condition < .65 && funding > .55 ? costs * .025 : 0;
                if (build) capacity += Math.Max(1, (int)Math.Ceiling(capacity * .08));
                if (!opening && funding < .45 && date.Month == 1) capacity = Math.Max(1, (int)(capacity * .95));
                visitors += Math.Max(0, staff - capacity);
                staff = Math.Min(staff, capacity);
                if (work > 0) condition = Math.Min(1, condition + .012);
                var history = old?.History ?? [];
                if (history.IsEmpty || history[^1].Status != status || history[^1].Personnel != staff + visitors)
                    history = history.Add(new(date, status, staff + visitors));
                sites.Add(new(id, f.CountryId, region, _owners[region], branch, capacity, staff, visitors, condition, status,
                    _terminals[region].Contains(branch == MilitaryBranch.Air ? "airport" : branch == MilitaryBranch.Navy ? "port" : "-"),
                    costs * .045, work, (int)((staff + visitors) * .055 * condition),
                    consent.GetValueOrDefault((f.CountryId, _owners[region], region))?.Support ?? countries[f.CountryId].GovernmentSupport,
                    history.Length > 60 ? history.RemoveAt(0) : history));
            }
        }
        foreach (var old in oldSites.Values)
        {
            var elapsed = date.DayNumber - old.History[^1].Date.DayNumber;
            // A station held by the enemy cannot become a reserve base on
            // the first of every month and be captured again that evening.
            var status = occupied?.Contains((old.Country, old.Region)) == true ? "Occupied" : old.Status switch
            {
                "Temporary" or "Occupied" => "Closed",
                "Reserve" when elapsed >= 365 => "Closed",
                "Closed" when elapsed >= 730 => "Civil use",
                "Closed" or "Civil use" => old.Status,
                _ => "Reserve"
            };
            sites.Add(old with
            {
                Status = status,
                Permanent = 0,
                Temporary = 0,
                OperationsUsd = 0,
                ConstructionUsd = 0,
                CivilJobs = status == "Civil use" ? old.Capacity / 40 : 0,
                Condition = Math.Max(.1, old.Condition - .002),
                History = status == old.Status ? old.History : old.History.Add(new(date, status, 0))
            });
        }
        return state with
        {
            Defense = units.ToImmutable(),
            Stations = new(sites.ToImmutable(), accords.ToImmutable(),
            [.. postings.GroupBy(p => p.Formation).SelectMany(g => g.TakeLast(12))], previous.InlandPortsAssigned)
        };
    }
}
