using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static CabinetCommand StrategyInstruction(string areas, int limit = 85) =>
        new("remit", Days: 365, Threshold: limit, Amount: 45, Message: "25,20,25,20,10|" + areas);

    [Fact]
    public void OfflineRemitIsBoundedAndCannotIssueAnOffensiveOrder()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, StrategyInstruction("war")));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, StrategyInstruction("shortage", 0)));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world,
            StrategyInstruction("shortage") with { Message = "100,100,0,0,0|shortage" }));
        world = Direct(engine, world, StrategyInstruction(""));
        var next = Calendar(engine, world);
        var plan = Office(next).Continuity!;
        Assert.Empty(plan.Executions);
        Assert.Null(plan.Remit!.Crisis);
        Assert.Equal(world.Date.AddDays(365), plan.Remit.Until);
        Assert.Null(Office(Direct(engine, next, new("remit", Mode: "off"))).Continuity!.Remit);
    }

    [Fact]
    public void OfflineRemitDoesNotReplaceAnAbsentRuleWhenAuthorityRejectsItsInitiative()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("ministry", Area: "economy", Mode: "rules"));
        world = Direct(engine, world, StrategyInstruction("shortage"));
        var country = world.Countries[^1];
        var budget = country.Budget!;
        world = world with
        {
            Countries = world.Countries.Replace(country, country with
            { Budget = budget with { Cash = budget.StabilizationFund + country.PublicAccounts!.Law.Current.Spending } }),
            Regions = [.. world.Regions.Select(r => r with { EnergyCoverage = 0 })]
        };
        var office = Office(world);
        world = ChangeOffice(world, office with { Emergency = "power", MonthlyEmergency = 1, EmergencyUntil = world.Date.AddDays(30) });
        var next = Calendar(engine, world);
        var cabinet = Office(next);
        Assert.Empty(cabinet.Continuity!.Scheme.Rules);
        Assert.DoesNotContain(cabinet.Agenda, m => m.Action == "emergency" && m.Option == "power");
        Assert.Equal("shortage", cabinet.Continuity.Remit!.Crisis);
    }

    [Fact]
    public void OfflineCompletedPredecessorRemainsConsumableAfterItsRuleExpires()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("ministry", Area: "finance", Mode: "rules"));
        world = Direct(engine, world, new("add", "relief", Metric: "always", Comparison: "eq", Threshold: 1, Days: 14));
        var parent = Assert.Single(Office(world).Continuity!.Scheme.Rules);
        world = Direct(engine, world, new("add", "health", Metric: "always", Comparison: "eq", Threshold: 1, After: parent.Id));
        var first = Calendar(engine, world);
        var complete = Calendar(engine, first);
        var next = Calendar(engine, complete, 14);
        var plan = Office(next).Continuity!;
        Assert.DoesNotContain(plan.Scheme.Rules, r => r.Id == parent.Id);
        Assert.Contains(plan.Executions, m => m.Rule == parent.Id && m.Completed != null);
        Assert.Contains(Office(next).Agenda, m => m.Action == "prioritize" && m.Target == "Healthcare");
        Assert.NotNull(Assert.Single(plan.Scheme.Rules).Consumed);
    }

    [Fact]
    public void OfflineBlockedRuleDoesNotReserveAnActionForTheRestOfTheDay()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("ministry", Area: "finance", Mode: "rules"));
        world = Direct(engine, world, new("add", "health", Metric: "always", Comparison: "eq", Threshold: 1, Priority: 10));
        world = Direct(engine, world, new("add", "relief", Metric: "always", Comparison: "eq", Threshold: 1, Priority: 1));
        var office = Office(world);
        var plan = office.Continuity!;
        world = ChangeOffice(world, office with
        {
            Policy = office.Policy with { Priority = "Education" },
            Continuity = plan with
            { Executions = [new(plan.Scheme.Rules[0].Id, Guid.NewGuid(), "health", world.Date, "Healthcare")] }
        });
        Assert.Contains(Office(Calendar(engine, world)).Agenda, m => m.Action == "prioritize" && m.Target == "Emergency");
    }

    [Fact]
    public void OfflineReliefMaturesIndependentlyAndPreservesTheOtherProgramme()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var date = world.Date;
        var active = ChangeOffice(world, Office(world) with
        {
            Emergency = "food",
            EmergencyUntil = date.AddDays(2),
            MonthlyEmergency = 2,
            AdditionalRelief = [new("power", date.AddDays(10), 3)]
        });
        Assert.Equal(5, Office(active).ReliefAt(date).Sum(x => x.Monthly));
        var one = Calendar(engine, active, 2);
        Assert.Equal("power", Assert.Single(Office(one).ReliefAt(one.Date)).Kind);
        Assert.Equal(3, Office(one).MonthlyEmergency);
        var end = Calendar(engine, one, 8);
        Assert.Empty(Office(end).ReliefAt(end.Date));
    }

    [Fact]
    public void OfflineRemitDiscussesOnlyDelegatedCrisesAndProtectsManualMinistries()
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, Presidential.Value, new("preset", "peace"));
        world = Direct(engine, world, StrategyInstruction("shortage"));
        var chief = Office(world);
        var id = Guid.NewGuid();
        var due = world.Date.AddDays(138);
        world = ChangeOffice(world, chief with
        {
            Leader = chief.Leader with { Capital = 50 },
            Continuity = chief.Continuity! with
            {
                Dilemmas = [new(id, "shortage", null, world.Date.AddDays(-40), due, Urgency: 90),
                    new(Guid.NewGuid(), "coupRisk", null, world.Date, due, Urgency: 100)]
            }
        });
        var manual = Direct(engine, world, new("ministry", Area: "economy", Mode: "manual"));
        Assert.Null(Office(Calendar(engine, manual)).Continuity!.Dilemmas[0].Choice);
        WorldState WithHealthRule(int threshold)
        {
            var office = Office(world);
            var plan = office.Continuity!;
            var rule = new StandingRule(Guid.NewGuid(), "health", "approval", "le", threshold, 5, null, 0, null);
            return ChangeOffice(world, office with
            { Continuity = plan with { Scheme = plan.Scheme with { Rules = [rule] } } });
        }
        Assert.Equal("concede", Office(Calendar(engine, WithHealthRule(-1))).Continuity!.Dilemmas[0].Choice);
        Assert.Null(Office(Calendar(engine, WithHealthRule(100))).Continuity!.Dilemmas[0].Choice);
        var next = Calendar(engine, world);
        var issues = Office(next).Continuity!.Dilemmas;
        Assert.Equal("concede", issues[0].Choice);
        Assert.Null(issues[1].Choice);
        Assert.Equal("concede", Office(Calendar(engine, next, 3)).Continuity!.Dilemmas[0].Result);
    }

    [Theory]
    [InlineData("Independent")]
    [InlineData("Lead")]
    public void OfflineCabinetCanReplaceIndependentAndPartyMinisters(string party)
    {
        var engine = new WorldEngine(Scenario);
        var world = Direct(engine, ParliamentOfHundred(engine), new("preset", "peace"));
        var country = world.Countries[^1];
        var life = country.Politics!;
        var post = life.Ministers[0] with { Party = party, Integrity = 1 };
        country = country with { Politics = life with { Ministers = life.Ministers.SetItem(0, post) } };
        world = world with { Countries = world.Countries.SetItem(world.Countries.Length - 1, country) };
        var id = Guid.NewGuid();
        var office = Office(world);
        world = ChangeOffice(world, office with
        {
            Continuity = office.Continuity! with
            {
                Dilemmas = [new(id, "ministerCrisis", post.Office, world.Date, world.Date.AddDays(138))]
            }
        });
        var choice = Direct(engine, world, new("council", "concede", Item: id));
        var result = Calendar(engine, choice, 3);
        Assert.Equal("concede", Office(result).Continuity!.Dilemmas.Single(d => d.Id == id).Result);
        var replacement = result.Countries[^1].Politics!.Ministers.Single(x => x.Office == post.Office);
        Assert.Equal(party, replacement.Party);
        Assert.True(replacement.Integrity > 1);
    }

    [Fact]
    public void OfflineCivicNegotiationTakesTimeAndCannotBeRepeatedDuringTheSameDispute()
    {
        var engine = new WorldEngine(Scenario);
        var world = ParliamentOfHundred(engine);
        var district = world.Countries[^1].Politics!.Regions[0];
        var request = new CabinetCommand("civic", "local", Partner: district.Id);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, world, request with { Partner = "absent" }));
        var filed = Direct(engine, world, request);
        var matter = Assert.Single(Office(filed).Continuity!.Civic.Matters);
        Assert.Equal(world.Date.AddDays(45), matter.Due);
        Assert.Equal(Office(world).Leader.Capital - 6, Office(filed).Leader.Capital);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, filed, request));
        var waiting = Calendar(engine, filed, 44);
        Assert.Null(Office(waiting).Continuity!.Civic.Matters.Single(x => x.Id == matter.Id).Result);
        var resolved = Calendar(engine, waiting);
        Assert.True(Office(resolved).Continuity!.Civic.Matters.Single(x => x.Id == matter.Id).Result is "completed" or "declined");
        Assert.Throws<InvalidOperationException>(() => Direct(engine, resolved, request));
    }

    [Fact]
    public void OfflineConferenceRequiresAnotherGovernmentAndCannotBeRatifiedTwice()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        Assert.Throws<InvalidOperationException>(() => Negotiate(engine, world, "PS-A",
            new("conference", "resolution", Message: "PS-A,PS-A")));
        var offer = Negotiate(engine, world, "PS-A", new("conference", "resolution", Message: "PS-B"));
        var meeting = Assert.Single(offer.PlayerStates!.Find("PS-B")!.Conferences);
        Assert.Equal("pending", meeting.Status);
        Assert.True(meeting.Due >= offer.Date.AddDays(138));
        var yes = new CabinetCommand("ballot", Mode: "yes", Item: meeting.Id);
        Assert.Throws<InvalidOperationException>(() => Negotiate(engine, offer, "PS-A", yes));
        var approved = Negotiate(engine, offer, "PS-B", yes);
        Assert.Throws<InvalidOperationException>(() => Negotiate(engine, approved, "PS-B", yes));
        var closed = Calendar(engine, approved, 7);
        var result = Assert.Single(closed.PlayerStates!.Find("PS-A")!.Conferences);
        Assert.Equal("fulfilled", result.Status);
        Assert.All(closed.PlayerStates.States, p => Assert.True(p.Reliability.IsDefaultOrEmpty));
        Assert.Equal(result, Assert.Single(closed.PlayerStates.Find("PS-B")!.Conferences));
        Assert.Equal(result, Assert.Single(Calendar(engine, closed).PlayerStates!.Find("PS-B")!.Conferences));
    }

    [Fact]
    public void OfflineConferenceChecksFundsBeforeSigningAndDoesNotPunishAnInnocentRecipient()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var donor = world.Countries.First(c => c.Id == "PS-A");
        world = world with
        {
            Countries = world.Countries.Replace(donor, donor with
            { Budget = donor.Budget! with { Cash = donor.Budget.StabilizationFund } })
        };
        var proposed = Negotiate(engine, world, donor.Id, new("conference", "aid", Partner: "PS-B", Message: "PS-B", Amount: 1, Days: 3));
        var id = Assert.Single(proposed.PlayerStates!.Find(donor.Id)!.Conferences).Id;
        var vote = Negotiate(engine, proposed, "PS-B", new("ballot", Mode: "yes", Item: id));
        var settled = Calendar(engine, vote, 7);
        Assert.All(settled.PlayerStates!.States, p =>
        {
            var record = Assert.Single(p.Conferences);
            Assert.Equal("unfunded", record.Status);
            Assert.Equal(0, record.Paid);
            Assert.True(p.Reliability.IsDefaultOrEmpty);
        });
    }

    [Fact]
    public void OfflineFundedConferencePaysExactlyOnceAndCreditsOnlyTheDonor()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var payer = world.Countries.First(c => c.Id == "PS-A");
        var funded = payer with { Budget = payer.Budget! with { Cash = payer.Budget.StabilizationFund + 1000000 } };
        world = world with { Countries = world.Countries.Replace(payer, funded) };
        var proposed = Negotiate(engine, world, payer.Id, new("conference", "aid", Partner: "PS-B", Message: "PS-B", Amount: 1, Days: 1));
        var proposal = Assert.Single(proposed.PlayerStates!.Find(payer.Id)!.Conferences);
        var vote = Negotiate(engine, proposed, "PS-B", new("ballot", Mode: "yes", Item: proposal.Id));
        var settled = Calendar(engine, vote, 7);
        var donor = settled.PlayerStates!.Find(payer.Id)!;
        var record = Assert.Single(donor.Conferences);
        Assert.Equal("fulfilled", record.Status);
        Assert.True(record.Paid > 0);
        Assert.Equal(1, Assert.Single(donor.Reliability).Change);
        Assert.True(settled.PlayerStates.Find("PS-B")!.Reliability.IsDefaultOrEmpty);
        var budget = settled.Countries.First(c => c.Id == payer.Id).Budget!;
        Assert.True(budget.Cash < funded.Budget.Cash);
        Assert.Equal(budget.Cash, Calendar(engine, settled).Countries.First(c => c.Id == payer.Id).Budget!.Cash);
    }

    [Fact]
    public void OfflineConferenceRejectsUnsignedTransfersAndInvalidFinancialTerms()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        var loan = new CabinetCommand("conference", "loan", Partner: "PS-B", Message: "PS-B", Amount: 1, Days: 6, Threshold: 425);
        foreach (var cmd in new[] { loan with { Days = 13 }, loan with { Threshold = -1 }, loan with { Amount = 0 },
            loan with { Partner = "PS-A" }, loan with { Item = Guid.NewGuid() }, loan with { Key = "declaration" } })
            Assert.Throws<InvalidOperationException>(() => Negotiate(engine, world, "PS-A", cmd));
        var offered = Negotiate(engine, world, "PS-A", loan with { Key = "aid" });
        var id = Assert.Single(offered.PlayerStates!.Find("PS-A")!.Conferences).Id;
        var no = Negotiate(engine, offered, "PS-B", new("ballot", Mode: "no", Item: id));
        Assert.All(no.PlayerStates!.States, p => Assert.Equal("declined", Assert.Single(p.Conferences).Status));
        Assert.Equal(world.Countries, no.Countries);
    }
}
