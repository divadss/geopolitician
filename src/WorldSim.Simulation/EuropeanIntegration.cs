using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Core.EuropeanStage;

namespace WorldSim.Simulation;

internal static class EuropeanIntegration
{
    // Existing saves keep their actual withdrawals and any monetary conversion already settled.
    internal static EuropeanUnion? Open(Scenario scenario, WorldState world)
    {
        if (world.Europe != null || scenario.History?.Europe is not { } catalog || scenario.Id != "world-2000")
            return world.Europe;
        var bloc = world.Blocs?.FirstOrDefault(b => b.Id == "EU");
        var efta = world.Blocs?.FirstOrDefault(b => b.Id == "EFTA");
        var countries = new Dictionary<string, EuropeanParticipation>(StringComparer.Ordinal);
        foreach (var c in scenario.Countries)
        {
            var id = c.Id;
            var stage = catalog.CouncilVotes.ContainsKey(id) ? (bloc?.Former.Contains(id) == true ? Former : Member) :
                catalog.Negotiating.Contains(id) ? Negotiating : catalog.Invited.Contains(id) ? Invited :
                catalog.Candidates.Contains(id) ? Candidate : Partner;
            var eea = catalog.EeaPartners.Contains(id);
            if (stage == Partner && !eea) continue;
            var converted = scenario.History.MonetaryCalendar?.Countries.GetValueOrDefault(id)?
                .LastOrDefault(change => change.Peg?.Anchor == "EUR" && change.On <= world.Date);
            // Legacy rosters do not date withdrawals. Do not label the upgrade date as a political event.
            countries[id] = new(stage, scenario.Start, stage == Member ? catalog.CouncilVotes[id] : 0,
                stage == Member ? catalog.ParliamentSeats[id] : 0, catalog.Schengen.Contains(id),
                c.CurrencyId == "EUR" || converted != null, eea && efta?.Former.Contains(id) != true,
                stage == Member ? 100 : stage == Negotiating ? 30 : stage == Invited ? 15 : 0,
                ConvergenceMonths: scenario.Mandate(c.CurrencyId)?.ConvergenceMonths ?? 0, EuroSince: converted?.On, EuroRatio: converted?.Peg?.Ratio);
        }
        return new(countries, bloc?.Cohesion ?? 70, bloc?.FractureYears ?? 0, bloc?.Dissolved);
    }

    private static double Mandate(CountryState country) => country.Politics is { Parties.Length: > 0 } life
        ? life.Parties.Sum(p => p.Program.Integration * p.Support) / 100
        : country.Institutions?.Practice.Axes.InternationalOpenness ?? 50;

    private static double Opinion(CountryState country, EuropeanFunds? funds)
    {
        var net = (funds?.Net ?? 0) / Math.Max(.001, country.Development?.Observation.NominalOutputUsd ?? 0);
        return Math.Clamp(.46 * Mandate(country) + .28 * (country.Institutions?.Practice.Axes.InternationalOpenness ?? 50)
            + .16 * (country.Society?.HouseholdConfidence ?? 50) + .1 * country.GovernmentSupport
            + Math.Clamp(400 * net, -6, 8) - 15 * (country.EconomyReport?.Funding?.Stress ?? 0), 0, 100);
    }

