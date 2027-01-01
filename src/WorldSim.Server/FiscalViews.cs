using System.Collections.Immutable;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using WorldSim.Core;

namespace WorldSim.Server;

// Tax cohorts and the invoice book are private administration records.
// The country inspector receives only totals and completed transactions.
internal sealed record CollectionsView(DateOnly Month, double IncomeRate, double StandardRate,
    double Assessed, double Collected, double Relief, double Recovered, double WrittenOff,
    double Outstanding, double Households, double Firms, ImmutableArray<double> ByFifth, double Transferred,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    double? InsuredHealth);

internal sealed record PublicAccountsView(FiscalMandate Law, FiscalPeriod? ToDate,
    ImmutableArray<FiscalPeriod> Months, FiscalPeriod? Trailing, ImmutableArray<FiscalYear> Archive,
    CollectionsView? Taxes, BudgetTalks? Talks, double PromiseGap, int MonthsLate,
    double OpeningPortfolioUsd = 0)
{
    // Daily map updates normally share an immutable monthly ledger. Avoid
    // serialising or comparing every historical chapter on every game day.
    private static readonly ConditionalWeakTable<PublicAccounts, PublicAccountsView> Full = new();
    private static readonly ConditionalWeakTable<PublicAccounts, PublicAccountsView> Tax = new();

    internal static PublicAccountsView? Describe(CountryState c, CountryDefinition definition, bool collectionsOnly)
    {
        if (c.PublicAccounts is not { } book) return null;
        return (collectionsOnly ? Tax : Full).GetValue(book, b => Build(c, definition, b, collectionsOnly));
    }

    private static PublicAccountsView Build(CountryState c, CountryDefinition definition, PublicAccounts book, bool collectionsOnly)
    {
        string Party(string key) => PoliticalViews.Party(c, definition, key);
        BudgetVote Division(BudgetVote v) => v.Amendments.Length == 0 ? v :
            v with { Amendments = [.. v.Amendments.Select(a => a with { Sponsor = Party(a.Sponsor) })] };
        FiscalMandate Law(FiscalMandate law) => law with
        {
            Retirement = law.Retirement is { Schedule: not null } age ? age with { Schedule = null } : law.Retirement,
            Vote = law.Vote == null ? null : Division(law.Vote),
            Supplement = law.Supplement == null ? null : Division(law.Supplement),
            Rejections = law.Rejections is { } history ? [.. history.Select(Division)] : null
        };
        var taxes = book.Taxes is not { } t ? null : new CollectionsView(t.Month, t.IncomeRate, t.StandardRate,
            t.Assessed, t.Collected, t.Relief, t.Recovered, t.WrittenOff, t.Outstanding,
            t.Claims.Sum(item => item.Households), t.Claims.Sum(item => item.Firms), t.ByFifth, t.Transferred,
            collectionsOnly && book.Law.Insurance is { HealthShare: > 0 } && book.Months is [.., var last] &&
                last.First == t.Month ? last.InsuredHealth : null);
        if (collectionsOnly)
            return new(Law(book.Law), null, [], null, [], taxes, null, book.PromiseGap, book.MonthsLate);
        var talks = book.Talks is not { } n ? null : n with
        {
            Lead = Party(n.Lead),
            Partners = [.. n.Partners.Select(Party)]
        };
        var rolling = book.Months.Length == 12 && book.Months[0].First.AddMonths(12) == book.Months[^1].Last.AddDays(1)
            ? book.Months.Aggregate((a, b) => a.Append(b)) : null;
        return new(Law(book.Law), book.ToDate, book.Months, rolling,
            [.. book.Archive.Select(y => y with { Law = Law(y.Law) })], taxes, talks, book.PromiseGap, book.MonthsLate,
            book.OpeningPortfolioUsd);
    }
}
