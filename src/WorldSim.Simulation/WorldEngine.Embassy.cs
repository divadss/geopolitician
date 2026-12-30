using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Extending a personal deadline must update both copies of a live
    // proposal, or a later reply would be rejected as a stale counteroffer.
    private static (WorldState World, CabinetPlan Plan) ExtendCabinetReplies(WorldState world, string id, CabinetPlan plan, int days)
    {
        foreach (var request in plan.Dilemmas)
        {
            if (request.Result != null || request.Choice != null || request.Due <= world.Date) continue;
            var revised = LimitDate(request.On, days);
            if (revised > request.Due)
                plan = plan with { Dilemmas = plan.Dilemmas.Replace(request, request with { Due = revised }) };
        }
        foreach (var note in plan.Letters)
        {
            if (note.Recipient != id || note.Reply != null || note.Expires <= world.Date ||
                world.PlayerStates!.Find(note.Sender) is not { Office.Continuity: { } copy } other ||
                !copy.Letters.Contains(note)) continue;
            var revised = note with { Expires = LimitDate(note.On, days) };
            if (revised.Expires <= note.Expires) continue;
            plan = plan with { Letters = plan.Letters.Replace(note, revised) };
            world = StorePlan(world, other, copy with { Letters = copy.Letters.Replace(note, revised) });
        }
        foreach (var accord in plan.Accords)
        {
            if (accord.Proposer == id || accord.Status != "pending" || accord.Due <= world.Date) continue;
            var revised = accord with { Due = LimitDate(accord.Offered, days) };
            if (revised.Due <= accord.Due) continue;
            if (accord.OtherMandate != null)
            {
                if (world.PlayerStates!.Find(accord.Proposer) is not { Office.Continuity: { } copy } other ||
                    !copy.Accords.Contains(accord)) continue;
                world = StorePlan(world, other, copy with { Accords = copy.Accords.Replace(accord, revised) });
            }
            plan = plan with { Accords = plan.Accords.Replace(accord, revised) };
        }
        return (world, plan);
    }

    // Private correspondence is deliberately separate from a ratified international
    // agreement. Accepting a letter cannot move funds or create a casus belli.
    private (WorldState World, StateReceipt Receipt) Embassy(WorldState world, PlayerState player,
        PlayerOrder order, CabinetPlan plan)
    {
        var request = order.Cabinet!;
        var on = world.Date;
        var response = request.Kind == "reply";
        var prior = response ? plan.Letters.FirstOrDefault(x => x.Id == request.Item && x.Recipient == player.Id &&
            x.Expires > on && x.Reply == null) : null;
        var partner = response ? prior?.Sender : request.Partner;
        if (partner == null || partner == player.Id || world.PlayerStates!.Find(partner) is not
            { InOffice: true, HasExecutive: true, Office: { } otherOffice } other ||
            !response && (request.Key is not ("note" or "investment" or "energy" or "aid" or "summit" or "ultimatum" or
                "mediation" or "protest" or "alliance") || string.IsNullOrWhiteSpace(request.Message) ||
                request.Message.Any(c => char.IsControl(c) && c is not ('\n' or '\r')) ||
                plan.Letters.Any(x => x.On == on && x.Recipient == partner) ||
                plan.Letters.Count(x => x.Sender == player.Id && x.Reply == null) >= 8 ||
                player.Diplomacy?.Active("embassy", partner, on) != true &&
                other.Diplomacy?.Active("embassy", player.Id, on) != true))
            throw BadInstruction();
        var recipient = InstructionsFor(world, other, world.Countries[_countryIndex[partner]]);
        EmbassyNote letter;
        if (prior != null)
        {
            if (request.Mode is not ("accept" or "decline" or "counter") || !recipient.Letters.Contains(prior))
                throw BadInstruction();
            letter = prior with { Reply = request.Mode };
            plan = plan with { Letters = plan.Letters.Replace(prior, letter) };
            recipient = recipient with { Letters = recipient.Letters.Replace(prior, letter) };
        }
        else
        {
            letter = new(order.Id, on, player.Id, partner, request.Key!, request.Message!.Trim(),
                LimitDate(on, ResponseDays(otherOffice)), Confidential: request.Mode == "secret");
            plan = Append(plan);
            recipient = Append(recipient);
        }
        var result = letter.Reply ?? "sent";
        plan = Logged(plan, new(on, letter.Topic, "letter", result, Subject: partner));
        recipient = Logged(recipient, new(on, letter.Topic, "letter", letter.Reply ?? "received", Subject: player.Id));
        world = StorePlan(world, other, recipient);
        world = StorePlan(world, player, plan);
        return (world with { Revision = world.Revision + 1, Events = [] },
            new(order.Id, player.Id, order.Action, on, result, "letter", order.Mandate, prior == null ? letter.Expires : null));

        CabinetPlan Append(CabinetPlan current)
        {
            var notes = current.Letters;
            if (notes.Any(n => n.Id == letter.Id)) throw BadInstruction();
            if (notes.Length >= 32)
            {
                var old = notes.FirstOrDefault(x => x.Reply != null) ?? throw BadInstruction();
                notes = notes.Remove(old);
            }
            return current with { Letters = notes.Add(letter) };
        }
    }
}
