using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    internal static PublicAffairs Remember(PublicAffairs life, string group, double effect, DateOnly on)
    {
        var old = life.Memory.FirstOrDefault(e => e.Group == group) ?? new(group, 0, on, 0, 0);
        return life with
        {
            Memory = life.Memory.RemoveAll(x => x.Group == group).Add(old with
            {
                Balance = Math.Clamp(old.Balance + effect, -25, 25),
                Last = on,
                Kept = old.Kept + (effect > 0 ? 1 : 0),
                Broken = old.Broken + (effect < 0 ? 1 : 0)
            })
        };
    }

    private WorldState ClosePublicAffairs(WorldState world)
    {
        var countries = world.Countries.ToBuilder();
        var events = world.Events.ToBuilder();
        var on = world.Date;
        var culturalVisitors = new long[world.Regions.Length];
        foreach (var flow in world.Tourism?.Flows ?? [])
            if (flow is { CrossBorder: true, Purpose: "Culture" } && _regionIndex.TryGetValue(flow.ToRegionId, out var destination))
                culturalVisitors[destination] += flow.OvernightTrips + flow.DayTrips;
        for (int i = 0; i < countries.Count; i++)
        {
            var c = countries[i];
            if (c.Institutions is not { HasState: true, Government: { } government } ||
                c.EconomyReport is not { } economy || c.Politics is not { } parties) continue;
            var old = c.PublicAffairs ?? new PublicAffairs();
            if (old.Reviewed >= on) continue;
            var regions = OfficeRegions(world, i);
            var holder = world.PlayerStates?.Find(c.Id);
            var cash = holder?.Office is { } office ? FreeCash(c, office) : c.Budget?.GrantCapacity ?? 0;
            var executive = holder is { HasExecutive: true, InOffice: true };
            var unions = IndustrialRelations.Close(c, on, regions.Sum(r => world.Regions[r].Accounts?.PublicServiceWages ?? 0),
                executive, cash, _scenario.EventSeed);
            var memory = old.Memory.IsEmpty ? old.Memory :
                old.Memory.Select(m => m with { Balance = .986 * m.Balance }).ToImmutableArray();
            var professional = c.Society?.Administration ?? 50;
            var loyalty = parties.Power.Blocs.FirstOrDefault(b => b.Name is "Civil service" or "Bureaucracy")?.Loyalty
                ?? parties.Power.Loyalty;
            var friction = .42 * (100 - professional) + .36 * (100 - loyalty) + .22 * parties.Power.Corruption;
            var resistance = Math.Clamp(.70 * old.Resistance + .30 * friction, 0, 100);
            var life = old with { Reviewed = on, Unions = unions, Memory = memory, Resistance = resistance };
            foreach (var b in old.Unions)
                if (b.Contract is { } deal && unions.FirstOrDefault(x => x.Sector == b.Sector) is { Contract: null })
                    life = Remember(life, "labour", deal.Until <= on ? 2 : -7, on);
            if (unions.Any(b => b.Months == 1))
                events.Add(new($"{c.Id}/stoppage/{on:yyyyMM}", "labour_dispute", on, c.Id, null,
                    "Odvětvová stávka", "Zaměstnanci omezili práci. Část výroby nebo služeb stojí.", null));

            // Only sustained, geographically grounded grievances can create a movement.
            var hardship = c.Development?.Pressure?.Severity ?? 0;
            var cause = c.Budget?.PaymentArrears > 0 ? "arrears" :
                hardship > .4 ? "livingCosts" :
                parties.Power.Corruption >= 65 && parties.Trust < 40 ? "integrity" : "localServices";
            var districts = regions.Select(r => world.Regions[r]).Where(r => r.Satisfaction < 42 ||
                cause == "localServices" && r.Infrastructure?.Services > .15 ||
                cause == "livingCosts" && r.Accounts?.StapleCoverage < .80)
                .OrderBy(r => r.Satisfaction).ThenBy(r => r.Id, StringComparer.Ordinal).Take(20).ToArray();
            var previous = old.Campaign;
            CivicCampaign? campaign = null;
            if (districts.Length > 0)
            {
                var same = previous?.Cause == cause && districts.Any(r => previous.Districts.Contains(r.Id));
                int months = same ? previous!.Months + 1 : 1;
                double support = Math.Clamp(.68 * (same ? previous!.Support : 0) +
                    .32 * (100 - districts.Average(r => r.Satisfaction)) + .05 * government.Organization, 0, 100);
                bool organized = months >= 4 && support >= 43;
                bool coordinated = organized && districts.Length > 1 && government.Organization +
                    c.Institutions.Practice.Axes.CivilLiberties + support > 115;
                campaign = new(cause, months, support, [.. districts.Select(r => r.Id)], organized, coordinated);
                if (organized)
                {
                    if (!same || previous?.Organized != true || coordinated && !previous.Coordinated)
                        events.Add(new($"{c.Id}/movement/{on:yyyyMM}", "civic_movement", on, c.Id, districts[0].Id,
                            coordinated ? "Protesty se spojily" : "Vznik občanského hnutí",
                            $"Počet zapojených regionů {districts.Length}. Hnutí požaduje jednání s vládou.", null));
                    var pressure = (coordinated ? .055 : .022) * support;
                    government = government with
                    {
                        Protest = Math.Clamp(government.Protest + pressure, 0, 100),
                        Organization = Math.Min(100, government.Organization + .4)
                    };
                    parties = parties with
                    {
                        Regions = [.. parties.Regions.Select(r => campaign.Districts.Contains(r.Id) ?
                            r with { LocalSupport = Math.Max(0, (r.LocalSupport ?? r.Authority) - .2 * pressure) } : r)]
                    };
                }
            }
            // Prestige is a long-run stock. Real growth, security, culture and science matter between events.
            var guests = regions.Sum(r => culturalVisitors[r]);
            var reach = Math.Min(1, guests / Math.Max(1d, economy.Labour.Workforce * .01));
            var culture = Math.Clamp((c.Progress?.Reputation ?? 50) + 10 * reach, 0, 100);
            if (life.Recreation is { } recreation) culture = .65 * culture + .35 * recreation.SoftPower;
            var success = Math.Clamp(economy.AnnualGrowth ?? 0, -.1, .1);
            double target = Math.Clamp(.30 * culture + .24 * parties.Power.Stability + .20 * professional +
                .26 * (100 - parties.Power.Corruption) + 60 * success + Math.Min(8, life.Research), 0, 100);
            life = life with { Campaign = campaign, Prestige = old.Reviewed == null ? target : old.Prestige + .009 * (target - old.Prestige) };
            c = c with { PublicAffairs = life, Politics = parties, Institutions = c.Institutions with { Government = government } };
            countries[i] = ConsiderHosting(c, world, regions, executive);
        }
        return world with { Countries = countries.MoveToImmutable(), Events = events.ToImmutable() };
    }

    private static CabinetPlan Learn(CabinetPlan plan, string issue, string approach, bool success, DateOnly on)
    {
        var lessons = plan.Experience;
        var item = lessons.FirstOrDefault(x => x.Issue == issue && x.Approach == approach);
        if (item != null) lessons = lessons.Remove(item);
        else item = new(issue, approach, 0, 0, on);
        if (lessons.Length >= 48) lessons = lessons.RemoveAt(0);
        return plan with
        {
            Experience = lessons.Add(item with
            {
                Last = on,
                Successes = Math.Min(100, item.Successes + (success ? 1 : 0)),
                Failures = Math.Min(100, item.Failures + (success ? 0 : 1))
            })
        };
    }

    private static int ExperienceScore(CabinetPlan plan, string issue, string approach, DateOnly on)
    {
        var record = plan.Experience.FirstOrDefault(e => e.Issue == issue && e.Approach == approach);
        if (record == null) return 0;
        var age = on.DayNumber - record.Last.DayNumber;
        return age >= 730 ? 0 : (int)(Math.Clamp(record.Successes - 2 * record.Failures, -6, 3) * (730 - age) / 730d);
    }
}
