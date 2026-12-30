using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static double DebtRatio(CountryState state) => 100 * state.Debt / Math.Max(.001, 12 * OutputOf(state));

    private static CabinetRemit? ReadRemit(CabinetCommand cmd, DateOnly on, CabinetRemit? old)
    {
        if (cmd.Mode == "off") return null;
        if (cmd.Message?.Split('|') is not [var allocation, var allowed] ||
            cmd.Days is not (92 or 184 or 276 or 365 or 730 or 1095 or 1825) || cmd.Threshold is < 1 or > 500 ||
            cmd.Amount is < 0 or > 100) throw BadInstruction();
        var values = allocation.Split(',').Select(s => int.TryParse(s, out var n) ? n : -1).ToArray();
        var types = allowed.Split(',', StringSplitOptions.RemoveEmptyEntries).Distinct().ToImmutableArray();
        if (values.Length != 5 || values.Any(n => n is < 0 or > 100) || values.Sum() != 100 ||
            types.Any(t => t is not ("shortage" or "recession" or "warCouncil" or "faction" or "ministerCrisis" or "strike" or "diplomacy")))
            throw BadInstruction();
        return new(values[0], values[1], values[2], values[3], values[4], cmd.Amount, cmd.Threshold,
            LimitDate(on, cmd.Days), types)
        {
            History = old?.History ?? [],
            LastRation = old?.LastRation,
            Rationed = old?.Rationed ?? false,
            Shift = old?.Shift,
            LastStrategy = old?.LastStrategy,
            PriorStrategy = old?.PriorStrategy
        };
    }

    private WorldState DelegateCouncil(WorldState world, PlayerState player, CabinetPlan plan, CabinetRemit remit,
        bool priorityReserved)
    {
        var office = player.Office!;
        var on = world.Date;
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        if (office.Leader.Capital < 12 || country.Assembly?.Caretaker == true || plan.Until <= on) return world;
        foreach (var issue in plan.Dilemmas.Where(x => x.Choice == null && x.Result == null && x.Due > on &&
            remit.Delegated.Contains(x.Issue)).OrderByDescending(x => x.Urgency))
        {
            // Reserve a response window for the player unless the case is urgent.
            var age = on.DayNumber - issue.On.DayNumber;
            if (age < (issue.Urgency >= 80 ? 7 : 31)) continue;
            var area = issue.Issue switch
            {
                "shortage" => "economy",
                "recession" => "finance",
                "warCouncil" => "defence",
                "ministerCrisis" or "strike" => "interior",
                "faction" => "cabinet",
                _ => ""
            };
            var ministry = plan.Scheme.Ministries.FirstOrDefault(x => x.Area == area);
            if (ministry == null || ministry.Mode is "manual" or "ask") continue;
            if (issue.Issue is "shortage" or "recession" or "warCouncil" &&
                (priorityReserved || plan.Scheme.Forbidden.Contains("relief") ||
                    plan.Scheme.Rules.Any(r => (r.Asked != null || r.Declined) &&
                        StandingActions.Any(a => a.Key == r.Key && a.Action == "prioritize")) ||
                    office.Agenda.Any(m => m.Action is "prioritize" or "delegation"))) continue;
            if (issue.Issue == "ministerCrisis" && (remit.EffectiveRisk < 30 ||
                player.Seats?.Any(s => s.Role == issue.Subject) == true || office.Agreement != null)) continue;
            if (issue.Issue == "faction" && remit.Stability == 0) continue;
            var offer = 0;
            var cost = 0d;
            var spent = plan.SpentOn is { } billed && billed.Year == on.Year && billed.Month == on.Month;
            var total = spent ? plan.Spent : 0;
            var costs = spent ? plan.Costs : [];
            var used = costs.FirstOrDefault(c => c.Area == area)?.Cost ?? 0;
            string? method = null;
            var years = 1;
            if (issue.Issue == "strike")
            {
                if (plan.Bargaining is not { } limits || country.PublicAffairs?.Unions.FirstOrDefault(b =>
                    b.Sector == issue.Subject && b.Opened <= issue.On) is not { } branch) continue;
                years = limits.Years;
                var available = (country.PublicAccounts?.Law.Current.Spending ?? 0) / 12;
                foreach (var approach in new[] { "raise", limits.Alternative }.Where(x => x != "none")
                    .OrderByDescending(x => ExperienceScore(plan, "strike", x, on)))
                {
                    if (RepeatedFailure(plan, "strike", approach, on)) continue;
                    for (int n = 1; n <= limits.Raise; n++)
                    {
                        if (!AllowedSettlement(plan, country, branch, approach, n, years, on) ||
                            !IndustrialRelations.Agreement(country, branch, approach, n, years, FreeCash(country, office))) continue;
                        var bill = IndustrialRelations.Cost(branch, approach, n);
                        if (bill > 0 && (country.PublicAccounts?.Law.Status == "Shutdown" ||
                            total + bill > available * plan.Scheme.Budget / 100 || used + bill > available * ministry.Ceiling / 100)) continue;
                        (offer, method, cost) = (n, approach, bill);
                        break;
                    }
                    if (offer > 0) break;
                }
                if (offer == 0) continue;
            }
            var choice = issue.Issue == "warCouncil" && remit.Defence > remit.Households ? "hold" : "concede";
            var serial = CabinetId(on, index, 1700);
            var order = new PlayerOrder(serial, Guid.Empty, player.Id, office.Leader.Mandate, "standing", Confirm: true, Seat: plan.Seat)
            { Cabinet = new("council", choice, Item: issue.Id, Amount: offer, Mode: method, Days: years) };
            var revised = CouncilOrder(world, player, order, plan, delegated: true).World with { Revision = world.Revision, Events = world.Events };
            var current = revised.PlayerStates!.Find(player.Id)!;
            var after = current.Office!.Continuity!;
            if (cost > 0) after = after with
            {
                SpentOn = on,
                Spent = total + cost,
                Costs = costs.RemoveAll(m => m.Area == area).Add(new(area, used + cost))
            };
            return StorePlan(revised, current, Logged(after, new(on, issue.Issue, "initiative", choice,
                Motion: serial, Subject: issue.Subject)));
        }
        return world;
    }

    private WorldState ReviewRemit(WorldState world, string id, OfficeCheckpoint now, HashSet<string> reserved)
    {
        var state = world.PlayerStates!.Find(id)!;
        var office = state.Office!;
        var plan = office.Continuity!;
        var policy = plan.Remit!;
        var on = world.Date;
        if (policy.Until <= on)
            return StorePlan(world, state, Logged(plan with { Remit = null }, new(on, "remit", "sunset", "expired")));
        if (plan.Scheme.Name == "manual" || policy.Reviewed is { } reviewed && on.DayNumber - reviewed.DayNumber < 7)
            return world;
        var index = _countryIndex[id];
        var country = world.Countries[index];
        var history = policy.History;
        if (history.IsEmpty || history[^1].On.Month != on.Month || history[^1].On.Year != on.Year)
            history = (history.Length < 12 ? history : history.RemoveAt(0)).Add(now);
        var baseline = history[Math.Max(0, history.Length - 4)];
        var skill = country.Politics?.Ministers.Select(m => m.Skill).DefaultIfEmpty(50).Average() ?? 50;
        var risk = (int)Math.Clamp(policy.Risk * (.5 + skill / 200), 0, 100);
        var watch = .02 + skill * .0007;
        var threshold = .84 + watch;
        var food = now.Food < threshold || now.Food < .96 && baseline.Food - now.Food > .15 - watch;
        var power = now.Power < threshold || now.Power < .96 && baseline.Power - now.Power > .15 - watch;
        var pressure = DebtRatio(country) >= policy.DebtLimit || country.Budget?.PaymentArrears > 0;
        var falling = history.Length >= 3 && now.Output < .97 * baseline.Output;
        var war = world.Security!.Disputes.Any(w => w.Involves(id) && w.WarSince <= on && w.PeaceOn == null);
        var sources = policy.Delegated;
        var options = new List<(string Key, string Issue, double Score, int Amount)>();
        void Consider(string issue, string key, double score, int amount = 0)
        {
            if (sources.Contains(issue)) options.Add((key, issue, score, amount));
        }
        var grant = 1 + risk / 30;
        if (food) Consider("shortage", "food", policy.Households + 100 * (1 - now.Food), grant);
        if (power) Consider("shortage", "power", policy.Economy + 100 * (1 - now.Power), grant);
        if ((food || power) && now.Food < .65 && risk >= 25 && country.Directives?.Rationing == null)
            Consider("shortage", "ration", policy.Stability + 15, Math.Min(50, risk));
        if (war)
        {
            Consider("warCouncil", "defend", policy.Defence + 20);
            if (now.Fronts > 0 && risk >= 30 && !pressure) Consider("warCouncil", "readiness", policy.Defence, 1);
        }
        if (pressure || falling || country.Banking?.CapitalConstrained == true)
        {
            Consider("recession", pressure ? "solvency" : "recovery", policy.Economy + (pressure ? 45 : 10));
            Consider("recession", "maintenance", policy.Economy);
        }
        if (now.Approval < 40 || baseline.Approval - now.Approval > 8)
            Consider("strike", "social", policy.Households + 10);
        if (country.Politics?.Power.Corruption >= 60 || office.ProcurementCases > 0)
            Consider("ministerCrisis", "audit", policy.Stability + 5);
        if (office.Agreement?.ConfidenceOn != null)
            Consider("faction", "coalitionSupport", policy.Stability + 25);
        if (policy.Diplomacy > 0 && (state.Diplomacy?.Treaties.Any(t => t.InForce(on) && t.Kind == "banking" &&
            t.Expires <= LimitDate(on, plan.Scheme.Responses + 34)) ?? false))
            Consider("diplomacy", "banking", policy.Diplomacy);
        var rejected = plan.Executions.LastOrDefault(x => on.DayNumber - x.Filed.DayNumber < 92 &&
            office.Minutes.Any(m => m.MotionId == x.Motion && m.Result == "rejected"));
        if (rejected?.Key is "food" or "power" && (food || power))
            Consider("shortage", "relief", policy.Households + 65);
        if (rejected?.Key is "solvency" or "recovery" && (pressure || falling))
            Consider("recession", "audit", policy.Stability + 45);
        var lastStrategy = office.Minutes.LastOrDefault(m => m.Action == "strategy" && m.Result == "implemented");
        var restore = policy.LastStrategy != null && lastStrategy?.MotionId == policy.LastStrategy &&
            !pressure && !falling && now.Approval >= 50 && !war && plan.Peace == null;
        if (restore && StandingActions.FirstOrDefault(a => a.Action == "strategy" &&
            a.Option == (policy.PriorStrategy ?? "automatic")) is { } former)
            options.Add((former.Key, "restore", 90, 0));
        if (policy.Rationed && now.Food > .94 && office.Minutes.LastOrDefault(m =>
            m.Action == "rationing" && m.Result == "implemented")?.MotionId == policy.LastRation)
            options.Add(("normalSupply", "restore", 99, 0));
        policy = policy with
        {
            Reviewed = on,
            History = history,
            EffectiveRisk = risk,
            Crisis = options.Count == 0 ? null : options.MaxBy(x => x.Score).Issue
        };
        // Only a triggered explicit rule can claim the priority slot before the cabinet takes initiative.
        var priorityReserved = reserved.Contains("prioritize");
        var accepted = 0;
        foreach (var (key, issue, _, amount) in options.OrderByDescending(c => c.Score + 4 * ExperienceScore(plan, "outcome", c.Key, on)))
        {
            if (issue != "restore" && key is not ("food" or "power") && RepeatedFailure(plan, "outcome", key, on)) continue;
            var action = StandingActions.First(a => a.Key == key);
            state = world.PlayerStates!.Find(id)!;
            plan = state.Office!.Continuity!;
            var recent = plan.Executions.LastOrDefault(x => x.Key == key);
            if (recent != null && on.DayNumber - recent.Filed.DayNumber < (action.Action is "doctrine" or "alert" ? 180 : 30)) continue;
            if (action.Action == "strategy" && (plan.Peace != null ||
                policy.Shift is { } shift && on.DayNumber - shift.DayNumber < 90)) continue;
            if (plan.Scheme.Rules.Any(r => r.Key == key) || plan.Scheme.Forbidden.Contains(key) ||
                plan.Scheme.Ministries.Any(m => m.Area == action.Area && m.Mode is "manual" or "ask")) continue;
            var instruction = new StandingRule(CabinetId(on, index, 1100 + StandingActions.IndexOf(action)),
                key, key == "banking" ? "renewal" : "always", "eq", 1, 1, policy.Until, amount, null);
            var revised = ApplyInstruction(world, state, plan, instruction, false, now, reserved, true);
            world = revised;
            var applied = world.PlayerStates!.Find(id)!.Office!.Continuity!;
            if (applied.Executions.LastOrDefault() is not { } entry || entry.Rule != instruction.Id) continue;
            if (action.Action == "strategy") policy = policy with
            {
                PriorStrategy = policy.LastStrategy == null ? country.Directives?.Strategy : policy.PriorStrategy,
                LastStrategy = issue == "restore" ? null : entry.Motion,
                Shift = on,
                Previous = key
            };
            if (action.Action == "rationing") policy = policy with { LastRation = entry.Motion, Rationed = key == "ration" };
            if (++accepted >= (skill >= 60 ? 3 : 2)) break;
        }
        state = world.PlayerStates!.Find(id)!;
        plan = state.Office!.Continuity! with { Remit = policy };
        world = StorePlan(world, state, plan);
        return DelegateCouncil(world, world.PlayerStates!.Find(id)!, plan, policy, priorityReserved);
    }
}
