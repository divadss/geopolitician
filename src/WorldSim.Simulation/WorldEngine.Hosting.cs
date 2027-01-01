using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static NationalInitiative OpenInitiative(string kind, string region, DateOnly on, double payment)
    {
        var (stages, cycle) = kind switch
        {
            "games" => (36, 4),
            "championship" => (18, 2),
            "expo" => (24, 5),
            "summit" => (6, 1),
            "scienceCentre" => (24, 0),
            "techPark" => (18, 0),
            _ => throw BadInstruction()
        };
        var first = LimitDate(on, 31);
        if (cycle == 0) return new(kind, region, on, first, stages, payment, "building");
        // Periodic selection rounds, independent of historical venues.
        var year = LimitDate(on, PersonalReview).Year + 1;
        var ballot = new DateOnly(Math.Min(9999, year + (cycle - year % cycle) % cycle), 1, 1);
        return new(kind, region, on, ballot, stages, payment, "bid");
    }

    private (WorldState World, StateReceipt Receipt) ProposeInitiative(WorldState world, PlayerState player,
        CountryState c, CabinetPlan plan, PlayerOrder order)
    {
        var cmd = order.Cabinet!;
        var index = _countryIndex[c.Id];
        var on = world.Date;
        var office = player.Office!;
        if (cmd.Partner == null || !_regionIndex.TryGetValue(cmd.Partner, out int r) ||
            !OfficeRegions(world, index).Contains(r) || world.Regions[r].Accounts == null || on.Year >= 9990 ||
            c.PublicAffairs?.Initiative != null || cmd.Amount is < 1 or > 5 || office.Leader.Capital < 6 ||
            c.Budget == null || c.PublicAccounts?.Law.Status == "Shutdown" || c.Institutions?.HasState != true)
            throw BadInstruction();
        var payment = OutputOf(c) * cmd.Amount / 1000;
        var proposal = OpenInitiative(cmd.Key ?? "", cmd.Partner, on, payment);
        if (!CabinetConsent(world, player, order.Id, "budget", "Economy", cmd.Amount, payment)) throw BadInstruction();
        var life = c.PublicAffairs ?? new();
        c = c with { PublicAffairs = life with { Initiative = proposal } };
        world = world with { Countries = world.Countries.SetItem(index, c), Events = [], Revision = world.Revision + 1 };
        office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - 6 } };
        plan = Logged(plan, new(on, proposal.Kind, "initiative", proposal.Status, Subject: proposal.Region));
        return (StorePlan(world, player with { Office = office }, plan),
            new(order.Id, player.Id, order.Action, on, proposal.Status, proposal.Kind, order.Mandate, proposal.Due));
    }

    private CountryState ConsiderHosting(CountryState c, WorldState world, int[] regions, bool executive)
    {
        var life = c.PublicAffairs!;
        var on = world.Date;
        if (executive || life.Initiative != null || on.Month % 3 != 1 || on.Year >= 9990 || life.Archive.LastOrDefault()?.Closed == on ||
            c.PublicAccounts?.Law.Status == "Shutdown" || c.Budget is not { PaymentArrears: <= 0 } budget ||
            budget.GrantCapacity < .008 * OutputOf(c) || c.Politics!.Power.Stability < 45 ||
            RandomEventCalendar.Sample(_scenario.EventSeed, on, "host", c.Id) > .035) return c;
        var site = regions.Where(i => world.Regions[i].Accounts != null).OrderByDescending(i => world.Regions[i].NominalOutput).FirstOrDefault(-1);
        var kind = RandomEventCalendar.Sample(_scenario.EventSeed, on, "event", c.Id) switch
        {
            < .10 => "games",
            < .28 => "championship",
            < .38 => "expo",
            < .62 => "summit",
            < .80 => "scienceCentre",
            _ => "techPark"
        };
        if (site < 0) return c;
        var bid = OpenInitiative(kind, world.Regions[site].Id, on, .002 * OutputOf(c));
        return c with { PublicAffairs = life with { Initiative = bid } };
    }

    private WorldState ReviewInitiatives(WorldState world)
    {
        var on = world.Date;
        var countries = world.Countries.ToBuilder();
        var events = world.Events.ToBuilder();
        var bids = new Dictionary<string, (int Index, double Score)>(StringComparer.Ordinal);
        bool Site(int i, NationalInitiative task, out int r) =>
            _regionIndex.TryGetValue(task.Region, out r) && OfficeRegions(world, i).Contains(r) &&
            world.Regions[r].Accounts != null && countries[i].Institutions?.HasState == true;
        for (int i = 0; i < countries.Count; i++)
        {
            var c = countries[i];
            if (c.PublicAffairs?.Initiative is not { Status: "bid" } bid || bid.Due > on || !Site(i, bid, out int region) ||
                c.Budget == null || c.PublicAccounts?.Law.Status == "Shutdown" || c.Budget.GrantCapacity < bid.Instalment) continue;
            var size = Math.Log10(1 + Math.Max(0, world.Regions[region].NominalOutput) /
                world.Currencies[_countryCurrencies[i]].UnitsPerDollar);
            var funding = Math.Clamp(bid.Instalment * 1000 / OutputOf(c), 0, 5);
            var score = 1.5 * (funding - 2) + .32 * c.PublicAffairs.Prestige + .23 * (c.Society?.Administration ?? 50) +
                .16 * world.Regions[region].Satisfaction + Math.Min(18, 3 * size) +
                15 * RandomEventCalendar.Sample(_scenario.EventSeed, on, bid.Kind, c.Id);
            if (bid.Kind is "games" or "championship" && world.Regions[region].Recreation is { } venue)
                score += .08 * (venue.Facilities - 50);
            if (score >= (bid.Kind == "games" ? 56 : 40) &&
                (!bids.TryGetValue(bid.Kind, out var leader) || score > leader.Score)) bids[bid.Kind] = (i, score);
        }
        for (int i = 0; i < countries.Count; i++)
        {
            var c = countries[i];
            if (c.PublicAffairs?.Initiative is not { } item || item.Due > on) continue;
            var life = c.PublicAffairs;
            var science = item.Kind is "scienceCentre" or "techPark";
            var status = item.Status;
            var next = LimitDate(on, 28);
            var holder = world.PlayerStates?.Find(c.Id);
            var cash = holder?.Office is { } office ? FreeCash(c, office) : c.Budget?.GrantCapacity ?? 0;
            if (!Site(i, item, out var r)) status = "cancelled";
            else if (item.Status == "bid")
            {
                status = bids.TryGetValue(item.Kind, out var winner) && winner.Index == i ? "building" : "lost";
                if (status == "building") events.Add(new($"{c.Id}/host/{on:yyyyMM}", "hosting", on, c.Id, item.Region,
                    "Pořadatelství přiděleno", "Po výběru pořadatele začíná příprava mezinárodní akce.", null));
            }
            else if (cash < item.Instalment || c.Budget == null || c.PublicAccounts?.Law.Status == "Shutdown" ||
                c.Budget.PaymentArrears > 0 || c.Assembly?.Caretaker == true)
            {
                item = item with { Delays = item.Delays + 1 };
                if (item.Delays >= 6) status = "failed";
            }
            else
            {
                var place = world.Regions[r];
                var funding = Math.Clamp(item.Instalment * 1000 / OutputOf(c), 0, 5);
                var quality = Math.Clamp(.34 + .03 * funding + .004 * (c.Society?.Administration ?? 50) + .002 * place.Satisfaction -
                    .003 * life.Resistance - .3 * (place.Infrastructure?.Transport ?? 0) -
                    .002 * (c.Politics?.Power.Corruption ?? 50), 0, 1);
                c = BookInvestment(c, item.Instalment, duringSettlement: true);
                world = CapitalGrant(world, r, item.Instalment * quality * (science ? .80 : .40), item.Instalment);
                item = item with
                {
                    Paid = item.Paid + item.Instalment,
                    Completed = item.Completed + 1,
                    Quality = item.Quality + quality
                };
                if (item.Completed == item.Stages)
                {
                    var grade = item.Quality / item.Stages - .025 * item.Delays;
                    status = grade >= .32 ? "completed" : "failed";
                    if (science && status == "completed")
                    {
                        var effect = Math.Min(.03, grade * item.Paid / OutputOf(c));
                        life = life with { Research = Math.Min(20, life.Research + 70 * effect) };
                        place = world.Regions[r];
                        world = world with
                        {
                            Regions = world.Regions.SetItem(r, place with
                            { Technology = place.Technology * (1 + effect * (item.Kind == "techPark" ? .55 : 1)) })
                        };
                    }
                }
            }
            item = item with { Status = status, Due = next };
            if (status == "building") life = life with { Initiative = item };
            else
            {
                var success = status == "completed";
                var delta = success ? Math.Min(5, 1 + .11 * item.Stages) : status == "failed" ? -4 : 0;
                var history = life.Archive.Length >= 8 ? life.Archive.RemoveAt(0) : life.Archive;
                life = life with
                {
                    Initiative = null,
                    Archive = history.Add(item with { Closed = on, Due = on }),
                    Prestige = Math.Clamp(life.Prestige + delta, 0, 100)
                };
                if (delta != 0)
                {
                    if (c.Politics is { } p) c = c with { Politics = p with { Trust = Math.Clamp(p.Trust + delta / 2, 0, 100) } };
                    events.Add(new($"{c.Id}/initiative/{on:yyyyMM}", "initiative", on, c.Id, item.Region,
                        science ? "Věda a technologie" : "Mezinárodní akce",
                        success ? "Projekt byl úspěšně dokončen." : "Přípravy selhaly. Vynaložené prostředky se nevrátí.", null));
                }
            }
            countries[i] = c with { PublicAffairs = life };
        }
        return world with { Countries = countries.MoveToImmutable(), Events = events.ToImmutable() };
    }
}
