using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed record StagingOrder(string Opponent, string Region, bool Defensive)
{
    internal ImmutableArray<string> Additional { get; init; } = [];
    internal ImmutableArray<StagingOrder> Others { get; init; } = [];
    internal double Alert { get; init; }
    internal double Share { get; init; } = .2;
    internal bool Covert { get; init; }
    internal bool Overseas { get; init; }
    internal double Lift { get; init; }
    internal IEnumerable<StagingOrder> All() => Others.Prepend(this);
    internal const string Prefix = "staging/";
    internal string Key => Prefix + Opponent;
}

internal sealed partial class SecuritySimulation
{
    // Each concurrent crisis draws on the same roster and transport. Intelligence can trigger defensive
    // preparation but never grants permission to cross a border or open a war.
    internal Dictionary<string, StagingOrder> Preparations(SecurityState state, MovementDay day)
    {
        var orders = new Dictionary<string, StagingOrder>();
        if (scenario.Id != "world-2000") return orders;
        var active = state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null).ToArray();
        foreach (var plan in state.Preparations ?? [])
            Consider(plan.Country, plan.Opponent, false, plan);
        foreach (var crisis in (state.OpinionCrises ?? []).OrderBy(c => c.Since).ThenBy(c => c.EventId, StringComparer.Ordinal))
            Consider(crisis.Country, crisis.Partner, false);
        foreach (var conflict in state.Disputes.Where(d => d.DomesticOpposition == null && d.WarSince == null &&
            d.Politics is { Months: >= 2, Pressure: >= 60 }).OrderByDescending(d => d.Politics!.Pressure))
        {
            if (conflict.AttitudeA <= -50) Consider(conflict.SideA, conflict.SideB, false);
            if (conflict.AttitudeB <= -50) Consider(conflict.SideB, conflict.SideA, false);
        }
        foreach (var service in state.Intelligence ?? [])
            foreach (var report in service.Reports)
            {
                if (report.Kind != "warning" || report.ConfirmedOn != null || report.Confidence < 65 ||
                    day.Date.DayNumber - report.On.DayNumber is < 0 or >= 14) continue;
                if (report.Concerned == service.CountryId && report.PreparedOn <= day.Date)
                    Consider(service.CountryId, report.Subject, true, warning: report);
                else if (report.Observation is { Activity: "Concentration" } && report.Confidence >= 77 &&
                    state.DefensePacts?.Any(p => p.Owes(service.CountryId, report.Concerned) &&
                        !p.Party(report.Subject) && p.Credibility >= 55 && p.Since <= day.Date) == true)
                    Consider(service.CountryId, report.Subject, true, warning: report);
            }
        return orders;

