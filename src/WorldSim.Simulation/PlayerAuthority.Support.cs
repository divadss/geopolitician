using System.Collections.Immutable;
using WorldSim.Core;

namespace WorldSim.Simulation;

public static partial class PlayerAuthority
{
    internal static ImmutableArray<PoliticalInterest> Groups(WorldState world, PlayerState state, CountryState country,
        OfficeHolder leader, ImmutableArray<PoliticalInterest> previous)
    {
        var life = country.Politics;
        var regime = country.Institutions!.Government!;
        var axes = country.Institutions.Practice.Axes;
        var power = life?.Power;
        var list = ImmutableArray.CreateBuilder<PoliticalInterest>();
        var deficit = country.Budget?.PaymentArrears > 0;
        var armed = world.Security?.Defense.FirstOrDefault(d => d.CountryId == state.Id);
        var bloc = power?.Interests;
        void Include(string id, double weight, double response, string demand)
        {
            if (weight <= 0) return;
            var prior = previous.FirstOrDefault(x => x.Id == id);
            var opinion = Math.Clamp(.84 * response + .16 * leader.Popularity, 0, 100);
            if (prior != null) opinion = .78 * prior.Trust + .22 * opinion;
            var memory = country.PublicAffairs?.Memory.FirstOrDefault(x => x.Group == id)?.Balance ?? 0;
            list.Add(new(id, weight, Math.Clamp(opinion + (prior == null ? 1 : .22) * memory, 0, 100), demand));
        }

        if (armed?.ActivePersonnel > 0)
            Include("military", 100 - .68 * axes.CivilianControl, regime.ArmyLoyalty +
                (state.Route == "coup" ? 9 : 0) - (deficit ? 22 : 0), deficit ? "wages" : "readiness");
        if (country.Assembly?.Seats.Count > 0)
            Include("chamber", axes.ExecutiveChecks, life?.Trust ?? 50, "budget");
        if (country.Safety != null && axes.ExecutiveChecks > 10)
            Include("courts", .8 * axes.ExecutiveChecks, 48 + .3 * axes.CivilLiberties - .35 * (power?.Corruption ?? 40), "oversight");
        if (bloc is { LiquidShare: > 0 } && (bloc.Oligarchic || bloc.Capture > .15))
            Include("business", 20 + 70 * bloc.Capture, 40 + .3 * axes.MarketCoordination, "competition");
        if (state.Office?.IntelligenceStaff > 0 || world.Security?.Intelligence?.Any(i => i.CountryId == state.Id) == true)
            Include("security", 20 + .5 * (100 - axes.CivilLiberties), regime.SecurityLoyalty, "secrecy");
        if (regime.Monarchy) Include("family", 15 + .72 * (regime.Charter?.HeadPower ?? 0),
            regime.Crown?.CouncilSupport ?? 55, "succession");
        if (state.Charter.Religion == "established" || axes.Secularity < 40)
            Include("religion", 100 - axes.Secularity, 45 + .22 * (100 - axes.Secularity), "schools");
        if (bloc is { Labour: > 0 } || power?.Blocs.Any(g => g.Name.Contains("Labour", StringComparison.Ordinal)) == true)
            Include("labour", 22 + 60 * (bloc?.Labour ?? 0), leader.Popularity - (deficit ? 25 : 0), "wages");
        if (life != null && axes.CivilLiberties > 12)
            Include("media", axes.CivilLiberties, 50 + .33 * axes.CivilLiberties - .32 * life.Power.MediaControl, "transparency");
        if (life?.Regions.Any(r => r.Council != null) == true || state.Charter.Structure != "unitary")
            Include("regions", axes.Decentralization, life is { Regions.Length: > 0 } ? life.Regions.Average(r => r.LocalSupport ?? r.Authority) : 50, "local");
        return list.ToImmutable();
    }

    // The office and the tally share these rules. Only the membership at
    // the time of the vote can grant a mandate.
    private static int Threshold(string action, int members, string? returned = null) =>
        action == "reform" || returned == "qualified" ? (2 * members + 2) / 3 : members / 2 + 1;

