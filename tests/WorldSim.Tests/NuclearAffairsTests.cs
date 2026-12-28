using System.Collections.Immutable;
using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed class NuclearAffairsTests
{
    private static Scenario Load(string file = "10-m4-laboratory.json") =>
        ScenarioLoader.Load(Path.Combine(AppContext.BaseDirectory, "data", "scenarios", file));

    private static WorldState Until(WorldEngine engine, WorldState state, DateOnly date)
    {
        while (state.Date < date) state = engine.Advance(state, false);
        return state;
    }

    [Fact]
    public void ConfirmedEmergencyAffectsPublicOpinionDiplomacyAndDistantMarketsOnlyAfterItOccurs()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var control = new WorldEngine(scenario with { Security = scenario.Security! with { StrategicIncidents = [] } });
        var before = Until(engine, engine.Create(), new(2000, 1, 4));
        var opening = before.Security!.NuclearAffairs!;
        Assert.Empty(opening.Emergencies);
        Assert.Empty(opening.Crises);
        Assert.Null(opening.SettledMonth);
        var day = engine.Advance(before, false);
        Assert.Equal(day.Date, Assert.Single(day.Security!.NuclearAffairs!.Emergencies).On);
        var world = Until(engine, day, new(2000, 2, 1));
        var baseline = Until(control, control.Create(), world.Date);
        var affairs = world.Security!.NuclearAffairs!;
        Assert.Equal(scenario.Start, affairs.SettledMonth);
        Assert.Equal("Emergency international session", Assert.Single(affairs.Crises).Response);
        var effect = NuclearDiplomacy.Restraint(affairs, Assert.Single(world.Security.Disputes), null);
        Assert.True(effect.A > 0 && effect.B > 0);
        var local = affairs.Countries["LYD"];
        Assert.True(local.Concern > opening.Countries["LYD"].Concern);
        Assert.True(local.DisarmamentSupport > opening.Countries["LYD"].DisarmamentSupport);
        Assert.True(local.ApprovalChange < 0);
        Assert.True(world.Countries.Single(c => c.Id == "LYD").GovernmentSupport <
            baseline.Countries.Single(c => c.Id == "LYD").GovernmentSupport);
        var vital = world.Security.VitalBalances!.Value.Single(v => v.RegionId == "LYD-01");
        var ordinary = baseline.Security!.VitalBalances!.Value.Single(v => v.RegionId == "LYD-01");
        Assert.True(vital.LastMonthBirths < ordinary.LastMonthBirths);
        Assert.True(vital.LastMonthDeaths > ordinary.LastMonthDeaths);
        Assert.Equal(.18, affairs.MarketShock);
        Assert.True(world.FoodMarket!.UnitPriceUsd > baseline.FoodMarket!.UnitPriceUsd);
        Assert.True(world.Countries.Single(c => c.Id == "VES").CrisisInvestmentRisk >
            baseline.Countries.Single(c => c.Id == "VES").CrisisInvestmentRisk);
        Assert.Empty(opening.Emergencies);
    }

    [Fact]
    public void ConsultationsDependOnTensionAndAssuranceConfidenceTracksPoliticalSupport()
    {
        var scenario = Load();
        var rules = scenario.Security! with
        {
            Guarantees = [new("VES", "LYD", scenario.Start, null, .8, "External assurance", "Fixture")]
        };
        var world = new WorldEngine(scenario).Create();
        var governments = world.Countries.ToDictionary(item => item.Id);
        var dispute = Assert.Single(world.Security!.Disputes);
        NuclearAffairs Settle(int seed, double attitude, double support)
        {
            governments["VES"] = governments["VES"] with { GovernmentSupport = support };
            var model = new NuclearDiplomacy(scenario with { EventSeed = seed }, rules);
            var security = world.Security with
            {
                Disputes = [dispute with
                { AttitudeA = attitude, AttitudeB = attitude, Escalation = null }]
            };
            return model.Close(security, governments, scenario.Start, ImmutableArray.CreateBuilder<WorldEvent>());
        }

        var draw = Enumerable.Range(1, 512).First(seed => Settle(seed, -100, 80).Crises.Length > 0);
        var tense = Settle(draw, -100, 80);
        Assert.Equal(Assert.Single(tense.Crises), Assert.Single(Settle(draw, -100, 80).Crises));
        Assert.Empty(Settle(draw, 0, 80).Crises);
        Assert.True(tense.Countries["LYD"].AssuranceConfidence > Settle(draw, -100, 20).Countries["LYD"].AssuranceConfidence);
    }

    [Fact]
    public void MedicalReliefIsFundedOnceAndResumesFromACheckpoint()
    {
        var scenario = Load();
        var engine = new WorldEngine(scenario);
        var world = Until(engine, engine.Create(), new(2000, 2, 1));
        var affairs = world.Security!.NuclearAffairs!;
        var emergency = Assert.Single(affairs.Emergencies);
        Assert.True(emergency.LastMonthReliefTreatments > 0);
        var openingRates = engine.Create().Currencies;
        var paid = 0d;
        foreach (var country in scenario.Countries)
        {
            var position = affairs.Countries[country.Id];
            Assert.InRange(position.ReliefContribution, 0, position.PolicySpending * .1);
            paid += position.ReliefContribution / openingRates.Single(c => c.Id == country.CurrencyId).UnitsPerDollar;
        }
        Assert.Equal(.001 * emergency.LastMonthReliefTreatments, paid, 7);
        Assert.Equal(0, affairs.Countries[emergency.CountryId].ReliefContribution);
        var queue = Assert.Single(world.Security.CivilianCasualties ?? []);
        Assert.True(queue.AwaitingCare > 0);
        var options = ScenarioLoader.JsonOptions;
        var restored = JsonSerializer.Deserialize<WorldState>(JsonSerializer.Serialize(world, options), options)!;
        var later = Until(engine, world, new(2000, 8, 1));
        var replay = Until(engine, restored, later.Date);
        var settled = later.Security!.NuclearAffairs!;
        Assert.True(settled.MarketShock < affairs.MarketShock);
        Assert.True(Assert.Single(settled.Emergencies).Burden < emergency.Burden);
        Assert.Equal(0, Assert.Single(later.Security.CivilianCasualties ?? []).AwaitingCare);
        Assert.Equal(0, Assert.Single(settled.Emergencies).LastMonthReliefTreatments);
        Assert.All(settled.Countries.Values, position => Assert.Equal(0, position.ReliefContribution));
        var following = Until(engine, later, later.Date.AddMonths(1)).Security!.NuclearAffairs!;
        Assert.Equal(0, Assert.Single(following.Emergencies).LastMonthReliefTreatments);
        Assert.All(following.Countries.Values, position => Assert.Equal(0, position.ReliefContribution));
        Assert.Equal(JsonSerializer.Serialize(settled.Countries["LYD"], options),
            JsonSerializer.Serialize(replay.Security!.NuclearAffairs!.Countries["LYD"], options));
        var legacy = engine.RestoreSecurity(world with { Security = world.Security with { NuclearAffairs = null } });
        Assert.Null(legacy.Security!.NuclearAffairs!.SettledMonth);
        Assert.Empty(legacy.Security.NuclearAffairs.Emergencies);
    }

    [Fact]
    public void HistoricalCommitmentsOpenUnchangedAndBilateralDecisionsAreReciprocal()
    {
        var scenario = Load("00-world.json");
        var world = new WorldEngine(scenario).Create();
        var security = world.Security!;
        var diplomacy = new NuclearDiplomacy(scenario, scenario.Security!);
        var governments = world.Countries.ToDictionary(item => item.Id);
        var opening = security.NuclearAffairs!;
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var first = diplomacy.Close(security, governments, scenario.Start, events);
        foreach (var (id, policy) in scenario.History!.NuclearPolicies)
        {
            var treaties = first.Countries[id].Treaties;
            Assert.Equal(policy.NptStatus, treaties.Single(t => t.Id == "npt").Status);
            Assert.Equal(scenario.History.Ctbt!.Parties.GetValueOrDefault(id)?.Status ?? "No deposit recorded",
                treaties.Single(t => t.Id == "ctbt").Status);
            Assert.All(treaties, t => Assert.Null(t.ChangedOn));
        }
        Assert.Contains(first.Countries.Values, item => item.AssuranceConfidence > 0);
        security = security with { NuclearAffairs = first };
        Assert.Same(first, diplomacy.Close(security, governments, scenario.Start, events));
        for (var month = 1; month < 60; month++)
            security = security with { NuclearAffairs = diplomacy.Close(security, governments, scenario.Start.AddMonths(month), events) };
        var current = security.NuclearAffairs.Countries.Values;
        var accords = current.SelectMany(item => item.Treaties).Where(t => t.Id.StartsWith("accord-", StringComparison.Ordinal));
        Assert.NotEmpty(accords);
        foreach (var pair in accords.GroupBy(t => t.Id))
        {
            Assert.Equal(2, pair.Count());
            Assert.Equal(pair.First(), pair.Last());
        }
        Assert.Contains(events, e => e.Type == "nuclear_treaty_changed");
        var notices = events.Where(e => e.Type is "nuclear_accord" or "nuclear_treaty_changed").ToArray();
        Assert.All(notices, e => Assert.Equal("Diplomacy", Server.JournalViews.Section(e)));
        Assert.Contains(notices, e => e.Type == "nuclear_accord");
        foreach (var notice in notices.Where(e => e.Type == "nuclear_accord"))
        {
            Assert.NotNull(notice.PartnerCountryId);
            Assert.NotEqual(notice.CountryId, notice.PartnerCountryId);
            var parties = current.Where(p => p.Treaties.Any(t => t.Name == notice.Title)).Select(p => p.CountryId);
            Assert.Equal(new[] { notice.CountryId, notice.PartnerCountryId }.Order(StringComparer.Ordinal), parties.Order(StringComparer.Ordinal));
        }
        Assert.All(opening.Countries.Values.SelectMany(item => item.Treaties), t => Assert.Null(t.ChangedOn));
        Assert.All(current.Where(item => scenario.History.NuclearPolicies[item.CountryId].PublicStatus == "No separate public policy"),
            item => Assert.All(item.Treaties, t => Assert.Null(t.ChangedOn)));
    }
}
