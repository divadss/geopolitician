using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Server;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class OrganizationTests
{
    private static readonly Lazy<Scenario> Earth = new(() =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", "00-world.json")));
    private static Scenario Scenario => Earth.Value;
    private static int Index(string id) => Scenario.Countries.IndexOf(Scenario.Countries.Single(c => c.Id == id));
    private static JsonElement Profile(WorldState world, string country, string body) =>
        JsonSerializer.SerializeToElement(HistoricalViews.Find(Scenario, world, country))
            .GetProperty("Organizations").EnumerateArray().Single(x => x.GetProperty("Id").GetString() == body);

    [Fact]
    public void MonthlySettlementFundsRealProjectsAndPublishesOnlyClosedAccounts()
    {
        var engine = new WorldEngine(Scenario);
        var opening = engine.Create();
        Assert.Equal(14, Scenario.History!.Organizations.Count(o => OrganizationPolicy.Active(o.Id)));
        Assert.Equal(JsonValueKind.Null, Profile(opening, "SAU", "OPEC").GetProperty("Settlement").ValueKind);
        var rows = opening.Europe!.Countries.ToDictionary();
        rows["FRA"] = rows["FRA"] with { Alignment = 40 };
        var world = opening with { Europe = opening.Europe with { Countries = rows } };
        do world = engine.Advance(world, true); while (world.Date.Day != 1);
        Assert.Equal(0, world.Europe!.Settlement!.Accounts["FRA"].Received);
        Assert.True(world.Europe.Settlement.Accounts["FRA"].Contribution > 0);
        var programs = world.Countries.SelectMany(c => c.Progress!.Finance.Programs).ToArray();
        var loan = programs.First(p => p.Organization == "IBRD" && p.DisbursedUsd > 0);
        Assert.Equal(loan.DisbursedUsd, loan.OutstandingUsd);
        var borrower = Profile(world, loan.Recipient, "IBRD").GetProperty("Settlement");
        Assert.Equal(loan.OutstandingUsd, borrower.GetProperty("Outstanding").GetDouble(), 8);
        Assert.Equal("2000-01-01", borrower.GetProperty("Month").GetString());
        Assert.Contains(programs, p => p.Organization == "GCC" && p.GrantUsd > 0);
        Assert.Equal(0, world.Countries.Sum(c => c.Progress!.Finance.NetBorrowingUsd), 6);
        Assert.True(world.Power!.Countries["SAU"].Quota > 0);
        Assert.Equal(0, world.Power.Countries["USA"].Quota);
        Assert.Equal(world.Power.Countries["SAU"].Fuels[0].Production,
            Profile(world, "SAU", "OPEC").GetProperty("Settlement").GetProperty("Production").GetDouble());
        var json = JsonSerializer.Serialize(world.Organizations);
        Assert.Equal(json, JsonSerializer.Serialize(JsonSerializer.Deserialize<OrganizationPolicy>(json)));
        Assert.Null(opening.Organizations);
    }

    [Fact]
    public void SuspensionTakesAwayTariffsAndCommutingUntilConstitutionalOrderReturns()
    {
        var engine = new WorldEngine(Scenario);
        var opening = engine.Create();
        var brazil = opening.Countries[Index("BRA")];
        var crisis = brazil with { ElectionCycle = new(opening.Date, 4, SuspendedOn: opening.Date.AddDays(12)) };
        var closed = engine.CloseOrganizations(opening, opening with
        {
            Date = opening.Date.AddMonths(1),
            Countries = opening.Countries.Replace(brazil, crisis)
        });
        foreach (var id in new[] { "OAS", "MERCOSUR" })
        {
            Assert.Contains(closed.Organizations!.Suspensions, a => a.Country == "BRA" && a.Body == id && a.Total > 0);
            Assert.Equal("Suspended", Profile(closed, "BRA", id).GetProperty("ParticipationStatus").GetString());
        }
        var customs = new CustomsUnion(Scenario);
        string? Agreement(WorldState world) => customs.Review(world, world.Date.AddMonths(1),
            ImmutableArray.CreateBuilder<WorldEvent>()).Quote(Index("ARG"), Index("BRA")).Agreement;
        Assert.Null(Agreement(closed));
        Assert.False(OrganizationPolicy.LabourAccess(closed, "BRA", "ARG"));
        Assert.True(OrganizationPolicy.LabourAccess(closed, "KWT", "SAU"));
        var restored = engine.CloseOrganizations(closed, opening with { Date = closed.Date.AddMonths(1) });
        Assert.True(OrganizationPolicy.LabourAccess(restored, "BRA", "ARG"));
        Assert.Equal("MERCOSUR", Agreement(restored));
        Assert.Equal("MERCOSUR", Agreement(opening));
    }

    [Fact]
    public void AfricanUnionRequiresAVoteAndOrdinaryMembershipRemainsDated()
    {
        var engine = new WorldEngine(Scenario);
        var opening = engine.Create();
        var date = new DateOnly(2002, 1, 1);
        var promoted = opening.Countries.Select(c => c.Institutions is { } rules ? c with
        {
            Institutions = rules with
            {
                Practice = rules.Practice with
                { Axes = rules.Practice.Axes with { InternationalOpenness = 90 } }
            }
        } : c).ToImmutableArray();
        var reviewed = engine.CloseOrganizations(opening, opening with { Date = date, Countries = promoted });
        Assert.Equal(date, reviewed.Organizations!.AfricanUnion);
        Assert.Equal("African Union", Profile(reviewed, "ZAF", "OAU").GetProperty("Name").GetString());
        Assert.Null(Profile(opening, "ZAF", "OAU").GetProperty("SuccessorSince").GetString());
        Assert.DoesNotContain("CUB", OrganizationPolicy.Roster(Scenario, opening, "OAS"));
        Assert.DoesNotContain("CUB", OrganizationPolicy.Roster(Scenario, opening, "IMF"));
        Assert.DoesNotContain("TUV", OrganizationPolicy.Roster(Scenario, opening, "UN"));
    }

    [Fact]
    public void RegionalSchedulesAndWtoRemediesAffectAppliedDutiesWithoutContaminatingTheCache()
    {
        var opening = new WorldEngine(Scenario).Create();
        var customs = new CustomsUnion(Scenario);
        CustomsMonth Review(WorldState w) => customs.Review(w, w.Date.AddMonths(1), ImmutableArray.CreateBuilder<WorldEvent>());
        var normal = Review(opening);
        Assert.Equal(normal.Reports[Index("BRA")].Primary, normal.Reports[Index("ARG")].Primary);
        Assert.Equal("ASEAN", normal.Quote(Index("THA"), Index("MYS")).Agreement);
        Assert.True(Review(opening with { Date = opening.Date.AddYears(2) }).Quote(Index("THA"), Index("MYS")).Rates.Average <
            normal.Quote(Index("THA"), Index("MYS")).Rates.Average);
        var signed = opening with { Organizations = new([], [], null, "JPN", opening.Date) };
        Assert.Equal("EFTA", Review(signed).Quote(Index("NOR"), Index("JPN")).Agreement);
        Assert.Null(Review(opening).Quote(Index("NOR"), Index("JPN")).Agreement);
        var before = opening.Date.AddDays(-1);
        var item = ModeledTradeCase.Open("USA", "JPN", before);
        var panel = new TradePanelState(before, AdoptedOn: before, ImplementationDueOn: before);
        CustomsMonth Case(TradePanelState step) => Review(opening with
        {
            Security = opening.Security! with { ModeledTradeCases = [item], TradeCases = [new(item.Id, before, Panel: step)] }
        });
        var compensation = Case(panel);
        var retaliation = Case(panel with { Reviews = [new(before, "review", before, false)] });
        Assert.True(compensation.Quote(Index("JPN"), Index("USA")).Rates.Average < normal.Quote(Index("JPN"), Index("USA")).Rates.Average);
        Assert.Equal(.02, retaliation.Quote(Index("USA"), Index("JPN")).Rates.Average -
            normal.Quote(Index("USA"), Index("JPN")).Rates.Average, 8);
        Assert.Equal(normal.Quote(Index("USA"), Index("JPN")), Case(panel with { ClosedOn = before }).Quote(Index("USA"), Index("JPN")));
    }

    [Fact]
    public void RegionalMediationAndElectionObservationAreDatedAndCouncilVetoIsBinding()
    {
        var engine = new WorldEngine(Scenario);
        var opening = engine.Create();
        var date = opening.Date.AddMonths(1);
        var czech = opening.Countries[Index("CZE")];
        var election = czech with { ElectionCycle = new(opening.Date.AddDays(3), 4, RerunOrderedOn: date) };
        var dispute = new DisputeState("test", "test", "ARM", "AZE", "", "", -80, -80, date.AddYears(-1), null, null, "", [], Initiator: "ARM");
        WorldState Close(DisputeState d) => engine.CloseOrganizations(opening, opening with
        {
            Date = date,
            Countries = opening.Countries.Replace(czech, election),
            Security = opening.Security! with { Disputes = [d] }
        });
        var reviewed = Close(dispute);
        Assert.Contains(reviewed.Organizations!.Actions, a => a.Body == "OSCE" && a.Country == "CZE" && a.Decision == "Election annulled");
        Assert.Equal(date, reviewed.Security!.Disputes.Single().MediationOfferedOn);
        var quiet = Close(dispute with { AllQuietSince = opening.Date });
        Assert.Contains(quiet.Organizations!.Actions, a => a.Decision == "Peace monitoring mission" && a.Yes >= 9);
        Assert.Contains(reviewed.Organizations.Actions, a => a.Decision == "Investment sanctions" && a.Country == "ARM");
        var veto = Close(dispute with { SideA = "USA", Initiator = "USA" });
        Assert.DoesNotContain(veto.Organizations!.Actions, a => a.Decision == "Investment sanctions");
        Assert.Null(opening.Organizations);
    }
}
