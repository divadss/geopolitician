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
            (d.SideA == rule.CountryId || d.SideB == rule.CountryId) && d.Battles.Any(b => battles.Contains(b.Id)));
        return war?.ActiveWarId ?? war?.Id;
    }

    internal static ImmutableArray<ServiceRecoveryCohort> Exchange(SecurityState state,
        ImmutableArray<ServiceRecoveryCohort> cohorts, DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        var result = cohorts.ToBuilder();
        foreach (var group in cohorts.Index().Where(x => x.Item.Status == "captive" && x.Item.WarId != null &&
            x.Item.DueOn > date).GroupBy(x => x.Item.WarId))
        {
            var war = state.Disputes.FirstOrDefault(w => (w.ActiveWarId ?? w.Id) == group.Key);
            if (war == null) continue;
            var peace = war.PeaceOn <= date;
            if (!peace && (date.Day != 1 || war.MediationOfferedOn == null &&
                !war.Battles.Any(b => b.CeasefireUntil >= date))) continue;
            var sides = group.ToLookup(x => x.Item.CountryId);
            var quota = Math.Min(sides[war.SideA].Sum(x => x.Item.Personnel), sides[war.SideB].Sum(x => x.Item.Personnel));
            if (!peace && quota == 0) continue;
            foreach (var country in new[] { war.SideA, war.SideB })
            {
                var remaining = peace ? int.MaxValue : quota;
                foreach (var (index, c) in sides[country].OrderBy(x => x.Item.DueOn))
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
            events.Add(new($"{date:yyyyMMdd}/exchange/{group.Key}", "prisoner_exchange", date, war.SideA, null,
                peace ? "Repatriation after peace" : "Prisoner exchange", war.Name, null, PartnerCountryId: war.SideB));
        }
        return result.ToImmutable();
    }
}
