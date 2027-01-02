using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    internal static double EquipmentShare(IEnumerable<ArmyFormation> units, int count) =>
        Unit(1 - units.Where(g => g.Branch == MilitaryBranch.Land && g.Mission?.Lift is { Arrived: true })
            .Sum(g => g.Personnel * (g.Mission!.Lift!.Equipped ? g.Mission.Lift.CargoLossShare : 1)) / Math.Max(1, count));

    internal static double Stock(double prior, double deliveries, double demand, double days) =>
        Unit(prior + (deliveries - demand) / days);

    private static (double Coverage, double Fatigue) Readiness(DefenseState force, BattleState battle, MovementDay day, ArmyFormation[]? here = null)
    {
        var people = 0;
        var awayCount = 0;
        double fatigue = 0;
        here ??= Present(force, battle, day);
        var width = here.Length >= 8 ? Math.Min(64, here.Length) : 0;
        Span<double> numbers = stackalloc double[width];
        Span<double> tiredness = stackalloc double[width];
        int n = 0;
        foreach (var unit in here)
        {
            if (unit.Branch != MilitaryBranch.Land) continue;
            people = checked(people + unit.Personnel);
            if (DeploymentLogistics.IsAway(unit)) awayCount += unit.Personnel;
            if (width == 0) fatigue += unit.Personnel * unit.Fatigue;
            else
            {
                numbers[n] = unit.Personnel;
                tiredness[n++] = unit.Fatigue;
                if (n != width) continue;
                NumericBatch.Product(numbers, tiredness, tiredness);
                foreach (var value in tiredness) fatigue += value;
                n = 0;
            }
        }
        for (int i = 0; i < n; i++) fatigue += numbers[i] * tiredness[i];
        people = Math.Max(1, people);
        var tired = fatigue / (100d * people);
        var away = awayCount / (double)people;
        // Regional transport losses already limit the funded deployment coverage.
        var local = day.SupplyCapacity(battle.RegionId);
        var deployed = force.DeploymentSupply?.At(battle.RegionId)?.Coverage ?? local;
        var flow = local <= 0 ? 0 : (1 - away) * local + away * deployed;
        return (flow, tired);
    }

    private static ArmyFormation[] Present(DefenseState force, BattleState battle, MovementDay day)
    {
        var key = (force.CountryId, battle.Id, battle.RegionId);
        if (day.Present.TryGetValue(key, out var known) && ReferenceEquals(known.Force, force)) return known.Units;
        var roster = force.Composition?.Formations ?? [];
        var units = roster.Where(g => DeploymentLogistics.PresentAt(g, battle.Id, battle.RegionId)).ToArray();
        day.Present[key] = (force, units);
        return units;
    }

    // Workshop totals apply across the force. Incoming formations belong to
    // one battle, in roster order, including troops on the last leg ashore.
    internal sealed class Reinforcements
    {
        internal readonly WorkshopReport[] Workshops;
        internal readonly Dictionary<string, List<UnitArrival>> Incoming = [];

        internal Reinforcements(string id, DefenseState participant, DateOnly date)
        {
            var queues = (participant.FieldInventory ?? []).SelectMany(r => r.Workshops ?? [])
                .Concat((participant.EquipmentPurchases ?? []).SelectMany(p => p.FieldLoss?.Workshops ?? []))
                .Concat(participant.SupportWork ?? []);
            Workshops = [.. queues.Where(w => w.Repairs > 0).GroupBy(w => w.Role)
                .Select(shop => new WorkshopReport(id, shop.Key, shop.Sum(w => w.Repairs)))];
            foreach (var g in participant.Composition?.Formations ?? [])
            {
                if (g.Branch != MilitaryBranch.Land || g.Mission is not { } m || g.Personnel <= 0 ||
                    m.Lift?.Returning == true || g.Movement == null && m.Lift is not { Arrived: false }) continue;
                var battle = m.Lift?.LandingBattle ?? m.BattleId;
                if (!Incoming.TryGetValue(battle, out var units)) Incoming[battle] = units = [];
                var eta = DeploymentLogistics.IncomingDays(g, date);
                units.Add(new(id, g.Id, 0, g.Personnel, 0, m.Lift?.Mode ?? "land", eta, 0));
            }
        }
    }

    // Equipment shares are bounded by the country's already allocated commitments.
    // Use whole pieces and credit only formations physically at the battle or its support base.
    internal static double FieldIntelligence(IntelligenceService? service, string opponent, DateOnly date)
    {
        if (service == null) return 0;
        var best = 0;
        foreach (var report in service.Reports)
            if (report.Subject == opponent && date.DayNumber - report.On.DayNumber is >= 0 and <= 14 &&
                (report.Concerned == service.CountryId || report.Treaty != null))
                best = Math.Max(best, report.Confidence);
        return best / 100d;
    }

    private static bool Participates(BattleParticipation[] side, string country)
    {
        foreach (var member in side)
            if (member.CountryId == country) return true;
        return false;
    }

    // Raids follow ground combat. Count each battery's fire on the next report,
    // even if a ceasefire intervened or the attacking ally has no troops here.
    internal static (int Left, int Right) DefensiveFire(DisputeState war, BattleState battle, DateOnly date,
        ImmutableArray<StrategicIncidentRecord> history)
    {
        if (battle.Line is not { } line || line.Left.AirDefenceSystems == 0 && line.Right.AirDefenceSystems == 0)
            return default;

        int left = 0, right = 0;
        for (var i = history.Length - 1; i >= 0; i--)
        {
            var record = history[i];
            var incident = record.Incident;
            if (incident.On < line.On) break;
            if (incident.On >= date || incident.DisputeId != war.Id || incident.RegionId != battle.RegionId ||
                (record.AirRaid ?? record.MissileFlight)?.Engagements is not { Length: > 0 } engagements) continue;

            var contact = record.Mission?.Contact;
            // Older saves also use the destination region for a ship's own screen.
            if (contact != null && AirCampaignCalendar.Maritime(contact.Target)) continue;
            var defender = contact == null ? null : war.SideOf(contact.Enemy);
            if (defender == null && war.SideOf(incident.CountryId) is { } attacker)
                defender = attacker == war.SideA ? war.SideB : war.SideA;
            if (defender == null) continue;

            foreach (var shot in engagements)
            {
                if (shot.Source != InterceptionSource.AirDefense || shot.Shipborne || shot.RegionId != battle.RegionId) continue;
                if (defender == war.SideA && line.Left.AirDefenceSystems > 0) left = checked(left + shot.Attempts);
                if (defender == war.SideB && line.Right.AirDefenceSystems > 0) right = checked(right + shot.Attempts);
            }
        }
        return (left, right);
    }

    // A missed convoy does not immediately exhaust a formation's carried
    // rounds. Prolonged rationing and low remaining fire stocks compound it.
    internal static double AmmunitionStrain(int shortageDays, double fill, double reserve)
    {
        var duration = Unit((shortageDays - 1) / 7d);
        var scarcity = Unit(1 - fill);
        return duration * (.25 + .75 * scarcity) * (.2 + .8 * Unit(1 - reserve / .65));
    }

    private FieldForce Force(DisputeState war, BattleState battle, ConflictSide flank, FieldForce? old, BattleParticipation[] side,
        IReadOnlyDictionary<string, DefenseState> forces, MovementDay day, SecurityState security, DateOnly date,
        double width, double intensity, double weather, bool domestic, bool coastal, string? posture, Ground ground, int attempts,
        out double strain)
    {
        var commander = flank == ConflictSide.A ? battle.LocalParties?.SideA ?? war.SideA : battle.LocalParties?.SideB ?? war.SideB;
        var directive = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, commander, true)?.Limits?.Directive;
        var leadership = forces.GetValueOrDefault(commander)?.Sustainment?.Officers ?? .6;
        var contributions = ImmutableArray.CreateBuilder<(string, int, int, int)>();
        var lots = new List<FieldLot>(old?.Report?.Lots.Length ?? 0);
        var units = new List<UnitArrival>(old?.Report?.Units.Length ?? 0);
        var priorLots = old?.Report is { Lots.Length: >= 64 } reportBefore ? new PriorLots(reportBefore) : null;
        double armed = 0, fpv = 0, electronics = 0;
        var years = fieldTuning?.Invoke(date).AirTechnologyYearOffset ?? 0;
        var era = date.AddYears(years);
        var committed = 0;
        var vehicles = 0;
        var aircraft = 0;
        var guns = 0;
        var ships = 0;
        double coordination = 0, airControl = 0, commandLoss = 0, rifleShortage = 0, assistance = 0;
        var shortages = new HeavyRounds();
        var missingRounds = default(AmmunitionLoad);
        double missingFuel = 0, missingAmmo = 0, missingParts = 0, rationing = 0;
        double delivery = 0, training = 0, intel = 0, health = 0, distance = 0, resupply = 0;
        int paths = 0, cut = 0, delay = 0, largest = 0;
        string[]? route = null;
        double veterans = 0, digitalSupport = 0, unmanned = 0, suppressed = 0;
        var mobile = 0;
        var mobileLevel = 0;
        double congestion = 0;
        foreach (var member in side)
        {
            var id = member.CountryId;
            var count = member.DeployedPersonnel ?? Math.Max(1, (int)(25000 * member.AllocatedShare));
            committed += count;
            if (!forces.TryGetValue(id, out var force) || member.ActorName != null)
            {
                delivery += .52 * count;
                training += .35 * count;
                health += .25 * count;
                intel += .35 * count;
                paths = Math.Max(1, paths);
                continue;
            }
            var here = Present(force, battle, day);
            var landed = false;
            var flown = false;
            var air = false;
            var sailors = 0;
            foreach (var formation in here)
            {
                landed |= formation.Mission?.Lift is { Arrived: true, Mode: "port" };
                flown |= formation.Mission?.Lift is { Arrived: true, Mode: "airport" };
                air |= StrikeOperations.ReadyAircrew(formation, date);
                if (coastal) sailors += NavalReadiness.CombatCrew(force, formation, date);
            }
            var command = force.Command;
            var sector = AirBalance.At(force, battle.RegionId);
            airControl += count * (sector?.Control ?? 0);
            if (command != null)
            {
                coordination += count * CampaignCommand.Coordination(command, battle.Id, date);
                commandLoss += count * ((1 - command.LocalCommand) * .18 + .24 * (sector?.Interference ?? 0));
            }
            if (force.Sustainment is { } book)
            {
                var home = owners.GetValueOrDefault(battle.RegionId) == id;
                var share = member.AllocatedShare;
                var kits = (home ? book.RestrictedKits : 0) + book.ReserveKits;
                assistance += Math.Min(count, share * (kits + 2 * book.Volunteers));
                var cover = book.Capacity?.Coverage ?? new HeavyRounds(book.ShellCoverage, book.ShellCoverage, book.ShellCoverage);
                shortages = shortages.Add(new HeavyRounds(1 - cover.Tank, 1 - cover.Tube, 1 - cover.Rocket).Scale(count));
                missingFuel += count * (1 - book.FuelCoverage);
                missingParts += count * (1 - book.PartsCoverage * book.Compatibility);
                rifleShortage += Math.Max(0, count * (1 - book.RifleCoverage) - kits * share);
            }
            var items = day.Inventory?.GetValueOrDefault(id) ?? EquipmentRoster.DetailedAt(scenario.Security!, id, date, force)
                .Concat(EquipmentRoster.PurchasesAt(force, date)).ToArray();
            // PresentAt can include a crew still listed at a lost base.
            // Check the actual runway once for the local air contingent.
            var airService = air && routes.CanUseAirfield(id, battle.RegionId, date, day.Controllers, null, day.Security)
                ? StrikeOperations.Availability(force, battle.RegionId, date) : 0;
            if (force.Sustainment is { } flyers)
                airService *= flyers.Pilots * flyers.AirCoverage * flyers.FuelCoverage;
            // Landing vessels add lift, but only surface combatants can provide the escort screen.
            var sea = sailors >= StrikeOperations.CombatantCrew;
            var fleet = sea ? day.Fleet(force) : default;
            var vessels = sea ? Math.Min(sailors / StrikeOperations.CombatantCrew,
                (int)Math.Floor(fleet.Combatants * member.AllocatedShare *
                    fleet.Ships.Availability * (.68 + .32 * fleet.Ships.Power))) : 0;
            var start = lots.Count;
            var troops = Issue(force, battle, member, items, here, ground, date, old?.Report, lots, units, old?.Delivery ?? 1, airService,
                stock: scenario.Security!.EquipmentEstimates?.GetValueOrDefault(id), day: day, priorLots: priorLots,
                transport: !domestic && (landed || flown) ? this : null);
            veterans += count * troops.Experience;
            // Lots here belong to this region and battle. Do not mix in freight
            // that will only become available after today's engagements.
            int planes = 0, armour = 0, artillery = 0, systems = 0, transports = 0;
            checked
            {
                for (var i = start; i < lots.Count; i++)
                {
                    var lot = lots[i];
                    if (lot.Ready == 0) continue;
                    var type = lot.Type;
                    var category = type is { } known ? EquipmentRoster.CategoryOf(known) : null;
                    if (type is EquipmentType.Fighters or EquipmentType.Bombers or EquipmentType.AttackHelicopters) planes += lot.Ready;
                    if (category is EquipmentCategory.Tanks or EquipmentCategory.ArmoredVehicles) armour += lot.Ready;
                    if (category == EquipmentCategory.Artillery) artillery += lot.Ready;
                    if (lot.Role == "MobileDefence") systems += lot.Ready;
                    if (AircraftMix.Transport(type)) transports += lot.Ready;
                }
            }
            contributions.Add((id, artillery, armour, planes));
            vehicles += armour;
            guns += artillery;
            mobile += systems;
            mobileLevel += systems * (int)Math.Clamp(.6 * member.Readiness, 1, 60);
            aircraft += planes;
            ships += vessels;
            var supply = domestic ? new LandSupply(1, 0, .8, false, false) : day.Supplies[(battle.Id, id)];
            var support = 0d;
            var transport = Unit(transports / 8d);
            health += count * transport * .09;
            if (!domestic && !day.Blocked(battle.RegionId))
            {
                var seaPower = Unit(vessels / 3d);
                var airPower = Unit(planes / 10d);
                var lift = troops.Lift;
                support = (.42 + .23 * seaPower) * lift.SeaDelivery;
                if (coastal && supply.Access) support += (1 - lift.BySea) * .65 * seaPower;
                // Blockade acts on the maritime leg only, before updating stocks.
                var enemy = flank == ConflictSide.A ? battle.Line?.Right : battle.Line?.Left;
                support *= 1 - .55 * Unit((enemy?.Sea ?? 0) - (old?.Escort ?? 0));
                support += (.25 + .12 * transport) * lift.AirDelivery;
                if (airfields.Contains(battle.RegionId) && supply.Access) support += (1 - lift.ByAir) * .18 * airPower;
            }
            if (supply.CutOff) cut += count;
            if (supply.Route != null && count > largest)
            {
                route = supply.Route;
                largest = count;
                delay = supply.Delay;
            }
            congestion += count * supply.Congestion;
            paths = Math.Max(paths, supply.Routes);
            distance += supply.Km * count;
            var (flow, tired) = domestic ? Readiness(force, battle, day, here) : (supply.Coverage, supply.Fatigue);
            var industrial = force.Stores?.Availability ?? 1;
            var district = force.DeploymentSupply?.At(battle.RegionId);
            var depot = district?.Warehouse;
            var engineers = old?.Report?.Engineers ?? 0;
            var overload = Unit(supply.Congestion) * Unit(count / 30000d) * (1 - .6 * engineers);
            var delivered = Unit(supply.Capacity + support) * flow * industrial * (1 - .22 * overload);
            if (battle.Line is { } heldLine) delivered *= Corridor(heldLine, flank == ConflictSide.A);
            delivered *= ForwardSupply.Efficiency(force.Depot(battle.RegionId));
            if (depot != null)
            {
                var deployed = troops.Away;
                var buffer = CampaignModel.CargoCoverage(depot.Stock, depot.Demand);
                if (depot.Demand.Tons > 0 && deployed > 0)
                {
                    var share = deployed / (double)count;
                    delivered = delivered * (1 - share) + share * Math.Max(Math.Min(delivered, depot.Coverage), buffer * .75);
                    double Shortage(double used, double need) => need > 0 ? deployed * Unit(1 - used / need) : 0;
                    missingFuel += Shortage(depot.Used.Fuel, depot.Demand.Fuel);
                    if (depot.Demand.Rounds.Tons > 0)
                    {
                        var ratio = AmmunitionLedger.Shares(depot.Used.Rounds, depot.Demand.Rounds);
                        missingRounds = missingRounds.Add(new AmmunitionLoad(1, 1, 1, 1, 1).Minus(ratio).Scale(deployed));
                        if (district?.Facility is { ShortageDays: > 1 } facility)
                            rationing += deployed * AmmunitionStrain(facility.ShortageDays,
                                depot.Used.Ammunition / depot.Demand.Ammunition, old?.Ammunition ?? 1);
                    }
                    else missingAmmo += Shortage(depot.Used.Ammunition, depot.Demand.Ammunition);
                    missingParts += Shortage(depot.Used.Parts, depot.Demand.Parts);
                }
            }
            delivery += count * delivered;
            resupply += count * Unit((force.Stores?.Conversion ?? .3) + .25 * industrial);
            var country = day.Country(id);
            health += count * (country?.Development?.Health ?? .5);
            var cadre = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id)?.OfficerShortage ?? 0;
            var staffing = troops.Staffing;
            var cadreQuality = troops.Quality;
            var instruction = force.Sustainment is { } field ?
                Unit(cadreQuality + (1 - cadreQuality) * field.Training) * (.78 + .22 * field.Officers) : cadreQuality;
            instruction *= .7 + .3 * (force.Sustainment?.Capacity?.GroundTraining ?? 1);
            training += count * instruction * (.65 + .35 * staffing) * (1 - .45 * cadre) * Unit(member.Readiness / 100 * (1 - .4 * tired) * (1 - .4 * force.MobilizedPersonnel / Math.Max(1d, force.ActivePersonnel ?? count)));
            var service = IntelligenceCalendar.Service(security, id);
            var opponent = member.Side == ConflictSide.A ? battle.LocalParties?.SideB ?? war.SideB :
                battle.LocalParties?.SideA ?? war.SideA;
            var reports = FieldIntelligence(service, opponent, date);
            var digital = Electronics(planes, member.Readiness, country?.Development?.Milestones.Length ?? 0);
            digitalSupport += count * Unit(digital);
            var capability = AirCapabilities.For(force, era, digital);
            var maturity = Unit((era.Year - 2000) / 25d);
            var learning = .45 + .35 * digital + .2 * (old?.Experience ?? 0);
            unmanned += count * capability.Recon;
            armed += count * Unit((capability.Armed + maturity * digital * .36) * learning);
            fpv += count * Unit((maturity - .55) * 2.2) * learning * (force.Stores?.Availability ?? .5);
            electronics += count * capability.Electronic;
            suppressed += troops.Suppressed;
            intel += count * Unit((service?.MilitaryQuality ?? service?.Quality ?? 30) / 150d + .2 * reports + .18 * digital);
        }

        var workshops = ImmutableArray.CreateBuilder<WorkshopReport>();
        var requests = 0;
        foreach (var assignment in day.Fronts?[battle.Id] ?? [])
        {
            if (assignment.Flank != flank) continue;
            requests += assignment.AidRequested;
            var id = assignment.CountryId;
            if (!forces.TryGetValue(id, out var participant)) continue;
            if (day.Freight.TryGetValue((battle.Id, id), out var inbound))
                inbound.Append(id, old?.Report, priorLots, lots);
            if (!day.Reinforcements.TryGetValue(id, out var entry) ||
                !ReferenceEquals(entry.Force, participant) || entry.On != date)
                day.Reinforcements[id] = entry = (participant, date, new(id, participant, date));
            workshops.AddRange(entry.Data.Workshops);
            if (entry.Data.Incoming.TryGetValue(battle.Id, out var arrivals)) units.AddRange(arrivals);
        }
        var n = Math.Max(1, committed);
        var prepared = 0;
        if (old == null && day.OpeningStores is { } stocks)
        {
            var rival = flank == ConflictSide.A ? battle.LocalParties?.SideB ?? war.SideB : battle.LocalParties?.SideA ?? war.SideA;
            foreach (var member in side)
                if (member.ActorName == null && stocks.TryGetValue(OpeningKey(member.CountryId, rival), out var issue))
                    prepared += issue.For(battle.Id);
        }
        var openingStock = Unit(prepared / (double)n);
        // A truce does not consume combat stocks. Credit rest only on resumption
        // and replenish at the lower of the last and current delivery rates.
        if (old != null && battle.Line is { } last && last.On < date.AddDays(-1))
        {
            var gap = Math.Min(30, date.DayNumber - last.On.DayNumber - 1);
            var replenishment = Math.Min(old.Delivery, delivery / n) * gap;
            old = old with
            {
                Ammunition = Stock(old.Ammunition, replenishment, 0, 9),
                Fuel = Stock(old.Fuel, replenishment, 0, 7),
                Parts = Stock(old.Parts, replenishment, 0, 15),
                Fatigue = Unit(old.Fatigue - .035 * gap),
                Stress = Unit(old.Stress - .015 * gap),
                Rest = Math.Max(0, old.Rest - gap)
            };
        }
        var presence = committed > 0;
        var effort = WarEffort.Pressure(war);
        var development = presence && delivery > 0 && effort > 0
            ? Unit((old?.LogisticsDevelopment ?? 0) + .012 * effort * delivery / n)
            : 0;
        var supplyRatio = Unit(delivery / n * (.7 + .3 * weather) * (1 + .24 * development));
        strain = Unit(rationing / n);
        var isolation = presence && supplyRatio < .2 + (paths == 0 ? .12 * strain : 0) ? (old?.Isolation ?? 0) + 1 : 0;
        if (strain > .35 && posture is "Prepared offensive" or "Offensive preparation" or "Push forward")
            posture = "Resupply";
        var rotated = Unit(units.Sum(g => g.Arrived) / (double)n);
        var experience = Unit((1 - rotated) * (old?.Experience ?? training / n * .5 + veterans / n * .35) + rotated * training / n * .4 +
            intensity * .0018 - .0003);
        var supportPersonnel = effort > 0 ? (int)(committed * (.14 + .09 * (1 - supplyRatio))) : 0;
        var depthFactor = Unit((battle.ActiveDays - 60) / 120d) * effort * supplyRatio;
        var capacity = CampaignModel.ContactCapacity(width, depthFactor, effort, supplyRatio, training / n, CampaignTuning.Default);
        if (!domestic && !Limited(war, battle) && effort >= .6)
        {
            var region = regions[battle.RegionId];
            var networkScale = CampaignModel.TheatreScale(region.Population, region.AreaKm2, paths, supplyRatio);
            var readyReserve = Math.Min(1, (old?.Report?.ReservePersonnel ?? 0) / Math.Max(1d, capacity));
            var expansion = 1 + .24 * readyReserve * supplyRatio * Math.Clamp((paths - 1) / 3d, 0, 1);
            capacity = (int)Math.Max(100, capacity * networkScale * expansion);
        }
        if (WarEffort.LocalObjective(war)) capacity = Math.Max(100, (int)(capacity * .55));
        var dispersion = effort > 0 ? CampaignModel.Dispersion(width, committed, 0) : 0;
        var echelonRate = effort > 0 && !domestic && !Limited(war, battle) && committed >= 1000
            ? (old is { Stress: > .5 } || old?.Report?.Decision == "Resupply" ? .025 : .09) * supplyRatio : 0;
        var forming = (int)(.32 * units.Sum(g => g.Integrating));
        var engaged = Math.Max(0, Math.Min((int)((committed - supportPersonnel - forming) *
            (1 - Math.Max(dispersion, echelonRate))), capacity));
        var reserve = Unit((committed - supportPersonnel - engaged) / (double)n);
        var echelon = ForcePlanning.Echelon(committed - supportPersonnel - engaged, engaged);
        var conserve = directive?.Preserve == true && experience > .45;
        var rotation = Math.Clamp((old?.Fatigue ?? 0) + (old?.Stress ?? 0) * .5, 0, 1);
        var relief = Math.Min(echelon, (int)(reserve * n * Math.Min(.22 + .13 * rotation, effort * (conserve ? .58 : .42)) * supplyRatio));
        if (isolation == 0 && old is { Fatigue: > .16 } && engaged > 0)
            rotated = Math.Max(rotated, relief / (double)engaged);
        if (presence && isolation == 0 && old?.Fatigue > .45 && supplyRatio > .5)
            rotated = Math.Max(rotated, Math.Min(.18, reserve * effort * supplyRatio));
        var rest = old is { Rest: > 0 } ? old.Rest - 1 : old?.Fatigue >= (conserve ? .69 : .85) && isolation == 0 ? 4 : 0;
        var fatigue = Unit((old?.Fatigue ?? 0) * (1 - rotated) + strain * (.006 + .006 * intensity) + (rest > 0 ? -.11 :
            .014 * intensity + .009 * (1 - supplyRatio) - .009 * reserve - .003 * supplyRatio));
        var days = !presence || rest > 0 ? 0 : (int)Math.Round((old?.LineDays ?? 0) * (1 - rotated)) + 1;
        var newcomers = Unit(units.Sum(g => g.Integrating) / (double)n);
        var trauma = Unit((old?.Trauma ?? 0) * (1 - rotated) * (rest > 0 || !presence ? .94 : .993) +
            (presence ? intensity * (.001 + .002 * fatigue + .001 * strain) : 0));
        var cohesion = Unit(.92 * (old?.Cohesion ?? .7) + .08 * Unit(.34 + .26 * leadership +
            .22 * experience + .18 * supplyRatio - .26 * fatigue - .31 * newcomers - .17 * trauma));
        fatigue = Unit(fatigue + .002 * trauma + .002 * Unit((days - 30) / 60d));
        var stress = Unit(.004 * trauma + .003 * (.7 - cohesion) + .06 * suppressed / n + .97 * (old?.Stress ?? 0) + .022 * fatigue +
            .012 * Math.Min(1, isolation / 10d) + .013 * strain);
        var mutiny = presence && stress > .78 && isolation >= 7 && (old?.Ammunition ?? 1) < .3 &&
            Draw(battle.Id, date, "refusal-" + flank) < .04 * (1 - experience);
        if (mutiny) engaged /= 3;
        var desertion = Unit((mutiny ? .06 : 0) + Math.Max(0, stress - .55) *
            (.025 + .025 * (1 - Unit(training / n))) + (isolation > 15 ? .01 : 0));
        var repair = Math.Min(old?.Damage ?? 0, .018 * supplyRatio * (old?.Parts ?? 1) * (.3 + resupply / n));
        var repairPriority = directive?.Spending switch { "repair" => 1.15, "transport" or "civil" => .9, _ => 1 };
        repair = Math.Min(old?.Damage ?? 0, repairPriority * repair);
        var wear = Unit((old?.Wear ?? 0) * (1 - rotated) + (presence ? .003 * intensity : 0)
            - (rest > 0 ? .022 : .002) * supplyRatio * (old?.Parts ?? 1) * repairPriority);
        var damage = Unit((old?.Damage ?? 0) + (presence ? intensity : 0) * (.004 + .006 * (1 - supplyRatio)) - repair);
        var consumption = rest > 0 ? .25 : intensity * (posture switch
        {
            "Offensive preparation" => .52,
            "Prepared offensive" => 1.28,
            "Conserve" => .42,
            "Probe" => .78,
            "Push forward" or "Break out" => 1.12,
            _ => 1
        });
        var movement = battle.Line is { } previous && previous.On == date.AddDays(-1)
            ? previous.Sectors.Average(s => Math.Abs(s.Momentum)) : 0;
        experience = Unit(experience * (1 - commandLoss / n) + .06 * coordination / n);
        var optics = lots.Sum(l => l.Power * l.Ready) / Math.Max(1, lots.Sum(l => l.Ready));
        var technology = Unit(.6 * digitalSupport / n + .4 * optics);
        var report = Combine(lots, units, ground, old, n, old?.Ammunition ?? .8 + .2 * openingStock,
            Math.Min(supplyRatio, Unit(1 - missingAmmo / n)), consumption, movement, old?.Parts ?? 1,
            experience, technology, Unit(coordination / n), Unit(intel / n), armed / n * weather, fpv / n * weather,
            Math.Clamp(date.DayNumber - (battle.Line?.On.DayNumber ?? date.DayNumber) - 1, 0, 30),
            new HeavyRounds(1, 1, 1).Add(shortages.Scale(-1d / n)),
            new AmmunitionLoad(1, 1, 1, 1, 1).Minus(missingRounds.Scale(1d / n)));
        if (report.Decision is "Resupply" or "Reorganize" && posture is not ("Break out" or "Entrench"))
            posture = report.Decision;
        var ammo = report.Ammunition.Sum(x => x.Balance * x.Used) / Math.Max(.0001, report.Ammunition.Sum(x => x.Used));
        if (consumption == 0) ammo = report.Ammunition[0].Balance;
        var load = lots.Sum(l => l.Ready * (l.Role switch
        {
            "MainBattleTanks" => 2.4,
            "SelfPropelledArtillery" => 1.8,
            "Trucks" => .45,
            "TowedArtillery" => .2,
            _ => 1
        }));
        var fuelDemand = FuelDemand(consumption, movement, (int)load, n) * (1 + .26 * ground.Wear) +
            Unit(load / n * 12) * (.04 + .06 * Unit(distance / n / 1200));
        var fuel = Stock(old?.Fuel ?? .75 + .2 * openingStock, Math.Min(supplyRatio * report.Distribution, Unit(1 - missingFuel / n)), fuelDemand, 7);
        var parts = Stock(old?.Parts ?? .8 + .2 * openingStock, Math.Min(supplyRatio, Unit(1 - missingParts / n)) *
            report.Compatibility, .22 + damage + .24 * consumption + .12 * ground.Wear, 15);
        var working = (1 - .18 * wear) * (.93 + .1 * cohesion) * (1 - damage) * (.45 + .55 * parts);
        var arms = Unit((report.Armour + report.Firepower + .24 * report.Protection + .25 * assistance / n) * working) *
            (1 - .55 * Unit(rifleShortage / n));
        var drones = Unit(unmanned / n + .25 * report.Fpv) * weather * parts;
        var jamming = Unit(.6 * technology + .4 * electronics / n) * intel / n * supplyRatio;
        var recon = Unit(report.Observation * (.6 + .4 * weather) + .18 * drones);
        var leader = side.MaxBy(p => p.DeployedPersonnel ?? 0);
        var doctrine = old?.Doctrine ?? Doctrine(leader == null ? null : forces.GetValueOrDefault(leader.CountryId),
            vehicles, guns, aircraft, n);
        if (leader != null && forces.GetValueOrDefault(leader.CountryId)?.Command is { } policy &&
            (policy.Doctrine == "Combined arms" && aircraft > 0 && vehicles > 0 ||
             policy.Doctrine == "Mobile warfare" && vehicles > 0 ||
             policy.Doctrine == "Artillery support" && guns > 0 || policy.Doctrine == "Defence in depth"))
            doctrine = policy.Doctrine;
        if (old != null && battle.ActiveDays > 10 && old.OffensiveDays > 2 && old.Stress > .35 &&
            report.Decision is "Artillery support" or "Mobile warfare" or "Light infantry") doctrine = report.Decision;
        var night = Unit(.08 + .10 * technology + .14 * optics + .16 * experience + .08 * recon);
        // Fixed installations and mobile systems protect this front together.
        var interceptors = mobile;
        var level = mobileLevel / Math.Max(1, mobile);
        foreach (var site in scenario.Security?.AirDefenses ?? [])
            if (site.RegionId == battle.RegionId && Participates(side, site.CountryId))
            {
                interceptors = checked(interceptors + site.Systems);
                level = Math.Max(level, site.Level);
            }
        var hostile = flank == ConflictSide.A ? battle.Line?.Right : battle.Line?.Left;
        var airDefence = interceptors == 0 ? 0 : Stock(old is { AirDefenceSystems: > 0 } ? old.AirDefence : .8, supplyRatio,
            (hostile?.Sorties ?? 0) * .06 + attempts / (double)interceptors, 8);
        var sortie = working * weather * fuel * report.Ammunition[4].Balance * (.5 + .5 * recon) * (.7 + .3 * report.Coordination);
        return new(committed, engaged, supplyRatio, ammo, fuel, parts, fatigue, experience,
            Unit(aircraft / 20d * (1 + .3 * airControl / n)) * sortie, Unit(ships / 5d) * sortie, recon, arms, damage, repair,
            isolation, rest, paths, distance / n, Unit(health / n * (.45 + .55 * supplyRatio)),
            stress, desertion, aircraft, vehicles, guns, ships)
        {
            LineDays = days, Cohesion = cohesion, Trauma = trauma, Wear = wear,
            Report = report with
            {
                ReservePersonnel = Math.Max(0, committed - engaged - supportPersonnel - forming),
                Requested = requests,
                Workshops = workshops.DrainToImmutable()
            },
            Contributions = contributions.DrainToImmutable(),
            Mutiny = mutiny,
            SupplyRoute = route,
            TravelDays = delay,
            Posture = posture,
            SupportPersonnel = supportPersonnel,
            Rotated = (int)(rotated * engaged),
            LogisticsDevelopment = development,
            OffensiveDays = posture == "Prepared offensive" ? (old?.OffensiveDays ?? 0) + 1 : 0,
            PreparationDays = posture == "Offensive preparation" && supplyRatio >= .26 && isolation == 0
                ? (old?.PreparationDays ?? 0) + 1 : 0,
            Doctrine = presence ? doctrine : null,
            NightShare = presence ? night : 0,
            Drones = drones,
            Jamming = jamming,
            AirDefence = airDefence,
            AirDefenceSystems = interceptors,
            AirDefenceLevel = level,
            Escort = Unit(ships / 6d) * working * fuel,
            Sorties = Math.Min(aircraft, (int)Math.Floor(aircraft * sortie * intensity * .7)),
            CutOffDays = presence && cut == committed ? (old?.CutOffDays ?? 0) + 1 : 0,
            Congestion = congestion / n
        };
    }

    private static double Effect(FieldForce army, FieldForce opponent)
    {
        var joint = Math.Sqrt(army.Equipment * army.Air);
        return 8 * army.Experience + 5 * army.Equipment + 6 * joint + 4 * army.Sea +
            6 * army.Air * (1 - opponent.Air) + 5 * army.Recon * (1 - .45 * opponent.Recon) -
            13 * army.Fatigue - 7 * army.Stress - 16 * (1 - army.Ammunition) -
            8 * (1 - army.Fuel) - Math.Min(18, army.Isolation * .8) - (army.Rest > 0 ? 7 : 0);
    }

    internal static ContactSector Shift(ContactSector prior, double motion, double pressure, double intensity,
        double buildA, double buildB)
    {
        var start = (1 + prior.A - prior.B) / 2;
        var centre = Unit(start + motion / 100);
        var moved = (centre - start) * 100;
        var margin = Math.Min(.45 * Math.Min(centre, 1 - centre), .004 + .026 * intensity);
        var breach = Math.Min(1, Math.Abs(moved) / 3);
        var a = prior.WorksA * (1 - (pressure < 0 ? .23 : .12) * breach);
        var b = prior.WorksB * (1 - (pressure > 0 ? .23 : .12) * breach);
        return new(centre - margin, 1 - centre - margin, Unit(a + buildA * (1 - breach)), Unit(b + buildB * (1 - breach)))
        {
            Momentum = Math.Round(.55 * prior.Momentum + .45 * Math.Clamp(moved / 2, -1, 1), 4)
        };
    }


    private static bool CanAdvanceAlone(DisputeState war, BattleState battle, ConflictSide side)
    {
        if (war.DomesticOpposition != null) return false;
        var home = battle.Administrator == (battle.LocalParties?.SideA ?? war.SideA) ? ConflictSide.A : ConflictSide.B;
        return side != home || battle.Line != null && (battle.Line.Unopposed ||
            (home == ConflictSide.A ? battle.Line.ControlA : battle.Line.ControlB) < .999);
    }

    internal static bool CanEnter(DisputeState war, BattleState battle, ImmutableArray<BattleParticipation> participants,
        IReadOnlyDictionary<string, DefenseState> forces) =>
        participants.Any(p => p.DeployedPersonnel > 0 && CanAdvanceAlone(war, battle, p.Side) &&
            forces.GetValueOrDefault(p.CountryId)?.Composition?.Formations?.Any(g =>
                g.Branch == MilitaryBranch.Land && g.Personnel > 0 &&
                DeploymentLogistics.PresentAt(g, battle.Id, battle.RegionId)) == true);

    internal static bool HasAction(DisputeState war, BattleState battle, FieldFront line)
    {
        // A patrol ahead of a larger column waits for a squad before
        // attacking. Never suspend a defence or abandon an existing foothold.
        // A crossing between the two principals omits the redundant local pair.
        var homeA = battle.Administrator == (battle.LocalParties?.SideA ?? war.SideA);
        if (!line.LimitedTheatre && war is { Initiator: not null, DomesticOpposition: null } &&
            (homeA || battle.Administrator == (battle.LocalParties?.SideB ?? war.SideB)))
        {
            var column = homeA ? line.Right : line.Left;
            if (column is { Committed: > 0 and < CampaignModel.SquadSize, Report: { } report } &&
                (battle.Line == null || (homeA ? battle.Line.ControlA : battle.Line.ControlB) >= .999))
            {
                var missing = CampaignModel.SquadSize - column.Committed;
                foreach (var unit in report.Units)
                {
                    missing -= unit.Incoming;
                    if (missing <= 0) return false;
                }
            }
        }
        return line.Left.Engaged > 0 && line.Right.Engaged > 0 ||
            line.Left.Engaged > 0 && CanAdvanceAlone(war, battle, ConflictSide.A) ||
            line.Right.Engaged > 0 && CanAdvanceAlone(war, battle, ConflictSide.B);
    }

    // All fronts resolve against the same completed day. A suspended front
    // retains its last report and score, sometimes for months.
    internal static double NeighbourPressure(ImmutableArray<BattleState> battles, IEnumerable<string> adjacent,
        DateOnly date)
    {
        if (date == DateOnly.MinValue) return 0;
        var previous = date.AddDays(-1);
        var sum = 0d;
        var count = 0;
        foreach (var other in battles)
        {
            if (other.ClosedOn != null || other.CeasefireUntil != null || other.Suspended ||
                other.Line is not { } line || !adjacent.Contains(other.RegionId) || !line.FoughtOn(previous)) continue;
            sum += other.Score / 100d;
            count++;
        }
        return count == 0 ? 0 : 3 * (sum / count);
    }

    internal (FieldFront Line, BattleCalculation Calculation) Advance(DisputeState war, BattleState battle,
        ImmutableArray<BattleParticipation> participants, IReadOnlyDictionary<string, DefenseState> forces,
        MovementDay day, SecurityState security, DateOnly date, BattleCalculation basic)
    {
        var combatTimer = SettlementTimer.Detailed();
        var region = regions[battle.RegionId];
        var terrain = scenario.History?.Terrain.GetValueOrDefault(region.Id);
        var limited = Limited(war, battle);
        var area = Math.Max(.01, region.AreaKm2);
        var density = Unit(Math.Log10(1 + region.Population / area) / 3);
        var depth = Math.Clamp(Math.Sqrt(area), limited ? .25 : 6, 480);
        var urban = Unit(region.OpeningUrban ?? density);
        var rough = Unit(.6 * (terrain?.RuggedShare ?? 0) + .4 * (terrain?.HighlandShare ?? 0) +
            .3 * (terrain?.LandCover?.GetValueOrDefault("Water") ?? 0));
        var season = Math.Cos(2 * Math.PI * (date.DayOfYear - 15) / 365.25) * region.Latitude / 90;
        var week = date.AddDays(-(date.DayNumber % 7));
        var weather = Math.Clamp(1 - .42 * Math.Max(0, season) - .32 * Draw(region.Id, week, "conditions"), .3, 1);
        var atlas = scenario.History?.PhysicalAtlas?.Regions.GetValueOrDefault(region.Id);
        double Cover(string key) => atlas?.LandCover?.Shares.GetValueOrDefault(key) ?? 0;
        weather = TheatreEngineering.Weather(atlas, date.Month, region.Latitude, Draw(region.Id, week, "rain"), weather);
        rough = Unit(rough + .24 * Cover("Forest") + .15 * Cover("Wetland vegetation"));
        var scars = battle.Line?.Damage ?? 0;
        if (battle.Line == null && battle.PreviousBattleId is { } predecessor &&
            war.Battles.FirstOrDefault(b => b.Id == predecessor && b.RegionId == battle.RegionId)
                is { Line: { } former, ClosedOn: { } ended })
            scars = former.Damage * Math.Exp(-Math.Max(0, date.DayNumber - ended.DayNumber) / 730d);
        var ground = new Ground(urban, rough, Cover("Forest"), Unit(Cover("Wetland vegetation") + .55 * (1 - weather)),
            Cover("Bare ground"), Math.Max(0, season), scars, Cover("Water"));
        if (fieldTuning?.Invoke(date).TerrainTrial is { } trial)
        {
            urban = trial == "open" ? .05 : .72;
            rough = trial == "open" ? .04 : .75;
            ground = ground with { Urban = urban, Rough = rough, Forest = trial == "open" ? .02 : .45 };
        }
        combatTimer.Next("field.preparation");
        var width = Math.Clamp(depth * (1 - .42 * rough) * (.8 + .2 * weather), limited ? .25 : 4, 240);
        var prior = battle.Line;
        var localA = battle.LocalParties?.SideA ?? war.SideA;
        var localB = battle.LocalParties?.SideB ?? war.SideB;
        var homeA = battle.Administrator == localA;
        var domestic = war.DomesticOpposition != null;
        var coast = ports.Contains(region.Id) || network.LandingCoasts?.ContainsKey(region.Id) == true;
        var island = coast && !domestic && !limited && !land.Contains(region.Id) && area < 25_000;
        var opposed = participants.Any(p => p.Side == ConflictSide.A) && participants.Any(p => p.Side == ConflictSide.B);
        // Local guards delay seizure even before an organised ground formation
        // arrives. They cannot attack, capture territory or be spent as infantry.
        var protection = 0d;
        if (!domestic && !limited && owners[region.Id] == battle.Administrator &&
            forces.TryGetValue(battle.Administrator, out var host))
        {
            var personnel = (host.Composition?.Formations ?? []).Where(g => g.RegionId == region.Id &&
                g.Movement == null && g.Mission == null && g.Branch is MilitaryBranch.Navy or MilitaryBranch.Air)
                .Sum(g => g.Personnel);
            var police = day.Country(host.CountryId)?.Safety?.PoliceFte ?? 0;
            var residents = scenario.Countries.First(c => c.Id == host.CountryId).Regions.Sum(r => r.Population);
            var local = police * region.Population / Math.Max(1, residents);
            var enclave = !land[region.Id].Any(n => owners[n] == host.CountryId);
            protection = Math.Min(.82, (Math.Min(1800, .08 * personnel) + Math.Min(500, local * .12) +
                (personnel > 0 ? 80 : 0)) / (enclave ? 1600 : 2400));
        }
        var campaign = opposed && !limited && WarEffort.Pressure(war) >= .6;
        var intensity = WarEffort.Tempo(battle, opposed, campaign, homeA, out var push, out var preparing);
        if (!limited)
        {
            var invader = homeA ? localB : localA;
            var boundary = domestic ? 0 : borders[region.Id].Where(x =>
                day.Controllers.GetValueOrDefault(x.Neighbour, owners[x.Neighbour]) == invader &&
                !day.Blocked(x.Neighbour)).Sum(x => x.Km);
            var mass = prior == null ? 0 : Math.Min(prior.Left.Committed, prior.Right.Committed);
            var extension = campaign && prior != null ? Math.Min(.25, mass / 300000d) *
                Math.Min(prior.Left.Delivery, prior.Right.Delivery) * Math.Clamp(battle.ActiveDays / 60d, 0, 1) : 0;
            width = ContactLength(prior, Frontage(width * (1 + extension), boundary, battle.ActiveDays, rough, WarEffort.Pressure(war)), depth);
        }
        // A contested landing starts around a beachhead, not across the whole island.
        if (island && opposed) width = Math.Min(width, 10 + Math.Sqrt(battle.ActiveDays) * 3);
        var defending = homeA ? prior?.Left : prior?.Right;
        var character = war.Chronicle?.Strategy?.Character ?? WarCharacter.None;
        if (opposed && !limited && (character & WarCharacter.Attrition) != 0 && prior != null)
        {
            var exchange = Math.Min(prior.Left.Ammunition, prior.Right.Ammunition) *
                Math.Min(prior.Left.Delivery, prior.Right.Delivery);
            intensity = Unit(intensity + .12 * exchange * (1 - intensity));
        }
        var counter = campaign && battle.ActiveDays >= 60 && prior != null &&
            (homeA ? prior.ControlB : prior.ControlA) > .08 && !push &&
            defending is { Isolation: 0, Rest: 0, Engaged: > 0, Fatigue: < .7, Delivery: >= .4 };
        var counterPush = counter && WarEffort.Offensive(defending, battle.ActiveDays, false);
        if (counterPush) intensity = Math.Max(intensity, .55 + .3 * defending!.Delivery);
        if (!domestic && forces.GetValueOrDefault(homeA ? localB : localA)?.Council is { } staff)
        {
            if (GeneralStaff.Holding(staff, date)) push = preparing = false;
            if (!counterPush) intensity = Unit(intensity * GeneralStaff.Tempo(staff, date));
        }
        var batteries = DefensiveFire(war, battle, date, security.StrategicHistory ?? []);
        FieldForce Build(ConflictSide side, out double strain)
        {
            var members = participants.Where(p => p.Side == side).ToArray();
            var left = side == ConflictSide.A;
            var cutOff = prior?.Side(side).CutOffDays > 0 || prior?.Sectors.Any(s => left ? s.PocketA > 0 : s.PocketB > 0) == true;
            var posture = Posture(prior?.Side(side), left == homeA, cutOff, members.Length > 0, battle.ActiveDays);
            if (left != homeA && !cutOff && (push || preparing))
                posture = push ? "Prepared offensive" : "Offensive preparation";
            if (left == homeA && counter && !cutOff)
                posture = counterPush ? "Prepared offensive" : "Offensive preparation";
            return Force(war, battle, side, prior?.Side(side), members, forces, day, security, date, width, intensity,
                weather, domestic, coast, posture, ground, left ? batteries.Left : batteries.Right, out strain);
        }
        var a = Build(ConflictSide.A, out var strainA);
        var b = Build(ConflictSide.B, out var strainB);
        if (opposed && a.Engaged > 0 && b.Engaged > 0 && war.DomesticOpposition == null)
        {
            a = AntiTank(a, b, ConflictSide.A);
            b = AntiTank(b, a, ConflictSide.B);
        }
        // Reservation happens in deterministic front resolution, after parallel planning.
        FieldForce AntiTank(FieldForce own, FieldForce enemy, ConflictSide side)
        {
            if (own.Report is not { } report || enemy.Report is not { Armour: > 0 } threat) return own;
            var requested = 0;
            var effective = 0d;
            foreach (var member in participants)
            {
                if (member.Side != side || !forces.TryGetValue(member.CountryId, out var participant) ||
                    participant.Conventional is not { } book) continue;
                var local = report.Units.Where(u => u.Country == member.CountryId).Sum(u => u.Present);
                var share = Math.Min(own.Engaged, local) * intensity * Math.Min(1, 4 * threat.Armour) * .00048;
                var qty = (int)(share + RandomEventCalendar.Sample(scenario.EventSeed, date, battle.Id, member.CountryId));
                if (qty <= 0) continue;
                var bin = book[MissileKind.AntiTank];
                var orders = day.AntiTankIssues ??= new(StringComparer.Ordinal);
                var issuing = orders.GetValueOrDefault(member.CountryId) ?? forces[member.CountryId];
                var available = MissileLogistics.Available(issuing, MissileKind.AntiTank, region.Id);
                orders[member.CountryId] = MissileLogistics.Spend(issuing, MissileKind.AntiTank, qty, region.Id);
                effective += Math.Min(qty, available) * (.68 + .004 * bin.Grade);
                requested += qty;
            }
            return requested == 0 ? own : own with
            {
                Report = report with
                { AntiTank = Unit(report.AntiTank * (.60 + .43 * effective / requested)) }
            };
        }
        (a, b) = Coordinate(a, b);
        var commandA = forces.GetValueOrDefault(localA);
        var commandB = forces.GetValueOrDefault(localB);
        a = Direct(war, battle, a, commandA, commandB, true, homeA, date);
        b = Direct(war, battle, b, commandB, commandA, false, !homeA, date);
        // A small contingent can be entirely in support or still forming.
        // Its orders remain in force, but it cannot contest the line yet.
        if (a.Engaged == 0 || b.Engaged == 0)
        {
            opposed = false;
            intensity = a.Engaged == 0 && b.Engaged == 0 ? 0 : Math.Min(intensity, Intensity(battle, false));
        }
        var engineering = TheatreEngineering.Advance(prior?.Works, a, b, Cover("Water"), Cover("Wetland vegetation"),
            intensity, weather, opposed);
        if (a.Rest > 0 || b.Rest > 0) intensity *= .55;
        if (!limited && prior != null && opposed && battle.ActiveDays % 14 == 0 &&
            prior.Sectors.Length is > 0 and <= 12 && width >= prior.Sectors.Length * 20 &&
            Math.Min(a.Engaged, b.Engaged) >= prior.Sectors.Length * 1800)
            prior = prior with { Sectors = Subdivide(prior.Sectors) };
        var count = prior?.Sectors.Length ?? Math.Clamp((int)(3 + width / 32 + density * 2), 3, 16);
        var prepared = .1 + .2 * urban;
        if (prior == null && !domestic && forces.GetValueOrDefault(battle.Administrator)?.AssemblyFor(homeA ? localB : localA)
            is { Works: > 0 } defences && defences.Sites.Contains(region.Id)) prepared += defences.Works;
        var initial = homeA ? new ContactSector(1, 0, prepared, 0) : new ContactSector(0, 1, 0, prepared);
        // A contested part of a region can already be split when the first contact occurs.
        if (prior == null && war.Initiator != null && !domestic &&
            ConflictArea.ByPair[BilateralDiplomacy.Key(localA, localB)]
                .FirstOrDefault(r => r.Region == region.Id) is { OpeningControl: { } opening } claim)
        {
            var control = security.Geopolitics?.Areas.FirstOrDefault(r => r.Region == region.Id &&
                r.First == claim.First && r.Second == claim.Second)?.FirstControl ?? opening;
            var share = Unit((claim.First == localA ? control : 100 - control) / 100);
            initial = new(share, 1 - share, prepared * share, prepared * (1 - share));
        }
        var defence = (homeA ? 1 : -1) * (1 + 2 * rough + 2 * urban);
        // Initial local concentration wanes once the defence has time to reorganize.
        var offensive = homeA ? b : a;
        var initiative = (homeA ? -1 : 1) * Math.Max(0, 1 - battle.ActiveDays / 28d) *
            (5 + 6 * offensive.Recon + 5 * offensive.Fuel) * Unit(offensive.Engaged / (width * 24));
        if (push && offensive.Posture != "Resupply")
            initiative += (homeA ? -1 : 1) * (4 + 8 * offensive.Recon) * offensive.Ammunition;
        if (campaign) initiative += 6 * (a.Air - b.Air);
        if (opposed)
            initiative += CampaignCommand.Feint(forces.GetValueOrDefault(localA)?.Command, war, battle, a, b, date) * (1 - b.Recon) -
                CampaignCommand.Feint(forces.GetValueOrDefault(localB)?.Command, war, battle, a, b, date) * (1 - a.Recon);
        var relief = 6 * (Unit((a.Committed - a.Engaged) / (width * 120)) -
            Unit((b.Committed - b.Engaged) / (width * 120)));
        relief += NeighbourPressure(war.Battles, land[region.Id], date);
        var powerA = Math.Sqrt(a.Engaged);
        var powerB = Math.Sqrt(b.Engaged);
        var calc = basic with
        {
            Equipment = LocalComparison(a, b, basic),
            Morale = basic.Morale + 3 * (strainB - strainA),
            Participation = 52 * (powerA - powerB) / Math.Max(1, powerA + powerB),
            FieldAdjustment = Effect(a, b) - Effect(b, a) + JointEffect(a, b, urban) - JointEffect(b, a, urban) + defence + initiative + relief +
                DoctrineEffect(a, rough, urban, homeA) - DoctrineEffect(b, rough, urban, !homeA)
        };
        var signal = opposed ? calc.Difference + calc.Noise : a.Engaged > 0 ? 45 : b.Engaged > 0 ? -45 : 0;
        var mines = Unit((prior?.Mines ?? security.Clearance?.FirstOrDefault(h => h.Region == region.Id)?.Hazard ?? 0) + (opposed ? .003 * intensity : -.005));
        var lanes = ImmutableArray.CreateBuilder<ContactSector>(count);
        // Concentrate the available ground force on one approach. The other
        // sectors give up the same advantage. A new focus needs a review cycle.
        var focus = (int)(Draw(battle.Id, week, "focus") * count) % count;
        if (prior != null && opposed)
        {
            // Maintain an existing foothold across weekly planning cycles.
            var strongest = prior.Sectors.Index().MaxBy(p => homeA ? p.Item.B : p.Item.A);
            var held = homeA ? strongest.Item.B : strongest.Item.A;
            if (held is > .015 and < .95 && offensive.Delivery > .3) focus = strongest.Index;
        }
        // Match only the same opposing sides and the preceding day's reports.
        // Project pressure onto the nearer end of the line, never across sea.
        var origin = homeA ? localB : localA;
        var staging = security.Occupations?.FirstOrDefault(o => o.WarId == (war.ActiveWarId ?? war.Id) &&
            o.Controller == origin && !o.Disrupted && land[region.Id].Contains(o.RegionId));
        var bearing = prior?.Bearing ?? Axis(region, origin, homeA, staging?.RegionId);
        var sites = prior is { Sites.IsDefaultOrEmpty: false } ? prior.Sites :
            Sites(region, bearing, width, depth, urban, rough, engineering.River);
        int Edge(string id)
        {
            var r = regions[id];
            var angle = bearing * Math.PI / 180;
            var east = Math.IEEERemainder(r.Longitude - region.Longitude, 360) * Math.Cos(region.Latitude * Math.PI / 180);
            return (r.Latitude - region.Latitude) * Math.Cos(angle) - east * Math.Sin(angle) < 0 ? 0 : count - 1;
        }
        if (prior == null && staging != null) focus = Edge(staging.RegionId);
        var lateral = new double[count];
        foreach (var other in war.Battles)
        {
            if (other.Id == battle.Id || other.ClosedOn != null || other.Line is not { } adjacent ||
                adjacent.On != date.AddDays(-1) || other.LocalParties != battle.LocalParties ||
                !land[region.Id].Contains(other.RegionId)) continue;
            lateral[Edge(other.RegionId)] += adjacent.Sectors.Average(s => s.Momentum) * 5;
        }
        var concentration = (homeA ? -1 : 1) * (8 + 9 * offensive.Recon + 7 * offensive.Equipment) *
            (offensive.Posture switch { "Conserve" => .2, "Push forward" => 1.3, _ => 1 }) *
            (.3 + .7 * offensive.Ammunition) * Unit(offensive.Engaged / (width * 24));
        var multiAxis = opposed && count >= 5 && offensive.Committed >= 1.5 * offensive.Engaged &&
            offensive.Routes > 1 && offensive.Fuel > .45 && offensive.Ammunition > .4;
        var second = (focus + count / 2) % count;
        var left = Distribute(a.Engaged, count, focus, multiAxis ? second : -1, homeA ? .4 * a.Recon : 1 + a.Recon);
        var right = Distribute(b.Engaged, count, focus, multiAxis ? second : -1, homeA ? 1 + b.Recon : .4 * b.Recon);
        // Separate axes keep their own local balance and timetable. They share
        // the regional personnel and logistics ledgers and never overlap.
        var coordinated = multiAxis && offensive.Delivery > .65 && offensive.Fatigue < .6;
        var axes = campaign && battle.ActiveDays >= (coordinated ? 28 : 60) && count >= 6 ?
            Math.Clamp(Math.Min(offensive.Routes, Math.Min((int)(width / (coordinated ? 48 : 70)), Math.Min(a.Engaged, b.Engaged) / 6500)), 1, count / 2) : 1;
        var breach = false;
        var siege = false;
        var empty = 0;
        var start = 0;
        var end = axes > 1 ? 0 : count;
        var axisTempo = 1d;
        var axisBalance = 0d;
        for (int i = 0; i < count; i++)
        {
            var s = prior?.Sectors[i] ?? initial;
            // Positions remain where they were last confirmed. No local
            // troops means no advance, new field works or hours of contact.
            if (left[i] == 0 && right[i] == 0)
            {
                empty++;
                lanes.Add(new(s.A, s.B, s.WorksA, s.WorksB) { Momentum = Math.Round(.55 * s.Momentum, 4) });
                continue;
            }
            // A contiguous axis has the same timetable and balance in every
            // sector. Count all troops once, including those on quiet watch.
            if (i >= end)
            {
                var axis = i * axes / count;
                start = (axis * count + axes - 1) / axes;
                end = ((axis + 1) * count + axes - 1) / axes;
                axisTempo = .65 + .7 * Draw(battle.Id, week, $"tempo-{axis}");
                double strengthA = 1, strengthB = 1;
                for (int j = start; j < end; j++)
                {
                    strengthA += left[j];
                    strengthB += right[j];
                }
                var ratio = strengthA / strengthB;
                axisBalance = Math.Clamp(7 * Math.Log(ratio), -12, 12) + 18 * (Draw(battle.Id, week, $"axis-{axis}") - .5);
            }
            var both = left[i] > 0 && right[i] > 0;
            var chance = ContactChance(s, left[i], right[i], width / count, axisTempo * intensity, weather, rough,
                limited || i == focus || multiAxis && i == second);
            var contact = chance == 1 || chance > 0 && Draw(battle.Id, date, $"patrol-{i}") < chance;
            double BuildWorks(FieldForce force, int people) => people == 0 ? 0 :
                (force.Posture == "Entrench" ? .02 : .016) * force.Delivery * (1 - .55 * intensity);
            if (both && !contact)
            {
                // Preserve both held edges, including any disputed strip.
                // Running Shift with zero movement would still resize it.
                lanes.Add(new(s.A, s.B, Unit(s.WorksA + BuildWorks(a, left[i])), Unit(s.WorksB + BuildWorks(b, right[i])))
                {
                    EngagedA = left[i],
                    EngagedB = right[i],
                    Momentum = Math.Round(.55 * s.Momentum, 4)
                });
                continue;
            }
            var centre = (1 + s.A - s.B) / 2;
            var (town, crossing, terrainResistance) = Landscape(sites, (i + .5) / count, centre, count,
                engineering.River, rough, urban, campaign);
            var resistance = terrainResistance + mines * .35 + .45 * s.Local.Rubble;
            if (opposed && !limited)
                resistance += TheatreEngineering.Obstruction(engineering, signal >= 0,
                    crossing);
            var local = signal + (counterPush ? (homeA ? 9 : -9) : 0) + (Draw(battle.Id, week, $"sector-{i}") - .5) * 24;
            local += axisBalance;
            if (both && !limited)
            {
                var along = (i + .5) / count;
                local += Initiative(a, along, date) - Initiative(b, along, date);
                // Counterattacks can recover ground locally after culmination.
                local += 6 * (s.Local.StrainB * s.Local.PreparationA * a.Delivery -
                    s.Local.StrainA * s.Local.PreparationB * b.Delivery);
            }
            if (opposed)
            {
                local += multiAxis ? i == focus ? .65 * concentration : i == second ? .35 * concentration :
                    -concentration / (count - 2) : i == focus ? concentration : -concentration / (count - 1);
                local += Math.Clamp(lateral[i], -5, 5);
                // Local superiority can reverse a single sector without changing
                // the allocation or borrowing troops from a neighbouring battle.
                var localRatio = (left[i] + 1d) / (right[i] + 1d);
                var overallRatio = (a.Engaged + 1d) / (b.Engaged + 1d);
                if (!limited) local += Math.Clamp(6 * Math.Log(localRatio / overallRatio), -8, 8);
                local += (a.NightShare - b.NightShare) * 9 * (1 - .5 * urban);
                double Position(int j) => prior == null ? initial.A - initial.B : prior.Sectors[j].A - prior.Sectors[j].B;
                var neighbours = i == start ? Position(i + 1) : i == end - 1 ? Position(i - 1) :
                    (Position(i - 1) + Position(i + 1)) / 2;
                // A salient has exposed flanks, while an isolated pocket loses cohesion.
                var flanks = neighbours - (s.A - s.B);
                local += Math.Clamp(flanks * 9, -7, 7) + PocketPressure(s);
                if (a.Posture == "Break out" && s.PocketA > 0) local += 7 * a.Ammunition;
                if (b.Posture == "Break out" && s.PocketB > 0) local -= 7 * b.Ammunition;
                if (prior?.On == date.AddDays(-1))
                {
                    var carry = s.Momentum;
                    if (i > start) carry += .4 * prior.Sectors[i - 1].Momentum;
                    if (i + 1 < end) carry += .4 * prior.Sectors[i + 1].Momentum;
                    var advancing = carry > 0 ? a : b;
                    local += 10 * carry * advancing.Fuel * advancing.Ammunition;
                }
            }
            var works = local > 0 ? s.WorksB : s.WorksA;
            var pressure = Math.Sign(local) * Math.Max(0, Math.Abs(local) - (opposed ? 3 + 9 * works : 0));
            if (pressure > 0 && left[i] == 0 || pressure < 0 && right[i] == 0) pressure = 0;
            var attacker = pressure > 0 ? a : b;
            var defender = pressure > 0 ? b : a;
            var broken = contact && Math.Abs(pressure) > 24 && (works < .2 || defender.Isolation > 6);
            breach |= broken && (pressure > 0 ? s.A < 1 : s.B < 1);
            siege |= town && urban > .55 && both && (works > .35 || defender.Isolation >= 5);
            var densityFactor = Math.Min(2, (left[i] + right[i]) * count / Math.Max(1d, a.Engaged + b.Engaged));
            var random = contact ? Draw(battle.Id, date, $"contact-{i}") : 0;
            var sectorIntensity = !contact ? 0 : Unit(axisTempo * intensity * (.55 + .3 * densityFactor + .3 * random) +
                (broken ? .09 : 0));
            var hours = both && sectorIntensity > 0 ? (int)Math.Ceiling(2 + 12 * sectorIntensity + 6 * random) : 0;
            // An uncovered sector can be occupied at the pace of the wider
            // operation. Only opposing troops here generate hours of combat.
            var pace = opposed ? (limited || !both ? intensity : sectorIntensity) * (broken ? 1.8 : 1) : 1.4;
            if (opposed) pace *= 1 - .35 * (pressure > 0 ? strainA : strainB);
            if (homeA ? pressure < 0 : pressure > 0) pace *= 1 - protection * (opposed ? .24 : 1);
            if (war.Initiator != null && !domestic)
            {
                var outnumbered = Unit((attacker.Committed - defender.Committed) / Math.Max(1d, attacker.Committed));
                pace *= 1 + outnumbered * attacker.Fuel * (1 + attacker.Equipment) + (broken ? .5 : 0);
            }
            if (campaign && defender is { Isolation: 0, Report.ReservePersonnel: > 0, Delivery: > .4 })
            {
                // A second line can take over as the outer positions are lost.
                var depthHeld = Unit(defender.Report.ReservePersonnel / Math.Max(1d, defender.Engaged));
                var lostGround = homeA ? s.B : s.A;
                if (homeA ? pressure < 0 : pressure > 0)
                    pace *= 1 - .28 * depthHeld * defender.Delivery * (1 - defender.Fatigue) *
                        Math.Clamp(4 * lostGround * (1 - lostGround), 0, 1);
            }
            if (opposed && attacker.Posture == "Conserve") pace *= .35;
            var mobility = weather * (.28 + .72 * attacker.Fuel) * (.3 + .7 * Unit(attacker.Engaged / (width * 40)));
            if (attacker.Report is { } kit && opposed)
            {
                mobility *= kit.Mobility * (.72 + .28 * kit.Infantry) * (1 - .22 * (defender.Report?.Suppression ?? 0));
                if (crossing || mines > .12) resistance *= 1 - .32 * kit.Engineers;
                if (attacker.Posture is "Resupply" or "Reorganize") pace *= .32;
            }
            if (opposed && !limited || attacker.Order?.Restricted == true)
                pace *= AdvanceRate(attacker, defender, s.Local, pressure > 0);
            var motion = Math.Clamp(pressure / 12, -2.5, 2.5) * pace * mobility * basic.Availability *
                Math.Clamp(510 / depth, 1.2, limited ? 50 : 8) / (1 + resistance);
            if (island && opposed && !broken && both)
                motion *= .5 + .5 * Unit(attacker.Delivery - defender.Delivery);
            var shifted = Shift(s, motion, pressure, sectorIntensity, BuildWorks(a, left[i]), BuildWorks(b, right[i]));
            if (attacker.Order is { Restricted: true, Mission: "Defend" })
                shifted = shifted with { A = s.A, B = s.B };
            lanes.Add(shifted with
            {
                EngagedA = left[i],
                EngagedB = right[i],
                Intensity = sectorIntensity,
                Hours = hours
            });
        }
        combatTimer.Next("field.tactics");
        for (int i = 0; i < count; i++)
            lanes[i] = lanes[i] with { Local = Dig(prior?.Sectors[i] ?? initial, lanes[i], a, b) };
        var sectors = Pockets(lanes.MoveToImmutable(), prior?.Sectors, a.Engaged > 0, b.Engaged > 0, axes, sites, a, b);
        a = Deploy(a, ConflictSide.A, sectors, prior, date, focus);
        b = Deploy(b, ConflictSide.B, sectors, prior, date, focus);
        var surrounded = sectors.Any(s => s.PocketA > 0 || s.PocketB > 0);
        var relieved = prior != null && prior.Sectors.Index().Any(p =>
            p.Item.PocketA > 0 && sectors[p.Index].PocketA == 0 && sectors[p.Index].A > .03 ||
            p.Item.PocketB > 0 && sectors[p.Index].PocketB == 0 && sectors[p.Index].B > .03);
        var delta = sectors.Average(s => s.A - s.B) - (prior == null ? initial.A - initial.B : prior.ControlA - prior.ControlB);
        var reversing = prior != null && battle.Track is { Length: > 1 } old &&
            delta * (prior.ControlA - prior.ControlB - old[^2].A + old[^2].B) < 0;
        var consolidating = !opposed && prior != null &&
            (a.Engaged > 0 && prior.ControlA >= .999 || b.Engaged > 0 && prior.ControlB >= .999);
        var regionalCut = a.CutOffDays > 0 || b.CutOffDays > 0;
        var reconnected = prior != null && (prior.Left.CutOffDays > 0 && a.Routes > 0 ||
            prior.Right.CutOffDays > 0 && b.Routes > 0);
        var phase = consolidating ? "Consolidation" : !opposed ? "Unopposed" :
            regionalCut ? "Land blockade" : reconnected ? "Land access restored" :
            a.Isolation >= 7 || b.Isolation >= 7 ? "Isolated" :
            surrounded ? "Encirclement" : relieved ? "Relief" : siege ? "Siege" :
            a.Rest > 0 || b.Rest > 0 ? "Rotation" : Math.Abs(delta) < .0001 ? "Holding" :
            breach ? "Breakthrough" : reversing ? "Counterattack" : "Advance";
        var exposure = Unit((.12 + .45 * density + .43 * urban) * (siege ? 1 : .35 + .5 *
            sectors.Average(s => 1 - Math.Abs(s.A - s.B))) * intensity);
        var damage = Unit(scars + .004 * exposure + .001 * intensity * (a.Air + b.Air + a.Sea + b.Sea));
        var line = new FieldFront(date, phase, bearing,
            width, urban, weather, rough, intensity, a, b, sectors, mines, damage, exposure)
        {
            Sites = sites,
            DividedDays = sectors.Any(x => x.A > .1) && sectors.Any(x => x.B > .1) ? 1 + (prior?.DividedDays ?? 0) : 0,
            Works = engineering,
            LimitedTheatre = limited,
            IslandFront = island,
            ConstrainedApproach = !limited && !island && rough >= .55 && width < 100 &&
                (a.Routes <= 1 || b.Routes <= 1),
            BattleDay = battle.ActiveDays + 1,
            Axes = axes,
            ConsecutiveContactDays = ContactDays(prior, date, sectors)
        };
        if (opposed)
            line = line with { Left = CloseField(line, ConflictSide.A, battle.Id), Right = CloseField(line, ConflictSide.B, battle.Id) };
        var change = RegionalContest.BaseChange(signal) * (opposed ? intensity * .25 : 1);
        var gaining = change > 0 ? a : b;
        if (gaining.Order is { Restricted: true } restriction)
            change *= restriction.Mission == "Defend" ? 0 : .23;
        if (!opposed && empty > 0) change *= (count - empty) / (double)count;
        if (!opposed && (homeA ? change < 0 : change > 0)) change *= 1 - protection;
        // Once the last local position falls there is no strategic depth to trade for time.
        if (limited && (homeA ? line.ControlB : line.ControlA) >= .999 && offensive.Engaged > 0 && basic.Availability > 0)
            change = ((homeA ? -100 : 100) - battle.Score) / basic.Availability;
        // Accumulating a defensive lead at the original boundary is not a breakthrough.
        if (opposed && (homeA ? change > 0 && line.ControlA > .99 : change < 0 && line.ControlB > .99))
            change *= .55;
        // Holding every sector with a supplied ground force gradually consolidates
        // a breakthrough. One short-lived penetration cannot win a region.
        if (!limited && prior != null && offensive.Engaged >= CampaignModel.SquadSize &&
            offensive.Routes > 0 && offensive.Delivery >= .5 &&
            (homeA ? Math.Min(line.ControlB, prior.ControlB) : Math.Min(line.ControlA, prior.ControlA)) >= .999)
        {
            var resistance = (homeA ? a : b).Engaged / (double)offensive.Engaged;
            var gain = Math.Clamp(1.25 - .65 * resistance, 0, 1) * offensive.Delivery;
            change = homeA ? Math.Min(change, -gain) : Math.Max(change, gain);
        }
        // Keep the balance distinct from control. Closing the battle requires both.
        var score = Math.Clamp(battle.Score + change * basic.Availability, line.ControlB >= .999 ? -100 : -99,
            line.ControlA >= .999 ? 100 : 99);
        combatTimer.Next("field.outcome");
        return (line, calc with { BaseChange = basic.Availability > 0 ? (score - battle.Score) / basic.Availability : 0 });
    }
}