    private static string VotingBody(GovernmentForm model, string authority) =>
        authority != "diplomacy" ? authority : model.Id switch
        {
            "junta" => "military",
            "clerics" => "clerics",
            "party" => "committee",
            "directory" => "directory",
            _ => "chamber"
        };

    private static int CouncilSeats(CountryState country) =>
        Math.Clamp(country.Institutions?.Government?.Committee?.Seats ?? 7, 3, 99);

    private static bool NeedsUpperHouse(string action) => action is not ("coalition" or "minister");

    // Score the substance independently of party discipline, cabinet support
    // and lobbying. Opposite choices must not inherit the same generic vote.
    private static double PolicyFit(Manifesto p, OfficialMotion motion)
    {
        if (motion.Option == "automatic") return 55;
        var option = motion.Option;
        var value = motion.Value;
        double Match(double preference, double maximum = 100) =>
            Math.Clamp(100 - 1.2 * Math.Abs(preference - 100 * value / maximum), 0, 100);
        double EconomicFit(string choice)
        {
            var (market, transfer) = CharterAmendment.Economy(choice);
            return 100 - .55 * Math.Abs(p.Market - market) - .45 * Math.Abs(p.Welfare - transfer);
        }
        double Priority(string? chapter) => chapter switch
        {
            "Benefits" or "Healthcare" => p.Welfare,
            "Education" => (p.Welfare + p.Progress) / 2,
            "Research" => p.Progress,
            "Defence" => p.Defence,
            "PublicOrder" => (p.Defence + 100 - p.Liberties) / 2,
            "Economy" => p.Market,
            "Construction" or "Maintenance" => (p.StateScope + p.Market) / 2,
            "Administration" => p.StateScope,
            "Emergency" => (p.Welfare + p.StateScope) / 2,
            _ => 50
        };
        var security = (p.Defence + 100 - p.Liberties) / 2;
        return motion.Action switch
        {
            "tax" => Match(p.Taxes, 65),
            "levy" => Match(option switch
            {
                "pensionIndex" => p.Welfare,
                "health" or "social" => (p.Taxes + p.Welfare) / 2,
                "company" or "dividend" => (p.Taxes + 100 - p.Market) / 2,
                "enforcement" => p.StateScope,
                _ => p.Taxes
            }, NationalDecisions.LevyLimit(option!)),
            "recapitalize" => 39 + .25 * p.StateScope + .15 * p.Market - value * (option == "bonds" ? 2 : 1),
            "plan" when option is "freedom" or "minorityRights" or "languageRights" => Match(p.Liberties),
            "plan" when option is "languageOffices" or "languageSchools" => Match((p.Devolution + p.Liberties) / 2),
            "plan" when option == "schools" => Match(100 - p.Secularism),
            "budget" when option == "faithFunding" => Match((100 - p.Secularism + p.Welfare) / 2),
            "budget" => 50 + (.15 + .0175 * value) * (Priority(motion.Target) - Priority(option)),
            "plan" when motion.Target == "debtRatio" => (p.Market + 100 - Priority(option)) / 2,
            "plan" => (Priority(motion.Target == "jobs" ? "Economy" : "Construction") + 100 - Priority(option)) / 2,
            "emergency" => option == "power" ? (p.StateScope + p.Market) / 2 : p.Welfare,
            "treaty" when option is "sanctions" or "embargo" => (100 - p.Openness + p.Defence) / 2,
            "treaty" when option is "union" or "federation" => p.Integration,
            "treaty" when option == "guarantee" => (p.Integration + p.Defence) / 2,
            "treaty" or "admission" => p.Openness,
            "tradeCase" => option is "trade-agree" or "trade-talk" or "trade-implement"
                ? p.Openness : (p.Market + 100 - p.Openness) / 2,
            "peace" => option == "cede" ? 100 - p.Defence : (p.Openness + 100 - p.Defence) / 2,
            "war" => p.Defence - 18,
            "reform" when option == "disestablish" => p.Secularism,
            "reform" when option == "establish" => 100 - p.Secularism,
            "reform" when option == "multiple" => (p.Liberties + p.Devolution) / 2,
            "reform" when option == "single" => 100 - (p.Liberties + p.Devolution) / 2,
            "reform" when option == "regional" => p.Devolution,
            "reform" when option == "proportional" => p.Liberties,
            "reform" when option is "market" or "social" or "planned" => EconomicFit(option),
            "reform" => 100 - Math.Abs(p.Liberties - FoundingCatalog.Forms.First(f => f.Id == motion.Target).Liberties),
            "intelligence" => Match(security, 50),
            "press" or "messaging" => Match(100 - p.Liberties),
            "border" => Match(100 - (option == "entry" ? p.Migration : p.Liberties)),
            "rationing" => Match((p.Welfare + 100 - p.Market) / 2),
            "seaPassage" => option switch
            {
                "minePassage" or "closePassage" => .7 * security,
                "denyFleet" or "guardPassage" => security,
                "denyPassage" => .85 * security,
                _ => 50
            },
            "unrestOnce" or "unrestStrategy" => option switch
            {
                "dialogue" => p.Liberties,
                "concessions" => (p.Liberties + p.Welfare) / 2,
                "policing" => security,
                "militaryAid" => (security + 100 - p.Liberties) / 2,
                _ => 50
            },
            "curfew" => option == "allowCurfew" ? security : option == "noCurfew" ? p.Liberties : 50,
            "emergencyRule" => option == "lawful" ? security : 100 - security,
            "service" => option == "Conscription" ? security : 100 - security,
            "mobilization" or "recruitment" => Match(p.Defence),
            "warEconomy" => Match((p.Defence + p.StateScope) / 2),
            "procurement" => p.Defence,
            "objective" => option is "Defend territory" or "National survival" or "Restore borders"
                ? 50 + .5 * p.Defence : (p.Defence + 100 - p.Openness) / 2,
            "alert" => Match(security, 3),
            "nuclearPolicy" => option is "pledge" or "freeze" or "reduce" ? p.Openness : 100 - p.Openness,
            "nuclear" => option == "restraint" ? p.Openness : security - 25,
            _ => 55
        };
    }

