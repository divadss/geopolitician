using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static double AvailableAppropriation(CountryState country, string? source, ProgrammeTerm? term)
    {
        if (country.PublicAccounts?.Law is not { Status: not "Shutdown" } law ||
            term is not { Share: >= 1 and <= 20 } || !PlayerAuthority.Chapters.Contains(source)) return 0;
        var line = law.Current.Chapters[(int)Enum.Parse<BudgetChapter>(source!)];
        return line.Total * term.Share / 100;
    }

    private bool AdmissibleGoal(WorldState world, PlayerState player, CountryState country, OfficialMotion motion)
    {
        if (motion.Plan is not { Months: 6 or 12 or 24 or 36 or 48 or 60 } term ||
            motion.Review.Year > 9994 || motion.Target is not ("debtRatio" or "jobs" or "rail") ||
            (motion.Target == "rail") != (motion.Region != null) || motion.Cost <= 0 ||
            motion.Cost > AvailableAppropriation(country, motion.Option, term) + 1e-8 ||
            player.Office!.Goals.Any(g => g.Metric == motion.Target &&
                (g.Status == "open" || g.Deadline > world.Date))) return false;
        var baseline = ProgrammeBalance.Read(_scenario, world, country, StateFrontier.Read(_scenario, world, country.Id))
            .Value(motion.Target, motion.Region);
        if (!baseline.HasValue) return false;
        var starting = baseline.Value * 100;
        return motion.Target switch
        {
            "debtRatio" => motion.Value is >= 0 and <= 500 && motion.Value < starting &&
                motion.Option is "Education" or "Healthcare" or "PublicOrder" or "Administration" or "Research" or
                    "Economy" or "Construction" or "Benefits",
            "jobs" => motion.Option != "Economy" && motion.Value is > 0 and <= 100 && motion.Value > starting,
            "rail" => term.Months >= 36 && motion.Option != "Construction" && starting < 95 &&
                motion.Value is > 0 and <= 100 && motion.Value > starting && motion.Value <= starting + 9 + 1e-8,
            _ => false
        };
    }

    private static FiscalMandate ReviseBudget(FiscalMandate basis, Ministry[] lines, DateOnly date, string priority)
    {
        var current = basis.Current;
        var bill = new Appropriation(current.Revenue, [.. lines]);
        double Delta(BudgetChapter chapter) => bill.Amount(chapter) - current.Amount(chapter);
        var reference = Math.Max(1e-8, basis.ReferenceOutput);
        return basis with
        {
            Revised = bill,
            // Change the standing programme by the approved movement only.
            // Current can also include an expiring emergency appropriation.
            ServiceShare = Math.Max(0, basis.ServiceShare + (BudgetProcess.Civil(bill) - BudgetProcess.Civil(current)) / reference),
            BenefitShare = Math.Max(0, basis.BenefitShare + Delta(BudgetChapter.Benefits) / reference),
            CapitalShare = Math.Max(0, basis.CapitalShare + Delta(BudgetChapter.Construction) / reference),
            DefenceTransfer = basis.DefenceTransfer + Delta(BudgetChapter.Defence),
            RevisedOn = date,
            Priority = priority
        };
    }

    private WorldState SignProgramme(WorldState world, PlayerState player, CountryState country, OfficialMotion motion,
        Division division)
    {
        var office = player.Office!;
        var plan = motion.Plan!;
        var basis = country.PublicAccounts!.Law;
        var from = Enum.Parse<BudgetChapter>(motion.Option!);
        var to = motion.Target switch
        {
            "jobs" => BudgetChapter.Economy,
            "rail" => BudgetChapter.Construction,
            _ => from
        };
        var lines = basis.Current.Chapters.ToArray();
        // Debt relief saves this year's appropriation. Only a settled budget
        // changes outstanding principal. A new programme never creates cash.
        if (to == from) lines[(int)from] = lines[(int)from].Scale(1 - motion.Cost / lines[(int)from].Total);
        else BudgetProcess.Transfer(lines, from, to, motion.Cost);
        var revision = ReviseBudget(basis, lines, world.Date, to == from ? basis.Priority : to.ToString());
        var balance = ProgrammeBalance.Read(_scenario, world, country, StateFrontier.Read(_scenario, world, country.Id));
        var opening = balance.Value(motion.Target!, motion.Region)!.Value;
        var goal = new GovernmentGoal(motion.Target!, motion.Target == "debtRatio" ? "finance" : "economy",
            to.ToString(), opening, motion.Value / 100d, opening, world.Date, world.Date.AddMonths(plan.Months),
            "open", office.Leader.Generation)
        {
            Mandate = motion.Mandate,
            Allocation = new(motion.Option!, motion.Cost, motion.Region)
        };
        var index = _countryIndex[country.Id];
        var revised = country with { PublicAccounts = country.PublicAccounts with { Law = revision } };
        var notice = new WorldEvent($"{player.Id}/plan/{motion.Id:N}", "government_programme", world.Date,
            player.Id, null, "Vláda schválila nový závazek",
            FormattableString.Invariant($"{GoalLabel(goal.Metric)} · {motion.Value} % · {goal.Deadline:d. M. yyyy}"),
            player.PreviousEvent);
        var next = world with { Countries = world.Countries.SetItem(index, revised), Events = world.Events.Add(notice) };
        var agenda = office with
        {
            Goals = office.Goals.Add(goal),
            NextCommitment = office.NextCommitment < goal.Deadline ? office.NextCommitment : goal.Deadline
        };
        return Minute(next, player with { PreviousEvent = notice.Id, Office = agenda },
            motion, "implemented", to == from ? "saving" : "transfer", division, motion.Cost);
    }

    private static string GoalLabel(string metric) => metric switch
    {
        "food" => "Pokrytí potřeby jídla",
        "power" => "Pokrytí energetické potřeby",
        "jobs" => "Zaměstnanost pracovní síly",
        "rail" => "Stav železnice",
        "debtRatio" => "Dluh vůči rozpočtovému HDP",
        _ => "Podpora vlády"
    };
}
