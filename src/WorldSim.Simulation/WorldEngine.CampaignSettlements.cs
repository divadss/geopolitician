using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Run after military adjudication, before the next office review. A truce,
    // a failed intervention or a replacement war on the same pair grants no rights.
    internal WorldState ApplyCampaignSettlements(WorldState previous, WorldState world)
    {
        if (world.Security == null) return world;
        foreach (var war in world.Security.Disputes)
        {
            if (war.PeaceOn != world.Date || war.Initiator is not { } actor ||
                war.Decision == SecuritySimulation.ExpiredMandate || war.DomesticOpposition != null ||
                CampaignAims.Active(war) is not { Targets: { } targets } goal ||
                previous.Security?.Disputes.Any(d => d.Id == war.Id && d.PeaceOn == null &&
                    d.WarSince == war.WarSince && d.ActiveWarId == war.ActiveWarId) != true) continue;
            var enemy = war.SideA == actor ? war.SideB : war.SideA;
            var episode = war.ActiveWarId ?? war.Id;
            var security = world.Security!;
            var signed = CampaignAims.Defeated(war, enemy);
            if (goal.Goal == CampaignAims.Liberate && (signed || war.Chronicle?.Strategy?.Accepted == true &&
                WarStrategyCalendar.Mandate(war.Chronicle.Strategy, enemy)?.Position == "Unable to continue"))
            {
                var occupied = security.Occupations ?? [];
                foreach (var area in occupied)
                {
                    if (area.Controller != enemy || !targets.Contains(area.RegionId) || area.CessionOn != null ||
                        security.ContestedControl?.Any(r => r.RegionId == area.RegionId) == true) continue;
                    occupied = occupied.Remove(area);
                    world = world with
                    {
                        Events = world.Events.Add(new($"{episode}/release/{area.RegionId}", "region_liberated",
                            world.Date, area.Sovereign, area.RegionId, "Regional control restored", goal.Goal, episode,
                            PartnerCountryId: actor))
                    };
                }
                world = world with { Security = security with { Occupations = occupied } };
            }
            if (!signed) continue;
            if (goal.Goal == CampaignAims.Partition)
            {
                if (CampaignAims.Evaluate(war, previous.Security!, goal).Progress == 100)
                    world = For(world).PartitionDefeated(world, enemy, actor, targets, episode);
                continue;
            }
            if (!CampaignAims.Political(goal.Goal)) continue;
            var host = world.Countries.First(c => c.Id == enemy);
            var definition = _scenario.Countries[_countryIndex[enemy]];
            var change = goal.Goal != CampaignAims.Protectorate;
            var next = change && host.Politics != null ? TransferGovernment(host, definition, world.Date,
                goal.Goal == CampaignAims.Overthrow ? CivilTransition.Interim : goal.Goal) : host;
            var aligned = goal.Goal != CampaignAims.Overthrow;
            next = next with
            {
                Settlement = aligned ? new(actor, goal.Goal, world.Date, episode, next.GovernmentTerm) : null,
                DeploymentMandate = change ? null : host.DeploymentMandate,
                GovernmentSupport = Math.Max(0, next.GovernmentSupport - (goal.Goal == CampaignAims.Puppet ? 24 : 12))
            };
            if (aligned)
            {
                var key = BilateralDiplomacy.Key(actor, enemy);
                var score = new BilateralScore(45, 45);
                var relations = security.DiplomaticRelations ?? ImmutableDictionary<string, BilateralScore>.Empty;
                var pacts = security.DefensePacts;
                if (goal.Goal is CampaignAims.Protectorate or CampaignAims.Puppet)
                {
                    var pact = new DefensePact("settlement-" + episode, goal.Goal, world.Date, false,
                        [actor, enemy], 85, [])
                    { Providers = [actor], Recipients = [enemy] };
                    pacts = (pacts ?? []).Add(pact);
                }
                security = security with
                {
                    DiplomaticRelations = relations.SetItem(key, score),
                    DefensePacts = pacts,
                    Disputes = [.. security.Disputes.Select(d => d.Id == war.Id ? d with { AttitudeA = 45, AttitudeB = 45 } : d)]
                };
            }
            world = world with
            {
                Countries = world.Countries.Replace(host, next),
                Security = security,
                Events = world.Events.Add(new(episode + "/government", "political_settlement", world.Date,
                    enemy, null, goal.Goal, "Postwar settlement", episode, PartnerCountryId: actor))
            };
            if (change && world.PlayerStates?.Find(enemy) is { Office: { } office } player)
                world = ReplaceState(world, CloseVacancies(player with
                {
                    Retired = true,
                    Seats = null,
                    Office = office with { Leader = office.Leader with { Cause = "surrender" } }
                }, world.Date));
        }

        // Political alignment ends with the cabinet. A dependency also lapses
        // when the protecting state disappears or abandons its defence pact.
        if (world.Date.Day == 1)
            foreach (var c in world.Countries)
                if (c.Settlement is { } status && (world.Constitution?.Order?.Status(status.Sponsor)?.Lost == true ||
                    (status.Kind == CampaignAims.Friendly ? status.Term != c.GovernmentTerm :
                        world.Security!.DefensePacts?.Any(p => p.Id == "settlement-" + status.Episode &&
                            p.DissolvedOn == null && p.Party(c.Id) && p.Party(status.Sponsor)) != true)))
                    world = world with { Countries = world.Countries.Replace(c, c with { Settlement = null }) };
        return world;
    }

    private WorldState PartitionDefeated(WorldState world, string enemy, string actor, ImmutableArray<string> regions, string episode)
    {
        var security = world.Security!;
        var country = _scenario.Countries[_countryIndex[enemy]];
        var constitution = world.Constitution ?? new ConstitutionalState([], [], []);
        if (regions.IsEmpty || regions.Length >= country.Regions.Length ||
            regions.Any(id => !country.Regions.Any(r => r.Id == id) ||
                security.Administration?.Any(a => a.RegionId == id) == true ||
                security.Occupations?.Any(o => o.RegionId == id) == true ||
                security.ContestedControl?.Any(r => r.RegionId == id) == true)) return world;
        var id = "REG-" + regions[0];
        if (_countryIndex.ContainsKey(id) || constitution.Order?.Status(id) != null ||
            world.PlayerStates?.Reserved(id) == true) return world;
        var name = _regions[_regionIndex[regions[0]]].Name;
        var state = Settlement(world, new(id, name, "sim-regional", enemy, regions, world.Date));
        var result = Separate(world, state);
        var order = constitution.Order ?? TerritorialOrder.Empty;
        var status = new PoliticalStatus(id, name, state.Flag, "Partial recognition", world.Date, enemy, actor,
            [actor], Predecessor: enemy);
        return result with
        {
            Constitution = constitution with
            {
                States = constitution.States.Add(state),
                Order = order with { Governments = order.Governments.Add(status) }
            },
            Events = result.Events.Add(new(episode + "/partition", "partition", world.Date, enemy, regions[0],
                CampaignAims.Partition, name, episode, PartnerCountryId: id))
        };
    }
}
