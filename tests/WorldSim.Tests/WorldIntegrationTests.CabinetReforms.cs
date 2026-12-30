using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("FJI")]
    public void CabinetElectoralAmendmentReachesExistingAssembliesWithoutReplacingThem(string id)
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var offer = GovernmentMarket.Offers(Scenario, world, StatePrices.Prepare(Scenario, engine.Create()), id).Single();
        var job = offer.Offices.Single(j => j.Role == GovernmentMarket.Executive);
        var order = new SeatOrder(Guid.NewGuid(), Guid.NewGuid(), id, job.Role, offer.Term, offer.Form,
            job.Party, job.Credits, 1);
        world = engine.Appoint(world, new(order, Guid.NewGuid(), world.Date));
        var player = world.PlayerStates!.Find(id)!;
        var country = world.Countries.Single(c => c.Id == id);
        var life = country.Politics!;
        Assert.Null(country.Institutions!.Government!.Elections);
        var law = PlayerAuthority.Powers(world, player, country, Scenario).Single(p => p.Id == "reform");
        Assert.Contains("proportional", law.Amendments!.Value);
        // Give the amendment a supermajority without changing the electoral calendar or seats.
        var supporter = life with
        {
            Parties = [.. life.Parties.Select(p => p with
            {
                Loyalty = 100, Cohesion = 100, Program = p.Program with { Liberties = 100 }
            })]
        };
        world = world with { Countries = world.Countries.Replace(country, country with { Politics = supporter }) };
        var requested = Decide(engine, world, id, "reform", "proportional", target: player.Office!.Leader.Form);
        WorldState Review(WorldState w)
        {
            var bill = w.PlayerStates!.Find(id)!.Office!.Agenda.Single(m => m.Action == "reform");
            while (w.Date < bill.Review) w = engine.Advance(w, true);
            return w;
        }
        var voted = Review(requested);
        Assert.Equal(life.System.Method, voted.Countries.Single(c => c.Id == id).Politics!.System.Method);
        var enacted = Review(voted);
        var result = enacted.Countries.Single(c => c.Id == id);
        var mandate = enacted.PlayerStates!.Find(id)!;
        var rule = result.Institutions!.Statutes!.Ballot!;
        Assert.Equal(enacted.Date, rule.EffectiveFrom);
        Assert.Equal("Sainte-Laguë", rule.Method);
        Assert.Equal(2, rule.Threshold);
        Assert.Equal(0, ElectoralAlliances.DistrictCount(result.Politics!.System, 100));
        Assert.Equal(rule.Method, result.Politics.System.Method);
        Assert.Equal(life.System.UpperSeats, result.Politics.System.UpperSeats);
        Assert.Equal(country.NextElection, result.NextElection);
        Assert.Equal(country.Assembly!.Election, result.Assembly!.Election);
        Assert.Equal(country.Assembly.Seats, result.Assembly.Seats);
        Assert.Equal(player.Charter, mandate.Charter);
        Assert.Equal(country.Institutions.Practice, result.Institutions.Practice);
        Assert.DoesNotContain("proportional", PlayerAuthority.Powers(enacted, mandate, result, Scenario)
            .Single(p => p.Id == "reform").Amendments!.Value);
        Assert.Throws<InvalidOperationException>(() =>
            Decide(engine, enacted, id, "reform", "proportional", target: player.Office.Leader.Form));

        var next = enacted;
        while (next.Date.Month == enacted.Date.Month) next = engine.Advance(next, true);
        var settled = next.Countries.Single(c => c.Id == id);
        var legislature = settled.Assembly!;
        var voters = settled.Politics!;
        Assert.Equal(rule.Method, voters.System.Method);
        Assert.Equal(2, voters.System.Threshold);
        // Keep the voters, date and house fixed to isolate the allocation rule.
        var definition = Scenario.Countries.Single(c => c.Id == id);
        var old = PoliticalBallots.Count(definition, legislature, voters with { System = life.System }, settled.NextElection, false);
        var revised = PoliticalBallots.Count(definition, legislature, voters, settled.NextElection, false);
        Assert.Equal(legislature.OrdinarySize(rule), revised.Seats.Values.Sum());
        Assert.Contains(revised.Seats, item => old.Seats.GetValueOrDefault(item.Key) != item.Value);
    }
}
