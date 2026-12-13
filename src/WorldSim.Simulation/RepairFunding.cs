using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Earmark part of the grant already transferred by development partners.
// A reimbursement cannot exceed either settled repairs or the recipient's grant.
internal sealed class RepairFunding(SecurityState? security, ImmutableArray<WorldEvent>.Builder events, DateOnly date)
{
    private readonly Dictionary<string, ReconstructionGrant> _awards =
        (security?.RepairAwards ?? []).ToDictionary(x => x.Id);
    private readonly Dictionary<string, ReconstructionGrantAccount> _accounts =
        (security?.ReconstructionGrants ?? []).ToDictionary(x => x.Id);

    internal double Pay(string recipient, int[] indexes, ImmutableArray<RegionState>.Builder regions,
        double aid, Func<int, double> exchange)
    {
        if (security == null || aid <= 0) return 0;
        var budget = .25 * aid;
        var paid = 0d;
        foreach (var index in indexes)
        {
            if (paid >= budget) break;
            var region = regions[index];
            if (region.Accounts is not { CapitalRecovery: { SettledSpending: > 0 } recovery } accounts) continue;
            var rate = exchange(index);
            var amount = Math.Min(budget - paid, (recovery.SettledSpending - recovery.ExternalGrantSpending) / rate);
            if (amount <= 0) continue;
            var id = $"repairs-{recipient}-{region.Id}";
            var old = _accounts.GetValueOrDefault(id);
            var total = (old?.SpentMillionsUsd ?? 0) + amount;
            var limit = _awards.GetValueOrDefault(id) ?? new(id, region.Id, date, date.AddMonths(-1), 0, 0,
                "Reconstruction share of international grants");
            _awards[id] = limit with { PledgedMillionsUsd = total, MonthlyLimitMillionsUsd = Math.Max(limit.MonthlyLimitMillionsUsd, amount) };
            _accounts[id] = new(id, total, amount, date.AddMonths(-1));
            var local = amount * rate;
            regions[index] = region with
            {
                Accounts = accounts with
                {
                    CapitalRecovery = recovery with { ExternalGrantSpending = recovery.ExternalGrantSpending + local },
                    InvestmentBorrowing = accounts.InvestmentBorrowing is { } loan ? Math.Max(0, loan - local) : null
                }
            };
            paid += amount;
            events.Add(new($"{date:yyyyMMdd}/reconstruction_grant_paid/{id}", "reconstruction_grant_paid",
                date, recipient, region.Id, "Reconstruction grant paid",
                FormattableString.Invariant($"International grants reimbursed USD {amount:N3} million of completed repairs."), null));
        }
        return paid;
    }

    internal SecurityState? Settle()
    {
        if (security == null || _awards.Count == 0) return security;
        var month = date.AddMonths(-1);
        foreach (var id in _awards.Keys)
            if (_accounts.TryGetValue(id, out var previous) && previous.Month < month)
                _accounts[id] = previous with { Month = month, LastMonthSpentMillionsUsd = 0 };
        return security with { RepairAwards = [.. _awards.Values], ReconstructionGrants = [.. _accounts.Values] };
    }
}
