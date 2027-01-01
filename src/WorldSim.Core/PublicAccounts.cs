using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace WorldSim.Core;

// Historical inputs are ratios, never future cash receipts. The income mix
// partitions one total. Functional observations can include local provision.
public sealed record RevenueMix(double Earnings, double Insurance, double Sales, double Profits,
    double Property, double Customs, double NonTax, double Grants);

// Fractions of existing principal. Concessional is part of Official.
// Unsettled claims are disjoint and continue to count in gross debt.
public sealed record CreditorShare(string Id, double Share, double Rate);
public sealed record OpeningIssues(double Official, double Concessional, double Unsettled,
    double Amortization, double? Interest)
{
    public double? DollarShare { get; init; }
    // Within official loans only, not a second share of total debt.
    public double? OfficialDollarShare { get; init; }
    public ImmutableArray<CreditorShare> Creditors { get; init; } = [];
}

public sealed record OilRight(string Operator, double Fraction)
{
    public OilRight Portion(double fraction) => this with { Fraction = Fraction * fraction };
}

public sealed record OpeningConcession(double Share, ImmutableArray<string> Fleets);
public sealed record Concession(double MonthlyUsd, ImmutableArray<string> Fleets)
{
    public Concession Portion(double fraction) => this with { MonthlyUsd = MonthlyUsd * fraction };
}

public sealed record OpeningTreasury(int FirstMonth, double Revenue, double Spending, RevenueMix Income,
    double Excise, double Education, double Health, double Security, double Civil, double Protection,
    double Capital, double Interest, double PublicPay, double Imports, double Assistance,
    double? Company, double? Standard, double? Reduced, bool InterestObserved,
    double Visitors, double Inflation)
{
    public EarningsScale? PersonalScale { get; init; }
    public OpeningIssues? Issues { get; init; }
    public bool HasCapitalLine { get; init; }
    public bool HasPayrollLine { get; init; }
    public OpeningConcession? Concession { get; init; }
    public ImmutableArray<OilRight>? SharedOil { get; init; }
    public BudgetCompact? Compact { get; init; }
    public ReservePolicy? Reserve { get; init; }
    public double PortfolioUsd { get; init; }
    public bool IncludedInReserves { get; init; }
    public double MineralShare { get; init; }
    public double LocalTax { get; init; }
    public double? ResourceShare { get; init; }
    public double? WageRate { get; init; }
    public double? PensionShare { get; init; }
    public double? BeneficiaryShare { get; init; }
    public double IndependentPensions { get; init; }
    public double InsuredHealth { get; init; }
    public PensionAge? Retirement { get; init; }
    public double LocalRoom { get; init; }
    public double BroadMoney { get; init; }
    public double? PublicResearchShare { get; init; }
}

// A single unit throughout the ledger is one million units of the original
// national currency. Redenomination belongs in the display layer.
public enum BudgetChapter
{
    Education, Healthcare, PublicOrder, Administration, Research, Economy, Maintenance, Construction,
    Defence, Pensions, Benefits, Emergency, Interest, International
}

public readonly record struct Ministry(double Wages, double Operations, double Capital, double Other)
{
    [JsonIgnore]
    public double Total => Wages + Operations + Capital + Other;

    public static Ministry operator +(Ministry a, Ministry b) =>
        new(a.Wages + b.Wages, a.Operations + b.Operations, a.Capital + b.Capital, a.Other + b.Other);

    public Ministry Scale(double f) => new(Wages * f, Operations * f, Capital * f, Other * f);
}

public readonly record struct PublicReceipts(double Income, double Social, double Health, double Standard,
    double Reduced, double Excise, double Company, double Property, double Customs, double Extraction,
    double Dividends, double Fees, double Grants, double Recovered, double Production = 0)
{
    [JsonIgnore]
    public double Total => Income + Social + Health + Standard + Reduced + Excise + Company +
        Property + Customs + Extraction + Dividends + Fees + Grants + Recovered + Production;

    public PublicReceipts Scale(double f) => new(Income * f, Social * f, Health * f, Standard * f,
        Reduced * f, Excise * f, Company * f, Property * f, Customs * f, Extraction * f,
        Dividends * f, Fees * f, Grants * f, Recovered * f, Production * f);

    public static PublicReceipts operator +(PublicReceipts a, PublicReceipts b) =>
        new(a.Income + b.Income, a.Social + b.Social, a.Health + b.Health, a.Standard + b.Standard,
            a.Reduced + b.Reduced, a.Excise + b.Excise, a.Company + b.Company, a.Property + b.Property,
            a.Customs + b.Customs, a.Extraction + b.Extraction, a.Dividends + b.Dividends, a.Fees + b.Fees,
            a.Grants + b.Grants, a.Recovered + b.Recovered, a.Production + b.Production);
}

