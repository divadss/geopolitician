using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static bool ValidPledge(GovernmentOffice office, OfficialMotion motion)
    {
        var current = office.Goals.FirstOrDefault(g => g.Status == "open" && g.Metric == motion.Target);
        if (current == null || current.Started > motion.Filed || current.Deadline <= motion.Review ||
            current.Decision != null && current.Mandate == motion.Mandate) return false;
        return motion.Option switch
        {
            "adopt" => current.Mandate != motion.Mandate && motion.Value == 0,
            "withdraw" => motion.Value == 0,
            "amend" => (current.Metric switch
            {
                "approval" => motion.Value is >= 35 and <= 95,
                "debtRatio" => motion.Value is >= 0 and <= 500 && motion.Value < current.Opening * 100,
                "jobs" => motion.Value is > 0 and <= 100 && motion.Value > current.Opening * 100,
                "rail" => motion.Value is > 0 and <= 100 && motion.Value > current.Opening * 100 &&
                    motion.Value <= current.Opening * 100 + 9 + 1e-8,
                _ => motion.Value is >= 85 and <= 100
            }) &&
                Math.Abs(GoalPercent(current, current.Target) - motion.Value) >= .01,
            _ => false
        };
    }

    private static double GoalPercent(GovernmentGoal goal, double value) =>
        goal.Metric == "approval" ? value : value * 100;

    private WorldState ReviseProgramme(WorldState world, PlayerState player, OfficialMotion motion, Division division)
    {
        var office = player.Office!;
        var leader = office.Leader;
        var goal = office.Goals.First(g => g.Status == "open" && g.Metric == motion.Target);
        var before = GoalPercent(goal, goal.Target);
        var withdraw = motion.Option == "withdraw";
        var weaker = motion.Option == "amend" && (goal.Metric == "debtRatio" ? motion.Value > before : motion.Value < before);
        var target = motion.Option == "amend" ? (goal.Metric == "approval" ? motion.Value : motion.Value / 100d) : goal.Target;
        var revised = goal with
        {
            OriginalTarget = goal.OriginalTarget ?? goal.Target,
            Target = target,
            Mandate = motion.Mandate,
            Generation = leader.Generation,
            Decision = motion.Option,
            DecidedOn = world.Date,
            Status = withdraw ? "withdrawn" : "open"
        };
        // Changing the target never erases previous interruptions, invoices,
        // responsibility for a broken promise or the original deadline.
        var penalty = withdraw ? 8 : weaker ? 4 : 0;
        var terms = office.Terms;
        if (penalty > 0 && terms is [.., { Closing: null } term])
            terms = terms.SetItem(terms.Length - 1, term with { Broken = term.Broken + 1 });
        if (penalty > 0)
        {
            leader = leader with
            {
                Standing = Math.Max(0, leader.Standing - penalty / 2),
                Capital = Math.Max(0, leader.Capital - penalty)
            };
            var i = _countryIndex[player.Id];
            var country = world.Countries[i];
            world = world with
            {
                Countries = world.Countries.SetItem(i, country with
                {
                    GovernmentSupport = Math.Max(0, country.GovernmentSupport - penalty * .25)
                })
            };
        }
        var result = withdraw ? "withdrawn" : weaker ? "reduced" :
            motion.Option == "adopt" ? "adopted" : "raised";
        var title = result switch
        {
            "withdrawn" => "Vláda odvolala závazek",
            "reduced" => "Vláda snížila cíl",
            "adopted" => "Vláda převzala závazek",
            _ => "Vláda zvýšila cíl"
        };
        var metric = GoalLabel(goal.Metric);
        var explanation = FormattableString.Invariant($"{metric} · {before:0.##} %");
        if (motion.Option == "amend") explanation += FormattableString.Invariant($" → {motion.Value} %");
        var notice = new WorldEvent($"{player.Id}/promise/{motion.Id:N}", "government_pledge", world.Date,
            player.Id, null, title, explanation, player.PreviousEvent);
        var change = player with
        {
            PreviousEvent = notice.Id,
            Office = office with { Leader = leader, Goals = office.Goals.Replace(goal, revised), Terms = terms }
        };
        return Minute(world with { Events = world.Events.Add(notice) }, change, motion, "implemented", result, division);
    }
}
