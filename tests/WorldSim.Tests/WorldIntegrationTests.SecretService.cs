using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void BureauVacantSeparatePresidencyDoesNotUnseatTheCabinet()
    {
        var country = RegimeCountry("CZE");
        var engine = new WorldEngine(Scenario);
        var after = engine.OfficeIncident(February.Value, country.Id, "presidency", true)
            .Countries.First(c => c.Id == country.Id);
        Assert.Equal(country.GovernmentTerm, after.GovernmentTerm);
        var g = after.Institutions!.Government!;
        Assert.True(g.Indirect?.Acting == true || g.Presidency?.Acting == true ||
            after.ExecutiveCycle?.Officeholder.Acting == true);
    }

    [Theory]
    [InlineData("CZE", "SVK")]
    [InlineData("UGA", "KEN")]
    [InlineData("USA", "CHN")]
    public void BureauMandateAndTrainingFollowResourcesAndGovernment(string home, string other)
    {
        var world = February.Value;
        var c = RegimeCountry(home);
        var plan = new IntelligencePolicy(Priorities: [other], Share: false);
        Assert.True(plan.Valid(home, world.Countries));
        Assert.False((plan with { Foreign = 90 }).Valid(home, world.Countries));
        Assert.False((plan with { Priorities = [home] }).Valid(home, world.Countries));
        Assert.False((plan with { Priorities = [other, other] }).Valid(home, world.Countries));
        Assert.False((plan with { Priorities = ["unknown"] }).Valid(home, world.Countries));
        var s = IntelligenceDirectorate.Train(c, 75, plan, world.Date);
        Assert.True(IntelligenceDirectorate.Train(c, 75, plan, world.Date.AddYears(25)).Satellite > s.Satellite);
        var counter = IntelligenceDirectorate.Train(c, 75, plan with { Foreign = 0, Counter = 65 }, world.Date);
        Assert.True(counter.Counter > s.Counter);
        Assert.Equal(0, counter.Foreign);
        var active = c with { Bureau = Bureau.Open(c) with { Policy = plan, Skills = s } };
        Assert.False(IntelligenceDirectorate.Instructions(active).Share);
        Assert.True(IntelligenceDirectorate.Instructions(active with { GovernmentTerm = c.GovernmentTerm + 1 }).Share);
        Assert.Equal(0, IntelligenceDirectorate.Collection(active, other, 0, true));
        Assert.Equal(0, IntelligenceDirectorate.Train(c, 0, plan, world.Date).Guard);
    }

    [Fact]
    public void BureauEnquiriesDoNotConflateSuspicionAndResponsibility()
    {
        var date = February.Value.Date;
        var file = WorldEngine.NewCase(date, "CZE", "transport", "region", "USA", 65, false, 0);
        Assert.Null(IntelligenceDirectorate.Investigate(file, date, 90, "CHN", 1).Finding);
        var domestic = IntelligenceDirectorate.Investigate(file with { Origin = null, Kind = "violence" },
            date.AddMonths(1), 90, "CHN", 0);
        Assert.True(domestic.Domestic);
        Assert.Null(domestic.Finding);
        var strong = IntelligenceDirectorate.Investigate(file, date.AddMonths(1), 95, "CHN", .5);
        var mistake = IntelligenceDirectorate.Investigate(file, date.AddMonths(1), 20, "CHN", .01);
        Assert.Equal("USA", strong.Finding);
        Assert.Equal("CHN", mistake.Finding);
        Assert.Equal("USA", mistake.Origin);
        Assert.Equal(mistake, IntelligenceDirectorate.Investigate(mistake, date.AddMonths(2), 95, "CHN", .5));
        var c = RegimeCountry("CZE");
        var world = February.Value with { Date = date.AddMonths(1) };
        var order = new ServiceOrder(Case: file.Id, Response: "expel");
        Assert.False(IntelligenceDirectorate.Valid(world, c, order));
        c = c with { Bureau = Bureau.Open(c) with { Cases = [strong] } };
        Assert.True(IntelligenceDirectorate.Valid(world, c, order));
        Assert.False(IntelligenceDirectorate.Valid(world, c, order with { Response = "fabricate" }));
        Assert.False(IntelligenceDirectorate.Valid(world, c with
        { Bureau = c.Bureau with { Cases = [strong with { Response = "publish" }] } }, order));
    }

    [Theory]
    [InlineData("CZE")]
    [InlineData("THA")]
    [InlineData("USA")]
    public void BureauViolenceIncludesOfficesOutsideThePresidentialElectionCalendar(string id)
    {
        var c = RegimeCountry(id);
        var date = February.Value.Date;
        var service = IntelligenceDirectorate.Train(c, 80, new(), date);
        Assert.Equal("prevented", WorldEngine.ViolenceOutcome(service, 0, .1, true));
        Assert.Equal("injury", WorldEngine.ViolenceOutcome(service, .99, .1, false));
        Assert.Equal("fatal", WorldEngine.ViolenceOutcome(service, .99, .1, true));
        Assert.True(WorldEngine.ViolenceRisk(c, true, true, .0015) > WorldEngine.ViolenceRisk(c, false, false, .0015));
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var incidents = new List<(string, string, bool)>();
        var office = id == "CZE" ? "presidency" : id == "THA" ? "crown" : "executive";
        var safe = WorldEngine.ApplyViolence(c, date, office, "prevented", false, events, incidents);
        Assert.Empty(incidents);
        Assert.Single(safe.Bureau!.Cases, f => f.Kind == "violence" && f.On == date);
        var hurt = WorldEngine.ApplyViolence(c, date, office, "injury", false, events, incidents);
        Assert.Equal(date.AddDays(60), hurt.Bureau!.IncapacitatedUntil);
        Assert.Equal((id, office, false), Assert.Single(incidents));
        Assert.True(hurt.GovernmentSupport <= c.GovernmentSupport);
    }

    [Fact]
    public void BureauOperationsAreBoundedAndDisruptionUsesTheRepairLedger()
    {
        var sectors = Enumerable.Range(0, 100).Select(i => WorldEngine.OperationKind("disruption", "high", i / 100d));
        Assert.Equal(6, sectors.Distinct().Count());
        Assert.NotEqual("coup", WorldEngine.OperationKind("pressure", "balanced", .01));
        Assert.Equal("coup", WorldEngine.OperationKind("pressure", "high", .01));
        var world = February.Value;
        var region = world.Regions.First(r => r.Accounts?.ProductiveCapital > 0 && r.Infrastructure == null);
        var hit = region with { ServiceDamage = new ServiceDamage(world.Date, "power", .004) };
        var engine = new WorldEngine(Scenario);
        world = world with { Regions = world.Regions.Replace(region, hit) };
        do world = engine.Advance(world, true); while (world.Date.Day != 1);
        var after = world.Regions.First(r => r.Id == hit.Id);
        Assert.Null(after.ServiceDamage);
        Assert.True(after.Accounts!.ConflictCapitalLoss > 0);
        Assert.True(after.Infrastructure!.Power > after.Infrastructure.Industry);
        Assert.True(engine.CanRestore(world));
    }

    [Fact]
    public void BureauDisruptionRespectsMandateAndProtectionInTheSameWorld()
    {
        var world = February.Value;
        var engine = new WorldEngine(Scenario);
        var source = RegimeCountry("USA");
        var target = RegimeCountry("CHN");
        var plan = new IntelligencePolicy(Focus: "disruption", Risk: "high", Priorities: [target.Id]);
        var service = world.Security!.Intelligence!.Value.Single(s => s.CountryId == source.Id);
        var security = world.Security with { Intelligence = [service] };
        WorldState Round(DateOnly date, IntelligencePolicy policy, bool protect)
        {
            var sender = source with
            {
                Bureau = Bureau.Open(source) with
                {
                    Reviewed = null, Policy = policy, Networks = [new(target.Id, 95, 0, world.Date)]
                }
            };
            var receiver = target with { Bureau = Bureau.Open(target) with { Policy = new(Harden: protect) } };
            return engine.CloseIntelligence(world with
            {
                Security = security, Date = date, Events = [],
                Countries = world.Countries.Replace(source, sender).Replace(target, receiver)
            });
        }
        // Find an eligible month using the ordinary seeded roll, then vary only the two mandates.
        var hit = Enumerable.Range(1, 120).Select(m => Round(world.Date.AddMonths(m), plan, false))
            .First(x => x.Events.Any(e => e.Type == "service_outage"));
        var damage = Assert.Single(hit.Regions, r => r.ServiceDamage != null);
        var protectedArea = Round(hit.Date, plan, true).Regions.Single(r => r.Id == damage.Id);
        Assert.Equal(.45 * damage.ServiceDamage!.CapitalShare, protectedArea.ServiceDamage!.CapitalShare, 8);
        var blocked = Round(hit.Date, plan with { Risk = "low" }, false);
        Assert.DoesNotContain(blocked.Regions, r => r.ServiceDamage != null);
        var file = hit.Countries.Single(c => c.Id == target.Id).Bureau!.Cases[0];
        Assert.Equal(source.Id, file.Origin);
        Assert.Null(file.Finding);
        Assert.DoesNotContain(hit.Events, e => e.PartnerCountryId == source.Id);
    }

    [Fact]
    public void BureauFullWorldReviewIsBoundedAndResumable()
    {
        var engine = new WorldEngine(Scenario);
        var world = February.Value;
        var days = int.TryParse(Environment.GetEnvironmentVariable("WORLDSIM_BUREAU_DAYS"), out var length) ? length : 32;
        var count = 0;
        for (var day = 0; day < days; day++)
        {
            world = engine.Advance(world, true);
            if (world.Date.Day != 1) continue;
            var live = world.Countries.Where(c => c.Bureau?.Reviewed == world.Date).ToArray();
            Assert.True(live.Length > 150);
            Assert.Contains(live, c => c.Bureau!.Networks.Length > 0);
            foreach (var c in live)
            {
                var b = c.Bureau!;
                Assert.InRange(b.Networks.Length, 0, 12);
                Assert.InRange(b.Cases.Length, 0, 16);
                Assert.InRange(b.Digest.Length, 0, 24);
                Assert.DoesNotContain(b.Networks, n => n.Country == c.Id);
                Assert.Equal(b.Networks.Length, b.Networks.Select(n => n.Country).Distinct().Count());
                count += b.Cases.Count(x => x.On == world.Date);
            }
            Assert.Same(world, engine.CloseIntelligence(world));
            var json = JsonSerializer.Serialize(live[0].Bureau);
            Assert.Equal(json, JsonSerializer.Serialize(JsonSerializer.Deserialize<Bureau>(json)));
        }
        Assert.True(engine.CanRestore(world));
        TestContext.Current.SendDiagnosticMessage($"Directorates days={days} cases={count} networks={world.Countries.Sum(c => c.Bureau?.Networks.Length ?? 0)}");
    }
}
