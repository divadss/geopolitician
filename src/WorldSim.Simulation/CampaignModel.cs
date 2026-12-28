using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Shared by the daily simulation and the historical calibration runner.
// None of these inputs contains the desired end date or the casualty total.
internal sealed record CampaignTuning(double Freight, double Frontage, double Persistence, double Combat)
{
    internal static readonly CampaignTuning Default = new(1.3, 1.3, .7, 1.3);
}

internal static class CampaignModel
{
    internal const int SquadSize = 10;

    // Extra exposure to concentrated opening fires. Guns dispersed across a
    // large army give ordinary fire support, already in the field calculation.
    // The opening reserve runs down even if combat stops and restarts.
    internal static double ConcentratedFire(FieldForce attacker, FieldForce target, int day,
        double tempo, double works, double hours)
    {
        if (day < 1 || hours <= 0 || attacker.Guns <= 0 || attacker.Rest > 0 ||
            attacker.Ammunition < .25 || target.Engaged == 0 || attacker.Engaged == 0) return 0;
        var density = Math.Clamp((attacker.Guns * 1000d / Math.Max(1, attacker.Committed) - 3) / 4, 0, 1);
        var reserve = Math.Exp(-(day - 1) / 5d);
        var sustained = Math.Clamp((tempo - .65) / .2, 0, 1) * attacker.Delivery;
        var readiness = attacker.Ammunition * (.4 + .6 * attacker.Recon) * Math.Min(1, hours / 8);
        var fire = Math.Min(attacker.Guns, attacker.Engaged / 12d) * readiness * Math.Clamp(tempo, 0, 1) *
            (1 - .7 * works) * density * (3 * reserve + 1.65 * sustained);
        return Math.Min(target.Engaged * .035, fire);
    }

    internal static int Establishment(ArmyFormation group, int count) =>
        group.Establishment == 0 ? 0 : (int)Math.Round((double)group.Establishment * count / Math.Max(1, group.Personnel));

    internal static double Staffing(ArmyFormation group) =>
        Math.Min(1, group.Personnel / (double)Math.Max(1, group.Establishment > 0 ? group.Establishment : group.Personnel)) *
        (group.ServiceType switch { "Mobilized" => .7, "Reserve" => .88, _ => 1 });

    internal static FieldCargo Consumption(double people, double heavy, double tempo, double moving)
    {
        var motor = Math.Clamp(heavy, 0, 1);
        var activity = Math.Clamp(tempo, 0, 1);
        return new FieldCargo(2 + (4 + 16 * motor) * (.25 + activity + moving),
            1 + (7 + 7 * motor) * activity, 3, 1 + motor * (1 + 3 * activity + moving)).Scale(people / 1000);
    }

    internal static double Throughput(double active, double readiness, double mobilisation, double rail, CampaignTuning tuning) =>
        active * (.003 + .006 * readiness + .004 * mobilisation) * (.55 + .45 * rail) * tuning.Freight;

    // Wide, sparsely connected regions cannot sustain the same density of
    // battalions as built-up corridors. Only functioning routes count.
    internal static double TheatreScale(double population, double area, int routes, double delivery)
    {
        var density = Math.Clamp(Math.Log10(1 + population / Math.Max(1, area)) / 2, 0, 1.5);
        var connections = Math.Clamp(routes / 3d, 0, 1);
        var network = .25 + .75 * density;
        return Math.Clamp(network * (.8 + .2 * connections) * (.8 + .2 * delivery), .23, 1.4);
    }

    internal static int ContactCapacity(double width, double depth, double effort, double supply, double training, CampaignTuning tuning) =>
        (int)Math.Max(100, (110 + 95 * depth) * width * (1 + effort * .68 * supply) *
            (.72 + .28 * training) * tuning.Frontage);

    internal static double Endurance(double strain, double support, double importance, CampaignTuning tuning) =>
        strain / Math.Clamp(1 + (tuning.Persistence - 1) * Math.Clamp(support * importance, 0, 1), .6, 2);

    internal static double CargoCoverage(FieldCargo available, FieldCargo need) =>
        Coverage(available.Minimum(need), need);

    private static double Coverage(FieldCargo issued, FieldCargo need)
    {
        static double Ratio(double value, double required) => required > 0 ? Math.Min(1, value / required) : 1;
        return .25 * Ratio(issued.Fuel, need.Fuel) + .35 * Ratio(issued.Ammunition, need.Ammunition) +
               .25 * Ratio(issued.Food, need.Food) + .15 * Ratio(issued.Parts, need.Parts);
    }

    internal static RegionalWarehouse Consume(FieldCargo stock, FieldCargo incoming, FieldCargo local, FieldCargo demand,
        FieldCargo forwarded, FieldCargo received, double repairs, ImmutableArray<FreightShipment> onRoute = default,
        double shoreTons = 0)
    {
        var available = forwarded.ShortOf(stock).Plus(incoming).Plus(local).Plus(received);
        var issued = available.Minimum(demand);
        return new(demand.ShortOf(available), demand, incoming, local, forwarded, received, Coverage(issued, demand), repairs)
        { Used = issued, OnRoute = onRoute.IsDefault ? [] : onRoute, ShoreTons = shoreTons };
    }

    // A planning span in km, not a minimum number of simultaneous battles.
    internal static int Axes(double width, int lanes) =>
        Math.Clamp((int)Math.Ceiling(width / 160), 1, Math.Max(1, lanes));

    internal static double Dispersion(double km, int assigned, double shortage) =>
        km <= 0 ? 0 : .25 * Math.Clamp(1 - assigned * (1 - .6 * shortage) / (km * 110), 0, 1);

    internal static int FrontLimit(int available, double effort, int links, double shortage)
    {
        var staff = Math.Sqrt(Math.Max(0, available) / 17000d) * (1 - .6 * shortage);
        return Math.Clamp((int)Math.Ceiling(staff * (.5 + effort)), 1, Math.Max(1, links));
    }
}
