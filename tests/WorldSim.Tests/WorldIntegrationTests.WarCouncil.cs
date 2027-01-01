using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    private static (WorldState World, Guid Seat) CouncilSeat(WorldEngine engine, WorldState world, string id, string role)
    {
        var country = world.Countries.First(c => c.Id == id);
        var form = GovernmentMarket.Model(world, country, Scenario.Countries.First(c => c.Id == id))!;
        var order = new SeatOrder(Guid.NewGuid(), Guid.NewGuid(), id, role, country.GovernmentTerm, form.Id,
            GovernmentMarket.Party(country, role), 0, 1);
        var seat = Guid.NewGuid();
        return (engine.Appoint(world, new(order, seat, world.Date)), seat);
    }

    [Theory]
    [InlineData("CZE", "SVK")]
    [InlineData("ITA", "AUT")]
    public void WarCouncilOfficesAreSeparateAndCannotStartAggression(string id, string other)
    {
        var engine = new WorldEngine(Scenario);
        var (world, president) = CouncilSeat(engine, February.Value, id, GovernmentMarket.President);
        var country = world.Countries.Single(c => c.Id == id);
        Assert.True(CommandLaw.Countersign(country));
        Assert.True(CommandLaw.DefensiveOnly(country));
        Assert.True(DeploymentAuthorization.Decide(country, null, world.Date, DeploymentMission.Defence)!.Permitted);
        var (joint, premier) = CouncilSeat(engine, world, id, GovernmentMarket.Executive);
        var mandate = joint.PlayerStates!.Find(id)!.Office!.Leader.Mandate;
        PlayerOrder War(Guid seat) => new(Guid.NewGuid(), Guid.NewGuid(), id, mandate, "war", other, "annex",
            Confirm: true, Seat: seat);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(joint, War(president)));
        Assert.Throws<InvalidOperationException>(() => engine.Govern(joint, War(premier)));
        var dictator = SeatExecutive(engine, February.Value, id);
        Assert.False(CommandLaw.DefensiveOnly(dictator.Countries.Single(c => c.Id == id)));
        Assert.False(CommandLaw.Countersign(dictator.Countries.Single(c => c.Id == id)));
    }

    [Fact]
    public void WarCouncilSignaturesAreBoundToOfficeAndCannotBeReplayed()
    {
        var engine = new WorldEngine(Scenario);
        var (world, premier) = CouncilSeat(engine, February.Value, "CZE", GovernmentMarket.Executive);
        var (joint, president) = CouncilSeat(engine, world, "CZE", GovernmentMarket.President);
        var player = joint.PlayerStates!.Find("CZE")!;
        var office = player.Office!;
        var action = PlayerAuthority.Powers(joint, player, joint.Countries.Single(c => c.Id == "CZE"), Scenario)
            .Single(p => p.Id == "staff");
        var motion = new OfficialMotion(Guid.NewGuid(), office.Leader.Mandate, "staff", null, "professional", 0,
            false, joint.Date, joint.Date.AddDays(10), "signature", action.Authority, action.Sponsor, 0)
        { Seat = premier };
        joint = joint with { PlayerStates = new([player with { Office = office with { Agenda = [motion] } }]) };
        PlayerOrder Sign(Guid seat, string option) => new(Guid.NewGuid(), Guid.NewGuid(), "CZE", motion.Mandate,
            "signature", motion.Id.ToString("D"), option, Confirm: true, Seat: seat);
        Assert.Throws<InvalidOperationException>(() => engine.Govern(joint, Sign(premier, "sign")));
        var veto = engine.Govern(joint, Sign(president, "decline")).World;
        Assert.Empty(veto.PlayerStates!.Find("CZE")!.Office!.Agenda);
        Assert.True(veto.Security!.Defense.Single(d => d.CountryId == "CZE").Council?.Tension > 0);
        Assert.Equal("consultation", engine.Govern(joint, Sign(president, "delay")).Receipt.Result);
        var signed = engine.Govern(joint, Sign(president, "sign")).World;
        Assert.Throws<InvalidOperationException>(() => engine.Govern(signed, Sign(president, "sign")));
        var next = engine.Advance(signed, true);
        Assert.Equal("professional", next.Security!.Defense.Single(d => d.CountryId == "CZE").Council?.Appointment);
    }

    [Fact]
    public void WarCouncilPreservesCountersignedMobilizationUnderASimulatedCabinet()
    {
        var engine = new WorldEngine(Scenario);
        var (world, president) = CouncilSeat(engine, February.Value, "CZE", GovernmentMarket.President);
        var player = world.PlayerStates!.Find("CZE")!;
        var office = player.Office!;
        var action = PlayerAuthority.Powers(world, player, world.Countries.Single(c => c.Id == "CZE"), Scenario)
            .Single(p => p.Id == "mobilization");
        var motion = new OfficialMotion(Guid.NewGuid(), office.Leader.Mandate, "mobilization", null, "call", 25,
            false, world.Date, world.Date.AddDays(10), "signature", action.Authority, action.Sponsor, 0)
        { Seat = president };
        world = world with { PlayerStates = new([player with { Office = office with { Agenda = [motion] } }]) };
        var order = new PlayerOrder(Guid.NewGuid(), Guid.NewGuid(), "CZE", motion.Mandate,
            "signature", motion.Id.ToString("D"), "sign", Confirm: true, Seat: president);
        world = engine.Govern(world, order).World;
        world = engine.Advance(engine.Advance(world, true), true);
        Assert.Equal(25, world.Security!.Defense.Single(d => d.CountryId == "CZE").Orders?.ReservePercent);
    }

    [Fact]
    public void WarCouncilTracksConcurrentCampaignsAndAnIndependentEmergencyMandate()
    {
        var (engine, world, declaration) = CampaignOrder("annex");
        world = engine.Advance(engine.Govern(world, declaration with { Preparation = "immediate" }).World, true);
        var security = world.Security!;
        var war = security.Disputes.Single(w => w.Opposes("CZE", "SVK"));
        var attacked = security.Defense.Single(d => d.CountryId == "SVK");
        var emergency = Assert.IsType<DeploymentConsent>(attacked.Council?.Emergency);
        Assert.Equal(DeploymentMission.WarEmergency, emergency.Mission);
        Assert.NotNull(emergency.ReviewOn);
        var czech = security.Defense.Single(d => d.CountryId == "CZE").Council!;
        Assert.Null(czech.Emergency);
        var strategy = war.Chronicle!.Strategy!;
        var member = WarStrategyCalendar.Mandate(strategy, "CZE")!;
        DisputeState Report(string id, long value) => war with
        {
            Id = id,
            Chronicle = war.Chronicle with
            {
                Strategy = strategy with
                {
                    Members = [member with
                {
                    Briefing = new(world.Date, world.Date, value, value, 0, 0, 0, 0, 0, 0, 0, 0, null)
                }]
                }
            }
        };
        var staff = czech with { Orders = new(LossLimit: 100) };
        staff = GeneralStaff.TrackLosses(staff, [Report("a", 100), Report("b", 50)], "CZE", true);
        staff = GeneralStaff.TrackLosses(staff, [Report("a", 160), Report("b", 60)], "CZE");
        Assert.Equal(70, staff.ReportedLosses);
        staff = GeneralStaff.TrackLosses(staff, [Report("b", 55)], "CZE");
        Assert.Equal(70, staff.ReportedLosses);
        staff = GeneralStaff.TrackLosses(staff, [Report("b", 90)], "CZE");
        Assert.Equal(100, staff.ReportedLosses);
    }

    [Fact]
    public void WarCouncilResumesAfterATimedPause()
    {
        var (engine, world, declaration) = CampaignOrder("annex");
        world = engine.Advance(engine.Govern(world, declaration with { Preparation = "immediate" }).World, true);
        world = Decide(engine, world, "CZE", "operationPause", "regroup", 2);
        world = engine.Advance(world, true);
        WarCouncil Staff() => world.Security!.Defense.Single(d => d.CountryId == "CZE").Council!;
        Assert.True(GeneralStaff.Holding(Staff(), world.Date));
        world = engine.Advance(engine.Advance(world, true), true);
        Assert.Null(Staff().Orders.PauseUntil);
        Assert.Contains(Staff().Minutes!.Value, m => m.Decision == "operationPause" && m.Basis == "resume");
    }

    [Theory]
    [InlineData("offensive", "accelerate")]
    [InlineData("preserve", "economize")]
    public void WarCouncilFullWorld(string posture, string tempo)
    {
        var (engine, world, war) = CampaignOrder("annex");
        world = engine.Govern(world, war with { Preparation = "immediate", PeaceMode = "manual" }).World;
        world = engine.Advance(world, true);
        world = Decide(engine, world, "CZE", "posture", posture);
        world = Decide(engine, world, "CZE", "tempo", tempo);
        world = Decide(engine, world, "CZE", "operationalReserve", "withhold", posture == "preserve" ? 45 : 20);
        world = Decide(engine, world, "CZE", "strikePolicy", "militaryOnly");
        world = Decide(engine, world, "CZE", "lossBrake", "ceiling", 250);
        var days = Environment.GetEnvironmentVariable("WORLDSIM_COUNCIL_DAYS") is { } span ? int.Parse(span, System.Globalization.CultureInfo.InvariantCulture) : 4;
        var active = 0;
        var restricted = 0;
        long peak = 0;
        for (var i = 0; i < days; i++)
        {
            world = engine.Advance(world, true);
            var force = world.Security!.Defense.Single(d => d.CountryId == "CZE");
            var council = force.Council;
            if (i == 0)
            {
                Assert.NotNull(council);
                Assert.Equal(posture, council.Orders.Posture);
                Assert.Equal(tempo, council.Orders.Tempo);
                Assert.False(GeneralStaff.StrikeAllowed(council, world.Date, false, StrikeTarget.Port));
                Assert.Equal(posture == "offensive", GeneralStaff.StrikeAllowed(council, world.Date, false, StrikeTarget.FieldArmy));
                Assert.True(engine.CanRestore(world));
            }
            if (council?.LimitReached == true)
            {
                Assert.True(council.ReportedLosses >= 250);
                Assert.True(GeneralStaff.Holding(council, world.Date));
                restricted++;
            }
            var conflict = world.Security.Disputes.FirstOrDefault(d => d.Opposes("CZE", "SVK"));
            if (conflict == null) continue;
            active++;
            var member = WarStrategyCalendar.Mandate(conflict.Chronicle?.Strategy, "CZE");
            peak = Math.Max(peak, member?.Killed ?? 0);
            Assert.InRange(force.Readiness, 0, 100);
            if (council != null) Assert.InRange(council.Tension, 0, 100);
        }
        Assert.True(active > 0);
        if (days >= 100) Assert.InRange(restricted, 1, active - 1);
        if (Environment.GetEnvironmentVariable("WORLDSIM_COUNCIL_DAYS") != null)
            TestContext.Current.SendDiagnosticMessage($"Council {posture} days={days} active={active} brake={restricted} killed={peak}");
    }
}
