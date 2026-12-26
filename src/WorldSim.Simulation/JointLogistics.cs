using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

// Allocate against the morning roster before either country dispatches.
// Rotations are charged back to the owner even when the agreement ends.
internal sealed class JointLogistics
{
    internal sealed record Charter(string Provider, TransportFleet Aircraft, bool Paid);
    private readonly Dictionary<string, List<Charter>> leases = [];
    private readonly Dictionary<string, TransportFleet> retained = [];
    private readonly Dictionary<string, List<ReturnLift>> booked = [];

    internal static TransportFleet Scale(TransportFleet fleet, double share) =>
        new(fleet.Light * share, fleet.Tactical * share, fleet.Heavy * share, fleet.Oversize * share, fleet.Refuel);

    internal static TransportFleet Combine(TransportFleet own, TransportFleet lease) =>
        new(own.Light + lease.Light, own.Tactical + lease.Tactical, own.Heavy + lease.Heavy, own.Oversize + lease.Oversize,
            own.Heavy + own.Oversize == 0 ? lease.Refuel :
            lease.Heavy + lease.Oversize == 0 ? own.Refuel : Math.Min(own.Refuel, lease.Refuel));

    internal void Allocate(OverseasCalendar calendar, MovementDay day, IEnumerable<DisputeState> wars,
        Dictionary<string, DefenseState> forces)
    {
        var requests = new Dictionary<string, HashSet<string>>();
        foreach (var w in wars.Where(w => !WarStrategyCalendar.Paused(w) &&
            !CeasefireNegotiations.General(w, day.Security.CeasefireOffers, day.Date)))
            foreach (var side in new[] { w.SideA, w.SideB })
            {
                var members = w.Members().Where(m => m.Ally == side && m.On <= day.Date).Select(m => m.CountryId).Append(side)
                    .Concat(CampaignViability.Partners(w, side)).Distinct().Where(forces.ContainsKey).ToArray();
                if (members.Length < 2) continue;
                foreach (var id in members)
                {
                    if (CampaignViability.GroundClosed(w, id) || forces[id].Governance?.CanAuthorize == false) continue;
                    if (!(w.Initiator == id && w.Chronicle?.Operation?.IdleDays >= 7) &&
                        forces[id].Deployment?.Theatres.Any(t => t.War == ForcePlanning.Key(w) &&
                            (t.Waiting > 0 || t.Order?.BlockedDays >= 7)) != true) continue;
                    if (!requests.TryGetValue(id, out var peers)) requests[id] = peers = [];
                    peers.UnionWith(members);
                }
            }
        var fleets = requests.Values.SelectMany(x => x).Distinct().ToDictionary(x => x, x => calendar.Aircraft(forces[x], day.Date, day));
        // Offer spare slots once per provider. A debtor cannot re-lend hired lift.
        foreach (var (host, fleet) in fleets.OrderByDescending(x => x.Value.Seats).ThenBy(x => x.Key, StringComparer.Ordinal))
        {
            var owner = forces[host];
            if (owner.Governance?.CanAuthorize == false || fleet.Seats < 10 || leases.ContainsKey(host)) continue;
            var busy = (owner.ReturningLift ?? []).Where(l => l.Mode == "airport" && l.Available > day.Date)
                .Sum(l => l.AircraftSlots ?? (l.Seats + l.Freight));
            var spare = Math.Min(.2, Math.Max(0, fleet.Seats - busy) / (double)fleet.Seats);
            if (spare * fleet.Seats < 1) continue;
            var candidates = requests.Where(x => x.Value.Contains(host) && fleets[x.Key].Seats < fleet.Seats &&
                !retained.ContainsKey(x.Key) && day.Permission(x.Key, host, false, null) != null)
                .Select(x => x.Key).Order(StringComparer.Ordinal).ToArray();
            var loaned = 0d;
            foreach (var guest in candidates)
            {
                var allied = day.Security.DefensePacts?.Any(p => p.DissolvedOn == null && p.Since <= day.Date &&
                    p.Members.Contains(guest) && p.Members.Contains(host)) == true;
                if (!allied && forces[guest].ApprovedMonthlyBudget is not > 0) continue;
                var share = Math.Min(allied ? .2 : .1, spare / candidates.Length);
                var offer = Scale(fleet, share);
                if (offer.Seats == 0) continue;
                loaned += share;
                if (!leases.TryGetValue(guest, out var list)) leases[guest] = list = [];
                list.Add(new(host, offer, !allied));
            }
            if (loaned > 0) retained[host] = Scale(fleet, 1 - loaned);
        }
    }

    internal TransportFleet Own(string id, TransportFleet fleet) => retained.GetValueOrDefault(id, fleet);
    internal IReadOnlyList<Charter> Leases(string id) => leases.GetValueOrDefault(id) ?? [];
    internal void Book(string owner, ReturnLift lift)
    {
        if (!booked.TryGetValue(owner, out var list)) booked[owner] = list = [];
        list.Add(lift);
    }

    internal ImmutableArray<DefenseState> Settle(ImmutableArray<DefenseState> forces) => booked.Count == 0 ? forces :
        [.. forces.Select(f => booked.TryGetValue(f.CountryId, out var list)
            ? f with { ReturningLift = [.. f.ReturningLift ?? [], .. list] } : f)];
}
