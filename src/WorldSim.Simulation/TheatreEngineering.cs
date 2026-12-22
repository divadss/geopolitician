using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class TheatreEngineering
{
    internal static double Weather(PhysicalRegion? atlas, int month, double latitude, double wet, double baseline)
    {
        var local = latitude < 0 ? (month + 5) % 12 + 1 : month;
        double Climate(string key) => atlas?.Climate?.Shares.GetValueOrDefault(key) ?? 0;
        var cold = Climate("Continental") + Climate("Polar");
        var thaw = local is 3 or 4 or 10 or 11 ? cold * wet : 0;
        var snow = local is 12 or 1 or 2 ? cold * (.3 + .7 * wet) : 0;
        var heat = local is >= 6 and <= 9 ? Climate("Arid") : 0;
        var rain = local is >= 5 and <= 10 ? Climate("Tropical") * wet : 0;
        return Math.Clamp(baseline * (1 - .30 * thaw - .16 * snow - .12 * heat - .18 * rain), .22, 1);
    }

    internal static TheatreWorks Advance(TheatreWorks? old, FieldForce left, FieldForce right,
        double water, double wetland, double intensity, double weather, bool contested)
    {
        static double Engineers(FieldForce f) => f.Engaged == 0 ? 0 : Math.Clamp(
            Math.Min(1, f.SupportPersonnel / 650d) * (.25 + .35 * f.Experience + .4 * f.Equipment) *
            f.Delivery * f.Parts, 0, 1);
        var a = Engineers(left);
        var b = Engineers(right);
        var river = old?.River ?? Math.Clamp(Math.Sqrt(water) * 2 + wetland, 0, 1);
        double Mine(double previous, double local, double enemy) => Math.Clamp(previous +
            (contested ? .009 * local : 0) - .013 * enemy * weather - .0003, 0, .85);
        double Depth(double previous, double local, FieldForce f) => Math.Clamp(previous +
            (f.Posture == "Entrench" ? .017 : .006) * local * weather - .0015 * intensity, 0, 1);
        var bridge = Math.Clamp((old?.BridgeDamage ?? 0) + (contested ? .042 * river * intensity : 0) -
            .034 * weather * Math.Max(a, b), 0, 1);
        return new(river, bridge, Mine(old?.MinesA ?? 0, a, b), Mine(old?.MinesB ?? 0, b, a),
            Depth(old?.DepthA ?? 0, a, left), Depth(old?.DepthB ?? 0, b, right), a, b);
    }

    internal static double Obstruction(TheatreWorks w, bool advanceA, bool crossing)
    {
        var depth = advanceA ? w.DepthB : w.DepthA;
        var clearance = advanceA ? w.EngineersA : w.EngineersB;
        var defences = (advanceA ? w.MinesB : w.MinesA) + .13 * Math.Floor(depth * 3);
        var bridging = crossing ? w.River * (.35 + w.BridgeDamage) * (1 - .7 * clearance) : 0;
        return defences + bridging;
    }
}
