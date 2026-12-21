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

    internal static int ContactCapacity(double width, double depth, double effort, double supply, double training, CampaignTuning tuning) =>
        (int)Math.Max(100, (110 + 95 * depth) * width * (1 + effort * .68 * supply) *
            (.72 + .28 * training) * tuning.Frontage);

    internal static double Endurance(double strain, double support, double importance, CampaignTuning tuning) =>
        strain / Math.Clamp(1 + (tuning.Persistence - 1) * Math.Clamp(support * importance, 0, 1), .6, 2);

    internal static double CargoCoverage(FieldCargo available, FieldCargo need)
    {
        static double Ratio(double value, double required) => required > 0 ? Math.Min(1, value / required) : 1;
        return .25 * Ratio(available.Fuel, need.Fuel) + .35 * Ratio(available.Ammunition, need.Ammunition) +
               .25 * Ratio(available.Food, need.Food) + .15 * Ratio(available.Parts, need.Parts);
    }

    internal static RegionalWarehouse Consume(FieldCargo stock, FieldCargo incoming, FieldCargo local, FieldCargo demand,
        FieldCargo forwarded, FieldCargo received, double repairs)
    {
        var available = forwarded.ShortOf(stock).Plus(incoming).Plus(local).Plus(received);
        return new(demand.ShortOf(available), demand, incoming, local, forwarded, received, CargoCoverage(available, demand), repairs)
        { Used = available.Minimum(demand) };
    }

    internal static int FrontLimit(int available, double effort, int links, double shortage)
    {
        var staff = Math.Sqrt(Math.Max(0, available) / 17000d) * (1 - .6 * shortage);
        return Math.Clamp((int)Math.Ceiling(staff * (.5 + effort)), 1, Math.Max(1, links));
    }
}
