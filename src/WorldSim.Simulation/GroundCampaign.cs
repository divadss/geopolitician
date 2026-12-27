using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Several simultaneous fronts in a war still consume one calendar day
// for a national training rotation. Use the same roster for depot selection.
internal sealed class GroundCampaign
{
    internal int Days { get; private set; }
    internal HashSet<string> Regions { get; } = new(StringComparer.Ordinal);

    internal static void Include(DisputeState war, BattleState battle, FieldFront line, HashSet<string> countries)
    {
        // The local defender also faces an unopposed invasion. Other allies
        // qualify once troops have actually reached this front.
        countries.Add(battle.LocalParties?.SideA ?? war.SideA);
        countries.Add(battle.LocalParties?.SideB ?? war.SideB);
        IncludeUnits(line.Left);
        IncludeUnits(line.Right);

        void IncludeUnits(FieldForce side)
        {
            foreach (var unit in side.Report?.Units ?? [])
                if (unit.Present > 0) countries.Add(unit.Country);
        }
    }

    internal static int? Record(WarMandate member, HashSet<string>? countries, DisputeState? before,
        DisputeState war, DateOnly on)
    {
        if (member.Left != null || member.Joined > on || countries?.Contains(member.Country) != true)
            return member.GroundDays;
        if (member.GroundDays is int days) return days + 1;
        return before != null && before.WarSince == war.WarSince && member.Joined < on
            ? LegacyDays(before, member.Country, member.Joined, on.AddDays(-1)) + 1 : 1;
    }

    // Older saves have no record of overlapping dates. Credit the longest
    // local front, bounded by the country's membership and actual war days.
    // A supporting contingent's presence only documents the reported day.
    private static int LegacyDays(DisputeState war, string id, DateOnly joined, DateOnly through)
    {
        var days = 0;
        foreach (var b in war.Battles)
        {
            if (b.Line is not { LimitedTheatre: false } line || b.ActiveDays <= 0) continue;
            if ((b.LocalParties?.SideA ?? war.SideA) == id || (b.LocalParties?.SideB ?? war.SideB) == id)
                days = Math.Max(days, b.ActiveDays);
            else if (days == 0 && line.On >= joined && line.On <= through &&
                (Present(line.Left, id) || Present(line.Right, id))) days = 1;
        }
        var elapsed = through.DayNumber - joined.DayNumber + 1;
        return Math.Max(0, Math.Min(days, Math.Min(war.Chronicle?.Days ?? elapsed, elapsed)));

        static bool Present(FieldForce side, string id)
        {
            foreach (var u in side.Report?.Units ?? [])
                if (u.Country == id && u.Present > 0) return true;
            return false;
        }
    }

    internal static Dictionary<string, GroundCampaign> Current(ImmutableArray<DisputeState> disputes, DateOnly through)
    {
        var result = new Dictionary<string, GroundCampaign>(StringComparer.Ordinal);
        var local = new HashSet<string>(StringComparer.Ordinal);
        foreach (var war in disputes)
        {
            if (war.WarSince is not { } since || since > through || war.PeaceOn != null ||
                war.Initiator == null && !WarEffort.InheritedFront(war)) continue;
            foreach (var b in war.Battles)
            {
                if (b.ClosedOn != null || b.CeasefireUntil != null || b.Suspended || b.ActiveDays <= 0 ||
                    b.Line is not { LimitedTheatre: false } line || line.On > through) continue;
                local.Clear();
                Include(war, b, line, local);
                foreach (var id in local)
                {
                    if (!war.Involves(id, through)) continue;
                    var member = WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id, active: true);
                    if (member?.Joined > through) continue;
                    var days = member?.GroundDays ?? LegacyDays(war, id, member?.Joined ?? since, through);
                    if (days == 0) continue;
                    if (!result.TryGetValue(id, out var campaign)) result[id] = campaign = new();
                    campaign.Days = Math.Max(campaign.Days, days);
                    campaign.Regions.Add(b.RegionId);
                }
            }
        }
        return result;
    }
}
