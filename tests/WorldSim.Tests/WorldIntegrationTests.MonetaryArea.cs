using WorldSim.Core;
using WorldSim.Simulation;

namespace WorldSim.Tests;

public sealed partial class WorldIntegrationTests
{
    [Theory]
    [InlineData("FRA", 10)]
    [InlineData("DEU", -10)]
    public void InternalTradeSettlesWithoutCurrencyDemand(string id, double flow)
    {
        var c = February.Value.Countries.Single(country => country.Id == id);
        ExternalAccounts Close(double trade, double shared) => EconomicFinance.External(c, 100,
            20 + trade, 20, 0, 0, 0, 0, .02, .02, false, 1, commonCurrency: true,
            euroMember: true, internalTradeUsd: shared);
        var original = Close(0, 0);
        var domestic = Close(flow, flow);
        Assert.Equal(original.PortfolioUsd - flow, domestic.PortfolioUsd, 9);
        Assert.Equal(original.TradeUsd + flow, domestic.TradeUsd, 9);
        Assert.Equal(original.ExchangePressure, domestic.ExchangePressure, 9);
        Assert.NotEqual(original.ExchangePressure, Close(flow, 0).ExchangePressure);
    }

    [Fact]
    public void ReserveDemandCannotFinanceTheSameDeficitTwice()
    {
        var c = February.Value.Countries.Single(country => country.Id == "DEU");
        var institutions = c.Institutions!;
        var practice = institutions.Practice;
        var open = c with
        {
            Access = null,
            Institutions = institutions with { Practice = practice with { Axes = practice.Axes with { InternationalOpenness = 100 } } }
        };
        double Pressure(double imports)
        {
            var account = EconomicFinance.External(open, 100, 20, imports, 0, 0, 0, 0,
                .02, .02, false, 1, commonCurrency: true, euroMember: true);
            return account.ExchangePressure + account.ExcessExchangePressure;
        }
        var neutral = Pressure(20);
        Assert.True(Pressure(30) > neutral);
        Assert.True(Pressure(10) < neutral);
    }

    [Fact]
    public void TradeInvoicesChangeCurrencyAtAdoptionWithoutChangingTheReportingUnit()
    {
        var world = February.Value;
        var members = world.Europe!.Countries.ToDictionary();
        var currencies = Scenario.Countries.ToDictionary(c => c.Id, c => c.CurrencyId);
        var engine = new WorldEngine(Scenario) { TradeTrial = new(FxCrisis: "SWE") };
        TradeInvoice[] Sales(DateOnly since)
        {
            members["SWE"] = members["SWE"] with { Euro = true, EuroSince = since, EuroRatio = 8.4 };
            var close = world with { Europe = world.Europe with { Countries = members } };
            var books = world.Countries.Select(_ => new WorldEngine.CrossBorder()).ToArray();
            engine.OtherCommerce(close, books, (_, _, _) => { }, null, null);
            return [.. books.Index().Where(p => currencies[world.Countries[p.Index].Id] == "EUR")
                .SelectMany(p => p.Item.Merchandise!.Invoices).Where(i => i.Seller == "SWE" && i.Amount > 0)];
        }
        var before = Sales(world.Date);
        var after = Sales(world.Date.AddMonths(-1));
        Assert.NotEmpty(before);
        Assert.NotEmpty(after);
        // A distressed seller can already invoice in the buyer's currency.
        // Before adoption both kinds of invoice still carry exchange risk.
        Assert.Contains(before, bill => bill.Currency == "SEK");
        Assert.All(before, bill => Assert.True(bill.CurrencyRisk > 0));
        var euro = world.Currencies.Single(c => c.Id == "EUR");
        Assert.All(after, bill =>
        {
            Assert.Equal("EUR", bill.Currency);
            Assert.Equal(0, bill.CurrencyRisk);
            Assert.Equal(euro.UnitsPerDollar, bill.Fx);
        });
        Assert.Equal("SEK", Scenario.Countries.Single(c => c.Id == "SWE").CurrencyId);
        Assert.Equal(before.Select(v => (v.Currency, v.CurrencyRisk)),
            Sales(world.Date).Select(v => (v.Currency, v.CurrencyRisk)));
    }

    [Fact]
    public void CurrencyAreaNetsPaymentPressureAtTheCommonQuoteAndKeepsPegs()
    {
        var world = February.Value with { Date = new(2000, 2, 29) };
        var engine = new WorldEngine(Scenario);
        var members = Scenario.Countries.Index().Where(p => p.Item.CurrencyId == "EUR")
            .Select(p => p.Index).ToArray();
        int Index(string country) => Scenario.Countries.IndexOf(Scenario.Countries.Single(c => c.Id == country));
        double Output(int i) => world.Countries[i].Development!.Observation.NominalOutputUsd;
        var left = Index("DEU");
        var right = Index("FRA");
        var total = members.Sum(Output);
        var unit = .12 * Math.Min(Output(left), Output(right));
        Assert.True(total > 2 * unit && unit > 0);

        CurrencyState[] Close(double a, double b)
        {
            var states = world.Countries.ToArray();
            foreach (var i in members)
            {
                var old = states[i];
                var report = old.EconomyReport!;
                var pressure = (i == left ? a : i == right ? b : 0) * unit / Output(i);
                var capped = MarketDynamics.LimitExchangePressure(pressure);
                states[i] = old with
                {
                    EconomyReport = report with
                    {
                        External = report.External with
                        {
                            ExchangePressure = capped,
                            ExcessExchangePressure = pressure - capped
                        }
                    }
                };
            }
            return [.. engine.Advance(world with { Countries = [.. states] }, true).Currencies];
        }
        static CurrencyState Quote(CurrencyState[] close, string id) => close.Single(c => c.Id == id);
        var offset = Close(1, -1);
        // A payment exceeding the small member's limit still cancels when
        // the larger economy receives the same dollars.
        var largeOffset = Close(3, -3);
        Assert.Equal(Quote(offset, "EUR").UnitsPerDollar, Quote(largeOffset, "EUR").UnitsPerDollar, 8);
        var positive = Close(1, 1);
        var negative = Close(-1, -1);
        var difference = 4 * unit / total * MarketDynamics.ExchangePressureResponse *
            world.Currencies.Single(c => c.Id == "EUR").UnitsPerDollar;
        Assert.Equal(difference, Quote(positive, "EUR").UnitsPerDollar - Quote(negative, "EUR").UnitsPerDollar, 7);
        Assert.Equal(Quote(offset, "EUR").UnitsPerDollar,
            (Quote(positive, "EUR").UnitsPerDollar + Quote(negative, "EUR").UnitsPerDollar) / 2, 7);
        foreach (var close in new[] { positive, negative, offset })
        {
            Assert.Equal(1, Quote(close, "USD").UnitsPerDollar);
            foreach (var id in new[] { "XOF", "XAF" })
            {
                var peg = Scenario.Currencies.Single(c => c.Id == id).Peg!;
                Assert.Equal(Quote(close, peg.Anchor).UnitsPerDollar * peg.Ratio, Quote(close, id).UnitsPerDollar, 7);
            }
        }
    }
}
