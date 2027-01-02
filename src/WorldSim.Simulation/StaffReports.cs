using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class StaffReports
{
    // Bounded per-member accumulators. The personnel ledger remains authoritative.
    internal static SecurityState Close(SecurityState state, DateOnly date, IReadOnlyDictionary<string, CountryState>? countries = null)
    {
        ImmutableArray<DisputeState>.Builder? changes = null;
        for (int i = 0; i < state.Disputes.Length; i++)
        {
            var war = state.Disputes[i];
            if (war.WarSince == null || war.PeaceOn < date || war.Chronicle?.Strategy is not { } council) continue;
            var members = council.Members.ToBuilder();
            for (int j = 0; j < members.Count; j++)
            {
                var member = members[j];
                if (member.Left < date || member.Briefing?.On >= date) continue;
                var report = CloseMember(war, member, date);
                if (report.Reported > report.Confirmed && member.Limits?.Directive?.Audit != true &&
                    state.Defense.FirstOrDefault(f => f.CountryId == member.Country)?.Council is { Distortion: > 0 } staff)
                    report = report with
                    {
                        Reported = report.Confirmed +
                        (long)Math.Round((report.Reported - report.Confirmed) * (1 - .55 * staff.Distortion))
                    };
                members[j] = member with
                {
                    Briefing = report,
                    OriginalTheatre = member.OriginalTheatre ?? war.Battles.FirstOrDefault()?.RegionId,
                    Review = CampaignObservations.Close(war, member, report, countries?.GetValueOrDefault(member.Country))
                };
            }
            (changes ??= state.Disputes.ToBuilder())[i] = war with
            { Chronicle = war.Chronicle with { Strategy = council with { Members = members.MoveToImmutable() } } };
        }
        return changes == null ? state : state with { Disputes = changes.MoveToImmutable() };
    }

    internal static StaffReport CloseMember(DisputeState war, WarMandate member, DateOnly date)
    {
        var old = member.Briefing ?? new StaffReport(member.Joined, member.Joined, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, null);
        bool contact = false, shortages = false, overloaded = false, retreat = false, blackout = false, advance = false;
        double commitment = 0;
        foreach (var b in war.Battles)
        {
            if (b.Line is not { } line || line.On != date) continue;
            var left = member.Side == (b.LocalParties?.SideA ?? war.SideA);
            if (!left && member.Side != (b.LocalParties?.SideB ?? war.SideB)) continue;
            var side = left ? line.Left : line.Right;
            if (side.Committed <= 0) continue;
            var own = 0;
            if (side.Report is { } report)
                foreach (var unit in report.Units)
                    if (unit.Country == member.Country) own += unit.Present;
            if (own == 0 && (member.Country != member.Side || side.Report?.Units.Length > 0)) continue;
            commitment += own > 0 ? own : side.Committed;
            contact |= line.FoughtOn(date);
            shortages |= side.Delivery < .5 || side.Ammunition < .25;
            overloaded |= side.Congestion > .65 || side.Order?.Overload > .65;
            retreat |= side.Withdrawal != null;
            blackout |= side.Intelligence?.Blackout == true;
            if (b.Track is { Length: > 1 } track && track[^2].On == date.AddDays(-1))
                advance |= left ? line.ControlA > track[^2].A + .001 : line.ControlB > track[^2].B + .001;
        }
        var final = war.PeaceOn == date || member.Left == date;
        var finalize = !blackout && date.DayNumber - old.ConfirmedOn.DayNumber >= (overloaded ? 5 : 3);
        var confirmed = final ? member.Killed : finalize ? old.Pending : old.Confirmed;
        var reported = final ? member.Killed : blackout ? old.Reported :
            confirmed + (long)Math.Round(Math.Max(0, old.Pending - confirmed) * (retreat ? .62 : .9));
        var result = new StaffReport(date, final || finalize ? date : old.ConfirmedOn, reported, confirmed, member.Killed,
            old.ContactDays + (contact ? 1 : 0), old.Shortages + (shortages ? 1 : 0),
            old.Overloaded + (overloaded ? 1 : 0), old.Retreats + (retreat ? 1 : 0),
            old.Blackouts + (blackout ? 1 : 0), old.Advances + (advance ? 1 : 0), Math.Max(old.PeakCommitment, commitment), null);
        if (!final) return result;
        var reason = member.Primary.Progress >= 90 ? "objective" :
            result.ContactDays == 0 ? "access" : result.Shortages > .25 * result.ContactDays ? "supply" :
            result.Retreats > .15 * result.ContactDays ? "cohesion" : result.Overloaded > .3 * result.ContactDays ? "capacity" :
            member.EconomicStrain > 60 ? "economy" : member.Support < 40 ? "support" :
            result.Advances < .05 * result.ContactDays ? "stalemate" : "settlement";
        return result with { Assessment = reason };
    }
}
