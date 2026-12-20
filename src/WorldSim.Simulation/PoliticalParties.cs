using System.Collections.Immutable;
using System.Numerics;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private string? Incumbent => IncumbentId(state);
    internal static string? IncumbentId(CountryState government) =>
        government.Institutions?.Government?.GoverningParty is { } elected ? elected :
        government.Id == "VEN" && government.ExecutiveCycle?.Officeholder.Name == "Hugo Chávez" ? "VE8" :
        government.Assembly?.Cabinet is { Count: > 0 } cabinet ? cabinet[0] :
            government.ExecutiveCycle?.Officeholder.PartyId ?? government.LegislativeWinner?.PartyId;

    private PoliticalParty CreateParty(string id, AssemblyParty party, double share)
    {
        double Vary(string key, double center, double width = 24) =>
            Score(center + (RandomEventCalendar.Sample(seed, new(2000, 1, 1), key, country.Id + id) - .5) * width);
        var known = PartyPlatform.ForParty(party, date);
        var estimated = party.Platform is null && party.Family is null;
        var market = estimated ? Vary("market", axes.Economic.Index, 46) : known.EconomicFreedom;
        var social = estimated ? Vary("social", axes.SocialProgress, 50) : known.SocialProgress;
        var program = new Manifesto(market, Vary("tax", 99 - market), Vary("welfare", 103 - market),
            social, Vary("movement", social), Vary("open", (social + market) / 2),
            Vary("integration", (social + axes.InternationalOpenness) / 2),
            Vary("environment", party.Family == 10 ? 90 : social), Vary("local", axes.Decentralization, 54),
            Vary("rights", .55 * social + .45 * axes.CivilLiberties), Vary("faith", (social + axes.Secularity) / 2),
            Vary("defence", 100 - social));
        if (country.PoliticalBaseline?.Parties.GetValueOrDefault(id) is { } estimate)
        {
            program = program with
            {
                Market = estimate.Market ?? market,
                Progress = estimate.Progress ?? social,
                Welfare = estimate.Welfare ?? program.Welfare,
                Openness = estimate.Openness ?? program.Openness,
                Devolution = estimate.Devolution ?? program.Devolution,
                Liberties = estimate.Liberties ?? program.Liberties,
                Secularism = estimate.Secularism ?? program.Secularism
            };
            if (state.Assembly?.Election == country.Assembly?.Opening.Date) share = estimate.Votes ?? share;
        }
        var holder = Incumbent == id ? state.ParliamentaryOffices?.HeadOfGovernment.Name ??
            state.NationalOffice?.Name ?? state.ExecutiveCycle?.Officeholder.Name : null;
        return new(id, party.Name, party.Family, program, Person(id, holder), share, share, share, 0,
            Vary("credibility", 54), Vary("unity", 70), Vary("wing", 45, 50), Vary("loyalty", 61), share, true);
    }

    private List<PoliticalParty> Organize(PowerBalance power, double memory, string issue)
    {
        List<PoliticalParty> list = [.. prior?.Parties ?? []];
        var chamber = state.Assembly;
        if (chamber != null && country.Assembly is { } catalog)
        {
            var total = Math.Max(1, PoliticalBallots.Occupied(chamber));
            foreach (var (id, seats) in chamber.Seats.OrderBy(x => x.Key, StringComparer.Ordinal))
                if (list.All(p => p.Id != id) && catalog.Parties.TryGetValue(id, out var p) && !p.Unaffiliated)
                    list.Add(CreateParty(id, p, seats * 100d / total));
            if (country.Id == "ZAF" && date >= new DateOnly(2000, 6, 24) && catalog.Parties.TryGetValue("ZA20", out var alliance))
            {
                // Seats still belong to the outgoing caucuses until the election.
                // Transfer party resources once and retain the constituency history.
                var predecessor = list.Find(p => p.Id == "ZA5");
                if (predecessor != null && list.All(p => p.Id != "ZA20"))
                {
                    var successor = CreateParty("ZA20", alliance, predecessor.Base);
                    list.Add(successor with
                    {
                        Support = predecessor.Support,
                        Loyalty = predecessor.Loyalty,
                        Organization = predecessor.Organization
                    });
                    mergers["ZA5"] = "ZA20";
                    Record("Merger", $"{predecessor.Name} joined {successor.Name}.");
                }
                list.RemoveAll(p => p.Id == "ZA5");
                if (date.Year == 2003 && date.Month == 4 && catalog.Parties.TryGetValue("ZA11", out var entrants)
                    && list.All(p => p.Id != "ZA11"))
                    list.Add(CreateParty("ZA11", entrants, 1.4));
            }
            if (country.Id == "BRA" && chamber.Election.Year < 2002)
            {
                string[] entrants = ["BR14", "BR15", "BR24", "BR31"];
                foreach (var id in entrants)
                    if (list.All(p => p.Id != id) && catalog.Parties.TryGetValue(id, out var party))
                        list.Add(CreateParty(id, party, 1));
                var scale = 100 / Math.Max(1, list.Sum(p => p.Base));
                if (prior == null)
                    for (int j = 0; j < list.Count; j++)
                        list[j] = list[j] with { Base = list[j].Base * scale, Support = list[j].Support * scale };
            }
            // The 1998 coalition holds its seats until the new Assembly is elected.
            // Its constituents stand separately. These are starting weights, not results.
            if (country.Id == "VEN" && chamber.Election.Year < 2000 && catalog.Parties.ContainsKey("VE8"))
            {
                (string Id, double Share)[] slate = [("VE8", 39), ("VE1", 17), ("VE2", 8), ("VE3", 4),
                    ("VE4", 3), ("VE5", 8), ("VE7", 8), ("VE9", 4), ("VE14", 4), ("VE15", 2),
                    ("VE37", 1), ("VE38", 1), ("VE39", 1)];
                list.RemoveAll(p => chamber.Seats.ContainsKey(p.Id) && (prior == null || !slate.Any(s => s.Id == p.Id)));
                foreach (var (id, support) in slate)
                    if (list.All(p => p.Id != id) && catalog.Parties.TryGetValue(id, out var party))
                    {
                        var member = CreateParty(id, party, support);
                        list.Add(id == Incumbent ? member with { Leader = power.Leader } : member);
                    }
            }
            // Founded in 1998, after the opening election. Its estimated
            // support competes for votes without changing the 1996 mandates.
            if (country.Id == "THA" && prior == null && chamber.Election.Year < 2001 &&
                catalog.Parties.TryGetValue("thai-rak-thai", out var entrant) && list.All(p => p.Id != "thai-rak-thai"))
            {
                for (int j = 0; j < list.Count; j++)
                {
                    var share = list[j].Base * .69;
                    list[j] = list[j] with { Base = share, Support = share, Poll = share, Official = share };
                }
                list.Add(CreateParty("thai-rak-thai", entrant, 31));
            }
            if (country.Id == "MCO" && date.Year >= 2003 && catalog.Parties.TryGetValue("union-for-monaco", out var union)
                && list.All(p => p.Id != "union-for-monaco"))
            {
                list.RemoveAll(p => p.Id == "civic-forum");
                list.Add(CreateParty("union-for-monaco", union, 25));
            }
        }
        if (country.Id == "BTN" && power.CharterMonths >= 66 && list.All(p => p.Id != "dpt" && p.Id != "pdp"))
        {
            list.RemoveAll(p => p.Id is "civic-forum" or "civic-bloc");
            list.Add(CreateParty("dpt", new("Druk Phuensum Tshogpa"), 50));
            list.Add(CreateParty("pdp", new("People’s Democratic Party"), 50));
        }
        if (list.Count == 0)
            list.Add(CreateParty("civic-bloc", new(power.Pillar), 75));
        var opposition = power.Competition >= 46 ? "Civic forum" : power.Regime switch
        {
            "Dynastic personalism" => "Private dissent",
            "Single-party state" => "Unaffiliated reformers",
            "Absolute monarchy" => "Constitutional reformers",
            "Military government" => "Civilian opposition",
            _ => "Non-government opinion"
        };
        if (list.Count == 1) list.Add(CreateParty("civic-forum", new(opposition, 40), 12));
        for (var i = 0; i < list.Count; i++)
            if (list[i].Id == "civic-forum" && !list[i].Admitted) list[i] = list[i] with { Name = opposition };
        if (list.Count > 2 && list.Any(p => p.Id == "civic-bloc"))
            list.RemoveAll(p => p.Id is "civic-forum" or "civic-bloc");
        // A plurality seat lead overstates the underlying popular vote. Apply
        // a tempered inverse seat bonus only without any pre-start vote records.
        if (prior == null && system.Method == "Plurality" && list.Count > 2 &&
            country.PoliticalBaseline?.Parties.Values.Any(p => p.Votes.HasValue) != true)
        {
            var shares = list.Select(p => Math.Pow(p.Base, .84)).ToArray();
            Normalize(shares);
            for (var i = 0; i < list.Count; i++)
                list[i] = list[i] with { Base = shares[i], Support = shares[i], Poll = shares[i] };
        }
        var lead = list.FirstOrDefault(p => p.Id == Incumbent) ?? list.MaxBy(p => p.Base)!;
        var days = Math.Min(state.NextElection.DayNumber, state.ExecutiveCycle?.NextElection.DayNumber ?? int.MaxValue) - date.DayNumber;
        var campaign = days is >= 0 and <= 120;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            var government = p == lead || chamber?.Cabinet?.Contains(p.Id) == true ||
                prior?.PresidentialPact?.Partners.Contains(p.Id) == true;
            var wing = Adjust(p.ReformWing, power.ReformPressure + (government ? 50 - memory : 0), .06);
            var unity = Adjust(p.Cohesion, 92 - .55 * Math.Abs(wing - p.Program.Progress) -
                (government ? Math.Max(0, 52 - memory) : 0) - .24 * p.Leader.Ambition, .09);
            var credibility = Adjust(p.Credibility, government ? .7 * memory + .3 * (100 - power.Corruption)
                : 30 + .35 * unity + .12 * p.Leader.Experience, .075);
            var loyalty = p.Loyalty;
            if (country.Id == "ZAF" && p.Id == "ZA1")
            {
                var legacy = 25 * Math.Exp(-Math.Max(0, date.Year - 2000) / 22d);
                var scandal = Math.Max(0, power.Corruption - 42);
                unity = Score(unity - .045 * scandal);
                loyalty = Adjust(loyalty, Score(50 + legacy + .22 * (memory - 50) - .7 * scandal), .045);
            }
            var leader = Age(p.Leader);
            var program = p.Program;
            if (date.Month == 1)
            {
                program = program with
                {
                    Progress = Adjust(program.Progress, wing, .055),
                    Welfare = Adjust(program.Welfare, issue is "Inequality" or "Housing" ? 75 : 100 - program.Market, .07),
                    Market = Adjust(program.Market, power.Lobby == "Business groups" ? 72 : 100 - program.Taxes, .04)
                };
            }
            var admitted = p == lead || power.Competition > 45 || power.Competition > 18 &&
                (chamber?.Seats.ContainsKey(p.Id) == true || p.Program.Liberties < axes.CivilLiberties + 24);
            if (p.Id is "civic-forum" or "civic-bloc" && chamber?.Seats.ContainsKey(p.Id) != true)
                admitted = p.Id == "civic-forum" && power.Competition >= 55 && chamber != null &&
                    chamber.Seats.Keys.Any(id => country.Assembly?.Parties.GetValueOrDefault(id)?.Unaffiliated == false);
            if (!government && p != lead && economy.Petroleum is { Polarization: > .7, StrikeMonths: > 0 }
                && p.Program.Market > 55 && list.Count(x => x.Admitted && x.Id != p.Id) >= 2)
                admitted = false;
            if (state.Institutions?.Government is { } order)
            {
                if (order.NewConstitution && !order.Suspended && order.Level != RegimeState.Closed)
                    admitted = order.Democracy || p == lead || p.Program.Liberties < axes.CivilLiberties + 24;
                if (order.SuppressedParty == p.Id) admitted = false;
            }
            list[i] = p with
            {
                Program = program,
                Leader = leader,
                Admitted = admitted,
                Loyalty = loyalty,
                Cohesion = unity,
                ReformWing = wing,
                Credibility = credibility,
                Campaign = campaign && admitted ?
                    Score(.35 * leader.Appeal + .3 * unity + 26 * Draw("campaign" + p.Id) + (government ? power.MediaControl * .22 : 0)) : 0,
                Base = Adjust(p.Base, p.Support, .006)
            };
        }
        if (date.Month == 1 && chamber != null && power.Competition >= 32 && list.Any(p => p.Admitted))
            Movements(list, chamber, power, issue, memory);
        for (int i = 0; i < list.Count; i++)
            list[i] = OrganizeMembers(list[i], power, list[i].Id == lead.Id || chamber?.Cabinet?.Contains(list[i].Id) == true, memory);
        if (country.Id is "ITA" or "IND") ElectoralAlliances.Endorse(list, Previous, date);
        else if (campaign && system.Threshold > 0) JointLists(list);
        return list;
    }

    private ImmutableArray<PoliticalParty> Polls(List<PoliticalParty> parties, ImmutableArray<Constituency> regions, PowerBalance power)
    {
        var votes = new double[parties.Count];
        foreach (var region in regions)
            for (int i = 0; i < votes.Length; i++)
                votes[i] += region.Support[i] * Math.Max(1, region.Eligible) * region.Turnout;
        if (state.Institutions?.Government?.SponsoredParty is { } beneficiary)
        {
            var target = parties.FindIndex(p => p.Id == beneficiary);
            if (target >= 0) votes[target] *= 1.035;
        }
        Normalize(votes);
        return BallotWeights(state, parties, votes, power, system, id => Draw("poll" + id));
    }

    // Both kinds of election can fall between a change in support and the next
    // survey. Recompute the weights without drawing a second poll or rewriting ballots.
    internal static ImmutableArray<PoliticalParty> BallotWeights(CountryState government,
        List<PoliticalParty> parties, double[] votes, PowerBalance power, PoliticalSystem rules,
        Func<string, double>? draw = null)
    {
        var incumbent = IncumbentId(government);
        var lead = parties.FindIndex(p => p.Id == incumbent);
        if (lead < 0 || !parties[lead].Admitted)
            lead = Enumerable.Range(0, parties.Count).MaxBy(i => parties[i].Admitted ? votes[i] : -1);
        var official = new double[votes.Length];
        var polls = new double[votes.Length];
        var bias = Math.Min(1, power.MediaControl * (100 - power.Competition) / 10000 +
            (government.Institutions?.Government?.ElectoralBias ?? 0) / 100);
        for (int i = 0; i < votes.Length; i++)
        {
            polls[i] = draw == null ? parties[i].Poll :
                Math.Max(.001, votes[i] * (1 + (i == lead ? bias : -bias * .38)) +
                    (draw(parties[i].Id) - .5) * Math.Sqrt(votes[i]) * .72);
            official[i] = parties[i].Admitted ? votes[i] * (i == lead ? 1 + bias * 2 : 1 - bias * .5) : 0;
        }
        Normalize(polls);
        if (official.Sum() > 0) Normalize(official);
        return [.. parties.Select((p, i) => p with
        {
            Support = votes[i], Poll = polls[i], Official = official[i],
            PreferenceVotes = rules.Preferential ? votes[i] * p.Leader.Appeal / 100 : 0
        })];
    }

    internal static void Normalize(double[] shares, bool useSimd = false)
    {
        // Keep the original reduction order and multiply before dividing.
        var total = shares.Sum();
        var i = 0;
        if (useSimd && Vector.IsHardwareAccelerated && total > 0)
        {
            var divisor = new Vector<double>(total);
            for (; i <= shares.Length - Vector<double>.Count; i += Vector<double>.Count)
                (new Vector<double>(shares, i) * 100d / divisor).CopyTo(shares, i);
        }
        for (; i < shares.Length; i++) shares[i] = total > 0 ? shares[i] * 100 / total : 100d / shares.Length;
    }
}
