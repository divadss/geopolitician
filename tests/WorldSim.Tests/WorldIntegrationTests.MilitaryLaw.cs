using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void MilitaryLawCoversEveryOpeningCharterAndSurvivesSerialization()
    {
        using var data = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "data",
            "catalogs", "constitutions-2000.json")));
        var profiles = data.RootElement.EnumerateObject().ToDictionary(p => p.Name,
            p => p.Value.GetProperty("commandLaw").Deserialize<MilitaryLaw>(JsonSerializerOptions.Web));
        Assert.Equal(200, profiles.Count);
        Assert.Equal(198, Scenario.Countries.Length);
        foreach (var country in Scenario.Countries)
        {
            var law = Assert.IsType<MilitaryLaw>(country.Charter?.CommandLaw);
            law.Validate(country.Id);
            Assert.Equal(profiles[country.Id], law);
            if (law.Declaration.RequiresUpper || law.Mobilization.RequiresUpper)
                Assert.True(country.Charter!.MilitaryUpperSeats > 0, country.Id);
            Assert.Equal(law, JsonSerializer.Deserialize<MilitaryLaw>(JsonSerializer.Serialize(law)));
            var live = RegimeCountry(country.Id);
            if (live.Institutions?.Government is not { Military: false, Suspended: false, Charter: { } charter }) continue;
            Assert.Equal(charter.CommandLaw, CommandLaw.Profile(live));
            foreach (var mission in new[] { DeploymentMission.Declaration, DeploymentMission.Mobilization,
                DeploymentMission.WarEmergency, DeploymentMission.Defence })
            {
                var decision = DeploymentAuthorization.Decide(live, null, February.Value.Date, mission);
                Assert.NotNull(decision);
                Assert.InRange(decision.Votes, 0, decision.Seats);
                Assert.InRange(decision.UpperVotes, 0, decision.UpperSeats);
                if (mission == DeploymentMission.Defence) Assert.True(decision.Permitted);
                if (mission == DeploymentMission.Declaration && CommandLaw.DefensiveOnly(live))
                    Assert.False(decision.Permitted);
            }
        }
    }

    [Theory]
    [InlineData("USA", MilitaryVote.Both, MilitaryVote.Executive, CommandOffice.President)]
    [InlineData("GBR", MilitaryVote.Cabinet, MilitaryVote.Cabinet, CommandOffice.Monarch)]
    [InlineData("CHN", MilitaryVote.Assembly, MilitaryVote.Assembly, CommandOffice.Commission)]
    [InlineData("RUS", MilitaryVote.Both, MilitaryVote.Executive, CommandOffice.President)]
    [InlineData("IRN", MilitaryVote.Executive, MilitaryVote.Executive, CommandOffice.SupremeLeader)]
    [InlineData("JPN", MilitaryVote.Unavailable, MilitaryVote.Assembly, CommandOffice.Premier)]
    [InlineData("PLW", MilitaryVote.Unavailable, MilitaryVote.Unavailable, CommandOffice.External)]
    [InlineData("PHL", MilitaryVote.Both, MilitaryVote.Both, CommandOffice.President)]
    public void MilitaryLawUsesTheCharterAcrossIdentifiers(string id, MilitaryVote declaration,
        MilitaryVote callup, CommandOffice commander)
    {
        var c = RegimeCountry(id) with { Id = "XYZ" };
        var law = Assert.IsType<MilitaryLaw>(CommandLaw.Profile(c));
        Assert.Equal(declaration, law.Declaration.Vote);
        Assert.Equal(callup, law.Mobilization.Vote);
        Assert.Equal(commander, law.Commander);
        var g = c.Institutions!.Government!;
        var revised = WithOrder(c, g with { Charter = g.Charter! with { CommandLaw = null, Articles = null } });
        Assert.Null(CommandLaw.Profile(revised));
        Assert.False(CommandLaw.DefensiveOnly(revised));
    }

    [Theory]
    [InlineData("UKR", 2)]
    [InlineData("BLR", 3)]
    [InlineData("ROU", 5)]
    [InlineData("CHE", 21)]
    public void MilitaryLawUrgentCallUpLapsesUnlessRatified(string id, int days)
    {
        var c = RegimeCountry(id) with { GovernmentSupport = 100 };
        var date = February.Value.Date;
        var normal = DeploymentAuthorization.Decide(c, null, date, DeploymentMission.Mobilization)!;
        Assert.NotEqual(ConsentStatus.Provisional, normal.Status);
        var provisional = DeploymentAuthorization.Decide(c, null, date, DeploymentMission.Mobilization, crisis: true)!;
        Assert.Equal(ConsentStatus.Provisional, provisional.Status);
        Assert.Equal(date.AddDays(days), provisional.ReviewOn);
        var force = February.Value.Security!.Defense.First(f => f.CountryId == id);
        force = force with { Council = CommandLaw.Inspect(c, force, date) with { Callup = provisional } };
        Assert.Equal(id == "CHE" ? 4000 : (int?)null, CommandLaw.CallupCeiling(c, force, date));
        Assert.Equal(0, CommandLaw.CallupCeiling(c, force, date.AddDays(days)));
        Assert.True(DeploymentAuthorization.Due(c, provisional, date.AddDays(days)));
        var ratified = DeploymentAuthorization.Decide(c, null, date.AddDays(days),
            DeploymentMission.Mobilization, provisional, crisis: true)!;
        Assert.NotEqual(ConsentStatus.Provisional, ratified.Status);
        Assert.True(ratified.Permitted);
    }

    [Fact]
    public void MilitaryLawDistinguishesADeclarationFromAForeignOperation()
    {
        var c = RegimeCountry("USA") with { GovernmentSupport = 100 };
        var date = February.Value.Date;
        var declaration = DeploymentAuthorization.Decide(c, null, date, DeploymentMission.Declaration)!;
        Assert.Equal(ConsentBasis.Joint, declaration.Basis);
        Assert.True(declaration.UpperSeats > 0 && declaration.Seats > 0);
        var operation = DeploymentAuthorization.Decide(c, null, date, DeploymentMission.Expedition)!;
        Assert.Equal(ConsentStatus.Provisional, operation.Status);
        Assert.Equal(date.AddDays(60), operation.ReviewOn);
        Assert.Equal("DefenceMinister", CommandLaw.Commander(RegimeCountry("DEU")));
        Assert.Equal("Premier", CommandLaw.Commander(RegimeCountry("DEU"), true));
        Assert.Equal(67, CommandLaw.Profile(RegimeCountry("PHL"))!.Declaration.Required(100));
        Assert.Equal(51, CommandLaw.Profile(c)!.Declaration.Required(100));
    }

    [Fact]
    public void MilitaryLawWarDeclarationDoesNotInheritThePublicEmergencyDeadline()
    {
        var c = RegimeCountry("ZMB");
        var decision = DeploymentAuthorization.Decide(c, null, February.Value.Date,
            DeploymentMission.WarEmergency, crisis: true)!;
        Assert.Equal(ConsentBasis.Committee, decision.Basis);
        Assert.NotEqual(ConsentStatus.Provisional, decision.Status);
    }

    [Fact]
    public void MilitaryLawEmergencyRequiresRatificationWithinAWeek()
    {
        var c = RegimeCountry("ZAF");
        var date = February.Value.Date;
        var provisional = DeploymentAuthorization.Decide(c, null, date, DeploymentMission.WarEmergency, crisis: true)!;
        Assert.Equal(ConsentStatus.Provisional, provisional.Status);
        Assert.Equal(date.AddDays(7), provisional.ReviewOn);
        var denied = DeploymentAuthorization.Decide(c with { Assembly = null }, null, date.AddDays(7),
            DeploymentMission.WarEmergency, provisional, crisis: true)!;
        Assert.False(denied.Permitted);
        Assert.True(DeploymentAuthorization.Decide(c, null, date, DeploymentMission.Defence)!.Permitted);
    }

    [Fact]
    public void MilitaryLawLimitsThePresidencyToItsConstitutionalActs()
    {
        Assert.False(CommandLaw.PresidentialPower(RegimeCountry("DEU"), "mobilization"));
        Assert.True(CommandLaw.PresidentialPower(RegimeCountry("CZE"), "mobilization"));
        Assert.False(CommandLaw.PresidentialPower(RegimeCountry("CZE"), "war"));
        var law = CommandLaw.Profile(RegimeCountry("DEU"))!.Declaration;
        Assert.Equal(67, law.Required(100));
        Assert.Equal(51, law.Required(100, upper: true));
    }

    [Fact]
    public void MilitaryLawCeilingAppliesToAllServingReservistsAcrossMonths()
    {
        var date = February.Value.Date;
        var force = new DefenseState("state", 1000, 500, 500, 70, StandingPayroll: 10) { Orders = new(1, 50) };
        var policy = new DefenseDefinition("state", 1000, 500, .04, 70, Mobilization: new(400, 200, .5));
        DefenseState Settle(DefenseState state, int month, int ceiling) =>
            MilitaryAccounting.Settle(state, policy, date.AddMonths(month), 500, 10000, true, callupCeiling: ceiling);
        Assert.Equal(0, Settle(force, 0, 0).LastCallups);
        var interim = Settle(force, 0, 100);
        Assert.Equal(100, interim.LastCallups);
        Assert.Equal(0, Settle(interim, 1, 100).LastCallups);
        Assert.Equal(150, Settle(interim, 1, 250).LastCallups);
    }

    [Fact]
    public void MilitaryLawDefensiveCharterBlocksExpeditionEvenDuringAnIndependenceCrisis()
    {
        var parent = RegimeCountry("CZE") with { GovernmentSupport = 100 };
        var consent = DeploymentAuthorization.Opening(parent, null, February.Value.Date, crisis: true);
        Assert.Equal(DeploymentMission.Declaration, consent!.Mission);
        Assert.False(consent.Permitted);
    }

    [Fact]
    public void MilitaryLawFullWorldKeepsImmediateDefenceAndReviewsMobilization()
    {
        var engine = new WorldEngine(Scenario);
        var world = engine.Declare(February.Value, "RUS", "UKR", null);
        for (var day = 0; day < 5; day++)
        {
            world = engine.Advance(world, true);
            var council = world.Security!.Defense.Single(f => f.CountryId == "UKR").Council!;
            Assert.NotNull(council.Emergency);
            Assert.NotNull(council.Callup);
            if (day == 0) Assert.Equal(ConsentStatus.Provisional, council.Callup.Status);
            if (day >= 2) Assert.NotEqual(ConsentStatus.Provisional, council.Callup.Status);
        }
        Assert.True(engine.CanRestore(world));
    }
}
