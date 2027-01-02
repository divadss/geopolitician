using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    // An adjacent port is a military objective, never a free change of control.
    // Only the actual occupier can send an equipped column from a secure beach.
    internal DisputeState PortAdvance(DisputeState war, SecurityState state, DateOnly date,
        ImmutableArray<WorldEvent>.Builder events, HashSet<string> busy)
    {
        if (war.PeaceOn != null || war.WarSince == null || war.Initiator is not { } actor ||
            war.Campaign is not { Site: { PortObjective: { } port } site } c ||
            war.Surrender != null || WarStrategyCalendar.Paused(war) ||
            war.Chronicle is { } history && ConflictEvolution.Approved(history)) return war;
        if (c.PortBattle != null)
        {
            if (war.Battles.Any(b => b.Id == c.PortBattle && b.ClosedOn == null)) return war;
            return war with { Campaign = c with { PortBattle = null, Site = site with { PortObjective = null } } };
        }
        if (DeploymentAuthorization.DefenceOnly(war, actor) || DeploymentAuthorization.Restricted(war, actor) || c.LandingBattle == null || busy.Contains(port) || !_links[site.Region].Contains(port) ||
            !Harbour(port) || WarStrategyCalendar.Secured(war) || c.SeaBalance <= -.5 ||
            (state.BufferRegions ?? []).Any(r => r == site.Region || r == port) ||
            (state.ContestedControl ?? []).Any(r => r.RegionId == site.Region || r.RegionId == port) ||
            war.Battles.Any(b => b.RegionId == port) || CeasefireNegotiations.Between(war, actor, c.Defender) ||
            !war.Battles.Any(b => b.Id == c.LandingBattle && b.RegionId == site.Region && b.ClosedOn != null) ||
            !(state.Occupations ?? []).Any(o => o.BattleId == c.LandingBattle && o.Controller == actor &&
                o.RegionId == site.Region && o.WithdrawalOn == null && o.CessionOn == null && !o.Disrupted) ||
            ArmyFormations.Controllers(state).GetValueOrDefault(port, _owners[port]) != c.Defender ||
            state.Defense.FirstOrDefault(f => f.CountryId == actor) is not { Composition: { } army } force ||
            force.Governance?.CanAuthorize == false || force.Governance?.CanContinue == false ||
            !CampaignPolicy.Allowed(war, actor, port, date, force) || !DeploymentLogistics.CanDeploy(force, port, date) || Fleet(force, date) <= 0 ||
            ArmyFormations.For(army).Where(g => g.Mission?.Lift is { Equipped: true, Mode: "port" } l &&
                l.LandingBattle == c.LandingBattle && g.Mission.RegionId == site.Region).Sum(g => g.Personnel) < 500)
            return war;

        var key = c.LandingBattle + "/port/" + port;
        busy.Add(port);
        var battle = new BattleState(key, port, c.Defender, date, 0, 0, 0, 0, [0],
            PreviousBattleId: c.LandingBattle, Dynamic: true);
        events.Add(new(key + "/opening", "expedition_contact", date, actor, port,
            "Advance from the beachhead", "A supporting port is the next objective.", null, PartnerCountryId: c.Defender));
        return war with { Battles = war.Battles.Add(battle), Campaign = c with { PortBattle = key }, AllQuietSince = null };
    }

    private bool MarchToPort(ImmutableArray<ArmyFormation>.Builder groups, OverseasCampaign campaign,
        FormationFront front, DefenseState force, MovementDay day)
    {
        if (campaign.Site is not { PortObjective: { } port } site || front.RegionId != port ||
            day.Controllers.GetValueOrDefault(site.Region) != force.CountryId ||
            day.Severed(force.CountryId).Contains(site.Region) || day.Blocked(site.Region) ||
            day.Contested.Contains(site.Region) || day.Blocked(port) || _routes == null ||
            !DeploymentLogistics.CanDeploy(force, port, day.Date)) return false;
        var sent = groups.Where(g => g.Mission?.Lift is { Returning: false } l &&
            l.LandingBattle == front.BattleId).Sum(g => g.Personnel);
        var request = (int)(front.Commitment * (force.ActivePersonnel ?? 0)) - sent;
        var units = groups.Where(g => g.Mission is { Lift: { Equipped: true, Mode: "port" } l } m &&
            m.BattleId == campaign.Id && m.RegionId == site.Region && l.LandingBattle == campaign.LandingBattle).ToArray();
        if (units.Length == 0 || request <= 0) return false;
        var group = units.MaxBy(g => g.Personnel)!;
        var count = Math.Min(request, Math.Min(group.Personnel - 1, (units.Sum(g => g.Personnel) - sent) / 2));
        if (day.Marches != null) count = Math.Min(count, (int)(day.Marches.Capacity(site.Region) / 2));
        if (count < 1 || _routes.Leg(group, site.Region, port, day.Date) is not { } leg || leg.Mode == "Sea") return false;
        var days = Math.Max(1, (int)Math.Ceiling(leg.Days / Math.Max(.15, day.SupplyCapacity(site.Region))));
        var mission = group.Mission!;
        var lift = mission.Lift!;
        var cargo = (int)((long)lift.Cargo * count / group.Personnel);
        var establishment = CampaignModel.Establishment(group, count);
        groups[groups.IndexOf(group)] = group with
        {
            Personnel = group.Personnel - count,
            Establishment = group.Establishment - establishment,
            Mission = mission with { Lift = lift with { Cargo = lift.Cargo - cargo, Loaded = lift.Loaded - count - cargo } }
        };
        groups.Add(group with
        {
            Id = group.Id + "/port/" + day.Date.DayNumber,
            Establishment = establishment,
            Personnel = count,
            Mission = mission with
            {
                RegionId = port,
                Lift = lift with
                {
                    Cargo = cargo,
                    Loaded = count + cargo,
                    Remaining = days,
                    VoyageDays = lift.VoyageDays + days,
                    Unloaded = 0,
                    LandingBattle = front.BattleId,
                    Onward = [.. Enumerable.Repeat(site.Region, days)]
                }
            }
        });
        return true;
    }
}