public sealed record Appropriation(PublicReceipts Revenue, ImmutableArray<Ministry> Chapters)
{
    public const int Count = (int)BudgetChapter.International + 1;
    [JsonIgnore]
    public double Spending
    {
        get
        {
            double total = 0;
            foreach (var c in Chapters) total += c.Total;
            return total;
        }
    }

    public double Amount(BudgetChapter chapter) => Chapters[(int)chapter].Total;

    public Appropriation Scale(double f) => new(Revenue.Scale(f), [.. Chapters.Select(c => c.Scale(f))]);

    public static Appropriation operator +(Appropriation a, Appropriation b)
    {
        var sum = ImmutableArray.CreateBuilder<Ministry>(Count);
        for (var i = 0; i < Count; i++) sum.Add(a.Chapters[i] + b.Chapters[i]);
        return new(a.Revenue + b.Revenue, sum.MoveToImmutable());
    }
}

// Shares and rates enacted for the current exercise. The earnings rate
// itself belongs to CountryState so legislation and interventions share it.
public readonly record struct MarginalBand(double Floor, double Rate);

// Amounts per taxpayer are in currency units, before conversion to millions.
public sealed record EarningsScale(double Pay, double Exemption, double Credit, ImmutableArray<MarginalBand> Bands)
{
    public double ReferenceRate { get; init; }
    public double AdditionalRate { get; init; }
}

// The last basket priced before a change in statutory consumption taxes.
// Applied only to retail prices. It never creates a second tax liability.
public sealed record RetailTaxBasis(double Standard, double Reduced, double Excise);

public sealed record TaxSchedule(double Allowance, double Progression, double Social, double Health,
    double Standard, double Reduced, double ConcessionShare, double ExemptShare, double Excise,
    double Company, double Property, double Fees, double Deductions, double Enforcement,
    double PensionIndex, int LimitationMonths, double TaxablePay, double DividendRate,
    double UpperSurcharge, double ProductionRate, double ImportLevy, double TaxableProfit)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public RetailTaxBasis? Basket { get; init; }
    public EarningsScale? PersonalScale { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Concession? Concession { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<OilRight>? SharedOil { get; init; }
    public double PublicMargin { get; init; }
    public double MineralTake { get; init; }
    public double? ResourceRate { get; init; }
}

// Workload indices relative to opening. Actual reallocations are part
// of the voted envelope, never additional spending.
public sealed record ServiceNeeds(double SchoolFactor, double CareFactor, double SchoolChange, double CareChange)
{
    public ServiceNeeds Portion(double share) => this with { SchoolChange = SchoolChange * share, CareChange = CareChange * share };
}

// Only transitions enacted at the start of the scenario are supplied by
// the catalog. Subsequent changes require a new, approved mandate.
public readonly record struct PensionStage(int Year, double Men, double Women);
public sealed record PensionAge(double Men, double Women, ImmutableArray<PensionStage>? Schedule = null,
    int AddedMonths = 0, DateOnly? LastReform = null, int PhasedMonths = 0)
{
    [JsonIgnore]
    public double OpeningMean => (Men + Women) / 2;
}

// PensionCover is the fraction of entitlements payable by a separate
// insurance scheme. HealthShare is part of outside service purchases.
public sealed record SocialInsurance(double PensionCover, double Premium, double HealthShare);

// The recipient holds the original agreement. These are annual USD
// ceilings in millions. Instalments are restricted to obligations already
// ratified before the opening date. DonorBaseRate preserves the original
// nominal amount in the donor's unit. Only completed transactions are public.
public readonly record struct RegionalGrant(double Services, double Capital)
{
    [JsonIgnore]
    public double Total => Services + Capital;
    public RegionalGrant Scale(double factor) => new(Services * factor, Capital * factor);
    public static RegionalGrant operator +(RegionalGrant a, RegionalGrant b) =>
        new(a.Services + b.Services, a.Capital + b.Capital);
}

public sealed record GrantRoad(string RegionId, int Months, double DomesticUsd);
public sealed record GrantSchedule(DateOnly Effective, double Operating, double Projects);
public sealed record BudgetCompact(string Donor, DateOnly Since, DateOnly Until,
    double Operating, double Projects, double MaterialShare, int BridgeMonths = 0,
    double BridgeFactor = 1, double SetAside = 0, double AnnualDraw = 0,
    ImmutableArray<GrantSchedule>? Schedule = null, GrantRoad? Road = null, bool Closed = false, double DonorBaseRate = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] RegionalGrant Regional = default)
{
    [JsonIgnore]
    public bool Trust => AnnualDraw > 0 || SetAside > 0;
}

