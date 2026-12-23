using WorldSim.Core;

namespace WorldSim.Simulation;

// Daily available sorties, including fractional readiness. These are capabilities,
// not new aircraft in the inventory. All distances refer to a single air leg.
internal readonly record struct TransportFleet(double Light, double Tactical, double Heavy, double Oversize, double Refuel)
{
    internal static TransportFleet From(IEnumerable<EquipmentInventoryEntry> inventory,
        AirSupport support, double fuel)
    {
        int light = 0, tactical = 0, heavy = 0, oversize = 0, mixed = 0;
        foreach (var e in inventory.Where(e => e.Category == EquipmentCategory.Aircraft))
        {
            var n = 0;
            void Add(EquipmentType type, int count)
            {
                switch (type)
                {
                    case EquipmentType.LightTransport: light += count; break;
                    case EquipmentType.TacticalTransport: tactical += count; break;
                    case EquipmentType.HeavyTransport: heavy += count; break;
                    case EquipmentType.OutsizeTransport: oversize += count; break;
                    case EquipmentType.TransportAircraft: n += count; break;
                }
            }
            if (e.Groups != null)
            {
                foreach (var g in e.Groups) Add(g.Type, Math.Clamp(g.ReadyCount ?? g.Count, 0, g.Count));
            }
            else if (e.Type is { } type) Add(type, e.Count ?? 0);
            if (n <= 0) continue;
            var model = e.Model?.Replace("-", "").Replace(" ", "").ToUpperInvariant();
            bool Is(string family) => model != null && model.StartsWith(family, StringComparison.Ordinal) &&
                (model.Length == family.Length || !char.IsDigit(model[family.Length]));
            if (Is("C5") || Is("AN124") || Is("AN225")) oversize += n;
            else if (Is("C17") || Is("IL76") || Is("C141") || Is("A400M") || Is("Y20")) heavy += n;
            else if (Is("C130") || Is("AN12") || Is("Y8") || Is("C160")) tactical += n;
            else if (Is("AN26") || Is("AN32") || Is("C27") || Is("C295") || Is("CN235")) light += n;
            else mixed += n;
        }
        var fleet = Estimate(mixed, support, fuel);
        var service = support.Equipment.Availability * Math.Clamp(fuel, 0, 1) * support.Equipment.Training;
        return new(fleet.Light + light * service, fleet.Tactical + tactical * service,
            fleet.Heavy + heavy * service, fleet.Oversize + oversize * service,
            Math.Clamp(support.Refuelling / Math.Max(1d, heavy + oversize + mixed), 0, 1));
    }

    // Broad inventories include utility aircraft. Only the unclassified pool
    // needs an inferred mix and a deduction for aircraft on tanker duty.
    internal static TransportFleet Estimate(int mixed, AirSupport support, double fuel)
    {
        var pool = Math.Max(0, mixed - (support.DedicatedTankers ? 0 : support.Refuelling / 4));
        var crew = support.Equipment.Training;
        var available = pool * (.08 + .22 * crew + (support.Strategic ? .22 : 0)) *
            support.Equipment.Availability * Math.Clamp(fuel, 0, 1);
        var heavy = support.Strategic ? .16 : Math.Clamp((pool - 60) / 4000d, 0, .06) * crew;
        var large = support.Strategic && pool >= 300 ? .03 : 0;
        var medium = .36 + .08 * crew;
        return new(available * (1 - medium - heavy - large), available * medium, available * heavy,
            available * large, Math.Clamp(support.Refuelling / (double)Math.Max(1, pool), 0, 1));
    }

    internal int Seats => Capacity(0, false);

    internal int Capacity(double km, bool cargo)
    {
        // Reduce payload toward ferry range. Tanker support extends only
        // the heavy tiers. No implied right to land in a third country.
        double Load(double range) => Math.Clamp(2 - 2 * km / range, 0, 1);
        var light = Light * Load(2600);
        var medium = Tactical * Load(5700);
        var heavy = Heavy * Load(9000 + 5500 * Refuel);
        var large = Oversize * Load(10600 + 4500 * Refuel);
        var people = 22 * light + 64 * medium + 106 * heavy + 86 * large;
        var tons = 3 * light + 13 * medium + 41 * heavy + 86 * large;
        return (int)Math.Floor(cargo ? tons / BridgeTransport.AirPayload : people);
    }

    // Price scarce long-haul sorties in the same pool as local routes.
    internal double Cost(double km, bool cargo) => Capacity(km, cargo) is var capacity && capacity > 0
        ? Math.Max(1, Seats) / (double)capacity : double.PositiveInfinity;
}
