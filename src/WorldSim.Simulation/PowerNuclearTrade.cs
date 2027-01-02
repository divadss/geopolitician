using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PowerMarket
{
    // Toll fabrication. The utility owns the feedstock throughout. A foreign delivery
    // consumes both the buyer's pending feed and the supplier's spare processing slots.
    private void SettleFuel(Dictionary<string, Book> books, WorldState world, DateOnly month, IReadOnlySet<string> wars)
    {
        var active = books.Values.Where(b => b.Plants[3].Capacity > 0 || b.Nuclear.Fuel.Pending > 0 ||
            b.Nuclear.Fuel.Closing > 0 || b.Nuclear.Fuel.Contract != null || b.Nuclear.Fuel.Used > 0).ToArray();
        if (active.Length == 0) return;
        var spare = new Dictionary<string, double>();
        foreach (var b in active)
        {
            var n = b.Nuclear;
            var fuel = n.Fuel;
            var capacity = b.Plants[3].Capacity;
            var uranium = world.Countries[b.Index].Progress?.Minerals.FirstOrDefault(m => m.Mineral == "Uranium");
            // Standalone energy tests have no mineral ledger. Use an external feed
            // only in those isolated balances. Never refill a depleted live account.
            var feed = uranium == null ? (world.Countries[b.Index].Progress == null && b.Old != null ? fuel.Used : 0) :
                (Math.Max(0, uranium.Used - (uranium.Processing?.DefenceDelivered ?? 0)) +
                 (b.Old?.Nuclear?.ReleasedTonnes ?? 0)) / CivilTonnesPerTwh;
            var pending = fuel.Pending + feed;
            var limit = capacity * Math.Clamp(.35 + .7 * n.Expertise + .45 * n.Staffing, 0, 1.5) * b.Finance;
            // Specialised services have high fixed costs. Small utilities usually
            // pool orders with foreign operators even in well-educated countries.
            var scale = Math.Min(1, .12 + .88 * Math.Pow(capacity / 12, .75));
            limit *= scale;
            var domestic = Math.Min(pending, limit);
            if (n.Expertise >= .72 && n.Staffing >= .65 && limit > domestic) spare[b.Id] = limit - domestic;
            b.Nuclear = n with
            {
                Fuel = fuel with
                {
                    Feed = feed,
                    Processed = domestic,
                    Imports = 0,
                    Exports = 0,
                    SalesUsd = 0,
                    Pending = pending - domestic,
                    Closing = fuel.Closing + domestic,
                    Contract = fuel.Contract is { Remaining: > 1 } deal ?
                        deal with { Remaining = deal.Remaining - 1, Delivered = 0 } : null
                }
            };
        }

        var bans = EnergyRestrictions(world, month);
        var restrictions = world.Security?.NuclearAffairs?.SafetyRestrictions;
        double Access(string supplier, Book buyer)
        {
            if (supplier == buyer.Id || wars.Contains(BilateralDiplomacy.Key(supplier, buyer.Id))) return 0;
            var restricted = Math.Max(bans.GetValueOrDefault((supplier, buyer.Id)), bans.GetValueOrDefault((buyer.Id, supplier)));
            var scrutiny = world.Security?.NuclearAffairs?.Countries.GetValueOrDefault(buyer.Id)?.Programme?.Scrutiny ?? 0;
            // Restrict commercial services, retaining access for safe operations.
            if (restrictions?.Any(r => r.Country == supplier && r.Since <= month && month < r.Until) == true)
                restricted = Math.Max(.5, restricted);
            return (1 - restricted) * (1 - .5 * scrutiny) * TradeAccess.Fraction(supplier, buyer.Id, month, TradeSector.Energy, world.Security);
        }

        // Clear firm commitments before allocating new contracts. Keep blocked orders on the books.
        foreach (var buyer in active.OrderByDescending(x => x.Nuclear.Fuel.Contract != null)
            .ThenBy(x => x.Nuclear.Fuel.Closing / Math.Max(.001, x.Plants[3].Capacity)))
        {
            var fuel = buyer.Nuclear.Fuel;
            if (fuel.Pending <= 1e-10 || buyer.Plants[3].Capacity <= 0) continue;
            var contract = fuel.Contract;
            // Under two months of cover the utility can renegotiate a failing
            // contract. A replacement still needs real spare capacity and access.
            if (contract != null && fuel.Closing < 2 * buyer.Plants[3].Capacity &&
                Math.Min(spare.GetValueOrDefault(contract.Supplier), contract.Volume *
                    Access(contract.Supplier, buyer) * buyer.Finance) < .8 * fuel.Pending)
                contract = null;
            if (contract == null)
            {
                // No eligible supplier leaves the order pending. MaxBy throws
                // for an empty sequence of non-nullable key/value pairs.
                KeyValuePair<string, double> best = default;
                var score = 0d;
                foreach (var offer in spare)
                {
                    if (offer.Value <= 0) continue;
                    var accessible = offer.Value * Access(offer.Key, buyer);
                    if (accessible <= score) continue;
                    best = offer;
                    score = accessible;
                }
                if (best.Key == null) continue;
                var volume = Math.Min(best.Value, Math.Max(.08 * buyer.Plants[3].Capacity,
                    Math.Min(1.5 * buyer.Plants[3].Capacity, 1.15 * fuel.Pending)));
                var price = 3.2 + 1.8 * (1 - books[best.Key].Nuclear.Expertise);
                contract = new(best.Key, 60, volume, 0, price);
            }
            if (!books.TryGetValue(contract.Supplier, out var seller) || seller == buyer)
            {
                buyer.Nuclear = buyer.Nuclear with { Fuel = fuel with { Contract = null } };
                continue;
            }
            var available = spare.GetValueOrDefault(seller.Id);
            var delivered = Math.Min(Math.Min(fuel.Pending, available), contract.Volume * Access(seller.Id, buyer) * buyer.Finance);
            spare[seller.Id] = available - delivered;
            var payment = delivered * contract.Price;
            var production = seller.Nuclear.Fuel;
            seller.Nuclear = seller.Nuclear with
            {
                Fuel = production with
                {
                    Processed = production.Processed + delivered,
                    Exports = production.Exports + delivered,
                    SalesUsd = production.SalesUsd + payment
                }
            };
            buyer.Nuclear = buyer.Nuclear with
            {
                Fuel = fuel with
                {
                    Contract = contract with { Delivered = delivered },
                    Imports = delivered,
                    Closing = fuel.Closing + delivered,
                    Pending = fuel.Pending - delivered
                }
            };
            buyer.Plants[3] = buyer.Plants[3] with { Cost = buyer.Plants[3].Cost + payment / buyer.Plants[3].Capacity };
        }
    }
}
