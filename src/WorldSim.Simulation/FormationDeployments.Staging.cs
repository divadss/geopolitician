using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed record StagingOrder(string Opponent, string Region, bool Defensive)
{
    internal ImmutableArray<string> Additional { get; init; } = [];
    internal string Key => "staging/" + Opponent;
}

internal sealed partial class SecuritySimulation
{
    // One crisis per country, with several assembly areas. Intelligence can trigger defensive
    // preparation but never grants permission to cross a border or open a war.
    internal Dictionary<string, StagingOrder> Preparations(SecurityState state, MovementDay day)
    {
        var orders = new Dictionary<string, StagingOrder>();
        if (scenario.Id != "world-2000") return orders;
        var active = state.Disputes.Where(w => w.WarSince != null && w.PeaceOn == null).ToArray();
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
                if (report.Kind == "warning" && report.Concerned == service.CountryId && report.PreparedOn <= day.Date &&
                    report.ConfirmedOn == null && report.Confidence >= 65 && day.Date.DayNumber - report.On.DayNumber is >= 0 and < 14)
                    Consider(service.CountryId, report.Subject, true);
        return orders;

        void Consider(string id, string other, bool defensive)
        {
            if (orders.ContainsKey(id) || active.Any(w => w.Involves(id)) ||
                !_countries.ContainsKey(other) || !_countries.ContainsKey(id) ||
                day.Country(id)?.Institutions?.HasState == false || day.Country(other)?.Institutions?.HasState == false ||
                state.Defense.FirstOrDefault(d => d.CountryId == id) is not { ApprovedMonthlyBudget: > 0 } force ||
                force.Governance?.CanAuthorize == false || force.Governance?.CanContinue == false) return;
            bool Safe(string r) => _administrators.GetValueOrDefault(r) == id && day.Controllers.GetValueOrDefault(r, id) == id &&
                !day.Contested.Contains(r) && !day.Blocked(r) && !day.Severed(id).Contains(r) &&
                DeploymentLogistics.CanDeploy(force, r, day.Date);
            var border = borders.Where(b => b.Left == id && b.Right == other).ToArray();
            var region = border.Select(b => b.From).FirstOrDefault(Safe);
            if (border.Length == 0)
                region = (scenario.CivilTransport?.Terminals ?? []).Where(t => t.Mode == "port" && _coastal.Contains(t.RegionId) &&
                    Safe(t.RegionId) && !PopulationScope.Separate(id, t.RegionId) && day.Available(t) > 0)
                    .OrderByDescending(t => t.MonthlyCapacity.Passengers).ThenBy(t => t.Id, StringComparer.Ordinal)
                    .FirstOrDefault()?.RegionId;
            if (region == null) return;
            var age = force.Assembly is { } prep && prep.Opponent == other ? day.Date.DayNumber - prep.Since.DayNumber : 0;
            var allied = (state.Stations?.Agreements ?? []).Where(a => a.Guest == id && a.Host != other &&
                a.Usable(MilitaryBranch.Land, day.Date, state, day.Controllers) && !day.Blocked(a.Region) &&
                day.Permission(id, a.Host, false, null) != null && borders.Any(b => b.From == a.Region && b.Right == other))
                .Select(a => a.Region);
            var alternatives = border.Length > 0 ? border.Select(b => b.From).Where(Safe) :
                (scenario.CivilTransport?.Terminals ?? []).Where(t => Safe(t.RegionId) && day.Available(t) > 0 &&
                    t.Mode is "port" or "airport" && !PopulationScope.Separate(id, t.RegionId))
                .OrderByDescending(day.Available).Select(t => t.RegionId);
            orders.Add(id, new(other, region, defensive)
            {
                Additional = [.. allied.Concat(alternatives).Where(r => r != region).Distinct().Take(Math.Min(3, age / 14))]
            });
        }
    }
}

internal sealed partial class FormationDeployments
{
    internal static bool Staged(ArmyFormation g) =>
        g.Mission is { Lift: null } m && m.BattleId.StartsWith("staging/", StringComparison.Ordinal);

    private bool Assemble(DefenseState force, StagingOrder order, ImmutableArray<ArmyFormation>.Builder groups,
        HashSet<string> accessible, MovementDay day, DeploymentLogisticsPolicy policy, int movement,
        Func<ArmyFormation, string, FormationRoute, MarchPurpose, ArmyFormation> schedule)
    {
        if (!accessible.Contains(order.Region) || groups.Any(g => Staged(g) && g.Mission!.RegionId == order.Region &&
            (g.Movement != null || day.Date.DayNumber % 14 != 0)) || force.Governance?.CanAuthorize == false ||
            !DeploymentLogistics.CanDeploy(force, order.Region, day.Date)) return false;
        // Even before hostilities, all assembly areas use the same day's
        // transport. Supplies for existing deployments are already spoken for.
        var slots = movement - DeploymentLogistics.Dispatched(groups, day.Date);
        if (slots < 1) return false;
        var room = DeploymentLogistics.Remaining(force, policy, day.Date, groups, [], 1).People();
        var stock = groups.Where(Staged).Sum(g => g.Personnel);
        var age = force.Assembly == null ? 0 : day.Date.DayNumber - force.Assembly.Since.DayNumber;
        var limit = (int)Math.Min(Math.Min(room, policy.DailyTransportCapacity * .35 / (1 + order.Additional.Length)),
            (force.ActivePersonnel ?? 0) * Math.Min(.20, .06 + age * .0015) - stock);
        if (limit < 1) return false;
        var domestic = accessible.Where(r => _owners.GetValueOrDefault(r) == force.CountryId &&
            !day.Severed(force.CountryId).Contains(r) && !day.Blocked(r)).ToHashSet();
        domestic.Add(order.Region);
        var find = routes.LandRoutesTo(order.Region, domestic, domestic.Contains, false, day.Date);
        foreach (var g in groups.Where(g => g.Branch == MilitaryBranch.Land && g.RegionId == g.Home &&
            g.Home != order.Region && domestic.Contains(g.Home) && g.Mission == null && g.Movement == null &&
            g.DetachmentOf == null && g.EquipmentPurchaseId == null && g.Personnel >= 4 &&
            !g.Id.StartsWith("exchange-", StringComparison.Ordinal) && !(g.RestUntil > day.Date))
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
