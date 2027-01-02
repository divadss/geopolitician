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

    // Temporarily defer part of procurement in a sustained campaign. No new
    // appropriations: payroll and investment must still balance per service.
    internal static double ReserveSurge(int campaignDays, double effort) =>
        Math.Clamp((campaignDays - 60) / 180d, 0, 1) * Math.Clamp(effort, 0, 1);

    // Keep at most one replacement rotation for the contingents that
    // have actually departed. A queue of unembarked troops is not lift.
    internal static int ExpeditionCallups(ForceBudget budget, int mobilized, int planned)
    {
        var rotation = budget.Theatres.Where(t => t.Interruption is not ("Ceasefire" or "Operational pause"))
            .Sum(t => Math.Max(0L, (long)t.Assigned - t.Waiting));
        return (int)Math.Clamp(rotation - mobilized, 0, planned);
    }

    public static DefenseState Settle(DefenseState state, DefenseDefinition definition, DateOnly month,
        double? spending, double workerCapacity, bool hasAuthority, bool standDown = false, bool existential = false, int campaignDays = 0, double effort = 0, double conversion = 0,
        string? depot = null, int? eligible = null, int? equipment = null, bool localAction = false, bool expeditionOnly = false,
        int? callupCeiling = null, string? drawdown = null)
    {
        var composition = state.Composition;
        var payrollShare = PayrollShare(composition);
        var payroll = spending * payrollShare;
        var deferred = 0d;
        var active = state.ActivePersonnel;
        var reserves = state.Reserves;
        var cohorts = state.ReserveCohorts ?? [];
        var callups = 0;
        var releases = 0;
        var level = 0;
        var training = 0;
        var entrants = 0;
        var recruited = state.IntakeYear == month.Year ? state.NewEntrants : 0;
        if (definition.Mobilization is { } policy && definition.ActivePersonnel is > 0 &&
            active is { } serving && reserves is { } available)
        {
            var preparing = state.Assembly != null && state.ActiveDaysThisMonth == 0;
            var target = state.Orders?.ReservePercent is { } share
                ? (int?)Math.Min(int.MaxValue, Math.Ceiling((available + (double)state.MobilizedPersonnel) * share / 100))
                : null;
            var mobilizing = hasAuthority && !standDown && callupCeiling != 0 && (target != null
                ? target > 0 && state.MobilizedPersonnel <= target
                : existential || state.ActiveDaysThisMonth > 0 || preparing ||
                  state.Deployment?.Theatres.Any(t => t.Assigned > 0 && t.Interruption != "Ceasefire") == true);
            if (mobilizing && state.Governance?.CanContinue != false && payroll is > 0 && state.StandingPayroll is > 0)
            {
                level = existential || conversion >= .45 ? 4 : effort >= .6 ? 3 : preparing ? 1 : 2;
                // Emergency approval allows accelerated intake, never more than the funded,
                // equipped and instructed pool. Immediate territorial defence remains available.
                if (state.Council?.Emergency is { Permitted: true } && state.ActiveDaysThisMonth > 0)
                    level = Math.Max(3, level);
                var surge = state.Governance?.CanAuthorize == false || state.ActiveDaysThisMonth == 0 ? 0 :
                    Math.Max(conversion, ReserveSurge(campaignDays, effort));
                if (surge > 0 && composition != null && available > 0)
                {
                    var investment = composition.Services.Sum(s => s.Plan.BudgetShare * s.Plan.InvestmentShare);
                    var price = Math.Max(.1, state.Service?.PriceIndex ?? 1);
                    var needed = state.StandingPayroll.Value * price * (serving + (double)Math.Min(available,
                        policy.MonthlyCallups * 3d)) / definition.ActivePersonnel.Value;
                    if (investment > 0 && needed > payroll.Value)
                    {
                        deferred = Math.Min(.25 * surge + .35 * conversion, (needed - payroll.Value) / (spending!.Value * investment));
                        payroll += spending * investment * deferred;
                    }
                }
                var paidCapacity = definition.ActivePersonnel.Value * (payroll.Value / state.StandingPayroll.Value)
                    / Math.Max(0.1, state.Service?.PriceIndex ?? 1);
                var laborCapacity = workerCapacity * (1 - policy.MinimumCivilianWorkforceShare);
                var room = Math.Clamp(Math.Floor(Math.Min(paidCapacity, laborCapacity) - serving), 0, int.MaxValue - serving);
                var reservePool = composition?.Services.First(item => item.Plan.Branch == MilitaryBranch.Unallocated).Plan.Reserves ?? available;
                var limit = state.Service is null || state.ActiveDaysThisMonth >= 15 ? policy.MonthlyCallups
                    : Math.Max(1, policy.MonthlyCallups / 2);
                if (campaignDays >= 30 && state.ActiveDaysThisMonth > 0)
                    limit = (int)Math.Min(int.MaxValue, limit * (1 + Math.Min(.75, campaignDays / 240d)));
                if (effort > 0) limit = (int)Math.Min(int.MaxValue, limit * (1 + effort));
                if (existential || conversion >= .45)
                    limit = (int)Math.Min(int.MaxValue, Math.Max(limit, (2 + 3 * conversion) * policy.MonthlyCallups));
                if (surge > 0) limit = (int)Math.Min(int.MaxValue, limit * (1 + .5 * surge));
                // Training and returning an existing cohort are covered by the current
                // mandate. Expanding the payroll still needs fresh authorization.
                if (state.EffectiveService == "Conscription") limit = (int)Math.Min(int.MaxValue, limit * 1.2);
                if (level == 4 && !preparing)
                    limit = (int)Math.Min(int.MaxValue, limit * (1 + .35 * (state.Sustainment?.Officers ?? 1)));
                else if (level == 1 && !existential && effort < .4)
                    limit = Math.Min(limit, policy.MonthlyCallups);
                if (preparing)
                {
                    var alert = Math.Max(state.Assembly!.Alert, state.OtherAssemblies?.Max(a => a.Alert) ?? 0);
                    limit = Math.Min(limit, Math.Max(1, (int)(policy.MonthlyCallups * (.25 + .45 * alert))));
                }
                var emergency = level == 4;
                var instructors = Math.Max(1, serving - state.MobilizedPersonnel) * (.01 + .02 * state.Readiness / 100);
                training = eligible == null ? limit : Math.Min(limit, (int)(instructors * (emergency ? 8 : 5) *
                    Math.Clamp(state.Stores?.Availability ?? 1, 0, 1)));
                if (equipment.HasValue) training = Math.Min(training, equipment.Value);
                if (campaignDays >= 365 && eligible > 0 && state.Governance?.CanAuthorize != false &&
                    composition?.Services.Any(s => s.Plan.Branch == MilitaryBranch.Unallocated && s.Plan.Reserves != null) == true)
                {
                    var remainingClass = Math.Max(0d, eligible.Value - recruited);
                    entrants = Math.Min(training, Math.Min((int)(remainingClass * .025 * level),
                        Math.Max(0, (definition.Reserves ?? 0) - available - state.MobilizedPersonnel)));
                    available += entrants;
                }
                if ((effort > 0 || existential || preparing || state.ActiveDaysThisMonth > 0 || target > 0) && composition != null)
                    composition = RotateReservists(composition, ref cohorts, month, true, training, depot,
                        eligible != null && !emergency && campaignDays < 30 ? 2 : 1, emergency);
                limit = Math.Min(limit, training);
                if (localAction && !existential)
                {
                    // A small operation needs a relief pool, not repeated national call-ups.
                    var relief = state.Deployment?.Theatres.Sum(t => t.Requested) ?? 0;
                    limit = Math.Min(limit, Math.Max(0, relief / 2 - state.MobilizedPersonnel));
                }
                if (expeditionOnly && !existential && !preparing && state.Deployment is { } budget)
                    limit = ExpeditionCallups(budget, state.MobilizedPersonnel, limit);
                if (callupCeiling is { } legallyAvailable)
                    limit = Math.Min(limit, Math.Max(0, legallyAvailable - state.MobilizedPersonnel));
                if (target is { } cap) limit = Math.Min(limit, Math.Max(0, cap - state.MobilizedPersonnel));
                if (state.Governance?.CanAuthorize != false)
                    callups = Math.Min(Math.Max(0, reservePool - (state.Sustainment?.PersonnelAbroad ?? 0)),
                        Math.Min(available, Math.Min(limit, (int)room)));
                if (callups > 0) cohorts = cohorts.Add(new(month, callups));
            }
            else if (!mobilizing)
            {
                var pace = (int)Math.Min(int.MaxValue, Math.Ceiling(policy.MonthlyReleases *
                    (drawdown switch { "early" => 1.5, "phased" => .6, _ => 1 })));
                if (composition != null && cohorts.Any(c => c.Assigned > 0))
                    composition = RotateReservists(composition, ref cohorts, month, false, pace);
                var remaining = ImmutableArray.CreateBuilder<ReserveCohort>();
                foreach (var cohort in cohorts)
                {
                    var monthsServed = (month.Year - cohort.CalledOn.Year) * 12 + month.Month - cohort.CalledOn.Month;
                    var discharged = hasAuthority && !standDown && monthsServed < (policy.CommitmentMonths ?? 0) ? 0
                        : Math.Min(cohort.Personnel - cohort.Assigned, Math.Max(0, Math.Min(serving, composition?.UnassignedPersonnel ?? serving) - releases));
                    discharged = Math.Min(discharged, (int)Math.Min(int.MaxValue,
                        pace * (standDown ? 2L : 1L)) - releases);
                    if (target is { } keep && hasAuthority && !standDown)
                        discharged = Math.Min(discharged, Math.Max(0, state.MobilizedPersonnel - keep - releases));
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
                    plan = plan with { Personnel = plan.Personnel + callups - releases, Reserves = plan.Reserves + entrants - callups + releases };
                return item with
                {
                    Plan = plan,
                    Spent = spent,
                    Payroll = spent * (plan.PayrollShare + plan.InvestmentShare * deferred),
                    Operations = spent * (1 - plan.PayrollShare - plan.InvestmentShare),
                    Investment = spent * plan.InvestmentShare * (1 - deferred),
                    SpentYearAgo = comparison?.BranchSpending.GetValueOrDefault(plan.Branch)
                };
            }).ToImmutableArray();
            composition = composition with { Services = services, UnassignedPersonnel = composition.UnassignedPersonnel + callups - releases };
            if (hasAuthority && spending > 0) composition = AssignStaff(composition, definition, month);
            if (campaignDays >= 30 && !standDown && state.ActiveDaysThisMonth > 0 && hasAuthority &&
                spending > 0 && state.Governance?.CanContinue != false)
                composition = Replenish(composition, month, cohorts.Sum(c => c.Personnel - c.Assigned), campaignDays, depot);
        }
        return state with
        {
            Composition = composition,
            ActivePersonnel = active,
            Reserves = reserves,
            LastPayroll = payroll,
            LastCallups = callups,
            LastReleases = releases,
            Recruiting = eligible == null ? state.Recruiting : new(definition.ActivePersonnel ?? 0, level, training, entrants, releases),
            MobilizedPersonnel = state.MobilizedPersonnel + callups - releases,
            IntakeYear = recruited + entrants > 0 ? month.Year : 0,
            NewEntrants = recruited + entrants,
            ReserveCohorts = definition.Mobilization is null ? null : cohorts,
            BudgetHistory = history.TakeLast(11).Append(new DefenseLedgerMonth(month, state.ApprovedMonthlyBudget, spending,
                composition?.Services.ToDictionary(item => item.Plan.Branch, item => item.Spent) ?? [])).ToImmutableArray(),
            SpendingYearAgo = comparison?.Spending
        };
    }

    internal static bool Reservist(ArmyFormation group) => group.ServiceType is "Reserve" or "Mobilized";

    // Losses have already been deducted from active personnel. Retire only the
    // corresponding assigned slots, leaving the next intake in training intact.
    internal static DefenseState AccountReserveLosses(DefenseState before, DefenseState after)
    {
        if (after.ReserveCohorts is not { Length: > 0 } cohorts || after.MobilizedPersonnel == 0) return after;
        static int Count(DefenseState f) => (f.Composition?.Formations ?? []).Where(Reservist).Sum(g => g.Personnel);
        var lost = Math.Min(after.MobilizedPersonnel, Count(before) - Count(after));
        if (lost <= 0) return after;
        var updated = cohorts.ToBuilder();
        var remaining = lost;
        for (var i = 0; i < updated.Count && remaining > 0; i++)
        {
            var c = updated[i];
            var debit = Math.Min(remaining, c.Assigned);
            updated[i] = c with { Assigned = c.Assigned - debit, Personnel = c.Personnel - debit };
            remaining -= debit;
        }
        return after with
        {
            ReserveCohorts = [.. updated.Where(c => c.Personnel > 0)],
            MobilizedPersonnel = after.MobilizedPersonnel - (lost - remaining)
        };
    }

    // Only trained cohorts move to field units. The reverse transfer is limited
    // to available home personnel so demobilization cannot empty a deployed unit.
    internal static MilitaryCompositionState RotateReservists(MilitaryCompositionState composition,
        ref ImmutableArray<ReserveCohort> cohorts, DateOnly month, bool assign, int limit, string? depot = null, int months = 1, bool emergency = false)
    {
        if (cohorts.IsEmpty || composition.Formations is not { } roster) return composition;
        var land = composition.Services.FirstOrDefault(x => x.Plan.Branch == MilitaryBranch.Land)?.Plan;
        var pool = composition.Services.FirstOrDefault(x => x.Plan.Branch == MilitaryBranch.Unallocated)?.Plan;
        if (land?.Personnel == null || pool?.Personnel == null) return composition;
        var home = roster.Where(g => g.Branch == MilitaryBranch.Land && g.RegionId == g.Home &&
            g.Mission == null && g.Movement == null && g.DetachmentOf == null && g.EquipmentPurchaseId == null).ToArray();
        depot ??= home.MaxBy(g => g.Personnel)?.Home;
        if (assign && depot == null) return composition;
        var available = home.Where(Reservist).OrderBy(g => g.Personnel).ToArray();
        var room = Math.Min(limit, assign ? Math.Min(pool.Personnel.Value, composition.UnassignedPersonnel ?? 0)
            : Math.Min(available.Sum(g => g.Personnel), land.Personnel.Value));
        var moved = 0;
        var updated = cohorts.ToBuilder();
        for (var i = 0; i < updated.Count && moved < room; i++)
        {
            var c = updated[i];
            if (c.CalledOn >= month || assign && (month.Year - c.CalledOn.Year) * 12 + month.Month - c.CalledOn.Month < months) continue;
            var count = Math.Min(room - moved, assign ? c.Personnel - c.Assigned : c.Assigned);
            updated[i] = c with { Assigned = c.Assigned + (assign ? count : -count) };
            moved += count;
        }
        if (moved == 0) return composition;
        cohorts = updated.ToImmutable();
        var delta = assign ? moved : -moved;
        if (assign)
        {
            // Even a small trained intake needs a dispatchable identity, separate from regulars.
            var unit = ReplacementUnit(depot!, month);
            var count = 1 + (moved - 1) / 4500;
            var ids = roster.Select(g => g.Id).ToHashSet(StringComparer.Ordinal);
            var serial = 0;
            for (var i = 0; i < count; i++)
            {
                string id;
                do id = unit.Id + "/" + serial++; while (!ids.Add(id));
                var size = moved / count + (i < moved % count ? 1 : 0);
                roster = roster.Add(unit with
                {
                    Id = id,
                    Personnel = size,
                    Establishment = size,
                    ServiceType = emergency ? "Mobilized" : "Reserve"
                });
            }
        }
        else
        {
            var remaining = moved;
            foreach (var group in available)
            {
                if (remaining == 0) break;
                var release = Math.Min(remaining, group.Personnel);
                roster = release == group.Personnel ? roster.Remove(group) :
                    roster.Replace(group, RotateHome(group, 0, release));
                remaining -= release;
            }
        }
        return ArmyFormations.Apply(composition, roster, month) with
        {
            UnassignedPersonnel = composition.UnassignedPersonnel - delta,
            Services = [.. composition.Services.Select(s => s.Plan.Branch switch
            {
                MilitaryBranch.Unallocated => s with { Plan = s.Plan with { Personnel = s.Plan.Personnel - delta } },
                MilitaryBranch.Land => s with { Plan = s.Plan with { Personnel = s.Plan.Personnel + delta,
                    Infantry = s.Plan.Infantry is { } infantry ? Math.Min(land.Personnel.Value + delta, infantry) : null } },
                _ => s
            })]
        };
    }

    // Voluntary departures and demobilization retire posts as well as people.
    // New graduates fill vacancies before expanding the establishment and
    // do not inherit their predecessors' combat experience or fatigue.
    internal static ArmyFormation RotateHome(ArmyFormation home, int graduates, int departures = 0)
    {
        var retained = home.Personnel - departures;
        var total = checked(retained + graduates);
        var posts = home.Establishment;
        if (posts > 0)
        {
            if (total < home.Personnel) posts = CampaignModel.Establishment(home, total);
            posts = Math.Max(total, posts);
        }
        double Average(double value) => graduates == 0 ? value : value * retained / total;
        return home with
        {
            Personnel = total,
            Establishment = posts,
            Experience = Average(home.Experience),
            JointDays = Average(home.JointDays),
            CrewPractice = Average(home.CrewPractice),
            StaffPractice = Average(home.StaffPractice),
            Fatigue = Average(home.Fatigue)
        };
    }

    // Assign trained personnel at home. Fresh callups remain in the unallocated
    // reserve pool until qualified. Neither headcount nor branch budgets increase here.
    internal static MilitaryCompositionState Replenish(MilitaryCompositionState composition, DateOnly month,
        int mobilized, int campaignDays, string? depot = null)
    {
        if (composition.Formations is not { } roster || composition.UnassignedPersonnel is not > 0) return composition;
        var available = Math.Max(0, composition.UnassignedPersonnel.Value - mobilized);
        var groups = roster.ToBuilder();
        var assigned = 0;
        foreach (var service in composition.Services)
        {
            if (service.Plan.Branch == MilitaryBranch.Unallocated || service.Plan.Personnel is not > 0) continue;
            var count = service.Plan.Personnel.Value;
            var gap = count - groups.Where(g => g.Branch == service.Plan.Branch).Sum(g => g.Personnel);
            var quota = (int)Math.Ceiling(count * Math.Min(.035, campaignDays / 9000d));
            var amount = Math.Min(available - assigned, Math.Min(quota, gap));
            if (amount <= 0) continue;
            // A smaller unit may still have vacant posts after combat.
            // Exhaust those vacancies before expanding the largest garrison.
            var home = -1;
            for (var i = 0; i < groups.Count && amount > 0; i++)
            {
                var group = groups[i];
                if (group.Branch != service.Plan.Branch || Reservist(group) || group.Mission != null ||
                    group.Movement != null || group.RegionId != group.Home || group.DetachmentOf != null ||
                    group.EquipmentPurchaseId != null || group.Id.StartsWith("exchange-", StringComparison.Ordinal)) continue;
                var refill = Math.Min(amount, group.Establishment - group.Personnel);
                if (refill > 0)
                {
                    groups[i] = RotateHome(group, refill);
                    assigned += refill;
                    amount -= refill;
                }
                if (home < 0 || groups[i].Personnel > groups[home].Personnel) home = i;
            }
            if (amount == 0) continue;
            if (home < 0)
            {
                if (depot == null || service.Plan.Branch != MilitaryBranch.Land) continue;
                var unit = ReplacementUnit(depot, month);
                if (groups.Any(g => g.Id == unit.Id)) continue;
                home = groups.Count;
                groups.Add(unit);
            }
            groups[home] = RotateHome(groups[home], amount);
            assigned += amount;
        }
        return assigned == 0 ? composition : ArmyFormations.Apply(composition, groups, month) with
        { UnassignedPersonnel = composition.UnassignedPersonnel - assigned };
    }

    private static ArmyFormation ReplacementUnit(string depot, DateOnly month) =>
        new($"replacement/{depot}/{month:yyyyMM}", depot, MilitaryBranch.Land, 0, HomeRegionId: depot,
            Mobility: GroundMobility.Infantry);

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
