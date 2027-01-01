using WorldSim.Core;

namespace WorldSim.Simulation;

internal static class DeploymentAuthorization
{
    internal static bool DefenceOnly(DisputeState war, string id) =>
        WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id, true) is
        { Limits: { Response: "defend" } limits } member && limits.Reached(member);

    internal static bool Restricted(DisputeState war, string id) =>
        WarStrategyCalendar.Mandate(war.Chronicle?.Strategy, id, true)?.Consent is { Permitted: false } or { Basis: ConsentBasis.DomesticGuard };

    // A defensive mandate is not a way around a territorial defence clause.
    // A regional operation also needs an army that can actually be dispatched.
    internal static bool CanOpenAbroad(DisputeState war, CountryState government, ConstitutionalRules? opening, bool guard)
    {
        if (government.Mandate?.ExternalDefense == true || guard || (government.DeploymentMandate ?? government.DefenceInstruction) == "guard" && war.Initiator != government.Id ||
            CampaignViability.GroundClosed(war, government.Id)) return false;
        var g = government.Institutions?.Government;
        var law = g?.Charter ?? (g is { NewConstitution: true } ? null : opening);
        return g?.Military == true || law?.Articles?.TerritorialDefence != true;
    }

    internal static bool MayResume(DisputeState war, BattleState front, string? sovereign)
    {
        var a = front.LocalParties?.SideA ?? war.SideA;
        var b = front.LocalParties?.SideB ?? war.SideB;
        return (a == sovereign || !Restricted(war, a)) && (b == sovereign || !Restricted(war, b));
    }

    internal static double CasualtyPressure(CountryState government, double threat, double exhaustion)
    {
        if (government.Institutions?.Government is not { Influence: { } influence } g) return 1;
        var a = government.Institutions.Practice.Axes;
        var visibility = (.48 * a.Competition + .28 * a.CivilLiberties +
            .24 * (100 - (government.Politics?.Power.MediaControl ?? 50))) / 100;
        var exposure = Math.Min(1, (influence.Actual.Parliament + influence.Actual.Communities) / 30);
        // Censorship can postpone electoral consequences, but a long war also
        // erodes the officer corps and the coalition sustaining a closed regime.
        var elite = g.Military || g.Committee != null ? Math.Clamp(exhaustion / 65, 0, 1) * .32 : 0;
        var effect = .69 + .45 * visibility + .22 * exposure + elite;
        return 1 + (effect - 1) * (1 - .78 * Math.Clamp(threat, 0, 1));
    }

    internal static double ReportQuality(double intelligence, CountryState government) =>
        intelligence * (1 - .4 * (government.Institutions?.Government?.Influence?.Distortion ?? 0));

    internal static bool Due(CountryState c, DeploymentConsent? previous, DateOnly date)
    {
        if (previous == null) return c.Institutions?.Government?.Charter != null;
        if (previous.On >= date) return false;
        if (previous.Mission == DeploymentMission.Defence)
            return (previous.Basis == ConsentBasis.DomesticGuard) != ((c.DeploymentMandate ?? c.DefenceInstruction) == "guard");
        if (previous.ReviewOn <= date || previous.Term != c.GovernmentTerm) return true;
        if (date.Day != 1) return false;
        var g = c.Institutions?.Government;
        if (g == null) return false;
        if (g.Suspended && !g.Military) return previous.Basis != ConsentBasis.NoAuthority;
        if (g.Military) return previous.Basis != ConsentBasis.MilitaryCouncil;
        return previous.Basis is ConsentBasis.MilitaryCouncil or ConsentBasis.NoAuthority ||
            g.Charter is { } rules && previous.Rule != CommandLaw.Approval(CommandLaw.Act(rules, previous.Mission), rules.Procedure.Deployment) ||
            previous.Basis == ConsentBasis.Caretaker && c.Assembly?.Caretaker != true;
    }

    // Formal declarations and operational deployment have distinct mandates.
    // The latter continues to determine renewal, withdrawal and force limits.
    internal static DeploymentConsent? Opening(CountryState c, ConstitutionalRules? opening, DateOnly date,
        bool crisis = false, bool executiveOrder = false)
    {
        if (CommandLaw.Profile(c) != null &&
            Decide(c, opening, date, DeploymentMission.Declaration, crisis: crisis, executiveOrder: executiveOrder)
                is { Permitted: false } refusal) return refusal;
        return Decide(c, opening, date, DeploymentMission.Expedition, crisis: crisis, executiveOrder: executiveOrder);
    }

    internal static DeploymentConsent? Decide(CountryState c, ConstitutionalRules? opening,
        DateOnly date, DeploymentMission mission, DeploymentConsent? previous = null,
        double? support = null, double fatigue = 0, double progress = 0, bool crisis = false, bool imposed = false,
        bool executiveOrder = false)
    {
        var g = c.Institutions?.Government;
        var law = g?.Charter ?? (g is { NewConstitution: true } ? null : opening);
        // Small scenarios without a charter retain their own authorization
        // policies. Defence of home is not conditional on an expedition vote.
        if (law == null && g == null && c.Mandate?.ExternalDefense != true) return null;
        var procedure = law?.Procedure;
        var act = g?.Military == true ? null : CommandLaw.Act(law, mission);
        var rule = g?.Military == true ? WarApproval.Council :
            CommandLaw.Approval(act, procedure?.Deployment ?? WarApproval.Executive);
        var review = Math.Min(DateOnly.MaxValue.DayNumber - date.DayNumber, 30 * (procedure?.ReviewMonths ?? 6));
        var next = date.Year >= 9996 ? date.AddDays(review) : date.AddMonths(procedure?.ReviewMonths ?? 6);
        var term = c.GovernmentTerm;
        DeploymentConsent Reject(ConsentBasis reason) => new(c.Id, rule, mission,
            previous == null ? ConsentStatus.Denied : ConsentStatus.Withdrawn, reason, date, next, term);
        if (mission == DeploymentMission.Defence)
            return new(c.Id, rule, mission, ConsentStatus.Defence,
                (c.DeploymentMandate ?? c.DefenceInstruction) == "guard" ? ConsentBasis.DomesticGuard : ConsentBasis.SelfDefence, date, null, term);
        if (c.Mandate?.ExternalDefense == true || act?.Vote == MilitaryVote.Unavailable ||
            mission == DeploymentMission.Declaration && CommandLaw.DefensiveOnly(c))
            return Reject(ConsentBasis.NoAuthority);
        if (mission is DeploymentMission.Expedition or DeploymentMission.CollectiveDefence && !imposed && !executiveOrder && previous == null && (c.DeploymentMandate ?? c.DefenceInstruction) is { } mandate &&
            (mission == DeploymentMission.Expedition || mandate != "collective"))
            return Reject(ConsentBasis.NoAuthority);
        if (c.Institutions?.HasState == false || g is { Suspended: true, Military: false } ||
            g is { NewConstitution: true, PartyTerms: 0, Military: false })
            return Reject(ConsentBasis.NoAuthority);
        if (mission is DeploymentMission.Expedition or DeploymentMission.CollectiveDefence && !imposed && law?.Articles?.TerritorialDefence == true && g?.Military != true)
            return Reject(ConsentBasis.TerritorialLimit);
        if (previous == null && crisis && act is { EmergencyDays: > 0 } &&
            mission is DeploymentMission.Mobilization or DeploymentMission.WarEmergency)
            return new(c.Id, rule, mission, ConsentStatus.Provisional, ConsentBasis.Executive, date,
                date.AddDays(Math.Min(act.EmergencyDays, DateOnly.MaxValue.DayNumber - date.DayNumber)), term);
        if (previous == null && imposed)
            return new(c.Id, rule, mission, ConsentStatus.Provisional, ConsentBasis.Scenario, date, Ratification(), term);
        if (g?.Military != true && c.Assembly is { Caretaker: true } or { Provisional: true })
            return Reject(ConsentBasis.Caretaker);
        if (g?.Committee?.Vacancy > 0) return Reject(ConsentBasis.Vacancy);
        if (rule == WarApproval.Review && previous == null)
            return new(c.Id, rule, mission, ConsentStatus.Provisional, ConsentBasis.Executive, date, Ratification(), term);
        DateOnly Ratification() => law?.Articles?.RatificationDays is { } days
            ? date.AddDays(Math.Min(days, DateOnly.MaxValue.DayNumber - date.DayNumber)) : next;

        var life = c.Politics;
        var defence = mission is DeploymentMission.CollectiveDefence or DeploymentMission.WarEmergency;
        var popular = support ?? c.GovernmentSupport;
        var authority = g?.Influence;
        var credibility = authority?.Trust.Cabinet ?? life?.Trust ?? 50;
        var strain = .24 * fatigue + (previous != null ? .08 * (40 - progress) : 0);
        var value = 49 + .42 * (popular - 50) + .13 * (credibility - 50) +
            (defence ? 13 : 0) + (crisis ? 14 : 0) - strain;
        var blocked = previous == null ? ConsentStatus.Denied : ConsentStatus.Withdrawn;
        if (rule == WarApproval.Executive)
        {
            var backing = .36 * (life?.Power.Loyalty ?? 50) + .64 * value;
            return new(c.Id, rule, mission, backing >= 32 ? ConsentStatus.Granted : blocked,
                ConsentBasis.Executive, date, next, term);
        }
        if (rule == WarApproval.Council)
        {
            var military = g?.Military == true;
            var members = military ? 0 : act?.Vote == MilitaryVote.Cabinet ? life?.Ministers.Length ?? 0 :
                g?.College?.Delegates.Length ?? g?.Committee?.Seats ??
                law?.Sharing?.Members ?? law?.Leadership?.Seats ?? 0;
            var loyalty = military ? g!.ArmyLoyalty : g?.College?.Consensus ?? life?.Power.Loyalty ?? 55;
            var cohesion = g?.Committee?.Concentration ?? 0;
            var stance = .58 * value + .42 * loyalty + .1 * cohesion;
            // Do not invent a seat count for an unnumbered security council.
            var votes = Approve(members, stance);
            var approved = members > 0 ? votes >= (act?.Required(members) ?? members / 2 + 1) :
                stance >= (act?.TwoThirds == true ? 58 : 50);
            return new(c.Id, rule, mission, approved ? ConsentStatus.Granted : blocked,
                military ? ConsentBasis.MilitaryCouncil : ConsentBasis.Committee, date, next, term, votes, members);
        }

        var chamber = c.Assembly;
        if (chamber == null)
        {
            if (g is { Democracy: false } && rule == WarApproval.Review && law?.Confidence != true)
                return new(c.Id, rule, mission, value + .18 * (life?.Power.Loyalty ?? 0) > 40 ? ConsentStatus.Granted : blocked,
                    ConsentBasis.Executive, date, next, term);
            return Reject(ConsentBasis.Vacancy);
        }
        var bodies = act?.Vote switch
        {
            MilitaryVote.Both or MilitaryVote.Joint => WarChamber.Both,
            MilitaryVote.Upper => WarChamber.Upper,
            null => law?.Articles?.WarChamber ?? WarChamber.Assembly,
            _ => WarChamber.Assembly
        };
        var (votesFor, seats) = Count(chamber.Seats);
        int upperSeats = 0, upperYes = 0;
        if (bodies != WarChamber.Assembly)
        {
            // Before the first monthly report the second chamber may have no
            // published distribution. Represent its parties using the same
            // fractions as the chamber already in office.
            if (life?.Senate is { Count: > 0 } senate) (upperYes, upperSeats) = Count(senate);
            else if ((act == null ? law?.Representation?.Upper : law?.MilitaryUpperSeats)
                is > 0 and { } size && seats > 0)
            {
                upperSeats = size;
                upperYes = (int)Math.Round((double)votesFor * upperSeats / seats);
            }
            if (act?.Vote == MilitaryVote.Joint)
            {
                votesFor += upperYes;
                seats += upperSeats;
                upperSeats = upperYes = 0;
                bodies = WarChamber.Assembly;
            }
            if (bodies == WarChamber.Upper) votesFor = seats = 0;
        }
        int Required(int count) => act?.Required(count) ?? count / 2 + 1;
        var passed = (bodies == WarChamber.Upper || votesFor >= Required(seats)) &&
            (bodies == WarChamber.Assembly || upperYes >= (act?.Required(upperSeats, upper: true) ?? upperSeats / 2 + 1));
        var basis = bodies switch
        {
            WarChamber.Upper => ConsentBasis.Upper,
            WarChamber.Both => ConsentBasis.Joint,
            _ => ConsentBasis.Chamber
        };
        return new(c.Id, rule, mission, passed ? ConsentStatus.Granted : blocked, basis, date, next, term,
            votesFor, seats, upperYes, upperSeats);

        static int Approve(int number, double score) =>
            (int)Math.Round(number * Math.Clamp(.5 + (score - 50) / 48, 0, 1));
        (int Yes, int Seats) Count(IReadOnlyDictionary<string, int> seatsByParty)
        {
            int occupied = 0, favourable = 0;
            foreach (var (id, number) in seatsByParty)
            {
                if (number <= 0 || PoliticalBallots.Vacant(id)) continue;
                occupied += number;
                var party = life?.Parties.FirstOrDefault(p => p.Id == id);
                var allied = chamber.Cabinet?.Contains(id) == true || g?.GoverningParty == id ||
                    authority?.HeadParty == id || life?.PresidentialPact?.Partners.Contains(id) == true;
                var partner = chamber.Confidence?.Backs(id, date) == true;
                var loyalty = allied ? 6 + .12 * (party?.Cohesion ?? 55) : partner ? 4 : -5;
                var score = value + loyalty + .29 * ((party?.Program.Defence ?? 50) - 50);
                favourable += Approve(number, score);
            }
            return (favourable, occupied);
        }
    }
}
