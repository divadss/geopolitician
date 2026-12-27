using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static (PoliticalLife, AssemblyState, string[]) ReturningPartners(int seats, int partner, bool joint)
    {
        var c = RegimeCountry("CZE");
        var prior = c.Politics!;
        var platform = prior.Parties[0].Program with { Liberties = 85 };
        var parties = prior.Parties.Take(3).Select((p, i) => p with
        {
            Admitted = true,
            Cohesion = 70,
            Program = platform,
            Organization = p.Organization! with { Bloc = joint && i < 2 ? "Common candidates" : null }
        }).ToImmutableArray();
        var ids = parties.Select(p => p.Id).ToArray();
        var history = prior.PartiesDetail!;
        var life = prior with
        {
            Parties = parties,
            Senate = null,
            PartiesDetail = history with
            {
                Relations = [new(ids[0], ids[1], 68, 8)],
                Pact = history.Pact with { Disputes = 0, Budget = "In force" }
            }
        };
        var mandates = new Dictionary<string, int>
        {
            [ids[0]] = seats,
            [ids[1]] = partner,
            [ids[2]] = 200 - seats - partner
        };
        return (life, new(life.AsOf, mandates, joint ? null : ids[..2]), ids);
    }

    [Fact]
    public void CabinetPartnersWithAMandateTakePrecedenceOverAnOpposingMinority()
    {
        var (life, chamber, ids) = ReturningPartners(74, 32, true);
        var order = new[] { ids[2], ids[0], ids[1] };
        CabinetOffer Propose(PoliticalLife model, string? lead = null) =>
            PoliticalBallots.Negotiate(model, chamber, order, 101, InvestitureRule.Convention, requiredLeader: lead);
        var coalition = Propose(life);
        Assert.Equal(ids[..2], coalition.Cabinet);
        Assert.Equal(106, coalition.Votes);
        Assert.Null(coalition.Confidence);
        Assert.False(coalition.Tolerated);
        Assert.Null(coalition.Ballot(life.AsOf));
        Assert.Empty(Propose(life, ids[2]).Cabinet);
        Assert.Equal(new[] { ids[1], ids[0] }, Propose(life, ids[1]).Cabinet);
        var lost = life with { Parties = life.Parties.SetItem(1, life.Parties[1] with { Admitted = false }) };
        Assert.DoesNotContain(ids[1], Propose(lost).Cabinet);
    }

    [Fact]
    public void CabinetPartnersAssessLegislativeRiskWithoutManufacturingAnInvestitureVote()
    {
        var (model, narrow, ids) = ReturningPartners(101, 19, false);
        var (_, safe, _) = ReturningPartners(118, 19, false);
        CabinetOffer Nominate(PoliticalLife p, AssemblyState assembly) => PoliticalBallots.Negotiate(p, assembly, ids, 101);
        var retained = Nominate(model, narrow);
        Assert.Equal(ids[..2], retained.Cabinet);
        Assert.Equal(120, retained.Division.Yes);
        Assert.Equal(80, retained.Division.No);
        Assert.Equal(ids[0], Assert.Single(Nominate(model, safe).Cabinet));
        var senate = new Dictionary<string, int> { [ids[0]] = 47, [ids[1]] = 9, [ids[2]] = 44 };
        var divided = model with { Senate = senate, System = model.System with { UpperSeats = 100 } };
        var bicameral = Nominate(divided, safe);
        Assert.Equal(ids[..2], bicameral.Cabinet);
        Assert.Equal(137, bicameral.Division.Yes);
        Assert.Equal(200, bicameral.Division.Total);
        Assert.Equal(ids[0], Assert.Single(Nominate(divided with
        {
            Senate = new Dictionary<string, int> { [ids[0]] = 52, [ids[1]] = 4, [ids[2]] = 44 }
        }, safe).Cabinet));
        Assert.Equal(ids[0], Assert.Single(Nominate(model, narrow with { ConfidenceLostOn = model.AsOf }).Cabinet));
        var history = model.PartiesDetail!;
        Assert.Single(Nominate(model with
        {
            PartiesDetail = history with
            {
                Pact = history.Pact with { Budget = "Provisional" }
            }
        }, narrow).Cabinet);
        Assert.Single(Nominate(model with
        {
            PartiesDetail = history with
            {
                Relations = [new(ids[0], ids[1], 30)]
            }
        }, narrow).Cabinet);
    }

    [Fact]
    public void CabinetPartnersDoNotPreserveABrokenDistrictPact()
    {
        var (life, chamber, ids) = ReturningPartners(125, 22, false);
        var pact = new DistrictPact(ids[0], ids[1], [], .4, .3);
        var roster = life.Parties.ToList();
        var history = life.PartiesDetail!;
        Assert.True(ElectoralAlliances.Active(pact, roster, history));
        ElectoralAlliances.EndorsePair(roster, history, pact);
        Assert.True(ElectoralAlliances.Allied(roster[0], roster[1]));
        Assert.False(ElectoralAlliances.Allied(roster[0], roster[2]));
        var paired = life with { Parties = [.. roster] };
        Assert.Equal(ids[..2], PoliticalBallots.Negotiate(paired, chamber, ids, 101).Cabinet);
        var broken = history with { Relations = [new(ids[0], ids[1], 19)] };
        Assert.False(ElectoralAlliances.Active(pact, roster, broken));
        Assert.Single(PoliticalBallots.Negotiate(paired with { PartiesDetail = broken }, chamber, ids, 101).Cabinet);
        ElectoralAlliances.EndorsePair(roster, broken, pact);
        Assert.False(ElectoralAlliances.Allied(roster[0], roster[1]));
        roster[1] = roster[1] with { Admitted = false };
        Assert.False(ElectoralAlliances.Active(pact, roster, history));
        ElectoralAlliances.EndorsePair(roster, history, null);
        Assert.All(roster, party => Assert.Null(party.Organization!.Bloc));
    }
}