    // Settle the elapsed month with the old rights. Decisions take effect on the publication date.
    internal static EuropeanUnion Close(EuropeanUnion opening, Scenario scenario, WorldState world,
        DateOnly date, EuropeanSettlement? settlement, EuropeanDecision? tradeVote, ImmutableArray<WorldEvent>.Builder events)
    {
        if (opening.Dissolved != null) return opening with { Settlement = null };
        var catalog = scenario.History!.Europe!;
        var states = world.Countries.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var members = opening.Countries.Where(p => p.Value.Member).Select(p => p.Key).ToArray();
        var rows = new Dictionary<string, EuropeanParticipation>(opening.Countries, StringComparer.Ordinal);
        // A live offensive or a recently signed armistice precludes a new accession mandate.
        var aggression = (world.Security?.Disputes ?? []).Where(w => WarAccountability.Severe(w) &&
            (w.PeaceOn == null || w.PeaceOn.Value.AddMonths(12) > date))
            .Select(w => w.Initiator!).ToHashSet();
        var voting = date.Month == 6 && date.Year % 5 == 4;
        var cohesion = opening.Cohesion;
        var fracture = opening.FractureYears;
        if (date.Month == 1 && members.Length > 0)
        {
            var loyalty = members.Average(id =>
            {
                var country = states[id];
                var broken = country.Society?.Relations.Where(r => members.Contains(r.Partner)).Sum(r => r.Breaches) ?? 0;
                return Math.Clamp(Opinion(country, settlement?.Accounts.GetValueOrDefault(id)) + 12 -
                    8 * Math.Min(3, broken) + .15 * ((country.Progress?.Reputation ?? 50) - 50), 0, 100);
            });
            cohesion = .7 * cohesion + .3 * loyalty;
            fracture = cohesion < 42 ? fracture + 1 : 0;
        }
        if (voting && members.Length > 0) Publish(members[0], "European Parliament elected");
        foreach (var (id, prior) in opening.Countries)
        {
            var country = states[id];
            var support = Opinion(country, settlement?.Accounts.GetValueOrDefault(id));
            var row = prior with { Support = support };
            if (prior.Member)
            {
                // Older saves used zero for full members, reserving alignment for candidates.
                var alignment = prior.Alignment == 0 ? 100 : prior.Alignment;
                var breach = country.ElectionCycle?.SuspendedOn != null ||
                    country.Institutions?.Practice.Axes.ExecutiveChecks < 25;
                var lag = country.Institutions?.Laws.Axes.Economic.Contracts < 50;
                var change = breach ? -10 : lag || country.Society?.Administration < 35 ? -1 : 2;
                row = row with { Alignment = Math.Clamp(alignment + change, 1, 100) };
            }
            if (prior.Member && (voting || prior.DelegationSupport == null))
                row = row with { DelegationSupport = Mandate(country) };
            if (prior.Applicant && aggression.Contains(id))
            {
                const string reason = "Accession suspended after military aggression";
                if (prior.Stage != Suspended || prior.Decision?.Outcome != reason)
                {
                    row = Change(row, Suspended, new(date, reason, 0, 0, 0, 0, []));
                    Publish(id, reason);
                }
            }
            else if (date.Month == 1)
            {
                if (prior.Member)
                    row = ReviewWithdrawal(row, country, cohesion, date, members, states);
                else if (prior.Applicant)
                    row = ReviewApplication(row, country, opening, members, states, date);
                if (row.Stage != prior.Stage || row.Decision?.Outcome != prior.Decision?.Outcome)
                    Publish(id, row.Decision!.Outcome);
            }
            if (!row.Schengen && row.SingleMarket && id is not ("GBR" or "IRL") &&
                country.Institutions is { HasState: true, Practice.Axes.CivilLiberties: >= 40 } &&
                (country.CivicAccess?.Entry ?? 0) < .6 && support >= 43 &&
                date.Month == 1 && date.Year - (row.Admitted ?? scenario.Start).Year >= (row.Admitted == null ? 1 : 2))
            {
                row = row with { Schengen = true };
                Publish(id, "Internal border checks lifted");
            }
            if (row.Member && !row.Euro && !catalog.EuroOptOut.Contains(id))
            {
                row = ReviewEuro(row, country, scenario, world, date);
                if (row.Euro) Publish(id, "Euro adoption approved");
            }
            rows[id] = row;
        }
        var remaining = rows.Count(p => p.Value.Member);
        var dissolved = remaining < 3 || remaining * 2 < catalog.CouncilVotes.Count || fracture >= 3;
        if (dissolved)
        {
            foreach (var (id, row) in rows)
                if (row.Member) rows[id] = Leave(row, date);
            Publish(members.FirstOrDefault() ?? catalog.CouncilVotes.Keys.First(), "European Union dissolved");
        }
        return new(rows, cohesion, fracture, dissolved ? date : null, settlement,
            voting ? date : opening.ParliamentElected, tradeVote ?? opening.TradeVote);

        void Publish(string id, string outcome) => events.Add(new(
            FormattableString.Invariant($"{date:yyyyMMdd}/europe/{id}/{outcome}"), "european_decision", date, id, null,
            outcome, "European Union", null));
    }