    private static ApprovalRule? MilitaryApproval(CountryState country, MilitaryAct act, string authority)
    {
        static int Seats(IReadOnlyDictionary<string, int>? chamber) =>
            chamber?.Where(p => !PoliticalBallots.Vacant(p.Key)).Sum(p => p.Value) ?? 0;
        var government = country.Institutions?.Government;
        var lower = act.Vote switch
        {
            MilitaryVote.Cabinet => country.Politics?.Ministers.Length ?? 0,
            MilitaryVote.Council => government?.College?.Delegates.Length ?? government?.Committee?.Seats ??
                government?.Charter?.Sharing?.Members ?? government?.Charter?.Leadership?.Seats ?? 0,
            _ => Seats(country.Assembly?.Seats)
        };
        var senate = country.Politics?.Senate;
        var upper = senate is { Count: > 0 } ? Seats(senate) : government?.Charter?.MilitaryUpperSeats ?? 0;
        if (act.Vote == MilitaryVote.Upper && upper > 0) lower = upper;
        if (act.Vote == MilitaryVote.Joint) lower += upper;
        var both = act.Vote == MilitaryVote.Both && upper > 0;
        return lower == 0 ? null : new(authority, lower, act.Required(lower),
            both ? upper : null, both ? act.Required(upper, upper: true) : null);
    }

