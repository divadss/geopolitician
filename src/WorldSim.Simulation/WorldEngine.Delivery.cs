using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static bool CapitalWorks(string key) => key is "industry" or "innovation" or "road" or "rail" or "port";
    private static double Delivery(CountryState c) => Math.Clamp(.60 + .004 * (c.Society?.Administration ?? 50) -
        .002 * (c.Politics?.Power.Corruption ?? 0) - (c.Institutions?.Transition == null ? 0 : .08), .35, 1);
    private static int CapacityOf(CountryState c) => Math.Clamp((int)(7 * Delivery(c)) - (c.Budget?.PaymentArrears > 0 ? 2 : 0), 1, 7);

    private double ReadOutcome(WorldState world, CountryState state, string key, string? target)
    {
        if (target != null && _regionIndex.TryGetValue(target, out var i))
        {
            var r = world.Regions[i];
            return key switch
            {
                "road" => r.Transport?.MotorwayQuality ?? 0,
                "rail" => r.Transport?.RailQuality ?? 0,
                "port" => r.Transport?.PortImprovement ?? 0,
                "innovation" => r.Technology,
                "industry" => r.Accounts?.ProductiveCapital ?? 0,
                "rescue" => r.Employment,
                "priceCap" => r.Accounts?.NextPrices.Food ?? 0,
                _ => r.Satisfaction
            };
        }
        return key switch
        {
            "privatize" or "nationalize" => 100 * (state.Institutions?.Practice.Ownership.Industry.Public ?? 0),
            "creditors" or "warBonds" => state.Debt,
            "foodReserve" => MeasureOffice(world, state.Id).Food * 100,
            "powerReserve" => MeasureOffice(world, state.Id).Power * 100,
            _ => state.GovernmentSupport
        };
    }

    private (WorldState, CabinetPlan, GovernmentOffice) AdvanceMeasure(WorldState world, PlayerState player,
        CabinetPlan plan, GovernmentOffice office, CabinetAssignment task)
    {
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var on = world.Date;
        var works = CapitalWorks(task.Key);
        var opposite = task.Key switch
        {
            "privatize" => "nationalize",
            "nationalize" => "privatize",
            "platformSocial" => "platformMarket",
            "platformMarket" => "platformSocial",
            _ => ""
        };
        var reversal = plan.Outcomes.Any(x => x.Key == opposite && on.DayNumber - x.On.DayNumber < 365);
        var resistance = Math.Clamp(((country.PublicAffairs?.Resistance ?? 40) - 40) * .005 +
            (100 - plan.Civic.Control) * .004 + (1 - Delivery(country)) * .45 + (reversal ? .2 : 0), 0, .9);
        var delay = task.Stages > 1 && task.Delays < 3 &&
            RandomEventCalendar.Sample(_scenario.EventSeed, on, "project/delay", task.Id.ToString("N")) < resistance;
        var freeze = works && plan.Scheme.PauseWorks && (country.Budget?.PaymentArrears > 0 ||
            plan.Remit is { } mandate && mandate.Until > on && DebtRatio(country) >= mandate.DebtLimit ||
            country.PublicAccounts?.Law.Status == "Shutdown" || country.Banking?.CapitalConstrained == true && FreeCash(country, office) <= 0);
        var (changed, status, paid) = freeze || delay ? (world, freeze ? "fiscalHold" : "resistance", 0d) :
            SettleMeasure(world, player with { Office = office }, task);
        world = changed;
        var progress = task.Completed + (status == "implemented" ? 1 : 0);
        var wait = (status is "fiscalHold" or "resistance" || status == "unfunded" && task.Stages > 1) && task.Delays < 12;
        var running = status == "implemented" && progress < task.Stages;
        var result = running ? "stage" : !wait && status is "fiscalHold" or "resistance" ? "unfinished" : status;
        var revised = task with
        {
            Paid = task.Paid + paid,
            Completed = progress,
            Status = running || wait ? null : result,
            Review = running || wait ? LimitDate(on, wait ? 31 : 91) : on,
            Hold = wait ? result : null,
            Delays = wait ? task.Delays + 1 : 0
        };
        if (status == "implemented" && !running)
        {
            if (reversal)
            {
                country = world.Countries[index];
                var life = country.Politics;
                country = country with
                {
                    CrisisInvestmentRisk = Math.Min(.4, country.CrisisInvestmentRisk + .04),
                    GovernmentSupport = Math.Max(0, country.GovernmentSupport - 2),
                    Politics = life == null ? null : life with { Trust = Math.Max(0, life.Trust - 3) }
                };
                world = world with { Countries = world.Countries.SetItem(index, country) };
                office = office with { Leader = office.Leader with { Standing = Math.Max(0, office.Leader.Standing - 4) } };
                plan = Logged(plan, new(on, task.Key, "reversal", "implemented"));
            }
            var outcomes = plan.Outcomes;
            if (outcomes.Length >= 48) outcomes = outcomes.RemoveAt(0);
            var service = works ? revised.Paid * .025 : 0;
            plan = plan with
            {
                Outcomes = outcomes.Add(new(task.Key, task.Target, on, LimitDate(on, 365),
                task.Opening, revised.Paid, AnnualService: service, NextService: service > 0 ? LimitDate(on, 365) : null))
            };
        }
        plan = Logged(plan with { Assignments = plan.Assignments.Replace(task, revised) },
            new(on, task.Key, "measure", result, "cash", paid, Subject: task.Target));
        return (world, plan, office);
    }

    private WorldState ReviewOutcomes(WorldState world, PlayerState player)
    {
        var index = _countryIndex[player.Id];
        var state = world.Countries[index];
        var plan = player.Office!.Continuity!;
        var on = world.Date;
        foreach (var review in plan.Outcomes.Where(x => x.Closing == null && x.Due <= on || x.NextService <= on))
        {
            var current = review;
            var domestic = review.Target == null || _regionIndex.TryGetValue(review.Target, out var target) &&
                OfficeRegions(world, index).Contains(target);
            if (current.Closing == null && domestic)
                current = current with { Closing = ReadOutcome(world, state, review.Key, review.Target) };
            if (current.NextService <= on && domestic)
            {
                var cost = Math.Min(FreeCash(state, player.Office), current.AnnualService);
                if (state.PublicAccounts?.Law.Status == "Shutdown") cost = 0;
                if (cost > 0)
                {
                    state = TransferCash(state, -cost);
                    var b = state.Budget! with { PublicMaintenance = state.Budget.PublicMaintenance + cost };
                    state = state with { Budget = b, BudgetBalance = b.Balance };
                }
                plan = Logged(plan, new(on, review.Key, "maintenance", cost < current.AnnualService ? "unfunded" : "paid",
                    "cash", cost, Subject: review.Target));
                current = current with { NextService = on.DayNumber - current.On.DayNumber >= 3650 ? null : LimitDate(on, 365) };
            }
            plan = plan with { Outcomes = domestic ? plan.Outcomes.Replace(review, current) : plan.Outcomes.Remove(review) };
        }
        return StorePlan(world with { Countries = world.Countries.SetItem(index, state) }, player, plan);
    }
}
