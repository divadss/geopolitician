using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void InstitutionalBalanceSeparatesPowersAndPublicTrustAcrossTheWorld()
    {
        foreach (var c in February.Value.Countries)
        {
            var g = c.Institutions!.Government!;
            var balance = Assert.IsType<InstitutionalAuthority>(g.Influence);
            Assert.Equal(100, balance.Legal.Total, 8);
            Assert.Equal(100, balance.Actual.Total, 8);
            Assert.InRange(balance.Trust.Head, 0, 100);
            Assert.InRange(balance.Trust.Courts, 0, 100);
            Assert.InRange(balance.SecurityShare, 0, 1);
            Assert.InRange(balance.Distortion, 0, 1);
            Assert.InRange(balance.Capacity, 0, 1);
            Assert.Equal(balance, JsonSerializer.Deserialize<InstitutionalAuthority>(JsonSerializer.Serialize(balance)));
        }
        var france = RegimeCountry("FRA").Institutions!.Government!.Influence!;
        Assert.Equal(ExecutiveRelationship.Cohabitation, france.Relationship);
        Assert.Equal("FR14", france.HeadParty);
        Assert.Equal("FR1", france.CabinetParty);
        Assert.InRange(france.SecurityShare, .35, .9);
        var britain = RegimeCountry("GBR").Institutions!.Government!.Influence!;
        var absolutism = RegimeCountry("SAU").Institutions!.Government!.Influence!;
        Assert.True(britain.Legal.Cabinet > britain.Legal.Head);
        Assert.True(absolutism.Legal.Head > absolutism.Legal.Cabinet);
        Assert.True(absolutism.Actual.Head > britain.Actual.Head);
        Assert.Equal(ExecutiveRelationship.Collective, RegimeCountry("CHE").Institutions!.Government!.Influence!.Relationship);
    }

    [Fact]
    public void InstitutionalCohabitationEndsAndCeremonialPresidentCannotDirectForeignPolicy()
    {
        var c = RegimeCountry("FRA");
        var g = c.Institutions!.Government!;
        var life = c.Politics!;
        var premier = life.Parties.Single(p => p.Id == g.Influence!.CabinetParty);
        var head = life.Parties.Single(p => p.Id == g.Influence!.HeadParty);
        var parties = life.Parties.Replace(head, head with
        {
            Program = head.Program with { Defence = 100, Migration = 0, Openness = 0, Integration = 0 }
        }).Replace(premier, premier with
        {
            Program = premier.Program with { Defence = 5, Migration = 90, Openness = 90, Integration = 90 }
        });
        var opposed = c with { Politics = life with { Parties = parties } };
        var agenda = CloseCabinet(opposed).Politics!.Direction!;
        Assert.Equal(premier.Id, agenda.Party);
        Assert.Equal(5, agenda.Platform.Defence);
        Assert.True(agenda.ForeignPolicy.Defence > 35);
        Assert.True(agenda.ForeignPolicy.Integration < 75);
        Assert.Equal(agenda.Platform.Taxes, agenda.ForeignPolicy.Taxes);
        var copy = InstitutionalReview.Evaluate(opposed with { Id = "clone" }, c.Institutions, g, new());
        Assert.Equal(ExecutiveRelationship.Cohabitation, copy.Relationship);
        var ceremonial = WithOrder(opposed, g with
        {
            Charter = g.Charter! with { Executive = ExecutiveModel.Parliamentary, HeadPower = 5 }
        });
        var changed = CloseCabinet(ceremonial).Politics!.Direction!;
        Assert.Null(changed.External);
        Assert.Equal(changed.Platform, changed.ForeignPolicy);
        var joint = opposed with { Assembly = c.Assembly! with { Cabinet = [premier.Id, head.Id] } };
        var unified = ReviewOrder(joint, new()).Institutions!.Government!;
        Assert.Equal(ExecutiveRelationship.Coalition, unified.Influence!.Relationship);
        Assert.Contains(unified.History, x => x.Reason == "Cohabitation ended");
    }

    [Fact]
    public void InstitutionalInfluenceReactsToCoupCivilControlAndLossOfArmedForces()
    {
        var c = RegimeCountry("USA");
        var i = c.Institutions!;
        var g = i.Government!;
        var army = g with { Authority = RegimeState.Junta, OfficerAmbition = 90 };
        var ordinary = InstitutionalReview.Evaluate(c, i, g, new());
        var takeover = InstitutionalReview.Evaluate(c, i, army, new());
        Assert.Equal(ordinary.Legal, takeover.Legal);
        Assert.True(takeover.Actual.Military > 40);
        Assert.Equal(0, takeover.Actual.Parliament);
        Assert.Equal(0, InstitutionalReview.Evaluate(c, i, g, new(Army: false)).Actual.Military);
        var unaccountable = i with
        {
            Practice = i.Practice with
            {
                Axes = i.Practice.Axes with
                {
                    ExecutiveChecks = 4,
                    CivilianControl = 15,
                    Competition = 7
                }
            }
        };
        var captured = InstitutionalReview.Evaluate(c, unaccountable, g, new());
        Assert.Equal(ordinary.Legal, captured.Legal);
        Assert.True(captured.Distortion > ordinary.Distortion);
        Assert.True(captured.Actual.Courts < ordinary.Actual.Courts);
        Assert.True(captured.Actual.Military > ordinary.Actual.Military);
    }
}
