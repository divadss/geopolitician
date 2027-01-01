using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private bool ValidNationalDecision(WorldState world, PlayerState player, CountryState country, OfficialMotion order)
    {
        if (order.WarSince != null && !world.Security!.Disputes.Any(w => w.Id == order.Target && w.WarSince == order.WarSince))
            return false;
        var item = NationalDecisions.Agenda(world, country, PlayerAuthority.Model(player).Powers, _scenario)
            .FirstOrDefault(d => d.Id == order.Action);
        if (item == null || item.Obstacle != null) return false;
        if (order.Action == "procurement")
        {
            if (order.Quality is not (>= 0 and <= 100) || order.Region == null || order.Target is not ("Infantry" or "Unallocated") ||
                !item.Choices.Any(o => o.Option == order.Option && order.Value >= o.Min && order.Value <= o.Max)) return false;
            // Validate against the same immutable ledger used on delivery. No reservation before approval.
            try { _ = OrderEquipment(world, PurchaseCommand(world, country.Id, order)); }
            catch (InvalidOperationException) { return false; }
            return true;
        }
        if (order.Action == "levy" && country.PublicAccounts?.Law.Taxes is { } tax &&
            (order.Option == "reduced" && order.Value / 100d > tax.Standard ||
             order.Option == "standard" && order.Value / 100d < tax.Reduced)) return false;
        return item.Choices.Any(o => o.Option == order.Option && o.Target == order.Target && o.Region == order.Region &&
            order.Value >= o.Min && order.Value <= (o.Max ?? 0) && !o.Unchanged(order.Action, order.Value));
    }

    private static WorldCommand PurchaseCommand(WorldState world, string country, OfficialMotion order) =>
        new(order.Id, "equipment-buy", null, Equipment: new(country, order.Region!, Enum.Parse<EquipmentType>(order.Option!),
            order.Value, order.Quality!.Value, Enum.Parse<CrewSource>(order.Target!), world.Revision));

    private WorldState ExecuteNationalDecision(WorldState world, PlayerState player, OfficialMotion order, Division division)
    {
        var index = _countryIndex[player.Id];
        var country = world.Countries[index];
        var security = world.Security!;
        var option = order.Option!;
        var automatic = option == "automatic";
        var value = order.Value;
        var id = country.Id;
        var result = "implemented";
        var reason = option;
        double? commitment = null;
        if (GeneralStaff.Instruction(order.Action))
        {
            var army = security.Defense.First(d => d.CountryId == id);
            var revisedStaff = GeneralStaff.Issue(country, army, security, order, world.Date);
            var outcome = revisedStaff.Council!.Minutes!.Value[^1];
            world = world with { Security = security with { Defense = security.Defense.Replace(army, revisedStaff) } };
            return Minute(world, player, order, outcome.Decision == "refusal" ? "failed" : "implemented",
                outcome.Basis, division);
        }
        switch (order.Action)
        {
            case "nuclear":
            case "nuclearPolicy":
                if (_securityMap?.Nuclear is not { } diplomacy) return Minute(world, player, order, "failed", "changed");
                (world, reason) = diplomacy.CabinetDecision(world, country, order);
                if (reason is "changed" or "Capability unavailable") result = "failed";
                break;
            case "tradeCase":
            case "procurement":
                var peer = world.Countries.FirstOrDefault(c => ModeledTradeCase.Id(id, c.Id) == order.Target)?.Id;
                var updated = order.Action == "tradeCase"
                    ? OrderTrade(world, new(order.Id, option, null, Trade: new(id, order.Target!, world.Revision, peer)))
                    : OrderEquipment(world, PurchaseCommand(world, id, order));
                if (order.Action == "procurement")
                    commitment = updated.Security!.Defense.First(f => f.CountryId == id).EquipmentPurchases!.Value[^1].CostMillions;
                // Ordinary world commands start a revision. Cabinet decisions are part of this day's revision.
                world = updated with { Revision = world.Revision, Events = world.Events.AddRange(updated.Events) };
                break;
            case "levy":
                var law = country.PublicAccounts!.Law;
                var taxes = law.Taxes;
                var rate = value / 100d;
                if (option is "standard" or "reduced" or "excise" && taxes.Basket == null)
                    taxes = taxes with { Basket = new(taxes.Standard, taxes.Reduced, taxes.Excise) };
                taxes = option switch
                {
                    "standard" => taxes with { Standard = rate },
                    "reduced" => taxes with { Reduced = rate },
                    "company" => taxes with { Company = rate },
                    "social" => taxes with { Social = rate },
                    "health" => taxes with { Health = rate },
                    "excise" => taxes with { Excise = rate },
                    "property" => taxes with { Property = rate },
                    "dividend" => taxes with { DividendRate = rate },
                    "enforcement" => taxes with { Enforcement = rate },
                    "pensionIndex" => taxes with { PensionIndex = rate },
                    _ => throw new InvalidOperationException()
                };
                country = country with { PublicAccounts = country.PublicAccounts with { Law = law with { Taxes = taxes } } };
                world = world with { Countries = world.Countries.SetItem(index, country) };
                break;
            case "strategy":
            case "prevention":
            case "seaPassage":
            case "unrestStrategy":
            case "unrestOnce":
            case "curfew":
            case "disasterResponse":
            case "emergencyRule":
            case "warEconomy":
            case "messaging":
            case "border":
            case "press":
            case "rationing":
                var domestic = country.Directives?.Term == country.GovernmentTerm
                    ? country.Directives : new DomesticOrders(country.GovernmentTerm);
                domestic = order.Action switch
                {
                    "strategy" => domestic with { Strategy = automatic ? null : option },
                    "prevention" => domestic with { Prevention = automatic ? null : option },
                    "seaPassage" => SeaPassages.Issue(domestic, order.Region!, option, order.Target, value),
                    "unrestStrategy" => domestic with { UnrestStrategy = automatic ? null : option },
                    "unrestOnce" => domestic with { UnrestOnce = automatic ? null : option },
                    "curfew" => domestic with { Curfew = automatic ? null : option },
                    "disasterResponse" => domestic with { DisasterResponse = automatic ? null : option },
                    "emergencyRule" => domestic with { Emergency = automatic ? null : option },
                    "warEconomy" => domestic with { Conversion = automatic ? null : value },
                    "messaging" => domestic with { Messaging = automatic ? null : value },
                    "press" => domestic with { Censorship = automatic ? null : value },
                    "rationing" => domestic with { Rationing = automatic ? null : value },
                    _ when option == "entry" => domestic with { Entry = value },
                    _ when option == "exit" => domestic with { Exit = value },
                    _ when option == "residence" => domestic with { Residence = value },
                    _ => domestic with { Entry = null, Exit = null, Residence = null }
                };
                country = country with { Directives = domestic == new DomesticOrders(country.GovernmentTerm) ? null : domestic };
                world = world with { Countries = world.Countries.SetItem(index, country) };
                break;
            case "objective":
                var war = security.Disputes.First(w => w.Id == order.Target);
                var revised = WarStrategyCalendar.SetObjective(war, country, security, option, order.Region, world.Date);
                world = world with
                {
                    Security = security with { Disputes = security.Disputes.Replace(war, revised) },
                    Events = world.Events.Add(new($"objective/{order.Id:N}", "war_objective", world.Date,
                        id, order.Region, "War aims revised", option, null))
                };
                break;
            default:
                var force = security.Defense.First(f => f.CountryId == id);
                var orders = force.Orders?.Term == country.GovernmentTerm
                    ? force.Orders : new DefenceOrders(country.GovernmentTerm);
                orders = order.Action switch
                {
                    "mobilization" => orders with { ReservePercent = automatic ? null : value },
                    "service" => orders with { Service = automatic ? null : option },
                    "alert" => orders with { Alert = automatic ? null : value },
                    "recruitment" => orders with { Recruitment = automatic ? null : value },
                    "doctrine" => orders with
                    {
                        Doctrine = automatic ? null : option,
                        DoctrineOrderedOn = automatic ? null : world.Date
                    },
                    "front" => orders with
                    {
                        Front = automatic ? null : security.Disputes.First(w => w.Id == order.Target)
                        .Battles.First(b => b.RegionId == order.Region && NationalDecisions.EligibleFront(b, id, world.Date)).Id
                    },
                    _ => throw new InvalidOperationException()
                };
                var changed = force with { Orders = orders == new DefenceOrders(country.GovernmentTerm) ? null : orders };
                if (order.Action == "mobilization" && CommandLaw.Profile(country) != null)
                {
                    var council = CommandLaw.Inspect(country, force, world.Date);
                    var call = option == "call" ? DeploymentAuthorization.Decide(country, null, world.Date,
                        DeploymentMission.Mobilization, support: country.GovernmentSupport + (order.Lobby ? 9 : 0),
                        executiveOrder: true) : null;
                    if (call is { Permitted: false }) return Minute(world, player, order, "rejected", "deployment", division);
                    changed = changed with { Council = (council with { Callup = call }).Record(world.Date, "mobilization", option) };
                }
                world = world with { Security = security with { Defense = security.Defense.Replace(force, changed) } };
                break;
        }
        return Minute(world, player, order, result, reason, division, commitment);
    }
}
