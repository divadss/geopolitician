using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class FieldOperations
{
    // A coalition partner can be holding a quiet sector while another is
    // fighting. For older saves without a complete roster use the old share.
    internal static int? Posted(FieldFront line, BattleParticipation member, Span<int> sectors)
    {
        if (member.ActorName != null || line.Side(member.Side).Report is not { } report) return null;
        sectors.Clear();
        var present = 0;
        var engaged = 0;
        foreach (var unit in report.Units)
        {
            if (unit.Country != member.CountryId || unit.Present <= 0) continue;
            if (unit.Position is not { } position) return null;
            present += unit.Present;
            for (int i = 0; i < position.Strength.Length; i++)
            {
                var count = position.Strength[i];
                sectors[position.First + i] += count;
                engaged += count;
            }
        }
        return present == 0 || member.DeployedPersonnel is { } expected && present != expected ? null : engaged;
    }

    // Carry only the strain of people who can still be in this formation.
    // A reinforcement column has its own travel fatigue on the army ledger.
    private static double RetainedStrain(FieldPosition? last, int people, int arrived) =>
        last == null || people <= 0 ? 0 : last.Strain * (Math.Min(last.Present, Math.Max(0, people - arrived)) / (double)people);

    // Army fatigue and participant readiness are percentages, whereas
    // staffing and field strain are fractions. Use the larger burden to
    // avoid charging the same troops twice for an arduous deployment.
    internal static double UnitReadiness(double readiness, double staffing, double fatigue, double strain) =>
        Math.Round(Unit(readiness / 100) * (1 - .4 * Math.Max(Unit(fatigue / 100), strain)) * (.65 + .35 * staffing), 4);

    private sealed class Posting(int index, int people, FieldPosition? last, double readiness = 0, int arrived = 0)
    {
        internal readonly int Index = index;
        internal readonly int People = people;
        internal readonly FieldPosition? Last = last;
        internal readonly double Readiness = readiness;
        internal int Support, Forming, Forward;
        internal int Available => People - Support - Forming;
        internal readonly double Strain = RetainedStrain(last, people, arrived);
    }

    private const int SmallRoster = 8;

    // The equipment ledger is keyed by country and formation. Coalesce any
    // split contributions to that key before attaching gear or reusing an
    // earlier position. Reinforcements still in transit stay separate.
    private static ImmutableArray<UnitArrival> Consolidate(ImmutableArray<UnitArrival> rows)
    {
        static bool HasSplit(ImmutableArray<UnitArrival> rows)
        {
            for (int i = 1; i < rows.Length; i++)
            {
                var row = rows[i];
                if (row.Present <= 0) continue;
                for (int j = 0; j < i; j++)
                    if (rows[j].Present > 0 && rows[j].Formation == row.Formation && rows[j].Country == row.Country)
                        return true;
            }
            return false;
        }
        if (rows.Length <= SmallRoster && !HasSplit(rows)) return rows;
        var seen = new Dictionary<(string, string), int>(rows.Length);
        ImmutableArray<UnitArrival>.Builder? result = null;
        for (var i = 0; i < rows.Length; i++)
        {
            var unit = rows[i];
            var key = (unit.Country, unit.Formation);
            if (unit.Present <= 0 || seen.TryAdd(key, result?.Count ?? i))
            {
                result?.Add(unit);
                continue;
            }
            result ??= rows[..i].ToBuilder();
            var index = seen[key];
            var first = result[index];
            var total = checked(first.Present + unit.Present);
            result[index] = first with
            {
                Present = total,
                Arrived = first.Arrived + unit.Arrived,
                Integrating = first.Integrating + unit.Integrating,
                Readiness = (first.Readiness * first.Present + unit.Readiness * unit.Present) / total
            };
        }
        return result?.DrainToImmutable() ?? rows;
    }

    // Match two independently conserved ledgers: who arrived, and how many
    // soldiers hold each sector. One formation can span multiple adjacent
    // sectors. The headquarters is at the median assigned soldier, not the
    // centre of the province. No personnel are added for the map.
    internal static FieldForce Deploy(FieldForce force, ConflictSide side, ImmutableArray<ContactSector> sectors,
        FieldFront? previous, DateOnly date, int focus)
    {
        if (force.Report is not { } report) return force;
        var number = previous?.Side(side).Report?.LastUnitNumber ?? 0;
        if (force.Committed == 0)
            return number == 0 ? force : force with { Report = report with { LastUnitNumber = number } };
        var prior = previous != null && previous.On.DayNumber + 1 == date.DayNumber ? previous.Side(side).Report : null;
        var previousUnits = prior?.Units ?? [];
        // Most reports have only a handful of units. Avoid building a hash
        // table on every small front, but keep long coalition rosters linear.
        var old = previousUnits.Length > SmallRoster ? new Dictionary<(string, string), FieldPosition>(previousUnits.Length) : null;
        if (old != null)
            foreach (var u in previousUnits)
                if (u.Position != null) old[(u.Country, u.Formation)] = u.Position;
        FieldPosition? PreviousPosition(UnitArrival unit)
        {
            if (old != null) return old.GetValueOrDefault((unit.Country, unit.Formation));
            foreach (var u in previousUnits)
                if (u.Country == unit.Country && u.Formation == unit.Formation && u.Position != null) return u.Position;
            return null;
        }
        var roster = Consolidate(report.Units);
        var postings = new List<Posting>(roster.Length + 1);
        var remaining = force.Committed;
        var integrating = 0;
        var forming = 0;
        for (int i = 0; i < roster.Length; i++)
        {
            var unit = roster[i];
            if (unit.Present <= 0) continue;
            var last = PreviousPosition(unit);
            integrating += unit.Integrating;
            var total = (int)(.32 * integrating);
            postings.Add(new(i, unit.Present, last, unit.Readiness ?? 0, unit.Arrived) { Forming = total - forming });
            forming = total;
            remaining -= unit.Present;
        }
        if (remaining > 0) postings.Add(new(-1, remaining, prior?.Unassigned));

        var eligible = force.Committed - forming;
        var assigned = 0;
        var support = 0;
        var need = force.Engaged;
        foreach (var posting in postings)
        {
            assigned += posting.People - posting.Forming;
            var target = (int)((long)assigned * force.SupportPersonnel / Math.Max(1, eligible));
            posting.Support = target - support;
            support = target;
            posting.Forward = Math.Min(posting.Available, posting.Last?.Forward ?? 0);
            need -= posting.Forward;
        }

        // Retain yesterday's assignments first. Shrink the most worn part of
        // the line or fill the gap with rested personnel. Additional relief
        // cannot exceed the rotation budget already funded by supply.
        if (postings.Count > 1)
            postings.Sort(static (a, b) =>
            {
                var strain = a.Strain.CompareTo(b.Strain);
                if (strain != 0) return strain;
                var preparation = b.Readiness.CompareTo(a.Readiness);
                if (preparation != 0) return preparation;
                var ready = b.Available.CompareTo(a.Available);
                return ready != 0 ? ready : a.Index.CompareTo(b.Index);
            });
        var relief = Math.Max(0, force.Rotated - Math.Max(0, need));
        for (int i = postings.Count - 1; i >= 0 && need < 0; i--)
        {
            var rest = Math.Min(postings[i].Forward, -need);
            postings[i].Forward -= rest;
            need += rest;
        }
        var tired = postings.Count - 1;
        for (int i = 0; i < postings.Count; i++)
        {
            var fresh = postings[i];
            var fill = Math.Min(need, fresh.Available - fresh.Forward);
            fresh.Forward += fill;
            need -= fill;
            while (relief > 0 && tired > i && fresh.Available > fresh.Forward)
            {
                var worn = postings[tired];
                if (worn.Strain - fresh.Strain < .12) break;
                var swap = Math.Min(relief, Math.Min(worn.Forward, fresh.Available - fresh.Forward));
                fresh.Forward += swap;
                worn.Forward -= swap;
                relief -= swap;
                if (worn.Forward == 0) tired--;
            }
        }

        // Preserve lateral order even when sectors are subdivided. Newly
        // deployed columns join at an end, without splitting another unit.
        if (postings.Count > 1)
            postings.Sort(static (a, b) =>
            {
                var along = (a.Last?.Point.Along ?? 1).CompareTo(b.Last?.Point.Along ?? 1);
                return along != 0 ? along : a.Index.CompareTo(b.Index);
            });
        var units = roster.ToBuilder();
        FieldPosition? unassigned = null;
        var lane = 0;
        var used = 0;
        var reserves = 0;
        foreach (var p in postings)
            if (p.Forward == 0 && p.Last == null) reserves++;
        // Reuse temporary slots across formations. Only the occupied interval
        // of a unit is copied to the durable, immutable daily report.
        Span<int> strength = sectors.Length <= 64 ? stackalloc int[sectors.Length] : new int[sectors.Length];
        var placed = 0;
        foreach (var posting in postings)
        {
            var left = posting.Forward;
            var centre = posting.Last?.Point.Along ?? (focus + .5) / sectors.Length;
            if (left == 0 && posting.Last == null && reserves > 1)
                centre = .5 * centre + .5 * (++placed / (reserves + 1d));
            var first = -1;
            var hours = 0d;
            var quiet = 0;
            var length = 0;
            while (left > 0)
            {
                var sector = sectors[lane];
                var total = side == ConflictSide.A ? sector.EngagedA : sector.EngagedB;
                var take = Math.Min(left, total - used);
                if (take > 0 && first < 0) first = lane;
                if (first >= 0) strength[length++] = take;
                // Use the centre of one actual soldier's slot. Exactly
                // half-way can coincide with the edge of an empty sector.
                var median = left - posting.Forward / 2;
                if (median > 0 && median <= take)
                    centre = (lane + (used + median - .5) / total) / sectors.Length;
                hours += take * sector.Hours;
                if (sector.Hours == 0) quiet += take;
                left -= take;
                used += take;
                if (used == total)
                {
                    lane++;
                    used = 0;
                }
            }

            var index = Math.Clamp((int)(centre * sectors.Length), 0, sectors.Length - 1);
            var held = side == ConflictSide.A ? sectors[index].A : sectors[index].B;
            var share = posting.Forward / (double)posting.People;
            var setback = posting.Forward == 0 ? .19 : share < .5 ? .095 : .028;
            var depth = held - Math.Min(held * .45, setback);
            // Sentries still have duties, but a quiet watch allows half
            // the recovery of an equivalent spell away from the line.
            var rest = (posting.People - posting.Forward + .5 * quiet) / posting.People;
            var strain = Unit(posting.Strain + .005 * hours / posting.People - (.012 + .04 * force.Delivery) * rest);
            var point = new FieldPoint(centre, side == ConflictSide.A ? depth : 1 - depth);
            var position = new FieldPosition(point, first < 0 ? index : first, ImmutableArray.Create(strength[..length]),
                posting.Support, posting.Forming, posting.Available - posting.Forward, Math.Round(strain, 4))
            {
                Number = posting.Index < 0 ? 0 : posting.Last is { Number: > 0 } known ? known.Number : ++number,
                Previous = posting.Last?.Point
            };
            if (posting.Index < 0) unassigned = position;
            else units[posting.Index] = units[posting.Index] with { Position = position };
        }
        return force with { Report = report with { Units = units.DrainToImmutable(), Unassigned = unassigned, LastUnitNumber = number } };
    }
}