        void Consider(string id, string other, bool defensive, WarPreparation? plan = null, IntelligenceReport? warning = null)
        {
            orders.TryGetValue(id, out var first);
            if (first?.All().Any(o => o.Opponent == other) == true || active.Any(w => w.Opposes(id, other)) ||
                !_countries.ContainsKey(other) || !_countries.ContainsKey(id) ||
                day.Country(id)?.Institutions?.HasState == false || day.Country(other)?.Institutions?.HasState == false ||
                state.Defense.FirstOrDefault(d => d.CountryId == id) is not { ApprovedMonthlyBudget: > 0 } force ||
                force.Governance?.CanAuthorize == false || force.Governance?.CanContinue == false) return;
            bool Safe(string r) => _administrators.GetValueOrDefault(r) == id && day.Controllers.GetValueOrDefault(r, id) == id &&
                !day.Contested.Contains(r) && !day.Blocked(r) && !day.Severed(id).Contains(r) &&
                DeploymentLogistics.CanDeploy(force, r, day.Date);
            var border = borders.Where(b => b.Left == id && b.Right == other).ToArray();
            var focus = plan?.Aim.Region ?? warning?.Observation?.Region;
            var region = border.OrderByDescending(b => focus != null && b.To == focus)
                .ThenByDescending(b => plan?.Aim.Targets?.Contains(b.To) == true).Select(b => b.From).FirstOrDefault(Safe);
            var terminals = Array.Empty<(string Region, double Capacity)>();
            if (border.Length == 0)
            {
                // Coastal defenders do not need an expeditionary fleet to secure their own ports.
                var air = defensive ? int.MaxValue : _overseas?.Aircraft(force, day.Date, day).Seats ?? 0;
                var sea = defensive ? double.MaxValue : OverseasCalendar.Projection.For(NavalCapabilities.Read(scenario.Security!, force, day.Date),
                    force.Sustainment, 1).Tons * StrikeOperations.Shipping(force, day.Date);
                terminals = (scenario.CivilTransport?.Terminals ?? []).Where(t =>
                    (t.Mode == "port" && _coastal.Contains(t.RegionId) && !t.Caspian || t.Mode == "airport") &&
                    Safe(t.RegionId) && !PopulationScope.Separate(id, t.RegionId))
                    .Select(t => (Region: t.RegionId, Capacity: Math.Min((double)day.Available(t), t.Mode == "airport" ? air : sea)))
                    .Where(t => t.Capacity > 0).OrderByDescending(t => t.Capacity)
                    .ThenBy(t => t.Region, StringComparer.Ordinal).ToArray();
                region = terminals.FirstOrDefault().Region;
            }
            var age = force.AssemblyFor(other) is { } prep ? day.Date.DayNumber - prep.Since.DayNumber : 0;
            var allied = (state.Stations?.Agreements ?? []).Where(a => a.Guest == id && a.Host != other &&
                a.Usable(MilitaryBranch.Land, day.Date, state, day.Controllers) && !day.Blocked(a.Region) &&
                day.Permission(id, a.Host, false, null) != null && borders.Any(b => b.From == a.Region && b.Right == other))
                .Select(a => a.Region);
            if (warning != null && warning.Concerned != id)
            {
                // A guarantee does not by itself grant access to sovereign territory.
                region = allied.FirstOrDefault(r => _administrators.GetValueOrDefault(r) == warning.Concerned);
                if (region == null) return;
            }
            region ??= allied.FirstOrDefault();
            if (region == null) return;
            var alternatives = border.Length > 0 ? border.Select(b => b.From).Where(Safe) :
                terminals.Select(t => t.Region);
            var risk = warning == null ? 0 : Math.Clamp((warning.Confidence - 50) / 100d +
                (warning.Observation?.Personnel ?? 0) * 2d / Math.Max(1, force.ActivePersonnel ?? 0), .2, 1);
            var order = new StagingOrder(other, region, defensive)
            {
                Alert = risk,
                Share = defensive ? .04 + .16 * risk : plan == null ? .2 : PreparatoryReadiness.Profile(plan.Mode).Share,
                Covert = plan?.Mode == "covert",
                Overseas = border.Length == 0,
                Lift = terminals.FirstOrDefault(t => t.Region == region).Capacity,
                Additional = [.. allied.Concat(alternatives).Where(r => r != region).Distinct().Take(Math.Min(3, age / 14))]
            };
            orders[id] = first == null ? order : first with { Others = first.Others.Add(order) };
        }
    }
}

internal sealed partial class FormationDeployments
{
    private static DefenseState PrepareSites(DefenseState force, StagingOrder? staging,
        DeploymentLogisticsPolicy? policy, bool authorized, SecurityState security, MovementDay day, FormationFront[] fronts)
    {
        var date = day.Date;
        var plans = new List<AssemblyPlan>();
        var personnel = force.ActivePersonnel ?? 0;
        double cost = 0;
        if (staging != null && policy != null && authorized)
        {
            var capacity = DeploymentLogistics.FundedCapacity(force, policy, date);
            var quota = Math.Min(capacity * .08, personnel * .002 * (force.Stores?.Availability ?? 1)) /
                (1 + staging.Others.Length);
            foreach (var order in staging.All())
            {
                var old = force.AssemblyFor(order.Opponent);
                // A lost depot cannot transfer its equipment to an unrelated site overnight.
                if (old?.Sites.Contains(order.Region) == false) old = null;
                var amount = (int)Math.Max(0, Math.Min(quota * (order.Covert ? .55 : 1),
                    personnel / (12 * (1 + staging.Others.Length)) - (old?.Stores ?? 0)));
                var lift = order.Overseas && !order.Defensive ? (int)Math.Min(personnel * order.Share,
                    (old?.LiftReady ?? 0) + Math.Min(order.Lift, quota) * (order.Covert ? .6 : 1)) : 0;
                var plan = new AssemblyPlan(order.Opponent, old?.Since ?? date, [order.Region, .. order.Additional],
                    (old?.Stores ?? 0) + amount, (old?.Equipment ?? 0) + amount / 2,
                    (old?.Ammunition ?? 0) + amount / 3)
                {
                    LiftReady = lift,
                    Alert = order.Alert,
                    Works = order.Defensive && quota > 0 ?
                        Math.Min(.28, (old?.Sites.Contains(order.Region) == true ? old.Works : 0) + .008 * order.Alert) : 0
                };
                plans.Add(plan);
                var posted = PreparatoryReadiness.Present(force, plan);
                cost += (amount + .025 * posted * (1 + order.Alert) + .01 * lift) *
                    policy.DailyCostMillionsPerThousand / 1000;
            }
        }
        void Retain(AssemblyPlan? prior)
        {
            if (prior == null || plans.Any(p => p.Opponent == prior.Opponent)) return;
            if (security.Disputes.Any(w => w.Opposes(force.CountryId, prior.Opponent) &&
                w.WarSince is { } since && w.PeaceOn == null && date.DayNumber - since.DayNumber < 14) ||
                fronts.Any(f => f.Opponent == prior.Opponent && f.ActiveDays == 0)) plans.Add(prior);
        }
        Retain(force.Assembly);
        foreach (var old in force.OtherAssemblies ?? []) Retain(old);
        var account = force.Travel ?? new(new(), new());
        return force with
        {
            Assembly = plans.FirstOrDefault(),
            OtherAssemblies = plans.Count > 1 ? [.. plans.Skip(1)] : null,
            Travel = cost <= 0 ? force.Travel : account with { Accrued = account.Accrued.Add(new(Transport: cost)) }
        };
    }

