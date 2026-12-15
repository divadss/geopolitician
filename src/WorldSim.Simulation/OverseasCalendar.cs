using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Off-map campaigns share a roster and a peace process. They never create
// a territorial claim, a synthetic map location or a player movement order.
internal sealed class OverseasCalendar(Scenario scenario)
{
    private readonly Dictionary<string, CivilTerminal> _terminals =
        (scenario.CivilTransport?.Terminals ?? []).ToDictionary(t => t.Id);
    private readonly ILookup<string, CivilTerminal> _ports = Terminals(scenario);

    private static ILookup<string, CivilTerminal> Terminals(Scenario scenario)
    {
        var owners = ArmyFormations.RegionOwners(scenario);
        return (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode is "airport" or "port")
            .OrderByDescending(t => t.MonthlyCapacity.Passengers).ThenBy(t => t.Id, StringComparer.Ordinal)
            .ToLookup(t => owners[t.RegionId]);
    }

    public static bool CanLift(Scenario scenario, string country)
    {
        var regions = scenario.Countries.First(c => c.Id == country).Regions;
        return scenario.Id == "world-2000" && scenario.Security?.FormationNetwork != null &&
            scenario.CivilTransport?.Terminals.Any(t => (t.Mode == "port" || t.Mode == "airport" &&
                t.MonthlyCapacity.Passengers > 0) && regions.Any(r => r.Id == t.RegionId)) == true;
    }

    public ImmutableArray<DisputeState> Link(ImmutableArray<DisputeState> disputes, SecurityState security,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (!disputes.Any(NeedsRoster)) return disputes;
        var result = disputes.ToBuilder();
        // Rebuild shared membership after an exit, keeping any independent mandate in the same campaign.
        foreach (var group in disputes.Index().Where(x => Eligible(x.Item) && x.Item.Campaign != null)
            .GroupBy(x => x.Item.Campaign!.Id))
        {
            if (!group.Any(x => x.Item.Partners?.Any(m => m.LeftOn == date) == true)) continue;
            var initiators = group.SelectMany(x => x.Item.Members().Where(m => m.Ally == x.Item.Initiator)
                .Select(m => m.CountryId).Prepend(x.Item.Initiator!)).Distinct().Order(StringComparer.Ordinal).ToImmutableArray();
            var defenders = group.SelectMany(x => x.Item.Members().Where(m => m.Ally != x.Item.Initiator)
                .Select(m => m.CountryId)).Except(initiators).Order(StringComparer.Ordinal).ToImmutableArray();
            foreach (var (i, w) in group)
                result[i] = w with { Campaign = w.Campaign! with { Initiators = initiators, Allies = defenders } };
        }
        var relations = BilateralDiplomacy.IndexDisputes(disputes, new HashSet<string>());
        bool Compatible(string a, string b)
        {
            var d = relations.GetValueOrDefault(BilateralDiplomacy.Key(a, b));
            if (disputes.Any(w => w.Opposes(a, b))) return false;
            var opening = scenario.Security!.OpeningRelationships?.GetValueOrDefault(a, []).FirstOrDefault(r => r.PartnerId == b);
            var opinion = BilateralDiplomacy.Score(a, b, opening, d, security.DiplomaticRelations);
            return opinion.FromFirst >= 0 && opinion.FromSecond >= 0;
        }
        foreach (var (index, d) in disputes.Index().Where(x => NeedsRoster(x.Item))
            .OrderBy(x => x.Item.WarSince).ThenBy(x => x.Item.Id, StringComparer.Ordinal))
        {
            var attacker = d.Initiator!;
            var defender = attacker == d.SideA ? d.SideB : d.SideA;
            var members = d.Members().ToArray();
            var attacking = members.Where(m => m.Ally == attacker).Select(m => m.CountryId).Prepend(attacker).ToArray();
            var existing = result[index].Campaign ?? result.FirstOrDefault(other => Eligible(other) && other.Campaign is { } c &&
                c.Defender == defender && attacking.All(id => !c.Allies.Contains(id) && c.Initiators.All(a => Compatible(a, id))) &&
                !members.Any(m => m.Ally == defender && c.Initiators.Contains(m.CountryId)))?.Campaign;
            var id = existing?.Id ?? d.ActiveWarId ?? d.Id;
            var joined = (existing?.Initiators ?? []).Union(attacking).ToImmutableArray();
            var allies = (existing?.Allies ?? []).Concat(members.Where(m => m.Ally == defender).Select(m => m.CountryId))
                .Except(joined).Distinct().Order(StringComparer.Ordinal).ToImmutableArray();
            if (existing != null)
            {
                for (var i = 0; i < result.Count; i++)
                    if (result[i] is { PeaceOn: null, Campaign: { } campaign } && campaign.Id == id)
                        result[i] = result[i] with { Campaign = campaign with { Initiators = joined, Allies = allies } };
                if (d.Campaign == null)
                    events.Add(new($"{date:yyyyMMdd}/joined/{id}/{attacker}", "campaign_joined", date, attacker, null,
                        "Joined an existing conflict", string.Join(" + ", joined), null, PartnerCountryId: defender));
            }
            if (d.Campaign == null) result[index] = d with { Campaign = new(id, defender, joined, allies, []) };
        }
        return result.ToImmutable();

        bool NeedsRoster(DisputeState d) => Eligible(d) && (d.Campaign == null ||
            d.Partners?.Any(m => m.On == date || m.LeftOn == date) == true || d.Councils?.Any(c => c.On == date && c.Activated) == true);
        static bool Eligible(DisputeState d) => d.WarSince != null && d.PeaceOn == null && (d.Battles.IsEmpty || d.Campaign != null) &&
            d.DomesticOpposition == null && d.SideA != d.SideB && (d.Initiator == d.SideA || d.Initiator == d.SideB);
    }

