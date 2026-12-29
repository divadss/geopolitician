using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static WorldState PlanBasis()
    {
        var world = Presidential.Value;
        var country = world.Countries[^1];
        var budget = country.PublicAccounts!;
        var revised = country with
        {
            Debt = .4 * budget.Law.ReferenceOutput,
            PublicAccounts = budget with { Law = budget.Law with { Status = "Approved" } }
        };
        var r = world.Regions.First(r => r.Id == Prague.Region);
        var region = r with
        {
            Employment = .88,
            Accounts = r.Accounts! with { LaborForce = 100000 },
            Transport = new(70, 60, 85, 67, 315, null, new(world.Date, 20000, 300, 120, 0, 0, 0, null, 0))
        };
        return world with
        {
            Countries = world.Countries.SetItem(world.Countries.Length - 1, revised),
            Regions = world.Regions.Replace(r, region)
        };
    }

    private static PlayerOrder Proposal(WorldState world, string metric, int target, int months = 12, string? region = null) =>
        Submit(world, "plan", metric, "Administration", target, true) with { Plan = new(months, 5), Region = region };

    [Fact]
    public void ProgrammeDebtSavesFromAnExistingAppropriationAndHasItsOwnDeadline()
    {
        var engine = new WorldEngine(Scenario);
        var world = PlanBasis();
        var opening = world.Countries[^1];
        var spending = opening.PublicAccounts!.Law.Current;
        var amount = .05 * spending.Amount(BudgetChapter.Administration);
        var cut = Proposal(world, "debtRatio", 36);
        var voted = Vote(engine, world, cut);
        Assert.DoesNotContain(Office(voted).Goals, g => g.Allocation != null);
        Assert.Equal(spending, voted.Countries[^1].PublicAccounts!.Law.Current);
        var law = Calendar(engine, voted);
        Assert.Equal(["filed", "enacted", "implemented"], Office(law).Minutes.Where(m => m.MotionId == cut.Id).Select(m => m.Result));
        Assert.All(Office(law).Minutes.Where(m => m.MotionId == cut.Id),
            m => Assert.Equal(new FiscalTerms(36, "Administration", new(12, 5)), m.Bill));
        var promise = Assert.Single(Office(law).Goals, g => g.Allocation != null);
        Assert.Equal(law.Date.AddMonths(12), promise.Deadline);
        Assert.Equal(promise.Deadline, Office(law).NextCommitment);
        Assert.Equal(amount, promise.Allocation!.Amount, 7);
        var country = law.Countries[^1];
        Assert.Equal(spending.Spending - amount, country.PublicAccounts!.Law.Current.Spending, 6);
        Assert.Equal(opening.Debt, country.Debt);
        Assert.Equal(opening.Budget!.Cash, country.Budget!.Cash);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(law, cut with { Id = Guid.NewGuid() }));
        var firstReview = Calendar(engine, law, 90);
        Assert.Contains(Office(firstReview).Goals, g => g.Metric == "debtRatio" && g.Status == "open");
        var reduced = country with { Debt = .35 * country.PublicAccounts.Law.ReferenceOutput };
        var end = firstReview with { Date = promise.Deadline, Events = [] };
        Assert.Contains(Office(engine.ReviewPlayerStates(end)).Goals, g => g.Metric == "debtRatio" && g.Status == "missed");
        var kept = engine.ReviewPlayerStates(end with { Countries = end.Countries.SetItem(end.Countries.Length - 1, reduced) });
        Assert.Contains(Office(kept).Goals, g => g.Metric == "debtRatio" && g.Status == "kept");
        Assert.Null(Office(kept).NextCommitment);
        var relaxed = Vote(engine, law, Submit(law, "pledge", "debtRatio", "amend", 38, true));
        Assert.Equal(Office(law).Leader.Capital - 4, Office(relaxed).Leader.Capital);
    }

    [Fact]
    public void ProgrammeVotesCannotCommitMissingFundsOrAnUncontrolledDistrict()
    {
        var engine = new WorldEngine(Scenario);
        var world = PlanBasis();
        var rail = Proposal(world, "rail", 73, 48, Prague.Region);
        foreach (var illegal in new[]
        {
            rail with { Plan = new(48, 21) }, rail with { Plan = new(12, 5) }, rail with { Confirm = false },
            rail with { Region = "CZ-20" }, rail with { Option = "Construction" }, rail with { Value = 83 },
            Proposal(world, "jobs", 87), Proposal(world, "debtRatio", 41), Proposal(world, "jobs", 90, 12, Prague.Region),
            Submit(world, "tax", value: 21) with { Plan = new(12, 1) }
        }) Assert.Throws<InvalidOperationException>(() => engine.Govern(world, illegal));
        var voted = Vote(engine, world, rail);
        var blocked = Administration(voted, Prague.Region, voted.Countries[^1].Id, "CZE", true);
        var voided = Calendar(engine, blocked);
        Assert.DoesNotContain(Office(voided).Goals, g => g.Metric == "rail");
        var c = voted.Countries[^1];
        var accounts = c.PublicAccounts!;
        var stopped = c with { PublicAccounts = accounts with { Law = accounts.Law with { Status = "Shutdown" } } };
        var frozen = Calendar(engine, voted with { Countries = voted.Countries.SetItem(voted.Countries.Length - 1, stopped) });
        Assert.DoesNotContain(Office(frozen).Goals, g => g.Metric == "rail");
    }

    [Fact]
    public void ProgrammeRailRenewalUsesTheInvestmentQueueAndOnlyCompletedWorkCounts()
    {
        var engine = new WorldEngine(Scenario);
        var world = PlanBasis();
        var voted = Vote(engine, world, Proposal(world, "rail", 73, 48, Prague.Region));
        var state = Calendar(engine, voted);
        var goal = Assert.Single(Office(state).Goals, g => g.Metric == "rail");
        var from = world.Countries[^1].PublicAccounts!.Law.Current;
        var to = state.Countries[^1].PublicAccounts!.Law.Current;
        Assert.Equal(from.Spending, to.Spending, 6);
        Assert.Equal(from.Amount(BudgetChapter.Construction) + goal.Allocation!.Amount,
            to.Amount(BudgetChapter.Construction), 6);
        var region = state.Regions.First(r => r.Id == Prague.Region);
        var i = state.Regions.IndexOf(region);
        var currencies = new int[state.Regions.Length];
        TransportConstruction? Build(bool credit, double funds) => TransportConstruction.Plan(state, [i], currencies,
            state.Date, funds, credit, 42, railPriority: (region.Id, 73));
        Assert.Null(Build(false, 500));
        Assert.Null(Build(true, 0));
        var works = Build(true, 500)!;
        Assert.Equal("railQuality", works.Project.Kind);
        Assert.InRange(works.Project.ConstructionMonths, 30, 42);
        var partial = works.Settle(region.Transport!, works.Project.CostMillionsUsd / 2, state.Date);
        Assert.Equal(region.Transport!.RailQuality, partial.RailQuality);
        var finished = works.Settle(region.Transport, works.Project.CostMillionsUsd, goal.Deadline);
        Assert.Equal(76, finished.RailQuality);
        var day = state with
        {
            Date = goal.Deadline,
            Events = [],
            Regions = state.Regions.SetItem(i, region with { Transport = finished })
        };
        var kept = engine.ReviewPlayerStates(day);
        Assert.Contains(Office(kept).Goals, g => g.Metric == "rail" && g.Status == "kept" && g.Current == .76);
        var occupied = day with
        {
            Security = day.Security! with
            {
                Occupations = [new(region.Id, day.Countries[^1].Id, "CZE", "war", "clash", "battle", day.Date)]
            }
        };
        var unavailable = engine.ReviewPlayerStates(occupied);
        Assert.Contains(Office(unavailable).Goals, g => g.Metric == "rail" && g.Status == "missed" && g.Unavailable);
    }

    [Fact]
    public void ProgrammeJobsAndCoverageUseCurrentFiscalDistricts()
    {
        var engine = new WorldEngine(Scenario);
        var world = PlanBasis();
        var home = world.Regions.First(r => r.Id == Prague.Region);
        var other = world.Regions.First(r => r.Id == "CZ-20");
        var state = world.Countries[^1];
        var vote = Vote(engine, world, Proposal(world, "jobs", 91));
        var approved = Calendar(engine, vote);
        var goal = Assert.Single(Office(approved).Goals, g => g.Metric == "jobs");
        Assert.Equal(.88, goal.Opening, 7);
        var day = approved with
        {
            Date = goal.Deadline,
            Events = [],
            Regions = approved.Regions.Replace(home, home with { EnergyCoverage = 1 })
                .Replace(other, other with { Employment = .96, EnergyCoverage = 0, Accounts = other.Accounts! with { LaborForce = 100000 } })
        };
        Assert.Equal(1, engine.Standing(day, state.Id).Power, 7);
        var expanded = Administration(day, other.Id, "CZE", state.Id, true);
        Assert.InRange(engine.Standing(expanded, state.Id).Power, .01, .99);
        var result = engine.ReviewPlayerStates(expanded);
        var measured = Assert.Single(Office(result).Goals, g => g.Metric == "jobs");
        Assert.Equal("kept", measured.Status);
        Assert.Equal(.92, measured.Current, 7);
    }
}