// A subdivision of grants and international spending in local currency.
// In-kind deliveries never pass through the recipient's treasury.
public sealed record BudgetSupport(string? Donor, double Operating, double Projects,
    double Materials, double Contributions, int BridgeMonths, int SuspendedMonths,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] RegionalGrant Regional = default)
{
    internal static BudgetSupport? Add(BudgetSupport? a, BudgetSupport? b)
    {
        if (a == null) return b;
        if (b == null) return a;
        return new(a.Donor == b.Donor ? a.Donor : null, a.Operating + b.Operating,
            a.Projects + b.Projects, a.Materials + b.Materials, a.Contributions + b.Contributions,
            a.BridgeMonths + b.BridgeMonths, a.SuspendedMonths + b.SuspendedMonths, a.Regional + b.Regional);
    }
}

// A share of settled resource receipts, the share invested abroad and a
// monthly ceiling for sales. A freeze stops deposits but preserves assets.
public sealed record ReservePolicy(int Established, double Share, double Abroad, double MonthlyDraw, bool Paused = false);

// Earmarked cash is included in the treasury balance. Purchases and sales
// are in the domestic ledger unit. The portfolio is marked in USD, so flows
// retain their respective transaction exchange rates across periods.
public sealed record FundStatement(double OpeningCash, double Cash, double OpeningUsd, double ClosingUsd,
    double Purchases, double Sales, double InvestmentUsd, double ReturnUsd,
    double CashTransferred = 0, double TransferredUsd = 0)
{
    internal static FundStatement? Combine(FundStatement? first, FundStatement? next)
    {
        if (first == null) return next;
        if (next == null) return first;
        return first with
        {
            Cash = next.Cash,
            ClosingUsd = next.ClosingUsd,
            Purchases = first.Purchases + next.Purchases,
            Sales = first.Sales + next.Sales,
            InvestmentUsd = first.InvestmentUsd + next.InvestmentUsd,
            ReturnUsd = first.ReturnUsd + next.ReturnUsd,
            CashTransferred = first.CashTransferred + next.CashTransferred + first.Cash - next.OpeningCash,
            TransferredUsd = first.TransferredUsd + next.TransferredUsd + first.ClosingUsd - next.OpeningUsd
        };
    }
}

public sealed record BudgetAmendment(string Sponsor, BudgetChapter From, BudgetChapter To, double Amount, bool Adopted);
public sealed record BudgetVote(DateOnly Date, string Procedure, int InFavor, int Required,
    int Seats, ImmutableArray<BudgetAmendment> Amendments, bool Passed, int? UpperVotes = null,
    int? UpperSeats = null, string? Assent = null);