    internal static bool Staged(ArmyFormation g) =>
        g.Mission is { Lift: null } m && m.BattleId.StartsWith(StagingOrder.Prefix, StringComparison.Ordinal);

    internal static string? StagingOpponent(ArmyFormation g) =>
        Staged(g) ? g.Mission!.BattleId[StagingOrder.Prefix.Length..] : null;

    private bool Assemble(DefenseState force, StagingOrder order, ImmutableArray<ArmyFormation>.Builder groups,
        HashSet<string> accessible, MovementDay day, DeploymentLogisticsPolicy policy, int movement,
        Func<ArmyFormation, string, FormationRoute, MarchPurpose, ArmyFormation> schedule)
    {
        if (!accessible.Contains(order.Region) || groups.Any(g => StagingOpponent(g) == order.Opponent && g.Mission!.RegionId == order.Region &&
            (g.Movement != null || day.Date.DayNumber % 14 != 0)) || force.Governance?.CanAuthorize == false ||
            !DeploymentLogistics.CanDeploy(force, order.Region, day.Date)) return false;
        // Even before hostilities, all assembly areas use the same day's
        // transport. Supplies for existing deployments are already spoken for.
        var slots = movement - DeploymentLogistics.Dispatched(groups, day.Date);
        if (slots < 1) return false;
        var room = DeploymentLogistics.Remaining(force, policy, day.Date, groups, [], 1).People();
        var stock = groups.Where(Staged).Sum(g => g.Personnel);
        var assigned = groups.Where(g => StagingOpponent(g) == order.Opponent).Sum(g => g.Personnel);
        var age = force.AssemblyFor(order.Opponent) is { } plan ? day.Date.DayNumber - plan.Since.DayNumber : 0;
        var limit = (int)Math.Min(Math.Min(room, policy.DailyTransportCapacity * (order.Covert ? .12 : .35) / (1 + order.Additional.Length)),
            (force.ActivePersonnel ?? 0) * Math.Min(.20, .06 + age * .0015) - stock);
        limit = Math.Min(limit, (int)((force.ActivePersonnel ?? 0) * order.Share) - assigned);
        if (limit < 1) return false;
        var domestic = accessible.Where(r => _owners.GetValueOrDefault(r) == force.CountryId &&
            !day.Severed(force.CountryId).Contains(r) && !day.Blocked(r)).ToHashSet();
        domestic.Add(order.Region);
        var find = routes.LandRoutesTo(order.Region, domestic, domestic.Contains, false, day.Date);
        foreach (var g in groups.Where(g => FieldOperations.AvailableReserve(g, day.Date, minimum: 4) &&
            g.Home != order.Region && domestic.Contains(g.Home))
            .OrderBy(g => routes.Distance(g.Home, order.Region)).ThenBy(g => g.Id, StringComparer.Ordinal))
        {
            var load = DeploymentLogistics.Load(g);
            var count = Math.Min(Math.Min(limit, g.Personnel / 4), (int)Math.Floor((slots + 1e-7) / load));
            if (count < 1 || find(g) is not { Days: > 0 } path || path.Days > DateOnly.MaxValue.DayNumber - day.Date.DayNumber) continue;
            var attached = groups.Where(x => x.DetachmentOf == g.Id).Sum(x => x.Personnel);
            count = Math.Min(count, g.Personnel - (g.Personnel + attached + 3) / 4);
            if (count < 1) continue;
            var establishment = CampaignModel.Establishment(g, count);
            var column = g with
            {
                Id = $"{g.Id}/{order.Key}/{order.Region}/{day.Date:yyyyMMdd}",
                DetachmentOf = g.Id,
                HomeRegionId = g.Home,
                Personnel = count,
                Establishment = establishment,
                Mission = new(order.Key, order.Region, order.Defensive)
            };
            groups[groups.IndexOf(g)] = g with { Personnel = g.Personnel - count, Establishment = g.Establishment - establishment };
            groups.Add(schedule(column, order.Region, path, MarchPurpose.Deployment));
            return true;
        }
        return false;
    }
}
