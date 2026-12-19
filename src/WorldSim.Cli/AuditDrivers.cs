using WorldSim.Core;

namespace WorldSim.Cli;

// Diagnostic subtotals stay in the CLI. Keep separately settled energy,
// food and travel outside the funnel for other goods and services.
internal sealed class AuditDrivers
{
    private double _orders, _funded, _approved, _matched, _delivered;
    private double _current, _fdi, _official, _credit, _portfolio, _reserves;
    private double _output, _labour, _productivity, _utilization, _inputs, _informal, _cash;
    private int _months;

    public void Add(CountryState country)
    {
        if (country.EconomyReport is not { } report) return;
        _months++;
        var fx = report.External;
        if (fx.Other is { Orders: { } order } basket)
        {
            _orders += order.RequestedUsd;
            _funded += order.FundedUsd;
            _approved += order.ApprovedUsd;
            _matched += order.MatchedUsd;
            _delivered += basket.Purchases;
        }
        var net = fx.TradeCredit is { } loan ? loan.DrawUsd - loan.RepaidUsd : 0;
        _current += fx.CurrentUsd;
        _fdi += fx.InvestmentInUsd - fx.InvestmentOutUsd;
        _official += country.Progress?.Finance.NetBorrowingUsd ?? 0;
        _credit += net;
        _portfolio += fx.PortfolioUsd - net;
        _reserves -= fx.InterventionUsd;
        if (country.Progress?.Course?.Changes is { } change)
        {
            _output += change.Output;
            _labour += change.Employment;
            _productivity += change.Productivity;
        }
        if (country.Progress?.Review?.Network is { Sectors.Length: > 0 } network)
        {
            _utilization += network.Sectors.Average(s => s.Utilization);
            _inputs += network.Sectors.Average(s => s.InputCoverage);
            _cash += network.Sectors.Sum(s => s.CashUsed);
        }
        _informal += report.Livelihoods?.InformalWorkers ?? 0;
    }

    public object Summary(CountryState c) => new
    {
        months = _months,
        orders = _orders,
        financeGap = _orders - _funded,
        currencyGap = _funded - _approved,
        supplyGap = _approved - _matched,
        accessGap = _matched - _delivered,
        delivered = _delivered,
        current = _current,
        fdi = _fdi,
        official = _official,
        tradeCredit = _credit,
        otherPortfolio = _portfolio,
        reserveFlow = _reserves,
        monthlyOutputSum = _output,
        monthlyEmploymentSum = _labour,
        monthlyProductivitySum = _productivity,
        utilization = _utilization / Math.Max(1, _months),
        inputCoverage = _inputs / Math.Max(1, _months),
        informalWorkers = _informal / Math.Max(1, _months),
        cashUsed = _cash,
        mix = c.Progress?.Review?.Network?.Mix
    };
}
