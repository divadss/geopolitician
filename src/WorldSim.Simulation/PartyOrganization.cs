using WorldSim.Core;

namespace WorldSim.Simulation;

internal sealed partial class PoliticalMonth
{
    private PartySystem? Previous => prior?.PartiesDetail;
    private readonly List<FormerParty> retired = [];
    private readonly Dictionary<string, (string Source, double Share)> splits = [];
    private readonly Dictionary<string, string> mergers = [];

    private static string Family(PoliticalParty p)
    {
        if (p.Program.StateScope <= 20 && p.Program.Market >= 70)
            return p.Program.StateScope <= 5 ? "Anarcho-capitalist" : "Libertarian";
        if (p.Family == 80) return "Agrarian";
        if (p.Family == 90) return "Regional";
        var name = p.Name.ToLowerInvariant();
        if (p.Id.StartsWith("civic-", StringComparison.Ordinal)) return "Civic";
        if (name.Contains("agrar") || name.Contains("peasant") || name.Contains("farmer")) return "Agrarian";
        if (name.Contains("regional") || name.Contains("autonom")) return "Regional";
        if (name.Contains("islam") || name.Contains("religious")) return "Religious";
        if (name.Contains("communist") || name.Contains("marxist")) return "Socialist";
        if (name.Contains("nationalist") || name.Contains("patriot")) return "Nationalist";
        if (name.Contains("labour") || name.Contains("social democ")) return "Social democratic";
        return p.Family switch
        {
            10 => "Green",
            20 => "Socialist",
            30 => "Social democratic",
            40 => "Liberal",
            50 => "Christian democratic",
            60 => "Conservative",
            70 => "Nationalist",
            _ => p.Program switch
            {
                { Devolution: > 70 } => "Regional",
                { Secularism: < 30 } => "Religious",
                { Progress: < 40 } => "Conservative",
                { Welfare: > 60 } => "Social democratic",
                { Market: > 65 } => "Liberal",
                _ => "Centrist"
            }
        };
    }

    private PartyOrganization Found(PoliticalParty p, string origin, string? home = null, string? parent = null)
    {
        var f = Family(p);
        var character = origin switch
        {
            "Libertarian" or "Anarcho-capitalist" => "Ideological",
            "Regional" or "Separatist" or "Minority" => "Regional",
            "Protest" or "Anti-corruption" => "Protest",
            "Personalist" => "Personalist",
            _ when f == "Regional" => "Regional",
            _ when p.Leader.Appeal > 73 && p.Leader.Ambition > 62 => "Personalist",
            _ when p.Program.Taxes < 32 && p.Program.Welfare > 58 => "Populist",
            _ when p.Program.Progress is < 34 or > 68 || f is "Socialist" or "Religious" => "Ideological",
            _ => Draw("style" + p.Id) < .16 ? "Populist" : "Pragmatic"
        };
        var landscape = country.PoliticalBaseline?.Landscape;
        var local = home;
        if (local == null && character == "Regional")
        {
            // A documented region takes priority over national discontent.
            // A multi-province electorate has no privileged single home.
            if (landscape?.Bases?.GetValueOrDefault(p.Id) is { } area)
            {
                if (area.Regions.Count == 1 && area.Regions.Values.First() > area.Elsewhere)
                    local = area.Regions.Keys.First();
            }
            else local = country.Regions.MaxBy(r => r.Preferences?.Disagreement ?? 0)?.Id;
        }
        var baseEstimate = country.PoliticalBaseline?.Parties.GetValueOrDefault(p.Id);
        var recorded = baseEstimate?.Votes != null || landscape?.Campaign?.Support.ContainsKey(p.Id) == true;
        var evidence = origin != "Opening" ? "Simulation" : recorded ? "Vote share" : "Seat proxy";
        if (baseEstimate?.Inferred == true) evidence += " · modelled positions";
        var members = (long)Math.Round(society.Observation.Population * p.Base / 100 *
            (.006 + Draw("network" + p.Id) * .023));
        return new(f, character, local, date, origin, "Active", evidence, members, 0,
            33 + 25 * Draw("age" + p.Id), 0, 0, 0, 0, members * 3, 0, p.Credibility, p.Loyalty, 20, 0, [], null, Parent: parent);
    }

