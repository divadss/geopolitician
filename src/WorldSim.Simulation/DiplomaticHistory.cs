using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// A promise belongs to the provider. The experience belongs to the government
// which received (or was denied) assistance. Neither account is mirrored.
internal static class DiplomaticHistory
{
    internal readonly record struct Entry(string Partner, DiplomaticExperience Experience);
    internal const int Partners = 64;
    internal const int Episodes = 12;

    internal static double Trust(CountryState country, string partner)
    {
        foreach (var memory in country.Society?.Relations ?? [])
            if (memory.Partner == partner) return memory.Trust;
        return 50;
    }

    internal static double Reliability(CountryState country) => country.Society?.Office?.Reliability ?? 50;

    internal static double Affinity(CountryState observer, CountryState other) =>
        .24 * (Trust(observer, other.Id) - 50) + .18 * (Reliability(other) - 50);

    internal static double Guarantee(double initial, CountryState protectedState, CountryState guarantor) =>
        ForeignOffice.Guarantee(initial, Reliability(guarantor), Trust(protectedState, guarantor.Id));

    internal static ImmutableArray<DiplomaticMemory> Settle(string id, ImmutableArray<DiplomaticMemory> previous,
        DateOnly date, SecurityState? security, IEnumerable<WorldEvent> events, List<Entry>? additions = null)
    {
        void Note(string partner, string kind, string topic, DateOnly on, double points, int months, string? cause = null) =>
            (additions ??= []).Add(new(partner, new(kind, topic, on, points, months, cause)));

        var since = date.AddMonths(-1);
        foreach (var e in events)
        {
            if (e.CountryId != id || e.PartnerCountryId is not { } donor || e.Date <= since || e.Date > date) continue;
            if (e.Type is "aid_delivered" or "arms_delivery")
                Note(donor, "Aid received", e.Type == "arms_delivery" ? "Military assistance" : "Humanitarian assistance",
                    e.Date, 1.5, 18, e.Id);
            if (e.Type == "hybrid_exposed")
                Note(donor, "Interference exposed", "Intelligence", e.Date, -9, 48, e.Id);
            if (e.Type == "claim_challenged")
                Note(donor, "Claim disputed", "Diplomatic pressure", e.Date, -6, 36, e.Id);
        }
        // Most convoys arrive between monthly closes. The assignment ledger
        // retains their delivery date even after the day's journal has rotated.
        foreach (var mission in security?.WarRelations?.Missions ?? [])
            if (mission.Recipient == id && mission.Delivered && mission.Arrival > since && mission.Arrival < date)
                Note(mission.Donor, "Aid received", "Military assistance", mission.Arrival, 1.5, 18,
                    FormattableString.Invariant($"{mission.Arrival:yyyyMMdd}/arms/{mission.War}/{mission.Donor}/{id}"));
        foreach (var war in security?.Disputes ?? [])
        {
            if (war.DomesticOpposition != null || war.SideA != id && war.SideB != id || war.WarSince is not { } start || start > date) continue;
            var other = war.SideA == id ? war.SideB : war.SideA;
            if (start > since)
                Note(other, "Outbreak of war", "Conflict", start, war.Initiator == other ?
                    -25 - 10 * (war.Responsibility?.Severity ?? 0) : -16, 120);
            if (war.PeaceOn is { } end && end <= date)
            {
                if (end > since) Note(other, "Peace signed", "Conflict", end, 3, 36);
            }
            else if (start <= since)
                Note(other, "At war", "Conflict", date, -1.5, 24);
            foreach (var ally in war.Members())
                if (ally.Ally == id && ally.On > since && ally.On <= date)
                    Note(ally.CountryId, "Ally joined", "Collective defense", ally.On, 6, 60);
        }
        if (previous.IsEmpty && additions == null) return previous;

        var notes = additions?.Where(a => a.Partner != id && a.Experience.On <= date)
            .ToLookup(a => a.Partner, a => a.Experience);
        var result = new List<DiplomaticMemory>(previous.Length + (notes?.Count ?? 0));
        foreach (var item in previous)
            if (item.Partner != id)
                result.Add(Close(item, notes?[item.Partner], date));
        if (notes != null)
            foreach (var group in notes)
                if (!previous.Any(p => p.Partner == group.Key))
                    result.Add(Close(new(group.Key, 50, 0, 0, group.Max(g => g.On)), group, date));

        // Preserve a costly betrayal ahead of a series of routine contacts.
        // Dormant records can be dropped, ongoing obligations live in the agenda.
        return [.. result.Where(r => r.Experiences != null || r.Baseline == null || r.Baseline != 50 ||
            r.Honoured != 0 || r.Breaches != 0).OrderByDescending(r => Math.Abs(r.Trust - 50) +
                Math.Max(0, 5 - (date.DayNumber - r.LastContact.DayNumber) / 60d))
            .ThenBy(r => r.Partner, StringComparer.Ordinal).Take(Partners)
            .OrderByDescending(r => r.LastContact).ThenBy(r => r.Partner, StringComparer.Ordinal)];
    }

    private static DiplomaticMemory Close(DiplomaticMemory old, IEnumerable<DiplomaticExperience>? notes, DateOnly date)
    {
        var baseline = old.Baseline ?? old.Trust;
        if (old.Experiences == null && notes == null) return old;
        var entries = new List<DiplomaticExperience>(old.Experiences ?? []);
        int kept = old.Honoured, broken = old.Breaches;
        var last = old.LastContact;
        if (notes != null)
            foreach (var note in notes.OrderBy(n => n.On).ThenBy(n => n.EventId, StringComparer.Ordinal))
            {
                var i = entries.FindIndex(e => e.Kind == note.Kind && e.Topic == note.Topic && e.Confidential == note.Confidential);
                var added = note;
                if (i >= 0)
                {
                    var prior = entries[i];
                    if (prior.On >= note.On && prior.EventId == note.EventId) continue;
                    // Repeated monthly fighting and aid form one running memory.
                    var limit = note.Kind == "At war" ? 22 : note.Kind == "Aid received" ? 9 : 35;
                    added = note with { Points = Math.Clamp(prior.Effect(note.On) + note.Points, -limit, limit) };
                    entries.RemoveAt(i);
                }
                if (!note.Confidential && note.Kind is "Agreement fulfilled" or "Ally joined") kept++;
                if (!note.Confidential && note.Kind is "Repudiation" or "Ally refused" or "Guarantee refused" or "Joint defence abandoned") broken++;
                if (note.On > last) last = note.On;
                entries.Add(added);
            }
        var active = entries.Select(e => (Item: e, Value: e.Effect(date))).Where(e => Math.Abs(e.Value) >= .05)
            .OrderByDescending(e => Math.Abs(e.Value)).Take(Episodes).ToArray();
        return new(old.Partner, Math.Clamp(baseline + active.Sum(e => e.Value), 0, 100), kept, broken, last)
        {
            Baseline = baseline,
            Experiences = active.Length == 0 ? null : [.. active.Select(e => e.Item).OrderByDescending(e => e.On)]
        };
    }
}