    public DefenseState Move(DefenseState force, IEnumerable<OverseasCampaign> commitments, MovementDay day,
        DeploymentLogisticsPolicy? policy, bool authorized, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (force.Composition is not { } composition) return force;
        var requested = commitments.ToArray();
        if (requested.Length == 0 && composition.Formations?.Any(g => g.Mission?.Lift != null) != true) return force;
        var groups = ArmyFormations.For(composition).ToBuilder();
        var id = force.CountryId;
        var changed = false;
        var limit = policy == null ? 0 : DeploymentLogistics.FundedCapacity(force, policy, date);
        var allowance = Math.Max(0, limit - groups.Where(g => g.Movement != null).Sum(g => (double)g.Personnel));
        var spent = 0d;
        var repatriation = 0d;
        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            if (group.Mission is not { Lift: { } lift } mission) continue;
            var keep = authorized && requested.Any(c => c.Id == mission.BattleId) &&
                DeploymentLogistics.CanDeploy(force, group.Home, date) && limit > 0;
            if (!keep && !lift.Returning)
            {
                // Charge once on departure. A cancelled, partially loaded journey
                // only incurs expenses for the share that travelled.
                repatriation += Math.Min(lift.Loaded, group.Personnel + lift.Cargo) *
                    (policy?.DailyCostMillionsPerThousand ?? 0) / 1000 * (lift.Mode == "airport" ? 3 : 1.4);
                lift = lift with { Returning = true, Remaining = lift.Loaded == 0 ? 1 : Duration(lift.Mode) };
            }
            if (lift.Returning)
            {
                groups[i] = lift.Remaining <= 1
                    ? group with { Mission = null, RestUntil = date.AddDays(2) }
                    : group with { Mission = mission with { Lift = lift with { Remaining = lift.Remaining - 1 } } };
                changed = true;
                continue;
            }
            if (lift.Arrived) continue;
            var load = group.Personnel + lift.Cargo;
            if (lift.Loaded < load)
            {
                if (!_terminals.TryGetValue(lift.Terminal, out var site) || !day.Open(site))
                {
                    site = _ports[id].FirstOrDefault(t => t.Mode == lift.Mode && day.Open(t));
                    if (site == null) continue;
                }
                var amount = day.Load(site, (int)Math.Min(load - lift.Loaded, allowance), mission.BattleId);
                if (amount == 0) continue;
                allowance -= amount;
                spent += amount * policy!.DailyCostMillionsPerThousand / 1000 * (lift.Mode == "airport" ? 3 : 1.4);
                lift = lift with { Loaded = lift.Loaded + amount, Terminal = site.Id };
            }
            else lift = lift with { Remaining = lift.Remaining - 1 };
            groups[i] = group with { Mission = mission with { Lift = lift } };
            if (lift.Arrived)
                events.Add(new($"{date:yyyyMMdd}/arrival/{group.Id}", "overseas_arrival", date, id, null,
                    lift.Mode == "airport" ? "Airlift completed" : "Sea transport completed",
                    "Personnel and equipment reached the shared campaign.", mission.BattleId));
            changed = true;
        }

