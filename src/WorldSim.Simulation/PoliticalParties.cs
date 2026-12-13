using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private string? Incumbent => IncumbentId(state);
    private static string? IncumbentId(CountryState government) =>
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
            var total = chamber.Seats.Values.Sum();
            foreach (var (id, seats) in chamber.Seats.OrderBy(x => x.Key, StringComparer.Ordinal))
                if (list.All(p => p.Id != id) && catalog.Parties.TryGetValue(id, out var p) && !p.Unaffiliated)
                    list.Add(CreateParty(id, p, seats * 100d / total));
        }
        if (list.Count == 0)
            list.Add(CreateParty("civic-bloc", new(power.Pillar), 75));
        if (list.Count == 1) list.Add(CreateParty("civic-forum", new("Civic forum", 40), 12));
        if (list.Count > 2 && list.Any(p => p.Id == "civic-bloc"))
            list.RemoveAll(p => p.Id is "civic-forum" or "civic-bloc");
        var lead = list.FirstOrDefault(p => p.Id == Incumbent) ?? list.MaxBy(p => p.Base)!;
        var days = Math.Min(state.NextElection.DayNumber, state.ExecutiveCycle?.NextElection.DayNumber ?? int.MaxValue) - date.DayNumber;
        var campaign = days is >= 0 and <= 120;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            var government = p == lead || chamber?.Cabinet?.Contains(p.Id) == true;
            var wing = Adjust(p.ReformWing, power.ReformPressure + (government ? 50 - memory : 0), .06);
            var unity = Adjust(p.Cohesion, 92 - .55 * Math.Abs(wing - p.Program.Progress) -
                (government ? Math.Max(0, 52 - memory) : 0) - .24 * p.Leader.Ambition, .09);
            var credibility = Adjust(p.Credibility, government ? .7 * memory + .3 * (100 - power.Corruption)
                : 30 + .35 * unity + .12 * p.Leader.Experience, .075);
            var leader = Age(p.Leader);
            var program = p.Program;
            if (date.Month == 1)
            {
                if (leader.Health < 25 || leader.Age > 81 || Draw("congress" + p.Id) < (100 - unity) / 500)
                {
                    leader = Person(p.Id, outgoing: leader.Name);
                    Record("Party congress", $"{leader.Name} now leads {p.Name}.");
                }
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
            list[i] = p with
            {
                Program = program,
                Leader = leader,
                Admitted = admitted,
                Cohesion = unity,
                ReformWing = wing,
                Credibility = credibility,
                Campaign = campaign && admitted ?
                    Score(.35 * leader.Appeal + .3 * unity + 26 * Draw("campaign" + p.Id) + (government ? power.MediaControl * .22 : 0)) : 0,
                Base = Adjust(p.Base, p.Support, .012)
            };
        }
        if (date.Month != 1 || chamber is null || power.Competition < 32 || !list.Any(p => p.Admitted)) return list;
        var weak = list.Where(p => p.Support < 2 && !chamber.Seats.ContainsKey(p.Id) &&
            chamber.Cabinet?.Contains(p.Id) != true && chamber.Pending?.Parties.Contains(p.Id) != true &&
            chamber.Confidence?.Parties.Contains(p.Id) != true && prior?.Senate?.ContainsKey(p.Id) != true &&
            chamber.Ballots?.Any(b => b.Votes.ContainsKey(p.Id)) != true && p.Id != Incumbent).MinBy(p => p.Support);
        if (weak is not null && list.Count > 2)
        {
            var partner = list.Where(p => p != weak).MinBy(p => weak.Program.Distance(p.Program))!;
            if (weak.Program.Distance(partner.Program) < 14)
            {
                list[list.IndexOf(partner)] = partner with { Base = partner.Base + weak.Base, Support = partner.Support + weak.Support };
                Record("Merger", $"{weak.Name} joined {partner.Name}.");
            }
            else Record("Dissolution", $"{weak.Name} dissolved.");
            list.Remove(weak);
        }
        var parent = list.Where(p => p.Support > 12 && p.Admitted).MinBy(p => p.Cohesion);
        if (list.Count < 14 && parent != null && Draw("entry") < .045 + Math.Max(0, 60 - parent.Cohesion) * .007)
        {
            var split = parent.Cohesion < 56;
            var share = split ? parent.Support * .23 : 2.5;
            if (split) list[list.IndexOf(parent)] = parent with { Base = parent.Base * .77, Support = parent.Support - share };
            var name = (split ? "Reform caucus" : "Citizens’ alliance") + " " + date.Year;
            list.Add(CreateParty($"movement-{date.Year}", new(name, split ? parent.Family : 10), share));
            Record(split ? "Party split" : "New party", split ? $"{name} left {parent.Name}." : $"{name} registered.");
        }
        return list;
    }

    private ImmutableArray<PoliticalParty> Polls(List<PoliticalParty> parties, ImmutableArray<Constituency> regions, PowerBalance power)
    {
        var votes = new double[parties.Count];
        foreach (var region in regions)
            for (int i = 0; i < votes.Length; i++)
                votes[i] += region.Support[i] * Math.Max(1, region.Eligible) * region.Turnout;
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
        var bias = power.MediaControl * (100 - power.Competition) / 10000;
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

    private static void Normalize(double[] shares)
    {
        var total = shares.Sum();
        for (int i = 0; i < shares.Length; i++) shares[i] = total > 0 ? shares[i] * 100 / total : 100d / shares.Length;
    }
}
