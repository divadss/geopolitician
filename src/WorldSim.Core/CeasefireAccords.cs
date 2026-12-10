namespace WorldSim.Core;

public sealed record CeasefireOrder(string CountryId, string DisputeId, long ExpectedRevision,
    int? Days = null, Guid? OfferId = null, string? RegionId = null)
{
    public static bool IsDuration(int? days) => days is 7 or 14 or 30;
}

public sealed record CeasefireOffer(Guid Id, string DisputeId, DateOnly WarSince, string Proposer,
    string Recipient, int Days, DateOnly ProposedOn, DateOnly RespondBy, DateOnly? RespondedOn = null,
    bool? Accepted = null, DateOnly? StartsOn = null, DateOnly? EndsOn = null,
    DateOnly? ImplementedOn = null, DateOnly? VoidedOn = null, string? ResponseEventId = null, string? RegionId = null)
{
    public string EventId => $"ceasefire-offer-{Id:N}";

    public bool CanRespond(DateOnly date) => RespondedOn is null && VoidedOn is null && date < RespondBy;

    public bool IsFor(DisputeState dispute) => DisputeId == dispute.Id && WarSince == dispute.WarSince;

    public string StatusOn(DateOnly date) => VoidedOn is not null ? "Closed" : Accepted switch
    {
        false => "Declined",
        true when ImplementedOn is null => "Accepted",
        true when date < EndsOn => "In effect",
        true => "Ended",
        _ => CanRespond(date) ? "Awaiting response" : "Expired"
    };
}

public static class CeasefireAccords
{
    public static bool CanNegotiate(DisputeState dispute, IEnumerable<CountryState> countries) =>
        dispute is { WarSince: not null, PeaceOn: null, DomesticOpposition: null } &&
        dispute.Battles.Any(battle => battle.ClosedOn is null) &&
        countries.Count(item => (item.Id == dispute.SideA || item.Id == dispute.SideB) && item.Institutions?.HasState != false) == 2;

    public static bool AppliesTo(BattleState battle, string? regionId) =>
        battle.ClosedOn is null && (regionId is null || battle.RegionId == regionId);

    public static bool CanPropose(IEnumerable<CeasefireOffer> offers, DisputeState dispute, DateOnly date, string? regionId = null) =>
        date.DayNumber <= DateOnly.MaxValue.DayNumber - 31 &&
        dispute.Battles.Any(battle => AppliesTo(battle, regionId)) &&
        !offers.Any(offer => offer.IsFor(dispute) && (regionId is null || offer.RegionId is null || offer.RegionId == regionId) &&
            (offer.CanRespond(date) || offer is { Accepted: true, ImplementedOn: null, VoidedOn: null }));
}
