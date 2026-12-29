using System.Collections.Immutable;
using System.Numerics;
using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private readonly CabinetMandate ministry = new(state, country);
    private string? Incumbent => ministry.Leader;
    internal static string? IncumbentId(CountryState government) =>
        InstitutionalReview.Cabinet(government, government.Institutions?.Government);

    internal static double CivicSupport(PowerBalance power) =>
        Math.Clamp(.66 * power.Approval + .24 * power.Legitimacy + .10 * power.Loyalty, 3, 97);

    // Only a ministry actually in office carries the record of government.
    // The survey's civic bloc tracks approval in a non-party system, without
    // acquiring ministers or being registered as a parliamentary party.
    private bool Accountable(string id)
    {
        return ministry.Includes(id) || id == "civic-bloc" && Incumbent == null &&
            state.Institutions?.Government?.Suspended != true && state.Assembly?.IndependentCaretaker != true;
    }

    internal static PoliticalParty? StrongestOrganization(IReadOnlyList<PoliticalParty> parties,
        AssemblyState? chamber, string? holder, bool current = false)
    {
        // Unregistered public dissent can outpoll the governing bloc. That
        // alone cannot give it the executive before it has contested a vote.
        PoliticalParty? best = null;
        for (var i = 0; i < parties.Count; i++)
        {
            var party = parties[i];
            if (party.Id == "civic-forum" && chamber?.Seats.GetValueOrDefault(party.Id) is not > 0) continue;
            if (party.Id == holder) return party;
            if (best == null || (current && party.Admitted != best.Admitted
                ? party.Admitted : current ? party.Support > best.Support : party.Base > best.Base)) best = party;
        }
        return best;
    }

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
        var landscape = country.PoliticalBaseline?.Landscape;
        var observed = prior == null && chamber?.Ballots is { Count: > 0 } returns &&
            chamber.Election > country.Assembly?.Opening.Date ? OpeningContest.DomesticVotes(returns) : null;
        if (chamber != null && country.Assembly is { } catalog)
        {
            var launch = ElectionField.Campaign(country, state, date);
            if (observed is { Count: > 0 })
            {
                var valid = observed.Values.Sum();
                foreach (var (id, count) in observed.OrderBy(x => x.Key, StringComparer.Ordinal))
                    if (catalog.Parties.TryGetValue(id, out var item) && !item.Unaffiliated)
                        list.Add(CreateParty(id, item, count * 100d / valid));
            }
            else if (launch?.Replace != true)
            {
                var total = Math.Max(1, PoliticalBallots.Occupied(chamber));
                foreach (var (id, seats) in chamber.Seats.OrderBy(x => x.Key, StringComparer.Ordinal))
                    if (list.All(p => p.Id != id) && catalog.Parties.TryGetValue(id, out var p) && !p.Unaffiliated)
                    {
                        // Only the fallback from sitting seats needs the old vote
                        // share. A newer survey or a certified return takes priority.
                        var last = chamber.Election == catalog.Opening.Date ?
                            country.PoliticalBaseline?.Parties.GetValueOrDefault(id)?.Votes : null;
                        list.Add(CreateParty(id, p, last ?? seats * 100d / total));
                    }
            }
            if (launch != null && prior == null)
            {
                // Starting campaign support is distinct from the last return.
                // No seats change and a later merger cannot revive the roster.
                if (!launch.Replace)
                {
                    var existing = list.Sum(p => p.Base);
                    var scale = existing <= 0 ? 0 : (100 - launch.Support.Values.Sum()) / existing;
                    for (int j = 0; j < list.Count; j++)
                    {
                        var share = list[j].Base * scale;
                        list[j] = list[j] with { Base = share, Support = share, Poll = share, Official = share };
                    }
                }
                foreach (var (id, support) in launch.Support)
                    if (catalog.Parties.TryGetValue(id, out var party) && list.All(p => p.Id != id))
                    {
                        var member = CreateParty(id, party, support);
                        list.Add(id == Incumbent ? member with { Leader = power.Leader } : member);
                    }
            }
        }
        if (FoundingParties.CanRegister(state, list))
        {
            // Preserve a district's political preferences. A new national organisation
            // has to build its own leadership, membership and parliamentary mandate.
            list.Clear();
            foreach (var group in state.FoundingBranches)
                list.Add(CreateParty(group.Id, new(group.Name, group.Family), group.Support) with { Program = group.Program });
        }
        if (list.Count == 0)
            list.Add(CreateParty("civic-bloc", new(power.Pillar), CivicSupport(power)));
        var opposition = power.Competition >= 46 ? "Civic forum" : power.Regime switch
        {
            "Dynastic personalism" => "Private dissent",
            "Single-party state" => "Unaffiliated reformers",
            "Absolute monarchy" => "Constitutional reformers",
            "Military government" => "Civilian opposition",
            _ => "Non-government opinion"
        };
        if (list.Count == 1 && list[0].Id != "civic-forum")
        {
            var only = list[0];
            // A monopoly of legislative seats does not measure approval.
            // Retain a recorded competitive vote where one is available.
            var previousVote = country.PoliticalBaseline?.Parties.GetValueOrDefault(only.Id)?.Votes;
            var support = power.Competition >= 50 && previousVote is > 0 and < 100
                ? previousVote.Value : CivicSupport(power);
            list[0] = only with { Base = support, Support = support, Poll = support, Official = support };
            list.Add(CreateParty("civic-forum", new(opposition, 40), 100 - support));
        }
        for (var i = 0; i < list.Count; i++)
            if (list[i].Id == "civic-forum" && !list[i].Admitted) list[i] = list[i] with { Name = opposition };
        if (list.Count > 2 && list.Any(p => p.Id == "civic-bloc") &&
            chamber?.Seats.ContainsKey("civic-bloc") != true && chamber?.Seats.ContainsKey("civic-forum") != true)
            list.RemoveAll(p => p.Id is "civic-forum" or "civic-bloc");
        // Once registration opens, existing opinion groups can contest the first election.
        // Preserve their support, platforms and leadership instead of seeding future winners.
        if (Charter.RoyalInitiative && power.CharterMonths >= 66 && chamber != null &&
            list.All(p => p.Id is "civic-bloc" or "civic-forum"))
        {
            for (int i = 0; i < list.Count; i++)
            {
                var royal = list[i].Id == "civic-bloc";
                list[i] = list[i] with
                {
                    Id = royal ? "charter-continuity" : "charter-reform",
                    Name = royal ? "Constitutional Union" : "Reform Forum",
                    Organization = null
                };
            }
            Record("Party registration", "Opinion groups registered to contest the constitutional election.", true);
        }
        // A plurality seat lead overstates the underlying popular vote. Apply
        // a tempered inverse seat bonus only without any pre-start vote records.
        if (prior == null && observed is not { Count: > 0 } && ElectionField.Campaign(country, state, date)?.Replace != true &&
            system.Method == "Plurality" && list.Count > 2 &&
            country.PoliticalBaseline?.Parties.Values.Any(p => p.Votes.HasValue) != true)
        {
            var shares = list.Select(p => Math.Pow(p.Base, .84)).ToArray();
            Normalize(shares);
            for (var i = 0; i < list.Count; i++)
                list[i] = list[i] with { Base = shares[i], Support = shares[i], Poll = shares[i] };
        }
        var lead = StrongestOrganization(list, chamber, Incumbent);
        var days = Math.Min(state.NextElection.DayNumber, state.ExecutiveCycle?.NextElection.DayNumber ?? int.MaxValue) - date.DayNumber;
        var campaign = days is >= 0 and <= 120;
        for (int i = 0; i < list.Count; i++)
        {
            var p = list[i];
            var government = Accountable(p.Id);
            var wing = Adjust(p.ReformWing, power.ReformPressure + (government ? 50 - memory : 0), .06);
            var unity = Adjust(p.Cohesion, 92 - .55 * Math.Abs(wing - p.Program.Progress) -
                (government ? Math.Max(0, 52 - memory) : 0) - .24 * p.Leader.Ambition, .09);
            var credibility = Adjust(p.Credibility, government ? .7 * memory + .3 * (100 - power.Corruption)
                : 30 + .35 * unity + .12 * p.Leader.Experience, .075);
            var loyalty = p.Loyalty;
            if (landscape?.Bases?.GetValueOrDefault(p.Id) is { Legacy: > 0 } baseProfile)
            {
                var elapsed = Math.Max(0, date.DayNumber - (p.Organization?.Since ?? date).DayNumber) / 365.2425;
                var legacy = baseProfile.Legacy * Math.Exp(-elapsed / 22);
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
            var excluded = !government && p != lead && economy.Petroleum is { Polarization: > .7, StrikeMonths: > 0 }
                && p.Program.Market > 55 && list.Count(x => x.Admitted && x.Id != p.Id) >= 2;
            if (excluded) admitted = false;
            if (state.Institutions?.Government is { } order)
            {
                if (order.NewConstitution && order.PermitsElections())
                    admitted = order.Democracy || p == lead || p.Program.Liberties < axes.CivilLiberties + 24;
                if (!admitted && !excluded && ElectionField.RetainsRegistration(state, order, p.Id, date))
                    admitted = true;
                if (order.Charter?.Executive == ExecutiveModel.Party && !order.Suspended)
                    admitted = p == lead;
                if (admitted && (order.SuppressedParty != null || order.Vetting != null) &&
                    !ElectionField.Permitted(order, order.Charter, p.Id, date, out _))
                    admitted = false;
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
                    Score(.35 * leader.Appeal + .3 * unity + 26 * Draw("campaign" + p.Id) + (government && chamber?.Caretaker != true ? power.MediaControl * .22 : 0)) : 0,
                // A short campaign peak does not turn undecided voters into
                // lifelong supporters. Outside a campaign identification
                // adjusts over a generation in competitive elections.
                Base = Adjust(p.Base, p.Support, power.Competition < 55 ? .006 : p.Campaign > 0 ? 0 : .003)
            };
        }
        if (date.Month == 1 && chamber != null && power.Competition >= 32 && list.Any(p => p.Admitted))
            Movements(list, chamber, power, issue, memory);
        for (int i = 0; i < list.Count; i++)
            list[i] = OrganizeMembers(list[i], power, Accountable(list[i].Id), memory);
        if (landscape?.Blocs is { Length: > 0 } alliances) ElectoralAlliances.Endorse(list, Previous, alliances);
        else
        {
            if (country.Assembly?.Map?.Parallel is { Pact: { } pact } map)
            {
                var applies = power.CharterAdopted == null && system.Method == "Parallel" &&
                    system.Act?.Allocation == null && system.Act?.Districts == map.Districts &&
                    system.Act.ReservedParty == null;
                ElectoralAlliances.EndorsePair(list, Previous, applies ? pact : null);
            }
            if (campaign && system.Threshold > 0) JointLists(list);
        }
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
        var lead = -1;
        if (incumbent != null)
            for (var i = 0; i < parties.Count; i++)
                if (parties[i].Id == incumbent && parties[i].Admitted)
                {
                    lead = i;
                    break;
                }
        var effect = lead < 0 ? default : ElectionIntegrity.For(government, power, incumbent);
        var official = new double[votes.Length];
        var polls = new double[votes.Length];
        for (int i = 0; i < votes.Length; i++)
        {
            polls[i] = draw == null ? parties[i].Poll :
                Math.Max(.001, votes[i] * (1 + (i == lead ? effect.Reporting : -effect.Reporting * .38)) +
                    (draw(parties[i].Id) - .5) * Math.Sqrt(votes[i]) * .72);
            official[i] = parties[i].Admitted ? votes[i] * (i == lead ? 1 + effect.Certification * 2 : 1 - effect.Certification * .5) : 0;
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