    private PoliticalParty OrganizeMembers(PoliticalParty p, PowerBalance power, bool government, double memory)
    {
        var a = p.Organization ?? Found(p, "Opening");
        var civic = p.Id is "civic-forum" or "civic-bloc";
        var status = civic ? "Opinion bloc" : !p.Admitted ?
            power.MediaControl > 75 && p.Program.Openness > 50 ? "Exiled" : "Banned" :
            !government && power.Competition < 46 ? "System opposition" : "Active";
        if (a.Status != status && prior is not null && !civic)
            Record("Registration", $"{p.Name} · {status}");
        var target = society.Observation.Population * p.Support / 100 *
            (.003 + p.Cohesion / 4800) * (status is "Banned" or "Exiled" ? .2 : 1);
        var members = civic ? 0 : (long)Math.Clamp(Math.Round(a.Members * .975 + target * .025), 0, society.Observation.Population);
        var activists = (long)Math.Round(members * Math.Clamp(.02 + p.Cohesion / 900 + a.ActivistAdjustment, 0, 1));
        var dues = members * (.35 + p.Loyalty / 180);
        var grant = !civic && p.Admitted && state.Assembly?.Seats.ContainsKey(p.Id) == true ?
            society.Observation.Population * p.Support * .00005 * power.Competition / 100 : 0;
        var gifts = members * (.15 + p.Program.Market / 230 + (government ? power.Patronage / 140 : 0));
        var receipts = dues + grant + gifts;
        var pay = Math.Min(a.Debt, receipts * .18);
        var budget = a.Cash + receipts - pay;
        var cost = members * (1.11 + .019 * p.Campaign) + activists;
        var spending = Math.Min(cost, budget + Math.Max(0, 3 * receipts - a.Debt));
        var debt = Math.Max(0, a.Debt - pay + Math.Max(0, spending - budget));
        var wallet = Math.Max(0, budget - spending);
        var repayment = Math.Min(debt, wallet);
        var age = a.MemberAge + 1d / 12 - (a.MemberAge - 28) * Math.Clamp(.004 + (members - a.Members) / Math.Max(1d, members), 0, 1);
        var pledgeScore = Previous?.Commitments.Where(t => t.Sponsor == p.Id && t.Agreed && t.Term == prior!.Term)
            .Select(t => t.Status == "Delivered" ? 9 : t.Reason is "Coalition veto" or "External shock" ? 0 :
                t.Status == "Blocked" ? -5 : t.Status == "Missed" ? -9 : 0).DefaultIfEmpty().Average() ?? 0;
        var reputation = Adjust(a.Reputation, (government ? memory : p.Credibility) + pledgeScore -
            (debt > receipts * 2 ? 6 : 0), government ? .017 : .006);
        var core = Adjust(a.Core, 16 + .34 * reputation + .27 * p.Cohesion + (a.Character == "Ideological" ? 9 : 0), .024);
        var opposition = Adjust(a.Opposition, 12 + .45 * (100 - reputation) +
            .22 * Math.Abs(p.Program.Progress - axes.SocialProgress) + (a.Character == "Populist" ? 10 : 0), .04);
        var wings = BuildWings(p, power, a);
        var scandal = !civic && government && gifts > 0 && power.Competition >= 35 &&
            state.Assembly is { } house && house.Seats.GetValueOrDefault(p.Id) > 0 &&
            house.Seats[p.Id] * 5 >= PoliticalBallots.Occupied(house) &&
            Draw("faction finance" + p.Id) < .001 + .006 * power.Patronage / 100 * power.Corruption / 100;
        if (scandal)
        {
            var faction = Array.IndexOf(wings, wings.MaxBy(t => t.Share));
            wings[faction] = wings[faction] with { Loyalty = Score(wings[faction].Loyalty - 20), Rank = 0 };
            reputation = Score(reputation - 12);
            Record("Party scandal", p.Name + " · " + wings[faction].Name, true);
        }
        var leader = p.Leader;
        var congress = a.Congress;
        var chair = !civic && p.Admitted && government && state.Assembly?.Cabinet is { Count: > 0 } holders && holders[0] == p.Id &&
            CabinetSurvival.ParliamentChooses(state, state.Institutions?.Government?.Charter ?? country.Charter);
        var last = congress?.Held ?? a.Since;
        var months = (date.Year - last.Year) * 12 + date.Month - last.Month;
        var challenge = chair && Draw("caucus confidence" + p.Id) < CabinetSurvival.Challenge(p, state.GovernmentSupport,
            opposition, reputation, scandal ? 1 : 0, Previous?.Pact.Disputes ?? 0, months, Representation?.LeadershipVote == true);
        if (!civic && (challenge || date.Month == 1 && (leader.Health < 25 || leader.Age > 81 ||
            (date.Year - last.Year >= (power.Competition < 40 ? 5 : 4)) ||
            Draw("congress" + p.Id) < (100 - p.Cohesion) / 550)))
        {
            var winner = wings.MaxBy(w => w.Share)!;
            var challenger = winner.Candidate;
            var votes = Score(44 + .34 * p.Cohesion + .28 * (reputation - 50) - .36 * (winner.Share - 30)
                + 36 * (Draw("delegates" + p.Id) - .5));
            if (chair)
            {
                var loss = Math.Clamp((p.Base - p.Poll) / Math.Max(5, p.Base), 0, 1);
                var pressure = Math.Max(0, 50 - state.GovernmentSupport) * .32 + .15 * opposition +
                    Math.Min(8, months / 8d) + loss * 10 + (challenge ? 8 : 0) + (scandal ? 9 : 0);
                votes = Score(votes - pressure);
            }
            if (leader.Health < 25 || leader.Age > 81) votes = 0;
            if (votes < 50)
            {
                leader = Person(p.Id, challenger);
                wings = [.. wings.Select(w => w == winner ? w with
                {
                    Candidate = Person(p.Id + w.Name, outgoing: challenger).Name, Rank = 0
                } : w)];
            }
            congress = new(date, votes >= 50 ? "Incumbent" : winner.Name, Math.Max(votes, 100 - votes), leader.Name);
            Record("Party congress", FormattableString.Invariant($"{p.Name} · {congress.Votes:F1}%"));
        }
        var rest = a with
        {
            Members = members,
            Activists = activists,
            Dues = dues,
            PublicGrant = grant,
            Donations = gifts,
            Spending = spending,
            Debt = debt - repayment,
            Cash = wallet - repayment,
            MemberAge = Math.Clamp(age, 18, 90),
            Opposition = opposition,
            Reputation = reputation,
            Status = status,
            Core = core,
            Wings = wings,
            Congress = congress,
            ListPartner = null,
            WeakMonths = p.Support < 1.8 && debt > receipts ? a.WeakMonths + 1 : Math.Max(0, a.WeakMonths - 2)
        };
        var reformers = wings[0].Share;
        var credibility = Adjust(p.Credibility, reputation + pledgeScore, .12);
        var platform = p.Program;
        if (date.Month == 1 && !civic)
        {
            var move = Math.Clamp((p.Base - p.Support) * .012 + .02, .01, .12) * (a.Character == "Ideological" ? .4 : 1);
            var rival = prior?.Parties.Where(q => q.Id != p.Id && q.Support > p.Support).MinBy(q => q.Program.Distance(platform));
            var popular = rival?.Program ?? platform;
            var direction = reformers - wings[1].Share;
            platform = platform with
            {
                Progress = Adjust(platform.Progress, axes.SocialProgress + direction - (age - 45) * .4, move),
                Liberties = Adjust(platform.Liberties, popular.Liberties + direction, move),
                Taxes = Adjust(platform.Taxes, (100 - platform.Market + popular.Taxes) / 2, move),
                Migration = Adjust(platform.Migration, popular.Migration + direction * .3, move),
                Devolution = Adjust(platform.Devolution, a.Character == "Regional" ? 95 : axes.Decentralization, move),
                Environment = Adjust(platform.Environment, .6 * popular.Environment + .4 * (90 - age), move)
            };
        }
        return p with
        {
            Program = platform,
            Leader = leader,
            Organization = rest,
            Credibility = credibility,
            Loyalty = Adjust(p.Loyalty, core, .08),
            ReformWing = Adjust(p.ReformWing, reformers, .1),
            Campaign = Score(p.Campaign * (civic ? 1 : .45 + .40 * spending / Math.Max(1, cost) +
                .15 * Math.Min(1, activists / Math.Max(1, target * .1))))
        };
    }

