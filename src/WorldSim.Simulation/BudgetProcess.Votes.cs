using System.Collections.Immutable;
using WorldSim.Core;
using static WorldSim.Core.BudgetChapter;

namespace WorldSim.Simulation;

internal static partial class BudgetProcess
{
    private static string Sponsor(CountryState c) =>
        c.Politics?.PresidentialPact?.President ?? (c.Assembly?.Cabinet is { Count: > 0 } cabinet ? cabinet[0] : null) ??
        c.Politics?.Direction?.Party ?? c.ExecutiveCycle?.Officeholder.PartyId ?? "Independent";

    private static BudgetTalks Negotiations(CountryState c, PublicAccounts book, DateOnly date, int months)
    {
        var lead = Sponsor(c);
        var previous = book.Talks?.Term == c.GovernmentTerm && book.Talks.Lead == lead ? book.Talks : null;
        var support = c.Assembly?.Confidence?.Active(date) == true ? c.Assembly.Confidence.Parties : [];
        var partners = (c.Assembly?.Cabinet ?? []).Concat(support)
            .Concat(c.Politics?.PresidentialPact?.Partners ?? [])
            .Where(id => id != lead && c.Assembly?.Seats.GetValueOrDefault(id) > 0)
            .Distinct(StringComparer.Ordinal).OrderByDescending(id => c.Assembly!.Seats[id])
            .ThenBy(id => id, StringComparer.Ordinal).Take(8).ToImmutableArray();
        var issue = c.Budget?.PaymentArrears > 0 ? "Unpaid invoices" :
            c.EconomyReport?.Treasury.DebtRatio > .85 ? "Debt service" :
            c.EconomyReport?.Inflation > .05 ? "Pension indexation" :
            c.Politics?.PartiesDetail?.Pact.Disputes > 1 ? "Coalition commitments" : "Spending priorities";
        var phase = months switch { 3 => "Consultation", 2 => "Committee", 1 => "Floor", _ => "Reconsideration" };
        return new(previous?.Opened ?? date, phase, c.GovernmentTerm, lead, partners, issue, (previous?.Rounds ?? 0) + 1);
    }

    private static BudgetChapter Priority(Manifesto? platform, string? agenda)
    {
        if (agenda == "Innovation") return Research;
        if (agenda == "Debt stabilization") return Administration;
        if (platform is not { } m) return Education;
        if (m.Defence > Math.Max(56, m.Welfare) && m.Defence > m.Market) return Defence;
        if (m.Welfare >= 60) return Healthcare;
        if (m.Market > 58) return BudgetChapter.Economy;
        return m.Progress > 55 ? Research : Education;
    }

    private static ImmutableArray<BudgetAmendment> Amend(CountryState c, BudgetTalks talks,
        Ministry[] rows, double limit, bool crisis)
    {
        if (c.Politics is not { } politics || c.Assembly is not { } chamber || talks.Partners.Length == 0) return [];
        var list = ImmutableArray.CreateBuilder<BudgetAmendment>();
        var total = Math.Max(1, PoliticalBallots.Occupied(chamber));
        var lead = politics.Parties.FirstOrDefault(p => p.Id == talks.Lead);
        foreach (var id in talks.Partners)
        {
            var junior = politics.Parties.FirstOrDefault(p => p.Id == id);
            if (junior == null || !junior.Admitted) continue;
            var target = Priority(junior.Program, null);
            var donor = target == BudgetChapter.Economy ? Administration : BudgetChapter.Economy;
            if (crisis && target == Defence) donor = Construction;
            var trust = politics.PartiesDetail?.Trust(id, talks.Lead) ?? 50;
            var seats = (double)chamber.Seats.GetValueOrDefault(id) / total;
            var difference = lead == null ? 0 : junior.Program.Distance(lead.Program);
            var amount = Math.Min(.12 * rows[(int)donor].Total, limit * (.0015 + .012 * seats));
            // A small team cannot staff a new laboratory at the rate
            // of a mature ministry. Limit the amendment to this year's
            // hiring and equipment capacity, with room for new programmes.
            amount = Math.Min(amount, .08 * rows[(int)target].Total + .00015 * limit);
            var accepted = trust + 80 * seats + Math.Min(12, 3 * talks.Rounds) > 46 + .25 * difference;
            if (amount <= 0) continue;
            if (accepted) Transfer(rows, donor, target, amount);
            list.Add(new(id, donor, target, amount, accepted));
        }
        return list.DrainToImmutable();
    }

    internal static void Transfer(Ministry[] rows, BudgetChapter from, BudgetChapter to, double value)
    {
        var origin = rows[(int)from];
        if (origin.Total <= 0 || from == to) return;
        var amount = Math.Min(value, origin.Total);
        rows[(int)from] = origin.Scale(1 - amount / origin.Total);
        var next = rows[(int)to];
        rows[(int)to] = next.Total > 0 ? next.Scale(1 + amount / next.Total) :
            to == Construction ? new(0, 0, amount, 0) : new(0, amount, 0, 0);
    }

