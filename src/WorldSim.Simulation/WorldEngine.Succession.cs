using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    // Effective after the monthly close. Historical flows stay with the government
    // that reported them. Only opening stocks are divided between the two successors.
    private WorldState Separate(WorldState world, Independence state)
    {
        var index = _countryIndex[state.Parent];
        var parent = world.Countries[index];
        var old = parent.Development!;
        var observed = old.Observation;
        var ids = state.Regions.ToHashSet(StringComparer.Ordinal);
        var regions = world.Regions.Where(r => ids.Contains(r.Id)).ToArray();
        var presence = DisplacementLedger.PresenceChanges(world.Security, world.Migration);
        var people = regions.Sum(r => Math.Max(0, _regions[_regionIndex[r.Id]].Population + presence.GetValueOrDefault(r.Id)));
        var share = (double)people / observed.Population;
        var currency = _countryCurrencies[index];
        var output = regions.Sum(r => r.NominalOutput) / world.Currencies[currency].UnitsPerDollar;
        var real = regions.Sum(r => r.RealOutput) / _scenario.Currencies[currency].UnitsPerDollar;
        var debt = parent.Debt * share;
        var reserve = (parent.EconomyReport?.External.ReservesUsd ?? 0) * share;
        long Count(long n, bool child)
        {
            var part = (long)Math.Round(n * share);
            return child ? part : n - part;
        }
        Development Partition(bool child)
        {
            var f = child ? share : 1 - share;
            var ages = old.Ages;
            var children = Count(ages.Children, child);
            var seniors = Count(ages.Seniors, child);
            var pop = child ? people : observed.Population - people;
            return old with
            {
                Observation = observed with
                {
                    CountryId = child ? state.Id : parent.Id,
                    Population = pop,
                    NominalOutputUsd = child ? output : observed.NominalOutputUsd - output,
                    RealOutputUsd = child ? real : observed.RealOutputUsd - real,
                    DebtUsd = observed.DebtUsd * f,
                    Births = Count(observed.Births, child),
                    Deaths = Count(observed.Deaths, child),
                    NetMigration = Count(observed.NetMigration, child)
                },
                Ages = ages with
                {
                    Children = children,
                    Seniors = seniors,
                    WorkingAge = pop - children - seniors,
                    Bands = ages.Bands is { } bands ? [.. bands.Select(b => b * f)] : null,
                    ChildRemainder = ages.ChildRemainder * f,
                    SeniorRemainder = ages.SeniorRemainder * f
                },
                Pressure = child ? null : old.Pressure,
                Interest = child ? null : old.Interest
            };
        }
        BudgetAccounts? Budget(bool child)
        {
            if (parent.Budget is not { } b) return null;
            if (!child) return b with
            {
                Cash = b.Cash * (1 - share),
                StabilizationFund = b.StabilizationFund * (1 - share),
                ForeignFundUsd = b.ForeignFundUsd * (1 - share),
                PaymentArrears = b.PaymentArrears * (1 - share)
            };
            return new(0, 0, 0, 0, 0, 0, b.Cash * share, DebtCoupon: b.DebtCoupon, PaymentArrears: b.PaymentArrears * share)
            {
                StabilizationFund = b.StabilizationFund * share,
                ForeignFundUsd = b.ForeignFundUsd * share
            };
        }
        BankingState? Bank(double f) => parent.Banking is not { } bank ? null : bank with
        {
            Balance = bank.Balance.Share(f),
            ReferenceBusinessOutput = bank.ReferenceBusinessOutput * f,
            Flows = null,
            Facility = bank.Facility is { } facility ? new(facility.InterestPaid * f) : null
        };
        SafetyState? Safety(bool child) => parent.Safety is not { } s ? null : s with
        {
            PoliceFte = s.PoliceFte * (child ? share : 1 - share),
            OlderPoliceCases = Count(s.OlderPoliceCases, child),
            OpenCourtCases = Count(s.OpenCourtCases, child),
            PendingReferrals = Count(s.PendingReferrals, child),
            PoliceCohorts = [.. s.PoliceCohorts.Select(c => new CaseCohort(c.Month, Count(c.Intake, child),
                Count(c.Open, child), Count(c.Cleared, child)))],
            Months = child ? [] : s.Months,
            Issues = [.. s.Issues.Where(i => ids.Contains(i.RegionId) == child)]
        };
        var remaining = parent with
        {
            Debt = parent.Debt - debt,
            ForeignPrincipal = parent.ForeignPrincipal?.Scale(1 - share),
            Budget = Budget(false),
            Banking = Bank(1 - share),
            Development = Partition(false),
            Politics = parent.Politics is { } life ? life with { Regions = [.. life.Regions.Where(r => !ids.Contains(r.Id))] } : null,
            Safety = Safety(false),
            EconomyReport = parent.EconomyReport is { } e ? e with
            {
                External = e.External with { ReservesUsd = e.External.ReservesUsd - reserve },
                History = [e.History[^1]],
                Treasury = e.Treasury with
                {
                    ForeignHeld = e.Treasury.ForeignHeld * (1 - share),
                    ForeignCurrency = e.Treasury.ForeignCurrency * (1 - share),
                    ExternalPrincipal = parent.ForeignPrincipal?.Scale(1 - share),
                    ShortBonds = e.Treasury.ShortBonds * (1 - share),
                    MediumBonds = e.Treasury.MediumBonds * (1 - share),
                    LongBonds = e.Treasury.LongBonds * (1 - share),
                    FundBalance = e.Treasury.FundBalance * (1 - share)
                }
            } : null
        };
        var child = new CountryState(state.Id, parent.GovernmentSupport, parent.IncomeTaxRate, parent.IncomeBaseRatio,
            0, 0, 0, debt, parent.Institutions!.Practice.Axes.Competition >= 40 ? state.Since.AddYears(1) : DateOnly.MaxValue,
            1, Budget(true), Safety: Safety(true), Banking: Bank(share), Development: Partition(true),
            Institutions: parent.Institutions with { Since = state.Since, Transition = null, LastChangeId = null },
            InheritedReservesUsd: reserve, ForeignPrincipal: parent.ForeignPrincipal?.Scale(share));
        var technology = world.Technology;
        if (technology != null)
        {
            var t = technology.Countries[index];
            NationalTechnology Portion(string id, double f) => t with
            {
                CountryId = id,
                FundedResearch = t.FundedResearch * f,
                ResearchOutput = t.ResearchOutput * f
            };
            technology = technology with
            {
                Countries = technology.Countries.SetItem(index, Portion(parent.Id, 1 - share))
                .Add(Portion(state.Id, share))
            };
        }
        var security = world.Security;
        if (security?.NuclearAffairs is { } diplomacy)
        {
            // A successor starts without the predecessor's treaty commitments.
            var neutral = new NuclearPosition(child.Id, "Diplomatic engagement", 0, 50, 0, 0, false, [], 1);
            security = security with { NuclearAffairs = diplomacy with { Countries = diplomacy.Countries.Add(child.Id, neutral) } };
        }
        var power = world.Power;
        if (power?.Countries.GetValueOrDefault(parent.Id) is { } account)
        {
            var books = power.Countries.ToDictionary();
            books[parent.Id] = PowerMarket.Partition(account, ids, false, 1 - share);
            books[child.Id] = PowerMarket.Partition(account, ids, true, share);
            power = power with { Countries = books };
        }
        return world with
        {
            Power = power,
            Security = security,
            Countries = world.Countries.SetItem(index, remaining).Add(child),
            Technology = technology,
            Regions = [.. world.Regions.Where(r => !ids.Contains(r.Id)), .. regions]
        };
    }
}
