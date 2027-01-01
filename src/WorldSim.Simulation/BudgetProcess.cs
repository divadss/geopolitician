using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Core.BudgetChapter;

namespace WorldSim.Simulation;

internal static partial class BudgetProcess
{
    internal static double Gap(FiscalMandate law, FiscalPeriod results)
    {
        if (results.Months < 12 || law.ProvisionalMonths > 0) return 0;
        var target = law.Original;
        double missed = 0;
        for (var i = 0; i <= (int)Benefits; i++)
        {
            var paid = results.Charges.Chapters[i].Total - (results.Overdue?[i] ?? 0);
            missed += Math.Max(0, target.Chapters[i].Total * .95 - paid);
        }
        // Exclude the common loss of revenue in a downturn from the
        // credibility penalty. Distinguish broken priorities from lost means.
        var shock = Math.Max(0, target.Revenue.Total - results.Charges.Revenue.Total);
        return Math.Clamp((missed - .8 * shock) / Math.Max(1e-8, target.Spending), 0, 1);
    }

    internal static FiscalPolicy Execute(FiscalPolicy policy, CountryState government, PublicAccounts accounts, DateOnly month,
        double regionalOutput, double indexedOutput)
    {
        var law = accounts.Law;
        var services = policy.CivilFunding;
        // The adopted budget is nominal. Regional settlement applies shares
        // to opening output, with price indexation for purchases only. Convert
        // once, using the territory and currency held by this month's payer.
        var cashBase = regionalOutput > 0 ? regionalOutput : double.PositiveInfinity;
        var orderBase = indexedOutput > 0 ? indexedOutput : double.PositiveInfinity;
        var monthly = law.ReferenceOutput / 12;
        // The new budget gives an upper limit for the indexed salary bill.
        // Keep goods and services on their purchase index. Recalculate both
        // the total envelope and the payroll fraction used by each district.
        double? payShare = null;
        if (monthly > 0 && indexedOutput > 0)
        {
            var pay = law.WageShare * Math.Min(1, monthly / orderBase);
            var cost = pay + (1 - law.WageShare);
            services *= cost;
            payShare = cost > 0 ? pay / cost : 0;
        }
        var transfers = policy.ExtraTransfers - policy.VotedBenefits + policy.VotedBenefits * monthly / cashBase;
        var construction = policy.Renewal * monthly / orderBase;
        var credit = policy.Credit;
        if (law.ProvisionalMonths > 0)
        {
            var shutdown = law.Status == "Shutdown";
            var imposed = government.Politics is { } politics
                ? LegislativeConsent.Spending(politics, government.Institutions?.Government) : 1;
            services *= Math.Min(1, (shutdown ? .88 : .97) / imposed);
            construction *= shutdown ? .25 : .70;
        }
        if (law.Revised != null && law.EmergencyUntil > month && law.Supplement?.Passed == true)
        {
            services += law.Authorized(month, "Health") / (.20 * orderBase);
            transfers += law.Authorized(month, "Recession") / cashBase;
            construction = Math.Max(0, construction - law.MonthlyDiversion / orderBase);
        }
        if (law.DebtLimit is { } limit && !law.Suspended && credit is { } market)
        {
            var room = Math.Min(market.Limit, Math.Max(0, limit - government.Debt));
            credit = market with
            {
                Limit = room,
                FundLimit = Math.Min(market.FundLimit,
                Math.Max(0, room - market.Limit + market.FundLimit))
            };
        }
        // Throttle new purchases after a loss of access. Outstanding invoices
        // still run through the same settlement and credit limit.
        var late = Math.Min(1, accounts.MonthsLate / 4d);
        construction *= 1 - .88 * Math.Max(accounts.Delay(Construction), late);
        if (government.Budget is { PaymentArrears: > 0 } previous)
        {
            transfers *= 1 - .48 * late;
            var room = FiscalPolicy.OperatingRoom(previous, law) + (credit?.Limit ?? 0) -
                previous.Interest - previous.Transfers - (accounts.Months.IsEmpty ? 0 : accounts.Months[^1].Charges.Amount(Defence));
            services = Math.Min(services, Math.Max(.25 * services, room / (.20 * orderBase)));
        }
        return policy with { Credit = credit, CivilFunding = services, PayShare = payShare, ExtraTransfers = transfers, Renewal = construction };
    }

