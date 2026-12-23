using System.Collections.Immutable;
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

    // National shares were normalised together by ParticipationCalendar. Round only down,
    // before distributing each cohort to local units. A purchased unit needs its own crew.
    internal static void Issue(DefenseState force, BattleState battle, BattleParticipation member,
        IReadOnlyList<EquipmentInventoryEntry> inventory, ArmyFormation[] here, Ground ground, DateOnly date,
        FieldReport? prior, List<FieldLot> lots, List<UnitArrival> units, double supply, double airService, IEnumerable<ArmyFormation>? opening = null,
        EquipmentEstimate? stock = null)
    {
        var id = member.CountryId;
        var count = member.DeployedPersonnel ?? Math.Max(1, (int)(25000 * member.AllocatedShare));
        var before = opening?.ToDictionary(g => g.Id);
        var remaining = count;
        var local = new List<(ArmyFormation Unit, int People)>();
        foreach (var g in here.Where(g => g.Branch == MilitaryBranch.Land && g.Personnel > 0)
            .OrderByDescending(g => g.Mission != null).ThenBy(g => g.Id, StringComparer.Ordinal))
        {
            var people = Math.Min(remaining, g.Personnel);
            if (people <= 0) break;
            remaining -= people;
            local.Add((g, people));
            var last = prior?.Units.FirstOrDefault(x => x.Country == id && x.Formation == g.Id);
            var earlier = before?.GetValueOrDefault(g.Id);
            var arrival = prior != null && earlier != null && (earlier.Movement?.Purpose == MarchPurpose.Deployment ||
                g.Mission?.Lift is { Arrived: true } && (earlier.Mission?.Lift is not { Arrived: true } landed ||
                    landed.LandingBattle != battle.Id)) ? people : 0;
            var induction = Math.Min(people, arrival + (int)((last?.Integrating ?? 0) * (.55 - .3 * g.Experience)));
            units.Add(new(id, g.Id, people, 0, arrival, g.Mission?.Lift?.Mode ?? "land", 0, induction));
        }
        var share = Unit(member.AllocatedShare);
        var trained = Unit(.48 + member.Readiness / 250 + .1 * (force.Sustainment?.Training ?? .5) +
            .09 * (prior?.Coordination ?? 0));
        var staffing = local.ToDictionary(x => x.Unit.Id, x => (int)(x.People * trained));
        var air = here.Where(g => g.Branch == MilitaryBranch.Air).MaxBy(g => g.Personnel);
        var main = force.Operations?.Orders.FirstOrDefault(o => o.Battle == battle.Id)?.Main == true;
        var home = battle.Administrator == id;
        var opened = Math.Max(0, date.DayNumber - battle.OpenedOn.DayNumber);
        var veteran = local.Sum(g => g.People * g.Unit.Experience) / Math.Max(1, count);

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
            var candidates = local.Where(g => g.Unit.EquipmentPurchaseId == order).ToArray();
            double Weight((ArmyFormation Unit, int People) g) => g.People *
                (heavy && g.Unit.Mobility == GroundMobility.Mechanized ? 2 : 1);
            var weight = candidates.Sum(Weight);
            var end = 0d;
            var assigned = 0;
            foreach (var g in candidates)
            {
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
                var previous = prior?.Lots.FirstOrDefault(l => l.Country == id && l.Formation == u.Id &&
                    l.Role == role && l.Grade == grade && l.Order == order);
                if (previous != null && previous.Power > 0 && delivered > previous.Assigned - previous.Transit)
                {
                    var daily = supply <= 0 ? 0 : (int)Math.Ceiling(amount * supply / (heavy ? 6 : 3));
                    delivered = Math.Min(delivered, previous.Assigned - previous.Transit + daily);
                }
                var today = units.First(x => x.Country == id && x.Formation == u.Id);
                var inbound = prior == null || previous == null && today.Arrived == 0 ? 0 :
                    Math.Max(0, delivered - (previous?.Assigned - previous?.Transit ?? 0));
                var capacity = staffing[u.Id] / crew;
                var stored = (int)(delivered * storage);
                var down = (int)Math.Round((delivered - stored) * Unit(1 - tech.Availability * (.85 + .15 * maintain)));
                var available = Math.Min(capacity, (int)Math.Round((delivered - stored - down) * release *
                    (.94 + .06 * veteran)));
                staffing[u.Id] -= available * crew;
                lots.Add(new(id, u.Id, role, grade, available, amount - delivered, delivered - available,
                    crew, heavy ? tech.Power * (.86 + .14 * modern) : tech.Power, tech.Age, tech.Imported, order)
                { Arrived = inbound, Stored = stored, Unserviceable = down });
            }
        }

        foreach (var group in inventory.Where(e => !e.Purchased && !EquipmentRoster.UsesFleetRegister(e.Category))
            .SelectMany(e => e.Groups ?? []).GroupBy(g => (g.Type, g.TechPower)).OrderByDescending(g => g.Key.TechPower))
        {
            var (type, grade) = group.Key;
            if (EquipmentRoster.CategoryOf(type) is not { } category || AircraftMix.SupportOnly(type)) continue;
            var tech = ServiceTechnology.For(force, category, grade, date);
            Distribute(type.ToString(), grade, (int)Math.Floor(share * group.Sum(g => g.ReadyCount ?? g.Count)),
                Crews[type], tech, null, category == EquipmentCategory.Aircraft);
        }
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
