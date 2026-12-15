using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Other goods and services as fractions of monthly GDP. Subtract the
    // separately modelled 2000 baskets ONCE at calibration, never compensate
    // a lost cargo by increasing another order in the same month.
    private static readonly Dictionary<string, (double Imports, double Exports)> OtherShares = new()
    {
        ["IRN"] = (.181, 0),
        ["DZA"] = (.216, .008),
        ["AZE"] = (.324, .182),
        ["KAZ"] = (.470, .236),
        ["EGY"] = (.177, .068),
        ["UZB"] = (.197, .258),
        ["SAU"] = (.252, 0),
        ["VEN"] = (.179, .009)
    };

    private void OtherCommerce(WorldState world, CrossBorder[] accounts, Action<int, int, double> record)
    {
        var month = world.Date.AddMonths(-1);
        var disputes = BilateralDiplomacy.IndexDisputes(world.Security?.Disputes ?? [], new HashSet<string>());
        var restrictions = (world.Security?.Disputes ?? []).Where(d => d.PeaceOn == null && d.WarSince != null)
            .SelectMany(d => d.Politics?.Responses ?? []).Where(r => r.Decision == "Economic sanctions")
            .Select(r => (r.CountryId, r.Partner)).ToHashSet();
        var output = world.Countries.Select(c => c.Institutions?.UsesMoney == false ? 0 :
            Math.Max(0, c.Development?.Observation.NominalOutputUsd ?? 0)).ToArray();
        // Clear only with partners outside the pilot. Each invoice then
        // corresponds to exactly one order and one seller, in either direction.
        var partners = Enumerable.Range(0, output.Length).Where(i => output[i] > 0 &&
            !OtherShares.ContainsKey(world.Countries[i].Id) && world.Countries[i].Access?.Isolation is not > .8).ToArray();
        var supply = output.Select(x => .055 * x).ToArray();
        var demand = output.Select(x => .035 * x).ToArray();
        foreach (var (i, country) in world.Countries.Index())
        {
            if (output[i] <= 0 || !OtherShares.TryGetValue(country.Id, out var share)) continue;
            var rates = TradeAccess.Rates(country.Id, month, world.Currencies[_countryCurrencies[i]].UnitsPerDollar);
            var prior = country.EconomyReport;
            var liquidity = prior?.External is { ImportsUsd: > 0 } bank ?
                Math.Clamp((bank.ReservesUsd / 3 + bank.ExportsUsd) / bank.ImportsUsd, .25, 1) : 1;
            var stress = prior?.Funding?.Stress ?? 0;
            // Commissioning projects also buy imported equipment. Use
            // settled spending, not unfunded orders or future production.
            var investment = world.Power?.Countries.GetValueOrDefault(country.Id)?.InvestmentUsd ?? 0;
            var surplus = Math.Max(0, (prior?.External.TradeUsd ?? 0) - output[i] * .035);
            var reinvested = Math.Min(.06 * output[i], surplus * .36);
            var machinery = Math.Min(output[i] * .06, investment * .55) + reinvested;
            var funding = liquidity * (1 - .45 * stress);
            var orders = output[i] * share.Imports * funding;
            // Opening trade already excludes suppliers under an embargo.
            // New restrictions after the opening still reduce completed sales.
            var weights = partners.Select(j => TradeAccess.Fraction(world.Countries[j].Id, country.Id,
                _scenario.Start, TradeSector.Industry) * output[j] *
                (1 + 3 * (CivilRelations.Link(country, world.Countries[j].Id)?.Commerce ?? 0))).ToArray();
            var total = weights.Sum();
            if (total <= 0) continue;
            double machines = 0, inputs = 0, goods = 0, services = 0, sales = 0;
            foreach (var (index, j) in partners.Index())
            {
                var partner = world.Countries[j];
                var key = BilateralDiplomacy.Key(country.Id, partner.Id);
                if (disputes.GetValueOrDefault(key) is { WarSince: not null, PeaceOn: null }) continue;
                var weight = weights[index] / total;
                if (restrictions.Contains((country.Id, partner.Id)) || restrictions.Contains((partner.Id, country.Id)))
                    weight *= .45;
                double Access(TradeSector sector) => TradeAccess.Fraction(partner.Id, country.Id, month, sector);
                var value = orders * weight * Access(TradeSector.Payments);
                var commercial = rates == null ? 1 : Math.Pow(rates.Statistical / rates.Commercial, .35);
                var priority = rates == null ? 1 : Math.Min(1.25, Math.Pow(rates.Statistical / rates.Official, .2));
                var industrial = value * Access(TradeSector.Industry);
                var equipment = (.26 * industrial + machinery * funding * weight *
                    Access(TradeSector.Payments) * Access(TradeSector.Industry)) * commercial;
                var intermediate = .32 * industrial * priority;
                var consumer = .24 * industrial * commercial;
                var service = .18 * value * Access(TradeSector.Services) * commercial;
                var invoice = equipment + intermediate + consumer + service;
                if (invoice > 0)
                {
                    var fill = Math.Min(1, supply[j] / invoice);
                    machines += equipment * fill;
                    inputs += intermediate * fill;
                    goods += consumer * fill;
                    services += service * fill;
                    record(j, i, invoice * fill);
                    supply[j] = Math.Max(0, supply[j] - invoice * fill);
                }
                var sale = Math.Min(demand[j], output[i] * share.Exports * weight *
                    TradeAccess.Fraction(country.Id, partner.Id, month, TradeSector.Industry));
                if (sale <= 0) continue;
                record(i, j, sale);
                sales += sale;
                demand[j] -= sale;
            }
            accounts[i].Other = new(machines, inputs, goods, services, sales);
        }
    }
}
