using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // Refine uniformly so average territorial control is invariant. Split
    // integer strengths exactly and keep isolation clocks on both halves.
    internal static ImmutableArray<ContactSector> Subdivide(ImmutableArray<ContactSector> line)
    {
        var result = ImmutableArray.CreateBuilder<ContactSector>(2 * line.Length);
        foreach (var lane in line)
        {
            result.Add(lane with { EngagedA = lane.EngagedA / 2, EngagedB = lane.EngagedB / 2 });
            result.Add(lane with { EngagedA = lane.EngagedA - lane.EngagedA / 2, EngagedB = lane.EngagedB - lane.EngagedB / 2 });
        }
        return result.MoveToImmutable();
    }

    internal static double FuelDemand(double intensity, double movement, int vehicles, int personnel) =>
        (.09 + .24 * intensity + .56 * Unit(movement)) * (.65 + Unit(vehicles * 20d / personnel));

    // The ends of the line are open. A penetration on only one flank is a salient.
    // For an invading force, the original boundary is still a way out until a
    // counterattack has actually severed an adjacent part of its bridgehead.
    internal static ImmutableArray<ContactSector> Pockets(ImmutableArray<ContactSector> sectors,
        ImmutableArray<ContactSector>? previous, bool presentA, bool presentB, int axes = 1,
        ImmutableArray<FrontSite> sites = default, FieldForce? a = null, FieldForce? b = null)
    {
        if (previous is not { } old) return sectors;
        var result = sectors.ToBuilder();
        for (int i = 0; i < sectors.Length; i++)
            result[i] = sectors[i] with
            {
                PocketA = 0,
                PocketB = 0,
                HeldA = old[i].HeldA || old[i].A >= .10,
                HeldB = old[i].HeldB || old[i].B >= .10
            };
        if (!presentA || !presentB) return result.MoveToImmutable();
        Mark(true);
        Mark(false);
        return result.MoveToImmutable();

        void Mark(bool left)
        {
            double Held(ContactSector sector) => left ? sector.A : sector.B;
            int Days(int i) => left ? old[i].PocketA : old[i].PocketB;
            bool Closed(int i) => Held(sectors[i]) <= .03 && (left ? sectors[i].B : sectors[i].A) >= .92;
            bool Lost(int i) => left ? result[i].HeldA : result[i].HeldB;
            int start = -1;
            for (int end = 0; end < sectors.Length; end++)
            {
                if (end > 0 && end * axes / sectors.Length != (end - 1) * axes / sectors.Length) start = -1;
                if (!Closed(end)) continue;
                if (start >= 0 && end - start > 1 && Lost(start) && Lost(end))
                {
                    for (int i = start + 1; i < end; i++)
                    {
                        if (Held(sectors[i]) <= .03 || Held(old[i]) <= .03) continue;
                        var force = left ? a : b;
                        // A functioning terminal inside a pocket allows relief
                        // only when actual supplies still reach this formation.
                        if (force is { Delivery: > .45, Routes: > 0 } && !sites.IsDefaultOrEmpty &&
                            sites.Any(t => t.Kind is "port" or "airport" && t.Lane(sectors.Length) == i &&
                                t.Holder(sectors) == (left ? 1 : -1))) continue;
                        result[i] = left ? result[i] with { PocketA = Days(i) + 1 } : result[i] with { PocketB = Days(i) + 1 };
                    }
                }
                start = end;
            }
        }
    }

    // Orders use the previous report. Better reconnaissance shortens the
    // review cycle. Loss of contact, rest and cut-off supplies take precedence.
    internal static string? Posture(FieldForce? last, bool defending, bool cutOff, bool present, int activeDays)
    {
        if (!present) return null;
        if (last == null || last.Engaged == 0) return defending ? "Entrench" : "Probe";
        if (cutOff && last.Ammunition > .15 && last.Rest == 0) return "Break out";
        if (last.Rest > 0 || last.Isolation >= 5 || last.Ammunition < .15 || last.Fuel < .12) return "Conserve";
        var interval = 7 - (int)Math.Round(3 * last.Recon);
        if (activeDays % interval != 0 && last.Posture != null && last.Posture is not ("Break out" or "Prepared offensive" or "Offensive preparation")) return last.Posture;
        if (last.Fatigue > .72 || last.Ammunition < .32 && last.Delivery < .5) return "Conserve";
        if (defending) return "Entrench";
        return last.Ammunition > .5 && last.Fuel > .4 && last.Delivery >= .35 ? "Push forward" : "Probe";
    }

    private static double PocketPressure(ContactSector sector) =>
        Math.Min(22, 2 * sector.PocketB) - Math.Min(22, 2 * sector.PocketA);

    internal static double Collapse(FieldFront front, ConflictSide side)
    {
        var isolated = Unit(front.Side(side).Isolation / 21d);
        var pockets = front.Sectors.Average(s => Unit((side == ConflictSide.A ? s.PocketA : s.PocketB) / 10d));
        return isolated + (1 - isolated) * pockets;
    }
}