    private static EuropeanParticipation ReviewApplication(EuropeanParticipation row, CountryState country,
        EuropeanUnion union, string[] members, Dictionary<string, CountryState> states, DateOnly date)
    {
        var axes = country.Institutions?.Practice.Axes;
        var administration = country.Society?.Administration ?? 50;
        var corruption = country.Politics?.Power.Corruption ?? 40;
        var stability = country.Politics?.Power.Stability ?? 50;
        var support = row.Support ?? 50;
        var ruleOfLaw = country.Institutions?.HasState == true && axes is { Competition: >= 42, CivilLiberties: >= 42, ExecutiveChecks: >= 30 };
        var economy = axes?.Economic.Index ?? 0;
        var stress = country.EconomyReport?.Funding?.Stress ?? 0;
        var readiness = .3 * administration + .2 * (100 - corruption) + .25 * economy + .25 * stability - 20 * stress;
        if (!ruleOfLaw || corruption > 75 || administration < 25 || stress >= .85 || support < 35)
            return Step(Suspended, !ruleOfLaw ? "Rule of law concerns" : support < 35 ? "Insufficient domestic support" :
                stress >= .85 ? "Financial instability" : "Administrative capacity or corruption");
        if (row.Stage is Candidate or Invited or Suspended)
        {
            // The heads of government set the negotiating mandate. A prior invitation already has their assent.
            if (row.Stage != Invited && (readiness < 42 || union.Cohesion < 45 || members.Any(Opposes)))
                return Step(row.Stage, "No agreement to open negotiations");
            return Step(Negotiating, "Accession negotiations opened");
        }
        // The alignment index is a simulation proxy, not a count of historical chapters.
        var alignment = Math.Min(100, row.Alignment + (int)Math.Clamp(Math.Round((readiness - 20) * .46), 1, 25));
        row = row with { Alignment = alignment };
        if (alignment < 100) return Step(Negotiating, "Legislative alignment in progress");
        if (readiness < 46 || economy < 40 || administration < 38)
            return Step(Negotiating, "Commission requests further reforms");

        // A signed treaty goes to national ratification. Reopen it only if the set of parties changes.
        if (row.Stage != Ratification || row.TreatyPartners is not { } signed || !signed.ToHashSet().SetEquals(members))
        {
            var seats = members.Sum(id => union.Countries[id].ParliamentSeats);
            var yes = members.Sum(id =>
            {
                var delegation = union.Countries[id];
                var backing = (delegation.DelegationSupport ?? Mandate(states[id])) + .25 * (readiness - 45);
                return (int)Math.Round(delegation.ParliamentSeats * Math.Clamp(backing, 0, 100) / 100);
            });
            if (yes * 2 <= seats)
                return Change(row, Negotiating, new(date, "European Parliament withheld consent", 0, 0, yes, seats, []));
            var vetoes = members.Where(Opposes).ToImmutableArray();
            if (!vetoes.IsEmpty)
                return Change(row, Negotiating, new(date, "Council unanimity missing",
                    members.Length - vetoes.Length, members.Length, yes, seats, vetoes));
            return Change(row, Ratification, new(date, "Accession treaty signed",
                members.Length, members.Length, yes, seats, [])) with
            { TreatyPartners = [.. members] };
        }
        // Ratification needs a domestic mandate in every signatory, including the applicant.
        var objections = members.Where(id => Opposes(id) || (union.Countries[id].Support ?? 50) < 38 ||
            states[id].Politics?.Power.Stability < 25).ToImmutableArray();
        if (support < 50 || Mandate(country) < 40) objections = objections.Add(country.Id);
        var total = members.Length + 1;
        var decision = new EuropeanDecision(date, objections.IsEmpty ? "Accession treaty ratified" : "Ratification pending",
            0, 0, 0, 0, objections, total - objections.Length, total);
        if (!objections.IsEmpty) return Change(row, Ratification, decision);
        var population = country.Development?.Observation.Population ?? 0;
        return Change(row, Member, decision) with
        {
            Admitted = date,
            TreatyPartners = null,
            CouncilVotes = population switch { > 50_000_000 => 10, > 25_000_000 => 8, > 9_000_000 => 5, > 6_000_000 => 4, > 1_000_000 => 3, _ => 2 },
            ParliamentSeats = (int)Math.Clamp(Math.Round(6 + 7 * Math.Sqrt(Math.Max(0, population) / 1e6)), 6, 99),
            DelegationSupport = Mandate(country)
        };

        bool Opposes(string id)
        {
            var government = states[id];
            var memory = government.Society?.Relations.FirstOrDefault(r => r.Partner == country.Id);
            return government.Institutions?.HasState == false || memory is { Trust: < 25 } ||
                Mandate(government) < 28 || (union.Countries[id].Support ?? 50) < 32;
        }

        EuropeanParticipation Step(EuropeanStage stage, string outcome) =>
            Change(row, stage, new(date, outcome, 0, 0, 0, 0, []));
    }

    private static EuropeanParticipation Change(EuropeanParticipation row, EuropeanStage stage, EuropeanDecision decision) =>
        row with { Stage = stage, Since = stage == row.Stage ? row.Since : decision.On, Decision = decision };

