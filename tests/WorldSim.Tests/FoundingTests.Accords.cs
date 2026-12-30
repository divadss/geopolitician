using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    private static WorldState Negotiate(WorldEngine engine, WorldState world, string from, CabinetCommand request)
    {
        var mandate = world.PlayerStates!.Find(from)!.Office!.Leader.Mandate;
        var order = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), from, mandate, "standing", Confirm: true) { Cabinet = request };
        return engine.Govern(world, order).World;
    }

    private static CabinetAccord Contract(WorldState world, string id = "PS-A") =>
        Assert.Single(world.PlayerStates!.Find(id)!.Office!.Continuity!.Accords);

    [Fact]
    public void OfflineAccordRequiresConsentForTheSameCounterofferAndDeliversOnlyOnce()
    {
        var engine = new WorldEngine(Scenario);
        var world = NeighbouringStates.Value;
        foreach (var id in new[] { "PS-A", "PS-B" })
        {
            var c = world.Countries.First(x => x.Id == id);
            world = world with
            {
                Countries = world.Countries.Replace(c, c with
                { Budget = c.Budget! with { Cash = c.Budget.StabilizationFund + 1000000 } })
            };
        }
        var offer = Negotiate(engine, world, "PS-A", new("accord", "investment", Partner: "PS-B", Amount: 3, Days: 1));
        var pending = Contract(offer);
        Assert.Equal(pending, Contract(offer, "PS-B"));
        Assert.True(pending.Due >= offer.Date.AddDays(138));
        Assert.Throws<InvalidOperationException>(() => Negotiate(engine, offer, "PS-A", new("answer", Mode: "accept", Item: pending.Id)));
        var counter = Negotiate(engine, offer, "PS-B", new("answer", Mode: "counter", Amount: 1, Item: pending.Id));
        Assert.Equal("PS-B", Contract(counter).Proposer);
        Assert.Equal(1, Contract(counter).Scale);
        var signed = Negotiate(engine, counter, "PS-A", new("answer", Mode: "accept", Item: pending.Id));
        Assert.Equal("ratifying", Contract(signed).Status);
        Assert.Equal(world.Countries, signed.Countries);
        var next = Calendar(engine, signed, 7);
        var contract = Contract(next);
        Assert.Equal("fulfilled", contract.Status);
        Assert.Equal(contract, Contract(next, "PS-B"));
        Assert.Equal(1, contract.Delivered);
        Assert.True(contract.PaidUsd > 0);
        foreach (var id in new[] { "PS-A", "PS-B" })
            Assert.True(world.Countries.First(x => x.Id == id).Budget!.Cash > next.Countries.First(x => x.Id == id).Budget!.Cash);
        Assert.Equal(contract, Contract(Calendar(engine, next)));
        Assert.Throws<InvalidOperationException>(() => Negotiate(engine, next, "PS-A", new("answer", Mode: "accept", Item: pending.Id)));
    }

    [Fact]
    public void OfflineAccordExtensionAndWithdrawalReachBothCabinets()
    {
        var engine = new WorldEngine(Scenario);
        var world = Negotiate(engine, NeighbouringStates.Value, "PS-A",
            new("accord", "investment", Partner: "PS-B", Amount: 2, Days: 6));
        var extended = Negotiate(engine, world, "PS-B", new("limits", Amount: 2, Days: 276));
        var offer = Contract(extended);
        Assert.Equal(extended.Date.AddDays(276), offer.Due);
        Assert.Equal(offer, Contract(extended, "PS-B"));
        var withdrawn = Negotiate(engine, extended, "PS-A", new("answer", Mode: "withdraw", Item: offer.Id));
        Assert.Equal("cancelled", Contract(withdrawn).Status);
        Assert.Equal(Contract(withdrawn), Contract(withdrawn, "PS-B"));
        Assert.Throws<InvalidOperationException>(() => Negotiate(engine, withdrawn, "PS-B",
            new("answer", Mode: "accept", Item: offer.Id)));
    }

    [Fact]
    public void OfflineUltimatumLapsesWithoutWarAndSecretMessagesRemainSeparate()
    {
        var engine = new WorldEngine(Scenario);
        var offer = Negotiate(engine, NeighbouringStates.Value, "PS-A", new("accord", "ultimatum", Partner: "PS-B", Amount: 1, Days: 1));
        var expired = Calendar(engine, offer, 138);
        Assert.Equal("expired", Contract(expired).Status);
        Assert.Equal(Contract(expired), Contract(expired, "PS-B"));
        Assert.False(expired.Security!.AtWar("PS-A", "PS-B", expired.Date));
        Assert.Empty(Office(expired).Continuity!.Letters);
    }

    [Fact]
    public void OfflineMeasuresRespectJurisdictionFundingAndTheIssuingMandate()
    {
        var engine = new WorldEngine(Scenario);
        var start = Presidential.Value;
        var player = start.PlayerStates!.States[0];
        var options = engine.CabinetChoices(start, player);
        Assert.Contains("foodReserve", options.Measures.Keys);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, start, new("measure", "industry", Mode: "cash", Partner: "CZ-20", Amount: 1)));
        var food = Direct(engine, start, new("measure", "foodReserve", Mode: "cash", Amount: 1));
        Assert.Null(food.Countries[^1].Directives?.Safeguards);
        var approved = Calendar(engine, food, 14);
        Assert.Equal(approved.Date.AddDays(184), approved.Countries[^1].Directives?.Safeguards?.Food);
        Assert.Null(Calendar(engine, Dismiss(food), 14).Countries[^1].Directives?.Safeguards);
        var initiative = Direct(engine, start, new("measure", "industry", Mode: "cash", Partner: player.Region, Amount: 1));
        var country = start.Countries[^1];
        var poor = country with { Budget = country.Budget! with { Cash = country.Budget.StabilizationFund } };
        var failed = Calendar(engine, initiative with { Countries = initiative.Countries.Replace(country, poor) }, 14);
        Assert.Equal("unfunded", Assert.Single(Office(failed).Continuity!.Assignments).Status);
        var original = start.Regions.First(r => r.Id == player.Region).Accounts!.ProductiveCapital;
        Assert.Equal(original, failed.Regions.First(r => r.Id == player.Region).Accounts!.ProductiveCapital);
        var rich = country with { Budget = country.Budget with { Cash = 1000000 } };
        var success = Calendar(engine, initiative with { Countries = initiative.Countries.Replace(country, rich) }, 14);
        var paid = Assert.Single(Office(success).Continuity!.Assignments).Paid;
        Assert.True(paid > 0);
        Assert.Equal(1000000 - paid, success.Countries[^1].Budget!.Cash, 6);
        Assert.True(success.Regions.First(r => r.Id == player.Region).Accounts!.ProductiveCapital > original);
    }

    [Fact]
    public void OfflineCouncilExpiresSafelyAndSurvivesAJsonRoundTrip()
    {
        var engine = new WorldEngine(Scenario);
        var start = Direct(engine, Presidential.Value, new("preset", "weekend"));
        var office = Office(start);
        var item = new CabinetDilemma(Guid.NewGuid(), "warCouncil", null, start.Date, start.Date.AddDays(276));
        var plan = office.Continuity! with { Dilemmas = [item] };
        var restored = JsonSerializer.Deserialize<CabinetPlan>(JsonSerializer.Serialize(plan))!;
        var world = ChangeOffice(start, office with { Continuity = restored });
        var expired = Calendar(engine, world, 277);
        Assert.Equal("expired", Assert.Single(Office(expired).Continuity!.Dilemmas, d => d.Id == item.Id).Result);
        Assert.Throws<InvalidOperationException>(() => Direct(engine, expired, new("council", "hold", Item: item.Id)));
        var submitted = Direct(engine, world, new("council", "concede", Item: item.Id));
        Assert.Throws<InvalidOperationException>(() => Direct(engine, submitted, new("council", "hold", Item: item.Id)));
        var decided = Calendar(engine, submitted, 3);
        Assert.Equal("Emergency", Office(decided).Policy.Priority);
    }
}
