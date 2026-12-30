using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void ArticlesChargeOnlyAdditionalPersonalPowerAndBindTheReviewedText()
    {
        var market = Market(Start.Value);
        var original = market.Quote(Prague, 1);
        Assert.Equal(1000, original.Credits);
        Assert.Equal(0, original.ArticlePrice);
        var checks = original.Draft with
        {
            Charter = original.Draft.Charter! with { Assent = "return", Chambers = 2, Ballots = "binding", Terms = 1 }
        };
        var strongerChecks = market.Quote(checks, 1);
        Assert.Equal(original.Credits, strongerChecks.Credits);
        Assert.NotEqual(original.Settlement, strongerChecks.Settlement);
        Assert.Throws<InvalidOperationException>(() => market.Reserve(new(Guid.NewGuid(), Guid.NewGuid(), checks,
            original.Credits, 1, original.Effective, original.Settlement), "PS-X"));
        Assert.Throws<InvalidOperationException>(() => market.Quote(checks with
        {
            Charter = checks.Charter with { Assent = "qualified" }
        }, 1));

        var president = market.Quote(Prague with { Form = "president" }, 1);
        var expanded = market.Quote(president.Draft with
        {
            Charter = president.Draft.Charter! with { Years = 6, Assent = "qualified", Terms = 0 }
        }, 1);
        Assert.Equal(150, expanded.ArticlePrice);
        Assert.Equal(president.CharterPrice + 150, expanded.CharterPrice);
        Assert.Equal(president.Credits + 150, expanded.Credits);
        Assert.Equal(expanded.BasePrice + expanded.RoutePrice + expanded.CharterPrice, expanded.Credits);
        Assert.Equal(AssentRule.TwoThirds, market.Ratify(expanded, "PS-X").SignedRules!.Procedure.Assent);
        var royal = market.Quote(Prague with { Form = "dualCrown", Route = "royalCharter" }, 1);
        var longerAssembly = market.Quote(royal.Draft with { Charter = royal.Draft.Charter! with { Years = 6 } }, 1);
        Assert.Equal(royal.Credits, longerAssembly.Credits);
        Assert.Equal(0, market.Quote(Prague with { Form = "directory" }, 1).ArticlePrice);
    }

    private static WorldState AwaitingAssent(WorldEngine engine, string assent, int senators = 30)
    {
        var (world, president) = Found(engine, Prague with
        {
            Form = "president",
            Charter = new(Chambers: 2, Succession: "", Assent: assent, Terms: 2)
        });
        var (member, chambers) = TwoHouses("president");
        var party = member.Office!.Party!;
        var country = world.Countries[^1] with
        {
            Assembly = chambers.Assembly,
            Politics = chambers.Politics! with
            {
                Senate = new Dictionary<string, int> { [party] = senators, ["vacant"] = 30 - senators },
                Term = world.Countries[^1].GovernmentTerm
            }
        };
        var office = president.Office!;
        world = ChangeOffice(world with { Countries = world.Countries.SetItem(world.Countries.Length - 1, country) },
            office with { Party = party, Leader = office.Leader with { Popularity = 100 } });
        var rule = PlayerAuthority.Powers(world, world.PlayerStates!.States[0], country).First(p => p.Id == "tax");
        Assert.True(rule.MayReturn);
        Assert.Equal(assent == "qualified" ? 20 : 16, rule.Reconsider!.UpperRequired);
        Assert.Equal(WorldEngine.PersonalReview, rule.EnactmentDays);
        world = Vote(engine, world, Submit(world, "tax", value: 30));
        var bill = Assert.Single(Office(world).Agenda, m => m.Action == "tax");
        Assert.Equal("assent", bill.Stage);
        var first = Office(world).Minutes.Last(m => m.MotionId == bill.Id);
        Assert.Equal(16, first.Chambers!.UpperRequired);
        Assert.True(first.Chambers.UpperVotes >= first.Chambers.UpperRequired);
        Assert.Equal(first.Votes, first.Chambers.LowerVotes);
        Assert.Equal(world.Date.AddDays(WorldEngine.PersonalReview), bill.Review);
        return world;
    }

    private static PlayerOrder Signature(WorldState world, string option) => Submit(world, "assent",
        Office(world).Agenda.Single(m => m.Action == "tax").Id.ToString("D"), option, confirm: true);

    [Fact]
    public void FiscalAssentExpiresAutomaticallyOrTakesEffectAfterOneSignature()
    {
        var engine = new WorldEngine(Scenario);
        var vote = AwaitingAssent(engine, "return");
        var order = Signature(vote, "sign");
        Assert.Throws<InvalidOperationException>(() => engine.Govern(vote, order with { Confirm = false }));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(Dismiss(vote), order));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(vote, order with { Target = Guid.NewGuid().ToString("D") }));
        var (signed, receipt) = engine.Govern(vote, order);
        Assert.Equal(vote.Date.AddDays(1), receipt.Review);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(signed, order));
        Assert.Equal(.30, Calendar(engine, signed).Countries[^1].IncomeTaxRate);
        Assert.Equal(vote.Countries[^1].IncomeTaxRate, Calendar(engine, vote, WorldEngine.PersonalReview - 1).Countries[^1].IncomeTaxRate);
        var automatic = Calendar(engine, vote, WorldEngine.PersonalReview);
        Assert.Equal(.30, automatic.Countries[^1].IncomeTaxRate);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(automatic, order));
    }

    [Theory]
    [InlineData("qualified", 19, false)]
    [InlineData("qualified", 30, true)]
    [InlineData("return", 19, true)]
    public void FiscalVetoNeedsTheSelectedMajorityInEachHouseExactlyOnce(string assent, int senators, bool overrideVeto)
    {
        var engine = new WorldEngine(Scenario);
        var vote = AwaitingAssent(engine, assent, senators);
        var order = Signature(vote, "return");
        var (sentBack, receipt) = engine.Govern(vote, order);
        Assert.Equal("reconsider", receipt.Result);
        Assert.Equal(vote.Date.AddDays(7), receipt.Review);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(sentBack, order));
        var amended = Calendar(engine, sentBack, 7);
        var result = Office(amended).Minutes.Last(m => m.Action == "tax");
        Assert.All(Office(amended).Minutes.Where(m => m.MotionId == result.MotionId),
            m => Assert.Equal(new FiscalTerms(30), m.Bill));
        Assert.Equal(overrideVeto ? "enacted" : "rejected", result.Result);
        Assert.Equal(assent == "qualified" ? 20 : 16, result.Chambers!.UpperRequired);
        Assert.True(result.Chambers.LowerVotes >= result.Chambers.LowerRequired);
        Assert.Equal(overrideVeto, result.Chambers.UpperVotes >= result.Chambers.UpperRequired);
        Assert.Equal(order.Target, result.MotionId.ToString("D"));
        Assert.Equal("reconsider", Office(sentBack).Minutes.Last(m => m.MotionId == result.MotionId).Result);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(amended, order));
        if (!overrideVeto)
        {
            Assert.Equal("upper", result.Reason);
            Assert.Equal(20, result.Required);
        }
        var final = Calendar(engine, amended);
        Assert.Equal(overrideVeto ? .30 : vote.Countries[^1].IncomeTaxRate, final.Countries[^1].IncomeTaxRate);
        Assert.DoesNotContain(Office(final).Agenda, m => m.Action == "tax");
    }
}
