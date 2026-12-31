using System.Collections.Immutable;
using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void ArmamentOrdersConsumeRealWorkWithoutOverbookingOrInstantDeliveries()
    {
        var world = February.Value;
        var state = world.Security!;
        var forces = state.Defense;
        var works = forces.Select(f => f.Armaments).OfType<ArmamentPlan>().ToArray();
        Assert.Contains(works, w => w.Orders.Any(o => o.Mode == "Domestic"));
        Assert.Contains(works, w => w.Orders.Any(o => o.Mode == "Import"));
        Assert.All(works, w =>
        {
            Assert.Equal(world.Date, w.On);
            Assert.Empty(w.Receipts);
            Assert.All(w.Lines, l => Assert.InRange(l.Used, 0, l.Capacity));
            Assert.All(w.Orders, o =>
            {
                Assert.Equal(1, o.Stages);
                Assert.InRange(o.Paid, double.Epsilon, o.Price);
            });
        });
        var factory = new ArmamentFactory(Scenario, world, state, world.Countries.ToDictionary(c => c.Id),
            ArmyFormations.Controllers(state));
        Assert.Equal(forces.ToArray(), factory.Close(forces, world.Date).ToArray());
    }

    [Theory]
    [InlineData("Import")]
    [InlineData("License")]
    public void ArmamentCrossBorderWorkIsIssuedOnceAndOnlyImportsTravel(string mode)
    {
        var world = February.Value;
        var state = world.Security!;
        var home = state.Defense.Single(f => f.CountryId == "CZE");
        var partner = state.Defense.Single(f => f.CountryId == "USA");
        var producer = mode == "Import" ? partner : home;
        var plant = producer.Armaments!.Lines.Where(l => l.Family == "Guns").MaxBy(l => l.Capacity)!;
        var lot = new ProductionLot(EquipmentType.TowedArtillery, 2, 55, partner.CountryId, mode, plant.Region, .36, .24, 2);
        home = home with
        {
            Armaments = home.Armaments! with { Orders = [lot] },
            Industry = home.Industry! with { Deals = [new(partner.CountryId, home.CountryId, 1, 6)], Restrictions = [] }
        };
        partner = partner with { Armaments = partner.Armaments! with { Orders = [] } };
        ImmutableArray<DefenseState> Tick(ImmutableArray<DefenseState> forces, int month) =>
            new ArmamentFactory(Scenario, world, state, world.Countries.ToDictionary(c => c.Id),
                ArmyFormations.Controllers(state)).Close(forces, world.Date.AddMonths(month));
        var after = Tick([home, partner], 1);
        var buyer = after[0].Armaments!;
        var exporter = after[1].Armaments!;
        Assert.Equal(2, buyer.History[^1].Built + exporter.History[^1].Built);
        if (mode == "Import")
        {
            Assert.Equal(2, exporter.History[^1].Exported);
            Assert.Contains(buyer.Orders, o => o.InTransit && o.Quantity == 2);
            Assert.Empty(buyer.Receipts);
            buyer = Tick(after, 2)[0].Armaments!;
            Assert.Equal(2, buyer.History[^1].Imported);
        }
        else
        {
            Assert.Equal(0, exporter.History[^1].Exported);
            Assert.Equal(0, buyer.History[^1].Imported);
        }
        var receipt = Assert.Single(buyer.Receipts, r => r.Type == lot.Type);
        Assert.Equal(2, receipt.Quantity);
        Assert.Equal(mode, receipt.Mode);
        Assert.Equal(2, buyer.Changes.Single(c => c.Type == lot.Type).Added);
    }

    [Fact]
    public void ArmamentReplacementsRespectTypeAndPreserveDifferentGrades()
    {
        var date = new DateOnly(2002, 1, 1);
        const EquipmentType tanks = EquipmentType.MainBattleTanks;
        var row = new FieldInventory(EquipmentCategory.Tanks, date, 3, 0, 0, 0, 0, 0, 0, 0)
        {
            Workshops = [new("LightTanks", 41, Missing: 2), new("MainBattleTanks", 63, Missing: 1)]
        };
        var restored = ArmamentFactory.Restore(row, 2, tanks);
        Assert.Equal(1, restored.Replaced);
        Assert.Equal(2, restored.Workshops!.Value[0].Missing);
        Assert.Equal(0, restored.Workshops.Value[1].Missing);
        var plan = new ArmamentPlan(date, [], [],
            [new(tanks, 0, 0, 2), new(tanks, 1, 64, 0), new(tanks, 3, 81, 0)], [], [], 0, 0, 0, 0);
        EquipmentInventoryEntry[] initial = [new(EquipmentCategory.Tanks, 4, 60, Groups: [new(tanks, 4, 60)])];
        var next = Assert.Single(plan.Apply(initial));
        Assert.Equal(6, next.Count);
        Assert.Equal([60, 64, 81], next.Groups!.Select(g => g.TechPower).ToArray());
        Assert.Equal(4, initial[0].Groups![0].Count);
    }

    [Theory]
    [InlineData("USA")]
    [InlineData("FRA")]
    public void ArmamentProgrammeRequiresAuthorityFundingAndTreatyFreedom(string id)
    {
        var world = February.Value;
        var state = world.Security!;
        var model = new NuclearDiplomacy(Scenario, Scenario.Security!);
        var government = world.Countries.Single(c => c.Id == id);
        var force = state.Defense.Single(f => f.CountryId == id);
        var events = ImmutableArray.CreateBuilder<WorldEvent>();
        var on = world.Date.AddMonths(1);
        var original = state.NuclearAffairs!.Countries[id];
        var position = original with
        {
            Doctrine = null,
            Treaties = [],
            Programme = new("strategic", "Programme", 83, 0, 0, 0, 0, 0, world.Date)
        };
        var bound = model.Programme(position with { Treaties = [new("npt", "NPT", "Party · 1970")] },
            government, force, state, on, 1, events);
        Assert.Equal("Treaty", bound.Programme!.Status);
        Assert.Null(bound.Doctrine);
        var unfunded = model.Programme(position, government, force with { ApprovedMonthlyBudget = 0 }, state, on, 1, events);
        Assert.Null(unfunded.Doctrine);
        Assert.Equal(0, unfunded.Programme!.Spending);
        var result = model.Programme(position, government, force, state, on, 1, events);
        Assert.Equal("Established", result.Programme!.Status);
        Assert.True(result.Programme.Spending > 0);
        Assert.True(result.Programme.Pressure > 0);
        Assert.Equal(1, result.Doctrine!.Reserve);
        Assert.True(result.Doctrine.Inventory!.Balances(result.Doctrine));
        Assert.Same(result, model.Programme(result, government, force, state, on, 1, events));
        var policy = original.Doctrine!;
        var renewed = NuclearDiplomacy.Renew(policy, policy.Inventory!, 2, 1, on);
        Assert.Equal(policy.Reserve + 1, renewed.Reserve);
        Assert.Equal(policy.Retired + 2, renewed.Retired);
        Assert.Equal(policy.Inventory!.Produced + 3, renewed.Inventory!.Produced);
        Assert.True(renewed.Inventory.Balances(renewed));
    }
}
