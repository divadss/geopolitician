using System.Text.Json;
using WorldSim.Core;
using WorldSim.Data;
using WorldSim.Simulation;

namespace WorldSim.Cli;

// The perturbations are CLI inputs. There is no scenario switch in the economy.
internal static class EconomicPanel
{
    private static readonly string[] Targets = ["ARG", "ZWE", "JPN", "GRC", "USA", "CHN", "VEN", "NGA", "DEU", "CZE"];
    private sealed class Year
    {
        public double Output, Prices, Sales, Purchases, Jobs, Stress, Population;
        public int Months, Bank, Fx, Default;
    }

    internal static int Run(string[] args)
    {
        if (args.Length != 5 || !int.TryParse(args[3], out int seed) || !int.TryParse(args[4], out int months)
            || months < 1 || !(Targets.Contains(args[2]) || args[2] is "free" or "world" or "tax" or "roll" or "wells" or "property")) return 2;
        var mode = args[2];
        var scenario = ScenarioLoader.Load(args[1]) with { EventSeed = seed };
        if (scenario.Id != "world-2000" || scenario.ReferenceExperiment || scenario.Countries.Length != 198)
            throw new InvalidDataException("Expected full free World 2000");
        foreach (var def in scenario.Countries)
            if (!double.IsFinite(def.OpeningDebtMillions) || def.OpeningDebtMillions < 0 ||
                def.Regions.Sum(x => x.MonthlyOutputMillions) <= 0)
                throw new InvalidDataException($"Invalid opening debt or output {def.Id}");
        var engine = new WorldEngine(scenario);
        var world = engine.Create();
        var year = new Dictionary<string, Year>();
        var end = scenario.Start.AddMonths(months);
        int month = 0;
        while (world.Date < end)
        {
            if (world.Date.Day == 1 && month == 2 && mode == "world")
                world = WarSeries.WorldConflict(scenario, engine, world);
            if (world.Date.Day == 1 && month == 2 && mode == "wells")
            {
                // A physical outage affects crude production, not the
                // manufacturing order book. Remaining deposits are unchanged.
                var power = world.Power!;
                var producers = power.Countries.ToDictionary();
                var oil = producers["VEN"];
                var fuels = (FuelBook[])oil.Fuels.Clone();
                fuels[0] = fuels[0] with { Capacity = .35 * fuels[0].Capacity };
                producers["VEN"] = oil with { Fuels = fuels };
                world = world with { Power = power with { Countries = producers } };
            }
            if (world.Date.Day == 1 && month == 2 && mode == "tax")
            {
                var order = new InterventionOrder(new Guid(1,0,0,new byte[8]), new Guid(2,0,0,new byte[8]),
                    "CZE", "incomeTax", 8000, 1, 1);
                world = engine.Intervene(world, order, new(true, 1, [])).World;
            }
            if (world.Date.Day == 1 && month == 2 && mode == "GRC")
            {
                var members = world.Europe!.Countries.ToDictionary();
                var currency = scenario.Countries.Single(z => z.Id == mode).CurrencyId;
                var ratio = world.Currencies.Single(z => z.Id == currency).UnitsPerDollar /
                    world.Currencies.Single(z => z.Id == "EUR").UnitsPerDollar;
                members[mode] = members[mode] with { Euro = true, EuroSince = world.Date, EuroRatio = ratio };
                world = world with { Europe = world.Europe with { Countries = members } };
            }
            if (world.Date.Day == 1 && month is >= 2 and < 8 && mode is not ("free" or "world" or "tax" or "wells"))
            {
                var id = mode switch { "roll" => "ARG", "property" => "CHN", _ => mode };
                var c = world.Countries.Single(z => z.Id == id);
                var r = c.EconomyReport!;
                var l = r.Links!;
                var x = r.External;
                var f = r.Finance;
                var q = r.Crisis ?? new FinancialCrisis(0, 0, 0, l.Fx.Quote, 0, false, 0, 0, 0, 1, 0);
                EconomicReport Shock() => mode switch
                {
                    "ARG" or "GRC" or "roll" => r with { Funding = r.Funding! with { Stress = .95 },
                        Treasury = r.Treasury with { ForeignBidShare = 0 },
                        Links = l with { Bonds = l.Bonds with { Access = .04 } } },
                    "ZWE" => r with { Crisis = q with { PriceImpulse = .65, CurrencyStress = 1 },
                        External = x with { Credibility = .04 } },
                    "JPN" => r with { DemandFactor = .85 },
                    "USA" => r with { Finance = f with { DefaultPremium = .04, RunShare = .05 },
                        Links = l with { Credit = l.Credit with { MortgageRate = .16 } } },
                    "property" when month >= 5 => r with
                    {
                        Funding = r.Funding! with { Stress = .8 },
                        Finance = f with { DefaultPremium = .04, RunShare = .05 },
                        Links = l with { Credit = l.Credit with { FixedCoupon = .15, MortgageRate = .15 } }
                    },
                    "CHN" or "property" => r with { Links = l with { Credit = l.Credit with { Speculation = 1 } },
                        Finance = f with { CreditBoom = true } },
                    "VEN" => r with { Links = l with { ExportFactor = .15 } },
                    "NGA" => r with { External = x with { FrozenUsd = .97 * x.ReservesUsd },
                        Links = l with { Fx = l.Fx with { LiquidUsd = .03 * x.ReservesUsd, Shortage = .97 } } },
                    "DEU" or "CZE" => r with { CapacityFactor = .72, Links = l with { OrderFactor = .65 } },
                    _ => r
                };
                var changed = c with { EconomyReport = Shock() };
                if (month == 2 && mode == "roll")
                {
                    // Same principal and creditors as the other Argentine run.
                    // Concentrate the existing short book in the next quarter.
                    var dates = BondMaturities.Reconcile(c.Maturities, r.Treasury)!;
                    var tranche = r.Treasury.ShortBonds / 3;
                    var wall = new double[12];
                    wall[0] = wall[1] = tranche;
                    wall[2] = r.Treasury.ShortBonds - 2 * tranche;
                    changed = changed with { Maturities = dates with { ShortTerm = [.. wall] } };
                }
                world = world with { Countries = world.Countries.Replace(c, changed) };
            }
            world = engine.Advance(world, true);
            if (world.Date.Day != 1) continue;
            month++;
            if (month % 12 == 0) Console.Error.WriteLine($"{world.Date:yyyy-MM-dd} {month}");
            double imports = 0, exports = 0, output = 0;
            int wars = 0;
            var rows = new List<object>();
            foreach (var c in world.Countries)
            {
                if (c.EconomyReport is not { Links: { } l } r) continue;
                var h = r.History[^1];
                var x = r.External;
                if (month == 1 && Math.Abs(r.Treasury.ShortBonds + r.Treasury.MediumBonds + r.Treasury.LongBonds - c.Debt)
                        > 1e-6 * Math.Max(1, c.Debt))
                    throw new InvalidDataException($"{world.Date} {c.Id} sovereign debt buckets");
                if (Math.Abs(l.Fx.LiquidUsd + l.Fx.PledgedUsd + l.Fx.FrozenUsd - x.ReservesUsd)
                        > 1e-7 * Math.Max(1, x.ReservesUsd) ||
                    x.ReservesUsd < 0 || l.Fx.LiquidUsd < 0 || h.Prices <= 0 ||
                    !double.IsFinite(h.Real + h.Prices + x.ReservesUsd + r.Treasury.DebtRatio) ||
                    l.Producers.Any(p => p.Inputs < 0) ||
                    Math.Abs(l.Banks.Sum(b => b.InterbankAssets - b.InterbankDebt)) > 1e-7 * Math.Max(1, h.Nominal))
                    throw new InvalidDataException($"{world.Date} {c.Id} inconsistent balances");
                imports += x.ImportsUsd;
                exports += x.ExportsUsd;
                output += h.Real;
                if (l.Defence.Wars.Length > 0) wars++;
                if (!year.TryGetValue(c.Id, out var a)) year[c.Id] = a = new();
                a.Months++;
                a.Output += h.Real;
                a.Prices += h.Prices;
                a.Sales += x.ExportsUsd;
                a.Purchases += x.ImportsUsd;
                a.Jobs += h.Employment;
                a.Population += c.Development?.Observation.Population ?? 0;
                a.Stress = Math.Max(a.Stress, r.Funding?.Stress ?? 0);
                if (r.Crisis?.BankingStress >= .5) a.Bank++;
                if (r.Crisis?.CurrencyStress >= .5) a.Fx++;
                if (r.Treasury.DistressMonths >= 3 || c.Budget?.DebtRelief > 0) a.Default++;
                if (month % 12 != 0 && (month > 24 || !Targets.Contains(c.Id))) continue;
                rows.Add(new { c.Id, a.Months, a.Output, a.Prices, a.Sales, a.Purchases, a.Jobs, a.Population,
                    a.Bank, a.Fx, a.Default, a.Stress, r.Treasury.DistressMonths,
                    r.Treasury.Restructured, r.Housing.Unfinished, r.Housing.ForcedSales, r.Finance.Mortgages,
                    l.Credit.Run, l.Credit.Rescue, l.Cycle?.CreditScar, l.Cycle?.ExpectedPrices, l.Cycle?.Investment,
                    r.Treasury.ShortBonds, r.Treasury.MediumBonds, r.Treasury.LongBonds, r.Treasury.ForeignCurrency, x.ReservesUsd, r.Treasury.DebtRatio,
                    h.Real, h.Nominal, price = h.Prices, housing = r.Housing.Price, fStress = l.Banks.Max(b => b.Stress),
                    c.IncomeTaxRate, r.Households.Poverty, r.DemandFactor, x.ExportsUsd, x.ImportsUsd,
                    liquid = l.Fx.LiquidUsd, rate = l.Credit.MortgageRate, access = l.Bonds.Access,
                    c.GovernmentSupport, investmentShare = c.Development?.InvestmentShare });
            }
            if (Math.Abs(imports - exports) > 1e-7 * Math.Max(1, imports) || output <= 0)
                throw new InvalidDataException($"{world.Date} world settlement {imports} {exports}");
            Console.WriteLine(JsonSerializer.Serialize(new { mode, seed, month, world.Date, imports, exports, output, wars, rows }));
            if (month % 12 == 0) year.Clear();
        }
        return 0;
    }
}
