using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class PeaceNegotiations
{
    public static WorldState Order(WorldState world, WorldCommand command)
    {
        if (world.Security is not { } security || command.Peace is not { } order)
            throw new InvalidOperationException("No territorial negotiation is available for this world.");
        if (world.Revision != order.ExpectedRevision)
            throw new InvalidOperationException("The world has changed. Review the current territorial proposal.");
        var occupation = (security.Occupations ?? []).FirstOrDefault(item => item.RegionId == order.RegionId);
        if (occupation is null || !occupation.CanNegotiate(security))
            throw new InvalidOperationException("This region no longer has an open territorial negotiation.");
        if (order.CountryId != occupation.Sovereign && order.CountryId != occupation.Controller)
            throw new InvalidOperationException("Only a party to the occupation can negotiate control of the region.");
        var counterpart = order.CountryId == occupation.Sovereign ? occupation.Controller : occupation.Sovereign;
        if (world.Countries.Any(item => (item.Id == order.CountryId || item.Id == counterpart) && item.Institutions is { HasState: false }))
            throw new InvalidOperationException("Both parties need a government able to negotiate.");

        var offers = (security.TerritorialOffers ?? []).ToBuilder();
        var current = offers.LastOrDefault(item => item.BattleId == occupation.BattleId && item.SettledOn is null);
        WorldEvent entry;
        if (command.Kind == "peace-propose" && order.Term is { } term)
        {
            if (current is { Accepted: true } or { CanRespond: true })
                throw new InvalidOperationException("This region already has a pending or accepted territorial proposal.");
            var offer = new TerritorialOffer(command.Id, occupation.BattleId, occupation.RegionId, order.CountryId,
                counterpart, term, world.Date);
            offers.Add(offer);
            var wording = term switch
            {
                TerritorialTerm.Cede => "The proposal would transfer sovereignty and fiscal authority under the peace agreement.",
                TerritorialTerm.CivilAdministration => "The proposal would establish civil administration under the occupying state at peace.",
                _ => "The proposal would return regional control to the sovereign state at peace."
            };
            entry = new(offer.EventId, command.Kind, world.Date, order.CountryId, order.RegionId,
                "Territorial clause proposed", wording, null);
        }
        else if (command.Kind is "peace-accept" or "peace-decline")
        {
            if (current is not { CanRespond: true } || current.Id != order.OfferId || current.Recipient != order.CountryId)
                throw new InvalidOperationException("The recipient must respond to the pending territorial proposal.");
            var accepted = command.Kind == "peace-accept";
            var responseId = $"peace-response-{command.Id:N}";
            offers[offers.IndexOf(current)] = current with { Accepted = accepted, RespondedOn = world.Date, ResponseEventId = responseId };
            entry = new(responseId, command.Kind, world.Date, order.CountryId, order.RegionId,
                accepted ? "Territorial clause accepted" : "Territorial clause declined",
                accepted ? "Both parties have agreed on the clause for a future peace agreement."
                    : "Either party can make a new proposal.", current.EventId);
        }

        else throw new InvalidOperationException("Unknown territorial negotiation order.");

        return world with
        {
            Revision = checked(world.Revision + 1),
            Security = security with { TerritorialOffers = offers.ToImmutable() },
            Events = [entry]
        };
    }
}
