namespace WorldSim.Core;

// A pool is apportioned once. On secession the parent keeps the exact remainder,
// including odd units that cannot be split between two successor forces.
public sealed record GroundMix(int Main, int Light, int Fighting, int Personnel, int Scout,
    int Towed, int SelfPropelled, int Rocket)
{
    internal GroundMix Portion(int tanks, int armor, int guns, bool remainder)
    {
        var t = EquipmentBreakdown.Portion(tanks, [Main, Light], remainder);
        var v = EquipmentBreakdown.Portion(armor, [Fighting, Personnel, Scout], remainder);
        var g = EquipmentBreakdown.Portion(guns, [Towed, SelfPropelled, Rocket], remainder);
        return new(t[0], t[1], v[0], v[1], v[2], g[0], g[1], g[2]);
    }
}

public sealed record FleetMix(int Corvettes, int Frigates, int Destroyers, int Cruisers,
    int Patrol, int Replenishment, int Sweepers, int Landing, int Auxiliary,
    int Diesel, int NuclearAttack, int Strategic, int CoastalSubs, int DeckSlots, int NuclearCarriers)
{
    public static FleetMix Conventional { get; } = new(1, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0);

    // Decks are a separate inventory. Allocate surviving hulls within each pool only.
    public FleetMix Available(int combatants, int support, int subs, bool remainder = false)
    {
        var c = EquipmentBreakdown.Portion(combatants, [Corvettes, Frigates, Destroyers, Cruisers], remainder);
        var a = EquipmentBreakdown.Portion(support, [Patrol, Replenishment, Sweepers, Landing, Auxiliary], remainder);
        var s = EquipmentBreakdown.Portion(subs, [Diesel, NuclearAttack, Strategic, CoastalSubs], remainder);
        return new(c[0], c[1], c[2], c[3], a[0], a[1], a[2], a[3], a[4], s[0], s[1], s[2], s[3],
            DeckSlots, NuclearCarriers);
    }

    internal FleetMix Portion(EquipmentEstimate original, int warships, int surface, int carriers, int subs, bool remainder)
    {
        var decks = EquipmentBreakdown.Portion(carriers, [NuclearCarriers, original.AircraftCarriers - NuclearCarriers], remainder);
        var slots = original.AircraftCarriers == 0 ? 0 : (int)Math.Round((double)DeckSlots * carriers / original.AircraftCarriers);
        return Available(warships - carriers, surface - warships, subs, remainder) with
        {
            NuclearCarriers = decks[0],
            DeckSlots = remainder ? DeckSlots - slots : slots
        };
    }
}