        if (authorized && force.Governance?.CanAuthorize != false && limit > 0)
        {
            var free = Math.Max(0, limit - groups.Where(DeploymentLogistics.IsAway).Sum(g => (double)g.Personnel));
            foreach (var c in requested)
                foreach (var site in _ports[id].Where(day.Open).DistinctBy(t => t.Mode))
                {
                    if (groups.Any(g => g.Mission?.BattleId == c.Id && g.Mission.Lift?.Mode == site.Mode)) continue;
                    var home = groups.Where(g => g.Branch == MilitaryBranch.Land && g.RegionId == g.Home &&
                        g.Mission == null && g.Movement == null && g.DetachmentOf == null && g.EquipmentPurchaseId == null &&
                        !(g.RestUntil > date) && DeploymentLogistics.CanDeploy(force, g.Home, date))
                        .MaxBy(g => g.Personnel);
                    if (home == null) break;
                    var count = (int)Math.Min(Math.Min(free, home.Personnel / 5), limit / (2 * requested.Length));
                    if (count < 1) continue;
                    var cargo = Math.Max(1, count / (home.Mobility == GroundMobility.Mechanized ? 2 : 4));
                    var lift = new OverseasLift(site.Mode, site.Id, cargo, 0, Duration(site.Mode));
                    groups[groups.IndexOf(home)] = home with { Personnel = home.Personnel - count };
                    groups.Add(home with
                    {
                        Id = $"{home.Id}/lift/{c.Id}/{site.Mode}/{date:yyyyMMdd}",
                        DetachmentOf = home.Id,
                        Personnel = count,
                        HomeRegionId = home.Home,
                        Mission = new(c.Id, home.Home, !c.Initiators.Contains(id), lift)
                    });
                    free -= count;
                    changed = true;
                }
        }
        if (!changed) return force;
        var travel = force.Travel ?? new(new(), new());
        return force with
        {
            Composition = ArmyFormations.Apply(composition, groups, date),
            Travel = travel with { Accrued = travel.Accrued.Add(new(Transport: spent, Repatriation: repatriation)) }
        };

        static int Duration(string mode) => mode == "airport" ? 3 : 12;
    }

    public ImmutableArray<DisputeState> Contact(ImmutableArray<DisputeState> disputes,
        Dictionary<string, DefenseState> forces, DateOnly date, HashSet<string> active,
        ImmutableArray<WorldEvent>.Builder events)
    {
        if (!disputes.Any(d => d.Campaign != null && (d.PeaceOn == null || d.PeaceOn == date))) return disputes;
        var result = disputes.ToBuilder();
        var occupied = new HashSet<string>(active);
        foreach (var group in disputes.Index().Where(x => x.Item.Campaign != null &&
            (x.Item.PeaceOn == null || x.Item.PeaceOn == date)).GroupBy(x => x.Item.Campaign!.Id))
        {
            var c = group.First().Item.Campaign!;
            var available = new Dictionary<string, bool>();
            foreach (var id in c.Initiators.Concat(c.Allies).Append(c.Defender))
            {
                if (forces.GetValueOrDefault(id) is not { Composition: { } roster } force ||
                    force.Governance?.CanContinue == false) continue;
                var present = ArmyFormations.For(roster).Where(g => g.Mission?.BattleId == c.Id &&
                    g.Mission.Lift is { Arrived: true } && DeploymentLogistics.EffectivePersonnel(g, force) >= 1).ToArray();
                if (present.Length > 0) available[id] = present.Any(g => g.Mission!.Lift!.Mode == "port");
            }
            var defending = c.Allies.Append(c.Defender).Where(available.ContainsKey).Where(id => !occupied.Contains(id)).ToArray();
            var candidates = group.Where(x => x.Item.PeaceOn == null).Select(x => (x.Index,
                Present: x.Item.Members().Where(p => p.Ally == x.Item.Initiator).Select(p => p.CountryId)
                    .Prepend(x.Item.Initiator!).Where(id => available.ContainsKey(id) && !occupied.Contains(id)).ToArray()))
                .Where(x => x.Present.Length > 0).ToArray();
            // Presence does not imply simultaneous participation by every government.
            if (available.Count > 4)
            {
                bool Participates(string id) => RandomEventCalendar.Sample(scenario.EventSeed, date,
                    "campaign-participation", c.Id + "/" + id) < .55;
                defending = defending.Where(id => id == c.Defender || Participates(id)).ToArray();
                candidates = candidates.Select(x => (x.Index, Present: x.Present.Where(id =>
                    id == disputes[x.Index].Initiator || Participates(id)).ToArray())).Where(x => x.Present.Length > 0).ToArray();
            }
            var roll = RandomEventCalendar.Sample(scenario.EventSeed, date, "overseas-contact", c.Id);
            var selected = candidates.Length > 0 && defending.Length > 0 && roll < .16
                ? candidates[(int)(roll / .16 * candidates.Length)] : (Index: -1, Present: Array.Empty<string>());
            foreach (var (index, d) in group)
            {
                var old = d.Campaign!;
                ImmutableArray<string> engaged = index == selected.Index ? [.. selected.Present, .. defending] : [];
                var sea = index == selected.Index && selected.Present.Any(id => available[id]) && defending.Any(id => available[id]);
                if (sea && old.MaritimeDays == 0)
                    events.Add(new($"{date:yyyyMMdd}/offshore/{d.ActiveWarId ?? d.Id}", "offshore_contact", date,
                        d.Initiator!, null, "First offshore conflict encounter", "Both sides have completed sea transport.",
                        null, PartnerCountryId: c.Defender));
                active.UnionWith(engaged);
                occupied.UnionWith(engaged);
                result[index] = d with
                {
                    Campaign = old with
                    {
                        Engaged = engaged,
                        MaritimeDays = old.MaritimeDays + (sea ? 1 : 0)
                    },
                    AllQuietSince = engaged.IsEmpty ? d.AllQuietSince : null
                };
            }
        }
        return result.ToImmutable();
    }
}
