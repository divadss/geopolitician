using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class CeasefireNegotiations
{
    private const string InEffect = "Negotiated ceasefire in effect";
    private const string Regional = "Negotiated regional ceasefire in effect";

    // Applying a general agreement to today's battles is insufficient. New
    // fronts and offshore campaigns may not have had a battle when it began.
    internal static bool General(DisputeState war, ImmutableArray<CeasefireOffer>? offers, DateOnly date)
    {
        foreach (var offer in offers ?? [])
            if (offer is { RegionId: null, Accepted: true, VoidedOn: null } &&
                offer.ImplementedOn <= date && date < offer.EndsOn && offer.IsFor(war)) return true;
        return false;
    }

    // An unsettled regional truce still requires a renewed mandate. It must
    // not be bypassed by opening another axis against the same opponent.
    internal static bool Between(DisputeState war, string first, string second)
    {
        foreach (var front in war.Battles)
        {
            if (front.ClosedOn != null || front.CeasefireUntil == null) continue;
            var a = front.LocalParties?.SideA ?? war.SideA;
            var b = front.LocalParties?.SideB ?? war.SideB;
            if (a == first && b == second || a == second && b == first) return true;
        }
        return false;
    }

    internal static bool CoversFronts(DisputeState war, string? commander = null)
    {
        var any = false;
        foreach (var front in war.Battles)
        {
            if (front.ClosedOn != null || commander != null && !WarEffort.Commands(war, front, commander)) continue;
            if (front.CeasefireUntil == null) return false;
            any = true;
        }
        return any;
    }

    public static WorldState Order(WorldState world, WorldCommand command)
    {
        if (world.Security is not { } security || command.Ceasefire is not { } order)
            throw new InvalidOperationException("No ceasefire negotiation is available for this world.");
        if (world.Revision != order.ExpectedRevision)
            throw new InvalidOperationException("The world has changed. Review the current ceasefire proposal.");

        if (command.Kind is "conference-propose" or "conference-accept" or "conference-decline")
            return RegionalConferences.Order(world, command);
        var dispute = security.Disputes.FirstOrDefault(item => item.Id == order.DisputeId);
        if (dispute is null || (order.CountryId != dispute.SideA && order.CountryId != dispute.SideB) ||
            !CeasefireAccords.CanNegotiate(dispute, world.Countries))
            throw new InvalidOperationException("Only a party to the current war can negotiate a ceasefire.");

        var offers = security.CeasefireOffers ?? [];
        WorldEvent entry;
        if (command.Kind == "ceasefire-propose" && order.Days is { } days && CeasefireOrder.IsDuration(days))
        {
            if (!CeasefireAccords.CanPropose(offers, dispute, world.Date, order.RegionId))
                throw new InvalidOperationException("Choose an open front with no overlapping unanswered or scheduled ceasefire.");
            var other = order.CountryId == dispute.SideA ? dispute.SideB : dispute.SideA;
            var offer = new CeasefireOffer(command.Id, dispute.Id, dispute.WarSince!.Value, order.CountryId,
                other, days, world.Date, world.Date.AddDays(10), RegionId: order.RegionId);
            offers = offers.Add(offer);
            entry = new(offer.EventId, command.Kind, world.Date, order.CountryId, offer.RegionId, "Ceasefire proposed",
                FormattableString.Invariant($"The offer would suspend the selected contests in {dispute.Name} for {days} days."), null);
        }
        else if (command.Kind is "ceasefire-accept" or "ceasefire-decline")
        {
            var offer = offers.FirstOrDefault(item => item.Id == order.OfferId && item.IsFor(dispute));
            if (offer is null || offer.Recipient != order.CountryId || !offer.CanRespond(world.Date) ||
                !dispute.Battles.Any(battle => CeasefireAccords.AppliesTo(battle, offer.RegionId)))
                throw new InvalidOperationException("The recipient must respond to an open ceasefire proposal.");
            var accepted = command.Kind == "ceasefire-accept";
            if (accepted && world.Date.DayNumber > DateOnly.MaxValue.DayNumber - offer.Days - 1)
                throw new InvalidOperationException("The calendar cannot contain the full ceasefire period.");
            DateOnly? startsOn = accepted ? world.Date.AddDays(1) : null;
            var responseId = $"ceasefire-response-{command.Id:N}";
            offers = offers.Replace(offer, offer with
            {
                Accepted = accepted,
                RespondedOn = world.Date,
                StartsOn = startsOn,
                EndsOn = startsOn?.AddDays(offer.Days),
                ResponseEventId = responseId
            });
            entry = new(responseId, command.Kind, world.Date, order.CountryId, offer.RegionId,
                accepted ? "Ceasefire accepted" : "Ceasefire declined",
                startsOn is { } start ? FormattableString.Invariant($"The agreed ceasefire begins on {start:yyyy-MM-dd}.")
                    : "Either party can make another offer.", offer.EventId);
        }
        else throw new InvalidOperationException("Unknown ceasefire order.");

        return world with
        {
            Revision = checked(world.Revision + 1),
            Security = security with { CeasefireOffers = offers },
            Events = [entry]
        };
    }

    public static (ImmutableArray<DisputeState> Disputes, ImmutableArray<CeasefireOffer>? Offers) Advance(
        ImmutableArray<DisputeState> disputes, ImmutableArray<CeasefireOffer>? offers, Dictionary<string, CountryState> countries,
        DateOnly date, ImmutableArray<WorldEvent>.Builder events)
    {
        if (offers is not { IsEmpty: false } records) return (disputes, offers);
        for (var index = 0; index < records.Length; index++)
        {
            var offer = records[index];
            if (offer.VoidedOn is not null || offer.Accepted == false || offer.EndsOn < date ||
                offer.Accepted is null && offer.RespondBy <= date) continue;
            var dispute = disputes.FirstOrDefault(offer.IsFor);
            if (offer.ImplementedOn is not null)
            {
                if (offer.EndsOn == date && dispute is { PeaceOn: null })
                {
                    if (dispute.Decision is InEffect or Regional &&
                        !records.Any(item => item.IsFor(dispute) && item.ImplementedOn is not null && item.EndsOn > date))
                        disputes = disputes.Replace(dispute, dispute with { Decision = "Agreed ceasefire term ended" });
                    events.Add(new($"ceasefire-ended-{offer.Id:N}", "ceasefire_term_ended", date, offer.Proposer, offer.RegionId,
                        "Agreed ceasefire term ends", "Any resumption remains subject to government mandates.", $"ceasefire-effective-{offer.Id:N}"));
                }
                continue;
            }
            if (dispute is null || !CeasefireAccords.CanNegotiate(dispute, countries.Values) ||
                !dispute.Battles.Any(battle => CeasefireAccords.AppliesTo(battle, offer.RegionId)))
            {
                records = records.SetItem(index, offer with { VoidedOn = date });
                continue;
            }
            if (offer.StartsOn is not { } starts || offer.EndsOn is not { } ends || date < starts || date >= ends) continue;

            var battles = dispute.Battles.Select(battle => CeasefireAccords.AppliesTo(battle, offer.RegionId) ? battle with
            {
                CeasefireUntil = battle.CeasefireUntil > ends ? battle.CeasefireUntil : ends,
                RecentScores = [],
                CandidateSide = 0,
                LeadingStreak = 0,
                Suspended = false
            } : battle).ToImmutableArray();
            var revised = dispute with
            {
                Battles = battles,
                Decision = battles.All(battle => battle.ClosedOn is not null || battle.CeasefireUntil > date) ? InEffect : Regional
            };
            disputes = disputes.Replace(dispute, revised);
            records = records.SetItem(index, offer with { ImplementedOn = date });
            events.Add(new($"ceasefire-effective-{offer.Id:N}", "ceasefire_effective", date, offer.Proposer, offer.RegionId,
                "Negotiated ceasefire begins", FormattableString.Invariant($"{dispute.Name}: the selected contests are suspended until {ends:yyyy-MM-dd}."),
                offer.ResponseEventId));
        }
        return (disputes, records);
    }
}
