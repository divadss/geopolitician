using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    internal static (RegionalWarehouse Warehouse, FieldCargo Lost) RaidStores(RegionalWarehouse depot,
        StrikeTarget target, string region, DateOnly date, double severity, FreightLeg? shipment = null)
    {
        severity = Math.Clamp(severity, 0, 1);
        if (target == StrikeTarget.Depot)
        {
            var fraction = severity * (1 - depot.Aboard);
            var lost = depot.Stock.Scale(fraction);
            return (depot with
            {
                Stock = lost.ShortOf(depot.Stock),
                Aboard = fraction >= 1 ? 0 : Math.Min(1, depot.Aboard / (1 - fraction))
            }, lost);
        }
        var pending = depot.OnRoute.ToBuilder();
        var destroyed = default(FieldCargo);
        for (var i = 0; i < pending.Count; i++)
        {
            var load = pending[i];
            var exposed = target == StrikeTarget.Pier ? load.Shore == region && load.Due <= date :
                target == StrikeTarget.Convoy && load.Leg == shipment && load.Afloat(date);
            if (!exposed) continue;
            var lost = load.Cargo.Scale(severity);
            destroyed = destroyed.Plus(lost);
            pending[i] = load with { Cargo = lost.ShortOf(load.Cargo) };
        }
        return (depot with { OnRoute = pending.ToImmutable() }, destroyed);
    }

    private DefenseState DamageEquipment(DefenseState force, DateOnly date, EquipmentCategory category,
        int requested, int disabled, out int destroyed, out int damaged, bool major = false)
    {
        destroyed = damaged = 0;
        if (requested + disabled <= 0) return force;
        var standing = EquipmentRoster.DetailedAt(definition, force.CountryId, date, force)
            .Where(e => e.Category == category).Sum(e => e.Groups?.Sum(g => g.ReadyCount ?? g.Count) ?? e.Count ?? 0);
        var orders = (force.EquipmentPurchases ?? []).ToBuilder();
        var rows = (force.FieldInventory ?? []).ToBuilder();
        var lost = 0;
        var broken = 0;
        FieldInventory Debit(FieldInventory? old, int available)
        {
            old ??= new(category, date, 0, 0, 0, 0, 0, 0, 0, 0);
            var gone = Math.Min(available, requested - lost);
            var repair = Math.Min(available - gone, disabled - broken);
            lost += gone;
            broken += repair;
            return old with
            {
                On = date,
                Destroyed = old.Destroyed + gone,
                InRepair = old.InRepair + repair,
                MajorRepairs = old.MajorRepairs + (major ? repair : 0)
            };
        }
        if (standing > 0)
        {
            var old = rows.FirstOrDefault(r => r.Category == category);
            if (old != null) rows.Remove(old);
            rows.Add(Debit(old, standing));
        }
        for (var i = 0; i < orders.Count && lost + broken < requested + disabled; i++)
        {
            var order = orders[i];
            if (order.Status != ProcurementStatus.Delivered || order.SettledOn > date ||
                EquipmentRoster.CategoryOf(order.Type) != category) continue;
            var prior = order.FieldLoss;
            var available = order.Quantity - (prior?.Destroyed ?? 0) - (prior?.Abandoned ?? 0) +
                (prior?.Replaced ?? 0) - (prior?.InRepair ?? 0);
            if (available > 0) orders[i] = order with { FieldLoss = Debit(prior, available) };
        }
        destroyed = lost;
        damaged = broken;
        return lost + broken == 0 ? force : force with
        {
            FieldInventory = rows.ToImmutable(),
            EquipmentPurchases = force.EquipmentPurchases == null ? null : orders.ToImmutable()
        };
    }

    internal DefenseState HitCarrier(DefenseState force, DateOnly date, string war, double roll, List<CrewClaim> claims,
        out int sunk, out int disabled)
    {
        var navy = NavalCapabilities.Read(definition, force, date);
        var threshold = .32 - .19 * navy.Decks.Protection;
        var sink = roll < threshold;
        var result = DamageEquipment(force, date, EquipmentCategory.AircraftCarriers,
            sink ? 1 : 0, sink ? 0 : 1, out sunk, out disabled, major: roll < threshold + .2 * (1 - threshold));
        if (sunk + disabled == 0) return result;
        var type = CarrierCapability.For(definition, force.CountryId, (int)(navy.Decks.Sensors * 100));
        var casualties = NavalCasualties(type.Capacity * 54, sunk, disabled, .3 + .55 * navy.Escorts, .045);
        var lostPlanes = 0;
        if (sunk > 0 && navy.Carriers > 0 && force.Composition?.CarrierAirGroups is { Length: > 0 } groups)
        {
            // Aircraft already flying may divert. Only planes still aboard can go down with the deck.
            var complement = groups[Math.Min(groups.Length, navy.Carriers) - 1];
            var aboard = Math.Max(0, complement.Fighters - (complement.Flight?.Count ?? 0));
            var site = ArmyFormations.For(force.Composition).FirstOrDefault(f => f.Id == complement.FormationId)?.RegionId;
            var losses = (force.AircraftLosses ?? []).ToBuilder();
            foreach (var entry in EquipmentRoster.DetailedAt(definition, force.CountryId, date, force)
                .Where(e => e.Category == EquipmentCategory.Aircraft))
                foreach (var group in (entry.Groups ?? []).Where(g => g.Type == EquipmentType.Fighters))
                {
                    var debit = Math.Min(aboard - lostPlanes, group.ReadyCount ?? group.Count);
                    if (site == null || debit <= 0) continue;
                    losses.Add(new(date, site, group.Type, group.TechPower, entry.Model, false, debit)
                    { IncidentId = war + "/carrier" });
                    lostPlanes += debit;
                }
            if (lostPlanes > 0) result = result with { AircraftLosses = losses.ToImmutable() };
        }
        claims.Add(new(war, force.CountryId, MilitaryBranch.Navy, casualties.Count, casualties.FatalShare,
            Sunk: sunk, Damaged: disabled, Aircraft: lostPlanes, Cause: "carrier"));
        return result;
    }

    private SecurityState MissionLosses(SecurityState state, DateOnly date, List<CrewClaim> claims)
    {
        if (state.StrategicHistory is not { IsEmpty: false } history || history[^1].Incident.On != date) return state;
        ImmutableArray<StrategicIncidentRecord>.Builder? records = null;
        var forces = state.Defense.ToBuilder();
        var wars = state.Disputes.ToBuilder();
        var index = state.Defense.Index().ToDictionary(x => x.Item.CountryId, x => x.Index);
        var struck = new Dictionary<(string Owner, string Unit, EquipmentCategory Category), int>();
        var first = history.Length - StrategicIncidentCalendar.On(history, date).Length;
        var warIndex = -1;
        for (var i = first; i < history.Length; i++)
        {
            var raid = history[i];
            if (raid.Mission is not { } report) continue;
            var contact = report.Contact;
            var target = contact.Enemy;
            var region = contact.Region;
            var force = forces[index[target]];
            // Uncrewed vehicles never create aircrew casualties. Use the actual
            // model and owner for both sides, once per mission.
            Aircrew(raid.Incident.CountryId, contact.War, raid.EventId);
            Aircrew(target, contact.War, raid.EventId);
            if (report.Hits <= 0 || force.Composition == null) continue;
            // Sorties are usually grouped by war. Cache the position, never
            // the record, since every strike can change the next one's front.
            if (warIndex < 0 || wars[warIndex].Id != contact.War)
            {
                warIndex = 0;
                while (warIndex < wars.Count && wars[warIndex].Id != contact.War) warIndex++;
                if (warIndex == wars.Count) throw new InvalidDataException($"Missing war for mission {raid.EventId}.");
            }
            var war = wars[warIndex];
            double Draw(string key) => RandomEventCalendar.Sample(scenario.EventSeed, date, raid.EventId, key);
            var hits = report.Hits;
            var severity = Math.Min(.7, .07 * Math.Sqrt(hits) * (.8 + Draw("damage")));
            var groups = ArmyFormations.For(force.Composition);
            var group = groups.FirstOrDefault(g => g.Id == contact.Formation);
            if (group != null)
            {
                var battle = war.Battles.FirstOrDefault(b => b.RegionId == region && b.ClosedOn == null);
                var line = battle?.Line;
                if (battle != null && contact.Target is StrikeTarget.FieldArmy or StrikeTarget.Landing)
                {
                    var shocked = war.Opposes(target, war.SideB) ?
                        battle with { MoraleA = Math.Max(0, (battle.MoraleA ?? 50) - 12 * severity) } :
                        battle with { MoraleB = Math.Max(0, (battle.MoraleB ?? 50) - 12 * severity) };
                    wars[warIndex] = war with { Battles = war.Battles.Replace(battle, shocked) };
                }
                var cover = line == null || line.Sectors.IsEmpty || contact.Target != StrikeTarget.FieldArmy ? 0 :
                    line.Sectors.Average(s => war.Opposes(target, war.SideB) ? s.WorksA : s.WorksB);
                var terrain = contact.Underway ? 0 :
                    scenario.History?.Terrain.GetValueOrDefault(region)?.RuggedShare ?? .2;
                var exposure = contact.Target switch
                {
                    StrikeTarget.Transport => 2.4,
                    StrikeTarget.Landing => group.Mission?.Lift?.Equipped == false ? 1.8 : 1.25,
                    StrikeTarget.Column => 1.45,
                    StrikeTarget.Assembly => 1.2,
                    _ => .85
                };
                exposure *= (1 - .7 * cover) * (1 - .3 * terrain) * (group.DispersedUntil >= date ? .48 : 1);
                var exposed = Math.Min(group.Personnel, (int)Math.Floor(Math.Sqrt(group.Personnel) *
                    exposure * .115 * Math.Sqrt(hits) * (group.Mobility == GroundMobility.Mechanized ? .65 : 1) + Draw("people")));
                var transport = contact.Target == StrikeTarget.Transport;
                if (exposed > 0) claims.Add(new(war.Id, target, group.Branch, exposed, transport ? .32 : .18,
                    Cause: transport ? "transport" : "air strike", Formation: group.Id, Incident: raid.EventId));
                var shaken = StrikeOperations.Disrupt(group, date, hits, severity);
                // Formations share the country's actual serviceable pool. A
                // missing mobility tag does not imply a column of only guns.
                var assets = EquipmentRoster.DetailedAt(definition, target, date, force)
                    .Concat(EquipmentRoster.PurchasesAt(force, date))
                    .Where(e => e.Category is EquipmentCategory.Tanks or EquipmentCategory.ArmoredVehicles or EquipmentCategory.Artillery)
                    .ToLookup(e => e.Category);
                var field = war.Battles.FirstOrDefault(b => b.Id == (group.Mission?.Lift?.LandingBattle ?? group.Mission?.BattleId)
                    && b.Line?.On == date)?.Line;
                var deployed = field == null ? null : new[] { field.Left.Report, field.Right.Report }
                    .FirstOrDefault(r => r?.Units.Any(u => u.Country == target && u.Formation == group.Id) == true);
                double Available(EquipmentCategory category)
                {
                    var total = assets[category].Sum(e => e.Groups?.Sum(g => g.ReadyCount ?? g.Count) ?? e.Count ?? 0);
                    if (transport) return total;
                    if (group.Mission?.Lift is { Equipped: false }) return 0;
                    if (field == null) return total;
                    if (deployed == null) return 0;
                    var present = deployed.Lots.Where(l => l.Country == target && l.Formation == group.Id &&
                        l.Category == category).Sum(l => l.Ready);
                    return Math.Min(total, Math.Max(0, present - struck.GetValueOrDefault((target, group.Id, category))));
                }
                var tanks = Available(EquipmentCategory.Tanks) * (group.Mobility == GroundMobility.Mechanized ? 1.5 : .6);
                var armour = Available(EquipmentCategory.ArmoredVehicles);
                var pick = Draw("armour") * (tanks + armour + Available(EquipmentCategory.Artillery));
                var type = pick < tanks ? EquipmentCategory.Tanks :
                    pick < tanks + armour ? EquipmentCategory.ArmoredVehicles : EquipmentCategory.Artillery;
                var vehicles = Math.Min(group.Personnel / 10, (int)Math.Floor(exposure * hits * .42 + Draw("vehicles")));
                if (transport && group.Mission?.Lift is { } ship)
                {
                    var cargo = ship.Freight != null ? 0 : Math.Min(ship.Cargo, (int)Math.Ceiling(severity * ship.Cargo));
                    shaken = shaken with
                    {
                        Mission = group.Mission with
                        {
                            Lift = ship with
                            {
                                Cargo = ship.Cargo - cargo,
                                Loaded = Math.Max(0, ship.Loaded - cargo),
                                CargoLossShare = 1 - (1 - ship.CargoLossShare) * (1 - cargo / Math.Max(1d, ship.Cargo))
                            }
                        }
                    };
                    vehicles = Math.Min(cargo, vehicles);
                    force = StrikeOperations.HitLift(force, date, severity);
                }
                force = force with { Composition = force.Composition! with { Formations = groups.Replace(group, shaken) } };
                vehicles = Math.Min(vehicles, (int)Available(type));
                force = DamageEquipment(force, date, type, vehicles, 0, out var destroyed, out _);
                var key = (target, group.Id, type);
                struck[key] = struck.GetValueOrDefault(key) + destroyed;
                report = report with { Vehicles = destroyed, Equipment = type, Disruption = severity };
            }
            else if (contact.Target == StrikeTarget.Fleet)
            {
                var sunk = (int)Math.Floor(hits * .095 + Draw("sunk"));
                var disabled = (int)Math.Floor(hits * .22 + Draw("disabled"));
                var hulls = SurfaceStrength(force, date).Hulls;
                force = DamageEquipment(force, date, EquipmentCategory.SurfaceShips, sunk, disabled, out sunk, out disabled,
                    major: Draw("major") < .20);
                if (sunk + disabled > 0)
                {
                    var crew = CrewSize(groups.Where(g => g.Branch == MilitaryBranch.Navy).Sum(g => g.Personnel), hulls);
                    var rescue = RescueAccess(force.Readiness, force.Stores?.Availability ?? 1, 0, (int)Math.Ceiling(hulls), sunk, disabled);
                    var people = NavalCasualties(crew, sunk, disabled, rescue, .12);
                    claims.Add(new(war.Id, target, MilitaryBranch.Navy, people.Count, people.FatalShare,
                        Sunk: sunk, Damaged: disabled, Cause: "fleet raid", Incident: raid.EventId));
                }
                var navy = NavalCapabilities.Read(definition, force, date);
                if (navy.Carriers > 0 && force.Composition?.CarrierAirGroups?.Any(c => c.FormationId == contact.Formation ||
                    groups.Any(g => g.Id == c.FormationId && g.RegionId == region)) == true &&
                    Draw("deck strike") < Math.Min(.65, hits * .09) * (1 - .7 * navy.Escorts))
                {
                    force = HitCarrier(force, date, war.Id, Draw("deck loss"), claims, out var lost, out var hit);
                    sunk += lost;
                    disabled += hit;
                    report = report with { Equipment = EquipmentCategory.AircraftCarriers };
                }
                report = report with { Ships = sunk, DisabledShips = disabled };
            }
            else if (contact.Target is StrikeTarget.Port or StrikeTarget.TransportLink)
            {
                force = StrikeOperations.Disrupt(force, region, date, contact.Target == StrikeTarget.Port, severity);
                report = report with { Disruption = severity };
            }
            else if (contact.Target == StrikeTarget.Airfield)
            {
                force = StrikeOperations.Hit(force, region, date, hits);
                var aircraft = EquipmentRoster.ForRegion(EquipmentRoster.DetailedAt(definition, target, date, force),
                    force.Composition!, region).Concat(EquipmentRoster.PurchasesAt(force, date, region))
                    .Where(e => e.Category == EquipmentCategory.Aircraft)
                    .SelectMany(e => (e.Groups ?? []).Where(g => g.Type is EquipmentType.Fighters or EquipmentType.Bombers)
                        .Select(g => (e.Model, e.Purchased, g.Type, g.TechPower, Count: g.ReadyCount ?? g.Count)))
                    .OrderByDescending(x => x.Count).FirstOrDefault();
                var lost = Math.Min(aircraft.Count, (int)Math.Floor(hits * .16 + Draw("parked")));
                if (lost > 0)
                {
                    force = force with
                    {
                        AircraftLosses = (force.AircraftLosses ?? []).Add(new(date, region,
                        aircraft.Type, aircraft.TechPower, aircraft.Model, aircraft.Purchased, lost))
                    };
                    claims.Add(new(war.Id, target, MilitaryBranch.Air, 0, 0, Aircraft: lost));
                }
                var personnel = (int)Math.Floor(Math.Sqrt(hits) * 2 + Draw("base"));
                claims.Add(new(war.Id, target, MilitaryBranch.Air, personnel, .2, region, Cause: "base", Incident: raid.EventId));
                report = report with { Aircraft = lost, Disruption = 1 - StrikeOperations.Availability(force, region, date) };
            }
            else if (contact.Target is StrikeTarget.Depot or StrikeTarget.Convoy or StrikeTarget.Pier)
            {
                if (contact.Target == StrikeTarget.Pier && war.Campaign is { Site: { Pier: true } pier } campaign)
                {
                    var works = Math.Max(0, pier.WorkDays - (int)Math.Ceiling(40 * severity));
                    wars[wars.IndexOf(war)] = war with { Campaign = campaign with { Site = pier with { WorkDays = works } } };
                    report = report with { Disruption = severity };
                }
                if (force.DeploymentSupply is { } supply &&
                    supply.At(contact.Warehouse ?? region) is { Warehouse: { } warehouse } row)
                {
                    var (depot, lost) = RaidStores(warehouse, contact.Target, region, date, severity, contact.Shipment);
                    force = force with
                    {
                        DeploymentSupply = supply with
                        { Regions = supply.Regions.Replace(row, row with { Warehouse = depot }) }
                    };
                    report = report with { Supplies = lost };
                }
            }
            forces[index[target]] = force;
            records ??= history.ToBuilder();
            records[i] = raid with { Mission = report };
        }
        return state with
        {
            Defense = forces.DrainToImmutable(),
            Disputes = wars.DrainToImmutable(),
            StrategicHistory = records?.DrainToImmutable() ?? history
        };

        void Aircrew(string actor, string war, string incident)
        {
            foreach (var loss in forces[index[actor]].AircraftLosses ?? [])
                if (loss.IncidentId == incident)
                    claims.Add(new(war, actor, MilitaryBranch.Air, loss.Count * (loss.Type == EquipmentType.Bombers ? 4 : 1),
                        .45, Aircraft: loss.Count, Cause: "air combat"));
        }
    }
}