public sealed record SupplyDivision(DateOnly Date, int Yes, int Required, int Total, bool Passed);
public sealed record FiscalMandate(DateOnly Start, DateOnly Decided, string Status, string Priority,
    Appropriation Original, TaxSchedule Taxes, double PensionFactor, double? DeficitLimit,
    bool Suspended, BudgetVote? Vote = null, Appropriation? Revised = null, string? Reason = null,
    DateOnly? RevisedOn = null, int ProvisionalMonths = 0, double? DebtLimit = null, double ReferenceOutput = 0,
    double WageShare = .6, double BenefitShare = 0, double ServiceShare = 0, double CapitalShare = 0,
    BudgetVote? Supplement = null, DateOnly? EmergencyUntil = null, ImmutableArray<BudgetVote>? Rejections = null)
{
    // The annual amendment is cumulative. Only the latest approved
    // instalment can still be spent during an emergency window.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ServiceNeeds? Needs { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PensionAge? Retirement { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SocialInsurance? Insurance { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ReservePolicy? Reserve { get; init; }
    public double LocalServiceShare { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double GrantServiceShare { get; init; }
    // Annual changes to the standing force envelope. Temporary conflict
    // supplements are released separately and must not be counted twice.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double DefenceTransfer { get; init; }

    public double MonthlyRelease { get; init; }
    public double MonthlyDiversion { get; init; }
    [JsonIgnore]
    public Appropriation Current => Revised ?? Original;

    public double Authorized(DateOnly month, string emergency) =>
        Reason == emergency && Supplement?.Passed == true &&
        Supplement.Date <= month && EmergencyUntil > month ? MonthlyRelease : 0;
}

public sealed record BudgetTalks(DateOnly Opened, string Phase, int Term, string Lead,
    ImmutableArray<string> Partners, string Dispute, int Rounds);

// A recipient appears once per monthly award. The denominator for the
// mean benefit is person-months, never the closing headcount times twelve.
public sealed record PensionRoll(long Recipients, long RecipientMonths, double Paid);

// A change of jurisdiction can happen between two closes. The old
// balances are needed once, even if a second territory separates that day.
public sealed record TreasuryOpening(double Cash, double Debt, double Restricted, double AssetsUsd,
    double Claims, ImmutableArray<double>? Invoices)
{
    public static TreasuryOpening Read(CountryState owner)
    {
        var b = owner.Budget;
        var ledger = owner.PublicAccounts;
        ImmutableArray<double>? unpaid = null;
        if (ledger?.Invoices is { } rows) unpaid = [.. rows.Select(row => row.Total)];
        else if (b?.PaymentArrears > 0)
        {
            var legacy = new double[Appropriation.Count];
            legacy[(int)BudgetChapter.Administration] = b.PaymentArrears;
            unpaid = [.. legacy];
        }
        return new(b?.Cash ?? 0, owner.Debt, b?.StabilizationFund ?? 0,
            b?.ForeignFundUsd ?? ledger?.OpeningPortfolioUsd ?? 0, ledger?.Taxes?.Outstanding ?? 0, unpaid);
    }
}

// Flow totals are additive. Debt, cash and unpaid obligations only have
// opening and closing values. Keeping the two avoids counting arrears twice.
public sealed record FiscalPeriod(DateOnly First, DateOnly Last, int Months, Appropriation Charges,
    double OpeningCash, double Cash, double OpeningDebt, double Debt, double Borrowing, double Redemption,
    double AssetPurchases, double Revaluation, double Relief, double NominalOutput,
    ImmutableArray<double>? OpeningOverdue, ImmutableArray<double>? Overdue,
    double CashTransferred = 0, double DebtTransferred = 0, double ArrearsTransferred = 0)
{
    // Own-source local purchases are balanced separately. They do not
    // change the central budget, its financing requirement or its deficit.
    public double LocalServices { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double LocalInvestment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double LocalGrantBalance { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ClaimsTransferred { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImmutableArray<double>? InvoicesTransferred { get; init; }
    public double InheritedDue(int chapter) =>
        (OpeningOverdue?[chapter] ?? 0) - (InvoicesTransferred?[chapter] ?? 0);

    public static ImmutableArray<double>? Difference(ImmutableArray<double>? before,
        ImmutableArray<double>? after, double sign = -1)
    {
        if (after == null) return before;
        if (before == null && sign == 1) return after;
        var changes = ImmutableArray.CreateBuilder<double>(Appropriation.Count);
        for (var i = 0; i < Appropriation.Count; i++)
            changes.Add((before?[i] ?? 0) + sign * after.Value[i]);
        return changes.MoveToImmutable();
    }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double InsuredPensions { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ResourceDividends { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double SharedRoyalties { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double FishingFees { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double ResortRent { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double BilateralInterest { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double OfficialRelief { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FundStatement? Fund { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BudgetSupport? Support { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PensionRoll? PensionRoll { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double InsuredHealth { get; init; }
    [JsonIgnore]
    public double Balance => Charges.Revenue.Total - Charges.Spending;
    [JsonIgnore]
    public double Paid => Charges.Spending + (OpeningOverdue?.Sum() ?? 0) - (Overdue?.Sum() ?? 0) - ArrearsTransferred;

    // The budget and the chapter ledger group the same payments differently.
    // Near a balanced budget, rounding is set by the gross flows, not the net.
    internal bool MatchesBalance(double balance)
    {
        var receipts = Charges.Revenue.Total;
        var spending = Charges.Spending;
        var net = receipts - spending;
        if (!double.IsFinite(net) || !double.IsFinite(balance)) return false;
        var scale = Math.Max(Math.Abs(receipts), Math.Abs(spending));
        var roundoff = 8 * (scale - Math.BitDecrement(scale));
        return Math.Abs(net - balance) <= Math.Max(roundoff,
            1e-8 * Math.Max(1, Math.Max(Math.Abs(net), Math.Abs(balance))));
    }

    public FiscalPeriod Append(FiscalPeriod next) => this with
    {
        Last = next.Last,
        Months = Months + next.Months,
        Charges = Charges + next.Charges,
        Cash = next.Cash,
        Debt = next.Debt,
        Borrowing = Borrowing + next.Borrowing,
        Redemption = Redemption + next.Redemption,
        AssetPurchases = AssetPurchases + next.AssetPurchases,
        Revaluation = Revaluation + next.Revaluation,
        Relief = Relief + next.Relief,
        OfficialRelief = OfficialRelief + next.OfficialRelief,
        LocalServices = LocalServices + next.LocalServices,
        LocalInvestment = LocalInvestment + next.LocalInvestment,
        LocalGrantBalance = next.LocalGrantBalance,
        ClaimsTransferred = ClaimsTransferred + next.ClaimsTransferred,
        InvoicesTransferred = Difference(InvoicesTransferred, next.InvoicesTransferred, 1),
        ResourceDividends = ResourceDividends + next.ResourceDividends,
        FishingFees = FishingFees + next.FishingFees,
        SharedRoyalties = SharedRoyalties + next.SharedRoyalties,
        ResortRent = ResortRent + next.ResortRent,
        BilateralInterest = BilateralInterest + next.BilateralInterest,
        Fund = FundStatement.Combine(Fund, next.Fund),
        Support = BudgetSupport.Add(Support, next.Support),
        InsuredPensions = InsuredPensions + next.InsuredPensions,
        InsuredHealth = InsuredHealth + next.InsuredHealth,
        PensionRoll = PensionRoll is { } a && next.PensionRoll is { } b
            ? new(b.Recipients, a.RecipientMonths + b.RecipientMonths, a.Paid + b.Paid) : null,
        NominalOutput = NominalOutput + next.NominalOutput,
        Overdue = next.Overdue,
        CashTransferred = CashTransferred + next.CashTransferred + Cash - next.OpeningCash,
        DebtTransferred = DebtTransferred + next.DebtTransferred + Debt - next.OpeningDebt,
        ArrearsTransferred = ArrearsTransferred + next.ArrearsTransferred +
            (Overdue?.Sum() ?? 0) - (next.OpeningOverdue?.Sum() ?? 0)
    };
}

public readonly record struct FiscalBalance(DateOnly First, double Balance);
public sealed record FiscalYear(FiscalMandate Law, FiscalPeriod Accounts, double PromiseGap,
    ImmutableArray<FiscalBalance>? Balances = null);

public readonly record struct TaxClaim(double Households, double Firms)
{
    [JsonIgnore]
    public double Total => Households + Firms;
    public TaxClaim Scale(double f) => new(Households * f, Firms * f);
    public static TaxClaim operator +(TaxClaim a, TaxClaim b) =>
        new(a.Households + b.Households, a.Firms + b.Firms);
}

public sealed record TaxSettlement(DateOnly Month, double IncomeRate, double StandardRate,
    double Assessed, double Collected, double Relief, double Recovered, double WrittenOff,
    double Outstanding, ImmutableArray<double> ByFifth, ImmutableArray<TaxClaim> Claims,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] double Transferred = 0);

// Only the latest twelve closes retain monthly detail. Long campaigns keep
// one annual record per exercise instead of every invoice or proposal.
public sealed record PublicAccounts(FiscalMandate Law, FiscalPeriod? ToDate,
    ImmutableArray<FiscalPeriod> Months, ImmutableArray<FiscalYear> Archive,
    TaxSettlement? Taxes = null, BudgetTalks? Talks = null, double PromiseGap = 0,
    int MonthsLate = 0, ImmutableArray<Ministry>? Invoices = null)
{
    // Only present before the first close. Existing games already carry
    // their own portfolio on BudgetAccounts and receive no extra assets.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double OpeningPortfolioUsd { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BudgetCompact? Compact { get; init; }

    // Endowment restrictions follow the portfolio after an agreement
    // expires or assets pass to a newly independent treasury.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Endowment { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TreasuryOpening? BeforeTransfer { get; init; }

    public double WageDelay(BudgetChapter chapter)
    {
        if (Months.IsDefaultOrEmpty || Invoices is not { } ledger) return 0;
        var i = (int)chapter;
        return Math.Clamp(ledger[i].Wages / Math.Max(1e-10, Months[^1].Charges.Chapters[i].Wages), 0, 1);
    }

    public double Delay(BudgetChapter chapter)
    {
        if (Months.IsDefaultOrEmpty || Invoices is not { } ledger) return 0;
        var due = Months[^1].Charges.Amount(chapter);
        return Math.Clamp(ledger[(int)chapter].Total / Math.Max(1e-10, due), 0, 1);
    }
}