    internal static Division Decide(PlayerState state, CountryState country, OfficialMotion motion)
    {
        var office = state.Office!;
        if (CommandLaw.Act(country, motion.Action) is { } act)
        {
            if (motion.Option is "standDown" or "release" or "automatic") return new(true, "executive");
            var mission = motion.Action == "war" ? DeploymentMission.Declaration : DeploymentMission.Mobilization;
            var vote = DeploymentAuthorization.Decide(country, null, motion.Review, mission,
                support: country.GovernmentSupport + (motion.Lobby ? 9 : 0), executiveOrder: true)!;
            var reason = CommandLaw.Authority(act);
            if (vote.UpperSeats > 0 && vote.Seats > 0)
                return new(vote.Permitted, reason, vote.Votes, act.Required(vote.Seats),
                    new(vote.Votes, act.Required(vote.Seats), vote.UpperVotes, act.Required(vote.UpperSeats, upper: true)));
            if (vote.UpperSeats > 0) return new(vote.Permitted, reason, vote.UpperVotes, act.Required(vote.UpperSeats));
            return vote.Seats > 0 ? new(vote.Permitted, reason, vote.Votes, act.Required(vote.Seats)) :
                new(vote.Permitted, reason);
        }
        if (motion.Authority == "executive") return new(true, "executive");
        // An exile can petition a host even if the legislature no longer sits.
        if (motion.Action == "restore") return new(true, "diplomacy");
        var lobby = motion.Lobby ? 9 : 0;
        var life = country.Politics;
        var model = Model(state);
        var charter = motion.Action == "reform";
        var authority = VotingBody(model, motion.Authority);
        if (authority == "chamber")
        {
            if (country.Assembly is not { Seats.Count: > 0, Provisional: false, Constituent: false } chamber ||
                !chamber.Seats.Values.Any(n => n > 0) ||
                life == null || chamber.Caretaker && motion.Action != "coalition")
                return new(false, "caretaker");
            if (motion.Action == "coalition") return CoalitionPolitics.Vote(office, country, motion);
            int Count(IReadOnlyDictionary<string, int> seats)
            {
                var votes = 0;
                foreach (var (id, total) in seats)
                {
                    var p = life.Parties.FirstOrDefault(p => p.Id == id);
                    if (p == null) continue;
                    bool coalition = chamber.Cabinet?.Contains(p.Id) == true || office.Coalition == p.Id;
                    if (motion.Action is "budget" or "plan" && ReferenceEquals(seats, chamber.Seats) &&
                        office.Agreement != null && chamber.Confidence?.Backs(id, motion.Review) == true)
                    {
                        votes += total;
                        continue;
                    }
                    var aligned = office.Party == p.Id;
                    var fit = PolicyFit(p.Program, motion);
                    var balance = .54 * fit + .20 * p.Loyalty + .26 * office.Leader.Popularity +
                        (aligned ? 16 : coalition ? 8 : -9);
                    if (balance is >= 37 and < 56 && office.Continuity is { } plan &&
                        plan.Mandate == motion.Mandate && plan.Term == country.GovernmentTerm &&
                        plan.Assignments.Any(x => x.Status == null && x.Key == "negotiate" && x.Target == p.Id &&
                            x.Option == motion.Id.ToString("D")))
                        balance += 3 + .04 * p.Loyalty;
                    if (office.Continuity is { } cabinetPlan && cabinetPlan.Mandate == motion.Mandate &&
                        cabinetPlan.Civic.Compromises.Any(x => x.Bill == motion.Id && x.Party == p.Id && x.Until >= motion.Review))
                        balance += 4 + .05 * p.Credibility;
                    if (office.Continuity is { } cabinet && cabinet.Term == country.GovernmentTerm && cabinet.Mandate == motion.Mandate)
                    {
                        if (balance >= 30 && cabinet.SideAgreements.Any(d => d.Bill == motion.Id && d.Party == p.Id &&
                            d.Result == null && d.Exposed == null && d.Until >= motion.Review)) balance += 9;
                        if (aligned) balance -= Math.Max(0, cabinet.Politics.Dissent - 35) * .18;
                        if (balance >= 30 && cabinet.Politics.Deals.FirstOrDefault(d => d.Party == p.Id &&
                            (d.First == motion.Id || d.Second == motion.Id) && d.Until >= motion.Review) is { } deal)
                            balance += deal.Area.Length > 0 && life.Ministers.Any(m => m.Office == deal.Area && life.MinistryParty(m)?.Id == p.Id) ? 14 : 7;
                    }
                    // Lobbying only shifts undecided groups, never a principled veto.
                    if (balance is >= 40 and < 56) balance += lobby * (.55 + .0045 * (100 - p.Cohesion));
                    var share = balance >= 50 ? .55 + .004 * p.Cohesion : .45 - .004 * p.Cohesion;
                    // An unpopular bill can lose one wing without losing the entire
                    // caucus. Use the same groups that elect the party leadership.
                    if (aligned && office.Continuity?.Politics.Reviewed != null &&
                        p.Organization?.Wings is { Count: > 0 } wings && wings.Sum(w => w.Share) is > 0 and var weight)
                    {
                        var backing = 0d;
                        for (var i = 0; i < wings.Count; i++)
                        {
                            var wing = wings[i];
                            var leaning = i switch
                            {
                                0 when motion.Action == "reform" => 6,
                                1 when motion.Action == "reform" => -6,
                                2 when motion.Region != null => 4,
                                _ => 0
                            };
                            var position = balance + leaning + .25 * (wing.Loyalty - p.Loyalty);
                            backing += wing.Share * Math.Clamp(.5 + (position - 50) / 40, 0, 1);
                        }
                        share += .30 * (backing / weight - share);
                    }
                    votes += (int)Math.Round(total * share);
                }
                return votes;
            }
            var yes = Count(chamber.Seats);
            var returned = motion.Stage == "reconsider" ? state.Charter.Assent : null;
            var need = Threshold(motion.Action, chamber.Seats.Values.Sum(), returned);
            if (yes < need) return new(false, "chamber", yes, need);
            BicameralVote? houses = null;
            if (state.Charter.Chambers == 2 && NeedsUpperHouse(motion.Action))
            {
                if (life.Senate is not { Count: > 0 } senate || !senate.Values.Any(n => n > 0))
                    return new(false, "upper");
                var upper = Count(senate);
                var threshold = Threshold(motion.Action, senate.Values.Sum(), returned);
                houses = new(yes, need, upper, threshold);
                if (upper < threshold) return new(false, "upper", upper, threshold, houses);
            }
            if (model.Executive == ExecutiveModel.Dual && motion.Action is "war" or "treaty" &&
                country.Institutions?.Government?.Presidency is { } president &&
                president.Party != office.Party && life.PartiesDetail?.Trust(president.Party, office.Party ?? "") < 40)
                return new(false, "president", yes, need, houses);
            return new(true, "chamber", yes, need, houses);
        }
        // A seven-member executive has one chair, not a unilateral majority.
        var interest = office.Interests.FirstOrDefault(i => i.Id == (authority switch
        {
            "electors" => "family",
            "clerics" => "religion",
            "committee" => "chamber",
            _ => authority
        }));
        var confidence = .52 * (interest?.Trust ?? life?.Trust ?? 45) +
            .28 * (life?.Power.Loyalty ?? 50) + .20 * office.Leader.Popularity + lobby;
        if (life?.Parties.FirstOrDefault(p => p.Id == office.Party) is { } governing)
            confidence += .24 * (PolicyFit(governing.Program, motion) - 55);
        if (authority == "military" && motion.Action == "budget")
            confidence += motion.Target == "Defence" ? motion.Value : motion.Option == "Defence" ? -motion.Value : 0;
        if (motion.Action == "war" && country.Budget?.PaymentArrears > 0) confidence -= 22;
        if (charter && model.Crown != "" && FoundingCatalog.Forms.First(f => f.Id == motion.Target).Crown == "")
            confidence -= 25;
        var members = CouncilSeats(country);
        var required = Threshold(motion.Action, members);
        var support = 1 + (int)Math.Round((members - 1) * Math.Clamp(confidence / 100, 0, 1));
        return new(support >= required, authority, support, required);
    }
}