    private static double Index(CountryState c, FiscalMandate prior)
    {
        var prices = Math.Clamp(c.EconomyReport?.Inflation ?? 0, -.2, 2);
        var wages = Math.Clamp(c.EconomyReport?.AnnualWageGrowth ?? prices, -.2, 2);
        var share = prior.Taxes.PensionIndex;
        // Nominal benefits do not fall automatically in deflation.
        return prior.PensionFactor * (1 + Math.Max(0, share * prices + (1 - share) * wages));
    }

    private static double? BorrowingCeiling(CountryState c, double output, double? limit)
    {
        if (limit == null) return null;
        var slack = Math.Clamp(.015 - (c.EconomyReport?.AnnualGrowth ?? .015), 0, .05);
        return c.Debt + output * (limit + .5 * slack);
    }

    // The automatic supplement fills a temporary gap between budgets.
    // Once part of it is enacted in the new benefit schedule, only the
    // unabsorbed portion may be carried in addition to the appropriation.
    internal static double CarrySupport(double support, FiscalMandate prior, FiscalMandate next)
    {
        if (next.ProvisionalMonths > 0 || next.Status != "Enacted") return support;
        var included = Math.Max(0, next.BenefitShare - prior.BenefitShare);
        return Math.Max(0, support - included);
    }

    // The automatic income floor and the discretionary supplement can
    // both fund benefits. Offset each new regular entitlement only once,
    // starting with the automatic floor. Do not spend the service portion.
    internal static CountryState AbsorbBenefits(CountryState c, FiscalMandate prior, FiscalMandate next)
    {
        if (next.ProvisionalMonths > 0 || next.Status != "Enacted" || next.BenefitShare <= prior.BenefitShare)
            return c;
        var automatic = 0d;
        if (c.EconomyReport is { Funding: { TransferShare: > 0 } funding } report)
        {
            automatic = funding.TransferShare;
            var carry = CarrySupport(automatic, prior, next);
            c = c with { EconomyReport = report with { Funding = funding with { TransferShare = carry } } };
        }
        if (c.Budget is not { SupplementaryBenefitsShare: > 0, SupplementaryShare: > 0 } budget)
            return c;
        var included = Math.Min(next.BenefitShare - prior.BenefitShare - automatic,
            Math.Min(budget.SupplementaryBenefitsShare, budget.SupplementaryShare));
        return included <= 0 ? c : c with
        {
            Budget = budget with
            {
                SupplementaryShare = budget.SupplementaryShare - included,
                SupplementaryBenefitsShare = budget.SupplementaryBenefitsShare - included
            }
        };
    }

    // A previous full year's deficit raises the cost of servicing debt.
    // Review only discretionary lines and suspend consolidation in crisis.
    // Cash-rich governments can restore part of a persistent service gap.
    internal static double Adjustment(FiscalPeriod? prior, bool crisis)
    {
        if (prior is not { Months: 12, NominalOutput: > 0 } year || crisis) return 0;
        var burden = year.Charges.Amount(Interest) / Math.Max(.001, year.Charges.Revenue.Total);
        var flexible = Civil(year.Charges) + year.Charges.Amount(Construction) + year.Charges.Amount(Benefits);
        if (flexible <= 0) return 0;
        var pressure = Math.Clamp((burden - .04) / .12, 0, 1);
        var deficit = Math.Max(0, -year.Balance - .025 * year.NominalOutput);
        var room = Math.Min(Math.Max(0, year.Balance - .015 * year.NominalOutput),
            Math.Max(0, year.Cash - (year.Fund?.Cash ?? 0)));
        return Math.Clamp((.20 * room - .45 * deficit * pressure) / flexible, -.085, .04);
    }

