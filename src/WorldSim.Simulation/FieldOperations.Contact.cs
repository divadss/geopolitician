using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    private readonly ILookup<string, (string Neighbour, double Km)> borders = network.Links
        .Where(l => !l.SeaCrossing && l.BorderKm > 0)
        .SelectMany(l => new[] { (l.From, l.To, l.BorderKm!.Value), (l.To, l.From, l.BorderKm.Value) })
        .ToLookup(x => x.Item1, x => (x.Item2, x.Value));

    internal const double MaxSectorKm = 600;
    internal static double Frontage(double width, double boundary, int days, double rough, double effort) =>
        boundary <= 0 ? width : Math.Min(MaxSectorKm, TheatreFrontage(width, boundary, days, rough, effort));

    internal static double TheatreFrontage(double width, double boundary, int days, double rough, double effort)
    {
        if (boundary <= 0) return width;
        var maturity = Unit((days - 60) / 120d) * effort;
        // A limited incursion uses only part of a long boundary. Deeper
        // penetration can fan out beyond the original crossing.
        var accessible = boundary * (1 - .55 * rough);
        return Math.Max(1, width + (.2 + .55 * maturity) *
            (Math.Clamp(accessible, width * .35, width * (1.35 + maturity)) - width));
    }

    internal static int ContactDays(FieldFront? previous, DateOnly date, ImmutableArray<ContactSector> sectors)
    {
        if (!sectors.Any(s => s.Hours > 0 && s.EngagedA > 0 && s.EngagedB > 0)) return 0;
        return previous != null && previous.On.DayNumber + 1 == date.DayNumber
            ? previous.ConsecutiveContactDays + 1 : 1;
    }

    // Geometry is reconstructed from adjacent positions on the previous line.
    // A bend can lengthen the line, but cannot create extra troops.
    internal static double ContactLength(FieldFront? previous, double width, double depth)
    {
        if (previous == null || previous.Sectors.Length < 2) return width;
        var line = previous.Sectors;
        var step = width / line.Length;
        var length = step;
        for (var i = 1; i < line.Length; i++)
        {
            var offset = depth * .5 * (line[i].A - line[i].B - line[i - 1].A + line[i - 1].B);
            length += Math.Sqrt(step * step + offset * offset);
        }
        return Math.Min(width * 1.75, length);
    }

    internal static int[] Distribute(int troops, int count, int focus, int secondary, double concentration)
    {
        double Weight(int i) => 1 + (i == focus ? concentration : i == secondary ? .6 * concentration : 0);
        // Preserve the summation order at rounding boundaries without keeping
        // a second array for every force on every day.
        var total = 0d;
        for (int i = 0; i < count; i++) total += Weight(i);
        double cumulative = 0;
        var previous = 0;
        var result = new int[count];
        for (int i = 0; i < count; i++)
        {
            cumulative += Weight(i);
            var end = i == count - 1 ? troops : (int)Math.Round(troops * cumulative / total);
            result[i] = end - previous;
            previous = end;
        }
        // Rounding a patrol across a broad frontage must not leave the
        // chosen approach empty when both forces reach it.
        if (troops > 0 && result[focus] == 0)
        {
            result[Array.IndexOf(result, result.Max())]--;
            result[focus]++;
        }
        return result;
    }

    // Holding ground does not imply firing all day. Away from the main
    // effort, thin screens and poor visibility make contact intermittent.
    // An existing clash is more likely to persist than a fresh one to start.
    internal static double ContactChance(ContactSector prior, int left, int right, double km, double tempo,
        double weather, double rough, bool main)
    {
        if (left <= 0 || right <= 0 || tempo <= 0) return 0;
        if (main || prior.PocketA > 0 || prior.PocketB > 0) return 1;
        var density = Unit(Math.Min(left, right) / Math.Max(1, 65 * km));
        var continuity = prior.Hours > 0 ? .12 : 0;
        var chance = .18 + .49 * tempo + .24 * density + continuity + .08 * Math.Abs(prior.Momentum) -
            .12 * rough - .1 * (1 - weather);
        return Math.Clamp(chance, .05, .97);
    }

    // Hours and intensity are distinct. Daily losses include a small persistent
    // component during contact, with an additional risk for prolonged fighting.
    internal static double ContactRisk(FieldFront line, ConflictSide side, ReadOnlySpan<int> assigned = default)
    {
        var forces = line.Side(side);
        var risk = 0d;
        var allocated = 0;
        // A quiet stretch reduces total exposure. It must not increase the
        // intensity of every other sector through the normalizing average.
        var intensity = 0d;
        var active = 0;
        foreach (var sector in line.Sectors)
        {
            intensity += sector.Intensity;
            if (sector.Hours > 0) active++;
        }
        var mean = Math.Max(.001, intensity / Math.Max(1, active));
        for (int index = 0; index < line.Sectors.Length; index++)
        {
            var sector = line.Sectors[index];
            var total = side == ConflictSide.A ? sector.EngagedA : sector.EngagedB;
            var people = assigned.IsEmpty ? total : assigned[index];
            allocated += people;
            if (sector.Hours == 0 || people == 0) continue;
            var pace = Math.Clamp(line.Intensity * sector.Intensity / mean, 0, 1);
            var density = total * line.Sectors.Length / Math.Max(1d, forces.Engaged);
            var retreat = (side == ConflictSide.A ? -sector.Momentum : sector.Momentum) > .05;
            risk += people * (.055 + .945 * pace) * (.44 + .56 * sector.Hours / 16d) *
                Math.Clamp(.8 + .2 * density, .8, 1.5) * (retreat ? 1.22 : 1);
        }
        if (allocated > 0) return risk / allocated;
        return assigned.IsEmpty ? line.Intensity : 0;
    }
}
