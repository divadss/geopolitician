using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Fact]
    public void AircraftMixCoversEveryOpeningCountryAndReconcilesEachRole()
    {
        var rules = Scenario.Security!;
        foreach (var country in Scenario.Countries)
        {
            var estimate = rules.EquipmentEstimates![country.Id];
            var mix = Assert.IsType<AircraftMix>(estimate.Airframes);
            Assert.Equal(estimate.Aircraft, mix.Total);
            if (mix.Total > 0)
                Assert.Contains(rules.Defense.Single(d => d.CountryId == country.Id).Composition!.Presence,
                    p => p.Branch == MilitaryBranch.Air && p.Personnel > 0);
            Assert.Equal(estimate.CombatAircraft, mix.Count(EquipmentType.Fighters) + mix.Count(EquipmentType.Bombers));
            Assert.Equal(estimate.AttackHelicopters, mix.Count(EquipmentType.AttackHelicopters));
            var groups = EquipmentRoster.DetailedAt(rules, country.Id, Scenario.Start)
                .Where(e => e.Category == EquipmentCategory.Aircraft).SelectMany(e => e.Groups ?? []).ToArray();
            Assert.Equal(mix.Total, groups.Sum(g => g.Count));
            Assert.DoesNotContain(groups, g => g.Type == EquipmentType.TransportAircraft);
            foreach (var type in Enum.GetValues<EquipmentType>())
                Assert.Equal(mix.Count(type), groups.Where(g => g.Type == type).Sum(g => g.Count));
        }
    }

    [Theory]
    [InlineData("USA", 231, 126, 685, 105)]
    [InlineData("RUS", 220, 24, 20, 20)]
    [InlineData("IND", 25, 0, 0, 0)]
    [InlineData("PRK", 0, 0, 0, 0)]
    [InlineData("BTN", 0, 0, 0, 0)]
    public void AircraftMixSeparatesTankersAndStrategicLift(string id, int heavy, int outsize, int tanker, int warning)
    {
        var mix = Scenario.Security!.EquipmentEstimates![id].Airframes!;
        Assert.Equal(heavy, mix.Count(EquipmentType.HeavyTransport));
        Assert.Equal(outsize, mix.Count(EquipmentType.OutsizeTransport));
        Assert.Equal(tanker, mix.Count(EquipmentType.TankerAircraft));
        Assert.Equal(warning, mix.Count(EquipmentType.EarlyWarningAircraft));
    }

    [Fact]
    public void AircraftMixOnlyReadyAircraftServeTheirOwnRole()
    {
        var force = February.Value.Security!.Defense.Single(f => f.CountryId == "USA");
        EquipmentInventoryEntry Entry(EquipmentType role, int ready) =>
            new(EquipmentCategory.Aircraft, 300, 85, Groups: [new(role, 300, 85, ready)]);
        EquipmentInventoryEntry[] limited = [Entry(EquipmentType.LightTransport, 300),
            Entry(EquipmentType.HeavyTransport, 0), Entry(EquipmentType.ReconnaissanceAircraft, 80),
            Entry(EquipmentType.TankerAircraft, 0), Entry(EquipmentType.EarlyWarningAircraft, 0)];
        var air = AirSupport.From(force, Scenario.Start, 85, limited, true);
        Assert.Equal(0, air.Refuelling);
        Assert.Equal(0, air.Warning);
        Assert.False(air.Strategic);
        var fleet = TransportFleet.From(limited, air, 1);
        Assert.True(fleet.Seats > 0);
        Assert.Equal(0, fleet.Capacity(3000, false));
        EquipmentInventoryEntry[] enhanced = [.. limited, Entry(EquipmentType.TankerAircraft, 25),
            Entry(EquipmentType.EarlyWarningAircraft, 10), Entry(EquipmentType.SupportHelicopters, 80)];
        var support = AirSupport.From(force, Scenario.Start, 85, enhanced, true);
        Assert.True(support.Refuelling > 0);
        Assert.InRange(support.Warning, 1, 10);
        Assert.Equal(fleet.Seats, TransportFleet.From(enhanced, support, 1).Seats);
        var updated = TransportFleet.From([.. enhanced, Entry(EquipmentType.HeavyTransport, 7)], support, 1);
        Assert.True(updated.Capacity(6500, false) > 0);
        Assert.Equal(0, TransportFleet.From(enhanced, support, 0).Seats);
    }
}
