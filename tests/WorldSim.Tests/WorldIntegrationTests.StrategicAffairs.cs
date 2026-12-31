using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void MonthlyReviewPublishesClosedAccountsAndBalancedPressureScores()
    {
        var world = February.Value;
        var reviews = world.Countries.Where(c => c.Progress?.Review != null).ToArray();
        Assert.True(reviews.Length > 170);
        foreach (var country in reviews)
        {
            var a = Assert.IsType<StrategicAffairs>(country.Progress!.Review!.Affairs);
            var report = Assert.Single(a.History);
            Assert.Equal(world.Date, report.On);
            Assert.Equal(report.Score, report.Factors.Sum(f => f.Points), 6);
            Assert.InRange(report.Score, 0, 100);
            Assert.NotEqual(a.Goal, a.Complement);
            Assert.InRange(a.Production.Ownership, 0, .6);
            Assert.InRange(a.Production.Disruption, 0, 1);
            Assert.All(a.Production.Contracts, x =>
            {
                Assert.NotEqual(country.Id, x.Supplier);
                Assert.InRange(x.Reliability, 0, 1);
                Assert.True(x.Until > world.Date);
            });
            var owed = world.Countries.SelectMany(c => c.Progress?.Finance.Programs ?? [])
                .Where(p => p.Recipient == country.Id && p.OutstandingUsd > 0).Sum(p => p.OutstandingUsd);
            Assert.Equal(owed, a.Claims.Sum(p => p.Outstanding), 6);
        }
        var first = reviews[0].Progress!.Review!;
        var saved = JsonSerializer.Serialize(first);
        Assert.Equal(saved, JsonSerializer.Serialize(JsonSerializer.Deserialize<NationalReview>(saved)));
        Assert.DoesNotContain("Affairs", JsonSerializer.Serialize(first with { Affairs = null }), StringComparison.Ordinal);
    }

    [Fact]
    public void ReliableIntelligenceNarrowsTheErrorInBothDirections()
    {
        Assert.Equal(.5, StrategicDiplomacy.Estimate(20, 20, 100, 0));
        Assert.Equal(.5, StrategicDiplomacy.Estimate(20, 20, 100, 1));
        Assert.True(StrategicDiplomacy.Estimate(20, 20, 20, 1) < .5);
        Assert.True(StrategicDiplomacy.Estimate(20, 20, 20, 0) > .5);
        Assert.Equal(0, StrategicDiplomacy.Estimate(0, 20, 20, 0));
    }

    [Theory]
    [InlineData(null, 24, 96)]
    [InlineData("IBRD", 36, 144)]
    public void DevelopmentLoansRespectGraceAndLastPayment(string? body, int grace, int months)
    {
        var loan = new DevelopmentProgram("debtor", February.Value.Date, "Industry", 60, 0, 0, 0, 0, grace - 1, 0, body);
        Assert.Equal(0, ProductionRisks.Claim("bank", loan).NextPrincipal);
        var due = ProductionRisks.Claim("bank", loan with { Months = grace });
        Assert.Equal(months, due.RemainingMonths);
        Assert.Equal(60d / months, due.NextPrincipal);
        Assert.Equal(60, ProductionRisks.Claim("bank", loan with { Months = months + grace - 1 }).NextPrincipal);
    }

    [Fact]
    public void LocalMovementsAccumulateSupportAndCanDissolveInTwoDifferentCountries()
    {
        foreach (var c in February.Value.Countries.Where(c => c.Progress?.Review != null).Take(2))
        {
            var r = February.Value.Regions.First(x => x.District != null);
            var local = r.District! with { Movement = null };
            var hardship = r with { Satisfaction = 10, Employment = .6 };
            for (var month = 0; month < 36; month++)
                local = local with { Movement = StrategicReview.Organize(c, hardship, local, 80, -.6, .6) };
            Assert.True(local.Movement is { Demand: "Autonomy", Organization: > .5, ControlLoss: > .1 });
            var recovery = r with { Satisfaction = 100, Employment = 1 };
            for (var month = 0; month < 120; month++)
                local = local with { Movement = StrategicReview.Organize(c, recovery, local, 20, .1, 0) };
            Assert.Null(local.Movement);
        }
    }

    [Fact]
    public void NewTradeMembersNeedAnActualDecisionInTheAutonomousWorld()
    {
        var opening = AutonomousWorld.Open(Scenario);
        var body = Scenario.Security!.VotingBodies!.Value.Single(b => b.Id == "WTO");
        var later = body.Seats.First(s => s.From > Scenario.Start);
        var world = February.Value with { Date = later.From!.Value.AddMonths(1) };
        Assert.DoesNotContain(later.CountryId, OrganizationPolicy.Roster(opening, world, body.Id));
        Assert.DoesNotContain(later.CountryId, OrganizationPolicy.Roster(Scenario, world, body.Id));
        var admission = new OrganizationMembership("new", body.Id, later.CountryId, world.Date,
            MembershipStatus.Member, world.Date, "Decision", "Negotiations", false);
        var joined = world with { Security = world.Security! with { Memberships = [admission] } };
        Assert.Contains(later.CountryId, OrganizationPolicy.Roster(opening, joined, body.Id));
        var left = joined with
        {
            Security = joined.Security! with
            { Memberships = [admission, admission with { Status = MembershipStatus.Withdrawn }] }
        };
        Assert.DoesNotContain(later.CountryId, OrganizationPolicy.Roster(opening, left, body.Id));
    }

    [Theory]
    [InlineData("CHN")]
    [InlineData("GEO")]
    public void TradeOpeningFollowsActualMembershipAndAvailableCapacity(string id)
    {
        var month = Scenario.Start.AddYears(12);
        var world = February.Value with { Date = month };
        var opening = AutonomousWorld.Open(Scenario);
        Assert.DoesNotContain(id, WorldEngine.NewTradeMembers(opening, world).Keys);
        Assert.DoesNotContain("USA", WorldEngine.NewTradeMembers(opening, world).Keys);
        var historical = WorldEngine.NewTradeMembers(WorldTestData.Reference, world);
        Assert.True(historical[id] < month);
        var admission = new OrganizationMembership("new", "WTO", id, month, MembershipStatus.Member,
            month, "Decision", "Negotiations", false);
        WorldState Status(MembershipStatus status) => world with
        {
            Security = world.Security! with { Memberships = [admission, admission with { Status = status }] }
        };
        var joined = WorldEngine.NewTradeMembers(opening, Status(MembershipStatus.Member))[id];
        Assert.Equal(month, joined);
        Assert.DoesNotContain(id, WorldEngine.NewTradeMembers(opening, Status(MembershipStatus.Withdrawn)).Keys);
        Assert.DoesNotContain(id, WorldEngine.NewTradeMembers(opening, Status(MembershipStatus.Suspended)).Keys);

        var share = new TradeBaseline(.2, .3, 0, 0, null);
        double Gain(int months, double capital = .25, double isolation = 0) =>
            WorldEngine.AccessionGain(joined, month.AddMonths(months), share, capital, isolation);
        Assert.Equal(0, Gain(-1));
        Assert.Equal(0, Gain(0));
        Assert.Equal(.25, Gain(18), 8);
        Assert.Equal(.5, Gain(36), 8);
        Assert.Equal(Gain(36), Gain(90));
        Assert.Equal(0, Gain(36, 0));
        Assert.Equal(0, Gain(36, isolation: 1));
        Assert.Equal(Gain(18), Gain(36, isolation: .5));
    }

    [Fact]
    public void UpstreamFailureTravelsOneLinkAtATimeAndAReplacementNeedsQualification()
    {
        var world = February.Value;
        var states = world.Countries.Where(c => c.Progress?.Review?.Affairs != null).ToDictionary(c => c.Id);
        var buyer = states.Values.First(c => c.EconomyReport!.Suppliers.Any(s => states.ContainsKey(s.Supplier) && s.DeliveredUsd > 0));
        var supplier = buyer.EconomyReport!.Suppliers.First(s => states.ContainsKey(s.Supplier) && s.DeliveredUsd > 0).Supplier;
        var vendor = states[supplier];
        var review = vendor.Progress!.Review!;
        var affairs = review.Affairs!;
        void Shock(double loss)
        {
            var next = affairs with { Production = affairs.Production with { Disruption = loss } };
            states[supplier] = vendor with { Progress = vendor.Progress with { Review = review with { Affairs = next } } };
        }
        var date = world.Date.AddMonths(1);
        Shock(0);
        var normal = ProductionRisks.Close(buyer, states, date, []);
        Shock(1);
        var affected = ProductionRisks.Close(buyer, states, date, []);
        Assert.True(affected.Disruption > normal.Disruption);
        Assert.Equal(normal.Contracts.ToArray(), affected.Contracts.ToArray());
        Assert.All(normal.Contracts, x => Assert.True(x.Until > date));
    }

    [Fact]
    public void NegotiationsRespectTheDeadlineAndAllowDeescalation()
    {
        var world = February.Value;
        var security = world.Security!;
        var forces = security.Defense.ToDictionary(f => f.CountryId);
        var eligible = world.Countries.Where(c => c.Progress?.Review?.Affairs != null).ToDictionary(c => c.Id);
        var dispute = security.Disputes.First(d => d.DomesticOpposition == null && d.WarSince == null &&
            eligible.ContainsKey(d.SideA) && eligible.ContainsKey(d.SideB));
        var a = eligible[dispute.SideA];
        var b = eligible[dispute.SideB];
        var requested = Assert.IsType<DiplomaticDemand>(
            StrategicDiplomacy.Negotiate(dispute, a, b, forces, security, world.Date, 82, .5));
        var pending = dispute with
        {
            Politics = new ConflictPolitics("test", 82, 4, "a", "b", [], []) { Demand = requested }
        };
        Assert.Equal("Pending", requested.Status);
        Assert.Null(ConflictCalendar.Initiator(pending, eligible, forces));
        Assert.Equal(requested, StrategicDiplomacy.Negotiate(pending, a, b, forces, security, world.Date.AddMonths(1), 80, .1));
        Assert.Equal("Withdrawn", StrategicDiplomacy.Negotiate(pending, a, b, forces, security, world.Date.AddMonths(1), 12, .5)?.Status);
        Assert.NotEqual("Pending", StrategicDiplomacy.Negotiate(pending, a, b, forces, security, requested.Deadline, 80, .5)?.Status);
    }
}
