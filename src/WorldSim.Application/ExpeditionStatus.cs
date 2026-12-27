using WorldSim.Core;

namespace WorldSim.Application;

// RegionId is a confirmed location. Destination is the current assignment,
// which can change before a landing and need not be the administrative base.
public sealed record ExpeditionStatus(string Stage, string? RegionId, string? Destination)
{
    public static ExpeditionStatus For(ArmyFormation group, OverseasCampaign? operation,
        IReadOnlyDictionary<string, CivilTerminal> terminals)
    {
        var mission = group.Mission!;
        var lift = mission.Lift!;
        if (lift.Returning) return new("return", null, group.RegionId);
        var destination = lift.LandingBattle != null ? mission.RegionId :
            operation?.Site?.Region ?? operation?.Theatre?.Coast ?? operation?.Destination;
        if (lift.Approach is { Length: > 0 }) return new("approach", lift.RoadRegion, destination);
        if (lift.Loaded < lift.RequiredLoad(group.Personnel) && !lift.Arrived)
            return new("loading", terminals.GetValueOrDefault(lift.Terminal)?.RegionId, destination);
        if (lift.RoadRegion is { } road) return new("inland", road, destination);
        if (!lift.Arrived) return new(lift.Unloaded > 0 ? "landing" : "transit", null, destination);
        // Arrived also describes a reserve waiting offshore. Only a landing
        // assignment places those troops in the region on the line.
        return lift.LandingBattle == null ? new("staged", null, destination) :
            new("deployed", mission.RegionId, destination);
    }
}
