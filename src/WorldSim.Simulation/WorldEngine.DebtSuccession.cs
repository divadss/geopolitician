using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Match the predecessor's actual cash advance after the fiscal close.
    // Matched-through payments cancel for the intermediary. The debtor's
    // coupon and redemption are already reflected in the settled treasury.
    internal WorldState ServiceInheritedDebt(WorldState opening, WorldState closed)
    {
        if (closed.PlayerStates == null) return closed;
        foreach (var state in closed.PlayerStates.States)
        {
            if (state.DebtHandover is not { } book || book.Settled >= closed.Date ||
                state.Effective >= closed.Date || !book.Claims.Any(c => c.Balance > 0 || c.Advances > 0 || c.Overdue > 0))
                continue;
            var index = _countryIndex[state.Id];
            var parent = _countryIndex[state.Parent];
            var borrower = closed.Countries[index];
            var seller = closed.Countries[parent];
            if (borrower.Budget == null || index >= opening.Countries.Length) continue;
            var conversion = closed.Currencies[_countryCurrencies[parent]].UnitsPerDollar /
                closed.Currencies[_countryCurrencies[index]].UnitsPerDollar;
            var spare = seller.Budget is { PaymentArrears: <= 0 } treasury && seller.Institutions?.HasState == true
                ? Math.Max(0, treasury.Cash - treasury.StabilizationFund) / conversion : 0;
            var prior = opening.PlayerStates?.Find(state.Id)?.Diplomacy?.Treaties ?? [];
            var current = state.Diplomacy?.Treaties ?? [];
            var paid = Math.Max(0, current.Sum(t => t.Credit?.Repaid ?? 0) - prior.Sum(t => t.Credit?.Repaid ?? 0));
            var settled = SuccessionFinance.Close(book, opening.Countries[index], borrower, closed.Date, spare,
                prior.Sum(t => t.Credit?.Outstanding ?? 0), current.Sum(t => t.Credit?.Outstanding ?? 0), paid);
            var net = (settled.Reimbursed - settled.Advanced) * conversion;
            if (net != 0 && seller.Budget != null)
                closed = closed with { Countries = closed.Countries.SetItem(parent, TransferCash(seller, net)) };
            var updated = state with { DebtHandover = settled };
            if ((settled.Advances + settled.Overdue > 1e-8) != (book.Advances + book.Overdue > 1e-8))
            {
                var delay = settled.Advances + settled.Overdue > 1e-8;
                var entry = new WorldEvent($"{state.Id}/service/{closed.Date:yyyyMMdd}", "succession_service",
                    closed.Date, state.Id, state.Region, delay ? "Prodlení s vypořádáním" : "Doplatky vyrovnány",
                    delay ? "Část splatných úroků zůstala k vypořádání. Nové mezivládní úvěry byly pozastaveny." :
                        "Vláda vyrovnala opožděné úroky a náhrady předchozí pokladně.", state.PreviousEvent,
                    PartnerCountryId: state.Parent);
                updated = updated with { PreviousEvent = entry.Id };
                closed = closed with { Events = closed.Events.Add(entry) };
            }
            closed = ReplaceState(closed, updated);
        }
        return closed;
    }

    private WorldState ReviewCreditors(WorldState world, PlayerState player)
    {
        if (player.DebtHandover is not { Settled: not null } book || player.Diplomacy is not { } relations ||
            world.Date.DayNumber - player.Effective.DayNumber < 30) return world;
        var date = world.Date;
        var debtor = world.Countries[_countryIndex[player.Id]];
        var recognition = (double)relations.Positions.Count(p => p.Recognition) / Math.Max(1, relations.Positions.Length);
        var recognized = relations.Positions.Any(p => p.Country == player.Parent && p.Recognition);
        var accounts = debtor.PublicAccounts?.Law;
        var debtRatio = debtor.Debt / Math.Max(1e-8, accounts?.ReferenceOutput ?? 0);
        var distressed = debtor.Budget is not { PaymentArrears: <= 0 } || accounts is not { Status: not "Shutdown" } ||
            player.Late > 0 || book.Advances + book.Overdue > 1e-8;
        var blocked = world.Constitution?.Order?.Status(player.Id)?.Lost != false ||
            world.Security!.Disputes.Any(w => w.Opposes(player.Id, player.Parent));
        var claims = book.Claims;
        int accepted = 0, rejected = 0;
        foreach (var (i, claim) in book.Claims.Index())
        {
            if (claim.Consent == true || claim.Balance <= 0 ||
                claim.Reviewed is { } last && date.DayNumber - last.DayNumber < 180) continue;
            var reason = blocked ? "conflict" : distressed ? "arrears" : debtRatio > 1.15 ? "burden" : null;
            if (reason == null && claim.Creditor is { } id)
            {
                var position = relations.Positions.FirstOrDefault(p => p.Country == id);
                if (position is not { Recognition: true, Settlement: true } || relations.Active("sanctions", id, date))
                    reason = "recognition";
                else if (!_countryIndex.TryGetValue(id, out var lender) || world.PlayerStates!.Protected(id) ||
                    world.Countries[lender] is not { Institutions.HasState: true } creditor ||
                    !TreatyBallots.Decide(creditor, date, "Credit", 64 - 18 * debtRatio +
                        (relations.Active("banking", id, date) ? 10 : 0),
                        creditor.Institutions.Government?.Suspended != true && position.Basis != "war", true).Approved)
                    reason = "ratification";
            }
            else if (reason == null)
            {
                // In the absence of an individual lender, represent a vote of
                // the creditor class. External issues require wider recognition.
                var threshold = claim.Group switch { "domestic" => .25, "fund" => .75, _ => .55 };
                if (!recognized || recognition < threshold) reason = "recognition";
                else if (debtRatio > (claim.Group == "domestic" ? 1 : .85)) reason = "burden";
            }
            var consent = reason == null;
            if (consent) accepted++;
            else if (claim.Reason != reason) rejected++;
            claims = claims.SetItem(i, claim with { Consent = consent, Reason = reason, Reviewed = date });
        }
        if (claims == book.Claims) return world;
        var next = player with { DebtHandover = book with { Claims = claims } };
        if (accepted + rejected == 0) return ReplaceState(world, next);
        var notice = new WorldEvent($"{player.Id}/creditors/{date:yyyyMMdd}", "succession_consent",
            date, player.Id, player.Region, "Převod státního dluhu",
            "Věřitelé schválili převod u " + accepted + " skupin závazků. Odmítli převod u " + rejected + " skupin.",
            player.PreviousEvent, PartnerCountryId: player.Parent);
        return RecordState(world, player, next with { PreviousEvent = notice.Id }, notice);
    }
}
