using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class ConflictRecoveryCalendar
{
    private static string? CapturingWar(SecurityState state, ServiceLossPolicy rule)
    {
        var battles = state.BattleUpdates.Where(u => u.Calculation != null && u.RegionId == rule.RegionId &&
            u.Participation?.Any(p => p.CountryId == rule.CountryId) == true).Select(u => u.BattleId).ToHashSet();
        var war = state.Disputes.FirstOrDefault(d => d.DomesticOpposition == null &&
            d.SideOf(rule.CountryId) != null && d.Battles.Any(b => battles.Contains(b.Id)));
        return war?.ActiveWarId ?? war?.Id;
    }

    internal static ImmutableArray<ServiceRecoveryCohort> Exchange(SecurityState state,
        ImmutableArray<ServiceRecoveryCohort> cohorts, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        ImmutableArray<ServiceRecoveryCohort>.Builder? result = null;
        foreach (var group in cohorts.Index().Where(x => x.Item.Status == "captive" && x.Item.WarId != null &&
            x.Item.DueOn > date).GroupBy(x => x.Item.WarId))
        {
            var war = state.Disputes.FirstOrDefault(w => (w.ActiveWarId ?? w.Id) == group.Key);
            var peace = war?.PeaceOn <= date;
            if (war == null)
            {
                // A renewed dispute has a new episode. Its fighting must not
                // delay the release of prisoners covered by the earlier peace.
                war = state.Disputes.FirstOrDefault(w => w.EarlierWars?.Any(e =>
                    e.Id == group.Key && e.EndedOn <= date) == true);
                if (war == null) continue;
                peace = true;
            }
            if (peace)
            {
                // The episode, not today's coalition roster, identifies the
                // prisoners covered by peace. Allies may have withdrawn earlier.
                result ??= cohorts.ToBuilder();
                foreach (var (index, c) in group) result[index] = c with { DueOn = date };
            }
            else
            {
                if (date.Day != 1) continue;
                if (war.MediationOfferedOn <= date || war.Chronicle?.Strategy?.Members.Any(m =>
                    m.Left == null && m.Limits?.Directive?.Settlement == "exchange" && m.OpenToPeace) == true)
                {
                    if (!Trade(group)) continue;
                }
                else
                {
                    // A local truce cannot release prisoners from other fronts.
                    // Earlier saves have no battle tag. Keep the bilateral
                    // exchange where there is only one possible theatre.
                    var exchanged = false;
                    foreach (var front in war.Battles)
                    {
                        if (front.ClosedOn != null || front.CeasefireUntil is not { } until || until < date) continue;
                        exchanged |= Trade(group.Where(x => x.Item.Battle == front.Id ||
                            x.Item.Battle == null && war.Battles.Length == 1));
                    }
                    if (!exchanged) continue;
                }
            }
            events.Add(new($"{date:yyyyMMdd}/exchange/{group.Key}", "prisoner_exchange", date, war.SideA, null,
                peace ? "Repatriation after peace" : "Prisoner exchange", war.Name, null, PartnerCountryId: war.SideB));

            bool Trade(IEnumerable<(int Index, ServiceRecoveryCohort Item)> candidates)
            {
                var sides = candidates.ToLookup(x => war.SideOf(x.Item.CountryId));
                var quota = Math.Min(sides[war.SideA].Sum(x => x.Item.Personnel), sides[war.SideB].Sum(x => x.Item.Personnel));
                if (quota == 0) return false;
                result ??= cohorts.ToBuilder();
                Release(result, sides[war.SideA], date, quota);
                Release(result, sides[war.SideB], date, quota);
                return true;
            }
        }
        return result?.DrainToImmutable() ?? cohorts;
    }

    private static void Release(ImmutableArray<ServiceRecoveryCohort>.Builder result,
        IEnumerable<(int Index, ServiceRecoveryCohort Item)> side, DateOnly date, int remaining)
    {
        foreach (var (index, c) in side.OrderBy(x => x.Item.DueOn))
        {
            if (remaining == 0) break;
            var count = Math.Min(c.Personnel, remaining);
            var eligible = Math.Min(c.EligibleForService, count);
            if (count < c.Personnel)
                result.Add(c with
                {
                    CauseId = $"{c.CauseId}/remaining/{date:yyyyMMdd}",
                    Personnel = c.Personnel - count,
                    EligibleForService = c.EligibleForService - eligible
                });
            result[index] = c with { DueOn = date, Personnel = count, EligibleForService = eligible };
            remaining -= count;
        }
    }
}
