using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private (WorldState World, StateReceipt Receipt) LanguageInstruction(WorldState world, PlayerState player,
        CountryState c, CabinetPlan plan, PlayerOrder order)
    {
        if (order.Cabinet is not { Key: { } key, Amount: >= 0 and <= 100 } cmd || c.Communities is not { } groups ||
            c.Institutions is not { HasState: true } institutions || c.Assembly?.Caretaker == true)
            throw BadInstruction();
        var office = player.Office!;
        var charter = player.Charter;
        var prior = groups.Law;
        var reform = key is "single" or "multiple";
        var action = reform ? "reform" : "plan";
        var cost = reform ? 7 : 2;
        if (office.Leader.Capital < cost || reform && cmd.Amount != 0 || cmd.Mode != null) throw BadInstruction();
        var law = key switch
        {
            "single" or "multiple" => LocalLaw(prior, groups.Native, key),
            "languageOffices" => prior with { Offices = cmd.Amount },
            "languageSchools" => prior with { Schools = cmd.Amount },
            "languageRights" => prior with { Rights = cmd.Amount },
            _ => throw BadInstruction()
        };
        if (law.Rights == prior.Rights && law.Offices == prior.Offices && law.Schools == prior.Schools &&
            law.Official.SequenceEqual(prior.Official) ||
            law.Rights < prior.Rights && law.Rights < institutions.Laws.Axes.CivilLiberties - 25 &&
            institutions.Practice.Axes.ExecutiveChecks > 50) throw BadInstruction();
        var power = PlayerAuthority.Powers(world, player, c, _scenario).FirstOrDefault(p => p.Id == action);
        if (power is not { Obstacle: null }) throw BadInstruction();
        var motion = new OfficialMotion(order.Id, order.Mandate, action, office.Leader.Form, key, cmd.Amount, false,
            world.Date, world.Date, "filed", power.Authority, power.Sponsor, 0);
        var vote = PlayerAuthority.Decide(player, c, motion);
        if (!vote.Approved || ReturnedByCourt(player, c, motion, vote) ||
            reform && !Ratifiable(player, c, motion, out _)) throw BadInstruction();
        if (reform) charter = charter with { Languages = key };
        c = c with { Communities = groups with { Law = law with { Reformed = world.Date } } };
        world = world with
        {
            Countries = world.Countries.SetItem(_countryIndex[c.Id], c),
            Revision = world.Revision + 1,
            Events = [new($"{world.Date:yyyyMMdd}/language/{order.Id:N}", "language_law", world.Date, c.Id, null,
                "Změna jazykové politiky", string.Join(", ", law.Official), null)]
        };
        office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - cost } };
        plan = Logged(plan, new(world.Date, key, "language", "completed", Subject: key));
        return (StorePlan(world, player with
        {
            Office = office,
            Charter = charter,
            OriginalCharter = player.OriginalCharter ?? player.Charter,
            LanguageDemand = Math.Clamp(1 - groups.Native.Share(law.Official[0]), 0, 1)
        }, plan), new(order.Id, player.Id, order.Action, world.Date, "completed", key, order.Mandate));
    }
}