    private static FiscalMandate Authorize(CountryState c, PublicAccounts book, DateOnly date,
        bool newYear, bool crisis)
    {
        var prior = book.Law;
        var plan = prior.Original;
        var start = newYear ? date : prior.Start;
        var talks = book.Talks?.Term == c.GovernmentTerm && book.Talks.Lead == Sponsor(c)
            ? book.Talks : Negotiations(c, book, date, 0);
        var pressure = Math.Clamp((c.EconomyReport?.Funding?.Stress ?? 0) + .04 * book.MonthsLate, 0, 1);
        var roll = book.Months;
        double nominal = 0;
        foreach (var m in roll) nominal += m.NominalOutput;
        var annual = roll.Length == 12 && nominal > 0 ? nominal : prior.ReferenceOutput;
        var scale = Math.Clamp(annual / Math.Max(1e-8, prior.ReferenceOutput), .75, 3);
        var last = book.Archive.LastOrDefault()?.Accounts;
        var known = last?.Months == 12;
        var origin = c.Politics?.Parties.FirstOrDefault(p => p.Id == talks.Lead)?.Program;
        var preference = c.Politics?.Direction?.Platform ?? origin;
        var priority = c.CabinetPriority ?? Priority(preference, c.Development?.Policy.Priority);
        var expansion = Math.Clamp(.001 * ((preference?.Welfare ?? 50) - 50) - .08 * pressure
            + Adjustment(last, crisis), -.12, .05);
        var revenue = known ? plan.Revenue.Scale(.45 * scale) + last!.Charges.Revenue.Scale(.55) : plan.Revenue.Scale(scale);
        var rows = new Ministry[Appropriation.Count];
        for (var i = 0; i < rows.Length; i++)
        {
            var chapter = (BudgetChapter)i;
            var weight = chapter == Emergency || !known ? 0 : chapter is Interest or Pensions or International or Defence ? .80 : .18;
            var amount = plan.Chapters[i].Scale(scale * (1 - weight));
            if (weight > 0) amount += last!.Charges.Chapters[i].Scale(weight);
            if (chapter is <= Construction or Benefits) amount = amount.Scale(1 + expansion);
            rows[i] = amount;
        }
        var needs = AdjustServices(c, prior.Needs, rows);
        var defenceBase = rows[(int)Defence].Total;
        // Reallocate within the envelope, taking care not to cut entitlements.
        var donor = priority == Administration ? BudgetChapter.Economy : Administration;
        var capacity = .08 * rows[(int)priority].Total + .00015 * plan.Spending * scale;
        Transfer(rows, donor, priority, Math.Min(capacity, Math.Min(rows[(int)donor].Total * .08, .003 * plan.Spending * scale)));
        var amendments = Amend(c, talks, rows, plan.Spending * scale, crisis);
        var vote = Vote(c, date, talks, amendments, false);
        var ceiling = Legislation.Current(c.Institutions).DeficitLimit;
        var suspended = ceiling != null && (crisis || !Legislation.Ceiling(c));
        var cap = newYear ? BorrowingCeiling(c, annual, ceiling) : prior.DebtLimit;
        var pension = newYear ? Index(c, prior) : prior.PensionFactor;
        var failures = newYear ? null : prior.Rejections;
        if (!vote.Passed)
        {
            var attempts = newYear ? 1 : prior.ProvisionalMonths + 1;
            var status = c.Politics?.Congress?.Appropriations == "Shutdown" ||
                c.Institutions?.Government?.Legislature?.Appropriations == "Shutdown" ||
                c.Institutions?.Government?.Charter?.Procedure.AppropriationMonths is { } carry && attempts > carry
                ? "Shutdown" : "Provisional";
            return prior with
            {
                Start = start,
                Decided = date,
                Status = status,
                Vote = vote,
                Revised = null,
                DefenceTransfer = 0,
                ServiceShare = Civil(prior.Original) / Math.Max(1e-8, prior.ReferenceOutput),
                BenefitShare = prior.Original.Amount(Benefits) / Math.Max(1e-8, prior.ReferenceOutput),
                CapitalShare = prior.Original.Amount(Construction) / Math.Max(1e-8, prior.ReferenceOutput),
                RevisedOn = null,
                Reason = null,
                ProvisionalMonths = attempts,
                PensionFactor = pension,
                DeficitLimit = ceiling,
                DebtLimit = cap,
                Suspended = suspended,
                EmergencyUntil = null,
                Supplement = null,
                MonthlyRelease = 0,
                MonthlyDiversion = 0,
                Rejections = (failures ?? []).Add(vote)
            };
        }
        if (!suspended && ceiling != null)
        {
            var excess = rows.Sum(row => row.Total) - revenue.Total - ceiling.Value * annual;
            if (excess > 0)
            {
                var reduction = Math.Min(.18, excess / Math.Max(.001, rows.Take((int)Construction + 1).Sum(m => m.Total)));
                for (var i = 0; i <= (int)Construction; i++) rows[i] = rows[i].Scale(1 - reduction);
                needs = needs?.Portion(1 - reduction);
            }
        }
        var original = new Appropriation(revenue, [.. rows]);
        var schedule = prior.Taxes;
        var fiscal = (preference?.Taxes ?? 50) / 100;
        var social = (preference?.Welfare ?? 50) / 100;
        var adjustment = Math.Clamp(.02 * (fiscal - .5) + .015 * pressure, -.01, .02);
        var scaleForYear = PublicRevenue.Index(schedule.PersonalScale, c.EconomyReport);
        var index = Math.Clamp(1 + (c.EconomyReport?.Inflation ?? 0), .90, 2.5);
        var taxes = schedule with
        {
            PersonalScale = scaleForYear,
            Allowance = scaleForYear != null ? scaleForYear.Exemption / scaleForYear.Pay :
                Math.Clamp(.9 * schedule.Allowance + .1 * (.12 + .25 * social), .08, .45),
            Enforcement = Math.Clamp(.85 * schedule.Enforcement + .15 * (.58 + .24 * fiscal + .1 * pressure), .35, .98),
            Company = Math.Clamp(schedule.Company * (1 + adjustment), 0, .45),
            Deductions = Math.Clamp(schedule.Deductions - .25 * adjustment, .02, .38),
            PensionIndex = Math.Clamp(.8 * schedule.PensionIndex + .20 * (.92 - .42 * social), .45, 1),
            Excise = schedule.Excise * index,
            Basket = schedule.Basket is { } basket ? basket with { Excise = basket.Excise * index } : null
        };
        return new(start, date, "Enacted", priority.ToString(), original, taxes, pension, ceiling, suspended, vote,
            DebtLimit: cap, ReferenceOutput: annual, WageShare: prior.WageShare,
            BenefitShare: original.Amount(Benefits) / annual, ServiceShare: Civil(original) / annual,
            CapitalShare: original.Amount(Construction) / annual, Rejections: failures)
        {
            DefenceTransfer = original.Amount(Defence) - defenceBase,
            LocalServiceShare = prior.LocalServiceShare,
            GrantServiceShare = prior.GrantServiceShare,
            Needs = needs,
            Insurance = prior.Insurance,
            Retirement = RetirementRules.Review(c, prior.Retirement, last, date, crisis),
            Reserve = ResourceFinance.Review(c, prior.Reserve, last, date, crisis)
        };
    }

