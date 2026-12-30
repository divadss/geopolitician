using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Monthly estimates for World 2000. Explicit scenario authorizations always take precedence.
internal static class ServiceCalendar
{
    public static DefenseState Close(DefenseState force, DefenseDefinition policy, CountryState government,
        SecurityState security, CountryDefinition country, double workers, double output, double spending,
        double benefits, DateOnly month, bool authorized, ImmutableArray<WorldEvent>.Builder events, DefenseReview? review = null)
    {
        if (policy.ActivePersonnel is not > 0 || force.ActivePersonnel is null || force.Composition is null) return force;
        var id = force.CountryId;
        var old = force.Service;
        var observation = government.Development?.Observation;
        var price = Math.Max(0.1, observation?.PriceIndex ?? 1);
        var population = Math.Max(1, observation?.Population ?? country.Regions.Sum(r => r.Population));
        var regular = force.ActivePersonnel.Value - force.MobilizedPersonnel;
        var days = force.ActiveDaysThisMonth;
        var war = security.Disputes.Any(d => d.WarSince.HasValue && d.PeaceOn is null &&
            (d.Involves(id) ||
                d.Campaign?.Allies.Contains(id) == true || d.Battles.Any(b => b.Coalition?.Any(c => c.CountryId == id && c.LeftOn is null) == true)));
        var deaths = (security.ServiceLosses ?? []).Where(r => r.CountryId == id).Sum(r => (long)(r.Deaths ?? 0)) +
            (security.CivilianCasualties ?? []).Where(r => country.Regions.Any(c => c.Id == r.RegionId)).Sum(r => r.Deaths);
        var displaced = (security.Displacement ?? []).Where(r => country.Regions.Any(c => c.Id == r.OriginRegionId)).Sum(r => (long)r.Away);
        var recentDeaths = Math.Max(0, deaths - (old?.Deaths ?? 0));
        var share = output > 0 ? spending / output : 0;
        var extra = Math.Max(0, spending - 0.75 * force.ApprovedMonthlyBudget.GetValueOrDefault());
        var foodGap = observation?.Shortfall ?? 0;
        if (government.Development?.Rural is { } meals && government.CivicAccess is { Rationing: > 0 } controls)
            foodGap -= controls.Rationing * Math.Max(0, meals.UpperCoverage - (1 - foodGap));
        var fatigue = Math.Clamp((old?.Weariness ?? 0) + (war ? 0.8 : -2.5) + days * 0.12 +
            Math.Min(8, 200000d * recentDeaths / population) + Math.Min(3, 250d * displaced / population) +
            (war ? Math.Min(4, 25 * share + 4 * foodGap) : 0) +
            6d * force.MobilizedPersonnel / Math.Max(1, force.ActivePersonnel.Value), 0, 100);
        var burden = Math.Clamp((old?.RecoveryBurden ?? 0) * 0.978 + days * 0.08 +
            Math.Min(4, (100000d * recentDeaths + 150d * displaced) / population), 0, 100);

        var opening = policy.ActivePersonnel.Value;
        var pay = force.StandingPayroll is > 0 ? force.LastPayroll.GetValueOrDefault() / (price * force.StandingPayroll.Value) : 0;
        var unpaid = government.PublicAccounts?.WageDelay(BudgetChapter.Defence) ?? 0;
        pay *= 1 - unpaid;
        var prestige = Math.Clamp((government.GovernmentSupport + force.Readiness) / 2 - fatigue * 0.35 - 18 * unpaid, 0, 100);
        var experience = Math.Clamp((old?.Experience ?? force.Readiness) * 0.995 + 0.2 + days * 0.12, 0, 100);
        var quality = Economy.Adjust(old?.Professionalism ?? force.Readiness,
            Math.Clamp(Math.Min(1.2, pay) * 35 + experience * 0.4 + prestige * 0.25, 0, 100), 0.05);
        var morale = Math.Clamp(0.5 * prestige + 0.5 * quality - fatigue * 0.15, 0, 100);
        var reserveStatus = force.MobilizedPersonnel == 0 ? "Standby" : force.LastReleases > 0 ? "Releasing"
            : days >= 15 ? "Extended" : "Limited";

        // Ordinary turnover is taken only from uncommitted regular personnel. Trainees remain
        // in the civilian workforce until they enter the paid service roster two months later.
        var roster = ArmyFormations.For(force.Composition);
        var home = roster.Where(g => !MilitaryAccounting.Reservist(g) && g.Branch == MilitaryBranch.Land && g.Movement is null && g.Mission is null &&
            g.Personnel > 0 && g.RegionId == g.Home && g.EquipmentPurchaseId is null && g.DetachmentOf is null &&
            !g.Id.StartsWith("exchange-", StringComparison.Ordinal) && country.Regions.Any(r => r.Id == g.RegionId))
            .MaxBy(g => g.Personnel);
        var turnover = Math.Min(regular, (int)Math.Round(regular * (0.003 + (100 - morale) * 0.00002 + .006 * unpaid)));
        var exits = home is null ? 0 : Math.Min(turnover, home.Personnel - 1);
        var ceiling = Math.Min(workers * 0.15, opening * Math.Clamp(pay, 0.7, 1.15));
        var room = Math.Max(0, (int)Math.Floor(ceiling) - regular + exits - force.MobilizedPersonnel);
        var graduates = authorized && home is not null ? Math.Min(room, old?.Training ?? 0) : 0;
        var applicants = opening * (0.002 + 0.00008 * prestige + 0.015 * (1 - (observation?.Employment ?? 1)));
        // A draft broadens the intake pool. Changing the service rule does
        // not bypass the paid roster, training pipeline or recruitment cap.
        if (force.Orders?.Service != null && force.EffectiveService != force.ServiceSystem)
            applicants *= force.EffectiveService == "Conscription" ? 1.35 : .8;
        var trainees = authorized ? old?.Recruits ?? 0 : 0;
        var intake = authorized && home is not null && pay > 0 ? Math.Min((int)Math.Round(applicants),
            Math.Max(0, room - graduates - trainees + 2 * exits)) : 0;
        if (force.Orders?.Recruitment is { } percentage) intake = (int)(intake * (percentage / 100d));
        var change = graduates - exits;
        var composition = force.Composition;
        if (home is not null && (graduates > 0 || exits > 0))
        {
            var incoming = MilitaryAccounting.RotateHome(home, graduates, exits);
            if (incoming != home)
                composition = ArmyFormations.Apply(composition, roster.Replace(home, incoming), month.AddMonths(1));
        }
        if (change != 0)
        {
            composition = composition with
            {
                Services = [.. composition.Services.Select(row =>
                {
                    if (row.Plan.Branch != MilitaryBranch.Land) return row;
                    var count = row.Plan.Personnel + change;
                    return row with { Plan = row.Plan with { Personnel = count,
                        Infantry = row.Plan.Infantry is { } value ? Math.Min(count!.Value, value) : null } };
                })]
            };
        }
        var entry = new ServiceMonth(regular + change, force.MobilizedPersonnel, intake, graduates, exits, quality,
            experience, morale, fatigue, burden, reserveStatus, output, share, days, deaths, displaced, extra + benefits, price, trainees)
        { UnpaidShare = unpaid };
        var history = force.BudgetHistory!.Value;
        var report = month.AddMonths(1);
        if (fatigue >= 40 && old?.Weariness is not >= 40)
            events.Add(new($"{report:yyyy-MM-dd}-war_protest-{id}", "war_protest", report, id, null,
                "Families demand a settlement", "War weariness is reducing public support for the government.", null));
        force = force with
        {
            ActivePersonnel = force.ActivePersonnel + change,
            Composition = composition,
            Service = entry,
            BudgetHistory = history.SetItem(history.Length - 1, history[^1] with { Service = entry }),
            Readiness = Math.Clamp(force.Readiness + (quality - policy.OpeningReadiness) * 0.015 - fatigue * 0.012, 0, 100)
        };
        if (report.Month != 1 || !authorized || force.Governance?.CanAuthorize == false || output <= 0 ||
            force.PendingBudget is not null || policy.BudgetRevisions?.Any(r => r.ApprovedOn == report) == true ||
            policy.BudgetShare is not > 0 || force.ApprovedMonthlyBudget is not > 0) return force;
        var debt = government.Debt / (output * 12);
        var priority = government.Development?.Policy.Priority;
        var fiscal = priority == "Debt stabilization" ? 0.9 : priority == "Household relief" ? 0.96 : 1;
        var preference = review?.CabinetPreference ?? 50;
        var adjustment = review == null ? 0 : Math.Clamp((preference - 50) * .002 + (review.PublicSupport - 50) * .001 +
            .0004 * review.BusinessPressure + .0003 * review.UnionPressure -
            .06 * (review.SchoolGap + review.HealthGap + review.InfrastructureGap), -.14, .14);
        var target = output * policy.BudgetShare.Value * fiscal * (1 + adjustment) * (war ? 1.22 : 1) * (1 - Math.Min(0.2, debt * 0.1));
        var previous = force.ApprovedMonthlyBudget.Value;
        var budget = Math.Clamp(Economy.Adjust(previous, target, 0.6), previous * 0.85, previous * 1.25);
        var reason = FormattableString.Invariant($"Annual review · cabinet preference {preference:F0}/100 · debt {debt:P1} of annualized output · {priority ?? "ordinary budget"} · {(war ? "conflict" : "peacetime")}");
        return force with { PendingBudget = new($"annual-{id}-{report.Year}", report, report, reason, budget, null) };
    }
}
