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

    private static readonly Dictionary<EquipmentType, int> Crews =
        EquipmentMarket.Offers.ToDictionary(x => x.Type, x => x.CrewPerUnit);

    // Every front of a country draws on the same opening roster and inventory.
    // Only the unallocated cohorts can be shared. Ties in grade retain the
    // encounter order because earlier lots have first claim on trained crews.
    internal sealed class NationalEquipment
    {
        internal readonly record struct Cohort(string Role, int Grade, int Ready, int Crew,
            ServiceTechnology Technology, bool Aircraft);

        private readonly DefenseState force;
        private readonly IReadOnlyList<EquipmentInventoryEntry> inventory;
        private readonly DateOnly date;
        internal readonly Dictionary<string, ArmyFormation>? Opening;
        internal readonly List<Cohort> Cohorts = [];

        internal NationalEquipment(DefenseState force, IReadOnlyList<EquipmentInventoryEntry> inventory,
            DateOnly date, IEnumerable<ArmyFormation>? opening)
        {
            this.force = force;
            this.inventory = inventory;
            this.date = date;
            Opening = opening?.ToDictionary(g => g.Id);
            foreach (var group in inventory.Where(e => !e.Purchased && !EquipmentRoster.UsesFleetRegister(e.Category))
                .SelectMany(e => e.Groups ?? []).GroupBy(g => (g.Type, g.TechPower)).OrderByDescending(g => g.Key.TechPower))
            {
                var (type, grade) = group.Key;
                if (EquipmentRoster.CategoryOf(type) is not { } category || AircraftMix.SupportOnly(type)) continue;
                Cohorts.Add(new(type.ToString(), grade, group.Sum(g => g.ReadyCount ?? g.Count), Crews[type],
                    ServiceTechnology.For(force, category, grade, date), category == EquipmentCategory.Aircraft));
            }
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

    private record struct LocalUnit(ArmyFormation Unit, int People, int Previous, bool Arrived, int Trained);

    internal readonly record struct GroundStrength(double Experience, double Staffing, double Quality, int Suppressed, int Away);

    // National shares were normalised together by ParticipationCalendar. Round only down,
    // before distributing each cohort to local units. A purchased unit needs its own crew.
    internal static GroundStrength Issue(DefenseState force, BattleState battle, BattleParticipation member,
        IReadOnlyList<EquipmentInventoryEntry> inventory, ArmyFormation[] here, Ground ground, DateOnly date,
        FieldReport? prior, List<FieldLot> lots, List<UnitArrival> units, double supply, double airService, IEnumerable<ArmyFormation>? opening = null,
        EquipmentEstimate? stock = null, MovementDay? day = null, PriorLots? priorLots = null)
    {
        var id = member.CountryId;
        var count = member.DeployedPersonnel ?? Math.Max(1, (int)(25000 * member.AllocatedShare));
        var equipment = day?.Equipment(id, force, inventory, date) ?? new(force, inventory, date, opening);
        var before = equipment.Opening;
        var remaining = count;
        var trained = Unit(.48 + member.Readiness / 250 + .1 * (force.Sustainment?.Training ?? .5) +
            .09 * (prior?.Coordination ?? 0));
        var local = new LocalUnit[here.Length];
        var used = 0;
        double experience = 0, staffing = 0, quality = 0;
        double? standing = null;
        int suppressed = 0, away = 0;
        foreach (var g in here.Where(g => g.Branch == MilitaryBranch.Land && g.Personnel > 0)
            .OrderByDescending(g => g.Mission != null).ThenBy(g => g.Id, StringComparer.Ordinal))
        {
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
            local[used++] = new(g, people, priorLots?.First(id, g.Id) ?? 0, arrival != 0, (int)(people * trained));
            // Count the soldiers on this report. A battalion can contribute
            // only part of its roster and a small detachment is not its equal.
            experience += people * g.Experience;
            staffing += people * CampaignModel.Staffing(g);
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
            units.Add(new(id, g.Id, people, 0, arrival, g.Mission?.Lift?.Mode ?? "land", 0, induction));
        }
        var share = Unit(member.AllocatedShare);
        var air = here.Where(g => g.Branch == MilitaryBranch.Air).MaxBy(g => g.Personnel);
        var main = force.Operations?.Orders.FirstOrDefault(o => o.Battle == battle.Id)?.Main == true;
        var home = battle.Administrator == id;
        var opened = Math.Max(0, date.DayNumber - battle.OpenedOn.DayNumber);
        var veteran = experience / Math.Max(1, count);

        void Distribute(string role, int grade, int pool, int crew, ServiceTechnology tech, Guid? order, bool aircraft)
        {
            if (pool <= 0) return;
            if (aircraft)
            {
                if (air == null) return;
                var available = (int)(pool * Unit(airService * tech.Availability));
                lots.Add(new(id, air.Id, role, grade, available, 0, pool - available, crew, tech.Power, tech.Age, tech.Imported, order));
                return;
            }
            var heavy = role is "MainBattleTanks" or "SelfPropelledArtillery" or "RocketArtillery";
            var hold = home || main ? .03 : grade >= 65 ? .18 : .08;
            var terrain = heavy ? 1 - .5 * ground.Obstruction : 1;
            var modern = Unit((grade - 25) / 55d);
            var maintain = force.Sustainment?.Capacity?.Specialists ?? 1;
            var storage = (.04 + .22 * (1 - modern)) * (1 - Unit(opened / 90d) * supply * maintain);
            var active = Unit((1 - hold) * terrain * (.82 + .18 * trained));
            // Stored stocks have a longer return to service than regular reserves.
            var release = Math.Min(1 - hold, active + (1 - hold - active) * Unit(opened / 35d) * supply * trained);
            double Weight(LocalUnit g) => g.People *
                (heavy && g.Unit.Mobility == GroundMobility.Mechanized ? 2 : 1);
            double weight = 0;
            foreach (var g in local.AsSpan(0, used))
                if (g.Unit.EquipmentPurchaseId == order) weight += Weight(g);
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
                var previous = priorLots?.Find(g.Previous, role, grade, order);
                if (priorLots == null)
                    foreach (var lot in prior?.Lots ?? [])
                        if (lot.Grade == grade && lot.Country == id && lot.Formation == u.Id && lot.Role == role && lot.Order == order)
                        {
                            previous = lot;
                            break;
                        }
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
                lots.Add(new(id, u.Id, role, grade, available, amount - delivered, delivered - available,
                    crew, heavy ? tech.Power * (.86 + .14 * modern) : tech.Power, tech.Age, tech.Imported, order)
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
            var crew = here.Where(g => g.EquipmentPurchaseId == p.Id).Sum(g => g.Personnel) / p.CrewPerUnit;
            var remainingOrder = p.Quantity - (p.FieldLoss is { } w ? w.Destroyed + w.Abandoned + w.InRepair : 0);
            var assigned = Math.Min(crew, remainingOrder);
            if (here.Any(g => g.EquipmentPurchaseId == p.Id && g.Mission == null))
                assigned = Math.Min(assigned, (int)Math.Floor(share * remainingOrder));
            if (category == EquipmentCategory.Aircraft) assigned = Math.Min(assigned, (int)(share * remainingOrder));
            Distribute(p.Type.ToString(), p.TechPower, assigned, p.CrewPerUnit,
                ServiceTechnology.For(force, category, p.TechPower, date, true), p.Id, category == EquipmentCategory.Aircraft);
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
        return present > 0
            ? new(experience / present, staffing / present, quality / present, suppressed, away)
            : new(0, 1, 1, 0, 0);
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
