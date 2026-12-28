using System.Text.Json;
using WorldSim.Core;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("CAN", "FRA", "ITA")]
    [InlineData("NPL", "CHN", "USA")]
    public void ForeignOfficeHonoursOnlyInvokedGuaranteesAndNeverCountsTheSameVoteTwice(string host, string guarantor, string opponent)
    {
        var date = February.Value.Date.AddMonths(1);
        CountryState[] governments = [Delegation(host), Delegation(guarantor), Delegation(opponent)];
        var attack = new DisputeState("w", "conflict", host, opponent, "", "", 0, 0,
            date.AddDays(-20), null, null, "", [], Initiator: opponent);
        var pledge = new PeaceAssurance(guarantor, host, opponent, date.AddMonths(-2), date.AddYears(1), .8);
        var no = new CoalitionRefusal(guarantor, host, 1, date.AddDays(-1), "Insufficient support");
        var refusal = attack with { Refusals = [no] };
        ForeignOffice Resolve(DisputeState war, PeaceAssurance? guarantee = null)
        {
            var (round, _) = Meet(date, new(), governments, new SecurityState([], [war])
            { WarRelations = new([], [guarantee ?? pledge], []) });
            return round.For(guarantor).Close(date);
        }
        Assert.Equal(0, Resolve(attack).Reneged);
        Assert.Equal(0, Resolve(refusal with { Initiator = host }).Reneged);
        Assert.Equal(0, Resolve(refusal, pledge with { Until = date.AddDays(-2) }).Reneged);
        Assert.Equal(0, Resolve(refusal, pledge with { From = date }).Reneged);
        Assert.Equal(0, Resolve(refusal, pledge with { Against = "other" }).Reneged);
        var broken = Resolve(refusal);
        Assert.Equal(1, broken.Reneged);
        Assert.True(broken.Reliability < 50);
        var restricted = Resolve(refusal with { Refusals = [no with { Reason = "Deployment authorization denied" }] });
        Assert.Equal(0, restricted.Reneged);
        Assert.True(restricted.Reliability > broken.Reliability);
        var vote = new ForeignResponse(guarantor, host, CollectiveDefense.Declined, "Treaty", date, 0);
        Assert.Equal(1, Resolve(refusal with { Councils = [new("Treaty", date, host, true, [vote])] }).Reneged);
        var honoured = Resolve(attack with { Partners = [new(guarantor, host, host, date, "Diplomatic agreement", false)] });
        Assert.Equal(1, honoured.Honoured);
        Assert.True(honoured.Reliability > 50);
    }

    [Fact]
    public void ForeignOfficeDistinguishesLegalLimitsFromAbandonmentAndJointPeace()
    {
        var date = February.Value.Date.AddMonths(1);
        var signatory = new WarPartner("FRA", "CAN", "CAN", date.AddMonths(-4), "Agreement", false,
            date.AddDays(-1), "Separate armistice", JointPeace: true);
        var war = new DisputeState("w", "conflict", "CAN", "USA", "", "", 0, 0, date.AddMonths(-5), null, null,
            "", [], Initiator: "USA");
        ForeignOffice Resolve(WarPartner partner, DateOnly? peace = null)
        {
            var (round, _) = Meet(date, new(), [Delegation("FRA"), Delegation("CAN")],
                new([], [war with { Partners = [partner], PeaceOn = peace }]));
            return round.For("FRA").Close(date);
        }
        var separate = Resolve(signatory);
        var unable = Resolve(signatory with { ConstrainedExit = true });
        Assert.Equal(1, separate.Reneged);
        Assert.Equal(0, unable.Reneged);
        Assert.True(unable.Reliability > separate.Reliability);
        Assert.Equal(0, Resolve(signatory with { JointPeace = false }).Reneged);
        Assert.Equal(50, Resolve(signatory, signatory.LeftOn).Reliability);
        Assert.Equal(50, Resolve(signatory with { LeftOn = date.AddMonths(-1) }).Reliability);
    }

    [Fact]
    public void ForeignOfficePublicAssurancesIgnorePrivateExperiencesAndFutureGuarantees()
    {
        var date = February.Value.Date;
        var pledge = new PeaceAssurance("FRA", "CAN", "USA", date, date.AddYears(5), .7);
        var host = Delegation("CAN");
        var privateNote = new DiplomaticExperience("Repudiation", "Secret", date, -30, 48, Confidential: true);
        var tie = DiplomaticHistory.Settle("CAN", [], date, null, [], [new("FRA", privateNote)]);
        host = host with { Society = host.Society! with { Relations = tie } };
        var guar = Delegation("FRA");
        var world = February.Value with
        {
            Countries = [host, guar, Delegation("USA")],
            Security = new SecurityState([], [])
            {
                WarRelations = new([], [pledge, pledge with { From = date.AddDays(1) },
                    pledge with { From = date.AddYears(-1), Until = date.AddDays(-1) }], [])
            }
        };
        JsonElement[] Guarantees(string id) => JsonSerializer.SerializeToElement(DiplomaticViews.Office(world, id),
            JsonSerializerOptions.Web).GetProperty("guarantees").EnumerateArray().ToArray();
        Assert.Empty(Guarantees("USA"));
        foreach (var party in new[] { "FRA", "CAN" })
        {
            var visible = Assert.Single(Guarantees(party));
            Assert.Equal(.7, visible.GetProperty("publicCredibility").GetDouble(), 7);
        }
        Assert.True(DiplomaticHistory.Guarantee(.7, host, guar) < .7);
    }
}
