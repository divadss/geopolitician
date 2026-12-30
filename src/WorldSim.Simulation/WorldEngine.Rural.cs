using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private (WorldState World, StateReceipt Receipt) RuralInstruction(WorldState world, PlayerState player,
        CountryState c, CabinetPlan plan, PlayerOrder order)
    {
        if (!player.HasExecutive || !player.InOffice || c.Institutions?.HasState != true || c.Primary == null ||
            order.Cabinet is not { Key: { } key } cmd) throw BadInstruction();
        var office = player.Office!;
        var index = _countryIndex[c.Id];
        var previous = PrimarySector.Active(world, c) ?? new(order.Mandate, c.GovernmentTerm);
        var next = previous with { Mandate = order.Mandate, Term = c.GovernmentTerm };
        var amount = cmd.Amount;
        var political = 1;
        switch (key)
        {
            case "reserve" when amount is >= 0 and <= 365:
                next = next with { Days = amount };
                break;
            case "foodExport" when amount is >= 0 and <= 100:
                next = next with { Export = amount };
                political = 3;
                break;
            case "logging" when amount is >= 0 and <= 120:
                next = next with { Logging = amount };
                break;
            case "protected" when amount is >= 0 and <= 100:
                next = next with { Protected = amount };
                political = 2;
                break;
            case "licences" when amount is >= 0 and <= 100 &&
                (c.PublicAccounts?.Law.Taxes.Concession is { Fleets.Length: > 0 } ||
                    (c.PublicAccounts?.Law.Taxes.Concession == null && c.Primary?.CanLicense == true)):
                next = next with { Licences = amount };
                break;
            case "emergency" when amount is 0 or 1:
                next = next with { Emergency = amount == 1 };
                break;
            case "subsidy" or "diesel" or "irrigation" or "machinery" or "seeds" or "storage" or
                "plant" or "mills" when amount is >= 1 and <= 5:
                var grants = previous.Grants.IsDefault ? [] : previous.Grants;
                if (grants.Any(g => g.Name == key) || c.PublicAccounts?.Law.Status == "Shutdown") throw BadInstruction();
                var payment = OutputOf(c) * amount / 1000;
                if (payment <= 0 || payment > FreeCash(c, office) ||
                    !CabinetConsent(world, player, order.Id, "budget", "Economy", amount, payment)) throw BadInstruction();
                c = BookInvestment(c, payment);
                next = next with { Grants = grants.Add(new(key, amount, payment)) };
                break;
            default: throw BadInstruction();
        }
        if (previous == next || office.Leader.Capital < political) throw BadInstruction();
        c = c with { LandPolicy = next };
        world = world with { Countries = world.Countries.SetItem(index, c), Events = [], Revision = world.Revision + 1 };
        office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - political } };
        plan = Logged(plan, new(world.Date, key, "rural", "completed", Subject: key));
        return (StorePlan(world, player with { Office = office }, plan),
            new(order.Id, player.Id, order.Action, world.Date, "completed", key, order.Mandate));
    }
}