    private PartyWing[] BuildWings(PoliticalParty party, PowerBalance power, PartyOrganization a)
    {
        var historical = country.Assembly?.Parties.GetValueOrDefault(party.Id)?.Wings;
        var result = new PartyWing[3];
        for (var i = 0; i < 3; i++)
        {
            var old = a.Wings.ElementAtOrDefault(i);
            var patron = power.Blocs[i switch { 0 => 5, 1 => 0, _ => power.Competition < 30 ? 3 : 2 }];
            var name = historical?[i] ?? i switch
            {
                0 => "Reformers",
                1 => "Traditionalists",
                _ => power.Competition < 30 ? "Technocrats" : "Regional delegates"
            };
            var candidate = old?.Candidate ?? Person(party.Id + name, outgoing: party.Leader.Name).Name;
            var rank = old?.Rank ?? 0;
            if (date.Month == 1 && rank < 3 && Draw("promotion" + party.Id + i) < .35 + patron.Influence / 240) rank++;
            var ideal = i switch { 0 => party.ReformWing, 1 => 100 - party.ReformWing, _ => party.Program.Devolution };
            var loyalty = Adjust(old?.Loyalty ?? 55, .4 * patron.Loyalty + .6 * party.Cohesion - rank * 4, .11);
            var share = Adjust(old?.Share ?? 33, 6 + .38 * ideal + .23 * patron.Influence + rank * 3, .11);
            result[i] = new(name, share, candidate, rank, patron.Name, loyalty);
        }
        var total = result[0].Share + result[1].Share + result[2].Share;
        for (var i = 0; i < result.Length; i++)
            result[i] = result[i] with { Share = 100 * result[i].Share / total };
        return result;
    }
}
