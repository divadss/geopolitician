using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class TechnologyModel
{
    // Use this month's cash payments, including settled arrears. Public research
    // replaces the government part of the aggregate R&D estimate. BERD (the
    // performer) is used only for the sectoral mix, never as a financing split.
    internal static (double Paid, double Unpaid)? PublicFunding(PublicAccounts? book, DateOnly month)
    {
        if (book is not { Months.Length: > 0 } || book.Months[^1] is not { Months: 1, NominalOutput: > 0 } close ||
            close.First != month) return null;
        const int chapter = (int)BudgetChapter.Research;
        var due = close.Charges.Amount(BudgetChapter.Research) + (close.OpeningOverdue?[chapter] ?? 0);
        var unpaid = Math.Clamp(close.Overdue?[chapter] ?? 0, 0, due);
        return ((due - unpaid) / close.NominalOutput, due > 0 ? unpaid / due : 0);
    }

    // Only the annual review uses past deliveries. Diplomacy and industrial
    // contracts must still receive the unmodified set of current contacts.
    internal static (ImmutableArray<TradeContact> Pairs, ImmutableArray<byte> Months) Calendar(
        TechnologyState prior, HashSet<TradeContact> delivered)
    {
        var before = prior.TradeContacts ?? [];
        var counts = prior.ContactMonths;
        var next = new Dictionary<TradeContact, byte>(Math.Max(before.Length, delivered.Count));
        for (var i = 0; i < before.Length; i++)
            next[before[i]] = counts is { } recorded && recorded.Length == before.Length ? recorded[i] : (byte)1;
        foreach (var route in delivered)
            next[route] = (byte)Math.Min(12, next.GetValueOrDefault(route) + 1);
        if (next.Count == 0) return ([], []);
        var pairs = before.Length == next.Count ? before :
            [.. next.Keys.OrderBy(item => item.First).ThenBy(item => item.Second)];
        var months = ImmutableArray.CreateBuilder<byte>(pairs.Length);
        foreach (var pair in pairs) months.Add(next[pair]);
        return (pairs, months.MoveToImmutable());
    }

    private readonly record struct Connection(int Partner, int Months, double Rate);
    private sealed class Exchange
    {
        internal readonly List<Connection> Routes = [];
        internal int Restricted;
    }

    private Exchange[] Exchanges(WorldState world, ImmutableArray<TradeContact> pairs, ImmutableArray<byte> months)
    {
        var countries = world.Countries;
        var channels = new Exchange[countries.Length];
        for (var i = 0; i < countries.Length; i++) channels[i] = new();
        var climate = new CooperationClimate(_scenario.Security, world.Security, world.Date);
        for (var i = 0; i < pairs.Length; i++)
        {
            var (a, b) = pairs[i];
            var left = countries[a].Id;
            var right = countries[b].Id;
            if (climate.Contains(BilateralDiplomacy.Key(left, right)))
            {
                channels[a].Restricted++;
                channels[b].Restricted++;
                continue;
            }
            var relations = climate.Score(left, right, BilateralDiplomacy.Opening(_scenario.Security, left, right));
            var trust = Math.Min(relations.FromFirst, relations.FromSecond);
            Link(a, b, months[i], trust);
            Link(b, a, months[i], trust);
        }
        return channels;

        void Link(int buyer, int partner, int duration, double trust)
        {
            var rate = TransferRate(countries[buyer], countries[partner], duration, trust, _policy.AnnualTradeDiffusion);
            if (rate > 0) channels[buyer].Routes.Add(new(partner, duration, rate));
            else channels[buyer].Restricted++;
        }
    }

    internal static double TransferRate(CountryState buyer, CountryState partner, int months, double trust, double diffusion)
    {
        if (months <= 0 || diffusion <= 0 || buyer.Institutions?.HasState == false ||
            partner.Institutions?.HasState == false) return 0;
        var openness = Math.Clamp((buyer.Institutions?.Practice.Axes.InternationalOpenness ?? 50) / 100, 0, 1);
        var absorption = (1 - .65 * (buyer.Access?.Censorship ?? 0)) * (1 - .7 * (buyer.Access?.Isolation ?? 0));
        var contact = Math.Sqrt(Math.Min(1, months / 12d));
        var cooperation = buyer.Society?.Office?.Agenda.Any(n => n.Partner == partner.Id && n is
            { Topic: DiplomaticFlows.Technology, Stage: "In force", Terms: { Delay: 0, LastDelivery: > 0 } }) == true;
        var investment = buyer.Progress?.Finance.Investors.FirstOrDefault(x => x.Partner == partner.Id);
        var output = Math.Max(.001, 12 * (buyer.Development?.Observation.NominalOutputUsd ?? 0));
        var capital = investment == null ? 0 : Math.Clamp(10 * investment.CapitalUsd / output, 0, 1);
        var people = Math.Max(1L, buyer.Development?.Observation.Population ?? 0);
        var network = buyer.Progress?.Diaspora.FirstOrDefault(x => x.Host == partner.Id);
        var diaspora = Math.Clamp(100d * (network?.Qualified ?? 0) / people, 0, 1);
        var channels = .85 + .15 * capital + .1 * diaspora + (cooperation ? .22 : 0);
        var access = Math.Clamp(.88 + .003 * trust, .35, 1.05) * (1 - .4 * (partner.Access?.Isolation ?? 0));
        return Math.Clamp(diffusion * openness * absorption * contact * channels * access, 0, 1);
    }

    // All partners come from the same opening snapshot. Two deliveries of
    // the same technique do not close the same gap twice. Different partners
    // can dominate different sectors.
    private static (double Level, SectorLearning Change) Learn(double current, double matured, Exchange exchange,
        ImmutableArray<NationalTechnology> opening, bool industry)
    {
        var domestic = Math.Max(current, matured);
        double transfer = 0;
        string? partner = null;
        var duration = 0;
        foreach (var link in exchange.Routes)
        {
            var country = opening[link.Partner];
            var level = industry ? country.Knowledge.Industry : country.Knowledge.Services;
            var gain = (level - domestic) * link.Rate;
            if (gain <= 0 || gain < transfer || gain == transfer && string.CompareOrdinal(country.CountryId, partner) >= 0)
                continue;
            transfer = gain;
            partner = country.CountryId;
            duration = link.Months;
        }
        var basis = Math.Max(1e-10, current);
        return (domestic + transfer, new((domestic - current) / basis, transfer / basis, partner, duration));
    }
}
