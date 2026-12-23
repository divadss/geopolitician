using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class AirCampaignCalendar
{
    internal static bool Maritime(StrikeTarget target) =>
        target is StrikeTarget.Fleet or StrikeTarget.Transport or StrikeTarget.Convoy;

    private readonly Dictionary<string, string> _terminals =
        (scenario.CivilTransport?.Terminals ?? []).ToDictionary(t => t.Id, t => t.RegionId);

    internal double DistanceTo(string site, AirContact task) => task.Position is { } position ?
        _routes.Distance(site, position) : _routes.Distance(site, task.Region);

    private SeaPosition? Position(string origin, string? receiving, string destination, int remaining, int days)
    {
        if (!_terminals.TryGetValue(origin, out var from)) return null;
        var to = receiving == null ? destination : _terminals.GetValueOrDefault(receiving);
        if (to == null || !_owners.ContainsKey(to)) return null;
        // The middle of today's sailing leg. Ships waiting to unload are at the shore.
        return new(from, to, remaining <= 0 ? 1 : Math.Clamp(1 - (remaining - .5) / Math.Max(1, days), 0, 1));
    }

    internal IEnumerable<AirContact> Observe(DisputeState war, DefenseState enemy, DateOnly date)
    {
        var campaign = war.Campaign?.ForMember(enemy.CountryId);
        var coast = campaign?.Site?.Region ?? campaign?.Theatre?.Coast ?? campaign?.Destination;
        string? Shore(string key) => key == campaign?.Id ? coast :
            war.Campaign?.Commands?.FirstOrDefault(o => o.Dispatch == key && o.Country == enemy.CountryId)?.Theatre.Coast;
        var fronts = war.Battles.Where(b => b.ClosedOn == null && b.CeasefireUntil == null).ToArray();
        var active = fronts.Select(b => b.Id).ToHashSet();
        var regions = fronts.Select(b => b.RegionId).ToHashSet();
        if (coast != null) regions.Add(coast);
        var id = enemy.CountryId;
        AirContact At(StrikeTarget target, string region, string? formation = null) =>
            new(war.Id, id, target, region, formation, date, 1, "");
        var roster = ArmyFormations.For(enemy.Composition!);
        var offshore = false;
        foreach (var g in roster)
        {
            if (g.Personnel <= 0 || g.Branch != MilitaryBranch.Land) continue;
            var mission = g.Mission;
            var assigned = mission != null && (war.Campaign?.Owns(mission.BattleId) == true ||
                active.Contains(mission.BattleId) || mission.Lift?.LandingBattle is { } battle && active.Contains(battle));
            if (mission?.Lift is { } lift)
            {
                if (!assigned || lift.Returning) continue;
                if (lift.Arrived && lift.LandingBattle != null)
                    yield return At(lift.Landing != null ? StrikeTarget.Landing : StrikeTarget.FieldArmy, mission.RegionId, g.Id);
                else if (lift.Mode == "port" && lift.Approach == null &&
                    lift.Loaded >= g.Personnel + (lift.Freight == null ? lift.Cargo : 0) &&
                    (lift.Onward == null || lift.Remaining > lift.Onward.Value.Length))
                {
                    var road = lift.Onward?.Length ?? 0;
                    var destination = Shore(mission.BattleId) ?? mission.RegionId;
                    var position = Position(lift.Terminal, lift.ReceivingTerminal, destination,
                        lift.Remaining - road, lift.VoyageDays - road);
                    if (position == null) continue;
                    offshore |= position.To == coast && position.Progress == 1;
                    yield return At(StrikeTarget.Transport, position.To, g.Id) with { Position = position };
                }
                else if (lift.Loaded == 0 && lift.Approach == null)
                    yield return At(StrikeTarget.Assembly, g.RegionId, g.Id);
                continue;
            }
            if (!assigned && !regions.Contains(g.RegionId) &&
                !(FormationDeployments.Staged(g) && mission?.BattleId == "staging/" + (id == war.SideA ? war.SideB : war.SideA))) continue;
            yield return At(g.Movement != null ? StrikeTarget.Column :
                regions.Contains(g.RegionId) ? StrikeTarget.FieldArmy : StrikeTarget.Assembly, g.RegionId, g.Id);
            if (g.Movement?.Mode is "Rail" or "Road" or "River") yield return At(StrikeTarget.TransportLink, g.RegionId);
        }

        if (coast != null && campaign != null && (campaign.Initiators.Contains(id) || id == campaign.Defender ||
            campaign.Engaged.Contains(id)))
        {
            if (OverseasCalendar.Fleet(enemy) > 0 && (offshore || roster.Any(g =>
                g.Branch == MilitaryBranch.Navy && g.Movement == null && g.Personnel > 0 &&
                _routes.Distance(g.RegionId, coast) <= 350))) yield return At(StrikeTarget.Fleet, coast);
            if (campaign.Site is { Pier: true } && campaign.Initiators.Contains(id)) yield return At(StrikeTarget.Pier, coast);
        }
        foreach (var area in enemy.DeploymentSupply?.Regions ?? [])
        {
            if (area.Warehouse is not { } depot) continue;
            var relevant = regions.Contains(area.RegionId);
            if (relevant && depot.Stock.Tons > 0) yield return At(StrikeTarget.Depot, area.RegionId);
            // Offshore reserves keep their administrative warehouse at home.
            // Limit contacts to the largest shipment per route and third of a
            // voyage so long crossings do not crowd all other intelligence out.
            var loads = depot.OnRoute.Where(p => p.Afloat(date) && (p.Leg?.OffshoreCampaign is { } operation ?
                Shore(operation) != null : relevant || p.Shore != null && regions.Contains(p.Shore)));
            foreach (var load in loads.GroupBy(p => (p.Leg?.Terminal, p.Leg?.ReceivingTerminal, p.Leg?.OffshoreCampaign,
                Stage: p.Leg is { } l ? 3 * (date.DayNumber - l.Departure.DayNumber) / l.SailingDays : 0))
                .Select(g => g.MaxBy(p => p.Cargo.Tons)!))
            {
                if (load.Leg is not { } leg) { yield return At(StrikeTarget.Convoy, area.RegionId); continue; }
                var left = leg.SailingDays - (date.DayNumber - leg.Departure.DayNumber);
                var destination = leg.OffshoreCampaign is { } dispatch ? Shore(dispatch)! : load.Shore ?? area.RegionId;
                var position = Position(leg.Terminal, leg.ReceivingTerminal, destination, left, leg.SailingDays);
                if (position != null) yield return At(StrikeTarget.Convoy, position.To) with
                { Position = position, Shipment = leg, Warehouse = area.RegionId };
            }
        }
        foreach (var baseGroup in roster.Where(g => g.Movement == null && g.Personnel > 0 &&
            g.Branch is MilitaryBranch.Air or MilitaryBranch.Navy).DistinctBy(g => (g.RegionId, g.Branch)))
        {
            if (!_owners.ContainsKey(baseGroup.RegionId) || _owners[baseGroup.RegionId] != id ||
                !_routes.CanStation(baseGroup.Branch, baseGroup.RegionId)) continue;
            yield return At(baseGroup.Branch == MilitaryBranch.Air ? StrikeTarget.Airfield : StrikeTarget.Port, baseGroup.RegionId);
        }
    }

    private static string ContactKey(AirContact item) => item.Shipment is { } leg ?
        FormattableString.Invariant($"{item.Warehouse}/{leg.Terminal}/{leg.ReceivingTerminal}/{leg.Departure.DayNumber}/{leg.SailingDays}{leg.OffshoreCampaign}") :
        item.Formation ?? item.Region;

    private static (string War, string Enemy, StrikeTarget Target, string Key) Identity(AirContact item) =>
        (item.War, item.Enemy, item.Target, ContactKey(item));

    private double Draw(DateOnly date, string id, string purpose) =>
        RandomEventCalendar.Sample(scenario.EventSeed, date, id, purpose);

    private List<AirContact> Detect(DisputeState war, Wing wing, IEnumerable<AirContact> available,
        IReadOnlyDictionary<string, Wing> wings, DateOnly date)
    {
        var contacts = new List<AirContact>();
        string? last = null;
        bool hostile = false;
        double confidence = 0;
        foreach (var item in available)
        {
            if (last != item.Enemy)
            {
                last = item.Enemy;
                hostile = war.Opposes(wing.Id, last);
                if (hostile) confidence = FieldOperations.Confidence(wing.Intelligence, last, date) / 100d;
            }
            if (!hostile) continue;
            var opposing = wings[item.Enemy];
            var known = item.Target is StrikeTarget.Airfield or StrikeTarget.Port or StrikeTarget.Pier;
            var concealed = item.Formation != null && opposing.Groups.GetValueOrDefault(item.Formation)?.DispersedUntil >= date;
            var reliability = Math.Clamp(.22 + .58 * confidence + .28 * wing.Tech.Recon +
                .11 * wing.Support.Satellites + (wing.Warning > 0 ? .06 : 0) +
                (Maritime(item.Target) ? .1 * Math.Min(1, wing.Fleet.PatrolAircraft / 6) : 0) +
                (known ? .34 : 0) - (concealed ? .25 : 0) - .18 * opposing.Tech.Electronic, .06, .96);
            var key = $"{war.Id}/{wing.Id}/{item.Enemy}/{item.Target}/{ContactKey(item)}";
            if (Draw(date, key, "contact") > reliability) continue;
            contacts.Add(item with
            {
                Source = wing.Id,
                Quality = reliability,
                FalseReport = Draw(date, key, "misidentification") < .22 * (1 - reliability)
            });
        }
        return contacts;
    }

    private static double Priority(AirContact item, DisputeState war, string country)
    {
        var goal = war.Chronicle?.Strategy?.Members.FirstOrDefault(m => m.Country == country)?.Primary;
        var close = item.Region == goal?.Region || item.Region == war.Campaign?.Site?.Region;
        var strategic = goal?.Goal switch
        {
            "Maritime dominance" => Maritime(item.Target),
            "Defend territory" => item.Target is StrikeTarget.Transport or StrikeTarget.Landing or StrikeTarget.Column,
            "Territorial control" => item.Target is StrikeTarget.FieldArmy or StrikeTarget.Depot or StrikeTarget.TransportLink,
            "Weaken opponent" => item.Target is StrikeTarget.Airfield or StrikeTarget.Port or StrikeTarget.Assembly,
            _ => false
        };
        return (close ? .22 : 0) + (strategic ? .42 : 0);
    }
}
