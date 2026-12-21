using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CampaignEconomy
{
    // One unit is one month of full-intensity operations at current force size.
    internal static CampaignStores Stores(DefenseState force, double intensity, double funding,
        double inputs, double occupation, double resistance, double security)
    {
        var old = force.Stores;
        var opening = old?.Closing ?? 2 + .02 * force.Readiness;
        var target = Math.Clamp(intensity * (1 + .12 * security) + .3 * occupation, 0, 1);
        var conversion = Math.Clamp((old?.Conversion ?? 0) * .85 + target * .15, 0, 1);
        var demand = intensity + .17 * occupation * (1 + resistance);
        var capacity = (.12 + .64 * conversion) * Math.Clamp(funding, 0, 1) * Math.Clamp(inputs, 0, 1);
        var produced = Math.Min(capacity, Math.Max(0, 4 + demand - opening));
        var used = Math.Min(opening + produced, demand);
        var closing = Math.Max(0, opening + produced - used);
        var availability = demand > 0 ? used / demand : 1;
        return new(opening, produced, used, closing, availability, conversion, occupation, resistance);
    }

    internal static double Effectiveness(CampaignStores? stock) => stock == null ? 1 :
        (1 - .45 * (1 - stock.Availability)) * (1 - .22 * stock.Administration);

    internal static double Resistance(double previous, double satisfaction, double services, double garrison)
    {
        var target = Math.Clamp(.24 + .42 * (1 - satisfaction / 100) + .27 * (1 - services) - .32 * garrison, 0, 1);
        return .84 * previous + .16 * target;
    }

    internal static CampaignTerms Terms(DisputeState war, ConflictHistory history, CountryState a, CountryState b)
    {
        var front = war.Battles.FirstOrDefault(battle => battle.LocalParties == null);
        var attacker = war.Initiator ?? (front?.Administrator == war.SideA ? war.SideB : war.SideA);
        double Position(BattleState battle)
        {
            if (battle.Line is not { } line) return battle.Score;
            var home = war.Battles.First(x => x.RegionId == battle.RegionId && x.LocalParties == null).Administrator;
            return 100 * (home == war.SideA ? -line.ControlB : line.ControlA);
        }
        var score = war.Battles.Where(x => x.LocalParties == null).GroupBy(x => x.RegionId)
            .Select(g => Position(g.Last())).DefaultIfEmpty().Average();
        var protectedSettlement = Microstates.Invaded(war);
        var payer = !protectedSettlement && Math.Abs(score) > 25 ? (score > 0 ? war.SideB : war.SideA) : null;
        var observers = protectedSettlement || war.MediationOfferedOn != null || history.Grievance > 40;
        var reparation = payer == null ? 0 : history.CostUsd * .12;
        CampaignAim Aim(CountryState country, double direction, CampaignAim? prior, string? policy)
        {
            var offensive = attacker == country.Id;
            var target = prior?.Region ?? front?.RegionId;
            var goal = prior?.Goal ?? (war.Campaign != null ?
                (offensive ? "Projection" : "Deterrence") : offensive ? "Control" : "Defence");
            var position = direction * (war.Battles.LastOrDefault(x => x.LocalParties == null && x.RegionId == target) is { } latest ? Position(latest) : score);
            var fulfilment = Math.Clamp(goal switch
            {
                "Projection" => history.FirstContact == null ? 0 : .45 + position / 160,
                "Deterrence" => history.FirstContact == null ? 1 : .55 + position / 160,
                "Control" => position / 100,
                _ => 1 + Math.Min(0, position / 100)
            }, 0, 1);
            var ability = Math.Max(.001, country.Development?.Observation.NominalOutputUsd ?? 0);
            var burden = payer == country.Id ? Math.Min(6, reparation / ability * 2) : 0;
            var exhaustion = Math.Min(4, history.Days / 120d);
            var value = 5 * (fulfilment - .5) + exhaustion + (observers ? 1 : 0) - burden +
                (policy == "Seek a settlement" ? 3 : 0) + (country.Progress?.Course?.Flight ?? 0) * 2;
            return new(goal, target, fulfilment, Math.Clamp(value, -6, 8));
        }
        return new(Aim(a, 1, war.Terms?.SideA, war.Politics?.GoalA),
            Aim(b, -1, war.Terms?.SideB, war.Politics?.GoalB), observers, payer, reparation);
    }
}
