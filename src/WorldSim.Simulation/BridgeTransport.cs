using WorldSim.Core;

namespace WorldSim.Simulation;

// A transport on a return leg cannot serve a second corridor. Express the
// standing supply requirement in tonnes of payload tied up for a round trip.
internal sealed class BridgeTransport(double airTons, double seaTons, Func<OverseasLift, double>? flightCost = null)
{
    internal const double AirPayload = .15; // tonnes per transport seat
    internal const double SeaPayload = 1.5; // tonnes per deck load unit
    private double airBooked, seaBooked;
    private Dictionary<string, OverseasLift?>? supplyRoutes;
    internal double AirReserved { get; private set; }
    internal double SeaReserved { get; private set; }

    internal static int Cycle(int days, int road) => 1 + 2 * Math.Max(1, days - road);

    internal static double Load(GroundMobility? mobility, int days, int road) =>
        Cycle(days, road) * Math.Max(CampaignFreight.StandardLoad,
            CampaignModel.Consumption(1, mobility == GroundMobility.Mechanized ? 1 : 0, .7, 0).Tons);

    internal int Room(bool flying, double load) => (int)Math.Clamp(Math.Floor(
        (flying ? airTons - airBooked : seaTons - seaBooked) / load), 0, int.MaxValue);

    internal void Book(bool flying, double tons)
    {
        if (flying) airBooked += tons;
        else seaBooked += tons;
    }

    internal static bool Bridge(ArmyFormation group) =>
        group.Mission is { Lift.Returning: false } m && (m.BattleId.StartsWith("air/", StringComparison.Ordinal) ||
            m.BattleId.StartsWith("sea/", StringComparison.Ordinal));

    private double Cost(OverseasLift lift) => lift.Mode == "airport" ? flightCost?.Invoke(lift) ?? 1 : 1;

    // Columns on the same front can use different terminals and roads.
    // A stranded column must neither hold a rotation nor borrow another
    // column's route when the shared regional order is split into shipments.
    internal OverseasLift? SupplyRoute(ArmyFormation group) =>
        supplyRoutes != null && supplyRoutes.TryGetValue(group.Id, out var route) ? route : group.Mission?.Lift;

    internal void Reserve(ArmyFormation group) => Reserve(group, group.Mission?.Lift);

    internal void Reserve(ArmyFormation group, OverseasLift? route)
    {
        if (group.Mission?.Lift is not { } original) return;
        var bridge = Bridge(group);
        var cost = bridge && route != null ? Cost(route) : 1;
        if (original.Arrived && !double.IsFinite(cost)) route = null;
        // A null override means no route today. Keep the actual arrival
        // unchanged so tomorrow's permissions and capacity can be reassessed.
        if (!ReferenceEquals(route, original))
            (supplyRoutes ??= new(StringComparer.Ordinal))[group.Id] = route;
        if (!bridge || route == null || !double.IsFinite(cost)) return;
        var flying = route.Mode == "airport";
        var road = route.Onward?.Length ?? 0;
        var load = group.Personnel * Load(group.Mobility, route.VoyageDays, road) * cost;
        Book(flying, load);
        // Supplies consumed aboard are carried by the original convoy. Charge
        // the continuing route only once the formation reaches the theatre.
        if (!route.Arrived) return;
        var reserve = load * 1.25;
        if (flying) AirReserved = Math.Min(airTons, AirReserved + reserve);
        else SeaReserved = Math.Min(seaTons, SeaReserved + reserve);
    }

    // Reconcile the morning's reservation with the actual roster after
    // unloading and recalls. A first arrival lives on carried stores until
    // the next dispatch if no capacity was reserved for its supplies.
    internal void Limit(Dictionary<string, double> budget, Dictionary<string, int> demand,
        ILookup<string, ArmyFormation> loads)
    {
        double airNeed = 0, seaNeed = 0;
        foreach (var (region, tons) in budget)
        {
            if (tons <= 0 || demand.GetValueOrDefault(region) <= 0) continue;
            var perPerson = tons / demand[region];
            foreach (var group in loads[region])
            {
                if (!Bridge(group) || SupplyRoute(group) is not { Arrived: true } lift) continue;
                var required = perPerson * group.Personnel * Cycle(lift.VoyageDays, lift.Onward?.Length ?? 0);
                if (lift.Mode == "airport")
                {
                    var cost = Cost(lift);
                    if (double.IsFinite(cost)) airNeed += required * cost;
                }
                else seaNeed += required;
            }
        }
        airShare = airNeed > AirReserved ? AirReserved / airNeed : 1;
        seaShare = seaNeed > SeaReserved ? SeaReserved / seaNeed : 1;
    }

    private double airShare = 1, seaShare = 1;
    internal double Unshipped { get; private set; }

    internal double Share(ArmyFormation group)
    {
        if (SupplyRoute(group) is not { } lift) return group.Mission?.Lift == null ? 1 : 0;
        if (!Bridge(group)) return 1;
        return lift.Mode != "airport" ? seaShare : double.IsFinite(Cost(lift)) ? airShare : 0;
    }

    internal FieldCargo Allocate(FieldCargo shipment, double share)
    {
        Unshipped += shipment.Tons * (1 - share);
        return shipment.Scale(share);
    }
}
