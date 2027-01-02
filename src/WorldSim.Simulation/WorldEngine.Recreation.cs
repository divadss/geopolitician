using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private const double GrantStep = .0005;

    private (WorldState World, StateReceipt Receipt) RecreationInstruction(WorldState world, PlayerState player,
        CountryState c, CabinetPlan plan, PlayerOrder order)
    {
        var cmd = order.Cabinet!;
        var office = player.Office!;
        var life = c.PublicAffairs ?? new();
        RecreationPolicy? policy = cmd.Mode switch
        {
            "auto" when cmd.Amount == 0 && cmd.Threshold == 0 => null,
            "fixed" when cmd.Amount is >= 0 and <= 5 && cmd.Threshold is >= 0 and <= 5 =>
                new(cmd.Amount, cmd.Threshold),
            _ => throw BadInstruction()
        };
        var scale = cmd.Amount + cmd.Threshold;
        if (policy == life.Grants || c.PublicAccounts == null || c.Budget == null || office.Leader.Capital < 2 ||
            !CabinetConsent(world, player, order.Id, "budget", "Economy", scale, OutputOf(c) * GrantStep * scale))
            throw BadInstruction();
        c = c with { PublicAffairs = life with { Grants = policy } };
        world = world with
        {
            Countries = world.Countries.SetItem(_countryIndex[c.Id], c),
            Events = [],
            Revision = world.Revision + 1
        };
        office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - 2 } };
        plan = Logged(plan, new(world.Date, "recreation", "budget", "completed", Subject: cmd.Mode));
        return (StorePlan(world, player with { Office = office }, plan),
            new(order.Id, player.Id, order.Action, world.Date, "completed", "recreation", order.Mandate));
    }

    // Dedicated grants finance public facilities. The ordinary service budget
    // is already represented in opening access, so only changes affect demand and mortality.
    internal CountryState SettleRecreation(WorldState world, int index, CountryState c, DateOnly month,
        ImmutableArray<RegionState>.Builder regions, Dictionary<string, long> presence)
    {
        var life = c.PublicAffairs ?? new();
        if (life.Recreation?.Month >= month || c.Budget is not { } budget || c.Institutions is not { HasState: true } institutions) return c;
        var areas = OfficeRegions(world, index);
        long Residents(int i) => regions[i].Accounts == null ? 0 :
            Math.Max(0, _regions[i].Population + presence.GetValueOrDefault(regions[i].Id));
        double Weight(int i) => Residents(i) * (1 + .4 * (1 - regions[i].EducationCoverage));
        double weight = 0;
        foreach (var i in areas) weight += Weight(i);
        if (weight <= 0) return c;

        var output = OutputOf(c);
        var administration = (c.Society?.Administration ?? 50) / 100;
        var corruption = (c.Politics?.Power.Corruption ?? 50) / 100;
        var skills = Math.Clamp(.55 + .45 * administration - .35 * corruption, .2, 1);
        var room = Math.Clamp(budget.GrantCapacity / output, 0, 1);
        var reach = Math.Clamp((c.Progress?.Reputation ?? 50) / 100, 0, 1);
        var culture = life.Grants?.Culture ?? room * (.45 + reach);
        var sport = life.Grants?.Sport ?? room * (.45 + administration);
        var requested = output * GrantStep * (culture + sport);
        var cash = world.PlayerStates?.Find(c.Id)?.Office is { } cabinet ? FreeCash(c, cabinet) : budget.GrantCapacity;
        var blocked = c.PublicAccounts?.Law.Status == "Shutdown" || budget.PaymentArrears > 0 ||
            c.Assembly?.Caretaker == true || world.Constitution?.Order?.Status(c.Id)?.Lost == true;
        var paid = blocked ? 0 : Math.Min(requested, cash);
        var culturePaid = requested > 0 ? paid * (culture / (culture + sport)) : 0;
        var sportPaid = paid - culturePaid;
        if (paid > 0) c = BookInvestment(c, paid, duringSettlement: true);

        double population = 0, attraction = 0, capacity = 0, activity = 0, change = 0;
        foreach (var i in areas)
        {
            var people = Residents(i);
            if (people <= 0) continue;
            var r = regions[i];
            var share = Weight(i) / weight;
            var access = Math.Clamp(1 - (r.Infrastructure?.Services ?? 0), 0, 1);
            var visitors = r.Accounts?.Tourism;
            var tourism = Math.Min(1, ((double)(visitors?.DayTrips ?? 0) + (visitors?.OvernightTrips ?? 0)) / people * 4);
            var urban = r.Community?.Urban ?? _regions[i].OpeningUrban ?? .5;
            var baseCulture = 10 + 25 * urban + 25 * r.EducationCoverage + 20 * tourism;
            var baseSport = 8 + 18 * urban + 22 * r.EducationCoverage + 21 * r.HealthCoverage;
            var participation = .35 * baseSport + 12 * r.HealthCoverage;
            var old = r.Recreation ?? new RegionalRecreation(baseCulture, baseSport, participation, baseCulture, participation, 0, 0);
            // Normalize to the local economy and limit the benefit of concentrating
            // an appropriation in a small district. Damage reduces usable capacity.
            var localBase = Math.Max(output * share * .25, r.NominalOutput);
            double Gain(double amount) => 24 * amount / (amount + .001 * localBase) * skills;
            var localCulture = culturePaid * share;
            var localSport = sportPaid * share;
            var appeal = Math.Clamp(old.Culture + .025 * ((baseCulture + Gain(localCulture)) * access - old.Culture), 0, 100);
            var facilities = Math.Clamp(old.Facilities + .018 * ((baseSport + Gain(localSport)) * access - old.Facilities), 0, 100);
            var active = Math.Clamp(old.Participation + .04 * ((.35 * facilities + 12 * r.HealthCoverage) * access - old.Participation), 0, 100);
            regions[i] = r with
            {
                Accounts = paid > 0 && r.Accounts is { } account
                    ? account with { DirectInvestment = account.DirectInvestment + localCulture + localSport }
                    : r.Accounts,
                Recreation = old with
                {
                    Culture = appeal,
                    Facilities = facilities,
                    Participation = active,
                    CulturePaid = localCulture,
                    SportPaid = localSport
                }
            };
            population += people;
            attraction += people * appeal;
            capacity += people * facilities;
            activity += people * active;
            change += people * (active - old.OpeningParticipation);
        }
        var participationRate = activity / population;
        var strength = Math.Clamp(.45 * capacity / population + .5 * participationRate +
            5 * Math.Log10(1 + activity / 100_000), 0, 100);
        var openness = institutions.Practice.Axes.CivilLiberties;
        var softPower = Math.Clamp(.45 * attraction / population + .20 * strength +
            .20 * openness + 15 * reach, 0, 100);
        var report = new RecreationReport(month, culturePaid, sportPaid, requested, attraction / population,
            capacity / population, participationRate, change / population, strength, softPower);
        return c with { PublicAffairs = life with { Recreation = report } };
    }
}
