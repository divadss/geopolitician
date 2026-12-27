using WorldSim.Core;

namespace WorldSim.Simulation;

internal readonly record struct AirLeg(double Km, bool Cargo)
{
    internal int Capacity(TransportFleet fleet) => fleet.Capacity(Km, Cargo);
}

// Each owner's crews, tankers and rotations stay with that owner's aircraft.
// A slot is one short-haul passenger equivalent, not necessarily one unit of cargo.
internal sealed class AirliftPool
{
    private struct Carrier
    {
        internal readonly TransportFleet Fleet;
        internal readonly string? Owner;
        internal readonly bool Paid;
        internal readonly int Seats, Rotations;
        internal int Free;

        internal Carrier(TransportFleet fleet, string? owner, bool paid, int occupied)
        {
            Fleet = fleet;
            Owner = owner;
            Paid = paid;
            Seats = fleet.Seats;
            Rotations = Math.Max(0, 6 * Seats - occupied);
            Free = Math.Min(Seats, Rotations);
        }
    }

    private readonly Carrier[] carriers;
    internal int Seats { get; }
    internal int Rotations { get; }
    private int available;

    internal AirliftPool(TransportFleet local, IReadOnlyList<JointLogistics.Charter> leases, int occupied)
    {
        carriers = new Carrier[leases.Count + 1];
        var index = 0;
        // Use the allies' already earmarked lift and our own before paying for a charter.
        for (var i = 0; i < leases.Count; i++)
            if (!leases[i].Paid) carriers[index++] = new(leases[i].Aircraft, leases[i].Provider, false, 0);
        carriers[index++] = new(local, null, false, occupied);
        for (var i = 0; i < leases.Count; i++)
            if (leases[i].Paid) carriers[index++] = new(leases[i].Aircraft, leases[i].Provider, true, 0);
        foreach (ref readonly var carrier in carriers.AsSpan())
        {
            Seats += carrier.Seats;
            Rotations += carrier.Rotations;
        }
        available = Rotations;
    }

    internal bool CanReach(AirLeg leg)
    {
        foreach (ref readonly var carrier in carriers.AsSpan())
            if (carrier.Seats > 0 && leg.Capacity(carrier.Fleet) > 0) return true;
        return false;
    }

    // Standing supply lines consume a share of the whole rotation budget.
    // Only usable rotations contribute payload, even when a short-haul ally is idle.
    internal double Cost(AirLeg leg)
    {
        if (Rotations == 0) return double.PositiveInfinity;
        if (carriers.Length == 1) return carriers[0].Fleet.Cost(leg.Km, leg.Cargo);
        double payload = 0;
        foreach (ref readonly var carrier in carriers.AsSpan())
            if (carrier.Rotations > 0)
                payload += leg.Capacity(carrier.Fleet) * (double)carrier.Rotations / carrier.Seats;
        return payload > 0 ? Rotations / payload : double.PositiveInfinity;
    }

    internal void ReserveSupply(int slots) => available = Math.Max(0, available - slots);

    internal int Room(AirLeg leg) => Allocate(leg, null, null).Served;

    internal (ReturnLift? Domestic, int PaidSlots) Book(AirLeg leg, ReturnLift lift, JointLogistics registry)
    {
        var result = Allocate(leg, lift, registry);
        System.Diagnostics.Debug.Assert(result.Served == lift.Seats + lift.Freight);
        return (result.Domestic, result.PaidSlots);
    }

    // Preview and booking must round in the same direction, separately per carrier.
    private (int Served, ReturnLift? Domestic, int PaidSlots) Allocate(AirLeg leg, ReturnLift? lift, JointLogistics? registry)
    {
        var demand = lift == null ? int.MaxValue : lift.Seats + lift.Freight;
        var remaining = available;
        var served = 0;
        var paid = 0;
        ReturnLift? domestic = null;
        foreach (ref var carrier in carriers.AsSpan())
        {
            if (remaining == 0 || served == demand) break;
            var free = Math.Min(remaining, carrier.Free);
            if (free == 0) continue;
            var capacity = leg.Capacity(carrier.Fleet);
            var take = (int)Math.Min(demand - served, (long)free * capacity / carrier.Seats);
            if (take == 0) continue;
            var slots = (int)(((long)take * carrier.Seats + capacity - 1) / capacity);
            if (lift != null)
            {
                var passengers = Math.Min(take, Math.Max(0, lift.Seats - served));
                var portion = lift with { Seats = passengers, Freight = take - passengers, AircraftSlots = slots };
                if (carrier.Owner == null) domestic = portion;
                else registry!.Book(carrier.Owner, portion);
                if (carrier.Paid) paid += slots;
                carrier.Free -= slots;
            }
            remaining -= slots;
            served += take;
        }
        if (lift != null) available = remaining;
        return (served, domestic, paid);
    }
}
