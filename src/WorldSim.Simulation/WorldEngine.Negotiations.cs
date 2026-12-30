using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static bool RepeatedFailure(CabinetPlan plan, string issue, string method, DateOnly on) =>
        plan.Experience.Any(e => e.Issue == issue && e.Approach == method && e.Failures >= e.Successes + 2 &&
            on.DayNumber - e.Last.DayNumber < 180);

    private bool ReadPartner(WorldState world, string id, string peer) =>
        _countryIndex.ContainsKey(peer) && CivilPartner(world, id, peer);

    private BargainingMandate? ReadBargaining(WorldState world, string id, CabinetCommand cmd)
    {
        if (cmd.Mode == "off") return null;
        if (cmd.Amount is < 0 or > 10 || cmd.Threshold is < 0 or > 10 || cmd.Priority is < 1 or > 3 ||
            cmd.Area is not ("none" or "leave" or "levy" or "hours") || cmd.Days is not (184 or 365 or 730) ||
            cmd.Terms is not { Minimum: >= 0 and <= 10, Penalty: >= 0 and <= 10 } limits ||
            limits.Minimum > limits.Penalty || cmd.Amount == 0 && limits.Minimum == 0 ||
            !int.TryParse(cmd.Key, out int months) || months is not (1 or 6 or 12 or 36) ||
            cmd.Partner != null && !ReadPartner(world, id, cmd.Partner)) throw BadInstruction();
        return new(cmd.Amount, cmd.Priority, cmd.Area, cmd.Threshold, limits.Minimum, limits.Penalty,
            months, cmd.Partner, LimitDate(world.Date, cmd.Days));
    }

    private static bool AllowedSettlement(CabinetPlan plan, CountryState country, LabourBranch b,
        string kind, int amount, int years, DateOnly on)
    {
        if (plan.Scheme.Name == "manual" || plan.Until <= on ||
            plan.Bargaining is not { } m || m.Until <= on || m.Years != years || m.Raise < amount ||
            kind != "raise" && kind != m.Alternative ||
            plan.Scheme.Ministries.FirstOrDefault(x => x.Area == "interior") is not { Mode: "auto" or "rules" } ministry ||
            plan.Remit is not { } r || r.Until <= on || !r.Delegated.Contains("strike") ||
            r.Households == 0 || r.EffectiveRisk < 20) return false;
        var charge = IndustrialRelations.Cost(b, kind, amount);
        if (charge == 0) return true;
        var committed = country.PublicAffairs?.Unions.Sum(x => x.Contract?.MonthlyCeiling ?? 0) ?? 0;
        var capacity = (country.PublicAccounts?.Law.Current.Spending ?? 0) / 12;
        return DebtRatio(country) < r.DebtLimit && charge + committed <= OutputOf(country) * m.Spending / 1000 &&
            charge + committed <= capacity * Math.Min(ministry.Ceiling, plan.Scheme.Budget) / 100;
    }

    // A counteroffer never ratifies a treaty. Mirror its terms in both offices.
    private WorldState ScreenInvestment(WorldState world, PlayerState player, PlayerState? other, CabinetAccord offer)
    {
        var office = player.Office!;
        var plan = office.Continuity!;
        var on = world.Date;
        var id = player.Id;
        if (offer is not { Kind: "investment", Status: "pending", Secret: false, Terms: null } ||
            offer.To != id || offer.Proposer != offer.From || plan.Scheme.Name == "manual" || plan.Until <= on ||
            plan.Bargaining is not { InvestmentFloor: > 0 } m || m.Until <= on ||
            offer.Scale > m.ContributionLimit || offer.Months > m.Duration || m.Partner != null && m.Partner != offer.From ||
            !plan.Scheme.Ministries.Any(x => x.Area == "foreign" && x.Mode == "auto") ||
            plan.Log.Any(x => x.Motion == offer.Id && x.Reason == "screen" && x.On >= offer.Offered)) return world;
        var home = _countryIndex[id];
        var away = _countryIndex[offer.From];
        var c = world.Countries[home];
        var scale = Math.Max(m.InvestmentFloor, offer.Scale);
        var contribution = Math.Min(OutputOf(c), OutputOf(world.Countries[away]) *
            world.Currencies[_countryCurrencies[home]].UnitsPerDollar / world.Currencies[_countryCurrencies[away]].UnitsPerDollar) * scale / 1000;
        if (c.Assembly?.Caretaker == true || c.PublicAccounts?.Law.Status == "Shutdown" ||
            plan.Remit is { } r && r.Until > on && DebtRatio(c) >= r.DebtLimit ||
            !(contribution > 0 && contribution <= FreeCash(c, office))) return world;
        var counter = scale > offer.Scale;
        if (counter && (offer.Round != 1 || plan.Accords.Any(a => a.Offered == on && a.Proposer == id))) return world;
        var next = counter ? offer with
        {
            Round = offer.Round + 1,
            Proposer = id,
            Scale = scale,
            Offered = on,
            Due = LimitDate(on, other == null ? 14 : ResponseDays(other.Office!))
        } : offer;
        if (counter)
        {
            plan = RecordAccord(plan, offer, next, id, on);
            if (other != null) world = StorePlan(world, other, RecordAccord(other.Office!.Continuity!, offer, next, other.Id, on));
        }
        return StorePlan(world, player, Logged(plan, new(on, "investment", "screen", counter ? "counter" : "qualified",
            Observed: scale, Motion: offer.Id, Subject: offer.From)));
    }

    private static (WorldState World, StateReceipt Receipt) Backchannel(WorldState world, PlayerState player,
        CountryState country, CabinetPlan plan, PlayerOrder order)
    {
        var cmd = order.Cabinet!;
        var on = world.Date;
        var office = player.Office!;
        if (office.Leader.Capital < 8 || country.Assembly is not { Caretaker: false } chamber ||
            cmd.Partner == null || cmd.Partner == office.Party || chamber.Seats.GetValueOrDefault(cmd.Partner) <= 0 ||
            country.Politics?.Parties.Any(p => p.Admitted && p.Id == cmd.Partner) != true ||
            cmd.Area == null || !PlayerAuthority.Chapters.Contains(cmd.Area) ||
            office.Agenda.FirstOrDefault(m => m.Id == cmd.Item && m.Stage == "filed" && m.Authority == "chamber" &&
                m.Review > on && m.Mandate == office.Leader.Mandate) is not { } motion ||
            plan.Civic.Compromises.Any(x => x.Bill == motion.Id && x.Party == cmd.Partner) ||
            plan.Politics.Deals.Any(x => x.Party == cmd.Partner && (x.First == motion.Id || x.Second == motion.Id)) ||
            plan.SideAgreements.Any(x => x.Bill == motion.Id && x.Party == cmd.Partner)) throw BadInstruction();
        var list = plan.SideAgreements;
        if (list.Length >= 12)
        {
            if (list.FirstOrDefault(d => d.Result != null) is not { } closed) throw BadInstruction();
            list = list.Remove(closed);
        }
        var deal = new SideAgreement(motion.Id, cmd.Partner, cmd.Area, on, LimitDate(motion.Review, 184));
        plan = plan with { SideAgreements = list.Add(deal) };
        office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - 8 } };
        return (StorePlan(world with { Revision = world.Revision + 1, Events = [] }, player with { Office = office }, plan),
            new(order.Id, player.Id, order.Action, on, "agreed", "backchannel", order.Mandate, deal.Until));
    }
}
