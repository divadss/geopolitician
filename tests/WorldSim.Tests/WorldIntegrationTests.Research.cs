using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ResearchBudgetsUseTheOpeningPublicFundingMixAcrossAllTreasuries()
    {
        var world = February.Value;
        var profiles = Scenario.Countries.ToDictionary(c => c.Id);
        foreach (var country in world.Countries)
        {
            var definition = profiles[country.Id];
            var share = Assert.IsType<double>(definition.Fiscal!.Treasury!.PublicResearchShare);
            Assert.InRange(share, 0, 1);
            var law = country.PublicAccounts!.Law;
            var target = Assert.IsType<double>(definition.ResearchOutputShare) * share;
            var actual = law.Original.Amount(BudgetChapter.Research) / law.ReferenceOutput;
            Assert.Equal(Math.Min(target, law.ServiceShare * .20), actual, 9);
        }
        Assert.Equal(.44506781, BudgetProcess.PublicResearchShare(profiles["CZE"]), 8);
        Assert.Equal(.07666941, BudgetProcess.PublicResearchShare(profiles["LUX"]), 8);
        Assert.Equal(.01913442, profiles["TWN"].ResearchOutputShare!.Value, 8);
        var index = Array.FindIndex(world.Countries.ToArray(), c => c.Id == "MNG");
        var research = world.Technology!.Countries[index];
        Assert.Equal(1, BudgetProcess.PublicResearchShare(profiles["MNG"]));
        Assert.Equal(research.Research!.PublicResearch, research.FundedResearch, 9);
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("BRA")]
    public void ResearchInputUsesSettledCashAndPreservesPrivateFunding(string id)
    {
        var world = February.Value;
        var index = Array.FindIndex(world.Countries.ToArray(), c => c.Id == id);
        var country = world.Countries[index];
        var book = country.PublicAccounts!;
        var month = Assert.Single(book.Months);
        var close = TechnologyModel.PublicFunding(book, month.First)!.Value;
        const int chapter = (int)BudgetChapter.Research;
        var amount = month.Charges.Chapters[chapter].Total;
        Assert.True(amount > 0);
        Assert.Equal((amount + (month.OpeningOverdue?[chapter] ?? 0) - (month.Overdue?[chapter] ?? 0)) /
            month.NominalOutput, close.Paid, 10);
        Assert.Null(TechnologyModel.PublicFunding(book, month.First.AddMonths(1)));
        var baseline = world.Technology!.Countries[index];
        Assert.Equal(close.Paid * baseline.ResearchOutput, baseline.Research!.PublicResearch, 6);
        Assert.InRange(baseline.Research.PublicResearch, 0, baseline.FundedResearch);
        var arrears = new double[Appropriation.Count];
        arrears[chapter] = amount;
        var due = month with { First = world.Date, OpeningOverdue = null, Overdue = [.. arrears] };
        var model = new TechnologyModel(Scenario);
        NationalTechnology Post(FiscalPeriod period)
        {
            var current = world.Countries.SetItem(index, country with { PublicAccounts = book with { Months = [period] } });
            return model.Close(world, [.. world.Regions], world.Date, [], null, null, [], current).Countries[index];
        }
        var withheld = Post(due);
        var paid = Post(due with { Overdue = null });
        var recovered = Post(due with { OpeningOverdue = [.. arrears], Overdue = null });
        Assert.Equal(1, withheld.Research!.UnpaidShare);
        Assert.Equal(0, recovered.Research!.UnpaidShare);
        Assert.Equal(baseline.Research.PublicResearch, withheld.Research.PublicResearch);
        Assert.True(paid.FundedResearch > withheld.FundedResearch);
        Assert.Equal(paid.FundedResearch - withheld.FundedResearch, recovered.FundedResearch - paid.FundedResearch, 7);
        Assert.Equal(Private(withheld), Private(recovered), 7);
        var left = paid.Research!.Portion(.27, true);
        var right = paid.Research.Portion(.73, false);
        Assert.Equal(paid.Research.PublicResearch, left.PublicResearch + right.PublicResearch, 7);
        Assert.Equal(paid.Research.LatestFunding, left.LatestFunding + right.LatestFunding, 7);

        static double Private(NationalTechnology state) => state.FundedResearch - state.Research!.PublicResearch;
    }

    [Fact]
    public void TechnologyViewsOnlyExposePublishedFiscalRatiosAndRealizedChanges()
    {
        var world = February.Value;
        var state = world.Technology!.Countries.Single(c => c.CountryId == "CZE");
        var computed = Server.ResearchView.Describe(state, world.Date)!;
        Assert.True(computed.OutputShare >= computed.GovernmentShare);
        Assert.True(computed.GovernmentShare > 0);
        Assert.Equal(1, computed.Months);
        Assert.Null(computed.Review);
        Assert.Null(Server.ResearchView.Describe(state, world.Date.AddDays(-1)));
        var year = new ResearchYear(world.Date.Year, 12, .02, .014, 4, 2, new(0, .03, "FRA", 4), new(0, 0, null, 0));
        var pending = state with { Research = state.Research! with { Review = year } };
        Assert.Null(Server.ResearchView.Describe(pending, world.Date)!.Review);
        var visible = Server.ResearchView.Describe(pending, new(2001, 1, 1))!;
        Assert.Equal(year, visible.Review);
        var json = JsonSerializer.Serialize(visible);
        Assert.DoesNotContain("FinancedResults", json);
        Assert.DoesNotContain("ResearchAdjustment", json);
    }

    [Fact]
    public void DuringDecemberOnlyNewFundedContactsCountTowardsContracts()
    {
        var world = February.Value;
        var model = new TechnologyModel(Scenario);
        var a = Array.FindIndex(world.Countries.ToArray(), c => c.Id == "CZE");
        var b = Array.FindIndex(world.Countries.ToArray(), c => c.Id == "DEU");
        var pair = new TradeContact(Math.Min(a, b), Math.Max(a, b));
        var empty = world.Technology! with { TradeContacts = null, ContactMonths = null };
        var january = TechnologyModel.Calendar(empty, [pair]);
        var old = empty with { TradeContacts = january.Pairs, ContactMonths = january.Months };
        var restored = JsonSerializer.Deserialize<TechnologyState>(JsonSerializer.Serialize(old))!;
        var current = new HashSet<TradeContact>();
        var next = TechnologyModel.Calendar(restored, current);
        Assert.Equal(1, Assert.Single(next.Months));
        Assert.Empty(current);
        current.Add(pair);
        Assert.Equal(2, Assert.Single(TechnologyModel.Calendar(restored, current).Months));
        var december = model.Close(world with { Technology = old }, [.. world.Regions], new(2000, 12, 1), [], null, null, current);
        Assert.Null(december.TradeContacts);
        Assert.Null(december.ContactMonths);
        Assert.Equal(0, december.Countries[a].FundedResearch);
        Assert.True(december.Countries[a].Research!.LatestFunding > 0);
        var settled = world with { Technology = december, Regions = [], FoodMarket = null };
        var key = new DiplomaticFlows.Route("CZE", "DEU", DiplomaticFlows.Technology);
        double Received(WorldState snapshot) => DiplomaticFlows.Read(snapshot, [], new Dictionary<string, int>(), null, current).Delivered(key);
        Assert.Equal(1, Received(settled));
        var frozen = december.Countries[b];
        var failed = frozen with { FundedResearch = 100, Research = frozen.Research! with { LatestFunding = 0 } };
        Assert.Equal(0, Received(settled with { Technology = december with { Countries = december.Countries.SetItem(b, failed) } }));
        current.Clear();
        Assert.Equal(0, Received(settled));
    }

    [Fact]
    public void PartnerTransferRequiresAnOpenRelationshipAndCannotPropagateTwoHops()
    {
        var world = February.Value;
        var model = new TechnologyModel(Scenario);
        int At(string id) => Array.FindIndex(world.Countries.ToArray(), c => c.Id == id);
        var a = At("DEU");
        var b = At("CZE");
        var c = At("AUT");
        var known = new SectorTechnology(1, 1);
        var previous = world.Technology! with
        {
            TradeContacts = null,
            ContactMonths = null,
            Countries = [.. world.Technology.Countries.Select(t => t with
            {
                Knowledge = t.CountryId == "DEU" ? new(2, 1) : t.CountryId == "AUT" ? new(1, 2) : known,
                FinancedResults = known
            })]
        };
        static TradeContact Pair(int x, int y) => new(Math.Min(x, y), Math.Max(x, y));
        var input = world with { Technology = previous };
        var contacts = new HashSet<TradeContact> { Pair(a, b), Pair(b, c) };
        TechnologyState Result(SecurityState security) => model.Close(input with { Security = security }, [.. world.Regions],
            new(2000, 12, 1), [], null, null, contacts);
        var open = input.Security! with { OpinionCrises = [], Disputes = [], Sanctions = [] };
        var linked = Result(open);
        var review = linked.Countries[b].Research!.Review!;
        Assert.Equal("DEU", review.Industry.Partner);
        Assert.Equal("AUT", review.Services.Partner);
        Assert.Equal(1, review.Services.ContactMonths);
        Assert.Equal(1, linked.Countries[c].Knowledge.Industry);
        Assert.Equal(1, linked.Countries[a].Knowledge.Services);
        var interrupted = Result(open with { OpinionCrises = [new("DEU", "CZE", input.Date, "test")] });
        var country = interrupted.Countries[b];
        Assert.Equal(1, country.Knowledge.Industry);
        Assert.True(country.Knowledge.Services > 1);
        Assert.Equal(1, country.Research!.Review!.Restricted);
        Assert.Null(country.Research.Review.Industry.Partner);
        Assert.Equal(linked.Countries[b].Knowledge, Result(open).Countries[b].Knowledge);
    }

    [Fact]
    public void SustainedContactAndActivePartnershipsCarryMoreKnowledgeThanAnIsolatedDelivery()
    {
        var world = February.Value;
        var buyer = world.Countries.Single(c => c.Id == "CZE");
        var seller = world.Countries.Single(c => c.Id == "DEU");
        static double Transfer(CountryState a, CountryState b, int months) =>
            TechnologyModel.TransferRate(a, b, months, 30, .3);
        var full = Transfer(buyer, seller, 12);
        Assert.Equal(0, Transfer(buyer, seller, 0));
        Assert.InRange(Transfer(buyer, seller, 1), .00001, .5 * full);
        var barriers = new AccessState(1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 1, 0, 1);
        Assert.True(Transfer(buyer with { Access = barriers }, seller, 12) < full);
        var proposal = new Negotiation("Bilateral", DiplomaticFlows.Technology, seller.Id, "In force", 1, 1,
            world.Date, world.Date, "test", "exchange")
        {
            Terms = new(1, null, 12, "Standard terms", buyer.Id, false, Received: 1, LastDelivery: 1)
        };
        var office = buyer.Society!.Office ?? new ForeignOffice([], "Civil", "Civil", null, 50, 0, 0, 0);
        var active = buyer with { Society = buyer.Society with { Office = office with { Agenda = [proposal] } } };
        Assert.True(Transfer(active, seller, 12) > full);
        var delayed = proposal with { Terms = proposal.Terms with { Delay = 2, LastDelivery = 0 } };
        var lapsed = buyer with { Society = buyer.Society with { Office = office with { Agenda = [delayed] } } };
        Assert.Equal(full, Transfer(lapsed, seller, 12));
    }

}
