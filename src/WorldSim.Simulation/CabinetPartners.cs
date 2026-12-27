using WorldSim.Core;

namespace WorldSim.Simulation;

internal static partial class PoliticalBallots
{
    // Use the ordinary floor model for the cost of dissent on a bill.
    // These are prospective risks, never extra votes on investiture.
    internal static double Dissent(double cohesion, double margin) =>
        Math.Clamp((100 - cohesion) * .002 + Math.Max(0, 16 - Math.Abs(margin)) * .008, 0, .35);

    private static bool Comfortable(PoliticalParty leader, int seats, int majority) =>
        Math.Round(seats * (1 - Dissent(leader.Cohesion, 16))) >= majority;

    private static bool WillStay(PartySystem? history, PoliticalParty first, PoliticalParty second, bool ticket)
    {
        if (PoliticalDirection.Incompatible(first, second) || Math.Abs(first.Program.Liberties - second.Program.Liberties) > 42)
            return false;
        var link = history?.Relation(first.Id, second.Id);
        var trust = link?.Trust ?? 50;
        var rivalry = link?.Rivalry ?? 0;
        if (trust < (ticket ? 40 : 55) || rivalry >= (ticket ? 50 : 35)) return false;
        return first.Program.Distance(second.Program) + .18 * rivalry - .16 * (trust - 50) <= (ticket ? 25 : 19);
    }

    // A group that contested seats together can have a majority even
    // when no member does. A close former partner can also be worth
    // retaining against defections or a hostile second chamber.
    private static string[]? Partners(PoliticalLife life, AssemblyState house, string[] ranked,
        Dictionary<string, PoliticalParty> parties, string? winner, int majority, bool caretaker, out int votes)
    {
        votes = 0;
        var history = life.PartiesDetail;
        var cabinet = house.Cabinet;
        var stable = winner != null && !caretaker && cabinet is { Count: > 1 } && cabinet.Contains(winner) &&
            history?.Pact is { Disputes: < 3, Budget: not "Provisional" };
        var upper = life.System.UpperSeats > 0 && !ReferenceEquals(house.Seats, life.Senate) ? life.Senate : null;
        foreach (var id in ranked)
        {
            if (winner != null && id != winner) continue;
            var lead = parties[id];
            var bloc = lead.Organization?.Bloc;
            if (bloc == null && !stable) continue;
            var own = house.Seats[id];
            var senate = upper?.GetValueOrDefault(id) ?? 0;
            var secured = Comfortable(lead, own, majority);
            List<string>? members = null;
            // A joint candidacy is a stronger signal than a previous
            // coalition. The latter must not crowd out its new partners.
            var pledged = own;
            for (var pass = bloc == null ? 1 : 0; pass <= (stable ? 1 : 0); pass++)
            {
                foreach (var other in ranked)
                {
                    if (other == id) continue;
                    var partner = parties[other];
                    var ticket = ElectoralAlliances.Allied(lead, partner);
                    if (ticket != (pass == 0)) continue;
                    var additional = upper?.GetValueOrDefault(other) ?? 0;
                    if (!ticket && (!cabinet!.Contains(other) ||
                        secured && (additional == 0 || senate * 2 > life.System.UpperSeats))) continue;
                    if (ticket && cabinet?.Contains(id) == true && cabinet.Contains(other) &&
                        history?.Pact.Disputes >= 4) continue;
                    if (!WillStay(history, lead, partner, ticket)) continue;
                    var accepted = true;
                    if (members != null)
                        for (var i = 1; i < members.Count; i++)
                        {
                            var present = parties[members[i]];
                            if (!WillStay(history, present, partner, ElectoralAlliances.Allied(present, partner)))
                            {
                                accepted = false;
                                break;
                            }
                        }
                    if (!accepted) continue;
                    members ??= [id];
                    members.Add(other);
                    pledged += house.Seats[other];
                    senate += additional;
                    secured = Comfortable(lead, pledged, majority);
                }
            }
            if (members == null || pledged < majority) continue;
            votes = pledged;
            return [.. members];
        }
        return null;
    }
}
