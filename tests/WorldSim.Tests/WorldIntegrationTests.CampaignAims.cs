using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static (WorldEngine Engine, WorldState World, PlayerOrder Order) CampaignOrder(string option)
    {
        var engine = new WorldEngine(Scenario);
        var (world, seat) = CabinetEntry(engine, February.Value, "CZE");
        var order = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), "CZE", world.PlayerStates!.Find("CZE")!.Office!.Leader.Mandate,
            "war", "SVK", option, Confirm: true, Seat: seat)
        { PeaceMode = "objective" };
        return (engine, world, order);
    }

    [Theory]
    [InlineData("annex")]
    [InlineData("surrender")]
    [InlineData("territories")]
    [InlineData("overthrow")]
    [InlineData("puppet")]
    [InlineData("protectorate")]
    [InlineData("friendly")]
    [InlineData("partition")]
    public void WarAimDeclarationAndSettlement(string option)
    {
        var (engine, world, order) = CampaignOrder(option);
        var map = CampaignAims.Options(Scenario, world, "CZE")["SVK"];
        if (option is "territories" or "partition")
            order = order with { WarRegions = [.. map.Separable.Take(2)] };
        var first = engine.Advance(engine.Govern(world, order).World, true);
        var security = first.Security!;
        var war = Assert.Single(security.Disputes, d => d.Opposes("CZE", "SVK"));
        var crossings = StateFrontier.Read(Scenario, world, "CZE").With("SVK")!.TerritorialTargets;
        Assert.All(war.Battles, b => Assert.Contains(b.RegionId, crossings));
        var aim = CampaignAims.Active(war)!;
        Assert.Equal(CampaignAims.Goal(option), aim.Goal);
        Assert.Equal(order.WarRegions?.Length ?? map.Districts.Length, aim.Targets!.Value.Length);
        Assert.Equal(0, aim.Progress);
        if (CampaignAims.Existential(aim.Goal))
            Assert.Equal("National survival", WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, "SVK")!.Primary.Goal);
        Assert.True(war.Responsibility?.Severity >= .8);

        var occupied = aim.Targets.Value.Select(r => new RegionalOccupation(r, "SVK", "CZE", war.Id,
            war.ActiveWarId!, "held-" + r, first.Date)).ToImmutableArray();
        var partial = security with { Occupations = [occupied[0]] };
        var next = CampaignAims.Evaluate(war, partial, aim);
        Assert.NotEqual(aim.Region, next.Region);
        Assert.True(next.Progress < 85);
        var date = first.Date.AddDays(1);
        var end = war with { PeaceOn = date, Battles = [] };
        var controlled = security with { Occupations = [.. security.Occupations ?? [], .. occupied] };
        var before = first with { Security = controlled };
        var ordinary = first with { Date = date, Security = security with { Disputes = security.Disputes.Replace(war, end) } };
        Assert.Equal(ordinary, engine.ApplyCampaignSettlements(before, ordinary));
        if (option == "annex")
            Assert.Equal(TerritorialTerm.ReturnControl, CampaignAims.Term(end, controlled, occupied[0]));
        var signed = end with { Surrender = new("SVK", "Unconditional surrender", first.Date, date, 1, 1) };
        Assert.Equal(100, CampaignAims.Evaluate(signed, controlled, aim).Progress);
        Assert.Equal(option is "annex" or "territories" ? TerritorialTerm.Cede : TerritorialTerm.ReturnControl,
            CampaignAims.Term(signed, controlled, occupied[0]));
        if (option == "annex")
        {
            Assert.Equal(TerritorialTerm.ReturnControl, CampaignAims.Term(signed, partial, occupied[0]));
            var events = ImmutableArray.CreateBuilder<WorldEvent>();
            var finished = signed with
            {
                Battles = [.. occupied.Select(o => new BattleState(o.BattleId, o.RegionId, "SVK", first.Date, 0, 0, 0, 0, [])
                    { ClosedOn = date })]
            };
            var definitions = Scenario.Security!.Disputes.Concat(security.AdditionalDisputes ?? []).ToDictionary(d => d.Id);
            var ledger = new TerritorialControl(ScenarioIndex.For(Scenario).Owners, definitions);
            var peace = ledger.Advance(controlled with { Disputes = [finished], Occupations = occupied }, date, events);
            var effective = new DateOnly(date.Year, date.Month, 1).AddMonths(1);
            var transferred = ledger.Advance(peace, effective, events);
            foreach (var id in map.Districts)
            {
                var title = Assert.Single(transferred.Administration!.Value, a => a.RegionId == id);
                Assert.Equal("CZE", title.Sovereign);
                Assert.Equal("CZE", title.AccountingAuthority);
                Assert.True(CampaignAims.Resistance(title, effective.AddYears(1)) > 0);
                Assert.Equal(0, CampaignAims.Resistance(title, effective.AddYears(11)));
            }
            var settled = TerritorialSettlement.Close(Scenario, first with
            {
                Date = effective,
                Security = transferred,
                Constitution = null
            });
            Assert.Equal("Dissolved", settled.Constitution!.Order!.Status("SVK")?.Status);
            Assert.Equal(TerritorialTerm.ReturnControl, CampaignAims.Term(signed with
            { Surrender = signed.Surrender! with { Country = "CZE" } }, controlled, occupied[0]));
        }
        var result = engine.ApplyCampaignSettlements(before, ordinary with
        { Security = security with { Disputes = security.Disputes.Replace(war, signed) } });
        var host = result.Countries.Single(c => c.Id == "SVK");
        var replace = option is "overthrow" or "friendly" or "puppet";
        Assert.Equal(first.Countries.Single(c => c.Id == "SVK").GovernmentTerm + (replace ? 1 : 0), host.GovernmentTerm);
        Assert.Equal(option is "friendly" or "puppet" or "protectorate" ? "CZE" : null, host.Settlement?.Sponsor);
        Assert.Equal(option is "puppet" or "protectorate", CampaignAims.Restricted(host, "AUT"));
        if (option is "puppet" or "protectorate")
            Assert.Contains(result.Security!.DefensePacts!.Value, p => p.Id == "settlement-" + war.ActiveWarId &&
                p.Providers?.Contains("CZE") == true && p.Recipients?.Contains("SVK") == true);
        if (option == "partition")
        {
            var successor = Assert.Single(result.Constitution!.States, s => s.Parent == "SVK" && s.Since == date);
            Assert.Equal(2, successor.Regions.Length);
            Assert.Contains(result.Countries, c => c.Id == successor.Id);
            Assert.Equal(result.Countries.Length, engine.Advance(result, true).Countries.Length);
        }
    }

    [Fact]
    public void WarAimOverseasCapitalDoesNotBecomeAnInstantFront()
    {
        var (engine, world, order) = CampaignOrder("annex");
        var first = engine.Advance(engine.Govern(world, order with { Target = "AUS" }).World, true);
        var war = Assert.Single(first.Security!.Disputes, d => d.Opposes("CZE", "AUS"));
        var aim = CampaignAims.Active(war)!;
        Assert.Empty(war.Battles);
        Assert.Equal(0, aim.Progress);
        Assert.Contains(aim.Region!, Scenario.CapitalRegions!);
        Assert.Equal(ScenarioIndex.For(Scenario).Countries["AUS"].Regions.Length, aim.Targets!.Value.Length);
    }

    [Fact]
    public void WarAimLiberationRestoresTheOriginalOwnerWithoutTransferringSovereignty()
    {
        var (engine, world, order) = CampaignOrder("liberate");
        var region = ScenarioIndex.For(Scenario).Countries["AUT"].Regions[0].Id;
        var area = new RegionalOccupation(region, "AUT", "SVK", "other", "previous", "battle", world.Date);
        var security = world.Security! with { Occupations = [area] };
        var occupied = world with { Security = security };
        var filed = engine.Govern(occupied, order).World;
        var motion = Assert.Single(filed.PlayerStates!.Find("CZE")!.Office!.Agenda, a => a.Id == order.Id);
        var goal = CampaignAims.Create(Scenario, occupied, "CZE", motion);
        Assert.Equal(area.RegionId, goal.Region);
        var opened = engine.Declare(occupied, "CZE", "SVK", null, objective: goal);
        var war = Assert.Single(opened.Security!.Disputes, d => d.Opposes("CZE", "SVK"));
        var date = opened.Date.AddDays(1);
        var signed = war with { PeaceOn = date, Surrender = new("SVK", "Unconditional surrender", world.Date, date, 1, 1) };
        var result = engine.ApplyCampaignSettlements(opened, opened with
        {
            Date = date,
            Security = opened.Security with { Disputes = opened.Security.Disputes.Replace(war, signed) }
        });
        Assert.Empty(result.Security!.Occupations!.Value);
        Assert.Equal(opened.Security.Administration, result.Security.Administration);
        Assert.Contains(result.Events, e => e.CountryId == "AUT" && e.RegionId == area.RegionId);
    }

    [Fact]
    public void WarAimSelectionRejectsInvalidAndObsoleteClaims()
    {
        var (engine, world, order) = CampaignOrder("territories");
        var ids = CampaignAims.Options(Scenario, world, "CZE")["SVK"].Districts;
        foreach (var selection in new ImmutableArray<string>[] { [], [ids[0]], [ids[0], ids[0]], [ids[0], "CZ-10"], [.. ids] })
            Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { WarRegions = selection }));
        foreach (var option in new[] { "historic", "liberate" })
            Assert.Throws<InvalidOperationException>(() => engine.Govern(world, order with { Option = option }));
        var history = new SovereigntyPeriod(ids[0], "CZE", world.Date.AddDays(-20), world.Date.AddDays(-1));
        var old = world with { Security = world.Security! with { FormerSovereignty = [history] } };
        var filed = engine.Govern(old, order with { Option = "historic" }).World;
        var cancelled = engine.Advance(filed with { Security = world.Security }, true);
        Assert.DoesNotContain(cancelled.Security!.Disputes, d => d.Opposes("CZE", "SVK"));
        var accepted = engine.Advance(filed, true);
        Assert.Equal(ids[0], CampaignAims.Active(Assert.Single(accepted.Security!.Disputes, d => d.Opposes("CZE", "SVK")))!.Region);
    }
}
