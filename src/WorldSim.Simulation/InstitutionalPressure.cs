using WorldSim.Core;
using static WorldSim.Core.RegimeState;

namespace WorldSim.Simulation;

internal readonly record struct InstitutionalPressure(double Opening, double Consolidation)
{
    private static double Unit(double x) => Math.Clamp(x, 0, 1);

    // A mandate to reverse restrictions requires an election that actually
    // displaced the incumbent, not a reshuffle inside the same joint list.
    // Its effect ends with the government or the early part of its term.
    internal static double ReformMandate(CountryState country, RegimeState g, DateOnly on)
    {
        if (g.Suspended || g.Military || g.Level == Liberal ||
            country.Politics is not
            {
                Direction: { Pressure: 0, Power: > 0, Intent.Democracy: > .55 } cabinet,
                PartiesDetail.Cabinets: { Count: >= 2 } cabinets
            } life ||
            cabinet.Term != country.GovernmentTerm || cabinet.Since > on ||
            country.Assembly is not
            {
                Caretaker: false, Constituent: false, Provisional: false, Pending: null,
                Ballots.Count: > 0, Cabinet.Count: > 0
            } house ||
            house.Election > cabinet.Since || house.Election > on || on >= house.Election.AddMonths(18) ||
            house.Cabinet[0] != cabinet.Party || InstitutionalReview.Cabinet(country, g) != cabinet.Party ||
            !RegimeCalendar.ContestedMandate(country, g, on)) return 0;

        var prior = cabinets.Count - 1;
        while (prior >= 0 && cabinets[prior].Since >= house.Election)
        {
            // A caretaker has no partisan mandate. An intervening elected
            // cabinet, even a short one, has already used this opportunity.
            if (cabinets[prior].Since > on ||
                cabinets[prior].Parties is { Count: > 0 } members && members[0] != cabinet.Party) return 0;
            prior--;
        }
        if (prior < 0 || prior == cabinets.Count - 1 || cabinets[prior].Parties is not { Count: > 0 } outgoing ||
            InBloc(g, outgoing, cabinet.Party) || InBloc(g, house.Cabinet, outgoing[0])) return 0;

        var seats = 0;
        var elected = false;
        foreach (var party in life.Parties)
        {
            if (!party.Admitted || party.Id == life.System.Act?.ReservedParty ||
                !house.Seats.TryGetValue(party.Id, out var held) || held <= 0 ||
                !house.Cabinet.Contains(party.Id) ||
                !ElectionField.Permitted(g, g.Charter, party.Id, on, out _) ||
                !ElectionField.ReceivedVotes(house.Ballots, party.Id)) continue;
            seats += held;
            elected |= party.Id == cabinet.Party;
        }
        if (!elected || seats < house.Majority()) return 0;
        var age = 12 * (on.Year - house.Election.Year) + on.Month - house.Election.Month;
        return Unit((cabinet.Intent.Democracy - .55) * 4) * Unit(cabinet.Power) * Unit((18 - age) / 9d);
    }

    internal static bool InBloc(RegimeState g, IReadOnlyList<string>? members, string party)
    {
        if (members == null) return false;
        var ticket = ElectionField.Alliance(g.Charter, party);
        for (var i = 0; i < members.Count; i++)
            if (ElectionField.Alliance(g.Charter, members[i]) == ticket) return true;
        return false;
    }

    // A long spell in power alone says little about checks on the
    // executive. Repeated appointments confer leverage only when the
    // cabinet can pass legislation and the courts already exercise
    // less of the authority granted to them.
    internal static double AppointmentLeverage(CountryState country, RegimeState g, string? leader, int months)
    {
        if (leader == null || g.Suspended || g.Military ||
            g.Influence is not
            {
                Relationship: ExecutiveRelationship.Unified or ExecutiveRelationship.Coalition,
                Legal.Courts: > 0
            } offices || offices.CabinetParty != leader ||
            country.Politics?.Direction is not { Veto: false, Appointments: > 0 } cabinet ||
            cabinet.Party != leader || cabinet.Term != country.GovernmentTerm ||
            country.Assembly is not
            {
                Caretaker: false, Provisional: false, Constituent: false,
                Pending: null, Cabinet: { Count: > 0 } partners
            } house ||
            !house.Seats.TryGetValue(leader, out var own) || own <= 0) return 0;
        var years = country.ElectionCycle?.TermYears ?? g.Elections?.TermYears ?? 0;
        if (years <= 0 || months <= 24 * years) return 0;
        var seats = 0;
        var inOffice = false;
        foreach (var party in partners)
        {
            inOffice |= party == leader;
            seats += house.Seats.GetValueOrDefault(party);
        }
        var majority = house.Majority();
        if (!inOffice || majority <= 0 || seats < majority) return 0;

        var tenure = Unit((months - 24 * years) / (30d * years));
        var staffing = Unit(cabinet.Appointments / .65);
        var shortfall = Unit(3 * (1 - offices.Actual.Courts / offices.Legal.Courts));
        return tenure * staffing * shortfall * Unit((double)own / majority);
    }

    // In a closed system a negotiated charter needs a constituency
    // capable of organizing a ballot. A weak government, by itself,
    // supplies neither an initiative nor a majority.
    internal static double CharterInitiative(CountryState country, RegimeState g, PowerBalance power,
        DateOnly on)
    {
        if (g.Level != Closed || g.Military || g.Suspended || g.Cooldown > 0 ||
            g.StrikeMonths > 0 || g.RivalControl >= 35 || g.Protest >= 50 ||
            g.LastConvention >= on.AddYears(-6) ||
            country.Society?.Administration is not >= CivilSettlement.Capacity ||
            country.Politics is not { } political || RegimeCalendar.ContestedMandate(country, g, on)) return 0;
        var demand = Unit((power.ReformPressure + .4 * g.Protest - 30) / 30);
        if (demand <= 0) return 0;
        // A congress can give reformers a window to negotiate.
        // Its mandate does not transfer to a replacement committee.
        var backing = 0d;
        if (g.Committee is { Seats: > 0, Vacancy: 0 } council &&
            council.Party == InstitutionalReview.Cabinet(country, g) &&
            council.Congress <= on && council.Congress > on.AddMonths(-12) &&
            council.ReformSeats * 2 > council.Seats &&
            (council.LastPurge == null || council.LastPurge < council.Congress))
            backing = (double)council.ReformSeats / council.Seats;
        if (power.CrisisMonths >= 4 && g.Organization >= 10 && !power.Blocs.IsDefaultOrEmpty)
        {
            // Only civilian groups outside the executive can broker a
            // compromise. Measure the share able and willing to defect.
            var dissent = 0d;
            foreach (var bloc in power.Blocs)
            {
                if (bloc.Name == power.Pillar || bloc.Name is "Senior officers" or "Security services") continue;
                dissent += bloc.Influence * Unit(bloc.Cohesion / 100) * Unit((55 - bloc.Loyalty) / 30);
            }
            backing = Math.Max(backing, Unit((dissent - 5) / 20) * Unit(g.Organization / 25));
        }
        if (backing <= 0) return 0;
        // The sponsor must be able to reach voters on the territory
        // where the constitution would apply.
        long voters = 0, accessible = 0;
        foreach (var region in political.Regions)
        {
            if (region.Eligible <= 0) continue;
            voters += region.Eligible;
            if (BallotAssistance.Available(region, g)) accessible += region.Eligible;
        }
        return accessible > voters / 2 ? demand * backing : 0;
    }

    // Relative opportunities to begin a programme. They change neither
    // the classification nor the ability to enact or reverse the measures.
    internal static InstitutionalPressure Assess(CountryState country, RegimeState g, PowerBalance power,
        PoliticalParty? leader, DateOnly on, double contested, double strain)
    {
        if (g.Suspended) return new(0, 0);
        var agenda = country.Politics?.Direction;
        var support = agenda == null ? 0 : Unit((agenda.Intent.Democracy - .45) * 3) * agenda.Power;
        var crisis = Unit((strain + g.Protest * .5 - 17) / 40);
        var dispute = Unit(g.ElectoralBias / 14);
        var organization = Unit((g.Organization + power.ReformPressure - 35) / 40);
        var backlash = Unit((contested - .83) / .64);
        var months = Incumbency.Months(country, leader?.Id, on);
        var tenure = Unit((months - 48) / 120d);
        var dominance = Unit(((leader?.Support ?? 0) - 28) / 42);
        // Legal opposition can survive an institutional setback. The
        // capacity to mobilise over captured rules is not the same as
        // winning the election held under those rules.
        var contest = country.Assembly is { Constituent: false, Provisional: false } &&
            g.PermitsElections(country) && g.Charter?.Executive is ExecutiveModel.Parliamentary or
                ExecutiveModel.AssemblyPresident or ExecutiveModel.Dual or ExecutiveModel.Presidential;
        var redress = dispute * Math.Max(organization, Math.Max(support, crisis));
        var opening = g.Level switch
        {
            Closed => 1 + organization * (1 + 3 * backlash + (contest ? 3 : 0)) +
                2 * redress + 2 * support + backlash,
            Restricted => 1 + .6 * backlash + 1.6 * redress + .45 * support + .5 * crisis,
            Electoral => 1 + backlash * redress + .6 * redress,
            _ => 1
        };
        // Executive self-restraint is strongest with effective pluralist
        // partners. Long uninterrupted control brings appointments and
        // opportunities to weaken oversight, especially under pressure.
        var restraint = support * (1 - crisis) * (1 - .5 * dispute);
        var leverage = tenure * (.50 + .45 * dominance + .45 * (agenda?.Power ?? 0));
        var erosion = 1 - .46 * restraint + .36 * crisis + (g.Level switch
        {
            Liberal => .72 * leverage + 10 * AppointmentLeverage(country, g, leader?.Id, months),
            Electoral => .88 * leverage + .26 * backlash * dispute,
            _ => 0
        });
        return new(opening, erosion);
    }
}
