using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    internal static double GuerrillaRisk(double resistance, bool disruption, double readiness, int days) =>
        Math.Clamp((resistance - .15) / .85, 0, 1) * Math.Clamp(days / 90d, 0, 1) *
        (disruption ? .006 : .0012) * (1.3 - .006 * readiness);

    private static bool WholeLineCollapses(FieldForce force) =>
        force.Mutiny && force.CutOffDays == 7 ||
        force.Withdrawal == "Collapse" && force.CutOffDays == 10 && !force.Mutiny ||
        force.CutOffDays == 14 && force.Ammunition <= .35 && force.Delivery <= .2;

    private static bool Collapsing(FieldForce force, ConflictSide side, ContactSector sector) =>
        WholeLineCollapses(force) || force.CutOffDays < 14 && (side == ConflictSide.A ? sector.PocketA : sector.PocketB) == 14;

    // A collapsing force can surrender before the two-week pocket review. The
    // exposed headcount is divided among partners before reporting prisoners.
    internal static int Surrendered(FieldFront line, BattleParticipation member)
    {
        var force = line.Side(member.Side);
        if (line.Unopposed || line.LimitedTheatre || force.Engaged == 0 || force.Committed == 0 ||
            member.DeployedPersonnel is not > 0) return 0;
        var whole = WholeLineCollapses(force);
        var first = 0;
        if (!whole)
        {
            // Most days have no surrender. Check the pocket clock before
            // looking up the units assigned to this partner's sectors.
            while (first < line.Sectors.Length && !Collapsing(force, member.Side, line.Sectors[first])) first++;
            if (first == line.Sectors.Length) return 0;
        }
        Span<int> sectors = line.Sectors.Length <= 64 ? stackalloc int[line.Sectors.Length] : new int[line.Sectors.Length];
        var posted = FieldOperations.Posted(line, member, sectors);
        var engaged = posted ?? force.Engaged;
        // A whole-front isolation is also recorded by legacy saves without
        // any sector headcounts. Use that ledger directly for a total collapse.
        var trapped = engaged;
        if (!whole)
        {
            trapped = 0;
            for (var index = first; index < line.Sectors.Length; index++)
            {
                var sector = line.Sectors[index];
                if (Collapsing(force, member.Side, sector))
                    trapped += posted != null ? sectors[index] : member.Side == ConflictSide.A ? sector.EngagedA : sector.EngagedB;
            }
        }
        var share = posted == null ? Math.Min(1, member.DeployedPersonnel.Value / (double)force.Committed) : 1;
        var collapse = Math.Clamp(.25 + .45 * force.Stress + .20 * (1 - force.Ammunition) -
            .15 * force.Experience, .1, .9);
        return (int)Math.Floor(Math.Min(engaged, trapped) * share * collapse);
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

    private static SecurityState RecordLateDeaths(SecurityState state, List<ServiceRecoveryCohort> fatalities)
    {
        // Keep residence counts and events in ledger order. A busy coalition can
        // have hundreds of hospital reports against the same episode in one day.
        var residents = state.ServiceDeathsByResidence ?? ImmutableDictionary<string, long>.Empty;
        foreach (var cohort in fatalities)
            residents = residents.SetItem(cohort.ResidentRegionId,
                residents.GetValueOrDefault(cohort.ResidentRegionId) + cohort.Personnel);

        var deaths = fatalities.ToLookup(c => c.WarId, StringComparer.Ordinal);
        ConflictHistory? Reclassify(ConflictHistory? history, string episode)
        {
            if (history is null) return null;
            // ConflictEvolution records injuries and front months even when
            // an episode has no joint strategy or national mandates.
            var members = history.Strategy?.Members.ToBuilder();
            var total = 0L;
            foreach (var cohort in deaths[episode])
            {
                var n = cohort.Personnel;
                total += n;
                if (members == null) continue;
                for (var i = 0; i < members.Count; i++)
                {
                    var m = members[i];
                    if (m.Country != cohort.CountryId) continue;
                    members[i] = m with
                    {
                        Killed = m.Killed + n,
                        Wounded = m.Wounded - n,
                        DiedOfWounds = m.DiedOfWounds + n,
                        TransportDeaths = m.TransportDeaths + (cohort.Origin == "transport" ? n : 0),
                        BaseDeaths = m.BaseDeaths + (cohort.Origin == "base" ? n : 0),
                        OccupationDeaths = m.OccupationDeaths + (cohort.Origin == "occupation" ? n : 0),
                        MarchDeaths = m.MarchDeaths + (cohort.Origin == "march" ? n : 0),
                        NonCombatDeaths = m.NonCombatDeaths + (cohort.Origin == "attrition" ? n : 0),
                        NavyDeaths = m.NavyDeaths + (cohort.Branch == MilitaryBranch.Navy ? n : 0),
                        AirDeaths = m.AirDeaths + (cohort.Branch == MilitaryBranch.Air ? n : 0)
                    };
                }
            }
            return history with
            {
                ServiceDeaths = history.ServiceDeaths + total,
                Injured = history.Injured - total,
                FrontMonths = FrontReports.Reclassify(history.FrontMonths, deaths[episode]),
                Strategy = history.Strategy is { } council ? council with { Members = members!.MoveToImmutable() } : null
            };
        }

        var wars = state.Disputes.ToBuilder();
        foreach (var (index, war) in state.Disputes.Index())
        {
            var active = war.ActiveWarId ?? war.Id;
            if (deaths.Contains(active))
                wars[index] = war with { Chronicle = Reclassify(war.Chronicle, active) };
            if (war.EarlierWars is not { } prior) continue;
            ImmutableArray<PreviousConflictEpisode>.Builder? updated = null;
            foreach (var (i, earlier) in prior.Index())
            {
                if (earlier.Id == active || !deaths.Contains(earlier.Id)) continue;
                updated ??= prior.ToBuilder();
                updated[i] = earlier with { Chronicle = Reclassify(earlier.Chronicle, earlier.Id) };
            }
            if (updated != null) wars[index] = wars[index] with { EarlierWars = updated.MoveToImmutable() };
        }
        return state with { Disputes = wars.MoveToImmutable(), ServiceDeathsByResidence = residents };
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
                    .SelectMany(e => EquipmentRoster.AircraftGroups(e).Where(g => g.Type is EquipmentType.Fighters or EquipmentType.Bombers)
                        .Select(g => (e.Model, e.Purchased, g.Type, g.TechPower, Count: EquipmentRoster.Serviceable(g))))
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
