using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public sealed partial class WorldEngine
{
    private static double Appeal(CountryState c) => Math.Clamp(
        .25 * (c.Politics?.Power.Stability ?? 50) / 100 +
        .30 * (c.Development?.Education ?? .5) + .20 * (c.Society?.Administration ?? 50) / 100 +
        .25 * (c.Progress?.Reputation ?? 50) / 100 + .05 * c.Effect("Cooperation") - .35 * (c.EconomyReport?.Funding?.Stress ?? 0), 0, 1);

    private ForeignFlows[] Partnerships(WorldState opening, WorldState world, CrossBorder[] books)
    {
        var countries = world.Countries;
        int n = countries.Length;
        var hosted = new double[n];
        var centres = new string?[n];
        var shifted = new double[n];
        var debt = new double[n];
        var aid = new double[n];
        var service = new double[n];
        var borrowing = new double[n];
        var programs = countries.Select(_ => new List<DevelopmentProgram>()).ToArray();
        var blocked = new CooperationClimate(_scenario.Security, world.Security, world.Date);
        double Output(int i) => countries[i].Development?.Observation.NominalOutputUsd ?? 0;
        double Income(int i) => Output(i) * 12e6 / Math.Max(1L, countries[i].Development?.Observation.Population ?? 0);
        bool Eligible(int i) => countries[i].Institutions is { HasState: true, UsesMoney: true } && Output(i) > 0;
        var candidates = Enumerable.Range(0, n).Where(Eligible).Where(i => Income(i) < 5500).ToArray();
        var hubs = Enumerable.Range(0, n).Where(Eligible).Where(i => countries[i].Id is "LUX" or "IRL" or "SGP" or "CHE" or "BHS" or "PAN").ToArray();
        foreach (var (i, c) in countries.Index())
        {
            if (!Eligible(i)) continue;
            var old = c.Progress?.Finance;
            var openness = (c.Institutions!.Practice.Axes.InternationalOpenness / 100);
            if (!hubs.Contains(i) && hubs.Length > 0 && old?.CapitalUsd > 0)
            {
                var j = hubs.Where(j => !blocked.Contains(BilateralDiplomacy.Key(c.Id, countries[j].Id)))
                    .OrderByDescending(j => Appeal(countries[j]) + .25 * RandomEventCalendar.Sample(_scenario.EventSeed,
                        new DateOnly(world.Date.Year, 1, 1), c.Id, countries[j].Id)).FirstOrDefault(-1);
                if (j >= 0)
                {
                    var avoidance = openness * (1 - .007 * (c.Society?.Administration ?? 50));
                    var profit = Math.Min(.004 * Output(i), .004 * old.CapitalUsd) * avoidance;
                    centres[i] = countries[j].Id;
                    shifted[i] = profit;
                    hosted[j] += profit;
                    books[i].Income -= profit;
                    books[j].Income += profit;
                }
            }

            // One development facility per donor. Principal is a capital flow,
            // interest is income and grants are current transfers.
            var prior = old?.Programs.FirstOrDefault(p => p.Organization == null && p.Purpose != "Civil cooperation");
            var recipient = prior == null ? -1 : _countryIndex.GetValueOrDefault(prior.Recipient, -1);
            if (prior == null && Income(i) > 12000 && world.Date.Month == 1 && (c.EconomyReport?.Funding?.Stress ?? 0) < .35)
            {
                recipient = candidates.Where(j => i != j && !blocked.Contains(BilateralDiplomacy.Key(c.Id, countries[j].Id)))
                    .OrderByDescending(j => .22 * Appeal(countries[j]) + .18 * (countries[j].Progress?.Reputation ?? 50) / 100
                        + .2 * (1 - Income(j) / 5500) + .2 * (books[j].Investors.ContainsKey(c.Id) ? 1 : 0)
                        + .1 * NationalReviewModel.Influence(countries[j], c.Id)
                        + .003 * DiplomaticHistory.Affinity(c, countries[j])
                        + .4 * RandomEventCalendar.Sample(_scenario.EventSeed, world.Date, c.Id, countries[j].Id)).FirstOrDefault(-1);
            }
            if (recipient < 0 || recipient == i) continue;
            var target = countries[recipient];
            var active = Eligible(recipient) && !blocked.Contains(BilateralDiplomacy.Key(c.Id, target.Id));
            // Preserve principal while the relationship is suspended. Resume the
            // schedule after reopening rather than forcing an immediate balloon payment.
            var months = (prior?.Months ?? 0) + (active ? 1 : 0);
            var principal = prior?.OutstandingUsd ?? 0;
            var stressed = !active || target.Budget?.PaymentArrears > 0 || target.EconomyReport?.Treasury.Rating == "D";
            var annual = Math.Min(.001 * Output(i), Math.Max(0, .01 * Output(recipient) - aid[recipient]));
            var tie = CivilRelations.Link(c, target.Id);
            var conditions = Math.Clamp(.9 + AccessModel.Affinity(_scenario, world, c.Id, target.Id) * .003
                + (tie?.Accord == true ? .1 : 0) - Math.Min(.5, (tie?.Breaches ?? 0) * .15), 0, 1);
            if (StrategicReview.Last(c) is { } sponsor && StrategicReview.Last(target) is { } client)
            {
                if (client.Rival == c.Id && sponsor.Doctrine != "Isolation")
                    conditions = Math.Min(1, conditions + .15 * (1 - client.Dependence));
                if (client.Patron == c.Id && sponsor.Doctrine == "Assertive" && tie?.Accord != true)
                    conditions *= 1 - .5 * client.Dependence;
            }
            var capacity = active && months <= 60 && c.Budget?.PaymentArrears is not > 0
                ? annual * (1 - (c.EconomyReport?.Funding?.Stress ?? 0)) : 0;
            var funding = capacity * conditions;
            // A signed floor can restore discretionary cuts within the funded
            // programme. It cannot extend its credit window or create money.
            if (capacity > funding && target.Society?.Office?.Agenda.FirstOrDefault(n =>
                n is { Topic: DiplomaticFlows.Aid, Stage: "In force", Terms: not null } &&
                n.Partner == c.Id) is { } agreement)
            {
                var required = AgreementPerformance.Requested(agreement.Terms!, agreement.Offer);
                funding = Math.Min(capacity, Math.Max(funding, required));
            }
            var grant = funding * (stressed ? 1 : .35);
            var draw = months <= 24 && !stressed ? funding - grant : 0;
            var repay = months <= 24 || stressed ? 0 : principal / Math.Max(1, 121 - months);
            var interest = stressed ? 0 : principal * .015 / 12;
            // Bilateral relief extinguishes the same claim on both ledgers.
            var haircut = active && stressed && prior?.Arrears >= 12 && conditions >= .65 &&
                c.Budget?.PaymentArrears is not > 0 ? Math.Min(principal, funding * .5) : 0;
            grant -= haircut;
            var outstanding = principal + draw - repay - haircut;
            var purpose = prior?.Purpose ?? (target.Development!.Health < target.Development.Education ? "Healthcare" : "Education");
            if (months <= 60 || principal > 0)
                programs[i].Add(new(target.Id, prior?.Started ?? world.Date, purpose, outstanding, draw, repay, interest, grant, months,
                    stressed && principal > 0 ? (prior?.Arrears ?? 0) + 1 : 0)
                { ForgivenUsd = haircut });
            books[i].Transfers -= grant;
            books[recipient].Transfers += grant;
            books[i].Income += interest;
            books[recipient].Income -= interest;
            borrowing[i] -= draw - repay;
            borrowing[recipient] += draw - repay;
            debt[recipient] += outstanding;
            service[recipient] += repay + interest;
            aid[recipient] += grant;
            if (grant + outstanding > 0) books[recipient].Link(c.Id, 0, 0, 0);
        }

        // The institution matches two national accounts. No unrecorded third-party inflow.
        var bank = OrganizationPolicy.Roster(_scenario, opening, "IBRD");
        var borrowers = Enumerable.Range(0, n).Where(j => Eligible(j) && bank.Contains(countries[j].Id)
            && Income(j) < 9000 && countries[j].Budget?.PaymentArrears is not > 0).ToArray();
        var committed = countries.SelectMany(c => c.Progress?.Finance.Programs ?? [])
            .Where(p => p.Organization == "IBRD").Select(p => p.Recipient).ToHashSet();
        foreach (var (i, donor) in countries.Index())
        {
            var prior = donor.Progress?.Finance.Programs.FirstOrDefault(p => p.Organization == "IBRD");
            var lending = Eligible(i) && bank.Contains(donor.Id) && Income(i) >= 12000 && donor.Budget?.PaymentArrears is not > 0;
            if (prior == null && !lending) continue;
            var j = prior != null ? _countryIndex.GetValueOrDefault(prior.Recipient, -1) :
                borrowers.Where(j => !committed.Contains(countries[j].Id) &&
                    !blocked.Contains(BilateralDiplomacy.Key(donor.Id, countries[j].Id)))
                .OrderByDescending(j => Appeal(countries[j]) + (countries[j].Progress?.Damage ?? 0)
                    + .3 * RandomEventCalendar.Sample(_scenario.EventSeed, world.Date, donor.Id, countries[j].Id)).FirstOrDefault(-1);
            if (j < 0) continue;
            var target = countries[j];
            var project = prior?.Purpose ?? (target.Progress?.Damage > .005 ? "Reconstruction" :
                target.Development!.Health < .65 ? "Healthcare" : target.Development.Education < .65 ? "Education" : "Infrastructure");
            var balance = prior?.OutstandingUsd ?? 0;
            var paused = !Eligible(j) || target.Budget?.PaymentArrears > 0 || target.EconomyReport?.Treasury.Rating == "D";
            var age = (prior?.Months ?? 0) + (paused ? 0 : 1);
            var delivery = Math.Clamp((target.Society?.Administration ?? _scenario.Countries[j].Institutions?.Capacity ?? 50) / 100
                * (1 - (target.Politics?.Power.Corruption ?? 30) / 100), 0, 1);
            var draw = lending && !paused && age <= 36 && bank.Contains(target.Id)
                && !blocked.Contains(BilateralDiplomacy.Key(donor.Id, target.Id))
                ? Math.Min(.0003 * Output(i), .006 * Output(j)) * delivery : 0;
            if (draw + balance <= 0) continue;
            committed.Add(target.Id);
            var repay = paused || age <= 36 ? 0 : balance / Math.Max(1, 181 - age);
            var interest = paused ? 0 : balance * .01 / 12;
            var outstanding = balance + draw - repay;
            programs[i].Add(new(target.Id, prior?.Started ?? world.Date, project, outstanding,
                draw, repay, interest, 0, age, paused ? (prior?.Arrears ?? 0) + 1 : 0, "IBRD"));
            borrowing[i] -= draw - repay;
            borrowing[j] += draw - repay;
            books[i].Income += interest;
            books[j].Income -= interest;
            debt[j] += outstanding;
            service[j] += repay + interest;
            books[j].Link(donor.Id, 0, 0, 0);
        }

        foreach (var body in new[] { "GCC", "OAU", "UN" })
        {
            var roster = OrganizationPolicy.Roster(_scenario, opening, body);
            var participants = Enumerable.Range(0, n).Where(i => Eligible(i) && roster.Contains(countries[i].Id)).ToArray();
            if (participants.Length < 2) continue;
            double Urgency(int j)
            {
                var c = countries[j];
                var need = (c.Progress?.Damage ?? 0) + c.Development!.Observation.Shortfall;
                if (body == "GCC") need += (c.EconomyReport?.Funding?.Stress ?? 0) + (c.Budget?.PaymentArrears > 0 ? 1 : 0);
                return need;
            }
            var recipient = participants.OrderByDescending(Urgency).ThenBy(Income).First();
            var urgent = Urgency(recipient) > .01;
            if (!urgent && body != "GCC") continue;
            var target = countries[recipient].Id;
            var donors = participants.Where(i => i != recipient && countries[i].Budget?.PaymentArrears is not > 0 &&
                (countries[i].EconomyReport?.Funding?.Stress ?? 0) < .4 && (body != "UN" || Income(i) >= 12000) &&
                !blocked.Contains(BilateralDiplomacy.Key(countries[i].Id, target))).ToArray();
            var pool = donors.Sum(Output);
            if (pool <= 0) continue;
            var rate = body == "GCC" ? .0003 : body == "OAU" ? (opening.Organizations?.AfricanUnion == null ? .0001 : .0002) : .00001;
            var envelope = Math.Min(.005 * Output(recipient), pool * rate);
            var purpose = !urgent ? "Infrastructure" : body == "OAU" && countries[recipient].Progress?.Damage > .005
                ? "Reconstruction" : "Humanitarian aid";
            foreach (var i in donors)
            {
                var grant = envelope * Output(i) / pool;
                programs[i].Add(new(target, world.Date, purpose, 0, 0, 0, 0, grant, 1, 0, body));
                books[i].Transfers -= grant;
                books[recipient].Transfers += grant;
                aid[recipient] += grant;
            }
        }

        // A regional development bank pools funding. Use member accounts
        // as counterparties, as for IBRD, without giving a bilateral grant
        // or construction budget to the borrower.
        var month = world.Date.AddMonths(-1);
        if (_scenario.GlobalCalibration && month >= ReserveFacility.DisbursementMonth &&
            _countryIndex.TryGetValue(ReserveFacility.Recipient, out var recipientIndex))
        {
            var borrower = countries[recipientIndex];
            // The dated disbursement belongs to the historical comparison.
            // Loans already on the books still have to be serviced in old saves.
            var request = _scenario.ReferenceExperiment ? ReserveFacility.Request(month, borrower) : 0;
            var shares = new List<(int Index, DevelopmentProgram? Prior, bool Paused, double Capacity)>();
            foreach (var id in ReserveFacility.FundingMembers)
            {
                if (!_countryIndex.TryGetValue(id, out var i)) continue;
                var member = countries[i];
                var prior = member.Progress?.Finance.Programs.FirstOrDefault(p =>
                    p.Organization == ReserveFacility.Lender && p.Recipient == borrower.Id);
                if (prior == null && request <= 0) continue;
                var paused = !Eligible(i) || !Eligible(recipientIndex) || borrower.Budget?.PaymentArrears > 0 ||
                    borrower.EconomyReport?.Treasury.Rating == "D" ||
                    blocked.Contains(BilateralDiplomacy.Key(member.Id, borrower.Id));
                var room = request <= 0 || paused || member.Budget?.PaymentArrears > 0 ? 0 :
                    Math.Max(0, .01 * Output(i) * (1 - (member.EconomyReport?.Funding?.Stress ?? 0))
                        - programs[i].Sum(p => p.GrantUsd + p.DisbursedUsd));
                shares.Add((i, prior, paused, room));
            }
            var capacity = shares.Sum(s => s.Capacity);
            var fraction = capacity > 0 ? Math.Min(1, request / capacity) : 0;
            foreach (var (i, prior, paused, room) in shares)
            {
                var loan = ReserveFacility.Settle(month, prior, room * fraction, paused);
                if (loan == null) continue;
                programs[i].Add(loan);
                var net = loan.DisbursedUsd - loan.PrincipalUsd;
                borrowing[i] -= net;
                borrowing[recipientIndex] += net;
                books[i].Income += loan.InterestUsd;
                books[recipientIndex].Income -= loan.InterestUsd;
                books[recipientIndex].ReserveDeposit += ReserveFacility.Deposit(loan.DisbursedUsd);
                debt[recipientIndex] += loan.OutstandingUsd;
                service[recipientIndex] += loan.PrincipalUsd + loan.InterestUsd;
            }
        }

        // Opening five-year commitments. The sponsor represents the financing consortium.
        // Settle both sides before allocating the next month's construction envelope.
        const string partnership = "Development partnership";
        var elapsed = (world.Date.Year - _scenario.Start.Year) * 12 + world.Date.Month - _scenario.Start.Month;
        var debtDraw = new double[n];
        foreach (var program in programs.SelectMany(list => list))
            if (_countryIndex.TryGetValue(program.Recipient, out var borrower))
                debtDraw[borrower] += program.DisbursedUsd - program.PrincipalUsd;
        var projects = new double[n];
        foreach (var (j, target) in countries.Index())
        {
            if (_scenario.Id != "world-2000" || EconomicHistory.Development(target.Id) is not { } plan ||
                !_countryIndex.TryGetValue(plan.Sponsor, out var i)) continue;
            var donor = countries[i];
            var prior = donor.Progress?.Finance.Programs.FirstOrDefault(p =>
                p.Organization == partnership && p.Purpose == "Infrastructure" && p.Recipient == target.Id);
            var balance = prior?.OutstandingUsd ?? 0;
            if (elapsed >= 120 && balance <= 0) continue;
            var active = Eligible(i) && Eligible(j) && !blocked.Contains(BilateralDiplomacy.Key(donor.Id, target.Id));
            var stressed = !active || target.Budget?.PaymentArrears > 0 || target.EconomyReport?.Treasury.Rating == "D";
            // Wind commitments down over a second planning cycle. Servicing survives expiry.
            var phase = Math.Clamp((120 - elapsed) / 60d, 0, 1);
            var capacity = !active || phase == 0 || donor.Budget?.PaymentArrears > 0 ? 0 :
                Math.Max(0, .002 * Output(i) * (1 - (donor.EconomyReport?.Funding?.Stress ?? 0))
                    - programs[i].Sum(p => p.GrantUsd + p.DisbursedUsd));
            // Net ODA includes concessional credit. Deduct other settled support before
            // splitting the residual between grants and loans. Project credit is separate.
            var openingRate = opening.Currencies[_countryCurrencies[j]].UnitsPerDollar;
            var fiscal = target.Budget is { } treasury
                ? (treasury.CompactGrants + treasury.CompactProjects + treasury.CompactMaterials + treasury.CompactLocal.Total +
                    Math.Max(0, treasury.DevelopmentAid)) / openingRate : 0;
            // Do not pay again through a project programme for duties assigned
            // to a bilateral agreement, including suspended reimbursements.
            if (target.PublicAccounts?.Compact is { Closed: false } compact && _countryIndex.TryGetValue(compact.Donor, out var sponsor))
            {
                var quote = opening.Currencies[_countryCurrencies[sponsor]].UnitsPerDollar;
                var earmarked = BudgetCooperation.Invoice(compact, world.Date.AddMonths(-1), false, 0, quote).Earmarked;
                fiscal += Math.Max(0, earmarked - ((target.Budget?.CompactGrants ?? 0) +
                    (target.Budget?.CompactProjects ?? 0) + (target.Budget?.CompactMaterials ?? 0)) / openingRate);
            }
            var envelope = plan.AnnualAidUsd / 12;
            var assistance = Math.Max(0, Math.Min(.18 * Output(j), phase * envelope) -
                fiscal - aid[j] - Math.Max(0, debtDraw[j]));
            var grant = Math.Min(capacity, .8 * assistance);
            var project = phase * Output(j) * plan.ProjectShare;
            var draw = stressed ? 0 : Math.Min(capacity - grant, .2 * assistance + project);
            var repay = elapsed <= 90 || stressed ? 0 : balance / Math.Max(1, 241 - elapsed);
            var interest = stressed ? 0 : balance * .015 / 12;
            var outstanding = balance + draw - repay;
            var health = .15 * grant;
            if (health > 0) programs[i].Add(new(target.Id, _scenario.Start, "Healthcare", 0, 0, 0, 0,
                health, elapsed, 0, partnership));
            programs[i].Add(new(target.Id, _scenario.Start, "Infrastructure", outstanding, draw, repay, interest,
                grant - health, elapsed, stressed && balance > 0 ? (prior?.Arrears ?? 0) + 1 : 0, partnership));
            books[i].Transfers -= grant;
            books[j].Transfers += grant;
            books[i].Income += interest;
            books[j].Income -= interest;
            borrowing[i] -= draw - repay;
            borrowing[j] += draw - repay;
            debt[j] += outstanding;
            service[j] += repay + interest;
            aid[j] += grant;
            projects[j] = grant - health + draw;
            if (grant + outstanding > 0) books[j].Link(donor.Id, 0, 0, 0);
        }

        return [.. countries.Select((c,i) =>
        {
            var book = books[i];
            var history = (c.Progress?.Finance.Investors ?? []).ToDictionary(x => x.Partner);
            foreach (var link in history.Values)
                if (link.CapitalUsd > .001 && _countryIndex.ContainsKey(link.Partner))
                    book.Link(link.Partner,0,0,0);
            var investors = book.Investors.Values.Select(x =>
            {
                var stock = .996 * (history.GetValueOrDefault(x.Partner)?.CapitalUsd ?? 0) + x.NewInvestmentUsd;
                var support = programs[_countryIndex[x.Partner]].Where(p => p.Recipient == c.Id);
                var share = (stock + support.Sum(p => p.OutstandingUsd + 12 * p.GrantUsd)) / Math.Max(.001,Output(i)*12);
                var influence = Math.Clamp(400 * share + 20 * x.NewInvestmentUsd / Math.Max(.001,book.Inward),0,100);
                return x with { CapitalUsd = stock, Influence = influence };
            }).OrderByDescending(x => x.Influence).ThenBy(x => x.Partner,StringComparer.Ordinal).ToImmutableArray();
            var stress = investors.Sum(x => x.Stress * x.ExposureUsd) + book.AtRisk;
            var contagion = Math.Clamp(stress / Math.Max(.01,Output(i)*.08),0,1);
            return new ForeignFlows(investors,[..programs[i]],investors.Sum(x => x.CapitalUsd),contagion,
                centres[i],shifted[i],hosted[i],debt[i],aid[i],service[i],Appeal(c),borrowing[i]) { ProjectFundingUsd = projects[i] };
        })];
    }
}