    // Consume an existing parliamentary division or bicameral roll call once.
    // Cabinets without a dedicated supply procedure use their actual seat map.
    internal static BudgetVote Vote(CountryState c, DateOnly date, BudgetTalks talks,
        ImmutableArray<BudgetAmendment> amendments, bool supplementary)
    {
        var government = c.Institutions?.Government;
        var charter = government?.Charter;
        var chamber = c.Assembly;
        if (chamber == null || government?.Suspended == true ||
            charter?.Executive is ExecutiveModel.Party or ExecutiveModel.Royal or ExecutiveModel.Council &&
            (c.Politics?.Power.Competition ?? 0) < 30)
            return new(date, "Executive", 0, 0, 0, amendments,
                government?.Authority != RegimeState.Collapse && chamber?.Caretaker != true);
        var total = PoliticalBallots.Occupied(chamber);
        var required = total / 2 + 1;
        var congress = c.Politics?.Congress;
        if (!supplementary && congress?.HouseBudgetVotes is { } yes)
            return new(date, "Bicameral", yes, required, total, amendments,
                congress.Appropriations == "Funded", congress.SenateBudgetVotes, congress.Senators.Count);
        if (!supplementary && c.Politics?.PartiesDetail?.Pact.Supply is { } supply && supply.Date == date)
            return new(date, "Supply", supply.Yes, supply.Required, supply.Total, amendments, supply.Passed);
        if (chamber.Caretaker || total == 0 || chamber.ConfidenceLostOn != null && charter?.Confidence == true)
            return new(date, "Caretaker", 0, required, total, amendments, false);

        var system = c.Politics?.PartiesDetail;
        var repeat = Math.Clamp(talks.Rounds - 3, 0, 7);
        var stress = c.EconomyReport?.Funding?.Stress ?? 0;
        var program = c.Politics?.Parties.FirstOrDefault(p => p.Id == talks.Lead)?.Program;
        int Division(IReadOnlyDictionary<string, int> seats)
        {
            int votes = 0;
            foreach (var (party, held) in seats)
            {
                if (held <= 0 || AssemblyState.Vacant(party) || party == government?.SuppressedParty) continue;
                var member = c.Politics?.Parties.FirstOrDefault(p => p.Id == party);
                if (member?.Admitted == false) continue;
                var cohesion = member?.Cohesion ?? 55;
                var coalition = party == talks.Lead || chamber.Cabinet?.Contains(party) == true ||
                    c.Politics?.PresidentialPact?.Partners.Contains(party) == true ||
                    chamber.Confidence?.Backs(party, date) == true;
                var trust = system?.Trust(party, talks.Lead) ?? 50;
                var distance = member != null && program != null ? member.Program.Distance(program) : 25;
                var deal = amendments.FirstOrDefault(a => a.Sponsor == party);
                var loyal = coalition ? .69 + .0036 * cohesion : .04 + .0045 * trust - distance * .003;
                var pressure = (supplementary ? .22 : 0) + .065 * repeat + .002 * (c.GovernmentSupport - 50) - .13 * stress;
                var fraction = Math.Clamp(loyal + pressure + (deal == null ? 0 : deal.Adopted ? .08 : -.13), 0, 1);
                votes += (int)Math.Round(fraction * held, MidpointRounding.AwayFromZero);
            }
            return Math.Min(votes, seats.Values.Sum());
        }
        var support = Division(chamber.Seats);
        var second = c.Politics?.Senate;
        var review = charter?.Confidence != true && second is { Count: > 0 };
        int? upper = review ? Division(second!) : null;
        int? count = review ? second!.Where(p => !AssemblyState.Vacant(p.Key)).Sum(p => p.Value) : null;
        var opposed = government?.Influence?.Relationship == ExecutiveRelationship.Cohabitation &&
            government.Influence.Friction > .5 && !supplementary;
        var assent = LegislativeConsent.Assent(charter?.Procedure.Assent ?? AssentRule.Formal,
            opposed, support, total, upper, count ?? 0, repeat > 0);
        var majority = support >= required && (upper == null || upper > count / 2);
        // A temporary resolution cannot veto the vote that would
        // replace it. Presidential ministries have no separate supply
        // division, so the majority and assent above decide the budget.
        var funded = supplementary || LegislativeConsent.MinistrySupply(c, charter) != null ||
            government?.Legislature?.Appropriations is not ("Shutdown" or "Continuing resolution");
        return new(date, review ? "Bicameral" : "Assembly", support, required, total, amendments,
            majority && funded && assent is "Assented" or "Veto overridden", upper, count, assent);
    }
}
