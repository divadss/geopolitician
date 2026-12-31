using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class MilitarySuccession
{
    private static int Regulars(ArmyFormation group, ForcePartition split, bool local) =>
        group.Branch == MilitaryBranch.Navy || group.EquipmentPurchaseId.HasValue
            ? local ? group.Personnel : 0 : split.Part(group.Personnel, true);

    // Officers may be serving away from their home region. Count the portion of
    // existing units assigned in a normal separation, without assuming defections.
    internal static bool CanStaffCouncil(DefenseState? force, CountryDefinition parent, RegionDefinition region)
    {
        if (force is not { ActivePersonnel: >= 50, Composition: { } roster }) return false;
        var split = new ForcePartition(region.Population / Math.Max(1, parent.Regions.Sum(r => (double)r.Population)), 0);
        var regulars = 0;
        foreach (var group in ArmyFormations.For(roster))
        {
            if (group.Branch == MilitaryBranch.Unallocated) continue;
            regulars += Regulars(group, split, group.Home == region.Id);
            if (regulars >= 50) return true;
        }
        return false;
    }

    internal static SecurityState Divide(SecurityState security, SecurityDefinition rules, CountryDefinition parent,
        Independence state, double budgetShare, int defectors, out int joined, bool localOnly = false)
    {
        joined = 0;
        var force = security.Defense.FirstOrDefault(d => d.CountryId == state.Parent);
        if (force?.Composition is not { } roster) return security;
        var ids = state.Regions.ToHashSet();
        var split = ForcePartition.From(parent, state, rules);
        var original = ArmyFormations.For(roster);
        var baseRegion = parent.Regions.Where(r => ids.Contains(r.Id)).MaxBy(r => r.Population)!.Id;
        var fallback = parent.Regions.Where(r => !ids.Contains(r.Id)).MaxBy(r => r.Population)!.Id;
        var originalPorts = rules.FormationNetwork?.Ports ?? [];
        var bases = parent.Regions.Where(r => originalPorts.Contains(r.Id)).Select(r => r.Id).ToArray();
        var departing = new List<ArmyFormation>();
        var retained = new List<ArmyFormation>();
        var left = defectors;
        foreach (var group in original)
        {
            bool local = ids.Contains(group.Home);
            bool ship = group.Branch == MilitaryBranch.Navy;
            int n = Regulars(group, split, local);
            if (!group.EquipmentPurchaseId.HasValue && group.Branch == MilitaryBranch.Land && left > 0 &&
                (!localOnly || ids.Contains(group.RegionId) && group.Mission == null && group.Movement == null))
            {
                int extra = Math.Min(left, group.Personnel - n);
                n += extra;
                left -= extra;
            }
            var establishment = n == group.Personnel ? group.Establishment :
                (int)Math.Round((double)group.Establishment * n / group.Personnel);
            if (n > 0)
            {
                string home = local ? group.Home : baseRegion;
                departing.Add(group with
                {
                    Id = state.Id + "-" + group.Id,
                    Personnel = n,
                    Establishment = establishment,
                    HomeRegionId = home,
                    RegionId = home,
                    Movement = null,
                    Mission = null,
                    DetachmentOf = null
                });
            }
            if (n == group.Personnel) continue;
            var back = ship ? bases.FirstOrDefault(id => !ids.Contains(id)) ?? fallback : fallback;
            retained.Add(local ? group with
            {
                Personnel = group.Personnel - n,
                Establishment = group.Establishment - establishment,
                HomeRegionId = back,
                RegionId = back,
                Movement = null,
                Mission = null,
                DetachmentOf = null
            } :
                group with { Personnel = group.Personnel - n, Establishment = group.Establishment - establishment });
        }
        joined = defectors - left;
        DefenseState Portion(bool child)
        {
            var groups = child ? departing : retained;
            var f = child ? budgetShare : 1 - budgetShare;
            var branches = roster.Services.Select(s =>
            {
                var branch = s.Plan.Branch;
                int assigned = original.Where(g => g.Branch == branch).Sum(g => g.Personnel);
                int pool = Math.Max(0, (s.Plan.Personnel ?? 0) - assigned);
                int unassigned = branch == MilitaryBranch.Unallocated ? child ? 0 : pool : split.Part(pool, child);
                int n = groups.Where(g => g.Branch == branch).Sum(g => g.Personnel) + unassigned;
                var plan = split.Plan(s.Plan, child) with { Personnel = n };
                return new ServiceAccounts(plan, s.Approved * f);
            }).ToImmutableArray();
            int active = branches.Sum(s => s.Plan.Personnel ?? 0);
            var composition = ArmyFormations.Apply(roster with
            {
                Services = branches,
                Presence = [],
                CarrierAirGroups = child ? null : roster.CarrierAirGroups,
                UnassignedPersonnel = active - groups.Sum(g => g.Personnel)
            }, groups, state.Since);
            var result = child ? new DefenseState(state.Id, 0, 0, 0, force.Readiness * .85,
                ServiceSystem: force.ServiceSystem, CommitmentMonths: force.CommitmentMonths) : force;
            return result with
            {
                Conventional = force.Conventional == null ? null :
                    MissileLogistics.Portion(force.Conventional, budgetShare, child),
                ActivePersonnel = active,
                Reserves = branches.Sum(s => s.Plan.Reserves ?? 0),
                ApprovedMonthlyBudget = force.ApprovedMonthlyBudget * f,
                Composition = composition,
                StandingPayroll = force.StandingPayroll * f,
                Service = null,
                RegionalStaff = null,
                EquipmentPurchases = force.EquipmentPurchases is { } orders ?
                    [.. orders.Where(p => ids.Contains(p.RegionId) == child)] : null
            };
        }
        var stations = security.Stations;
        if (stations != null)
            stations = stations with
            {
                // The physical site and its history survive. A guest keeps
                // its own identity, only the host government changes.
                Sites = [.. stations.Sites.Select(s => !ids.Contains(s.Region) ? s :
                    s.Country != state.Parent ? s with { Host = state.Id } : s with
                {
                    Id = StationCalendar.SiteId(state.Id, s.Region, s.Branch),
                    Country = state.Id,
                    Host = state.Id
                })],
                Agreements = [.. stations.Agreements.Select(a => a.Host == state.Parent && ids.Contains(a.Region) && a.Ended == null
                    ? a with { Ended = state.Since, Reason = "Change of sovereignty", FeeUsd = 0 } : a)]
            };
        return security with { Defense = security.Defense.Replace(force, Portion(false)).Add(Portion(true)), Stations = stations };
    }
}
