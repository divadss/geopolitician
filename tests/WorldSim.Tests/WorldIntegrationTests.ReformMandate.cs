using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CZE")]
    [InlineData("LSO")]
    public void ReformMandateNeedsAnElectedOppositionMajorityAndExpiresWithTheWindow(string id)
    {
        var vote = CertifiedChamber(id);
        var house = vote.Assembly!;
        var life = vote.Politics!;
        var parties = life.Parties.Where(p => p.Admitted &&
            ElectionField.ReceivedVotes(house.Ballots!, p.Id)).Take(2).ToArray();
        var outgoing = parties[0].Id;
        var lead = parties[1].Id;
        var on = house.Election.AddMonths(1);
        var order = vote.Institutions!.Government! with { Level = RegimeState.Electoral };
        var intent = new PoliticalOutlook(.85, 0, 0, 0, 0, 0, .8, .8, 0, "Moderate");
        var cabinet = new GovernmentDirection(lead, vote.GovernmentTerm, on, parties[1].Program,
            intent, 0, .72, false, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, null);
        var records = life.PartiesDetail! with
        {
            Cabinets = [
                new(on.AddYears(-3), cabinet.Term - 1, "Single party", [outgoing], null),
                new(on, cabinet.Term, "Single party", [lead], null)]
        };
        var majority = house with
        {
            Cabinet = [lead],
            Pending = null,
            Seats = new Dictionary<string, int> { [lead] = 51, [outgoing] = 49 }
        };
        var politics = life with { Direction = cabinet, PartiesDetail = records };
        var state = vote with { Assembly = majority, Politics = politics };
        double Strength(AssemblyState? seats = null, PoliticalLife? government = null,
            RegimeState? rules = null, DateOnly? date = null) =>
            InstitutionalPressure.ReformMandate(state with
            { Assembly = seats ?? majority, Politics = government ?? politics }, rules ?? order, date ?? on);

        Assert.Equal(.72, Strength(), 10);
        Assert.InRange(Strength(date: on.AddMonths(12)), .01, .71);
        Assert.Equal(0, Strength(date: house.Election.AddMonths(18)));
        Assert.Equal(0, Strength(majority with { Caretaker = true }));
        Assert.Equal(0, Strength(majority with { Cabinet = [lead, outgoing] }));
        Assert.Equal(0, Strength(majority with { Seats = new Dictionary<string, int> { [lead] = 50, [outgoing] = 50 } }));
        Assert.Equal(0, Strength(majority with { Ballots = [] }));
        Assert.Equal(0, Strength(rules: order with { Authority = RegimeState.Junta }));
        Assert.Equal(0, Strength(government: politics with { Direction = cabinet with { Pressure = .1 } }));
        Assert.Equal(0, Strength(government: politics with { Direction = cabinet with { Term = cabinet.Term + 1 } }));
        Assert.Equal(0, Strength(government: politics with
        {
            PartiesDetail = records with { Cabinets = [records.Cabinets[0] with { Parties = [lead] }, records.Cabinets[1]] }
        }));
        var joint = new PowerSharingRules(Alliances: [new("same", [lead, outgoing])]);
        Assert.Equal(0, Strength(rules: order with { Charter = order.Charter! with { Sharing = joint } }));
    }
}
