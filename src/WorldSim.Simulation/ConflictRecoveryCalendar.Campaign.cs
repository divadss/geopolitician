using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    internal static double GuerrillaRisk(double resistance, bool disruption, double readiness, int days) =>
        Math.Clamp((resistance - .15) / .85, 0, 1) * Math.Clamp(days / 90d, 0, 1) *
        (disruption ? .006 : .0012) * (1.3 - .006 * readiness);

    // One surrender decision when an encirclement reaches two weeks. The
    // exposed headcount is divided among partners before reporting prisoners.
    internal static int Surrendered(FieldFront line, BattleParticipation member)
    {
        var force = line.Side(member.Side);
        if (line.Unopposed || line.LimitedTheatre || force.Engaged == 0 || force.Committed == 0 ||
            member.DeployedPersonnel is not > 0) return 0;
        var trapped = force.CutOffDays == 14 && force.Ammunition <= .35 && force.Delivery <= .2
            ? force.Engaged : force.CutOffDays >= 14 ? 0 :
            line.Sectors.Sum(s => member.Side == ConflictSide.A ?
                s.PocketA == 14 ? s.EngagedA : 0 : s.PocketB == 14 ? s.EngagedB : 0);
        if (force.Mutiny && force.CutOffDays >= 7) trapped = Math.Max(trapped, force.Engaged);
        var share = Math.Min(1, member.DeployedPersonnel.Value / (double)force.Committed);
        var collapse = Math.Clamp(.25 + .45 * force.Stress + .20 * (1 - force.Ammunition) -
            .15 * force.Experience, .1, .9);
        return (int)Math.Floor(Math.Min(force.Engaged, trapped) * share * collapse);
    }

    // Civilian care in the home region determines hospital capacity. Forward
    // first aid and evacuation determine how much of that capacity is reachable.
    internal static double CareAccess(FieldForce side, double coverage)
    {
        var corridor = side.Routes > 0 ? 1 : Math.Clamp(side.Delivery, 0, 1);
        var transfer = corridor * (1 - .45 * Math.Clamp(side.Distance / 1600, 0, 1)) /
            (1 + Math.Min(14, side.Isolation) / 7d);
        return Math.Clamp(.55 * side.Aid + .25 * coverage + .20 * transfer, 0, 1);
    }

    internal static double LateMortality(double strain, double care) =>
        .005 + .016 * (1 - care) + (.05 + .04 * (1 - care)) * strain;

    internal static double MedicalStrain(int patients, int personnel, double aid, double supply)
    {
        var beds = Math.Max(5, personnel * .015 * Math.Clamp(aid * supply, .1, 1));
        return Math.Clamp((patients - beds) / beds, 0, 1);
    }

    private static SecurityState RecordLateDeaths(SecurityState state, ServiceRecoveryCohort cohort)
    {
        var n = cohort.Personnel;
        var residents = state.ServiceDeathsByResidence ?? ImmutableDictionary<string, long>.Empty;
        ConflictHistory? Reclassify(ConflictHistory? history)
        {
            if (history?.Strategy is not { } council) return history;
            return history with
            {
                ServiceDeaths = history.ServiceDeaths + n,
                Injured = history.Injured - n,
                FrontMonths = FrontReports.Reclassify(history.FrontMonths, cohort),
                Strategy = council with
                {
                    Members = [.. council.Members.Select(m => m.Country != cohort.CountryId ? m : m with
                {
                    Killed = m.Killed + n, Wounded = m.Wounded - n, DiedOfWounds = m.DiedOfWounds + n,
                    TransportDeaths = m.TransportDeaths + (cohort.Origin == "transport" ? n : 0),
                    BaseDeaths = m.BaseDeaths + (cohort.Origin == "base" ? n : 0),
                    OccupationDeaths = m.OccupationDeaths + (cohort.Origin == "occupation" ? n : 0),
                    MarchDeaths = m.MarchDeaths + (cohort.Origin == "march" ? n : 0),
                    NonCombatDeaths = m.NonCombatDeaths + (cohort.Origin == "attrition" ? n : 0),
                    NavyDeaths = m.NavyDeaths + (cohort.Branch == MilitaryBranch.Navy ? n : 0),
                    AirDeaths = m.AirDeaths + (cohort.Branch == MilitaryBranch.Air ? n : 0)
                })]
                }
            };
        }
        var wars = state.Disputes.ToBuilder();
        foreach (var (index, war) in state.Disputes.Index())
        {
            if ((war.ActiveWarId ?? war.Id) == cohort.WarId)
                wars[index] = war with { Chronicle = Reclassify(war.Chronicle) };
            else if (war.EarlierWars?.Any(e => e.Id == cohort.WarId) == true)
                wars[index] = war with
                {
                    EarlierWars = [.. war.EarlierWars.Value.Select(e => e.Id != cohort.WarId ?
                    e : e with { Chronicle = Reclassify(e.Chronicle) })]
                };
        }
        return state with
        {
            Disputes = wars.ToImmutable(),
            ServiceDeathsByResidence = residents.SetItem(cohort.ResidentRegionId,
            residents.GetValueOrDefault(cohort.ResidentRegionId) + n)
        };
    }

    private SecurityState BaseAndFieldLosses(SecurityState state, DateOnly date, List<CrewClaim> claims)
    {
        var defense = state.Defense.ToBuilder();
        var changed = false;
        Dictionary<string, string>? controllers = null;
        foreach (var raid in StrategicIncidentCalendar.NewestFirst(state.StrategicHistory ?? []))
        {
            var incident = raid.Incident;
            if (incident.On < date) break;
            if (raid.Mission != null || incident.On != date || incident.Kind != StrategicIncidentKind.Bombardment ||
                !_home.TryGetValue(incident.RegionId, out var home)) continue;
            var hits = raid.AirRaid?.Reached ?? raid.MissileFlight?.Reached ?? 0;
            if (hits == 0) continue;
            controllers ??= ArmyFormations.Controllers(state);
            var target = controllers.GetValueOrDefault(incident.RegionId, scenario.Countries[home].Id);
            var original = state.Defense.FirstOrDefault(f => f.CountryId == target);
            if (original == null || !state.Disputes.Any(w => w.Id == incident.DisputeId &&
                w.Opposes(incident.CountryId, target))) continue;
            var idx = state.Defense.IndexOf(original);
            var force = defense[idx];
            if (force.Composition == null) continue;
            var local = ArmyFormations.For(force.Composition).Where(g => g.RegionId == incident.RegionId &&
                g.Movement == null && g.Mission?.Lift == null && g.Personnel > 0 &&
                g.Branch is MilitaryBranch.Air or MilitaryBranch.Land or MilitaryBranch.Navy).ToArray();
            if (local.Length == 0) continue;
            double Draw(string key) => RandomEventCalendar.Sample(scenario.EventSeed, date, incident.Id, key);
            var total = local.Sum(g => g.Personnel);
            var exposed = (int)Math.Min(total, Math.Floor(Math.Sqrt(total) * Math.Sqrt(hits) *
                (.025 + .08 * Draw("exposure")) * (1.35 - force.Readiness / 140) + Draw("impact")));
            foreach (var branch in local.GroupBy(g => g.Branch))
            {
                var count = (int)Math.Floor(exposed * (double)branch.Sum(g => g.Personnel) / total + Draw(branch.Key.ToString()));
                if (count > 0) claims.Add(new(incident.DisputeId, target, branch.Key, count, .22, incident.RegionId, Cause: "base"));
            }
            force = StrikeOperations.Hit(force, incident.RegionId, date, hits);
            if (local.Any(g => g.Branch == MilitaryBranch.Air))
            {
                var planes = EquipmentRoster.ForRegion(EquipmentRoster.DetailedAt(definition, target, date, force),
                    force.Composition!, incident.RegionId, EquipmentCategory.Aircraft).Concat(EquipmentRoster.PurchasesAt(force, date, incident.RegionId))
                    .Where(e => e.Category == EquipmentCategory.Aircraft)
                    .SelectMany(e => (e.Groups ?? []).Where(g => g.Type is EquipmentType.Fighters or EquipmentType.Bombers)
                        .Select(g => (e.Model, e.Purchased, g.Type, g.TechPower, Count: g.ReadyCount ?? g.Count)))
                    .OrderByDescending(x => x.Count).FirstOrDefault();
                var destroyed = Math.Min(planes.Count, (int)Math.Floor(hits * .16 * (1 - force.Readiness / 180) + Draw("parked")));
                if (destroyed > 0)
                {
                    force = force with
                    {
                        AircraftLosses = (force.AircraftLosses ?? []).Add(new(date, incident.RegionId,
                        planes.Type, planes.TechPower, planes.Model, planes.Purchased, destroyed))
                    };
                    claims.Add(new(incident.DisputeId, target, MilitaryBranch.Air, 0, 0, Aircraft: destroyed));
                }
            }
            defense[idx] = force;
            changed = true;
        }

        // Weekly illness and accident risk only for personnel still assigned. No
        // assumption that a unit at its peacetime station is exposed to a campaign.
        if (date.DayNumber % 7 == 0)
        {
            var missions = state.Disputes.Where(w => WarEffort.Pressure(w) > 0)
                .SelectMany(w => w.Battles.Where(b => b.ClosedOn == null && b.CeasefireUntil == null && b.Line != null)
                    .Select(b => (b.Id, War: w))).ToDictionary(x => x.Id, x => x.War);
            var occupied = (state.Occupations ?? []).Where(o => o.WithdrawalOn == null && o.CessionOn == null &&
                o.CanNegotiate(state) && date.DayNumber - o.Since.DayNumber >= 7).ToLookup(o => (o.Controller, o.RegionId));
            if (missions.Count > 0 || occupied.Count > 0)
                foreach (var force in defense)
                {
                    if (force.Composition?.Formations is not { } roster) continue;
                    foreach (var g in roster.Where(g => g.Branch == MilitaryBranch.Land &&
                        g.Mission is { Lift: null or { Arrived: true, LandingBattle: not null } } && (g.Movement == null || g.Movement.Purpose == MarchPurpose.Deployment)))
                    {
                        var station = g.Mission!.Lift == null ? g.RegionId : g.Mission.RegionId;
                        var zone = occupied[(force.CountryId, station)].FirstOrDefault(o =>
                            o.BattleId == (g.Mission.Lift?.LandingBattle ?? g.Mission.BattleId));
                        if (zone != null && g.Movement == null)
                        {
                            var risk = GuerrillaRisk(zone.Resistance, zone.Disrupted, force.Readiness,
                                date.DayNumber - zone.Since.DayNumber);
                            var losses = (int)Math.Floor(g.Personnel * risk +
                                RandomEventCalendar.Sample(scenario.EventSeed, date, zone.WarId, "resistance/" + g.Id));
                            if (losses > 0) claims.Add(new(zone.DisputeId, force.CountryId, g.Branch, losses,
                                .2, station, Cause: "occupation", Formation: g.Id));
                            continue;
                        }
                        if (g.Mission.Lift != null || !missions.TryGetValue(g.Mission!.BattleId, out var war) || !war.Involves(force.CountryId)) continue;
                        var hardship = 1 - (force.Stores?.Availability ?? 1);
                        var march = g.Movement != null;
                        var expected = g.Personnel * (march ? .00036 + .0007 * hardship : .00013 + .00045 * hardship + .000002 * g.Fatigue);
                        var count = (int)Math.Floor(expected + RandomEventCalendar.Sample(scenario.EventSeed, date,
                            g.Id, "field sickness/" + force.CountryId));
                        if (count > 0) claims.Add(new(war.Id, force.CountryId, g.Branch, count, .035 + .04 * hardship,
                            g.RegionId, Cause: march ? "march" : "attrition", Formation: g.Id));
                    }
                }
        }
        return changed ? state with { Defense = defense.ToImmutable() } : state;
    }
}