    private static EuropeanParticipation ReviewWithdrawal(EuropeanParticipation row, CountryState country,
        double cohesion, DateOnly date, string[] members, Dictionary<string, CountryState> states)
    {
        var support = row.Support ?? 50;
        if (row.Stage == Withdrawing)
        {
            // A limited industrial agreement requires support on both sides and no unresolved breach.
            var others = members.Where(id => id != country.Id).ToArray();
            var objections = others.Where(id => Rejects(states[id], country.Id)).ToImmutableArray();
            var willing = cohesion >= 45 && Mandate(country) >= 30 && !others.Any(id => Rejects(country, id));
            var agreed = willing && objections.IsEmpty;
            var decision = new EuropeanDecision(date, agreed ? "Withdrawal with a trade agreement" :
                "Withdrawal without a trade agreement", willing ? others.Length - objections.Length : 0,
                willing ? others.Length : 0, 0, 0, willing ? objections : []);
            return Leave(row, date) with { ExitAgreement = agreed, Decision = decision };

            static bool Rejects(CountryState party, string partner) =>
                party.Institutions?.HasState == false ||
                party.Society?.Relations.FirstOrDefault(r => r.Partner == partner) is { Trust: < 30 } or { Breaches: > 0 };
        }
        if (row.Stage == ExitVote)
        {
            var referendum = country.Institutions?.Practice.Axes.DirectParticipation >= 50;
            var approved = referendum ? support < 50 : Mandate(country) < 45 && support < 45;
            return Change(row, approved ? Withdrawing : Member, new(date,
                !approved ? "Withdrawal rejected" : referendum ? "Withdrawal approved by referendum" : "Parliament approved withdrawal",
                0, 0, 0, 0, [])) with
            { DissentYears = 0 };
        }
        var years = support < 40 || (cohesion < 45 && support < 48) ? row.DissentYears + 1 : 0;
        return years < 2 ? row with { DissentYears = years } :
            Change(row, ExitVote, new(date, "Withdrawal vote called", 0, 0, 0, 0, []));
    }

    private static EuropeanParticipation Leave(EuropeanParticipation row, DateOnly date) =>
        Change(row, Former, new(date, "Withdrawal completed", 0, 0, 0, 0, [])) with
        { CouncilVotes = 0, ParliamentSeats = 0, DelegationSupport = null, ConvergenceMonths = 0 };

    private static EuropeanParticipation ReviewEuro(EuropeanParticipation row, CountryState country,
        Scenario scenario, WorldState world, DateOnly date)
    {
        var currency = ScenarioIndex.For(scenario).Countries[country.Id].CurrencyId;
        var ratio = world.Currencies.First(c => c.Id == currency).UnitsPerDollar /
            world.Currencies.First(c => c.Id == "EUR").UnitsPerDollar;
        var report = country.EconomyReport;
        var fiscal = report?.Treasury;
        // Participation in ERM II is voluntary. A quiet exchange rate alone
        // does not start the two-year clock. Greece is already in ERM at opening.
        // Small markets have more to gain from a common settlement currency.
        // Lower transaction costs can tip a close decision, not a strong rejection.
        var size = country.Development?.Observation.Population ?? 10_000_000;
        var incentive = Math.Clamp(1 - size / 10_000_000d, 0, 1);
        var mandate = Mandate(country);
        var willing = row.ConvergenceMonths > 0 ||
            (row.Admitted == null || date >= row.Admitted.Value.AddYears(2)) &&
            row.Alignment >= 75 && row.Support >= 53 - 10 * incentive && mandate >= 55 - 14 * incentive;
        var stable = willing && country.Institutions?.HasState == true && row.Stage == Member &&
            report?.Funding?.Stress is not >= .6 && report?.Crisis?.CurrencyStress is not >= .25 &&
            (row.Support ?? 50) >= 42 && Math.Abs(ratio / (row.Parity ?? ratio) - 1) <= .15;
        if (!stable) return row with { ConvergenceMonths = 0, Parity = null };
        var months = row.ConvergenceMonths + 1;
        // Use the last twelve completed months. The current settlement has
        // not closed at this point, and one tax date cannot stand for a year.
        var eligible = date.Month == 1 && months >= 24 && report?.Inflation is >= -.01 and <= .035 &&
            fiscal?.DebtRatio <= .60 && FiscalPolicy.SettledDeficit(country.PublicAccounts, 0, fullYear: true) <= .03;
        var consent = world.Europe is { Dissolved: null, Cohesion: >= 45 } && row.Support >= 50 - 7 * incentive && mandate >= 50 - 10 * incentive;
        if (!eligible || !consent)
            return row with { ConvergenceMonths = Math.Min(24, months), Parity = row.Parity ?? ratio };
        var fixedRate = ratio;
        return row with { Euro = true, EuroSince = date, EuroRatio = fixedRate, Parity = null, ConvergenceMonths = 0 };
    }
}
