using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Concentration is measured against the current national population.
    // It may sustain a local identity, but is not a grievance in itself.
    private static double Concentration(ImmutableArray<GroupShare> district, ImmutableArray<GroupShare> national)
    {
        double local = 0;
        foreach (var x in district)
            if (x.Name != PopulationGroups.Other) local += Math.Max(0, x.Share - national.Share(x.Name));
        return Math.Min(1, local);
    }

    private WorldState ReviewMovements(WorldState world, HashSet<string> busy, HashSet<string> blocked)
    {
        var date = world.Date;
        var constitution = world.Constitution!;
        var order = constitution.Order!;
        var old = order.Movements.ToDictionary(m => m.Region);
        var ballots = (order.Ballots ?? []).Where(b => b.Active || b.Stage == "Enacted" ||
            b.Changed.AddYears(5) > date).ToDictionary(b => b.Region, StringComparer.Ordinal);
        var movements = new List<RegionalMovement>();
        var governments = order.Governments.ToBuilder();
        var states = constitution.States.ToBuilder();
        var security = world.Security!;
        var authorities = (security.Administration ?? []).ToBuilder();
        var events = world.Events.ToBuilder();
        var candidates = Initiatives().Where(p => !p.Union).SelectMany(p => p.Regions.Select(r => (r, p)))
            .ToLookup(x => x.r, x => x.p);
        // The winners of a national power struggle can oppose secession themselves.
        // Credit a territorial movement only with control held by its own branch.
        var factions = (world.International?.Factions ?? []).ToLookup(f => f.Region);
        var links = (_scenario.Security?.FormationNetwork?.Links ?? []).Where(l => !l.SeaCrossing)
            .SelectMany(l => new[] { (l.From, l.To), (l.To, l.From) }).ToLookup(p => p.Item1, p => p.Item2);
        // Skip transfers made in this review. A region can take part again under
        // a successor's own institutions after the map has been repartitioned.
        var settledRegions = states.Where(s => s.Since == date).SelectMany(s => s.Regions).ToHashSet();
        var interests = HistoricalInterest.World2000.Where(h => h.Community > 0).ToDictionary(h => h.Region);
        var pressures = (security.Geopolitics?.Rivalries ?? []).Where(r => r.Region != null)
            .ToLookup(r => r.Region);
        double Draw(string code, string key) => RandomEventCalendar.Sample(_scenario.EventSeed, date, key, code);
        foreach (var country in _scenario.Countries)
        {
            var id = country.Id;
            if (world.PlayerStates?.Reserved(id) == true)
            {
                movements.AddRange(order.Movements.Where(m => m.Parent == id));
                continue;
            }
            var c = world.Countries[_countryIndex[id]];
            if (c.Mandate != null || country.Regions.Length < 2 || c.Politics is not { } politics || c.Development == null ||
                c.Institutions?.HasState != true || order.Status(id)?.Lost == true)
            {
                movements.AddRange(order.Movements.Where(m => m.Parent == id && ballots.GetValueOrDefault(m.Region)?.Active == true));
                continue;
            }
            var stability = politics.Power.Stability;
            var crisis = stability < 34 || politics.Power.Legitimacy < 28;
            var autonomy = c.Institutions.Practice.Axes.Decentralization / 100;
            var localParties = politics.Parties.Where(p => p.Organization?.Origin == "Separatist")
                .ToLookup(p => p.Organization!.Home);
            var retained = c.Budget?.Local?.Regions.Where(x => x.Rule == LocalRule.Rival)
                .ToDictionary(x => x.Region, StringComparer.Ordinal);
            var remaining = country.Regions.Length;
            var departures = new HashSet<string>();
            foreach (var r in country.Regions.OrderBy(r => r.Id, StringComparer.Ordinal))
            {
                if (settledRegions.Contains(r.Id)) continue;
                var previousVote = ballots.GetValueOrDefault(r.Id);
                var former = old.GetValueOrDefault(r.Id);
                if (former?.Parent != id) former = null;
                if (blocked.Contains(r.Id))
                {
                    if (former != null && previousVote?.Active == true) movements.Add(former);
                    continue;
                }
                var row = world.Regions[_regionIndex[r.Id]];
                var existing = candidates[r.Id].FirstOrDefault(p => p.Members.Contains(id));
                var party = localParties[r.Id].Sum(p => p.Support);
                bool enclaved = r.Id is "SOL" or "GE-AB" or "CYN";
                var grievance = c.PublicOrder?.Districts.FirstOrDefault(x => x.Region == r.Id)?.Memory ?? 0;
                var dissent = Math.Max(0, 55 - row.Satisfaction + .16 * grievance);
                var rebel = 0d;
                foreach (var faction in factions[r.Id])
                    if (faction.Host == id && (faction.Network == former?.Id || faction.Network == "local-" + r.Id))
                        rebel = Math.Max(rebel, 100 * faction.Control);
                var pressure = pressures[r.Id].Where(x => x.Target == id).MaxBy(x => x.MinorityGrievance);
                var rights = row.Communities?.Grievance ?? 0;
                var localPetition = rights > 28 && dissent > 5 && Draw(r.Id, "access-petition") < .005 * rights ||
                    pressure is { MinorityGrievance: >= 20 } && dissent >= 12 &&
                    Draw(r.Id, "minority-petition") < .002 * pressure.MinorityGrievance;
                if (former == null && !localPetition && !enclaved && rebel < 25 && party < 2 &&
                    (!crisis || dissent < 19 || Draw(r.Id, "local-petition") > .04)) continue;
                var tie = interests.GetValueOrDefault(r.Id);
                var memory = tie?.Memory ?? former?.Memory ?? Math.Clamp(.06 + .006 * (existing?.Base ?? 15), 0, 1);
                var ethnic = tie?.Community ?? 0;
                var language = tie?.Language ?? 0;
                if (row.Communities is { } district && c.Communities is { } countryGroups)
                {
                    ethnic = Concentration(district.Nationalities, countryGroups.Nationalities);
                    language = Concentration(district.Native, countryGroups.Native);
                }
                var identity = .4 * ethnic + .25 * language + .35 * memory;
                string code = existing?.Regions.Length == 1 ? existing.Id : "REG-" + r.Id;
                var m = former ?? new RegionalMovement(code, id, r.Id, existing?.Name ?? r.Name, identity, language,
                    ethnic, memory, enclaved ? .88 : autonomy, enclaved ? 72 : 30 + 24 * memory, 0,
                    enclaved ? 89 : rebel, 0, enclaved ? "Frozen" : "Petition", null, 0, 0, 0);
                if (m.Phase == "Reintegrated" && previousVote?.Active != true && !crisis && rebel < 10)
                {
                    if (enclaved) movements.Add(m);
                    continue;
                }
                var account = row.Community;
                double grants = Math.Max(0, account?.FederalTransfer ?? 0);
                double dependence = grants / Math.Max(.001, grants + (account?.LocalReceipts ?? 0));
                var centralization = Math.Max(0, m.Autonomy - autonomy);
                var local = Math.Clamp(m.Autonomy + Math.Clamp(autonomy - m.Autonomy, -.09, .05) +
                    (m.Support > 50 && !crisis && politics.Power.Competition > 45 ? .06 : 0), 0, 1);
                var outside = Math.Min(5, m.FundingUsd / Math.Max(.01, m.LocalRevenueUsd));
                var target = 16 + 35 * memory + .32 * rights * (1 - .5 * local) + .1 * (pressure?.MinorityGrievance ?? 0) + outside + .72 * dissent + Math.Min(14, party) + 19 * centralization
                    - 16 * dependence - 11 * local + .33 * Math.Max(rebel, m.Control) + (crisis ? 11 : 0);
                var support = Math.Clamp(.67 * m.Support + .33 * target + 5 * (Draw(r.Id, "local-vote") - .5), 0, 100);
                bool uprising = rebel >= 35 || crisis && support > 59 && m.Years >= 2 && (centralization > .08 || rights > 55 && local < .3);
                var sponsor = pressures[r.Id].FirstOrDefault(x => x.Target == id && x.Sponsoring)?.Actor;
                bool freeze = m.Phase == "Frozen" && !uprising && m.Control > 45;
                double control = Math.Clamp(Math.Max(rebel, m.Control + (uprising ?
                    7 + 7 * Draw(r.Id, "defection") + outside : freeze ? 0 : -14)), 0, 100);
                if (freeze && TerritorialSettlement.Reintegration(_scenario.EventSeed, date, r.Id, local, support))
                {
                    freeze = false;
                    control = 0;
                    local = Math.Max(.7, local);
                }
                var phase = uprising ? "Insurgency" : freeze ? "Frozen" : m.Control > 0 ? "Disarming" :
                    support < 37 && m.Years >= 3 ? "Reintegrated" : local > m.Autonomy ? "Autonomy" : "Petition";
                if (enclaved && control <= 0 && !uprising) phase = "Reintegrated";
                var quiet = uprising ? 0 : m.QuietYears + 1;
                if (uprising && m.Years >= 7 && Math.Abs(control - m.Control) < 3) phase = "Frozen";
                var men = security.Defense.FirstOrDefault(d => d.CountryId == id)?.ActivePersonnel ?? 0;
                int defectors = uprising ? Math.Min(m.Defectors + (int)(.002 * men), (int)(.04 * men)) :
                    (int)(m.Defectors * (freeze ? 1 : .45));
                int ballot = m.PeaceYear;
                if (ballot == 0 && !freeze && m.Control > 35 && !uprising && support > 50)
                    ballot = date.Year + 2;
                if (ballot > date.Year) phase = "Peace agreement";
                var quote = world.Currencies[_countryCurrencies[_countryIndex[id]]].UnitsPerDollar;
                var income = row.NominalOutput / quote;
                var receipt = retained?.GetValueOrDefault(r.Id);
                var resources = Math.Clamp(.2 + .4 * (account?.Resources ?? 0) + .2 * local, 0, .85);
                var partner = links[r.Id].Where(_regionIndex.ContainsKey)
                    .Select(k => BorderSovereign(world, k)).Distinct()
                    .Where(x => x != id && _countryIndex.ContainsKey(x) && order.Status(x)?.Lost != true && AccessModel.Affinity(_scenario, world, x, id) > 40)
                    .OrderByDescending(x => Math.Min(AccessModel.Affinity(_scenario, world, id, x),
                        AccessModel.Affinity(_scenario, world, x, id))).ThenBy(x => x, StringComparer.Ordinal).FirstOrDefault();
                bool transit = partner != null || _scenario.Security?.FormationNetwork?.Ports?.Contains(r.Id) == true;
                var next = m with
                {
                    Identity = identity,
                    LocalLanguage = language,
                    LocalCommunity = ethnic,
                    Phase = phase,
                    Sponsor = sponsor,
                    Support = support,
                    Dependency = dependence,
                    Control = control,
                    Autonomy = local,
                    QuietYears = quiet,
                    Years = m.Years + 1,
                    FundingUsd = 0,
                    Defectors = defectors,
                    Disarmed = m.Disarmed + Math.Max(0, m.Defectors - defectors),
                    Partner = partner,
                    PeaceYear = ballot,
                    ResourceShare = resources,
                    Transit = transit,
                    LocalRevenueUsd = receipt?.Authority == m.Id ? receipt.Retained / quote :
                        income * control / 100 * resources * .12
                };
                bool due = ballot > 0 && date.Year >= ballot && !uprising && support >= 50;
                // A collapse may leave several administrations in place. A single
                // military gain does not create one, nor can it replace a ratified ballot.
                bool established = former is { Years: >= 2, Phase: "Insurgency" or "Frozen", Control: >= 50, Support: >= 50 }
                    && phase is "Insurgency" or "Frozen" && support >= 50 &&
                    (former.LocalRevenueUsd > 0 || former.FundingUsd > 0 || former.Defectors > 0 || former.Autonomy >= .5);
                bool unilateral = established && control >= 78 && support >= 65 && (phase == "Frozen" ? Draw(r.Id, "declaration") < .002 :
                    crisis && uprising && next.Years >= 4);
                bool petition = !freeze && !enclaved && existing == null && support >= 58 && !uprising && quiet >= 3 &&
                    politics.Power.Competition > 45 && Draw(r.Id, "referendum") < .065;
                bool breakup = established && stability < 18 && politics.Power.Legitimacy < 20 && control >= 60;
                var free = (!busy.Contains(id) || breakup && remaining < country.Regions.Length) &&
                    remaining > 1 && !world.Countries.Any(a => a.Id == code) &&
                    !constitution.Federations.Any(f => f.Members.Contains(id)) &&
                    !security.Disputes.Any(d => d.WarSince != null && d.PeaceOn == null && d.Involves(id));
                if (free && previousVote == null && (due || petition) && !unilateral && !breakup &&
                    !ballots.Values.Any(b => b.Active && (b.Parent == id || b.Recipient == id)) &&
                    !constitution.Processes.Any(p => p.Regions.Contains(r.Id) && p.Stage is "Negotiations" or "Ratified"))
                {
                    // A petition for accession names one stable, consenting neighbour.
                    // Voters cannot be transferred to a different partner after the poll.
                    var destination = !due && partner != null && partner == former?.Partner &&
                        !busy.Contains(partner) && !ballots.Values.Any(b => b.Active && (b.Parent == partner || b.Recipient == partner)) &&
                        AccessModel.Affinity(_scenario, world, id, partner) >= 55 &&
                        AccessModel.Affinity(_scenario, world, partner, id) >= 55 &&
                        CivilRelations.Link(c, partner)?.Recognized != false ? partner : null;
                    var petitioned = new StatusBallot(r.Id, id, m.Name, code, destination, date, date,
                        "Petition", null, due, [], []);
                    ballots[r.Id] = petitioned;
                    PublishBallot(petitioned, events);
                    next = next with { PeaceYear = 0 };
                }
                var approved = previousVote is { Stage: "Ratified", Interrupted: null } &&
                    previousVote.Movement == code && previousVote.Vote is { } count && count.Yes > count.No &&
                    count.Cast * 5 >= count.Electorate * 2 && !uprising && control < 10 &&
                    (previousVote.Recipient == null || !busy.Contains(previousVote.Recipient));
                if (free && (approved || unilateral || breakup))
                {
                    busy.Add(id);
                    remaining--;
                    departures.Add(r.Id);
                    if (approved && previousVote?.Recipient is { } recipient)
                    {
                        busy.Add(recipient);
                        authorities.Add(new(r.Id, id, recipient, recipient, "accession-" + code, date,
                            "The two governments and local voters approved accession.", recipient));
                        next = next with { Phase = "Accession" };
                    }
                    else
                    {
                        var state = new Independence(code, m.Name, existing?.Flag ?? "sim-regional", id, [r.Id], date);
                        state = Settlement(world, state, next);
                        ImmutableArray<Mandate> mandate = approved && previousVote?.Vote is { } result
                            ? [new(r.Id, 100d * result.Yes / Math.Max(1, result.Yes + result.No),
                                100d * result.Cast / Math.Max(1, result.Electorate), true)]
                            : default;
                        world = Separate(world with { Constitution = constitution with { States = states.ToImmutable() } },
                            state, mandate, next);
                        states.Add(state);
                        governments.Add(new(code, m.Name, state.Flag, unilateral || breakup ? "Unrecognized" : "Independent",
                            date, unilateral || breakup ? id : null, sponsor, [], Predecessor: id));
                        next = next with { Phase = "Self-government" };
                    }
                    if (previousVote is { Active: true })
                    {
                        var decision = previousVote with
                        {
                            Stage = approved ? "Enacted" : "Cancelled",
                            Changed = date,
                            Reason = approved ? null : "Territorial jurisdiction changed",
                            Interrupted = null,
                            QuietSince = null
                        };
                        ballots[r.Id] = decision;
                        PublishBallot(decision, events);
                    }
                }
                if (next.Phase != former?.Phase)
                    events.Add(new($"{date:yyyyMMdd}/regional/{r.Id}", "regional_status", date, id,
                        r.Id, m.Name + " · " + next.Phase, "Local institutions reviewed the territorial settlement.", null));
                movements.Add(next);
            }
            if (country.Regions.Length - remaining >= 2 && remaining == 1)
            {
                // The final successor keeps the predecessor's ledger, currency, seats and treaty obligations.
                var rump = country.Regions.Single(r => !departures.Contains(r.Id));
                var previous = governments.FirstOrDefault(g => g.Id == id);
                if (previous != null) governments.Remove(previous);
                governments.Add(new(id, rump.Name, "sim-regional", "Independent", date, null, null, [], Predecessor: id));
                events.Add(new($"{date:yyyyMMdd}/succession/{id}", "constitutional_change", date, id, rump.Id,
                    rump.Name, "The remaining government assumed the predecessor's obligations.", null));
            }
        }
        return world with
        {
            Events = events.ToImmutable(),
            Security = world.Security! with { Administration = authorities.ToImmutable() },
            Constitution = constitution with
            {
                States = states.ToImmutable(),
                Order = order with
                {
                    Movements = [.. movements],
                    Governments = governments.ToImmutable(),
                    Ballots = ballots.Count == 0 ? null : [.. ballots.Values.OrderBy(b => b.Region, StringComparer.Ordinal)]
                }
            }
        };
    }
}
