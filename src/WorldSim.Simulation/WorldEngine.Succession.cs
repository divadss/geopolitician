using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private Independence Settlement(WorldState world, Independence state, RegionalMovement? movement = null)
    {
        var network = _scenario.Security?.FormationNetwork;
        var ids = state.Regions.ToHashSet();
        bool port = network?.Ports?.Any(ids.Contains) == true;
        var adjacent = (network?.Links ?? []).Where(l => !l.SeaCrossing && ids.Contains(l.From) != ids.Contains(l.To))
            .Select(l => ids.Contains(l.From) ? l.To : l.From).Where(_regionIndex.ContainsKey)
            .Select(id => _scenario.Countries[_regionCountries[_regionIndex[id]]].Id).ToHashSet();
        // Continuing access to a port is negotiated with a bordering government.
        bool Coastal(string id) => _scenario.Countries[_countryIndex[id]].Regions
            .Any(r => !ids.Contains(r.Id) && network?.Ports?.Contains(r.Id) == true);
        var partner = port ? null : adjacent.Where(Coastal).Where(id =>
            !world.Security!.Disputes.Any(d => d.Opposes(id, state.Parent)) &&
            (id == state.Parent ? movement?.Phase != "Insurgency" : AccessModel.Affinity(_scenario, world, id, state.Parent) >= 0))
            .OrderByDescending(id => id == movement?.Partner).ThenByDescending(id => id == state.Parent)
            .ThenBy(id => id, StringComparer.Ordinal).FirstOrDefault();
        var endowment = state.Regions.Average(id => world.Regions[_regionIndex[id]].Community?.Resources ?? .5);
        var local = movement?.ResourceShare ?? Math.Clamp(.4 + .4 * endowment, .25, .85);
        var account = world.Power?.Countries.GetValueOrDefault(state.Parent);
        var capacity = PowerMarket.TransferCapacity(_scenario, account, ids);
        return state with { Terms = new(local, partner, port) { GridCapacity = capacity } };
    }

    // Effective after the monthly close. Historical flows stay with the government
    // that reported them. Only opening stocks are divided between the two successors.
    private WorldState Separate(WorldState world, Independence state,
        ImmutableArray<Mandate> ballots = default, RegionalMovement? movement = null) =>
        PartitionState(world, state, ballots, movement, null, out _);

    private WorldState PartitionState(WorldState world, Independence state, ImmutableArray<Mandate> ballots,
        RegionalMovement? movement, int? volunteers, out int joined, PensionAllocation? pensions = null)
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
        // The resource fund follows the negotiated entitlement. Other assets follow residence.
        var entitlement = state.Terms?.ResourceShare ?? .5;
        var fundShare = share * entitlement / Math.Max(1e-9, share * entitlement + (1 - share) * (1 - entitlement));
        var currency = _countryCurrencies[index];
        var output = regions.Sum(r => r.NominalOutput) / world.Currencies[currency].UnitsPerDollar;
        var real = regions.Sum(r => r.RealOutput) / _scenario.Currencies[currency].UnitsPerDollar;
        var debt = parent.Debt * share;
        var reserve = (parent.EconomyReport?.External.LiquidUsd ?? 0) * share;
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
                Stocks = old.Stocks?.Portion(f),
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
                Ages = pensions != null ? (child ? pensions.Transferred : pensions.Remaining) : ages with
                {
                    Children = children,
                    Seniors = seniors,
                    WorkingAge = pop - children - seniors,
                    Bands = ages.Bands is { } bands ? [.. bands.Select(b => b * f)] : null,
                    YearCohorts = ages.YearCohorts is { } cohorts ? [.. cohorts.Select(b => b * f)] : null,
                    Turned15 = ages.Turned15 * f,
                    Turned65 = ages.Turned65 * f,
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
            // A restricted deposit is part of Cash. Split only unrestricted
            // balances by population, so neither successor can inherit a
            // larger earmark than its liquid balance.
            var free = Math.Max(0, b.Cash - b.StabilizationFund);
            var assetShare = parent.PublicAccounts?.Law.Reserve != null ? fundShare : share;
            if (!child) return b with
            {
                Cash = free * (1 - share) + b.StabilizationFund * (1 - fundShare),
                StabilizationFund = b.StabilizationFund * (1 - fundShare),
                ForeignFundUsd = b.ForeignFundUsd * (1 - assetShare),
                PaymentArrears = b.PaymentArrears * (1 - share)
            };
            return new(0, 0, 0, 0, 0, 0, free * share + b.StabilizationFund * fundShare,
                DebtCoupon: b.DebtCoupon, PaymentArrears: b.PaymentArrears * share)
            {
                StabilizationFund = b.StabilizationFund * fundShare,
                ForeignFundUsd = b.ForeignFundUsd * assetShare
            };
        }
        PublicAccounts? Accounts(bool child)
        {
            if (parent.PublicAccounts is not { } ledger) return null;
            var fraction = child ? share : 1 - share;
            var law = ledger.Law;
            var adapted = law with
            {
                ReferenceOutput = law.ReferenceOutput * fraction,
                Taxes = law.Taxes with
                {
                    Concession = law.Taxes.Concession?.Portion(fraction),
                    SharedOil = law.Taxes.SharedOil is { } rights ? [.. rights.Select(r => r.Portion(fraction))] : null
                },
                DebtLimit = law.DebtLimit * fraction,
                Needs = law.Needs?.Portion(fraction),
                Original = law.Original.Scale(fraction),
                Revised = law.Revised?.Scale(fraction),
                MonthlyRelease = law.MonthlyRelease * fraction,
                MonthlyDiversion = law.MonthlyDiversion * fraction
            };
            var claims = ledger.Taxes;
            if (claims != null)
            {
                claims = claims with
                {
                    Outstanding = claims.Outstanding * fraction,
                    Claims = [.. claims.Claims.Select(x => x.Scale(fraction))]
                };
                if (child) claims = claims with
                {
                    Collected = 0,
                    Recovered = 0,
                    Assessed = 0,
                    Relief = 0,
                    WrittenOff = 0,
                    Transferred = 0
                };
            }
            ImmutableArray<Ministry>? debts = ledger.Invoices is { } invoices
                ? [.. invoices.Select(m => m.Scale(fraction))] : null;
            if (!child)
                return ledger with
                {
                    Law = adapted,
                    Invoices = debts,
                    Taxes = claims,
                    OpeningPortfolioUsd = ledger.OpeningPortfolioUsd * (1 - (law.Reserve != null ? fundShare : share)),
                    BeforeTransfer = ledger.BeforeTransfer ?? TreasuryOpening.Read(parent)
                };
            var temporary = adapted with
            {
                Status = "Provisional",
                Decided = state.Since,
                Vote = null,
                ProvisionalMonths = 1,
                Supplement = null,
                Rejections = null,
                Reason = null,
                Revised = null,
                RevisedOn = null,
                EmergencyUntil = null,
                MonthlyRelease = 0,
                MonthlyDiversion = 0
            };
            return new(temporary, null, [], [], claims, Invoices: debts)
            {
                OpeningPortfolioUsd = ledger.OpeningPortfolioUsd * (law.Reserve != null ? fundShare : share),
                Endowment = ledger.Endowment,
                BeforeTransfer = new(0, 0, 0, 0, 0, null)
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
        var bonds = BondMaturities.Reconcile(parent.Maturities, parent.EconomyReport?.Treasury);
        var definition = _scenario.Countries[index];
        if (world.Countries.Length > _scenario.Countries.Length)
        {
            var transferred = world.Constitution?.States.Where(s => s.Parent == parent.Id && s.Since == world.Date && s.Id != state.Id &&
                world.Countries.Any(c => c.Id == s.Id)).SelectMany(s => s.Regions).ToHashSet();
            if (transferred?.Count > 0) definition = definition with { Regions = [.. definition.Regions.Where(r => !transferred.Contains(r.Id))] };
        }
        var goods = PartitionMerchandise(parent, share,
            observed.NominalOutputUsd > 0 ? output / observed.NominalOutputUsd : share);
        var rural = PrimarySector.Partition(_scenario, world, parent, definition, _regionIndex, ids, share);
        var mines = MaterialMarket.Partition(parent, fundShare, ids);
        var remaining = parent with
        {
            Progress = parent.Progress is { } progress ? progress with { Minerals = mines.Retained } : null,
            InheritedRural = rural.Retained,
            InheritedMerchandise = goods.Retained,
            InheritedMinerals = parent.Progress == null ? mines.Retained : default,
            Debt = parent.Debt - debt,
            Maturities = bonds?.Portion(1 - share),
            ForeignPrincipal = parent.ForeignPrincipal?.Scale(1 - share),
            Budget = Budget(false),
            PublicAccounts = Accounts(false),
            Institutions = parent.Institutions?.Government is { Districts.Length: > 0 } government
                ? parent.Institutions with
                {
                    Government = government with
                    {
                        Districts = [.. government.Districts.Where(r => !ids.Contains(r.Region))]
                    }
                } : parent.Institutions,
            Banking = Bank(1 - share),
            Development = Partition(false),
            Assembly = CompensatorySeats.Release(parent, _scenario.Countries[index], ids),
            Politics = parent.Politics is { } life ? life with { Regions = [.. life.Regions.Where(r => !ids.Contains(r.Id))] } : null,
            Safety = Safety(false),
            EconomyReport = parent.EconomyReport is { } e ? e with
            {
                External = e.External with { ReservesUsd = e.External.ReservesUsd - reserve },
                PreviousPrices = e.PreviousPrices ?? [.. e.History.TakeLast(12).Select(p => p.Prices)],
                History = [e.History[^1]],
                Treasury = e.Treasury with
                {
                    ForeignHeld = e.Treasury.ForeignHeld * (1 - share),
                    ForeignCurrency = e.Treasury.ForeignCurrency * (1 - share),
                    ExternalPrincipal = parent.ForeignPrincipal?.Scale(1 - share),
                    ShortBonds = e.Treasury.ShortBonds * (1 - share),
                    MediumBonds = e.Treasury.MediumBonds * (1 - share),
                    LongBonds = e.Treasury.LongBonds * (1 - share),
                    FundBalance = e.Treasury.FundBalance * (1 - fundShare)
                }
            } : null
        };
        joined = 0;
        var security = world.Security;
        if (security != null && _scenario.Security is { } rules)
        {
            security = MilitarySuccession.Divide(security, rules, definition, state, share,
                volunteers ?? movement?.Defectors ?? 0, out joined, localOnly: volunteers.HasValue);
        }
        var personnel = security?.Defense.FirstOrDefault(d => d.CountryId == state.Id)?.ActivePersonnel ?? 0;
        var satisfaction = regions.Sum(r => r.Satisfaction * Math.Max(0, _regions[_regionIndex[r.Id]].Population +
            presence.GetValueOrDefault(r.Id))) / Math.Max(1, people);
        var districts = parent.Politics?.Regions.Where(r => ids.Contains(r.Id)).ToImmutableArray() ?? [];
        var local = FoundingMandate.From(ballots, districts, satisfaction, movement, joined, personnel);
        var child = new CountryState(state.Id, local.Approval, parent.IncomeTaxRate, parent.IncomeBaseRatio,
            0, 0, 0, debt, DateOnly.MaxValue,
            1, Budget(true), Safety: Safety(true), Banking: Bank(share), Development: Partition(true),
            Institutions: parent.Institutions! with
            {
                Government = CharterDraft.Founding(parent, state.Since, regions.Length, local),
                Statutes = parent.Institutions.Statutes is { } laws ? laws with
                {
                    RoyalInitiative = false,
                    Council = false,
                    Rotation = false,
                    Ballot = null,
                    Proposal = null,
                    Introduced = null,
                    PendingBallot = null
                } : null,
                Since = state.Since,
                Transition = null,
                LastChangeId = null
            },
            InheritedReservesUsd: reserve, ForeignPrincipal: parent.ForeignPrincipal?.Scale(share))
        {
            Maturities = bonds?.Portion(share),
            PublicAccounts = Accounts(true),
            InheritedRural = rural.Released,
            InheritedMerchandise = goods.Released,
            InheritedMinerals = mines.Released,
            FoundingBranches = FoundingParties.Branches(_scenario.Countries[index], parent, districts, state.Since)
        };
        var technology = world.Technology;
        if (technology != null)
        {
            var t = technology.Countries[index];
            NationalTechnology Portion(string id, double f) => t with
            {
                CountryId = id,
                FundedResearch = t.FundedResearch * f,
                ResearchOutput = t.ResearchOutput * f,
                Research = t.Research?.Portion(f, id != parent.Id)
            };
            technology = technology with
            {
                Countries = technology.Countries.SetItem(index, Portion(parent.Id, 1 - share))
                .Add(Portion(state.Id, share))
            };
        }
        if (security?.NuclearAffairs is { } diplomacy)
        {
            // A successor starts without the predecessor's treaty commitments.
            var neutral = new NuclearPosition(child.Id, "Diplomatic engagement", 0, 50, 0, 0, false, [], 1);
            security = security with { NuclearAffairs = diplomacy with { Countries = diplomacy.Countries.Add(child.Id, neutral) } };
        }
        var power = world.Power;
        if (power?.Countries.ContainsKey(parent.Id) == true)
            power = PowerMarket.Partition(power, _scenario, state, ids, share);
        // The successor inherits its residents, not the former national average.
        if (parent.Communities is { } communities)
        {
            CommunityReport Constituents(IEnumerable<RegionState> members)
            {
                var pool = new CommunityPopulation.Pool();
                foreach (var r in members)
                    if (r.Communities is { } local)
                        pool.Add(local, _regions[_regionIndex[r.Id]].Population + presence.GetValueOrDefault(r.Id));
                return communities with
                {
                    Native = pool.Native,
                    Nationalities = pool.Nations,
                    Learned = pool.Learned,
                    Petition = null,
                    Constituency = null,
                    DiasporaVoice = 0
                };
            }
            child = child with { Communities = Constituents(regions) };
            remaining = remaining with
            {
                Communities = Constituents(_countryRegions[index].RegionIndexes
                .Select(j => world.Regions[j]).Where(r => !ids.Contains(r.Id)))
            };
        }
        if (parent.Faith is { } faith && regions.All(r => r.Faith != null))
        {
            FaithReport PortionOfPopulation(IEnumerable<RegionState> members, bool successor)
            {
                var shares = new double[Beliefs.Names.Length];
                double practice = 0, count = 0;
                foreach (var r in members)
                {
                    var n = Math.Max(0, _regions[_regionIndex[r.Id]].Population + presence.GetValueOrDefault(r.Id));
                    count += n;
                    practice += n * r.Faith!.Practice;
                    for (var k = 0; k < shares.Length; k++) shares[k] += n * r.Faith.Shares[k];
                }
                var composition = FaithPopulation.Normalize(shares);
                var intensity = practice / Math.Max(1, count);
                return faith with
                {
                    Shares = composition,
                    Practice = intensity,
                    History = successor ? [new(world.Date, composition, intensity)] : faith.History,
                    Grants = faith.Grants * (successor ? share : 1 - share),
                    Refugees = successor ? 0 : faith.Refugees,
                    Protest = successor ? null : faith.Protest
                };
            }
            child = child with { Faith = PortionOfPopulation(regions, true) };
            remaining = remaining with
            {
                Faith = PortionOfPopulation(_countryRegions[index].RegionIndexes
                .Select(j => world.Regions[j]).Where(r => !ids.Contains(r.Id)), false)
            };
        }
        return world with
        {
            Power = power,
            CivilTransport = DivideFreight(world.CivilTransport, parent.Id, child.Id, ids, share,
                world.Power?.Countries.GetValueOrDefault(parent.Id)?.AtSea is > 0 and var gas
                    ? (power?.Countries.GetValueOrDefault(child.Id)?.AtSea ?? 0) / gas : share),
            Security = security,
            Countries = world.Countries.SetItem(index, remaining).Add(child),
            Technology = technology,
            Regions = [.. world.Regions.Where(r => !ids.Contains(r.Id)), .. regions]
        };
    }

    internal static CivilTransportState? DivideFreight(CivilTransportState? civil, string parent, string child,
        HashSet<string> regions, double share, double gasShare)
    {
        if (civil?.Maritime?.Afloat is not { Length: > 0 } afloat) return civil;
        var batches = ImmutableArray.CreateBuilder<CargoBatch>(afloat.Length);
        foreach (var b in afloat)
        {
            if (b.Order.Buyer != parent)
            {
                batches.Add(b);
                continue;
            }
            // Regional contracts follow the destination. National stock follows
            // the same share as the corresponding power and industry accounts.
            var part = b.Order.Region is { } region ? regions.Contains(region) ? 1 : 0 :
                b.Order.Traffic == "lng" ? Math.Clamp(gasShare, 0, 1) : share;
            if (part < 1) batches.Add(b with { Quantity = b.Quantity * (1 - part), ValueUsd = b.ValueUsd * (1 - part) });
            if (part > 0) batches.Add(b with
            {
                Order = b.Order with { Buyer = child },
                Quantity = b.Quantity * part,
                ValueUsd = b.ValueUsd * part
            });
        }
        return civil with { Maritime = civil.Maritime with { Afloat = batches.ToImmutable() } };
    }
}
