using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    // One claim has a specific conflict, service and pool of people. Passing a campaign
    // restricts it to the passengers of arrived sea transports still offshore.
    internal sealed record CrewClaim(string War, string Country, MilitaryBranch Branch, int Count,
        double FatalShare, string? Region = null, string? Campaign = null, int Sunk = 0, int Damaged = 0, int Aircraft = 0, string? Cause = null, string? Formation = null, string? Incident = null)
    {
        internal OverseasCampaign? Dispatches { get; init; }
    }

    internal static int RemoveCrew(ImmutableArray<ArmyFormation>.Builder groups, CrewClaim claim)
    {
        var remaining = claim.Count;
        for (var i = groups.Count - 1; i >= 0 && remaining > 0; i--)
        {
            var g = groups[i];
            if (claim.Formation != null && g.Id != claim.Formation) continue;
            if (g.Branch != claim.Branch) continue;
            var located = claim.Formation != null && (claim.Incident != null ||
                claim.Cause == "occupation" && g.Mission?.Lift is { Arrived: true } && g.Mission.RegionId == claim.Region);
            if (!located && ((g.Movement != null) != (claim.Cause == "march") ||
                claim.Cause == "march" && (claim.Formation == null || g.Movement?.Purpose != MarchPurpose.Deployment) || claim.Region != null && g.RegionId != claim.Region)) continue;
            if (claim.Campaign != null)
            {
                if (g.Mission?.Lift is not { Mode: "port", Arrived: true, LandingBattle: null, Returning: false } ||
                    g.Mission.BattleId != claim.Campaign && claim.Dispatches?.Owns(g.Mission.BattleId) != true) continue;
            }
            else if (!located && g.Mission?.Lift != null) continue;
            var count = Math.Min(remaining, g.Personnel);
            if (count == g.Personnel) groups.RemoveAt(i);
            else groups[i] = g with { Personnel = g.Personnel - count };
            remaining -= count;
        }
        return claim.Count - remaining;
    }

    internal static (int Sunk, int Damaged) HullLosses(int deployed, double intensity, double vulnerability,
        double hitRoll, double sinkRoll, bool disaster)
    {
        if (deployed <= 0 || intensity <= 0) return default;
        var hit = (int)Math.Min(deployed, Math.Floor(deployed * .0126 * intensity * vulnerability + hitRoll));
        if (disaster) hit = Math.Min(deployed, hit + 1 + deployed / 6);
        var sunk = Math.Min(hit, (int)Math.Floor(hit * (disaster ? .72 : .40) + sinkRoll));
        return (sunk, hit - sunk);
    }

    // Pool casualties once for the personnel ledger, but only apply sinking
    // mortality to the share that actually came from lost hulls.
    internal static (int Count, double FatalShare) NavalCasualties(int crew, int sunk, int damaged,
        double rescue, double damageRate)
    {
        var lost = sunk * (.88 - .36 * rescue);
        var hit = damaged * damageRate;
        var count = (int)Math.Round(crew * (lost + hit));
        return (count, lost == 0 ? .12 : (.72 - .35 * rescue) * lost / (lost + hit) + .12 * hit / (lost + hit));
    }

    internal static double RescueAccess(double readiness, double supplies, double balance, int deployed,
        int sunk, int damaged, bool coastal = false)
    {
        var escorts = Math.Max(0, deployed - sunk - damaged);
        var support = escorts / (double)Math.Max(1, escorts + 2 * sunk + damaged);
        return Math.Clamp(.10 + .42 * readiness / 100 + .18 * supplies + .24 * support +
            .13 * balance + (coastal ? .10 : 0), .05, .95);
    }

    internal static (int Count, double FatalShare) TransportCasualties(int passengers, int sunk, int deployed,
        double rescue)
    {
        // Only a fraction of a dispersed convoy can be on the affected hulls.
        // Landed personnel and those still embarking are excluded by the caller.
        var occupied = Math.Max(1, (int)Math.Ceiling(passengers / 650d));
        var loads = Math.Max(occupied, (int)Math.Ceiling(deployed * .25));
        var exposed = Math.Min(passengers, Math.Ceiling(passengers * (double)sunk / loads));
        return ((int)Math.Round(exposed * (.7 - .45 * rescue)), .58 - .25 * rescue);
    }

    internal static double Opposition(double own, double opposing) =>
        own <= 0 || opposing <= 0 ? 0 : Math.Clamp(1.2 * opposing / own, 0, 1.65);

    // Repair completions transfer a hull from InRepair to Repaired without a new hit.
    internal static (int Sunk, int Damaged) CoastalLosses(DefenseState prior, DefenseState current)
    {
        static (int Sunk, int Damaged) Totals(DefenseState force)
        {
            var rows = (force.FieldInventory ?? []).Concat((force.EquipmentPurchases ?? [])
                .Select(p => p.FieldLoss).OfType<FieldInventory>()).Where(r => r.Category == EquipmentCategory.SurfaceShips).ToArray();
            return (rows.Sum(r => r.Destroyed), rows.Sum(r => r.InRepair + r.Repaired));
        }
        var a = Totals(prior);
        var b = Totals(current);
        return (Math.Max(0, b.Sunk - a.Sunk), Math.Max(0, b.Damaged - a.Damaged));
    }

    // Support vessels carry smaller crews and contribute less combat power per hull.
    private (double Hulls, double Power) SurfaceStrength(DefenseState navy, DateOnly date)
    {
        double hulls = 0, power = 0;
        foreach (var item in EquipmentRoster.DetailedAt(definition, navy.CountryId, date, navy)
            .Concat(EquipmentRoster.PurchasesAt(navy, date)).Where(e => e.Category == EquipmentCategory.SurfaceShips))
        {
            foreach (var g in item.Groups ?? [])
            {
                var combat = g.Type == EquipmentType.SurfaceCombatants;
                var count = g.ReadyCount ?? g.Count;
                hulls += count * (combat ? 1 : .10);
                power += count * (combat ? 1 : .025) * (.35 + g.TechPower / 100d);
            }
        }
        return (hulls, power);
    }

    internal static int CrewSize(int personnel, double hulls) =>
        Math.Clamp((int)(.42 * personnel / Math.Max(1, hulls)), 12, 275);

    // A contested landing requires an area screen as well as close escort.
    // Use the effective surface pool here and when converting back to hulls.
    internal static double EscortShare(int landed, double hulls, double readiness)
    {
        if (landed <= 0 || hulls <= 0) return 0;
        var screen = 2 + Math.Ceiling(landed / 300d);
        return Math.Min(screen / hulls, .46 * (.5 + readiness / 200));
    }

    // Sample hull classes without replacement within the engagement. A single
    // large ship can have a much larger crew than the fleet-wide average.
    internal static int AffectedCrew(NavalCapabilities fleet, int hits, int average, Func<int, double> draw)
    {
        if (hits == 0 || fleet.Combatants == 0) return average;
        Span<int> remaining = [fleet.Corvettes, fleet.Frigates, fleet.Destroyers, fleet.Cruisers];
        ReadOnlySpan<int> complement = [90, 195, 315, 720];
        var total = 0;
        var count = Math.Min(hits, fleet.Combatants);
        for (var i = 0; i < count; i++)
        {
            var pick = (int)(draw(i) * (fleet.Combatants - i));
            var slot = 0;
            while (slot < 3 && pick >= remaining[slot]) pick -= remaining[slot++];
            remaining[slot]--;
            total += complement[slot];
        }
        var crew = total / (double)count;
        return (int)Math.Round((Math.Min(crew, average * 3d) * count + average * (hits - count)) / hits);
    }

    // A land battle supplied by two opposing beachheads may have no standing
    // overseas campaign. Resolve only the escorts of the active sea bridges.
    internal static int EscortedStrength(DefenseState force, string battle) =>
        (force.Composition?.Formations ?? []).Where(g => g.Branch == MilitaryBranch.Land &&
            g.Mission?.Lift is { Mode: "port", Arrived: true, Returning: false } lift &&
            (lift.LandingBattle ?? g.Mission.BattleId) == battle).Sum(g => g.Personnel);

    internal static OverseasCampaign? IslandScreen(DisputeState war, DateOnly date, Func<string, DefenseState> force)
    {
        if (war.Campaign != null || war.Initiator == null || war.DomesticOpposition != null ||
            war.PeaceOn != null || war.SideA == war.SideB) return null;
        foreach (var b in war.Battles)
        {
            if (b.Line is not { IslandFront: true, Unopposed: false, Left.Ships: 0, Right.Ships: 0 } line ||
                line.On != date || !line.Sectors.Any(s => s.Hours > 0) || b.Suspended) continue;
            bool Present(string id) => EscortedStrength(force(id), b.Id) > 0 && OverseasCalendar.Fleet(force(id), date) > 0;
            if (!Present(war.SideA) || !Present(war.SideB)) continue;
            var other = war.Initiator == war.SideA ? war.SideB : war.SideA;
            return new(b.Id, other, [war.Initiator], [], [war.SideA, war.SideB], 1)
            { Operation = "Island escort", Destination = b.RegionId };
        }
        return null;
    }

    private SecurityState ResolveCrewLosses(SecurityState state, SecurityState before, DateOnly date,
        List<CrewClaim> claims, ImmutableArray<WorldEvent>.Builder events)
    {
        var defense = state.Defense.ToBuilder();
        var index = state.Defense.Index().ToDictionary(x => x.Item.CountryId, x => x.Index);
        IReadOnlyDictionary<string, string>? airfieldControl = null;
        var modified = false;
        // Field inventory already debited ships supporting coastal fronts. Assign only
        // today's losses, once per nation, before resolving independent offshore hits.
        var coastal = state.BattleUpdates.Where(u => u.Calculation != null && u.Line is { Unopposed: false })
            .SelectMany(u => (u.Participation ?? []).Where(p => p.ActorName == null && u.Line!.Side(p.Side).Ships > 0)
                .Select(p => (u.BattleId, p.CountryId, p.AllocatedShare))).GroupBy(x => x.CountryId);
        foreach (var group in coastal)
        {
            var force = defense[index[group.Key]];
            var prior = before.Defense.FirstOrDefault(f => f.CountryId == group.Key);
            if (prior == null || force.Composition == null) continue;
            var (sunk, damaged) = CoastalLosses(prior, force);
            if (sunk + damaged == 0) continue;
            var battle = group.MaxBy(x => x.AllocatedShare).BattleId;
            var dispute = state.Disputes.FirstOrDefault(w => w.Battles.Any(b => b.Id == battle));
            if (dispute == null) continue;
            var sailors = ArmyFormations.For(force.Composition).Where(g => g.Branch == MilitaryBranch.Navy).Sum(g => g.Personnel);
            var crew = CrewSize(sailors, SurfaceStrength(prior, date).Hulls);
            var rescue = RescueAccess(force.Readiness, force.Stores?.Availability ?? 1, 0,
                (int)Math.Ceiling(SurfaceStrength(prior, date).Hulls * group.Max(x => x.AllocatedShare)), sunk, damaged, true);
            var casualties = NavalCasualties(crew, sunk, damaged, rescue, .135);
            claims.Add(new(dispute.Id, group.Key, MilitaryBranch.Navy, casualties.Count,
                casualties.FatalShare, Sunk: sunk, Damaged: damaged));
        }
        foreach (var war in state.Disputes.Where(w => w.PeaceOn == null && w.WarSince != null))
        {
            var campaign = war.Campaign ?? IslandScreen(war, date, id => defense[index[id]]);
            if (campaign is not { Engaged.Length: > 0 }) continue;
            var island = war.Campaign == null;
            var prior = island ? null : before.Disputes.FirstOrDefault(d => d.Id == war.Id)?.Campaign;
            var sea = campaign.MaritimeDays > (prior?.MaritimeDays ?? 0);
            var air = campaign.AirDays > (prior?.AirDays ?? 0);
            if (!sea && !air) continue;
            var key = war.ActiveWarId ?? war.Id;
            double Sample(string purpose) => RandomEventCalendar.Sample(scenario.EventSeed, date, key, purpose);
            var tempo = .45 + .85 * Sample("contact intensity") + Math.Min(.45, (war.Chronicle?.Days ?? 0) / 420d);
            if (campaign.Operation == "Maritime") tempo *= .45;
            bool Leads(string id) => id == campaign.Defender || id == war.Initiator ||
                war.Partners?.Any(p => p.CountryId == id && p.JointDeclaration) == true;
            bool Attacking(string id) => campaign.Initiators.Contains(id);
            double Participation(DefenseState f, double hulls)
            {
                var mandate = (Leads(f.CountryId) ? .22 : .065) * (.5 + f.Readiness / 200);
                if (island)
                    return EscortShare(EscortedStrength(f, campaign.Id), hulls, f.Readiness);
                if (!sea || campaign.Theatre == null || f.Composition == null) return mandate;
                var deployed = ArmyFormations.For(f.Composition).Where(g => g.Mission != null && campaign.Owns(g.Mission.BattleId) &&
                    g.Mission.Lift is { Mode: "port", Arrived: true }).Sum(g => g.Personnel);
                return mandate * Math.Clamp(.25 + deployed / Math.Max(1, 600 * OverseasCalendar.Fleet(f, date)), .25, 1.5);
            }
            // Patrol/support hulls have some exposure but do not project the same strength.
            var powers = new Dictionary<string, (double Hulls, double Power)>();
            if (sea)
                foreach (var id in campaign.Engaged)
                {
                    var navy = defense[index[id]];
                    if (OverseasCalendar.Fleet(navy, date) <= 0 || campaign.Theatre != null &&
                        !ArmyFormations.For(navy.Composition!).Any(g => g.Mission != null && campaign.Owns(g.Mission.BattleId) &&
                            g.Mission.Lift is { Mode: "port", Arrived: true, LandingBattle: null })) continue;
                    var (hulls, power) = SurfaceStrength(navy, date);
                    var capability = NavalCapabilities.Read(definition, navy, date);
                    var home = !Attacking(id);
                    var strength = .4 * power + .6 * Math.Pow(capability.Control(home), 2);
                    powers[id] = (hulls, strength * Participation(navy, hulls) * (.3 + navy.Readiness * .007));
                }
            // Resolve both sides from the same pre-contact inventory.
            var flights = new Dictionary<string, ExpeditionAir>();
            if (!sea)
                foreach (var id in campaign.Engaged)
                    if (ExpeditionAir.Prepare(definition, _patrolRoutes, defense[index[id]], date,
                        campaign.Destination ?? campaign.Theatre?.Coast, airfieldControl ??= ArmyFormations.Controllers(state),
                        security: state) is { } flight) flights[id] = flight;
            var offensive = powers.Where(p => Attacking(p.Key)).Sum(p => p.Value.Power);
            var defensive = powers.Where(p => !Attacking(p.Key)).Sum(p => p.Value.Power);
            foreach (var country in campaign.Engaged)
            {
                var force = defense[index[country]];
                if (force.Composition == null) continue;
                var balance = (campaign.Initiators.Contains(country) ? 1 : -1) * campaign.SeaBalance;
                var risk = Math.Clamp(1.38 - force.Readiness / 160 - .45 * balance +
                    .28 * (1 - (force.Stores?.Availability ?? 1)), .45, 1.85);
                var groups = ArmyFormations.For(force.Composition);
                var fraction = Participation(force, powers.GetValueOrDefault(country).Hulls);
                if (sea)
                {
                    if (!powers.TryGetValue(country, out var presence)) continue;
                    risk *= Attacking(country) ? Opposition(offensive, defensive) : Opposition(defensive, offensive);
                    if (risk <= 0) continue;
                    var capability = NavalCapabilities.Read(definition, force, date);
                    risk *= 1.16 - .32 * capability.Ships.Protection;
                    var personnel = groups.Where(g => g.Branch == MilitaryBranch.Navy && g.Movement == null).Sum(g => g.Personnel);
                    var exposed = (force.Composition.CarrierAirGroups ?? []).Count(c =>
                        groups.Any(g => g.Id == c.FormationId && g.Movement == null && !(g.RestUntil > date) &&
                            (g.Mission != null && campaign.Owns(g.Mission.BattleId) ||
                            g.RegionId == campaign.Theatre?.Coast || g.RegionId == campaign.Destination ||
                            !_home.ContainsKey(g.RegionId))));
                    if (personnel > 0 && exposed > 0 && Sample(country + "/deck") <
                        .009 * exposed * fraction * tempo * risk * (1 - .72 * capability.Escorts))
                    {
                        force = HitCarrier(force, date, war.Id, Sample(country + "/deck loss"), claims, out var sunkDeck, out var hitDeck);
                        defense[index[country]] = force;
                        modified = true;
                        if (sunkDeck + hitDeck > 0)
                            events.Add(new($"{date:yyyyMMdd}/carrier/{war.Id}/{country}", "carrier_hit", date,
                                country, null, sunkDeck > 0 ? "Aircraft carrier sunk" : "Flight deck damaged", war.Name, null));
                    }
                    var ships = EquipmentRoster.DetailedAt(definition, country, date, force)
                        .Where(e => e.Category == EquipmentCategory.SurfaceShips)
                        .Sum(e => e.Groups?.Sum(g => g.ReadyCount ?? g.Count) ?? e.Count ?? 0);
                    var orders = (force.EquipmentPurchases ?? []).ToBuilder();
                    var purchased = orders.Where(p => p.Status == ProcurementStatus.Delivered && p.SettledOn <= date &&
                        EquipmentRoster.CategoryOf(p.Type) == EquipmentCategory.SurfaceShips)
                        .Select(p => (Order: p, Count: Math.Min(groups.Where(g => g.EquipmentPurchaseId == p.Id).Sum(g => g.Personnel) /
                            Math.Max(1, p.CrewPerUnit), Math.Max(0, p.Quantity - (p.FieldLoss?.Destroyed ?? 0) -
                                (p.FieldLoss?.Abandoned ?? 0) - (p.FieldLoss?.InRepair ?? 0))))).Where(x => x.Count > 0).ToArray();
                    var ready = ships + purchased.Sum(x => x.Count);
                    if (ready == 0 || personnel < 1) continue;
                    var crew = CrewSize(personnel, presence.Hulls);
                    var deployed = Math.Min(Math.Min(ready, Math.Max(1, personnel / crew)), (int)Math.Ceiling(presence.Hulls * fraction));
                    var disaster = deployed >= 4 && Sample(country + "/wreck") < .003 * tempo * risk;
                    var (sunk, damaged) = HullLosses(deployed, tempo, risk, Sample(country + "/hit"), Sample(country + "/sink"), disaster);
                    if (sunk + damaged == 0) continue;
                    var destroyed = 0;
                    var disabled = 0;
                    var major = 0;
                    // Sample without replacement from available standing and purchased hulls.
                    var stock = purchased.Select(x => x.Count).ToArray();
                    for (int i = 0; i < sunk + damaged; i++)
                    {
                        var severe = i >= sunk && (disaster || Sample(country + "/major/" + i) < .20);
                        var pick = (int)(Sample(country + "/hull/" + i) * (ready - i));
                        var slot = 0;
                        while (slot < stock.Length && pick >= stock[slot]) pick -= stock[slot++];
                        if (slot == stock.Length)
                        {
                            if (i < sunk) destroyed++; else disabled++;
                            if (severe) major++;
                            continue;
                        }
                        stock[slot]--;
                        var orderIndex = force.EquipmentPurchases!.Value.IndexOf(purchased[slot].Order);
                        var order = orders[orderIndex];
                        var damage = order.FieldLoss ?? new(EquipmentCategory.SurfaceShips, date, 0, 0, 0, 0, 0, 0, 0, 0);
                        orders[orderIndex] = order with
                        {
                            FieldLoss = damage with
                            {
                                On = date,
                                Destroyed = damage.Destroyed + (i < sunk ? 1 : 0),
                                InRepair = damage.InRepair + (i < sunk ? 0 : 1),
                                MajorRepairs = damage.MajorRepairs + (severe ? 1 : 0)
                            }
                        };
                    }
                    var rows = (force.FieldInventory ?? []).ToBuilder();
                    if (destroyed + disabled > 0)
                    {
                        var row = rows.FirstOrDefault(x => x.Category == EquipmentCategory.SurfaceShips);
                        if (row != null) rows.Remove(row);
                        row ??= new(EquipmentCategory.SurfaceShips, date, 0, 0, 0, 0, 0, 0, 0, 0);
                        rows.Add(row with
                        {
                            On = date,
                            Destroyed = row.Destroyed + destroyed,
                            InRepair = row.InRepair + disabled,
                            MajorRepairs = row.MajorRepairs + major
                        });
                    }
                    defense[index[country]] = force with
                    {
                        FieldInventory = rows.ToImmutable(),
                        EquipmentPurchases = force.EquipmentPurchases == null ? null : orders.ToImmutable()
                    };
                    modified = true;
                    var rescue = RescueAccess(force.Readiness, force.Stores?.Availability ?? 1, balance, deployed, sunk, damaged);
                    var hitCrew = AffectedCrew(capability, sunk + damaged, crew, i => Sample(country + "/complement/" + i));
                    var casualties = NavalCasualties(hitCrew, sunk, damaged, rescue, .06 + .15 * Sample(country + "/damage"));
                    claims.Add(new(war.Id, country, MilitaryBranch.Navy, casualties.Count,
                        casualties.FatalShare, Sunk: sunk, Damaged: damaged));
                    var passengers = island ? 0 : groups.Where(g => g.Mission != null && campaign.Owns(g.Mission.BattleId) &&
                        g.Mission.Lift is { Arrived: true, Mode: "port", LandingBattle: null, Returning: false }).Sum(g => g.Personnel);
                    if (passengers > 0 && sunk > 0 && (disaster || Sample(country + "/transport") < .14))
                    {
                        var transport = TransportCasualties(passengers, sunk, deployed, rescue);
                        claims.Add(new(war.Id, country, MilitaryBranch.Land, transport.Count,
                            transport.FatalShare, Campaign: campaign.Id, Cause: "transport")
                        { Dispatches = campaign });
                    }
                    if (sunk > 0)
                        events.Add(new($"{date:yyyyMMdd}/sinking/{key}/{country}", "naval_loss", date, country, null,
                            disaster ? "Major naval loss" : "Ships sunk", sunk.ToString(System.Globalization.CultureInfo.InvariantCulture), null));
                }
                else
                {
                    if (!flights.TryGetValue(country, out var flight)) continue;
                    var enemies = flights.Where(p => Attacking(p.Key) != Attacking(country)).ToArray();
                    var opposing = enemies.Sum(p => p.Value.Sorties);
                    if (opposing == 0) continue;
                    var friendly = flights.Values.Sum(f => f.Sorties) - opposing;
                    var quality = enemies.Sum(p => p.Value.Quality * p.Value.Sorties) / opposing;
                    var lost = flight.Losses(friendly, opposing, quality, tempo, Sample(country + "/air"));
                    force = StrikeOperations.Spend(force, date, flight.Sorties, false);
                    defense[index[country]] = force;
                    modified = true;
                    if (lost == 0) continue;
                    var misses = lost;
                    var aircraft = (force.AircraftLosses ?? []).ToBuilder();
                    foreach (var group in flight.Aircraft)
                    {
                        var count = Math.Min(group.Count, misses);
                        aircraft.Add(group with { Count = count });
                        misses -= count;
                        if (misses == 0) break;
                    }
                    defense[index[country]] = force with { AircraftLosses = aircraft.ToImmutable() };
                    modified = true;
                    claims.Add(new(war.Id, country, MilitaryBranch.Air, lost, .55, flight.Region, Aircraft: lost));
                }
            }
        }
        // Confirmed raid losses are already deducted by AutomaticAirOperations. Account for the crew only.
        foreach (var raid in (state.StrategicHistory ?? []).Where(r => r.Incident.On == date && r.AirRaid is { Intercepted: > 0 }))
        {
            if (raid.Mission != null) continue;
            var id = raid.Incident.CountryId;
            var force = state.Defense[index[id]];
            var remaining = raid.AirRaid!.Intercepted;
            foreach (var loss in (force.AircraftLosses ?? []).Where(l => l.On == date && l.IncidentId == null))
            {
                var count = Math.Min(remaining, loss.Count);
                claims.Add(new(raid.Incident.DisputeId, id, MilitaryBranch.Air,
                    count * (loss.Type == EquipmentType.Bombers ? 4 : 1), .52, loss.RegionId, Aircraft: count));
                remaining -= count;
                if (remaining == 0) break;
            }
        }
        state = modified ? state with { Defense = defense.ToImmutable() } : state;
        return MissionLosses(BaseAndFieldLosses(LostBases(state, date, claims), date, claims), date, claims);
    }
}