    private static FiscalMandate EmergencyReview(CountryState c, PublicAccounts book, DateOnly date, string? emergency)
    {
        var law = book.Law;
        if (law.ProvisionalMonths > 0 || law.EmergencyUntil > date) return law;
        if (emergency == null)
            return law.EmergencyUntil == null ? law : law with { EmergencyUntil = null, MonthlyRelease = 0, MonthlyDiversion = 0 };
        var vote = Vote(c, date, Negotiations(c, book, date, 0), [], true);
        var months = Math.Min(3, 12 - (date.Month - law.Start.Month + 12) % 12);
        var until = date.AddMonths(months);
        if (!vote.Passed) return law with { Supplement = vote, EmergencyUntil = until, MonthlyRelease = 0, MonthlyDiversion = 0 };
        var changes = law.Current.Chapters.ToArray();
        var target = emergency == "Conflict" ? Defence : emergency == "Health" ? Healthcare : Benefits;
        var room = Math.Clamp(.015 - .01 * (c.EconomyReport?.Funding?.Stress ?? 0), .004, .015);
        var addition = law.Original.Spending * room * months / 3;
        // Draw the voted contingency first. The same reserve cannot pay
        // for two crises or become an entitlement in the next budget.
        var reserved = Math.Min(addition, changes[(int)Emergency].Total);
        if (reserved > 0) Transfer(changes, Emergency, target, reserved);
        var uncovered = addition - reserved;
        var committed = book.ToDate?.Charges.Amount(Construction) ?? 0;
        var savings = Math.Min(uncovered * .45, Math.Min(law.Original.Amount(Construction) * months / 12,
            .2 * Math.Max(0, changes[(int)Construction].Total - committed)));
        Transfer(changes, Construction, target, savings);
        changes[(int)target] += target == Benefits ? new Ministry(0, 0, 0, uncovered - savings) : new Ministry(0, uncovered - savings, 0, 0);
        return law with
        {
            Revised = new(law.Current.Revenue, [.. changes]),
            Reason = emergency,
            RevisedOn = date,
            Supplement = vote,
            EmergencyUntil = until,
            MonthlyRelease = addition / months,
            MonthlyDiversion = savings / months
        };
    }

