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
            list.Add(new(id, weight, opinion, demand));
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

    internal static Division Decide(PlayerState state, CountryState country, OfficialMotion motion)
    {
        var office = state.Office!;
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
                    var fit = motion.Action switch
                    {
                        "tax" => 100 - Math.Abs(p.Program.Taxes - 1.65 * motion.Value),
                        "budget" when motion.Target == "Defence" => p.Program.Defence,
                        "plan" when motion.Target == "debtRatio" => 100 - p.Program.Welfare,
                        "budget" or "plan" or "emergency" => p.Program.Welfare,
                        "treaty" or "admission" => p.Program.Openness,
                        "war" => p.Program.Defence - 18,
                        "reform" => 100 - Math.Abs(p.Program.Liberties -
                            FoundingCatalog.Forms.First(f => f.Id == motion.Target).Liberties),
                        "intelligence" => 80 - .45 * p.Program.Liberties,
                        _ => 55
                    };
                    var balance = .54 * fit + .20 * p.Loyalty + .26 * office.Leader.Popularity +
                        (aligned ? 16 : coalition ? 8 : -9);
                    // Lobbying only shifts undecided groups, never a principled veto.
                    if (balance is >= 40 and < 56) balance += lobby * (.55 + .0045 * (100 - p.Cohesion));
                    var share = balance >= 50 ? .55 + .004 * p.Cohesion : .45 - .004 * p.Cohesion;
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
        if (motion.Action == "war" && country.Budget?.PaymentArrears > 0) confidence -= 22;
        if (charter && model.Crown != "" && FoundingCatalog.Forms.First(f => f.Id == motion.Target).Crown == "")
            confidence -= 25;
        var members = CouncilSeats(country);
        var required = Threshold(motion.Action, members);
        var support = 1 + (int)Math.Round((members - 1) * Math.Clamp(confidence / 100, 0, 1));
        return new(support >= required, authority, support, required);
    }
}
