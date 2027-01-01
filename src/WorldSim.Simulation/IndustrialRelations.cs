using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class IndustrialRelations
{
    internal static string Sector(string name) => name switch
    {
        "Transport" => "transport",
        "Tourism" or "IT and communications" or "Finance" or "Other services" => "services",
        _ => "industry"
    };

    // The levy is a reduction in percentage points. Leave is in days per working year.
    internal static double Rate(WorkplaceDeal deal, DateOnly on)
    {
        int months = 12 * (on.Year - deal.SignedOn.Year) + on.Month - deal.SignedOn.Month;
        return deal.Kind switch
        {
            "raise" => .01 * deal.Amount * Math.Clamp(1 + months / 12, 1, deal.Years) / deal.Years,
            "leave" => deal.Amount / 240d,
            _ => deal.Amount * .01
        };
    }

    internal static double Cost(LabourBranch branch, string kind, int amount) =>
        kind == "levy" || kind == "raise" && branch.Sector == "public" ? branch.Payroll * amount / 100 : 0;

    internal static bool Agreement(CountryState c, LabourBranch b, string kind, int amount, int years, double cap)
    {
        if (b.Opened == null || b.Contract != null || amount is < 1 or > 10 || years is < 1 or > 3 ||
            kind is not ("raise" or "hours" or "leave" or "levy") || kind == "levy" && amount > 3) return false;
        // An offer has to satisfy the employees and the employer independently.
        var value = kind switch { "leave" => amount / 2d, "levy" => 1.6 * amount, _ => amount };
        if (value < b.Demand * (.45 + .22 * b.Density + .04 * (years - 1))) return false;
        if (kind == "levy" && (c.Budget?.PayrollContributions ?? 0) <= 0) return false;
        if (Cost(b, kind, amount) > cap) return false;
        if (b.Sector == "public") return kind == "raise" || kind == "levy" || value <= 5;
        if (kind == "levy") return true;
        var branches = c.EconomyReport?.Industries ?? [];
        var margin = branches.Where(x => Sector(x.Name) == b.Sector).Sum(x => x.Profit) / Math.Max(.001, b.Payroll);
        var room = 2 + 5 * Math.Clamp(margin, -.3, 1) + Math.Min(3, b.Months) + 1.5 * (years - 1);
        return value <= room;
    }

    internal static LabourBranch Sign(LabourBranch b, string kind, int amount, int years, DateOnly on, long mandate)
    {
        var limit = Cost(b, kind, amount);
        var contract = new WorkplaceDeal(kind, amount, years, on, on.AddYears(years), limit, mandate, kind == "raise" ? limit / years : limit);
        return b with
        {
            Contract = contract,
            Opened = null,
            Months = 0,
            Absent = 0,
            Demand = 0,
            LastEnd = on,
            Pressure = Math.Max(0, b.Pressure - 35)
        };
    }

    internal static ImmutableArray<LabourBranch> Close(CountryState c, DateOnly on, double civilPay,
        bool delegated, double available, int seed)
    {
        var report = c.EconomyReport!;
        var gov = c.Institutions!.Government!;
        var reach = LabourAction.Reach(c, gov.Organization);
        var before = c.PublicAffairs?.Unions ?? [];
        var result = ImmutableArray.CreateBuilder<LabourBranch>(4);
        // AnnualWageGrowth already measures the change in the inflation-adjusted median wage.
        var realWageLoss = Math.Clamp(-(report.AnnualWageGrowth ?? 0), -.10, .25);
        var hardship = Math.Clamp(c.Development?.Pressure?.Severity ?? 0, 0, 1);
        var labour = report.Labour;
        var jobs = Math.Max(0, labour.Workforce - labour.Unemployed);
        var total = report.Industries.Sum(i => i.Workers);
        var averagePay = report.Industries.Sum(i => i.Payroll) / Math.Max(1, total);
        var publicShare = Math.Clamp(civilPay / Math.Max(.001, civilPay + report.Industries.Sum(i => i.Payroll)), 0, .6);
        foreach (var sector in new[] { "public", "industry", "transport", "services" })
        {
            var payroll = sector == "public" ? civilPay : 0d;
            double count = 0, organized = 0, losses = 0;
            foreach (var i in report.Industries)
                if (Sector(i.Name) == sector)
                {
                    count += i.Workers;
                    payroll += i.Payroll;
                    losses += Math.Max(0, -i.Profit);
                    organized += i.Workers * (.6 * i.PublicShare + .4 * i.Concentration);
                }
            var workers = jobs * (sector == "public" ? publicShare : (1 - publicShare) * count / Math.Max(1, total));
            if (payroll <= 0 || workers < 1) continue;
            var old = before.FirstOrDefault(b => b.Sector == sector);
            var target = Math.Clamp(reach * (.48 + (sector == "public" ? .55 : organized / Math.Max(1, count))), 0, .95);
            var density = old == null ? target : .92 * old.Density + .08 * target;
            var members = (long)Math.Round(workers * density);
            if (members == 0) continue;
            var shortage = sector == "public" && c.Budget?.PaymentArrears > 0;
            var disparity = sector == "public" || averagePay <= 0 ? 0 :
                Math.Clamp(1 - payroll / Math.Max(1, count) / averagePay, -.5, .6);
            var distress = Math.Min(1, losses / payroll);
            var pressure = Math.Clamp(9 + 12 * disparity + 10 * distress + 170 * realWageLoss + 33 * hardship + .43 * gov.Protest + (shortage ? 35 : 0) +
                .2 * (50 - (c.Politics?.Trust ?? 50)) - (c.PublicAffairs?.Memory.FirstOrDefault(m => m.Group == "labour")?.Balance ?? 0) * .3, 0, 100);
            if (c.PublicAffairs?.Production is { } system)
                pressure = Math.Clamp(pressure + 18 * system.Opposition + 10 * system.Displacement -
                    6 * system.Bargaining, 0, 100);
            if (old != null) pressure = .62 * old.Pressure + .38 * pressure;
            var contract = old?.Contract;
            if (contract?.Until <= on) contract = null;
            if (contract != null)
            {
                var cost = Math.Min(contract.MonthlyCeiling, payroll * Rate(contract, on));
                var missed = cost > available || cost > 0 && c.PublicAccounts?.Law.Status == "Shutdown";
                if (!missed) available -= cost;
                contract = contract with { LastPaid = missed ? 0 : cost, Missed = missed ? contract.Missed + 1 : 0 };
                if (contract.Missed >= 3) { contract = null; pressure = Math.Max(65, pressure); }
            }
            var opened = old?.Opened;
            if (pressure < 27 || contract != null) opened = null;
            if (opened == null && pressure >= 44 && contract == null && (old?.LastEnd == null ||
                on.DayNumber - old.LastEnd.Value.DayNumber >= 90)) opened = on;
            var demand = opened == null ? 0 : Math.Clamp((int)Math.Round((pressure - 30) / 6), 1, 10);
            var funds = Math.Clamp((old?.FundDays ?? 4 + 12 * density) + .15 - (old?.Absent ?? 0) * 12 / Math.Max(.01, density), 0, 30);
            var strike = opened != null && on > opened && (funds > 0 || pressure >= 80) &&
                RandomEventCalendar.Sample(seed, on, "labour/" + sector, c.Id) <
                Math.Clamp((pressure - 36) / 95 + .36 * density + (old?.Months > 0 ? .22 : 0), 0, .96);
            var branch = new LabourBranch(sector, members, density, funds, pressure, strike ? (old?.Months ?? 0) + 1 : 0,
                demand, payroll, strike ? Math.Min(.5, density * (.15 + pressure / 220) * Math.Min(1, .2 + funds / 3)) : 0,
                !strike && old?.Months > 0 ? on : old?.LastEnd, contract, opened);
            // Simulated governments can negotiate too, without displacing a player's decision.
            if (!delegated && branch.Months >= 2 && on.Year < 9997)
            {
                var amount = Math.Max(1, (int)Math.Ceiling(.75 * demand));
                if (Agreement(c, branch, "raise", amount, 2, available))
                {
                    branch = Sign(branch, "raise", amount, 2, on, 0);
                    available -= branch.Contract!.MonthlyCeiling;
                }
            }
            result.Add(branch);
        }
        return result.ToImmutable();
    }

    internal static double FreightLoss(CountryState c) =>
        c.PublicAffairs?.Unions.FirstOrDefault(b => b.Sector == "transport") is { } branch
            ? LostTime(branch, c.PublicAffairs.Reviewed ?? default) : 0;

    internal static bool General(CountryState c) => c.PublicAffairs is { } publicLife &&
        publicLife.Unions.Count(b => b.Months > 0) >= 2 && publicLife.Unions.Sum(b => b.Absent) >= .18;

    internal static double LostTime(LabourBranch b, DateOnly on) =>
        b.Contract is { Kind: "hours" or "leave" } deal && on < deal.Until ? Rate(deal, on) : b.Absent;

    internal static double Wage(LabourBranch b, DateOnly on) =>
        b.Contract is { Kind: "raise" } deal && on < deal.Until ?
            b.Sector == "public" ? Math.Min(Rate(deal, on), deal.LastPaid / Math.Max(.001, b.Payroll)) : Rate(deal, on) : 0;
}