    internal static ImmutableArray<FiscalBalance> Balances(PublicAccounts book, FiscalPeriod period) =>
        [.. book.Months.Where(m => m.First >= period.First && m.Last <= period.Last)
            .Select(m => new FiscalBalance(m.First, m.Balance))];

    internal static CountryState Advance(CountryState c, PublicAccounts book, DateOnly date,
        bool fighting, TaxDecision? proposal, ImmutableArray<WorldEvent>.Builder notices)
    {
        var prior = book.Law;
        var newYear = date >= prior.Start.AddYears(1);
        var emergency = fighting ? "Conflict" : c.Exposure?.Illness > .1 ? "Health" :
            c.EconomyReport?.Crisis?.BankingStress > .55 || c.EconomyReport?.AnnualGrowth < -.055 ? "Recession" : null;
        var votes = newYear || prior.ProvisionalMonths > 0;
        if (newYear)
        {
            var final = book.ToDate!;
            var gap = Gap(prior, final);
            var record = new FiscalYear(prior, final, gap, Balances(book, final));
            book = book with
            {
                ToDate = null,
                Archive = book.Archive.Add(record),
                PromiseGap = gap
            };
        }
        if (votes)
        {
            var law = Authorize(c, book, date, newYear, emergency != null);
            c = AbsorbBenefits(c, prior, law);
            if (law.ProvisionalMonths == 0 && proposal != null)
            {
                var previous = c.IncomeTaxRate;
                c = c with { IncomeTaxRate = proposal.Value.Rate };
                Publish("income_tax_reform", "Income tax reform",
                    FormattableString.Invariant($"The enacted budget changes the income tax rate from {previous:P1} to {c.IncomeTaxRate:P1}."));
            }
            if (law.Retirement?.LastReform == date && prior.Retirement?.LastReform != date)
                Publish("pension_age_reform", "Pension reform passed",
                    "The approved budget introduces a gradual rise in the pension age. Existing awards remain in force.");
            if (law.Reserve is { } rule && rule != prior.Reserve)
            {
                if (prior.Reserve == null)
                    Publish("reserve_created", "Stabilization fund established",
                        "The approved budget sets aside part of resource receipts in surplus months.");
                else if (rule.Paused)
                    Publish("reserve_paused", "Reserve deposits suspended",
                        "The budget pauses new deposits. Existing assets retain their withdrawal rules.");
                else
                    Publish("reserve_resumed", "Reserve deposits restored",
                        "The approved budget allows saving from resource receipts again.");
            }
            if (law.Status == "Shutdown" && prior.Status != "Shutdown")
                Publish("budget_shutdown", "Funding interrupted", "Temporary budget authority expired. Essential services have priority.");
            if (!newYear && law.ProvisionalMonths == 0)
                Publish("budget_enacted", "Budget enacted", "A new appropriation ended the provisional spending limits.");
            book = book with { Law = law, Talks = law.ProvisionalMonths == 0 ? null : Negotiations(c, book, date, 0) };
        }
        else
        {
            var remaining = (prior.Start.Month - date.Month + 12) % 12;
            if (remaining is >= 1 and <= 3)
                book = book with { Talks = Negotiations(c, book, date, remaining) };
        }
        var revised = EmergencyReview(c, book, date, emergency);
        if (revised.RevisedOn == date && prior.Reason != emergency)
            Publish("budget_supplement", "Supplementary budget", "The government secured additional funding for an emergency.");
        var limit = Legislation.Current(c.Institutions).DeficitLimit;
        var pause = limit.HasValue && (!Legislation.Ceiling(c) || emergency != null && revised.Authorized(date, emergency) > 0);
        if (limit != revised.DeficitLimit || pause != revised.Suspended)
            revised = revised with
            {
                DeficitLimit = limit,
                Suspended = pause,
                DebtLimit = limit == revised.DeficitLimit ? revised.DebtLimit : BorrowingCeiling(c, revised.ReferenceOutput, limit)
            };
        var charge = newYear ? 4 * book.PromiseGap : 0;
        if (revised.Status == "Shutdown") charge += .75;
        charge += Math.Min(1.25, .075 * book.MonthsLate);
        return c with
        {
            PublicAccounts = book with { Law = revised },
            BudgetBalance = c.Budget!.Balance,
            GovernmentSupport = Math.Clamp(c.GovernmentSupport - charge, 0, 100)
        };

        void Publish(string type, string title, string message) =>
            notices.Add(new(FormattableString.Invariant($"{date:yyyy-MM-dd}/{type}/{c.Id}"), type, date, c.Id, null, title, message, null));
    }
}

