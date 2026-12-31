using System.Collections.Immutable;
using System.Runtime.InteropServices;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    internal readonly record struct Ground(double Urban, double Rough, double Forest, double Mud, double Desert,
        double Winter, double Damage, double Water)
    {
        internal double Obstruction => Unit(.42 * Urban + .57 * Rough + .35 * Forest + .55 * Mud + .28 * Damage);
        internal double Wear => Unit(.35 * Desert + .45 * Winter + .65 * Mud + .22 * Damage);
    }

    private static readonly Dictionary<EquipmentType, (string Role, int Crew)> EquipmentRoles =
        EquipmentMarket.Offers.ToDictionary(x => x.Type, x => (x.Type.ToString(), x.CrewPerUnit));

    // Every front of a country draws on the same opening roster and inventory.
    // Only the unallocated cohorts can be shared. Ties in grade retain the
    // encounter order because earlier lots have first claim on trained crews.
    internal sealed class NationalEquipment
    {
        internal readonly record struct Cohort(string Role, int Grade, int Ready, int Crew,
            ServiceTechnology Technology, bool Aircraft, int Sequence);

        private readonly DefenseState force;
        private readonly IReadOnlyList<EquipmentInventoryEntry> inventory;
        private readonly DateOnly date;
        internal readonly Dictionary<string, ArmyFormation>? Opening;
        internal readonly Cohort[] Cohorts;

        internal NationalEquipment(DefenseState force, IReadOnlyList<EquipmentInventoryEntry> inventory,
            DateOnly date, IEnumerable<ArmyFormation>? opening)
        {
            this.force = force;
            this.inventory = inventory;
            this.date = date;
            Opening = opening?.ToDictionary(g => g.Id);
            var totals = new Dictionary<(EquipmentType Type, int Grade), (int Ready, int Sequence)>(inventory.Count);
            for (var i = 0; i < inventory.Count; i++)
            {
                var item = inventory[i];
                if (item.Purchased || item.Groups is not { } groups || EquipmentRoster.UsesFleetRegister(item.Category)) continue;
                for (var j = 0; j < groups.Count; j++)
                {
                    var g = groups[j];
                    if (EquipmentRoster.CategoryOf(g.Type) == null || AircraftMix.SupportOnly(g.Type)) continue;
                    ref var entry = ref CollectionsMarshal.GetValueRefOrAddDefault(totals, (g.Type, g.TechPower), out var known);
                    if (!known) entry.Sequence = totals.Count;
                    entry.Ready = checked(entry.Ready + (g.ReadyCount ?? g.Count));
                }
            }
            Cohorts = new Cohort[totals.Count];
            var slot = 0;
            foreach (var ((type, grade), (ready, sequence)) in totals)
            {
                var category = EquipmentRoster.CategoryOf(type)!.Value;
                var (role, crew) = EquipmentRoles[type];
                Cohorts[slot++] = new(role, grade, ready, crew,
                    ServiceTechnology.For(force, category, grade, date), category == EquipmentCategory.Aircraft, sequence);
            }
            Array.Sort(Cohorts, static (a, b) => a.Grade != b.Grade
                ? b.Grade.CompareTo(a.Grade) : a.Sequence.CompareTo(b.Sequence));
        }

        internal bool Matches(DefenseState current, IReadOnlyList<EquipmentInventoryEntry> items, DateOnly on) =>
            ReferenceEquals(force, current) && ReferenceEquals(inventory, items) && date == on;
    }

    // Large reports can contain hundreds of lots from several contingents.
    // Walk only the previous lots of this unit. Store one-based links so zero
    // means no match, and build backwards to retain the first matching lot.
    internal sealed class PriorLots
    {
        private readonly Dictionary<(string Country, string Unit), int> heads;
        private readonly int[] next;
        private readonly ImmutableArray<FieldLot> lots;

        internal PriorLots(FieldReport report)
        {
            lots = report.Lots;
            heads = new(report.Units.Length);
            next = new int[lots.Length];
            for (var i = lots.Length - 1; i >= 0; i--)
            {
                var lot = lots[i];
                ref var head = ref CollectionsMarshal.GetValueRefOrAddDefault(heads, (lot.Country, lot.Formation), out _);
                next[i] = head;
                head = i + 1;
            }
        }

        internal int First(string country, string formation) => heads.GetValueOrDefault((country, formation));

        internal FieldLot? Find(int head, string role, int grade, Guid? order)
        {
            for (var i = head - 1; i >= 0; i = next[i] - 1)
            {
                var lot = lots[i];
                if (lot.Grade == grade && lot.Role == role && lot.Order == order) return lot;
            }
            return null;
        }
    }

    private static FieldLot? PriorLot(FieldReport? prior, PriorLots? index, int head, string country,
        string formation, string role, int grade, Guid? order)
    {
        if (index != null) return index.Find(head, role, grade, order);
        foreach (var lot in prior?.Lots ?? [])
            if (lot.Grade == grade && lot.Country == country && lot.Formation == formation &&
                lot.Role == role && lot.Order == order) return lot;
        return null;
    }

    private record struct LocalUnit(ArmyFormation Unit, int Index)
    {
        public int People, Previous, Trained;
        public bool Arrived;
    }

    internal readonly record struct GroundStrength(double Experience, double Staffing, double Quality, int Suppressed, int Away,
        LiftSupport Lift = default);

    // National shares were normalised together by ParticipationCalendar. Round only down,
    // before distributing each cohort to local units. A purchased unit needs its own crew.
    internal static GroundStrength Issue(DefenseState force, BattleState battle, BattleParticipation member,
        IReadOnlyList<EquipmentInventoryEntry> inventory, ArmyFormation[] here, Ground ground, DateOnly date,
        FieldReport? prior, List<FieldLot> lots, List<UnitArrival> units, double supply, double airService, IEnumerable<ArmyFormation>? opening = null,
        EquipmentEstimate? stock = null, MovementDay? day = null, PriorLots? priorLots = null, FieldOperations? transport = null)
    {
        var id = member.CountryId;
        var count = member.DeployedPersonnel ?? Math.Max(1, (int)(25000 * member.AllocatedShare));
        var equipment = day?.Equipment(id, force, inventory, date) ?? new(force, inventory, date, opening);
        var before = equipment.Opening;
        var remaining = count;
        var trained = Unit(.48 + member.Readiness / 250 + .1 * (force.Sustainment?.Training ?? .5) +
            .09 * (prior?.Coordination ?? 0));
        var local = new LocalUnit[here.Length];
        var candidates = 0;
        ArmyFormation? air = null;
        var aircrew = 0;
        for (int i = 0; i < here.Length; i++)
        {
            var unit = here[i];
            if (unit.Branch == MilitaryBranch.Land && unit.Personnel > 0) local[candidates++] = new(unit, i);
            if (unit.EquipmentPurchaseId == null && StrikeOperations.ReadyAircrew(unit, date))
            {
                aircrew = checked(aircrew + unit.Personnel);
                if (air == null || unit.Personnel > air.Personnel) air = unit;
            }
        }
        // Issue kit to assigned soldiers first. Equal IDs keep their original order.
        if (candidates > 1)
            local.AsSpan(0, candidates).Sort(static (a, b) =>
            {
                var assigned = (b.Unit.Mission != null).CompareTo(a.Unit.Mission != null);
                if (assigned != 0) return assigned;
                var id = string.CompareOrdinal(a.Unit.Id, b.Unit.Id);
                return id == 0 ? a.Index.CompareTo(b.Index) : id;
            });
        var used = 0;
        double ordinary = 0, mechanized = 0;
        double experience = 0, staffing = 0, quality = 0;
        double? standing = null;
        int suppressed = 0, away = 0;
        foreach (ref var slot in local.AsSpan(0, candidates))
        {
            var g = slot.Unit;
            var people = Math.Min(remaining, g.Personnel);
            if (people <= 0) break;
            remaining -= people;
            UnitArrival? last = null;
            foreach (var unit in prior?.Units ?? [])
                if (unit.Country == id && unit.Formation == g.Id)
                {
                    last = unit;
                    break;
                }
            var earlier = before?.GetValueOrDefault(g.Id);
            var arrival = prior != null && earlier != null && (earlier.Movement?.Purpose == MarchPurpose.Deployment ||
                g.Mission?.Lift is { Arrived: true } && (earlier.Mission?.Lift is not { Arrived: true } landed ||
                    landed.LandingBattle != battle.Id)) ? people : 0;
            var induction = Math.Min(people, arrival + (int)((last?.Integrating ?? 0) * (.55 - .3 * g.Experience)));
            slot.People = people;
            slot.Previous = priorLots?.First(id, g.Id) ?? 0;
            slot.Arrived = arrival != 0;
            slot.Trained = (int)(people * trained);
            used++;
            if (g.EquipmentPurchaseId == null)
            {
                ordinary += people;
                if (g.Mobility == GroundMobility.Mechanized) mechanized += people;
            }
            // Count the soldiers on this report. A battalion can contribute
            // only part of its roster and a small detachment is not its equal.
            experience += people * g.Experience;
            var staffingLevel = CampaignModel.Staffing(g);
            staffing += people * staffingLevel;
            quality += people * (g.ServiceType switch
            {
                "Mobilized" => .57,
                "Reserve" => .78,
                "Conscript" => .72,
                null => standing ??= CampaignCommand.StandingQuality(force),
                _ => 1d
            });
            if (g.SuppressedUntil >= date) suppressed += people;
            if (DeploymentLogistics.IsAway(g)) away += people;
            var mode = g.Mission?.Lift?.Mode ?? "land";
            // Same staffing and fatigue factors as field training, now for
            // this formation rather than the average of all contributors.
            var strain = battle.Line?.On.DayNumber + 1 == date.DayNumber ? RetainedStrain(last?.Position, people, arrival) : 0;
            units.Add(new(id, g.Id, people, 0, arrival, mode, 0, induction)
            {
                Home = g.Home,
                Mobility = g.Mobility,
                Readiness = Unit(UnitReadiness(member.Readiness, staffingLevel, g.Fatigue, strain) *
                    (1 + .04 * Unit(g.JointDays / 90) + .03 * g.StaffPractice + .03 * g.CrewPractice))
            });
        }
        var share = Unit(member.AllocatedShare);
        var main = force.Operations?.Orders.FirstOrDefault(o => o.Battle == battle.Id)?.Main == true;
        var home = battle.Administrator == id;
        var opened = Math.Max(0, date.DayNumber - battle.OpenedOn.DayNumber);
        var veteran = experience / Math.Max(1, count);

        void Distribute(string role, int grade, int pool, int crew, ServiceTechnology tech, Guid? order, bool aircraft,
            ArmyFormation? purchasedWing = null)
        {
            if (pool <= 0) return;
            if (aircraft)
            {
                var wing = order == null ? air : purchasedWing;
                if (wing == null || airService <= 0) return;
                var available = (int)(pool * Unit(airService * tech.Availability));
                // A ground crew cannot service several models at once. A
                // purchase brings its own crews, already capped below.
                if (order == null)
                {
                    available = Math.Min(available, aircrew / crew);
                    aircrew -= available * crew;
                }
                lots.Add(new(id, wing.Id, role, grade, available, 0, pool - available, crew, tech.Power, tech.Age, tech.Imported, order));
                return;
            }
            var heavy = role is "MainBattleTanks" or "SelfPropelledArtillery" or "RocketArtillery";
            var hold = home || main ? .03 : grade >= 65 ? .18 : .08;
            var terrain = heavy ? 1 - .5 * ground.Obstruction : 1;
            var modern = Unit((grade - 25) / 55d);
            var maintain = (force.Sustainment?.Capacity?.Specialists ?? 1) *
                (force.Depot(battle.RegionId)?.Mechanics ?? 1);
            var storage = (.04 + .22 * (1 - modern)) * (1 - Unit(opened / 90d) * supply * maintain);
            var active = Unit((1 - hold) * terrain * (.82 + .18 * trained));
            // Stored stocks have a longer return to service than regular reserves.
            var release = Math.Min(1 - hold, active + (1 - hold - active) * Unit(opened / 35d) * supply * trained);
            double Weight(LocalUnit g) => g.People *
                (heavy && g.Unit.Mobility == GroundMobility.Mechanized ? 2 : 1);
            // The same pool of unassigned crews serves every national cohort.
            var weight = ordinary + (heavy ? mechanized : 0);
            if (order != null)
            {
                weight = 0;
                foreach (ref readonly var g in local.AsSpan(0, used))
                    if (g.Unit.EquipmentPurchaseId == order) weight += Weight(g);
            }
            if (weight <= 0) return;
            var end = 0d;
            var assigned = 0;
            foreach (ref var g in local.AsSpan(0, used))
            {
                if (g.Unit.EquipmentPurchaseId != order) continue;
                end += Weight(g);
                var amount = (int)Math.Floor(pool * end / weight + 1e-8) - assigned;
                assigned += amount;
                if (amount <= 0) continue;
                var u = g.Unit;
                var lift = u.Mission?.Lift;
                var delivered = lift == null ? amount : !lift.Equipped ? 0 :
                    (int)Math.Floor(amount * (1 - Unit(lift.CargoLossShare)));
                // Cargo lost on the crossing is already settled by the transport model.
                if (lift is { Equipped: true }) amount = delivered;
                if (amount == 0) continue;
                var previous = PriorLot(prior, priorLots, g.Previous, id, u.Id, role, grade, order);
                if (previous != null && previous.Power > 0 && delivered > previous.Assigned - previous.Transit)
                {
                    var daily = supply <= 0 ? 0 : (int)Math.Ceiling(amount * supply / (heavy ? 6 : 3));
                    delivered = Math.Min(delivered, previous.Assigned - previous.Transit + daily);
                }
                var inbound = prior == null || previous == null && !g.Arrived ? 0 :
                    Math.Max(0, delivered - (previous?.Assigned - previous?.Transit ?? 0));
                var capacity = g.Trained / crew;
                var stored = (int)(delivered * storage);
                var down = (int)Math.Round((delivered - stored) * Unit(1 - tech.Availability * (.85 + .15 * maintain)));
                var available = Math.Min(capacity, (int)Math.Round((delivered - stored - down) * release *
                    (.94 + .06 * veteran)));
                g.Trained -= available * crew;
                var power = heavy ? tech.Power * (.86 + .14 * modern) : tech.Power;
                var transit = amount - delivered;
                var reserve = delivered - available;
                // The lookup already matched owner, unit, role, grade and order.
                // Carry the immutable lot forward only if every balance still agrees.
                if (previous != null && previous.Ready == available && previous.Transit == transit &&
                    previous.Reserve == reserve && previous.Crew == crew && previous.Power == power &&
                    previous.Age == tech.Age && previous.ImportShare == tech.Imported &&
                    previous.Arrived == inbound && previous.Stored == stored && previous.Unserviceable == down)
                    lots.Add(previous);
                else
                    lots.Add(new(id, u.Id, role, grade, available, transit, reserve, crew, power, tech.Age, tech.Imported, order)
                    { Arrived = inbound, Stored = stored, Unserviceable = down });
            }
        }

        foreach (var group in equipment.Cohorts)
            Distribute(group.Role, group.Grade, (int)Math.Floor(share * group.Ready),
                group.Crew, group.Technology, null, group.Aircraft);
        foreach (var p in force.EquipmentPurchases ?? [])
        {
            if (AircraftMix.SupportOnly(p.Type) || p.Status != ProcurementStatus.Delivered || p.SettledOn > date ||
                EquipmentRoster.CategoryOf(p.Type) is not { } category || EquipmentRoster.UsesFleetRegister(category)) continue;
            var people = 0;
            var unassigned = false;
            ArmyFormation? wing = null;
            foreach (var unit in here)
            {
                if (unit.EquipmentPurchaseId != p.Id) continue;
                if (category == EquipmentCategory.Aircraft)
                {
                    if (!StrikeOperations.ReadyAircrew(unit, date)) continue;
                    if (wing == null || unit.Personnel > wing.Personnel) wing = unit;
                }
                people = checked(people + unit.Personnel);
                unassigned |= unit.Mission == null;
            }
            var crew = people / p.CrewPerUnit;
            var remainingOrder = p.Quantity - (p.FieldLoss is { } w ? w.Destroyed + w.Abandoned + w.InRepair : 0);
            var assigned = Math.Min(crew, remainingOrder);
            if (unassigned)
                assigned = Math.Min(assigned, (int)Math.Floor(share * remainingOrder));
            if (category == EquipmentCategory.Aircraft) assigned = Math.Min(assigned, (int)(share * remainingOrder));
            Distribute(p.Type.ToString(), p.TechPower, assigned, p.CrewPerUnit,
                ServiceTechnology.For(force, category, p.TechPower, date, true), p.Id, category == EquipmentCategory.Aircraft, wing);
        }
        var level = (int)Math.Clamp(member.Readiness, 1, 100);
        var service = ServiceTechnology.For(force, EquipmentCategory.ArmoredVehicles, level, date);
        // Support vehicles are separate from the documented combat inventory.
        var support = SupportPool(force.ActivePersonnel ?? 0, stock);
        void Support(string role, int count, int crew)
        {
            var w = force.SupportWork?.FirstOrDefault(w => w.Role == role);
            var total = Math.Max(0, count - (w?.Missing ?? 0) - (w?.Repairs ?? 0));
            Distribute(role, level, (int)(share * total), crew, service, null, false);
        }
        Support("Trucks", support.Trucks, 1);
        Support("Engineers", support.Engineers, 3);
        Support("Recovery", support.Recovery, 2);
        Support("MobileDefence", support.MobileDefence, 3);
        var present = count - remaining;
        if (present == 0) return new(0, 1, 1, 0, 0);
        var delivery = day != null && transport != null ? transport.LiftDelivery(force, day, local.AsSpan(0, used), present) : default;
        return new(experience / present, staffing / present, quality / present, suppressed, away, delivery);
    }

    // Model support establishments from the equipment to be served. Daily serviceability
    // and crews constrain issue separately. A temporary repair does not shrink the establishment.
    internal static (int Trucks, int Engineers, int Recovery, int MobileDefence) SupportPool(int personnel, EquipmentEstimate? stock)
    {
        if (stock?.Ground is not { } g)
            return (personnel / 32, personnel / 520, personnel / 750, personnel / 1800);
        var armor = stock.Tanks + (double)stock.ArmoredVehicles;
        var batteries = stock.Artillery;
        var heavy = g.Main + (double)g.Fighting + g.SelfPropelled;
        var motor = Math.Clamp(stock.TechBaseline / 75d, .3, 1.1);
        return ((int)(personnel * motor / 55 + .7 * armor + 1.4 * batteries),
            (int)(personnel * motor / 1100 + armor / 22),
            (int)((armor + heavy + g.SelfPropelled + g.Rocket) / 22),
            (int)((armor + batteries) / 45));
    }
}
