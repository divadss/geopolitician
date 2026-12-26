using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class OverseasCalendar
{
    // A declaration can select a generic front before the government adopts
    // its objective. Reconcile only an uncommitted opening order. Route finding,
    // embarkation and first contact still have to succeed independently.
    internal DisputeState OpeningOrder(DisputeState war, SecurityState security, DateOnly date)
    {
        if (war is not
            {
                WarSince: { } since, PeaceOn: null, Initiator: { } actor, DomesticOpposition: null,
                Campaign: null, Surrender: null
            } || date.DayNumber - since.DayNumber is < 0 or > 1 ||
            WarStrategyCalendar.Paused(war) || IsMaritime(war) || DeploymentAuthorization.Restricted(war, actor) ||
            WarStrategyCalendar.Target(war, actor) is not { } target ||
            war.Battles.Length > 1 || war.Battles.Any(b => b.RegionId == target || b.LocalParties != null ||
                b.ActiveDays > 0 || b.Score != 0 || b.Line != null || b.CeasefireUntil != null || b.ClosedOn != null ||
                b.OpenedOn < since || b.Dynamic)) return war;

        var defender = actor == war.SideA ? war.SideB : war.SideA;
        var controllers = ArmyFormations.Controllers(security);
        string? Holder(string r) => controllers.GetValueOrDefault(r) ?? _owners.GetValueOrDefault(r);
        if (Holder(target) != defender || security.BufferRegions?.Contains(target) == true ||
            security.ContestedControl?.Any(r => r.RegionId == target) == true ||
            security.Defense.FirstOrDefault(f => f.CountryId == actor) is not { Composition: { } army } force ||
            force.Governance?.CanContinue == false || force.Governance?.CanAuthorize == false ||
            !ArmyFormations.For(army).Any(g => g.Branch == MilitaryBranch.Land && g.Personnel > 0) ||
            war.Battles.Length > 0 && security.Defense.Any(f => f.Composition?.Formations?.Any(g =>
                g.Mission?.BattleId == war.Battles[0].Id) == true)) return war;

        var land = _links[target].Any(r => Holder(r) == actor);
        var transit = security.Stations?.Agreements.Any(a => a.Guest == actor && a.Host != defender &&
            a.Allows(MilitaryBranch.Land, date) && Holder(a.Region) == a.Host && _links[target].Contains(a.Region) &&
            !security.Disputes.Any(w => w.Opposes(a.Host, actor))) == true;
        var sea = _coast.Contains(target) && Fleet(force) > 0 &&
            _ports[actor].Any(t => t.Mode == "port" && !t.Caspian && Holder(t.RegionId) == actor);
        if (!land && !transit && !sea) return war;
        var id = $"{war.ActiveWarId ?? war.Id}-{target}";
        return war with
        {
            Battles = [new BattleState(id, target, defender, date, 0, 0, 0, 0, [0], Dynamic: true)],
            AllQuietSince = null
        };
    }

    // One named expedition commits at most 22% of a major fleet in the
    // loss model. Small fleets need to concentrate on a single screen.
    internal static int Patrols(double fleet) => fleet <= 0 ? 0 : Math.Clamp((int)(fleet / 2), 1, 4);

    internal static double ExpeditionReserve(ArmyFormation group, double share) =>
        MilitaryAccounting.Reservist(group) ? share * .5 : share;
}
