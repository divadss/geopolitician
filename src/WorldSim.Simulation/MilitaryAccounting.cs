using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class MilitaryAccounting
{
    public static MilitaryCompositionState? Open(DefenseDefinition definition, double? budget)
    {
        if (definition.Composition is not { } composition) return null;
        var remainder = definition.ActivePersonnel - composition.Services.Sum(item => item.Personnel ?? 0);
        var reserveRemainder = definition.Reserves - composition.Services.Sum(item => item.Reserves ?? 0);
        var plans = composition.Services.Add(new(MilitaryBranch.Unallocated, remainder, reserveRemainder,
            Math.Max(0, 1 - composition.Services.Sum(item => item.BudgetShare))));
        // The unallocated balance belongs to the same national account as the estimated branches.
        if (composition.NationalExpenditure is { } costs)
            plans = [.. plans.Select(plan => plan with
            {
                PayrollShare = costs.Compensation / costs.Total,
                InvestmentShare = costs.Investment / costs.Total
            })];
        return new([.. plans.Select(plan => new ServiceAccounts(plan, budget * plan.BudgetShare))],
            composition.Presence, definition.ActivePersonnel - composition.Presence.Sum(item => item.Personnel),
            composition.Source, composition.Evidence);
    }

    public static MilitaryCompositionState? Move(MilitaryCompositionState? state, MilitaryComposition? definition, DateOnly date)
    {
        if (state is null || definition?.Transfers is not { } transfers) return state;
        var due = transfers.Where(transfer => transfer.On == date).ToArray();
        if (due.Length == 0) return state;
        if (state.Formations is { } formations)
        {
            var groups = formations.ToBuilder();
            foreach (var (transfer, ordinal) in due.Select((item, index) => (item, index)))
            {
                if (groups.Where(item => item.Branch == transfer.Branch && item.RegionId == transfer.FromRegionId &&
                    item.Movement is null && item.EquipmentPurchaseId is null).Sum(item => item.Personnel) < transfer.Personnel) continue;
                ConflictRecoveryCalendar.RemovePersonnel(groups, transfer.Branch, transfer.FromRegionId, transfer.Personnel,
                    includeMoving: false, includeEquipmentCrews: false);
                groups.Add(new(FormattableString.Invariant($"schedule-{date:yyyy-MM-dd}-{ordinal}"),
                    transfer.ToRegionId, transfer.Branch, transfer.Personnel, HomeRegionId: transfer.ToRegionId));
            }
            return ArmyFormations.Apply(state, groups, date);
        }
        var presence = state.Presence.ToDictionary(item => (item.Branch, item.RegionId));
        foreach (var transfer in due)
        {
            var origin = (transfer.Branch, transfer.FromRegionId);
            var destination = (transfer.Branch, transfer.ToRegionId);
            var originPresence = presence[origin];
            var to = presence.GetValueOrDefault(destination) ?? new(transfer.ToRegionId, transfer.Branch, 0);
            presence[origin] = originPresence with { Personnel = originPresence.Personnel - transfer.Personnel };
            presence[destination] = to with { Personnel = to.Personnel + transfer.Personnel };
        }
        return state with { Presence = [.. presence.Values], LastPresenceChange = date };
    }

    public static double PayrollShare(MilitaryCompositionState? composition) =>
        composition?.Services.Sum(item => item.Plan.PayrollShare * item.Plan.BudgetShare) ?? 0.6;

    public static DefenseState Revise(DefenseState state, DefenseDefinition definition, CountryState government,
        double openingOutput, DateOnly date, ImmutableArray<WorldEvent>.Builder? events = null)
    {
        if (state.PendingBudget is { } authorization && authorization.EffectiveMonth == date)
        {
            var composition = state.Composition;
            if (composition is not null)
            {
                var services = composition.Services.Select(item =>
                {
                    var plan = item.Plan;
                    if (authorization.Allocations is { } shares)
                        plan = plan with
                        {
                            BudgetShare = plan.Branch == MilitaryBranch.Unallocated
                            ? Math.Max(0, 1 - shares.Values.Sum()) : shares[plan.Branch]
                        };
                    return item with { Plan = plan, Approved = authorization.Ceiling * plan.BudgetShare };
                }).ToImmutableArray();
                composition = composition with { Services = services };
            }
            state = state with
            {
                PendingBudget = null,
                BudgetAuthority = authorization,
                ApprovedMonthlyBudget = authorization.Ceiling,
                Composition = composition
            };
            Report(authorization, "defense_budget_effective", "Defense budget revision takes effect");
        }
        var proposed = definition.BudgetRevisions?.FirstOrDefault(item => item.ApprovedOn == date);
        if (proposed is null || government.Institutions is { HasState: false } or { UsesMoney: false }) return state;
        if (state.Governance?.CanAuthorize == false)
        {
            events?.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}-defense_budget_blocked-{state.CountryId}-{proposed.Id}"),
                "defense_budget_blocked", date, state.CountryId, null, "Defense budget revision is not approved",
                state.Governance.Reason, null));
            return state;
        }

        var ceiling = proposed.BudgetShare is { } share ? share * openingOutput : state.ApprovedMonthlyBudget;
        var pending = new DefenseAuthorization(proposed.Id, proposed.ApprovedOn, proposed.EffectiveMonth, proposed.Reason, ceiling, proposed.Allocations);
        Report(pending, "defense_budget_approved", "Government authorizes a defense budget revision");
        return state with { PendingBudget = pending };

        void Report(DefenseAuthorization authority, string type, string title) => events?.Add(new(
            FormattableString.Invariant($"{date:yyyy-MM-dd}-{type}-{state.CountryId}-{authority.Id}"), type, date, state.CountryId,
            null, title, authority.Reason, null));
    }

    public static DefenseState Settle(DefenseState state, DefenseDefinition definition, DateOnly month,
        double? spending, double workerCapacity, bool hasAuthority)
    {
        var composition = state.Composition;
        var payrollShare = PayrollShare(composition);
        var payroll = spending * payrollShare;
        var active = state.ActivePersonnel;
        var reserves = state.Reserves;
        var cohorts = state.ReserveCohorts ?? [];
        var callups = 0;
        var releases = 0;
        if (definition.Mobilization is { } policy && definition.ActivePersonnel is > 0 &&
            active is { } serving && reserves is { } available)
        {
            var mobilizing = hasAuthority && state.ActiveDaysThisMonth > 0;
            if (mobilizing && state.Governance?.CanAuthorize != false && payroll is > 0 && state.StandingPayroll is > 0)
            {
                var paidCapacity = definition.ActivePersonnel.Value * (payroll.Value / state.StandingPayroll.Value)
                    / Math.Max(0.1, state.Service?.PriceIndex ?? 1);
                var laborCapacity = workerCapacity * (1 - policy.MinimumCivilianWorkforceShare);
                var room = Math.Clamp(Math.Floor(Math.Min(paidCapacity, laborCapacity) - serving), 0, int.MaxValue - serving);
                var reservePool = composition?.Services.First(item => item.Plan.Branch == MilitaryBranch.Unallocated).Plan.Reserves ?? available;
                var limit = state.Service is null || state.ActiveDaysThisMonth >= 15 ? policy.MonthlyCallups
                    : Math.Max(1, policy.MonthlyCallups / 2);
                callups = Math.Min(reservePool, Math.Min(limit, (int)room));
                if (callups > 0) cohorts = cohorts.Add(new(month, callups));
            }
            else if (!mobilizing)
            {
                var remaining = ImmutableArray.CreateBuilder<ReserveCohort>();
                foreach (var cohort in cohorts)
                {
                    var monthsServed = (month.Year - cohort.CalledOn.Year) * 12 + month.Month - cohort.CalledOn.Month;
                    var discharged = hasAuthority && monthsServed < (policy.CommitmentMonths ?? 0) ? 0
                        : Math.Min(cohort.Personnel, policy.MonthlyReleases - releases);
                    releases += discharged;
                    if (discharged < cohort.Personnel) remaining.Add(cohort with { Personnel = cohort.Personnel - discharged });
                }
                cohorts = remaining.ToImmutable();
            }
            active = serving + callups - releases;
            reserves = available - callups + releases;
        }
        var history = state.BudgetHistory ?? [];
        var comparison = history.FirstOrDefault(item => item.Month.Year == month.Year - 1 && item.Month.Month == month.Month);
        if (composition is not null)
        {
            var services = composition.Services.Select(item =>
            {
                var plan = item.Plan;
                var spent = spending * plan.BudgetShare;
                if (plan.Branch == MilitaryBranch.Unallocated)
                    plan = plan with { Personnel = plan.Personnel + callups - releases, Reserves = plan.Reserves - callups + releases };
                return item with
                {
                    Plan = plan,
                    Spent = spent,
                    Payroll = spent * plan.PayrollShare,
                    Operations = spent * (1 - plan.PayrollShare - plan.InvestmentShare),
                    Investment = spent * plan.InvestmentShare,
                    SpentYearAgo = comparison?.BranchSpending.GetValueOrDefault(plan.Branch)
                };
            }).ToImmutableArray();
            composition = composition with { Services = services, UnassignedPersonnel = composition.UnassignedPersonnel + callups - releases };
            if (hasAuthority && spending > 0) composition = AssignStaff(composition, definition, month);
        }
        return state with
        {
            Composition = composition,
            ActivePersonnel = active,
            Reserves = reserves,
            LastPayroll = payroll,
            LastCallups = callups,
            LastReleases = releases,
            MobilizedPersonnel = state.MobilizedPersonnel + callups - releases,
            ReserveCohorts = definition.Mobilization is null ? null : cohorts,
            BudgetHistory = history.TakeLast(11).Append(new DefenseLedgerMonth(month, state.ApprovedMonthlyBudget, spending,
                composition?.Services.ToDictionary(item => item.Plan.Branch, item => item.Spent) ?? [])).ToImmutableArray(),
            SpendingYearAgo = comparison?.Spending
        };
    }

    internal static BranchAssignment? StaffReview(MilitaryCompositionState composition, DateOnly month)
    {
        var departments = composition.Services.Where(s => s.Plan.Branch != MilitaryBranch.Unallocated &&
            s.Plan.Personnel > 0 && s.Plan.BudgetShare > 0).ToArray();
        if (departments.Length < 2) return null;
        var budget = departments.Sum(s => s.Plan.BudgetShare * s.Plan.PayrollShare);
        var headcount = departments.Sum(s => (double)s.Plan.Personnel!.Value);
        if (budget <= 0) return null;
        double Gap(ServiceAccounts s) => s.Plan.Personnel!.Value - headcount * s.Plan.BudgetShare * s.Plan.PayrollShare / budget;
        var donor = departments.MaxBy(Gap)!;
        var recipient = departments.MinBy(Gap)!;
        var count = (int)Math.Min(.005 * donor.Plan.Personnel!.Value, Math.Min(Gap(donor), -Gap(recipient)));
        return count <= 0 ? null : new(month, donor.Plan.Branch, recipient.Plan.Branch, count);
    }

    private static MilitaryCompositionState AssignStaff(MilitaryCompositionState composition, DefenseDefinition definition, DateOnly month)
    {
        var due = (definition.BranchAssignments ?? []).Where(item => item.Month == month).ToArray();
        if (due.Length == 0) return composition;
        var roster = composition.Services.ToDictionary(item => item.Plan.Branch);
        var stationed = composition.Presence.GroupBy(item => item.Branch)
            .ToDictionary(item => item.Key, item => item.Sum(row => row.Personnel));
        var changed = false;
        foreach (var item in due)
        {
            var source = roster[item.From];
            var to = roster[item.To];
            var available = (source.Plan.Personnel ?? 0) - stationed.GetValueOrDefault(item.From);
            var count = Math.Min(available, item.Personnel);
            if (count <= 0 || to.Plan.Personnel is null) continue;
            var retained = source.Plan.Personnel.GetValueOrDefault() - count;
            roster[item.From] = source with
            {
                Plan = source.Plan with
                {
                    Personnel = retained,
                    Infantry = source.Plan.Infantry is { } infantry ? Math.Min(infantry, retained) : null,
                    SubmarinePersonnel = source.Plan.SubmarinePersonnel is { } submarine ? Math.Min(submarine, retained) : null
                }
            };
            roster[item.To] = to with { Plan = to.Plan with { Personnel = to.Plan.Personnel + count } };
            changed = true;
        }
        return changed ? composition with { Services = [.. roster.Values], LastStaffingChange = month } : composition;
    }
}