public sealed partial class WorldEngine
{
    private WorldState CloseAccounts(WorldState world, DateOnly month, TaxDecision?[] proposals)
    {
        // Pay due instalments against the expiring appropriation before confirming
        // the month's cash and closing the fiscal year. New bids follow settlement.
        if ((_scenario.GlobalCalibration || world.PlayerStates != null) &&
            world.Countries.Any(c => c.PublicAffairs?.Initiative?.Due <= world.Date))
            world = ReviewInitiatives(world);
        var wars = (world.Security?.Disputes ?? []).Where(d => d.WarSince != null && d.PeaceOn == null).ToArray();
        var states = world.Countries.ToBuilder();
        var events = world.Events.ToBuilder();
        var amenities = world.Regions.ToBuilder();
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        for (var i = 0; i < states.Count; i++)
        {
            var c = states[i];
            if (c.Budget == null || c.PublicAccounts is not { Months.Length: > 0 } book || book.Months[^1].First != month)
                continue;
            if (_scenario.GlobalCalibration || world.PlayerStates != null)
                c = SettleRecreation(world, i, c, month, amenities, presence);
            if (_scenario.GlobalCalibration || world.PlayerStates != null)
                c = SettleProduction(world, i, c, month, amenities, wars.Any(w => w.Involves(c.Id)));
            var confirmed = FiscalEntries.Confirm(book, c);
            var fighting = wars.Any(d => d.Involves(c.Id));
            states[i] = BudgetProcess.Advance(c, confirmed, world.Date, fighting, proposals[i], events);
        }
        return world with { Countries = states.MoveToImmutable(), Regions = amenities.MoveToImmutable(), Events = events.DrainToImmutable() };
    }
}
