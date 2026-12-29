using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private PensionAllocation AssignPensions(WorldState world, int index, int local, long residents)
    {
        var country = world.Countries[index];
        var ages = country.Development!.Ages;
        var home = world.Regions[local];
        var closed = country.Budget?.Pensions;
        // A second separation on the same day must not allocate the original
        // closed roll twice. The budget itself remains an immutable flow.
        if (closed != null)
            foreach (var other in world.PlayerStates?.States ?? [])
                if (other.Parent == country.Id && other.Partition is { Pensions: { } used } report && report.On == world.Date)
                    closed = new(Math.Max(0, closed.Payments - used.Monthly), Math.Max(0, closed.Beneficiaries - used.Recipients));
        var rates = _scenario.Security?.VitalRates;
        var localRate = rates?.FirstOrDefault(r => r.RegionId == home.Id);
        var mix = country.Development.Observation.Employment;
        var earnings = home.Accounts?.LaborForce > 0 ? home.Employment : _regions[local].Opening?.Employment ?? mix;
        var insured = Math.Clamp(1 - (country.EconomyReport?.Treasury.InformalShare ?? .2), .2, 1);
        var pensionAge = country.EconomyReport?.Labour.RetirementAge ?? country.PublicAccounts?.Law.Retirement?.OpeningMean ?? 65;
        double births = 1, deaths = 1;
        if (localRate is { Evidence.Regional: true } && rates is { } vital)
        {
            double population = 0, deliveries = 0, losses = 0;
            foreach (var rate in vital)
            {
                if (!_regionIndex.TryGetValue(rate.RegionId, out var slot) || _regionCountries[slot] != index) continue;
                var count = _regions[slot].Population;
                population += count;
                deliveries += rate.AnnualBirthRate * count;
                losses += rate.AnnualOrdinaryDeathRate * count;
            }
            if (deliveries > 0) births = localRate.AnnualBirthRate * population / deliveries;
            if (losses > 0) deaths = localRate.AnnualOrdinaryDeathRate * population / losses;
        }
        var moves = world.Migration?.Regions.FirstOrDefault(r => r.RegionId == home.Id);
        var people = country.Development.Observation.Population;
        var localShare = residents / (double)Math.Max(1L, people);
        var commuting = country.EconomyReport?.Labour is { Workforce: > 0 } labour ?
            Math.Clamp(labour.Commuters / labour.Workforce, 0, .3) : 0;
        // A move does not shift an entire career. Use a bounded part of the
        // mobility history, scaled by the other side's share of the labour market.
        var inward = (1 - localShare) * Math.Clamp(.04 + commuting +
            .45 * (moves?.TotalArrivals ?? 0) / Math.Max(1L, residents), 0, .35);
        var outward = localShare * Math.Clamp(.04 + commuting +
            .45 * (moves?.TotalDepartures ?? 0) / Math.Max(1L, residents), 0, .35);
        var others = (mix - localShare * earnings) / Math.Max(1e-8, 1 - localShare);
        return PensionAllocation.Divide(ages, residents, births, deaths, closed, pensionAge,
            Math.Clamp(earnings, 0, 1) * insured, Math.Clamp(others, 0, 1) * insured, inward, outward);
    }

    // Pay residents once through the ordinary pension system. Settle only
    // the net cross-border share of service acquired before independence.
    // A positive balance is owed to the successor, in the separation currency.
    internal WorldState SettlePensionRights(WorldState world, PlayerState player)
    {
        if (player.Partition is not { Pensions: { } rights } record || player.Effective >= world.Date ||
            player.PensionSettlement?.Through >= world.Date) return world;
        var index = _countryIndex[player.Id];
        var parent = _countryIndex[player.Parent];
        var child = world.Countries[index];
        var original = world.Countries[parent];
        var prior = player.PensionSettlement;
        var order = world.Constitution?.Order;
        var successor = order?.Status(player.Id);
        var predecessor = order?.Status(player.Parent);
        // The last balance survives dissolution for a possible restoration.
        // There is no longer a second pension system to submit new invoices.
        var dissolved = successor?.Status == "Dissolved" || predecessor?.Status == "Dissolved";
        if (dissolved || child.Budget is not { } home || original.Budget is not { } previous)
        {
            var paused = new PensionSettlement(world.Date, 0, 0, 0, prior?.Balance ?? 0,
                prior?.Received ?? 0, prior?.Sent ?? 0)
            {
                Hold = dissolved ? "dissolved" : "treasury"
            };
            return ReplaceState(world, player with { PensionSettlement = paused });
        }
        var unit = world.Currencies.First(c => c.Id == record.Currency).UnitsPerDollar;
        var homeRate = world.Currencies[_countryCurrencies[index]].UnitsPerDollar / unit;
        var originRate = world.Currencies[_countryCurrencies[parent]].UnitsPerDollar / unit;
        var elapsed = (world.Date.DayNumber - player.Effective.DayNumber) / 365.2425;
        var surviving = rights.Cohorts.Sum(g => g.Monthly * Math.Exp(-elapsed *
            (g.Band switch { "early" => .025, "regular" => .047, _ => .105 })));
        var incoming = rights.Monthly > 0 ? rights.Incoming / rights.Monthly *
            Math.Min(surviving, (home.Pensions?.Payments ?? 0) / homeRate) : 0;
        var outgoing = rights.RetainedMonthly > 0 ? rights.Outgoing / rights.RetainedMonthly *
            Math.Min(rights.RetainedMonthly * Math.Exp(-elapsed * .06), (previous.Pensions?.Payments ?? 0) / originRate) : 0;
        var due = (prior?.Balance ?? 0) + incoming - outgoing;
        var free = due > 0 ? Math.Max(0, previous.Cash - previous.StabilizationFund) / originRate :
            Math.Max(0, home.Cash - home.StabilizationFund) / homeRate;
        var hold = successor?.Lost == true || predecessor?.Lost == true ? "exile" :
            world.Security?.Disputes.Any(w => w.Opposes(player.Id, player.Parent)) == true ? "war" :
            child.Institutions?.HasState != true || original.Institutions?.HasState != true ? "treasury" : null;
        var net = hold != null ? 0 : Math.Clamp(due, -free, free);
        if (net != 0)
            world = world with
            {
                Countries = world.Countries.SetItem(index, TransferCash(child, net * homeRate))
                    .SetItem(parent, TransferCash(original, -net * originRate))
            };
        var closed = new PensionSettlement(world.Date, incoming, outgoing, net, due - net,
            (prior?.Received ?? 0) + Math.Max(0, net), (prior?.Sent ?? 0) + Math.Max(0, -net))
        {
            Hold = hold ?? (Math.Abs(due - net) > 1e-6 ? "liquidity" : null)
        };
        return ReplaceState(world, player with { PensionSettlement = closed });
    }
}
