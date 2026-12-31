using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    internal static FaithLaw SettlementLaw(FaithReport faith, StateCharter charter, DateOnly on)
    {
        var largest = Beliefs.Largest(faith.Shares, true);
        var selected = charter.Religion == "secular" ? null :
            charter.Denomination ?? (largest < Beliefs.None ? Beliefs.Names[largest] : null);
        var law = faith.Law;
        if (selected == law.Established) return law;
        var opposed = selected == null ? faith.Practice / 100 : 1 - Beliefs.Adherents(faith.Shares, selected);
        return law with { Established = selected, Reformed = on, Reaction = Math.Min(40, law.Reaction + 5 + 24 * opposed) };
    }

    private (WorldState World, StateReceipt Receipt) FaithInstruction(WorldState world, PlayerState player,
        CountryState c, CabinetPlan plan, PlayerOrder order)
    {
        if (order.Cabinet is not { Key: { } key, Amount: >= 0 and <= 100 } cmd || c.Faith is not { } faith ||
            c.Institutions is not { HasState: true } institutions || c.Assembly?.Caretaker == true)
            throw BadInstruction();
        var office = player.Office!;
        var charter = player.Charter;
        var law = faith.Law;
        var amount = cmd.Amount;
        var action = key switch { "establish" or "disestablish" => "reform", "faithFunding" => "budget", _ => "plan" };
        var cost = action == "reform" ? 7 : 2;
        if (office.Leader.Capital < cost) throw BadInstruction();
        if (action == "reform")
        {
            if (amount != 0 || key == "disestablish" && (office.Leader.Form == "clerics" ||
                institutions.Government?.Authority == "Theocracy") ||
                key == "establish" && (cmd.Mode == null || !Beliefs.Eligible(cmd.Mode)))
                throw BadInstruction();
            charter = charter with
            {
                Religion = key == "establish" ? "established" : "secular",
                Denomination = key == "establish" ? cmd.Mode : null
            };
            law = SettlementLaw(faith, charter, world.Date);
        }
        else
        {
            law = key switch
            {
                "schools" => law with { Schools = amount },
                "faithFunding" => law with { Funding = amount },
                "freedom" => law with { Freedom = amount },
                "minorityRights" => law with { Protection = amount },
                _ => throw BadInstruction()
            };
            var distance = Math.Abs(law.Schools - faith.Law.Schools) + Math.Abs(law.Funding - faith.Law.Funding) * .3
                + Math.Max(0, faith.Law.Freedom - law.Freedom) + Math.Max(0, faith.Law.Protection - law.Protection);
            if (law == faith.Law || key is "freedom" or "minorityRights" && amount < institutions.Laws.Axes.CivilLiberties - 25 &&
                institutions.Practice.Axes.ExecutiveChecks > 50) throw BadInstruction();
            law = law with { Reaction = Math.Min(40, law.Reaction + .24 * distance), Reformed = world.Date };
        }
        var power = PlayerAuthority.Powers(world, player, c, _scenario).FirstOrDefault(p => p.Id == action);
        if (power is not { Obstacle: null } || law == faith.Law) throw BadInstruction();
        var motion = new OfficialMotion(order.Id, order.Mandate, action, office.Leader.Form, key, amount, false,
            world.Date, world.Date, "filed", power.Authority, power.Sponsor, 0);
        var vote = PlayerAuthority.Decide(player, c, motion);
        if (!vote.Approved || ReturnedByCourt(player, c, motion, vote) ||
            action == "reform" && !Ratifiable(player, c, motion, out _)) throw BadInstruction();
        if (action == "reform")
        {
            var target = law.Established == null ? 79 : 24;
            var rules = institutions.Laws;
            var actual = institutions.Practice;
            institutions = institutions with
            {
                Laws = rules with { Axes = rules.Axes with { Secularity = target } },
                Practice = actual with { Axes = actual.Axes with { Secularity = (target + actual.Axes.Secularity) / 2 } }
            };
        }
        c = c with { Faith = faith with { Law = law }, Institutions = institutions };
        world = world with
        {
            Countries = world.Countries.SetItem(_countryIndex[c.Id], c),
            Revision = world.Revision + 1,
            Events = [new($"{world.Date:yyyyMMdd}/faith/{order.Id:N}", "faith_law", world.Date, c.Id, null,
                "Změna náboženské politiky", key, null)]
        };
        office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - cost } };
        plan = Logged(plan, new(world.Date, key, "faith", "completed", Subject: key));
        return (StorePlan(world, player with
        {
            Office = office,
            Charter = charter,
            OriginalCharter = player.OriginalCharter ?? player.Charter
        }, plan),
            new(order.Id, player.Id, order.Action, world.Date, "completed", key, order.Mandate));
    }
}
