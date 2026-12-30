using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class FoundingTests
{
    [Fact]
    public void BudgetInstructionsKeepTheSamePriorityInBothFormsAndIgnoreOlderDefaults()
    {
        var engine = new WorldEngine(Scenario);
        var world = Presidential.Value;
        var standing = Office(world).Policy;
        var policy = standing with { Priority = "Research" };
        Assert.Throws<InvalidOperationException>(() =>
            engine.Govern(world, Submit(world, "delegation") with { Policy = standing }));
        var filed = engine.Govern(world, Submit(world, "delegation") with { Policy = policy }).World;
        Assert.Throws<InvalidOperationException>(() =>
            engine.Govern(filed, Submit(filed, "prioritize", "Education")));
        var direct = engine.Govern(world, Submit(world, "prioritize", "Research")).World;
        Assert.Throws<InvalidOperationException>(() =>
            engine.Govern(direct, Submit(direct, "delegation") with { Policy = policy }));
        foreach (var pending in new[] { filed, direct })
        {
            var outcome = Calendar(engine, Calendar(engine, pending), WorldEngine.PersonalReview);
            Assert.Equal(policy, Office(outcome).Policy);
            Assert.Equal(BudgetChapter.Research, outcome.Countries[^1].CabinetPriority);
            Assert.Contains(Office(outcome).Minutes, m => m.Action == "supplies" && m.Reason == "prioritySet");
            Assert.Throws<InvalidOperationException>(() => engine.Govern(outcome, Submit(outcome, "prioritize", "Research")));
        }

        // A change elsewhere in the mandate leaves an unrelated default in place.
        var defence = engine.Govern(world, Submit(world, "delegation") with
        {
            Policy = standing with { Defence = "guard" }
        }).World;
        var delegated = Calendar(engine, Calendar(engine, defence), WorldEngine.PersonalReview - 1);
        Assert.Contains(Office(delegated).Agenda, m => m.Action == "prioritize" && m.Target == "Emergency");
        Assert.Equal("Emergency", Office(Calendar(engine, delegated)).Policy.Priority);
    }

    [Theory]
    [InlineData("AUT", "executive")]
    [InlineData("CZE", "Defence")]
    public void TakingOfficePreservesTheExistingServiceUntilAnExplicitDecision(string id, string role)
    {
        var world = Presidential.Value;
        var engine = new WorldEngine(Scenario);
        var offer = GovernmentMarket.Offers(Scenario, world, Prices.Value, id).Single();
        var job = offer.Offices.Single(o => o.Role == role);
        var order = new SeatOrder(Guid.NewGuid(), Guid.NewGuid(), id, role, offer.Term, offer.Form, job.Party, job.Credits, 1);
        var seat = Guid.NewGuid();
        var seated = engine.Appoint(world, new(order, seat, world.Date));
        var intelligence = new IntelligenceCalendar(Scenario);
        int Quality(WorldState state) => intelligence.Open([state.Countries.Single(c => c.Id == id)], state.Date).Single().Quality;
        Assert.True(Quality(world) > 0);
        Assert.Equal(Quality(world), Quality(seated));
        var player = seated.PlayerStates!.Find(id)!;
        var disabled = player with { Office = player.Office! with { IntelligenceDirected = true } };
        var closed = engine.ReviewSeats(seated with
        {
            PlayerStates = new(seated.PlayerStates.States.Replace(player, disabled))
        });
        Assert.Equal(0, Quality(closed));
        Assert.Equal(Quality(world), Quality(WorldEngine.Retire(closed, id, seat)));
    }

    [Fact]
    public void APartyWeighsTheSourceAsWellAsTheDestinationAndOppositePolicyChoices()
    {
        var (state, country) = TwoHouses("parliament");
        var office = state.Office!;
        state = state with { Office = office with { Party = null, Leader = office.Leader with { Popularity = 50 } } };
        var life = country.Politics!;
        var party = life.Parties.Single() with
        {
            Loyalty = 50,
            Program = life.Parties[0].Program with
            {
                Welfare = 95,
                Defence = 5,
                Liberties = 95,
                Migration = 95,
                Openness = 95,
                Taxes = 90,
                Devolution = 95,
                Market = 5
            }
        };
        country = country with
        {
            Assembly = country.Assembly! with { Cabinet = [] },
            Politics = life with { Parties = [party] }
        };
        bool Pass(string action, string? option = null, int value = 0, string? target = null) =>
            PlayerAuthority.Decide(state, country,
                new(Guid.NewGuid(), 1, action, target, option, value, false, default, default, "filed", "chamber", "cabinet", 0)).Approved;
        Assert.True(Pass("budget", "Defence", 20, "Healthcare"));
        Assert.False(Pass("budget", "Healthcare", 20, "Defence"));
        Assert.True(Pass("levy", "company", 50));
        Assert.False(Pass("levy", "company", 5));
        Assert.True(Pass("press", "censorship", 0));
        Assert.False(Pass("press", "censorship", 100));
        Assert.True(Pass("border", "entry", 5));
        Assert.False(Pass("border", "entry", 90));
        Assert.True(Pass("service", "Volunteer"));
        Assert.False(Pass("service", "Conscription"));
        Assert.True(Pass("reform", "planned", target: "parliament"));
        Assert.False(Pass("reform", "market", target: "parliament"));
        Assert.True(Pass("reform", "regional", target: "parliament"));
        Assert.True(Pass("treaty", "lift"));
        Assert.False(Pass("treaty", "embargo"));
    }

    [Fact]
    public void AnAmendmentCannotInventElectionsOrEraseAnUnrelatedStatute()
    {
        var engine = new WorldEngine(Scenario);
        var initial = Presidential.Value;
        var original = initial.Countries[^1];
        var institutions = original.Institutions!;
        var statute = (institutions.Statutes ?? new()) with { FamilySupport = .02, FreeMandate = true };
        var country = original with { Institutions = institutions with { Statutes = statute } };
        var world = initial with { Countries = initial.Countries.SetItem(initial.Countries.Length - 1, country) };
        var player = world.PlayerStates!.States[0];
        var amendment = PlayerAuthority.Powers(world, player, country).Single(a => a.Id == "reform");
        Assert.DoesNotContain("proportional", amendment.Amendments!.Value);
        Assert.Throws<InvalidOperationException>(() =>
            engine.Govern(world, Submit(world, "reform", "personal", "proportional", confirm: true)));
        var requested = engine.Govern(world, Submit(world, "reform", "personal", "planned", confirm: true)).World;
        var result = Calendar(engine, Calendar(engine, requested, 8), 7);
        var after = result.Countries[^1].Institutions!;
        Assert.Equal(10, after.Laws.Axes.MarketCoordination);
        Assert.Equal(institutions.Practice, after.Practice);
        Assert.Equal(statute, after.Statutes);
        Assert.Equal(institutions.Government!.Charter, after.Government!.Charter);
        Assert.Throws<InvalidOperationException>(() =>
            engine.Govern(result, Submit(result, "reform", "personal", "planned", confirm: true)));
    }

    [Fact]
    public void EmergencyProgrammeCannotBeRefiledWhileItsInstalmentsRun()
    {
        var world = Presidential.Value;
        var date = world.Date.AddMonths(2);
        var active = ChangeOffice(world, Office(world) with { Emergency = "food", EmergencyUntil = date, MonthlyEmergency = 1 });
        var player = active.PlayerStates!.States[0];
        var law = PlayerAuthority.Powers(active, player, active.Countries[^1]).Single(p => p.Id == "emergency");
        Assert.Null(law.Obstacle);
        var engine = new WorldEngine(Scenario);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(active,
            Submit(active, "emergency", option: "food", value: 3)));
        var submitted = engine.Govern(active, Submit(active, "emergency", option: "power", value: 3)).World;
        Assert.Contains(Office(submitted).Agenda, m => m.Action == "emergency" && m.Option == "power");
        var expired = PlayerAuthority.Powers(active with { Date = date }, player, active.Countries[^1]);
        Assert.Null(expired.Single(p => p.Id == "emergency").Obstacle);
    }
}
