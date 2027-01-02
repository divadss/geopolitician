using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static double Fraction(double x) => Math.Clamp(x, 0, 1);

    private (WorldState World, StateReceipt Receipt) ProductionInstruction(WorldState world, PlayerState player,
        CountryState c, CabinetPlan plan, PlayerOrder order)
    {
        var cmd = order.Cabinet!;
        var office = player.Office!;
        var life = c.PublicAffairs ?? new();
        ProductionPolicy? policy = cmd.Mode switch
        {
            "auto" => null,
            "market" or "public" or "workers" or "mixed" or "restore" when
                (cmd.Area == "all" || EnterpriseEconomy.Names.Contains(cmd.Area)) &&
                cmd.Key is "industry" or "services" or "essentials" or "balanced" &&
                cmd.Group is "none" or "strategic" or "jobs" &&
                cmd.Metric is "gradual" or "rapid" or "seize" or "bonds" &&
                (cmd.Metric is not ("seize" or "bonds") || cmd.Mode == "public") &&
                cmd.Amount is >= 0 and <= 100 && cmd.Threshold is >= 0 and <= 100 &&
                cmd.Priority is >= 0 and <= 100 && cmd.Days is >= 1 and <= 5 && cmd.Comparison is "on" or "off" =>
                new(cmd.Mode, cmd.Area!, cmd.Key, cmd.Amount, cmd.Threshold, cmd.Priority, cmd.Group,
                    cmd.Metric, cmd.Days, cmd.Comparison == "on"),
            _ => throw BadInstruction()
        };
        var cost = policy?.Method == "seize" ? 9 : 3;
        if (policy == life.EconomicPolicy || c.Institutions is not { HasState: true, Transition: null } s ||
            c.Budget == null || c.PublicAccounts == null || office.Leader.Capital < cost ||
            (policy?.Method == "seize" && s.Practice.Axes.ExecutiveChecks >= 60) ||
            !CabinetConsent(world, player, order.Id, "budget", "Economy", cost, 0))
            throw BadInstruction();
        c = c with { PublicAffairs = life with { EconomicPolicy = policy, EconomicSince = world.Date } };
        world = world with { Countries = world.Countries.SetItem(_countryIndex[c.Id], c), Events = [], Revision = world.Revision + 1 };
        office = office with { Leader = office.Leader with { Capital = office.Leader.Capital - cost } };
        plan = Logged(plan, new(world.Date, "ownership", "budget", "completed", Subject: cmd.Mode));
        return (StorePlan(world, player with { Office = office }, plan),
            new(order.Id, player.Id, order.Action, world.Date, "completed", "ownership", order.Mandate));
    }

    private static bool Industrial(int i) => i < 9 || i == 14;
    private static bool Strategic(int i) => i is 1 or 2 or 9 or 10;

    // Preserve individual branch differences when parliament changes the parent portfolio.
    // Remaining headroom determines each branch's share of a common transfer.
    internal static OwnershipShares Rebase(OwnershipShares branch, OwnershipShares previous, OwnershipShares current)
    {
        if (previous == current) return branch;
        double Kept(double value, double from, double to) => from > 0 ? value * Math.Min(1, to / from) : 0;
        var a = Kept(branch.Private, previous.Private, current.Private);
        var b = Kept(branch.Public, previous.Public, current.Public);
        var d = Kept(branch.Cooperative, previous.Cooperative, current.Cooperative);
        var e = Kept(branch.Common, previous.Common, current.Common);
        var gain = Math.Max(0, current.Private - previous.Private) + Math.Max(0, current.Public - previous.Public) +
            Math.Max(0, current.Cooperative - previous.Cooperative) + Math.Max(0, current.Common - previous.Common);
        if (gain < 1e-12) return branch;
        var spare = Math.Max(0, 1 - a - b - d - e) / gain;
        return new(a + spare * Math.Max(0, current.Private - previous.Private),
            b + spare * Math.Max(0, current.Public - previous.Public),
            d + spare * Math.Max(0, current.Cooperative - previous.Cooperative),
            e + spare * Math.Max(0, current.Common - previous.Common));
    }

    internal CountryState SettleProduction(WorldState world, int index, CountryState c, DateOnly month,
        ImmutableArray<RegionState>.Builder regions, bool war)
    {
        var life = c.PublicAffairs ?? new();
        var last = life.Production;
        if (last?.Month >= month || c.Institutions is not { HasState: true } s || c.Budget is not { } budget ||
            c.EconomyReport is not { Industries.Length: 15 } report) return c;
        var p = life.EconomicPolicy;
        var rules = s.Practice;
        var axes = rules.Axes;
        var start = last == null || life.EconomicSince > last.Month || month >= last.Review ? month : last.Started;
        var review = start.Year + (p?.Years ?? 4) > 9999 ? DateOnly.MaxValue : start.AddYears(p?.Years ?? 4);
        var admin = (c.Society?.Administration ?? 50) / 100;
        var graft = (c.Politics?.Power.Corruption ?? 50) / 100;
        var checks = axes.ExecutiveChecks / 100;
        var appointments = (c.Politics?.Direction?.Appointments ?? 0) * (1 - checks);
        var education = c.Development?.Education ?? .5;
        var quality = Fraction(.18 + .44 * admin + .22 * education + .2 * axes.Economic.Contracts / 100 -
            .24 * graft - .15 * appointments + .06 * Fraction(c.Society?.Civic?.TechCycle ?? 0));
        var blocked = s.Transition != null || s.ContractReform is { Progress: > 0 } ||
            c.PublicAccounts?.Law.Status == "Shutdown" || c.Assembly?.Caretaker == true;
        var previousPlan = last?.Planning ?? c.Access?.Planning ?? Math.Max(0, (55 - axes.MarketCoordination) / 55);
        var goal = p?.Planning / 100d ?? Math.Max(c.Access?.Planning ?? Math.Max(0, (55 - s.Laws.Axes.MarketCoordination) / 55),
            c.Politics?.Direction?.Controls ?? 0);
        var rate = blocked ? 0 : (.06 + .14 * quality) * (p?.Method == "rapid" ? 2 : 1);
        var planning = previousPlan + rate * (goal - previousPlan);
        var previousPrice = last?.Prices ?? previousPlan;
        var prices = previousPrice + rate * ((p?.PriceControl / 100d ?? planning) - previousPrice);
        var opening = rules.Ownership;
        var pool = OutputOf(c);
        var cash = blocked || budget.PaymentArrears > 0 ? 0 : world.PlayerStates?.Find(c.Id)?.Office is { } cabinet
            ? FreeCash(c, cabinet) : budget.GrantCapacity;
        var areas = OfficeRegions(world, index);
        double savings = 0, assets = 0;
        foreach (var area in areas)
            if (regions[area].Accounts is { } a)
            {
                savings += Math.Max(0, a.HouseholdSavings);
                assets += a.ProductiveCapital * regions[area].PriceIndex;
            }
        if (assets <= 0) cash = 0;
        var headroom = p is { Strategy: "public", Method: "bonds" } && assets > 0 && !blocked &&
            budget.PaymentArrears <= 0 && report.Treasury.DebtRatio < .85 ?
            world.PlayerStates?.Find(c.Id)?.Office is { } office ? AvailableCredit(c, office) :
            Math.Max(0, (budget.BorrowingLimit ?? 0) - budget.NewBorrowing) : 0;
        var available = Math.Min(cash + headroom, .05 * pool);
        // Allocate purchase capacity across the requested portfolio without giving
        // earlier catalogue entries first refusal.
        var purchaseLimit = available / (p?.Sector == "all" ? 15 : 1);
        var saleLimit = savings / (p?.Sector == "all" ? 15 : 1);
        var branches = ImmutableArray.CreateBuilder<EquityPosition>(15);
        double bought = 0, sold = 0, rescued = 0, seized = 0, soldShare = 0, moved = 0;
        double missing = 0, above = 0, ordered = 0, hidden = 0, workers = 0, strategic = 0;
        double pay = 0, profits = 0, monopoly = 0, labourDividend = 0;
        var openness = axes.InternationalOpenness / 100;
        var resistance = last?.Opposition ?? 0;
        var pace = (p?.Method is "rapid" or "seize" ? .045 : .009) * (.4 + quality) * (1 - resistance);
        var seize = p?.Method == "seize" && axes.ExecutiveChecks < 60;
        for (var i = 0; i < report.Industries.Length; i++)
        {
            var b = report.Industries[i];
            var prior = last?.Sectors[i];
            var baseShare = Industrial(i) ? opening.Industry : opening.Services;
            var priorShare = Industrial(i) ? last?.Aggregate.Industry : last?.Aggregate.Services;
            // Each parent contains two strategic sectors. Offset their premium within the parent.
            var premium = Math.Min(baseShare.Private, baseShare.Public) * .65 *
                (Strategic(i) ? 1 : Industrial(i) ? -.25 : -2d / 3);
            var share = prior == null ? baseShare with { Private = baseShare.Private - premium, Public = baseShare.Public + premium }
                : Rebase(prior.Equity, priorShare!, baseShare);
            var claim = Math.Min(share.Public, prior?.Restitutable ?? 0);
            var valuation = assets / 15;
            if (!blocked && p != null && valuation > 0 && (p.Sector == "all" || b.Name == p.Sector))
            {
                var transfer = p.Strategy switch
                {
                    "public" when p.Method != "seize" || seize => Math.Min(share.Private, pace),
                    "market" => -Math.Min(share.Public, pace),
                    "restore" => -Math.Min(claim, pace),
                    _ => 0
                };
                if (transfer > 0)
                {
                    if (seize)
                    {
                        claim += transfer;
                        seized += transfer / 15;
                    }
                    else
                    {
                        transfer = Math.Min(transfer, Math.Min(purchaseLimit, Math.Max(0, cash + headroom - bought - rescued)) / valuation);
                        bought += transfer * valuation;
                    }
                }
                else if (transfer < 0 && p.Strategy != "restore")
                {
                    transfer = -Math.Min(-transfer, Math.Min(saleLimit, Math.Max(0, savings - sold)) / valuation);
                    sold -= transfer * valuation;
                    soldShare -= transfer / 15;
                }
                if (p.Strategy == "restore") claim += transfer;
                double mutual = 0, common = 0;
                if (p.Strategy == "workers")
                {
                    // A worker buyout needs willing domestic sellers and employee savings.
                    // A domestic private sale stays within household cash. A sale by the
                    // treasury debits household savings exactly once at settlement.
                    var foreignStake = prior?.Foreign ?? share.Private * .18 * openness;
                    var privateOffer = Math.Max(0, share.Private - foreignStake);
                    var publicOffer = Math.Max(0, share.Public - claim);
                    var offered = privateOffer + publicOffer;
                    var wageLimit = Math.Max(0, b.Payroll) * (p.Method == "rapid" ? .16 : .08);
                    var purchase = Math.Min(pace * offered, Math.Min(wageLimit, .01 * saleLimit) / valuation);
                    if (offered > 0)
                    {
                        mutual = purchase * privateOffer / offered;
                        common = purchase * publicOffer / offered;
                        sold += common * valuation;
                    }
                }
                moved += (Math.Abs(transfer) + mutual + common) / 15;
                share = new(Math.Max(0, share.Private - transfer - mutual), Math.Max(0, share.Public + transfer - common),
                    share.Cooperative + mutual + common, share.Common);
            }
            var foreign = Math.Min(share.Private, prior?.Foreign ?? share.Private * .18 * openness);
            var target = Math.Min(p?.ForeignLimit / 100d ?? 1, share.Private * .29 * openness * axes.Economic.PropertyRights / 100);
            foreign += .045 * (target - foreign);
            if (Strategic(i)) strategic += share.Public / 4;
            var loss = Math.Max(0, -b.Profit) * share.Public;
            var rescue = p?.Rescue switch
            {
                "none" => 0,
                "jobs" => .7,
                _ => Strategic(i) ? .6 : 0
            };
            var aid = Math.Min(Math.Max(0, Math.Min(cash - bought - rescued, .003 * pool - rescued)), loss * rescue);
            rescued += aid;
            var idle = b.Workers * Math.Min(.25, loss / Math.Max(.001, b.Payroll)) *
                (.32 * planning + .68 * aid / Math.Max(.001, loss));
            var profit = Math.Max(0, b.Profit);
            var dividend = profit * share.Cooperative * .55;
            labourDividend += dividend;
            pay += b.Payroll;
            profits += profit;
            workers += b.Workers;
            hidden += idle;
            monopoly += b.Concentration / 15;
            var favoured = p?.Priority switch
            {
                "industry" => Industrial(i),
                "services" => !Industrial(i),
                "essentials" => i is 0 or 1 or 9,
                _ => war && Strategic(i)
            };
            var actual = Math.Max(0, b.ValueAdded);
            var desired = b.Demand * (1 + (favoured ? .12 : .02) * planning);
            var quota = prior == null || start == month ? desired
                : Math.Clamp(prior.Quota * .97 + desired * .03, desired * .65, desired * 1.5);
            var gap = Math.Max(0, quota - actual);
            var reported = actual + gap * planning * (1 - quality) * (1 - checks);
            ordered += quota;
            missing += gap;
            above += Math.Max(0, actual - quota);
            branches.Add(new(b.Name, share, foreign, Math.Min(claim, share.Public), quota, actual, reported, dividend, idle, aid));
        }
        // Equity transfers exchange existing assets, not newly produced goods. Only
        // operating rescues count as expenditure and reach producers' cash accounts.
        if (bought + sold + rescued > 0)
        {
            // Rescue commitments use cash first. Only the remaining cash can
            // co-finance acquisitions without dipping into the reserve.
            var issue = Math.Max(0, bought - Math.Max(0, cash - rescued));
            if (issue > 0) c = SubscribeBonds(c, Math.Min(issue, headroom), duringSettlement: true);
            c = TransferCash(c, sold - bought, duringSettlement: true);
            if (rescued > 0) c = BookInvestment(c, rescued, duringSettlement: true);
            foreach (var area in areas)
            {
                var r = regions[area];
                if (r.Accounts is not { } a) continue;
                var weight = assets > 0 ? a.ProductiveCapital * r.PriceIndex / assets : 0;
                var debit = savings > 0 ? sold * Math.Max(0, a.HouseholdSavings) / savings : 0;
                regions[area] = r with
                {
                    Accounts = a with
                    {
                        HouseholdSavings = a.HouseholdSavings + bought * weight - debit,
                        BusinessCash = a.BusinessCash + rescued * weight,
                        DirectInvestment = a.DirectInvestment + rescued * weight
                    }
                };
            }
        }
        var sectors = branches.MoveToImmutable();
        OwnershipShares Total(bool industrial)
        {
            double privateEquity = 0, government = 0, cooperative = 0, shared = 0;
            var count = industrial ? 10 : 5;
            for (var i = 0; i < sectors.Length; i++)
            {
                if (Industrial(i) != industrial) continue;
                var h = sectors[i].Equity;
                privateEquity += h.Private;
                government += h.Public;
                cooperative += h.Cooperative;
                shared += h.Common;
            }
            return new(privateEquity / count, government / count, cooperative / count, shared / count);
        }
        var aggregate = moved > 0 ? new SectorOwnership(Total(true), Total(false)) : opening;
        var concentration = Fraction(monopoly * (p?.Antitrust == true ? .78 : 1));
        var diversion = Fraction(graft * (1 - checks) * (.1 + .3 * appointments + soldShare * 5));
        var capture = Fraction((last?.Capture ?? 0) * .985 + soldShare * (1 - quality) * 2 + diversion * .015);
        var scarcity = Fraction(missing / Math.Max(.001, ordered));
        var excess = Fraction(above / Math.Max(.001, ordered));
        var queues = 40 * prices * scarcity * (1 - .5 * quality);
        var hiddenRate = Fraction(hidden / Math.Max(1, workers));
        var displacement = Fraction(.83 * (last?.Displacement ?? 0) + soldShare * (.4 + hiddenRate) +
            Math.Max(0, previousPlan - planning) * hiddenRate);
        var shock = Math.Max(0, previousPrice - prices) * scarcity;
        var flight = Fraction(.87 * (last?.CapitalFlight ?? 0) + seized * 6 + moved * (1 - checks) + capture * .003);
        var labour = Fraction((pay + labourDividend) / Math.Max(.001, pay + profits));
        var inheritance = (last?.Wealth ?? report.Households.Gini) * .003 * (1 - axes.Redistribution / 125);
        var union = life.Unions.IsEmpty ? 0 : life.Unions.Average(b => b.Density + (b.Contract == null ? 0 : .15));
        var bargaining = Fraction(union + aggregate.Industry.Cooperative * .4 - .15 * concentration);
        var services = aggregate.Services.Public + aggregate.Services.Cooperative;
        var incomeGap = Fraction(report.Households.Poverty + .3 * capture);
        var housing = Fraction(1 - report.Housing.RentBurden - incomeGap * (1 - services));
        var schools = Fraction(education + .15 - incomeGap * (1 - services));
        var health = Fraction(.85 + .15 * quality - incomeGap * (1 - services));
        var mobility = Fraction((schools + health + housing) / 3 - inheritance * 80 + .05 * bargaining);
        var wealth = Fraction(.98 * (last?.Wealth ?? report.Households.Gini) +
            .02 * (.58 * report.Households.Gini + .42 * (1 - labour) + .25 * capture) + inheritance - .001 * mobility);
        var opposition = Fraction(.87 * resistance + moved * (1 + 2 * (1 - checks)) + seized * 3 +
            .25 * displacement + queues * .003 + .035 * Math.Max(0, wealth - .45));
        var reversed = p != null && opposition > .68 && c.GovernmentSupport < 35;
        var history = last?.History ?? [];
        if (history.IsEmpty || month.Month == 1)
        {
            if (history.Length >= 50) history = history.RemoveAt(0);
            history = history.Add(new(month, aggregate.Industry.Public, aggregate.Industry.Cooperative, planning));
        }
        var order = new ProductionOrder(month, start, review, planning, prices, quality, strategic, 1 - scarcity, scarcity, excess,
            queues, planning * (1 - quality) * (1 - checks), hiddenRate, rescued, flight, displacement, shock,
            capture, opposition, labour, wealth, inheritance, mobility, bargaining, housing, schools, health,
            Fraction(quality * (1 - concentration) + .12 * aggregate.Industry.Cooperative), diversion, reversed,
            aggregate, sectors, history)
        { EquityPurchases = bought - sold };
        var market = axes.MarketCoordination;
        var transferGoal = s.Laws.Axes.Redistribution;
        if (!blocked && (p != null || s.Laws.Axes.MarketCoordination != market))
            market += rate * ((p == null ? s.Laws.Axes.MarketCoordination : 100 - p.Planning) - market);
        var practice = rules with
        {
            Ownership = aggregate,
            Axes = axes with
            {
                MarketCoordination = market,
                Redistribution = axes.Redistribution + rate * (transferGoal - axes.Redistribution),
                Economic = axes.Economic with { PropertyRights = Math.Max(0, axes.Economic.PropertyRights - 80 * seized) }
            }
        };
        return c with
        {
            PublicAffairs = life with { Production = order, EconomicPolicy = reversed ? null : p },
            Institutions = s with { Practice = practice, Laws = moved > 0 ? s.Laws with { Ownership = aggregate } : s.Laws },
            GovernmentSupport = Math.Clamp(c.GovernmentSupport - 2 * (opposition - resistance) - .08 * opposition, 0, 100)
        };
    }
}
